using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
namespace DotsScreen {
 // Local evidence only: never invokes a model, retargets, or renews the source frame.
 internal sealed class NativeSurface {
  internal IntPtr Handle; internal uint Pid; internal long Started; internal string Class; internal Rectangle Bounds;
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,IntPtr state);
  delegate bool EnumProc(IntPtr handle,IntPtr state);
  [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr handle,int index);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr handle,int attribute,out int value,int size);
  internal static bool IsCloaked(IntPtr handle){
   int cloaked;
   return DwmGetWindowAttribute(handle,14,out cloaked,sizeof(int))==0&&cloaked!=0;
  }
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle,out Rect rect);
  [StructLayout(LayoutKind.Sequential)] struct Rect {public int L,T,R,B;}
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr handle,StringBuilder name,int size);
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
  [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr handle,uint flags);
  [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
  [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr handle,out long created,out long exited,out long kernel,out long user);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
  internal static NativeSurface Read(IntPtr handle){
   if(IsCloaked(handle)||(GetWindowLong(handle,-20)&0x20)!=0)return null;
   uint pid;Rect r;GetWindowThreadProcessId(handle,out pid);if(pid==0||!IsWindowVisible(handle)||!GetWindowRect(handle,out r))return null;
   var name=new StringBuilder(256);GetClassName(handle,name,256);long started=0,a,b,c;var p=OpenProcess(0x1000,false,pid);if(p!=IntPtr.Zero){try{GetProcessTimes(p,out started,out a,out b,out c);}finally{CloseHandle(p);}}
   return new NativeSurface{Handle=handle,Pid=pid,Started=started,Class=name.ToString(),Bounds=Rectangle.FromLTRB(r.L,r.T,r.R,r.B)};
  }
  internal static NativeSurface[] Snapshot(){var rows=new List<NativeSurface>();EnumWindows((h,s)=>{var row=Read(h);if(row!=null)rows.Add(row);return true;},IntPtr.Zero);return rows.ToArray();}
  internal bool Same(NativeSurface other){return other!=null&&Started!=0&&Handle==other.Handle&&Pid==other.Pid&&Started==other.Started&&Class==other.Class&&Bounds==other.Bounds;}
  internal static NativeSurface At(NativeSurface[] rows,Point point){return rows==null?null:rows.FirstOrDefault(r=>r.Bounds.Contains(point));}
  internal static NativeSurface Hit(Point point){return Read(GetAncestor(WindowFromPoint(point),2));}
 }
 internal sealed class LocalRevalidation {
  internal Rectangle Region,Context; internal NativeSurface Surface; internal Frame Source;
  internal DateTime? CheckedUtc; internal string SourceHash; internal int Checks; internal bool Consumed;
  internal static LocalRevalidation Create(Frame frame,Rectangle region){
   if((DateTime.UtcNow-frame.CapturedUtc).TotalSeconds>60)throw new InvalidOperationException("static_target requires an inspected rolling frame no older than60s.");
   if(region.Width<16||region.Height<16||region.Width>512||region.Height>512)throw new ArgumentException("static_target region must be16..512 physical pixels per side and include the entire control.");
   var context=region;context.Inflate(16,16);context=Rectangle.Intersect(context,frame.Bounds);
   var center=new Point(region.Left+region.Width/2,region.Top+region.Height/2);
   var surface=NativeSurface.At(frame.SurfacesBefore,center);
   if(surface==null||!surface.Same(NativeSurface.At(frame.SurfacesAfter,center)))throw new InvalidOperationException("Source lacks an unambiguous native surface identity. Inspect a new rolling frame.");
   return new LocalRevalidation{Region=region,Context=context,Surface=surface,Source=frame};
  }
  internal void CheckSurface(){if(!Surface.Same(NativeSurface.Read(Surface.Handle)))throw new InvalidOperationException("Local revalidation: target surface identity or bounds changed.");}
  internal void Point(Point point){if(!Surface.Same(NativeSurface.At(Source.SurfacesBefore,point))||!Surface.Same(NativeSurface.At(Source.SurfacesAfter,point))||!Surface.Same(NativeSurface.Hit(point)))throw new InvalidOperationException("Local revalidation: target is covered or native surface changed.");}
  internal sealed class Comparison {
   public bool Matches;public int ChangedPixels,MaxChangedInTile;public double ChangedFraction,MeanChannelDifference;
  }
  // Rendering tolerance, not semantic recognition: meaningful small label/icon edits
  // cannot hide in the unchanged background of a larger region.
  internal static Comparison Compare(Bitmap source,Bitmap current){
   if(source.Size!=current.Size)throw new ArgumentException("Comparison geometry changed.");
   int changed=0,maxTile=0;long sum=0;
   for(int ty=0;ty<source.Height;ty+=4)for(int tx=0;tx<source.Width;tx+=4){int tile=0;
    for(int y=ty;y<Math.Min(ty+4,source.Height);y++)for(int x=tx;x<Math.Min(tx+4,source.Width);x++){
     var a=source.GetPixel(x,y);var b=current.GetPixel(x,y);int r=Math.Abs(a.R-b.R),g=Math.Abs(a.G-b.G),blue=Math.Abs(a.B-b.B);sum+=r+g+blue;
     if(Math.Max(r,Math.Max(g,blue))>24){changed++;tile++;}
    }maxTile=Math.Max(maxTile,tile);
   }
   double fraction=(double)changed/(source.Width*source.Height),mean=(double)sum/(3*source.Width*source.Height);
   return new Comparison{Matches=fraction<=.03&&maxTile<=3&&mean<=6,ChangedPixels=changed,MaxChangedInTile=maxTile,ChangedFraction=fraction,MeanChannelDifference=mean};
  }
  Comparison comparison,settling;LocalComparisonEvidence evidence;string outcome="not_checked",evidenceError;int settleSamples;
  Bitmap CaptureLocal(Action guard){
   guard();CheckSurface(); // Exact action-point occlusion is checked by Hands immediately before input.
   // Match the rolling frame encoding so JPEG chroma edges are not mistaken for UI changes.
   using(var raw=new Bitmap(Source.Bounds.Width,Source.Bounds.Height,PixelFormat.Format24bppRgb)){
    using(var g=Graphics.FromImage(raw))g.CopyFromScreen(Source.Bounds.Location,System.Drawing.Point.Empty,Source.Bounds.Size,CopyPixelOperation.SourceCopy);
    using(var stream=new MemoryStream()){
     var codec=ImageCodecInfo.GetImageEncoders().First(c=>c.MimeType=="image/jpeg");using(var options=new EncoderParameters(1)){options.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,88L);raw.Save(stream,codec,options);}
     stream.Position=0;using(var decoded=new Bitmap(stream)){
      var image=decoded.Clone(new Rectangle(Context.X-Source.Bounds.X,Context.Y-Source.Bounds.Y,Context.Width,Context.Height),PixelFormat.Format24bppRgb);
      try{CheckedUtc=DateTime.UtcNow;Checks++;guard();CheckSurface();return image;}catch{image.Dispose();throw;}
     }
    }
   }
  }
  internal void ValidatePixels(Action guard){
   var offset=new Rectangle(Context.X-Source.Bounds.X,Context.Y-Source.Bounds.Y,Context.Width,Context.Height);
   using(var full=Source.Decode())using(var source=full.Clone(offset,PixelFormat.Format24bppRgb)){
    evidence=new LocalComparisonEvidence();evidence.Image("inspected-target",source);
    try{
     using(var current=CaptureLocal(guard)){
      evidence.Image("current-target",current);comparison=Compare(source,current);
      if(!comparison.Matches)throw new InvalidOperationException("Local revalidation: target appearance changed. Inspect a fresh screen_view.");
      // Usually only one short extra sample for old observations; never re-authorize a
      // different target merely because its current pixels have stopped moving.
      if((DateTime.UtcNow-Source.CapturedUtc).TotalSeconds>10||comparison.ChangedPixels>0){
       bool stable=false;
       for(int attempt=0;attempt<3;attempt++){
        for(int wait=0;wait<6;wait++){guard();System.Threading.Thread.Sleep(25);}
        using(var latest=CaptureLocal(guard)){
         settleSamples++;evidence.Image("latest-target",latest);comparison=Compare(source,latest);settling=Compare(current,latest);
         if(!comparison.Matches)throw new InvalidOperationException("Local revalidation: target changed while settling. Inspect a fresh screen_view.");
         if(settling.Matches){stable=true;break;}
        }
       }
       if(!stable)throw new InvalidOperationException("Local revalidation: local target is still changing. Inspect a fresh screen_view.");
      }
     }
     guard();CheckSurface();outcome="matched";
    }catch(Exception error){outcome=error.Message;throw;}
    finally{
     using(var sha=System.Security.Cryptography.SHA256.Create())SourceHash=BitConverter.ToString(sha.ComputeHash(Source.Jpeg)).Replace("-","").ToLowerInvariant();
     try{evidence.Receipt(new{source_frame_id=Source.Id,source_captured_utc=Source.CapturedUtc.ToString("o"),source_sha256=SourceHash,display=Source.Display,region=ImageRenderer.Rect(Region),context=ImageRenderer.Rect(Context),checked_utc=CheckedUtc.HasValue?CheckedUtc.Value.ToString("o"):null,comparison=comparison,settling=settling,settle_samples=settleSamples,outcome=outcome,model_calls=0,meaning="Actual decoded inspected crop and local live samples. This does not assert model inspection or renew the source."});}catch(Exception error){evidenceError=error.Message;}
    }
   }
  }
  internal void Begin(Action guard){if(Consumed)throw new InvalidOperationException("static_target authorization is single-action; inspect and authorize the next target.");ValidatePixels(guard);Consumed=true;}
  internal object Metadata(){return new{mode="local_target",context=ImageRenderer.Rect(Context),checks=Checks,checked_utc=CheckedUtc.HasValue?CheckedUtc.Value.ToString("o"):null,source_sha256=SourceHash,comparison=comparison,settling=settling,settle_samples=settleSamples,outcome=outcome,evidence_files=evidence==null?new string[0]:evidence.Files(),evidence_error=evidenceError,consumed=Consumed,model_calls=0};}
 }
}
