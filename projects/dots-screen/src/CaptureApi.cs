using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DotsScreen {
    // No socket or public endpoint. The UI process owns the buffer; the MCP process
    // is an adapter over a pipe restricted to this Windows user.
    public sealed partial class CaptureApi : IDisposable {
        readonly CaptureEngine engine;
        public readonly CapturePolicy Policy=new CapturePolicy();
        public void ApplyCapturePolicy(){var value=Policy.Effective("desktop");engine.SetInterval(value.interval_ms);engine.SetRetention(value.retention_seconds);OutputEdge=value.max_edge;}
        public object CaptureSettings(Dictionary<string,object> args){return BodySettings(args);}
        readonly ActionCache actions=new ActionCache();readonly ActivityRecorder activityRecorder;
        readonly ActionPatternWatcher ownerWatcher=new ActionPatternWatcher();
        readonly object watcherGate=new object();
        ActionPatternWatcher benchmarkWatcher;string benchmarkWatcherKey;
        public ActionPatternWatcher AutomationWatcher {
            get {
                lock(watcherGate){
                    if(stopping)return ownerWatcher;
                    var context=BenchmarkHarness.Active();
                    if(context==null){
                        if(benchmarkWatcher!=null){benchmarkWatcher.Dispose();benchmarkWatcher=null;}
                        ownerWatcher.Start();return ownerWatcher;
                    }
                    string condition=FlowJson.Str(context,"condition"),studyId=FlowJson.Str(context,"study_id");
                    string key=studyId+"-"+condition;
                    if(benchmarkWatcher==null||benchmarkWatcherKey!=key){
                        string study=Path.Combine(BenchmarkHarness.Root,studyId);
                        var metadata=Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(study,"study.json")));
                        var next=new ActionPatternWatcher(Path.Combine(study,"watcher-"+condition+".json"),DateTime.Parse((string)metadata["created_utc"],null,System.Globalization.DateTimeStyles.RoundtripKind));
                        if(benchmarkWatcher!=null)benchmarkWatcher.Dispose();
                        benchmarkWatcher=next;benchmarkWatcherKey=key;next.Start();
                    }
                    return benchmarkWatcher;
                }
            }
        }
        public SavedLibrary Library { get; private set; }
        public string LibraryError { get; private set; }
        public readonly WindowCatalog Windows = new WindowCatalog();
        public volatile bool FocusEnabled = true;
        public readonly HandsInput Input = new HandsInput();
        public bool StopHotkeyRegistered;
        volatile bool inputEnabled = false;
        public bool InputEnabled {
            get { return inputEnabled; }
            set {
                lock(activityGate){if(value)inputEnabled=true;else DisarmHandsLocked("stopped",null);}
                if(!value)PublishHandsActivity();
            }
        }
        string lastStopReason;
        string lastStoppedUtc;
        long handsStopVersion;
        internal long HandsStopVersion { get { return Interlocked.Read(ref handsStopVersion); } }
        void RecordHandsStop(string reason){
            try{var row=actions.Begin("stop",null,null,null,new Dictionary<string,object>{{"reason",reason}});actions.Finish(row,"stopped");}catch(Exception error){Error="Stop succeeded but action history could not record it: "+error.Message;}
        }
        public void StopHands(string reason="explicit_stop"){
            lock(activityGate)DisarmHandsLocked("stopped",reason);
            try{if(automations!=null)automations.CancelAll(reason);}catch(Exception error){Error="Flow cancellation history unavailable: "+error.Message;}
            PublishHandsActivity();
            RecordHandsStop(reason);
        }
        readonly object activityGate=new object();
        DateTime handsActiveUntil=DateTime.MinValue;
        string handsDisplay;
        int handsIdleSeconds=120;
        volatile string handsState="ready";
        public Action HandsActivityChanged;
        public volatile bool HandsBorderVisible,HandsPointerVisible,HandsBannerVisible,EscapeCancelReady;
        public volatile bool SystemCursorHidden;
        public volatile string HandsVisualError;
        void PublishHandsActivity(){var changed=HandsActivityChanged;if(changed!=null)changed();}
        void DisarmHandsLocked(string state,string reason){
            if(state!="idle")Interlocked.Increment(ref handsStopVersion);
            inputEnabled=false;
            Input.Stop();
            handsDisplay=null;
            handsActiveUntil=DateTime.MinValue;
            handsState=state;
            if(reason!=null){lastStopReason=reason;lastStoppedUtc=DateTime.UtcNow.ToString("o");}
        }
        public Tuple<string,DateTime> HandsActivity { get { lock(activityGate)return Tuple.Create(handsDisplay,handsActiveUntil); } }
        public void ExpireHandsActivity(){
            bool expired=false;
            lock(activityGate){
                if(handsDisplay!=null&&handsActiveUntil<=DateTime.UtcNow){
                    if(Input.Busy){handsActiveUntil=DateTime.UtcNow.AddSeconds(handsIdleSeconds);return;}
                    DisarmHandsLocked("idle","timeout");
                    expired=true;
                }
            }
            if(expired){RecordHandsStop("timeout");PublishHandsActivity();}
        }
        bool RenewHandsActivityLocked(string display,int seconds){
            var now=DateTime.UtcNow;
            bool showVisuals=handsDisplay!=display||handsActiveUntil<=now;
            handsDisplay=display;
            handsActiveUntil=now.AddSeconds(seconds);
            handsState="active";
            return showVisuals;
        }
        void MarkHandsActivity(string display,int seconds){
            bool showVisuals;
            lock(activityGate){
                if(!inputEnabled||!Enabled)return;
                showVisuals=RenewHandsActivityLocked(display,seconds);
            }
            if(showVisuals)PublishHandsActivity();
            if(HandsVisualError!=null)throw new InvalidOperationException("Hands visuals could not start: "+HandsVisualError);
        }
        internal bool ReadyFlowHands(Func<bool> allowed,out bool reconnected){
            ExpireHandsActivity();
            reconnected=false;
            lock(activityGate){
                if(!Enabled||!allowed())return false;
                if(inputEnabled)return true;
                if(!engine.Running||engine.Error!=null)return false;
                var display=engine.SelectedDisplay;
                if(display==null)return false;
                inputEnabled=true;
                RenewHandsActivityLocked(display,handsIdleSeconds);
                reconnected=true;
            }
            PublishHandsActivity();
            if(HandsVisualError!=null)throw new InvalidOperationException("Hands visuals could not start: "+HandsVisualError);
            return InputEnabled&&Enabled&&allowed();
        }
        public object ControlHands(string action,int seconds){
            if(action=="configure"||action=="stop"){
                if(seconds!=0){if(seconds<1||seconds>300)throw new ArgumentException("seconds must be 1..300.");handsIdleSeconds=seconds;SaveRuntimeSettings();}
                if(action=="stop")StopHands();
                return new{ok=true,handsInputEnabled=InputEnabled,activity=HandsActivityStatus(),nextStep="Timeout updated without arming Hands. Read-only queries do not reconnect. Use start or a mutating Hands call to resume."};
            }
            if(action!="start")throw new ArgumentException("action must be start, stop or configure.");
            if(seconds<1||seconds>300)throw new ArgumentException("seconds must be 1..300.");
            StartHands(seconds, true);
            return new{ok=true,handsInputEnabled=InputEnabled,windowFocusEnabled=FocusEnabled,activity=HandsActivityStatus(),capture=engine.Status(),nextStep="Hands enabled. Inspect screen_view before input. Focus a window when needed. Call hands_control action=stop when finished."};
        }
        void StartHands(int seconds, bool explicitStart) {
            if(!Enabled)throw new InvalidOperationException("Master Allow agent access is off. Enable it locally in Dots Body; Use body_settings scope=app agent_access=true to change it.");
            if(engine.SelectedDisplay==null)throw new InvalidOperationException("Capture display is still initializing. Query displays and retry shortly.");
            handsIdleSeconds=seconds;
            InputEnabled=true;
            if(explicitStart){FocusEnabled=true;SaveRuntimeSettings();}
            if(!engine.Running)engine.Start();
            MarkHandsActivity(engine.SelectedDisplay,seconds);
        }
        bool ReconnectHands(){
            if(InputEnabled&&engine.Running&&HandsActivity.Item1!=null)return false;
            StartHands(handsIdleSeconds, false);
            return true;
        }
        public object ConnectHands(){
            ExpireHandsActivity();if(!Enabled)throw new InvalidOperationException("Master Allow agent access is off. Re-enable it locally or explicitly through body_settings scope=app; automatic Hands reconnect does not change access.");
            string previous=handsState;bool reconnect=ReconnectHands();
            if(!reconnect)MarkHandsActivity(HandsActivity.Item1,handsIdleSeconds);
            return new{ok=true,ready=true,reconnected=reconnect,previousState=previous,activity=HandsActivityStatus()};
        }
        object DispatchHands(string operation,Dictionary<string,object> request){
            bool isFocus=operation=="window_focus";
            if(isFocus)RequireWindowFocus();
            bool showFocusView=isFocus&&(BoolArg(request,"observe")??true);
            bool reconnect=ReconnectHands();
            object result;
            if(isFocus)
                result=FocusWindow(StringArg(request,"window_id",32,true),BoolArg(request,"follow_window")??false,showView:showFocusView);
            else if(operation=="hands_sequence")
                result=PerformSequence(request);
            else{
                string action=StringArg(request,"action",20,true);
                bool pointer=operation=="hands_pointer";
                if(pointer&&!new[]{"move","click","double_click","drag","hold","scroll"}.Contains(action)||
                   !pointer&&action!="key"&&action!="text")
                    throw new ArgumentException("Action does not match the tool.");
                result=PerformInput(request);
            }
            if(!reconnect)return result;
            var response=result as Dictionary<string,object>??FlowJson.Obj(FlowJson.Copy(result));
            response["connection"]=new{status="connected",reconnected=true,pendingTool=isFocus?"hands_focus":operation};
            return response;
        }
        public object HandsActivityStatus(){var state=HandsActivity;bool active=Enabled&&state.Item1!=null&&state.Item2>DateTime.UtcNow;return new{active=active,state=!Enabled?"master_disabled":active?"active":handsState,borderVisible=HandsBorderVisible,pointerVisible=HandsPointerVisible,bannerVisible=HandsBannerVisible,escapeCancelReady=EscapeCancelReady,normalCursorHidden=SystemCursorHidden,visualError=HandsVisualError,display_id=active?state.Item1:null,untilUtc=active?state.Item2.ToString("o"):null,idleTimeoutSeconds=handsIdleSeconds,lastStopReason=lastStopReason,lastStoppedUtc=lastStoppedUtc,color="golden orange",pulseSeconds=HandsBorder.PulseSeconds,meaning="Inactivity pauses input and hides visuals; a pending desktop step or direct Hands action reconnects after inactivity while agent access is on. Read-only window/status queries neither arm nor renew it."};}
        volatile bool stopping;
        NamedPipeServerStream active, activeStop;
        readonly object gate = new object();
        volatile bool enabled = true;
        readonly object referencesGate = new object();
        const int FrameReferenceLimit = 1200;
        const long FrameReferenceMemoryLimit = 128L * 1024 * 1024;
        readonly List<Tuple<Frame, DateTime>> references = new List<Tuple<Frame, DateTime>>();
        const int ViewMappingLimit = 4096;
        readonly List<ViewMapping> mappings = new List<ViewMapping>();
        readonly Dictionary<string,Frame> activeFlowFrames = new Dictionary<string,Frame>();
        string activeFlowView;
        public volatile int OutputEdge = ImageRenderer.DefaultEdge;
        public bool Enabled { get { return enabled; } set { enabled = value; if (!value) { StopHands("agent_access_disabled"); ClearReferences(); ThreadPool.QueueUserWorkItem(delegate { BrowserBridge.Call("browser_session",new Dictionary<string,object>{{"action","pause"}},true); }); } } }
        public void ClearReferences() {
            lock (referencesGate) {
                references.Clear();
                mappings.Clear();
                activeFlowFrames.Clear();
                activeFlowView = null;
            }
        }
        internal void SetActiveFlowReferences(IEnumerable<string> frameIds, string viewId) {
            var retained = frameIds == null ? new Frame[0] :
                frameIds.Where(id => id != null).Distinct().Select(FindFrame).Where(frame => frame != null).ToArray();
            lock (referencesGate) {
                activeFlowFrames.Clear();
                if (enabled)
                    foreach (var frame in retained) activeFlowFrames.Add(frame.Id, frame);
                activeFlowView = enabled ? viewId : null;
            }
        }
        public volatile string Error;
        public Action ShowRequested;
        public Action ExitRequested;
        public Action BrowserShowRequested;
        public Func<bool> BrowserEmbedded,BrowserStandaloneChosen;
        public Action<string> SelectDisplayRequested;
        long requests;
        public long RequestCount { get { return Interlocked.Read(ref requests); } }
        internal DateTime LastDesktopActionUtc { get { return actions.LastDesktopActionUtc; } }
        public static string PipeName { get { return "DotsScreen-v1-" + WindowsIdentity.GetCurrent().User.Value; } }
        internal static string StopPipeName { get { return PipeName+"-stop"; } }
        internal static string DirectorPipeName { get { return PipeName+"-director"; } }
        internal static bool IsStopRequest(Dictionary<string,object> request){
            object operation,action;
            return request!=null&&request.TryGetValue("operation",out operation)&&
                (Object.Equals(operation,"hands_stop")||Object.Equals(operation,"hands_control")&&
                 request.Count==2&&request.TryGetValue("action",out action)&&Object.Equals(action,"stop"));
        }
        public static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 33554432, RecursionLimit = 32 }; }
        public CaptureApi(CaptureEngine captureEngine) { engine = captureEngine;activityRecorder=new ActivityRecorder(engine);actions.ReviewRecord=activityRecorder.Record; handsIdleSeconds=preferences.HandsTimeoutSeconds; try { Library = new SavedLibrary(SavedLibrary.DefaultPath); } catch(Exception e) { LibraryError = e.GetBaseException().Message; } }
        public void Start() {
            AutomationWatcher.Start();
            Windows.StartForegroundNotifications();
            Task.Run(()=>Listen(PipeName));
            Task.Run(()=>Listen(StopPipeName));
            Task.Run(()=>Listen(DirectorPipeName));
        }
        NamedPipeServerStream activeDirector;
        internal readonly DirectorSessions Director=new DirectorSessions();
        object DirectorRequest(Dictionary<string,object> request){
            BenchmarkHarness.GuardTaskOperation("director",request);
            if(!Enabled)throw new InvalidOperationException("Agent access is off.");
            return Director.Query(this,request);
        }
        internal object DirectorActiveChain(string id){
            AutomationWorkspace current;
            lock(automationGate)current=automations;
            return current==null?null:current.DirectorActiveChain(id);
        }
        internal string DirectorImage(Frame frame,Dictionary<string,object> request){
            using(var view=ImageRenderer.View(frame,Region(request,frame),1280,false,null,"DIRECTOR EVIDENCE",historical:true))
                return Convert.ToBase64String(view.Encode());
        }
        internal void PairDirectorReference(Dictionary<string,object> response,string referenceId){
            if(referenceId==""){response["reference_status"]="not_pinned";return;}
            try{
                var result=FlowJson.Obj(FlowJson.Copy(NeedLibrary().ReferenceRequest(new Dictionary<string,object>{
                    {"action","view"},{"reference_id",referenceId}})));
                response["reference_image"]=result["image"];
                response["reference"]=result["reference"];
                response["reference_status"]="available";
                response["image_manifest"]=new object[]{new{index=0,role="director_evidence",label="Archived chain image"},
                    new{index=1,role="pinned_reference",label=FlowJson.Str(FlowJson.Obj(result["reference"]),"label"),reference_id=referenceId}};
            }catch(ArgumentException){response["reference_status"]="reference_unavailable";}
              catch(IOException){response["reference_status"]="reference_unavailable";}
        }
        void Listen(string name) {
            bool stopOnly=name==StopPipeName,directorOnly=name==DirectorPipeName;
            while (!stopping) {
                try {
                    var security = new PipeSecurity(); security.SetAccessRuleProtection(true, false);
                    security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
                    using (var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, security)) {
                        lock (gate) { if (stopping) return; if(stopOnly)activeStop=pipe;else if(directorOnly)activeDirector=pipe;else active=pipe; }
                        pipe.WaitForConnection();
                        using (var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, true))
                        using (var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true }) {
                            var read = Task.Run(() => ReadRequest(reader));
                            if (!read.Wait(3000)) continue;
                            object response;
                            try {
                                string raw=read.Result;
                                var request=Json().Deserialize<Dictionary<string,object>>(raw);
                                if(raw.Length>98304&&(FlowJson.Str(request,"operation")!="reference"||FlowJson.Str(request,"action")!="pin"))
                                    throw new ArgumentException("Request too large.");
                                if(stopOnly&&!IsStopRequest(request))throw new ArgumentException("This connection accepts only a Hands Stop request.");
                                if(directorOnly&&FlowJson.Str(request,"operation")!="director")
                                    throw new ArgumentException("The director connection accepts read-only director queries.");
                                response=directorOnly?DirectorRequest(request):HandleRequest(request);
                            }
                            catch (Exception error) { response = RequestFailure(error); }
                            var write = writer.WriteLineAsync(Json().Serialize(response));
                            write.Wait(5000);
                        }
                    }
                    if(!stopOnly&&!directorOnly)Error = null;
                } catch (Exception error) {
                    if (!stopping) { if(!stopOnly&&!directorOnly)Error = error.GetBaseException().Message; Thread.Sleep(100); }
                } finally { lock (gate) { if(stopOnly)activeStop=null;else if(directorOnly)activeDirector=null;else active=null; } }
            }
        }
        static string ReadRequest(StreamReader reader) {
            var text = new StringBuilder(); int c;
            while ((c = reader.Read()) != -1 && c != '\n') { if (text.Length >= SavedLibrary.ReferenceRequestMaxChars) throw new InvalidDataException("Request too large."); text.Append((char)c); }
            return text.ToString();
        }
        static int Integer(Dictionary<string, object> request, string key, int fallback, int minimum, int maximum) {
            if (!request.ContainsKey(key)) return fallback;
            object value = request[key];
            if (!(value is int) && !(value is long) && !(value is decimal) && !(value is double)) throw new ArgumentException(key + " must be an integer.");
            double number = Convert.ToDouble(value);
            if (number < minimum || number > maximum || number != Math.Floor(number)) throw new ArgumentException(key + " must be an integer from " + minimum + " to " + maximum + ".");
            return (int)number;
        }
        static double Number(Dictionary<string, object> request, string key) {
            object value;
            request.TryGetValue(key, out value);
            return Number(value,key);
        }
        static double Number(object value,string key) {
            if (!(value is int) && !(value is long) && !(value is decimal) && !(value is double)) throw new ArgumentException(key + " must be a number.");
            return Convert.ToDouble(value);
        }
        void Remember(Frame[] frames) {
            lock (referencesGate) {
                if (!enabled) return;
                var now = DateTime.UtcNow;
                var expiry = now.AddMilliseconds(ObservationLifetime.Milliseconds);
                references.RemoveAll(r => r.Item2 < now);
                foreach (var frame in frames) {
                    references.RemoveAll(r => r.Item1.Id == frame.Id);
                    references.Add(Tuple.Create(frame, expiry));
                }
                long bytes = references.Sum(r => r.Item1.Jpeg.LongLength);
                int count = references.Count;
                references.RemoveAll(reference => {
                    if ((count <= FrameReferenceLimit && bytes <= FrameReferenceMemoryLimit) ||
                        activeFlowFrames.ContainsKey(reference.Item1.Id)) return false;
                    bytes -= reference.Item1.Jpeg.LongLength;
                    count--;
                    return true;
                });
            }
        }
        internal Frame FindFrame(string id) {
            if (id == null) return null;
            var frame = engine.Find(id);
            if (frame != null) return frame;
            lock (referencesGate) {
                var now = DateTime.UtcNow;
                if (activeFlowFrames.TryGetValue(id, out frame) && ObservationLifetime.Fits(frame.CapturedUtc, 0))
                    return frame;
                references.RemoveAll(r => r.Item2 < now);
                var reference = references.LastOrDefault(r => r.Item1.Id == id);
                return reference == null ? null : reference.Item1;
            }
        }
        static Frame[] HistoryOverview(Frame[] matching, int count) {
            if (count == 1) return new[]{matching[matching.Length-1]};
            var result = new Frame[count];
            var start = matching[0].CapturedUtc;
            var span = matching[matching.Length-1].CapturedUtc - start;
            for (int i = 0, index = 0; i < count; i++, index++) {
                var target = start.AddTicks(span.Ticks * i / (count-1));
                int last = matching.Length-count+i;
                while (index < last && (matching[index+1].CapturedUtc-target).Duration() <
                    (matching[index].CapturedUtc-target).Duration()) index++;
                result[i] = matching[index];
            }
            return result;
        }
        Frame Resolve(Dictionary<string, object> request, bool requireId) {
            if (!request.ContainsKey("frame_id")) {
                if (requireId) throw new ArgumentException("frame_id is required for zoom. It must identify the exact original frame.");
                return engine.Snapshot().LastOrDefault();
            }
            string id = request["frame_id"] as string;
            if (id == null || id.Length != 32) throw new ArgumentException("frame_id must be an exact 32-character frame identifier.");
            var frame = FindFrame(id);
            if (frame != null) return frame;
            throw new ArgumentException("Frame expired or unknown. Request a new view or history. No substitute image was returned.");
        }
        string RegisterView(string frameId,string savedId,System.Drawing.Rectangle source,System.Drawing.Rectangle content,System.Drawing.Size output){
            lock(referencesGate){
                var now=DateTime.UtcNow;
                mappings.RemoveAll(m=>m.ExpiresUtc<now);
                var mapping=new ViewMapping{Id=Guid.NewGuid().ToString("N"),FrameId=frameId,SavedId=savedId,Source=source,Content=content,Output=output,ExpiresUtc=now.AddMilliseconds(ObservationLifetime.Milliseconds)};
                mappings.Add(mapping);
                if(mappings.Count>ViewMappingLimit)mappings.RemoveAt(mappings[0].Id==activeFlowView?1:0);
                return mapping.Id;
            }
        }
        static System.Drawing.Rectangle ReadRect(Dictionary<string,object> data){return new System.Drawing.Rectangle(Convert.ToInt32(data["x"]),Convert.ToInt32(data["y"]),Convert.ToInt32(data["width"]),Convert.ToInt32(data["height"]));}
        static object DesktopViewRequest(string display,string afterUtc,string meaning){
            var arguments=new Dictionary<string,object>{{"max_edge",1280},{"after_utc",afterUtc}};
            if(display!=null)arguments["display_id"]=display;
            return new{tool="screen_view",arguments=arguments,meaning=meaning};
        }
        static object HandsHistoryRequest(string actionId){
            return actionId==null?null:(object)new{tool="body_actions",arguments=new{source="hands",action_id=actionId}};
        }
        internal static string InputFailureDisplay(Exception error,bool partial){
            var display=error.Data["input_display_id"] as string;
            return partial?display:error.GetBaseException().Data["required_display_id"] as string??display;
        }
        internal static object InputTargetCheck(Exception error){
            var detail=error.GetBaseException().Data["target_check"] as string;
            return detail==null?null:Json().DeserializeObject(detail);
        }
        static object RequestFailure(Exception error){
            var input=error as InputAttemptException;
            bool? sent=input==null?error.Data["input_submitted"] as bool?:input.InputSubmitted;
            var actionId=error.Data["action_id"] as string;
            var display=InputFailureDisplay(error,sent==true);
            return new{
                ok=false,error=error.Message,origin="body_runtime",input_submitted=sent,
                action_id=actionId,input_display_id=display,completed_sequence_steps=error.Data["completed_steps"],
                target_check=InputTargetCheck(error),
                observation=error.Data.Contains("observation")?Json().DeserializeObject((string)error.Data["observation"]):null,
                execution=error.Data.Contains("execution")?Json().DeserializeObject((string)error.Data["execution"]):null,
                observation_request=sent.HasValue||error.Data.Contains("execution")
                    ?DesktopViewRequest(display,DateTime.UtcNow.ToString("o"),sent==true
                      ?"Inspect the post-input image and action history before choosing any remaining input."
                      :"Inspect current pixels before correcting the rejected action.")
                    :null,
                action_history_request=HandsHistoryRequest(actionId)
            };
        }
        Dictionary<string,object> ImageResponse(RenderedImage rendered, object historyInfo = null, object savedInfo = null) {
            using (rendered) {
                var metadata=Json().Deserialize<Dictionary<string,object>>(Json().Serialize(rendered.Metadata));
                string savedId=savedInfo==null?null:(string)Json().Deserialize<Dictionary<string,object>>(Json().Serialize(savedInfo))["saved_id"];
                if(metadata.ContainsKey("panels")){foreach(Dictionary<string,object> panel in (System.Collections.ArrayList)metadata["panels"]){var frame=(Dictionary<string,object>)panel["frame"];panel["view_id"]=RegisterView((string)frame["id"],null,new System.Drawing.Rectangle(0,0,Convert.ToInt32(frame["width"]),Convert.ToInt32(frame["height"])),ReadRect((Dictionary<string,object>)panel["contentRect"]),rendered.Bitmap.Size);}}
                else metadata["view_id"]=RegisterView((string)((Dictionary<string,object>)metadata["frame"])["id"],savedId,rendered.SourceRect,rendered.ContentRect,rendered.Bitmap.Size);
                metadata["targetHint"]="For a box measured in THIS returned image's pixel coordinates, call screen_target using its view_id and coordinate_space=view_pixels. History has one view_id per panel; coordinates still refer to the whole contact sheet. Caption/letterbox boxes are rejected.";
                var sourceFrame=metadata.ContainsKey("frame")?metadata["frame"] as Dictionary<string,object>:null;
                object observation=sourceFrame==null?null:(object)new{frame=sourceFrame,view_id=metadata["view_id"],source_kind=savedId!=null?"historical_saved":Equals(sourceFrame["captureMode"],"on_demand")?"on_demand_desktop":"rolling_desktop",served_utc=DateTime.UtcNow.ToString("o"),default_input_deadline_utc=DateTimeOffset.Parse((string)sourceFrame["capturedUtc"]).UtcDateTime.AddMilliseconds(ObservationLifetime.Milliseconds).ToString("o"),inspection_required=true,meaning="This identifies delivered pixels; it does not assert that the agent viewed them. A focus ID or newer rolling frame is not a substitute. Explicit bounded flow authorization is separate from default freshness."};
                return new Dictionary<string,object>{
                    {"ok",true},{"capture",engine.Status()},{"presentation",metadata},{"observation",observation},
                    {"history",historyInfo},{"saved",savedInfo},
                    {"limits",new { maxEdge = OutputEdge, recentFrameReferences = FrameReferenceLimit, frameReferenceMemoryLimitBytes = FrameReferenceMemoryLimit, viewMappingLimit = ViewMappingLimit, referenceTtlSeconds = ObservationLifetime.Milliseconds / 1000 }},
                    {"image",Convert.ToBase64String(rendered.Encode())},{"mimeType","image/jpeg"}
                };
            }
        }
        static string StringArg(Dictionary<string,object> request,string key,int max,bool required=false){object value;if(!request.TryGetValue(key,out value)){if(required)throw new ArgumentException(key+" is required.");return null;}string text=value as string;if(text==null||text.Length>max||(required&&text.Length==0))throw new ArgumentException(key+" must be a string of at most "+max+" characters.");return text;}
        static bool? BoolArg(Dictionary<string,object> request,string key){if(!request.ContainsKey(key))return null;if(!(request[key] is bool))throw new ArgumentException(key+" must be true or false.");return (bool)request[key];}
        SavedLibrary NeedLibrary(){if(Library==null)throw new IOException("Saved library unavailable: "+LibraryError);return Library;}
        internal void RequireWindowFocus(){
            if(!Enabled||!FocusEnabled)throw new InvalidOperationException("Agent window focus is disabled in Dots Body. Enable Allow agent access and Allow window focus in Settings.");
        }
        public object FocusWindow(string id,bool follow,bool fromAgent=true,bool waitForView=true,Func<bool> runAllowed=null,bool showView=false){
            if(fromAgent)RequireWindowFocus();
            var target=Windows.Refresh(Windows.Resolve(id));
            bool retryRestore=true,verifyImage=waitForView||target.Minimized;
            Func<bool> allowed=()=> (!fromAgent||Enabled&&FocusEnabled&&InputEnabled)&&(runAllowed==null||runAllowed());
            if(Enabled)MarkHandsActivity(target.DisplayId,handsIdleSeconds);
            var focusRecord=actions.Begin("focus",target.Id,null);
            try{
            bool focused=false,captionSubmitted=false;
            string method=null,reason="Focus stopped before activation.";
            const string hiddenReason="Windows is hiding the target window. If it is on another virtual desktop, switch to it in Task View and inspect the window again.";
            DateTime verified=DateTime.UtcNow;
            Frame frame=null;string viewError=null;
            while(allowed()){
                if(target.Cloaked){reason=hiddenReason;break;}
                method="native";
                bool activated=Windows.Focus(target);
                if(!activated&&fromAgent&&!captionSubmitted&&engine.Running&&allowed()){
                    // Native restore can move an iconic window to a different monitor.
                    var restored=Windows.TryRefresh(target);
                    if(restored==null){reason="The target window closed or became unavailable during focus.";break;}
                    target=restored;
                    if(target.Cloaked){reason=hiddenReason;break;}
                    var source=engine.Snapshot().LastOrDefault(f=>f.Display==target.DisplayId&&ObservationLifetime.Fits(f.CapturedUtc,0));
                    if(source==null)source=engine.CaptureDisplay(target.DisplayId);
                    if(source!=null&&Input.TryClickCaption(Windows,target,source,()=>allowed()&&engine.Running&&engine.Error==null)){
                        captionSubmitted=true;
                        method="title_bar";
                        activated=Windows.WaitForForeground(target);
                    }
                }
                var activatedWindow=activated&&allowed()?Windows.TryRefresh(target):null;
                if(activatedWindow!=null&&!activatedWindow.Cloaked){
                    target=activatedWindow;
                    if(Enabled&&HandsActivity.Item1!=target.DisplayId)MarkHandsActivity(target.DisplayId,handsIdleSeconds);
                    if(follow&&target.DisplayId!=engine.SelectedDisplay){
                        if(SelectDisplayRequested==null)throw new InvalidOperationException("Capture UI is starting.");
                        SelectDisplayRequested(target.DisplayId);SaveDisplayPreference();
                    }
                    verified=DateTime.UtcNow;
                    if(verifyImage&&engine.Running){
                        try{frame=ViewAfter(verified,target.DisplayId,1600);}
                        catch(Exception error){viewError=error.GetBaseException().Message;}
                    }
                }
                var current=Windows.TryRefresh(target);
                if(current!=null)target=current;
                if(activated&&current!=null&&current.Foreground&&!current.Minimized&&allowed()){
                    focused=true;
                    reason=null;
                    if(frame!=null&&frame.Display!=target.DisplayId){
                        frame=null;
                        viewError="The target window changed displays while capturing.";
                    }
                    break;
                }
                frame=null;
                reason=current==null?"The target window closed or became unavailable during focus.":current.Cloaked?hiddenReason:activated
                    ?"Foreground changed before the response. Re-query windows and revalidate the target."
                    :"Windows did not activate the target. If its surface is visible, inspect it and click a known activation point.";
                // A window can minimize during activation as well as before it.
                if(!retryRestore||current==null||!current.Minimized||!allowed())break;
                retryRestore=false;
                verifyImage=true;
                focusRecord["restore_retried"]=true;
                viewError=null;
            }
            focusRecord["caption_input_submitted"]=captionSubmitted;
            if(frame!=null){Remember(new[]{frame});focusRecord["source_frame_id"]=frame.Id;}actions.Finish(focusRecord,focused?"focused":"focus_denied");
            var receipt=new{ok=true,action_id=focusRecord["action_id"],startedUtc=focusRecord["startedUtc"],completedUtc=focusRecord["completedUtc"],focused=focused,focus_method=focused?method:null,restore_retried=focusRecord.ContainsKey("restore_retried"),caption_input_submitted=captionSubmitted,reason=reason,view_error=viewError,window=target.Metadata(),verifiedUtc=verified.ToString("o"),captureDisplayId=engine.SelectedDisplay,
                inspect_view=frame==null?null:(object)new{tool="screen_view",arguments=new{frame_id=frame.Id,max_edge=1280},meaning="View and inspect this exact frame; focus metadata alone is not inspected evidence."},freshFrameId=frame==null?null:frame.Id,freshCaptureUtc=frame==null?null:frame.CapturedUtc.ToString("o"),capture=engine.Status(),
                observation_request=focused?null:DesktopViewRequest(target.DisplayId,(string)focusRecord["completedUtc"],"Inspect the target display after the focus attempt."),
                action_history_request=focused?null:HandsHistoryRequest((string)focusRecord["action_id"]),
                nextStep=!focused?"Follow observation_request to inspect the focus outcome before choosing input.":!engine.Running?"Capture is paused. Start it, then request a new view.":frame==null?"Request screen_view with window.display_id to inspect the focused window.":"Request screen_view with freshFrameId for the frame captured after focus. Verify the UI before any later input."};
            if(!showView||frame==null||!Enabled)return receipt;
            var response=FlowJson.Obj(FlowJson.Copy(receipt));
            try{
                var view=ImageResponse(ImageRenderer.View(frame,ImageRenderer.Full(frame),Math.Min(OutputEdge,1280),engine.Running,engine.Error));
                foreach(string key in new[]{"presentation","observation","image","mimeType"})response[key]=view[key];
                response["nextStep"]="Inspect the attached image of the focused window monitor before targeting input.";
            }catch(Exception error){response["view_error"]=error.GetBaseException().Message;}
            return response;
            }catch{actions.Finish(focusRecord,"failed_or_uncertain");throw;}
        }
        static System.Drawing.Rectangle Region(Dictionary<string,object> request,Frame frame){int count=new[]{"x","y","width","height"}.Count(request.ContainsKey);if(count==0)return ImageRenderer.Full(frame);if(count!=4)throw new ArgumentException("A crop needs all of x,y,width,height, normalized to the full original frame.");return ImageRenderer.NormalizedCrop(frame,Number(request,"x"),Number(request,"y"),Number(request,"width"),Number(request,"height"));}
        internal static void CheckCheckpointRegion(Dictionary<string,object> region){
            FlowJson.Keys(region,"x","y","width","height");
            ImageRenderer.CheckNormalizedCrop(Number(region,"x"),Number(region,"y"),Number(region,"width"),Number(region,"height"));
        }
        static System.Drawing.Bitmap StabilitySample(System.Drawing.Bitmap image,System.Drawing.Rectangle crop){
            double scale=Math.Min(1.0,192.0/Math.Max(crop.Width,crop.Height));
            var sample=new System.Drawing.Bitmap(Math.Max(1,(int)(crop.Width*scale)),Math.Max(1,(int)(crop.Height*scale)));
            try{
                using(var graphics=System.Drawing.Graphics.FromImage(sample)){
                    graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    graphics.DrawImage(image,new System.Drawing.Rectangle(System.Drawing.Point.Empty,sample.Size),crop,System.Drawing.GraphicsUnit.Pixel);
                }
                return sample;
            }catch{sample.Dispose();throw;}
        }
        internal Frame SettleCheckpoint(string display,Dictionary<string,object> region,Frame changeFrom,
            int timeoutMs,Action check,Action<int> wait,out string status){
            var clock=System.Diagnostics.Stopwatch.StartNew();
            string target=display??engine.SelectedDisplay;
            Func<System.Drawing.Size,System.Drawing.Rectangle> crop=size=>region==null?
                new System.Drawing.Rectangle(System.Drawing.Point.Empty,size):
                ImageRenderer.NormalizedCrop(size,Number(region,"x"),Number(region,"y"),Number(region,"width"),Number(region,"height"));
            System.Drawing.Bitmap baseline=null;
            var baselineBounds=System.Drawing.Rectangle.Empty;
            Frame latest=null;
            long quietSince=0;
            status="changing";
            using(var source=changeFrom==null?null:changeFrom.Decode())
            using(var before=source==null?null:StabilitySample(source,crop(source.Size))){
            try{
                do{
                    check();
                    long started=clock.ElapsedMilliseconds;
                    if(baseline!=null&&started-quietSince>=180){
                        bool matches=false;
                        latest=engine.CaptureDisplay(target,full=>{
                            if(full.Size!=baselineBounds.Size)return;
                            using(var finalSample=StabilitySample(full,crop(full.Size)))
                                matches=LocalRevalidation.Compare(baseline,finalSample).Matches&&
                                    (before==null||!LocalRevalidation.Compare(before,finalSample).Matches);
                        });
                        if(matches&&latest.Bounds==baselineBounds){status="settled";break;}
                        baseline.Dispose();baseline=null;
                    }else{
                        System.Drawing.Rectangle sampleBounds;
                        using(var raw=engine.CaptureRegion(target,crop,out sampleBounds))
                        using(var sample=StabilitySample(raw,new System.Drawing.Rectangle(System.Drawing.Point.Empty,raw.Size))){
                            check();
                            if(before!=null&&sampleBounds!=changeFrom.Bounds)
                                throw new InvalidOperationException("Display geometry changed while waiting for the checkpoint.");
                            if(before!=null&&LocalRevalidation.Compare(before,sample).Matches){
                                if(baseline!=null)baseline.Dispose();
                                baseline=null;
                            }else if(baseline==null||baselineBounds!=sampleBounds||!LocalRevalidation.Compare(baseline,sample).Matches){
                                if(baseline!=null)baseline.Dispose();
                                baseline=(System.Drawing.Bitmap)sample.Clone();
                                baselineBounds=sampleBounds;
                                quietSince=started;
                            }
                        }
                    }
                    var elapsed=clock.ElapsedMilliseconds;
                    int remaining=timeoutMs-(int)elapsed;
                    int untilQuiet=baseline==null?65:(int)Math.Max(1,180-(elapsed-quietSince));
                    if(remaining>0)wait(Math.Min(65,Math.Min(untilQuiet,remaining)));
                }while(clock.ElapsedMilliseconds<timeoutMs);
                check();
                if(status!="settled"){
                    bool unchanged=false;
                    latest=engine.CaptureDisplay(target,full=>{
                        if(before==null||full.Size!=changeFrom.Bounds.Size)return;
                        using(var sample=StabilitySample(full,crop(full.Size)))
                            unchanged=LocalRevalidation.Compare(before,sample).Matches;
                    });
                    if(unchanged&&latest.Bounds==changeFrom.Bounds)status="unchanged";
                }
                check();
                Remember(new[]{latest});
                return latest;
            }finally{if(baseline!=null)baseline.Dispose();}
            }
        }
        ViewMapping ResolveView(string id){
            lock(referencesGate){
                var mapping=mappings.FirstOrDefault(m=>m.Id==id&&m.ExpiresUtc>=DateTime.UtcNow);
                if(mapping!=null)return mapping;
            }
            throw new ArgumentException("View mapping expired or unknown. Inspect a new view.");
        }
        internal string InputViewFrameId(string viewId){
            return ResolveInputView(viewId).FrameId;
        }
        ViewMapping ResolveInputView(string viewId){
            var mapping=ResolveView(viewId);
            if(mapping.FrameId==null||mapping.SavedId!=null)throw new ArgumentException("Pointer input needs a live desktop view.");
            return mapping;
        }
        static System.Drawing.Rectangle ViewBox(Frame frame,ViewMapping mapping,Dictionary<string,object> box,bool normalized){
            double x=Number(box,"x"),y=Number(box,"y"),width=Number(box,"width"),height=Number(box,"height");
            return normalized?TargetMapping.FromNormalizedView(frame,mapping.Source,mapping.Content,mapping.Output,x,y,width,height):
                TargetMapping.FromView(frame,mapping.Source,mapping.Content,x,y,width,height);
        }
        Func<double,double,System.Drawing.Point> InputViewMapper(Dictionary<string,object> request,string viewId,out string sourceFrameId){
            var mapping=ResolveInputView(viewId);
            string frameId=StringArg(request,"frame_id",32);
            if(frameId!=null&&frameId!=mapping.FrameId)throw new ArgumentException("The view_id and frame_id describe different observations.");
            string space=StringArg(request,"coordinate_space",32)??"view_pixels";
            if(space!="view_pixels"&&space!="view_normalized")throw new ArgumentException("Pointer view coordinates must use view_pixels or view_normalized.");
            var frame=Resolve(new Dictionary<string,object>{{"frame_id",mapping.FrameId}},true);
            sourceFrameId=frame.Id;
            return (x,y)=>{
                try{
                    var point=TargetMapping.PointFromView(frame,mapping.Source,mapping.Content,mapping.Output,x,y,space=="view_normalized");
                    return new System.Drawing.Point(frame.Bounds.X+point.X,frame.Bounds.Y+point.Y);
                }catch(ArgumentException error){
                    error.Data["required_display_id"]=frame.Display;
                    throw;
                }
            };
        }
        static string PointerViewId(Dictionary<string,object> request){
            var space=StringArg(request,"coordinate_space",32);
            if(space=="desktop_pixels"){
                if(request.ContainsKey("view_id"))throw new ArgumentException("Use frame_id with desktop_pixels. Use view_pixels or view_normalized with view_id.");
                return null;
            }
            return space!=null||request.ContainsKey("view_id")?StringArg(request,"view_id",32,true):null;
        }
        Dictionary<string,object> MapPointerView(Dictionary<string,object> request,string viewId,string action){
            string sourceFrameId;
            var map=InputViewMapper(request,viewId,out sourceFrameId);
            var mapped=new Dictionary<string,object>(request){{"mapped_view_id",viewId}};
            mapped["frame_id"]=sourceFrameId;
            foreach(string prefix in action=="drag"?new[]{"","end_"}:new[]{""}){
                string x=prefix+"x",y=prefix+"y";
                if(!request.ContainsKey(x)||!request.ContainsKey(y))throw new ArgumentException(x+" and "+y+" are required.");
                var point=map(Number(request,x),Number(request,y));
                mapped[x]=point.X;
                mapped[y]=point.Y;
            }
            return mapped;
        }
        public object PerformInput(Dictionary<string,object> request,Func<bool> runAllowed=null,ExecutionPermit permit=null,Frame[] pathFrames=null){
            if(!Enabled||!InputEnabled)throw new InvalidOperationException("Agent input is disabled. Enable Allow agent access and Allow mouse and keyboard in Dots Body.");
            string action=StringArg(request,"action",20,true);
            bool pointer=new[]{"move","click","double_click","drag","hold","scroll"}.Contains(action);
            if(!pointer&&action!="text"&&action!="key")throw new ArgumentException("Unknown Hands action.");
            if(request.ContainsKey("view_id")||request.ContainsKey("coordinate_space")){
                try{
                    if(!pointer)throw new ArgumentException("Only pointer input accepts view coordinates.");
                    var viewId=PointerViewId(request);
                    if(viewId!=null)request=MapPointerView(request,viewId,action);
                }catch(ArgumentException error){error.Data["input_submitted"]=false;throw;}
            }
            foreach(string key in pointer?new[]{"x","y"}:new string[0])if(!request.ContainsKey(key))throw new ArgumentException(key+" is required in physical desktop pixels.");
            if(action=="drag"&&(!request.ContainsKey("end_x")||!request.ContainsKey("end_y")))throw new ArgumentException("Drag requires end_x and end_y in physical desktop pixels.");
            string windowId=StringArg(request,"window_id",32);var window=windowId==null?(pointer?null:Windows.CurrentForeground()):Windows.Resolve(windowId);
            StringArg(request,"frame_id",32,true);if(permit==null&&request.ContainsKey("execution"))permit=AuthorizeExecution(FlowJson.Obj(request["execution"]),StringArg(request,"frame_id",32,true),StringArg(request,"view_id",32));var frame=permit==null?Resolve(request,true):permit.Observation;if(permit!=null)window=PermitWindow(windowId,window,permit);
            MarkHandsActivity(frame.Display,handsIdleSeconds);
            var details=new Dictionary<string,object>();
            foreach(string key in new[]{"x","y","end_x","end_y","button","steps","duration_ms","chord","modifiers"})if(request.ContainsKey(key))details[key]=request[key];
            details["observation"]=new{frame_id=frame.Id,captured_utc=frame.CapturedUtc.ToString("o"),display_id=frame.Display,window_id=window==null?null:window.Id,attempt_started_utc=DateTime.UtcNow.ToString("o"),default_input_deadline_utc=frame.CapturedUtc.AddMilliseconds(ObservationLifetime.Milliseconds).ToString("o")};
            if(request.ContainsKey("mapped_view_id"))details["view_id"]=request["mapped_view_id"];
            details["execution"]=permit==null?null:permit.Metadata();
            details["targeting"]=windowId==null?(pointer?"desktop_coordinates":"current_foreground"):"explicit_window";
            var record=actions.Begin(action,window==null?null:window.Id,frame.Id,action=="text"?(int?)(StringArg(request,"text",1000)??"").Length:null,details);
            try{var result=Input.Run(Windows,window,frame,()=>Enabled&&InputEnabled&&engine.Running&&engine.Error==null&&(runAllowed==null||runAllowed()),action,
                Integer(request,"x",pointer?Int32.MinValue:0,-100000,100000),Integer(request,"y",pointer?Int32.MinValue:0,-100000,100000),
                Integer(request,"end_x",action=="drag"?Int32.MinValue:0,-100000,100000),Integer(request,"end_y",action=="drag"?Int32.MinValue:0,-100000,100000),
                StringArg(request,"button",10)??"left",Integer(request,"steps",0,-20,20),Integer(request,"duration_ms",400,HandsInput.MinimumDuration(action),2000),StringArg(request,"text",1000),StringArg(request,"chord",80),StringArg(request,"modifiers",40),permit,pathFrames);details["execution"]=permit==null?null:permit.Metadata();actions.Finish(record,"submitted");var response=Json().Deserialize<Dictionary<string,object>>(Json().Serialize(result));foreach(string key in new[]{"action_id","startedUtc","completedUtc"})response[key]=record[key];response["execution"]=permit==null?null:permit.Metadata();response["verify_view"]=DesktopViewRequest((string)response["verifyDisplayId"],(string)record["completedUtc"],"Inspect a capture newer than input completion to verify the application result.");return response;}catch(Exception error){error.Data["action_id"]=record["action_id"];if(!error.Data.Contains("input_display_id"))error.Data["input_display_id"]=frame.Display;details["execution"]=permit==null?null:permit.Metadata();if(permit!=null&&permit.Local!=null)error.Data["execution"]=Json().Serialize(permit.Metadata());var inputError=error as InputAttemptException;if(inputError!=null)error.Data["input_submitted"]=inputError.InputSubmitted;record["input_submitted"]=inputError==null?(object)null:inputError.InputSubmitted;record["error"]=error.Message;object targetCheck=InputTargetCheck(error);if(targetCheck!=null)details["target_check"]=targetCheck;error.Data["observation"]=Json().Serialize(details["observation"]);actions.Finish(record,inputError!=null&&!inputError.InputSubmitted?"rejected_before_input":"failed_or_uncertain");throw;}
        }
        internal string TestDisplayId{get{return engine.SelectedDisplay;}}
        internal object RunCancellationTest(DesktopWindow window,System.Drawing.Point start,System.Drawing.Point end,Func<bool> fixtureAlive){
            var frame=engine.Snapshot().LastOrDefault();
            if(frame==null||frame.Display!=window.DisplayId)throw new InvalidOperationException("No source frame on the test display yet. Retry after capture is ready.");
            var row=actions.Begin("cancellation_test",window.Id,frame.Id,null,new Dictionary<string,object>{{"duration_ms",8000},{"scope","owner-started disposable app window only"}});
            var clock=System.Diagnostics.Stopwatch.StartNew();
            try{Input.RunCancellationTest(Windows,window,frame,()=>Enabled&&InputEnabled&&engine.Running&&engine.Error==null&&fixtureAlive(),start,end);actions.Finish(row,"submitted");return new{completed=true,elapsedMs=clock.ElapsedMilliseconds,stopReason=(string)null};}
            catch(Exception error){row["stopReason"]=lastStopReason;actions.Finish(row,lastStopReason=="escape"?"cancelled":"failed_or_uncertain");return new{completed=false,elapsedMs=clock.ElapsedMilliseconds,stopReason=lastStopReason,error=error.Message};}
            finally{if(InputEnabled)StopHands();}
        }
        static DateTime Timestamp(Dictionary<string, object> request, string key, DateTime fallback) {
            if (!request.ContainsKey(key)) return fallback;
            string value = request[key] as string; DateTimeOffset parsed;
            if (value == null || !System.Text.RegularExpressions.Regex.IsMatch(value, @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,7})?(Z|[+-]\d{2}:\d{2})$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ||
                !DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out parsed))
                throw new ArgumentException(key + " must be a full ISO 8601 date/time with Z or an explicit UTC offset.");
            return parsed.UtcDateTime;
        }
        object Handle(string line) {
            return HandleRequest(Json().Deserialize<Dictionary<string,object>>(line));
        }
        object HandleRequest(Dictionary<string,object> request) {
            Interlocked.Increment(ref requests);
            string operation = request.ContainsKey("operation") ? request["operation"] as string : null;
            BenchmarkHarness.GuardTaskOperation(operation,request);
            ExpireHandsActivity();
            if (operation == "status") return new { ok = true, appProcessId = System.Diagnostics.Process.GetCurrentProcess().Id, agentAccess = Enabled, capture = engine.Status(), version = ReleaseNotes.Version,
                library = Library == null ? (object)new { available=false,error=LibraryError } : Library.Status(), ocr=LocalOcr.Status(),
                windowFocusEnabled=FocusEnabled, handsInputEnabled=InputEnabled,handsBusy=Input.Busy,stopHotkeyRegistered=StopHotkeyRegistered,handsActivity=HandsActivityStatus(),automation_watch=AutomationWatcher.Summary(),
                limits = new { maxEdge = OutputEdge, maxHistoryFrames = 6, recentFrameReferences = FrameReferenceLimit, frameReferenceMemoryLimitBytes = FrameReferenceMemoryLimit, viewMappingLimit = ViewMappingLimit, referenceTtlSeconds = ObservationLifetime.Milliseconds / 1000 } };
            if(operation=="app_exit"){if(ExitRequested!=null)ExitRequested();return new{ok=true};}
            if (operation == "show") { if (ShowRequested != null) ShowRequested(); return new { ok = true }; }
            if(operation=="browser_show"){if(!Enabled)return new{ok=false,error="Agent access is disabled."};if(BrowserShowRequested!=null)BrowserShowRequested();return new{ok=true,hostReady=BrowserEmbedded!=null&&BrowserEmbedded(),standaloneChosen=BrowserStandaloneChosen!=null&&BrowserStandaloneChosen()};}
            if(operation=="benchmark"){if(new[]{"create","begin","end","freeze","fixture_stop"}.Contains(FlowJson.Str(request,"action"))){if(Input.Busy)throw new InvalidOperationException("Input busy; benchmark context unchanged.");Automations.AssertBenchmarkIdle();}return BenchmarkHarness.Request(request);}
            if(operation=="functions")return Automations.Functions(request);
            if(operation=="recipes")return Automations.Recipes(request);
            if(operation=="toolkit")return new ToolkitLibrary(Automations.Library).Request(request);
            if(operation=="watcher")return AutomationWatcher.Request(request,Automations.Library);
            if(operation=="timing")return ActivityTiming.Request(request);
            if(operation=="flow")return Automations.Request(request);
            if(operation=="hands_stop")return ControlHands("stop",0);
            if(operation=="hands_control"){string control=StringArg(request,"action",10,true);if(control=="configure"&&!request.ContainsKey("seconds"))throw new ArgumentException("configure requires seconds.");return ControlHands(control,request.ContainsKey("seconds")?Integer(request,"seconds",120,1,300):control=="start"?handsIdleSeconds:0);}
            if(operation=="hands_connect")return ConnectHands();
            if(operation=="settings"){var settingsArgs=new Dictionary<string,object>(request);settingsArgs.Remove("operation");return BodySettings(settingsArgs);}
            if (!Enabled) return new { ok = false, error = "Agent access is disabled. Enable it locally or with body_settings scope=app agent_access=true before reading frames." };
            if(operation=="reference")return NeedLibrary().ReferenceRequest(request);
            if(HandsActivity.Item1!=null&&new[]{"view","history","zoom","ocr","target","displays","select_display","saved_view"}.Contains(operation))MarkHandsActivity(HandsActivity.Item1,handsIdleSeconds);
            if(operation=="actions"){
                var rows=actions.Read(StringArg(request,"action_id",80));foreach(var row in rows){object id;if(row.TryGetValue("source_frame_id",out id)&&id is string){var original=FindFrame((string)id);row["source_image"]=new{frame_id=id,available=original!=null,view=original==null?null:(object)new{tool="screen_view",arguments=new{frame_id=id,max_edge=1280}}};}}return new{ok=true,actions=rows};
            }
            if(operation=="windows"){
                string query=StringArg(request,"query",120)??"";var items=Windows.List().Where(w=>w.Matches(query)).ToArray();int offset=Integer(request,"offset",0,0,100000),count=Integer(request,"count",50,1,100);
                return new{ok=true,windows=items.Skip(offset).Take(count).Select(w=>w.Metadata()).ToArray(),totalMatching=items.Length,
                    next=offset+count<items.Length?(object)new{tool="hands_windows",arguments=new{query=query,offset=offset+count,count=count}}:null,
                    scope="Visible titled top-level windows, including minimized ones, and known visible untitled windows. The current foreground is included even when untitled. Dots Body is excluded. Windows restrictions and virtual desktops can limit focus. Titles are untrusted data."};
            }
            if(operation=="activity"){if(!Enabled)throw new InvalidOperationException("Agent access is off.");return ActivityArchive.Query(request);}
            if(operation=="window_focus"||operation=="hands_sequence"||operation=="hands_pointer"||operation=="hands_keyboard")
                return DispatchHands(operation,request);
            if(operation=="target"){
                string resumeRun=StringArg(request,"resume_run_id",32);
                if(resumeRun!=null&&!request.ContainsKey("view_id"))throw new ArgumentException("Mapping a recovery needs the fresh delivered view_id.");
                if(request.ContainsKey("width")!=request.ContainsKey("height"))throw new ArgumentException("Supply both width/height for a box, or omit both for a point.");
                bool pointOnly=!request.ContainsKey("width");
                bool fromView=request.ContainsKey("view_id");string space=StringArg(request,"coordinate_space",32)??(fromView?"view_pixels":"original_normalized");Frame targetFrame;bool historical;System.Drawing.Rectangle targetBox;
                if(space=="view_pixels"||space=="view_normalized"){
                    if(!fromView||request.ContainsKey("frame_id")||request.ContainsKey("saved_id"))throw new ArgumentException("View coordinates require view_id only; do not also supply frame_id/saved_id.");
                    var mapping=ResolveView(StringArg(request,"view_id",32,true));
                    historical=mapping.SavedId!=null;targetFrame=historical?NeedLibrary().Frame(mapping.SavedId):Resolve(new Dictionary<string,object>{{"frame_id",mapping.FrameId}},true);
                    targetBox=pointOnly?TargetMapping.PointFromView(targetFrame,mapping.Source,mapping.Content,mapping.Output,Number(request,"x"),Number(request,"y"),space=="view_normalized"):ViewBox(targetFrame,mapping,request,space=="view_normalized");
                }else if(space=="original_normalized"){
                    if(fromView||request.ContainsKey("frame_id")==request.ContainsKey("saved_id"))throw new ArgumentException("original_normalized requires exactly one frame_id or saved_id, without view_id.");
                    historical=request.ContainsKey("saved_id");targetFrame=historical?NeedLibrary().Frame(StringArg(request,"saved_id",32,true)):Resolve(request,true);
                    targetBox=pointOnly?TargetMapping.PointFromView(targetFrame,ImageRenderer.Full(targetFrame),ImageRenderer.Full(targetFrame),targetFrame.Bounds.Size,Number(request,"x"),Number(request,"y"),true):ImageRenderer.NormalizedCrop(targetFrame,Number(request,"x"),Number(request,"y"),Number(request,"width"),Number(request,"height"));
                }else throw new ArgumentException("coordinate_space must be original_normalized, view_pixels or view_normalized.");
                int tx=targetFrame.Bounds.X+targetBox.X+targetBox.Width/2,ty=targetFrame.Bounds.Y+targetBox.Y+targetBox.Height/2;
                var answer=new Dictionary<string,object>{{"ok",true},{"target",TargetMapping.Describe(targetFrame,targetBox,historical,engine.Running,engine.Error)},{"pointer_request",historical?null:(object)new{tool="hands_pointer",arguments=new{action="click",frame_id=targetFrame.Id,x=tx,y=ty}}},{"flow_step",historical?null:(object)new{action="pointer",arguments=new{action="click",x=tx,y=ty,coordinate_space="desktop_pixels"}}},{"source_frame_id",targetFrame.Id},{"warning","Requests do not click. A saved flow target is a historical coordinate, not automatic relocation; inspect a fresh frame and use parameters before reuse."}};
                if(!historical&&engine.Running&&engine.Error==null&&ObservationLifetime.Fits(targetFrame.CapturedUtc,0)){
                    var window=Windows.ObservedAt(targetFrame,new System.Drawing.Point(tx,ty));
                    if(window!=null){
                        answer["observed_window"]=window.Metadata();
                        answer["focus_request"]=new{tool="hands_focus",arguments=new{window_id=window.Id}};
                        answer["focus_step"]=new{action="focus",window_id=window.Id};
                        if(resumeRun!=null)answer["resume_request"]=Automations.MappedClickResume(resumeRun,targetFrame,window,tx,ty);
                    }
                }
                if(resumeRun!=null&&!answer.ContainsKey("resume_request"))
                    throw new ArgumentException("The selected point does not have a verified visible surface in this frame. Reobserve and choose the control.");
                if(BoolArg(request,"annotate")==true){
                    var area=System.Drawing.Rectangle.Intersect(ImageRenderer.Full(targetFrame),new System.Drawing.Rectangle(Math.Max(0,targetBox.X-200),Math.Max(0,targetBox.Y-150),Math.Max(400,targetBox.Width+400),Math.Max(300,targetBox.Height+300)));
                    using(var preview=ImageRenderer.View(targetFrame,area,1280,engine.Running,engine.Error,"TARGET PREVIEW")){
                        float x=preview.ContentRect.X+(targetBox.X+targetBox.Width/2f-preview.SourceRect.X)*preview.ContentRect.Width/preview.SourceRect.Width,y=preview.ContentRect.Y+(targetBox.Y+targetBox.Height/2f-preview.SourceRect.Y)*preview.ContentRect.Height/preview.SourceRect.Height;
                        using(var graphics=System.Drawing.Graphics.FromImage(preview.Bitmap))using(var pen=new System.Drawing.Pen(System.Drawing.Color.OrangeRed,2)){graphics.DrawEllipse(pen,x-9,y-9,18,18);graphics.DrawLine(pen,x-16,y,x+16,y);graphics.DrawLine(pen,x,y-16,x,y+16);if(!pointOnly)graphics.DrawRectangle(pen,preview.ContentRect.X+(targetBox.X-preview.SourceRect.X)*(float)preview.ContentRect.Width/preview.SourceRect.Width,preview.ContentRect.Y+(targetBox.Y-preview.SourceRect.Y)*(float)preview.ContentRect.Height/preview.SourceRect.Height,targetBox.Width*(float)preview.ContentRect.Width/preview.SourceRect.Width,targetBox.Height*(float)preview.ContentRect.Height/preview.SourceRect.Height);}
                        answer["image"]=Convert.ToBase64String(preview.Encode());answer["mimeType"]="image/jpeg";answer["annotation"]=new{meaning="New annotated crop for inspection, not the coordinate space of the source view_id.",source_frame_id=targetFrame.Id,capturedUtc=targetFrame.CapturedUtc.ToString("o"),desktop_x=tx,desktop_y=ty};
                    }
                }
                return answer;
            }
            if(operation=="save"){
                StringArg(request,"frame_id",32,true);var frame=Resolve(request,true);if(frame==null)throw new ArgumentException("Frame unavailable.");
                var saved=NeedLibrary().Save(frame,StringArg(request,"label",120),StringArg(request,"reason",500),BoolArg(request,"pinned")??false);
                return new{ok=true,saved=saved,library=Library.Status()};
            }
            if(operation=="saved_list"){
                var items=NeedLibrary().List();string query=StringArg(request,"query",120)??"";
                var matching=items.Where(i=>(i.Label+" "+i.Reason+" "+i.SavedId).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                int offset=Integer(request,"offset",0,0,100000),count=Integer(request,"count",20,1,50);bool more=offset+count<matching.Length;
                return new{ok=true,items=matching.Skip(offset).Take(count).Select(i=>i.Metadata()).ToArray(),totalMatching=matching.Length,
                    next=more?(object)new{tool="screen_saved_list",arguments=new{offset=offset+count,count=count,query=query}}:null,library=Library.Status()};
            }
            if(operation=="saved_update"){
                string id=StringArg(request,"saved_id",32,true),label=StringArg(request,"label",120),reason=StringArg(request,"reason",500);bool? pinned=BoolArg(request,"pinned");
                if(label==null&&reason==null&&!pinned.HasValue)throw new ArgumentException("Provide label, reason or pinned to update.");
                return new{ok=true,item=NeedLibrary().Update(id,label,reason,pinned)};
            }
            if(operation=="saved_delete"){string id=StringArg(request,"saved_id",32,true);NeedLibrary().Delete(id);return new{ok=true,deletedSavedId=id,library=Library.Status()};}
            if(operation=="saved_view"){
                string id=StringArg(request,"saved_id",32,true);var library=NeedLibrary();var item=library.Get(id);var frame=library.Frame(id);
                int limit=Math.Min(OutputEdge,Integer(request,"max_edge",OutputEdge,640,ImageRenderer.MaximumEdge));
                return ImageResponse(ImageRenderer.View(frame,Region(request,frame),limit,false,null,"SAVED HISTORY / "+id.Substring(0,8)),null,item.Metadata());
            }
            if(operation=="ocr"){
                bool saved=request.ContainsKey("saved_id");if(saved==request.ContainsKey("frame_id"))throw new ArgumentException("Provide exactly one of frame_id or saved_id for OCR.");
                string savedId=saved?StringArg(request,"saved_id",32,true):null;var frame=saved?NeedLibrary().Frame(savedId):Resolve(request,true);
                var task=LocalOcr.Read(frame,Region(request,frame),StringArg(request,"language",40),Integer(request,"max_words",200,1,1000));
                try{if(!task.Wait(25000))throw new TimeoutException("OCR timed out; try a smaller region.");}catch(AggregateException e){throw e.GetBaseException();}
                return new{ok=true,saved_id=savedId,historical=saved,result=task.Result};
            }
            if (operation == "displays") return new { ok = true, selectedDisplayId = engine.SelectedDisplay,
                displays = System.Windows.Forms.Screen.AllScreens.Select(s => new { id = s.DeviceName,
                    name = s.DeviceName.Replace(@"\\.\", ""), primary = s.Primary, selected = s.DeviceName == engine.SelectedDisplay,
                    x = s.Bounds.X, y = s.Bounds.Y, width = s.Bounds.Width, height = s.Bounds.Height }).ToArray(),
                coordinates = "Physical desktop pixels; x/y can be negative. IDs describe the current display layout; re-query after display changes." };
            if (operation == "select_display") {
                string id = request.ContainsKey("display_id") ? request["display_id"] as string : null;
                if (string.IsNullOrEmpty(id) || !System.Windows.Forms.Screen.AllScreens.Any(s => s.DeviceName == id))
                    throw new ArgumentException("Unknown or disconnected display_id. Call screen_displays and use an exact returned id.");
                if (SelectDisplayRequested == null) throw new InvalidOperationException("The capture UI is still starting. Retry shortly.");
                SelectDisplayRequested(id);SaveDisplayPreference();
                return new { ok = true, selectedDisplayId = engine.SelectedDisplay, historyCleared = true, capture = engine.Status(),
                    nextStep = engine.Running ? "Wait about 500 ms, then call screen_view or screen_history. Only new captures of the selected display will be returned." : "Capture remains paused. Call screen_capture with action=start, then screen_view or screen_history." };
            }
            if (operation == "capture") {
                string action = request.ContainsKey("action") ? request["action"] as string : null;
                if (action == "start") engine.Start();
                else if (action == "pause") engine.Pause();
                else throw new ArgumentException("action must be start or pause.");
                if(action=="pause")StopHands("capture_paused");bool persist=BoolArg(request,"persist")??true;if(persist)SaveCapturePreference();
                return new { ok = true, appProcessId = System.Diagnostics.Process.GetCurrentProcess().Id, capture = engine.Status(), action = action, preferenceSaved=persist, capture_enabled=Preferences.CaptureEnabled };
            }
            if (operation != "view" && operation != "history" && operation != "zoom") return new { ok = false, error = "Unknown capture operation." };
            int edge = Math.Min(OutputEdge, Integer(request, "max_edge", operation == "history" ? Math.Min(1536, OutputEdge) : OutputEdge, operation == "history" ? 1280 : 640, ImageRenderer.MaximumEdge));
            if (operation == "history") {
                var all = engine.Snapshot(); int count = Integer(request, "count", 6, 1, 6);
                if (all.Length == 0) throw new InvalidOperationException("No frames yet. Start capture in dots-body.");
                int seconds = Integer(request, "seconds", 10, 1, 300);
                if (request.ContainsKey("start_utc") && request.ContainsKey("seconds")) throw new ArgumentException("Choose start_utc/end_utc or seconds; do not combine start_utc with seconds.");
                DateTime end = Timestamp(request, "end_utc", all[all.Length-1].CapturedUtc);
                DateTime start = Timestamp(request, "start_utc", end.AddSeconds(-seconds));
                if (end < start || (end-start).TotalSeconds > 300.000001) throw new ArgumentException("History range must be ordered and at most five minutes long.");
                string selection = request.ContainsKey("selection") ? request["selection"] as string : "overview";
                if (selection != "overview" && selection != "sequence") throw new ArgumentException("selection must be overview or sequence.");
                var matching = all.Where(f => f.CapturedUtc >= start && f.CapturedUtc <= end).OrderBy(f => f.CapturedUtc).ToArray();
                if (matching.Length == 0) throw new ArgumentException("No buffered frames overlap this range. Read screen_status for the actual available dates.");
                long missingInteriorFrames = CaptureEngine.MissingSamples(matching);
                if (request.ContainsKey("after_frame_id")) {
                    if (selection != "sequence") throw new ArgumentException("after_frame_id is only valid for sequence pages.");
                    string after = request["after_frame_id"] as string;
                    int index = Array.FindIndex(matching, f => f.Id == after);
                    if (index < 0) throw new ArgumentException("Continuation expired or does not belong to this range. Request a new history; no gap was silently skipped.");
                    matching = matching.Skip(index + 1).ToArray();
                    if (matching.Length == 0) throw new ArgumentException("This sequence has no further frames.");
                }
                int n = Math.Min(count, matching.Length);
                var chosen = selection == "sequence" ? matching.Take(n).ToArray() : HistoryOverview(matching, n);
                bool hasMore = selection == "sequence" && matching.Length > n;
                object next = hasMore ? (object)new { tool = "screen_history", arguments = new Dictionary<string,object> {
                    { "start_utc", start.ToString("o") }, { "end_utc", end.ToString("o") }, { "selection", "sequence" },
                    { "count", count }, { "max_edge", edge }, { "after_frame_id", chosen[chosen.Length-1].Id } } } : null;
                var range = new { selection = selection, requestedStartUtc = start.ToString("o"), requestedEndUtc = end.ToString("o"),
                    availableStartUtc = all[0].CapturedUtc.ToString("o"), availableEndUtc = all[all.Length-1].CapturedUtc.ToString("o"),
                    partialCoverage = start < all[0].CapturedUtc || end > all[all.Length-1].CapturedUtc,
                    missingInteriorFrames = missingInteriorFrames, remainingMatchingFrames = matching.Length,
                    deliveredFrames = n, hasMore = hasMore, next = next };
                Remember(chosen);
                return ImageResponse(ImageRenderer.History(chosen, n, edge, engine.Running, engine.Error), range);
            }
            Frame currentFrame=operation=="view"?ViewFrame(request):Resolve(request,true);
            if (currentFrame == null) return new { ok = false, error = "No frames yet. Start capture in dots-body." };
            var crop = operation=="zoom"
                ? ImageRenderer.NormalizedCrop(currentFrame,Number(request,"x"),Number(request,"y"),Number(request,"width"),Number(request,"height"))
                : Region(request,currentFrame);
            Remember(new[] { currentFrame });
            return ImageResponse(ImageRenderer.View(currentFrame, crop, edge, engine.Running, engine.Error));
        }
        Frame ViewFrame(Dictionary<string,object> request){
            string display=StringArg(request,"display_id",100);
            bool afterSpecified=request.ContainsKey("after_utc");
            if(!afterSpecified&&display==null)
                return request.ContainsKey("frame_id")?Resolve(request,true):LatestView(engine.SelectedDisplay,false);
            if(request.ContainsKey("frame_id"))throw new ArgumentException("Choose exact frame_id, or use display_id or after_utc for a current view.");
            var after=Timestamp(request,"after_utc",DateTime.MinValue);
            if(after>DateTime.UtcNow.AddSeconds(1))throw new ArgumentException("after_utc is in the future.");
            return ViewAfter(after,display??engine.SelectedDisplay,5000);
        }
        Frame LatestView(string display,bool requireRecentOnDemand){
            var rolling=engine.Latest();
            if(rolling!=null&&rolling.Display!=display)rolling=null;
            var newest=rolling;
            var now=DateTime.UtcNow;
            var cutoff=requireRecentOnDemand?now.AddMilliseconds(-engine.IntervalMs):DateTime.MinValue;
            lock(referencesGate){
                foreach(var reference in references){
                    var frame=reference.Item1;
                    if(frame.OnDemand&&frame.Display==display&&reference.Item2>=now&&frame.CapturedUtc>=cutoff&&
                        (newest==null||frame.CapturedUtc>newest.CapturedUtc))newest=frame;
                }
            }
            if(newest!=rolling&&!System.Windows.Forms.Screen.AllScreens.Any(s=>s.DeviceName==display&&s.Bounds==newest.Bounds))return rolling;
            return newest;
        }
        Frame ViewAfter(DateTime after,string display,int timeoutMs){
            var wait=System.Diagnostics.Stopwatch.StartNew();
            do{
                if(!engine.Running)throw new InvalidOperationException("Capture paused while awaiting a fresh frame.");
                var latest=LatestView(display,true);
                if(latest!=null&&latest.CapturedUtc>after&&engine.Error==null)return latest;
                if(DateTime.UtcNow>after){
                    var frame=engine.CaptureDisplay(display);
                    if(frame.CapturedUtc>after)return frame;
                }
                Thread.Sleep(10);
            }while(wait.ElapsedMilliseconds<timeoutMs);
            throw new TimeoutException("No frame on the requested display newer than after_utc before the view deadline.");
        }
        public void Dispose() { stopping = true;lock(watcherGate){ownerWatcher.Dispose();if(benchmarkWatcher!=null)benchmarkWatcher.Dispose();}BenchmarkHarness.StopFixture(); StopHands("app_exit");if(automations!=null)automations.Dispose();Windows.StopForegroundNotifications(); lock (gate) { if (active != null) active.Dispose(); if(activeStop!=null)activeStop.Dispose();if(activeDirector!=null)activeDirector.Dispose(); } if(Library!=null)Library.Dispose();activityRecorder.Dispose();actions.Dispose(); }
    }
}
