using System;using System.Drawing;using System.Reflection;using System.Threading;using System.Windows.Forms;using System.Runtime.InteropServices;using DotsScreen;
class LocalTargetChecks {
 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 static void Assert(bool b,string m){if(!b)throw new Exception(m);}
 static bool Match(Bitmap a,Bitmap b){var type=typeof(Frame).Assembly.GetType("DotsScreen.LocalRevalidation");var result=type.GetMethod("Compare",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{a,b});return (bool)result.GetType().GetField("Matches").GetValue(result);}
 static Bitmap Capture(Rectangle area){var b=new Bitmap(area.Width,area.Height);using(var g=Graphics.FromImage(b))g.CopyFromScreen(area.Location,Point.Empty,area.Size);return b;}
 [STAThread]static int Main(){SetProcessDPIAware();try{
  using(var a=new Bitmap(96,96))using(var b=new Bitmap(96,96)){
   using(var g=Graphics.FromImage(a))g.Clear(Color.FromArgb(30,40,50));using(var g=Graphics.FromImage(b))g.Clear(Color.FromArgb(34,43,54));Assert(Match(a,b),"Harmless colour jitter rejected");
   using(var g=Graphics.FromImage(b))g.DrawString("NEW",SystemFonts.DefaultFont,Brushes.White,30,30);Assert(!Match(a,b),"Small new label hidden by unchanged background");
   using(var g=Graphics.FromImage(a)){g.Clear(Color.Navy);g.FillRectangle(Brushes.White,30,30,20,20);}using(var g=Graphics.FromImage(b)){g.Clear(Color.Navy);g.FillEllipse(Brushes.White,30,30,20,20);}Assert(!Match(a,b),"Different icon accepted");
  }
  var screen=Screen.PrimaryScreen.Bounds;using(var f=new Form{FormBorderStyle=FormBorderStyle.None,BackColor=Color.Navy,Bounds=new Rectangle(screen.Left,screen.Bottom-220,400,220),TopMost=true,ShowInTaskbar=false})using(var host=new HandsOverlayHost()){
   f.Show();Application.DoEvents();Thread.Sleep(200);var area=new Rectangle(screen.Left+10,screen.Bottom-40,80,24);
   using(var baseline=Capture(area)){host.Present(screen);for(int i=0;i<12;i++){Application.DoEvents();Thread.Sleep(50);}Assert(host.Visible,"Indicators hidden from owner");using(var live=Capture(area)){Assert(Match(baseline,live),"Our animated glow remains in captured target pixels");var original=baseline.GetPixel(30,10);var actual=live.GetPixel(30,10);Console.WriteLine("Overlay capture sample: before="+original+" after="+actual);Assert(original.ToArgb()==actual.ToArgb()&&original.ToArgb()!=Color.Black.ToArgb(),"Capture has black/placeholder overlay rather than underlying pixels");}}
   host.Hide();f.Close();
  }
  Console.WriteLine("PASS: rendering jitter tolerated, small label and different icon rejected; real GDI capture excludes animated Hands glow while indicators remain visible and underlying pixels remain present.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
