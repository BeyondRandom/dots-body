using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DotsScreen {
    public abstract class AlphaOverlay:Form {
        [StructLayout(LayoutKind.Sequential)] struct SizeI{public int Width,Height;public SizeI(int w,int h){Width=w;Height=h;}}
        [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend{public byte Op,Flags,Alpha,Format;}
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr window,IntPtr destination,ref Point position,ref SizeI size,IntPtr source,ref Point origin,uint key,ref Blend blend,uint flags);
        [DllImport("user32.dll",EntryPoint="UpdateLayeredWindow")] static extern bool ChangeLayerAlpha(IntPtr window,IntPtr destination,IntPtr position,IntPtr size,IntPtr source,IntPtr origin,uint key,ref Blend blend,uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr value);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr value);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr value);
        [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
        public bool CaptureExcluded {get;private set;}
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);CaptureExcluded=SetWindowDisplayAffinity(Handle,0x11);}
        IntPtr dc,bitmap,previous;
        protected AlphaOverlay(string title,string name){Text=title;Name=name;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;}
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var value=base.CreateParams;value.ExStyle|=0x80000|0x20|0x8000000|0x80;return value; } }
        protected override void WndProc(ref Message message){if(message.Msg==0x21){message.Result=new IntPtr(3);return;}if(message.Msg==0x84){message.Result=new IntPtr(-1);return;}if(message.Msg==0x14){message.Result=new IntPtr(1);return;}base.WndProc(ref message);}
        protected void SetImage(Bitmap image){ReleaseImage();dc=CreateCompatibleDC(IntPtr.Zero);bitmap=image.GetHbitmap(Color.FromArgb(0));previous=SelectObject(dc,bitmap);}
        protected void Render(byte alpha){if(dc==IntPtr.Zero)return;Point origin=Point.Empty,position=Location;var size=new SizeI(Width,Height);var blend=new Blend{Op=0,Alpha=alpha,Format=1};if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref position,ref size,dc,ref origin,0,ref blend,2))throw new InvalidOperationException("Windows could not draw the Hands activity overlay.");}
        protected void RenderOpacity(byte alpha){var blend=new Blend{Op=0,Alpha=alpha,Format=1};if(!ChangeLayerAlpha(Handle,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,0,ref blend,2))throw new InvalidOperationException("Windows could not update Hands aura opacity.");}
        void ReleaseImage(){if(dc!=IntPtr.Zero){SelectObject(dc,previous);DeleteObject(bitmap);DeleteDC(dc);dc=bitmap=previous=IntPtr.Zero;}}
        protected override void Dispose(bool disposing){ReleaseImage();base.Dispose(disposing);}
    }
    // The static inner rim is uploaded once. Only narrow cached edge strips animate,
    // so breathing never copies an entire 4K surface on each animation tick.
    public sealed class HandsBorder:AlphaOverlay {
        sealed class AuraStrip:AlphaOverlay {
            bool uploaded;int previousAlpha=-1;
            public AuraStrip():base("Dots Body · Hands aura","DotsHandsAura"){}
            public void Prepare(Rectangle bounds,Bitmap image){Bounds=bounds;SetImage(image);uploaded=false;previousAlpha=-1;}
            public void ShowAlpha(byte alpha){if(!uploaded){Render(alpha);uploaded=true;}else if(previousAlpha!=alpha)RenderOpacity(alpha);previousAlpha=alpha;if(!Visible)Show();}
        }
        readonly Timer pulse=new Timer();
        public Exception AnimationError {get;private set;}
        public long AnimationFrames {get;private set;}
        readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
        readonly AuraStrip[] strips={new AuraStrip(),new AuraStrip(),new AuraStrip(),new AuraStrip()};
        public const int GlowWidth=160;
        public const double PulseSeconds=3.6;
        public HandsBorder():base("Dots Body · Hands active","DotsHandsBorder"){
            pulse.Interval=15;pulse.Tick+=delegate{try{if(Visible){byte alpha=PulseAlpha;foreach(var strip in strips)strip.ShowAlpha(alpha);AnimationFrames++;}}catch(Exception error){AnimationError=error;Hide();}};
        }
        byte PulseAlpha { get { return (byte)(24+196*(.5-.5*Math.Cos(elapsed.Elapsed.TotalSeconds*Math.PI*2/PulseSeconds))); } }
        static double Edge(int distance,bool broad,double spread){
            if(distance<0||distance>=GlowWidth)return 0;
            double d=distance/(broad?spread:1),t=Math.Min(1,d/GlowWidth),taper=1-t*t*(3-2*t);
            return broad?.38*Math.Exp(-Math.Pow(d/100,2))*taper:
                (.22*Math.Exp(-d/2.8)+.31*Math.Exp(-Math.Pow(d/32,2)))*taper;
        }
        static double[] WaveProfile(int length,int otherLength){
            // Two broad lobes on long edges, one on short edges. Cosine endpoints
            // and zero endpoint slopes join corners without polygonal scallops.
            var profile=new double[length];double cycles=length>=otherLength?2:1;
            for(int i=0;i<length;i++)profile[i]=.88+.12*(.5+.5*Math.Cos(i*Math.PI*2*cycles/Math.Max(1,length-1)));
            return profile;
        }
        static double EdgeOpacity(int x,int y,int width,int height,bool broad,double[] horizontal,double[] vertical){
            double h=broad?horizontal[x]:1,v=broad?vertical[y]:1;
            return 1-(1-Edge(y,broad,h))*(1-Edge(height-1-y,broad,h))*(1-Edge(x,broad,v))*(1-Edge(width-1-x,broad,v));
        }
        static Bitmap CreateLayer(int width,int height,Rectangle area,bool broad,double breath){
            var image=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppPArgb);
            var data=image.LockBits(new Rectangle(Point.Empty,area.Size),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            byte[] pixels=new byte[data.Stride*area.Height];var horizontal=WaveProfile(width,height);var vertical=WaveProfile(height,width);
            try{for(int y=0;y<area.Height;y++)for(int x=0;x<area.Width;x++){
                int gx=area.X+x,gy=area.Y+y;
                if(gx>=GlowWidth&&gx<width-GlowWidth&&gy>=GlowWidth&&gy<height-GlowWidth){x=Math.Max(x,width-GlowWidth-area.X-1);continue;}
                double opacity=EdgeOpacity(gx,gy,width,height,broad,horizontal,vertical);
                if(breath>=0)opacity=1-(1-opacity)*(1-EdgeOpacity(gx,gy,width,height,true,horizontal,vertical)*breath);
                int alpha=(int)Math.Round(255*opacity),index=y*data.Stride+x*4;
                pixels[index]=(byte)(39*alpha/255);pixels[index+1]=(byte)(166*alpha/255);pixels[index+2]=(byte)alpha;pixels[index+3]=(byte)alpha;
            }Marshal.Copy(pixels,0,data.Scan0,pixels.Length);}finally{image.UnlockBits(data);}return image;
        }
        public static Bitmap CreateGlow(int width,int height){return CreateGlow(width,height,.86);}
        public static Bitmap CreateGlow(int width,int height,double breath){return CreateLayer(width,height,new Rectangle(0,0,width,height),false,breath);}
        public void Present(Rectangle bounds){
            bool changed=Bounds!=bounds||!Visible;
            if(Bounds!=bounds){
                Bounds=bounds;
                using(var image=CreateGlow(bounds.Width,bounds.Height,0))SetImage(image);
                int edge=Math.Min(GlowWidth,Math.Min(bounds.Width/2,bounds.Height/2));
                var next=new Region(new Rectangle(Point.Empty,bounds.Size));
                next.Exclude(new Rectangle(edge,edge,Math.Max(0,bounds.Width-edge*2),Math.Max(0,bounds.Height-edge*2)));
                var old=Region;Region=next;if(old!=null)old.Dispose();
                var areas=new[]{new Rectangle(0,0,bounds.Width,edge),new Rectangle(0,bounds.Height-edge,bounds.Width,edge),new Rectangle(0,edge,edge,Math.Max(1,bounds.Height-edge*2)),new Rectangle(bounds.Width-edge,edge,edge,Math.Max(1,bounds.Height-edge*2))};
                for(int i=0;i<strips.Length;i++)using(var image=CreateLayer(bounds.Width,bounds.Height,areas[i],true,-1))strips[i].Prepare(new Rectangle(bounds.X+areas[i].X,bounds.Y+areas[i].Y,areas[i].Width,areas[i].Height),image);
            }
            if(changed){Render(255);if(!Visible)Show();byte alpha=PulseAlpha;foreach(var strip in strips)strip.ShowAlpha(alpha);pulse.Start();}
        }
        public new void Hide(){pulse.Stop();foreach(var strip in strips)strip.Hide();base.Hide();}
        protected override void Dispose(bool disposing){if(disposing){pulse.Stop();pulse.Dispose();foreach(var strip in strips)strip.Dispose();}base.Dispose(disposing);}
    }
    public static class HandsPointer {
        public const int Hotspot=16;
        public const int CanvasSize=64;
        public static Bitmap CreatePointer(){
            var image=new Bitmap(CanvasSize,CanvasSize,PixelFormat.Format32bppPArgb);
            var haloData=image.LockBits(new Rectangle(0,0,CanvasSize,CanvasSize),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            try{
                byte[] pixels=new byte[haloData.Stride*CanvasSize];
                for(int y=0;y<CanvasSize;y++)for(int x=0;x<CanvasSize;x++){
                    double radius=Math.Sqrt(Math.Pow((x-27)/34.0,2)+Math.Pow((y-29)/35.0,2));
                    double taper=Math.Max(0,1-radius*radius);int alpha=radius>=1?0:(int)Math.Round(245*Math.Exp(-radius*radius*3.4)*taper*taper);
                    if(x==0||y==0||x==CanvasSize-1||y==CanvasSize-1||alpha<2)alpha=0;
                    int at=y*haloData.Stride+x*4;pixels[at]=(byte)(53*alpha/255);pixels[at+1]=(byte)(171*alpha/255);pixels[at+2]=(byte)alpha;pixels[at+3]=(byte)alpha;
                }Marshal.Copy(pixels,0,haloData.Scan0,pixels.Length);
            }finally{image.UnlockBits(haloData);}
            using(var g=Graphics.FromImage(image)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                // Halo pixels use one constant orange and explicit premultiplied alpha.
                // No transparent-black gradient endpoint can darken the outer falloff.
                var arrowState=g.Save();g.TranslateTransform(16,16);g.ScaleTransform(.88f,.88f);g.TranslateTransform(-16,-16);
                using(var arrow=new GraphicsPath()){
                    arrow.AddBezier(16,16,15.4f,16.5f,16,18,16.2f,19);
                    arrow.AddLine(16.2f,19,19.5f,42);
                    arrow.AddBezier(19.5f,42,19.9f,45,22.4f,45.5f,24,42.7f);
                    arrow.AddLine(24,42.7f,28.9f,34.1f);
                    arrow.AddLine(28.9f,34.1f,38.4f,30.6f);
                    arrow.AddBezier(38.4f,30.6f,41.4f,29.5f,41.8f,27.2f,38.8f,25.8f);
                    arrow.AddLine(38.8f,25.8f,19.2f,16.2f);
                    arrow.AddBezier(19.2f,16.2f,17.8f,15.5f,16.6f,15.4f,16,16);
                    arrow.CloseFigure();
                    using(var glow=new Pen(Color.FromArgb(65,255,176,63),6)){glow.LineJoin=LineJoin.Round;g.DrawPath(glow,arrow);}
                    using(var fill=new SolidBrush(Color.FromArgb(255,13,17,24)))g.FillPath(fill,arrow);
                    using(var edge=new Pen(Color.FromArgb(255,247,249,252),2.2f)){edge.LineJoin=LineJoin.Round;g.DrawPath(edge,arrow);}
                }
                g.Restore(arrowState);using(var dot=new SolidBrush(Color.FromArgb(255,192,86)))g.FillEllipse(dot,40,39,4.5f,4.5f);
            }return image;
        }
    }
}
