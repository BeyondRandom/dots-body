using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DotsScreen {
    public sealed class PointerStep {
        public string Action;
        public Point[] Points;
        public int Duration;
        public static PointerStep[] Parse(object value,Func<object,object,Point> mapPoint=null) {
            var rows=value as IList;
            if(rows==null||rows.Count<1||rows.Count>32)throw new ArgumentException("steps needs 1..32 move/click/stroke objects.");
            var result=new List<PointerStep>();int total=0,points=0;
            foreach(object row in rows){
                var data=row as Dictionary<string,object>;
                if(data==null||data.Keys.Any(k=>k!="action"&&k!="points"&&k!="duration_ms"))
                    throw new ArgumentException("hands_sequence accepts pointer steps as {action, points:[{x,y}], duration_ms}. Use body_flow to mix pointer and keyboard steps.");
                object action,raw,duration;
                if(!data.TryGetValue("action",out action)||!(action is string)||!new[]{"move","click","stroke"}.Contains((string)action)||!data.TryGetValue("points",out raw))
                    throw new ArgumentException("hands_sequence accepts move, click and stroke with points. Use body_flow for keyboard and mixed input.");
                var list=raw as IList;string kind=(string)action;
                if(list==null||list.Count<(kind=="stroke"?2:1)||list.Count>(kind=="stroke"?256:1))throw new ArgumentException("Move/click needs one point; stroke needs 2..256 points.");
                var path=new List<Point>();
                foreach(object item in list){
                    var p=item as Dictionary<string,object>;
                    if(p==null||p.Count!=2||!p.ContainsKey("x")||!p.ContainsKey("y"))throw new ArgumentException("Each point needs only x and y.");
                    path.Add(mapPoint==null?new Point(Coordinate(p["x"]),Coordinate(p["y"])):mapPoint(p["x"],p["y"]));
                }
                int ms=data.TryGetValue("duration_ms",out duration)?Coordinate(duration):(kind=="stroke"?500:100);
                int minimum=kind=="stroke"?100:0;
                if(ms<minimum||ms>2000)throw new ArgumentException(kind+" duration_ms must be "+minimum+"..2000.");
                total+=ms;points+=path.Count;
                if(total>8000||points>512)throw new ArgumentException("Batch exceeds 8000ms or 512 total points. Split at stroke boundaries and inspect a fresh view between batches.");
                result.Add(new PointerStep{Action=kind,Points=path.ToArray(),Duration=ms});
            }
            return result.ToArray();
        }
        static int Coordinate(object value){if(!(value is int)||((int)value)<-100000||((int)value)>100000)throw new ArgumentException("Coordinates/durations must be bounded integers.");return (int)value;}
    }
    public sealed partial class HandsInput {
        static Point[] StrokePath(PointerStep step){
            if(step.Action!="stroke")return new Point[0];
            int segments=step.Points.Length-1,samples=Math.Max(1,(int)Math.Ceiling((double)step.Duration/segments/16));
            var result=new List<Point>(segments*samples);
            for(int segment=1;segment<=segments;segment++){
                var from=step.Points[segment-1];var to=step.Points[segment];
                for(int sample=1;sample<=samples;sample++)result.Add(new Point(
                    from.X+(int)Math.Round((to.X-from.X)*(double)sample/samples),
                    from.Y+(int)Math.Round((to.Y-from.Y)*(double)sample/samples)));
            }
            return result.ToArray();
        }
        public object RunSequence(WindowCatalog catalog,DesktopWindow window,Frame frame,Func<bool> allowed,PointerStep[] steps,ExecutionPermit permit=null,Action<int,string> stepEvent=null,Frame[] pathFrames=null) {
            if(!Monitor.TryEnter(actionGate))throw new InvalidOperationException("Another Hands action is running.");
            int token=Thread.VolatileRead(ref generation),completed=0;bool held=false,sent=false;
            string inputDisplay=frame==null?null:frame.Display;
            InputPacer pacing=null;
            try{
                Interlocked.Exchange(ref busy,1);
                pacing=new InputPacer();
                int duration=steps.Sum(s=>s.Duration);
                if(permit!=null)permit.Budget(catalog,duration);
                if(permit==null&&(frame==null||!ObservationLifetime.Fits(frame.CapturedUtc,duration)))throw new InvalidOperationException("Request a newer screen_view: frame age plus planned duration must be <=300000ms.");
                var initial=window==null?frame.Bounds:catalog.RefreshForInput(window).Bounds;
                Action<Frame> guard=delegate(Frame evidence){
                    if(token!=Thread.VolatileRead(ref generation)||!allowed())throw new InvalidOperationException("Hands stopped or input access disabled.");
                    var current=CheckInputTarget(catalog,window,evidence,permit);
                    if(current!=null&&(current.Minimized||current.Bounds!=initial))throw new InvalidOperationException("Target minimized or window bounds changed.");
                    var desktop=OpenInputDesktop(0,false,1);if(desktop==IntPtr.Zero)throw new InvalidOperationException("Interactive desktop unavailable.");CloseDesktop(desktop);
                };
                Func<Point,Frame> check=p=>{
                    var evidence=FrameAtPoint(frame,pathFrames,p);
                    guard(evidence);
                    if(permit!=null)permit.Point(p);
                    CheckPointerTarget(catalog,window,initial,evidence,p);
                    return evidence;
                };
                Func<Point,Frame> move=p=>{
                    MovePointer(p.X,p.Y,check(p),pacing,ref sent,ref inputDisplay);
                    return check(p);
                };
                // Validate the entire plan before the first input, including every supplied endpoint.
                foreach(var step in steps)foreach(var p in step.Points)check(p);
                var paths=steps.Select(StrokePath).ToArray();
                if(pathFrames!=null){
                    foreach(var point in steps.SelectMany(s=>s.Points).Concat(paths.SelectMany(path=>path)))
                        FrameAtPoint(frame,pathFrames,point,duration);
                }
                guard(frame);IdleUserInput();
                if(permit!=null)permit.BeginAction(steps[0].Action,steps.Length,()=>guard(frame),duration);
                foreach(var step in steps){
                    if(stepEvent!=null)stepEvent(completed,"started");
                    var currentFrame=move(step.Points[0]);
                    if(step.Action!="move"){check(step.Points[0]);held=true;Send(MouseEvent(2));sent=true;}
                    var clock=Stopwatch.StartNew();
                    var path=paths[completed];
                    Action checkCurrent=()=>guard(currentFrame);
                    if(path.Length>0){
                        for(int index=0;index<path.Length;index++){
                            pacing.Until(clock,(double)step.Duration*(index+1)/path.Length,checkCurrent);
                            if((GetAsyncKeyState(1)&0x8000)==0)throw new InvalidOperationException("Left button unexpectedly released during stroke.");
                            currentFrame=move(path[index]);
                        }
                    }else pacing.Until(clock,step.Duration,checkCurrent);
                    if(held){Send(MouseEvent(4));held=false;}if(stepEvent!=null)stepEvent(completed,"completed");completed++;
                }
                return new{ok=true,submitted=true,completed_steps=completed,total_steps=steps.Length,sourceFrameId=frame.Id,verifyDisplayId=inputDisplay,window_id=window==null?null:window.Id,targeting=window==null?"desktop_coordinates":"explicit_window"};
            }catch(Exception error){
                var failure=new InvalidOperationException((sent?"Input may be partial. ":"No action completed. ")+"Completed "+completed+" of "+steps.Length+" steps. "+error.Message+" Inspect fresh pixels and action history; never replay the whole batch blindly.",error);
                failure.Data["completed_steps"]=completed;
                failure.Data["input_submitted"]=sent;
                if(sent)failure.Data["input_display_id"]=inputDisplay;
                throw failure;
            }
            finally{if(held)try{Send(MouseEvent(4));}catch{}if(pacing!=null)pacing.Dispose();Interlocked.Exchange(ref busy,0);Monitor.Exit(actionGate);}
        }
    }
    public sealed partial class CaptureApi {
        sealed class StepArchiveWriter {
            readonly ActivityArchive archive=new ActivityArchive("hands");
            readonly List<Dictionary<string,object>> pending=new List<Dictionary<string,object>>();
            Task worker;
            internal void Add(Dictionary<string,object> row){
                lock(pending){
                    pending.Add(row);
                    if(worker==null)worker=Task.Run((Action)Drain);
                }
            }
            void Drain(){
                while(true){
                    Dictionary<string,object>[] batch;
                    lock(pending){
                        if(pending.Count==0){worker=null;return;}
                        batch=pending.ToArray();
                        pending.Clear();
                    }
                    // The parent record prunes the archive when the action finishes.
                    archive.RecordBatch(batch,prune:false);
                }
            }
            internal void Flush(){
                Task running;
                lock(pending)running=worker;
                if(running!=null)running.GetAwaiter().GetResult();
            }
        }
        public object PerformSequence(Dictionary<string,object> request,Func<bool> runAllowed=null,ExecutionPermit permit=null,Frame[] pathFrames=null){
            object raw;if(!request.TryGetValue("steps",out raw))throw new ArgumentException("steps is required.");
            PointerStep[] steps;
            string viewId=null;
            try{
                viewId=PointerViewId(request);
                if(viewId!=null){
                    string frameId;
                    var map=InputViewMapper(request,viewId,out frameId);
                    steps=PointerStep.Parse(raw,(x,y)=>map(Number(x,"x"),Number(y,"y")));
                    request=new Dictionary<string,object>(request);
                    request["frame_id"]=frameId;
                }else steps=PointerStep.Parse(raw);
            }catch(ArgumentException error){error.Data["input_submitted"]=false;throw;}
            if(!Enabled||!InputEnabled)throw new InvalidOperationException("Agent input is disabled.");
            string windowId=StringArg(request,"window_id",32);var window=windowId==null?null:Windows.Resolve(windowId);StringArg(request,"frame_id",32,true);if(permit==null&&request.ContainsKey("execution"))permit=AuthorizeExecution(FlowJson.Obj(request["execution"]),StringArg(request,"frame_id",32,true),viewId);var frame=permit==null?Resolve(request,true):permit.Observation;if(permit!=null)window=PermitWindow(windowId,window,permit);
            MarkHandsActivity(frame.Display,handsIdleSeconds);
            var record=actions.Begin("sequence",window==null?null:window.Id,frame.Id,null,new Dictionary<string,object>{{"targeting",window==null?"desktop_coordinates":"explicit_window"},{"step_count",steps.Length},{"point_count",steps.Sum(s=>s.Points.Length)},{"duration_ms",steps.Sum(s=>s.Duration)},{"execution",permit==null?null:permit.Metadata()},{"submitted_steps",raw}});
            var details=(Dictionary<string,object>)record["details"];
            if(viewId!=null){details["view_id"]=viewId;details["coordinate_space"]=StringArg(request,"coordinate_space",32)??"view_pixels";}
            var timings=new List<Dictionary<string,object>>();
            var started=new string[steps.Length];
            details["step_records"]=timings;
            var writer=new StepArchiveWriter();
            Func<int,string,string,Dictionary<string,object>> stepRow=(index,state,utc)=>{
                var child=new Dictionary<string,object>{
                    {"action_id",record["action_id"]+"-"+index},{"parent_action_id",record["action_id"]},
                    {"source","hands"},{"record_kind","step"},{"action",steps[index].Action},
                    {"startedUtc",started[index]},{"state",state},
                    {"points",steps[index].Points.Select(p=>new{x=p.X,y=p.Y}).ToArray()}
                };
                foreach(string key in new[]{"run_id","director_session_id","flow_step","function_name","function_revision","function_invocation"})
                    if(record.ContainsKey(key))child[key]=record[key];
                if(state!="in_progress")child["completedUtc"]=utc;
                return child;
            };
            try{
                var submitted=Input.RunSequence(Windows,window,frame,
                    ()=>Enabled&&InputEnabled&&engine.Running&&engine.Error==null&&(runAllowed==null||runAllowed()),
                    steps,permit,(index,state)=>{
                        string utc=DateTime.UtcNow.ToString("o");
                        if(state=="started")started[index]=utc;
                        timings.Add(new Dictionary<string,object>{{"index",index},{"action",steps[index].Action},{"state",state},{"utc",utc}});
                        writer.Add(stepRow(index,state=="started"?"in_progress":"submitted",utc));
                    },pathFrames);
                writer.Flush();
                var result=FlowJson.Obj(FlowJson.Copy(submitted));
                details["execution"]=permit==null?null:permit.Metadata();
                record["completed_steps"]=steps.Length;
                actions.Finish(record,"submitted");
                foreach(string key in new[]{"action_id","startedUtc","completedUtc"})result[key]=record[key];
                result["execution"]=permit==null?null:permit.Metadata();
                result["verify_view"]=DesktopViewRequest((string)result["verifyDisplayId"],(string)record["completedUtc"],"Inspect a capture newer than input completion to verify the application result.");
                return result;
            }catch(Exception error){
                error.Data["action_id"]=record["action_id"];
                if(!error.Data.Contains("input_display_id"))error.Data["input_display_id"]=frame.Display;
                var last=timings.LastOrDefault();
                if(last!=null&&(string)last["state"]=="started"){
                    var failed=stepRow((int)last["index"],"failed_or_uncertain",DateTime.UtcNow.ToString("o"));
                    failed["error"]=error.Message;
                    writer.Add(failed);
                }
                writer.Flush();
                record["completed_steps"]=error.Data["completed_steps"]??0;
                details["execution"]=permit==null?null:permit.Metadata();
                if(permit!=null&&permit.Local!=null)error.Data["execution"]=Json().Serialize(permit.Metadata());
                record["input_submitted"]=error.Data["input_submitted"];
                record["error"]=error.Message;
                object targetCheck=InputTargetCheck(error);
                if(targetCheck!=null)details["target_check"]=targetCheck;
                actions.Finish(record,Equals(error.Data["input_submitted"],false)?"rejected_before_input":"failed_or_uncertain");
                throw;
            }
        }
    }
}
