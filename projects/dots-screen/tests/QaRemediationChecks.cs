using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using DotsScreen;
class QaRemediationChecks {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
 [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
 static void Check(bool value,string label){if(!value)throw new Exception(label);}
 static Dictionary<string,object> Data(object value){return CaptureApi.Json().Deserialize<Dictionary<string,object>>(CaptureApi.Json().Serialize(value));}
 static Dictionary<string,object> Call(CaptureApi api,string op,params object[] pairs){var args=new Dictionary<string,object>{{"operation",op}};for(int i=0;i<pairs.Length;i+=2)args[(string)pairs[i]]=pairs[i+1];try{return Data(typeof(CaptureApi).GetMethod("Handle",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(api,new object[]{CaptureApi.Json().Serialize(args)}));}catch(TargetInvocationException e){throw e.InnerException;}}
 [STAThread] static int Main(string[] args){SetProcessDPIAware();
  if(args[0]=="fixture"){
   Application.EnableVisualStyles();var form=new Form{Text=args[2],StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(Screen.PrimaryScreen.Bounds.X+480,Screen.PrimaryScreen.Bounds.Y+300,500,360)};
   var panel=new Panel{Bounds=new Rectangle(30,30,420,230),BackColor=Color.Blue};var label=new Label{Text="Counter 0",ForeColor=Color.White,Font=new Font("Segoe UI",32,FontStyle.Regular,GraphicsUnit.Pixel),AutoSize=true,Location=new Point(30,30),Enabled=false};panel.Controls.Add(label);form.Controls.Add(panel);int count=0;
   Action write=()=>{var p=panel.PointToScreen(new Point(300,170));File.WriteAllText(args[1],CaptureApi.Json().Serialize(new{count=count,x=p.X,y=p.Y}));};
   panel.MouseClick+=(s,e)=>{count++;panel.BackColor=Color.Lime;label.Text="Counter "+count;panel.Refresh();write();};form.Shown+=(s,e)=>write();Application.Run(form);return 0;
  }
  string output=args[0];Directory.CreateDirectory(output);string prefix=Path.Combine(output,"qa-"+Guid.NewGuid().ToString("N"));Environment.SetEnvironmentVariable("DOTS_SCREEN_LIBRARY_PATH",prefix+".sqlite3");
  var oldWindow=GetForegroundWindow();Point oldCursor;GetCursorPos(out oldCursor);Process fixture=null;
  try{using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine)){
   engine.SelectDisplay(Screen.PrimaryScreen);engine.Start();api.ControlHands("stop",15);api.ControlHands("configure",120);
   Check(!api.InputEnabled&&Convert.ToInt32(Data(api.HandsActivityStatus())["idleTimeoutSeconds"])==120,"Configure while stopped");
   api.ControlHands("stop",15);api.ControlHands("stop",120);Check(!api.InputEnabled&&Convert.ToInt32(Data(api.HandsActivityStatus())["idleTimeoutSeconds"])==120,"Stop duration applied");
   foreach(string op in new[]{"windows","status","displays"})Call(api,op);Check(!api.InputEnabled&&!Convert.ToBoolean(Data(api.HandsActivityStatus())["active"]),"Read-only API queries never arm");
   api.ControlHands("start",1);Thread.Sleep(1200);api.ExpireHandsActivity();var idle=Data(api.HandsActivityStatus());Check(!api.InputEnabled&&(string)idle["lastStopReason"]=="timeout","Idle timeout reason");
   Call(api,"windows");Check(!api.InputEnabled,"Idle windows query stays disarmed");api.StopHands("escape");Check((string)Data(api.HandsActivityStatus())["lastStopReason"]=="escape","Escape reason metadata");
   string title="Dots QA counter "+Guid.NewGuid().ToString("N"),statePath=prefix+".json";fixture=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"fixture \""+statePath+"\" \""+title+"\""){UseShellExecute=false});
   var wait=Stopwatch.StartNew();while(!File.Exists(statePath)&&wait.ElapsedMilliseconds<5000)Thread.Sleep(50);Check(File.Exists(statePath),"Fixture started");var state=CaptureApi.Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(statePath));
   var window=api.Windows.List().Single(w=>w.Title==title);api.ControlHands("start",120);Check(api.Windows.Focus(window),"Fixture foreground");Thread.Sleep(600);
   var before=engine.Snapshot().Last();using(var bitmap=before.Decode())using(var crop=bitmap.Clone(new Rectangle(window.Bounds.X-before.Bounds.X,window.Bounds.Y-before.Bounds.Y,window.Bounds.Width,window.Bounds.Height),bitmap.PixelFormat))crop.Save(Path.Combine(output,"qa-counter-before.png"));int x=Convert.ToInt32(state["x"]),y=Convert.ToInt32(state["y"]);using(var bitmap=before.Decode()){Color c=bitmap.GetPixel(x-before.Bounds.X,y-before.Bounds.Y);Check(c.B>180&&c.G<80,"Before pixels show blue counter 0");}
   var input=Call(api,"hands_pointer","action","click","window_id",window.Id,"frame_id",before.Id,"x",x,"y",y);Check(input.ContainsKey("verify_view"),"Action gives ready freshness request");
   var view=Call(api,"view","after_utc",input["completedUtc"],"max_edge",1280);var frame=(Dictionary<string,object>)((Dictionary<string,object>)view["presentation"])["frame"];Check(DateTime.Parse((string)frame["capturedUtc"]).ToUniversalTime()>DateTime.Parse((string)input["completedUtc"]).ToUniversalTime(),"Source capture strictly after input completion");
   var after=engine.Find((string)frame["id"]);using(var bitmap=after.Decode()){Color c=bitmap.GetPixel(x-after.Bounds.X,y-after.Bounds.Y);Check(c.G>180&&c.B<80,"After pixels show green counter 1");using(var crop=bitmap.Clone(new Rectangle(window.Bounds.X-after.Bounds.X,window.Bounds.Y-after.Bounds.Y,window.Bounds.Width,window.Bounds.Height),bitmap.PixelFormat))crop.Save(Path.Combine(output,"qa-counter-after.png"));}
   state=CaptureApi.Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(statePath));Check(Convert.ToInt32(state["count"])==1,"Exactly one click, no replay");
   bool rejected=false;try{Call(api,"view","frame_id",before.Id,"after_utc",input["completedUtc"]);}catch(ArgumentException){rejected=true;}Check(rejected,"Cannot combine fixed historical frame with freshness barrier");
   api.ControlHands("stop",120);var final=Data(api.HandsActivityStatus());Check(!api.InputEnabled&&(string)final["lastStopReason"]=="explicit_stop","Explicit stop reason");
   File.WriteAllText(Path.Combine(output,"qa-remediation.json"),CaptureApi.Json().Serialize(new{passed=true,at=DateTime.UtcNow.ToString("o"),counter=state["count"],inputCompletedUtc=input["completedUtc"],sourceCapturedUtc=frame["capturedUtc"],final=final,checks=new[]{"stopped configure and stop timeout updates","API stopped/idle read-only queries","timeout/escape/explicit metadata (physical Escape not simulated)","real guarded click exactly once","source-time barrier plus blue-to-green pixel verification","incompatible barrier rejected"}}));Console.WriteLine("PASS QA remediation: exactly one input, fresh source pixels, disarmed timeout updates and stop reasons");
  }return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{if(fixture!=null&&!fixture.HasExited){fixture.CloseMainWindow();if(!fixture.WaitForExit(2000))fixture.Kill();}SetCursorPos(oldCursor.X,oldCursor.Y);SetForegroundWindow(oldWindow);foreach(var file in Directory.GetFiles(output,Path.GetFileName(prefix)+"*")){try{File.Delete(file);}catch(IOException){}}}
 }
}
