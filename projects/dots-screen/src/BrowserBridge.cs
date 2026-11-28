using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;

namespace DotsScreen {
    // Authenticated local owned-browser bridge. There is no arbitrary executable/command API.
    public static class BrowserBridge {
        public static object[] Tools(){string path=Path.Combine(McpEntry.InstallDirectory,"dots-net-tools.json");if(!File.Exists(path))return new object[0];return CaptureApi.Json().Deserialize<object[]>(File.ReadAllText(path));}
        static object Result(object value,bool error){return new{isError=error,content=new object[]{new{type="text",text=CaptureApi.Json().Serialize(value)}}};}
        static NamedPipeClientStream Connect(int timeout){var pipe=new NamedPipeClientStream(".","DotsNet-v1-"+Environment.UserName,PipeDirection.InOut,PipeOptions.Asynchronous);try{pipe.Connect(timeout);return pipe;}catch{pipe.Dispose();throw;}}
        public static object Call(string name,Dictionary<string,object> args,bool local=false,bool? liveAgentAccess=null){
            bool dispatched=false;
            try{
                if(!local)BenchmarkHarness.GuardTaskOperation(name,args);
                object activityContext=null;if(args.ContainsKey("__activity_context")){activityContext=args["__activity_context"];args=new Dictionary<string,object>(args);args.Remove("__activity_context");}
                bool enabled=liveAgentAccess??AppSettings.Load().AllowAgent;
                if(!local&&!liveAgentAccess.HasValue)try{var status=McpEntry.Send(new Dictionary<string,object>{{"operation","status"}},300);enabled=(bool)status["agentAccess"];}catch{}
                if(!enabled&&!local)return Result(new{ok=false,error="App agent access is off. Enable it locally or explicitly through body_settings scope=app agent_access=true."},true);
                if(!local&&name=="browser_session"&&args.ContainsKey("action")&&(string)args["action"]=="start"&&!args.ContainsKey("mode")){
                    // Default agent browsing belongs in Body. The user's explicit
                    // Open in window choice remains authoritative for this session.
                    var wait=Stopwatch.StartNew();bool launched=false,ready=false;
                    while(wait.ElapsedMilliseconds<18000){
                        try{var host=McpEntry.Send(new Dictionary<string,object>{{"operation","browser_show"}},400);
                            if(!(bool)host["ok"])throw new InvalidOperationException((string)host["error"]);
                            if((host.ContainsKey("hostReady")&&(bool)host["hostReady"])||(host.ContainsKey("standaloneChosen")&&(bool)host["standaloneChosen"])){ready=true;break;}
                        }catch(IOException){if(!launched){McpEntry.StartCompanion();launched=true;}}catch(TimeoutException){if(!launched){McpEntry.StartCompanion();launched=true;}}
                        System.Threading.Thread.Sleep(150);
                    }
                    if(!ready)return Result(new{ok=false,error="Dots Body browser host is not ready. Open its Browser tab and reconnect."},true);
                }
                NamedPipeClientStream connection;
                try{connection=Connect(500);}catch(TimeoutException){
                    if(name!="browser_session"||!args.ContainsKey("action")||(string)args["action"]!="start")return Result(new{ok=false,error="Dots Net is offline. Call browser_session action=start."},true);
                    string executable=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Applications","DotsNet","DotsNet.exe");
                    if(!File.Exists(executable))return Result(new{ok=false,error="Install Dots Net before starting its connector."},true);
                    Process.Start(new ProcessStartInfo(executable,"--tray"){UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden});connection=Connect(15000);
                }
                using(var pipe=connection)using(var writer=new StreamWriter(pipe,new UTF8Encoding(false),4096,true){AutoFlush=true})using(var reader=new StreamReader(pipe,Encoding.UTF8,false,4096,true)){
                    string token=File.ReadAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dots-net","connector-token")).Trim();
                    string request=CaptureApi.Json().Serialize(new{token=token,name=name,arguments=args,local_ui=local,activity_context=activityContext});
                    dispatched=!local;
                    writer.WriteLine(request);
                    var task=reader.ReadLineAsync();if(!task.Wait(22000))return Result(new{ok=false,error="Browser response timed out after dispatch. Outcome unknown; do not replay. Query action_status using the same action_id."},true);
                    string line=task.Result;
                    if(String.IsNullOrWhiteSpace(line))return Result(new{ok=false,error="BROWSER_DISCONNECTED",outcome="unknown_after_dispatch",nextStep="The browser connection closed after dispatch, possibly because its Body host exited. Do not replay input. Call browser_session action=start, compare session_id, list tabs and observe again. Query action_status with the original action_id; a restart never revives page references."},true);
                    var response=CaptureApi.Json().Deserialize<Dictionary<string,object>>(line);bool ok=response.ContainsKey("ok")&&(bool)response["ok"];
                    if(response.ContainsKey("image")){string data=(string)response["image"];response.Remove("image");return new{isError=!ok,content=new object[]{new{type="text",text=CaptureApi.Json().Serialize(response)},new{type="image",mimeType="image/jpeg",data=data}}};}
                    return Result(response,!ok);
                }
            }catch(Exception error){return Result(new{ok=false,error=error.GetBaseException().Message,nextStep="Observe before retrying any dispatched action. Unknown outcomes are never replayed."},true);}
            finally{if(dispatched)BenchmarkHarness.Refresh();}
        }
    }
}
