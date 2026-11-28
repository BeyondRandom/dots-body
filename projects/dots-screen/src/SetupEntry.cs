using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace DotsScreen {
    public static class SetupEntry {
        static string FindCodex() {
            string configured = Environment.GetEnvironmentVariable("CODEX_CLI_PATH");
            if (!string.IsNullOrEmpty(configured) && File.Exists(configured)) return configured;
            foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) {
                try { string candidate=Path.Combine(directory.Trim('"'),"codex.exe"); if(File.Exists(candidate))return candidate; } catch { }
            }
            string bin=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenAI","Codex","bin");
            if(Directory.Exists(bin))return Directory.GetFiles(bin,"codex.exe",SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            return null;
        }
        static string Run(string executable,string arguments) {
            using(var process=Process.Start(new ProcessStartInfo(executable,arguments){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true})) {
                var output=process.StandardOutput.ReadToEndAsync();var error=process.StandardError.ReadToEndAsync();
                if(!process.WaitForExit(20000)){process.Kill();throw new Exception("Codex registration timed out.");}
                System.Threading.Tasks.Task.WaitAll(output,error);
                if(process.ExitCode!=0)throw new Exception(error.Result+output.Result);
                return output.Result;
            }
        }
        static bool IsRegistered(string codex, string name, string target, bool requireEnabled) {
            try {
                var existing = CaptureApi.Json().Deserialize<Dictionary<string, object>>(Run(codex, "mcp get " + name + " --json"));
                var transport = existing["transport"] as Dictionary<string, object>;
                if (transport == null || !string.Equals(transport["command"] as string, target, StringComparison.OrdinalIgnoreCase)) return false;
                return !requireEnabled || ((bool)existing["enabled"] && ((ICollection)transport["args"]).Count == 0);
            } catch { return false; }
        }
        static void RemoveOwned(string codex, string name, string target) {
            try { if (IsRegistered(codex, name, target, false)) Run(codex, "mcp remove " + name); } catch { }
        }
        static int ConfigurePlugin(string directory,bool remove){
            string root=Path.Combine(directory,"plugin"),status=Path.Combine(root,"plugin-status.json");
            try{
                string codex=FindCodex();if(codex==null)throw new Exception("Codex CLI not found. Install or update the desktop app first.");
                var listed=CaptureApi.Json().Deserialize<System.Collections.Generic.Dictionary<string,object>>(Run(codex,"plugin marketplace list --json"));
                bool exists=false;
                foreach(System.Collections.Generic.Dictionary<string,object> item in (System.Collections.ArrayList)listed["marketplaces"]){
                    if((string)item["name"]!="dots-body-local")continue;
                    exists=true;
                    if(!String.Equals(Path.GetFullPath((string)item["root"]).TrimEnd('\\'),Path.GetFullPath(root).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))throw new Exception("dots-body-local belongs to another folder. Existing registration preserved; migrate it explicitly.");
                }
                if(remove){if(exists){Run(codex,"plugin remove dots-body@dots-body-local");Run(codex,"plugin marketplace remove dots-body-local");}}
                else{Run(codex,"plugin marketplace add \""+root+"\" --json");Run(codex,"plugin add dots-body@dots-body-local --json");}
                var pluginManifest=CaptureApi.Json().Deserialize<System.Collections.Generic.Dictionary<string,object>>(File.ReadAllText(Path.Combine(root,"plugins","dots-body","plugin.json")));
                File.WriteAllText(status,CaptureApi.Json().Serialize(new{installed=!remove,removed=remove,plugin="dots-body@dots-body-local",pluginVersion=pluginManifest["version"],root=root,registration="native setup helper",updatedUtc=DateTime.UtcNow.ToString("o")}));return 0;
            }catch(Exception error){Directory.CreateDirectory(root);File.WriteAllText(status,CaptureApi.Json().Serialize(new{installed=false,error=error.GetBaseException().Message,updatedUtc=DateTime.UtcNow.ToString("o")}));return 1;}
        }
        public static int Main(string[] args) {
            if((args.Length==4||args.Length==5)&&args[0]=="cursor-guard")return CursorSuppression.RunGuard(args);
            string directory=AppDomain.CurrentDomain.BaseDirectory;
            string target=Path.Combine(directory,"DotsScreen.Mcp.exe");
            string action=args.Length>0?args[0]:"register";
            if(action=="startup-sync"){
                try{var settings=AppSettings.Load();if(!settings.StartupAtSignIn.HasValue)settings.StartupAtSignIn=args.Length>1&&args[1]=="1";AppSettings.StartupEnabled=settings.StartupAtSignIn.Value;settings.Save();return 0;}catch{return 1;}
            }
            if(action=="plugin-register"||action=="plugin-unregister")return ConfigurePlugin(directory,action=="plugin-unregister");
            if(action=="stop-app"){
                try{
                    var status=McpEntry.Send(new System.Collections.Generic.Dictionary<string,object>{{"operation","status"}},500);
                    using(var process=Process.GetProcessById(Convert.ToInt32(status["appProcessId"]))) {
                        string expected=Path.Combine(directory,"DotsScreen.exe");
                        if(!String.Equals(process.MainModule.FileName,expected,StringComparison.OrdinalIgnoreCase))return 1;
                        try{McpEntry.Send(new System.Collections.Generic.Dictionary<string,object>{{"operation","app_exit"}},1000);}catch{}
                        return process.WaitForExit(10000)?0:1;
                    }
                }catch{
                    foreach(var process in Process.GetProcessesByName("DotsScreen"))using(process)try{if(String.Equals(process.MainModule.FileName,Path.Combine(directory,"DotsScreen.exe"),StringComparison.OrdinalIgnoreCase))return 1;}catch{}
                    return 0;
                }
            }
            if(action!="register"&&action!="unregister")return 1;
            try {
                string codex=FindCodex();if(codex==null)throw new Exception("Codex CLI not found. Add a STDIO MCP named dots-body with command: "+target);
                if(action=="unregister") {
                    // Only remove the entry if it still belongs to this installation.
                    RemoveOwned(codex,"dots-body",target);RemoveOwned(codex,"dots-screen",target);
                } else {
                    if (!IsRegistered(codex, "dots-body", target, true)) Run(codex,"mcp add dots-body -- \""+target+"\"");
                    RemoveOwned(codex,"dots-screen",target);
                    File.WriteAllText(Path.Combine(directory,"connector-status.json"),CaptureApi.Json().Serialize(new{connected=true,name="dots-body",command=target,menu="Settings > MCP servers",reload="Refresh MCP servers or restart Codex"}));
                }
                return 0;
            } catch(Exception error) {
                if(action!="unregister")File.WriteAllText(Path.Combine(directory,"connector-status.json"),CaptureApi.Json().Serialize(new{connected=false,error=error.Message,command=target}));
                return 1;
            }
        }
    }
}
