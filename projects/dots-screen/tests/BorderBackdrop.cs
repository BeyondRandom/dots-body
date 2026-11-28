using System;
using System.Drawing;
using System.Windows.Forms;
class BorderBackdrop:Form {
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    protected override bool ShowWithoutActivation { get { return true; } }
    [STAThread] static void Main(string[] args){
        SetProcessDPIAware();Application.EnableVisualStyles();
        using(var form=new BorderBackdrop{Text="Dots Body visual test",FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,Bounds=Screen.AllScreens[int.Parse(args[0])].Bounds,BackColor=Color.FromArgb(26,33,44),TopMost=true,ShowInTaskbar=false}){
            form.Controls.Add(new Label{Text="Dots Body visual check · closes automatically",AutoSize=true,ForeColor=Color.White,Font=new Font("Segoe UI",16),Location=new Point(250,250)});
            var timer=new Timer{Interval=12000};timer.Tick+=delegate{form.Close();};
            form.Shown+=delegate{timer.Start();Console.WriteLine("READY");Console.Out.Flush();};
            Application.Run(form);timer.Dispose();
        }
    }
}
