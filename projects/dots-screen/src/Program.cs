using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DotsScreen {
    static class Program {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread] static int Main(string[] args) {
            SetProcessDPIAware();
            Application.EnableVisualStyles(); NativeWorkspaceTheme.Initialize(); Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 2 && args[0] == "--capture-proof") return CaptureProof(args[1]);
            bool first;
            using (var mutex = new Mutex(true, "Local\\DotsScreen-" + System.Security.Principal.WindowsIdentity.GetCurrent().User.Value, out first)) {
                if (!first) { try { McpEntry.Send(new System.Collections.Generic.Dictionary<string, object> { { "operation", "show" } }, 1500); } catch { } return 0; }
                AppSettings.Persistent = !args.Contains("--no-settings");
                var settings = AppSettings.Load();
                var engine = new CaptureEngine();
                engine.SetRetention(new[] { 10, 60, 300 }.Contains(settings.Retention) ? settings.Retention : 60);
                foreach (var arg in args) if (arg.StartsWith("--retention=", StringComparison.Ordinal)) engine.SetRetention(int.Parse(arg.Substring(12)));
                var api = new CaptureApi(engine);
                api.Enabled = settings.AllowAgent && !args.Contains("--no-agent");
                api.FocusEnabled = settings.AllowWindowFocus && !args.Contains("--no-focus");
                api.InputEnabled = false; // Never restore an armed input session after restart/update.
                api.OutputEdge = new[] { 1280, 1600, 1920 }.Contains(settings.OutputEdge) ? settings.OutputEdge : 1600;
                api.ApplyCapturePolicy();
                if(settings.StartupAtSignIn.HasValue&&AppSettings.Persistent)AppSettings.StartupEnabled=settings.StartupAtSignIn.Value;
                var form = new MainForm(engine, api);
                // Publish the pipe only after controls, display selection and the UI handle are ready.
                form.Shown += delegate { if (!args.Contains("--paused")&&settings.CaptureEnabled) engine.Start(); api.Start(); if (args.Contains("--tray")) form.BeginInvoke((Action)form.HideToTray); };
                Application.Run(form);
            }
            return 0;
        }
        static int CaptureProof(string directory) {
            Directory.CreateDirectory(directory);
            using (var engine = new CaptureEngine()) {
                engine.SetRetention(10); engine.SelectDisplay(Screen.PrimaryScreen); engine.Start(); Thread.Sleep(12200); engine.Pause();
                var frames = engine.Snapshot();
                File.WriteAllText(Path.Combine(directory, "capture-proof.json"), new JavaScriptSerializer().Serialize(new {
                    status = engine.Status(), frames = frames.Select(f => f.Metadata()).ToArray(),
                    passed = frames.Length == 20 && engine.Error == null
                }));
                if (frames.Length == 0) return 1;
                File.WriteAllBytes(Path.Combine(directory, "desktop-first.jpg"), frames[0].Jpeg);
                File.WriteAllBytes(Path.Combine(directory, "desktop-latest.jpg"), frames[frames.Length-1].Jpeg);
                return frames.Length == 20 && engine.Error == null ? 0 : 1;
            }
        }
    }
}
