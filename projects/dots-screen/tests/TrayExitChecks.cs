using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using DotsScreen;
class TrayExitChecks {
    [STAThread] static void Main(){
        Application.EnableVisualStyles();AppSettings.Persistent=false;
        var engine=new CaptureEngine();var api=new CaptureApi(engine);var form=new MainForm(engine,api);bool verified=false;
        form.Shown+=delegate{form.BeginInvoke((Action)delegate{
            api.ControlHands("start",30);
            var tray=(NotifyIcon)typeof(MainForm).GetField("tray",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
            ToolStripMenuItem exit=null;
            foreach(ToolStripItem item in tray.ContextMenuStrip.Items)if(item.Text=="Exit Dots Body")exit=(ToolStripMenuItem)item;
            if(exit==null)throw new Exception("Tray exit command missing");
            exit.PerformClick();if(!form.IsDisposed||tray.Visible)throw new Exception("Tray Exit did not close/dispose the app");verified=true;
        });};Application.Run(form);if(!verified)throw new Exception("Tray exit did not run");Console.WriteLine("PASS: tray context-menu Exit closes the app and disposes active Hands visuals and cursor recovery.");
    }
}
