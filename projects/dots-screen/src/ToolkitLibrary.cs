using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
namespace DotsScreen {
 // Maps are agent-authored knowledge, never executable targets or input permits.
 public sealed class ToolkitLibrary {
  readonly FunctionLibrary library;
  string Root {get{return Path.Combine(library.Root,"toolkits");}}
  public ToolkitLibrary(FunctionLibrary functions){library=functions;Directory.CreateDirectory(Root);}
  string Folder(string name){return Path.Combine(Root,FlowJson.Name(name));}
  int[] Versions(string name){string folder=Folder(name);return Directory.Exists(folder)?Directory.EnumerateFiles(folder,"*.json").Select(FunctionLibrary.StoredRevisionNumber).Where(revision=>revision>0).OrderBy(v=>v).ToArray():new int[0];}
  string[] Names(){return Directory.GetDirectories(Root).Select(Path.GetFileName).Where(n=>Versions(n).Length>0).OrderBy(n=>n,StringComparer.Ordinal).ToArray();}
  static void Text(Dictionary<string,object> d,string key,bool required=false){string value=FlowJson.Str(d,key);if(required&&String.IsNullOrWhiteSpace(value))throw new ArgumentException(key+" is required.");}
  static void Strings(Dictionary<string,object> d,string key){if(!d.ContainsKey(key))return;var values=FlowJson.Array(d[key]);if(values.Count>32||values.Cast<object>().Any(v=>!(v is string)||((string)v).Length>1000))throw new ArgumentException(key+" needs <=32 bounded strings.");}
  public static void Contract(Dictionary<string,object> c){FlowJson.Keys(c,"purpose","preconditions","postconditions","verification","recovery","assumptions");Text(c,"purpose",true);foreach(string key in new[]{"preconditions","postconditions","verification","recovery","assumptions"})Strings(c,key);}
  static void Evidence(Dictionary<string,object> e){FlowJson.Keys(e,"action_id","run_id","evidence_id","checked_utc","note");foreach(string key in e.Keys)Text(e,key);DateTimeOffset time;if(!e.ContainsKey("checked_utc")||!DateTimeOffset.TryParse(FlowJson.Str(e,"checked_utc"),out time))throw new ArgumentException("Evidence requires checked_utc timestamp.");if(!new[]{"action_id","run_id","evidence_id"}.Any(k=>!String.IsNullOrWhiteSpace(FlowJson.Str(e,k))))throw new ArgumentException("Evidence needs action_id, run_id or evidence_id.");}
  void Validate(Dictionary<string,object> d){
   FlowJson.Keys(d,"name","description","kind","environment","phase","controls");FlowJson.Name(FlowJson.Str(d,"name"));Text(d,"description");
   if(!new[]{"desktop","browser"}.Contains(FlowJson.Str(d,"kind")))throw new ArgumentException("kind must be desktop or browser.");
   if(!new[]{"exploring","ready","needs_revalidation"}.Contains(FlowJson.Str(d,"phase")))throw new ArgumentException("phase must be exploring, ready or needs_revalidation.");
   var environment=FlowJson.Obj(d["environment"]);FlowJson.Keys(environment,"application","url_pattern","version","layout","assumptions");Text(environment,"application",true);foreach(string key in new[]{"url_pattern","version","layout"})Text(environment,key);Strings(environment,"assumptions");
   var controls=FlowJson.Array(d["controls"]);if(controls.Count>200)throw new ArgumentException("At most200 controls per map; split large environments into named maps.");var ids=new HashSet<string>();
   foreach(object raw in controls){var c=FlowJson.Obj(raw);FlowJson.Keys(c,"id","label","status","target","contract","functions","evidence");if(!ids.Add(FlowJson.Name(FlowJson.Str(c,"id"))))throw new ArgumentException("Duplicate control ID.");Text(c,"label",true);string status=FlowJson.Str(c,"status");if(!new[]{"discovered","candidate","verified","needs_revalidation"}.Contains(status))throw new ArgumentException("Unknown control status.");Contract(FlowJson.Obj(c["contract"]));
    var t=FlowJson.Obj(c["target"]);FlowJson.Keys(t,"strategy","description","anchor","role","name","css");if(!new[]{"desktop_relative","dom","visual"}.Contains(FlowJson.Str(t,"strategy")))throw new ArgumentException("Unknown target strategy.");Text(t,"description",true);foreach(string key in new[]{"anchor","role","name","css"})Text(t,key);
    var functions=c.ContainsKey("functions")?FlowJson.Array(c["functions"]):new object[0];if(functions.Count>32)throw new ArgumentException("Too many function links.");foreach(object value in functions){var f=FlowJson.Obj(value);FlowJson.Keys(f,"name","revision");if(!f.ContainsKey("revision"))throw new ArgumentException("Function link needs an exact revision.");library.GetDefinitionRevision(FlowJson.Name(FlowJson.Str(f,"name")),FlowJson.Int(f,"revision",0,1,Int32.MaxValue));}
    var evidence=c.ContainsKey("evidence")?FlowJson.Array(c["evidence"]):new object[0];if(evidence.Count>32)throw new ArgumentException("Too many evidence links.");foreach(object value in evidence)Evidence(FlowJson.Obj(value));if(status=="verified"&&(functions.Count==0||evidence.Count==0))throw new ArgumentException("Verified control needs a pinned function and verification evidence.");
   }
   if(CaptureApi.Json().Serialize(d).Length>65536)throw new ArgumentException("Map limit64KiB.");
  }
  Dictionary<string,object> Get(string name,int revision){
   if(revision==0){var versions=Versions(name);if(versions.Length==0)throw new ArgumentException("Unknown toolkit: "+name);revision=versions.Last();}
   string path=Path.Combine(Folder(name),revision.ToString("D10")+".json");
   if(!File.Exists(path))throw new ArgumentException("Unknown toolkit revision.");
   if(new FileInfo(path).Length>262144)throw new IOException("Toolkit revision exceeds bounded payload.");
   return CaptureApi.Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
  }
  static object Summary(Dictionary<string,object> row){
   var definition=FlowJson.Obj(row["definition"]);
   return new{name=definition["name"],description=FlowJson.Str(definition,"description",""),kind=definition["kind"],
    phase=definition["phase"],revision=row["revision"],controls=FlowJson.Array(definition["controls"]).Count,savedUtc=row["savedUtc"]};
  }
  public object Request(Dictionary<string,object> args){lock(library.SyncRoot)using(library.Lock()){
   FlowJson.Keys(args,"operation","action","name","revision","expected_revision","definition","query","offset","limit","note");string action=FlowJson.Str(args,"action","list"),name=FlowJson.Str(args,"name");int offset=FlowJson.Int(args,"offset",0,0,Int32.MaxValue),limit=FlowJson.Int(args,"limit",50,1,100);
   if(action=="templates")return Templates();
   if(action=="list"){
    string query=FlowJson.Str(args,"query","");
    var names=Names();
    int total=names.Length;
    object[] page;
    if(query.Length==0){page=names.Skip(offset).Take(limit).Select(n=>Summary(Get(n,0))).ToArray();}
    else{
     var rows=names.Select(n=>Get(n,0)).Where(r=>CaptureApi.Json().Serialize(r["definition"]).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
     total=rows.Length;
     page=rows.Skip(offset).Take(limit).Select(Summary).ToArray();
    }
    return new{ok=true,toolkits=page,total,next=page.Length>0&&offset+page.Length<total?(object)new{tool="body_toolkit",arguments=new{action="list",query,offset=offset+page.Length,limit}}:null};
   }
   if(action=="get"){
    int revision=FlowJson.Int(args,"revision",0,0,Int32.MaxValue);
    var versions=Versions(name);
    if(versions.Length==0)throw new ArgumentException("Unknown toolkit: "+name);
    return new{ok=true,toolkit=Get(name,revision==0?versions.Last():revision),versions=versions.Reverse().Skip(offset).Take(limit).ToArray(),meaning="Agent-authored map and verification claims; not live state. Reobserve targets and check contracts before execution."};
   }
   if(action=="save"){
    var d=FlowJson.Obj(FlowJson.Copy(args["definition"]));BenchmarkHarness.WriteAllowed(FlowJson.Str(d,"name"));Validate(d);name=FlowJson.Str(d,"name");var versions=Versions(name);int latest=versions.LastOrDefault();if(FlowJson.Int(args,"expected_revision",-1,0,Int32.MaxValue)!=latest)throw new ArgumentException("REVISION_CONFLICT: expected_revision must equal current "+latest);string note=FlowJson.Str(args,"note","");var row=new Dictionary<string,object>{{"revision",checked(latest+1)},{"definition",d},{"savedUtc",DateTime.UtcNow.ToString("o")},{"note",note}};FlowJson.Write(Path.Combine(Folder(name),(latest+1).ToString("D10")+".json"),row);library.ToolkitChanged();return new{ok=true,toolkit=row};
   }
   if(action=="delete"){BenchmarkHarness.DeleteAllowed();var current=Get(name,0);if(FlowJson.Int(args,"expected_revision",-1,0,Int32.MaxValue)!=Convert.ToInt32(current["revision"]))throw new ArgumentException("REVISION_CONFLICT.");FunctionLibrary.DeleteRevisionFiles(Folder(name));library.ToolkitChanged();return new{ok=true,deleted=name};}
   throw new ArgumentException("Use list/get/save/delete/templates.");
  }}
  public bool References(string function){foreach(string name in Names())foreach(int revision in Versions(name))foreach(object raw in FlowJson.Array(FlowJson.Obj(Get(name,revision)["definition"])["controls"])){var c=FlowJson.Obj(raw);if(c.ContainsKey("functions")&&FlowJson.Array(c["functions"]).Cast<object>().Any(v=>String.Equals(FlowJson.Str(FlowJson.Obj(v),"name"),function,StringComparison.OrdinalIgnoreCase)))return true;}return false;}
  public static object Templates(){return new{ok=true,workflow=new[]{"inspect environment and search existing maps/functions","explore task-relevant controls on disposable content","build small parameterized functions with contracts","verify actual outcome and link exact revision/evidence","compose functions; inspect unexpected state before recovery","save a corrected revision only after verification; revalidate on environment changes"},map=new{name="example.editor",description="Task-relevant tools",kind="desktop",phase="exploring",environment=new{application="Example editor",layout="Describe window geometry and anchors",assumptions=new[]{"Reobserve after resize or tool changes"}},controls=new[]{new{id="select_tool",label="Select tool",status="discovered",target=new{strategy="desktop_relative",description="Locate tool in current toolbar",anchor="toolbar"},contract=new{purpose="Select the required tool",preconditions=new[]{"Correct application and document visible"},postconditions=new[]{"Required tool visibly selected"},verification=new[]{"Inspect selection indicator in new source pixels"},recovery=new[]{"Inspect and close unexpected popups before retrying"},assumptions=new[]{"Coordinates depend on observed layout"}},functions=new object[0],evidence=new object[0]}}},browser_target=new{strategy="dom",description="Reveal settings from current navigation",role="button",name="Settings"},meaning="Templates are knowledge only. verified is an agent claim requiring pinned function and evidence links, not automatic certification. No targets execute from maps. Maps/functions persist without automatic eviction; shared library soft warning applies."};}
 }
}
