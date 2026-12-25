using System.Globalization;

namespace CSiNET8PluginExample1;

internal sealed class CadUnderlayForm : Form
{
    private readonly CheckedListBox layers=new(){Dock=DockStyle.Left,Width=205,CheckOnClick=true};
    private readonly Panel canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly ComboBox units=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=75};
    private readonly ComboBox level=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=145};
    private readonly TextBox[] coords=Enumerable.Range(0,8).Select(_=>new TextBox{Width=80}).ToArray();
    private readonly Label status=new(){AutoSize=true,Text="Open an ASCII DXF. Select layers and explicit units."};
    private readonly CheckBox omitted=new(){Text="Reviewed omitted entities",AutoSize=true,Visible=false};
    private readonly (string Name,double ElevationM)[] floors;
    private CadDrawing? drawing;
    private string name="";
    private int nextPoint;
    internal CadUnderlay? Result {get;private set;}

    internal CadUnderlayForm((string Name,double ElevationM)[] floors)
    {
        this.floors=floors;Text="CAD plan underlay";Size=new(1100,720);StartPosition=FormStartPosition.CenterParent;
        var top=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        var open=new Button{Text="Open DXF…",AutoSize=true};
        top.Controls.AddRange([open,new Label{Text="DXF units",AutoSize=true},units,new Label{Text="Storey",AutoSize=true},level,omitted]);
        units.Items.AddRange(["mm","cm","m","in","ft"]);units.SelectedIndex=0;
        foreach(var f in floors)level.Items.Add(f.Name);if(level.Items.Count>0)level.SelectedIndex=0;
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8)};
        for(int i=0;i<4;i++)
        {
            bottom.Controls.Add(new Label{Text=new[]{"CAD point 1 (X,Y)","CAD point 2 (X,Y)","Model point 1 (m)","Model point 2 (m)"}[i],AutoSize=true});
            bottom.Controls.Add(coords[2*i]);bottom.Controls.Add(coords[2*i+1]);
        }
        var ok=new Button{Text="Use alignment",AutoSize=true};var cancel=new Button{Text="Cancel",DialogResult=DialogResult.Cancel};
        bottom.Controls.AddRange([ok,cancel]);
        var message=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true};message.Controls.Add(status);
        Controls.AddRange([canvas,layers,bottom,message,top]);CancelButton=cancel;
        open.Click+=(_,_)=>Run(()=>
        {
            using var dialog=new OpenFileDialog{Filter="ASCII DXF|*.dxf"};if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            var loaded=CadDrawing.Read(dialog.FileName);drawing=loaded;name=Path.GetFileName(dialog.FileName);layers.Items.Clear();
            foreach(string l in loaded.Paths.Select(p=>p.Layer).Distinct().Order())layers.Items.Add(l,true);
            omitted.Visible=loaded.Omitted.Length>0;omitted.Checked=false;nextPoint=0;
            foreach(var c in coords)c.Clear();
            status.Text=$"Click two CAD points or enter coordinates. {loaded.Paths.Length} paths. "+
                (loaded.Omitted.Length==0?"No omitted entities.":"Omitted: "+string.Join(", ",loaded.Omitted.Take(8))+(loaded.Omitted.Length>8?" …":""));
            canvas.Invalidate();
        });
        layers.ItemCheck+=(_,_)=>BeginInvoke((Action)(()=>canvas.Invalidate()));
        (double Scale,double X,double Y) View()
        {
            var pts=(drawing?.Paths??[]).Where(p=>layers.CheckedItems.Contains(p.Layer)).SelectMany(p=>p.Points).ToArray();
            if(pts.Length==0||canvas.Width<20||canvas.Height<20)return (1,0,0);
            double x=pts.Min(p=>p.X),y=pts.Max(p=>p.Y),w=pts.Max(p=>p.X)-x,h=y-pts.Min(p=>p.Y);
            double scale=Math.Min((canvas.Width-16)/Math.Max(w,1e-9),(canvas.Height-16)/Math.Max(h,1e-9));
            return(scale,8-x*scale,8+y*scale);
        }
        canvas.Paint+=(_,e)=>
        {
            var (s,x,y)=View();if(drawing==null)return;
            foreach(var path in drawing.Paths.Where(p=>layers.CheckedItems.Contains(p.Layer)))
            {
                var pts=path.Points.Select(p=>new PointF((float)(p.X*s+x),(float)(y-p.Y*s))).ToList();
                if(path.Closed)pts.Add(pts[0]);if(pts.Count>1)e.Graphics.DrawLines(Pens.Teal,pts.ToArray());
            }
        };
        canvas.Resize+=(_,_)=>canvas.Invalidate();
        canvas.MouseClick+=(_,e)=>
        {
            if(drawing==null)return;var (s,x,y)=View();if(!double.IsFinite(s)||s<=0)return;
            coords[2*nextPoint].Text=((e.X-x)/s).ToString("R",CultureInfo.InvariantCulture);
            coords[2*nextPoint+1].Text=((y-e.Y)/s).ToString("R",CultureInfo.InvariantCulture);nextPoint=1-nextPoint;
        };
        ok.Click+=(_,_)=>Run(()=>
        {
            if(drawing==null||level.SelectedIndex<0||omitted.Visible&&!omitted.Checked)
                throw new InvalidDataException("Load a DXF, select a storey and review omitted entities.");
            double[] v=coords.Select(c=>double.TryParse(c.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)
                ?n:throw new InvalidDataException("Enter all eight finite control coordinates.")).ToArray();
            Result=CadUnderlay.Align(Math.Round(floors[level.SelectedIndex].ElevationM*1000,0,MidpointRounding.AwayFromZero),
                name,units.Text,drawing.Paths.Where(p=>layers.CheckedItems.Contains(p.Layer)),(v[0],v[1]),(v[2],v[3]),
                (v[4]*1000,v[5]*1000),(v[6]*1000,v[7]*1000));
            DialogResult=DialogResult.OK;
        });
    }
    private void Run(Action action)
    {try{action();}catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
}
