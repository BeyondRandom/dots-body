using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using DotsScreen;
class CursorShadowChecks {
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action,uint parameter,IntPtr value,uint flags);
    static void Set(int value){if(!SystemParametersInfo(0x101B,0,new IntPtr(value),0))throw new Exception("Cannot set shadow fixture preference");}
    static void Main(string[] args){
        if(args.Length>0&&args[0]=="owner"){using(var cursor=new CursorSuppression()){cursor.HideSystem();File.WriteAllText(args[1],"ready");Thread.Sleep(30000);}return;}
        int original=CursorSuppression.CursorShadow();Process owner=null;
        try{
            Set(1);using(var cursor=new CursorSuppression()){cursor.HideSystem();if(CursorSuppression.CursorShadow()!=0)throw new Exception("Native shadow remained active");cursor.Restore();if(CursorSuppression.CursorShadow()!=1)throw new Exception("Original enabled shadow was not restored on Stop");}
            string proof=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"cursor-shadow-owner.ready");if(File.Exists(proof))File.Delete(proof);
            owner=Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,"owner \""+proof+"\""){UseShellExecute=false,CreateNoWindow=true});
            for(int i=0;i<60&&!File.Exists(proof);i++)Thread.Sleep(100);
            if(!File.Exists(proof)||CursorSuppression.CursorShadow()!=0)throw new Exception("Crash fixture did not install cursor");
            owner.Kill();owner.WaitForExit();for(int i=0;i<30&&CursorSuppression.CursorShadow()!=1;i++)Thread.Sleep(100);
            if(CursorSuppression.CursorShadow()!=1)throw new Exception("Recovery helper did not restore enabled cursor shadow after crash");
            File.Delete(proof);Console.WriteLine("PASS: enabled Windows shadow suppressed during Hands, restored on Stop and owner crash; original test preference restored.");
        }finally{if(owner!=null){if(!owner.HasExited){owner.Kill();owner.WaitForExit();Thread.Sleep(500);}owner.Dispose();}CursorSuppression.RestoreSystem();Set(original);}
    }
}
