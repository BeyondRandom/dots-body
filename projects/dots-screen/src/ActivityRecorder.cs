using System;using System.Linq;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;
namespace DotsScreen {
 public sealed class ActivityRecorder:IDisposable {
  readonly CaptureEngine engine;readonly ActivityArchive archive=new ActivityArchive("hands");readonly object gate=new object();readonly Dictionary<string,Dictionary<string,object>> active=new Dictionary<string,Dictionary<string,object>>();readonly Dictionary<string,DateTime> sampled=new Dictionary<string,DateTime>();readonly Queue<Action> queue=new Queue<Action>();bool working;volatile bool disposed;readonly Timer prune;
  public ActivityRecorder(CaptureEngine source){engine=source;ActivityArchive.Recover("hands");ActivityArchive.Recover("flow");engine.FrameCaptured+=Observe;prune=new Timer(_=>{try{ActivityArchive.PruneAll();}catch(Exception e){ActivityArchive.Error=e.Message;}},null,30000,30000);}
  void Enqueue(Action work){lock(gate){if(disposed)return;if(queue.Count>=64){ActivityArchive.Error="Evidence queue full; some evidence omitted.";return;}queue.Enqueue(work);if(working)return;working=true;}Task.Run(()=>{while(true){Action next;lock(gate){if(queue.Count==0||disposed){working=false;return;}next=queue.Dequeue();}try{next();}catch(Exception e){ActivityArchive.Error=e.Message;}}});}
  public void Record(Dictionary<string,object> row){
   var copy=FlowJson.Obj(FlowJson.Copy(row));
   string id=(string)copy["action_id"];
   var before=copy.ContainsKey("completedUtc")?null:engine.Latest();
   lock(gate){
    Dictionary<string,object> previous;
    active.TryGetValue(id,out previous);
    copy["evidence"]=previous!=null&&previous.ContainsKey("evidence")?previous["evidence"]:new List<object>();
    if(before!=null)copy["display_id"]=before.Display;
    else if(previous!=null&&previous.ContainsKey("display_id"))copy["display_id"]=previous["display_id"];
    active[id]=copy;
    if(active.Count>256){string oldest=active.Keys.First();active.Remove(oldest);sampled.Remove(oldest);}
    // Keep start/finish receipts durable and ordered with asynchronous evidence updates.
    archive.Record(copy);
   }
   if(before!=null)Enqueue(()=>AddImage(id,before,"before"));
  }
  void Observe(Frame frame){List<Tuple<string,string>> work=new List<Tuple<string,string>>();lock(gate){foreach(var entry in active.ToArray()){var row=entry.Value;if(row.ContainsKey("display_id")&&(string)row["display_id"]!=frame.Display)continue;DateTime began=DateTimeOffset.Parse((string)row["startedUtc"]).UtcDateTime;DateTime end=row.ContainsKey("completedUtc")?DateTimeOffset.Parse((string)row["completedUtc"]).UtcDateTime:DateTime.MaxValue;if(end!=DateTime.MaxValue&&(DateTime.UtcNow-end).TotalSeconds>6){active.Remove(entry.Key);sampled.Remove(entry.Key);continue;}if(end!=DateTime.MaxValue&&frame.CapturedUtc>end)work.Add(Tuple.Create(entry.Key,"after"));else if(frame.CapturedUtc>=began&&(!sampled.ContainsKey(entry.Key)||(frame.CapturedUtc-sampled[entry.Key]).TotalSeconds>=1)){sampled[entry.Key]=frame.CapturedUtc;work.Add(Tuple.Create(entry.Key,"during"));}}}foreach(var item in work){string id=item.Item1,moment=item.Item2;Enqueue(()=>AddImage(id,frame,moment));}}
  void AddImage(string id,Frame frame,string moment){Dictionary<string,object> row;lock(gate){if(!active.TryGetValue(id,out row))return;var refs=(List<object>)row["evidence"];if(refs.Any(v=>FlowJson.Str(FlowJson.Obj(v),"moment")==moment&&moment!="during"))return;}var image=archive.Image(frame.Jpeg,frame.Id,frame.CapturedUtc,frame.Display,frame.Metadata());lock(gate){if(!active.TryGetValue(id,out row))return;if(image!=null){image["moment"]=moment;image["offset_from_action_start_ms"]=(frame.CapturedUtc-DateTimeOffset.Parse((string)row["startedUtc"]).UtcDateTime).TotalMilliseconds;((List<object>)row["evidence"]).Add(image);}else row["evidence_error"]="Capture evidence unavailable; inspect archive status.";archive.Record(row);if(moment=="after"){active.Remove(id);sampled.Remove(id);}}}
  public void Dispose(){lock(gate){disposed=true;active.Clear();queue.Clear();}engine.FrameCaptured-=Observe;prune.Dispose();}
 }
}
