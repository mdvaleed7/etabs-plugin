using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal sealed class DetailPlanForm : Form
{
    private sealed record Pt(string Id,double X,double Y,double Z);
    private sealed record Member(string Id,string Label,string Kind,string Section,Pt[] Points,string End="");
    private readonly cSapModel model;
    private readonly ComboBox floor=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=165};
    private readonly PictureBox drawing=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly DataGridView details=new(){Dock=DockStyle.Bottom,Height=190,ReadOnly=true,AllowUserToAddRows=false,
        RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=35,TextAlign=ContentAlignment.MiddleLeft};
    private Member[] members=[];
    private Member[] connected=[];
    private Pt? selected;
    private double minX,minY,maxX,maxY;
    private string file="",units="";
    private bool jointOnly;
    private string elevation="";
    private (Pt A,Pt B,string Label,string Kind)[] elevationMembers=[];
    internal DetailPlanForm(cSapModel model)
    {
        this.model=model;Text="Beam, column and wall plan · joint review";Size=new(1200,790);MinimumSize=new(900,580);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        bar.Controls.Add(new Label{Text="Storey",AutoSize=true,Margin=new(5,8,2,0)});bar.Controls.Add(floor);
        void Button(string caption,Action action)
        {
            var b=new Button{Text=caption,AutoSize=true};b.Click+=(_,_)=>Run(action);bar.Controls.Add(b);
        }
        Button("Read plan",Read);Button("Whole plan",()=>{jointOnly=false;elevation="";drawing.Invalidate();});
        Button("Joint plan",()=>{if(selected==null)throw new InvalidOperationException("Click a joint first.");jointOnly=true;elevation="";drawing.Invalidate();});
        Button("Joint XZ",()=>JointElevation("X"));Button("Joint YZ",()=>JointElevation("Y"));
        Button("Joint reinforcement…",()=>
        {
            if(selected==null)throw new InvalidOperationException("Click a joint first.");
            using var f=new JointDetailForm(selected.Id);f.ShowDialog(this);
        });
        Button("Beam detailing…",()=>{using var f=new BeamPlanForm(model,floor.Text);f.ShowDialog(this);});
        Button("Column / wall cages…",()=>{using var f=new ColumnScheduleForm(model);f.ShowDialog(this);});
        Button("Wall boundary…",()=>{using var f=new ConfinementWallStudioForm(model);f.ShowDialog(this);});
        Button("Bar schedule…",()=>{using var f=new BarScheduleForm(selected?.Id??"");f.ShowDialog(this);});
        Button("Save PNG…",()=>Save(false));Button("Export DXF…",()=>Save(true));
        Controls.AddRange([drawing,details,status,bar]);
        foreach(string c in new[]{"Joint","Member","Label","Type","Section","Connection","Local axes","Releases"})details.Columns.Add(c,c);
        drawing.Paint+=(_,e)=>Draw(e.Graphics,drawing.ClientSize);
        drawing.Resize+=(_,_)=>drawing.Invalidate();
        drawing.MouseClick+=(_,e)=>Run(()=>
        {
            if(elevation.Length>0)return;
            var pts=members.SelectMany(m=>m.Points).DistinctBy(p=>p.Id).Where(p=>p.Id.Length>0).ToArray();
            if(pts.Length==0)return;
            var nearest=pts.OrderBy(p=>Distance(Project(p,drawing.ClientSize),e.Location)).First();
            if(Distance(Project(nearest,drawing.ClientSize),e.Location)>18)return;
            selected=nearest;jointOnly=false;elevation="";ReadJoint();drawing.Invalidate();
        });
        floor.SelectedIndexChanged+=(_,_)=>{members=[];connected=[];selected=null;elevation="";details.Rows.Clear();drawing.Invalidate();};
        Shown+=(_,_)=>Run(()=>
        {
            floor.Items.AddRange(GravityInventory.Floors(model).OrderByDescending(f=>f.ElevationM).Select(f=>(object)f.Name).ToArray());
            if(floor.Items.Count>0){floor.SelectedIndex=0;Read();}
        });
        UiTheme.Apply(this);
    }
    private void Read()
    {
        if(floor.SelectedItem is not string story)throw new InvalidOperationException("Select a storey.");
        var display=model.GetPresentUnits();var u=GravityUnits.From(display);string path=model.GetModelFilename(true);
        var levels=GravityInventory.Floors(model);double z=levels.Single(f=>f.Name==story).ElevationM;
        Pt Point(string id)
        {
            double x=0,y=0,h=0;ModelWriteGuard.Check(model.PointObj.GetCoordCartesian(id,ref x,ref y,ref h,"Global"),"Read point");
            if(!double.IsFinite(x+y+h))throw new InvalidDataException("Invalid point coordinates.");
            return new(id,x*u.Metres,y*u.Metres,h*u.Metres);
        }
        int n=0;string[] names=[];var list=new List<Member>();const double tol=.001;
        ModelWriteGuard.Check(model.FrameObj.GetNameListOnStory(story,ref n,ref names),"List frames");
        if(n>0&&names.Length!=n)throw new InvalidDataException("Incomplete frame list.");
        foreach(string id in names.Take(n))
        {
            eFrameDesignOrientation type=default;string i="",j="",sec="",auto="",label="",s="";
            ModelWriteGuard.Check(model.FrameObj.GetDesignOrientation(id,ref type),"Read frame type");
            if(type is not (eFrameDesignOrientation.Beam or eFrameDesignOrientation.Column))continue;
            ModelWriteGuard.Check(model.FrameObj.GetPoints(id,ref i,ref j),"Read frame points");
            ModelWriteGuard.Check(model.FrameObj.GetSection(id,ref sec,ref auto),"Read frame section");
            ModelWriteGuard.Check(model.FrameObj.GetLabelFromName(id,ref label,ref s),"Read frame label");
            var a=Point(i);var b=Point(j);
            if(type==eFrameDesignOrientation.Beam&&Math.Abs(a.Z-z)<=tol&&Math.Abs(b.Z-z)<=tol)list.Add(new(id,label,"Beam",sec,[a,b]));
            if(type==eFrameDesignOrientation.Column)
            {
                var top=new[]{a,b}.Where(p=>Math.Abs(p.Z-z)<=tol).ToArray();
                if(top.Length==1)list.Add(new(id,label,"Column",sec,top,top[0].Id==i?"I":"J"));
            }
        }
        names=[];n=0;ModelWriteGuard.Check(model.AreaObj.GetNameListOnStory(story,ref n,ref names),"List areas");
        if(n>0&&names.Length!=n)throw new InvalidDataException("Incomplete area list.");
        foreach(string id in names.Take(n))
        {
            eAreaDesignOrientation type=default;bool opening=false;string sec="",label="",s="";
            ModelWriteGuard.Check(model.AreaObj.GetDesignOrientation(id,ref type),"Read area type");
            if(type!=eAreaDesignOrientation.Wall)continue;
            ModelWriteGuard.Check(model.AreaObj.GetOpening(id,ref opening),"Read opening");if(opening)continue;
            int count=0;string[] pts=[];ModelWriteGuard.Check(model.AreaObj.GetPoints(id,ref count,ref pts),"Read wall points");
            ModelWriteGuard.Require(count>=3&&pts.Length==count,"Incomplete wall geometry.");
            var edge=pts.Select(Point).Where(p=>Math.Abs(p.Z-z)<=tol).ToArray();
            if(edge.Length!=2)continue;
            ModelWriteGuard.Check(model.AreaObj.GetProperty(id,ref sec),"Read wall section");
            ModelWriteGuard.Check(model.AreaObj.GetLabelFromName(id,ref label,ref s),"Read wall label");
            list.Add(new(id,label,"Wall",sec,edge));
        }
        ModelWriteGuard.Require(display==model.GetPresentUnits()&&path==model.GetModelFilename(true)&&list.Count>0,"Model changed or no plan members found.");
        members=list.ToArray();connected=[];file=path;units=display.ToString();selected=null;jointOnly=false;elevation="";details.Rows.Clear();
        var all=members.SelectMany(m=>m.Points).ToArray();minX=all.Min(p=>p.X);maxX=all.Max(p=>p.X);minY=all.Min(p=>p.Y);maxY=all.Max(p=>p.Y);
        status.Text=$"{story}: {members.Length} members. Click an object joint for connected members. Wall and column symbols are schematic.";
        drawing.Invalidate();
    }
    private void ReadJoint()
    {
        details.Rows.Clear();if(selected==null)return;
        ModelWriteGuard.Require(file==model.GetModelFilename(true)&&units==model.GetPresentUnits().ToString(),"Model or units changed. Read the plan again.");
        connected=Connected(selected.Id);
        foreach(var m in connected)
        {
            string end=m.Kind=="Wall"?"Wall corner":m.Points[0].Id==selected.Id?"I / first":"J / second";
            string axis="—",release="—";
            if(m.Kind!="Wall")
            {
                double angle=0;bool advanced=false;
                if(model.FrameObj.GetLocalAxes(m.Id,ref angle,ref advanced)==0)axis=advanced?"Advanced":$"{angle:G6}°";
                bool[] i=[],j=[];double[] a=[],b=[];
                if(model.FrameObj.GetReleases(m.Id,ref i,ref j,ref a,ref b)==0&&i.Length==6&&j.Length==6)
                    release=string.Join(",",(m.Points[0].Id==selected.Id?i:j).Select((v,k)=>(v,k)).Where(x=>x.v).Select(x=>new[]{"U1","U2","U3","R1","R2","R3"}[x.k]));
            }
            details.Rows.Add(selected.Id,m.Id,m.Label,m.Kind,m.Section,end,axis,release);
        }
        status.Text=$"Joint {selected.Id} at ({selected.X:G6}, {selected.Y:G6}, {selected.Z:G6}) m. Connections use exact object joint IDs; joint reinforcement requires design review.";
    }
    private Member[] Connected(string joint)
    {
        int n=0;int[] types=[],numbers=[];string[] ids=[];
        ModelWriteGuard.Check(model.PointObj.GetConnectivity(joint,ref n,ref types,ref ids,ref numbers),"Read joint connectivity");
        ModelWriteGuard.Require(types.Length==n&&ids.Length==n&&numbers.Length==n,"Incomplete joint connectivity.");
        var u=GravityUnits.From(model.GetPresentUnits());var list=new List<Member>();
        Pt Point(string id)
        {
            double x=0,y=0,z=0;ModelWriteGuard.Check(model.PointObj.GetCoordCartesian(id,ref x,ref y,ref z,"Global"),"Read point");
            return new(id,x*u.Metres,y*u.Metres,z*u.Metres);
        }
        for(int k=0;k<n;k++)
        {
            string id=ids[k],label="",story="",sec="";
            if(types[k]==2)
            {
                string a="",b="",auto="";eFrameDesignOrientation orientation=default;
                ModelWriteGuard.Check(model.FrameObj.GetPoints(id,ref a,ref b),"Read connected frame");
                ModelWriteGuard.Require(a==joint||b==joint,"Frame connectivity changed.");
                ModelWriteGuard.Check(model.FrameObj.GetDesignOrientation(id,ref orientation),"Read orientation");
                ModelWriteGuard.Check(model.FrameObj.GetSection(id,ref sec,ref auto),"Read section");
                ModelWriteGuard.Check(model.FrameObj.GetLabelFromName(id,ref label,ref story),"Read label");
                string kind=orientation==eFrameDesignOrientation.Column?"Column":
                    orientation==eFrameDesignOrientation.Beam?"Beam":"Frame";
                list.Add(new(id,label,kind,sec,[Point(a),Point(b)]));
            }
            else if(types[k]==5)
            {
                eAreaDesignOrientation orientation=default;bool opening=false;int count=0;string[] points=[];
                ModelWriteGuard.Check(model.AreaObj.GetDesignOrientation(id,ref orientation),"Read area orientation");
                ModelWriteGuard.Check(model.AreaObj.GetOpening(id,ref opening),"Read opening");
                if(orientation!=eAreaDesignOrientation.Wall||opening)continue;
                ModelWriteGuard.Check(model.AreaObj.GetPoints(id,ref count,ref points),"Read wall points");
                ModelWriteGuard.Require(count==points.Length&&points.Contains(joint),"Wall connectivity changed.");
                ModelWriteGuard.Check(model.AreaObj.GetProperty(id,ref sec),"Read wall section");
                ModelWriteGuard.Check(model.AreaObj.GetLabelFromName(id,ref label,ref story),"Read wall label");
                list.Add(new(id,label,"Wall",sec,points.Select(Point).ToArray()));
            }
        }
        return list.ToArray();
    }
    private static double Distance(PointF a,PointF b)=>Math.Sqrt(Math.Pow(a.X-b.X,2)+Math.Pow(a.Y-b.Y,2));
    private void JointElevation(string axis)
    {
        if(selected==null)throw new InvalidOperationException("Click a joint first.");
        ModelWriteGuard.Require(file==model.GetModelFilename(true)&&units==model.GetPresentUnits().ToString(),"Read the plan again.");
        connected=Connected(selected.Id);
        var u=GravityUnits.From(model.GetPresentUnits());var lines=new List<(Pt,Pt,string,string)>();
        Pt ReadPoint(string id)
        {
            double x=0,y=0,z=0;ModelWriteGuard.Check(model.PointObj.GetCoordCartesian(id,ref x,ref y,ref z,"Global"),"Read joint geometry");
            return new(id,x*u.Metres,y*u.Metres,z*u.Metres);
        }
        foreach(var m in connected)
        {
            string[] ids;
            if(m.Kind=="Wall")
            {
                int n=0;ids=[];ModelWriteGuard.Check(model.AreaObj.GetPoints(m.Id,ref n,ref ids),"Read wall");
                ModelWriteGuard.Require(ids.Length==n&&n>=3,"Incomplete wall.");
                for(int i=0;i<n;i++)lines.Add((ReadPoint(ids[i]),ReadPoint(ids[(i+1)%n]),m.Label,"Wall"));
            }
            else
            {
                string a="",b="";ModelWriteGuard.Check(model.FrameObj.GetPoints(m.Id,ref a,ref b),"Read frame");
                ModelWriteGuard.Require(a==selected.Id||b==selected.Id,"Connection changed. Read the plan again.");
                lines.Add((ReadPoint(a),ReadPoint(b),m.Label,m.Kind));
            }
        }
        elevationMembers=lines.ToArray();elevation=axis;jointOnly=true;drawing.Invalidate();
    }
    private (double X,double Y) ElevationPoint(Pt p)=>(elevation=="X"?p.X:p.Y,p.Z);
    private PointF ElevationProject(Pt p,Size size)
    {
        var origin=ElevationPoint(selected!);var q=ElevationPoint(p);
        double extent=Math.Max(.5,Math.Min(5,Math.Max(maxX-minX,maxY-minY)/8));
        double scale=Math.Max(0,Math.Min(size.Width-80,size.Height-65)/(2*extent));
        return new((float)(size.Width/2+(q.X-origin.X)*scale),(float)(size.Height/2-(q.Y-origin.Y)*scale));
    }
    private PointF Project(Pt p,Size size)
    {
        double x0=minX,x1=maxX,y0=minY,y1=maxY;
        if(jointOnly&&selected!=null){double radius=Math.Max(.5,Math.Min(5,Math.Max(maxX-minX,maxY-minY)/8));x0=selected.X-radius;x1=selected.X+radius;y0=selected.Y-radius;y1=selected.Y+radius;}
        double scale=Math.Max(0,Math.Min((size.Width-70)/Math.Max(x1-x0,.01),(size.Height-65)/Math.Max(y1-y0,.01)));
        return new((float)(size.Width/2+(p.X-(x0+x1)/2)*scale),(float)(size.Height/2-(p.Y-(y0+y1)/2)*scale));
    }
    private void Draw(Graphics g,Size size)
    {
        if(members.Length==0)return;g.SmoothingMode=SmoothingMode.AntiAlias;
        using var beam=new Pen(Color.SteelBlue,3);using var wall=new Pen(Color.DarkCyan,6);using var col=new SolidBrush(Color.DarkOrange);
        if(elevation.Length>0&&selected!=null)
        {
            g.DrawString($"Joint {selected.Id} · {elevation}Z elevation · schematic centreline view",Font,Brushes.MidnightBlue,8,8);
            using var column=new Pen(Color.DarkOrange,5);
            foreach(var line in elevationMembers)
            {
                var a=ElevationProject(line.A,size);var b=ElevationProject(line.B,size);
                g.DrawLine(line.Kind=="Wall"?wall:line.Kind=="Column"?column:beam,a,b);
                g.DrawString(line.Label,Font,Brushes.MidnightBlue,(a.X+b.X)/2+3,(a.Y+b.Y)/2+3);
            }
            var p=ElevationProject(selected,size);g.DrawEllipse(Pens.Red,p.X-7,p.Y-7,14,14);return;
        }
        g.DrawString($"{floor.Text} · +X right, +Y up · schematic",Font,Brushes.MidnightBlue,8,8);
        foreach(var m in members)
        {
            var a=Project(m.Points[0],size);
            if(m.Kind=="Column")g.FillRectangle(col,a.X-5,a.Y-5,10,10);
            else {var b=Project(m.Points[1],size);g.DrawLine(m.Kind=="Wall"?wall:beam,a,b);}
            var b2=Project(m.Points[^1],size);g.DrawString(m.Label,Font,Brushes.MidnightBlue,(a.X+b2.X)/2+3,(a.Y+b2.Y)/2+3);
        }
        if(selected!=null){var p=Project(selected,size);g.DrawEllipse(Pens.Red,p.X-8,p.Y-8,16,16);g.DrawString(selected.Id,Font,Brushes.Red,p.X+9,p.Y-15);}
    }
    private void Save(bool dxf)
    {
        if(members.Length==0)throw new InvalidOperationException("Read a plan first.");
        if(dxf&&elevation.Length>0)throw new InvalidOperationException("Select Joint plan or Whole plan before exporting plan DXF.");
        using var dialog=new SaveFileDialog{Filter=dxf?"DXF drawing|*.dxf":"PNG image|*.png",FileName="Detail-plan"};
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        if(!dxf){using var bmp=new Bitmap(2200,1500);using(var g=Graphics.FromImage(bmp)){g.Clear(Color.White);Draw(g,bmp.Size);}bmp.Save(dialog.FileName,ImageFormat.Png);return;}
        var s=new StringBuilder();
        void Pair(int code,object value)=>s.Append(CultureInfo.InvariantCulture,$"{code}\n{value}\n");
        Pair(0,"SECTION");Pair(2,"HEADER");Pair(9,"$INSUNITS");Pair(70,4);Pair(0,"ENDSEC");Pair(0,"SECTION");Pair(2,"ENTITIES");
        foreach(var m in members)
        {
            var a=m.Points[0];var b=m.Points[^1];
            if(m.Kind=="Column"){Pair(0,"CIRCLE");Pair(8,"COLUMN");Pair(10,a.X*1000);Pair(20,a.Y*1000);Pair(30,0);Pair(40,100);}
            else {Pair(0,"LINE");Pair(8,m.Kind.ToUpperInvariant());
                Pair(10,a.X*1000);Pair(20,a.Y*1000);Pair(30,0);Pair(11,b.X*1000);Pair(21,b.Y*1000);Pair(31,0);}
            Pair(0,"TEXT");Pair(8,"MARKS");Pair(10,(a.X+b.X)*500);Pair(20,(a.Y+b.Y)*500);Pair(40,150);
            Pair(1,new string(m.Label.Select(c=>char.IsControl(c)?' ':c).ToArray()));
        }
        Pair(0,"ENDSEC");Pair(0,"EOF");File.WriteAllText(dialog.FileName,s.ToString());
    }
    private void Run(Action action)
    {
        try{action();}catch(Exception ex){status.Text=ex.Message;MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}
