using System.Drawing.Imaging;
using System.Net;
using System.Text;
using ETABSv1;
using Stage=CSiNET8PluginExample1.SeismicConstructionPlans.Stage;

namespace CSiNET8PluginExample1;

internal sealed class StagedSequenceView : Form
{
    private readonly record struct P(double X,double Y,double Z);
    private sealed record Shape(string Group,P[] Points);
    private readonly Shape[] shapes;
    private readonly Stage[] stages;
    private readonly PictureBox canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly TrackBar stage=new(){Minimum=1,TickStyle=TickStyle.None,Width=220};
    private readonly ComboBox view=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=100};
    private readonly Label note=new(){Dock=DockStyle.Bottom,Height=48,TextAlign=ContentAlignment.MiddleLeft};
    private readonly ReportSource source;
    internal StagedSequenceView(cSapModel model,Stage[] stages,(string Name,(int Type,string Name)[] Members)[] groups)
    {
        this.stages=stages;source=ReportSource.Read(model);
        var units=GravityUnits.From(model.GetPresentUnits());
        P Point(string id)
        {
            double x=0,y=0,z=0;ModelWriteGuard.Check(model.PointObj.GetCoordCartesian(id,ref x,ref y,ref z,"Global"),"Read stage point");
            if(!double.IsFinite(x+y+z))throw new InvalidDataException("Invalid stage geometry.");
            return new(x*units.Metres,y*units.Metres,z*units.Metres);
        }
        var all=new List<Shape>();
        foreach(var g in groups.Where(g=>g.Name.Length>0))
        foreach(var (type,name) in g.Members)
        {
            if(type==1){all.Add(new(g.Name,[Point(name)]));continue;}
            int n=0;string[] pts=[];
            // Read frames and areas separately because the API uses different signatures.
            if(type==2)
            {
                string a="",b="";ModelWriteGuard.Check(model.FrameObj.GetPoints(name,ref a,ref b),"Read stage frame");
                pts=[a,b];
            }
            else if(type==5)
            {
                ModelWriteGuard.Check(model.AreaObj.GetPoints(name,ref n,ref pts),"Read stage area");
                if(n<3||pts.Length!=n)throw new InvalidDataException("Incomplete stage area.");
            }
            else throw new InvalidDataException("Stage view supports points, frames and areas.");
            all.Add(new(g.Name,pts.Select(Point).ToArray()));
        }
        shapes=all.ToArray();
        if(shapes.Length==0||source!=ReportSource.Read(model))throw new InvalidOperationException("Empty or changed stage geometry.");
        Text="Construction sequence views";Size=new(1000,700);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        stage.Maximum=stages.Length;view.Items.AddRange(["Plan XY","Elevation XZ","Elevation YZ","Axonometric"]);view.SelectedIndex=0;
        var save=new Button{Text="Save PNG…",AutoSize=true};var report=new Button{Text="Print views…",AutoSize=true};
        bar.Controls.AddRange([new Label{Text="Stage",AutoSize=true},stage,view,save,report]);Controls.AddRange([canvas,note,bar]);
        stage.ValueChanged+=(_,_)=>RefreshView();view.SelectedIndexChanged+=(_,_)=>RefreshView();
        canvas.Paint+=(_,e)=>Draw(e.Graphics,canvas.ClientSize,stage.Value-1);
        canvas.Resize+=(_,_)=>canvas.Invalidate();
        save.Click+=(_,_)=>Run(()=>
        {
            using var d=new SaveFileDialog{Filter="PNG image|*.png",FileName=$"Stage-{stage.Value}.png"};
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            using var image=ImageAt(stage.Value-1);image.Save(d.FileName,ImageFormat.Png);
        });
        report.Click+=(_,_)=>Run(()=>
        {
            using var d=new SaveFileDialog{Filter="Printable HTML|*.html",FileName="Construction-stages.html"};
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            var html=new StringBuilder("<!doctype html><meta charset='utf-8'><title>Construction stages</title><style>body{font:14px Arial}img{width:100%;max-width:900px}section{break-after:page}@page{size:A4 landscape}</style>");
            html.Append("<button onclick='window.print()'>Print / Save PDF</button>");
            string H(string s)=>WebUtility.HtmlEncode(s);
            html.Append($"<p>ETABS Helper · {H(source.Path)} · {H(source.Version)} · {DateTimeOffset.UtcNow:O} · {H(source.DiskSha256)}</p>");
            for(int i=0;i<stages.Length;i++)
            {
                using var image=ImageAt(i);using var bytes=new MemoryStream();image.Save(bytes,ImageFormat.Png);
                html.Append($"<section><h2>Stage {i+1}</h2><p>{H(Description(i))}</p><img src='data:image/png;base64,{Convert.ToBase64String(bytes.ToArray())}'/>"+
                    "<p>Planning view only. Verify construction sequence and model geometry. Engineer review required.</p></section>");
            }
            File.WriteAllText(d.FileName,html.ToString());
        });
        RefreshView();UiTheme.Apply(this);
    }
    private string Description(int i)=>$"Duration {stages[i].Duration:G} d · added {stages[i].Group} · "+
        string.Join(", ",stages[i].Patterns.Zip(stages[i].Factors,(p,f)=>$"{p}={f:G}"))+" · "+
        string.Join(", ",(stages[i].LaterLoads??[]).Select(l=>$"{l.Group}/{l.Pattern}={l.Factor:G}"));
    private void RefreshView(){note.Text="Green: added · orange: earlier group loaded · blue: present. "+Description(stage.Value-1);canvas.Invalidate();}
    private Bitmap ImageAt(int i)
    {
        var b=new Bitmap(1200,750);using var g=Graphics.FromImage(b);g.Clear(Color.White);Draw(g,b.Size,i);return b;
    }
    private void Draw(Graphics g,Size size,int index)
    {
        if(size.Width<50||size.Height<50)return;
        (double X,double Y) Project(P p)=>view.SelectedIndex switch
        {1=>(p.X,p.Z),2=>(p.Y,p.Z),3=>(p.X-.55*p.Y,p.Z+.3*p.Y),_=>(p.X,p.Y)};
        var all=shapes.SelectMany(s=>s.Points).Select(Project).ToArray();
        double minX=all.Min(p=>p.X),maxX=all.Max(p=>p.X),minY=all.Min(p=>p.Y),maxY=all.Max(p=>p.Y);
        double scale=Math.Min((size.Width-36)/Math.Max(maxX-minX,1),(size.Height-60)/Math.Max(maxY-minY,1));
        PointF Screen(P p)
        {
            var q=Project(p);return new((float)(size.Width/2d+(q.X-(minX+maxX)/2)*scale),
                (float)(size.Height/2d-(q.Y-(minY+maxY)/2)*scale));
        }
        var built=stages.Take(index+1).Select(s=>s.Group).Where(s=>s.Length>0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var loaded=(stages[index].LaterLoads??[]).Select(l=>l.Group).ToHashSet(StringComparer.OrdinalIgnoreCase);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        foreach(var s in shapes.Where(s=>built.Contains(s.Group)))
        {
            Color c=s.Group==stages[index].Group?Color.ForestGreen:loaded.Contains(s.Group)?Color.DarkOrange:Color.SteelBlue;
            using var pen=new Pen(c,2);using var fill=new SolidBrush(Color.FromArgb(35,c));
            var p=s.Points.Select(Screen).ToArray();
            if(p.Length==1){using var dot=new SolidBrush(c);g.FillEllipse(dot,p[0].X-2,p[0].Y-2,4,4);}
            else if(p.Length==2)g.DrawLine(pen,p[0],p[1]);
            else {g.FillPolygon(fill,p);g.DrawPolygon(pen,p);}
        }
        g.DrawString($"Stage {index+1} · {view.Text}",SystemFonts.DefaultFont,Brushes.MidnightBlue,8,8);
    }
    private void Run(Action action){try{action();}catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
}
