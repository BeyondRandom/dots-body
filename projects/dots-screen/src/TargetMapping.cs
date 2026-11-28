using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
namespace DotsScreen {
    public sealed class ViewMapping {
        public string Id,FrameId,SavedId;
        public Rectangle Source,Content;
        public Size Output;
        public DateTime ExpiresUtc;
    }
    public static class TargetMapping {
        public static Rectangle PointFromView(Frame frame,Rectangle source,Rectangle content,Size output,double x,double y,bool normalized){
            if(normalized){x*=output.Width;y*=output.Height;}
            if(Double.IsNaN(x+y)||Double.IsInfinity(x+y)||x<content.Left||y<content.Top||x>=content.Right||y>=content.Bottom)throw new ArgumentException("Point must lie inside image content, excluding captions/padding/other panels.");
            int px=source.Left+(int)Math.Floor((x-content.Left)*source.Width/content.Width),py=source.Top+(int)Math.Floor((y-content.Top)*source.Height/content.Height);
            return new Rectangle(px,py,1,1);
        }
        public static Rectangle FromNormalizedView(Frame frame,Rectangle source,Rectangle content,Size output,double x,double y,double width,double height){
            if(output.Width<=0||output.Height<=0||x<0||y<0||width<=0||height<=0||x+width>1||y+height>1)throw new ArgumentException("view_normalized needs a box within 0..1 of the entire returned image.");
            return FromView(frame,source,content,x*output.Width,y*output.Height,width*output.Width,height*output.Height);
        }
        public static Rectangle FromView(Frame frame,Rectangle source,Rectangle content,double x,double y,double width,double height){
            if(double.IsNaN(x+y+width+height)||double.IsInfinity(x+y+width+height)||width<=0||height<=0||x<content.Left||y<content.Top||x+width>content.Right||y+height>content.Bottom)
                throw new ArgumentException("Target box must be entirely inside this view's image content, excluding captions, borders and other history panels.");
            int left=source.Left+(int)Math.Floor((x-content.Left)*source.Width/content.Width),top=source.Top+(int)Math.Floor((y-content.Top)*source.Height/content.Height);
            int right=Math.Min(source.Right,source.Left+(int)Math.Ceiling((x+width-content.Left)*source.Width/content.Width)),bottom=Math.Min(source.Bottom,source.Top+(int)Math.Ceiling((y+height-content.Top)*source.Height/content.Height));
            return Rectangle.Intersect(ImageRenderer.Full(frame),Rectangle.FromLTRB(left,top,right,bottom));
        }
        public static object Describe(Frame frame,Rectangle box,bool historical,bool running,string error){
            int cx=box.X+box.Width/2,cy=box.Y+box.Height/2;
            bool layout=Screen.AllScreens.Any(s=>s.DeviceName==frame.Display&&s.Bounds==frame.Bounds);
            double age=(DateTime.UtcNow-frame.CapturedUtc).TotalMilliseconds;
            return new{frame=frame.Metadata(),historical=historical,ageMsAtResponse=Math.Round(age),displayLayoutMatches=layout,
                freshForInspection=!historical&&running&&error==null&&age>=0&&age<=2500,
                originalBox=ImageRenderer.Rect(box),normalizedBox=new{x=(double)box.X/frame.Bounds.Width,y=(double)box.Y/frame.Bounds.Height,width=(double)box.Width/frame.Bounds.Width,height=(double)box.Height/frame.Bounds.Height},
                desktopBox=new{x=frame.Bounds.X+box.X,y=frame.Bounds.Y+box.Y,width=box.Width,height=box.Height},
                center=new{original=new{x=cx,y=cy},desktop=new{x=frame.Bounds.X+cx,y=frame.Bounds.Y+cy}},
                coordinateSpace="Desktop values are physical virtual-desktop pixels, including monitor x/y offsets; negative coordinates are valid. Box right/bottom are exclusive.",
                warning="This tool converts a box selected by the model or OCR; it does not detect objects or prove the target is still there. No input is performed. A future Hands action must revalidate the target on a fresh frame and matching display layout. Never act directly on a saved historical frame."};
        }
    }
}
