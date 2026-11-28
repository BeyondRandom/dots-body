using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Diagnostics;using System.Threading;using DotsScreen;
class WatcherChecks {
 static Dictionary<string,object> O(object v){return FlowJson.Obj(FlowJson.Copy(v));}
 static void Check(bool b,string why){if(!b)throw new Exception(why);}
 static void Reject(Action f){bool failed=false;try{f();}catch(ArgumentException){failed=true;}Check(failed,"Invalid watcher request accepted");}
 static Dictionary<string,object> Row(string action,int index,string source="hands",string context="window"){return new Dictionary<string,object>{{"action_id","a"+index},{"source",source},{"action",action},{"startedUtc",DateTime.UtcNow.AddMinutes(-10).AddMilliseconds(index*100).ToString("o")},{"completedUtc",DateTime.UtcNow.AddMinutes(-10).AddMilliseconds(index*100+20).ToString("o")},{"state","submitted"},{"activity_session_id","session"},{source=="hands"?"window_id":"tab_id",context},{"details",new Dictionary<string,object>{{"x",100},{"y",200}}}};}
 static object Request(ActionPatternWatcher w,FunctionLibrary l,string action,params object[] pairs){var d=new Dictionary<string,object>{{"action",action}};for(int i=0;i<pairs.Length;i+=2)d[(string)pairs[i]]=pairs[i+1];return w.Request(d,l);}
 static int Main(){string root=Path.Combine(Path.GetTempPath(),"dots-watcher-"+Guid.NewGuid().ToString("N"));Environment.SetEnvironmentVariable("DOTS_BODY_ACTIVITY_PATH",Path.Combine(root,"activity"));Environment.SetEnvironmentVariable("DOTS_BODY_AUTOMATIONS_PATH",Path.Combine(root,"functions"));Environment.SetEnvironmentVariable("DOTS_SCREEN_LIBRARY_PATH",Path.Combine(root,"library.sqlite3"));Environment.SetEnvironmentVariable("DOTS_BODY_SETTINGS_PATH",Path.Combine(root,"settings.json"));AppSettings.Persistent=false;
 try{
  var rows=new List<Dictionary<string,object>>();for(int i=0;i<4;i++){rows.Add(Row("click",i*3));var key=Row("key",i*3+1);OmitSecret(key);rows.Add(key);var text=Row("text",i*3+2);text["text"]="PRIVATE_STRING_NEVER_COPY";rows.Add(text);}var found=ActionPatternWatcher.Analyze(rows);Check(found.Length>0,"Direct repeats not detected");var candidate=found.Select(O).First(c=>Convert.ToInt32(c["occurrences"])==4);Check((string)candidate["kind"]=="direct_sequence","Wrong direct classification");Check(!CaptureApi.Json().Serialize(found).Contains("PRIVATE_STRING_NEVER_COPY"),"Text leaked");Check(Convert.ToDouble(candidate["observed_input_ms"])<1000,"Idle time counted as input");
  Check(ActionPatternWatcher.Analyze(Enumerable.Range(0,50).Select(i=>Row("click",i))).Length==0,"Repeated identical primitives spammed watcher");
  var split=rows.Select(r=>O(r)).ToArray();for(int i=0;i<split.Length;i++)split[i]["activity_session_id"]="s"+i;Check(ActionPatternWatcher.Analyze(split).Length==0,"Cross-session sequence joined");
  for(int i=0;i<split.Length;i++)split[i]["activity_session_id"]="session";for(int i=1;i<split.Length;i+=3)split[i]["state"]="failed_or_uncertain";foreach(var value in ActionPatternWatcher.Analyze(split)){var c=O(value);foreach(var example in FlowJson.Array(c["examples"])){var ids=FlowJson.Array(O(example)["action_ids"]).Cast<string>().Select(id=>Int32.Parse(id.Substring(1))).ToArray();Check(!split.Where((r,i)=>i>=ids.Min()&&i<=ids.Max()).Any(r=>(string)r["state"]=="failed_or_uncertain"),"Failure boundary ignored");}}
  var children=rows.Select(r=>O(r)).ToArray();foreach(var child in children)child["parent_action_id"]="parent";Check(ActionPatternWatcher.Analyze(children).Length==0,"Sequence children double counted");
  var internalRows=rows.Select(r=>O(r)).ToArray();foreach(var row in internalRows){row["function_name"]="existing.setup";row["function_revision"]=1;row["run_id"]="same-run";}Check(ActionPatternWatcher.Analyze(internalRows).Length==0,"Already automated function internals suggested");
  var composed=rows.Select(r=>O(r)).ToArray();for(int i=0;i<composed.Length;i++){if(i%3!=1){composed[i]["function_name"]=i%3==0?"existing.setup":"existing.draw";composed[i]["function_revision"]=1;composed[i]["run_id"]="run"+i;}}Check(ActionPatternWatcher.Analyze(composed).Select(O).Any(c=>(string)c["kind"]=="composition_gap"),"Nested composition gap missed");
  var repeatedCalls=new List<Dictionary<string,object>>();
  for(int i=0;i<4;i++){
   for(int j=0;j<2;j++){
    var called=Row("click",i*3+j);called["function_name"]="nested.prepare";called["function_revision"]=1;
    called["function_invocation"]=i*2+j+1;called["run_id"]="one-chain";repeatedCalls.Add(called);
   }
   var direct=Row("key",i*3+2);OmitSecret(direct);repeatedCalls.Add(direct);
  }
  Check(ActionPatternWatcher.Analyze(repeatedCalls).Select(O).Any(c=>FlowJson.Array(c["steps"]).Cast<object>().Count(step=>Equals(step,"call nested.prepare@1"))==2),"Distinct recipe calls in one chain were merged.");
  var browser=rows.Select(r=>O(r)).ToArray();foreach(var row in browser){row["source"]="browser";row["tab_id"]="test-tab";FlowJson.Obj(row["details"])["ref"]=Guid.NewGuid().ToString();}Check(ActionPatternWatcher.Analyze(browser).Select(O).All(c=>(string)c["match"]=="similar_action_shape"),"Browser ephemeral refs treated as exact target");
  var perf=Enumerable.Range(0,4000).Select(i=>Row(i%3==0?"click":i%3==1?"key":"text",i)).ToArray();var clock=Stopwatch.StartNew();var large=ActionPatternWatcher.Analyze(perf);Check(clock.Elapsed.TotalSeconds<5&&large.Length<=40,"Analysis not bounded/fast enough");Console.WriteLine("4000-record analysis ms: "+clock.ElapsedMilliseconds);
  var archive=new ActivityArchive("hands");foreach(var row in rows)archive.Record(row);var library=new FunctionLibrary();string reviewedId=null;using(var watcher=new ActionPatternWatcher()){watcher.Scan();var list=O(Request(watcher,library,"list","limit",1));Check(Convert.ToInt32(list["total"])>0,"Archive scan missed repeats");string id=(string)O(FlowJson.Array(list["opportunities"])[0])["id"];var settings=CaptureApi.Json().Serialize(O(Request(watcher,library,"status"))["watcher"]);Reject(()=>Request(watcher,library,"configure","enabled",false,"min_repetitions",1));Check(CaptureApi.Json().Serialize(O(Request(watcher,library,"status"))["watcher"])==settings,"Invalid configure was non-atomic");Reject(()=>Request(watcher,library,"resolve","id",id,"function_name","missing","revision",1));reviewedId=id;Request(watcher,library,"dismiss","id",id,"note","Reviewed: unrelated targets");Request(watcher,library,"configure","enabled",false,"interval_seconds",60);Check(new FileInfo(Path.Combine(ActivitySettings.Root,"watcher.json")).Length<=1048576,"State cap exceeded");}
  using(var restored=new ActionPatternWatcher()){Check(!(bool)O(O(Request(restored,library,"status"))["watcher"])["enabled"],"Configuration did not persist");Check(!FlowJson.Array(O(Request(restored,library,"list","limit",40))["opportunities"]).Cast<object>().Select(O).Any(c=>(string)c["id"]==reviewedId),"Dismissal did not persist");library.Save(new Dictionary<string,object>{{"name","qa.optimized"},{"steps",new object[]{new{action="wait",duration=1,unit="ms"}}}},0,"metadata test");Request(restored,library,"resolve","id",reviewedId,"function_name","qa.optimized","revision",1);Request(restored,library,"configure","enabled",true);}
  // Background scan starts without enabling capture, Hands or Net.
  File.Delete(Path.Combine(ActivitySettings.Root,"watcher.json"));using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine)){api.AutomationWatcher.Start();for(int i=0;i<80;i++){if(O(O(api.AutomationWatcher.Request(new Dictionary<string,object>{{"action","status"}},library))["watcher"])["scanned_utc"]!=null)break;Thread.Sleep(100);}Check(O(api.AutomationWatcher.Summary())["scanned_utc"]!=null,"Background watcher did not scan");Check(!engine.Running&&!api.InputEnabled,"Watcher activated capture/input");}
  using(var watcher=new ActionPatternWatcher()){
   watcher.Scan();object last=O(watcher.Summary())["scanned_utc"];
   watcher.ScanIfNeeded();Check(Equals(O(watcher.Summary())["scanned_utc"],last),"An idle check rescanned an unchanged archive.");
   archive.Record(Row("click",91));
   for(int i=0;i<40&&Equals(O(watcher.Summary())["scanned_utc"],last);i++){Thread.Sleep(25);watcher.ScanIfNeeded();}
   Check(!Equals(O(watcher.Summary())["scanned_utc"],last),"An atomic archive rewrite did not trigger analysis.");
   Request(watcher,library,"configure","lookback_seconds",60);
   var expiring=Row("click",92);DateTime stamp=DateTime.UtcNow.AddSeconds(-59);
   expiring["startedUtc"]=stamp.ToString("o");expiring["completedUtc"]=stamp.AddMilliseconds(20).ToString("o");archive.Record(expiring);
   Thread.Sleep(100);watcher.Scan();last=O(watcher.Summary())["scanned_utc"];
   Thread.Sleep(1050);watcher.ScanIfNeeded();
   Check(!Equals(O(watcher.Summary())["scanned_utc"],last),"The sliding lookback failed to refresh when a record aged out.");
  }
  Console.WriteLine("PASS: repeated direct/browser patterns, composition gaps, redaction, overlap suppression, function/child deduplication, failure/session boundaries, bounded scans/cache, persistent review/configuration and no input activation.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{if(Directory.Exists(root))Directory.Delete(root,true);}}
 static void OmitSecret(Dictionary<string,object> r){FlowJson.Obj(r["details"])["chord"]="Ctrl+A";}
}
