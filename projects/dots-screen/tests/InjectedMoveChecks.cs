using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using DotsScreen;
class InjectedMoveChecks {
 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")]static extern bool GetCursorPos(out Point p);
 [STAThread]static int Main(){try{SetProcessDPIAware();var input=new HandsInput();var catalog=new WindowCatalog();int count=0;
  foreach(var screen in Screen.AllScreens){var b=screen.Bounds;foreach(var p in new[]{new Point(b.Left+100,b.Top+100),new Point(b.Left+b.Width/2,b.Top+b.Height/2),new Point(b.Right-100,b.Bottom-100)}){
   var frame=new Frame(b,screen.DeviceName,new byte[0],0,DateTime.UtcNow,DateTime.UtcNow);input.Run(catalog,null,frame,()=>true,"move",p.X,p.Y,0,0,"left",0,100,null,null,null);Point actual;if(!GetCursorPos(out actual)||actual!=p)throw new Exception("Physical coordinate mismatch");count++;
  }}Console.WriteLine("PASS: real injected movement at "+count+" physical positions across "+Screen.AllScreens.Length+" displays, including monitor offsets.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
