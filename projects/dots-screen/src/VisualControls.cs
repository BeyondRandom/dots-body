using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DotsScreen {
    public static class DialogLayout {
        public static void ScaleColumns(Control parent,float scale){foreach(Control control in parent.Controls){var list=control as ListView;if(list!=null)foreach(ColumnHeader column in list.Columns)column.Width=(int)(column.Width*scale);ScaleColumns(control,scale);}}
        public static void Prepare(Form form){using(var g=form.CreateGraphics()){float scale=g.DpiX/96f;if(scale!=1f){form.Scale(new SizeF(scale,scale));ScaleColumns(form,scale);}}var work=Screen.FromControl(form).WorkingArea;form.Size=new Size(Math.Min(form.Width,work.Width-80),Math.Min(form.Height,work.Height-80));}
    }
    public static class Palette {
        public static readonly Color Back=Color.FromArgb(17,21,29), Panel=Color.FromArgb(25,31,41), Raised=Color.FromArgb(35,43,56), Line=Color.FromArgb(56,68,85), Text=Color.FromArgb(234,241,248), Muted=Color.FromArgb(147,168,190), Accent=Color.FromArgb(133,227,201);
        public static GraphicsPath Rounded(Rectangle r,int radius) {
            int d=Math.Min(radius*2,Math.Min(r.Width,r.Height)); var p=new GraphicsPath();
            if(d<=0){p.AddRectangle(r);return p;}
            p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
        }
    }
    public static class WorkspaceStyle {
        static readonly Font HeadingFont=new Font("Segoe UI Semibold",20f,FontStyle.Regular);
        public static Label Heading(string text){
            return new GlassHeading{Text=text,Font=HeadingFont,ForeColor=Palette.Text,
                Dock=DockStyle.Top,Height=48,Padding=new Padding(12,0,0,0),TextAlign=ContentAlignment.MiddleLeft,
                Margin=new Padding(0,0,0,8)};
        }
        sealed class GlassHeading:Label {
            protected override void OnPaintBackground(PaintEventArgs e){
                if(Width<2||Height<2)return;
                using(var wash=new LinearGradientBrush(ClientRectangle,Color.FromArgb(37,52,59),Palette.Back,0f))
                    e.Graphics.FillRectangle(wash,ClientRectangle);
                using(var edge=new Pen(Color.FromArgb(76,110,110)))e.Graphics.DrawLine(edge,0,5,0,Height-6);
            }
        }
        public static string UtcStamp(string raw){
            DateTimeOffset time;
            return DateTimeOffset.TryParse(raw,System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal,out time)
                ?time.UtcDateTime.ToString("MMM dd, yyyy   HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture):raw;
        }
        public static string UtcInterval(string start,string end){
            string first=UtcStamp(start),last=UtcStamp(end);
            if(first.Length==23&&last.Length==23&&first.Substring(0,15)==last.Substring(0,15))last=last.Substring(15);
            return first+"  –  "+last;
        }
        public static void StyleColumns(ListView list){
            list.OwnerDraw=true;
            list.DrawColumnHeader+=delegate(object sender,DrawListViewColumnHeaderEventArgs e){
                var r=e.Bounds;
                if(r.Width<1||r.Height<1)return;
                using(var wash=new LinearGradientBrush(r,Color.FromArgb(36,44,55),Color.FromArgb(30,34,39),90f))
                    e.Graphics.FillRectangle(wash,r);
                using(var line=new Pen(Palette.Line))e.Graphics.DrawLine(line,r.Left,r.Bottom-1,r.Right,r.Bottom-1);
                r.Inflate(-5,0);
                TextRenderer.DrawText(e.Graphics,e.Header.Text,list.Font,r,Palette.Text,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
            };
            list.DrawSubItem+=delegate(object sender,DrawListViewSubItemEventArgs e){e.DrawDefault=true;};
        }
    }
    public class Card:Panel {
        public Card(){DoubleBuffered=true;BackColor=Palette.Panel;Padding=new Padding(16);}
        protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var pen=new Pen(Palette.Line))using(var path=Palette.Rounded(new Rectangle(0,0,Width-1,Height-1),10)){using(var wash=new LinearGradientBrush(ClientRectangle,Color.FromArgb(39,52,62),Palette.Panel,82f))e.Graphics.FillPath(wash,path);e.Graphics.DrawPath(pen,path);}}
    }
    public sealed class ActionButton:Button {
        bool hover; public bool Accent,Selected,Danger;
        public ActionButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;Height=36;Width=104;Margin=new Padding(0,0,8,0);ForeColor=Palette.Text;BackColor=Palette.Raised;UseVisualStyleBackColor=false;MouseEnter+=delegate{hover=true;Invalidate();};MouseLeave+=delegate{hover=false;Invalidate();};}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.Clear(Parent==null?Palette.Back:Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            bool tab=AccessibleRole==AccessibleRole.PageTab;
            Color fill=!Enabled?Palette.Panel:Accent?Palette.Accent:Selected?Color.FromArgb(36,65,62):hover?Palette.Line:tab?Palette.Panel:Palette.Raised;
            Color ink=!Enabled?Palette.Muted:Danger?Color.Salmon:Accent?Color.FromArgb(12,40,34):Selected?Palette.Accent:Palette.Text;
            var bounds=new Rectangle(0,0,Width-1,Height-1);
            using(var shape=Palette.Rounded(bounds,7))
            using(var brush=new SolidBrush(fill)){
                g.FillPath(brush,shape);
                if(!tab&&!Accent)using(var outline=new Pen(Palette.Line))g.DrawPath(outline,shape);
            }
            if(tab&&Selected)using(var marker=new Pen(Palette.Accent,2))g.DrawLine(marker,10,Height-2,Width-11,Height-2);
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4),ink,fill);
        }
    }
    public sealed class VisionCanvas:Control {
        Image image; Rectangle content,source,drawn; Point? start; Point end;
        Point? picked;
        public bool AllowZoom; public event Action<Rectangle> RegionSelected; public event Action ZoomStarted;public event Action<Point> PointSelected;
        public VisionCanvas(){DoubleBuffered=true;BackColor=Color.FromArgb(6,12,21);Cursor=Cursors.Cross;AccessibleName="Desktop image preview. Drag a region to zoom.";}
        public void Present(RenderedImage result,bool allowZoom){if(start.HasValue)return;var old=image;image=result==null?null:new Bitmap(result.Bitmap);content=result==null?Rectangle.Empty:result.ContentRect;source=result==null?Rectangle.Empty:result.SourceRect;AllowZoom=allowZoom;start=null;if(old!=null)old.Dispose();Invalidate();}
        public Bitmap SnapshotImage(){if(image==null)throw new InvalidOperationException("Capture a frame first.");return new Bitmap(image);}
        public void Save(string path){if(image==null)throw new InvalidOperationException("Capture a frame first.");image.Save(path,System.Drawing.Imaging.ImageFormat.Png);}
        protected override void Dispose(bool disposing){if(disposing&&image!=null){image.Dispose();image=null;}base.Dispose(disposing);}
        protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);var g=e.Graphics;
            if(image==null){int size=Math.Min(Width,Height)/6,x=(Width-size)/2,y=Height/2-size;g.SmoothingMode=SmoothingMode.AntiAlias;using(var brush=new SolidBrush(Color.FromArgb(23,54,55)))g.FillEllipse(brush,x,y,size,size);using(var pen=new Pen(Palette.Accent,3)){g.DrawEllipse(pen,x+size/3,y+size/3,size/3,size/3);g.DrawLine(pen,x+size*2/3,y+size*2/3,x+size*4/5,y+size*4/5);}using(var font=new Font("Segoe UI",16,FontStyle.Bold))TextRenderer.DrawText(g,"No captured frame",font,new Rectangle(0,y+size+20,Width,50),Palette.Text,TextFormatFlags.HorizontalCenter);TextRenderer.DrawText(g,"Choose a display, then start capture.",Font,new Rectangle(0,y+size+70,Width,50),Palette.Muted,TextFormatFlags.HorizontalCenter);return;}
            double scale=Math.Min((double)(Width-16)/image.Width,(double)(Height-16)/image.Height);int w=Math.Max(1,(int)(image.Width*scale)),h=Math.Max(1,(int)(image.Height*scale));drawn=new Rectangle((Width-w)/2,(Height-h)/2,w,h);g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(image,drawn);
            if(start.HasValue){var r=Rectangle.FromLTRB(Math.Min(start.Value.X,end.X),Math.Min(start.Value.Y,end.Y),Math.Max(start.Value.X,end.X),Math.Max(start.Value.Y,end.Y));using(var brush=new SolidBrush(Color.FromArgb(45,Palette.Accent)))g.FillRectangle(brush,r);using(var pen=new Pen(Palette.Accent,2))g.DrawRectangle(pen,r);}
            if(picked.HasValue&&source.Contains(picked.Value)){float x=drawn.X+(content.X+(picked.Value.X-source.X)*(float)content.Width/source.Width)*drawn.Width/image.Width,y=drawn.Y+(content.Y+(picked.Value.Y-source.Y)*(float)content.Height/source.Height)*drawn.Height/image.Height;using(var pen=new Pen(Color.Orange,2)){g.DrawLine(pen,x-12,y,x+12,y);g.DrawLine(pen,x,y-12,x,y+12);g.DrawEllipse(pen,x-6,y-6,12,12);}}
        }
        Rectangle ContentOnScreen(){if(image==null)return Rectangle.Empty;return new Rectangle(drawn.X+content.X*drawn.Width/image.Width,drawn.Y+content.Y*drawn.Height/image.Height,Math.Max(1,content.Width*drawn.Width/image.Width),Math.Max(1,content.Height*drawn.Height/image.Height));}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left&&AllowZoom&&ContentOnScreen().Contains(e.Location)){start=e.Location;end=e.Location;Capture=true;if(ZoomStarted!=null)ZoomStarted();}}
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(!start.HasValue)return;var r=ContentOnScreen();end=new Point(Math.Max(r.Left,Math.Min(r.Right,e.X)),Math.Max(r.Top,Math.Min(r.Bottom,e.Y)));Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(!start.HasValue)return;var a=start.Value;var b=end;start=null;Capture=false;Invalidate();var r=ContentOnScreen();if(Math.Abs(b.X-a.X)<8&&Math.Abs(b.Y-a.Y)<8){picked=new Point(source.X+(int)((a.X-r.X)*(double)source.Width/r.Width),source.Y+(int)((a.Y-r.Y)*(double)source.Height/r.Height));if(PointSelected!=null)PointSelected(picked.Value);return;}if(Math.Abs(b.X-a.X)<8||Math.Abs(b.Y-a.Y)<8)return;
            int left=source.X+(int)((Math.Min(a.X,b.X)-r.X)*(double)source.Width/r.Width),top=source.Y+(int)((Math.Min(a.Y,b.Y)-r.Y)*(double)source.Height/r.Height);
            int right=source.X+(int)Math.Ceiling((Math.Max(a.X,b.X)-r.X)*(double)source.Width/r.Width),bottom=source.Y+(int)Math.Ceiling((Math.Max(a.Y,b.Y)-r.Y)*(double)source.Height/r.Height);
            var crop=Rectangle.Intersect(source,Rectangle.FromLTRB(left,top,right,bottom));if(crop.Width>0&&crop.Height>0&&RegionSelected!=null)RegionSelected(crop);
        }
    }
}
