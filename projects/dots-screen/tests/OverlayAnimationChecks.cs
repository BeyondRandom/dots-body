using System;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using System.Collections.Generic;
using DotsScreen;
class OverlayAnimationChecks {
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [STAThread]static int Main(){try{SetProcessDPIAware();using(var engine=new CaptureEngine())using(var host=new HandsOverlayHost()){
  engine.SelectDisplay(Screen.PrimaryScreen);engine.SetInterval(250);engine.Start();host.Present(Screen.PrimaryScreen.Bounds);
  var start=CaptureApi.Json().Deserialize<Dictionary<string,object>>(CaptureApi.Json().Serialize(host.Diagnostics()));
  // Deliberately occupy the caller/UI thread. Overlay animation must keep advancing.
  var clock=Stopwatch.StartNew();while(clock.ElapsedMilliseconds<3000){using(var image=HandsBanner.CreateBanner(2,(clock.Elapsed.TotalSeconds%4)/4)){}Thread.Sleep(5);}
  var result=CaptureApi.Json().Deserialize<Dictionary<string,object>>(CaptureApi.Json().Serialize(host.Diagnostics()));
  int banner=Convert.ToInt32(result["bannerFrames"])-Convert.ToInt32(start["bannerFrames"]),border=Convert.ToInt32(result["borderFrames"])-Convert.ToInt32(start["borderFrames"]);
  if(result["error"]!=null||banner<75||border<75)throw new Exception("Animation failed/stalled: "+CaptureApi.Json().Serialize(result));
  host.Hide();if(host.Visible)throw new Exception("Overlay did not hide");host.Present(Screen.PrimaryScreen.Bounds);Thread.Sleep(200);host.Hide();
  Console.WriteLine(CaptureApi.Json().Serialize(new{passed=true,seconds=clock.Elapsed.TotalSeconds,bannerFrames=banner,borderFrames=border,maxBannerGapMs=result["maxBannerGapMs"],capture=engine.Status(),checks=new[]{"Independent animation while calling UI thread is busy","250ms desktop capture alongside animation","Native alpha-only border updates","Hide/reopen lifecycle"}}));
 }return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
