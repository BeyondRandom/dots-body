using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Forms;
using DotsScreen;
class AutomationUiChecks {
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 static Control[] All(Control c){return c.Controls.Cast<Control>().SelectMany(x=>new[]{x}.Concat(All(x))).ToArray();}
 static void Check(bool x,string why){if(!x)throw new Exception(why);}
 [STAThread]static int Main(string[] args){SetProcessDPIAware();Application.EnableVisualStyles();string dir=Path.Combine(Path.GetTempPath(),"dots-flow-ui-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);Environment.SetEnvironmentVariable("DOTS_BODY_AUTOMATIONS_PATH",Path.Combine(dir,"automations"));Environment.SetEnvironmentVariable("DOTS_SCREEN_LIBRARY_PATH",Path.Combine(dir,"library.sqlite3"));Environment.SetEnvironmentVariable("DOTS_BODY_SETTINGS_PATH",Path.Combine(dir,"settings.json"));Environment.SetEnvironmentVariable("DOTS_BODY_ACTIVITY_PATH",Path.Combine(dir,"activity"));AppSettings.Persistent=false;
 try{using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine))using(var form=new MainForm(engine,api)){Exception failure=null;form.TopMost=true;form.Shown+=async delegate{try{
  await Task.Delay(150);var controls=All(form);((Button)controls.Single(c=>c.AccessibleRole==AccessibleRole.PageTab&&c.Text=="Automations")).PerformClick();
  var editor=controls.OfType<RichTextBox>().Single(c=>c.AccessibleName=="Function JSON editor");editor.Text="{\"name\":\"ui.test\",\"steps\":[{\"action\":\"wait\",\"duration\":20,\"unit\":\"ms\"}]}";
  ((Button)controls.Single(c=>c.Text=="Save revision")).PerformClick();Check(Convert.ToInt32(api.Automations.Library.Get("ui.test")["revision"])==1,"UI/API library disagreement");
  ((Button)controls.Single(c=>c.Text=="Validate")).PerformClick();var output=controls.OfType<RichTextBox>().Single(c=>c.AccessibleName=="Run progress and validation evidence");Check(output.Text.Contains("Nothing executed"),"UI validation failed");
  ((Button)controls.Single(c=>c.Text=="Test draft")).PerformClick();await Task.Delay(1300);Check(CaptureApi.Json().Serialize(api.Automations.List()).Contains("completed"),"Draft run did not complete");Check(!api.InputEnabled,"UI armed Hands");
  ((Button)controls.Single(c=>c.Text=="Validate")).PerformClick();
  var external=FlowJson.Obj(CaptureApi.Json().DeserializeObject("{\"name\":\"ui.external\",\"steps\":[{\"action\":\"wait\",\"duration\":1}]}"));
  api.Automations.Functions(new Dictionary<string,object>{{"action","save"},{"definition",external},{"expected_revision",0}});
  await Task.Delay(1200);
  Check(output.Text.Contains("Nothing executed"),"Run refresh overwrote validation output.");
  Check(controls.OfType<ListBox>().Any(list=>list.Items.Contains("ui.external")),"Function saved through API did not reach the library list.");
  var history=controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="Automation run history");
  history.SelectedIndex=-1;
  history.SelectedIndex=0;
  Check(output.Text.Contains("completed"),"Selecting a run did not show its current state.");
  var map=FlowJson.Obj(FlowJson.Copy(FlowJson.Obj(FlowJson.Copy(ToolkitLibrary.Templates()))["map"]));map["name"]="ui.map";var toolkit=new ToolkitLibrary(api.Automations.Library);
  Action<int,string> saveMap=(revision,title)=>{map["description"]=title;toolkit.Request(new Dictionary<string,object>{{"action","save"},{"definition",map},{"expected_revision",revision}});};
  saveMap(0,"Original revision");saveMap(1,"Second revision");
  var page=controls.OfType<TabPage>().Single(c=>c.Text=="Environment toolkits");((TabControl)page.Parent).SelectedTab=page;await Task.Delay(250);var viewer=controls.OfType<RichTextBox>().Single(c=>c.AccessibleName=="Environment map and function contracts (read only)");Check(viewer.ReadOnly&&viewer.Visible&&viewer.Text.Contains("ui.map"),"Toolkit viewer failed");Check(!api.InputEnabled,"Toolkit viewer armed Hands");
  var mapVersions=controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="Environment map revision");
  Check((int)mapVersions.SelectedItem==2&&viewer.Text.Contains("Second revision"),"Toolkit did not open the latest revision.");
  mapVersions.SelectedItem=1;
  saveMap(2,"Third revision");
  await Task.Delay(3300);
  Check(mapVersions.Items.Contains(3)&&(int)mapVersions.SelectedItem==1&&viewer.Text.Contains("Original revision"),"Toolkit refresh replaced the selected historical revision.");
  var toolkitSearch=controls.OfType<TextBox>().Single(c=>c.AccessibleName=="Search environment toolkits");
  toolkitSearch.Text="No such fixture map";
  Check(mapVersions.Items.Count==0&&viewer.Text.Contains("No matching environment maps"),"Empty toolkit search left a stale revision selector.");
  var watcherPage=controls.OfType<TabPage>().Single(c=>c.Text=="Automation opportunities");((TabControl)watcherPage.Parent).SelectedTab=watcherPage;await Task.Delay(150);Check(controls.OfType<TextBox>().Single(c=>c.AccessibleName=="Automation opportunity evidence (read only)").ReadOnly,"Watcher UI editable");Check(!api.InputEnabled,"Watcher UI armed Hands");
  using(var image=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(args[0]);}
 }catch(Exception e){failure=e;}finally{api.ExitRequested();}};Application.Run(form);if(failure!=null)throw failure;}Console.WriteLine("PASS: Automations tab, shared editor/library, save revision, validation, async draft run, run history, no input activation.");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{try{Directory.Delete(dir,true);}catch{}}}
}
