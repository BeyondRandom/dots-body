using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace DotsScreen {
    internal sealed class DirectorSessions {
        static readonly object gate = new object();
        static string Root { get { return Path.Combine(ActivitySettings.Root,"director-sessions"); } }
        static string Value(Dictionary<string,object> row,string key) { return ActivityTiming.Value(row,key); }
        static DateTime Stamp(string value) { return DateTimeOffset.Parse(value).UtcDateTime; }
        static string PathFor(string id) {
            Guid guid;
            if(!Guid.TryParseExact(id,"N",out guid))throw new ArgumentException("Use an exact director session ID.");
            return Path.Combine(Root,guid.ToString("N")+".json");
        }
        static Dictionary<string,object> Read(string id) {
            string path=PathFor(id);
            if(!File.Exists(path))return null;
            try{return FlowJson.Obj(CaptureApi.Json().DeserializeObject(FlowJson.ReadText(path)));}
            catch(FileNotFoundException){return null;}
        }
        static DateTime Expiry(Dictionary<string,object> session) { return Stamp(Value(session,"started_utc")).AddHours(24); }
        internal static void RequireOpen(string id) {
            var session=Read(id);
            if(session==null||Expiry(session)<=DateTime.UtcNow||Value(session,"ended_utc")!="")
                throw new ArgumentException("Director session is closed, expired or unavailable.");
        }
        static object Recipe(Dictionary<string,object> row) {
            var definition=FlowJson.Obj(row["definition"]);
            var category=definition.ContainsKey("category")?FlowJson.Obj(definition["category"]):null;
            var tags=RecipeSearch.Tags(definition);
            return new { name=Value(definition,"name"),revision=row["revision"],origin=FlowJson.Str(row,"origin","saved"),
                description=Value(definition,"description"),category,search_tags=tags,
                missing_program=category==null||String.IsNullOrWhiteSpace(Value(category,"program")),missing_search_tags=tags.Length==0 };
        }
        internal object Open(string worker,string program,FunctionLibrary library) {
            if(String.IsNullOrWhiteSpace(worker)||worker.Length>120||worker.Any(Char.IsControl)||
               String.IsNullOrWhiteSpace(program)||program.Length>80||program.Any(Char.IsControl))
                throw new ArgumentException("Supply a worker label and the observed program name.");
            lock(gate) {
                Directory.CreateDirectory(Root);
                foreach(var path in Directory.GetFiles(Root,"*.json"))
                    if(File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddHours(-24))File.Delete(path);
                if(Directory.GetFiles(Root,"*.json").Length>=16)
                    throw new InvalidOperationException("Director session capacity reached. Existing sessions expire 24 hours after opening.");
                var baseline=new List<object>();
                bool partial=false;
                lock(library.SyncRoot)foreach(var name in library.RecipeNames("all")) {
                    try {
                        var row=library.GetDefinitionRevision(name);
                        var definition=FlowJson.Obj(row["definition"]);
                        var category=definition.ContainsKey("category")?FlowJson.Obj(definition["category"]):null;
                        if(!PackagedRecipes.Matches(category,"",program))continue;
                        if(baseline.Count>=300){partial=true;break;}
                        baseline.Add(Recipe(row));
                    } catch(IOException){partial=true;}
                      catch(ArgumentException){partial=true;}
                }
                string id=Guid.NewGuid().ToString("N");
                var now=DateTime.UtcNow;
                FlowJson.Write(PathFor(id),new{session_id=id,worker,program,started_utc=now.ToString("o"),
                    ended_utc=(string)null,baseline=baseline.ToArray(),baseline_partial=partial});
                return new{ok=true,session_id=id,worker,program,started_utc=now.ToString("o"),expires_utc=now.AddHours(24).ToString("o"),
                    director_request=new{tool="body_director",arguments=new{action="snapshot",session_id=id}}};
            }
        }
        internal object Close(string id) {
            lock(gate){
                RequireOpen(id);
                var record=Read(id);
                record["ended_utc"]=DateTime.UtcNow.ToString("o");
                FlowJson.Write(PathFor(id),record);
                return new{ok=true,session_id=id,ended_utc=record["ended_utc"]};
            }
        }
        internal static void RecordRecipe(string id,Dictionary<string,object> function) {
            if(id==null)return;
            var time=DateTime.UtcNow.ToString("o");
            new ActivityArchive("flow").RecordBatch(new[]{new Dictionary<string,object>{
                {"action_id",Guid.NewGuid().ToString("N")},{"director_session_id",id},
                {"record_kind","director_recipe"},{"action","recipe_saved"},{"startedUtc",time},
                {"completedUtc",time},{"state","completed"},{"recipe",Recipe(function)}
            }},prune:false);
        }
        static object Entry(Dictionary<string,object> row) {
            return new{action_id=Value(row,"action_id"),run_id=Value(row,"run_id"),name=Value(row,"name"),
                record_kind=Value(row,"record_kind"),action=Value(row,"action"),state=Value(row,"state"),
                outcome=Value(row,"pending_input_outcome"),recovery_code=Value(row,"recovery_code"),
                function_name=Value(row,"function_name"),function_revision=Value(row,"function_revision"),
                review_verdict=Value(row,"review_verdict"),review_note=Value(row,"review_note"),at_utc=ActivityTiming.End(row).ToString("o"),
                completed_steps=Value(row,"completed_steps"),total_steps=Value(row,"total_steps")};
        }
        static DateTime Bound(Dictionary<string,object> request,string key,DateTime fallback) {
            return request.ContainsKey(key)?Stamp(FlowJson.Str(request,key)):fallback;
        }
        static Dictionary<string,object> Boundary(Dictionary<string,object> row) {
            object value;
            return row!=null&&row.TryGetValue("director_image",out value)?value as Dictionary<string,object>:null;
        }
        static IEnumerable<Dictionary<string,object>> EvidenceRefs(Dictionary<string,object> row) {
            var boundary=Boundary(row);
            if(boundary!=null)yield return boundary;
            object images;
            if(row.TryGetValue("evidence",out images)&&images is IList)
                foreach(var image in FlowJson.Array(images).Cast<object>().Select(FlowJson.Obj))yield return image;
        }
        internal object Query(CaptureApi api,Dictionary<string,object> args) {
            string id=FlowJson.Str(args,"session_id"), action=FlowJson.Str(args,"action","snapshot");
            var session=Read(id);
            if(session==null||Expiry(session)<=DateTime.UtcNow)
                return new{ok=true,status="session_unavailable_or_expired"};
            DateTime start=Stamp(Value(session,"started_utc")), now=DateTime.UtcNow;
            DateTime end=Value(session,"ended_utc")==""?now:Stamp(Value(session,"ended_utc"));
            bool partial;
            // Filter to explicitly linked records before applying the archive row cap.
            var rows=ActivityArchive.TimingRows(start,now,out partial,id)
                .OrderBy(ActivityTiming.End).ThenBy(r=>Value(r,"action_id"),StringComparer.Ordinal).ToArray();
            switch(action){
            case "snapshot":
                FlowJson.Keys(args,"operation","action","session_id");
                var latest=rows.LastOrDefault(r=>Value(r,"action")=="flow_completion"&&Value(r,"state")=="completed");
                var lastRun=latest==null?"":Value(latest,"run_id");
                var review=rows.LastOrDefault(r=>Value(r,"action")=="flow_review"&&Value(r,"run_id")==lastRun);
                var terminal=rows.LastOrDefault(r=>Value(r,"action")=="flow_completion");
                var latestActions=rows.Where(r=>Value(r,"run_id")==lastRun&&latest!=null&&ActivityTiming.Input(r)&&Value(r,"record_kind")!="step").ToArray();
                return new{ok=true,status=Value(session,"ended_utc")==""?"open":"closed",session_id=id,
                    worker=Value(session,"worker"),program=Value(session,"program"),started_utc=start.ToString("o"),
                    ended_utc=Value(session,"ended_utc"),as_of_utc=now.ToString("o"),active_chain=api.DirectorActiveChain(id),
                    latest_completed_chain=latest==null?null:Entry(latest),latest_visual_review=review==null?null:Entry(review),
                    latest_terminal_chain=terminal==null?null:Entry(terminal),latest_completed_input=latest==null?null:(object)new{
                        submitted=latestActions.Count(r=>Value(r,"state")=="submitted"),
                        rejected_before_input=latestActions.Count(r=>Value(r,"state")=="rejected_before_input"),
                        failed_or_uncertain=latestActions.Count(r=>Value(r,"state")=="failed_or_uncertain")},
                    reference_view=new{tool="body_director",arguments=new{action="image",session_id=id}},
                    partial_coverage=partial};
            case "activity":
                return Activity(args,id,start,end,now,rows,partial);
            case "recipes":
                return Recipes(args,id,session,rows,partial,now);
            case "image":case "evidence":
                return Evidence(api,args,id,rows);
            default:throw new ArgumentException("Use snapshot, image, activity, recipes or evidence.");
            }
        }
        static object Activity(Dictionary<string,object> args,string id,DateTime start,DateTime end,DateTime now,
            Dictionary<string,object>[] rows,bool partial) {
            FlowJson.Keys(args,"operation","action","session_id","since_utc","until_utc","offset","limit");
            var since=Bound(args,"since_utc",start);
            var until=Bound(args,"until_utc",now);
            if(since<start||until<since||until>now.AddSeconds(1))throw new ArgumentException("Use ordered UTC bounds within the session.");
            int offset=FlowJson.Int(args,"offset",0,0,10000),limit=FlowJson.Int(args,"limit",30,1,100);
            var delta=rows.Where(r=>ActivityTiming.End(r)>since&&ActivityTiming.End(r)<=until&&
                    Value(r,"state")!="in_progress"&&Value(r,"record_kind")!="step"&&Value(r,"record_kind")!="tool_dispatch").ToArray();
            var lower=since<end?since:end;
            var upper=until<end?until:end;
            var timings=ActivityTiming.Measure(rows,lower,upper);
            var page=delta.Skip(offset).Take(limit).Select(Entry).ToArray();
            return new{ok=true,events=page,total=delta.Length,offset,until_utc=until.ToString("o"),
                next_since_utc=until.AddSeconds(-1)<start?start.ToString("o"):until.AddSeconds(-1).ToString("o"),
                next=offset+page.Length<delta.Length?(object)new{tool="body_director",arguments=new{action="activity",
                    session_id=id,since_utc=since.ToString("o"),until_utc=until.ToString("o"),offset=offset+page.Length,limit}}:null,
                timing=new{recorded_input_ms=timings["recorded_input_ms"],explicit_wait_ms=timings["explicit_wait_ms"],
                    recorded_dispatch_ms=timings["recorded_dispatch_ms"],unattributed_gap_ms=timings["unattributed_gap_ms"]},
                partial_coverage=partial,meaning="The next delta overlaps one second for archive delivery. Deduplicate by action_id. Unknown gaps are unattributed. Timing layers may overlap."};
        }
        static object Recipes(Dictionary<string,object> args,string id,Dictionary<string,object> session,
            Dictionary<string,object>[] rows,bool partial,DateTime now) {
            FlowJson.Keys(args,"operation","action","session_id","since_utc","until_utc","offset","limit");
            var until=Bound(args,"until_utc",now);
            var start=Stamp(Value(session,"started_utc"));
            var since=Bound(args,"since_utc",start);
            if(since<start||until<since||until>now.AddSeconds(1))throw new ArgumentException("Use ordered recipe bounds within the session.");
            int offset=FlowJson.Int(args,"offset",0,0,10000),limit=FlowJson.Int(args,"limit",30,1,100);
            var atCutoff=rows.Where(r=>ActivityTiming.End(r)<=until).ToArray();
            var baseline=FlowJson.Array(session["baseline"]).Cast<object>().Select(FlowJson.Obj).ToArray();
            var names=new HashSet<string>(baseline.Select(x=>Value(x,"name")),StringComparer.OrdinalIgnoreCase);
            var invocations=ActivityTiming.Invocations(atCutoff).Select(x=>FlowJson.Obj(FlowJson.Copy(x))).ToArray();
            var goodRuns=new HashSet<string>(atCutoff.Where(r=>Value(r,"action")=="flow_review")
                .GroupBy(r=>Value(r,"run_id")).Where(g=>Value(g.Last(),"review_verdict")=="good").Select(g=>g.Key));
            var starting=baseline.Select(x=>new{recipe=x,change="already_available"});
            if(args.ContainsKey("since_utc"))starting=starting.Take(0);
            var inventory=starting.Concat(atCutoff
                .Where(r=>Value(r,"record_kind")=="director_recipe"&&ActivityTiming.End(r)>since).Select(r=>FlowJson.Obj(r["recipe"]))
                .Select(x=>new{recipe=x,change=Value(x,"revision")!="1"||names.Contains(Value(x,"name"))?"revised":"created"}));
            var all=inventory.GroupBy(r=>Value(r.recipe,"name")+"@"+Value(r.recipe,"revision")).Select(g=>g.Last())
                .OrderByDescending(r=>r.change!="already_available").ThenBy(r=>Value(r.recipe,"name"),StringComparer.OrdinalIgnoreCase).ToArray();
            var page=all.Skip(offset).Take(limit).Select(item=>{
                var uses=invocations.Where(r=>Value(r,"function_name")==Value(item.recipe,"name")&&Value(r,"revision")==Value(item.recipe,"revision")).ToArray();
                return new{item.recipe,item.change,invocations=uses.Count(r=>Value(r,"grouping")=="invocation"),
                    legacy_groups=uses.Count(r=>Value(r,"grouping")=="legacy_run_revision"),
                    good_chain_reviews=uses.Select(r=>Value(r,"run_id")).Distinct().Count(goodRuns.Contains)};
            }).ToArray();
            var next=new Dictionary<string,object>(args);
            next.Remove("operation");next["action"]="recipes";next["session_id"]=id;
            next["until_utc"]=until.ToString("o");next["offset"]=offset+page.Length;next["limit"]=limit;
            return new{ok=true,recipes=page,total=all.Length,offset,until_utc=until.ToString("o"),
                next=offset+page.Length<all.Length?(object)new{tool="body_director",arguments=next}:null,partial_coverage=partial||Object.Equals(session["baseline_partial"],true),
                meaning="Only tagged recipe saves appear as changes. Good chain reviews count distinct visually reviewed chains that used the revision."};
        }
        static object Evidence(CaptureApi api,Dictionary<string,object> args,string id,Dictionary<string,object>[] rows) {
            FlowJson.Keys(args,"operation","action","session_id","run_id","action_id","frame_id","x","y","width","height","offset","limit","until_utc");
            string run=FlowJson.Str(args,"run_id"), actionId=FlowJson.Str(args,"action_id"), frame=FlowJson.Str(args,"frame_id");
            bool latest=FlowJson.Str(args,"action")=="image";
            int selectors=new[]{run,actionId,frame}.Count(s=>s!=null);
            if(latest?selectors!=0:selectors!=1)throw new ArgumentException("Use image for the latest completed chain or evidence with one exact run_id, action_id or frame_id.");
            if(args.ContainsKey("limit")||args.ContainsKey("offset")||args.ContainsKey("until_utc")){
                if(latest||new[]{"x","y","width","height"}.Any(args.ContainsKey))
                    throw new ArgumentException("Evidence pages return metadata. Use image or a single evidence selector to attach a crop.");
                return EvidencePage(args,id,rows,run,actionId,frame);
            }
            var settled=rows.Where(r=>Value(r,"action")=="flow_completion"&&Boundary(r)!=null).ToArray();
            var terminal=latest?settled.LastOrDefault(r=>Value(r,"state")=="completed"&&Value(r,"settle_status")=="settled"):
                settled.LastOrDefault(r=>run!=null&&Value(r,"run_id")==run||frame!=null&&Value(Boundary(r),"source_id")==frame||
                    actionId!=null&&Value(r,"action_id")==actionId);
            if(latest&&terminal==null)terminal=settled.LastOrDefault(r=>Value(r,"state")=="completed");
            var evidence=Boundary(terminal);
            var selected=terminal;
            if(evidence==null&&actionId!=null)selected=rows.LastOrDefault(r=>Value(r,"action_id")==actionId);
            if(evidence==null&&(frame!=null||actionId!=null||run!=null)){
                if(actionId!=null&&selected==null)return new{ok=true,status="evidence_unavailable",session_id=id};
                foreach(var row in selected!=null?new[]{selected}:rows.Reverse()){
                    if(run!=null&&Value(row,"run_id")!=run)continue;
                    object images;
                    if(!row.TryGetValue("evidence",out images)||!(images is IList))continue;
                    evidence=FlowJson.Array(images).Cast<object>().Select(FlowJson.Obj).FirstOrDefault(x=>
                        frame!=null?Value(x,"source_id")==frame:Value(x,"moment")=="after");
                    if(evidence!=null){selected=row;break;}
                }
            }
            if(evidence==null)return new{ok=true,status="evidence_unavailable",session_id=id};
            string file;
            try{file=ActivityArchive.EvidenceFile(Value(evidence,"evidence_id"));}
            catch(ArgumentException){return new{ok=true,status="evidence_expired",session_id=id,frame_id=Value(evidence,"source_id")};}
            var original=evidence["original"] as Dictionary<string,object>;
            if(original==null)return new{ok=true,status="evidence_unavailable",session_id=id};
            var response=new Dictionary<string,object>{{"ok",true},{"status","available"},{"session_id",id},
                {"run_id",Value(selected,"run_id")},{"frame_id",Value(evidence,"source_id")},{"captured_utc",Value(evidence,"capturedUtc")},
                {"settle_status",Value(selected,"settle_status")},{"source",original},{"historical",true}};
            var captured=Stamp(Value(evidence,"capturedUtc"));
            try{
                byte[] bytes=File.ReadAllBytes(file);
                Rectangle bounds;
                if(original.ContainsKey("width")&&original.ContainsKey("height")&&original.ContainsKey("x")&&original.ContainsKey("y"))
                    bounds=new Rectangle(Convert.ToInt32(original["x"]),Convert.ToInt32(original["y"]),Convert.ToInt32(original["width"]),Convert.ToInt32(original["height"]));
                else using(var raw=new MemoryStream(bytes))using(var bitmap=Image.FromStream(raw))
                    bounds=new Rectangle(0,0,bitmap.Width,bitmap.Height);
                var savedFrame=new Frame(bounds,Value(original,"display"),bytes,0,captured,captured,Value(evidence,"source_id"));
                response["image"]=api.DirectorImage(savedFrame,args);
            }catch(FileNotFoundException){return new{ok=true,status="evidence_expired",session_id=id,frame_id=Value(evidence,"source_id")};}
            string reference=Value(selected,"reference_id");
            if(reference=="")reference=Value(rows.LastOrDefault(r=>Value(r,"run_id")==Value(selected,"run_id")&&Value(r,"reference_id")!="")??selected,"reference_id");
            api.PairDirectorReference(response,reference);
            return response;
        }
        static object EvidencePage(Dictionary<string,object> args,string id,Dictionary<string,object>[] rows,string run,string actionId,string frame){
            int offset=FlowJson.Int(args,"offset",0,0,10000),limit=FlowJson.Int(args,"limit",30,1,100);
            var until=Bound(args,"until_utc",DateTime.UtcNow);
            var images=rows.Where(r=>ActivityTiming.End(r)<=until&&(run==null||Value(r,"run_id")==run)&&
                    (actionId==null||Value(r,"action_id")==actionId))
                .SelectMany(r=>EvidenceRefs(r).Where(e=>frame==null||Value(e,"source_id")==frame)
                    .Select(e=>new{row=r,evidence=e}))
                .GroupBy(x=>Value(x.evidence,"source_id")).Select(g=>g.Last())
                .OrderBy(x=>Value(x.evidence,"capturedUtc"),StringComparer.Ordinal).ThenBy(x=>Value(x.evidence,"source_id"),StringComparer.Ordinal).ToArray();
            var page=images.Skip(offset).Take(limit).Select(x=>{
                string status="available",frameId=Value(x.evidence,"source_id");
                try{ActivityArchive.EvidenceFile(Value(x.evidence,"evidence_id"));}
                catch(ArgumentException){status="evidence_expired";}
                return new{frame_id=frameId,run_id=Value(x.row,"run_id"),action_id=Value(x.row,"action_id"),
                    captured_utc=Value(x.evidence,"capturedUtc"),status,
                    image_request=new{tool="body_director",arguments=new{session_id=id,action="evidence",frame_id=frameId}}};
            }).ToArray();
            var next=new Dictionary<string,object>(args);
            next.Remove("operation");next["action"]="evidence";next["offset"]=offset+page.Length;
            next["limit"]=limit;next["until_utc"]=until.ToString("o");
            return new{ok=true,status=images.Length==0?"evidence_unavailable":"listed",evidence=page,total=images.Length,offset,
                next=offset+page.Length<images.Length?(object)new{tool="body_director",arguments=next}:null};
        }
    }
}
