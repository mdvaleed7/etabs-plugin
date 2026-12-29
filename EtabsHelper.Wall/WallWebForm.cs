using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Text;
using static CSiNET8PluginExample1.WallWebReview;
namespace CSiNET8PluginExample1;
internal sealed class WallWebForm:Form
{
    private sealed class Inputs
    {
        [Category("Wall")]public string Mark{get;set;}="W1";
        [Category("Wall")]public double LengthMm{get;set;}=3000;
        [Category("Wall")]public double ThicknessMm{get;set;}=300;
        [Category("Wall")]public int HeightMm{get;set;}=3000;
        [Category("Wall")]public double LeftWidthMm{get;set;}=500;
        [Category("Wall")]public double RightWidthMm{get;set;}=650;
        [Category("Web")]public double CoverMm{get;set;}=40;
        [Category("Web")]public double MinimumClearMm{get;set;}=25;
        [Category("Web")]public int VerticalDiaMm{get;set;}=16;
        [Category("Web")]public int HorizontalDiaMm{get;set;}=12;
        [Category("Web")]public double VerticalPitchMm{get;set;}=180;
        [Category("Web")]public double HorizontalPitchMm{get;set;}=200;
        [Category("Web")]public double VerticalEdgeOffsetMm{get;set;}=60;
        [Category("Web")]public double VerticalEndOffsetMm{get;set;}=55;
        [Category("Web")]public double HorizontalEndOffsetMm{get;set;}=55;
        [Category("Web")]public double HorizontalEdgeOffsetMm{get;set;}=60;
        [Category("Web")]public double VerticalFaceOffsetMm{get;set;}=70;
        [Category("Web")]public double HorizontalFaceOffsetMm{get;set;}=46;
        [Category("Cuts")]public double DensityKgM3{get;set;}=7850;
        [Category("Cuts"),Description("0 means not supplied; no cut or mass is invented")]public double VerticalCutMm{get;set;}
        [Category("Cuts")]public string VerticalCutBasis{get;set;}="";
        [Category("Cuts"),Description("0 means not supplied; no cut or mass is invented")]public double HorizontalCutMm{get;set;}
        [Category("Cuts")]public string HorizontalCutBasis{get;set;}="";
        [Category("Review")]public string ActualSourceRevision{get;set;}="";
    }
    private sealed class CageInput
    {
        public int Across{get;set;}=4;public int Down{get;set;}=3;public int InitialDiaMm{get;set;}=20;
        public int HoopCoverMm{get;set;}=40;public int HoopDiaMm{get;set;}=10;
        public int EndZoneLengthMm{get;set;}=600;public int EndPitchMm{get;set;}=100;public int MidPitchMm{get;set;}=150;public bool FullHeight{get;set;}
    }
    private readonly Inputs input=new();private readonly CageInput leftInput=new(),rightInput=new();
    private readonly PropertyGrid wall=new(){Dock=DockStyle.Fill,ToolbarVisible=false},lp=new(){Dock=DockStyle.Fill,ToolbarVisible=false},rp=new(){Dock=DockStyle.Fill,ToolbarVisible=false};
    private readonly PictureBox canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly DataGridView table=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=65};
    private readonly CheckBox reviewed=new(){Text="I reviewed actual wall geometry, both cages, web layout and cut basis",AutoSize=true};
    private readonly Button export=new(){Text="Export HTML / SVG / DXF…",AutoSize=true,Enabled=false},qty=new(){Text="Export quantities + basis…",AutoSize=true,Enabled=false};
    private MixedPerimeterReview.Result? lc,rc;private Result? result;
    internal Result? Accepted {get;private set;}
    internal Result? AcceptedResult => Accepted;
    public WallWebForm(bool acceptForGroup):this(null,null,null,acceptForGroup){}
    public WallWebForm(string? mark=null,string? source=null,Result? saved=null,bool acceptForGroup=false)
    {
        if(mark!=null){input.Mark=mark;input.ActualSourceRevision=source??"";}
        if(saved!=null)
        {
            var g=saved.Geometry;var w=saved.Inputs;
            input.LengthMm=g.Length;input.ThicknessMm=g.Thickness;input.HeightMm=checked((int)g.Height);
            input.LeftWidthMm=g.Left;input.RightWidthMm=g.Right;input.CoverMm=w.Cover;input.MinimumClearMm=w.MinimumClear;
            input.VerticalDiaMm=w.VerticalDia;input.HorizontalDiaMm=w.HorizontalDia;
            input.VerticalPitchMm=w.VerticalPitch;input.HorizontalPitchMm=w.HorizontalPitch;
            input.VerticalEdgeOffsetMm=w.VerticalEdgeOffset;input.HorizontalEdgeOffsetMm=w.HorizontalEdgeOffset;
            input.VerticalEndOffsetMm=w.VerticalEndOffset;input.HorizontalEndOffsetMm=w.HorizontalEndOffset;
            input.VerticalFaceOffsetMm=w.VerticalFaceOffset;input.HorizontalFaceOffsetMm=w.HorizontalFaceOffset;
            input.DensityKgM3=w.Density;input.VerticalCutMm=w.VerticalCut.Length??0;input.HorizontalCutMm=w.HorizontalCut.Length??0;
            input.VerticalCutBasis=w.VerticalCut.Evidence;input.HorizontalCutBasis=w.HorizontalCut.Evidence;
            static void LoadCage(CageInput c,MixedPerimeterReview.Result cage)
            {
                var a=cage.Geometry;c.Across=a.Across;c.Down=a.Down;c.InitialDiaMm=cage.Points[0].D;
                c.HoopCoverMm=a.HoopCover;c.HoopDiaMm=a.Hoop;c.EndZoneLengthMm=a.End;
                c.EndPitchMm=a.EndPitch;c.MidPitchMm=a.MidPitch;c.FullHeight=a.FullHeight;
            }
            lc=saved.Left;rc=saved.Right;LoadCage(leftInput,lc);LoadCage(rightInput,rc);
        }
        Text="Full rectangular wall • two boundary cages and web review";
        Size=new(1320,800);MinimumSize=new(900,620);StartPosition=FormStartPosition.CenterParent;
        wall.SelectedObject=input;lp.SelectedObject=leftInput;rp.SelectedObject=rightInput;
        var fields=new TabControl{Dock=DockStyle.Left,Width=390};
        fields.TabPages.Add(new TabPage("Wall / web inputs"){Controls={wall}});
        fields.TabPages.Add(new TabPage("Left cage inputs"){Controls={lp}});
        fields.TabPages.Add(new TabPage("Right cage inputs"){Controls={rp}});
        var views=new TabControl{Dock=DockStyle.Fill};views.TabPages.Add(new TabPage("Section and elevation"){Controls={canvas}});views.TabPages.Add(new TabPage("Quantities"){Controls={table}});
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(6)};
        void Btn(string title,Action work){var b=new Button{Text=title,AutoSize=true};b.Click+=(_,_)=>{try{work();}catch(Exception ex){status.Text=ex.Message;}};buttons.Controls.Add(b);}
        Btn("Review left mixed cage…",()=>EditCage(true));Btn("Review right mixed cage…",()=>EditCage(false));
        buttons.Controls.Add(reviewed);Btn("Build full wall",()=>{Clear(false);if(lc==null||rc==null)throw new InvalidDataException("Review both distinct cages first.");
            result=Build(new(input.Mark,input.LengthMm,input.ThicknessMm,input.HeightMm,input.LeftWidthMm,input.RightWidthMm),lc,rc,
                new(input.CoverMm,input.MinimumClearMm,input.VerticalDiaMm,input.HorizontalDiaMm,input.VerticalPitchMm,input.HorizontalPitchMm,input.VerticalEdgeOffsetMm,
                    input.VerticalEndOffsetMm,input.HorizontalEndOffsetMm,input.HorizontalEdgeOffsetMm,input.VerticalFaceOffsetMm,input.HorizontalFaceOffsetMm,input.DensityKgM3,
                    new(input.VerticalCutMm==0?null:input.VerticalCutMm,input.VerticalCutBasis),new(input.HorizontalCutMm==0?null:input.HorizontalCutMm,input.HorizontalCutBasis),
                    input.ActualSourceRevision,reviewed.Checked));
            table.DataSource=result.Schedule;canvas.Invalidate();export.Enabled=qty.Enabled=true;status.Text=$"{result.WebBars.Length} reviewed web runs, {lc.Points.Length} left / {rc.Points.Length} right boundary bars. Geometry and independent cuts only. Anchorage and code approval held.";});
        if(mark!=null)Btn("Use wall in schedule",()=>{
            if(result==null||result.Geometry.Mark!=mark||result.Inputs.Source!=source)
                throw new InvalidDataException("Build and review this member with the original mark and source first.");
            Accepted=result;DialogResult=DialogResult.OK;Close();
        });
        else if(acceptForGroup)Btn("Use reviewed full wall in group",()=>{
            if(result==null)throw new InvalidDataException("Build current reviewed full wall first.");
            Accepted=result;DialogResult=DialogResult.OK;Close();
        });
        buttons.Controls.AddRange([export,qty]);qty.Click+=(_,_)=>{if(result!=null)ScheduleExport.Save(this,result.Schedule,result.Basis);};export.Click+=(_,_)=>Save();
        wall.PropertyValueChanged+=(_,e)=>{string? field=e.ChangedItem?.PropertyDescriptor?.Name;if(field is null or nameof(Inputs.Mark) or nameof(Inputs.LengthMm) or nameof(Inputs.ThicknessMm) or nameof(Inputs.HeightMm) or nameof(Inputs.LeftWidthMm) or nameof(Inputs.RightWidthMm) or nameof(Inputs.ActualSourceRevision)){lc=rc=null;}Clear();};lp.PropertyValueChanged+=(_,_)=>{lc=null;Clear();};rp.PropertyValueChanged+=(_,_)=>{rc=null;Clear();};
        reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear(false);};
        canvas.Paint+=(_,e)=>PaintWall(e.Graphics);canvas.Resize+=(_,_)=>canvas.Invalidate();Controls.AddRange([views,fields,buttons,status]);
        status.Text=saved!=null?"Restored both boundary cages and web. Review the stored cuts and arrangement again.":"Illustrative trial numbers only: replace with actual geometry and independent basis; review both boundary cages. No model assignments.";
    }
    private void Clear(bool uncheck=true){if(uncheck)reviewed.Checked=false;result=null;table.DataSource=null;export.Enabled=qty.Enabled=false;canvas.Invalidate();}
    private void EditCage(bool left)
    {
        var c=left?leftInput:rightInput;double width=left?input.LeftWidthMm:input.RightWidthMm;
        var geo=new MixedPerimeterReview.Geometry(input.Mark+(left?"-LEFT":"-RIGHT"),"WallBoundary",width,input.ThicknessMm,c.Across,c.Down,0,c.HoopCoverMm,c.HoopDiaMm,input.HeightMm,c.EndZoneLengthMm,c.EndPitchMm,c.MidPitchMm,c.FullHeight);
        int count=MixedPerimeterReview.Count(geo);if(count is <4 or >200)throw new InvalidDataException("Provide valid boundary cage bar counts.");
        var old=left?lc:rc;var diameters=old!=null&&old.Geometry==geo?old.Points.Select(p=>p.D).ToArray():Enumerable.Repeat(c.InitialDiaMm,count).ToArray();
        using var d=new MixedPerimeterForm(geo,diameters,input.ActualSourceRevision,"Use reviewed cage in wall",old?.Geometry==geo?old.Inputs:null);
        if(d.ShowDialog(this)!=DialogResult.OK||d.AcceptedResult==null)return;
        if(left)lc=d.AcceptedResult;else rc=d.AcceptedResult;Clear();status.Text=$"Left cage {(lc==null?"pending":"reviewed")} | Right cage {(rc==null?"pending":"reviewed")}. Web and full wall review still required.";
    }
    private void PaintWall(Graphics g)
    {
        if(result==null)return;g.SmoothingMode=SmoothingMode.AntiAlias;var w=result.Geometry;
        double h=w.Height+w.Thickness+Math.Max(300,w.Thickness),k=Math.Max(.01,Math.Min((canvas.Width-140)/w.Length,(canvas.Height-120)/h));
        PointF P(double x,double y)=>new((float)((canvas.Width-w.Length*k)/2+x*k),(float)((canvas.Height+h*k)/2-y*k));
        foreach(var l in Drawing(result))
        {
            var a=P(l.X,l.Y);var b=P(l.X2,l.Y2);Color color=l.Layer.StartsWith("LEFT")?Color.Firebrick:l.Layer.StartsWith("RIGHT")?Color.MediumPurple:l.Layer.StartsWith("WEB")?Color.SteelBlue:Color.Black;
            using var pen=new Pen(color){DashStyle=l.Layer.EndsWith("FAR")?DashStyle.Dash:DashStyle.Solid};
            if(l.Circle){float radius=(float)(l.Radius*k);using var brush=new SolidBrush(color);g.FillEllipse(brush,a.X-radius,a.Y-radius,2*radius,2*radius);}else g.DrawLine(pen,a,b);
        }
        foreach(var note in Dimensions(result)){var p=P(note.X,note.Y);g.DrawString(note.Text,Font,Brushes.Black,p);}
        g.DrawString(w.Mark+" • Section below / Elevation above • NOT FOR CONSTRUCTION",Font,Brushes.Black,10,10);
    }
    private void Save()
    {
        if(result==null)return;using var d=new SaveFileDialog{Filter="Printable HTML|*.html|Standalone SVG|*.svg|DXF millimetres|*.dxf",FileName="reviewed-wall"};
        if(d.ShowDialog(this)!=DialogResult.OK)return;
        var extension=d.FilterIndex switch{1=>".html",2=>".svg",_=>".dxf"};
        if(!Path.GetExtension(d.FileName).Equals(extension,StringComparison.OrdinalIgnoreCase)){status.Text="Use selected file extension.";return;}
        string temp=Path.Combine(Path.GetDirectoryName(d.FileName)!,Path.GetRandomFileName());
        try{File.WriteAllText(temp,d.FilterIndex switch{1=>Html(result),2=>Svg(result),_=>Dxf(result)},new UTF8Encoding(false));File.Move(temp,d.FileName,true);}
        catch(Exception ex){status.Text=ex.Message;}finally{File.Delete(temp);}
    }
}
