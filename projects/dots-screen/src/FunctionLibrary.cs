using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace DotsScreen {
 public static class FlowJson {
  public static Dictionary<string,object> Obj(object value){var d=value as Dictionary<string,object>;if(d==null)throw new ArgumentException("Expected a JSON object.");return d;}
  public static IList Array(object value){var a=value as IList;if(a==null)throw new ArgumentException("Expected a JSON array.");return a;}
  public static string Str(Dictionary<string,object> d,string key,string fallback=null){object v;if(!d.TryGetValue(key,out v))return fallback;var s=v as string;if(s==null||s.Length>1000)throw new ArgumentException(key+" must be a bounded string.");return s;}
  public static int Int(Dictionary<string,object> d,string key,int fallback,int min,int max){object v;if(!d.TryGetValue(key,out v))return fallback;if(!(v is int)||(int)v<min||(int)v>max)throw new ArgumentException(key+" must be an integer in "+min+".."+max+".");return (int)v;}
  public static void Keys(Dictionary<string,object>d,params string[] keys){foreach(var k in d.Keys)if(!keys.Contains(k))throw new ArgumentException("Unexpected field: "+k);}
  public static object Copy(object o){return CaptureApi.Json().DeserializeObject(CaptureApi.Json().Serialize(o));}
  internal static StreamReader OpenSnapshot(string path){return new StreamReader(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete));}
  internal static string ReadText(string path){using(var reader=OpenSnapshot(path))return reader.ReadToEnd();}
  public static void Write(string path,object value){WriteText(path,CaptureApi.Json().Serialize(value));}
  internal static void WriteText(string path,string text){Directory.CreateDirectory(Path.GetDirectoryName(path));string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(tmp,text,new System.Text.UTF8Encoding(false));if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);}finally{if(File.Exists(tmp))File.Delete(tmp);}}
  public static string Name(string value){if(value==null||!Regex.IsMatch(value,@"^[a-zA-Z][a-zA-Z0-9_.-]{0,79}$"))throw new ArgumentException("Name must start with a letter and contain <=80 letters/digits/._-.");return value;}
 }
 public sealed class FunctionLibrary {
  readonly object gate=new object();readonly string ownerRoot;string directory {get{return Path.Combine(Root,"functions");}}Dictionary<string,object> provisional;
  long revisionGeneration;
  internal long RevisionGeneration {get{return System.Threading.Interlocked.Read(ref revisionGeneration);}}
  long toolkitGeneration;
  internal long ToolkitGeneration {get{return System.Threading.Interlocked.Read(ref toolkitGeneration);}}
  internal void ToolkitChanged(){System.Threading.Interlocked.Increment(ref toolkitGeneration);}
  public string Root {get{return BenchmarkHarness.LibraryRoot(ownerRoot);}}
  public FunctionLibrary(){ownerRoot=Environment.GetEnvironmentVariable("DOTS_BODY_AUTOMATIONS_PATH")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dots-screen","automations");Directory.CreateDirectory(directory);using(var mutex=Lock()){string legacy=Path.Combine(Root,"functions.json");if(File.Exists(legacy)){if(new FileInfo(legacy).Length>16777216)throw new IOException("Legacy library is unexpectedly large; migration requires review.");var data=FlowJson.Obj(CaptureApi.Json().DeserializeObject(File.ReadAllText(legacy)));foreach(var item in data)foreach(object raw in FlowJson.Array(item.Value)){var row=FlowJson.Obj(raw);string path=RevisionPath(item.Key,Convert.ToInt32(row["revision"]));if(!File.Exists(path))FlowJson.Write(path,row);}File.Move(legacy,legacy+".migrated-"+Guid.NewGuid().ToString("N"));}}}
  sealed class Lease:IDisposable{readonly System.Threading.Mutex mutex;public Lease(string root){using(var sha=System.Security.Cryptography.SHA256.Create()){string id=Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(root))).Replace('/','_');mutex=new System.Threading.Mutex(false,"Local\\DotsFunctions-"+id);}try{mutex.WaitOne();}catch(System.Threading.AbandonedMutexException){}}public void Dispose(){mutex.ReleaseMutex();mutex.Dispose();}}
  internal object SyncRoot {get{return gate;}}
  internal IDisposable Lock(){return new Lease(Root);}
  string RevisionPath(string name,int revision){return Path.Combine(directory,FlowJson.Name(name),revision.ToString("D10")+".json");}
  internal bool ShowPackaged {get{return String.Equals(Root,ownerRoot,StringComparison.OrdinalIgnoreCase);}}
  string[] Names(bool includePackaged=true){
   var names=Directory.Exists(directory)?Directory.GetDirectories(directory).Select(Path.GetFileName)
    .Where(n=>Directory.EnumerateFiles(Path.Combine(directory,n),"*.json").Any(path=>StoredRevisionNumber(path)>0)):Enumerable.Empty<string>();
   if(includePackaged&&ShowPackaged)names=names.Concat(PackagedRecipes.Names);
   return names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
  }
  internal static int StoredRevisionNumber(string path){
   string value=Path.GetFileNameWithoutExtension(path);
   int revision;
   return Int32.TryParse(value,out revision)&&revision>0&&revision.ToString("D10")==value?revision:0;
  }
  internal static void DeleteRevisionFiles(string folder){
   foreach(string path in Directory.EnumerateFiles(folder,"*.json").Where(path=>StoredRevisionNumber(path)>0))File.Delete(path);
   if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder);
  }
  int[] StoredRevisions(string name){
   string dir=Path.Combine(directory,FlowJson.Name(name));
   if(!Directory.Exists(dir))return new int[0];
   return Directory.EnumerateFiles(dir,"*.json").Select(StoredRevisionNumber)
    .Where(revision=>revision>0).OrderBy(revision=>revision).ToArray();
  }
  internal IEnumerable<string> RecipeNames(string origin){
   return origin=="packaged"&&ShowPackaged?PackagedRecipes.Names:Names(origin!="saved");
  }
  Dictionary<string,object> Packaged(string name){return ShowPackaged?PackagedRecipes.Get(name):null;}
  internal Dictionary<string,object> GetPackagedRevision(string name){
   lock(gate){
    var packaged=Packaged(name);
    if(packaged==null)return null;
    int first=StoredRevisions(name).FirstOrDefault();
    if(first!=0){
     var stored=ReadRevision(name,first,false);
     if(FlowJson.Str(stored,"origin","saved")=="packaged")return stored;
    }
    return packaged;
   }
  }
  int[] RevisionNumbers(string name){
   var stored=StoredRevisions(name);
   if(stored.Length!=0)return stored;
   var bundled=Packaged(name);
   return bundled==null?stored:new[]{Convert.ToInt32(bundled["revision"])};
  }
  public Dictionary<string,object> Get(string name,int revision=0){return ReadRevision(name,revision,true);}
  internal Dictionary<string,object> GetDefinitionRevision(string name,int revision=0){return ReadRevision(name,revision,false);}
  Dictionary<string,object> ReadRevision(string name,int revision,bool includeEvidence){
   lock(gate){
    name=FlowJson.Name(name);
    if(provisional!=null&&(string)FlowJson.Obj(provisional["definition"])["name"]==name&&(revision==0||revision==Convert.ToInt32(provisional["revision"])))
     return FlowJson.Obj(FlowJson.Copy(provisional));
    string file=revision==0?null:RevisionPath(name,revision);
    if(file==null||!File.Exists(file)){
     var versions=StoredRevisions(name);
     if(versions.Length!=0){
      if(revision!=0)throw new ArgumentException("Unknown revision.");
      file=RevisionPath(name,versions.Last());
     }else{
      var packaged=Packaged(name);
      if(packaged==null)throw new ArgumentException("Unknown function: "+name);
      if(revision!=0&&revision!=Convert.ToInt32(packaged["revision"]))throw new ArgumentException("Unknown revision.");
      if(includeEvidence)packaged["retained_evidence"]=new object[0];
      return packaged;
     }
    }
    if(!File.Exists(file))throw new ArgumentException("Unknown revision.");
    if(new FileInfo(file).Length>262144)throw new IOException("Revision file exceeds bounded payload.");
    var row=CaptureApi.Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(file));
    if(includeEvidence){
     string evidence=Path.Combine(Root,"evidence",name,Convert.ToString(row["revision"]));
     row["retained_evidence"]=Directory.Exists(evidence)?Directory.GetFiles(evidence,"*.json").Select(path=>{
      var entry=CaptureApi.Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
      entry["view"]=new{tool="body_activity",arguments=new{action="retained_image",function_name=name,revision=row["revision"],evidence_id=entry["evidence_id"]}};
      return entry;
     }).ToArray():new Dictionary<string,object>[0];
    }
    return row;
   }
  }
  public object List(string query="",int offset=0,int limit=100,string programType="",string program=""){
   lock(gate){
    PackagedRecipes.CheckFilter(programType);
    var names=Names().Where(k=>k.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0);
    if(programType==""&&program=="")names=names.Skip(offset).Take(limit);
    var rows=names.Select(name=>{
     var row=ReadRevision(name,0,false);
     var definition=FlowJson.Obj(row["definition"]);
     var category=definition.ContainsKey("category")?FlowJson.Obj(definition["category"]):null;
     return new{name,revision=row["revision"],description=FlowJson.Str(definition,"description",""),
      savedUtc=row["savedUtc"],origin=FlowJson.Str(row,"origin","saved"),category};
    }).Where(r=>PackagedRecipes.Matches(r.category,programType,program));
    if(programType!=""||program!="")rows=rows.Skip(offset).Take(limit);
    return rows.Select(r=>new{r.name,r.revision,r.description,r.savedUtc,r.origin,r.category,versions=RevisionNumbers(r.name).Length}).ToArray();
   }
  }
  public object Versions(string name,int offset=0,int limit=100){lock(gate)return RevisionNumbers(name).OrderByDescending(n=>n).Skip(offset).Take(limit).Select(n=>{var d=GetDefinitionRevision(name,n);return new{revision=d["revision"],savedUtc=d["savedUtc"],note=d["note"]};}).ToArray();}
  public object Status(){lock(gate){long bytes=Directory.GetFiles(Root,"*",SearchOption.AllDirectories).Sum(p=>new FileInfo(p).Length),warning=ActivitySettings.Load().function_warning_mib*1048576L;return new{function_count=Names().Length,packaged_recipe_error=ShowPackaged?PackagedRecipes.LoadError:null,bytes=bytes,soft_warning_bytes=warning,warning=bytes>=warning?"Saved library exceeds its soft warning. Nothing is evicted; prune/export only when explicitly requested.":null,storage="Individual immutable revision files; no count or total-byte hard quota. Disk/write errors reject without losing the previous revision."};}}
  public object Save(Dictionary<string,object> definition,int expected,string note){
   lock(gate)using(var mutex=Lock()){
    definition=FlowJson.Obj(FlowJson.Copy(definition));
    string name=FlowJson.Name(FlowJson.Str(definition,"name"));
    BenchmarkHarness.WriteAllowed(name);
    FlowCompiler.CheckDefinition(definition);
    if(note==null||note.Length>1000)throw new ArgumentException("Note limit1000 characters.");
    var stored=StoredRevisions(name);
    var original=stored.Length==0?Packaged(name):null;
    int latest=stored.Length==0?(original==null?0:Convert.ToInt32(original["revision"])):stored.Last();
    if(expected!=latest)throw new ArgumentException("REVISION_CONFLICT: expected_revision must equal current "+latest);
    int revision=checked(latest+1);
    var row=new Dictionary<string,object>{{"revision",revision},{"definition",definition},
     {"savedUtc",DateTime.UtcNow.ToString("o")},{"note",note}};
    provisional=row;
    try{
     FlowCompiler.CheckDependencies(this,name,new List<string>());
     if(original!=null)FlowJson.Write(RevisionPath(name,latest),original);
     FlowJson.Write(RevisionPath(name,revision),row);
     System.Threading.Interlocked.Increment(ref revisionGeneration);
    }finally{provisional=null;}
    return FlowJson.Copy(row);
   }
  }
  public object Delete(string name,int expected){BenchmarkHarness.DeleteAllowed();lock(gate)using(var mutex=Lock()){var row=GetDefinitionRevision(name);if(GetPackagedRevision(name)!=null||FlowJson.Str(row,"origin","saved")=="packaged")throw new InvalidOperationException("This recipe ships with Dots Body. Roll back to its original revision to restore it.");if(Convert.ToInt32(row["revision"])!=expected)throw new ArgumentException("REVISION_CONFLICT.");if(new ToolkitLibrary(this).References(name))throw new ArgumentException("Function is referenced by a retained toolkit revision.");foreach(string other in Names().Where(n=>!String.Equals(n,name,StringComparison.OrdinalIgnoreCase)))foreach(int version in RevisionNumbers(other)){bool references=FlowCompiler.References(FlowJson.Obj(GetDefinitionRevision(other,version)["definition"]),name);if(references)throw new ArgumentException("Function is referenced by a retained definition.");}string dir=Path.GetDirectoryName(RevisionPath(name,1));DeleteRevisionFiles(dir);System.Threading.Interlocked.Increment(ref revisionGeneration);return new{deleted=name};}}
  public static object Templates(){return new{recipe_metadata=new{question="Which actual app or native system are you working in? Use the program name that you verified.",category=new{program_type="desktop_app, browser_app, or native_system",program="Observed app name, for example Microsoft Paint",activity="What the procedure does"},search_tags="Use a few short phrases a future worker would search for."},activity_execution=new{policy="bounded_activity",window_id="<observed exact window ID>",note="Omitted region covers the window area on the inspected display. Default and maximum lifetime300s. Aim for3+ useful actions; compose tested smaller functions. Inspect final results."},format="Structured JSON, no scripts. $param references typed parameters. $add/$mul provide bounded numeric expressions. Compile pins called revisions.",actions=new[]{"pointer","keyboard","sequence","focus","wait","wait_until","checkpoint","call","repeat","branch","browser"},stroke=new{action="sequence",steps=new object[]{new{action="stroke",duration_ms=800,points=new Dictionary<string,object>{{"$param","points"}}}}},wait=new{action="wait",duration=2,unit="s"},call=new{action="call",name="draw.path",arguments=new{points=new object[]{new{x=700,y=500},new{x=730,y=470},new{x=760,y=500}}}},browser=new{action="browser",tool="browser_action",target=new Dictionary<string,object>{{"$element",new{from="observed",name="Search",role="button"}}},arguments=new{action="click"}},checkpoint=new{action="checkpoint",message="Inspect fresh pixels before continuing"},limits=new{functionCount="No fixed count limit",revisions="No fixed count limit",expandedSteps=1000,repeatCount=100,waitSeconds=600,runSeconds=1800,activeRuns=1}};}
 }
}
