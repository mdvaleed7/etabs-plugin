using ETABSv1;

namespace CSiNET8PluginExample1;

internal sealed class StagedCombinationForm : Form
{
    internal sealed record Term(eCNameType Type,string Name,double Factor);
    internal sealed record Proposal(string Name,Term[] Original,Term[] Converted);
    private readonly cSapModel model;
    private readonly ComboBox staged=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=175};
    private readonly NumericUpDown fraction=new(){Minimum=0,Maximum=1,DecimalPlaces=3,Increment=.05m,Value=.25m,Width=70};
    private readonly DataGridView roles=new(){Dock=DockStyle.Fill,AllowUserToAddRows=false,RowHeadersVisible=false,
        AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
    private readonly TextBox review=new(){Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both};
    private readonly CheckBox confirmed=new(){Text="Reviewed staged contents, case equivalence and sustained live fraction",AutoSize=true,Margin=new(6,7,8,2)};
    private readonly Button apply=new(){Text="Apply Reviewed -SEQ Copies to ETABS…",AutoSize=true,MinimumSize=new Size(220,32),Enabled=false,Font=new Font("Segoe UI",9f,FontStyle.Bold)};
    private Proposal[] pending=[];
    private ReportSource? source;
    internal StagedCombinationForm(cSapModel model)
    {
        this.model=model;Text="Staged design combinations";Size=new(980,660);MinimumSize=new(780,500);StartPosition=FormStartPosition.CenterParent;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        var read=new Button{Text="1. Read cases",AutoSize=true};var preview=new Button{Text="2. Preview copies",AutoSize=true};
        bar.Controls.AddRange([read,new Label{Text="Timed case",AutoSize=true,Margin=new(6,8,2,0)},staged,
            new Label{Text="Sustained live fraction",AutoSize=true,Margin=new(6,8,2,0)},fraction,preview]);
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8,6,8,6)};
        var closeBtn=new Button{Text="Close",AutoSize=true,MinimumSize=new Size(80,32)};closeBtn.Click+=(_,_)=>Close();
        bottom.Controls.AddRange([confirmed,apply,closeBtn]);
        roles.Columns.Add(new DataGridViewTextBoxColumn{Name="Case",ReadOnly=true});
        roles.Columns.Add(new DataGridViewComboBoxColumn{Name="Role",DataSource=new[]{"Ignore","Dead/finishes","Live"}});
        var tabs=new TabControl{Dock=DockStyle.Fill};var a=new TabPage("Case roles");a.Controls.Add(roles);
        var b=new TabPage("Review");b.Controls.Add(review);tabs.TabPages.AddRange([a,b]);Controls.AddRange([tabs,bar,bottom]);
        void Reset(){pending=[];source=null;apply.Enabled=false;confirmed.Checked=false;review.Clear();}
        roles.CellValueChanged+=(_,_)=>Reset();staged.SelectedIndexChanged+=(_,_)=>Reset();fraction.ValueChanged+=(_,_)=>Reset();
        confirmed.CheckedChanged+=(_,_)=>apply.Enabled=confirmed.Checked&&pending.Length>0;
        read.Click+=(_,_)=>Run(()=>
        {
            Reset();roles.Rows.Clear();staged.Items.Clear();int n=0;string[] cases=[];
            ModelWriteGuard.Check(model.LoadCases.GetNameList(ref n,ref cases),"List cases");
            ModelWriteGuard.Require(n==cases.Length,"Incomplete case list.");
            foreach(string name in cases.Order())
            {
                eLoadCaseType type=default;int sub=0;
                ModelWriteGuard.Check(model.LoadCases.GetTypeOAPI(name,ref type,ref sub),"Read case type");
                if(type==eLoadCaseType.LinearStatic)roles.Rows.Add(name,"Ignore");
                if(type==eLoadCaseType.NonlinearStatic)
                {
                    bool timed=false;
                    if(model.LoadCases.StaticNonlinearStaged.GetMaterialNonlinearity(name,ref timed)==0&&timed)staged.Items.Add(name);
                }
            }
            if(staged.Items.Count>0)staged.SelectedIndex=0;
            review.Text="Assign linear cases whose loads are represented in the timed case. Review all converted factors.";
        });
        preview.Click+=(_,_)=>Run(()=>
        {
            roles.EndEdit();Reset();string timed=staged.Text;
            ModelWriteGuard.Require(timed.Length>0,"Select a time-dependent staged case.");
            var dead=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var live=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(DataGridViewRow r in roles.Rows)
            {
                string name=(string)r.Cells[0].Value;string role=(string)r.Cells[1].Value;
                if(role=="Dead/finishes")dead.Add(name);if(role=="Live")live.Add(name);
            }
            ModelWriteGuard.Require(dead.Count>0,"Assign at least one dead/finishes case.");
            source=ReportSource.Read(model);ModelWriteGuard.Model(model,source);
            int n=0;string[] names=[];ModelWriteGuard.Check(model.RespCombo.GetNameList(ref n,ref names),"List combinations");
            ModelWriteGuard.Require(names.Length==n,"Incomplete combination list.");
            var reserved=ModelWriteGuard.Names(model);var list=new List<Proposal>();var notes=new List<string>();
            foreach(string name in names.Where(x=>!x.EndsWith("-SEQ",StringComparison.OrdinalIgnoreCase)))
            {
                if(reserved.Contains(name+"-SEQ")){notes.Add(name+": destination exists");continue;}
                int kind=-1;ModelWriteGuard.Check(model.RespCombo.GetTypeCombo(name,ref kind),"Read combination type");
                if(kind!=0){notes.Add(name+": not linear additive");continue;}
                var original=Read(name);var converted=ConvertTerms(original,dead,live,timed,(double)fraction.Value);
                if(converted==null){notes.Add(name+": incompatible gravity factors or uplift");continue;}
                list.Add(new(name+"-SEQ",original,converted));
            }
            pending=list.ToArray();
            review.Text=string.Join("\r\n",pending.Select(p=>p.Name+" = "+string.Join(" + ",p.Converted.Select(t=>$"{t.Factor:G6} {t.Name}"))))+
                "\r\n\r\nETABS reports each copy as the maximum and minimum over every saved stage, including the unfinished building. "+
                "To design the finished building only, set Multi-Response Case Design to Last Step in the design preferences.\r\n\r\nSkipped\r\n"+string.Join("\r\n",notes);
            tabs.SelectedIndex=1;
        });
        apply.Click+=(_,_)=>Run(()=>
        {
            var s=source??throw new InvalidOperationException("Preview first.");ModelWriteGuard.Model(model,s);
            ModelWriteGuard.Require(s==ReportSource.Read(model)&&confirmed.Checked,"Model changed or review missing.");
            var names=ModelWriteGuard.Names(model);
            foreach(var p in pending)
                ModelWriteGuard.Require(!names.Contains(p.Name)&&Read(p.Name[..^4]).SequenceEqual(p.Original),"Combination changed. Preview again.");
            if(MessageBox.Show(this,$"Add {pending.Length} new combinations? Partial additions can remain on failure.",Text,
                MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            ModelWriteGuard.Model(model,s);apply.Enabled=false;
            foreach(var p in pending)
            {
                ModelWriteGuard.Check(model.RespCombo.Add(p.Name,0),"Add "+p.Name);
                foreach(var t in p.Converted){var kind=t.Type;ModelWriteGuard.Check(model.RespCombo.SetCaseList(p.Name,ref kind,t.Name,t.Factor),"Set term");}
                var actual=Read(p.Name);
                ModelWriteGuard.Require(actual.Length==p.Converted.Length&&p.Converted.All(t=>actual.Any(a=>
                    a.Type==t.Type&&a.Name==t.Name&&ModelWriteGuard.Near(a.Factor,t.Factor))),"Readback mismatch. Inspect partial combinations.");
            }
            review.AppendText("\r\nCopies read back. Review design assignments separately.");
        });
        Shown+=(_,_)=>{try{read.PerformClick();}catch{}};
        UiTheme.Apply(this);
    }
    internal static Term[]? ConvertTerms(Term[] terms,ISet<string> dead,ISet<string> live,string timed,double fraction)
    {
        if(!double.IsFinite(fraction)||fraction<0||fraction>1||dead.Overlaps(live)||terms.Any(t=>!double.IsFinite(t.Factor))||
            terms.Select(t=>(t.Type,t.Name.ToUpperInvariant())).Distinct().Count()!=terms.Length)
            throw new InvalidDataException("Invalid combination inputs.");
        bool Is(Term t,ISet<string> set)=>t.Type==eCNameType.LoadCase&&set.Contains(t.Name);
        var d=terms.Where(t=>Is(t,dead)).ToArray();
        if(d.Length!=dead.Count||d.Length==0||d[0].Factor<1||d.Any(t=>!ModelWriteGuard.Near(t.Factor,d[0].Factor))||
            fraction>0&&terms.Count(t=>Is(t,live))!=live.Count||terms.Any(t=>t.Name.Equals(timed,StringComparison.OrdinalIgnoreCase)))return null;
        double factor=d[0].Factor;
        // Remove the sustained portion already included in the staged case.
        var result=terms.Where(t=>!Is(t,dead)).Select(t=>Is(t,live)?t with{Factor=t.Factor-factor*fraction}:t)
            .Where(t=>t.Factor!=0).ToList();
        result.Insert(0,new(eCNameType.LoadCase,timed,factor));return result.ToArray();
    }
    private Term[] Read(string name)
    {
        int n=0; eCNameType[] types=[];string[] names=[];double[] factors=[];
        ModelWriteGuard.Check(model.RespCombo.GetCaseList(name,ref n,ref types,ref names,ref factors),"Read "+name);
        ModelWriteGuard.Require(n>0&&types.Length==n&&names.Length==n&&factors.Length==n,"Incomplete combination.");
        return Enumerable.Range(0,n).Select(i=>new Term(types[i],names[i],factors[i])).ToArray();
    }
    private void Run(Action action)
    {
        try{action();}catch(Exception ex){apply.Enabled=false;MessageBox.Show(this,"Stopped. Inspect any partial additions. "+ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}
