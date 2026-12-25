using System.Globalization;
using System.Windows.Forms;
using static CSiNET8PluginExample1.CadUnderlay;
using Point = CSiNET8PluginExample1.CadUnderlay.Point;

namespace CSiNET8PluginExample1;

internal static class CadUnderlayForm
{
    private sealed record Choice(Point P)
    {
        public override string ToString()=>FormattableString.Invariant($"{P.X:R}, {P.Y:R}");
    }
    public static Registration Review(IWin32Window owner,IReadOnlyDictionary<double,IReadOnlyCollection<Point>> plans)
    {
        if(plans.Count==0)throw new InvalidOperationException("No plan available for alignment.");
        using var file=new OpenFileDialog{Title="Select flattened ASCII DXF",Filter="Flattened DXF (*.dxf)|*.dxf",CheckFileExists=true};
        if(file.ShowDialog(owner)!=DialogResult.OK)throw new OperationCanceledException();
        if(new FileInfo(file.FileName).Length>25_000_000)throw new InvalidDataException("DXF exceeds supported size.");
        byte[] contents=File.ReadAllBytes(file.FileName);
        using var form=new Form{Text="CAD underlay • reviewed plan controls",Width=850,Height=560,StartPosition=FormStartPosition.CenterParent};
        var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new(12)};
        form.Controls.Add(flow);
        flow.Controls.Add(new Label{Text="Select exact model level, CAD layers/units and matching vertices. Two controls register; a third checks alignment independently. Only flattened LINE and straight LWPOLYLINE supported.",AutoSize=true,MaximumSize=new(790,0)});
        var levels=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=170};
        var layers=new TextBox{Width=280,Text="0"};
        var units=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=170};
        units.Items.AddRange(new object[]{"mm","cm","m","inch","ft"});
        var tol=new NumericUpDown{Minimum=.001M,Maximum=100,DecimalPlaces=3,Value=5,Width=100};
        void Row(string title,params System.Windows.Forms.Control[] controls){var p=new FlowLayoutPanel{AutoSize=true};p.Controls.Add(new Label{Text=title,Width=200,TextAlign=System.Drawing.ContentAlignment.MiddleLeft});p.Controls.AddRange(controls);flow.Controls.Add(p);}
        foreach(var level in plans.Keys.Order())levels.Items.Add(level);
        levels.SelectedIndex=0;units.SelectedIndex=0;
        Row("Model level (mm)",levels);Row("Selected CAD layers (comma)",layers);Row("DXF units",units);Row("Witness tolerance (mm)",tol);
        var load=new Button{Text="Read selected CAD layers",AutoSize=true};Row("",load);
        var pairs=Enumerable.Range(0,3).Select(_=>(Cad:new ComboBox{Width=270,DropDownStyle=ComboBoxStyle.DropDownList},Model:new ComboBox{Width=270,DropDownStyle=ComboBoxStyle.DropDownList})).ToArray();
        Row("Control A — CAD / model",pairs[0].Cad,pairs[0].Model);
        Row("Control B — CAD / model",pairs[1].Cad,pairs[1].Model);
        Row("Witness — CAD / model",pairs[2].Cad,pairs[2].Model);
        var status=new Label{AutoSize=true,MaximumSize=new(780,0)};flow.Controls.Add(status);
        var check=new Button{Text="Check & show alignment basis",AutoSize=true};var ok=new Button{Text="Use verified overlay",AutoSize=true,Enabled=false};Row("",check,ok);
        Drawing? drawing=null;Registration? result=null;
        void Invalidate(){result=null;ok.Enabled=false;status.Text="Alignment not checked.";}
        void Populate(ComboBox box,IEnumerable<Point> pts){box.Items.Clear();box.Items.AddRange(pts.Distinct().OrderBy(p=>p.X).ThenBy(p=>p.Y).Select(p=>(object)new Choice(p)).ToArray());}
        void UpdateModel(){foreach(var pair in pairs)Populate(pair.Model,plans[(double)levels.SelectedItem!]);Invalidate();}
        levels.SelectedIndexChanged+=(_,_)=>UpdateModel();
        UpdateModel();
        layers.TextChanged+=(_,_)=>{drawing=null;Invalidate();};
        units.SelectedIndexChanged+=(_,_)=>Invalidate();tol.ValueChanged+=(_,_)=>Invalidate();
        foreach(var pair in pairs){pair.Cad.SelectedIndexChanged+=(_,_)=>Invalidate();pair.Model.SelectedIndexChanged+=(_,_)=>Invalidate();}
        load.Click+=(_,_)=>{
            try{drawing=Read(contents,file.FileName,layers.Text.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase));
                var vertices=drawing.Lines.SelectMany(l=>new[]{l.A,l.B}).Distinct().ToArray();
                if(vertices.Length>20000)throw new InvalidDataException("Too many selectable CAD control vertices; isolate reference layers.");
                foreach(var pair in pairs)Populate(pair.Cad,vertices);
                Invalidate();status.Text=$"{drawing.Lines.Count} segments read. Choose three matching vertices.";
            }catch(Exception ex){drawing=null;Invalidate();status.Text=ex.Message;}
        };
        check.Click+=(_,_)=>{
            try{
                if(drawing==null)throw new InvalidDataException("Read selected CAD layers first.");
                var points=pairs.Select(p=>new CadUnderlay.Control((p.Cad.SelectedItem as Choice??throw new InvalidDataException("Select CAD controls.")).P,(p.Model.SelectedItem as Choice??throw new InvalidDataException("Select model controls.")).P)).ToArray();
                double level=(double)levels.SelectedItem!;
                result=Align(drawing,level,new double[]{1,10,1000,25.4,304.8}[units.SelectedIndex],(double)tol.Value,points[0],points[1],points[2],plans[level]);
                status.Text=result.Basis;ok.Enabled=true;
            }catch(Exception ex){Invalidate();status.Text=ex.Message;}
        };
        ok.Click+=(_,_)=>{form.DialogResult=DialogResult.OK;form.Close();};
        if(form.ShowDialog(owner)!=DialogResult.OK||result==null)throw new OperationCanceledException();
        return result;
    }
}

