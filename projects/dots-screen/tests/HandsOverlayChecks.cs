using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Text;
class HandsOverlayChecks {
    delegate bool WindowVisitor(IntPtr window,IntPtr parameter);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor,IntPtr parameter);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int capacity);
    static List<IntPtr> AuraWindows(){var result=new List<IntPtr>();EnumWindows((window,parameter)=>{var text=new StringBuilder(128);GetWindowText(window,text,text.Capacity);if(text.ToString()=="Dots Body · Hands aura")result.Add(window);return true;},IntPtr.Zero);return result;}
    [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr instance,IntPtr id);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon,out IconInfo info);
    [StructLayout(LayoutKind.Sequential)] struct IconInfo{public bool icon;public int x,y;public IntPtr mask,color;}
    static bool CursorBlank(){IconInfo info;if(!GetIconInfo(LoadCursor(IntPtr.Zero,new IntPtr(32512)),out info))throw new Exception("Cannot inspect standard cursor");try{if(info.color!=IntPtr.Zero)return false;using(var mask=Image.FromHbitmap(info.mask)){for(int y=0;y<mask.Height;y++)for(int x=0;x<mask.Width;x++){var pixel=mask.GetPixel(x,y);bool white=pixel.R>127;if(white!=(y<mask.Height/2))return false;}return true;}}finally{if(info.mask!=IntPtr.Zero)DeleteObject(info.mask);if(info.color!=IntPtr.Zero)DeleteObject(info.color);}}
    [StructLayout(LayoutKind.Sequential)] struct BitmapHeader{public uint size;public int width,height;public ushort planes,bits;public uint compression,imageSize;public int x,y;public uint used,important;}
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc,IntPtr bitmap,uint start,uint lines,byte[] pixels,ref BitmapHeader header,uint usage);
    static bool NativeHalo(IntPtr bitmap){var header=new BitmapHeader{size=40,width=64,height=-64,planes=1,bits=32};var pixels=new byte[64*64*4];IntPtr dc=GetDC(IntPtr.Zero);try{if(GetDIBits(dc,bitmap,0,64,pixels,ref header,0)!=64)return false;}finally{ReleaseDC(IntPtr.Zero,dc);}int glow=0;for(int y=0;y<64;y++)for(int x=0;x<64;x++){int at=(y*64+x)*4,a=pixels[at+3];if((x<14||x>40||y<14||y>43)&&a>15&&a<240&&pixels[at+2]>pixels[at+1]*1.2)glow++;}return glow>120;}
    static bool NativeHandsCursor(){IconInfo info;if(!GetIconInfo(LoadCursor(IntPtr.Zero,new IntPtr(32512)),out info))return false;try{if(info.x!=16||info.y!=16||info.color==IntPtr.Zero)return false;using(var color=Image.FromHbitmap(info.color))return color.Width==64&&color.Height==64&&NativeHalo(info.color);}finally{if(info.mask!=IntPtr.Zero)DeleteObject(info.mask);if(info.color!=IntPtr.Zero)DeleteObject(info.color);}}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string name,string title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr window,int index);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Rect rect);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flags);
    [DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr window,IntPtr region);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
    [DllImport("gdi32.dll")] static extern bool PtInRegion(IntPtr region,int x,int y);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr region);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [StructLayout(LayoutKind.Sequential)] struct Rect{public int Left,Top,Right,Bottom;}
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    static int Main(string[] args){SetProcessDPIAware();IntPtr border=FindWindow(null,"Dots Body · Hands active"),pointer=FindWindow(null,"Dots Body · Hands pointer");bool active=args[0]=="active";
        var aura=AuraWindows();IntPtr banner=FindWindow(null,"Dots is using your computer · Esc to cancel");
        if(!active){Check((border==IntPtr.Zero||!IsWindowVisible(border))&&(pointer==IntPtr.Zero||!IsWindowVisible(pointer)),"Overlay remained visible after stop/expiry");foreach(var strip in aura)Check(!IsWindowVisible(strip),"Aura strip remained visible after Stop");Check(banner==IntPtr.Zero||!IsWindowVisible(banner),"Status banner remained visible after Stop");Check(!CursorBlank()&&!NativeHandsCursor(),"Normal cursor was not restored");Console.WriteLine("PASS: border/aura/pointer hidden and normal cursor restored.");return 0;}
        Check(DotsScreen.CursorSuppression.CursorShadow()==0,"Windows cursor shadow must be off during Hands");
        Check(NativeHandsCursor(),"Expected the larger OS-rendered alpha Hands cursor");
        Check(aura.Count==4,"Expected four narrow breathing aura strips");aura.Add(border);aura.Add(banner);
        foreach(IntPtr handle in aura){Check(handle!=IntPtr.Zero&&IsWindowVisible(handle),"Overlay not visible");Check((GetWindowLongPtr(handle,-20).ToInt64()&0x80800A0)==0x80800A0,"Missing layered/click-through/no-activation/tool-window style");Check(GetForegroundWindow()!=handle,"Overlay stole foreground");}
        Rect rect;GetWindowRect(border,out rect);var display=Screen.FromHandle(border).Bounds;Check(rect.Left==display.Left&&rect.Top==display.Top&&rect.Right==display.Right&&rect.Bottom==display.Bottom,"Border did not match monitor bounds");
        IntPtr region=CreateRectRgn(0,0,0,0);try{Check(GetWindowRgn(border,region)!=0,"No hollow region");Check(PtInRegion(region,2,2)&&!PtInRegion(region,display.Width/2,display.Height/2),"Border was not hollow");}finally{DeleteObject(region);}
        Point cursor;GetCursorPos(out cursor);Check(pointer==IntPtr.Zero||!IsWindowVisible(pointer),"Timer-following pointer overlay must not be used");IntPtr hit=GetAncestor(WindowFromPoint(cursor),2);Check(hit!=border&&hit!=pointer,"Overlay intercepted pointer hit test");
        Console.WriteLine("PASS: overlays visible, monitor-aligned, hollow/click-through, non-activating and OS-rendered cursor with exact hotspot; no timer-following overlay.");return 0;
    }
}
