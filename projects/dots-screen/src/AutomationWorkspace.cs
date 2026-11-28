using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
namespace DotsScreen {
 public sealed class AutomationWorkspace:IDisposable {
  sealed class Job {
   public string ReviewVerdict="unreviewed",ReviewNote,ReviewUtc;public readonly List<object> Reviews=new List<object>();
   public string ActivityWaitId,ActivityWaitStarted;public ExecutionPermit Permit;public string RecoveryCode;public readonly object Gate=new object();public string RequestId,RequestHash;public string BrowserTab,ReferenceId;public string Id,Name,State="running",FrameId,ViewId,Message,LastCompletion,LastDisplay;public int Index,BrowserAttempt;public DateTime Started=DateTime.UtcNow;public volatile bool Cancelled;public bool Executing;public string CancelReason;
   public Dictionary<string,string> DisplayFrames;public Dictionary<string,object>[] Steps;public object Pinned,Batching,LastResult,PendingObservation;public readonly List<object> Events=new List<object>();public readonly Dictionary<string,object> Results=new Dictionary<string,object>();public readonly ManualResetEvent Cancel=new ManualResetEvent(false);
   public IntPtr ForegroundBeforeInput;
   public string ReadyWindowId;
   public string CheckpointFrameId;
   public string DirectorSessionId,DirectorSettleStatus;
   public Frame DirectorBoundary;
   public long HandsStopVersion;
   public DateTime PausedUtc;
   public int? PartialSequenceSteps;
   public object TargetCheck;
   public string BoundaryEventName;
   public EventWaitHandle BoundaryEvent;

