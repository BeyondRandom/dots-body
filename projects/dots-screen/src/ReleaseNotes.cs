using System;
using System.IO;

namespace DotsScreen {
    internal static class ReleaseNotes {
        internal const string Version = "0.45.15";

        internal static string Read() {
            using (var stream = typeof(ReleaseNotes).Assembly.GetManifestResourceStream("DotsBody.Changelog.md")) {
                if (stream == null) throw new InvalidOperationException("This build has no bundled changelog.");
                using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
            }
        }
    }
}
