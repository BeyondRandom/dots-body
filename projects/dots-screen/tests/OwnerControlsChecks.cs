using System;
using System.Drawing;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using DotsScreen;
class OwnerControlsChecks {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
 [STAThread] static int Main(string[] args){SetProcessDPIAware();Application.EnableVisualStyles();
  using(var host=new Form{ClientSize=new Size(580,600)})using(var browser=new BrowserPanel()){
   host.Controls.Add(browser);host.CreateControl();browser.CreateControl();host.PerformLayout();browser.PerformLayout();
   FlowLayoutPanel toolbar=null;foreach(Control control in browser.Controls)if(control is FlowLayoutPanel)toolbar=(FlowLayoutPanel)control;
   Check(toolbar!=null&&toolbar.WrapContents&&toolbar.AutoSize,"Browser toolbar wraps");
   foreach(int width in new[]{580,900,1400}){host.ClientSize=new Size(width,600);host.PerformLayout();browser.PerformLayout();toolbar.PerformLayout();bool pause=false;foreach(Control control in toolbar.Controls){Check(!control.Text.StartsWith("Choose files")&&control.Text!="Open in window","Normal browser panel is observational");if(control.Text=="Pause agent")pause=true;Check(control.Right<=toolbar.ClientSize.Width,"Toolbar button clipped at "+width+": "+control.Text);}Check(pause,"Pause remains discoverable");}
  }
  using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine))using(var test=new HandsCancelTest(api)){
   engine.SelectDisplay(Screen.PrimaryScreen);api.StopHands();var timer=new Timer{Interval=25};int ticks=0;bool interrupted=false,passed=false;Exception error=null;
   var start=(Button)typeof(HandsCancelTest).GetField("start",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(test);
   var down=typeof(HandsCancelTest).GetField("down",BindingFlags.Instance|BindingFlags.NonPublic);var up=typeof(HandsCancelTest).GetField("up",BindingFlags.Instance|BindingFlags.NonPublic);
   test.Shown+=delegate{start.PerformClick();};timer.Tick+=delegate{try{if(++ticks>600)throw new Exception("Diagnostic timed out");if(!interrupted&&(int)down.GetValue(test)>0){api.StopHands("test_interrupt");interrupted=true;}if(interrupted&&start.Enabled){Check((int)down.GetValue(test)==1&&(int)up.GetValue(test)==1,"Balanced diagnostic press/release");Check((GetAsyncKeyState(1)&0x8000)==0&&!api.Input.Busy&&!api.InputEnabled,"Diagnostic releases and stops");passed=true;test.Close();}}catch(Exception e){error=e;test.Close();}};
   timer.Start();Application.Run(test);timer.Dispose();if(error!=null)throw error;Check(passed,"Diagnostic interruption exercised");
  }
  Console.WriteLine("PASS: observational browser panel at 580/900/1400px; diagnostic drag releases after programmatic interruption. Physical Escape/cursor visuals still require owner confirmation.");return 0;
 }
}