   public void ClearBoundaryEvent() {
    if(BoundaryEvent!=null)BoundaryEvent.Dispose();
    BoundaryEvent=null;
    BoundaryEventName=null;
   }
   public void ResetBoundaryEvent() {
    ClearBoundaryEvent();
    try {
     string name=@"Global\DotsScreen.FlowBoundary."+Guid.NewGuid().ToString("N");
     var security=new EventWaitHandleSecurity();
     using(var owner=WindowsIdentity.GetCurrent())
      security.AddAccessRule(new EventWaitHandleAccessRule(owner.User,EventWaitHandleRights.FullControl,AccessControlType.Allow));
     bool created;
     var signal=new EventWaitHandle(false,EventResetMode.ManualReset,name,out created,security);
     if(!created){signal.Dispose();return;}
     BoundaryEvent=signal;
     BoundaryEventName=name;
    } catch(UnauthorizedAccessException) { /* Older or restricted hosts use status polling. */ }
      catch(IOException) { /* The flow can run without a notification. */ }
   }
  }
  readonly CaptureApi api;readonly FunctionLibrary library;readonly object gate=new object();readonly Dictionary<string,Job> jobs=new Dictionary<string,Job>();readonly string journal;List<object> archived=new List<object>();volatile bool disposed;
  readonly ActivityArchive flowArchive=new ActivityArchive("flow");
  static readonly TimeSpan RunLifetime=TimeSpan.FromMinutes(30);
  const int LiveRunLimit=30;
  static bool IsPaused(Job job){return job.State=="awaiting_observation"||job.State=="awaiting_hands";}
  static bool IsLive(Job job){return job.Executing||job.State=="running"||job.State=="waiting"||IsPaused(job);}
  public FunctionLibrary Library {get{return library;}}
  public void AssertBenchmarkIdle(){lock(gate){ExpirePausedRuns();if(jobs.Values.Any(IsLive))throw new InvalidOperationException("End/cancel active flows before benchmark lifecycle changes.");}}
  void RequireFreeRunner(){
   if(disposed)throw new ObjectDisposedException("Automations");
   if(jobs.Values.Any(j=>j.Executing))throw new InvalidOperationException("Another flow is executing. Wait for it to finish or cancel it.");
  }
  public AutomationWorkspace(CaptureApi owner){api=owner;library=new FunctionLibrary();journal=Path.Combine(library.Root,"runs.json");if(File.Exists(journal)){if(new FileInfo(journal).Length>8*1024*1024)throw new IOException("Run journal exceeds8MiB.");archived=FlowJson.Array(CaptureApi.Json().DeserializeObject(File.ReadAllText(journal))).Cast<object>().ToList();foreach(var row in archived){var d=FlowJson.Obj(row);if(new[]{"running","waiting","awaiting_observation","awaiting_hands"}.Contains((string)d["state"])) {d["state"]="interrupted_unknown";d["message"]="App restarted; this run is not resumed or replayed. Inspect state before creating another run.";}}Persist();}}
  public object Recipes(Dictionary<string,object> request){
   FlowJson.Keys(request,"operation","action","query","origin","program_type","program","offset","limit");
   if(FlowJson.Str(request,"action","search")!="search")throw new ArgumentException("The recipe action is search.");
   return RecipeSearch.Search(library,FlowJson.Str(request,"query",""),FlowJson.Str(request,"origin","all"),
    FlowJson.Str(request,"program_type",""),FlowJson.Str(request,"program",""),FlowJson.Int(request,"offset",0,0,Int32.MaxValue),
    FlowJson.Int(request,"limit",8,1,30));
  }
  public object Functions(Dictionary<string,object> request){string action=FlowJson.Str(request,"action","list"),name=FlowJson.Str(request,"name");FlowJson.Keys(request,"action","name","query","revision","expected_revision","definition","note","operation","offset","limit","program_type","program","director_session_id");
   string director=FlowJson.Str(request,"director_session_id");
   if(director!=null){
    if(!api.Enabled||action!="save"&&action!="rollback")throw new ArgumentException("A director session ID is used on recipe saves or rollback with agent access.");
    DirectorSessions.RequireOpen(director);
   }
   if(action=="templates")return new{ok=true,templates=FunctionLibrary.Templates()};if(action=="list")return new{ok=true,functions=library.List(FlowJson.Str(request,"query",""),FlowJson.Int(request,"offset",0,0,Int32.MaxValue),FlowJson.Int(request,"limit",100,1,100),FlowJson.Str(request,"program_type",""),FlowJson.Str(request,"program","")),offset=FlowJson.Int(request,"offset",0,0,Int32.MaxValue),page_size=FlowJson.Int(request,"limit",100,1,100),storage=library.Status(),path=library.Root};
   if(action=="get"||action=="export")return new{ok=true,function=library.Get(name,FlowJson.Int(request,"revision",0,0,Int32.MaxValue)),versions=library.Versions(name,FlowJson.Int(request,"offset",0,0,Int32.MaxValue),FlowJson.Int(request,"limit",100,1,100))};
   if(action=="save")return SaveRecipe(FlowJson.Obj(request["definition"]),FlowJson.Int(request,"expected_revision",-1,0,Int32.MaxValue),FlowJson.Str(request,"note",""),director);
   if(action=="rollback"){var old=library.Get(name,FlowJson.Int(request,"revision",0,1,Int32.MaxValue));return SaveRecipe(FlowJson.Obj(old["definition"]),FlowJson.Int(request,"expected_revision",-1,0,Int32.MaxValue),"Rollback to revision "+old["revision"],director);}
   if(action=="delete")return new{ok=true,result=library.Delete(name,FlowJson.Int(request,"expected_revision",-1,0,Int32.MaxValue))};throw new ArgumentException("Unknown function action.");
  }
  object SaveRecipe(Dictionary<string,object> definition,int expected,string note,string director){
   var saved=FlowJson.Obj(library.Save(definition,expected,note));
   DirectorSessions.RecordRecipe(director,saved);
   var warnings=new List<string>();
   if(!definition.ContainsKey("category"))warnings.Add("Identify the actual environment: set category.program_type, program (the observed app or system) and activity.");
   if(RecipeSearch.Tags(definition).Length==0)warnings.Add("The recipe has no search_tags. Add short phrases a later worker would use to look it up.");
   return new{ok=true,function=saved,metadata_warnings=warnings.ToArray()};
  }
  Dictionary<string,object> Compile(Dictionary<string,object> request){Dictionary<string,object> definition;var args=request.ContainsKey("arguments")?FlowJson.Obj(request["arguments"]):new Dictionary<string,object>();if(request.ContainsKey("definition")){if(request.ContainsKey("name"))throw new ArgumentException("For an inline flow put its name inside definition. Use a top-level name to invoke a saved function.");definition=new Dictionary<string,object>(FlowJson.Obj(request["definition"]));FlowLabel(request);definition["name"]="inline";}else{string name=FlowJson.Name(FlowJson.Str(request,"name"));definition=new Dictionary<string,object>{{"name","invocation"},{"steps",new object[]{new Dictionary<string,object>{{"action","call"},{"name",name},{"revision",FlowJson.Int(request,"revision",0,0,Int32.MaxValue)},{"arguments",args}}}}};args=new Dictionary<string,object>();}return new FlowCompiler(library).Compile(definition,args);}
  static string FlowLabel(Dictionary<string,object> request){
   if(!request.ContainsKey("definition"))return FlowJson.Name(FlowJson.Str(request,"name"));
   var label=FlowJson.Str(FlowJson.Obj(request["definition"]),"name");
   if(String.IsNullOrWhiteSpace(label))return "flow";
   if(label.Length>160||label.Any(Char.IsControl))throw new ArgumentException("An inline flow label needs up to 160 printable characters.");
   return label;
  }
  static object OrderRequestKeys(object value){
   var map=value as Dictionary<string,object>;
   if(map!=null){var sorted=new SortedDictionary<string,object>(StringComparer.Ordinal);
    foreach(var field in map)sorted.Add(field.Key,OrderRequestKeys(field.Value));
    return sorted;
   }
   var list=value as IList;
   return list==null?value:list.Cast<object>().Select(OrderRequestKeys).ToArray();
  }
  static string RequestHash(Dictionary<string,object> request,bool legacy=false){
   var identity=request.Where(p=>!new[]{"request_id","frame_id","frame_ids","view_id","operation"}.Contains(p.Key))
    .ToDictionary(p=>p.Key,p=>p.Value);
   var text=CaptureApi.Json().Serialize(legacy?identity:OrderRequestKeys(identity));
   using(var sha=System.Security.Cryptography.SHA256.Create())
    return (legacy?"":"v2:")+Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(text)));
  }
  static void CheckRequestReplay(string prior,string current,Dictionary<string,object> request){
   if(prior==current||prior!=null&&!prior.StartsWith("v2:",StringComparison.Ordinal)&&prior==RequestHash(request,legacy:true))return;
   throw new ArgumentException("REQUEST_ID_REUSED with changed arguments.");
  }
  static string RequestId(Dictionary<string,object> request){
   string id=FlowJson.Str(request,"request_id");
   if(id!=null&&(id.Length<8||id.Length>80))throw new ArgumentException("request_id needs8..80 characters.");
   return id;
  }
  public object Request(Dictionary<string,object> request){string action=FlowJson.Str(request,"action","list");
   if(action=="director_open"||action=="director_close"){
    if(!api.Enabled)throw new InvalidOperationException("Agent access is off.");
    if(action=="director_open"){
     FlowJson.Keys(request,"operation","action","worker","program");
     return api.Director.Open(FlowJson.Str(request,"worker"),FlowJson.Str(request,"program"),library);
    }
    FlowJson.Keys(request,"operation","action","director_session_id");
    return api.Director.Close(FlowJson.Str(request,"director_session_id"));
   }
   FlowJson.Keys(request,"operation","action","name","revision","arguments","definition","run_id","frame_id","request_id","execution","offset","limit","verdict","note","review_filter","replacement_step","frame_ids","view_id","skip_step","reference_id","expected_pause_utc","director_session_id");
   if(action!="start"&&request.ContainsKey("director_session_id"))throw new ArgumentException("Link a director session on flow start.");
   if(request.ContainsKey("request_id")&&action!="start"&&action!="status")throw new ArgumentException("request_id is accepted on start or read-only status.");
   if(action=="status"&&request.ContainsKey("request_id")&&request.ContainsKey("run_id"))throw new ArgumentException("Use either run_id or request_id for status.");
   if(action!="resume"&&request.ContainsKey("expected_pause_utc"))throw new ArgumentException("expected_pause_utc is accepted only on resume.");
   if(action!="start"&&request.ContainsKey("reference_id"))throw new ArgumentException("reference_id is supplied on start and carried through resume and status.");
   if(action!="resume"&&request.ContainsKey("replacement_step"))throw new ArgumentException("replacement_step is only accepted on resume.");
   if(request.ContainsKey("skip_step")&&(action!="resume"||!Object.Equals(request["skip_step"],true)))
    throw new ArgumentException("skip_step=true is only accepted on resume.");
   if(request.ContainsKey("frame_ids")&&(action!="start"&&action!="resume"||request.ContainsKey("frame_id")||request.ContainsKey("execution")))
    throw new ArgumentException("Use frame_ids on ordinary start/resume, or use frame_id for one frame or an execution permit.");
   if(request.ContainsKey("view_id")&&(action!="start"&&action!="resume"||request.ContainsKey("frame_ids")))
    throw new ArgumentException("Use view_id, frame_id or frame_ids as the observation source on start/resume.");
   lock(gate)ExpirePausedRuns();
   if(action=="review")return Review(request);
   if(action!="list"&&request.ContainsKey("review_filter"))throw new ArgumentException("review_filter is only accepted on list.");
   if(request.ContainsKey("verdict")||request.ContainsKey("note"))throw new ArgumentException("verdict/note are only accepted on review.");
   if(action=="list"){int offset=FlowJson.Int(request,"offset",0,0,Int32.MaxValue),limit=FlowJson.Int(request,"limit",50,1,100);var rows=ReviewedList(FlowJson.Str(request,"review_filter","all"));var page=rows.Skip(offset).Take(limit).ToArray();return new{ok=true,runs=page,total=rows.Length,offset=offset,page_size=limit,next=offset<rows.Length-page.Length?(object)new{tool="body_flow",arguments=new{action="list",offset=offset+page.Length,limit=limit,review_filter=FlowJson.Str(request,"review_filter","all")}}:null};}
   if(request.ContainsKey("offset")||request.ContainsKey("limit"))throw new ArgumentException("offset and limit are only accepted on list.");
   if(request.ContainsKey("execution")&&action!="start"&&action!="resume")throw new ArgumentException("execution is only accepted on start/resume, never persisted in functions.");
   if(action=="validate"){var plan=Compile(request);return new{ok=true,plan=plan,execution="Nothing executed. Runtime-dependent browser results are checked at use; screenshots still need visual inspection."};}
   if(action=="templates")return new{ok=true,templates=FunctionLibrary.Templates()};
   if(action=="start"){
    long handsStopVersion=api.HandsStopVersion;
    if(!api.Enabled)throw new InvalidOperationException("Agent access is off.");
    string requestId=RequestId(request)??Guid.NewGuid().ToString("N");
    string fingerprint=RequestHash(request);
    lock(gate){var existing=jobs.Values.FirstOrDefault(j=>j.RequestId==requestId);if(existing!=null){CheckRequestReplay(existing.RequestHash,fingerprint,request);return new{ok=true,replayed=true,run=Snapshot(existing)};}var old=archived.Select(FlowJson.Obj).FirstOrDefault(d=>d.ContainsKey("request_id")&&(string)d["request_id"]==requestId);if(old!=null){CheckRequestReplay(FlowJson.Str(old,"request_hash"),fingerprint,request);return new{ok=true,replayed=true,run=old};}
    var plan=Compile(request);var job=new Job{Id=Guid.NewGuid().ToString("N"),RequestId=requestId,RequestHash=fingerprint,Name=FlowLabel(request),Steps=FlowJson.Array(plan["steps"]).Cast<object>().Select(FlowJson.Obj).ToArray(),Pinned=plan["pinned_functions"],Batching=plan["batching"],FrameId=RunFrameId(request),ViewId=FlowJson.Str(request,"view_id"),DisplayFrames=request.ContainsKey("frame_ids")?api.ResolveFlowFrames(request["frame_ids"]):null};
    job.DirectorSessionId=FlowJson.Str(request,"director_session_id");
    if(job.DirectorSessionId!=null)DirectorSessions.RequireOpen(job.DirectorSessionId);
    if(request.ContainsKey("reference_id")){
     job.ReferenceId=FlowJson.Str(request,"reference_id");
     if(api.Library==null)throw new InvalidOperationException("Pinned reference library is unavailable.");
     api.Library.GetReference(job.ReferenceId);
    }
    job.HandsStopVersion=handsStopVersion;
    if(request.ContainsKey("execution"))job.Permit=api.AuthorizeExecution(FlowJson.Obj(request["execution"]),job.FrameId,job.ViewId);
    RequireFreeRunner();
    if(jobs.Values.Count(IsPaused)>=LiveRunLimit)throw new InvalidOperationException("Paused flow limit reached. Resume or cancel a paused flow before starting another.");
    jobs[job.Id]=job;Trim();try{Persist();}catch{jobs.Remove(job.Id);job.Cancel.Dispose();throw;}
    if(job.DirectorSessionId!=null)RecordJobReceipt(job,"running",job.Started.ToString("o"),action:"flow_start");
    Dispatch(job);return new{ok=true,run=Snapshot(job)};}
   }
   if(action=="status"&&request.ContainsKey("request_id")){
    string requestId=RequestId(request);
    lock(gate){
     var live=jobs.Values.FirstOrDefault(job=>job.RequestId==requestId);
     var run=live==null?archived.FirstOrDefault(row=>FlowJson.Str(FlowJson.Obj(row),"request_id")==requestId):Snapshot(live);
     return new{ok=true,found=run!=null,run=run,request_id=requestId,
      meaning=run==null?"No retained run matches this request ID. The journal is bounded. An unknown outcome requires inspection before further input.":null};
    }
   }
   string id=FlowJson.Str(request,"run_id");Job target;lock(gate){if(!jobs.TryGetValue(id??"",out target)){var old=archived.FirstOrDefault(v=>(string)FlowJson.Obj(v)["run_id"]==id);if(action=="status"&&old!=null)return new{ok=true,run=old};throw new ArgumentException("Unknown live run_id. Interrupted runs cannot resume.");}}
   if(action=="status")return new{ok=true,run=Snapshot(target)};
   if(action=="cancel"){CancelJob(target,"Cancelled explicitly");return new{ok=true,run=Snapshot(target)};}
   if(action=="resume")return Resume(target,request);
   throw new ArgumentException("Flow action must be templates, validate, start, status, resume, cancel, list, or review.");
  }
  static bool IsDesktopStep(Dictionary<string,object> step){
   return new[]{"pointer","keyboard","sequence","focus"}.Contains(FlowJson.Str(step,"action"));
  }
  static bool IsBrowserAction(Dictionary<string,object> step){
   return FlowJson.Str(step,"action")=="browser"&&FlowJson.Str(step,"tool")=="browser_action";
  }
  string RunFrameId(Dictionary<string,object> request){
   var frame=FlowJson.Str(request,"frame_id");
   if(!request.ContainsKey("view_id"))return frame;
   var mapped=api.InputViewFrameId(FlowJson.Str(request,"view_id"));
   if(frame!=null&&frame!=mapped)throw new ArgumentException("view_id and frame_id refer to different screenshots. Use both IDs from the same observation.");
   return mapped;
  }
  object Resume(Job job,Dictionary<string,object> request){
   long handsStopVersion=api.HandsStopVersion;
   string frameId=RunFrameId(request);
   lock(gate){
    lock(job.Gate){
     if(job.Executing||job.Cancelled||!IsPaused(job))
      throw new InvalidOperationException("Run is not resumable.");
     string expectedPause=FlowJson.Str(request,"expected_pause_utc");
     if(expectedPause!=null&&expectedPause!=job.PausedUtc.ToString("o"))
      throw new InvalidOperationException("This resume request belongs to a previous pause. Inspect status and recover the current pending step.");
     RequireFreeRunner();
     if(DateTime.UtcNow-job.Started>=RunLifetime)throw new InvalidOperationException("Run deadline expired. Inspect the current state before starting another chain.");
     bool partial=job.RecoveryCode=="desktop_input_partial";
     bool skip=request.ContainsKey("skip_step");
     if(skip&&(!partial||request.ContainsKey("replacement_step")))
      throw new ArgumentException("Use skip_step=true only for a partial desktop step, without replacement_step.");
     if(partial&&!skip&&!request.ContainsKey("replacement_step"))
      throw new ArgumentException("Input may be partial. Inspect the current state, then supply a replacement_step or skip_step=true.");
     Dictionary<string,object> replacement=null;
     if(request.ContainsKey("replacement_step")){
      replacement=FlowJson.Obj(request["replacement_step"]);
      if(job.Index>=job.Steps.Length)throw new ArgumentException("Run has no pending step.");
      var pending=job.Steps[job.Index];
      bool browserRepair=job.RecoveryCode=="browser_input_rejected"&&IsBrowserAction(pending)&&IsBrowserAction(replacement);
      bool waitRepair=job.RecoveryCode=="condition_timeout"&&FlowJson.Str(pending,"action")=="wait_until"&&
       new[]{"wait_until","checkpoint"}.Contains(FlowJson.Str(replacement,"action"));
      if(!browserRepair&&!waitRepair&&!(IsDesktopStep(pending)&&IsDesktopStep(replacement)))
       throw new ArgumentException("Replace a pending desktop step with a desktop action, a rejected browser action with a browser_action, or a timed-out wait with wait_until or checkpoint.");
      if(browserRepair&&pending.ContainsKey("save_as")){
       replacement=new Dictionary<string,object>(replacement);
       replacement["save_as"]=pending["save_as"];
      }
      var definition=new Dictionary<string,object>{{"name","replacement"},{"steps",new[]{replacement}}};
      var plan=new FlowCompiler(library).Compile(definition,new Dictionary<string,object>());
      replacement=FlowJson.Obj(FlowJson.Array(plan["steps"])[0]);
     }
     var displayFrames=request.ContainsKey("frame_ids")?api.ResolveFlowFrames(request["frame_ids"]):null;
     if(partial&&!(displayFrames==null?new[]{frameId}:displayFrames.Values.ToArray()).Any(id=>api.RecoveryFrameFresh(id,job.LastCompletion)))
      throw new ArgumentException("Inspect a fresh frame captured after the partial input and supply its frame_id, view_id or frame_ids to resume.");
     var permit=request.ContainsKey("execution")?api.AuthorizeExecution(FlowJson.Obj(request["execution"]),frameId,FlowJson.Str(request,"view_id")):null;
     job.FrameId=frameId;
     job.HandsStopVersion=handsStopVersion;
     job.ViewId=FlowJson.Str(request,"view_id");
     job.DisplayFrames=displayFrames;
     job.Permit=permit;
     job.RecoveryCode=null;
     job.PartialSequenceSteps=null;
     job.TargetCheck=null;
     job.PendingObservation=null;
     if(skip){
      job.ReadyWindowId=null;
      job.Index++;
      Event(job,"running","Partial step skipped after observation.");
     }else if(replacement!=null){
      job.Steps[job.Index]=replacement;
      job.Batching=FlowCompiler.Batching(job.Steps);
      Event(job,"running","Pending step replaced after observation.");
     }else{
      job.State="running";
      job.Message=null;
     }
     Dispatch(job);
    }
   }
   return new{ok=true,run=Snapshot(job)};
  }
  object Review(Dictionary<string,object> request){
   string id=FlowJson.Str(request,"run_id"),verdict=FlowJson.Str(request,"verdict"),note=FlowJson.Str(request,"note","");
   if(!new[]{"good","needs_fix","uncertain"}.Contains(verdict)||note.Length>1000)throw new ArgumentException("Review requires good/needs_fix/uncertain and note<=1000 characters.");
   string utc=DateTime.UtcNow.ToString("o");lock(gate){Job job;
    if(jobs.TryGetValue(id??"",out job)){lock(job.Gate){if(job.Executing||!new[]{"completed","failed","cancelled"}.Contains(job.State))throw new InvalidOperationException("Resume or cancel a paused chain before reviewing its final outcome. Inspect the last observation first.");job.ReviewVerdict=verdict;job.ReviewNote=note;job.ReviewUtc=utc;job.Reviews.Add(new{verdict=verdict,note=note,utc=utc});if(job.Reviews.Count>20)job.Reviews.RemoveAt(0);RecordJobReceipt(job,job.State,utc,verdict,note);}Persist();return new{ok=true,run=Snapshot(job)};}
    int index=archived.FindIndex(v=>FlowJson.Str(FlowJson.Obj(v),"run_id")==id);if(index<0)throw new ArgumentException("Unknown retained run_id.");
    var row=FlowJson.Obj(FlowJson.Copy(archived[index]));if(!new[]{"completed","failed","cancelled","interrupted_unknown"}.Contains(FlowJson.Str(row,"state")))throw new InvalidOperationException("Run is not finished.");
    var history=row.ContainsKey("reviews")?FlowJson.Array(row["reviews"]).Cast<object>().ToList():new List<object>();history.Add(new{verdict=verdict,note=note,utc=utc});row["reviews"]=history.Skip(Math.Max(0,history.Count-20)).ToArray();row["review_verdict"]=verdict;row["review_note"]=note;row["reviewed_utc"]=utc;archived[index]=row;RecordFlowReceipt(id,FlowJson.Str(row,"name"),FlowJson.Str(row,"state"),utc,Convert.ToInt32(row["completed_steps"]),Convert.ToInt32(row["total_steps"]),verdict,note,director:(row.ContainsKey("director_session_id")?row["director_session_id"] as string:null),reference:ActivityTiming.Value(row,"reference_id"));Persist();return new{ok=true,run=(object)row};
   }
  }
  void RecordJobReceipt(Job job,string state,string utc,string verdict=null,string note=null,string recovery=null,string action=null){
   object image=null;
   if(state=="completed"&&verdict==null&&job.DirectorBoundary!=null){
    var frame=job.DirectorBoundary;
    image=new ActivityArchive("hands").Image(frame.Jpeg,frame.Id,frame.CapturedUtc,frame.Display,frame.Metadata());
   }
   RecordFlowReceipt(job.Id,job.Name,state,utc,job.Index,job.Steps.Length,verdict,note,recovery,
    job.DirectorSessionId,job.ReferenceId,action,image,job.DirectorSettleStatus);
  }
  void RecordFlowReceipt(string runId,string name,string state,string utc,int completed,int total,string verdict=null,string note=null,string recovery=null,
   string director=null,string reference=null,string action=null,object image=null,string settleStatus=null){
   var row=new Dictionary<string,object>{{"action_id",Guid.NewGuid().ToString("N")},{"record_kind","flow_receipt"},
    {"action",action??(recovery!=null?"flow_recovery":verdict==null?"flow_completion":"flow_review")},{"run_id",runId},{"name",name},{"state",state},
    {"startedUtc",utc},{"completedUtc",utc},{"completed_steps",completed},{"total_steps",total},
    {"review_verdict",verdict??"unreviewed"},{"review_note",note}};
   if(recovery!=null){
    row["recovery_code"]=recovery;
    row["pending_input_outcome"]=PendingInputOutcome(recovery);
   }
   if(director!=null){
    row["director_session_id"]=director;
    row["reference_id"]=reference;
    row["director_image"]=image;
    row["settle_status"]=settleStatus;
   }
   flowArchive.RecordBatch(new[]{row},prune:false);
  }
  internal object DirectorActiveChain(string sessionId){
   lock(gate){
    var job=jobs.Values.Where(j=>j.DirectorSessionId==sessionId&&IsLive(j))
     .OrderByDescending(j=>j.Executing).ThenByDescending(j=>j.Started).FirstOrDefault();
    if(job==null)return null;
    lock(job.Gate){
     int index=job.Index;
     var pending=index<job.Steps.Length?job.Steps[index]:null;
     return new{run_id=job.Id,name=job.Name,state=job.State,executing=job.Executing,
      completed_steps=index,total_steps=job.Steps.Length,pending_steps=job.Steps.Length-index,
      pending_action=pending==null?null:FlowJson.Str(pending,"action"),recovery_code=job.RecoveryCode,
      pending_input_outcome=PendingInputOutcome(job.RecoveryCode),review_verdict=job.ReviewVerdict};
    }
   }
  }
  static string PendingInputOutcome(string recovery){
   if(recovery==null||recovery=="condition_timeout")return null;
   return recovery=="desktop_input_partial"?"partial_or_uncertain":"rejected_before_input";
  }
  object Summary(Job j){return new{run_id=j.Id,request_id=j.RequestId,request_hash=j.RequestHash,name=j.Name,state=j.State,reference_id=j.ReferenceId,director_session_id=j.DirectorSessionId,startedUtc=j.Started.ToString("o"),updatedUtc=DateTime.UtcNow.ToString("o"),completed_steps=j.Index,total_steps=j.Steps.Length,pinned_functions=j.Pinned,batching=j.Batching,review_verdict=j.ReviewVerdict,review_note=j.ReviewNote,reviewed_utc=j.ReviewUtc,reviews=j.Reviews.ToArray(),message=j.Message,execution=j.Permit==null?null:j.Permit.Metadata(),events=j.Events.ToArray()};}
  object Snapshot(Job j){
   lock(j.Gate){
    object request=j.PendingObservation,checkpoint=null;
    bool desktopNext=j.Index<j.Steps.Length&&IsDesktopStep(j.Steps[j.Index]);
    bool atObservation=j.State=="awaiting_observation"||j.State=="completed"||
     j.State=="awaiting_hands"&&j.RecoveryCode!=null;
    var lastDesktopAction=api.LastDesktopActionUtc;
    if(j.State=="awaiting_observation"&&(j.BrowserTab==null||desktopNext&&request==null)&&lastDesktopAction>j.PausedUtc){
     checkpoint=request;
     request=new{tool="screen_view",arguments=DesktopObservation(j,lastDesktopAction),
      meaning="The desktop changed after this checkpoint. Inspect this updated view before resuming."};
    }else if(atObservation&&request==null&&!desktopNext&&j.BrowserTab!=null){
     request=new{tool="browser_view",arguments=new{tab_id=j.BrowserTab,max_edge=1280},
      meaning="Inspect Dots Net pixels and handle dialogs explicitly before resuming."};
    }else if(atObservation&&request==null){
     request=new{tool="screen_view",arguments=DesktopObservation(j),
      meaning="Inspect the desktop before resuming or planning the next activity."};
    }
    return new{review_prompt=j.State=="completed"&&j.ReviewVerdict=="unreviewed"?(object)new{question="Did this chain achieve its intended result? Inspect the attached observation when available, then mark good, needs_fix or uncertain with a note.",tool="body_flow",action="review",run_id=j.Id,choices=new[]{"good","needs_fix","uncertain"}}:null,automation_watch=api.AutomationWatcher.Summary(),summary=Summary(j),run_id=j.Id,state=j.State,reference_id=j.ReferenceId,pending_input_outcome=PendingInputOutcome(j.RecoveryCode),visual_review=j.ReviewVerdict,_boundary_event=j.Executing?j.BoundaryEventName:null,cancel_requested=j.Cancelled&&j.Executing,step=j.Index,total_steps=j.Steps.Length,message=j.Message,last_result=j.LastResult,execution=j.Permit==null?null:j.Permit.Metadata(),recovery=Recovery(j),frame_ids_by_display=j.DisplayFrames,freshness=api.AutomationBudget(j.FrameId,j.Index<j.Steps.Length?DesktopBudget(j.Steps[j.Index]):0),observation_request=request,checkpoint_observation_request=checkpoint,action_history_request=new{tool="body_activity",arguments=new{action="details",run_id=j.Id,start_utc=j.Started.ToString("o"),order="newest_first",limit=25},meaning="Look up what this chain submitted, newest first, when investigating an unexpected result."},next=j.State=="awaiting_hands"?"Start capture if paused, inspect a new frame, then resume.":j.State=="failed"?"Inspect state and action history. No automatic replay; a partial action may have occurred.":null};
   }
  }
  static object Recovery(Job job){
   if(job.RecoveryCode==null)return null;
   bool partial=job.RecoveryCode=="desktop_input_partial";
   var pending=job.Index<job.Steps.Length?job.Steps[job.Index]:null;
   bool mapClick=job.RecoveryCode=="desktop_input_rejected"&&pending!=null&&FlowJson.Str(pending,"action")=="pointer"&&
    FlowJson.Str(FlowJson.Obj(pending["arguments"]),"action")=="click";
   return new{code=job.RecoveryCode,input_sent_for_pending_step=partial,pending_step=job.Index,ready_window_id=job.ReadyWindowId,
    can_map_click=mapClick,
    completed_sequence_steps=job.PartialSequenceSteps,target_check=job.TargetCheck,
    resume=new{tool="body_flow",arguments=new{action="resume",run_id=job.Id,expected_pause_utc=job.PausedUtc.ToString("o")}},
    meaning=partial?"Inspect a fresh image and action history. Supply its observation and either replacement_step for remaining work or skip_step=true to continue past the pending step.":"Inspect current state, then resume at the pending step. Use replacement_step if needed."};
  }
  internal object MappedClickResume(string runId,Frame frame,DesktopWindow window,int x,int y){
   lock(gate){
    Job job;
    if(!jobs.TryGetValue(runId,out job))throw new ArgumentException("Use the exact paused run_id.");
    lock(job.Gate){
     if(job.Executing||job.Cancelled||!IsPaused(job)||job.RecoveryCode!="desktop_input_rejected"||job.Index>=job.Steps.Length)
      throw new InvalidOperationException("Only a pending rejected click can be mapped for recovery.");
     var pending=job.Steps[job.Index];
     if(FlowJson.Str(pending,"action")!="pointer"||FlowJson.Str(FlowJson.Obj(pending["arguments"]),"action")!="click")
      throw new ArgumentException("Map a pending click only. For other steps specify a replacement_step.");
     if(!api.RecoveryFrameFresh(frame.Id,job.LastCompletion)||job.LastDisplay!=null&&frame.Display!=job.LastDisplay)
      throw new ArgumentException("Use a fresh view of the affected display captured after this rejection.");
     var args=new Dictionary<string,object>(FlowJson.Obj(pending["arguments"]));
     args.Remove("window_id");
     args["x"]=x;args["y"]=y;args["coordinate_space"]="desktop_pixels";
     return new{tool="body_flow",arguments=new{action="resume",run_id=job.Id,frame_id=frame.Id,expected_pause_utc=job.PausedUtc.ToString("o"),
      replacement_step=new{action="pointer",window_id=window.Id,arguments=args}}};
    }
   }
  }
  Dictionary<string,object> InputArguments(Job job,Dictionary<string,object> step){
   string action=FlowJson.Str(step,"action");
   var arguments=action=="sequence"
    ?new Dictionary<string,object>{{"steps",step["steps"]}}
    :FlowJson.Obj(FlowJson.Copy(step["arguments"]));
   if(step.ContainsKey("window_id"))arguments["window_id"]=step["window_id"];
   if(action=="keyboard"&&job.ReadyWindowId!=null&&!arguments.ContainsKey("window_id"))
    arguments["window_id"]=job.ReadyWindowId;
   if(step.ContainsKey("coordinate_space"))arguments["coordinate_space"]=step["coordinate_space"];
   if(arguments.ContainsKey("coordinate_space")){
    if(job.ViewId==null){
     var error=new ArgumentException("Resume with a view_id for image coordinates.");
     error.Data["input_submitted"]=false;
     throw error;
    }
    arguments["view_id"]=job.ViewId;
   }
   if(job.DisplayFrames!=null){
    var display=api.DisplayForStep(action,arguments);
    job.LastDisplay=display;
    string selectedFrame;
    job.FrameId=job.DisplayFrames.TryGetValue(display,out selectedFrame)?selectedFrame:null;
   }
   arguments["frame_id"]=job.Permit==null?job.FrameId:job.Permit.Observation.Id;
   return arguments;
  }
  object DesktopObservation(Job job,DateTime? after=null){
   var arguments=new Dictionary<string,object>();
   var receipt=job.LastResult as Dictionary<string,object>;
   object captured;
   if(!after.HasValue&&job.RecoveryCode==null&&receipt!=null&&receipt.TryGetValue("freshFrameId",out captured)&&captured is string&&
      FlowJson.Str(receipt,"completedUtc")==job.LastCompletion){
    string focusedFrame=(string)captured;
    if(api.FindFrame(focusedFrame)!=null){
     arguments["frame_id"]=focusedFrame;
     return arguments;
    }
   }
   if(after.HasValue)arguments["after_utc"]=after.Value.ToString("o");
   else if(job.LastCompletion!=null)arguments["after_utc"]=job.LastCompletion;
   if(job.LastDisplay!=null)arguments["display_id"]=job.LastDisplay;
   return arguments;
  }
  object[] ReviewedList(string filter){
   if(!new[]{"all","needs_attention","unreviewed","good","needs_fix","uncertain"}.Contains(filter))throw new ArgumentException("Unknown review_filter.");
   var rows=List();
   if(filter=="all")return rows;
   return rows.Where(raw=>{
    var row=FlowJson.Obj(FlowJson.Copy(raw));
    if(!new[]{"completed","failed","cancelled","interrupted_unknown"}.Contains(FlowJson.Str(row,"state")))return false;
    string verdict=FlowJson.Str(row,"review_verdict","unreviewed");
    return filter=="needs_attention"?verdict!="good":verdict==filter;
   }).ToArray();
  }
  public object[] List(){lock(gate){var live=jobs.Values.OrderByDescending(j=>j.Started).Select(j=>{lock(j.Gate)return Summary(j);});return live.Concat(archived).Take(50).ToArray();}}
  internal sealed class RunChoice {
   internal string Id, Name, State;
   public override string ToString(){return Name+" · "+State;}
  }
  internal RunChoice[] RunChoices(){
   lock(gate){
    var live=jobs.Values.OrderByDescending(job=>job.Started).Select(job=>{
     lock(job.Gate)return new RunChoice{Id=job.Id,Name=job.Name,State=job.State};
    });
    var past=archived.Select(FlowJson.Obj).Select(job=>new RunChoice{
     Id=FlowJson.Str(job,"run_id"),Name=FlowJson.Str(job,"name"),State=FlowJson.Str(job,"state")
    });
    return live.Concat(past).Take(50).ToArray();
   }
  }
  void Trim(){
   int excess=Math.Max(0,jobs.Count-LiveRunLimit);
   foreach(var job in jobs.Values.Where(j=>!IsLive(j)).OrderBy(j=>j.Started).Take(excess).ToArray()){
    lock(job.Gate){archived.Insert(0,FlowJson.Copy(Summary(job)));job.ClearBoundaryEvent();}
    jobs.Remove(job.Id);job.Cancel.Dispose();
   }
   archived=archived.Take(Math.Max(0,50-jobs.Count)).ToList();
  }
  void Persist(){
   var rows=List().ToList();
   var serializer=CaptureApi.Json();
   string text=serializer.Serialize(rows);
   while(rows.Count>1&&Encoding.UTF8.GetByteCount(text)>4*1024*1024){
    rows.RemoveAt(rows.Count-1);
    text=serializer.Serialize(rows);
   }
   FlowJson.WriteText(journal,text);
  }
  void Event(Job j,string state,string message,object result=null){lock(j.Gate){j.State=state;var now=DateTime.UtcNow;if(IsPaused(j))j.PausedUtc=now;j.Message=message!=null&&message.Length>500?message.Substring(0,500):message;var data=new Dictionary<string,object>{{"step",j.Index},{"utc",now.ToString("o")},{"state",state},{"message",j.Message}};var d=result as Dictionary<string,object>;if(d!=null)foreach(string k in new[]{"action_id","completedUtc","sourceFrameId","dialog_id","verify_view","session_id","tab_id"})if(d.ContainsKey(k))data[k]=d[k];j.Events.Add(data);if(j.Events.Count>100)j.Events.RemoveAt(0);if(state=="completed"||state=="failed"||state=="cancelled")RecordJobReceipt(j,state,now.ToString("o"));else if(j.DirectorSessionId!=null&&IsPaused(j)&&j.RecoveryCode==null)RecordJobReceipt(j,state,now.ToString("o"),action:"flow_checkpoint");}}
  void Dispatch(Job j){
   lock(j.Gate){
    if(j.Executing)throw new InvalidOperationException("Run already executing.");
    j.ResetBoundaryEvent();
    api.SetActiveFlowReferences(j.DisplayFrames==null?(IEnumerable<string>)new[]{j.FrameId}:j.DisplayFrames.Values,j.ViewId);
    j.CheckpointFrameId=j.FrameId;
    j.DirectorBoundary=null;j.DirectorSettleStatus=null;
    j.Executing=true;
   }
   Task.Run(()=>Execute(j));
  }
  bool Alive(Job j){return !j.Cancelled&&!disposed&&j.HandsStopVersion==api.HandsStopVersion&&DateTime.UtcNow-j.Started<RunLifetime;}
  void Check(Job j){if(!Alive(j))throw new OperationCanceledException("Flow cancelled or deadline expired.");if(!api.Enabled)throw new OperationCanceledException("Agent access disabled.");}
  bool Condition(Job j,Dictionary<string,object> c,bool bindReadyWindow=false){
   string kind=FlowJson.Str(c,"kind");
   if(kind=="foreground_process"){
    string process=FlowJson.Str(c,"query");
    var window=api.Windows.ForegroundWindowForProcess(process);
    if(window==null)return false;
    j.LastDisplay=window.DisplayId;
    if(bindReadyWindow)j.ReadyWindowId=window.Id;
    return true;
   }
   if(kind=="foreground_changed"){
    if(j.ForegroundBeforeInput==IntPtr.Zero)throw new InvalidOperationException("foreground_changed needs a foreground window before an earlier desktop action in this flow.");
    string ownerId=FlowJson.Str(c,"owner_window_id");
    if(ownerId!=null){
     var window=api.Windows.ChangedOwnedForeground(j.ForegroundBeforeInput,ownerId);
     if(window==null)return false;
     j.LastDisplay=window.DisplayId;
     if(bindReadyWindow)j.ReadyWindowId=window.Id;
     return true;
    }
    var display=api.Windows.ChangedForegroundDisplay(j.ForegroundBeforeInput);
    if(display==null)return false;
    j.LastDisplay=display;
    return true;
   }
   if(kind=="window_visible"){
    var window=api.Windows.VisibleWindow(FlowJson.Str(c,"window_id"));
    if(window==null)return false;
    j.LastDisplay=window.DisplayId;
    return true;
   }
   if(kind=="window_exists"){string q=FlowJson.Str(c,"query");return api.Windows.List().Any(w=>w.Matches(q));}object value=ReadPath(j.LastResult,FlowJson.Str(c,"path",""));return CaptureApi.Json().Serialize(value)==CaptureApi.Json().Serialize(c["value"]);}
  static object ReadPath(object source,string path){object value=source;if(path=="")return value;foreach(string part in path.Split('.')){var obj=value as Dictionary<string,object>;var list=value as IList;int i;if(obj!=null&&obj.ContainsKey(part))value=obj[part];else if(list!=null&&Int32.TryParse(part,out i)&&i>=0&&i<list.Count)value=list[i];else throw new ArgumentException("Missing result path: "+path);}return FlowJson.Copy(value);}
  object RuntimeValue(Job j,object raw){var d=raw as Dictionary<string,object>;if(d!=null){if(d.ContainsKey("$typed")){FlowJson.Keys(d,"$typed");var spec=FlowJson.Obj(d["$typed"]);var value=RuntimeValue(j,spec["value"]);FlowCompiler.CheckRuntimeParameter(FlowJson.Obj(spec["spec"]),value,FlowJson.Str(spec,"name"));return value;}if(d.ContainsKey("$result")){FlowJson.Keys(d,"$result");string path=FlowJson.Str(d,"$result");int dot=path.IndexOf('.');string name=dot<0?path:path.Substring(0,dot);object result;if(!j.Results.TryGetValue(name,out result))throw new ArgumentException("No saved browser result: "+name);return ReadPath(result,dot<0?"":path.Substring(dot+1));}if(d.ContainsKey("$element")){FlowJson.Keys(d,"$element");var selector=FlowJson.Obj(d["$element"]);FlowJson.Keys(selector,"from","name","role");object source;if(!j.Results.TryGetValue(FlowJson.Str(selector,"from"),out source))throw new ArgumentException("Observe result missing.");var observed=FlowJson.Obj(source);var matches=FlowJson.Array(observed["elements"]).Cast<object>().Select(FlowJson.Obj).Where(e=>(!selector.ContainsKey("name")||FlowJson.Str(e,"name")==FlowJson.Str(selector,"name"))&&(!selector.ContainsKey("role")||FlowJson.Str(e,"role")==FlowJson.Str(selector,"role"))).ToArray();if(matches.Length!=1)throw new ArgumentException("Element selector must match exactly one observed element; got "+matches.Length+". Reobserve/refine selector.");return FlowJson.Copy(matches[0]["target"]);}return d.ToDictionary(p=>p.Key,p=>RuntimeValue(j,p.Value));}var a=raw as IList;if(a!=null)return a.Cast<object>().Select(v=>RuntimeValue(j,v)).ToArray();return raw;}
  Dictionary<string,object> Link(Job j){var result=new Dictionary<string,object>{{"run_id",j.Id},{"flow_step",j.Index}};if(j.DirectorSessionId!=null)result["director_session_id"]=j.DirectorSessionId;if(j.Index<j.Steps.Length&&j.Steps[j.Index].ContainsKey("_function_name")){result["function_name"]=j.Steps[j.Index]["_function_name"];result["function_revision"]=j.Steps[j.Index]["_function_revision"];result["function_invocation"]=j.Steps[j.Index]["_function_invocation"];}return result;}
  void ReviewWait(Job j,string state){if(j.ActivityWaitId==null)return;var row=Link(j);row["action_id"]=j.ActivityWaitId;row["action"]="wait";row["record_kind"]="flow_wait";row["startedUtc"]=j.ActivityWaitStarted;row["state"]=state;if(state!="in_progress")row["completedUtc"]=DateTime.UtcNow.ToString("o");new ActivityArchive("flow").Record(row);if(state!="in_progress")j.ActivityWaitId=null;}
  object Browser(Job j,Dictionary<string,object> s,out bool rejectedBeforeInput){string tool=FlowJson.Str(s,"tool");var args=FlowJson.Obj(RuntimeValue(j,s["arguments"]));if(s.ContainsKey("target")){var target=FlowJson.Obj(RuntimeValue(j,s["target"]));foreach(var p in target){if(args.ContainsKey(p.Key))throw new ArgumentException("Target conflicts with argument "+p.Key);args[p.Key]=p.Value;}}
   args["__activity_context"]=Link(j);
   bool mutate=tool=="browser_action"||tool=="browser_session"&&new[]{"navigate","back","forward","reload","close","dialog"}.Contains(FlowJson.Str(args,"action"));if(mutate){if(args.ContainsKey("action_id"))throw new ArgumentException("Flow owns browser action_id; omit it from definitions.");args["action_id"]="flow-"+j.Id+"-"+j.Index+(j.BrowserAttempt==0?"":"-retry-"+j.BrowserAttempt);}
   Check(j);var envelope=FlowJson.Obj(FlowJson.Copy(BrowserBridge.Call(tool,args,liveAgentAccess:api.Enabled)));var blocks=FlowJson.Array(envelope["content"]);var text=blocks.Cast<object>().Select(FlowJson.Obj).First(b=>(string)b["type"]=="text");var result=FlowJson.Obj(CaptureApi.Json().DeserializeObject((string)text["text"]));if(CaptureApi.Json().Serialize(result).Length>300000)throw new InvalidOperationException("Browser result exceeds300KiB; use smaller observation limits.");
   if(result.ContainsKey("tab_id"))j.BrowserTab=Convert.ToString(result["tab_id"]);
   j.LastResult=result;
   bool failed=(envelope.ContainsKey("isError")&&(bool)envelope["isError"])||result.ContainsKey("ok")&&!(bool)result["ok"];
   rejectedBeforeInput=failed&&tool=="browser_action"&&result.ContainsKey("input_submitted")&&Object.Equals(result["input_submitted"],false)
    &&result.ContainsKey("error")&&new[]{"STALE_REFERENCE","VISUAL_IMAGE_STALE","TARGET_NOT_ACTIONABLE","TARGET_DISABLED"}.Contains(result["error"] as string);
   if(rejectedBeforeInput){
    var observe=new Dictionary<string,object>();
    if(args.ContainsKey("tab_id"))observe["tab_id"]=args["tab_id"];
    j.PendingObservation=new{tool="browser_observe",arguments=observe};
    return result;
   }
   if(failed)throw new InvalidOperationException("Dots Net rejected/uncertain: "+CaptureApi.Json().Serialize(result));
   if(s.ContainsKey("save_as")){string name=FlowJson.Name(FlowJson.Str(s,"save_as"));if(j.Results.Count>=16&&!j.Results.ContainsKey(name))throw new ArgumentException("Saved result limit16; reuse a result name.");j.Results[name]=result;}
   return result;
  }
  void Execute(Job j){
   string state="completed",message="Flow completed. Submitted input still requires verification of application results.";
   object transitionResult=null;
   try{
   while(j.Index<j.Steps.Length){Check(j);var s=j.Steps[j.Index];string action=FlowJson.Str(s,"action");object result=null;
    if(action=="jump"){j.Index=Convert.ToInt32(s["jump_to"]);continue;}if(action=="branch"){j.Index=Condition(j,FlowJson.Obj(s["condition"]))?j.Index+1:Convert.ToInt32(s["jump_false"]);continue;}
    if(action=="checkpoint"){
     message=FlowJson.Str(s,"message","Inspect a fresh image before continuing.");
     if(s.ContainsKey("settle")&&(bool)s["settle"]){
      var region=s.ContainsKey("region")?FlowJson.Obj(s["region"]):null;
      Frame before=null;
      if(s.ContainsKey("require_change")){
       before=api.FindFrame(j.CheckpointFrameId);
       if(before==null||j.BrowserTab!=null||j.LastDisplay!=null&&before.Display!=j.LastDisplay)
        throw new ArgumentException("Checkpoint require_change needs the inspected pre-action frame on the same display.");
      }
      string settleStatus;
      int timeout=FlowJson.Int(s,"timeout_ms",1800,250,5000);
      var frame=api.SettleCheckpoint(before==null?(j.BrowserTab==null?j.LastDisplay:null):before.Display,
       region,before,timeout,()=>Check(j),milliseconds=>{if(j.Cancel.WaitOne(milliseconds))Check(j);},out settleStatus);
      bool settled=settleStatus=="settled";
      if(j.DirectorSessionId!=null){j.DirectorBoundary=frame;j.DirectorSettleStatus=settleStatus;}
      j.LastDisplay=frame.Display;j.BrowserTab=null;
      string resultMeaning=settled?"The sampled pixels settled. Inspect the attached image to verify the intended result.":
       settleStatus=="unchanged"?"The region did not show a lasting change from the supplied frame by the deadline. Inspect the latest image.":"Pixels were still changing at the checkpoint deadline. Inspect the latest sampled image.";
      j.PendingObservation=new{tool="screen_view",arguments=new{frame_id=frame.Id},settled=settled,settle_status=settleStatus,meaning=resultMeaning};
      if(!settled)message=resultMeaning+" "+message;
     }
     j.Index++;
     j.ReadyWindowId=null;
     // A selected branch may end in compiler-generated jumps to its continuation.
     while(j.Index<j.Steps.Length&&FlowJson.Str(j.Steps[j.Index],"action")=="jump")j.Index=Convert.ToInt32(j.Steps[j.Index]["jump_to"]);
     j.FrameId=null;j.ViewId=null;j.DisplayFrames=null;j.Permit=null;if(j.Index<j.Steps.Length)state="awaiting_observation";return;}
    if(action=="wait"||action=="wait_until"){
     j.ActivityWaitId=j.Id+"-wait-"+j.Index;j.ActivityWaitStarted=DateTime.UtcNow.ToString("o");ReviewWait(j,"in_progress");
     var condition=action=="wait_until"?FlowJson.Obj(s["condition"]):null;
     string kind=condition==null?null:FlowJson.Str(condition,"kind");
     bool foreground=kind=="foreground_process"||kind=="foreground_changed";
     if(foreground)j.ReadyWindowId=null;
     var signal=foreground||kind=="window_visible"?api.Windows.ForegroundSignal:null;
     var wake=signal==null?null:new WaitHandle[]{j.Cancel,signal};
     int milliseconds=FlowCompiler.Duration(s,condition==null?"duration":"timeout");
     int poll=condition==null?50:FlowJson.Int(s,"poll_ms",250,100,5000);
     var clock=System.Diagnostics.Stopwatch.StartNew();
     Event(j,"waiting",condition==null?"Waiting "+milliseconds+"ms":"Waiting for condition");
     bool met=condition==null;
     while(clock.ElapsedMilliseconds<milliseconds){
      Check(j);
      if(condition!=null&&Condition(j,condition,bindReadyWindow:true)){met=true;break;}
      int remaining=Math.Min(poll,Math.Max(1,milliseconds-(int)clock.ElapsedMilliseconds));
      if(wake==null){if(j.Cancel.WaitOne(remaining))Check(j);}
      else{
       try{if(WaitHandle.WaitAny(wake,remaining)==0)Check(j);}
       catch(ObjectDisposedException){Check(j);wake=null;}
      }
     }
     ReviewWait(j,met?"completed":"timeout");
     j.LastCompletion=DateTime.UtcNow.ToString("o");
     if(!met){
      j.RecoveryCode="condition_timeout";
      j.FrameId=null;j.ViewId=null;j.DisplayFrames=null;j.Permit=null;
      state="awaiting_observation";
      message="Condition wait timed out. Inspect the current state, then resume or replace the pending wait.";
      return;
     }
     if(j.Permit!=null){
      bool preserve=action=="wait"?j.Permit.PreservesSettlingWait(milliseconds):j.Permit.SpansDesktop;
      if(!preserve){j.Permit=null;j.FrameId=null;}
     }
    }else if(action=="browser"){
     j.ReadyWindowId=null;
     j.CheckpointFrameId=null;
     j.Permit=null;j.FrameId=null;j.ViewId=null;j.DisplayFrames=null;
     j.ForegroundBeforeInput=IntPtr.Zero;
     bool rejectedBeforeInput;
     result=Browser(j,s,out rejectedBeforeInput);
     var d=FlowJson.Obj(result);
     j.LastCompletion=DateTime.UtcNow.ToString("o");
     if(rejectedBeforeInput){
      j.BrowserAttempt++;
      j.RecoveryCode="browser_input_rejected";
      state="awaiting_observation";
      message=FlowJson.Str(d,"error")+" before browser input. Observe the tab and resume at the pending step.";
      transitionResult=result;
      return;
     }
     j.BrowserAttempt=0;
     string outcome=FlowJson.Str(d,"state",FlowJson.Str(d,"status",""));bool dialog=outcome=="dialog_awaiting_response"||d.ContainsKey("pending_dialog");
     if(dialog){j.Index++;state="awaiting_observation";message="Dots Net dialog awaiting an explicit response; opener is not replayed.";transitionResult=result;return;}
     if(FlowJson.Str(s,"tool")=="browser_view"||FlowJson.Str(s,"tool")=="browser_history"){
      if(d.ContainsKey("image_id")){var viewArgs=FlowJson.Obj(RuntimeValue(j,s["arguments"]));viewArgs["tab_id"]=d["tab_id"];viewArgs["image_id"]=d["image_id"];j.PendingObservation=new{tool="browser_view",arguments=viewArgs};}
      else if(d.ContainsKey("panels")){var panels=FlowJson.Array(d["panels"]);if(panels.Count>0)j.PendingObservation=FlowJson.Obj(panels[0])["view"];}
      j.Index++;state=j.Index==j.Steps.Length?"completed":"awaiting_observation";message="Inspect the exact Dots Net images using their returned IDs/ready view requests.";transitionResult=result;return;}
    }else{
     bool focus=action=="focus";
     string focusId=null;
     Dictionary<string,object> arguments=null;
     if(focus){
      api.RequireWindowFocus();
      focusId=FlowJson.Str(s,"window_id");
      api.Windows.Resolve(focusId);
     }else{
      arguments=InputArguments(j,s);
      if(j.FrameId!=null)j.CheckpointFrameId=j.FrameId;
      if(j.Permit!=null){
       try{j.Permit.Budget(api.Windows,DesktopBudget(s));}
       catch(Exception error){
        j.RecoveryCode="execution_context_invalid";j.Permit=null;
        state="awaiting_observation";message=error.Message+" No input sent for pending step. Reobserve and renew explicitly.";return;
       }
      }else if(!api.AutomationFrameFresh(j.FrameId,DesktopBudget(s))){
       j.RecoveryCode=j.DisplayFrames!=null&&j.FrameId==null?"display_observation_required":"observation_expired";
       state="awaiting_observation";
       message="Inspect a fresh frame of the target display, then resume this run at the pending step.";
       return;
      }
     }
     bool reconnected;
     if(!api.ReadyFlowHands(()=>Alive(j),out reconnected)){
      Check(j);
      j.Permit=null;state="awaiting_hands";message="Hands needs active capture. Inspect the desktop and resume when capture is ready.";return;
     }
     if(reconnected)Event(j,"running","Hands is ready for this desktop action.");
     ActionCache.Context=Link(j);
     Check(j);
     j.ForegroundBeforeInput=api.Windows.ForegroundHandle;
     if(action!="keyboard")j.ReadyWindowId=null;
     if(focus){
      bool follow=s.ContainsKey("follow_window")&&(bool)s["follow_window"];
      var next=j.Index+1<j.Steps.Length?j.Steps[j.Index+1]:null;
      bool atCheckpoint=next==null||FlowJson.Str(next,"action")=="checkpoint"&&
       (!next.ContainsKey("settle")||!(bool)next["settle"]);
      result=api.FocusWindow(focusId,follow,waitForView:atCheckpoint,runAllowed:()=>Alive(j));
     }else{
      Frame[] pathFrames=null;
      if(j.DisplayFrames!=null&&(action=="sequence"||action=="pointer"&&FlowJson.Str(arguments,"action")=="drag"))
       pathFrames=api.ResolvePathFrames(j.DisplayFrames.Values);
      result=action=="sequence"?api.PerformSequence(arguments,()=>Alive(j),j.Permit,pathFrames):api.PerformInput(arguments,()=>Alive(j),j.Permit,pathFrames);
      j.ReadyWindowId=null;
     }
     var data=FlowJson.Obj(FlowJson.Copy(result));result=data;j.BrowserTab=null;j.LastResult=data;j.LastCompletion=data.ContainsKey("completedUtc")?(string)data["completedUtc"]:DateTime.UtcNow.ToString("o");
     if(action=="focus"){
      var window=FlowJson.Obj(data["window"]);
      j.LastDisplay=FlowJson.Str(window,"display_id");
      if(!(bool)data["focused"]){
       var error=new InvalidOperationException(FlowJson.Str(data,"reason","Window focus was not verified."));
       error.Data["input_submitted"]=data["caption_input_submitted"];
       error.Data["action_id"]=data["action_id"];
       throw error;
      }
      if(j.Permit!=null&&(!j.Permit.SpansDesktop||j.LastDisplay!=j.Permit.Observation.Display)){j.Permit=null;j.FrameId=null;}
     }else if(data.ContainsKey("verify_view")){
      var verify=FlowJson.Obj(data["verify_view"]);
      j.LastDisplay=FlowJson.Str(FlowJson.Obj(verify["arguments"]),"display_id");
     }
    }
    Check(j);j.Index++;if(result!=null)j.LastResult=result;Event(j,"running","Step completed",result);
   }
   }catch(OperationCanceledException error){
    state="cancelled";message=error.Message;
    ReviewWait(j,"cancelled");
   }catch(Exception error){
    if(j.Index<j.Steps.Length&&IsDesktopStep(j.Steps[j.Index])&&error.Data["input_submitted"] is bool){
     bool partial=(bool)error.Data["input_submitted"];
     j.TargetCheck=CaptureApi.InputTargetCheck(error);
     j.RecoveryCode=partial?"desktop_input_partial":j.Permit!=null&&j.Permit.Local!=null?"local_revalidation_rejected":"desktop_input_rejected";
     j.Permit=null;
     j.FrameId=null;j.ViewId=null;j.DisplayFrames=null;
     j.LastDisplay=CaptureApi.InputFailureDisplay(error,partial)??j.LastDisplay;
     if(partial){
      j.LastCompletion=DateTime.UtcNow.ToString("o");
      j.PartialSequenceSteps=error.Data["completed_steps"] as int?;
      j.LastResult=new Dictionary<string,object>{{"action_id",error.Data["action_id"]},{"ok",false},
        {"input_submitted",true},{"completed_sequence_steps",j.PartialSequenceSteps},{"error",error.Message}};
      transitionResult=j.LastResult;
      state="awaiting_observation";
      message="Input may be partial. Inspect the current state and action history, then replace or skip the pending step.";
     }else{
      state=api.InputEnabled?"awaiting_observation":"awaiting_hands";
      message=error.Message+" Inspect current state, then resume at the pending step.";
     }
    }else{
     state="failed";message=error.GetBaseException().Message+" Inspect current pixels and action history before retrying.";
     ReviewWait(j,"failed");
    }
   }finally{
    ActionCache.Context=null;
    if(state=="completed"&&j.DirectorSessionId!=null&&j.DirectorBoundary==null&&j.BrowserTab==null&&Alive(j)){
     try{
      string status;
      var boundary=api.SettleCheckpoint(j.LastDisplay,null,null,1800,()=>Check(j),
       milliseconds=>{if(j.Cancel.WaitOne(milliseconds))Check(j);},out status);
      j.DirectorBoundary=boundary;j.DirectorSettleStatus=status;
      j.PendingObservation=new{tool="screen_view",arguments=new{frame_id=boundary.Id},settle_status=status};
     }catch(Exception){j.DirectorSettleStatus="unavailable";}
    }
    lock(gate){
     lock(j.Gate){
      api.SetActiveFlowReferences(null,null);
      j.Executing=false;
      if(j.Cancelled){state="cancelled";message=j.CancelReason;j.RecoveryCode=null;j.PartialSequenceSteps=null;}
      if(j.RecoveryCode!=null){
       string boundaryUtc=DateTime.UtcNow.ToString("o");
       if(j.PendingObservation==null)j.LastCompletion=boundaryUtc;
       RecordJobReceipt(j,state,boundaryUtc,recovery:j.RecoveryCode);
      }
      Event(j,state,message,transitionResult);
      j.DirectorBoundary=null;
      if(j.BoundaryEvent!=null)j.BoundaryEvent.Set();
      if(disposed)j.ClearBoundaryEvent();
     }
     try{Persist();}catch(Exception error){api.Error="Automation journal unavailable: "+error.Message;}
    }
   }
  }
  // Called under the workspace gate. A forgotten checkpoint stops reserving the runner.
  void ExpirePausedRuns(){
   bool expired=false;
   foreach(var job in jobs.Values){
    lock(job.Gate){
     if(job.Executing||DateTime.UtcNow-job.Started<RunLifetime||!IsPaused(job))continue;
     Event(job,"cancelled","Run deadline expired while paused. Inspect the current state before starting another chain.");
     expired=true;
    }
   }
   if(expired)Persist();
  }
  void CancelJob(Job job,string reason){
   lock(gate){
    lock(job.Gate){
     if(job.Cancelled||new[]{"completed","failed","cancelled"}.Contains(job.State))return;
     job.CancelReason=reason+". Inspect action history and pixels for any partial action.";
     job.Cancelled=true;
     job.Cancel.Set();
     if(job.Executing)return;
     Event(job,"cancelled",job.CancelReason);
    }
    Persist();
   }
  }
  static int DesktopBudget(Dictionary<string,object> step){string action=FlowJson.Str(step,"action");if(action=="sequence")return FlowCompiler.ParseSequencePlan(step).Sum(s=>s.Duration);if(action=="pointer"){var args=FlowJson.Obj(step["arguments"]);string kind=FlowJson.Str(args,"action");if(kind=="drag"||kind=="hold")return FlowJson.Int(args,"duration_ms",400,kind=="hold"?1:100,2000);}return 0;}
  public void CancelAll(string reason){Job[] active;lock(gate)active=jobs.Values.ToArray();foreach(var j in active)CancelJob(j,reason);}
  public void Dispose(){
   disposed=true;
   CancelAll("App exit");
   lock(gate)foreach(var job in jobs.Values)lock(job.Gate){if(!job.Executing)job.ClearBoundaryEvent();}
  }
 }
 public sealed partial class CaptureApi {
  readonly object automationGate=new object();AutomationWorkspace automations;
  public AutomationWorkspace Automations {get{lock(automationGate){if(automations==null)automations=new AutomationWorkspace(this);return automations;}}}
  internal ExecutionPermit AuthorizeExecution(Dictionary<string,object> spec,string id,string viewId=null){
   lock(activityGate){
    if(!Enabled||!engine.Running||engine.Error!=null)
     throw new InvalidOperationException("Explicit execution needs active capture and an inspected frame.");
   }
   var frame=Resolve(new Dictionary<string,object>{{"frame_id",id}},true);
   if(spec.ContainsKey("region_space")){
    var space=FlowJson.Str(spec,"region_space");
    spec=new Dictionary<string,object>(spec);
    spec.Remove("region_space");
    if(!spec.ContainsKey("region"))throw new ArgumentException("region_space applies to an explicit region.");
    if(space!="desktop_pixels"){
     if(space!="view_pixels"&&space!="view_normalized")throw new ArgumentException("region_space must be desktop_pixels, view_pixels or view_normalized.");
     if(viewId==null)throw new ArgumentException("A region measured in the screenshot requires its view_id.");
     var mapping=ResolveInputView(viewId);
     if(mapping.FrameId!=frame.Id)throw new ArgumentException("The region's view_id and frame_id refer to different screenshots.");
     var region=FlowJson.Obj(spec["region"]);
     FlowJson.Keys(region,"x","y","width","height");
     var rect=ViewBox(frame,mapping,region,space=="view_normalized");
     rect.Offset(frame.Bounds.Location);
     spec["region"]=new Dictionary<string,object>{{"x",rect.X},{"y",rect.Y},{"width",rect.Width},{"height",rect.Height}};
    }
   }
   return ExecutionPermit.Create(spec,frame,Windows);
  }
  internal DesktopWindow PermitWindow(string windowId,DesktopWindow stepWindow,ExecutionPermit permit){
   if(!permit.SpansDesktop&&windowId!=null&&windowId!=(permit.Window==null?null:permit.Window.Id))
    throw new ArgumentException("Step window conflicts with execution authorization.");
   permit.Check(Windows);
   return permit.SpansDesktop?stepWindow:permit.Window;
  }
  internal Dictionary<string,string> ResolveFlowFrames(object value){
   var ids=FlowJson.Array(value);
   if(ids.Count<1||ids.Count>8)throw new ArgumentException("Provide 1..8 inspected frame IDs.");
   var frames=new Dictionary<string,string>();
   foreach(object id in ids){
    var frame=Resolve(new Dictionary<string,object>{{"frame_id",id}},true);
    if(frames.ContainsKey(frame.Display))throw new ArgumentException("Provide one frame per display.");
    frames.Add(frame.Display,frame.Id);
   }
   return frames;
  }
  internal Frame[] ResolvePathFrames(IEnumerable<string> ids){
   var frames=new List<Frame>();
   foreach(string id in ids){
    try{frames.Add(Resolve(new Dictionary<string,object>{{"frame_id",id}},true));}
    catch(ArgumentException){/* A stale reference cannot cover a path point. */}
   }
   return frames.ToArray();
  }
  internal string DisplayForStep(string action,Dictionary<string,object> arguments){
   if(action=="keyboard"){
    string id=FlowJson.Str(arguments,"window_id");
    var window=id==null?Windows.CurrentForeground():Windows.Resolve(id);
    arguments["window_id"]=window.Id;
    return System.Windows.Forms.Screen.FromHandle(window.Handle).DeviceName;
   }
   var point=action=="sequence"?PointerStep.Parse(arguments["steps"])[0].Points[0]:
    new System.Drawing.Point(FlowJson.Int(arguments,"x",0,-100000,100000),FlowJson.Int(arguments,"y",0,-100000,100000));
   var screen=System.Windows.Forms.Screen.FromPoint(point);
   if(!screen.Bounds.Contains(point)){
    var error=new ArgumentException("The first pointer point is outside the connected displays. Inspect a view and remap it.");
    error.Data["input_submitted"]=false;
    throw error;
   }
   return screen.DeviceName;
  }
  internal object AutomationBudget(string id,int planned){try{var frame=Resolve(new Dictionary<string,object>{{"frame_id",id}},true);double age=(DateTime.UtcNow-frame.CapturedUtc).TotalMilliseconds;return new{policy="fresh_observation",frame_id=id,source_captured_utc=frame.CapturedUtc.ToString("o"),age_ms=age,planned_duration_ms=planned,remaining_ms=Math.Max(0,ObservationLifetime.Milliseconds-age-planned)};}catch{return new{policy="fresh_observation",frame_id=id,available=false,planned_duration_ms=planned,remaining_ms=0};}}
  internal bool AutomationFrameFresh(string id,int planned){if(id==null||!engine.Running)return false;try{var frame=Resolve(new Dictionary<string,object>{{"frame_id",id}},true);return ObservationLifetime.Fits(frame.CapturedUtc,planned);}catch{return false;}}
  internal bool RecoveryFrameFresh(string id,string after){
   if(id==null||!engine.Running)return false;
   var frame=FindFrame(id);
   DateTimeOffset cutoff;
   return frame!=null&&ObservationLifetime.Fits(frame.CapturedUtc,0)&&DateTimeOffset.TryParse(after,out cutoff)&&frame.CapturedUtc>cutoff.UtcDateTime;
  }
 }
}
