using System.Globalization;
using System.Drawing.Imaging;
using System.Text;

namespace CSiNET8PluginExample1;

internal sealed class JointDetailForm : Form
{
    internal readonly record struct Point3(double X,double Y,double Z)
    {
        internal Point3 Shift(Point3 step,int n)=>new(X+step.X*n,Y+step.Y*n,Z+step.Z*n);
        internal double Distance(Point3 b)=>Math.Sqrt(Math.Pow(X-b.X,2)+Math.Pow(Y-b.Y,2)+Math.Pow(Z-b.Z,2));
    }
    internal sealed record Set(string Mark,int Diameter,int Count,Point3[] Points,Point3 Step);
    private readonly NumericUpDown width=Dimension(),depth=Dimension(),height=Dimension();
    private readonly ComboBox view=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=80};
    private readonly DataGridView grid=new(){Dock=DockStyle.Top,Height=180,AllowUserToAddRows=true,
        AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
    private readonly PictureBox canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=38,TextAlign=ContentAlignment.MiddleLeft};
    private readonly Button bbs=new(){Text="BBS…",AutoSize=true,Enabled=false},dxf=new(){Text="3D DXF…",AutoSize=true,Enabled=false},
        png=new(){Text="View PNG…",AutoSize=true,Enabled=false};
    private readonly string joint;
    private Set[] sets=[];
    private (double X,double Y,double Z) size;
    private static NumericUpDown Dimension()=>new(){Minimum=0,Maximum=100000,DecimalPlaces=1,Width=80};
    internal JointDetailForm(string joint)
    {
        this.joint=joint;Text=$"Joint {joint} · reinforcement detail";Size=new(1100,720);MinimumSize=new(850,550);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        void Field(string s,Control c){bar.Controls.Add(new Label{Text=s,AutoSize=true,Margin=new(5,8,2,0)});bar.Controls.Add(c);}
        Field("Column X (mm)",width);Field("Column Y (mm)",depth);Field("Joint height (mm)",height);
        view.Items.AddRange(["XY","XZ","YZ"]);view.SelectedIndex=0;Field("View",view);
        var draw=new Button{Text="Preview",AutoSize=true};bar.Controls.AddRange([draw,bbs,dxf,png]);
        foreach(string c in new[]{"Mark","Diameter mm","Count","Points x,y,z;... (mm)","Repeat step x,y,z (mm)"})grid.Columns.Add(c,c);
        Controls.AddRange([canvas,grid,status,bar]);
        void Reset(){sets=[];bbs.Enabled=dxf.Enabled=png.Enabled=false;canvas.Invalidate();status.Text=
            "Enter reviewed joint dimensions and bar centreline coordinates relative to the joint origin. Drafting only.";}
        grid.CellBeginEdit+=(_,_)=>Reset();grid.CellValueChanged+=(_,_)=>Reset();grid.RowsRemoved+=(_,_)=>Reset();
        foreach(var n in new[]{width,depth,height})n.ValueChanged+=(_,_)=>Reset();
        view.SelectedIndexChanged+=(_,_)=>canvas.Invalidate();canvas.Paint+=(_,e)=>Draw(e.Graphics,canvas.ClientSize);
        draw.Click+=(_,_)=>Run(()=>
        {
            grid.EndEdit();Reset();size=((double)width.Value,(double)depth.Value,(double)height.Value);
            if(size.X<=0||size.Y<=0||size.Z<=0)throw new InvalidDataException("Enter positive joint dimensions.");
            var list=new List<Set>();var marks=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(DataGridViewRow row in grid.Rows)
            {
                if(row.IsNewRow)continue;
                string S(int i)=>row.Cells[i].Value?.ToString()?.Trim()??"";
                int N(int i)=>int.TryParse(S(i),out int n)&&n>0?n:throw new InvalidDataException("Enter positive whole diameters and counts.");
                string mark=S(0);int dia=N(1),count=N(2);
                if(mark.Length==0||!marks.Add(mark)||count>200||dia>100)throw new InvalidDataException("Use unique marks, diameters up to 100 mm and counts up to 200.");
                var points=S(3).Split(';',StringSplitOptions.TrimEntries).Select(ParsePoint).ToArray();
                var step=S(4).Length==0&&count==1?new Point3():ParsePoint(S(4));
                if(points.Length<2||points.Length>100||points.Zip(points.Skip(1),(a,b)=>a.Distance(b)).Any(l=>l<=0)||
                    count>1&&step.Distance(new())==0)throw new InvalidDataException("Enter distinct points and a nonzero repeat step for repeated bars.");
                list.Add(new(mark,dia,count,points,step));
            }
            if(list.Count==0||list.Sum(s=>s.Count)>3000)throw new InvalidDataException("Enter 1–3000 bars.");
            sets=list.ToArray();bbs.Enabled=dxf.Enabled=png.Enabled=true;canvas.Invalidate();
            status.Text="Schematic centreline preview. Review clear cover, anchorage, bends and congestion before fabrication.";
        });
        bbs.Click+=(_,_)=>Run(()=>
        {
            var seeds=sets.Select(s=>new BarScheduleForm.Seed(joint,s.Mark,"Review shape and bends",s.Diameter,s.Count,
                s.Points.Length==2?s.Points[0].Distance(s.Points[1]).ToString("R",CultureInfo.InvariantCulture):"","")).ToArray();
            using var form=new BarScheduleForm(joint,seeds);form.ShowDialog(this);
        });
        png.Click+=(_,_)=>Run(()=>
        {
            using var d=new SaveFileDialog{Filter="PNG image|*.png",FileName=$"Joint-{joint}-{view.Text}"};
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            using var bitmap=new Bitmap(1800,1200);using(var g=Graphics.FromImage(bitmap)){g.Clear(Color.White);Draw(g,bitmap.Size);}bitmap.Save(d.FileName,ImageFormat.Png);
        });
        dxf.Click+=(_,_)=>Run(()=>
        {
            using var d=new SaveFileDialog{Filter="DXF drawing|*.dxf",FileName=$"Joint-{joint}"};
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            var s=new StringBuilder();void Pair(int code,object value)=>s.Append(CultureInfo.InvariantCulture,$"{code}\n{value}\n");
            Pair(0,"SECTION");Pair(2,"HEADER");Pair(9,"$INSUNITS");Pair(70,4);Pair(0,"ENDSEC");Pair(0,"SECTION");Pair(2,"ENTITIES");
            void Line(Point3 a,Point3 b,string layer)
            {
                Pair(0,"LINE");Pair(8,layer);Pair(10,a.X);Pair(20,a.Y);Pair(30,a.Z);Pair(11,b.X);Pair(21,b.Y);Pair(31,b.Z);
            }
            var box=Box();
            foreach(var (a,b) in BoxEdges)Line(box[a],box[b],"JOINT_CONCRETE");
            foreach(var bar in sets)foreach(var (a,b) in Segments(bar))
                Line(a,b,"REBAR_CENTRELINE");
            Pair(0,"ENDSEC");Pair(0,"EOF");File.WriteAllText(d.FileName,s.ToString(),Encoding.ASCII);
        });
        Reset();UiTheme.Apply(this);
    }
    internal static Point3 ParsePoint(string text)
    {
        var a=text.Split(',',StringSplitOptions.TrimEntries);
        double D(string x)=>double.TryParse(x,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)&&double.IsFinite(n)&&Math.Abs(n)<=1000000
            ?n:throw new InvalidDataException("Use finite coordinates in millimetres.");
        if(a.Length!=3)throw new InvalidDataException("Use x,y,z for each point or step.");
        return new(D(a[0]),D(a[1]),D(a[2]));
    }
    internal static IEnumerable<(Point3 A,Point3 B)> Segments(Set s)
    {
        for(int n=0;n<s.Count;n++)for(int i=1;i<s.Points.Length;i++)
            yield return(s.Points[i-1].Shift(s.Step,n),s.Points[i].Shift(s.Step,n));
    }
    private static readonly (int A,int B)[] BoxEdges=[(0,1),(1,2),(2,3),(3,0),(4,5),(5,6),(6,7),(7,4),(0,4),(1,5),(2,6),(3,7)];
    private Point3[] Box()
    {
        double x=size.X/2,y=size.Y/2,z=size.Z/2;
        return [new(-x,-y,-z),new(x,-y,-z),new(x,y,-z),new(-x,y,-z),
            new(-x,-y,z),new(x,-y,z),new(x,y,z),new(-x,y,z)];
    }
    private (double X,double Y) Project(Point3 p)=>view.Text switch{"XZ"=>(p.X,p.Z),"YZ"=>(p.Y,p.Z),_=>(p.X,p.Y)};
    private void Draw(Graphics g,Size area)
    {
        if(sets.Length==0||area.Width<100||area.Height<100)return;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var lines=sets.SelectMany(s=>Segments(s).Select(p=>(p.A,p.B,s.Mark,s.Diameter))).ToArray();
        var box=Box();
        var pts=box.Concat(lines.SelectMany(l=>new[]{l.A,l.B})).Select(Project).ToArray();
        double minX=pts.Min(p=>p.X),maxX=pts.Max(p=>p.X),minY=pts.Min(p=>p.Y),maxY=pts.Max(p=>p.Y);
        double scale=Math.Min((area.Width-60)/Math.Max(1,maxX-minX),(area.Height-55)/Math.Max(1,maxY-minY));
        PointF P(Point3 p){var q=Project(p);return new((float)(area.Width/2+(q.X-(minX+maxX)/2)*scale),
            (float)(area.Height/2-(q.Y-(minY+maxY)/2)*scale));}
        using var outline=new Pen(Color.Gray,2);using var steel=new Pen(Color.SteelBlue,2);
        foreach(var (a,b) in BoxEdges)
            g.DrawLine(outline,P(box[a]),P(box[b]));
        foreach(var l in lines){var a=P(l.A);var b=P(l.B);steel.Width=Math.Max(2,(float)Math.Min(12,l.Diameter*scale));g.DrawLine(steel,a,b);
            if(a==b)g.FillEllipse(Brushes.SteelBlue,a.X-3,a.Y-3,6,6);}
        foreach(var s in sets)
        {
            var p=P(s.Points[0]);g.DrawString($"{s.Mark} T{s.Diameter}",Font,Brushes.MidnightBlue,p.X+3,p.Y+3);
        }
        g.DrawString($"Joint {joint} · {view.Text} · centreline view",Font,Brushes.MidnightBlue,8,8);
    }
    private void Run(System.Action action)
    {
        try{action();}catch(Exception ex){status.Text=ex.Message;MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}
