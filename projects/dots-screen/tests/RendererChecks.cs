using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Collections.Generic;
using DotsScreen;

class RendererChecks {
    static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
    static Dictionary<string,object> Data(RenderedImage r){return CaptureApi.Json().Deserialize<Dictionary<string,object>>(CaptureApi.Json().Serialize(r.Metadata));}
    static Frame Make(DateTime when){
        using(var bitmap=new Bitmap(3840,2160))using(var g=Graphics.FromImage(bitmap))using(var stream=new MemoryStream()){
            g.Clear(Color.Red);g.FillRectangle(Brushes.Lime,1920,0,1920,1080);g.FillRectangle(Brushes.Blue,0,1080,1920,1080);g.FillRectangle(Brushes.Yellow,1920,1080,1920,1080);bitmap.Save(stream,ImageFormat.Jpeg);
            return new Frame(new Rectangle(-3840,0,3840,2160),"test-display",stream.ToArray(),20,when,when.AddMilliseconds(20));
        }
    }
    static int Main(){
        DateTime when=new DateTime(2026,11,20,23,59,59,DateTimeKind.Utc).AddMilliseconds(123);var frame=Make(when);
        using(var view=ImageRenderer.View(frame,ImageRenderer.Full(frame),1600,false,null)){
            Check(view.Bitmap.Width==1600&&view.Bitmap.Height==988,"Bounded overview dimensions");
            var data=Data(view);var meta=(Dictionary<string,object>)data["frame"];
            Check((string)meta["capturedUtc"]==when.ToString("o"),"Original UTC capture time preserved");
            Check((bool)((Dictionary<string,object>)data["freshness"])["stale"],"Paused capture explicitly stale");
        }
        var crop=ImageRenderer.NormalizedCrop(frame,.5,0,.5,.5);
        Check(crop==new Rectangle(1920,0,1920,1080),"Zoom fractions map to original pixels");
        using(var zoom=ImageRenderer.View(frame,crop,1280,false,null)){
            var center=zoom.Bitmap.GetPixel(zoom.ContentRect.Left+zoom.ContentRect.Width/2,zoom.ContentRect.Top+zoom.ContentRect.Height/2);
            Check(center.G>200&&center.R<40&&center.B<40,"Zoom samples the original green quadrant");
            var meta=(Dictionary<string,object>)Data(zoom)["frame"];
            Check((string)meta["id"]==frame.Id&&(string)meta["capturedUtc"]==when.ToString("o"),"Zoom cannot replace source ID or time");
            Check(zoom.Bitmap.Width<=1280&&zoom.Bitmap.Height<=1280,"Zoom pixel ceiling");
        }
        using(var tiny=ImageRenderer.View(frame,new Rectangle(4,4,1,1),640,true,null))Check(tiny.Bitmap.Width==640&&tiny.Bitmap.Height==89,"Tiny crop retains readable caption without upscaling content");
        var frames=new Frame[20];for(int i=0;i<frames.Length;i++)frames[i]=Make(when.AddMilliseconds(i*500));
        using(var sheet=ImageRenderer.History(frames,6,1536,false,null)){
            Check(sheet.Bitmap.Width==1536&&sheet.Bitmap.Height<1536,"Contact sheet bounded dimensions");
            var panels=(System.Collections.ArrayList)Data(sheet)["panels"];Check(panels.Count==6,"Six contact panels");
            var first=(Dictionary<string,object>)((Dictionary<string,object>)panels[0])["frame"];
            var last=(Dictionary<string,object>)((Dictionary<string,object>)panels[5])["frame"];
            Check((string)first["id"]==frames[0].Id&&(string)last["id"]==frames[19].Id,"History preserves oldest-to-newest source mapping across midnight");
        }
        bool rejected=false;try{ImageRenderer.NormalizedCrop(frame,.9,0,.2,.5);}catch(ArgumentException){rejected=true;}Check(rejected,"Reject out-of-bounds crop");
        rejected=false;try{ImageRenderer.NormalizedCrop(frame,double.NaN,0,.5,.5);}catch(ArgumentException){rejected=true;}Check(rejected,"Reject NaN crop");
        Console.WriteLine("PASS: bounded images, original crop pixels, immutable capture timestamps, midnight history, stale states, and invalid-region rejection.");return 0;
    }
}
