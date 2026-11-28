using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using DotsScreen;
class CursorColorChecks {
    [StructLayout(LayoutKind.Sequential)] struct Header{public uint size;public int width,height;public ushort planes,bits;public uint compression,imageSize;public int x,y;public uint used,important;}
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc,IntPtr bitmap,uint start,uint lines,byte[] pixels,ref Header header,uint usage);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr value);
    static void Main(string[] args){
        using(var pointer=HandsPointer.CreatePointer()){
            IntPtr native=CursorSuppression.CreateColorBitmap(pointer),dc=GetDC(IntPtr.Zero);var header=new Header{size=40,width=64,height=-64,planes=1,bits=32};var bytes=new byte[64*64*4];
            try{if(GetDIBits(dc,native,0,64,bytes,ref header,0)!=64)throw new Exception("Cannot inspect native cursor bitmap");}finally{ReleaseDC(IntPtr.Zero,dc);DeleteObject(native);}
            int orange=0;for(int y=0;y<64;y++)for(int x=0;x<64;x++){
                int i=(y*64+x)*4,a=bytes[i+3];
                if((x==0||y==0||x==63||y==63)&&a!=0)throw new Exception("Cursor image is clipped at its edge");
                if(x>=13&&x<=46&&y>=13&&y<=45)continue;
                if(a==0){if(bytes[i]!=0||bytes[i+1]!=0||bytes[i+2]!=0)throw new Exception("Dirty transparent pixels");continue;}
                if(Math.Abs(bytes[i+2]-a)>1||Math.Abs(bytes[i+1]-171*a/255)>1||Math.Abs(bytes[i]-53*a/255)>1)throw new Exception("Non-orange/double-premultiplied native halo pixel");orange++;
            }
            if(orange<400)throw new Exception("Halo coverage is too small");
            using(var preview=new Bitmap(512,128))using(var g=Graphics.FromImage(preview)){
                Color[] backgrounds={Color.FromArgb(25,95,180),Color.FromArgb(25,28,34),Color.FromArgb(160,160,160),Color.White};
                for(int i=0;i<4;i++){using(var brush=new SolidBrush(backgrounds[i]))g.FillRectangle(brush,i*128,0,128,128);g.DrawImage(pointer,new Rectangle(i*128,0,128,128));}
                preview.Save(args[0],ImageFormat.Png);
            }
            Console.WriteLine("PASS: native premultiplied halo is pure orange; clean transparent rim; no dark/gray halo pixels; four-background preview generated.");
        }
    }
}
