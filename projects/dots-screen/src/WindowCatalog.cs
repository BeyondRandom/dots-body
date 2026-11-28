using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DotsScreen {
    public sealed class DesktopWindow {
        public string Id,Title,ProcessName,ExecutablePath,ClassName,DisplayId;
        public IntPtr Handle;public int ProcessId;public long ProcessStarted;public bool Minimized,Foreground,Visible,Untitled,Cloaked;public System.Drawing.Rectangle Bounds;public DateTime SeenUtc;
        internal string[] ContentProcessNames = new string[0];
        public bool UntitledForeground { get { return Untitled&&Foreground; } }
        internal bool Matches(string query){return (Title+" "+ProcessName).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||ContentProcessNames.Any(name=>name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0);}
        public object Metadata(){return new{window_id=Id,title=Title,processId=ProcessId,processName=ProcessName,content_processes=ContentProcessNames,executablePath=ExecutablePath,visible=Visible,minimized=Minimized,foreground=Foreground,cloaked=Cloaked,untitled=Untitled,untitled_foreground=UntitledForeground,identityClass=ClassName,bounds=ImageRenderer.Rect(Bounds),display_id=DisplayId};}
    }
    // Ported from simpmac's Native.Windows/IsTarget/Focus. The original project is read-only.
    public sealed class WindowCatalog {
        delegate bool EnumProc(IntPtr window,IntPtr parameter);
        delegate void WinEventProc(IntPtr hook,uint eventType,IntPtr window,int objectId,int childId,uint threadId,uint time);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,IntPtr parameter);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr window,EnumProc callback,IntPtr parameter);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,uint relationship);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint eventMin,uint eventMax,IntPtr module,WinEventProc callback,uint process,uint thread,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int capacity);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder text,int capacity);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Rect bounds);
        [StructLayout(LayoutKind.Sequential)] struct Rect{public int Left,Top,Right,Bottom;}
        [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,uint process);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr process,out long created,out long exited,out long kernel,out long user);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process,out uint code);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref int length);
        static readonly int OwnProcessId = Process.GetCurrentProcess().Id;
        const uint ForegroundEvent=3;
        IntPtr foregroundHook;
        WinEventProc foregroundCallback;
        volatile AutoResetEvent foregroundSignal;
        internal WaitHandle ForegroundSignal { get { return foregroundSignal; } }

        // Register on the existing Windows UI thread so out-of-context events use its message loop.
        internal void StartForegroundNotifications(){
            if(foregroundHook!=IntPtr.Zero)return;
            var signal=new AutoResetEvent(false);
            foregroundCallback=(hook,eventType,window,objectId,childId,thread,time)=>{
                var current=foregroundSignal;
                if(current!=null)current.Set();
            };
            foregroundHook=SetWinEventHook(ForegroundEvent,ForegroundEvent,IntPtr.Zero,foregroundCallback,0,0,0);
            if(foregroundHook!=IntPtr.Zero)foregroundSignal=signal;
            else{signal.Dispose();foregroundCallback=null;}
        }
        internal void StopForegroundNotifications(){
            if(foregroundHook!=IntPtr.Zero&&UnhookWinEvent(foregroundHook)){
                foregroundHook=IntPtr.Zero;
                foregroundCallback=null;
            }
            var signal=foregroundSignal;
            foregroundSignal=null;
            if(signal!=null)signal.Dispose();
        }

        static string ExecutableName(IntPtr process) {
            var path = new StringBuilder(1024);
            int length = path.Capacity;
            if (QueryFullProcessImageName(process, 0, path, ref length)) return path.ToString();
            if (Marshal.GetLastWin32Error() != 122) return null;
            path = new StringBuilder(32768);
            length = path.Capacity;
            return QueryFullProcessImageName(process, 0, path, ref length) ? path.ToString() : null;
        }

        static bool ReadWindowProcess(DesktopWindow window) {
            var handle = OpenProcess(0x1000, false, (uint)window.ProcessId);
            if (handle != IntPtr.Zero) {
                try {
                    uint code;
                    if (GetExitCodeProcess(handle, out code) && code != 259) return false;
                    long created, exited, kernel, user;
                    if (GetProcessTimes(handle, out created, out exited, out kernel, out user))
                        window.ProcessStarted = DateTime.FromFileTimeUtc(created).Ticks;
                    window.ExecutablePath = ExecutableName(handle);
                    if (window.ExecutablePath != null) {
                        window.ProcessName = Path.GetFileNameWithoutExtension(window.ExecutablePath);
                        return true;
                    }
                } finally { CloseHandle(handle); }
            }
            // Some system windows expose a process name through enumeration only.
            try {
                using (var process = Process.GetProcessById(window.ProcessId)) {
                    window.ProcessName = process.ProcessName;
                    return true;
                }
            } catch (ArgumentException) { return false; }
              catch (InvalidOperationException) { return false; }
        }
        static bool CreationMatches(uint pid,long expected){
            // Query only the exact process. Process.GetProcessById/StartTime and
            // MainModule can enumerate costly system/module metadata on .NET4.
            var handle=OpenProcess(0x1000,false,pid);if(handle==IntPtr.Zero)return false;
            try{long created,exited,kernel,user;uint code;if(!GetExitCodeProcess(handle,out code)||code!=259||!GetProcessTimes(handle,out created,out exited,out kernel,out user))return false;return expected==0||DateTime.FromFileTimeUtc(created).Ticks==expected;}finally{CloseHandle(handle);}
        }
        readonly object gate=new object();readonly Dictionary<string,DesktopWindow> known=new Dictionary<string,DesktopWindow>();
        public bool IsCurrent(DesktopWindow target){if(target==null||!IsWindow(target.Handle))return false;uint pid;GetWindowThreadProcessId(target.Handle,out pid);if(pid!=target.ProcessId)return false;var name=new StringBuilder(256);if(GetClassName(target.Handle,name,name.Capacity)==0||name.ToString()!=target.ClassName)return false;return CreationMatches(pid,target.ProcessStarted);}
        public bool IsForeground(DesktopWindow target){return IsCurrent(target)&&GetForegroundWindow()==target.Handle&&!NativeSurface.IsCloaked(target.Handle);}
        internal IntPtr ForegroundHandle { get { return GetForegroundWindow(); } }
        internal string ChangedForegroundDisplay(IntPtr previous){
            var current=GetForegroundWindow();
            if(previous==IntPtr.Zero||current==IntPtr.Zero||current==previous||
               !IsWindowVisible(current)||IsIconic(current)||NativeSurface.IsCloaked(current))return null;
            uint pid;
            if(GetWindowThreadProcessId(current,out pid)==0||pid==OwnProcessId)return null;
            var display=Screen.FromHandle(current).DeviceName;
            return GetForegroundWindow()==current?display:null;
        }
        internal DesktopWindow ChangedOwnedForeground(IntPtr previous,string ownerId){
            var current=GetForegroundWindow();
            if(previous==IntPtr.Zero||current==IntPtr.Zero||current==previous)return null;
            DesktopWindow owner;
            try{owner=Resolve(ownerId);}catch(ArgumentException){return null;}
            const uint ownerRelationship=4; // GW_OWNER
            var related=GetWindow(current,ownerRelationship);
            for(int depth=0;related!=IntPtr.Zero&&depth<16;depth++,related=GetWindow(related,ownerRelationship)){
                if(related!=owner.Handle)continue;
                lock(gate){
                    var window=Read(current,includeUntitled:true);
                    if(window==null||window.Minimized||!IsForeground(window)||!IsCurrent(owner))return null;
                    known[window.Id]=window;
                    return window;
                }
            }
            return null;
        }
        internal DesktopWindow ForegroundWindowForProcess(string processName){
            lock(gate){
                var window=Read(GetForegroundWindow(),includeUntitled:true);
                if(window==null||window.Minimized||!window.Foreground)return null;
                bool matches=String.Equals(window.ProcessName,processName,StringComparison.OrdinalIgnoreCase)||
                    window.ContentProcessNames.Contains(processName,StringComparer.OrdinalIgnoreCase);
                if(!matches||!IsForeground(window))return null;
                known[window.Id]=window;
                return window;
            }
        }
        static string[] ContentProcesses(DesktopWindow window){
            var pids=new HashSet<uint>{(uint)window.ProcessId};
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int remaining=256;
            EnumChildWindows(window.Handle,(child,unused)=>{
                if(remaining--==0)return false;
                uint pid;
                Rect bounds;
                if(GetWindowThreadProcessId(child,out pid)==0||pid==0||pids.Contains(pid)||
                   !IsWindowVisible(child)||!GetWindowRect(child,out bounds)||
                   !window.Bounds.IntersectsWith(System.Drawing.Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom)))return true;
                pids.Add(pid);
                var content=new DesktopWindow{ProcessId=(int)pid};
                if(ReadWindowProcess(content))names.Add(content.ProcessName);
                return true;
            },IntPtr.Zero);
            return names.OrderBy(name=>name,StringComparer.OrdinalIgnoreCase).ToArray();
        }
        public DesktopWindow CurrentForeground(){lock(gate){var target=Read(GetForegroundWindow());if(target==null||target.Cloaked)throw new InvalidOperationException("No usable foreground window. Inspect a fresh screen_view before keyboard input.");known[target.Id]=target;return target;}}
        DesktopWindow Read(IntPtr handle,bool includeUntitled=false){
            if(!IsWindowVisible(handle))return null;
            var title=new StringBuilder(1024);
            GetWindowText(handle,title,title.Capacity);
            uint pid;
            GetWindowThreadProcessId(handle,out pid);
            if(pid==0||pid==OwnProcessId)return null;
            bool cloaked=NativeSurface.IsCloaked(handle);
            bool foreground=!cloaked&&GetForegroundWindow()==handle;
            bool knownUntitledOnly=title.Length==0&&!includeUntitled&&!foreground;
            if(knownUntitledOnly&&!known.Values.Any(w=>w.Handle==handle))return null;
            var item=new DesktopWindow{Handle=handle,Title=title.Length==0?"[Untitled window]":title.ToString(),Untitled=title.Length==0,ProcessId=(int)pid,Visible=true,Minimized=IsIconic(handle),Foreground=foreground,Cloaked=cloaked,SeenUtc=DateTime.UtcNow};
            var name=new StringBuilder(256);GetClassName(handle,name,name.Capacity);item.ClassName=name.ToString();if(!ReadWindowProcess(item))return null;
            Rect bounds;if(GetWindowRect(handle,out bounds))item.Bounds=System.Drawing.Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom);item.DisplayId=Screen.FromHandle(handle).DeviceName;
            var previous=known.Values.FirstOrDefault(w=>w.Handle==handle&&w.ProcessId==item.ProcessId&&w.ProcessStarted==item.ProcessStarted&&w.ClassName==item.ClassName);
            if(knownUntitledOnly&&(previous==null||item.ProcessStarted==0||(DateTime.UtcNow-previous.SeenUtc).TotalMinutes>5))return null;
            item.Id=previous==null?Guid.NewGuid().ToString("N"):previous.Id;
            if(!item.Minimized&&!item.Cloaked)item.ContentProcessNames=ContentProcesses(item);
            return item;
        }
        internal DesktopWindow ObservedAt(Frame frame,System.Drawing.Point point){
            var surface=NativeSurface.At(frame.SurfacesBefore,point);
            if(surface==null||!surface.Same(NativeSurface.At(frame.SurfacesAfter,point))||!surface.Same(NativeSurface.Hit(point)))return null;
            lock(gate){
                var window=Read(surface.Handle,includeUntitled:true);
                if(window==null||window.ProcessId!=surface.Pid||window.ProcessStarted!=DateTime.FromFileTimeUtc(surface.Started).Ticks||
                   window.ClassName!=surface.Class||window.Bounds!=surface.Bounds)return null;
                known[window.Id]=window;
                return window;
            }
        }
        public DesktopWindow[] List(){lock(gate){var items=new List<DesktopWindow>();if(!EnumWindows((handle,unused)=>{try{var item=Read(handle);if(item!=null)items.Add(item);}catch{}return true;},IntPtr.Zero))throw new InvalidOperationException("Windows did not allow window enumeration.");var foreground=GetForegroundWindow();if(!items.Any(w=>w.Handle==foreground)){var front=Read(foreground);if(front!=null)items.Add(front);}foreach(var old in known.Values.Where(w=>(DateTime.UtcNow-w.SeenUtc).TotalMinutes>5||!IsCurrent(w)).ToArray())known.Remove(old.Id);foreach(var item in items)known[item.Id]=item;while(known.Count>512)known.Remove(known.Values.OrderBy(w=>w.SeenUtc).First().Id);return items.OrderBy(w=>w.Title,StringComparer.CurrentCultureIgnoreCase).ToArray();}}
        public DesktopWindow Resolve(string id){
            lock(gate){
                DesktopWindow target;
                if(id!=null&&known.TryGetValue(id,out target)&&
                   (DateTime.UtcNow-target.SeenUtc).TotalMinutes<=5&&IsCurrent(target))return target;
                var error=new ArgumentException("Window ID is stale, closed or unknown. Call hands_windows and choose an exact returned window_id.");
                error.Data["input_submitted"]=false;
                throw error;
            }
        }
        internal DesktopWindow TryRefresh(DesktopWindow target){
            lock(gate){
                if(!IsCurrent(target))return null;
                var refreshed=Read(target.Handle,includeUntitled:true);
                if(refreshed==null||refreshed.Id!=target.Id)return null;
                known[refreshed.Id]=refreshed;
                return refreshed;
            }
        }
        public DesktopWindow Refresh(DesktopWindow target){
            var refreshed=TryRefresh(target);
            if(refreshed==null)throw new ArgumentException("Target window closed, became unavailable or changed identity.");
            return refreshed;
        }
        internal DesktopWindow VisibleWindow(string id){
            DesktopWindow target;
            try{target=Resolve(id);}catch(ArgumentException){return null;}
            var current=TryRefresh(target);
            return current!=null&&!current.Cloaked&&!current.Minimized?current:null;
        }
        public DesktopWindow RefreshForInput(DesktopWindow target){
            // Preserve identity/foreground/visibility/bounds checks at every input
            // point. Executable path/title are discovery metadata, not per-step IO.
            if(target==null||target.ProcessStarted==0||!IsCurrent(target))throw new ArgumentException("Target window closed, changed identity or its process creation time is unavailable.");
            Rect bounds;if(!IsWindowVisible(target.Handle)||!GetWindowRect(target.Handle,out bounds))throw new ArgumentException("Target window is unavailable.");
            lock(gate){DesktopWindow knownTarget;if(known.TryGetValue(target.Id,out knownTarget)&&knownTarget.Handle==target.Handle&&knownTarget.ProcessStarted==target.ProcessStarted)knownTarget.SeenUtc=DateTime.UtcNow;}
            return new DesktopWindow{Id=target.Id,Handle=target.Handle,ProcessId=target.ProcessId,ProcessStarted=target.ProcessStarted,ClassName=target.ClassName,Title=target.Title,Untitled=target.Untitled,ProcessName=target.ProcessName,ExecutablePath=target.ExecutablePath,DisplayId=target.DisplayId,Visible=true,Minimized=IsIconic(target.Handle),Foreground=GetForegroundWindow()==target.Handle&&!NativeSurface.IsCloaked(target.Handle),Bounds=System.Drawing.Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom),SeenUtc=DateTime.UtcNow};
        }
        [StructLayout(LayoutKind.Sequential)]
        struct TitleBarInfo {
            public uint Size;
            public Rect Bounds;
            [MarshalAs(UnmanagedType.ByValArray,SizeConst=6)] public uint[] States;
        }
        [DllImport("user32.dll")] static extern bool GetTitleBarInfo(IntPtr window,ref TitleBarInfo info);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr window,uint message,IntPtr wParam,IntPtr lParam,uint flags,uint timeout,out IntPtr result);

        internal bool IsCaption(DesktopWindow target,System.Drawing.Point point){
            if(!IsCurrent(target)||point.X<short.MinValue||point.X>short.MaxValue||point.Y<short.MinValue||point.Y>short.MaxValue)
                return false;
            int coordinates=(ushort)point.X|((ushort)point.Y<<16);
            IntPtr hit;
            return SendMessageTimeout(target.Handle,0x84,IntPtr.Zero,new IntPtr(coordinates),2,75,out hit)!=IntPtr.Zero
                &&hit.ToInt64()==2; // WM_NCHITTEST / HTCAPTION
        }
        internal System.Drawing.Point[] CaptionCandidates(DesktopWindow target,System.Drawing.Rectangle display){
            var info=new TitleBarInfo{Size=(uint)Marshal.SizeOf(typeof(TitleBarInfo))};
            if(!IsCurrent(target)||!GetTitleBarInfo(target.Handle,ref info)||(info.States[0]&0x18000)!=0)
                return new System.Drawing.Point[0];
            var title=System.Drawing.Rectangle.FromLTRB(info.Bounds.Left,info.Bounds.Top,info.Bounds.Right,info.Bounds.Bottom);
            var area=System.Drawing.Rectangle.Intersect(display,title);
            if(area.IsEmpty||area.Width==0||area.Height==0)return new System.Drawing.Point[0];
            return new[]{4,2,6,1,7}.Select(part=>new System.Drawing.Point(area.Left+area.Width*part/8,area.Top+area.Height/2)).Distinct().ToArray();
        }
        bool ForegroundReady(DesktopWindow target){
            return IsForeground(target)&&!IsIconic(target.Handle);
        }
        bool RestoredToDisplay(DesktopWindow target){
            Rect rect;
            if(IsIconic(target.Handle)||!GetWindowRect(target.Handle,out rect))return false;
            var bounds=System.Drawing.Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);
            return bounds.Width>0&&bounds.Height>0&&Screen.FromHandle(target.Handle).Bounds.IntersectsWith(bounds);
        }
        internal bool WaitForForeground(DesktopWindow target){
            var wait=Stopwatch.StartNew();
            do{
                if(ForegroundReady(target))return true;
                Thread.Sleep(20);
            }while(wait.ElapsedMilliseconds<400);
            return ForegroundReady(target);
        }
        public bool Focus(DesktopWindow target){
            if(!IsCurrent(target)||!IsWindowVisible(target.Handle)||NativeSurface.IsCloaked(target.Handle))return false;
            if(target.Untitled&&target.ProcessStarted==0&&!IsForeground(target))return false;
            if((target.Minimized||IsIconic(target.Handle))&&!RestoredToDisplay(target)){
                if(IsIconic(target.Handle))ShowWindowAsync(target.Handle,9);
                // The iconic state can clear before Windows publishes the restored bounds.
                var restored=Stopwatch.StartNew();
                while(!RestoredToDisplay(target)&&restored.ElapsedMilliseconds<500)Thread.Sleep(20);
                if(!IsCurrent(target)||!RestoredToDisplay(target))return false;
            }
            if(ForegroundReady(target))return true;
            return SetForegroundWindow(target.Handle)?WaitForForeground(target):ForegroundReady(target);
        }
    }
}
