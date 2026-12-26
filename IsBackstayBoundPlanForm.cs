using System.Globalization;
using System.Text.Json;
namespace CSiNET8PluginExample1;
internal sealed class IsBackstayBoundPlanForm:Form
{
    internal IsBackstayBoundPlanForm()
    {
        Text="IS 16700:2023 base paired podium/backstay scope plan";Size=new(1260,760);MinimumSize=new(900,610);
        static TextBox Box(int w)=>new(){Width=w};
        static TextBox Sheet()=>new(){Dock=DockStyle.Fill,Multiline=true,AcceptsTab=true,WordWrap=false,ScrollBars=ScrollBars.Both};
        var hash=Box(420);var podium=Box(105);var backstay=Box(105);var source=Box(350);var adopted=Box(350);var mechanics=Box(350);
        var stories=Sheet();var members=Sheet();
        var reviewed=new CheckBox{AutoSize=true,Text="Reviewed complete model object/story roster and separate direct/backstay load path, actual shell axes/element types; no automatic assignment"};
        var status=new Label{Dock=DockStyle.Bottom,Height=64};
        static DataGridView G()=>new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
        var grid=G();var basis=G();
        var top=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(6),WrapContents=true};
        void Add(string s,Control c){top.Controls.Add(new Label{Text=s,AutoSize=true});top.Controls.Add(c);}
        Add("Saved baseline SHA256",hash);Add("Podium top story",podium);Add("Active backstay top story",backstay);Add("Original roster evidence",source);Add("Adopted edition/amendment evidence",adopted);Add("Direct/backstay mechanism & shell mapping evidence",mechanics);top.Controls.Add(reviewed);
        var tabs=new TabControl{Dock=DockStyle.Fill};
        tabs.TabPages.Add(new TabPage("Exact stories"){Controls={stories,new Label{Dock=DockStyle.Top,Height=55,Text="TSV: native story name | actual elevation m. Include all stories in the reviewed baseline; no duplicate/ambiguous elevations."}}});
        tabs.TabPages.Add(new TabPage("Full exact element roster"){Controls={members,new Label{Dock=DockStyle.Top,Height=105,Text="TSV: unique object ID | Beam/Column/Wall/Slab | BackstayDiaphragm/BackstayPerimeterWall/TowerDirect/PodiumOther/Other | lower story | upper story | actual element type (ShellThin/ShellThick for targets) | Section factors CSV | Object factors CSV | area DOF CSV or NA | inertia DOF CSV or NA | evidence. Native array order frame A,As2,As3,J,I22,I33,m,w / shell F11,F22,F12,M11,M22,M12,V13,V23,m,w. Non-target rows must use NA/NA. Actual shell local mapping reviewed separately."}}});
        tabs.TabPages.Add(new TabPage("Upper / lower paired effective targets"){Controls={grid}});tabs.TabPages.Add(new TabPage("Source basis"){Controls={basis}});
        var build=new Button{Text="Build paired IS base plan",AutoSize=true};var export=new Button{Text="Register + basis…",AutoSize=true,Enabled=false};var json=new Button{Text="Export reviewed paired plan JSON…",AutoSize=true,Enabled=false};
        top.Controls.AddRange([build,export,json]);
        IsBackstayBoundPlan.Result? current=null;
        void Clear(){current=null;grid.DataSource=basis.DataSource=null;export.Enabled=json.Enabled=false;}
        foreach(var t in new[]{hash,podium,backstay,source,adopted,mechanics,stories,members})t.TextChanged+=(_,_)=>{reviewed.Checked=false;Clear();};
        reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear();};
        static string[][] Rows(string input,int fields){var r=input.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Split('\t').Select(y=>y.Trim()).ToArray()).ToArray();if(r.Length==0||r.Any(x=>x.Length!=fields||x.Any(string.IsNullOrWhiteSpace)))throw new InvalidDataException("Complete exact TSV row count required.");return r;}
        static double N(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double d)&&double.IsFinite(d)?d:throw new InvalidDataException("Use finite dot-decimal values.");
        static double[] Factors(string s)=>s.Split(',').Select(x=>N(x.Trim())).ToArray();
        static string[] Dofs(string s)=>s=="NA"?[]:s.Split(',').Select(x=>x.Trim()).ToArray();
        build.Click+=(_,_)=>{Clear();try
        {
            var st=Rows(stories.Text,2).Select(x=>new IsBackstayBoundPlan.Story(x[0],N(x[1]))).ToArray();
            var ms=Rows(members.Text,11).Select(x=>new IsBackstayBoundPlan.Member(x[0],x[1],x[2],x[3],x[4],x[5],Factors(x[6]),Factors(x[7]),Dofs(x[8]),Dofs(x[9]),x[10])).ToArray();
            current=IsBackstayBoundPlan.Build(new(hash.Text,podium.Text,backstay.Text,source.Text,adopted.Text,mechanics.Text,st,ms,reviewed.Checked));
            grid.DataSource=current.Register;basis.DataSource=current.Basis;tabs.SelectedIndex=2;export.Enabled=json.Enabled=true;status.Text="IS base Table 6 paired targets for exact verified role/elevation inputs; separate model variants required. Amendment 1 (2025), actual mapping/load path, support flexibility and solver NOT CHECKED; no Apply.";
        }catch(Exception ex){status.Text=ex.Message;}};
        export.Click+=(_,_)=>{if(current!=null)ScheduleExport.Save(this,current.Register,current.Basis);};
        json.Click+=(_,_)=>{if(current==null)return;using var d=new SaveFileDialog{Filter="Plan JSON|*.json",FileName="IS16700-backstay-paired-plan.json"};if(d.ShowDialog(this)!=DialogResult.OK)return;try{File.WriteAllText(d.FileName,JsonSerializer.Serialize(new{current.Input,current.Members,Status="BASE_REFERENCE_ONLY_NO_ASSIGNMENT"},new JsonSerializerOptions{WriteIndented=true}));}catch(Exception ex){status.Text=ex.Message;}};
        Controls.AddRange([tabs,top,status]);UiTheme.Apply(this);
    }
}
