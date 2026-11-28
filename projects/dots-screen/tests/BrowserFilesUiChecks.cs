using System;
using System.Drawing;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using DotsScreen;
class BrowserFilesUiChecks {
 [STAThread] static int Main(string[] args){Application.EnableVisualStyles();System.Threading.SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());bool found=false;string failure=null;var panel=new BrowserPanel();var timer=new Timer{Interval=100};int ticks=0;
  timer.Tick+=delegate{if(++ticks>100){failure="Files dialog did not open.";Application.ExitThread();return;}foreach(Form form in Application.OpenForms){if(form.Text!="Dots Net · Files")continue;try{TabControl tabs=null;FlowLayoutPanel buttons=null;foreach(Control control in form.Controls){if(control is TabControl)tabs=(TabControl)control;if(control is FlowLayoutPanel)buttons=(FlowLayoutPanel)control;}if(tabs==null||tabs.TabCount!=2||buttons==null||buttons.Controls.Count!=6)throw new Exception("Files tabs/controls missing.");tabs.SelectedIndex=1;form.Refresh();using(var image=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(args[0]);}found=true;form.Close();}catch(Exception e){failure=e.Message;form.Close();}timer.Stop();break;}};
  Task task=panel.ManageFiles();timer.Start();task.ContinueWith(done=>{if(done.IsFaulted)failure=done.Exception.GetBaseException().Message;Application.ExitThread();},TaskScheduler.FromCurrentSynchronizationContext());
  Application.Run();timer.Dispose();panel.Dispose();if(!found||failure!=null){Console.Error.WriteLine(failure??"Files UI not verified.");return 1;}Console.WriteLine("Files UI renders upload/download tabs and six controls.");return 0;
 }
}
