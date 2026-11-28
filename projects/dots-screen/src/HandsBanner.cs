using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace DotsScreen {
    public sealed class HandsBanner:AlphaOverlay {
        readonly Timer animation=new Timer();
        readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        float scale=1;Artwork artwork;
        public long AnimationFrames {get;private set;}public double MaxFrameGapMs {get;private set;}double lastFrameMs;
        public Exception AnimationError {get;private set;}
        public HandsBanner():base("Dots is using your computer · Esc to cancel","DotsHandsBanner"){
            animation.Interval=15;animation.Tick+=delegate{try{if(Visible)DrawFrame();}catch(Exception error){AnimationError=error;Hide();}};
        }
        static GraphicsPath Rounded(RectangleF box,float radius){
            var path=new GraphicsPath();float d=radius*2;
            path.AddArc(box.Left,box.Top,d,d,180,90);path.AddArc(box.Right-d,box.Top,d,d,270,90);
            path.AddArc(box.Right-d,box.Bottom-d,d,d,0,90);path.AddArc(box.Left,box.Bottom-d,d,d,90,90);path.CloseFigure();return path;
        }
        sealed class Artwork:IDisposable {
            readonly GraphicsPath message=new GraphicsPath();readonly Bitmap background;readonly RectangleF letters;readonly float scale;
            public Artwork(float value){
                scale=value;
                using(var escape=new GraphicsPath())using(var family=new FontFamily("Segoe UI")){
                    message.AddString("Dots is using your computer",family,(int)FontStyle.Regular,15*scale,new PointF(20*scale,18*scale),StringFormat.GenericTypographic);
                    escape.AddString("Esc to cancel",family,(int)FontStyle.Regular,15*scale,PointF.Empty,StringFormat.GenericTypographic);
                    letters=message.GetBounds();var b=escape.GetBounds();
                    using(var translate=new Matrix()){translate.Translate(letters.Right+28*scale-b.Left,letters.Top+(letters.Height-b.Height)/2-b.Top);escape.Transform(translate);}
                    background=new Bitmap((int)Math.Ceiling(escape.GetBounds().Right+20*scale),(int)Math.Ceiling(58*scale),PixelFormat.Format32bppPArgb);
                    using(var g=Graphics.FromImage(background)){
                        g.SmoothingMode=SmoothingMode.AntiAlias;
                        using(var body=Rounded(new RectangleF(5*scale,5*scale,background.Width-10*scale,background.Height-10*scale),13*scale)){
                            using(var halo=new Pen(Color.FromArgb(24,255,241,213),7*scale))g.DrawPath(halo,body);
                            using(var fill=new SolidBrush(Color.FromArgb(248,170,92,12)))g.FillPath(fill,body);
                            using(var rim=new Pen(Color.FromArgb(190,255,209,137),scale))g.DrawPath(rim,body);
                        }
                        using(var dim=new SolidBrush(Color.FromArgb(182,255,255,255)))g.FillPath(dim,message);
                        using(var white=new SolidBrush(Color.White)){g.FillPath(white,escape);g.FillEllipse(white,letters.Right+13*scale,letters.Top+letters.Height/2-1.5f*scale,3*scale,3*scale);}
                    }
                }
            }
            public Bitmap Frame(double phase){
                var image=(Bitmap)background.Clone();
                // Smooth broad highlight, clipped to the glyphs: never blur the lettering.
                if(phase>=0&&phase<.72)using(var g=Graphics.FromImage(image)){
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    float band=80*scale,centre=letters.Left-band+(letters.Width+band*2)*(float)(phase/.72);
                    var area=new RectangleF(centre-band,letters.Top-3*scale,band*2,letters.Height+6*scale);
                    using(var sweep=new LinearGradientBrush(area,Color.Transparent,Color.Transparent,0f)){
                        var positions=new float[33];var colors=new Color[33];
                        for(int i=0;i<33;i++){double t=i/32.0;positions[i]=(float)t;colors[i]=Color.FromArgb((int)Math.Round(255*Math.Pow(Math.Sin(Math.PI*t),4)),255,255,255);}
                        sweep.InterpolationColors=new ColorBlend{Positions=positions,Colors=colors};
                        // Fill the original vector path to retain antialiased glyph edges.
                        g.SetClip(area);g.FillPath(sweep,message);
                    }
                }
                return image;
            }
            public void Dispose(){message.Dispose();background.Dispose();}
        }
        public static Bitmap CreateBanner(float scale,double phase){using(var art=new Artwork(scale))return art.Frame(phase);}
        void DrawFrame(){if(artwork==null)artwork=new Artwork(scale);using(var image=artwork.Frame((clock.Elapsed.TotalSeconds%4)/4)){Size=image.Size;SetImage(image);Render(255);}double now=clock.Elapsed.TotalMilliseconds;if(lastFrameMs>0)MaxFrameGapMs=Math.Max(MaxFrameGapMs,now-lastFrameMs);lastFrameMs=now;AnimationFrames++;}
        public void Present(Rectangle display){
            if(!Visible){float nextScale;using(var graphics=Graphics.FromHwnd(IntPtr.Zero))nextScale=Math.Max(1,Math.Min(2.5f,graphics.DpiX/96f));if(nextScale!=scale){if(artwork!=null)artwork.Dispose();artwork=null;scale=nextScale;}DrawFrame();}
            var next=new Point(display.Left+(display.Width-Width)/2,display.Top+(int)(28*scale));
            if(Location!=next){Location=next;DrawFrame();}if(!Visible)Show();animation.Start();
        }
        public new void Hide(){animation.Stop();lastFrameMs=0;base.Hide();}
        protected override void Dispose(bool disposing){if(disposing){animation.Stop();animation.Dispose();if(artwork!=null)artwork.Dispose();}base.Dispose(disposing);}
    }
}
