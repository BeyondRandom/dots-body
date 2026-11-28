using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using DotsScreen;
class AutomationChecks {
 static Dictionary<string,object> D(string json){return CaptureApi.Json().Deserialize<Dictionary<string,object>>(json);}
 static Dictionary<string,object> O(object value){return FlowJson.Obj(FlowJson.Copy(value));}
 static void Check(bool x,string why){if(!x)throw new Exception(why);}
 static void Reject(Action run){bool rejected=false;try{run();}catch(ArgumentException){rejected=true;}Check(rejected,"Invalid request was accepted");}
 static Dictionary<string,object> Poll(AutomationWorkspace w,string id,string expected){for(int i=0;i<300;i++){var run=O(O(w.Request(D("{\"action\":\"status\",\"run_id\":\""+id+"\"}")))["run"]);if((string)run["state"]==expected)return run;if(new[]{"failed","cancelled"}.Contains((string)run["state"])&&expected!=(string)run["state"])throw new Exception(CaptureApi.Json().Serialize(run));Thread.Sleep(10);}throw new Exception("Run did not reach "+expected);}
 [STAThread]static int Main(){string dir=Path.Combine(Path.GetTempPath(),"dots-flow-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);Environment.SetEnvironmentVariable("DOTS_BODY_AUTOMATIONS_PATH",Path.Combine(dir,"automations"));Environment.SetEnvironmentVariable("DOTS_SCREEN_LIBRARY_PATH",Path.Combine(dir,"library.sqlite3"));Environment.SetEnvironmentVariable("DOTS_BODY_SETTINGS_PATH",Path.Combine(dir,"settings.json"));Environment.SetEnvironmentVariable("DOTS_BODY_ACTIVITY_PATH",Path.Combine(dir,"activity"));AppSettings.Persistent=false;
 try{var lib=new FunctionLibrary();var def=D("{\"name\":\"test.pause\",\"parameters\":{\"delay\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":1000}},\"steps\":[{\"action\":\"wait\",\"duration\":{\"$param\":\"delay\"},\"unit\":\"ms\"}]}");lib.Save(def,0,"first");
 var parent=D("{\"name\":\"test.parent\",\"steps\":[{\"action\":\"repeat\",\"count\":3,\"steps\":[{\"action\":\"call\",\"name\":\"test.pause\",\"arguments\":{\"delay\":5}}]}]}");lib.Save(parent,0,"parent");var compiled=new FlowCompiler(lib).Compile(parent,new Dictionary<string,object>());Check(Convert.ToInt32(compiled["step_count"])==3,"Function/repeat expansion");Check(FlowJson.Array(compiled["pinned_functions"]).Count==1,"The same revision was pinned more than once");lib.Save(def,1,"second");Check(Convert.ToInt32(O(FlowJson.Array(compiled["pinned_functions"])[0])["revision"])==1,"Pinned revision changed");Check(Convert.ToInt32(new FunctionLibrary().Get("test.pause")["revision"])==2,"Persistence reload");Reject(()=>lib.Save(def,0,"conflict"));Reject(()=>lib.Delete("test.pause",2));
 var invocationIds=FlowJson.Array(compiled["steps"]).Cast<object>().Select(step=>Convert.ToInt32(FlowJson.Obj(step)["_function_invocation"])).ToArray();
 Check(invocationIds.Distinct().Count()==3,"Repeated steps lost their separate recipe invocations");
 Reject(()=>lib.Delete("TEST.PAUSE",2));
 var cycle=D("{\"name\":\"test.cycle\",\"steps\":[{\"action\":\"call\",\"name\":\"test.cycle\"}]}");Reject(()=>lib.Save(cycle,0,"cycle"));
 Reject(()=>new FlowCompiler(lib).Compile(D("{\"name\":\"bad\",\"steps\":[{\"action\":\"wait\",\"duration\":1,\"unit\":\"ms\"},{\"action\":\"pointer\",\"arguments\":{\"action\":\"click\",\"x\":\"oops\",\"y\":5}}]}"),new Dictionary<string,object>()));
 Check(FlowCompiler.Duration(D("{\"duration\":0.001,\"unit\":\"m\"}"),"duration")==60,"Minute conversion");
 Check(HandsInput.ParseChord("Ctrl+Comma").SequenceEqual(new ushort[]{0x11,0xBC}),"Punctuation shortcut mapping");
 Check(HandsInput.ParseChord("NumpadAdd").Single()==0x6B&&HandsInput.ParseChord("Numpad8").Single()==0x68,"Keypad mapping");
 Check(HandsInput.ParseChord("Shift+F24").SequenceEqual(new ushort[]{0x10,0x87}),"Extended function key mapping");
 Reject(()=>HandsInput.ParseChord("F25"));Reject(()=>HandsInput.ParseChord("Ctrl+Comma+Period"));
 using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine)){
 var w=api.Automations;
 var start=O(w.Request(D("{\"action\":\"start\",\"request_id\":\"idempotent-fixture\",\"definition\":{\"name\":\"small\",\"steps\":[{\"action\":\"wait\",\"duration\":0.02,\"unit\":\"s\"}]}}")));string id=(string)O(start["run"])["run_id"];Poll(w,id,"completed");Check(!api.InputEnabled,"Wait armed Hands");
 var reordered=D("{\"definition\":{\"steps\":[{\"unit\":\"s\",\"duration\":0.02,\"action\":\"wait\"}],\"name\":\"small\"},\"request_id\":\"idempotent-fixture\",\"action\":\"start\"}");
 var replay=O(w.Request(reordered));Check((bool)replay["replayed"]&&(string)O(replay["run"])["run_id"]==id,"Reordered request duplicated or rejected a chain");
 using(var restarted=new AutomationWorkspace(api)){var journalReplay=O(restarted.Request(reordered));Check((bool)journalReplay["replayed"]&&(string)O(journalReplay["run"])["run_id"]==id,"Reordered request lost idempotency across reload");}
 var changed=D("{\"action\":\"start\",\"request_id\":\"idempotent-fixture\",\"definition\":{\"name\":\"small\",\"steps\":[{\"action\":\"wait\",\"duration\":0.03,\"unit\":\"s\"}]}}");Reject(()=>w.Request(changed));
 Check(O(w.Request(D("{\"action\":\"templates\"}"))).ContainsKey("templates"),"Flow templates were unavailable");
 var longRun=O(w.Request(D("{\"action\":\"start\",\"definition\":{\"name\":\"long\",\"steps\":[{\"action\":\"wait\",\"duration\":1,\"unit\":\"m\"}]}}")));id=(string)O(longRun["run"])["run_id"];Poll(w,id,"waiting");api.StopHands("escape");Poll(w,id,"cancelled");Thread.Sleep(50);
 var checkpoint=O(w.Request(D("{\"action\":\"start\",\"definition\":{\"name\":\"inspect\",\"steps\":[{\"action\":\"checkpoint\",\"message\":\"Inspect now\"},{\"action\":\"wait\",\"duration\":1,\"unit\":\"ms\"}]}}")));id=(string)O(checkpoint["run"])["run_id"];var stopped=Poll(w,id,"awaiting_observation");Check(stopped["observation_request"]!=null,"Missing observation request");w.Request(D("{\"action\":\"resume\",\"run_id\":\""+id+"\"}"));Poll(w,id,"completed");
 var input=O(w.Request(D("{\"action\":\"start\",\"definition\":{\"name\":\"input\",\"steps\":[{\"action\":\"pointer\",\"arguments\":{\"action\":\"click\",\"x\":700,\"y\":500}}]}}")));id=(string)O(input["run"])["run_id"];Poll(w,id,"awaiting_observation");Check(!api.InputEnabled,"Input without an inspected frame armed Hands");w.Request(D("{\"action\":\"cancel\",\"run_id\":\""+id+"\"}"));Thread.Sleep(50);
 var all=O(w.Request(D("{\"action\":\"list\",\"limit\":100}")));Check(FlowJson.Array(all["runs"]).Count==4,"Flow list limit100 rejected or incomplete");var ids=new HashSet<string>();var page=O(w.Request(D("{\"action\":\"list\",\"limit\":1}")));while(true){foreach(var item in FlowJson.Array(page["runs"]))Check(ids.Add((string)O(item)["run_id"]),"Duplicate run across pages");if(page["next"]==null)break;var next=O(page["next"]);Check((string)next["tool"]=="body_flow","Wrong flow continuation");page=O(w.Request(O(next["arguments"])));}Check(ids.Count==4&&!api.InputEnabled,"Flow pagination incomplete or armed Hands");Check(FlowJson.Array(O(w.Request(D("{\"action\":\"list\",\"offset\":100}")))["runs"]).Count==0,"Past-end flow offset");Reject(()=>w.Request(D("{\"action\":\"list\",\"limit\":101}")));Reject(()=>w.Request(D("{\"action\":\"list\",\"offset\":-1}")));Reject(()=>w.Request(D("{\"action\":\"status\",\"limit\":1}")));
 FlowCompiler.CheckCondition(D("{\"kind\":\"foreground_changed\"}"));
 Reject(()=>FlowCompiler.CheckCondition(D("{\"kind\":\"foreground_changed\",\"query\":\"explorer\"}")));
 var timed=O(w.Request(D("{\"action\":\"start\",\"definition\":{\"name\":\"wait.repair\",\"steps\":[{\"action\":\"wait_until\",\"timeout\":20,\"condition\":{\"kind\":\"last_result_equals\",\"value\":true}}]}}")));
 id=(string)O(timed["run"])["run_id"];
 var waiting=Poll(w,id,"awaiting_observation");
 Check((int)waiting["step"]==0&&(string)O(waiting["recovery"])["code"]=="condition_timeout"&&waiting["observation_request"]!=null,"Timed-out wait did not retain its pending step");
 Reject(()=>w.Request(D("{\"action\":\"resume\",\"run_id\":\""+id+"\",\"replacement_step\":{\"action\":\"focus\",\"window_id\":\"unrelated\"}}")));
 w.Request(D("{\"action\":\"resume\",\"run_id\":\""+id+"\",\"replacement_step\":{\"action\":\"checkpoint\"}}"));
 Check((int)Poll(w,id,"completed")["step"]==1&&!api.InputEnabled,"Read-only wait recovery performed input");
 var pauseDef=D("{\"action\":\"start\",\"definition\":{\"name\":\"paused\",\"steps\":[{\"action\":\"checkpoint\"},{\"action\":\"wait\",\"duration\":1}]}}");
 var pausedIds=new List<string>();
 for(int i=0;i<30;i++){
  var run=O(O(w.Request(pauseDef))["run"]);
  var pausedId=(string)run["run_id"];
  Poll(w,pausedId,"awaiting_observation");
  pausedIds.Add(pausedId);
 }
 bool limitReached=false;
 try{w.Request(pauseDef);}catch(InvalidOperationException error){limitReached=error.Message.Contains("Paused flow limit");}
 Check(limitReached,"Paused jobs must remain bounded");
 w.Request(D("{\"action\":\"cancel\",\"run_id\":\""+pausedIds[0]+"\"}"));
 var contender=O(O(w.Request(D("{\"action\":\"start\",\"definition\":{\"name\":\"contender\",\"steps\":[{\"action\":\"wait\",\"duration\":3000}]}}")))["run"]);
 var contenderId=(string)contender["run_id"];
 Poll(w,contenderId,"waiting");
 var resume=D("{\"action\":\"resume\",\"run_id\":\""+pausedIds[1]+"\"}");
 bool refused=false;
 try{w.Request(resume);}catch(InvalidOperationException error){refused=error.Message.Contains("Another flow is executing");}
 Check(refused,"Resume must preserve exclusive execution");
 w.Request(D("{\"action\":\"cancel\",\"run_id\":\""+contenderId+"\"}"));
 Poll(w,contenderId,"cancelled");
 w.Request(resume);
 Poll(w,pausedIds[1],"completed");
 Check(!api.InputEnabled,"Read-only scheduling armed Hands");
 }
  var dynamicCall=D("{\"name\":\"runtime\",\"steps\":[{\"action\":\"call\",\"name\":\"test.pause\",\"arguments\":{\"delay\":{\"$result\":\"observed.delay\"}}}]}");
 try{new FlowCompiler(lib).Compile(dynamicCall,new Dictionary<string,object>());}catch(ArgumentException e){if(e.Message.Contains("Wrong type"))throw;}
 Console.WriteLine("PASS: typed functions, references/repeats, pinned revisions, persistence, optimistic edits, cycle/dependency rejection, all-plan validation, ms/s/m, wait cancellation and timeout recovery, observation resume and no auto-arm without evidence.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{try{Directory.Delete(dir,true);}catch{}}}
}
