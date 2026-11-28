using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;

namespace DotsScreen {
    public static class BodyActions {
        static DateTime Date(object value){return DateTimeOffset.Parse((string)value,CultureInfo.InvariantCulture).UtcDateTime;}
        static int Integer(Dictionary<string,object> args,string key,int fallback){
            if(!args.ContainsKey(key))return fallback;object value=args[key];
            if(!(value is int)&&!(value is long))throw new ArgumentException(key+" requires an integer.");return checked(Convert.ToInt32(value));
        }
        static void VisualAvailability(Dictionary<string,object> row){
            object visuals;if(row.TryGetValue("visuals",out visuals)&&visuals is Dictionary<string,object>)row=(Dictionary<string,object>)visuals;
            foreach(string key in new[]{"input","before","after"}){
                object value;if(!row.TryGetValue(key,out value))continue;
                var image=value as Dictionary<string,object>;if(image==null)continue;
                image.Remove("available");image["availability"]="Request exact image_id to verify; it may have expired or been evicted.";
                if(image.ContainsKey("capturedUtc")&&(DateTime.UtcNow-Date(image["capturedUtc"])).TotalSeconds>300){image["available"]=false;image["availability"]="Expired; image retention is at most five minutes.";}
            }
        }
        static DateTime Bound(Dictionary<string,object> args,string key,DateTime fallback){
            if(!args.ContainsKey(key))return fallback;string value=args[key] as string;DateTimeOffset parsed;
            if(value==null||!System.Text.RegularExpressions.Regex.IsMatch(value,@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,7})?(Z|[+-]\d{2}:\d{2})$")||!DateTimeOffset.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed))throw new ArgumentException(key+" requires a full ISO timestamp with timezone.");return parsed.UtcDateTime;
        }
        static object Result(object value,bool error=false){return new{isError=error,content=new object[]{new{type="text",text=CaptureApi.Json().Serialize(value)}}};}
        public static object Query(Dictionary<string,object> args){
            try{
                var allowed=new[]{"source","action_id","start_utc","end_utc","seconds","all","limit","offset"};if(args.Keys.Any(key=>!allowed.Contains(key)))throw new ArgumentException("Unknown action query argument.");
                string source=args.ContainsKey("source")?(string)args["source"]:"all";if(!new[]{"all","hands","browser"}.Contains(source))throw new ArgumentException("Unknown action source.");
                bool all=args.ContainsKey("all")&&(bool)args["all"];string exact=args.ContainsKey("action_id")?(string)args["action_id"]:null;
                if(exact!=null&&(exact.Length==0||exact.Length>80))throw new ArgumentException("action_id must contain 1 to 80 characters.");
                int limit=Integer(args,"limit",30),offset=Integer(args,"offset",0),seconds=Integer(args,"seconds",60);
                if(limit<1||limit>100||offset<0||offset>100000||seconds<1||seconds>86400)throw new ArgumentException("Query limits are out of range.");
                if(args.ContainsKey("start_utc")&&args.ContainsKey("seconds"))throw new ArgumentException("Use an absolute range or seconds, not both.");
                var end=Bound(args,"end_utc",DateTime.UtcNow);var start=Bound(args,"start_utc",all||exact!=null?new DateTime(2000,1,1,0,0,0,DateTimeKind.Utc):end.AddSeconds(-seconds));if(end<start)throw new ArgumentException("Time range is reversed.");
                var rows=new List<Dictionary<string,object>>();var availability=new Dictionary<string,object>();bool enabled=AppSettings.Load().AllowAgent;
                if(source!="hands"){
                    try{var status=McpEntry.Send(new Dictionary<string,object>{{"operation","status"}},300);enabled=(bool)status["agentAccess"];}catch{}
                    if(!enabled)throw new InvalidOperationException("Master Allow agent access is off.");
                }
                if(source!="browser"){
                    var request=new Dictionary<string,object>{{"operation","actions"}};
                    if(exact!=null)request["action_id"]=exact;
                    Dictionary<string,object> response=null;
                    try{response=McpEntry.Send(request,500);}catch{}
                    if(response!=null){
                        if(!(bool)response["ok"])throw new InvalidOperationException((string)response["error"]);
                        foreach(var row in (System.Collections.IEnumerable)response["actions"])rows.Add((Dictionary<string,object>)row);
                        availability["hands"]="live";
                    }else{
                        if(!enabled)throw new InvalidOperationException("Master Allow agent access is off.");
                        using(var cache=new ActionCache(false))rows.AddRange(cache.Read(exact));
                        availability["hands"]="cached; live frame availability not verified";
                    }
                }
                if(source!="hands"){
                    string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dots-net","actions.json");
                    if(File.Exists(file)){
                        var bytes=File.ReadAllBytes(file);if(bytes.Length>1048576)throw new IOException("Browser action cache exceeds 1 MiB.");
                        var data=(Dictionary<string,object>)CaptureApi.Json().DeserializeObject(System.Text.Encoding.UTF8.GetString(bytes));
                        foreach(var item in ((object[])data["records"]).Take(200)){var record=(Dictionary<string,object>)item;var row=(Dictionary<string,object>)record["result"];row["source"]="browser";VisualAvailability(row);rows.Add(row);}availability["browser"]="persistent metadata; image availability checked when requested";
                    }else availability["browser"]="no recorded actions";
                }
                var matching=rows.Where(row=>row.ContainsKey("startedUtc")&&Date(row["startedUtc"])<=end&&Date(row.ContainsKey("completedUtc")?row["completedUtc"]:row["startedUtc"])>=start&&(exact==null||(string)row["action_id"]==exact)).OrderBy(row=>Date(row["startedUtc"])).ThenBy(row=>(string)row["action_id"]).ToArray();
                var selected=matching.Skip(offset).Take(limit).ToArray();
                foreach(var row in selected){var from=Date(row["startedUtc"]).AddMilliseconds(-500);var until=Date(row.ContainsKey("completedUtc")?row["completedUtc"]:row["startedUtc"]).AddMilliseconds(500);if((until-from).TotalSeconds<=300)row["desktop_history"]=new{tool="screen_history",arguments=new{start_utc=from.ToString("o"),end_utc=until.ToString("o"),selection="overview",count=4,max_edge=1280},availability="Only while that range remains in the selected monitor's capture buffer. No images sent by this query."};}
                var next=new Dictionary<string,object>(args);next.Remove("seconds");next.Remove("all");next["start_utc"]=start.ToString("o");next["end_utc"]=end.ToString("o");next["offset"]=offset+selected.Length;
                return Result(new{ok=true,actions=selected,totalMatching=matching.Length,next=offset+selected.Length<matching.Length?(object)new{tool="body_actions",arguments=next}:null,sources=availability,cache=new{handsLimit=200,browserLimit=200,maxMetadataBytesPerSource=1048576,policy="Oldest records evicted. Typed text is not stored. Images have a separate bounded five-minute lifetime and are never embedded automatically. Continuations do not freeze eviction."}});
            }catch(Exception error){return Result(new{ok=false,error=error.GetBaseException().Message},true);}
        }
    }
}
