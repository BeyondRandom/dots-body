using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading;
using System.Collections.Generic;
using System.Windows.Forms;
using DotsScreen;
class CaptureSettingsChecks {
 static void Check(bool yes,string message){if(!yes)throw new Exception(message);}
 static Control[] All(Control c){return c.Controls.Cast<Control>().SelectMany(x=>new[]{x}.Concat(All(x))).ToArray();}
 [STAThread] static int Main(string[] args){Application.EnableVisualStyles();string dir=Path.Combine(Path.GetTempPath(),"dots-settings-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);Environment.SetEnvironmentVariable("DOTS_SCREEN_LIBRARY_PATH",Path.Combine(dir,"library.sqlite3"));
 try{AppSettings.Persistent=false;var policy=new CapturePolicy(Path.Combine(dir,"capture.json"));
  policy.Request(new Dictionary<string,object>{{"action","update"},{"scope","desktop"},{"interval_ms",250},{"override_seconds",1}});Check(policy.Effective("desktop").interval_ms==250&&policy.Effective("browser").interval_ms==500,"Scope isolation");Thread.Sleep(1150);Check(policy.Effective("desktop").interval_ms==500,"Expired override restores defaults");
  AppSettings.Persistent=true;policy.Request(new Dictionary<string,object>{{"action","update"},{"scope","all"},{"max_edge",1920}});Check(new CapturePolicy(Path.Combine(dir,"capture.json")).Defaults.max_edge==1920,"Atomic persistence reload");AppSettings.Persistent=false;
  bool rejected=false;try{policy.Request(new Dictionary<string,object>{{"action","update"},{"scope","all"},{"interval_ms",1}});}catch(ArgumentException){rejected=true;}Check(rejected&&policy.Defaults.interval_ms==500,"Invalid update leaves state unchanged");
  rejected=false;try{policy.Request(new Dictionary<string,object>{{"action","update"},{"scope","tab"},{"tab_id","test"},{"interval_ms",250}});}catch(ArgumentException){rejected=true;}Check(rejected,"Tab override must expire");
  using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine)){
   api.StopHands();engine.SetRetention(300);engine.SetInterval(250);Check(engine.Capacity==1200,"Capacity preserves five minutes at250ms");engine.SetInterval(5000);Check(engine.Capacity==1200,"Slowing cadence preserves existing fast history within age/byte caps");
   using(var form=new MainForm(engine,api)){Exception failure=null;form.Shown+=async delegate{try{await System.Threading.Tasks.Task.Delay(200);var controls=All(form);foreach(string tab in new[]{"Vision","Hands","Browser","Settings"})Check(controls.Any(c=>c.AccessibleRole==AccessibleRole.PageTab&&c.Text==tab),"Missing "+tab);
    var hands=controls.OfType<HandsTimelinePanel>().Single();Check(!All(hands).Any(c=>c.Text=="Send pointer"||c.Text=="Type text"||c.Text=="Bring forward"),"Hands only exposes history and stop");
    foreach(string tab in new[]{"Hands","Settings"}){((Button)controls.Single(c=>c.AccessibleRole==AccessibleRole.PageTab&&c.Text==tab)).PerformClick();await System.Threading.Tasks.Task.Delay(tab=="Hands"?4000:1200);if(tab=="Hands")Check(All(hands).OfType<ListView>().Single().Items.Count>0,"Live action records load in dashboard: "+String.Join(" | ",All(hands).OfType<Label>().Select(label=>label.Text)));using(var image=new Bitmap(form.Width,form.Height)){using(var graphics=Graphics.FromImage(image))graphics.CopyFromScreen(form.Location,Point.Empty,image.Size);image.Save(Path.Combine(args[0],"dashboard-"+tab.ToLower()+".png"));}}
    Check(!api.InputEnabled&&!api.HandsBorderVisible,"Viewing settings/history never arms Hands");
    }catch(Exception error){failure=error;}finally{api.ExitRequested();}};Application.Run(form);if(failure!=null)throw failure;
   }
  }
  Console.WriteLine("PASS: settings scope/expiry/rejection, capacity, four-tab dashboard, read-only Hands and stopped input");return 0;
 }finally{try{Directory.Delete(dir,true);}catch{}}}
}
