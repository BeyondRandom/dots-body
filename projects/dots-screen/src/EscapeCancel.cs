using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DotsScreen {
    // Dedicated message loop keeps the cancellation hook independent of preview work.
    // Injected Escape remains available to agents for ordinary application shortcuts.
    public sealed class EscapeCancel:IDisposable {
        delegate IntPtr KeyboardCallback(int code,IntPtr message,IntPtr data);
        [StructLayout(LayoutKind.Sequential)] struct KeyData{public uint key,scan,flags,time;public UIntPtr extra;}
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int type,KeyboardCallback callback,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread,uint message,UIntPtr w,IntPtr l);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        readonly Action stop;readonly Thread thread;readonly ManualResetEvent ready=new ManualResetEvent(false);
        KeyboardCallback callback;IntPtr hook;uint threadId;
        public volatile bool Enabled;
        public bool Available { get { return hook!=IntPtr.Zero; } }
        public EscapeCancel(Action action){stop=action;thread=new Thread(Run){IsBackground=true,Name="Dots Body Escape cancellation"};thread.SetApartmentState(ApartmentState.STA);thread.Start();ready.WaitOne(3000);}
        public static bool ShouldCancel(uint key,uint flags,bool enabled){return enabled&&key==27&&(flags&0x10)==0;}
        void Run(){try{threadId=GetCurrentThreadId();callback=OnKey;hook=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);ready.Set();if(hook!=IntPtr.Zero)Application.Run();}finally{if(hook!=IntPtr.Zero)UnhookWindowsHookEx(hook);hook=IntPtr.Zero;ready.Set();}}
        IntPtr OnKey(int code,IntPtr message,IntPtr data){
            if(code>=0&&(message.ToInt64()==0x100||message.ToInt64()==0x104)){
                var key=(KeyData)Marshal.PtrToStructure(data,typeof(KeyData));
                if(ShouldCancel(key.key,key.flags,Enabled)){Enabled=false;ThreadPool.QueueUserWorkItem(delegate{try{stop();}catch{}});return new IntPtr(1);}
            }
            return CallNextHookEx(hook,code,message,data);
        }
        public void Dispose(){Enabled=false;if(threadId!=0)PostThreadMessage(threadId,0x12,UIntPtr.Zero,IntPtr.Zero);thread.Join(1500);ready.Dispose();}
    }
}
