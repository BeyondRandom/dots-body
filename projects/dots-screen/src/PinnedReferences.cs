using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace DotsScreen {
    internal sealed class PinnedReference {
        public string reference_id { get; set; }
        public string label { get; set; }
        public string source_sha256 { get; set; }
        public int source_width { get; set; }
        public int source_height { get; set; }
    }

    public sealed partial class SavedLibrary {
        internal const int ReferenceImageMaxBytes = 2 * 1024 * 1024;
        const int ReferenceLimit = 24;
        internal const int ReferenceRequestMaxChars = 4 * ((ReferenceImageMaxBytes + 2) / 3) + 4096;

        PinnedReference[] References() {
            return db.Strings("SELECT metadata FROM reference_images ORDER BY rowid DESC")
                .Select(row => CaptureApi.Json().Deserialize<PinnedReference>(row)).ToArray();
        }

        internal PinnedReference GetReference(string id) {
            Guid parsed;
            if (!Guid.TryParseExact(id, "N", out parsed))
                throw new ArgumentException("reference_id must be the 32-character ID of a pinned reference.");
            lock (gate) {
                var row = db.Strings("SELECT metadata FROM reference_images WHERE id=?", id).FirstOrDefault();
                if (row == null) throw new ArgumentException("Pinned reference is unavailable. Use its exact ID or pin it again.");
                return CaptureApi.Json().Deserialize<PinnedReference>(row);
            }
        }

        PinnedReference PinReference(string label, string encoded) {
            label = Clean(label, 120, "label");
            if (label.Length == 0 || label.Any(Char.IsControl))
                throw new ArgumentException("Give the reference a short, single-line label.");
            if (encoded == null || encoded.Length > ReferenceRequestMaxChars)
                throw new ArgumentException("Supply a JPEG or PNG up to 2 MiB in image_base64.");
            byte[] bytes;
            try { bytes = Convert.FromBase64String(encoded); }
            catch (FormatException) { throw new ArgumentException("image_base64 is invalid. Supply raw base64 without a data URI."); }
            if (bytes.Length == 0 || bytes.Length > ReferenceImageMaxBytes)
                throw new ArgumentException("Reference must be a JPEG or PNG up to 2 MiB.");

            string digest;
            using (var sha = SHA256.Create()) digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            lock (gate) {
                var references = References();
                var existing = references.FirstOrDefault(item => item.label == label && item.source_sha256 == digest);
                if (existing != null) return existing;
                if (references.Length >= ReferenceLimit)
                    throw new InvalidOperationException("Pinned reference library is full. Remove an unused reference by its ID.");
                using (var stream = new MemoryStream(bytes))
                using (var source = Image.FromStream(stream, false, false)) {
                    if (source.RawFormat.Guid != ImageFormat.Png.Guid && source.RawFormat.Guid != ImageFormat.Jpeg.Guid ||
                        (long)source.Width * source.Height > 24000000)
                        throw new ArgumentException("Reference must be a JPEG or PNG of at most 24 megapixels.");
                    var item = new PinnedReference { reference_id = Guid.NewGuid().ToString("N"), label = label,
                        source_sha256 = digest, source_width = source.Width, source_height = source.Height };
                    db.Execute("INSERT INTO reference_images VALUES(?,?,?)", item.reference_id,
                        CaptureApi.Json().Serialize(item), ImageRenderer.Reference(source, label));
                    return item;
                }
            }
        }

        internal object ReferenceRequest(Dictionary<string,object> request) {
            string action = FlowJson.Str(request, "action", "list");
            if (action == "pin") {
                FlowJson.Keys(request, "operation", "action", "label", "image_base64");
                object image;
                request.TryGetValue("image_base64", out image);
                return new { ok = true, reference = PinReference(FlowJson.Str(request, "label"), image as string) };
            }
            if (action == "list") {
                FlowJson.Keys(request, "operation", "action");
                lock (gate) return new { ok = true, references = References(), limit = ReferenceLimit };
            }
            FlowJson.Keys(request, "operation", "action", "reference_id");
            lock (gate) {
                var item = GetReference(FlowJson.Str(request, "reference_id"));
                if (action == "remove") {
                    db.Execute("DELETE FROM reference_images WHERE id=?", item.reference_id);
                    return new { ok = true, reference_id = item.reference_id };
                }
                if (action == "view") {
                    var jpeg = db.Blob("SELECT jpeg FROM reference_images WHERE id=?", item.reference_id);
                    if (jpeg == null) throw new IOException("Pinned reference preview is unavailable.");
                    return new { ok = true, reference = item, image = Convert.ToBase64String(jpeg) };
                }
                throw new ArgumentException("Reference action must be pin, list, view or remove.");
            }
        }
    }
}
