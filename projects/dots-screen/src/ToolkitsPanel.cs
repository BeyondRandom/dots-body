using System;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
namespace DotsScreen {
 public sealed class ToolkitsPanel:Panel {
  readonly CaptureApi api;readonly ListBox maps=new ListBox();readonly ComboBox versions=new ComboBox();readonly RichTextBox details=new RichTextBox();readonly TextBox search=new TextBox();readonly Timer refresh=new Timer();
  string current,lastRoot;
  long lastGeneration=-1;
  bool loading;
  public ToolkitsPanel(CaptureApi owner){api=owner;Dock=DockStyle.Fill;BackColor=Palette.Back;Padding=new Padding(12);
   var split=new SplitContainer{Dock=DockStyle.Fill,Size=new Size(1000,600),FixedPanel=FixedPanel.Panel1,SplitterDistance=280};var left=new Panel{Dock=DockStyle.Fill};
   search.Dock=DockStyle.Top;search.BackColor=Palette.Raised;search.ForeColor=Palette.Text;search.AccessibleName="Search environment toolkits";search.TextChanged+=delegate{Reload(force:true);};
   maps.Dock=DockStyle.Fill;maps.BackColor=Palette.Panel;maps.ForeColor=Palette.Text;maps.BorderStyle=BorderStyle.None;maps.AccessibleName="Saved environment maps";maps.SelectedIndexChanged+=delegate{if(!loading&&maps.SelectedItem!=null){current=(string)maps.SelectedItem;LoadVersions();}};
   versions.Dock=DockStyle.Bottom;versions.DropDownStyle=ComboBoxStyle.DropDownList;versions.AccessibleName="Environment map revision";versions.SelectedIndexChanged+=delegate{if(!loading&&current!=null&&versions.SelectedItem!=null)ShowRevision((int)versions.SelectedItem);};left.Controls.Add(maps);left.Controls.Add(search);left.Controls.Add(versions);split.Panel1.Controls.Add(left);
   details.Dock=DockStyle.Fill;details.ReadOnly=true;details.BackColor=Palette.Panel;details.ForeColor=Palette.Text;details.BorderStyle=BorderStyle.None;details.Font=new Font("Consolas",10);details.DetectUrls=false;details.AccessibleName="Environment map and function contracts (read only)";details.Text="Workers build task-relevant maps through body_toolkit. Search existing maps before exploring. Saved maps describe assumptions; they do not prove the current screen state.";split.Panel2.Controls.Add(details);Controls.Add(split);
   refresh.Interval=1000;refresh.Tick+=delegate{if(Visible)Reload();};refresh.Start();VisibleChanged+=delegate{if(Visible)Reload();};
  }
  void Reload(bool force=false){
   try{
    var library=api.Automations.Library;
    string root=library.Root;
    long generation=library.ToolkitGeneration;
    bool sameRoot=String.Equals(root,lastRoot,StringComparison.OrdinalIgnoreCase);
    if(!force&&sameRoot&&generation==lastGeneration)return;
    var result=FlowJson.Obj(FlowJson.Copy(new ToolkitLibrary(library).Request(new Dictionary<string,object>{{"action","list"},{"query",search.Text},{"limit",100}})));
    string selected=sameRoot?current:null;
    int? historical=sameRoot&&versions.SelectedIndex>0?(int?)versions.SelectedItem:null;
    loading=true;
    maps.Items.Clear();
    foreach(object row in FlowJson.Array(result["toolkits"]))maps.Items.Add(FlowJson.Str(FlowJson.Obj(row),"name"));
    if(selected!=null&&maps.Items.Contains(selected))maps.SelectedItem=selected;
    else if(maps.Items.Count>0)maps.SelectedIndex=0;
    current=maps.SelectedItem as string;
    if(current==null){
     versions.Items.Clear();
     details.Text="No matching environment maps. A worker can create one through body_toolkit.";
    }else LoadVersions(current==selected?historical:null);
    lastRoot=root;lastGeneration=generation;
   }catch(Exception e){details.Text=e.GetBaseException().Message;}
   finally{loading=false;}
  }
  Dictionary<string,object> ReadRevision(int revision){
   var request=new Dictionary<string,object>{{"action","get"},{"name",current},{"revision",revision},{"limit",100}};
   return FlowJson.Obj(FlowJson.Copy(new ToolkitLibrary(api.Automations.Library).Request(request)));
  }
  void LoadVersions(int? historical=null){
   bool priorLoading=loading;
   try{
    var row=ReadRevision(0);
    var available=FlowJson.Array(row["versions"]).Cast<object>().Select(Convert.ToInt32).ToList();
    int selected=available[0];
    if(historical.HasValue){
     try{
      row=ReadRevision(historical.Value);
      selected=historical.Value;
      if(!available.Contains(selected))available.Add(selected);
     }catch(ArgumentException){ }
    }
    loading=true;
    versions.Items.Clear();
    versions.Items.AddRange(available.Cast<object>().ToArray());
    versions.SelectedItem=selected;
    details.Text=AutomationsPanel.Pretty(row);
   }catch(Exception e){details.Text=e.GetBaseException().Message;}
   finally{loading=priorLoading;}
  }
  void ShowRevision(int revision){try{details.Text=AutomationsPanel.Pretty(ReadRevision(revision));}catch(Exception e){details.Text=e.GetBaseException().Message;}}
  protected override void Dispose(bool disposing){if(disposing){refresh.Stop();refresh.Dispose();}base.Dispose(disposing);}
 }
}
