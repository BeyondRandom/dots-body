using System;using System.IO;using System.Linq;using System.Collections;using System.Collections.Generic;using System.Drawing;using System.Drawing.Imaging;using DotsScreen;
class ActivityChecks {
 static Dictionary<string,object>D(string s){return CaptureApi.Json().Deserialize<Dictionary<string,object>>(s);}static Dictionary<string,object>O(object v){return FlowJson.Obj(FlowJson.Copy(v));}static void Check(bool b,string why){if(!b)throw new Exception(why);}static void Reject(Action f){bool failed=false;try{f();}catch(ArgumentException){failed=true;}Check(failed,"Invalid change accepted");}
 static Dictionary<string,object>Row(string id,string kind,DateTime start,DateTime end){return new Dictionary<string,object>{{"action_id",id},{"action",kind},{"startedUtc",start.ToString("o")},{"completedUtc",end.ToString("o")},{"state","submitted"}};}
 static void Pages(string action,DateTime start){var request=new Dictionary<string,object>{{"operation","activity"},{"action",action},{"start_utc",start.ToString("o")},{"end_utc",start.AddMinutes(2).ToString("o")},{"limit",1}};string field=action=="summary"?"chunks":"actions";int seen=0,total=-1,pages=0;while(true){var page=O(ActivityArchive.Query(request));int count=FlowJson.Array(page[field]).Count;seen+=count;if(total<0)total=Convert.ToInt32(page["total"]);if(page["next"]==null)break;var next=O(page["next"]);Check((string)next["tool"]=="body_activity","Wrong continuation tool");request=O(next["arguments"]);Check(!request.ContainsKey("operation"),"Internal operation leaked into public continuation");Check(Convert.ToInt32(request["offset"])==seen,"Continuation skipped or duplicated records");Check(++pages<20,"Pagination did not terminate");}Check(seen==total&&pages>0,"Incomplete pagination");}

 static void Rotation(DateTime time){
  DateTime start=time.AddMinutes(-10);
  var archive=new ActivityArchive("browser");
  var row=Row("concurrent","click",start,start.AddSeconds(1));
  row["state"]="in_progress";
  archive.Record(row);
  string path=Path.Combine(ActivitySettings.Root,"browser","records",ActivityArchive.Chunk(start)+".json");
  using(var snapshot=FlowJson.OpenSnapshot(path)){
   row["state"]="submitted";
   archive.Record(row);
   var current=O(ActivityArchive.Query(D("{\"action\":\"details\",\"source\":\"browser\",\"action_id\":\"concurrent\"}")));
   Check(Equals(O(FlowJson.Array(current["actions"])[0])["state"],"submitted"),"An open archive reader blocked the writer's replacement.");
   Check(snapshot.ReadToEnd().Contains("in_progress"),"Open reader lost its original archive snapshot.");
  }
  var rows=new List<Dictionary<string,object>>();
  for(int i=0;i<7;i++){
   var item=Row("rotation-"+i,"click",start.AddSeconds(1+i),start.AddSeconds(2+i));
   item["payload"]=new string('\u00e9',270000);
   rows.Add(item);
  }
  archive.RecordBatch(rows);
  var newest=FlowJson.Array(CaptureApi.Json().DeserializeObject(FlowJson.ReadText(path))).Cast<object>().Select(FlowJson.Obj).ToArray();
  Check(new FileInfo(path).Length<=1800000&&newest.Length==3,"Rotation did not enforce the UTF-8 byte ceiling.");
  Check(Equals(newest.First()["action_id"],"rotation-4")&&Equals(newest.Last()["action_id"],"rotation-6"),"Rotation discarded the wrong records.");
 }