internal sealed class CadPreviewUnderlayForm : Form
{
    private readonly CheckedListBox layers=new(){Dock=DockStyle.Left,Width=205,CheckOnClick=true};
    private readonly Panel canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly ComboBox units=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=75};
    private readonly ComboBox level=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=145};
    private readonly TextBox[] coords=Enumerable.Range(0,8).Select(_=>new TextBox{Width=80}).ToArray();
    private readonly Label status=new(){AutoSize=true,Text="Open an ASCII DXF for visual-only preview. Select layers and units; no independent registration witness."};
    private readonly CheckBox omitted=new(){Text="Reviewed omitted entities",AutoSize=true,Visible=false};
    private readonly (string Name,double ElevationM)[] floors;
    private CadDrawing? drawing;
    private string name="";
    private int nextPoint;
    internal CadPreviewUnderlay? Result {get;private set;}

    internal CadPreviewUnderlayForm((string Name,double ElevationM)[] floors)
    {
        this.floors=floors;Text="CAD visual preview — NOT CHECKED";Size=new(1100,720);StartPosition=FormStartPosition.CenterParent;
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
        var ok=new Button{Text="Use visual preview (NOT CHECKED)",AutoSize=true};var cancel=new Button{Text="Cancel",DialogResult=DialogResult.Cancel};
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
            Result=CadPreviewUnderlay.Align(Math.Round(floors[level.SelectedIndex].ElevationM*1000,0,MidpointRounding.AwayFromZero),
                name,units.Text,drawing.Paths.Where(p=>layers.CheckedItems.Contains(p.Layer)),(v[0],v[1]),(v[2],v[3]),
                (v[4]*1000,v[5]*1000),(v[6]*1000,v[7]*1000));
            DialogResult=DialogResult.OK;
        });
    }
    private void Run(Action action)
    {try{action();}catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
}
