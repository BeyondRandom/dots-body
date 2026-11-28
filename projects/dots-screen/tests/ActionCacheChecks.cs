using System;
using System.IO;
using System.Collections.Generic;
using DotsScreen;
class ActionCacheChecks {
    static Dictionary<string,object> Data(object result){var wrapper=(Dictionary<string,object>)CaptureApi.Json().DeserializeObject(CaptureApi.Json().Serialize(result));if((bool)wrapper["isError"])throw new Exception(CaptureApi.Json().Serialize(result));var content=(object[])wrapper["content"];return CaptureApi.Json().Deserialize<Dictionary<string,object>>((string)((Dictionary<string,object>)content[0])["text"]);}
    static void Main(string[] args){
        string file=Path.GetFullPath(args[0]);Environment.SetEnvironmentVariable("DOTS_BODY_ACTIONS_PATH",file);Dictionary<string,object> last=null;string first;
        using(var cache=new ActionCache()){
            first=(string)cache.Begin("click","window","frame")["action_id"];
            for(int i=0;i<215;i++){last=cache.Begin("text","window","frame",17);cache.Finish(last,"submitted");}
            if(cache.Read().Length!=200||Array.Exists(cache.Read(),row=>(string)row["action_id"]==first))throw new Exception("Cache did not evict oldest records");
            cache.Begin("drag","window","frame");
        }
        using(var cache=new ActionCache())if(!Array.Exists(cache.Read(),row=>(string)row["state"]=="interrupted_unknown"))throw new Exception("Interrupted action was not recovered conservatively");
        var page=Data(BodyActions.Query(new Dictionary<string,object>{{"source","hands"},{"all",true},{"limit",100}}));
        if(Convert.ToInt32(page["totalMatching"])!=200||page["next"]==null)throw new Exception("Bounded full-cache pagination failed");
        var exact=Data(BodyActions.Query(new Dictionary<string,object>{{"source","hands"},{"action_id",last["action_id"]}}));
        var rows=(System.Collections.IEnumerable)exact["actions"];bool found=false;foreach(Dictionary<string,object> row in rows){found=true;if(!row.ContainsKey("desktop_history")||!row.ContainsKey("startedUtc")||!row.ContainsKey("completedUtc")||row.ContainsKey("text"))throw new Exception("Timestamp/visual correlation or text exclusion failed");}
        if(!found)throw new Exception("Exact action lookup failed");
        if(new FileInfo(file).Length>1048576)throw new Exception("Metadata database exceeded its cap");
        Console.WriteLine("PASS: native cache eviction, restart recovery, exact query, chronological pagination, timestamps, visual timeframe links, typed-text exclusion and 1MiB bound.");
    }
}
