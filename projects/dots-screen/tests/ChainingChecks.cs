using System;using System.IO;using System.Linq;using System.Threading;using System.Collections.Generic;using DotsScreen;
class ChainingChecks {
 static Dictionary<string,object> D(string s){return CaptureApi.Json().Deserialize<Dictionary<string,object>>(s);}
 static Dictionary<string,object> O(object v){return FlowJson.Obj(FlowJson.Copy(v));}
 static void Check(bool b,string why){if(!b)throw new Exception(why);}
 static Dictionary<string,object> Done(AutomationWorkspace w,string id){for(int i=0;i<300;i++){var run=O(O(w.Request(D("{\"action\":\"status\",\"run_id\":\""+id+"\"}")))["run"]);if((string)run["state"]=="completed"){return run;}Thread.Sleep(10);}throw new Exception("Chain did not finish");}
 [STAThread]static int Main(){string root=Path.Combine(Path.GetTempPath(),"dots-chain-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
 foreach(var pair in new[]{new[]{"DOTS_BODY_AUTOMATIONS_PATH","automations"},new[]{"DOTS_SCREEN_LIBRARY_PATH","library.sqlite3"},new[]{"DOTS_BODY_SETTINGS_PATH","settings.json"},new[]{"DOTS_BODY_ACTIVITY_PATH","activity"}})Environment.SetEnvironmentVariable(pair[0],Path.Combine(root,pair[1]));AppSettings.Persistent=false;
 try{
 Check(ObservationLifetime.Fits(DateTime.UtcNow.AddMinutes(-2),8000),"Two-minute observation rejected");Check(!ObservationLifetime.Fits(DateTime.UtcNow.AddMinutes(-6),0),"Expired observation accepted");Check(!ObservationLifetime.Fits(DateTime.UtcNow.AddSeconds(-299),8000),"Planned duration exceeds observation lifetime");

 var display=System.Windows.Forms.Screen.PrimaryScreen;
 var observed=new Frame(display.Bounds,display.DeviceName,new byte[0],0,DateTime.UtcNow.AddMinutes(-2),DateTime.UtcNow);
 var desktopSpec=D("{\"policy\":\"desktop_activity\",\"region\":{\"x\":"+display.Bounds.X+",\"y\":"+display.Bounds.Y+",\"width\":"+display.Bounds.Width+",\"height\":"+display.Bounds.Height+"}}");
 var desktopPermit=ExecutionPermit.Create(desktopSpec,observed,new WindowCatalog());
 Check(desktopPermit.Window==null&&desktopPermit.PreservesSettlingWait(250)&&desktopPermit.ExpiresUtc>DateTime.UtcNow.AddMinutes(4),"Desktop scope/default lifetime");
 desktopPermit.Budget(new WindowCatalog(),8000);
 bool rejected=false;try{desktopPermit.Point(new System.Drawing.Point(display.Bounds.Right,display.Bounds.Bottom));}catch(InvalidOperationException){rejected=true;}Check(rejected,"Desktop region escaped");
 rejected=false;try{ExecutionPermit.Create(D("{\"policy\":\"desktop_activity\"}"),observed,new WindowCatalog());}catch(ArgumentException){rejected=true;}Check(rejected,"Desktop region requirement");
 desktopPermit.ExpiresUtc=DateTime.UtcNow.AddSeconds(-1);rejected=false;try{desktopPermit.Budget(new WindowCatalog(),0);}catch(InvalidOperationException){rejected=true;}Check(rejected,"Desktop deadline escaped");
 var permit=new ExecutionPermit{Policy="stable_surface",ExpiresUtc=DateTime.UtcNow.AddMinutes(1)};DateTime deadline=permit.ExpiresUtc;Check(permit.PreservesSettlingWait(2000)&&!permit.PreservesSettlingWait(2001),"Settling bound");permit.Policy="live_control";Check(!permit.PreservesSettlingWait(1)&&permit.ExpiresUtc==deadline,"Wait renewed/retained live permit");
 var lib=new FunctionLibrary();var child=D("{\"name\":\"chain.child\",\"steps\":[{\"action\":\"keyboard\",\"arguments\":{\"action\":\"key\",\"chord\":\"Ctrl+A\"}},{\"action\":\"wait\",\"duration\":10},{\"action\":\"keyboard\",\"arguments\":{\"action\":\"text\",\"text\":\"test\"}},{\"action\":\"keyboard\",\"arguments\":{\"action\":\"key\",\"chord\":\"Tab\"}}]}");lib.Save(child,0,"verified fixture definition; not executed");
 var parent=D("{\"name\":\"chain.parent\",\"steps\":[{\"action\":\"call\",\"name\":\"chain.child\",\"revision\":1},{\"action\":\"call\",\"name\":\"chain.child\",\"revision\":1},{\"action\":\"checkpoint\"}]}");var plan=new FlowCompiler(lib).Compile(parent,new Dictionary<string,object>());var batching=O(plan["batching"]);Check(Convert.ToInt32(FlowJson.Array(batching["planned_action_counts"])[0])==6,"Nested action counts include waits/checkpoints or lose children");
 string id;
 const string requestId="chaining-test-reviewed";
 using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine)){
 string referenceId;
 using(var bitmap=new System.Drawing.Bitmap(120,100))
 using(var png=new MemoryStream()){
  bitmap.Save(png,System.Drawing.Imaging.ImageFormat.Png);
  var pin=D("{\"action\":\"pin\",\"label\":\"Fixture reference\"}");
  pin["image_base64"]=Convert.ToBase64String(png.ToArray());
  referenceId=(string)O(O(api.Library.ReferenceRequest(pin))["reference"])["reference_id"];
  Check((string)O(O(api.Library.ReferenceRequest(pin))["reference"])["reference_id"]==referenceId,"Repeat pin produced a duplicate");
  var view=O(api.Library.ReferenceRequest(new Dictionary<string,object>{{"action","view"},{"reference_id",referenceId}}));
  Check(Convert.FromBase64String((string)view["image"])[0]==255,"Reference is missing a JPEG preview");
 }
 var w=api.Automations;var start=O(w.Request(D("{\"action\":\"start\",\"request_id\":\""+requestId+"\",\"definition\":{\"name\":\"finish\",\"steps\":[{\"action\":\"wait\",\"duration\":1},{\"action\":\"branch\",\"condition\":{\"kind\":\"last_result_equals\",\"value\":null},\"then\":[{\"action\":\"checkpoint\",\"message\":\"Inspect result\"}],\"else\":[{\"action\":\"wait\",\"duration\":100}]}]}}")));id=(string)O(start["run"])["run_id"];var run=Done(w,id);Check(run["observation_request"]!=null&&run["review_prompt"]!=null,"Missing final evidence/review request");Check(!api.InputEnabled,"Chain auto-armed input");
 var reviewed=O(O(w.Request(D("{\"action\":\"review\",\"run_id\":\""+id+"\",\"verdict\":\"needs_fix\",\"note\":\"Fixture mismatch; revisit\"}")))["run"]);
 Check((string)reviewed["state"]=="completed"&&(string)reviewed["visual_review"]=="needs_fix"&&reviewed["pending_input_outcome"]==null,"Visual review changed execution outcome");
 Check(FlowJson.Array(O(w.Request(D("{\"action\":\"list\",\"review_filter\":\"needs_fix\"}")))["runs"]).Count==1,"Review filter");
 var next=O(w.Request(D("{\"action\":\"start\",\"reference_id\":\""+referenceId+"\",\"definition\":{\"name\":\"next\",\"steps\":[{\"action\":\"wait\",\"duration\":1}]}}")));
 Check((string)Done(w,(string)O(next["run"])["run_id"])["reference_id"]==referenceId,"Flow lost its pinned reference");
 Check(FlowJson.Array(O(w.Request(D("{\"action\":\"list\",\"review_filter\":\"needs_attention\"}")))["runs"]).Count==2,"Unreviewed run missing");
 var pending=O(w.Request(D("{\"action\":\"start\",\"definition\":{\"name\":\"paused\",\"steps\":[{\"action\":\"checkpoint\"},{\"action\":\"wait\",\"duration\":1}]}}")));
 Check(FlowJson.Array(O(w.Request(D("{\"action\":\"list\",\"review_filter\":\"needs_attention\"}")))["runs"]).Count==2,"Unfinished run in review queue");
 string pausedId=(string)O(pending["run"])["run_id"];
 for(int i=0;i<300;i++){
  if((string)O(O(w.Request(D("{\"action\":\"status\",\"run_id\":\""+pausedId+"\"}")))["run"])["state"]=="awaiting_observation")break;
  Thread.Sleep(10);
 }
 api.InputEnabled=true;
 w.Request(D("{\"action\":\"cancel\",\"run_id\":\""+id+"\"}"));
 Check(api.InputEnabled,"Cancel on a finished run disarmed Hands");
 var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
 var live=(System.Collections.IDictionary)typeof(AutomationWorkspace).GetField("jobs",flags).GetValue(w);
 var paused=live[pausedId];
 paused.GetType().GetField("Started").SetValue(paused,DateTime.UtcNow.AddMinutes(-31));
 api.InputEnabled=false;

 for(int i=0;i<31;i++){
 var recent=O(w.Request(D("{\"action\":\"start\",\"definition\":{\"name\":\"retention\",\"steps\":[{\"action\":\"wait\",\"duration\":1}]}}")));
 Done(w,(string)O(recent["run"])["run_id"]);
 }

 var blocked=O(w.Request(D("{\"action\":\"start\",\"definition\":{\"name\":\"missing frame\",\"steps\":[{\"action\":\"keyboard\",\"arguments\":{\"action\":\"key\",\"chord\":\"Tab\"}}]}}")));
 string blockedId=(string)O(blocked["run"])["run_id"];
 Dictionary<string,object> stopped=null;
 for(int i=0;i<300;i++){
  stopped=O(O(w.Request(D("{\"action\":\"status\",\"run_id\":\""+blockedId+"\"}")))["run"]);
  if((string)stopped["state"]=="awaiting_observation")break;
  Thread.Sleep(10);
 }
 Check(stopped!=null&&(string)stopped["pending_input_outcome"]=="rejected_before_input"&&(string)stopped["visual_review"]=="unreviewed","Missing distinct rejection and visual outcomes");
 Check(!api.InputEnabled&&stopped["observation_request"]!=null,"Pre-input recovery needs fresh evidence without arming Hands");
 var timeline=O(ActivityArchive.Query(D("{\"action\":\"timeline\",\"run_id\":\""+blockedId+"\"}")));
 var recovery=O(FlowJson.Array(timeline["chain_recoveries"])[0]);
 Check((string)recovery["code"]=="observation_expired"&&(string)recovery["pending_input_outcome"]=="rejected_before_input","Timeline lost the recovery receipt");

 }
 using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine)){var w=api.Automations;
 var recovered=O(w.Request(D("{\"action\":\"status\",\"request_id\":\""+requestId+"\"}")));
 Check((bool)recovered["found"]&&(string)O(recovered["run"])["run_id"]==id,"Status lost the request ID after restart");
 var response=O(w.Request(D("{\"action\":\"review\",\"run_id\":\""+id+"\",\"verdict\":\"good\",\"note\":\"Rechecked fixture\"}")));var run=O(response["run"]);Check(FlowJson.Array(run["reviews"]).Count==2,"Review history lost after reload");Check(FlowJson.Array(O(w.Request(D("{\"action\":\"list\",\"review_filter\":\"good\"}")))["runs"]).Count==1,"Archived review filter");}
 Console.WriteLine("PASS: nested planned action counts; bounded wait policy; final checkpoint releases runner with evidence/review prompt; review filtering/history/restart; expired checkpoint releases runner; cancelling a finished run preserves Hands; no desktop input submitted.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
