using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace DotsScreen {
    public sealed partial class ActivityArchive {
        sealed class TimelineImage {
            internal string Id, SourceId, Surface, Path;
            internal DateTime Captured;
            internal readonly List<object> Actions = new List<object>();
            internal object Describe(int index) {
                return new { panel=index+1, evidence_id=Id, captured_utc=Captured.ToString("o"), surface=Surface,
                    action_links=Actions.ToArray(), view=new { tool="body_activity", arguments=new { action="image", evidence_id=Id } } };
            }
            internal Frame Load() {
                var bytes=File.ReadAllBytes(Path);
                using(var stream=new MemoryStream(bytes))
                using(var image=System.Drawing.Image.FromStream(stream)) {
                    var id=String.IsNullOrEmpty(SourceId)||SourceId.Length<8?Id.Substring(Id.Length-32):SourceId;
                    return new Frame(new Rectangle(0,0,image.Width,image.Height),Surface,bytes,0,Captured,Captured,id);
                }
            }
        }

        static TimelineImage[] TimelineImages(Dictionary<string,object>[] rows,DateTime start,DateTime end,int count,out int available) {
            var frames=new Dictionary<string,TimelineImage>(StringComparer.Ordinal);
            foreach(var row in rows) {
                object rawEvidence;
                if(!row.TryGetValue("evidence",out rawEvidence))continue;
                foreach(object raw in FlowJson.Array(rawEvidence)) {
                    var evidence=FlowJson.Obj(raw);
                    var id=FlowJson.Str(evidence,"evidence_id");
                    DateTimeOffset captured;
                    if(id==null||!DateTimeOffset.TryParse(FlowJson.Str(evidence,"capturedUtc"),out captured)||
                        captured.UtcDateTime<start||captured.UtcDateTime>end)continue;
                    TimelineImage f;
                    if(!frames.TryGetValue(id,out f)) {
                        string path=null;
                        try{path=EvidenceFile(id);}catch(ArgumentException){}
                        f=new TimelineImage {Id=id,Path=path,Captured=captured.UtcDateTime,
                            SourceId=FlowJson.Str(evidence,"source_id"),Surface=FlowJson.Str(evidence,"surface","")};
                        frames.Add(id,f);
                    }
                    if(f.Actions.Count<12&&f.Path!=null)
                        f.Actions.Add(new {action_id=FlowJson.Str(row,"action_id"),run_id=FlowJson.Str(row,"run_id"),
                            action=FlowJson.Str(row,"action"),moment=FlowJson.Str(evidence,"moment"),
                            started_utc=FlowJson.Str(row,"startedUtc"),state=FlowJson.Str(row,"state")});
                }
            }
            var ordered=frames.Values.Where(f=>f.Path!=null).OrderBy(f=>f.Captured).ThenBy(f=>f.Id,StringComparer.Ordinal).ToArray();
            available=ordered.Length;
            count=Math.Min(count,available);
            if(count<=1)return ordered.Skip(available-count).ToArray();
            var first=ordered[0].Captured;
            var span=ordered[available-1].Captured-first;
            var samples=new TimelineImage[count];
            samples[0]=ordered[0];
            samples[count-1]=ordered[available-1];
            for(int i=1,index=1;i<count-1;i++,index++) {
                var target=first.AddTicks(span.Ticks*i/(count-1));
                int last=available-count+i;
                while(index<last&&(ordered[index+1].Captured-target).Duration()<(ordered[index].Captured-target).Duration())index++;
                samples[i]=ordered[index];
            }
            return samples;
        }

        static object ReviewTimeline(Dictionary<string,object> args) {
            FlowJson.Keys(args,"operation","action","source","start_utc","end_utc","seconds","run_id","image_count","include_image");
            string source=FlowJson.Str(args,"source","all"), run=FlowJson.Str(args,"run_id");
            if(!new[]{"all","hands","browser","flow"}.Contains(source))throw new ArgumentException("Invalid activity source.");
            int count=FlowJson.Int(args,"image_count",3,1,6),seconds=FlowJson.Int(args,"seconds",0,1,7776000);
            if(run==null&&!args.ContainsKey("start_utc")&&seconds==0)
                throw new ArgumentException("Supply start_utc, seconds, or run_id to select the activity you want to review.");
            object include;
            if(args.TryGetValue("include_image",out include)&&!(include is bool))throw new ArgumentException("include_image must be true or false.");
            if(args.ContainsKey("start_utc")&&args.ContainsKey("seconds"))throw new ArgumentException("Choose an explicit start_utc or seconds.");
            var end=Bound(args,"end_utc",DateTime.UtcNow);
            var defaultStart=run!=null&&seconds==0?end.AddDays(-ActivitySettings.Load().metadata_retention_days):end.AddSeconds(-seconds);
            var start=Bound(args,"start_utc",defaultStart);
            if(end<=start||(end-start).TotalDays>90)throw new ArgumentException("Choose a nonempty range of up to 90 days.");
            PruneAll();
            var rows=Rows(start,end).Where(r=>Date(r["startedUtc"])<=end&&End(r)>=start&&
                (run==null||FlowJson.Str(r,"run_id")==run)).OrderBy(r=>Date(r["startedUtc"])).ToArray();
            var actions=rows.Where(r=>(source=="all"||FlowJson.Str(r,"source")==source)&&
                !new[]{"tool_dispatch","timing_marker","flow_receipt","control_event"}.Contains(FlowJson.Str(r,"record_kind",""))).ToArray();
            var runIds=new HashSet<string>(actions.Select(r=>FlowJson.Str(r,"run_id")).Where(id=>id!=null),StringComparer.Ordinal);
            var receipts=rows.Where(r=>FlowJson.Str(r,"record_kind")=="flow_receipt"&&
                (source=="all"||source=="flow"||runIds.Contains(FlowJson.Str(r,"run_id")))).ToArray();
            var chains=receipts.GroupBy(r=>FlowJson.Str(r,"run_id")).Select(g=>g.Last()).ToArray();
            var recoveries=receipts.Where(r=>FlowJson.Str(r,"action")=="flow_recovery").ToArray();
            int available;
            var images=TimelineImages(actions,start,end,count,out available);
            var selection=new Dictionary<string,object>{{"source",source},{"start_utc",start.ToString("o")},{"end_utc",end.ToString("o")}};
            if(run!=null)selection.Add("run_id",run);
            var sheetArgs=new Dictionary<string,object>(selection){{"action","timeline"},{"image_count",count},{"include_image",true}};
            var detailsArgs=new Dictionary<string,object>(selection){{"action","details"},{"order","oldest_first"}};
            var response=new Dictionary<string,object>{
                {"ok",true},{"selection",selection},{"historical",true},{"logged_action_count",actions.Length},
                {"action_tags",actions.GroupBy(r=>FlowJson.Str(r,"action","unknown")).OrderByDescending(g=>g.Count())
                    .Select(g=>new {action=g.Key,records=g.Count()}).Take(16).ToArray()},
                {"recipe_tags",actions.Where(r=>FlowJson.Str(r,"record_kind")!="step"&&r.ContainsKey("function_name"))
                    .GroupBy(r=>new { name=FlowJson.Str(r,"function_name"),revision=r.ContainsKey("function_revision")?r["function_revision"]:null })
                    .OrderByDescending(g=>g.Count()).Select(g=>new {g.Key.name,g.Key.revision,records=g.Count()}).Take(16).ToArray()},
                {"chain_count",chains.Length},
                {"chains",chains.Reverse().Take(12).Reverse().Select(r=>new{run_id=FlowJson.Str(r,"run_id"),name=FlowJson.Str(r,"name"),
                    state=FlowJson.Str(r,"state"),review_verdict=FlowJson.Str(r,"review_verdict"),
                    review_note=r.ContainsKey("review_note")?r["review_note"]:null,recorded_utc=FlowJson.Str(r,"startedUtc")}).ToArray()},
                {"chain_recovery_count",recoveries.Length},
                {"chain_recoveries",recoveries.Reverse().Take(12).Reverse().Select(r=>new{run_id=FlowJson.Str(r,"run_id"),
                    pending_step=r["completed_steps"],code=FlowJson.Str(r,"recovery_code"),
                    pending_input_outcome=FlowJson.Str(r,"pending_input_outcome"),recorded_utc=FlowJson.Str(r,"startedUtc")}).ToArray()},
                {"available_images",available},{"frames",images.Select((f,i)=>f.Describe(i)).ToArray()},
                {"contact_sheet_request",images.Length==0?null:(object)new{tool="body_activity",arguments=sheetArgs}},
                {"details_request",new{tool="body_activity",arguments=detailsArgs}},
                {"meaning","Tags come from retained action records and agent reviews. Sampled images show actual archived pixels. Action links identify where each frame was recorded; they do not certify the visual outcome."}
            };
            if(Object.Equals(include,true)&&images.Length!=0) {
                using(var sheet=ImageRenderer.History(images.Select(f=>f.Load()).ToArray(),images.Length,1536,false,null,historical:true)) {
                    response["image"]=Convert.ToBase64String(sheet.Encode());
                    response["mimeType"]="image/jpeg";
                }
            }
            return response;
        }
    }
}
