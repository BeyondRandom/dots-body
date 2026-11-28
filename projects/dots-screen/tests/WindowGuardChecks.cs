using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DotsScreen;
class WindowGuardChecks {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
 sealed class Cover:Form {
  public Cover(){FormBorderStyle=FormBorderStyle.None;TopMost=true;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;BackColor=Color.Orange;}
  protected override bool ShowWithoutActivation{get{return true;}}
  protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x8000000|0x80;return p;}}
 }
 static DesktopWindow Clone(DesktopWindow t){return new DesktopWindow{Id=t.Id,Handle=t.Handle,ProcessId=t.ProcessId,ProcessStarted=t.ProcessStarted,ClassName=t.ClassName};}
 static void Reject(Action call,string expected){try{call();throw new Exception("Guard unexpectedly accepted invalid target.");}catch(ArgumentException e){if(!e.Message.Contains(expected))throw;}}
 [STAThread] static int Main(string[] args){try{
  SetProcessDPIAware();var catalog=new WindowCatalog();var target=catalog.List().Single(w=>w.Title==args[0]);if(!catalog.Focus(target))throw new Exception("Fixture focus denied.");
  var state=CaptureApi.Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(args[1]));int x=Convert.ToInt32(state["surfaceX"]),y=Convert.ToInt32(state["surfaceY"]);var display=Screen.FromHandle(target.Handle);
  var frame=new Frame(display.Bounds,display.DeviceName,new byte[0],0,DateTime.UtcNow,DateTime.UtcNow);var input=new HandsInput();
  var valid=catalog.RefreshForInput(target);if(!valid.Foreground||valid.Minimized||!valid.Bounds.Contains(new Point(x,y)))throw new Exception("Valid input state lost metadata.");
  var fake=Clone(target);fake.ProcessStarted++;Reject(()=>catalog.RefreshForInput(fake),"identity");fake=Clone(target);fake.ProcessId++;Reject(()=>catalog.RefreshForInput(fake),"identity");fake=Clone(target);fake.ClassName+="-wrong";Reject(()=>catalog.RefreshForInput(fake),"identity");fake=Clone(target);fake.ProcessStarted=0;Reject(()=>catalog.RefreshForInput(fake),"creation time");
  var timings=new List<double>();for(int i=0;i<100;i++){var timer=Stopwatch.StartNew();catalog.RefreshForInput(target);timings.Add(timer.Elapsed.TotalMilliseconds);}timings.Sort();
  using(var cover=new Cover()){
   cover.Bounds=new Rectangle(x-20,y-20,200,100);cover.Show();Application.DoEvents();Point before,after;GetCursorPos(out before);bool blocked=false;
   try{input.Run(catalog,target,frame,()=>true,"move",x,y,0,0,"left",0,400,null,null,null);}catch(InvalidOperationException e){blocked=e.Message.Contains("covered");}GetCursorPos(out after);
   if(!blocked||before!=after)throw new Exception("Covered point was not rejected without moving.");cover.Hide();Application.DoEvents();
   bool interrupted=false;frame=new Frame(display.Bounds,display.DeviceName,new byte[0],0,DateTime.UtcNow,DateTime.UtcNow);
   var work=Task.Run(()=>{try{input.Run(catalog,target,frame,()=>true,"drag",x,y,x+120,y+30,"left",0,1500,null,null,"Ctrl+Shift");}catch(InvalidOperationException e){interrupted=e.Message.Contains("covered");}});
   for(int i=0;i<100&&(GetAsyncKeyState(1)&0x8000)==0;i++){Application.DoEvents();Thread.Sleep(10);}if((GetAsyncKeyState(1)&0x8000)==0)throw new Exception("Drag never pressed.");
   cover.Show();Application.DoEvents();for(int i=0;i<200&&!work.IsCompleted;i++){Application.DoEvents();Thread.Sleep(5);}if(!work.IsCompleted||!interrupted||input.Busy)throw new Exception("Covered in-flight drag did not terminate.");
   foreach(int key in new[]{1,16,17})if((GetAsyncKeyState(key)&0x8000)!=0)throw new Exception("Interrupted input left a button/modifier held.");cover.Hide();
  }
  Console.WriteLine(CaptureApi.Json().Serialize(new{passed=true,checks=new[]{"PID, creation time, missing identity and class mismatch rejected","Covered point rejected before pointer movement","New cover interrupts an in-flight drag and releases mouse/Ctrl/Shift"},guardTimings=new{samples=timings.Count,medianMs=timings[timings.Count/2],p95Ms=timings[(int)(timings.Count*.95)],maxMs=timings.Last()}}));return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
