using System;using System.IO;using System.Linq;using System.Collections.Generic;using DotsScreen;
class ToolkitChecks {
 static Dictionary<string,object> O(object v){return FlowJson.Obj(FlowJson.Copy(v));}
 static Dictionary<string,object> D(string s){return CaptureApi.Json().Deserialize<Dictionary<string,object>>(s);}
 static void Check(bool b,string message){if(!b)throw new Exception(message);}
 static void Reject(Action f){bool rejected=false;try{f();}catch(ArgumentException){rejected=true;}Check(rejected,"Invalid mutation accepted");}
 static object Request(ToolkitLibrary t,string action,params object[] pairs){var args=new Dictionary<string,object>{{"action",action}};for(int i=0;i<pairs.Length;i+=2)args[(string)pairs[i]]=pairs[i+1];return t.Request(args);}
 static int Main(){string root=Path.Combine(Path.GetTempPath(),"dots-toolkit-"+Guid.NewGuid().ToString("N"));Environment.SetEnvironmentVariable("DOTS_BODY_AUTOMATIONS_PATH",Path.Combine(root,"automations"));Environment.SetEnvironmentVariable("DOTS_BODY_ACTIVITY_PATH",Path.Combine(root,"activity"));Environment.SetEnvironmentVariable("DOTS_SCREEN_LIBRARY_PATH",Path.Combine(root,"library.sqlite3"));Environment.SetEnvironmentVariable("DOTS_BODY_SETTINGS_PATH",Path.Combine(root,"settings.json"));AppSettings.Persistent=false;
 try{var lib=new FunctionLibrary();var t=new ToolkitLibrary(lib);var template=O(ToolkitLibrary.Templates());var map=O(template["map"]);map["name"]="qa.editor";var control=O(FlowJson.Array(map["controls"])[0]);map["controls"]=new object[]{control};
 var def=D("{\"name\":\"qa.tool\",\"steps\":[{\"action\":\"wait\",\"duration\":1,\"unit\":\"ms\"}]}");def["contract"]=control["contract"];lib.Save(def,0,"candidate");
 var first=O(Request(t,"save","definition",map,"expected_revision",0));Check(Convert.ToInt32(O(first["toolkit"])["revision"])==1,"Map creation failed");
 control["status"]="verified";Reject(()=>Request(t,"save","definition",map,"expected_revision",1));control["functions"]=new object[]{new{name="qa.tool",revision=1}};Reject(()=>Request(t,"save","definition",map,"expected_revision",1));control["evidence"]=new object[]{new{action_id="disposable-test-action",checked_utc=DateTime.UtcNow.ToString("o"),note="Synthetic metadata test, not real UI verification"}};Request(t,"save","definition",map,"expected_revision",1);
 Reject(()=>Request(t,"save","definition",map,"expected_revision",1));Reject(()=>lib.Delete("qa.tool",1));control["functions"]=new object[]{new{name="qa.missing",revision=1}};Reject(()=>Request(t,"save","definition",map,"expected_revision",2));
 var restored=new ToolkitLibrary(new FunctionLibrary());var row=O(O(Request(restored,"get","name","qa.editor"))["toolkit"]);Check(Convert.ToInt32(row["revision"])==2,"Map did not persist");var old=O(O(Request(restored,"get","name","qa.editor","revision",1))["toolkit"]);Check((string)O(FlowJson.Array(O(old["definition"])["controls"])[0])["status"]=="discovered","Old revision changed");
 map=O(row["definition"]);control=O(FlowJson.Array(map["controls"])[0]);map["controls"]=new object[]{control};map["phase"]="needs_revalidation";control["status"]="needs_revalidation";Request(t,"save","definition",map,"expected_revision",2,"note","Layout changed");
 // Revalidate and retain tested function revisions without updating old maps.
 lib.Save(def,1,"improved");control["status"]="verified";control["functions"]=new object[]{new{name="qa.tool",revision=2}};Request(t,"save","definition",map,"expected_revision",3);Check(Convert.ToInt32(O(FlowJson.Array(O(FlowJson.Array(O(row["definition"])["controls"])[0])["functions"])[0])["revision"])==1,"Old map function pin changed");
 var browser=O(map);browser["name"]="qa.site";browser["kind"]="browser";browser["environment"]=new{application="Test site",url_pattern="http://localhost/fixture",layout="Navigation above form"};var bc=O(FlowJson.Array(browser["controls"])[0]);bc["target"]=new{strategy="dom",description="Current unique Settings button",role="button",name="Settings"};browser["controls"]=new object[]{bc};Request(t,"save","definition",browser,"expected_revision",0);
 var page=O(Request(t,"list","limit",1));Check(Convert.ToInt32(page["total"])==2&&page["next"]!=null,"Map pagination missing");var next=O(page["next"]);Check((string)next["tool"]=="body_toolkit","Wrong continuation");var second=O(t.Request(O(next["arguments"])));Check(FlowJson.Array(second["toolkits"]).Count==1&&second["next"]==null,"Map pagination incomplete");Check(Convert.ToInt32(O(Request(t,"list","query","Settings"))["total"])==1,"Control-content search failed");Reject(()=>Request(t,"list","limit",101));Reject(()=>Request(t,"get","name","../escape"));
 var distant=Path.Combine(lib.Root,"toolkits","zz.later");Directory.CreateDirectory(distant);
 var distantRevision=Path.Combine(distant,"0000000001.json");File.WriteAllText(distantRevision,"deliberately unreadable definition outside the page");
 var bounded=O(Request(t,"list","limit",1));
 Check((int)bounded["total"]==3&&FlowJson.Array(bounded["toolkits"]).Count==1,"Unfiltered list decoded a map outside the selected page.");
 File.Delete(distantRevision);Directory.Delete(distant);
 var bad=O(map);bad["controls"]=new object[]{control,control};Reject(()=>Request(t,"save","definition",bad,"expected_revision",4));var badContract=O(def);badContract["contract"]=new{purpose="Test",recovery="Wrong type"};Reject(()=>lib.Save(badContract,2,"invalid"));
 var caller=D("{\"name\":\"qa.composed\",\"steps\":[{\"action\":\"call\",\"name\":\"qa.tool\",\"revision\":1}]}");var plan=new FlowCompiler(lib).Compile(caller,new Dictionary<string,object>());Check(O(FlowJson.Array(plan["pinned_functions"])[0])["contract"]!=null,"Compiled contract missing");
 using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine)){var result=O(new ToolkitLibrary(api.Automations.Library).Request(D("{\"action\":\"list\"}")));Check(Convert.ToInt32(result["total"])==2&&!api.InputEnabled&&!engine.Running,"Toolkit query changed capture/Hands");}
 Reject(()=>lib.Delete("QA.TOOL",2));
 var extraMapFile=Path.Combine(lib.Root,"toolkits","qa.editor","notes.json");
 var extraFunctionFile=Path.Combine(lib.Root,"functions","qa.tool","notes.json");
 File.WriteAllText(extraMapFile,"owner notes");File.WriteAllText(extraFunctionFile,"owner notes");
 Request(t,"delete","name","qa.site","expected_revision",1);Reject(()=>Request(t,"delete","name","qa.editor","expected_revision",3));Request(t,"delete","name","qa.editor","expected_revision",4);lib.Delete("qa.tool",2);Check(Convert.ToInt32(O(Request(t,"list"))["total"])==0,"Explicit deletion failed");
 Check(File.ReadAllText(extraMapFile)=="owner notes"&&File.ReadAllText(extraFunctionFile)=="owner notes","Deletion removed unrelated files.");
 Console.WriteLine("PASS: desktop/browser maps, contracts, validation, optimistic revisions, persistence, revalidation, pinned function links, deletion protection, public continuations, search and no capture/input activation.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{if(Directory.Exists(root))Directory.Delete(root,true);}}
}
