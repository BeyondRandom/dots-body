using System;
using System.IO;
using Microsoft.Win32;

namespace DotsScreen {
    public sealed class AppSettings {
        public int SchemaVersion = 2;
        public bool AllowAgent = true;
        public bool AllowWindowFocus = true;
        public bool AllowInput = true;
        public int Retention = 300;
        public int OutputEdge = 1600;
        public bool? StartupAtSignIn;
        public bool CaptureEnabled = true;
        public string SelectedDisplay;
        public int HandsTimeoutSeconds = 120;
        public static bool Persistent = true;
        static readonly object gate=new object();
        public static string SettingsPath { get { return Environment.GetEnvironmentVariable("DOTS_BODY_SETTINGS_PATH")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dots-screen", "settings.json"); } }
        public static AppSettings Load() {
            lock(gate)try { if (Persistent && File.Exists(SettingsPath)) {var value=CaptureApi.Json().Deserialize<AppSettings>(File.ReadAllText(SettingsPath))??new AppSettings();if(value.HandsTimeoutSeconds<1||value.HandsTimeoutSeconds>300)value.HandsTimeoutSeconds=120;return value;} } catch { }
            return new AppSettings();
        }
        public void Save() {
            if (!Persistent) return;
            lock(gate){Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));string temp=SettingsPath+".tmp";File.WriteAllText(temp,CaptureApi.Json().Serialize(this));if(File.Exists(SettingsPath))File.Replace(temp,SettingsPath,null);else File.Move(temp,SettingsPath);}
        }
        public static bool StartupEnabled {
            get { using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) return key != null && key.GetValue("DotsScreen") != null; }
            set { using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) {
                if (value) key.SetValue("DotsScreen", "\"" + Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"DotsScreen.exe") + "\" --tray --start");
                else key.DeleteValue("DotsScreen", false);
            } }
        }
    }
}
