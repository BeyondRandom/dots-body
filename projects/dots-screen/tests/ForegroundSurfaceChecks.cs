using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using DotsScreen;
class ForegroundSurfaceChecks {
 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 static void Check(bool v,string why){if(!v)throw new Exception(why);}
 [STAThread] static int Main(string[] args){SetProcessDPIAware();Application.EnableVisualStyles();
  if(args.Length>0&&args[0]=="fixture"){var screen=Screen.PrimaryScreen.WorkingArea;var form=new Form{Text=args[2],TopMost=args.Length>3&&args[3]=="topmost",FormBorderStyle=FormBorderStyle.None,Bounds=new Rectangle(screen.Right-510,screen.Top+200,420,280),StartPosition=FormStartPosition.Manual,BackColor=Color.CornflowerBlue};int clicks=0;form.MouseClick+=delegate{File.WriteAllText(args[1],(++clicks).ToString());};form.Shown+=delegate{form.Activate();File.WriteAllText(args[1],"0");};Application.Run(form);return 0;}
  string dir=Path.Combine(Path.GetTempPath(),"dots-foreground-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);Process first=null;
  try{string exe=Assembly.GetExecutingAssembly().Location;first=Process.Start(exe,"fixture \""+Path.Combine(dir,"one")+"\" \"\"");while(!File.Exists(Path.Combine(dir,"one")))Thread.Sleep(30);
   var catalog=new WindowCatalog();Thread.Sleep(300);var target=catalog.List().Single(w=>w.ProcessId==first.Id);Check(target.UntitledForeground&&target.Foreground,"Untitled foreground surface is discoverable");Check(catalog.Focus(target),"Already-foreground untitled target verifies without a focus change");
   using(var engine=new CaptureEngine()){engine.SelectDisplay(Screen.FromHandle(target.Handle));engine.Start();Thread.Sleep(700);var frame=engine.Snapshot().Last();var input=new HandsInput();input.Run(catalog,target,frame,()=>true,"click",target.Bounds.Left+120,target.Bounds.Top+100,0,0,"left",0,400,null,null,null);Thread.Sleep(100);Check(File.ReadAllText(Path.Combine(dir,"one"))=="1","Guarded click reaches exact untitled foreground fixture");
    // Ctrl+Escape opens Start from this known fixture, without launching a program.
    input.Run(catalog,target,frame,()=>true,"key",0,0,0,0,"left",0,400,null,"Ctrl+Escape",null);Thread.Sleep(900);
    var windows=catalog.List();
    var shell=windows.FirstOrDefault(w=>w.Foreground&&new[]{"StartMenuExperienceHost","SearchHost","ShellExperienceHost","explorer"}.Contains(w.ProcessName));
    Check(shell!=null,"Actual Start foreground surface is discoverable");
    var known=windows.Single(w=>w.Id==target.Id);
    Check(known.Untitled&&!known.Foreground,"Visible untitled window lost its identity after losing foreground");
    var current=engine.Snapshot().Last();
    bool rejected=false;
    try{input.Run(catalog,known,current,()=>true,"key",0,0,0,0,"left",0,400,null,"Escape",null);}
    catch(InputAttemptException error){rejected=!error.InputSubmitted;}
    Check(rejected,"Keyboard input must reject a background untitled window");
    Check(catalog.Focus(shell),"Start foreground identity verifies");
    input.Run(catalog,shell,current,()=>true,"key",0,0,0,0,"left",0,400,null,"Escape",null);
    Console.WriteLine("Start foreground verified: "+shell.ProcessName+" / "+shell.ClassName+" / untitled="+shell.UntitledForeground);
   }
   Console.WriteLine("PASS: untitled foreground discovery, exact guarded click, Start discovery/Escape, untitled identity retention and background keyboard rejection");return 0;
  }finally{if(first!=null){try{first.CloseMainWindow();if(!first.WaitForExit(2000))first.Kill();}catch{}first.Dispose();}try{Directory.Delete(dir,true);}catch{}}
 }
}
