using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DotsScreen {
    internal static class NativeWorkspaceTheme {
        [DllImport("uxtheme.dll", CharSet=CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr window,string theme,string classes);
        [DllImport("uxtheme.dll",EntryPoint="#135")]
        static extern int SetPreferredAppMode(int mode);
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr window,int message,IntPtr w,IntPtr l);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
        static void TintCaption(IntPtr hwnd){
            int dark=1,caption=ColorTranslator.ToWin32(Palette.Panel),text=ColorTranslator.ToWin32(Palette.Text);
            DwmSetWindowAttribute(hwnd,20,ref dark,4);
            DwmSetWindowAttribute(hwnd,35,ref caption,4);
            DwmSetWindowAttribute(hwnd,36,ref text,4);
        }
        public static void Initialize(){
            if(SystemInformation.HighContrast)return;
            try{SetPreferredAppMode(2);}catch(EntryPointNotFoundException){}
        }
        sealed class DropArrow:NativeWindow {
            readonly ComboBox combo;
            internal DropArrow(ComboBox owner){combo=owner;AssignHandle(owner.Handle);}
            protected override void WndProc(ref Message m){
                base.WndProc(ref m);
                if(m.Msg!=0x000f&&m.Msg!=0x0318)return;
                using(var g=m.Msg==0x0318&&m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):Graphics.FromHwnd(Handle)){
                    int w=SystemInformation.VerticalScrollBarWidth;
                    var r=new Rectangle(combo.RightToLeft==RightToLeft.Yes?0:combo.ClientSize.Width-w-2,0,w+2,combo.ClientSize.Height);
                    using(var brush=new SolidBrush(Palette.Raised))g.FillRectangle(brush,r);
                    int x=r.Left+r.Width/2,y=r.Height/2;
                    using(var pen=new Pen(combo.Enabled?Palette.Text:Palette.Muted,1.5f))
                        g.DrawLines(pen,new[]{new Point(x-3,y-1),new Point(x,y+2),new Point(x+3,y-1)});
                }
            }
        }
        public static void Apply(Control control){
            if(SystemInformation.HighContrast)return;
            var edit=control as TextBoxBase;
            if(edit!=null){edit.BackColor=Palette.Raised;edit.ForeColor=Palette.Text;edit.BorderStyle=BorderStyle.None;}
            var combo=control as ComboBox;
            if(combo!=null){combo.FlatStyle=FlatStyle.Flat;combo.BackColor=Palette.Raised;combo.ForeColor=Palette.Text;}
            if(control is ListBox||control is ListView){control.BackColor=Palette.Panel;control.ForeColor=Palette.Text;}
            var list=control as ListView;
            if(list!=null&&list.View==View.Details&&!list.OwnerDraw)WorkspaceStyle.StyleColumns(list);
            if(list!=null||edit!=null||combo!=null||control is ListBox||control is ScrollableControl){
                EventHandler apply=delegate{
                    SetWindowTheme(control.Handle,"DarkMode_Explorer",null);
                    if(control is Form)TintCaption(control.Handle);
                    if(combo!=null)new DropArrow(combo);
                    if(list!=null&&list.View==View.Details){
                        var header=SendMessage(list.Handle,0x101f,IntPtr.Zero,IntPtr.Zero);
                        if(header!=IntPtr.Zero)SetWindowTheme(header,"DarkMode_ItemsView",null);
                    }
                };
                control.HandleCreated+=apply;
                if(control.IsHandleCreated)apply(control,EventArgs.Empty);
            }
            foreach(Control child in control.Controls)Apply(child);
        }
    }
    internal sealed class WorkspaceTabs:TabControl {
        public WorkspaceTabs(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);Padding=new Point(12,4);}
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.Clear(Palette.Back);
            for(int i=0;i<TabCount;i++){
                var r=GetTabRect(i);
                using(var brush=new SolidBrush(i==SelectedIndex?Palette.Raised:Palette.Panel))e.Graphics.FillRectangle(brush,r);
                TextRenderer.DrawText(e.Graphics,TabPages[i].Text,Font,r,i==SelectedIndex?Palette.Accent:Palette.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                if(Focused&&i==SelectedIndex&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(r,-3,-3),Palette.Text,Palette.Panel);
            }
        }
    }
}