 static void Timeline(DateTime time,byte[] jpeg){
  var archive=new ActivityArchive("hands");
  var run="timeline-example";
  var first=archive.Image(jpeg,"timeline-first",time.AddSeconds(2),"display");
  var last=archive.Image(jpeg,"timeline-last",time.AddSeconds(37),"display");
  first["moment"]="before";
  last["moment"]="after";
  var stroke=Row("timeline-stroke","stroke",time.AddSeconds(3),time.AddSeconds(36));
  stroke["evidence"]=new[]{first,last};
  stroke["run_id"]=run;
  stroke["function_name"]="timeline.recipe";
  stroke["function_revision"]=4;
  archive.Record(stroke);
  var receipt=Row("timeline-review","flow_review",time.AddSeconds(38),time.AddSeconds(38));
  receipt["record_kind"]="flow_receipt";
  receipt["run_id"]=run;
  receipt["name"]="Review fixture";
  receipt["review_verdict"]="good";
  receipt["review_note"]="Visible change";
  new ActivityArchive("flow").Record(receipt);

  var request=new Dictionary<string,object>{{"action","timeline"},{"source","hands"},{"run_id",run},{"image_count",2}};
  var result=O(ActivityArchive.Query(request));
  Check((bool)result["historical"]&&!result.ContainsKey("image"),"Timeline metadata included live evidence or an unsolicited sheet");
  Check(Convert.ToInt32(result["logged_action_count"])==1,"Timeline included another run or an internal receipt");
  Check(Convert.ToInt32(O(FlowJson.Array(result["recipe_tags"])[0])["revision"])==4,"Recipe revision was lost");
  Check((string)O(FlowJson.Array(result["chains"])[0])["review_note"]=="Visible change","Run review was lost");
  var frames=FlowJson.Array(result["frames"]).Cast<object>().Select(O).ToArray();
  Check(frames.Length==2&&Equals(frames[0]["evidence_id"],first["evidence_id"])&&Equals(frames[1]["evidence_id"],last["evidence_id"]),"Timeline frames were not chronological");
  var link=O(FlowJson.Array(frames[1]["action_links"])[0]);
  Check((string)link["action_id"]=="timeline-stroke"&&(string)link["moment"]=="after","Frame lost its exact action link");
  var view=O(ActivityArchive.Query(O(O(frames[1]["view"])["arguments"])));
  Check((bool)view["historical"]&&!view.ContainsKey("view_id"),"Timeline exact image became a live view");
  var sheet=O(ActivityArchive.Query(O(O(result["contact_sheet_request"])["arguments"])));
  using(var imageStream=new MemoryStream(Convert.FromBase64String((string)sheet["image"])))
  using(var bitmap=new Bitmap(imageStream))Check(bitmap.Width==1536,"Timeline contact sheet could not be decoded");
  request["start_utc"]=time.AddSeconds(4).ToString("o");
  request["end_utc"]=time.AddSeconds(10).ToString("o");
  request["include_image"]=true;
  result=O(ActivityArchive.Query(request));
  Check(Convert.ToInt32(result["logged_action_count"])==1&&Convert.ToInt32(result["available_images"])==0&&!result.ContainsKey("image"),"Timeline used an image outside the requested window");
  Reject(()=>ActivityArchive.Query(D("{\"action\":\"timeline\"}")));
 }
 static int Main(){string dir=Path.Combine(Path.GetTempPath(),"dots-activity-"+Guid.NewGuid().ToString("N"));Environment.SetEnvironmentVariable("DOTS_BODY_ACTIVITY_PATH",Path.Combine(dir,"activity"));Environment.SetEnvironmentVariable("DOTS_BODY_AUTOMATIONS_PATH",Path.Combine(dir,"functions"));Directory.CreateDirectory(dir);try{
 var time=DateTime.UtcNow.AddMinutes(-5);time=new DateTime(time.Year,time.Month,time.Day,time.Hour,time.Minute,0,DateTimeKind.Utc);var archive=new ActivityArchive("hands");var parent=Row("batch","sequence",time.AddSeconds(1),time.AddSeconds(2));parent["details"]=D("{\"submitted_steps\":[{\"action\":\"stroke\",\"points\":[{\"x\":1,\"y\":2},{\"x\":3,\"y\":4}]}]}");archive.Record(parent);var transitions=new List<Dictionary<string,object>>();for(int i=0;i<6;i++){var step=Row("step"+i,"stroke",time.AddSeconds(1+i*.1),time.AddSeconds(1.1+i*.1));step["parent_action_id"]="batch";step["record_kind"]="step";var started=O(step);started.Remove("completedUtc");started["state"]="in_progress";transitions.Add(started);transitions.Add(step);}foreach(var transition in transitions)archive.Record(transition);var waitRow=Row("wait","wait",time.AddSeconds(20),time.AddSeconds(70));waitRow["record_kind"]="flow_wait";new ActivityArchive("flow").Record(waitRow);
 var summary=O(ActivityArchive.Query(new Dictionary<string,object>{{"action","summary"},{"start_utc",time.ToString("o")},{"end_utc",time.AddMinutes(2).ToString("o")}}));var chunks=FlowJson.Array(summary["chunks"]).Cast<object>().Select(O).ToArray();Check(Convert.ToInt32(chunks[0]["input_steps"])==6&&Convert.ToInt32(chunks[0]["tool_calls"])==1,"Sequence count versus calls");Check(Convert.ToDouble(chunks[0]["explicit_wait_ms"])==10000&&Convert.ToDouble(chunks[1]["explicit_wait_ms"])==30000&&Convert.ToDouble(chunks[2]["explicit_wait_ms"])==10000,"Wait overlap across chunks");Check((string)chunks.Last()["kind"]=="idle","Empty chunk collapse");var exact=O(ActivityArchive.Query(D("{\"action\":\"details\",\"action_id\":\"batch\"}")));Check(Convert.ToInt32(exact["total"])==1,"Exact ID older than default interval missing");Check(O(FlowJson.Array(exact["actions"])[0]).ContainsKey("details"),"Submitted paths missing");
 Pages("summary",time);Pages("details",time);
 Rotation(time);
 byte[] jpeg;using(var bmp=new Bitmap(40,40))using(var stream=new MemoryStream()){using(var g=Graphics.FromImage(bmp))g.Clear(Color.Pink);bmp.Save(stream,ImageFormat.Jpeg);jpeg=stream.ToArray();}var evidence=archive.Image(jpeg,"frame123",time,"test display");Check(evidence!=null,"Evidence missing");var image=O(ActivityArchive.Query(new Dictionary<string,object>{{"action","image"},{"evidence_id",evidence["evidence_id"]}}));Check((bool)image["historical"]&&!image.ContainsKey("frame_id"),"Archive image became live input");
 Timeline(time,jpeg);
 var lib=new FunctionLibrary();int packaged=Convert.ToInt32(O(lib.Status())["function_count"]);var def=D("{\"name\":\"saved.path\",\"steps\":[{\"action\":\"wait\",\"duration\":1,\"unit\":\"ms\"}]}");for(int i=0;i<55;i++)lib.Save(def,i,"revision");for(int i=0;i<105;i++){var d=O(def);d["name"]="function"+i;lib.Save(d,0,"");}Check(Convert.ToInt32(lib.Get("saved.path")["revision"])==55,"Revision ceiling remains");Check(Convert.ToInt32(O(lib.Status())["function_count"])==106+packaged,"Function ceiling remains");Check(FlowJson.Array(FlowJson.Copy(lib.List("",100,100))).Count==6+packaged,"Library pagination");Reject(()=>lib.Save(def,0,"conflict"));
 var retained=O(ActivityArchive.Query(new Dictionary<string,object>{{"action","retain"},{"evidence_id",evidence["evidence_id"]},{"function_name","saved.path"}}));Check(File.Exists((string)retained["path"]),"Retained evidence absent");var before=CaptureApi.Json().Serialize(ActivitySettings.Load());Reject(()=>ActivitySettings.Configure(D("{\"action\":\"update\",\"image_cache_mib\":0,\"metadata_cache_mib\":0}")));Check(CaptureApi.Json().Serialize(ActivitySettings.Load())==before,"Settings non-atomic");ActivitySettings.Configure(D("{\"action\":\"update\",\"image_cache_mib\":0}"));Check(File.Exists((string)retained["path"]),"Cache eviction deleted retained evidence");var kept=O(ActivityArchive.Query(new Dictionary<string,object>{{"action","retained_image"},{"evidence_id",evidence["evidence_id"]},{"function_name","saved.path"},{"revision",55}}));Check((bool)kept["historical"],"Retained evidence cannot be viewed after eviction");Reject(()=>ActivityArchive.Query(new Dictionary<string,object>{{"action","image"},{"evidence_id",evidence["evidence_id"]}}));Check(Convert.ToInt32(lib.Get("saved.path")["revision"])==55,"Cache evicted functions");
 ActivitySettings.Configure(D("{\"action\":\"update\",\"metadata_cache_mib\":8}"));for(int i=0;i<30;i++){var large=Row("large"+i,"move",DateTime.UtcNow.AddMinutes(-i),DateTime.UtcNow.AddMinutes(-i).AddSeconds(1));large["payload"]=new string('x',200000);archive.Record(large);}Check(Convert.ToInt64(O(ActivityArchive.Storage())["metadata_bytes"])<=8*1048576L,"Metadata byte quota exceeded");var ancient=Row("ancient","click",DateTime.UtcNow.AddDays(-9),DateTime.UtcNow.AddDays(-9).AddSeconds(1));archive.Record(ancient);Check(Convert.ToInt32(O(ActivityArchive.Query(D("{\"action\":\"details\",\"action_id\":\"ancient\"}")))["total"])==0,"Metadata age quota exceeded");
 File.WriteAllText(Path.Combine(ActivitySettings.Root,"settings.json"),"{\"metadata_cache_mib\":0}");Check(ActivitySettings.Load().metadata_cache_mib==128,"Corrupt config disabled safe quota");
 Console.WriteLine("PASS: 30s summaries, sequence step/call distinction, wait overlap, empty collapse, exact history, activity timeline, paths, historical images, function/revision ceiling removal, pagination, atomic settings and independent retained evidence.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}}
}
