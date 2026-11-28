using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
namespace DotsScreen {
    public static class BodySession {
        static Dictionary<string,object> Status(){try{return McpEntry.Send(new Dictionary<string,object>{{"operation","status"}},500);}catch(McpEntry.CompanionOfflineException error){if(error.AccessDenied)throw;return null;}}
        static void Stop(Dictionary<string,object> status){
            if(status==null)return;
            string expected=Path.Combine(McpEntry.InstallDirectory,"DotsScreen.exe");
            using(var process=Process.GetProcessById(Convert.ToInt32(status["appProcessId"]))){
                if(!String.Equals(process.MainModule.FileName,expected,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Body process does not belong to this installation; nothing was stopped.");
                try{McpEntry.Send(new Dictionary<string,object>{{"operation","app_exit"}},1000);}catch{/* Final process exit below is the authoritative acknowledgement. */}
                if(!process.WaitForExit(10000))throw new TimeoutException("Body has not exited cleanly. No forced termination or restart was attempted.");
            }
        }
        public static object Call(Dictionary<string,object> args){try{
            if(args.Keys.Any(k=>k!="action"))throw new ArgumentException("Only action is accepted.");
            string action=args.ContainsKey("action")?args["action"] as string:"status";if(!new[]{"status","readiness","start","stop","restart"}.Contains(action))throw new ArgumentException("Unknown Body session action.");
            var before=Status();bool? resume=null;
            if(action=="readiness"){
                string version=before==null?null:FlowJson.Str(before,"version");
                bool agent=before!=null&&Object.Equals(before["agentAccess"],true);
                var capture=before==null?null:FlowJson.Obj(before["capture"]);
                bool capturing=capture!=null&&Object.Equals(capture["running"],true)&&capture["error"]==null&&Convert.ToInt32(capture["count"])>0;
                string reason=before==null?"companion_offline":version!=ReleaseNotes.Version?"version_mismatch":!agent?"agent_access_off":
                    !capturing?"capture_unavailable":"ready";
                return Result(new{ok=true,ready_for_desktop=reason=="ready",reason,connector_version=ReleaseNotes.Version,
                    companion_version=version,companion_process_id=before==null?null:before["appProcessId"],
                    agent_access=agent,capture_ready=capturing,
                    nextStep=reason=="ready"?"Keep this route. After a disconnect, look up the retained flow by run_id or request_id, then inspect its observation.":reason=="version_mismatch"?
                    "Reconnect Codex so it loads the connector matching the companion.":"Check the companion and capture on the target desktop before starting the timed task."},false);
            }
            if(action=="stop"||action=="restart"){if(before!=null)resume=Convert.ToBoolean(((Dictionary<string,object>)before["capture"])["running"]);Stop(before);}
            if(action=="start"&&before==null||action=="restart"){
                bool capture=resume??AppSettings.Load().CaptureEnabled;McpEntry.StartCompanion(!capture);
                var ready=McpEntry.Send(new Dictionary<string,object>{{"operation","status"}},10000);
                if(capture)McpEntry.Send(new Dictionary<string,object>{{"operation","capture"},{"action","start"},{"persist",false}},1500);
                before=ready;
            }
            var after=action=="stop"?null:action=="status"?before:Status();
            return Result(new{ok=true,action=action,running=after!=null,status=after,nextStep=after==null?"Body is offline. Status does not launch it. Use body_session start when needed.":"Use fresh desktop frame and window IDs. Restart never restores an armed Hands lease. Saved capture preference is independent of runtime pause."},false);
        }catch(Exception error){return Result(new{ok=false,error=error.GetBaseException().Message,nextStep="Inspect body_session status before retrying; no forced process termination was used."},true);}}
        static object Result(object value,bool error){return new{isError=error,content=new object[]{new{type="text",text=CaptureApi.Json().Serialize(value)}}};}
    }
}
