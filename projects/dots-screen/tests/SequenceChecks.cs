using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DotsScreen;
class SequenceChecks {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
 static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
 static PointerStep[] Plan(string json){return PointerStep.Parse(CaptureApi.Json().DeserializeObject(json));}
 [STAThread] static int Main(string[] args){
  SetProcessDPIAware();
  if(args.Length>0){var form=new Form{Text="Dots sequence disposable canvas",TopMost=true,StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(600,400,600,400),BackColor=Color.White};int down=0,up=0,moves=0;Point last=Point.Empty;
   Action write=()=>File.WriteAllText(args[0],down+","+up+","+moves);
   form.MouseDown+=(s,e)=>{down++;last=e.Location;write();};form.MouseUp+=(s,e)=>{up++;write();};
   form.MouseMove+=(s,e)=>{if(e.Button==MouseButtons.Left){using(var g=form.CreateGraphics())using(var pen=new Pen(Color.Green,4))g.DrawLine(pen,last,e.Location);last=e.Location;moves++;write();}};
   form.Shown+=delegate{form.Activate();write();};Application.Run(form);return 0;
  }
  string telemetry=Path.Combine(Path.GetTempPath(),"dots-sequence-"+Guid.NewGuid().ToString("N")+".txt");Process fixture=null;
  try{
   foreach(string bad in new[]{"[]","[{\"action\":\"stroke\",\"points\":[{\"x\":1,\"y\":2}]}]","[{\"action\":\"click\",\"points\":[{\"x\":1.5,\"y\":2}]}]"}){bool rejected=false;try{Plan(bad);}catch(ArgumentException){rejected=true;}Check(rejected,"Malformed plan accepted");}
   var shortSteps=Plan("[{\"action\":\"move\",\"duration_ms\":0,\"points\":[{\"x\":100,\"y\":100}]},{\"action\":\"click\",\"duration_ms\":1,\"points\":[{\"x\":200,\"y\":200}]},{\"action\":\"click\",\"points\":[{\"x\":300,\"y\":300}]}]");
   Check(shortSteps.Select(s=>s.Duration).SequenceEqual(new[]{0,1,100}),"Fast steps or the existing click default changed");
   bool shortStrokeRejected=false;
   try{Plan("[{\"action\":\"stroke\",\"duration_ms\":99,\"points\":[{\"x\":100,\"y\":100},{\"x\":200,\"y\":200}]}]");}
   catch(ArgumentException){shortStrokeRejected=true;}
   Check(shortStrokeRejected,"A stroke bypassed its 100 ms minimum");
   fixture=Process.Start(Assembly.GetExecutingAssembly().Location,"\""+telemetry+"\"");for(int i=0;i<100&&!File.Exists(telemetry);i++)Thread.Sleep(30);
   var catalog=new WindowCatalog();var target=catalog.List().Single(w=>w.ProcessId==fixture.Id);catalog.Focus(target);Thread.Sleep(250);
   var display=Screen.FromHandle(target.Handle);Func<Frame> frame=()=>new Frame(display.Bounds,display.DeviceName,new byte[0],0,DateTime.UtcNow,DateTime.UtcNow);var input=new HandsInput();
   var steps=Plan("[{\"action\":\"stroke\",\"duration_ms\":500,\"points\":[{\"x\":700,\"y\":550},{\"x\":730,\"y\":500},{\"x\":760,\"y\":550}]},{\"action\":\"stroke\",\"duration_ms\":500,\"points\":[{\"x\":760,\"y\":550},{\"x\":790,\"y\":600},{\"x\":820,\"y\":550}]}]");
   input.RunSequence(catalog,target,frame(),()=>true,steps);Thread.Sleep(150);var counts=File.ReadAllText(telemetry).Split(',').Select(Int32.Parse).ToArray();Check(counts[0]==2&&counts[1]==2&&counts[2]>20,"Continuous strokes/buttons telemetry");
   using(var bitmap=new Bitmap(160,140)){using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(680,480,0,0,bitmap.Size);int green=0;for(int x=0;x<bitmap.Width;x++)for(int y=0;y<bitmap.Height;y++){var color=bitmap.GetPixel(x,y);if(color.G>color.R+40&&color.G>color.B+40)green++;}Check(green>100,"Actual green path pixels missing: "+green);}
   Point before,after;GetCursorPos(out before);var badSteps=new[]{steps[0],new PointerStep{Action="click",Duration=100,Points=new[]{new Point(-99999,-99999)}}};bool blocked=false;try{input.RunSequence(catalog,target,frame(),()=>true,badSteps);}catch(InvalidOperationException){blocked=true;}GetCursorPos(out after);Check(blocked&&before==after,"Later invalid point must reject whole plan before input");
   var timer=Stopwatch.StartNew();bool cancelled=false;try{input.RunSequence(catalog,target,frame(),()=>{if(timer.ElapsedMilliseconds>200)input.Stop();return true;},steps);}catch(InvalidOperationException e){cancelled=e.Message.Contains("partial");}Thread.Sleep(100);Check(cancelled&&(GetAsyncKeyState(1)&0x8000)==0&&!input.Busy,"Cancellation releases held button");
   Console.WriteLine("PASS: malformed plans, continuous multi-stroke telemetry, rendered pixels, whole-plan preflight and mid-stroke stop/release.");return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{if(fixture!=null){try{fixture.CloseMainWindow();if(!fixture.WaitForExit(2000))fixture.Kill();}catch{}fixture.Dispose();}if(File.Exists(telemetry))File.Delete(telemetry);}
 }
}
