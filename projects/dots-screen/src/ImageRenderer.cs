using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace DotsScreen {
    public sealed class RenderedImage : IDisposable {
        public readonly Bitmap Bitmap;
        public readonly object Metadata;
        public readonly Rectangle ContentRect;
        public readonly Rectangle SourceRect;
        public RenderedImage(Bitmap bitmap, object metadata, Rectangle content, Rectangle source) {
            Bitmap = bitmap; Metadata = metadata; ContentRect = content; SourceRect = source;
        }
        public byte[] Encode() {
            using (var stream = new MemoryStream()) using (var options = new EncoderParameters(1)) {
                options.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                Bitmap.Save(stream, ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg"), options);
                return stream.ToArray();
            }
        }
        public void Dispose() { Bitmap.Dispose(); }
    }

    public static class ImageRenderer {
        public const int DefaultEdge = 1600;
        public const int MaximumEdge = 1920;
        public const int CaptionHeight = 88;
        static readonly Color Background = Color.FromArgb(11, 18, 29);
        static readonly Color Accent = Color.FromArgb(78, 224, 190);
        static readonly Color Muted = Color.FromArgb(169, 188, 205);
        static Font Font(float size, bool bold) { return new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }
        public static object Rect(Rectangle r) { return new { x = r.X, y = r.Y, width = r.Width, height = r.Height }; }
        public static Rectangle Full(Frame f) { return new Rectangle(0, 0, f.Bounds.Width, f.Bounds.Height); }
        static object Freshness(Frame frame, DateTime served, bool running, string error) {
            double age = (served - frame.CapturedUtc).TotalMilliseconds;
            return new { ageMsAtResponse = Math.Round(age), stale = !running || error != null || age > 2500 || age < 0,
                captureRunning = running, captureError = error, clockAnomaly = age < 0 };
        }
        static string State(Frame f, DateTime now, bool running, string error) {
            double age = (now - f.CapturedUtc).TotalSeconds;
            string state = error != null ? "CAPTURE ERROR" : !running ? "PAUSED" : age > 2.5 ? "STALE" : "RECENT";
            if (age < 0) return "CLOCK ANOMALY | check UTC capture time";
            return state + " | age at render " + age.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "s";
        }
        static void Text(Graphics g, string text, Font font, Color color, RectangleF area) {
            using (var brush = new SolidBrush(color)) using (var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(text, font, brush, area, format);
        }
        static void Stamp(Graphics g, Frame f, Rectangle band, string label, DateTime served, bool running, string error, bool compact, bool historical=false) {
            using (var brush = new SolidBrush(Background)) g.FillRectangle(brush, band);
            using (var brush = new SolidBrush(Accent)) g.FillRectangle(brush, band.X, band.Y, 4, band.Height);
            using (var title = Font(compact ? 15 : 19, true)) using (var small = Font(compact ? 12 : 14, false)) {
                float x = band.X + 12, width = band.Width - 20;
                Text(g, "CAPTURED " + f.LocalTime, title, Color.White, new RectangleF(x, band.Y + 6, width, 25));
                Text(g, "UTC " + f.CapturedUtc.ToString("yyyy-MM-dd HH:mm:ss.fff'Z'"), small, Muted, new RectangleF(x, band.Y + 31, width, 20));
                Text(g, label + " | " + f.Id.Substring(0, 8) + " | " + (historical?"ARCHIVED":State(f, served, running, error)), small, Accent, new RectangleF(x, band.Y + 52, width, 22));
            }
        }
        public static RenderedImage View(Frame frame, Rectangle crop, int maxEdge, bool running, string error, string sourceLabel = null,bool historical=false) {
            if (maxEdge < 640 || maxEdge > MaximumEdge) throw new ArgumentException("max_edge must be an integer from 640 to 1920.");
            if (crop.Width <= 0 || crop.Height <= 0 || !Full(frame).Contains(crop)) throw new ArgumentException("Crop is outside the original frame.");
            var served = DateTime.UtcNow;
            double scale = Math.Min(1.0, Math.Min((double)maxEdge / crop.Width, (double)(maxEdge - CaptionHeight) / crop.Height));
            int w = Math.Max(1, (int)Math.Floor(crop.Width * scale)), h = Math.Max(1, (int)Math.Floor(crop.Height * scale));
            var bitmap = new Bitmap(Math.Max(640, w), h + CaptionHeight, PixelFormat.Format24bppRgb);
            var content = new Rectangle((bitmap.Width - w) / 2, CaptionHeight, w, h);
            using (var graphics = Graphics.FromImage(bitmap)) using (var source = frame.Decode()) {
                graphics.Clear(Background); graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(source, content, crop, GraphicsUnit.Pixel);
                Stamp(graphics, frame, new Rectangle(0, 0, bitmap.Width, CaptionHeight), sourceLabel ?? (crop == Full(frame) ? "VIEW" : "ZOOM / ORIGINAL FRAME"), served, running, error, false,historical);
            }
            var metadata = new { kind = crop == Full(frame) ? "view" : "zoom", frame = frame.Metadata(),
                servedUtc = served.ToString("o"), freshness = Freshness(frame, served, running, error),
                outputWidth = bitmap.Width, outputHeight = bitmap.Height, outputPixels = bitmap.Width * bitmap.Height,
                contentRect = Rect(content), sourceRect = Rect(crop), captionHeight = CaptionHeight,
                coordinateSpace = "zoom arguments are fractions of the FULL ORIGINAL frame, not this image or its caption",
                timeMeaning = "CAPTURED is original capture start; UTC is the same instant; servedUtc is response generation time. Zoom never recaptures." };
            return new RenderedImage(bitmap, metadata, content, crop);
        }
        internal static byte[] Reference(Image source, string label) {
            const int edge = 1280, header = 56;
            double scale = Math.Min(1.0, Math.Min((double)edge / source.Width, (double)(edge - header) / source.Height));
            int width = Math.Max(1, (int)(source.Width * scale)), height = Math.Max(1, (int)(source.Height * scale));
            using (var rendered = new RenderedImage(new Bitmap(Math.Max(480,width), height + header, PixelFormat.Format24bppRgb),
                null, Rectangle.Empty, Rectangle.Empty)) {
                using (var graphics = Graphics.FromImage(rendered.Bitmap))
                using (var title = Font(16, true))
                using (var subtitle = Font(15, false)) {
                    graphics.Clear(Background);
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(source, new Rectangle((rendered.Bitmap.Width - width) / 2, header, width, height));
                    Text(graphics, "PINNED REFERENCE", title, Accent, new RectangleF(12, 6, rendered.Bitmap.Width - 24, 22));
                    Text(graphics, label, subtitle, Color.White, new RectangleF(12, 28, rendered.Bitmap.Width - 24, 22));
                }
                return rendered.Encode();
            }
        }
        public static RenderedImage History(Frame[] frames, int requestedCount, int maxWidth, bool running, string error, bool historical=false) {
            if (frames.Length == 0) throw new InvalidOperationException("No frames yet. Start capture in dots-body.");
            if (requestedCount < 1 || requestedCount > 6) throw new ArgumentException("count must be an integer from 1 to 6.");
            if (maxWidth < 1280 || maxWidth > MaximumEdge) throw new ArgumentException("History max_edge must be from 1280 to 1920.");
            int count = Math.Min(requestedCount, frames.Length);
            var chosen = Enumerable.Range(0, count).Select(i => frames[count == 1 ? frames.Length - 1 : (int)Math.Round(i * (frames.Length - 1.0) / (count - 1))]).ToArray();
            int cols = Math.Min(3, count), rows = (count + cols - 1) / cols;
            int tileWidth = maxWidth / cols, imageHeight = tileWidth * 9 / 16, band = 78, header = 54;
            var bitmap = new Bitmap(tileWidth * cols, header + rows * (imageHeight + band), PixelFormat.Format24bppRgb);
            DateTime served = DateTime.UtcNow;
            var panels = new object[count];
            using (var g = Graphics.FromImage(bitmap)) {
                g.Clear(Background); g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                string title=historical?"ACTIVITY REVIEW  |  ":"CAPTURE HISTORY  |  ";
                string state=historical?"ARCHIVED":running?"capture running":"CAPTURE PAUSED";
                using (var font = Font(19, true)) Text(g, title + count + " frames  |  OLDEST > NEWEST  |  " + state, font, Color.White, new RectangleF(14, 12, bitmap.Width - 20, 35));
                for (int i = 0; i < count; i++) {
                    Frame f = chosen[i];
                    int x = i % cols * tileWidth, y = header + i / cols * (imageHeight + band);
                    var tile = new Rectangle(x + 3, y + band, tileWidth - 6, imageHeight);
                    double s = Math.Min((double)tile.Width / f.Bounds.Width, (double)tile.Height / f.Bounds.Height);
                    int w = Math.Max(1, (int)(f.Bounds.Width * s)), h = Math.Max(1, (int)(f.Bounds.Height * s));
                    var content = new Rectangle(tile.X + (tile.Width-w)/2, tile.Y + (tile.Height-h)/2, w, h);
                    using (var source = f.Decode()) g.DrawImage(source, content);
                    Stamp(g, f, new Rectangle(x + 3, y, tileWidth - 6, band), "F" + (i + 1), served, running, error, true,historical);
                    panels[i] = new { panel = i + 1, name = "F" + (i + 1) + "_" + f.CapturedUtc.ToString("yyyyMMdd'T'HHmmss.fff'Z'") + "_" + f.Id.Substring(0,8),
                        frame = f.Metadata(), view = historical?null:new { tool = "screen_view", arguments = new { frame_id = f.Id } },
                        contentRect = Rect(content), freshness = Freshness(f, served, running, error) };
                }
            }
            return new RenderedImage(bitmap, new { kind = "history", servedUtc = served.ToString("o"), outputWidth = bitmap.Width,
                outputHeight = bitmap.Height, outputPixels = bitmap.Width * bitmap.Height, panels = panels,
                nextStep = "Choose a panel by its number and name; call its view.tool with view.arguments for that exact frame. For close-up detail call screen_zoom with that same frame_id and normalized x,y,width,height of the full original desktop.",
                timeMeaning = "Each panel has its own original capture date/time. Reading order is left to right, top to bottom. Zoom using that panel's exact frame ID." }, Rectangle.Empty, Rectangle.Empty);
        }
        internal static void CheckNormalizedCrop(double x,double y,double width,double height){
            if (double.IsNaN(x + y + width + height) || double.IsInfinity(x + y + width + height) || x < 0 || y < 0 || width <= 0 || height <= 0 || x + width > 1.000000001 || y + height > 1.000000001)
                throw new ArgumentException("Zoom rectangle must fit within the full original frame: x/y >= 0, width/height > 0, and x+width/y+height <= 1.");
        }
        public static Rectangle NormalizedCrop(Frame frame, double x, double y, double width, double height) {
            return NormalizedCrop(frame.Bounds.Size,x,y,width,height);
        }
        internal static Rectangle NormalizedCrop(Size size,double x,double y,double width,double height){
            CheckNormalizedCrop(x,y,width,height);
            int left = (int)Math.Floor(x * size.Width), top = (int)Math.Floor(y * size.Height);
            int right = Math.Min(size.Width, (int)Math.Ceiling((x + width) * size.Width));
            int bottom = Math.Min(size.Height, (int)Math.Ceiling((y + height) * size.Height));
            return Rectangle.FromLTRB(left, top, right, bottom);
        }
    }
}
