using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace DotsScreen {
    public static partial class BenchmarkHarness {
        const int TrialRecordLimit = 20000;
        const long TrialMetadataLimit = 32 * 1024 * 1024;

        static void RecordCoverageGap(string trial, string reason) {
            var path = Path.Combine(trial, "coverage.json");
            var content = CaptureApi.Json().Serialize(new { complete = false, reason });
            if (!File.Exists(path) || File.ReadAllText(path) != content) FlowJson.WriteText(path, content);
        }

        static void WithTrialRecorder(Dictionary<string,object> active, Action<TrialRecorder> write) {
            var trial = FlowJson.Str(active, "trial_path");
            using (var mutex = new Mutex(false, @"Local\DotsBenchmark-" + Digest(trial))) {
                try { mutex.WaitOne(); } catch (AbandonedMutexException) { }
                try {
                    var current = Active();
                    if (current != null && trial == FlowJson.Str(current, "trial_path")) {
                        write(new TrialRecorder(trial, DateTimeOffset.Parse(FlowJson.Str(active, "started_utc")).UtcDateTime));
                    }
                } finally { mutex.ReleaseMutex(); }
            }
        }

        sealed class TrialRecorder {
            readonly string records;
            int count = -1;
            long bytes;
            internal readonly string Trial;
            internal readonly DateTime Start;

            internal TrialRecorder(string trial, DateTime start) {
                Trial = trial;
                Start = start;
                records = Path.Combine(trial, "records");
            }

            internal void Write(Dictionary<string,object> row) {
                if (ActivityTiming.Time(row, "startedUtc") < Start) return;
                string id = ActivityTiming.Value(row, "action_id");
                if (String.IsNullOrEmpty(id)) throw new InvalidDataException("A benchmark record needs an action ID.");
                string path = Path.Combine(records, Digest(ActivityTiming.Value(row, "source") + ":" + id) + ".json");
                string content = CaptureApi.Json().Serialize(row);
                var previous = new FileInfo(path);
                bool exists = previous.Exists;
                if (exists && File.ReadAllText(path) == content) return;
                if (count < 0) {
                    Directory.CreateDirectory(records);
                    var files = new DirectoryInfo(records).GetFiles("*.json");
                    count = files.Length;
                    bytes = files.Sum(file => file.Length);
                }
                long newTotal = bytes - (exists ? previous.Length : 0) + Encoding.UTF8.GetByteCount(content);
                if ((!exists && count >= TrialRecordLimit) || newTotal > TrialMetadataLimit) {
                    RecordCoverageGap(Trial, "Trial metadata cap reached; no automatic eviction.");
                    return;
                }
                FlowJson.WriteText(path, content);
                bytes = newTotal;
                if (!exists) count++;

                try { LocalComparisonEvidence.RetainForBenchmark(row, Trial); }
                catch (Exception error) { RecordCoverageGap(Trial, "Local comparison retention: " + error.Message); }
                object evidence;
                if (row.TryGetValue("evidence", out evidence)) {
                    foreach (object raw in FlowJson.Array(evidence)) {
                        try { RetainImage(FlowJson.Obj(raw)); }
                        catch (Exception error) { RecordCoverageGap(Trial, "Evidence retention: " + error.Message); }
                    }
                }
            }

            void RetainImage(Dictionary<string,object> evidence) {
                string id = FlowJson.Str(evidence, "evidence_id");
                string dir = Path.Combine(Trial, "evidence");
                string destination = Path.Combine(dir, Digest(id) + ".jpg");
                if (!File.Exists(destination)) {
                    string source = ActivityArchive.EvidenceFile(id);
                    Directory.CreateDirectory(dir);
                    if (new DirectoryInfo(dir).GetFiles().Sum(file => file.Length) + new FileInfo(source).Length > 128 * 1024 * 1024)
                        throw new IOException("Evidence cap128MiB reached.");
                    File.Copy(source, destination, false);
                }
                if (!File.Exists(destination + ".json")) FlowJson.Write(destination + ".json", evidence);
            }
        }

        public static void Record(Dictionary<string,object> row) { RecordBatch(new[]{row}); }

        internal static void RecordBatch(IList<Dictionary<string,object>> rows) {
            try {
                var active = Active();
                if (active == null || rows.Count == 0) return;
                WithTrialRecorder(active, recorder => {
                    foreach (var row in rows) recorder.Write(row);
                });
            } catch (Exception error) { ActivityArchive.Error = "Benchmark recording: " + error.Message; }
        }

        static Dictionary<string,string> ReadImportState(string path) {
            try {
                if (File.Exists(path) && new FileInfo(path).Length <= 1024 * 1024) {
                    var state = CaptureApi.Json().Deserialize<Dictionary<string,string>>(File.ReadAllText(path));
                    if (state != null) return state;
                }
            } catch (IOException) { }
              catch (ArgumentException) { }
              catch (InvalidOperationException) { }
            return new Dictionary<string,string>();
        }

        static void ImportBrowserChunks(TrialRecorder recorder) {
            string statePath = Path.Combine(recorder.Trial, "browser-import.json");
            var imported = ReadImportState(statePath);
            var files = ActivityArchive.BrowserRecordChunks(recorder.Start, DateTime.UtcNow);
            var retained = new HashSet<string>(files.Select(file => file.Name));
            bool changed = false;
            foreach (string obsolete in imported.Keys.Where(name => !retained.Contains(name)).ToArray()) {
                imported.Remove(obsolete);
                changed = true;
            }

            long remaining = 16 * 1024 * 1024;
            foreach (var file in files) {
                try {
                    long length = file.Length;
                    string stamp = file.LastWriteTimeUtc.Ticks + ":" + length;
                    string previous;
                    if (imported.TryGetValue(file.Name, out previous) && previous == stamp) continue;
                    if (length > 2 * 1024 * 1024 || length > remaining) {
                        RecordCoverageGap(recorder.Trial, "Browser archive import exceeded its scan budget; a later refresh can import pending chunks.");
                        continue;
                    }
                    remaining -= length;
                    string content = FlowJson.ReadText(file.FullName);
                    foreach (object raw in FlowJson.Array(CaptureApi.Json().DeserializeObject(content))) {
                        var row = FlowJson.Obj(raw);
                        if (ActivityTiming.Value(row, "source") == "browser") recorder.Write(row);
                    }
                    imported[file.Name] = stamp;
                    changed = true;
                } catch (Exception error) {
                    RecordCoverageGap(recorder.Trial, "Browser archive import: " + error.Message);
                }
            }
            if (changed) FlowJson.Write(statePath, imported);
        }

        public static void Refresh() {
            try {
                var active = Active();
                if (active != null) WithTrialRecorder(active, ImportBrowserChunks);
            } catch (Exception error) { ActivityArchive.Error = "Benchmark browser refresh: " + error.Message; }
        }
    }
}
