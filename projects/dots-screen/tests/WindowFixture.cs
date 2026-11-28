using System;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Forms;
using System.IO;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
class WindowFixture {
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] static void Main(string[] args){SetProcessDPIAware();Application.EnableVisualStyles();string prefix=args[0];var first=new Form{Text=prefix+" A",Size=new Size(420,220),StartPosition=FormStartPosition.Manual,Location=new Point(180,180)};first.Controls.Add(new Label{Text="Dots Body Hands verification\nWindow A",Dock=DockStyle.Fill,Font=new Font("Segoe UI",20)});var second=new Form{Text=prefix+" B",Size=new Size(620,440),StartPosition=FormStartPosition.Manual,Location=new Point(640,180),WindowState=FormWindowState.Minimized};
        int displayIndex;if(args.Length>=3&&Int32.TryParse(args[2],out displayIndex)&&displayIndex>=0&&displayIndex<Screen.AllScreens.Length){var origin=Screen.AllScreens[displayIndex].Bounds.Location;first.Location=new Point(origin.X+50,origin.Y+50);second.Location=new Point(origin.X+640,origin.Y+180);}
        var editor=new TextBox{Location=new Point(20,20),Width=520,Font=new Font("Segoe UI",16)};second.Controls.Add(editor);
        var surface=new Panel{Location=new Point(20,100),Size=new Size(520,200),BackColor=Color.Teal,TabStop=true};second.Controls.Add(surface);surface.Controls.Add(new Label{Text="Controlled input test surface",AutoSize=true,ForeColor=Color.White,Enabled=false});int down=0,up=0,doubleClicks=0,wheel=0,moves=0;string lastButton="";surface.MouseDown+=(s,e)=>{down++;lastButton=e.Button.ToString();surface.Focus();};surface.MouseUp+=(s,e)=>up++;surface.MouseDoubleClick+=(s,e)=>doubleClicks++;surface.MouseWheel+=(s,e)=>wheel+=e.Delta;var clock=Stopwatch.StartNew();var moveTimes=new List<double>();var dragMoveTimes=new List<double>();surface.MouseMove+=(s,e)=>{moves++;moveTimes.Add(clock.Elapsed.TotalMilliseconds);if((e.Button&MouseButtons.Left)!=0){dragMoveTimes.Add(clock.Elapsed.TotalMilliseconds);if(dragMoveTimes.Count>512)dragMoveTimes.RemoveAt(0);}if(moveTimes.Count>512)moveTimes.RemoveAt(0);};
        var timer=new Timer{Interval=50};timer.Tick+=delegate{if(args.Length<2||second.IsDisposed||editor.IsDisposed||surface.IsDisposed)return;var origin=editor.PointToScreen(Point.Empty);var area=surface.PointToScreen(Point.Empty);var state=new{editorX=origin.X+30,editorY=origin.Y+editor.Height/2,surfaceX=area.X+100,surfaceY=area.Y+100,text=editor.Text,down=down,up=up,doubleClicks=doubleClicks,wheel=wheel,moves=moves,lastButton=lastButton,moveTimes=moveTimes.ToArray(),dragMoveTimes=dragMoveTimes.ToArray()};try{File.WriteAllText(args[1],new JavaScriptSerializer().Serialize(state));}catch(IOException){}};second.FormClosed+=delegate{timer.Stop();if(!first.IsDisposed)first.Close();};timer.Start();first.Shown+=delegate{second.Show();};first.FormClosed+=delegate{timer.Dispose();second.Dispose();};Application.Run(first);}
}
