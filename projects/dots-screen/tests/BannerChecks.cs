using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Reflection;
using System.Runtime.InteropServices;
using DotsScreen;
class BannerChecks {
    [StructLayout(LayoutKind.Sequential)] struct KeyData{public uint key,scan,flags,time;public UIntPtr extra;}
    static void Check(bool result,string message){if(!result)throw new Exception(message);}
    static void Main(string[] args){
        using(var a=HandsBanner.CreateBanner(1,.16))using(var b=HandsBanner.CreateBanner(1,.55)){
            int changedLeft=0,changedRight=0;
            for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++)if(a.GetPixel(x,y)!=b.GetPixel(x,y)){if(x<a.Width-115)changedLeft++;else changedRight++;}
            Check(changedLeft>50,"Message did not shimmer");Check(changedRight==0,"Esc label shimmered");
            Check(a.GetPixel(0,0).A==0,"Banner corners must stay transparent");
            a.Save(args[0],ImageFormat.Png);
            Console.WriteLine("PASS: shimmer changes only message letters; Esc remains constant; rounded corners transparent.");
        }
        Check(EscapeCancel.ShouldCancel(27,0,true),"Physical Esc did not cancel");
        Check(!EscapeCancel.ShouldCancel(27,0x10,true),"Injected Escape must pass through");
        Check(!EscapeCancel.ShouldCancel(27,0,false)&&!EscapeCancel.ShouldCancel(65,0,true),"Inactive/non-Escape key intercepted");
        using(var stopped=new ManualResetEvent(false))using(var hook=new EscapeCancel(()=>stopped.Set())){
            Check(hook.Available,"Escape hook did not register");hook.Enabled=true;
            // Invoke the registered callback with a simulated physical event, not a real key.
            var callback=(Delegate)typeof(EscapeCancel).GetField("callback",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(hook);
            IntPtr data=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(KeyData)));
            try{Marshal.StructureToPtr(new KeyData{key=27},data,false);var result=(IntPtr)callback.DynamicInvoke(0,new IntPtr(0x100),data);Check(result==new IntPtr(1)&&stopped.WaitOne(1000)&&!hook.Enabled,"Escape callback did not cancel/disarm");}
            finally{Marshal.FreeHGlobal(data);}
            Console.WriteLine("PASS: native Escape hook registered; simulated physical callback cancels; injected and inactive keys pass through.");
        }
    }
}
