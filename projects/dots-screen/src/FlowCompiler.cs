using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
namespace DotsScreen {
 public sealed class FlowCompiler {
  readonly FunctionLibrary library;string currentFunction;object currentRevision;
  int nextInvocation,currentInvocation;
  readonly List<Dictionary<string,object>> nodes=new List<Dictionary<string,object>>();
  readonly List<object> pinned=new List<object>();
  readonly HashSet<string> reportedPins=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  readonly Dictionary<string,Dictionary<string,object>> chosen=new Dictionary<string,Dictionary<string,object>>();
  public FlowCompiler(FunctionLibrary value){library=value;}
  public static void CheckDefinition(Dictionary<string,object> d){
   FlowJson.Keys(d,"name","description","parameters","steps","contract","coordinate_space","category","search_tags");FlowJson.Name(FlowJson.Str(d,"name"));if(d.ContainsKey("contract"))ToolkitLibrary.Contract(FlowJson.Obj(d["contract"]));
   if(d.ContainsKey("category"))PackagedRecipes.CheckCategory(FlowJson.Obj(d["category"]));
   RecipeSearch.Tags(d);
   CheckCoordinateSpace(FlowJson.Str(d,"coordinate_space"));
   if(CaptureApi.Json().Serialize(d).Length>65536)throw new ArgumentException("Definition limit64KiB.");FlowJson.Str(d,"description","");
   var parameters=d.ContainsKey("parameters")?FlowJson.Obj(d["parameters"]):new Dictionary<string,object>();
   if(parameters.Count>32)throw new ArgumentException("Parameter limit32.");
   foreach(var p in parameters){FlowJson.Name(p.Key);var spec=FlowJson.Obj(p.Value);FlowJson.Keys(spec,"type","required","default","minimum","maximum");if(!new[]{"number","integer","string","boolean","array","object"}.Contains(FlowJson.Str(spec,"type")))throw new ArgumentException("Unknown parameter type.");if(spec.ContainsKey("required")&&!(spec["required"] is bool))throw new ArgumentException("required must be boolean.");}
   CheckTree(FlowJson.Array(d["steps"]),0);
  }
  static void CheckTree(IList steps,int depth){
   if(depth>8||steps.Count<1||steps.Count>100)throw new ArgumentException("Block needs1..100 steps; depth<=8.");
   foreach(object raw in steps){var s=FlowJson.Obj(raw);string a=FlowJson.Str(s,"action");switch(a){
    case "pointer":FlowJson.Keys(s,"action","arguments","window_id","coordinate_space");FlowJson.Obj(s["arguments"]);break;
    case "keyboard":FlowJson.Keys(s,"action","arguments","window_id");FlowJson.Obj(s["arguments"]);break;
    case "sequence":FlowJson.Keys(s,"action","steps","window_id","coordinate_space");break;
    case "focus":
     FlowJson.Keys(s,"action","window_id","follow_window");
     if(s.ContainsKey("follow_window")&&!(s["follow_window"] is bool))throw new ArgumentException("follow_window must be true or false.");
     break;
    case "wait":FlowJson.Keys(s,"action","duration","unit");break;
    case "wait_until":FlowJson.Keys(s,"action","condition","timeout","unit","poll_ms");CheckCondition(FlowJson.Obj(s["condition"]));break;
    case "checkpoint":FlowJson.Keys(s,"action","message","settle","region","require_change","timeout_ms");break;
    case "call":FlowJson.Keys(s,"action","name","revision","arguments");FlowJson.Name(FlowJson.Str(s,"name"));break;
    case "repeat":FlowJson.Keys(s,"action","count","steps");CheckTree(FlowJson.Array(s["steps"]),depth+1);break;
    case "branch":FlowJson.Keys(s,"action","condition","then","else");CheckCondition(FlowJson.Obj(s["condition"]));CheckTree(FlowJson.Array(s["then"]),depth+1);if(s.ContainsKey("else")&&FlowJson.Array(s["else"]).Count>0)CheckTree(FlowJson.Array(s["else"]),depth+1);break;
    case "browser":FlowJson.Keys(s,"action","tool","arguments","target","save_as");if(!new[]{"browser_session","browser_action","browser_wait","browser_observe","browser_view","browser_history"}.Contains(FlowJson.Str(s,"tool")))throw new ArgumentException("Only Dots Net tools supported.");FlowJson.Obj(s["arguments"]);break;
    default:throw new ArgumentException("Unknown action: "+a);
   }}
  }
  public static void CheckCondition(Dictionary<string,object> c){
   switch(FlowJson.Str(c,"kind")){
    case "window_exists":case "foreground_process":
     FlowJson.Keys(c,"kind","query");
     if(String.IsNullOrWhiteSpace(FlowJson.Str(c,"query")))throw new ArgumentException("Nonempty window query required.");
     break;
    case "foreground_changed":
     FlowJson.Keys(c,"kind","owner_window_id");
     if(c.ContainsKey("owner_window_id")&&(FlowJson.Str(c,"owner_window_id")??"").Length!=32)
      throw new ArgumentException("owner_window_id must be an exact window ID from hands_windows.");
     break;
    case "window_visible":
     FlowJson.Keys(c,"kind","window_id");
     string windowId=FlowJson.Str(c,"window_id");
     if(windowId==null||windowId.Length!=32)throw new ArgumentException("window_visible needs an exact window_id from hands_windows.");
     break;
    case "last_result_equals":
     FlowJson.Keys(c,"kind","path","value");
     if(!c.ContainsKey("value"))throw new ArgumentException("Condition value required.");
     break;
    default:throw new ArgumentException("Condition kind must be window_exists, window_visible, foreground_process, foreground_changed or last_result_equals.");
   }
  }
  public static void CheckDependencies(FunctionLibrary lib,string name,List<string> stack,int revision=0,HashSet<string> visited=null){
   if(stack.Contains(name)||stack.Count>=8)throw new ArgumentException("Function cycle/depth rejected: "+name);
   if(visited==null)visited=new HashSet<string>();var row=lib.GetDefinitionRevision(name,revision);string key=name+"@"+row["revision"];if(!visited.Add(key))return;if(visited.Count>1000)throw new ArgumentException("Dependency graph limit1000.");stack.Add(name);
   var def=FlowJson.Obj(row["definition"]);WalkCalls(FlowJson.Array(def["steps"]),s=>CheckDependencies(lib,FlowJson.Str(s,"name"),stack,FlowJson.Int(s,"revision",0,0,Int32.MaxValue),visited));stack.RemoveAt(stack.Count-1);
  }
  public static bool References(Dictionary<string,object> definition,string name){bool found=false;WalkCalls(FlowJson.Array(definition["steps"]),call=>{if(String.Equals(FlowJson.Str(call,"name"),name,StringComparison.OrdinalIgnoreCase))found=true;});return found;}
  static void WalkCalls(IList steps,Action<Dictionary<string,object>> visit){foreach(object raw in steps){var s=FlowJson.Obj(raw);string a=FlowJson.Str(s,"action");if(a=="call")visit(s);if(a=="repeat")WalkCalls(FlowJson.Array(s["steps"]),visit);if(a=="branch"){WalkCalls(FlowJson.Array(s["then"]),visit);if(s.ContainsKey("else"))WalkCalls(FlowJson.Array(s["else"]),visit);}}}
  static object Substitute(object value,Dictionary<string,object> args,int depth=0){
   if(depth>24)throw new ArgumentException("Expression depth exceeded.");var d=value as Dictionary<string,object>;
   if(d!=null){
    if(d.ContainsKey("$param")){FlowJson.Keys(d,"$param");string key=FlowJson.Str(d,"$param");if(!args.ContainsKey(key))throw new ArgumentException("Missing parameter: "+key);return FlowJson.Copy(args[key]);}
    foreach(string op in new[]{"$add","$mul"})if(d.ContainsKey(op)){FlowJson.Keys(d,op);double n=op=="$add"?0:1;var terms=FlowJson.Array(d[op]);if(terms.Count<1||terms.Count>16)throw new ArgumentException("Expression needs1..16 terms.");foreach(object term in terms){var v=Substitute(term,args,depth+1);if(!(v is int)&&!(v is double)&&!(v is decimal))throw new ArgumentException("Numeric terms required.");n=op=="$add"?n+Convert.ToDouble(v):n*Convert.ToDouble(v);}if(Double.IsNaN(n)||Double.IsInfinity(n)||Math.Abs(n)>1000000000)throw new ArgumentException("Expression out of range.");if(n==Math.Truncate(n)&&n>=Int32.MinValue&&n<=Int32.MaxValue)return (int)n;return n;}
    return d.ToDictionary(p=>p.Key,p=>Substitute(p.Value,args,depth+1));
   }
   var list=value as IList;if(list!=null)return list.Cast<object>().Select(v=>Substitute(v,args,depth+1)).ToArray();return value;
  }
  Dictionary<string,object> Bind(Dictionary<string,object> def,Dictionary<string,object> args){
   var specs=def.ContainsKey("parameters")?FlowJson.Obj(def["parameters"]):new Dictionary<string,object>();if(args.Keys.Any(k=>!specs.ContainsKey(k)))throw new ArgumentException("Unknown parameter.");var bound=new Dictionary<string,object>();
   foreach(var p in specs){var spec=FlowJson.Obj(p.Value);object v;if(!args.TryGetValue(p.Key,out v)){if(spec.ContainsKey("default"))v=spec["default"];else throw new ArgumentException("Missing parameter: "+p.Key);}var expression=v as Dictionary<string,object>;if(expression!=null&&(expression.ContainsKey("$result")||expression.ContainsKey("$element"))){bound[p.Key]=new Dictionary<string,object>{{"$typed",new Dictionary<string,object>{{"spec",spec},{"value",v},{"name",p.Key}}}};continue;}string type=FlowJson.Str(spec,"type");bool numeric=v is int||v is double||v is decimal;bool ok=type=="integer"?v is int:type=="number"?numeric:type=="string"?v is string:type=="boolean"?v is bool:type=="array"?v is IList:v is Dictionary<string,object>;
    if(!ok)throw new ArgumentException("Wrong type: "+p.Key);if(numeric&&(Double.IsNaN(Convert.ToDouble(v))||Double.IsInfinity(Convert.ToDouble(v))||spec.ContainsKey("minimum")&&Convert.ToDouble(v)<Convert.ToDouble(spec["minimum"])||spec.ContainsKey("maximum")&&Convert.ToDouble(v)>Convert.ToDouble(spec["maximum"])))throw new ArgumentException("Parameter out of range: "+p.Key);bound[p.Key]=v;
   }return bound;
  }
  public static void CheckRuntimeParameter(Dictionary<string,object> spec,object value,string name){
   string type=FlowJson.Str(spec,"type");bool numeric=value is int||value is double||value is decimal;bool ok=type=="integer"?value is int:type=="number"?numeric:type=="string"?value is string:type=="boolean"?value is bool:type=="array"?value is IList:value is Dictionary<string,object>;
   if(!ok)throw new ArgumentException("Wrong runtime type for parameter "+name);
   if(numeric&&(Double.IsNaN(Convert.ToDouble(value))||Double.IsInfinity(Convert.ToDouble(value))||spec.ContainsKey("minimum")&&Convert.ToDouble(value)<Convert.ToDouble(spec["minimum"])||spec.ContainsKey("maximum")&&Convert.ToDouble(value)>Convert.ToDouble(spec["maximum"])))throw new ArgumentException("Runtime parameter out of range: "+name);
  }
  void Add(Dictionary<string,object> s){if(nodes.Count>=1000)throw new ArgumentException("Expanded step limit1000.");if(currentFunction!=null){s["_function_name"]=currentFunction;s["_function_revision"]=currentRevision;s["_function_invocation"]=currentInvocation;}nodes.Add(s);}
  void Expand(IList block,Dictionary<string,object> args,List<string> stack,string coordinateSpace){
   foreach(object raw in block){var s=FlowJson.Obj(Substitute(raw,args));string a=FlowJson.Str(s,"action");
    if(a=="call"){string name=FlowJson.Str(s,"name");if(stack.Contains(name)||stack.Count>=8)throw new ArgumentException("Function cycle/depth rejected.");int requested=FlowJson.Int(s,"revision",0,0,Int32.MaxValue);string pinKey=name+"@"+requested;Dictionary<string,object> row;if(!chosen.TryGetValue(pinKey,out row)){row=library.GetDefinitionRevision(name,requested);chosen[pinKey]=row;}var def=FlowJson.Obj(row["definition"]);if(reportedPins.Add(name+"@"+row["revision"]))pinned.Add(new{name=name,revision=row["revision"],contract=def.ContainsKey("contract")?def["contract"]:null});stack.Add(name);string previousFunction=currentFunction;object previousRevision=currentRevision;int previousInvocation=currentInvocation;currentFunction=name;currentRevision=row["revision"];currentInvocation=++nextInvocation;try{Expand(FlowJson.Array(def["steps"]),Bind(def,s.ContainsKey("arguments")?FlowJson.Obj(s["arguments"]):new Dictionary<string,object>()),stack,FlowJson.Str(def,"coordinate_space"));}finally{currentFunction=previousFunction;currentRevision=previousRevision;currentInvocation=previousInvocation;stack.RemoveAt(stack.Count-1);}
    }else if(a=="repeat"){int count=FlowJson.Int(s,"count",0,1,100);if(count==0)throw new ArgumentException("Repeat count required.");for(int i=0;i<count;i++)Expand(FlowJson.Array(s["steps"]),args,stack,coordinateSpace);
    }else if(a=="branch"){int at=nodes.Count;Add(new Dictionary<string,object>{{"action","branch"},{"condition",s["condition"]}});Expand(FlowJson.Array(s["then"]),args,stack,coordinateSpace);int jump=nodes.Count;Add(new Dictionary<string,object>{{"action","jump"}});nodes[at]["jump_false"]=nodes.Count;if(s.ContainsKey("else"))Expand(FlowJson.Array(s["else"]),args,stack,coordinateSpace);nodes[jump]["jump_to"]=nodes.Count;
    }else{ApplyCoordinateSpace(s,a,coordinateSpace);ValidateStep(s);Add(s);}
   }
  }
  public static int Duration(Dictionary<string,object>s,string key){object v;if(!s.TryGetValue(key,out v)||(!(v is int)&&!(v is double)&&!(v is decimal)))throw new ArgumentException(key+" needs a number.");string unit=FlowJson.Str(s,"unit","ms");double factor=unit=="ms"?1:unit=="s"?1000:unit=="m"?60000:0;double ms=Convert.ToDouble(v)*factor;if(factor==0||Double.IsNaN(ms)||Double.IsInfinity(ms)||ms<1||ms>600000)throw new ArgumentException("Wait1ms..10min; unit ms/s/m.");return (int)Math.Ceiling(ms);}
  static void CheckCoordinateSpace(string space){
   if(space!=null&&space!="desktop_pixels"&&space!="view_pixels"&&space!="view_normalized")
    throw new ArgumentException("coordinate_space must be desktop_pixels, view_pixels or view_normalized.");
  }
  static void ApplyCoordinateSpace(Dictionary<string,object> step,string action,string fallback){
   if(action!="pointer"&&action!="sequence")return;
   var target=action=="pointer"?FlowJson.Obj(step["arguments"]):step;
   if(action=="pointer"&&step.ContainsKey("coordinate_space")){
    string explicitSpace=FlowJson.Str(step,"coordinate_space");
    if(target.ContainsKey("coordinate_space")&&FlowJson.Str(target,"coordinate_space")!=explicitSpace)
     throw new ArgumentException("The pointer step and its arguments specify different coordinate spaces.");
    target["coordinate_space"]=explicitSpace;
    step.Remove("coordinate_space");
   }
   string space=FlowJson.Str(target,"coordinate_space",fallback);
   CheckCoordinateSpace(space);
   if(space=="desktop_pixels")target.Remove("coordinate_space");
   else if(space!=null)target["coordinate_space"]=space;
  }
  static void ValidateViewCoordinate(object value,string key,string space){
   if(!(value is int||value is double||value is decimal))throw new ArgumentException(key+" must be a number.");
   double number=Convert.ToDouble(value);
   if(Double.IsNaN(number)||number<0||number>(space=="view_normalized"?1:100000))
    throw new ArgumentException(key+" must be a finite coordinate in "+space+".");
  }
  internal static PointerStep[] ParseSequencePlan(Dictionary<string,object> step){
   string space=FlowJson.Str(step,"coordinate_space");
   if(space==null)return PointerStep.Parse(step["steps"]);
   return PointerStep.Parse(step["steps"],(x,y)=>{
    ValidateViewCoordinate(x,"x",space);
    ValidateViewCoordinate(y,"y",space);
    // The compiler uses the step count and timing. The runner maps points from the inspected view.
    return System.Drawing.Point.Empty;
   });
  }
  static void ValidateStep(Dictionary<string,object>s){
   string a=FlowJson.Str(s,"action");if(a=="wait")Duration(s,"duration");if(a=="wait_until"){Duration(s,"timeout");FlowJson.Int(s,"poll_ms",250,100,5000);}if(a=="sequence")ParseSequencePlan(s);
   if(a=="checkpoint"){
    if(s.ContainsKey("settle")&&!(s["settle"] is bool))throw new ArgumentException("Checkpoint settle must be true or false.");
    bool settles=s.ContainsKey("settle")&&Object.Equals(s["settle"],true);
    if(s.ContainsKey("require_change")&&(!settles||!s.ContainsKey("region")||!Object.Equals(s["require_change"],true)))
     throw new ArgumentException("Checkpoint require_change=true needs settle=true and an explicit region.");
    if(s.ContainsKey("timeout_ms")){
     if(!settles)throw new ArgumentException("Checkpoint timeout_ms needs settle=true.");
     FlowJson.Int(s,"timeout_ms",1800,250,5000);
    }
    if(s.ContainsKey("region")){
     if(!settles)throw new ArgumentException("Checkpoint region requires settle=true.");
     CaptureApi.CheckCheckpointRegion(FlowJson.Obj(s["region"]));
    }
   }
   if(a=="pointer"||a=="keyboard"){
    var d=FlowJson.Obj(s["arguments"]);if(d.ContainsKey("frame_id"))throw new ArgumentException("Input frame comes from the observed run, not saved coordinates.");string act=FlowJson.Str(d,"action");
    if(s.ContainsKey("window_id")){
     string window=FlowJson.Str(s,"window_id");
     if(window.Length!=32)throw new ArgumentException("window_id needs an exact ID from hands_windows.");
     if(d.ContainsKey("window_id")&&FlowJson.Str(d,"window_id")!=window)throw new ArgumentException("The step and its arguments specify different window IDs.");
    }
    if(a=="pointer"){
     FlowJson.Keys(d,"action","window_id","x","y","end_x","end_y","button","steps","duration_ms","modifiers","coordinate_space");if(!new[]{"move","click","double_click","drag","hold","scroll"}.Contains(act))throw new ArgumentException("Unknown pointer action.");string coordinateSpace=FlowJson.Str(d,"coordinate_space");
     foreach(string key in act=="drag"?new[]{"x","y","end_x","end_y"}:new[]{"x","y"}){
      object value;
      if(!d.TryGetValue(key,out value))throw new ArgumentException(key+" required.");
      if(coordinateSpace==null)FlowJson.Int(d,key,0,-100000,100000);
      else ValidateViewCoordinate(value,key,coordinateSpace);
     }FlowJson.Int(d,"duration_ms",400,HandsInput.MinimumDuration(act),2000);if(d.ContainsKey("button")&&!new[]{"left","right","middle"}.Contains(FlowJson.Str(d,"button")))throw new ArgumentException("Invalid button.");int wheel=FlowJson.Int(d,"steps",0,-20,20);if(act=="scroll"&&wheel==0)throw new ArgumentException("Scroll steps cannot be zero.");if(d.ContainsKey("modifiers"))HandsInput.ParseChord(FlowJson.Str(d,"modifiers")+"+A");
    }else{FlowJson.Keys(d,"action","window_id","text","chord");if(act=="key")HandsInput.ParseChord(FlowJson.Str(d,"chord"));else if(act!="text"||String.IsNullOrEmpty(FlowJson.Str(d,"text"))||FlowJson.Str(d,"text").Any(Char.IsControl))throw new ArgumentException("Printable text or key required.");}
   }
   if(a=="focus"&&String.IsNullOrEmpty(FlowJson.Str(s,"window_id")))throw new ArgumentException("Focus needs window_id.");
   if(a=="browser"){var args=FlowJson.Obj(s["arguments"]);if(args.ContainsKey("action_id"))throw new ArgumentException("Flow owns browser action_id; omit it.");ValidateBrowser(s);if(s.ContainsKey("save_as"))FlowJson.Name(FlowJson.Str(s,"save_as"));}
  }
  static bool Dynamic(object value){var d=value as Dictionary<string,object>;if(d!=null){if(d.ContainsKey("$result")||d.ContainsKey("$element"))return true;return d.Values.Any(Dynamic);}var a=value as IList;return a!=null&&a.Cast<object>().Any(Dynamic);}
  static void ValidateBrowser(Dictionary<string,object> step){
   string tool=FlowJson.Str(step,"tool");var schemas=BrowserBridge.Tools().Select(v=>FlowJson.Obj(FlowJson.Copy(v))).ToArray();var def=schemas.SingleOrDefault(d=>(string)d["name"]==tool);if(def==null)throw new ArgumentException("Dots Net schema unavailable: "+tool);
   var schema=FlowJson.Obj(def["inputSchema"]);var props=FlowJson.Obj(schema["properties"]);var args=FlowJson.Obj(step["arguments"]);
   foreach(var p in args){if(!props.ContainsKey(p.Key))throw new ArgumentException("Unknown Dots Net argument: "+p.Key);if(!Dynamic(p.Value))CheckSchema(FlowJson.Obj(props[p.Key]),p.Value,p.Key);}
   foreach(string required in FlowJson.Array(schema["required"]))if(!args.ContainsKey(required)&&required!="action_id"&&!(step.ContainsKey("target")&&new[]{"session_id","tab_id","frame_id","observation_id","ref"}.Contains(required)))throw new ArgumentException("Missing Dots Net argument: "+required);
  }
  static void CheckSchema(Dictionary<string,object> spec,object value,string name){
   string type=FlowJson.Str(spec,"type");bool numeric=value is int||value is double||value is decimal;
   bool ok=type=="string"?value is string:type=="boolean"?value is bool:type=="integer"?value is int:type=="number"?numeric:type=="array"?value is IList:value is Dictionary<string,object>;
   if(!ok)throw new ArgumentException("Invalid browser type for "+name);
   if(spec.ContainsKey("enum")&&!FlowJson.Array(spec["enum"]).Cast<object>().Any(v=>Object.Equals(v,value)))throw new ArgumentException("Invalid browser value for "+name);
   if(value is string&&spec.ContainsKey("maxLength")&&((string)value).Length>Convert.ToInt32(spec["maxLength"]))throw new ArgumentException("Browser string too long.");
   if(numeric&&(spec.ContainsKey("minimum")&&Convert.ToDouble(value)<Convert.ToDouble(spec["minimum"])||spec.ContainsKey("maximum")&&Convert.ToDouble(value)>Convert.ToDouble(spec["maximum"])))throw new ArgumentException("Browser number out of bounds.");
   var list=value as IList;if(list!=null){if(spec.ContainsKey("minItems")&&list.Count<Convert.ToInt32(spec["minItems"])||spec.ContainsKey("maxItems")&&list.Count>Convert.ToInt32(spec["maxItems"]))throw new ArgumentException("Browser array out of bounds.");if(spec.ContainsKey("items"))foreach(var v in list)CheckSchema(FlowJson.Obj(spec["items"]),v,name);}
  }
  public static object Batching(IEnumerable<Dictionary<string,object>> steps){
   var segments=new List<int>();int count=0;
   foreach(var step in steps){string action=FlowJson.Str(step,"action");
    bool boundary=new[]{"checkpoint","focus","branch","jump","wait_until"}.Contains(action)||action=="wait"&&Duration(step,"duration")>2000||action=="browser"&&new[]{"browser_view","browser_history"}.Contains(FlowJson.Str(step,"tool"));
    if(boundary){if(count>0)segments.Add(count);count=0;continue;}
    if(action=="pointer"||action=="keyboard")count++;
    else if(action=="sequence")count+=ParseSequencePlan(step).Length;
    else if(action=="browser"&&new[]{"browser_action","browser_session"}.Contains(FlowJson.Str(step,"tool")))count++;
   }if(count>0)segments.Add(count);
   return new{target_actions_per_activity=3,planned_action_counts=segments.ToArray(),short_activities=segments.Count(n=>n<3),meaning="Static planned counts, not executed or verified work. Waits and checkpoints do not pad the target. Branches split the estimate; browser session calls may be read-only. Aim to advance the task in one chain until the next action needs a new observation."};
  }
  public Dictionary<string,object> Compile(Dictionary<string,object>d,Dictionary<string,object>args){CheckDefinition(d);Expand(FlowJson.Array(d["steps"]),Bind(d,args),new List<string>(),FlowJson.Str(d,"coordinate_space"));return new Dictionary<string,object>{{"steps",nodes.ToArray()},{"pinned_functions",pinned.ToArray()},{"step_count",nodes.Count},{"batching",Batching(nodes)}};}
 }
}
