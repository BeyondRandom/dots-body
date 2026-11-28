using System;
using System.Drawing;
using System.Drawing.Imaging;
using DotsScreen;
class HandsVisualChecks {
    static int Main(string[] args){
        using(var glow=HandsBorder.CreateGlow(1000,650)){
            int edge=glow.GetPixel(500,0).A,near=glow.GetPixel(500,22).A,far=glow.GetPixel(500,60).A;
            if(!(edge>near&&near>far&&near>35&&far>0&&glow.GetPixel(500,150).A==0))throw new Exception("Glow is not a soft per-pixel falloff.");
            using(var quiet=HandsBorder.CreateGlow(1000,650,.09)){
                if(glow.GetPixel(500,70).A<=quiet.GetPixel(500,70).A+15)throw new Exception("Breathing did not reach inward.");
                int minimum=255,maximum=0,peaks=0,previousSlope=0;
                for(int x=170;x<830;x++){
                    int alpha=glow.GetPixel(x,70).A;minimum=Math.Min(minimum,alpha);maximum=Math.Max(maximum,alpha);
                    int delta=alpha-glow.GetPixel(x-1,70).A;if(Math.Abs(delta)>1)throw new Exception("Wave has a jagged adjacent-pixel step.");
                    int slope=Math.Sign(delta);if(slope!=0){if(previousSlope>0&&slope<0)peaks++;previousSlope=slope;}
                }
                if(maximum-minimum<4||peaks>3)throw new Exception("Expected a few broad smooth waves, not flat/dense scallops.");
                for(int x=170;x<830;x++)if(glow.GetPixel(x,0).A<quiet.GetPixel(x,0).A)throw new Exception("Breathing unexpectedly reverses brightness.");
                quiet.Save(args[0]+".receded.png",ImageFormat.Png);
            }
            using(var preview=new Bitmap(1000,650))using(var g=Graphics.FromImage(preview))using(var pointer=HandsPointer.CreatePointer()){
                g.Clear(Color.FromArgb(26,33,44));using(var line=new Pen(Color.FromArgb(36,44,57)))for(int x=0;x<1000;x+=40)g.DrawLine(line,x,0,x,650);
                int dark=0,white=0;for(int y=14;y<48;y++)for(int x=14;x<43;x++){var pixel=pointer.GetPixel(x,y);if(pixel.A>240&&pixel.R<35&&pixel.G<35)dark++;if(pixel.A>240&&pixel.R>230&&pixel.G>230&&pixel.B>230)white++;}
                if(dark<100||white<25)throw new Exception("Cursor needs a dark center and bright outline.");
                if(pointer.Width!=64||pointer.Height!=64||HandsPointer.Hotspot!=16)throw new Exception("Cursor sizing/hotspot mismatch.");
                pointer.Save(args[0]+".cursor.png",ImageFormat.Png);
                g.DrawImageUnscaled(glow,0,0);g.DrawImageUnscaled(pointer,470,280);
                using(var banner=HandsBanner.CreateBanner(1,.25))g.DrawImageUnscaled(banner,(preview.Width-banner.Width)/2,20);
                preview.Save(args[0],ImageFormat.Png);
            }
            Console.WriteLine("PASS: soft glow alpha falloff "+edge+" / "+near+" / "+far+" / 0; preview rendered.");
        }return 0;
    }
}
