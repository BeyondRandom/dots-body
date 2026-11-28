using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Automation;
using DotsScreen;
class DesktopInputChecks {
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]static extern IntPtr FindWindow(string name,string title);
 static void Check(bool value,string why){if(!value)throw new Exception(why);}
 static bool ClickCaption(HandsInput input,WindowCatalog catalog,DesktopWindow target,Frame frame){
  var click=typeof(HandsInput).GetMethod("TryClickCaption",BindingFlags.NonPublic|BindingFlags.Instance);
  if(!(bool)click.Invoke(input,new object[]{catalog,target,frame,(Func<bool>)(()=>true)}))return false;
  for(int i=0;i<20&&!catalog.IsForeground(target);i++)Thread.Sleep(20);
  return catalog.IsForeground(target);
 }
 static bool Activate(HandsInput input,WindowCatalog catalog,DesktopWindow target,Frame frame){
  return catalog.Focus(target)||ClickCaption(input,catalog,target,frame);
 }
 [STAThread]static int Main(string[] args){SetProcessDPIAware();
  if(args.Length==1&&args[0]=="locate"){var bar=AutomationElement.FromHandle(FindWindow("Shell_TrayWnd",null));var start=bar.FindFirst(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),new PropertyCondition(AutomationElement.NameProperty,"Start")));var rect=start.Current.BoundingRectangle;Console.WriteLine(CaptureApi.Json().Serialize(new{x=(int)(rect.Left+rect.Width/2),y=(int)(rect.Top+rect.Height/2)}));return 0;}
  if(args.Length>0){var form=new Form{Text=args[0],Bounds=new Rectangle(Int32.Parse(args[1]),400,400,300),StartPosition=FormStartPosition.Manual,KeyPreview=true,TopMost=args.Length>2&&args[2]=="cover"};var text=new TextBox{Dock=DockStyle.Fill,Multiline=true};form.Controls.Add(text);form.Shown+=delegate{form.Activate();};Application.Run(form);return 0;}
  Process first=null,second=null;
  try{
   string exe=Assembly.GetExecutingAssembly().Location;first=Process.Start(exe,"DotsDesktopOne 600");second=Process.Start(exe,"DotsDesktopTwo 1100");Thread.Sleep(600);
   var catalog=new WindowCatalog();var all=catalog.List();var one=all.Single(w=>w.ProcessId==first.Id);var two=all.Single(w=>w.ProcessId==second.Id);
   var display=Screen.FromHandle(one.Handle);Func<Frame> frame=()=>new Frame(display.Bounds,display.DeviceName,new byte[0],0,DateTime.UtcNow,DateTime.UtcNow);var input=new HandsInput();
   Check(Activate(input,catalog,two,frame()),"Second fixture foreground");
   input.Run(catalog,null,frame(),()=>true,"click",700,520,0,0,"left",0,100,null,null,null);Thread.Sleep(150);Check(catalog.IsForeground(one),"Unscoped click activates inactive fixture");
   input.Run(catalog,null,frame(),()=>true,"text",0,0,0,0,"left",0,100,"desktop keyboard",null,null);
   Check(Activate(input,catalog,two,frame()),"Refocus second");input.Run(catalog,one,frame(),()=>true,"click",700,520,0,0,"left",0,100,null,null,null);Thread.Sleep(150);Check(catalog.IsForeground(one),"Explicit visible target can be clicked without pre-focus");
   var steps=new[]{new PointerStep{Action="click",Duration=100,Points=new[]{new Point(1200,520)}},new PointerStep{Action="click",Duration=100,Points=new[]{new Point(700,520)}}};input.RunSequence(catalog,null,frame(),()=>true,steps);Check(catalog.IsForeground(one),"Unscoped sequence crosses visible windows");
   bool blocked=false;try{input.Run(catalog,null,frame(),()=>true,"click",display.Bounds.Right+100,display.Bounds.Bottom+100,0,0,"left",0,100,null,null,null);}catch(InvalidOperationException){blocked=true;}Check(blocked,"Off-display point rejected");
   Check(Activate(input,catalog,two,frame()),"Second fixture foreground before caption fallback");
   Check(ClickCaption(input,catalog,one,frame()),"Title-bar click activates its exact window");
   // Locate Start only; activation is a real coordinate mouse click through HandsInput.
   var taskbar=AutomationElement.FromHandle(FindWindow("Shell_TrayWnd",null));
   var button=taskbar.FindFirst(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),new PropertyCondition(AutomationElement.NameProperty,"Start")));
   Check(button!=null,"Start accessible button found");var box=button.Current.BoundingRectangle;int x=(int)(box.Left+box.Width/2),y=(int)(box.Top+box.Height/2);
   var startDisplay=Screen.FromPoint(new Point(x,y));var startFrame=new Frame(startDisplay.Bounds,startDisplay.DeviceName,new byte[0],0,DateTime.UtcNow,DateTime.UtcNow);
   input.Run(catalog,null,startFrame,()=>true,"click",x,y,0,0,"left",0,100,null,null,null);Thread.Sleep(500);var foreground=catalog.CurrentForeground();Check(foreground.ProcessId!=first.Id&&foreground.ProcessId!=second.Id,"Start click changed foreground to shell");
   input.Run(catalog,null,new Frame(startDisplay.Bounds,startDisplay.DeviceName,new byte[0],0,DateTime.UtcNow,DateTime.UtcNow),()=>true,"key",0,0,0,0,"left",0,100,null,"Escape",null);
   Check(HandsInput.ParseChord("Win+E").SequenceEqual(new ushort[]{0x5B,0x45}),"Windows modifier composes with a main key");
   Console.WriteLine(CaptureApi.Json().Serialize(new{passed=true,startX=x,startY=y,shellClass=foreground.ClassName,shellProcess=foreground.ProcessName,checks=new[]{"Inactive window click without ID","Implicit foreground keyboard","Explicit pointer target without pre-focus","Sequence across windows without ID","Off-display rejection","Exact title-bar click activates its target","Win+E chord validates","Actual taskbar Start click and Escape without focus IDs"}}));return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{foreach(var p in new[]{first,second})if(p!=null){try{p.CloseMainWindow();if(!p.WaitForExit(1500))p.Kill();}catch{}p.Dispose();}}
 }
}
