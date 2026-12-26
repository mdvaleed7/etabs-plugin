using System.Data;
using System.Globalization;
using static CSiNET8PluginExample1.DetailEngine;

namespace CSiNET8PluginExample1;

internal sealed class BarScheduleForm : Form
{
    internal sealed record Seed(string Member,string Mark,string Shape,int Diameter,int Count,string Straight,string Bends);
    internal static (double Length,double Mass) Measure(int diameter,string straight,string bends,double density)
    {
        if(diameter<=0||!double.IsFinite(density)||density<=0)throw new InvalidDataException("Check diameter and steel density.");
        double Parse(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double x)&&double.IsFinite(x)&&x>0
            ?x:throw new InvalidDataException("Use positive finite millimetres and angles.");
        double length=straight.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Sum(Parse);
        if(length<=0)throw new InvalidDataException("Enter straight centreline lengths.");
        foreach(string bend in bends.Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var p=bend.Split('@',StringSplitOptions.TrimEntries);
            if(p.Length!=2)throw new InvalidDataException("Use radius@angle for each bend.");
            double radius=Parse(p[0]),angle=Parse(p[1]);
            if(angle>180)throw new InvalidDataException("Split bends greater than 180 degrees.");
            length+=radius*angle*Math.PI/180;
        }
        double mass=Math.PI*diameter*diameter/4*length*1e-9*density;
        if(!double.IsFinite(length+mass))throw new InvalidDataException("Bar quantity overflow.");
        return(length,mass);
    }
    internal static Seed[] BeamSeeds(BeamInput b,Trial t)
    {
        var rows=new List<Seed>();
        void Add(string mark,Bars bars,double length)
        {
            if(bars.N>0)rows.Add(new(b.Mark,mark,"Straight / review anchorage",bars.D,bars.N,
                length.ToString("G12",CultureInfo.InvariantCulture),""));
        }
        Add("Top through",t.Top.Through,b.Length);Add("Bottom through",t.Bottom.Through,b.Length);
        for(int i=0;i<t.Zones.Length;i++)
        {
            double length=t.Zones[i].End-t.Zones[i].Start;
            Add($"Top extra {i+1}",t.Top.Extra[i],length);Add($"Bottom extra {i+1}",t.Bottom.Extra[i],length);
        }
        if(t.Side.N>0)rows.Add(new(b.Mark,"Side bars per face","Straight / review anchorage",t.Side.D,t.Side.N*2,
            b.Length.ToString("G12",CultureInfo.InvariantCulture),""));
        rows.Add(new(b.Mark,"Links","Enter verified shape",t.Link,1+t.Zones.Select((_,i)=>t.Spaces(i)).Sum(),"",""));
        return rows.ToArray();
    }
    internal static Seed[] ColumnSeeds(ColumnScheduleForm.Member m)
    {
        var cage=m.Layout();var rows=cage.Points.GroupBy(p=>p.D).Select(g=>new Seed(m.Mark,$"Main T{g.Key}",
            "Straight / review laps",g.Key,g.Count(),m.Height.ToString(CultureInfo.InvariantCulture),"")).ToList();
        rows.Add(new(m.Mark,"Hoops","Enter verified shape",m.Hoop,cage.Levels.Length,"",""));
        if(cage.Ties>0)rows.Add(new(m.Mark,"Crossties","Enter verified shape",m.Hoop,cage.Ties*cage.Levels.Length,"",""));
        return rows.ToArray();
    }
    private readonly DataGridView grid=new(){Dock=DockStyle.Fill,AllowUserToAddRows=true,AllowUserToDeleteRows=true,
        AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells,RowHeadersVisible=true};
    private readonly DataGridView result=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,
        AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells,RowHeadersVisible=false};
    private readonly NumericUpDown density=new(){Minimum=1000,Maximum=15000,Value=7850,Width=85};
    private readonly Button export=new(){Text="Export BBS…",AutoSize=true,Enabled=false};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=42,TextAlign=ContentAlignment.MiddleLeft};
    private DataTable? table;
    internal BarScheduleForm(string member="",Seed[]? seeds=null)
    {
        Text="Bar bending schedule · reviewed centreline lengths";Size=new(1180,700);MinimumSize=new(850,500);
        foreach(string c in new[]{"Member","Bar mark","Shape / description","Diameter mm","Bars per member","Members",
            "Straight lengths mm (comma)","Bends radius@degrees (semicolon)"})grid.Columns.Add(c,c);
        grid.Columns.Add(new DataGridViewCheckBoxColumn{HeaderText="Reviewed"});
        if(seeds is {Length:>0})foreach(var s in seeds)grid.Rows.Add(s.Member,s.Mark,s.Shape,s.Diameter,s.Count,1,s.Straight,s.Bends,false);
        else grid.Rows.Add(member,"","Straight","","",1,"","",false);
        var tabs=new TabControl{Dock=DockStyle.Fill};var a=new TabPage("Bar inputs");a.Controls.Add(grid);
        var b=new TabPage("Schedule");b.Controls.Add(result);tabs.TabPages.AddRange([a,b]);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        bar.Controls.Add(new Label{Text="Steel density (kg/m³)",AutoSize=true,Margin=new(5,8,2,0)});bar.Controls.Add(density);
        var calculate=new Button{Text="Calculate reviewed rows",AutoSize=true};bar.Controls.AddRange([calculate,export]);
        Controls.AddRange([tabs,status,bar]);
        void Reset(){table=null;result.DataSource=null;export.Enabled=false;status.Text="Enter centreline straight lengths and bend radii/angles. Review hooks, laps, anchorage and counts before checking each row.";}
        grid.CellBeginEdit+=(_,_)=>Reset();grid.CellValueChanged+=(_,_)=>Reset();grid.RowsRemoved+=(_,_)=>Reset();density.ValueChanged+=(_,_)=>Reset();
        grid.CurrentCellDirtyStateChanged+=(_,_)=>{if(grid.IsCurrentCellDirty)grid.CommitEdit(DataGridViewDataErrorContexts.Commit);};
        calculate.Click+=(_,_)=>{try
        {
            grid.EndEdit();Reset();var t=new DataTable("Preliminary bar bending schedule · mm and kg");
            foreach(string c in new[]{"Member","Bar mark","Shape","Diameter mm","Total bars","Cut length mm","Total length m","Mass kg","Basis"})t.Columns.Add(c);
            var marks=new HashSet<string>(StringComparer.OrdinalIgnoreCase);double rho=(double)density.Value;
            foreach(DataGridViewRow row in grid.Rows)
            {
                if(row.IsNewRow||!Equals(row.Cells[8].Value,true))continue;
                string S(int i)=>row.Cells[i].Value?.ToString()?.Trim()??"";
                int N(int i)=>int.TryParse(S(i),out int n)&&n>0?n:throw new InvalidDataException("Enter positive whole counts and diameters.");
                if(S(0).Length==0||S(1).Length==0||S(2).Length==0||!marks.Add(S(0)+"|"+S(1)))
                    throw new InvalidDataException("Use unique member/bar marks and a shape description.");
                int dia=N(3),count=checked(N(4)*N(5));var (len,mass)=Measure(dia,S(6),S(7),rho);
                t.Rows.Add(S(0),S(1),S(2),dia,count,len,len*count/1000,mass*count,
                    $"User-reviewed centreline inputs; density {rho:G} kg/m³. Verify fabrication details.");
            }
            if(t.Rows.Count==0)throw new InvalidDataException("Review and check at least one row.");
            table=t;result.DataSource=t;export.Enabled=true;tabs.SelectedIndex=1;status.Text="Preliminary quantities. Verify bar marks, bends, splices, hooks and fabrication tolerances.";
        }catch(Exception ex){status.Text=ex.Message;MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}};
        export.Click+=(_,_)=>{if(table!=null)ScheduleExport.Save(this,table);};Reset();UiTheme.Apply(this);
    }
}
