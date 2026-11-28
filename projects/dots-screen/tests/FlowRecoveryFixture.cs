using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class FlowRecoveryFixture {
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread] static void Main(string[] args) {
        SetProcessDPIAware();
        var area = Screen.PrimaryScreen.WorkingArea;
        using (var owner = new Form { Text=args[1]+" parent", StartPosition=FormStartPosition.Manual,
            Bounds=new Rectangle(area.X+260,area.Y+160,500,350), TopMost=true })
        using (var popup = new Form { Text=args[1]+" popup", StartPosition=FormStartPosition.Manual,
            Bounds=new Rectangle(area.X+330,area.Y+220,310,235), ShowInTaskbar=false, BackColor=Color.Navy })
        using (var timer = new Timer { Interval=750 }) {
            int clicks=0;
            bool changed=false;
            Action write=()=>{
                var point=popup.PointToScreen(new Point(140,90));
                var region=popup.RectangleToScreen(new Rectangle(25,35,80,55));
                File.WriteAllText(args[0],new JavaScriptSerializer().Serialize(
                    new{clicks,changed,x=point.X,y=point.Y,region=new{x=region.X,y=region.Y,width=region.Width,height=region.Height}}));
            };
            popup.Shown+=delegate{popup.Activate();write();};
            popup.MouseClick+=delegate{clicks++;write();timer.Start();};
            timer.Tick+=delegate{timer.Stop();popup.BackColor=Color.LimeGreen;changed=true;write();};
            owner.Shown+=delegate{popup.Show(owner);};
            Application.Run(owner);
        }
    }
}
