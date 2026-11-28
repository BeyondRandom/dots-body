using System;using System.Drawing;using System.IO;using System.Linq;using System.Collections.Generic;using System.Diagnostics;using System.Runtime.InteropServices;using System.Windows.Forms;using System.Web.Script.Serialization;
// Disposable event observer only. All injection comes through installed Dots Body.
class CadPointerFixture:Form {
 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 readonly List<object> events=new List<object>();readonly Panel surface=new Panel();readonly Timer timer=new Timer();readonly string output;int serial;
 CadPointerFixture(string path,string title){output=path;Text=title;StartPosition=FormStartPosition.Manual;Location=new Point(Screen.PrimaryScreen.Bounds.Left+240,Screen.PrimaryScreen.Bounds.Top+220);Size=new Size(720,440);TopMost=true;BackColor=Color.FromArgb(15,24,35);var label=new Label{Text="Disposable CAD input qualification\nObserves button/modifier events; no application data",ForeColor=Color.White,Location=new Point(20,15),Size=new Size(660,50)};Controls.Add(label);surface.Bounds=new Rectangle(20,85,660,280);surface.BackColor=Color.Teal;surface.TabStop=true;Controls.Add(surface);
  surface.MouseDown+=(s,e)=>{surface.Focus();Record("down",e);};surface.MouseMove+=(s,e)=>Record("move",e);surface.MouseUp+=(s,e)=>Record("up",e);surface.MouseWheel+=(s,e)=>Record("wheel",e);timer.Interval=30;timer.Tick+=delegate{Write();};Shown+=delegate{Activate();surface.Focus();Write();timer.Start();};FormClosed+=delegate{timer.Stop();timer.Dispose();};
 }
 void Record(string kind,MouseEventArgs e){events.Add(new{serial=++serial,kind=kind,button=e.Button.ToString(),modifiers=ModifierKeys.ToString(),x=e.X,y=e.Y,delta=e.Delta,utc=DateTime.UtcNow.ToString("o")});if(events.Count>512)events.RemoveAt(0);}
 void Write(){var point=surface.PointToScreen(new Point(120,100));string temp=output+".tmp";try{File.WriteAllText(temp,new JavaScriptSerializer().Serialize(new{pid=Process.GetCurrentProcess().Id,title=Text,x=point.X,y=point.Y,hwnd=Handle.ToInt64(),serial=serial,events=events.ToArray()}));if(File.Exists(output))File.Replace(temp,output,null);else File.Move(temp,output);}catch(IOException){}}
 [STAThread]static void Main(string[] args){SetProcessDPIAware();Application.EnableVisualStyles();Application.Run(new CadPointerFixture(args[0],args[1]));}
}
