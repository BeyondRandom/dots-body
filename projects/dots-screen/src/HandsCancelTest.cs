using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace DotsScreen {
    // Local, owner-started diagnostic. No MCP tool can lengthen ordinary drags.
    public sealed class HandsCancelTest:Form {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder name,int capacity);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        readonly CaptureApi api;readonly Label message=new Label();readonly Panel surface=new Panel();readonly ActionButton start=new ActionButton();
        bool running,cancelled;int down,up;Point last;
        public HandsCancelTest(CaptureApi connection){api=connection;Text="Dots Body · Escape cancellation test";BackColor=Palette.Back;ForeColor=Palette.Text;ClientSize=new Size(700,420);Font=new Font("Segoe UI",11);StartPosition=FormStartPosition.Manual;KeyPreview=true;
            var display=Array.Find(Screen.AllScreens,s=>s.DeviceName==api.TestDisplayId)??Screen.PrimaryScreen;Location=new Point(display.WorkingArea.X+Math.Max(0,(display.WorkingArea.Width-Width)/2),display.WorkingArea.Y+Math.Max(0,(display.WorkingArea.Height-Height)/2));
            message.Dock=DockStyle.Top;message.Height=120;message.Padding=new Padding(16);message.Text="Physical Escape test · no existing work is a target.\nClick Start when ready. After a three-second countdown, wait for pointer motion, then press Esc. The test drag lasts at most eight seconds.";
            start.Text="Start test when ready";start.AccessibleName=start.Text;start.Dock=DockStyle.Bottom;start.Height=48;start.Click+=async delegate{await Run();};
            surface.Dock=DockStyle.Fill;surface.BackColor=Color.FromArgb(30,65,85);surface.Paint+=delegate(object sender,PaintEventArgs e){TextRenderer.DrawText(e.Graphics,running?"Wait for motion → press physical Esc":"Disposable drag surface",Font,new Point(24,24),Color.White);if(down>up)using(var brush=new SolidBrush(Color.Orange))e.Graphics.FillEllipse(brush,last.X-12,last.Y-12,24,24);};
            surface.MouseDown+=delegate(object sender,MouseEventArgs e){down++;last=e.Location;surface.Invalidate();};surface.MouseUp+=delegate{up++;surface.Invalidate();};surface.MouseMove+=delegate(object sender,MouseEventArgs e){last=e.Location;surface.Invalidate();};
            Controls.Add(surface);Controls.Add(message);Controls.Add(start);
            KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape){cancelled=true;api.StopHands("escape");e.Handled=true;}};
            FormClosing+=delegate{cancelled=true;if(running)api.StopHands();};
        }
        async Task Run(){if(running)return;running=true;cancelled=false;down=up=0;start.Enabled=false;
            try{
                api.StopHands();
                for(int n=3;n>0;n--){if(cancelled||IsDisposed)return;message.Text="Starting in "+n+"…\nWait for the pointer to move before pressing Esc.";await Task.Delay(1000);}
                if(cancelled||IsDisposed)return;
                api.ControlHands("start",120);await Task.Delay(600);if(cancelled||IsDisposed)return;
                Activate();var name=new StringBuilder(256);GetClassName(Handle,name,name.Capacity);
                var target=new DesktopWindow{Id=Guid.NewGuid().ToString("N"),Handle=Handle,ProcessId=Process.GetCurrentProcess().Id,ProcessStarted=Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks,ClassName=name.ToString(),Bounds=Bounds,DisplayId=Screen.FromControl(this).DeviceName,Title=Text};
                Point from=surface.PointToScreen(new Point(50,surface.Height/2)),to=surface.PointToScreen(new Point(surface.Width-50,surface.Height/2));
                message.Text="Drag starting now → press physical Esc during motion.\nThe button will be released when cancelled. Check that your normal cursor returns.";surface.Invalidate();
                var result=await Task.Run(()=>api.RunCancellationTest(target,from,to,()=>!cancelled&&!IsDisposed));await Task.Delay(120);
                if(!IsDisposed){var report=CaptureApi.Json().Deserialize<System.Collections.Generic.Dictionary<string,object>>(CaptureApi.Json().Serialize(result));string reason=report["stopReason"] as string;message.Text=(reason=="escape"?"Stopped by Escape":Convert.ToBoolean(report["completed"])?"Drag completed without cancellation":"Test stopped")+" after "+report["elapsedMs"]+" ms\nMouse down/up: "+down+" / "+up+" · left button held: "+((GetAsyncKeyState(1)&0x8000)!=0)+(report.ContainsKey("error")?"\n"+report["error"]:"")+"\nPlease confirm visually whether your normal cursor returned.";}
            }catch(Exception error){if(!IsDisposed)message.Text="Test stopped: "+error.Message;}
            finally{if(api.InputEnabled)api.StopHands();running=false;if(!IsDisposed)start.Enabled=true;}
        }
    }
}
