using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace DotsScreen {
    public sealed class InputAttemptException:InvalidOperationException { public readonly bool InputSubmitted;public InputAttemptException(bool submitted,string message,Exception inner):base(message,inner){InputSubmitted=submitted;} }
    // Bounded, synchronous actions. No persistent key/button holds and no background injection.
    public sealed partial class HandsInput {
        [StructLayout(LayoutKind.Sequential)] struct Mouse { public int x,y; public uint data,flags,time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct Keyboard { public ushort key,scan; public uint flags,time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct Union { [FieldOffset(0)] public Mouse mouse; [FieldOffset(0)] public Keyboard keyboard; }
        [StructLayout(LayoutKind.Sequential)] struct Input { public uint type; public Union value; }
        [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int size);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flags);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        readonly object actionGate=new object();
        int generation; int busy;
        public bool Busy { get { return Thread.VolatileRead(ref busy)!=0; } }
        public void Stop(){Interlocked.Increment(ref generation);}
        static void Send(Input value){if(SendInput(1,new[]{value},Marshal.SizeOf(typeof(Input)))!=1)throw new InvalidOperationException("Windows rejected input. Elevation, desktop or input restrictions may apply; no success is claimed.");}
        static Input MouseEvent(uint flags,int data=0){return new Input{type=0,value=new Union{mouse=new Mouse{flags=flags,data=unchecked((uint)data)}}};}
        sealed class InputPacer : IDisposable {
            const uint HighResolution=0x00000002;
            const uint TimerModifyAndWait=0x00100002;
            [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
            static extern SafeWaitHandle CreateWaitableTimerEx(IntPtr attributes,string name,uint flags,uint access);
            [DllImport("kernel32.dll",SetLastError=true)]
            static extern bool SetWaitableTimer(SafeWaitHandle timer,ref long dueTime,int period,IntPtr routine,IntPtr argument,bool resume);
            [DllImport("kernel32.dll",SetLastError=true)]
            static extern uint WaitForSingleObject(SafeWaitHandle handle,uint milliseconds);
            readonly SafeWaitHandle timer=CreateWaitableTimerEx(IntPtr.Zero,null,HighResolution,TimerModifyAndWait);
            internal void Delay(double milliseconds){
                if(milliseconds<=0)return;
                int rounded=(int)Math.Ceiling(milliseconds);
                if(timer!=null&&!timer.IsInvalid){
                    long due=-Math.Max(1,(long)Math.Ceiling(milliseconds*10000));
                    if(SetWaitableTimer(timer,ref due,0,IntPtr.Zero,IntPtr.Zero,false)){
                        uint result=WaitForSingleObject(timer,(uint)(rounded+20));
                        if(result==0||result==258)return;
                    }
                }
                Thread.Sleep(rounded);
            }
            internal void Until(Stopwatch clock,double deadline,Action guard){
                double remaining;
                while((remaining=deadline-clock.Elapsed.TotalMilliseconds)>0){
                    if(guard!=null){
                        guard();
                        remaining=Math.Min(5,deadline-clock.Elapsed.TotalMilliseconds);
                    }
                    Delay(remaining);
                }
            }
            public void Dispose(){if(timer!=null)timer.Dispose();}
        }
        static void MovePointer(int x,int y,Frame displayFrame,InputPacer pacing,ref bool submitted,ref string inputDisplay){
            var desktop=SystemInformation.VirtualScreen;
            int nx=(int)Math.Round(((double)x-desktop.Left)*65535/Math.Max(1,desktop.Width-1));
            int ny=(int)Math.Round(((double)y-desktop.Top)*65535/Math.Max(1,desktop.Height-1));
            Send(new Input{type=0,value=new Union{mouse=new Mouse{x=nx,y=ny,flags=0x0001|0x8000|0x4000|0x2000}}});
            submitted=true;
            inputDisplay=displayFrame.Display;
            pacing.Delay(1);Point actual;
            if(!GetCursorPos(out actual)||Math.Abs(actual.X-x)>2||Math.Abs(actual.Y-y)>2)throw new InvalidOperationException("Injected pointer position changed unexpectedly.");
            // Absolute coordinates are quantized by Windows. Keep the physical
            // hotspot exact after the real movement event, without synthetic zero moves.
            if((actual.X!=x||actual.Y!=y)&&(!SetCursorPos(x,y)||!GetCursorPos(out actual)||actual.X!=x||actual.Y!=y))
                throw new InvalidOperationException("Pointer rounding correction failed.");
        }
        const ushort WindowsKey=0x5B;
        static readonly ushort[] ExtendedKeys={33,34,35,36,37,38,39,40,45,46,WindowsKey,0x5D,111,144,163,165};
        static readonly Dictionary<string,ushort> NamedKeys=new Dictionary<string,ushort>(StringComparer.OrdinalIgnoreCase){
            {"Ctrl",0x11},{"Control",0x11},{"Shift",0x10},{"Alt",0x12},{"Win",WindowsKey},{"Windows",WindowsKey},
            {"Enter",0x0D},{"Return",0x0D},{"Esc",0x1B},{"Escape",0x1B},{"Tab",0x09},{"Space",0x20},{"Backspace",0x08},
            {"PageUp",0x21},{"PageDown",0x22},{"End",0x23},{"Home",0x24},{"Left",0x25},{"Up",0x26},{"Right",0x27},{"Down",0x28},
            {"Insert",0x2D},{"Delete",0x2E},{"ContextMenu",0x5D},
            {"NumpadMultiply",0x6A},{"NumpadAdd",0x6B},{"NumpadSubtract",0x6D},{"NumpadDecimal",0x6E},{"NumpadDivide",0x6F},
            {"Semicolon",0xBA},{"Equal",0xBB},{"Comma",0xBC},{"Minus",0xBD},{"Period",0xBE},{"Slash",0xBF},
            {"Backtick",0xC0},{"LeftBracket",0xDB},{"Backslash",0xDC},{"RightBracket",0xDD},{"Quote",0xDE}
        };
        static bool IsModifier(ushort key){return key==16||key==17||key==18||key==WindowsKey;}
        internal static int MinimumDuration(string action){return action=="hold"?1:action=="drag"?100:0;}
        static Input KeyEvent(ushort key,bool up,ushort scan=0){bool extended=ExtendedKeys.Contains(key);return new Input{type=1,value=new Union{keyboard=new Keyboard{key=key,scan=scan,flags=(up?2u:0u)|(key==0?4u:extended?1u:0u)}}};}
        static void IdleUserInput(){for(int key=1;key<256;key++)if((GetAsyncKeyState(key)&0x8000)!=0)throw new InvalidOperationException("A user key or mouse button is held. Release it before requesting input.");}
        static ushort ParseKey(string raw){
            string name=raw.Trim().ToUpperInvariant();
            ushort key;
            if(NamedKeys.TryGetValue(name,out key))return key;
            if(name.Length==1&&((name[0]>='A'&&name[0]<='Z')||(name[0]>='0'&&name[0]<='9')))return name[0];
            int number;
            if(name.StartsWith("F",StringComparison.Ordinal)&&Int32.TryParse(name.Substring(1),out number)&&number>=1&&number<=24)
                return (ushort)(0x6F+number);
            if(name.Length==7&&name.StartsWith("NUMPAD",StringComparison.Ordinal)&&name[6]>='0'&&name[6]<='9')
                return (ushort)(0x60+name[6]-'0');
            throw new ArgumentException("Unsupported key name: "+raw+". Use text for literal characters.");
        }
        public static ushort[] ParseChord(string chord){
            if(String.IsNullOrWhiteSpace(chord)||chord.Length>80)throw new ArgumentException("Provide a chord such as Ctrl+A, Enter, Shift+F3 or Escape.");
            var keys=new List<ushort>();var parts=chord.Split('+');
            foreach(string raw in parts){
                ushort key=ParseKey(raw);
                if(keys.Contains(key))throw new ArgumentException("Duplicate key in chord.");keys.Add(key);
            }
            if(keys.Count==1&&keys[0]==WindowsKey)return keys.ToArray();
            if(keys.Count>5||IsModifier(keys.Last())||keys.Take(keys.Count-1).Any(k=>!IsModifier(k)))
                throw new ArgumentException("A chord needs modifiers first and exactly one final non-modifier key.");
            return keys.ToArray();
        }
        public object Run(WindowCatalog catalog,DesktopWindow window,Frame frame,Func<bool> allowed,string action,int x,int y,int endX,int endY,string button,int wheel,int duration,string text,string chord,string modifiers,ExecutionPermit permit=null,Frame[] pathFrames=null){
            return RunCore(catalog,window,frame,allowed,action,x,y,endX,endY,button,wheel,duration,text,chord,modifiers,2000,permit,pathFrames:pathFrames);
        }
        internal object RunCancellationTest(WindowCatalog catalog,DesktopWindow window,Frame frame,Func<bool> allowed,Point start,Point end){
            if(window.ProcessId!=Process.GetCurrentProcess().Id)throw new ArgumentException("Cancellation test is restricted to the app's own disposable window.");
            return RunCore(catalog,window,frame,allowed,"drag",start.X,start.Y,end.X,end.Y,"left",0,8000,null,null,null,8000);
        }
        internal bool TryClickCaption(WindowCatalog catalog,DesktopWindow window,Frame frame,Func<bool> allowed){
            foreach(var point in catalog.CaptionCandidates(window,frame.Bounds)){
                if(!allowed())return false;
                if(GetAncestor(WindowFromPoint(point),2)!=window.Handle||!catalog.IsCaption(window,point))continue;
                RunCore(catalog,window,frame,allowed,"click",point.X,point.Y,0,0,"left",0,100,null,null,null,2000,null,requireCaption:true);
                return true;
            }
            return false;
        }
        static Frame FrameAtPoint(Frame initial,Frame[] pathFrames,Point point,int planned=0){
            var frame=initial.Bounds.Contains(point)?initial:pathFrames==null?null:pathFrames.FirstOrDefault(f=>f.Bounds.Contains(point));
            if(frame!=null&&(planned==0||ObservationLifetime.Fits(frame.CapturedUtc,planned)))return frame;
            var error=new InvalidOperationException("A fresh inspected frame is required at pointer coordinates "+point.X+", "+point.Y+".");
            var display=Screen.AllScreens.FirstOrDefault(s=>s.Bounds.Contains(point));
            if(display!=null)error.Data["required_display_id"]=display.DeviceName;
            throw error;
        }
        static DesktopWindow CheckInputTarget(WindowCatalog catalog,DesktopWindow window,Frame evidence,ExecutionPermit permit){
            var authorized=permit==null?null:permit.CheckedWindow(catalog);
            if(permit==null&&(evidence==null||!ObservationLifetime.Fits(evidence.CapturedUtc,0)))
                throw new InvalidOperationException("Source frame expired or unavailable. Inspect a fresh screen_view.");
            if(permit==null||evidence.Display!=permit.Observation.Display||evidence.Bounds!=permit.Observation.Bounds){
                var display=Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==evidence.Display);
                if(display==null||display.Bounds!=evidence.Bounds)
                    throw new InvalidOperationException("Display layout changed. Inspect a fresh view.");
            }
            if(window==null)return null;
            bool exact=authorized!=null&&authorized.Id==window.Id&&authorized.Handle==window.Handle&&
                authorized.ProcessId==window.ProcessId&&authorized.ProcessStarted==window.ProcessStarted&&authorized.ClassName==window.ClassName;
            return exact?authorized:catalog.RefreshForInput(window);
        }
        static void CheckPointerTarget(WindowCatalog catalog,DesktopWindow window,Rectangle bounds,Frame evidence,Point point){
            var hit=WindowFromPoint(point);
            bool outside=window!=null&&!bounds.Contains(point);
            if(hit!=IntPtr.Zero&&!outside&&(window==null||GetAncestor(hit,2)==window.Handle))return;
            var error=new InvalidOperationException(outside?"Mapped desktop point is outside the target window.":"Mapped desktop point is covered by a different surface.");
            var observed=catalog.ObservedAt(evidence,point);
            error.Data["target_check"]=CaptureApi.Json().Serialize(new{code=outside?"outside_target_window":"different_visible_surface",
                desktop_point=new{x=point.X,y=point.Y},expected_window_id=window==null?null:window.Id,
                observed_window=observed==null?null:observed.Metadata(),
                next_step="Inspect a fresh screenshot. Use the target window ID for the actual visible surface, including an owned dialog, or omit window_id for an intentional desktop click."});
            throw error;
        }
        object RunCore(WindowCatalog catalog,DesktopWindow window,Frame frame,Func<bool> allowed,string action,int x,int y,int endX,int endY,string button,int wheel,int duration,string text,string chord,string modifiers,int maxDuration,ExecutionPermit permit=null,bool requireCaption=false,Frame[] pathFrames=null){
            if(!Monitor.TryEnter(actionGate))throw new InvalidOperationException("Another Hands action is running.");
            var held=new List<Input>();int token=Thread.VolatileRead(ref generation);bool sent=false;
            string inputDisplay=frame==null?null:frame.Display;
            InputPacer pacing=null;
            try{
                Interlocked.Exchange(ref busy,1);
                if(!new[]{"move","click","double_click","drag","hold","scroll","text","key"}.Contains(action))throw new ArgumentException("Unknown Hands action.");
                if(button!="left"&&button!="right"&&button!="middle")throw new ArgumentException("button must be left, right or middle.");
                if(duration<MinimumDuration(action)||duration>maxDuration||wheel< -20||wheel>20||wheel==0&&action=="scroll")throw new ArgumentException("Duration exceeds this action's bounded limit; scrolling needs -20..20 nonzero wheel steps.");
                if(action=="text"&&(String.IsNullOrEmpty(text)||text.Length>1000||text.Any(c=>Char.IsControl(c))))throw new ArgumentException("Text needs 1..1000 printable characters. Use key for Enter/Tab; multiline control characters are not accepted.");
                ushort[] keys=action=="key"?ParseChord(chord):new ushort[0];
                ushort[] pointerModifiers=String.IsNullOrEmpty(modifiers)?new ushort[0]:ParseChord(modifiers+"+A").TakeWhile(k=>k!=65).ToArray();
                if(pointerModifiers.Any(k=>k!=16&&k!=17&&k!=18))throw new ArgumentException("Pointer modifiers may contain only Ctrl, Shift or Alt.");
                bool keyboard=action=="text"||action=="key";
                if(!keyboard)pacing=new InputPacer();
                if(permit!=null)permit.Budget(catalog,(action=="hold"||action=="drag")?duration:200);
                if(permit==null&&(action=="hold"||action=="drag")&&frame!=null&&!ObservationLifetime.Fits(frame.CapturedUtc,duration))throw new InvalidOperationException("Frame age plus planned hold/drag must fit within300000ms. Request a newer view.");
                if(keyboard&&window==null)window=catalog.CurrentForeground();
                Func<Frame,DesktopWindow> guard=delegate(Frame evidence){
                    if(token!=Thread.VolatileRead(ref generation)||!allowed())throw new InvalidOperationException("Hands stopped or input access disabled. An action may be partial; inspect a fresh view.");
                    var current=CheckInputTarget(catalog,window,evidence,permit);
                    if(current!=null&&(current.Minimized||(keyboard&&!current.Foreground))){
                        var error=new InvalidOperationException(current.Minimized?"The target window is minimized.":"The keyboard target is no longer foreground.");
                        DesktopWindow front=null;
                        try{front=catalog.CurrentForeground();}catch(InvalidOperationException){}
                        error.Data["target_check"]=CaptureApi.Json().Serialize(new{code=current.Minimized?"target_minimized":"keyboard_foreground_changed",
                            expected_window_id=current.Id,foreground_window=front==null?null:front.Metadata(),
                            next_step="Inspect a fresh screenshot and target the active dialog or focus the intended window before typing."});
                        throw error;
                    }
                    if(current!=null&&!evidence.Bounds.IntersectsWith(current.Bounds))throw new InvalidOperationException("Frame does not show this target window's screen.");
                    var desktop=OpenInputDesktop(0,false,1);if(desktop==IntPtr.Zero)throw new InvalidOperationException("Interactive desktop unavailable or locked.");CloseDesktop(desktop);return current;
                };
                Func<int,int,Frame> pointGuard=delegate(int px,int py){
                    var point=new Point(px,py);
                    var evidence=FrameAtPoint(frame,pathFrames,point);
                    var current=guard(evidence);
                    if(permit!=null)permit.Point(point);
                    CheckPointerTarget(catalog,window,current==null?evidence.Bounds:current.Bounds,evidence,point);
                    if(requireCaption&&!catalog.IsCaption(window,point))throw new InvalidOperationException("The title bar changed before activation.");
                    return evidence;
                };
                Action<int,int> move=delegate(int px,int py){
                    MovePointer(px,py,pointGuard(px,py),pacing,ref sent,ref inputDisplay);
                    pointGuard(px,py);
                };
                guard(frame);IdleUserInput();
                Point[] dragPath=null;
                if(action=="drag"){
                    int samples=Math.Max(5,duration/20);
                    dragPath=Enumerable.Range(1,samples).Select(step=>new Point(
                        x+(int)((long)(endX-x)*step/samples),y+(int)((long)(endY-y)*step/samples))).ToArray();
                    if(pathFrames!=null){
                        foreach(var point in dragPath)FrameAtPoint(frame,pathFrames,point,duration);
                    }
                }
                if(permit!=null)permit.BeginAction(action,1,()=>{guard(frame);},(action=="hold"||action=="drag")?duration:200);
                uint down=button=="left"?2u:button=="right"?8u:32u,up=down*2;
                if(action=="text")foreach(char c in text){guard(frame);Input release=KeyEvent(0,true,c);held.Add(release);Send(KeyEvent(0,false,c));sent=true;Send(release);held.RemoveAt(held.Count-1);}
                else if(action=="key"){foreach(ushort key in keys){guard(frame);Input release=KeyEvent(key,true);held.Add(release);Send(KeyEvent(key,false));sent=true;}for(int i=held.Count-1;i>=0;i--){Send(held[i]);held.RemoveAt(i);}}
                else{
                    pointGuard(x,y);if(action=="drag")pointGuard(endX,endY);move(x,y);
                    foreach(ushort key in pointerModifiers){guard(frame);held.Add(KeyEvent(key,true));Send(KeyEvent(key,false));sent=true;}
                    if(action=="scroll"){pointGuard(x,y);Send(MouseEvent(0x800,wheel*120));sent=true;}
                    else if(action=="click"||action=="double_click"||action=="drag"||action=="hold"){
                        int count=action=="double_click"?2:1;
                        for(int click=0;click<count;click++){
                            pointGuard(x,y);held.Add(MouseEvent(up));Send(MouseEvent(down));sent=true;
                            if(action=="hold")pacing.Until(Stopwatch.StartNew(),duration,()=>guard(frame));
                            if(dragPath!=null){
                                var clock=Stopwatch.StartNew();
                                for(int index=0;index<dragPath.Length;index++){
                                    pacing.Until(clock,(double)duration*(index+1)/dragPath.Length,null);
                                    move(dragPath[index].X,dragPath[index].Y);
                                }
                            }
                            Send(MouseEvent(up));held.RemoveAt(held.Count-1);if(click+1<count)pacing.Delay(70);
                        }
                    }
                    for(int i=held.Count-1;i>=0;i--){Send(held[i]);held.RemoveAt(i);}
                }
                // Submission is observable; application behavior still needs a new screenshot.
                return new{ok=true,submitted=true,action=action,window_id=window==null?null:window.Id,targeting=window==null?"desktop_coordinates":keyboard?"foreground_keyboard":"explicit_window",sourceFrameId=frame.Id,verifyDisplayId=inputDisplay,completedUtc=DateTime.UtcNow.ToString("o"),foregroundStillMatches=window!=null&&catalog.IsForeground(window),nextStep="Request screen_view and verify the result. Clicks may change focus. submitted means Windows accepted input, not that the app completed the intended task."};
            }catch(Exception e){
                var failure=new InputAttemptException(sent,(sent?"Input may be partial. ":"No action completed. ")+e.Message,e);
                if(sent)failure.Data["input_display_id"]=inputDisplay;
                throw failure;
            }
            finally{for(int i=held.Count-1;i>=0;i--){try{Send(held[i]);}catch{}}if(pacing!=null)pacing.Dispose();Interlocked.Exchange(ref busy,0);Monitor.Exit(actionGate);}
        }
    }
}
