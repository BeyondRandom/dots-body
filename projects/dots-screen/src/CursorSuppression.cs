using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Drawing;
using System.Drawing.Imaging;

namespace DotsScreen {
    // Windows renders the alpha cursor at the real hotspot. No timer follows the mouse.
    // A separate process restores the configured scheme even after an abrupt GUI exit.
    public sealed class CursorSuppression:IDisposable {
        [DllImport("user32.dll",SetLastError=true)] static extern bool SetSystemCursor(IntPtr cursor,uint id);
        [StructLayout(LayoutKind.Sequential)] struct IconInfo { public bool icon; public int x,y; public IntPtr mask,color; }
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr CreateIconIndirect(ref IconInfo info);
        [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int width,int height,uint planes,uint bits,IntPtr data);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr value);
        [StructLayout(LayoutKind.Sequential)] struct BitmapHeader {public uint size;public int width,height;public ushort planes,bits;public uint compression,imageSize;public int x,y;public uint used,important;}
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapHeader header,uint usage,out IntPtr pixels,IntPtr section,uint offset);
        public static IntPtr CreateColorBitmap(Bitmap image){
            var header=new BitmapHeader{size=40,width=image.Width,height=-image.Height,planes=1,bits=32};IntPtr pixels;
            IntPtr bitmap=CreateDIBSection(IntPtr.Zero,ref header,0,out pixels,IntPtr.Zero,0);if(bitmap==IntPtr.Zero)throw new InvalidOperationException("Could not allocate cursor pixels.");
            try{var data=image.LockBits(new Rectangle(0,0,image.Width,image.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);try{byte[] row=new byte[image.Width*4];for(int y=0;y<image.Height;y++){Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);Marshal.Copy(row,0,IntPtr.Add(pixels,y*row.Length),row.Length);}}finally{image.UnlockBits(data);}return bitmap;}catch{DeleteObject(bitmap);throw;}
        }
        [DllImport("user32.dll")] static extern bool DestroyCursor(IntPtr cursor);
        [DllImport("user32.dll",SetLastError=true)] static extern bool SystemParametersInfo(uint action,uint parameter,IntPtr value,uint flags);
        EventWaitHandle release,done;Process guard;int originalShadow=-1;
        public static int CursorShadow(){IntPtr value=Marshal.AllocHGlobal(4);try{return SystemParametersInfo(0x101A,0,value,0)?(Marshal.ReadInt32(value)!=0?1:0):-1;}finally{Marshal.FreeHGlobal(value);}}
        static void SetShadow(int value){if(value>=0&&!SystemParametersInfo(0x101B,0,new IntPtr(value),0))throw new InvalidOperationException("Windows could not update cursor shadow.");}
        public bool Hidden { get; private set; }
        public static void RestoreSystem(){if(!SystemParametersInfo(0x57,0,IntPtr.Zero,0))throw new InvalidOperationException("Windows could not restore the configured mouse cursor scheme.");}
        public void HideSystem(){
            if(Hidden)return;
            originalShadow=CursorShadow();
            string helper=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"DotsScreen.SetupTools.exe");if(!File.Exists(helper))throw new IOException("Cursor recovery helper is missing. Reinstall Dots Body.");
            string name="Local\\DotsBody-Cursor-"+Guid.NewGuid().ToString("N");
            release=new EventWaitHandle(false,EventResetMode.ManualReset,name);done=new EventWaitHandle(false,EventResetMode.ManualReset,name+"-done");
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,name+"-ready")){
                var owner=Process.GetCurrentProcess();guard=Process.Start(new ProcessStartInfo(helper,"cursor-guard "+owner.Id+" "+owner.StartTime.ToUniversalTime().Ticks+" "+name+" "+originalShadow){UseShellExecute=false,CreateNoWindow=true});
                if(!ready.WaitOne(3000)){release.Set();Dispose();throw new IOException("Cursor recovery helper did not start; normal cursor was left visible.");}
            }
            Hidden=true;
            try{SetShadow(0);using(var image=HandsPointer.CreatePointer()){
                IntPtr color=CreateColorBitmap(image),mask;
                byte[] clearMask=new byte[((image.Width+15)/16)*2*image.Height];var maskPin=GCHandle.Alloc(clearMask,GCHandleType.Pinned);
                try{mask=CreateBitmap(image.Width,image.Height,1,1,maskPin.AddrOfPinnedObject());}finally{maskPin.Free();}
                if(mask==IntPtr.Zero){DeleteObject(color);throw new InvalidOperationException("Could not create the Hands cursor mask.");}
                try{
                foreach(uint id in new uint[]{32512,32513,32514,32515,32516,32642,32643,32644,32645,32646,32648,32649,32650,32651}){
                    var info=new IconInfo{icon=false,x=HandsPointer.Hotspot,y=HandsPointer.Hotspot,mask=mask,color=color};
                    IntPtr cursor=CreateIconIndirect(ref info);if(cursor==IntPtr.Zero)throw new InvalidOperationException("Windows could not create the Hands alpha cursor.");
                    if(!SetSystemCursor(cursor,id)){DestroyCursor(cursor);throw new InvalidOperationException("Windows rejected the temporary Hands cursor.");}
                }}finally{DeleteObject(mask);DeleteObject(color);}
            }
            }catch{Restore();throw;}
        }
        public void Restore(){
            if(release==null&&!Hidden)return;
            try{
                if(release!=null){release.Set();if(done==null||!done.WaitOne(3000)){RestoreSystem();SetShadow(originalShadow);}}
                else{RestoreSystem();SetShadow(originalShadow);}
            }finally{Hidden=false;if(release!=null){release.Dispose();release=null;}if(done!=null){done.Dispose();done=null;}if(guard!=null){guard.Dispose();guard=null;}}
        }
        public void Dispose(){Restore();}
        public static int RunGuard(string[] args){
            try{
                using(var owner=Process.GetProcessById(Int32.Parse(args[1])))
                using(var signal=EventWaitHandle.OpenExisting(args[3]))
                using(var ready=EventWaitHandle.OpenExisting(args[3]+"-ready"))
                using(var complete=EventWaitHandle.OpenExisting(args[3]+"-done")){
                    if(owner.StartTime.ToUniversalTime().Ticks!=Int64.Parse(args[2]))return 1;
                    ready.Set();while(!signal.WaitOne(100)&&!owner.HasExited){}
                    RestoreSystem();if(args.Length>4)SetShadow(Int32.Parse(args[4]));complete.Set();return 0;
                }
            }catch{try{RestoreSystem();if(args.Length>4)SetShadow(Int32.Parse(args[4]));}catch{}return 1;}
        }
    }
}
