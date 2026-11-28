using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DotsScreen;
class PerformanceHost {
 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 static IEnumerable<Control> All(Control parent){foreach(Control c in parent.Controls){yield return c;foreach(var child in All(c))yield return child;}}
 [STAThread] static void Main(string[] args){
  SetProcessDPIAware();Application.EnableVisualStyles();AppSettings.Persistent=false;
  var engine=new CaptureEngine();var api=new CaptureApi(engine);var form=new MainForm(engine,api);var clock=Stopwatch.StartNew();double last=0;var gaps=new List<double>();var timer=new System.Windows.Forms.Timer{Interval=16};int ocrCount=0;string ocrError=null;
  timer.Tick+=delegate{double now=clock.Elapsed.TotalMilliseconds;if(last!=0){gaps.Add(now-last);if(gaps.Count>4096)gaps.RemoveAt(0);}last=now;if(gaps.Count%30==0){try{var sorted=gaps.OrderBy(v=>v).ToArray();File.WriteAllText(args[1],CaptureApi.Json().Serialize(new{mode=args[0],uiTickSamples=gaps.Count,medianTickMs=sorted[sorted.Length/2],p95TickMs=sorted[(int)(sorted.Length*.95)],maxTickMs=sorted.Last(),ocrReads=ocrCount,ocrError=ocrError,capture=engine.Status()}));}catch(IOException){}}};
  form.Shown+=delegate{
   if(args[0].StartsWith("hands"))All(form).OfType<ActionButton>().First(b=>b.Text=="Hands").PerformClick();
   engine.Start();api.Start();timer.Start();if(args[0].StartsWith("tray"))form.BeginInvoke((Action)form.HideToTray);
   if(args[0].Contains("ocr"))Task.Run(async delegate{while(!form.IsDisposed){try{var frame=engine.Snapshot().LastOrDefault();if(frame!=null){await LocalOcr.Read(frame,ImageRenderer.Full(frame),null,30);Interlocked.Increment(ref ocrCount);}}catch(Exception e){ocrError=e.GetBaseException().Message;}await Task.Delay(300);}});
  };
  Application.Run(form);timer.Dispose();api.Dispose();engine.Dispose();
 }
}
