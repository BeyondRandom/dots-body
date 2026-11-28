using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
namespace DotsScreen {
 public sealed class AutomationsPanel:Panel {
  readonly CaptureApi api;readonly ListBox names=new ListBox();readonly ComboBox revisions=new ComboBox(),runs=new ComboBox(),programType=new ComboBox();readonly RichTextBox editor=new RichTextBox(),output=new RichTextBox();readonly TextBox parameters=new TextBox(),search=new TextBox();readonly Label status=new Label();readonly Timer refresh=new Timer();
  int expected;
  string loadedName,runId,lastList,lastLibraryRoot,displayedRunState;
  long lastLibraryGeneration=-1;
  bool loading,syncingRuns,showRunOutput;
  AutomationWorkspace.RunChoice[] runChoices=new AutomationWorkspace.RunChoice[0];
  public AutomationsPanel(CaptureApi owner){api=owner;Dock=DockStyle.Fill;BackColor=Palette.Back;Padding=new Padding(20);
   var title=WorkspaceStyle.Heading("Automations");
   var subtitle=new Label{Text="Reusable desktop + Dots Net functions  ·  immutable revisions  ·  observed checkpoints",ForeColor=Palette.Muted,Dock=DockStyle.Top,Height=30};
   var split=new SplitContainer{Dock=DockStyle.Fill,Size=new Size(1200,800),SplitterDistance=260,BackColor=Palette.Line,Panel1MinSize=180,Panel2MinSize=400};
   var left=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,BackColor=Palette.Panel,Padding=new Padding(12)};left.RowStyles.Add(new RowStyle(SizeType.Absolute,34));left.RowStyles.Add(new RowStyle(SizeType.Absolute,34));left.RowStyles.Add(new RowStyle(SizeType.Percent,100));left.RowStyles.Add(new RowStyle(SizeType.Absolute,36));left.RowStyles.Add(new RowStyle(SizeType.Absolute,84));left.RowStyles.Add(new RowStyle(SizeType.Absolute,60));
   search.Dock=DockStyle.Fill;search.BackColor=Palette.Raised;search.ForeColor=Palette.Text;search.AccessibleName="Search saved functions";search.TextChanged+=delegate{ReloadLibrary();};
   programType.Dock=DockStyle.Fill;programType.BackColor=Palette.Raised;programType.ForeColor=Palette.Text;
   programType.AccessibleName="Recipe program type";programType.DropDownStyle=ComboBoxStyle.DropDownList;
   programType.Items.AddRange(new object[]{"All program types","Native system","Desktop apps","Browser apps","Uncategorized"});
   programType.SelectedIndex=0;programType.SelectedIndexChanged+=delegate{ReloadLibrary();};
   names.Dock=DockStyle.Fill;names.BackColor=Palette.Panel;names.ForeColor=Palette.Text;names.BorderStyle=BorderStyle.None;names.Font=new Font("Segoe UI",11);names.SelectedIndexChanged+=delegate{if(!loading&&names.SelectedItem!=null)LoadFunction((string)names.SelectedItem,0);};
   revisions.Dock=DockStyle.Fill;revisions.DropDownStyle=ComboBoxStyle.DropDownList;revisions.AccessibleName="Function revision";
   var versionButtons=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true};Add(versionButtons,"Load version",()=>{if(loadedName!=null&&revisions.SelectedItem!=null)LoadFunction(loadedName,(int)revisions.SelectedItem);},110);Add(versionButtons,"Compare",Compare,110);Add(versionButtons,"Rollback",()=>{if(loadedName==null||revisions.SelectedItem==null)return;RunUI(()=>{api.Automations.Functions(new Dictionary<string,object>{{"action","rollback"},{"name",loadedName},{"revision",(int)revisions.SelectedItem},{"expected_revision",expected}});LoadFunction(loadedName,0);ReloadLibrary();});},110);Add(versionButtons,"Refresh",ReloadLibrary,110);
   var runChooser=new Panel{Dock=DockStyle.Fill};runs.Dock=DockStyle.Top;runs.DropDownStyle=ComboBoxStyle.DropDownList;runs.AccessibleName="Automation run history";
   runs.SelectedIndexChanged+=delegate{
    if(syncingRuns)return;
    var item=runs.SelectedItem as AutomationWorkspace.RunChoice;
    if(item==null)return;
    runId=item.Id;showRunOutput=true;
    RunUI(()=>ShowRun(item.State));
   };
   runChooser.Controls.Add(new Label{Text="Run history · select to inspect",Dock=DockStyle.Bottom,Height=24,ForeColor=Palette.Muted});runChooser.Controls.Add(runs);
   left.Controls.Add(search);left.Controls.Add(programType);left.Controls.Add(names);left.Controls.Add(revisions);left.Controls.Add(versionButtons);left.Controls.Add(runChooser);split.Panel1.Controls.Add(left);
   var right=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,BackColor=Palette.Back,Padding=new Padding(16,0,0,0)};right.RowStyles.Add(new RowStyle(SizeType.Absolute,82));right.RowStyles.Add(new RowStyle(SizeType.Percent,65));right.RowStyles.Add(new RowStyle(SizeType.Absolute,24));right.RowStyles.Add(new RowStyle(SizeType.Absolute,56));right.RowStyles.Add(new RowStyle(SizeType.Percent,35));right.RowStyles.Add(new RowStyle(SizeType.Absolute,40));
   var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true};Add(buttons,"New",NewFunction,76);Add(buttons,"Save revision",Save,126);Add(buttons,"Validate",ValidateDefinition,100);Add(buttons,"Test draft",Test,100);Add(buttons,"Cancel run",Cancel,110);Add(buttons,"Export",Export,84);Add(buttons,"Import",Import,84);
   foreach(var box in new[]{editor,output}){box.Dock=DockStyle.Fill;box.BackColor=Palette.Panel;box.ForeColor=Palette.Text;box.Font=new Font("Consolas",10);box.BorderStyle=BorderStyle.None;box.WordWrap=false;box.DetectUrls=false;}editor.AccessibleName="Function JSON editor";editor.AcceptsTab=true;output.ReadOnly=true;output.AccessibleName="Run progress and validation evidence";
   parameters.Dock=DockStyle.Fill;parameters.Multiline=true;parameters.Font=new Font("Consolas",10);parameters.BackColor=Palette.Raised;parameters.ForeColor=Palette.Text;parameters.Text="{}";parameters.AccessibleName="Test function arguments JSON";
   status.Dock=DockStyle.Fill;status.ForeColor=Palette.Muted;status.Text="Choose a function or create a draft. Running never enables Hands automatically.";
   right.Controls.Add(buttons);right.Controls.Add(editor);right.Controls.Add(new Label{Text="Test arguments (JSON object)",ForeColor=Palette.Muted,Dock=DockStyle.Fill});right.Controls.Add(parameters);right.Controls.Add(output);right.Controls.Add(status);split.Panel2.Controls.Add(right);
   var tabs=new WorkspaceTabs{Dock=DockStyle.Fill};var functionsPage=new TabPage("Functions & runs"){BackColor=Palette.Back};functionsPage.Controls.Add(split);var toolkitPage=new TabPage("Environment toolkits"){BackColor=Palette.Back};toolkitPage.Controls.Add(new ToolkitsPanel(api));tabs.TabPages.Add(functionsPage);tabs.TabPages.Add(toolkitPage);var opportunitiesPage=new TabPage("Automation opportunities"){BackColor=Palette.Back};opportunitiesPage.Controls.Add(new OpportunitiesPanel(api));tabs.TabPages.Add(opportunitiesPage);Controls.Add(tabs);Controls.Add(subtitle);Controls.Add(title);
   refresh.Interval=1000;
   refresh.Tick+=delegate{if(Visible)RefreshWorkspace();};
   VisibleChanged+=delegate{if(Visible)RefreshWorkspace();};
   refresh.Start();NewFunction();
  }
  void Add(FlowLayoutPanel host,string label,Action click,int width){var b=new ActionButton{Text=label,Width=width};b.Click+=delegate{click();};host.Controls.Add(b);}
  void RefreshWorkspace(){RunUI(()=>{
   var library=api.Automations.Library;
   if(library.RevisionGeneration!=lastLibraryGeneration||library.Root!=lastLibraryRoot)ReloadLibrary();
   var choices=api.Automations.RunChoices();
   if(choices.Length!=runChoices.Length||choices.Where((choice,index)=>{
    var previous=runChoices[index];return previous.Id!=choice.Id||previous.State!=choice.State||previous.Name!=choice.Name;
   }).Any()){
    syncingRuns=true;runs.BeginUpdate();
    try{
     runs.Items.Clear();runs.Items.AddRange(choices);
     runs.SelectedItem=choices.FirstOrDefault(choice=>choice.Id==runId);
     runChoices=choices;
    }finally{runs.EndUpdate();syncingRuns=false;}
   }
   var selected=choices.FirstOrDefault(choice=>choice.Id==runId);
   if(showRunOutput&&selected!=null&&(selected.State!=displayedRunState||selected.State=="running"||selected.State=="waiting"))ShowRun(selected.State);
  });}
  void ShowRun(string state){
   output.Text=Pretty(api.Automations.Request(new Dictionary<string,object>{{"action","status"},{"run_id",runId}}));
   displayedRunState=state;
  }
  void RunUI(Action run){try{run();}catch(Exception error){showRunOutput=false;status.Text=error.GetBaseException().Message;output.Text=error.ToString();}}
  Dictionary<string,object> Definition(){return CaptureApi.Json().Deserialize<Dictionary<string,object>>(editor.Text);}
  void NewFunction(){showRunOutput=false;loadedName=null;expected=0;revisions.Items.Clear();editor.Text=Pretty(new{name="my.function",description="Describe the task and its required visible state",steps=new object[]{new{action="checkpoint",message="Inspect a fresh image"},new{action="wait",duration=250,unit="ms"}}});parameters.Text="{}";status.Text="New draft · saved functions survive app updates.";}
  void ReloadLibrary(){RunUI(()=>{var library=api.Automations.Library;long generation=library.RevisionGeneration;string root=library.Root;var items=FlowJson.Array(FlowJson.Copy(library.List(search.Text,programType:new[]{"","native_system","desktop_app","browser_app","uncategorized"}[programType.SelectedIndex])));lastLibraryGeneration=generation;lastLibraryRoot=root;string json=CaptureApi.Json().Serialize(items);if(json==lastList)return;lastList=json;loading=true;try{var selected=names.SelectedItem;names.Items.Clear();foreach(object row in items)names.Items.Add((string)FlowJson.Obj(row)["name"]);if(selected!=null&&names.Items.Contains(selected))names.SelectedItem=selected;}finally{loading=false;}});}
  void LoadFunction(string name,int revision){RunUI(()=>{var library=api.Automations.Library;var row=library.GetDefinitionRevision(name,revision);var latest=revision==0?row:library.GetDefinitionRevision(name);expected=Convert.ToInt32(latest["revision"]);loadedName=name;editor.Text=Pretty(row["definition"]);revisions.Items.Clear();foreach(object v in FlowJson.Array(FlowJson.Copy(library.Versions(name))))revisions.Items.Add(Convert.ToInt32(FlowJson.Obj(v)["revision"]));revisions.SelectedItem=Convert.ToInt32(row["revision"]);status.Text=FlowJson.Str(row,"origin","saved")=="packaged"?"Packaged recipe · change its name to save a copy.":"Loaded "+name+" revision "+row["revision"]+" · latest "+expected+". Save creates a new revision.";});}
  void Save(){RunUI(()=>{var d=Definition();string name=FlowJson.Str(d,"name");api.Automations.Library.Save(d,name==loadedName?expected:0,"Edited in Automations");LoadFunction(name,0);lastList=null;ReloadLibrary();});}
  void ValidateDefinition(){RunUI(()=>{showRunOutput=false;var request=new Dictionary<string,object>{{"action","validate"},{"definition",Definition()},{"arguments",CaptureApi.Json().Deserialize<Dictionary<string,object>>(parameters.Text)}};output.Text=Pretty(api.Automations.Request(request));status.Text="Validated without executing input.";});}
  void Test(){RunUI(()=>{var result=FlowJson.Obj(FlowJson.Copy(api.Automations.Request(new Dictionary<string,object>{{"action","start"},{"definition",Definition()},{"arguments",CaptureApi.Json().Deserialize<Dictionary<string,object>>(parameters.Text)}})));runId=(string)FlowJson.Obj(result["run"])["run_id"];showRunOutput=true;displayedRunState=null;output.Text=Pretty(result);status.Text="Run "+runId+" · checkpoints need the worker's observation/resume through MCP.";});}
  void Cancel(){RunUI(()=>{if(runId!=null){showRunOutput=true;displayedRunState=null;output.Text=Pretty(api.Automations.Request(new Dictionary<string,object>{{"action","cancel"},{"run_id",runId}}));}});}
  void Compare(){RunUI(()=>{if(loadedName==null)return;showRunOutput=false;var latest=api.Automations.Library.GetDefinitionRevision(loadedName);output.Text="LATEST REVISION "+latest["revision"]+"\n"+Pretty(latest["definition"])+"\n\nEDITOR DRAFT\n"+editor.Text;status.Text="Comparison does not modify either version.";});}
  void Export(){RunUI(()=>{var definition=Definition();FlowCompiler.CheckDefinition(definition);using(var dialog=new SaveFileDialog{Filter="Function JSON|*.json",FileName=FlowJson.Str(definition,"name")+".json"})if(dialog.ShowDialog(this)==DialogResult.OK)File.WriteAllText(dialog.FileName,Pretty(definition),new UTF8Encoding(false));});}
  void Import(){RunUI(()=>{using(var dialog=new OpenFileDialog{Filter="Function JSON|*.json"})if(dialog.ShowDialog(this)==DialogResult.OK){if(new FileInfo(dialog.FileName).Length>65536)throw new ArgumentException("Definition limit64KiB.");var d=CaptureApi.Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(dialog.FileName));FlowCompiler.CheckDefinition(d);editor.Text=Pretty(d);loadedName=null;expected=0;status.Text="Imported draft; validate and save to create a revision.";}});}
  public void InsertTarget(int x,int y,string frameId){RunUI(()=>{var d=Definition();var steps=new ArrayList(FlowJson.Array(d["steps"]));steps.Add(new{action="pointer",arguments=new{action="click",x=x,y=y}});d["steps"]=steps;editor.Text=Pretty(d);status.Text="Inserted desktop "+x+", "+y+" from frame "+frameId+". Historical coordinates require fresh observation before reuse.";});}
  public static string Pretty(object value){string json=CaptureApi.Json().Serialize(value);var b=new StringBuilder();bool quoted=false,escaped=false;int indent=0;foreach(char c in json){if(quoted){b.Append(c);if(escaped)escaped=false;else if(c=='\\')escaped=true;else if(c=='\"')quoted=false;continue;}if(c=='\"'){quoted=true;b.Append(c);}else if(c=='{'||c=='['){b.Append(c);indent++;b.AppendLine();b.Append(' ',indent*2);}else if(c=='}'||c==']'){indent--;b.AppendLine();b.Append(' ',indent*2);b.Append(c);}else if(c==','){b.Append(c);b.AppendLine();b.Append(' ',indent*2);}else if(c==':')b.Append(": ");else b.Append(c);}return b.ToString();}
  protected override void Dispose(bool disposing){if(disposing){refresh.Stop();refresh.Dispose();}base.Dispose(disposing);}
 }
}
