using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DotsScreen;

class RecipeChecks {
    static Dictionary<string,object> Json(string text) { return CaptureApi.Json().Deserialize<Dictionary<string,object>>(text); }
    static Dictionary<string,object> Map(object value) { return FlowJson.Obj(FlowJson.Copy(value)); }
    static void Check(bool condition,string message) { if (!condition) throw new Exception(message); }
    static void Reject(Action action) {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new Exception("Invalid recipe metadata accepted.");
    }
    static Dictionary<string,object>[] Find(AutomationWorkspace workspace,string request) {
        return FlowJson.Array(Map(workspace.Recipes(Json(request)))["recipes"]).Cast<object>().Select(FlowJson.Obj).ToArray();
    }
    static void Run(AutomationWorkspace workspace) {
        var launch = Find(workspace,"{\"query\":\"How can I open Paint?\",\"origin\":\"packaged\"}")[0];
        Check((string)launch["name"]=="recipes.native_system.launch_paint","Launch intent was ranked incorrectly.");
        var invoke = FlowJson.Obj(FlowJson.Obj(launch["invoke"])["arguments"]);
        Check((string)invoke["name"]==(string)launch["name"] && (int)invoke["revision"]==(int)launch["revision"] &&
            (bool)invoke["observe"],"Recipe did not offer the exact revision and end observation.");
        var palette = Find(workspace,"{\"query\":\"SET HEX COLOUR\",\"program_type\":\"desktop_app\"}");
        Check(palette.Length>0 && (string)palette[0]["name"]=="recipes.paint.add_hex_swatch","Color intent or category filter failed.");
        Check(FlowJson.Obj(palette[0]["parameters"]).ContainsKey("hex") && palette[0]["contract"]!=null,"Search omitted runnable inputs and contract.");
        var aliases = Find(workspace,"{\"program\":\"MS Paint\",\"origin\":\"packaged\",\"limit\":30}");
        Check(aliases.Length==10 && aliases.All(row=>FlowJson.Str(FlowJson.Obj(row["category"]),"program")=="Microsoft Paint"),
            "Paint alias leaked Windows setup or missed the Paint runtime recipes.");
        var fuzzy=Find(workspace,"{\"program\":\"Micro Pai\",\"origin\":\"packaged\",\"limit\":30}");
        Check(fuzzy.Length==aliases.Length&&fuzzy.All(r=>FlowJson.Array(r["search_tags"]).Count>0),"Fuzzy program or shipped search tags missing.");
        Check(fuzzy.Any(r=>(string)r["name"]=="recipes.paint.closed_contour_fill")&&
            fuzzy.All(r=>!((string)r["name"]).Contains("zoom_entry")),"Terra recipe promotion included the failed entry path or missed contour fill.");
        FlowCompiler.CheckDependencies(workspace.Library,"recipes.paint.closed_contour_fill",new List<string>(),1);
        var brushFill=Find(workspace,"{\"query\":\"fill without bucket\",\"program\":\"MS Paint\",\"origin\":\"packaged\"}")
            .Single(row=>(string)row["name"]=="recipes.paint.brush_color_in");
        Check(((string)brushFill["description"]).StartsWith("Experimental") &&
            FlowJson.Array(brushFill["search_tags"]).Contains("overlapping strokes"),"Brush fill lost its experimental label or discovery tags.");
        var brushPlan=Json("{\"action\":\"validate\",\"name\":\"recipes.paint.brush_color_in\",\"revision\":1,\"arguments\":{\"window_id\":\"1234567890abcdef1234567890abcdef\",\"brush_x\":30,\"brush_y\":30,\"color_x\":60,\"color_y\":30,\"width_x\":25,\"width_y\":80,\"paths\":[{\"action\":\"stroke\",\"duration_ms\":300,\"points\":[{\"x\":100,\"y\":100},{\"x\":200,\"y\":100},{\"x\":200,\"y\":200},{\"x\":100,\"y\":200},{\"x\":100,\"y\":100}]}]}}");
        Check((bool)Map(workspace.Request(brushPlan))["ok"],"Packaged brush fill failed to compile with caller paths.");

        const string name="test.saved.procedure";
        var definition=Json("{\"name\":\"test.saved.procedure\",\"description\":\"An unrelated title\",\"search_tags\":[\"mix ocean blue\",\"sky tone\"],\"steps\":[{\"action\":\"wait\",\"duration\":1,\"unit\":\"ms\"}]}");
        workspace.Functions(new Dictionary<string,object>{{"action","save"},{"expected_revision",0},{"definition",definition}});
        var learned = Find(workspace,"{\"query\":\"mix Ocean blue\"}").Single();
        Check((string)learned["name"]==name && (string)learned["origin"]=="saved" && (int)learned["revision"]==1,"Author tags were not searchable.");
        Check(Find(workspace,"{\"query\":\"sky tone\",\"origin\":\"packaged\"}").Length==0,"Packaged filter included a learned recipe.");
        definition["search_tags"]=new[]{"revised gradient"};
        definition["category"]=Json("{\"program_type\":\"desktop_app\",\"program\":\"Microsoft Paint\",\"activity\":\"Color\"}");
        workspace.Library.Save(definition,1,"Updated the intended use");
        Check(Find(workspace,"{\"query\":\"sky tone\"}").Length==0 &&
            (int)Find(workspace,"{\"query\":\"revised gradient\",\"origin\":\"saved\"}").Single()["revision"]==2,
            "Search did not use only the latest revision.");
        Check(Find(workspace,"{\"query\":\"revised gradient\",\"program\":\"mspaint.exe\",\"origin\":\"saved\"}").Length==1,
            "Paint executable alias missed a learned recipe.");
        const string partialQuery="{\"action\":\"search\",\"query\":\"revised gradient with luminescence\",\"program\":\"MS Paint\"}";
        var partial=Find(workspace,partialQuery);
        Check(partial.Length>0&&(string)partial[0]["name"]==name&&(string)partial[0]["match"]=="partial",
            "Same-program plain-language query did not return the strongest partial match.");
        Check(Find(workspace,"{\"query\":\"revised gradient with luminescence\"}").Length==0,
            "Unscoped query unexpectedly returned partial matches.");
        Check(Find(workspace,"{\"query\":\"revised gradient\",\"program\":\"Paint\"}").All(row=>(string)row["match"]=="full"),
            "Partial matches displaced a full result.");
        var previous = FlowJson.Obj(workspace.Library.Get(name,1)["definition"]);
        Check(FlowJson.Array(previous["search_tags"]).Contains("sky tone"),"Re-tagging overwrote historical metadata.");
        definition["search_tags"]=new object[]{42};
        Reject(()=>workspace.Library.Save(definition,2,"invalid tag"));

        var history=Path.Combine(workspace.Library.Root,"evidence",name,"1");
        Directory.CreateDirectory(history);
        File.WriteAllText(Path.Combine(history,"unreadable.json"),"invalid old metadata");
        File.WriteAllText(Path.Combine(workspace.Library.Root,"functions",name,"README.json"),"unrelated file");
        var request=Json("{\"action\":\"validate\",\"name\":\"test.saved.procedure\",\"revision\":1}");
        Check((bool)Map(workspace.Request(request))["ok"],"Flow compilation read an unrelated evidence file or revision header.");
        Check(FlowJson.Array(Map(workspace.Functions(Json("{\"action\":\"get\",\"name\":\"test.saved.procedure\"}")))["versions"]).Count==2,
            "History listing read another revision’s evidence.");

        var first = Map(workspace.Recipes(Json("{\"origin\":\"packaged\",\"limit\":1}")));
        var next = FlowJson.Obj(FlowJson.Obj(first["next"])["arguments"]);
        var second = Map(workspace.Recipes(next));
        Check((int)first["total"]==(int)second["total"] &&
            (string)FlowJson.Obj(FlowJson.Array(first["recipes"])[0])["name"]!=
            (string)FlowJson.Obj(FlowJson.Array(second["recipes"])[0])["name"],"Search continuation repeated or skipped the recipe list.");

        const string bundled="recipes.paint.select_zoom_menu";
        var original=FlowJson.Obj(workspace.Library.Get(bundled,1)["definition"]);
        var updated=Map(original);
        updated["search_tags"]=new[]{"verified zoom option"};
        Reject(()=>workspace.Library.Save(updated,0,"A stale edit."));
        var saved=Map(workspace.Library.Save(updated,1,"Verified menu route."));
        Check((int)saved["revision"]==2&&(int)workspace.Library.Get(bundled)["revision"]==2,"Bundled recipe update did not become current.");
        Check(CaptureApi.Json().Serialize(workspace.Library.Get(bundled,1)["definition"])==CaptureApi.Json().Serialize(original),
            "Bundled recipe update rewrote revision one.");
        Check(Find(workspace,"{\"query\":\"recipes.paint.select_zoom_menu\",\"origin\":\"packaged\"}").Any(r=>(int)r["revision"]==1),
            "Packaged filter lost the shipped revision.");
        Check(Find(workspace,"{\"query\":\"verified zoom option\",\"program\":\"Paint\",\"origin\":\"saved\"}").Any(r=>(int)r["revision"]==2),
            "Saved filter missed the revised bundled recipe.");
        var restored=Map(workspace.Functions(Json("{\"action\":\"rollback\",\"name\":\"recipes.paint.select_zoom_menu\",\"revision\":1,\"expected_revision\":2}")));
        Check((int)FlowJson.Obj(restored["function"])["revision"]==3,"Bundled rollback failed to retain immutable edit history.");
    }
    [STAThread] static int Main() {
        string root=Path.Combine(Path.GetTempPath(),"dots-recipes-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("DOTS_BODY_AUTOMATIONS_PATH",Path.Combine(root,"automations"));
        Environment.SetEnvironmentVariable("DOTS_BODY_ACTIVITY_PATH",Path.Combine(root,"activity"));
        Environment.SetEnvironmentVariable("DOTS_SCREEN_LIBRARY_PATH",Path.Combine(root,"library.sqlite3"));
        Environment.SetEnvironmentVariable("DOTS_BODY_SETTINGS_PATH",Path.Combine(root,"settings.json"));
        AppSettings.Persistent=false;
        try {
            using (var engine=new CaptureEngine())
            using (var api=new CaptureApi(engine))
            using (var workspace=new AutomationWorkspace(api)) Run(workspace);
            Console.WriteLine("PASS: recipe intent, filtering, pinned invocation, author tags, immutable revisions, pagination, and evidence-free compilation.");
            return 0;
        } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { Directory.Delete(root,true); }
    }
}
