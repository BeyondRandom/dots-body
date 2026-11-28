using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DotsScreen;
class HandsCancellationChecks {
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    static int Main(string[] args){
        SetProcessDPIAware();var windows=new WindowCatalog();var window=windows.List().Single(w=>w.Title==args[0]);
        if(!windows.Focus(window))throw new Exception("Fixture focus was not verified.");
        Dictionary<string,object> state=CaptureApi.Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(args[1]));
        int x=Convert.ToInt32(state["surfaceX"]),y=Convert.ToInt32(state["surfaceY"]);
        using(var capture=new CaptureEngine()){
            capture.SelectDisplay(Screen.FromHandle(window.Handle));capture.Start();Thread.Sleep(700);var frame=capture.Snapshot().Last();var input=new HandsInput();bool cancelled=false;
            var work=Task.Run(()=>{try{input.Run(windows,window,frame,()=>true,"drag",x,y,x+100,y+20,"left",0,1800,null,null,"Ctrl+Shift");}catch(InvalidOperationException e){cancelled=e.Message.Contains("stopped");}});
            for(int wait=0;wait<150&&(GetAsyncKeyState(1)&0x8000)==0;wait++)Thread.Sleep(10);
            if((GetAsyncKeyState(1)&0x8000)==0)throw new Exception("Did not observe held fixture drag.");
            input.Stop();if(!work.Wait(2000)||!cancelled||input.Busy)throw new Exception("Cancellation did not terminate the action.");
            foreach(int key in new[]{1,16,17})if((GetAsyncKeyState(key)&0x8000)!=0)throw new Exception("Held input was not released: "+key);
        }
        Console.WriteLine("PASS: in-flight modifier drag cancelled; mouse, Ctrl and Shift released.");return 0;
    }
}
