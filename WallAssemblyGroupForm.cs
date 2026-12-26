using System.Data;
using System.Globalization;
using static CSiNET8PluginExample1.WallAssemblyGroupReview;
namespace CSiNET8PluginExample1;
internal sealed class WallAssemblyGroupForm:Form
{
    private readonly List<WallMember> members=[];
    private readonly TextBox story=new(){Width=100},material=new(){Width=130},axes=new(){Width=180},basis=new(){Width=220};
    private readonly TextBox keys=new(){Dock=DockStyle.Fill,Multiline=true,WordWrap=false,AcceptsTab=true,ScrollBars=ScrollBars.Both},actions=new(){Dock=DockStyle.Fill,Multiline=true,WordWrap=false,AcceptsTab=true,ScrollBars=ScrollBars.Both};
    private readonly ListBox roster=new(){Dock=DockStyle.Left,Width=260,HorizontalScrollbar=true};
    private readonly CheckBox review=new(){Text="Reviewed exact members, source, axes and all supplied concurrent action rows",AutoSize=true};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=55};
    private readonly DataGridView register=Grid(),envelope=Grid(),quantity=Grid();
    private readonly Button save=new(){Text="Export whole-wall grouped XLSX/DXF/SVG ZIP…",AutoSize=true,Enabled=false},report=new(){Text="Register + basis to report…",AutoSize=true,Enabled=false};
    private Result? result;
    private GroupedActionImport.Capture? imported;
    private GroupedActionImport.Target[] Targets()=>members.Select(m=>new GroupedActionImport.Target(m.Id,m.Story,"WallPier",m.Wall.Geometry.Length,m.Wall.Geometry.Thickness,Signature(m))).ToArray();
    private static DataGridView Grid()=>new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    internal WallAssemblyGroupForm(ETABSv1.cSapModel? model=null)
    {
        Text="Reviewed whole-wall assembly grouping (two distinct boundary cages + web)";Size=new(1320,780);MinimumSize=new(900,600);
        var tabs=new TabControl{Dock=DockStyle.Fill};
        tabs.TabPages.Add(new TabPage("Expected action keys TSV"){Controls={keys,new Label{Dock=DockStyle.Top,Height=48,Text="Three nonempty tab-separated fields: case | step | station. Exact common expected roster required. Blank both action tabs for geometry-only."}}});
        tabs.TabPages.Add(new TabPage("Original full-wall action TSV"){Controls={actions,new Label{Dock=DockStyle.Top,Height=48,Text="Eleven tab-separated fields: member ID | case | step | station | P | V2 | V3 | T | M2 | M3 | source. kN/kNm, original local signs. No automatic code design."}}});
        tabs.TabPages.Add(new TabPage("Exact whole-wall groups"){Controls={register}});tabs.TabPages.Add(new TabPage("Original signed governing vectors"){Controls={envelope}});tabs.TabPages.Add(new TabPage("Individual quantities and group subtotal"){Controls={quantity}});
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(6)};
        void Field(string name,TextBox box){bar.Controls.Add(new Label{Text=name,AutoSize=true});bar.Controls.Add(box);}
        void Btn(string name,Action act){var b=new Button{Text=name,AutoSize=true};b.Click+=(_,_)=>{try{act();}catch(Exception ex){status.Text=ex.Message;}};bar.Controls.Add(b);}
        Field("New member story",story);Field("Materials/grades",material);Field("Reviewed local axes",axes);Btn("Review and add full wall…",Add);Btn("Remove selected",()=>{if(roster.SelectedIndex<0)return;members.RemoveAt(roster.SelectedIndex);DropImportedSnapshot();RefreshRoster();Clear();});
        if(model!=null)Btn("Import verified native whole-pier actions…",()=>{
            using var d=new GroupedActionImportForm(model,Targets());
            if(d.ShowDialog(this)!=DialogResult.OK||d.Accepted==null)return;
            imported=d.Accepted;keys.ReadOnly=actions.ReadOnly=true;keys.Text=GroupedActionImport.KeysTsv(d.Accepted);actions.Text=GroupedActionImport.ActionsTsv(d.Accepted);
            basis.Text="Reviewed native whole-pier source snapshot "+d.Accepted.Digest+"; actual assembly mapping reviewed separately.";
            status.Text="Original local whole-pier snapshot locked against edits. Review geometry/axes and build groups; capacity is separate.";
        });
        Btn("Clear imported / manual action rows",()=>{imported=null;keys.ReadOnly=actions.ReadOnly=false;keys.Clear();actions.Clear();basis.Clear();Clear();});
        Field("Overall source/review basis",basis);bar.Controls.Add(review);Btn("Build exact whole-wall groups",BuildGroups);bar.Controls.AddRange([save,report]);
        save.Click+=(_,_)=>Save();report.Click+=(_,_)=>{if(result!=null)ScheduleExport.Save(this,result.Register,result.Basis);};
        foreach(var t in new[]{basis,keys,actions})t.TextChanged+=(_,_)=>Clear();review.CheckedChanged+=(_,_)=>{if(!review.Checked)Clear(false);};
        Controls.AddRange([tabs,roster,bar,status]);status.Text="Review each entire wall independently. Matching wall dimensions alone do not establish compatibility; both cages and actual web must match.";
    }
    private void Clear(bool uncheck=true){if(uncheck)review.Checked=false;result=null;register.DataSource=envelope.DataSource=quantity.DataSource=null;save.Enabled=report.Enabled=false;}
    private void DropImportedSnapshot(){if(!actions.ReadOnly)return;imported=null;keys.ReadOnly=actions.ReadOnly=false;keys.Clear();actions.Clear();basis.Clear();}
    private void RefreshRoster(){roster.Items.Clear();foreach(var m in members)roster.Items.Add(m.Id+" | "+m.Story+" | "+m.Wall.Geometry.Length+" × "+m.Wall.Geometry.Thickness);}
    private void Add()
    {
        if(new[]{story.Text,material.Text,axes.Text}.Any(string.IsNullOrWhiteSpace))throw new InvalidDataException("Member story, materials/grades and actual axes required.");
        using var d=new WallWebForm(true);if(d.ShowDialog(this)!=DialogResult.OK||d.AcceptedResult==null)return;
        var w=d.AcceptedResult;if(members.Any(x=>x.Id.Equals(w.Geometry.Mark,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Duplicate wall mark; remove prior capture before replacing.");
        members.Add(new(w.Geometry.Mark,story.Text,material.Text,axes.Text,w.Inputs.Source,w));DropImportedSnapshot();RefreshRoster();Clear();
        status.Text=members.Count+" independently reviewed full-wall captures. Add further assemblies or build exact groups.";
    }
    private void BuildGroups()
    {
        Clear(false);if(imported!=null)GroupedActionImport.ValidateGroupAxes(Targets(),imported.Source.Entities);
        string[][] Rows(string text,int n){var lines=text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Select(l=>l.Split('\t').Select(v=>v.Trim()).ToArray()).ToArray();if(lines.Any(l=>l.Length!=n||l.Any(string.IsNullOrWhiteSpace)))throw new InvalidDataException("Invalid exact TSV roster.");return lines;}
        double N(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out var v)&&double.IsFinite(v)?v:throw new InvalidDataException("Use finite invariant numeric actions.");
        var expected=Rows(keys.Text,3).Select(a=>new GroupedConfinementReview.Key(a[0],a[1],a[2])).ToArray();
        var rows=Rows(actions.Text,11).Select(a=>new GroupedConfinementReview.Action(a[0],new(a[1],a[2],a[3]),N(a[4]),N(a[5]),N(a[6]),N(a[7]),N(a[8]),N(a[9]),a[10])).ToArray();
        result=Build(members.ToArray(),expected,rows,basis.Text,review.Checked);
        register.DataSource=result.Register;envelope.DataSource=result.Envelope;quantity.DataSource=result.Quantities;save.Enabled=report.Enabled=true;
        status.Text=$"{members.Count} reviewed full walls in {result.Groups.Length} exact compatible groups; {rows.Length} original action rows. Design/fabrication NOT CHECKED.";
    }
    private void Save()
    {
        if(result==null)return;using var d=new SaveFileDialog{Filter="Whole wall grouped ZIP|*.zip",FileName="reviewed-wall-assembly-groups.zip"};if(d.ShowDialog(this)!=DialogResult.OK)return;
        string temp=Path.Combine(Path.GetDirectoryName(d.FileName)!,Path.GetRandomFileName());
        try{if(!Path.GetExtension(d.FileName).Equals(".zip",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use .zip extension.");using(var f=File.Create(temp))Package(f,result);File.Move(temp,d.FileName,true);}
        catch(Exception e){status.Text=e.Message;}finally{File.Delete(temp);}
    }
}
