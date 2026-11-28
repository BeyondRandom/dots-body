using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace DotsScreen {
    // Only the installed Dots Net window can be hosted here.
    public sealed class NativeBrowserHost:Panel {
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child,IntPtr parent);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr child);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr window,int index);
        [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr window,int index,IntPtr value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Rect bounds);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);
        [StructLayout(LayoutKind.Sequential)] struct Rect{public int Left,Top,Right,Bottom;}
        IntPtr browser,style,extended;Rect original;
        public bool IsDocked{get{return browser!=IntPtr.Zero&&IsWindow(browser)&&GetParent(browser)==Handle;}}
        public IntPtr BrowserHandle{get{return browser;}}
        public NativeBrowserHost(){Dock=DockStyle.Fill;BackColor=Palette.Back;Name="DotsNetEmbeddedHost";}
        public void Embed(string handle,int processId){
            IntPtr next=new IntPtr(Int64.Parse(handle));uint owner;GetWindowThreadProcessId(next,out owner);
            string expected=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Applications","DotsNet","DotsNet.exe");
            using(var process=Process.GetProcessById(processId))if(owner!=(uint)processId||!String.Equals(process.MainModule.FileName,expected,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Browser host accepts only the installed Dots Net window.");
            if(browser==next&&IsDocked){Fit();return;}Detach();browser=next;style=GetWindowLongPtr(browser,-16);extended=GetWindowLongPtr(browser,-20);GetWindowRect(browser,out original);
            SetWindowLongPtr(browser,-16,new IntPtr((style.ToInt64()&~0x80CF0000L)|0x46000000L));
            SetWindowLongPtr(browser,-20,new IntPtr(extended.ToInt64()&~0x40000L));SetParent(browser,Handle);
            if(GetParent(browser)!=Handle){Detach();throw new InvalidOperationException("Windows could not embed Dots Net. Open its separate window to reconnect.");}
            Fit();ShowWindow(browser,8);
        }
        void Fit(){if(IsDocked)SetWindowPos(browser,IntPtr.Zero,0,0,Math.Max(1,ClientSize.Width),Math.Max(1,ClientSize.Height),0x74);}
        protected override void OnResize(EventArgs e){base.OnResize(e);Fit();}
        public void Detach(){if(browser==IntPtr.Zero)return;if(IsWindow(browser)){SetParent(browser,IntPtr.Zero);SetWindowLongPtr(browser,-16,style);SetWindowLongPtr(browser,-20,extended);SetWindowPos(browser,IntPtr.Zero,original.Left,original.Top,Math.Max(760,original.Right-original.Left),Math.Max(540,original.Bottom-original.Top),0x34);ShowWindow(browser,8);}browser=IntPtr.Zero;}
        protected override void OnHandleDestroyed(EventArgs e){Detach();base.OnHandleDestroyed(e);}
        protected override void Dispose(bool disposing){if(disposing)Detach();base.Dispose(disposing);}
    }
}
