using System.Data;
using static CSiNET8PluginExample1.GroupedConfinementReview;
using static CSiNET8PluginExample1.GroupCageOptions;
namespace CSiNET8PluginExample1;
internal sealed class GroupCageOptionsForm:Form
{
    private sealed class Inputs
    {
        public string OptionName{get;set;}="";
        public int Across{get;set;}public int Down{get;set;}public int RoundCount{get;set;}public int Cover{get;set;}public int Hoop{get;set;}
        public int End{get;set;}public int EndPitch{get;set;}public int MidPitch{get;set;}public bool FullHeight{get;set;}
    }
    private readonly Member[] members;private readonly Group group;private readonly DataTable actions;
    private readonly List<Option> choices=[];
    private readonly DataGridView grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=60};
    private readonly Button select=new(){Text="Apply selected option…",Enabled=false,AutoSize=true},export=new(){Text="Export all option schedule + basis…",Enabled=false,AutoSize=true},html=new(){Text="Export all option drawings HTML…",Enabled=false,AutoSize=true};
    private Comparison? comparison;
    internal Member[]? Accepted{get;private set;}
    internal GroupCageOptionsForm(Member[] members,Group group,DataTable actions)
    {
        this.members=members;this.group=group;this.actions=actions.Copy();
        string names=string.Join(", ",group.Members.Select(m=>m.Id));Text="Reviewed exact group cage options: "+group.Id;Size=new(1350,680);MinimumSize=new(900,500);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Padding=new(8),AutoSize=true};
        void B(string label,System.Action action){var b=new Button{Text=label,AutoSize=true};b.Click+=(_,_)=>{try{action();}catch(Exception ex){status.Text=ex.Message;}};bar.Controls.Add(b);}
        B("Add reviewed option…",AddOption);
        B("Remove selected option",()=>{if(grid.CurrentRow?.Cells[0].Value is not string name||name=="BASELINE")return;choices.RemoveAll(o=>o.Name==name);RefreshOptions();});
        bar.Controls.AddRange([select,export,html]);select.Click+=(_,_)=>{try{if(comparison==null||grid.CurrentRow?.Cells[0].Value is not string name||name=="BASELINE")throw new InvalidDataException("Select a reviewed option row, not baseline.");var o=comparison.Options.Single(x=>x.Option.Name==name).Option;
            if(MessageBox.Show(this,"Apply only "+name+" to "+names+"? All individual cuts cleared. Original actions retained and must be independently re-reviewed.","Confirm selected geometry",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
            Accepted=ApplyCommonCage(members,group.Members.Select(m=>m.Id).ToArray(),group.Signature,o.Geometry,o.Bars,o.Settings,o.Name+" | "+o.Settings.Source,true);
            DialogResult=DialogResult.OK;Close();
        }catch(Exception ex){status.Text=ex.Message;}};
        export.Click+=(_,_)=>{if(comparison!=null)ScheduleExport.Save(this,comparison.Summary,comparison.Basis);};
        html.Click+=(_,_)=>{if(comparison==null)return;using var d=new SaveFileDialog{Filter="Printable HTML|*.html",FileName="common-cage-options.html"};if(d.ShowDialog(this)!=DialogResult.OK)return;try{if(!Path.GetExtension(d.FileName).Equals(".html",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use .html extension.");File.WriteAllText(d.FileName,comparison.Html);}catch(Exception ex){status.Text=ex.Message;}};
        Controls.AddRange([grid,bar,status]);status.Text="Same exact group: "+names+". Add independently reviewed alternatives; original group unchanged until explicit selection. All tie arrangements are schematic; code restraint and fabrication NOT CHECKED.";
    }
    private void RefreshOptions()
    {
        comparison=null;grid.DataSource=null;select.Enabled=export.Enabled=html.Enabled=false;
        if(choices.Count==0)return;
        comparison=Build(members,group,choices.ToArray(),actions);grid.DataSource=comparison.Summary;select.Enabled=export.Enabled=html.Enabled=true;
        status.Text=choices.Count+" reviewed alternate geometric options plus unchanged baseline; no automatic selection or approved capacity.";
    }
    private void AddOption()
    {
        if(choices.Count>=12)throw new InvalidDataException("Maximum twelve independent options.");
        var member=group.Members[0];var old=member.Cage.Geometry;
        var choice=new Inputs{Across=old.Across,Down=old.Down,RoundCount=old.RoundCount,Cover=old.HoopCover,Hoop=old.Hoop,End=old.End,EndPitch=old.EndPitch,MidPitch=old.MidPitch,FullHeight=old.FullHeight};
        using var options=new Form{Text="New independent cage option",Size=new(650,600),StartPosition=FormStartPosition.CenterParent};
        var properties=new PropertyGrid{Dock=DockStyle.Fill,SelectedObject=choice};var accept=new Button{Text="Open graphical cage / tie editor",Dock=DockStyle.Bottom,DialogResult=DialogResult.OK};
        options.Controls.AddRange([properties,new Label{Dock=DockStyle.Top,Height=60,Text="Define candidate geometry only, then review actual mixed bars and schematic tie mode/diameter. Individual cut lengths may not be transferred."},accept]);options.AcceptButton=accept;
        if(options.ShowDialog(this)!=DialogResult.OK)return;
        if(string.IsNullOrWhiteSpace(choice.OptionName)||choices.Any(o=>o.Name.Equals(choice.OptionName,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Use a new explicit option name.");
        var proposed=old with{Across=choice.Across,Down=choice.Down,RoundCount=choice.RoundCount,HoopCover=choice.Cover,Hoop=choice.Hoop,End=choice.End,EndPitch=choice.EndPitch,MidPitch=choice.MidPitch,FullHeight=choice.FullHeight};
        int count=MixedPerimeterReview.Count(proposed);if(count is <3 or >200)throw new InvalidDataException("Invalid proposed cage bar count.");
        int[] bars=count==member.Cage.Points.Length?member.Cage.Points.Select(p=>p.D).ToArray():Enumerable.Repeat(member.Cage.Points[0].D,count).ToArray();
        using var d=new MixedPerimeterForm(proposed,bars,"","Review candidate (no cuts)");
        if(d.ShowDialog(this)!=DialogResult.OK||d.AcceptedResult==null||d.AcceptedSettings==null||d.AcceptedDiameters==null)return;
        var option=new Option(choice.OptionName,proposed,d.AcceptedDiameters,d.AcceptedSettings);
        _=Build(members,group,[..choices,option],actions);choices.Add(option);RefreshOptions();
    }
}
