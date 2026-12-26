using System.ComponentModel;
using System.Text.Json;
using System.Data;
using System.Globalization;
using static CSiNET8PluginExample1.GroupedConfinementReview;
namespace CSiNET8PluginExample1;
internal sealed class GroupedConfinementForm:Form
{
    private sealed class Inputs
    {
        [Category("Member identity")]public string MemberId{get;set;}="";
        [Category("Member identity")]public string Story{get;set;}="";
        [Category("Member identity")]public string ActualSourceRevision{get;set;}="";
        [Category("Member identity")]public string MaterialsAndGrades{get;set;}="";
        [Category("Member identity")]public string ReviewedLocalAxes{get;set;}="";
        [Category("Cage geometry"),Description("Column, CircularColumn, or WallBoundary")]public string Kind{get;set;}="Column";
        [Category("Cage geometry")]public double WidthMm{get;set;}=500;
        [Category("Cage geometry")]public double DepthMm{get;set;}=500;
        [Category("Cage geometry")]public int Across{get;set;}=4;
        [Category("Cage geometry")]public int Down{get;set;}=4;
        [Category("Cage geometry")]public int CircularBarCount{get;set;}=12;
        [Category("Cage geometry")]public int InitialDiaMm{get;set;}=20;
        [Category("Cage geometry")]public int CoverMm{get;set;}=40;
        [Category("Cage geometry")]public int HoopDiaMm{get;set;}=10;
        [Category("Cage geometry")]public int HeightMm{get;set;}=3000;
        [Category("Cage geometry")]public int EndZoneMm{get;set;}=600;
        [Category("Cage geometry")]public int EndPitchMm{get;set;}=100;
        [Category("Cage geometry")]public int MidPitchMm{get;set;}=150;
        [Category("Cage geometry")]public bool FullHeight{get;set;}
    }
    private readonly Inputs input=new();
    private readonly List<Member> members=[];
    private readonly PropertyGrid editor=new(){Dock=DockStyle.Fill,ToolbarVisible=false};
    private readonly CheckedListBox list=new(){CheckOnClick=true,Dock=DockStyle.Fill,HorizontalScrollbar=true};
    private readonly TextBox expected=new(){Dock=DockStyle.Fill,Multiline=true,WordWrap=false,ScrollBars=ScrollBars.Both,AcceptsTab=true},rows=new(){Dock=DockStyle.Fill,Multiline=true,WordWrap=false,ScrollBars=ScrollBars.Both,AcceptsTab=true};
    private readonly TextBox basis=new(){Width=330};
    private readonly CheckBox reviewed=new(){Text="I reviewed roster, material, axes and supplied case/action basis",AutoSize=true};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=54};
    private readonly Button save=new(){Text="Export grouped XLSX / DXF / SVG ZIP…",AutoSize=true,Enabled=false},report=new(){Text="Register to report…",AutoSize=true,Enabled=false};
    private readonly DataGridView register=Grid(),envelope=Grid(),quantity=Grid();
    private readonly TabControl tabs=new(){Dock=DockStyle.Fill};
    private Result? result;
    private GroupedActionImport.Capture? imported;
    private GroupedActionImport.Target[] Targets()=>members.Select(m=>new GroupedActionImport.Target(m.Id,m.Story,"Column",m.Cage.Geometry.Width,m.Cage.Geometry.Depth,Signature(m))).ToArray();
    private static DataGridView Grid()=>new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    public GroupedConfinementForm(ETABSv1.cSapModel? model=null)
    {
        Text="Grouped confinement review • exact compatible sections";Size=new(1320,800);MinimumSize=new(900,620);StartPosition=FormStartPosition.CenterParent;
        editor.SelectedObject=input;
        var left=new SplitContainer{Dock=DockStyle.Left,Width=400,Height=640,Orientation=Orientation.Horizontal,SplitterDistance=430};left.Panel1.Controls.Add(editor);left.Panel2.Controls.Add(list);
        tabs.TabPages.Add(new TabPage("Expected case/step/station TSV"){Controls={expected,new Label{Dock=DockStyle.Top,Height=45,Text="Paste exactly 3 tab-separated fields per row (no header): case, step, station. Same reviewed roster required for each member; blank both action inputs for geometry-only."}}});
        tabs.TabPages.Add(new TabPage("Original local action TSV"){Controls={rows,new Label{Dock=DockStyle.Top,Height=45,Text="11 tab-separated fields: member ID | case | step | station | P | V2 | V3 | T | M2 | M3 | source. kN/kNm, original local signs; retain every actual case/step/station row."}}});
        tabs.TabPages.Add(new TabPage("Groups"){Controls={register}});tabs.TabPages.Add(new TabPage("Signed extrema"){Controls={envelope}});tabs.TabPages.Add(new TabPage("Quantities"){Controls={quantity}});
        var tools=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(6)};
        void Btn(string title,System.Action work){var b=new Button{Text=title,AutoSize=true};b.Click+=(_,_)=>{try{work();}catch(Exception ex){status.Text=ex.Message;}};tools.Controls.Add(b);}
        Btn("Review / add member cage…",()=>Add(false));Btn("Review / add full wall…",()=>Add(true));
        Btn("Load highlighted inputs",()=>{
            if(list.SelectedIndex<0)return;
            var m=members[list.SelectedIndex];var g=m.Cage.Geometry;
            input.MemberId=m.Id;input.Story=m.Story;input.ActualSourceRevision=m.Source;input.MaterialsAndGrades=m.Material;input.ReviewedLocalAxes=m.Axes;
            input.Kind=g.Kind;input.WidthMm=g.Width;input.DepthMm=g.Depth;input.Across=g.Across;input.Down=g.Down;input.CircularBarCount=g.RoundCount;
            input.InitialDiaMm=m.Cage.Points[0].D;input.CoverMm=g.HoopCover;input.HoopDiaMm=g.Hoop;input.HeightMm=g.Height;input.EndZoneMm=g.End;
            input.EndPitchMm=g.EndPitch;input.MidPitchMm=g.MidPitch;input.FullHeight=g.FullHeight;editor.Refresh();
            status.Text=m.Wall==null?"Use Review / add member cage to edit this member.":"Use Review / add full wall to edit both boundaries and web.";
        });
        Btn("Share highlighted cage with checked members…",Share);
        Btn("Separate checked",()=>Regroup(true));Btn("Regroup checked",()=>Regroup(false));
        if(model!=null)Btn("Import verified native column actions…",()=>{
            if(members.Any(m=>m.Wall!=null||m.Cage.Geometry.Kind!="Column"))throw new InvalidDataException("Only independent rectangular columns supported in this import. Full walls, individual wall boundaries and circular columns require independent manual evidence.");
            using var d=new GroupedActionImportForm(model,Targets());
            if(d.ShowDialog(this)!=DialogResult.OK||d.Accepted==null)return;
            imported=d.Accepted;expected.ReadOnly=rows.ReadOnly=true;expected.Text=GroupedActionImport.KeysTsv(d.Accepted);rows.Text=GroupedActionImport.ActionsTsv(d.Accepted);
            basis.Text="Reviewed native source snapshot "+d.Accepted.Digest+"; verify applicability before comparing reinforcement.";
            status.Text="Native snapshot locked against manual edits. Review original actions and build groups; capacity is separate.";
        });
        if(model!=null)Btn("Read selected linear static ends…",()=>{
            if(MessageBox.Show(this,"Read all finished linear static cases selected for output and replace the action inputs? Other case types and combinations are excluded. Check native IDs and storeys.","Read only",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            var read=DetailForceForm.ReadGroup(model,members.ToArray());
            DropImportedSnapshot();Clear();expected.Text=read.Keys;rows.Text=read.Actions;basis.Text=read.Source;
            tabs.SelectedIndex=1;status.Text="Imported original end vectors. Verify case coverage, section geometry, signs and local axes before building.";
        });
        Btn("Clear imported / manual action rows",()=>{imported=null;expected.ReadOnly=rows.ReadOnly=false;expected.Clear();rows.Clear();basis.Clear();Clear();});
        Btn("Save inputs…",SaveInputs);Btn("Open inputs…",OpenInputs);
        Btn("Remove selected member",()=>{if(list.SelectedIndex<0)return;members.RemoveAt(list.SelectedIndex);DropImportedSnapshot();RefreshList();Clear();});
        tools.Controls.Add(new Label{Text="Overall reviewed source basis",AutoSize=true});tools.Controls.Add(basis);tools.Controls.Add(reviewed);
        Btn("Build exact groups",BuildGroups);Btn("Compare / select group cage options…",EditGroup);tools.Controls.AddRange([save,report]);
        save.Click+=(_,_)=>Save();report.Click+=(_,_)=>{if(result!=null)ScheduleExport.Save(this,result.Register,result.Basis);};
        basis.TextChanged+=(_,_)=>Clear();expected.TextChanged+=(_,_)=>Clear();rows.TextChanged+=(_,_)=>Clear();reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear(false);};
        Controls.AddRange([tabs,left,tools,status]);status.Text="Review each member independently; only exact matching geometry/material/axes are grouped. Trial numbers must be replaced. No code or fabrication approval.";
    }
    private void Clear(bool uncheck=true){if(uncheck)reviewed.Checked=false;result=null;register.DataSource=envelope.DataSource=quantity.DataSource=null;save.Enabled=report.Enabled=false;}
    private void DropImportedSnapshot(){if(!rows.ReadOnly)return;imported=null;expected.ReadOnly=rows.ReadOnly=false;expected.Clear();rows.Clear();basis.Clear();}
    private void RefreshList(){list.Items.Clear();foreach(var m in members)list.Items.Add(m.Id+" | "+m.Story+" | "+(m.Wall==null?m.Cage.Geometry.Kind+" | "+m.Cage.Geometry.Width+" x "+m.Cage.Geometry.Depth:"Wall | "+m.Wall.Geometry.Length+" x "+m.Wall.Geometry.Thickness)+(m.SeparateGroup==""?"":" | split "+m.SeparateGroup));}
    private int[] Checked()=>list.CheckedIndices.Cast<int>().ToArray();
    private void Regroup(bool separate)
    {
        foreach(int i in Checked())members[i]=members[i] with{SeparateGroup=separate?members[i].Id:""};
        DropImportedSnapshot();RefreshList();Clear();status.Text="Review the updated roster before rebuilding groups.";
    }
    private void Share()
    {
        int i=list.SelectedIndex;
        var ids=Checked().Where(x=>x!=i).Select(x=>members[x].Id).ToArray();
        if(i<0||ids.Length==0)throw new InvalidDataException("Check targets first, then highlight the source.");
        string from=members[i].Id;
        var updated=Propagate(members.ToArray(),from,ids);
        if(MessageBox.Show(this,$"Copy {from} reinforcement to {string.Join(", ",ids)}? Target cutting lengths will be cleared. Recheck actions and detailing.","Review changes",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        members.Clear();members.AddRange(updated);DropImportedSnapshot();RefreshList();Clear();status.Text="Rebuilt selected cages. Review cuts, quantities and demands again.";
    }
    private void SaveInputs()
    {
        using var d=new SaveFileDialog{Filter="Helper group inputs|*.json",FileName="confinement-inputs.json"};
        if(d.ShowDialog(this)!=DialogResult.OK)return;
        var data=JsonSerializer.SerializeToUtf8Bytes(new Project(1,members.Select(SavedMember.From).ToArray(),expected.Text,rows.Text,basis.Text));
        if(data.Length>32_000_000)throw new InvalidDataException("Project exceeds 32 MB.");
        string tmp=Path.Combine(Path.GetDirectoryName(d.FileName)!,Path.GetRandomFileName());
        try{File.WriteAllBytes(tmp,data);File.Move(tmp,d.FileName,true);}finally{File.Delete(tmp);}
        status.Text="Saved member inputs and original actions. Review sign-off is never saved.";
    }
    private void OpenInputs()
    {
        using var d=new OpenFileDialog{Filter="Helper group inputs|*.json"};
        if(d.ShowDialog(this)!=DialogResult.OK)return;
        if(new FileInfo(d.FileName).Length>32_000_000)throw new InvalidDataException("Project exceeds 32 MB.");
        var p=JsonSerializer.Deserialize<Project>(File.ReadAllBytes(d.FileName));
        if(p is not {Version:1,Members.Length:<=50,Expected:not null,Rows:not null,Basis:not null})
            throw new InvalidDataException("Invalid group inputs or unsupported project version.");
        var restored=p.Members.Select(x=>x.Restore()).ToArray();
        if(restored.Length>0)Build(restored,[],[],"Restored geometry",true);
        if((members.Count>0||rows.TextLength+expected.TextLength+basis.TextLength>0)&&MessageBox.Show(this,"Replace the current schedule inputs?","Open inputs",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        DropImportedSnapshot();Clear();members.Clear();members.AddRange(restored);RefreshList();
        expected.Text=p.Expected;rows.Text=p.Rows;basis.Text=p.Basis;
        status.Text="Restored inputs. Check all sources, actions and cuts before rebuilding.";
    }
    private void Add(bool fullWall)
    {
        if(new[]{input.MemberId,input.Story,input.ActualSourceRevision,input.MaterialsAndGrades,input.ReviewedLocalAxes}.Any(string.IsNullOrWhiteSpace))throw new InvalidDataException("Explicit member ID, story, material/grades, reviewed local axes and source required.");
        var old=members.SingleOrDefault(m=>m.Id.Equals(input.MemberId,StringComparison.OrdinalIgnoreCase));
        if(old!=null&&(old.Wall!=null)!=fullWall)throw new InvalidDataException("Use the matching wall or member editor. Remove a member explicitly before changing assembly type.");
        if(old!=null&&MessageBox.Show(this,"Replace this member's reviewed cage?","Existing member",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        if(old==null&&members.Count>=50)throw new InvalidDataException("Up to 50 members per project.");
        void Store(MixedPerimeterReview.Result cage,WallWebReview.Result? assembly=null)
        {
            var member=new Member(input.MemberId,input.Story,input.MaterialsAndGrades,input.ReviewedLocalAxes,input.ActualSourceRevision,cage,assembly,old?.SeparateGroup??"");
            Build([member],[],[],"Member geometry",true);
            if(old!=null)members[members.IndexOf(old)]=member;else members.Add(member);
            DropImportedSnapshot();RefreshList();Clear();status.Text=$"{members.Count} members captured. Define the exact action roster and build.";
        }
        if(fullWall)
        {
            using var wall=new WallWebForm(input.MemberId,input.ActualSourceRevision,old?.Source==input.ActualSourceRevision?old.Wall:null);
            if(wall.ShowDialog(this)==DialogResult.OK&&wall.Accepted is {} w)Store(w.Left,w);
            return;
        }
        var geo=new MixedPerimeterReview.Geometry(input.MemberId,input.Kind,input.WidthMm,input.Kind=="CircularColumn"?input.WidthMm:input.DepthMm,input.Across,input.Down,input.CircularBarCount,
            input.CoverMm,input.HoopDiaMm,input.HeightMm,input.EndZoneMm,input.EndPitchMm,input.MidPitchMm,input.FullHeight);
        int count=MixedPerimeterReview.Count(geo);if(count is <3 or >200)throw new InvalidDataException("Invalid mixed cage bar count.");
        int[] dia=old!=null&&old.Cage.Geometry==geo?old.Cage.Points.Select(p=>p.D).ToArray():Enumerable.Repeat(input.InitialDiaMm,count).ToArray();
        using var d=new MixedPerimeterForm(geo,dia,input.ActualSourceRevision,"Accept reviewed group member",
            old!=null&&old.Cage.Geometry==geo&&old.Source==input.ActualSourceRevision?old.Cage.Inputs:null);
        if(d.ShowDialog(this)!=DialogResult.OK||d.AcceptedResult==null)return;
        Store(d.AcceptedResult);
    }
    private void EditGroup()
    {
        if(result==null||list.SelectedIndex<0)throw new InvalidDataException("Build reviewed groups, then select a member in the roster first.");
        var member=members[list.SelectedIndex];var group=result.Groups.Single(g=>g.Members.Any(m=>m.Id==member.Id));
        if(group.Members.Length<2)throw new InvalidDataException("Common cage edit needs an exact compatible group of two or more members.");
        if(group.Members.Any(m=>m.Wall!=null))throw new InvalidDataException("Common column/boundary cage options apply only to standalone cages; use Share highlighted cage for full walls.");
        using var dialog=new GroupCageOptionsForm(members.ToArray(),group,result.Actions);
        if(dialog.ShowDialog(this)!=DialogResult.OK||dialog.Accepted==null)return;
        members.Clear();members.AddRange(dialog.Accepted);RefreshList();Clear();status.Text="Selected geometry option applied offline. Re-review retained original actions; individual cuts remain NOT CHECKED.";
    }
    private static string[][] Lines(string text,int count)
    {
        var lines=text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Where(s=>!string.IsNullOrWhiteSpace(s)).Select(s=>s.Split('\t').Select(v=>v.Trim()).ToArray()).ToArray();
        if(lines.Any(v=>v.Length!=count||v.Any(string.IsNullOrWhiteSpace)))throw new InvalidDataException($"Need exactly {count} nonempty tab-separated fields in each row.");return lines;
    }
    private void BuildGroups()
    {
        Clear(false);if(imported!=null)GroupedActionImport.ValidateGroupAxes(Targets(),imported.Source.Entities);double Num(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out var v)&&double.IsFinite(v)?v:throw new InvalidDataException("Use explicit finite dot-decimal actions in kN/kNm.");
        var keys=Lines(expected.Text,3).Select(v=>new Key(v[0],v[1],v[2])).ToArray();
        var actions=Lines(rows.Text,11).Select(v=>new GroupedConfinementReview.Action(v[0],new(v[1],v[2],v[3]),Num(v[4]),Num(v[5]),Num(v[6]),Num(v[7]),Num(v[8]),Num(v[9]),v[10])).ToArray();
        result=GroupedConfinementReview.Build(members.ToArray(),keys,actions,basis.Text,reviewed.Checked);
        register.DataSource=result.Register;envelope.DataSource=result.Envelope;quantity.DataSource=result.Quantities;tabs.SelectedIndex=2;save.Enabled=report.Enabled=true;
        status.Text=$"{members.Count} reviewed members in {result.Groups.Length} exact groups; {actions.Length} original local action rows. Code/strength/fabrication NOT CHECKED.";
    }
    private void Save()
    {
        if(result==null)return;using var d=new SaveFileDialog{Filter="Grouped detail ZIP|*.zip",FileName="grouped-confinement-review.zip"};
        if(d.ShowDialog(this)!=DialogResult.OK)return;string temp=Path.Combine(Path.GetDirectoryName(d.FileName)!,Path.GetRandomFileName());
        try{if(!Path.GetExtension(d.FileName).Equals(".zip",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use .zip extension.");using(var f=File.Create(temp))Package(f,result);File.Move(temp,d.FileName,true);}
        catch(Exception ex){status.Text=ex.Message;}finally{File.Delete(temp);}
    }
}
