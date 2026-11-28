using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
namespace DotsScreen {
 public sealed class ActionPatternWatcher:IDisposable {
  sealed class Unit {public string Exact,Shape,Context,Session,Function;public DateTime Start,End;public List<string> Ids=new List<string>();public double Active;}
  sealed class Pattern {public string Id,Context,Kind,Match;public string[] Steps;public List<Unit[]> Hits=new List<Unit[]>();public int Last=-100;}
  readonly object gate=new object(),scanGate=new object();readonly string path;readonly DateTime? benchmarkStart;readonly string benchmarkKey;Timer timer;bool disposed,enabled=true;int interval=30,lookback=21600,minimum=3;string scanned,error;double scanMs;bool partial;
  Dictionary<string,object>[] candidates=new Dictionary<string,object>[0];Dictionary<string,object> reviews=new Dictionary<string,object>();
  FileSystemWatcher archiveWatch;
  bool watchAttempted;
  volatile bool watchWorking;
  long archiveGeneration, scannedGeneration=-1;
  DateTime nextExpiryUtc=DateTime.MaxValue;
  public ActionPatternWatcher(string benchmarkPath=null,DateTime? lowerBound=null){benchmarkStart=lowerBound;var scope=BenchmarkHarness.Active();benchmarkKey=scope==null?null:FlowJson.Str(scope,"study_id")+"/"+FlowJson.Str(scope,"condition");path=benchmarkPath??Path.Combine(ActivitySettings.Root,"watcher.json");try{if(File.Exists(path)){if(new FileInfo(path).Length>1048576)throw new IOException("Watcher cache exceeds1MiB.");var d=FlowJson.Obj(CaptureApi.Json().DeserializeObject(File.ReadAllText(path)));enabled=(bool)d["enabled"];interval=FlowJson.Int(d,"interval_seconds",30,30,300);lookback=FlowJson.Int(d,"lookback_seconds",21600,60,86400);minimum=FlowJson.Int(d,"min_repetitions",3,2,10);scanned=d["scanned_utc"]==null?null:FlowJson.Str(d,"scanned_utc");if(d.ContainsKey("partial_coverage"))partial=(bool)d["partial_coverage"];if(d.ContainsKey("last_scan_ms"))scanMs=Convert.ToDouble(d["last_scan_ms"]);candidates=FlowJson.Array(d["candidates"]).Cast<object>().Take(40).Select(FlowJson.Obj).ToArray();reviews=FlowJson.Obj(d["reviews"]);TrimReviews();}}catch(Exception e){enabled=true;interval=30;lookback=21600;minimum=3;candidates=new Dictionary<string,object>[0];reviews.Clear();error=e.Message;}}
  public void Start(){lock(gate){if(timer==null&&!disposed){WatchArchive();timer=new Timer(_=>{try{lock(gate){if(disposed||!enabled||scanned!=null&&(DateTime.UtcNow-DateTime.Parse(scanned).ToUniversalTime()).TotalSeconds<interval)return;}ScanIfNeeded();}catch(Exception e){lock(gate)error=e.Message;}},null,5000,30000);}}}
  void WatchArchive(){
   if(watchAttempted)return;
   watchAttempted=true;
   string directory=benchmarkStart==null?ActivitySettings.Root:Path.Combine(Path.GetDirectoryName(path),"trials");
   try{
    Directory.CreateDirectory(directory);
    archiveWatch=new FileSystemWatcher(directory,"*.json"){
     IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size
    };
    archiveWatch.Created+=ArchiveChanged;archiveWatch.Changed+=ArchiveChanged;archiveWatch.Deleted+=ArchiveChanged;
    archiveWatch.Renamed+=delegate(object sender,RenamedEventArgs args){ArchiveChanged(sender,args);ArchivePathChanged(args.OldFullPath);};
    archiveWatch.Error+=delegate{watchWorking=false;};
    watchWorking=true;
    archiveWatch.EnableRaisingEvents=true;
   }catch(IOException){watchWorking=false;}
    catch(UnauthorizedAccessException){watchWorking=false;}
    catch(ArgumentException){watchWorking=false;}
  }
  void ArchiveChanged(object sender,FileSystemEventArgs args){ArchivePathChanged(args.FullPath);}
  void ArchivePathChanged(string file){
   var folder=Path.GetDirectoryName(file);
   if(String.Equals(Path.GetFileName(folder),"records",StringComparison.OrdinalIgnoreCase))
    Interlocked.Increment(ref archiveGeneration);
  }
  static DateTime Time(Dictionary<string,object> r,string key){return DateTimeOffset.Parse((string)r[key]).UtcDateTime;}
  static string Hash(string s){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-","").Substring(0,24).ToLowerInvariant();}
  static string Value(Dictionary<string,object> r,string key){object v;return r.TryGetValue(key,out v)&&v!=null?Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture):"";}
  static string Clip(string s){return s.Length>160?s.Substring(0,160):s;}
  static Unit Make(Dictionary<string,object> r){
   string source=Value(r,"source"),action=Value(r,"action"),state=Value(r,"state");var d=r.ContainsKey("details")?r["details"] as Dictionary<string,object>:null;if(d==null)d=new Dictionary<string,object>();
   string context=source+":"+(source=="browser"?Value(r,"tab_id"):Value(r,"window_id"));if(context.EndsWith(":"))context+=Value(r,"display_id");
   var u=new Unit{Context=context,Session=Value(r,"activity_session_id"),Start=Time(r,"startedUtc"),End=r.ContainsKey("completedUtc")?Time(r,"completedUtc"):Time(r,"startedUtc"),Function=Value(r,"function_name")};u.Ids.Add(Value(r,"action_id"));u.Active=Math.Max(0,(u.End-u.Start).TotalMilliseconds);
   if(r.ContainsKey("parent_action_id"))return null;
   if(!new[]{"submitted","completed","succeeded"}.Contains(state)||new[]{"stop","wait","focus","cancellation_test"}.Contains(action)){u.Exact=u.Shape=null;return u;}
   if(u.Function!=""){u.Exact=u.Shape="call "+u.Function+"@"+Value(r,"function_revision");u.Session+="";return u;}
   string shape=action+":"+Value(d,"button")+":"+Clip(Value(d,"chord"))+":"+Clip(Value(d,"key"))+":"+Clip(Value(d,"modifiers"));
   // Text content, browser refs/URLs and paths are deliberately never copied.
   if(action=="sequence"){var steps=d.ContainsKey("submitted_steps")?d["submitted_steps"] as System.Collections.IList:null;shape+=steps==null?":path":":"+String.Join(",",steps.Cast<object>().Take(32).Select(v=>Value(FlowJson.Obj(v),"action")));}
   u.Shape=shape;u.Exact=shape+String.Join("",new[]{"x","y","end_x","end_y","steps","delta_x","delta_y","offset_x","offset_y","end_offset_x","end_offset_y"}.Where(d.ContainsKey).Select(k=>"|"+k+"="+Value(d,k)));
   // Browser references are ephemeral; even identical shapes need target review.
   return u;
  }
  public static object[] Analyze(IEnumerable<Dictionary<string,object>> records,int minimum=3){
   var units=new List<Unit>();Dictionary<string,object> previous=null;
   foreach(var r in records.Where(r=>new[]{"hands","browser"}.Contains(Value(r,"source"))).OrderBy(v=>Time(v,"startedUtc")).ThenBy(v=>Value(v,"action_id"))){var u=Make(r);if(u==null)continue;var last=units.LastOrDefault();if(last!=null&&u.Exact!=null&&u.Function!=""&&last.Exact==u.Exact&&last.Context==u.Context&&last.Session==u.Session&&previous!=null&&Value(previous,"run_id")!=""&&Value(previous,"run_id")==Value(r,"run_id")&&Value(previous,"function_invocation")==Value(r,"function_invocation")&&(u.Start-last.End).TotalSeconds<=30){last.End=u.End;last.Active+=u.Active;last.Ids.AddRange(u.Ids);}else units.Add(u);previous=r;}
   var patterns=new Dictionary<string,Pattern>();
   for(int i=0;i<units.Count;i++)for(int length=2;length<=6&&i+length<=units.Count;length++){
    var slice=units.Skip(i).Take(length).ToArray();if(slice.Any(u=>u.Exact==null)||slice.Any(u=>u.Context!=slice[0].Context||u.Session!=slice[0].Session)||slice.Skip(1).Where((u,k)=>(u.Start-slice[k].End).TotalSeconds>60).Any())break;
    if(slice.All(u=>u.Function!="")&&slice.Select(u=>u.Function).Distinct().Count()==1)continue;
    for(int mode=0;mode<2;mode++){if(mode==0&&slice[0].Context.StartsWith("browser:"))continue;var steps=slice.Select(u=>mode==0?u.Exact:u.Shape).ToArray();if(steps.Distinct().Count()<2)continue;string kind=slice.Any(u=>u.Function!="")?"composition_gap":"direct_sequence",match=mode==0?"same_recorded_geometry":"similar_action_shape",key=Hash(slice[0].Context+"|"+kind+"|"+match+"|"+String.Join("→",steps));Pattern p;if(!patterns.TryGetValue(key,out p))patterns[key]=p=new Pattern{Id=key,Context=slice[0].Context,Kind=kind,Match=match,Steps=steps};if(i>=p.Last){p.Hits.Add(slice);p.Last=i+length;}}
   }
   var qualified=patterns.Values.Where(p=>p.Hits.Count>=minimum).OrderByDescending(p=>(p.Steps.Length-1)*p.Hits.Count).ThenBy(p=>p.Match=="same_recorded_geometry"?0:1).ThenBy(p=>p.Id,StringComparer.Ordinal).ToArray();var selected=new List<Pattern>();var footprints=new Dictionary<Pattern,HashSet<string>>();
   foreach(var p in qualified){var starts=new HashSet<string>(p.Hits.Select(h=>h[0].Ids[0]));if(selected.Any(q=>q.Context==p.Context&&q.Steps.Length>=p.Steps.Length&&starts.Count(s=>footprints[q].Contains(s))>=starts.Count*.8))continue;selected.Add(p);footprints[p]=new HashSet<string>(p.Hits.SelectMany(h=>h).SelectMany(u=>u.Ids));if(selected.Count>=40)break;}
   return selected.Select(p=>(object)new{id=p.Id,kind=p.Kind,match=p.Match,context=p.Context,steps=p.Steps,occurrences=p.Hits.Count,first_utc=p.Hits.Min(h=>h[0].Start).ToString("o"),last_utc=p.Hits.Max(h=>h.Last().End).ToString("o"),observed_input_ms=Math.Round(p.Hits.Sum(h=>h.Sum(u=>u.Active)),2),potential_dispatch_reduction=(p.Steps.Length-1)*p.Hits.Count,functions=p.Hits[0].Where(u=>u.Function!="").Select(u=>u.Function).Distinct().ToArray(),examples=p.Hits.Take(3).Select(h=>new{started_utc=h[0].Start.ToString("o"),action_ids=h.SelectMany(u=>u.Ids).Take(24).ToArray(),review=h.SelectMany(u=>u.Ids).Take(6).Select(id=>new{tool="body_activity",arguments=new{action="details",action_id=id}}).ToArray()}).ToArray(),next_step=p.Kind=="composition_gap"?"Review repeated direct setup and function combinations; consider a nested function with verified prerequisites.":"Inspect targets and actual outcomes; consider a parameterized function only if the repeated sequence has the same purpose.",warning="Advisory repetition, not proof of wasted time or safe replay. Shape matches may be unrelated. Input duration excludes reasoning/network gaps and is not predicted time saved."}).ToArray();
  }
  void TrimReviews(){reviews=reviews.Where(p=>{try{return DateTimeOffset.Parse(Value(FlowJson.Obj(FlowJson.Copy(p.Value)),"reviewed_utc")).UtcDateTime>DateTime.UtcNow.AddDays(-7);}catch{return false;}}).OrderByDescending(p=>Value(FlowJson.Obj(FlowJson.Copy(p.Value)),"reviewed_utc")).Take(128).ToDictionary(p=>p.Key,p=>p.Value);}
  void Save(){TrimReviews();var value=new{enabled=enabled,interval_seconds=interval,lookback_seconds=lookback,min_repetitions=minimum,scanned_utc=scanned,partial_coverage=partial,last_scan_ms=scanMs,candidates=candidates,reviews=reviews};if(Encoding.UTF8.GetByteCount(CaptureApi.Json().Serialize(value))>1048576)throw new IOException("Watcher state exceeds1MiB; previous file preserved.");FlowJson.Write(path,value);}
  public void Scan(){Scan(force:true);}
  internal void ScanIfNeeded(){Scan(force:false);}
  void Scan(bool force){
   lock(scanGate){
    var scope=BenchmarkHarness.Active();
    if(benchmarkStart==null&&scope!=null||benchmarkStart!=null&&(scope==null||benchmarkKey!=FlowJson.Str(scope,"study_id")+"/"+FlowJson.Str(scope,"condition")))return;
    int seconds,min;long generation;
    DateTime end=DateTime.UtcNow;
    lock(gate){
     if(disposed||!force&&!enabled)return;
     WatchArchive();
     generation=Interlocked.Read(ref archiveGeneration);
     if(!force&&watchWorking&&generation==scannedGeneration&&end<nextExpiryUtc)return;
     seconds=lookback;min=minimum;
    }
    var clock=System.Diagnostics.Stopwatch.StartNew();
    DateTime start=end.AddSeconds(-seconds);
    bool truncated;
    var rows=benchmarkStart==null?ActivityArchive.TimingRows(start,end,out truncated):BenchmarkHarness.WatcherRows(start,end,out truncated);
    if(benchmarkStart!=null)rows=rows.Where(r=>Time(r,"startedUtc")>=benchmarkStart.Value).ToArray();
    var found=TimingHighlights.Rank(Analyze(rows,min).Concat(TimingHighlights.Analyze(rows,start,end)))
     .Select(item=>FlowJson.Obj(FlowJson.Copy(item))).ToArray();
    var expiry=rows.SelectMany(row=>new[]{Time(row,"startedUtc"),ActivityTiming.End(row)})
     .Where(time=>time>=start).Select(time=>time.AddSeconds(seconds)).DefaultIfEmpty(DateTime.MaxValue).Min();
    if(truncated)expiry=end;
    lock(gate){
     if(disposed)return;
     candidates=found;partial=truncated;scanned=end.ToString("o");scanMs=clock.Elapsed.TotalMilliseconds;error=null;
     Save();scannedGeneration=generation;nextExpiryUtc=expiry;
    }
   }
  }
  public object Summary(){lock(gate)return new{enabled=enabled,pending=candidates.Count(c=>!reviews.ContainsKey(Value(c,"id"))),scanned_utc=scanned,review=new{tool="body_watcher",arguments=new{action="list"}},meaning="Advisory automation opportunities; review at a natural checkpoint, never interrupt input or replay automatically."};}
  public object Request(Dictionary<string,object> args,FunctionLibrary library){FlowJson.Keys(args,"operation","action","id","enabled","interval_seconds","lookback_seconds","min_repetitions","offset","limit","function_name","revision","note");string action=FlowJson.Str(args,"action","status");if(action=="scan"){Scan();return Request(new Dictionary<string,object>{{"action","status"}},library);}lock(gate){
   if(action=="status")return new{ok=true,watcher=Summary(),interval_seconds=interval,lookback_seconds=lookback,min_repetitions=minimum,candidates=candidates.Length,last_scan_ms=scanMs,partial_coverage=partial,last_error=error,limits=new{scan_records=10000,scan_bytes=16777216,scan_files=1024,candidates=40,reviews=128,review_days=7,state_bytes=1048576},policy="Existing agent activity only; no physical input capture, screenshots, model calls, automatic function writes or execution. Repetition does not prove inefficiency."};
   if(action=="list"){int offset=FlowJson.Int(args,"offset",0,0,1000000),limit=FlowJson.Int(args,"limit",20,1,40);var pending=candidates.Where(c=>!reviews.ContainsKey(Value(c,"id"))).ToArray();return new{ok=true,opportunities=pending.Skip(offset).Take(limit).ToArray(),total=pending.Length,scanned_utc=scanned,partial_coverage=partial,next=offset+limit<pending.Length?(object)new{tool="body_watcher",arguments=new{action="list",offset=offset+limit,limit=limit}}:null};}
   if(action=="configure"){bool nextEnabled=enabled;if(args.ContainsKey("enabled")){if(!(args["enabled"] is bool))throw new ArgumentException("enabled must be boolean.");nextEnabled=(bool)args["enabled"];}int period=FlowJson.Int(args,"interval_seconds",interval,30,300),window=FlowJson.Int(args,"lookback_seconds",lookback,60,86400),repeats=FlowJson.Int(args,"min_repetitions",minimum,2,10);if(enabled!=nextEnabled||lookback!=window||minimum!=repeats)Interlocked.Increment(ref archiveGeneration);enabled=nextEnabled;interval=period;lookback=window;minimum=repeats;Save();return Request(new Dictionary<string,object>{{"action","status"}},library);}
   if(action=="dismiss"||action=="resolve"){string id=FlowJson.Str(args,"id");if(!candidates.Any(c=>Value(c,"id")==id))throw new ArgumentException("Unknown current opportunity ID; list again.");string name=FlowJson.Str(args,"function_name");int revision=FlowJson.Int(args,"revision",0,0,Int32.MaxValue);if(action=="resolve"){if(revision<1)throw new ArgumentException("Resolve requires tested exact function revision.");library.GetDefinitionRevision(name,revision);}reviews[id]=new{state=action=="resolve"?"resolved":"dismissed",reviewed_utc=DateTime.UtcNow.ToString("o"),function_name=name,revision=revision,note=FlowJson.Str(args,"note","")};Save();return new{ok=true,id=id,state=action,meaning="Agent review recorded, not independent certification. Similar new patterns can still be suggested."};}
   throw new ArgumentException("Use status/list/scan/configure/dismiss/resolve.");
  }}
  public void Dispose(){lock(gate){disposed=true;if(timer!=null)timer.Dispose();if(archiveWatch!=null)archiveWatch.Dispose();}}
 }
}
