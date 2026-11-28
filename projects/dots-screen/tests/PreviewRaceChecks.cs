using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using DotsScreen;
class PreviewRaceChecks {
 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 static object Field(object o,string name){return o.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o);}
 static IEnumerable<Control> All(Control parent){foreach(Control c in parent.Controls){yield return c;foreach(var x in All(c))yield return x;}}
 static Frame Solid(Color color,DateTime time){using(var b=new Bitmap(3840,2160))using(var g=Graphics.FromImage(b))using(var stream=new MemoryStream()){g.Clear(color);b.Save(stream,ImageFormat.Jpeg);return new Frame(new Rectangle(0,0,b.Width,b.Height),Screen.PrimaryScreen.DeviceName,stream.ToArray(),1,time,time);}}
 static async Task Idle(MainForm form){for(int i=0;i<120&&(bool)Field(form,"rendering");i++)await Task.Delay(30);if((bool)Field(form,"rendering"))throw new Exception("Preview did not settle.");}
 static void Blue(MainForm form,Frame exact){if(((Frame)Field(form,"presentedFrame")).Id!=exact.Id)throw new Exception("Preview published wrong frame identity.");var canvas=All(form).OfType<VisionCanvas>().Single();var picture=(Bitmap)Field(canvas,"image");var pixel=picture.GetPixel(picture.Width/2,picture.Height/2);if(pixel.B<200||pixel.R>40)throw new Exception("Canvas contains stale red frame.");if(!((Label)Field(form,"utc")).Text.Contains(exact.CapturedUtc.ToString("yyyy-MM-dd HH:mm:ss.fff")))throw new Exception("Displayed timestamp does not match blue image.");}
 [STAThread] static void Main(string[] args){
  SetProcessDPIAware();Application.EnableVisualStyles();AppSettings.Persistent=false;var engine=new CaptureEngine();var api=new CaptureApi(engine);var form=new MainForm(engine,api);bool passed=false;
  form.Shown+=async delegate{try{
   ((System.Windows.Forms.Timer)Field(form,"refresh")).Stop();var list=(ListView)Field(form,"history");var red=Solid(Color.Red,new DateTime(2026,11,18,12,0,0,DateTimeKind.Utc));var blue=Solid(Color.Blue,new DateTime(2026,11,19,18,0,0,DateTimeKind.Utc));list.Items.Clear();var a=new ListViewItem("Red fixture"){Tag=red};var b=new ListViewItem("Blue fixture"){Tag=blue};list.Items.AddRange(new[]{a,b});a.Selected=true;
   if(!(bool)Field(form,"rendering"))throw new Exception("Did not exercise an in-flight preview.");a.Selected=false;b.Selected=true;await Idle(form);Blue(form,blue);
   // The selected frame can lead the canvas while work runs. Zoom must use
   // the still-visible blue source rather than the newly selected red source.
   b.Selected=false;a.Selected=true;if(!(bool)Field(form,"rendering"))throw new Exception("Second race not exercised.");All(form).OfType<ActionButton>().First(x=>x.Text=="Zoom").PerformClick();await Idle(form);Blue(form,blue);if(!b.Selected||a.Selected)throw new Exception("History selection disagrees with visible zoom source.");
   var canvas=All(form).OfType<VisionCanvas>().Single();var source=(Rectangle)Field(canvas,"source");if(source.Width!=1920||source.Height!=1080)throw new Exception("Zoom source rectangle mismatch.");
   using(var frozen=canvas.SnapshotImage()){b.Selected=false;a.Selected=true;await Idle(form);var current=(Bitmap)Field(canvas,"image");var redPixel=current.GetPixel(current.Width/2,current.Height/2);if(redPixel.R<200||redPixel.B>40)throw new Exception("Actual canvas never changed to red during frozen export test.");var pixel=frozen.GetPixel(frozen.Width/2,frozen.Height/2);if(pixel.B<200||pixel.R>40)throw new Exception("Export snapshot changed with live preview.");}
   a.Selected=false;b.Selected=true;await Idle(form);All(form).OfType<ActionButton>().First(x=>x.Text=="Zoom").PerformClick();await Idle(form);
   using(var proof=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(proof,new Rectangle(Point.Empty,proof.Size));proof.Save(args[0],ImageFormat.Png);}
   Console.WriteLine("PASS: in-flight red/blue preview race, immutable image/timestamp binding, visible-frame zoom, source rectangle and frozen export.");passed=true;
  }catch(Exception e){Console.Error.WriteLine(e);}finally{form.Dispose();api.Dispose();engine.Dispose();Application.ExitThread();}};
  Application.Run(form);if(!passed)Environment.Exit(1);
 }
}
