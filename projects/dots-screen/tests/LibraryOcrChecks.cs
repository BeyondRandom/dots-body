using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DotsScreen;
class LibraryOcrChecks {
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static Dictionary<string,object> Data(object o){return CaptureApi.Json().Deserialize<Dictionary<string,object>>(CaptureApi.Json().Serialize(o));}
    static Frame Make(){using(var bitmap=new Bitmap(2400,1200))using(var g=Graphics.FromImage(bitmap))using(var stream=new MemoryStream()){
        g.Clear(Color.White);using(var font=new Font("Segoe UI",56,FontStyle.Bold,GraphicsUnit.Pixel))g.DrawString("DOTS VISION 12345",font,Brushes.Black,700,400);
        bitmap.Save(stream,ImageFormat.Jpeg);DateTime when=new DateTime(2020,1,2,3,4,5,DateTimeKind.Utc);
        return new Frame(new Rectangle(-2400,-1200,2400,1200),"TEST-SCREEN",stream.ToArray(),10,when,when.AddMilliseconds(10),"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","2020-01-02 08:34:05.000 +05:30","Test frozen zone");}}
    static int Main(string[] args){string path=args[0];Directory.CreateDirectory(Path.GetDirectoryName(path));var original=Make();DateTime now=DateTime.UtcNow;string saved;
        using(var library=new SavedLibrary(path,()=>now)){
            var result=Data(library.Save(original,"Quote ' ; DROP TABLE images; -- 中文","Retain exact source",false));
            var item=(Dictionary<string,object>)result["item"];saved=(string)item["saved_id"];
            var frame=library.Frame(saved);Check(frame.Id==original.Id&&frame.LocalTime==original.LocalTime&&frame.TimeZoneId==original.TimeZoneId&&frame.CapturedUtc==original.CapturedUtc,"Frozen source identity and time");Check(frame.Jpeg.SequenceEqual(original.Jpeg),"Original encoded pixels preserved byte-for-byte");
            library.Configure(1,10*1024*1024);library.Update(saved,null,null,true);bool rejected=false;try{library.Save(original,"Cannot fit",null,false);}catch(InvalidOperationException){rejected=true;}Check(rejected&&library.List().Length==1&&library.Get(saved).Pinned,"Full pinned library rejected without data loss");
            library.Update(saved,null,null,false);var replacement=Data(library.Save(original,"Replacement",null,false));Check(library.List().Length==1&&library.List()[0].SavedId!=saved,"Oldest temporary save evicted for quota");
            saved=library.List()[0].SavedId;library.Update(saved,"Persistent pinned",null,true);now=now.AddHours(25);Check(library.Get(saved).Pinned,"Pinned survives expiry");
        }
        using(var library=new SavedLibrary(path,()=>now)){Check(library.Frame(saved).Id==original.Id,"Save persists across database reopen");library.Update(saved,null,null,false);now=now.AddHours(25);Check(library.List().Length==0,"Temporary image expires after 24h");}
        using(var library=new SavedLibrary(path,()=>now)){library.Configure(100,10*1024*1024);byte[] large=new byte[6*1024*1024];Array.Copy(original.Jpeg,large,original.Jpeg.Length);var largeFrame=new Frame(original.Bounds,original.Display,large,10,original.CapturedUtc,original.CaptureCompletedUtc);library.Save(largeFrame,"Pinned byte limit",null,true);bool full=false;try{library.Save(largeFrame,"Must not fit",null,false);}catch(InvalidOperationException){full=true;}Check(full&&library.List().Length==1,"Byte quota distinct from count quota");library.Delete(library.List()[0].SavedId);}
        var mapped=TargetMapping.FromView(original,new Rectangle(600,300,1500,600),new Rectangle(10,88,1200,480),10,88,1200,480);Check(mapped==new Rectangle(600,300,1500,600),"Exact zoom/caption/resize box mapping");bool captionRejected=false;try{TargetMapping.FromView(original,new Rectangle(600,300,1500,600),new Rectangle(10,88,1200,480),10,0,20,20);}catch(ArgumentException){captionRejected=true;}Check(captionRejected,"Caption targets rejected");
        var ocr=Data(LocalOcr.Read(original,new Rectangle(600,300,1500,600),"en-US",200).GetAwaiter().GetResult());string text=(string)ocr["text"];Check(text.Contains("DOTS")&&text.Contains("12345"),"Windows OCR recognizes known text");
        var words=(System.Collections.ArrayList)ocr["words"];Check(words.Count>=3,"OCR returns words");foreach(Dictionary<string,object> word in words){var r=(Dictionary<string,object>)word["sourceRect"];Check(Convert.ToDouble(r["x"])>=600&&Convert.ToDouble(r["y"])>=300,"OCR crop coordinates map back into full source frame");var normalized=(Dictionary<string,object>)word["normalized"];Check(Math.Abs(Convert.ToDouble(normalized["x"])-Convert.ToDouble(r["x"])/2400)<.00001,"OCR normalized mapping");}
        Check((string)((Dictionary<string,object>)ocr["frame"])["id"]==original.Id,"OCR preserves exact source ID");
        Console.WriteLine("PASS: SQLite persistence, original bytes/time/zone/ID, SQL-safe labels, count/byte quotas, pinned-full rollback, temporary eviction/expiry, target crop/resize/caption mapping, and local OCR text/source coordinates. OCR: "+text);return 0;
    }
}
