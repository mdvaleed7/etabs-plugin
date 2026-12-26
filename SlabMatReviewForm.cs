using System.ComponentModel;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using static CSiNET8PluginExample1.SlabMatReview;
namespace CSiNET8PluginExample1;

internal sealed class SlabMatReviewForm:Form
{
    private sealed class Input
    {
        [Category("Identity")]public string PanelId{get;set;}="";
        [Category("Identity")]public string Story{get;set;}="";
        [Category("Identity")]public string Property{get;set;}="";
        [Category("Identity")]public string ModelSha256{get;set;}="";
        [Category("Identity")]public string AdoptedCode{get;set;}="IS 456:2000 (confirm amendments)";
        [Category("Review")]public string GeometryBasis{get;set;}="";
        [Category("Review")]public string AxisAndSignBasis{get;set;}="";
        [Category("Review")]public string ExactSupportIdsAndBasis{get;set;}="";
        [Category("Review")]public string ActionType{get;set;}="";
        [Category("Geometry"),Description("Actual rectangular outer reviewed panel extent in local X, not clear or centreline span")]public double PanelXmm{get;set;}
        [Category("Geometry"),Description("Actual rectangular outer reviewed panel extent in local Y, not clear or centreline span")]public double PanelYmm{get;set;}
        [Category("Geometry")]public double ThicknessMm{get;set;}
        [Category("Geometry")]public double ClearCoverMm{get;set;}
        [Category("Geometry")]public double MinimumClearMm{get;set;}
        [Category("Materials")]public double FckMPa{get;set;}
        [Category("Materials")]public double FyMPa{get;set;}
        [Category("Materials")]public double RebarDensityKgM3{get;set;}=7850;
    }
    private readonly Input input=new();
    private readonly PropertyGrid props=new(){Dock=DockStyle.Fill,ToolbarVisible=false};
    private readonly TextBox roster=Box(),actions=Box(),mat=Box();
    private readonly DataGridView schedule=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly PictureBox canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=70};
    private readonly CheckBox reviewed=new(){Text="I reviewed full rectangular beam-supported geometry (no openings), complete signed concurrent action roster, effective moment transformation, all steel/spacing requirements and cut basis.",AutoSize=true,MaximumSize=new Size(1000,0)};
    private readonly Button export=new(){Text="Export SVG + DXF + XLSX review ZIP…",AutoSize=true,Enabled=false};
    private readonly CheckBox openingMode=new(){Text="Actual slab has reviewed interior openings — build UNCUT baseline only",AutoSize=true};
    private readonly Button openingReview=new(){Text="Openings / clip and trim…",AutoSize=true,Enabled=false};
    private Result? result;
    private static TextBox Box()=>new(){Dock=DockStyle.Fill,Multiline=true,ScrollBars=ScrollBars.Both,WordWrap=false,Font=new Font("Consolas",10)};
    internal SlabMatReviewForm(SlabData? slab=null)
    {
        Text="Slab design demand and reinforcement detailing review — IS primary";Size=new(1300,810);MinimumSize=new(900,650);StartPosition=FormStartPosition.CenterParent;
        if(slab!=null){input.PanelId=slab.Name;input.Story=slab.StoryName;input.Property=slab.SourceProperty;input.ThicknessMm=slab.ModelThickness;input.FckMPa=slab.Fck;input.FyMPa=slab.Fy;input.ClearCoverMm=slab.Cover;}
        props.SelectedObject=input;
        var tabs=new TabControl{Dock=DockStyle.Fill};
        void Tab(string title,Control c,string help){tabs.TabPages.Add(new TabPage(title){Controls={c,new Label{Dock=DockStyle.Top,Height=75,Text=help}}});}
        Tab("Exact expected action roster",roster,"One exact case/step/strip/station identity per line from the reviewed result export. No envelope-only rows or mixed step maxima.");
        Tab("Signed concurrent actions",actions,"TAB-separated: exact roster key | transformed Mx kNm/m | My kNm/m | Vx kN/m | Vy kN/m | XB Ast | XT Ast | YB Ast | YT Ast (mm²/m) | independent design evidence. Positive moment = bottom tension. Include reviewed twisting transformation. No inferred coefficients.");
        Tab("Four reviewed mat inputs",mat,"TAB-separated: mat ID | diameter mm | maximum pitch mm | required minimum steel mm²/m | reviewed total cut mm or NA | exact basis. IDs XB, XT, YB, YT. X outer on each face, Y inner, layers contact at crossings. Full-width uniform mats.");
        mat.Text="XB\t\t\t\tNA\t\r\nXT\t\t\t\tNA\t\r\nYB\t\t\t\tNA\t\r\nYT\t\t\t\tNA\t";
        Tab("Reinforcement schedule",schedule,Notice);
        Tab("Physical bar plans",canvas,"Bottom left, top right. Red X bars, blue Y bars. Actual equalized pitch and count, in-panel extents only. NOT FOR CONSTRUCTION.");
        var fields=new TabControl{Dock=DockStyle.Left,Width=335};fields.TabPages.Add(new TabPage("Actual panel basis"){Controls={props}});
        var controls=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(5)};var build=new Button{Text="Calculate reviewed steel and detail",AutoSize=true};controls.Controls.AddRange([openingMode,reviewed,build,export,openingReview]);
        build.Click+=(_,_)=>{try{Clear(false);result=Build(new(input.PanelId,input.Story,input.Property,input.ModelSha256,input.AdoptedCode,input.GeometryBasis,input.AxisAndSignBasis,input.ExactSupportIdsAndBasis,input.ActionType,input.PanelXmm,input.PanelYmm,input.ThicknessMm,input.ClearCoverMm,input.FckMPa,input.FyMPa,input.MinimumClearMm,input.RebarDensityKgM3,reviewed.Checked,openingMode.Checked),
            Rows(roster).Select(a=>a.Length==1?a[0]:throw new InvalidDataException("One identity per line.")).ToArray(),
            Rows(actions).Select(a=>a.Length==10?new ActionRow(a[0],D(a[1]),D(a[2]),D(a[3]),D(a[4]),D(a[5]),D(a[6]),D(a[7]),D(a[8]),a[9]):throw new InvalidDataException("Each action row has 10 tab-separated fields.")).ToArray(),
            Rows(mat).Select(a=>a.Length==6?new MatInput(a[0],D(a[1]),D(a[2]),D(a[3]),a[4]=="NA"?null:D(a[4]),a[5]):throw new InvalidDataException("Each mat row has 6 tab-separated fields.")).ToArray());
            schedule.DataSource=result.Schedule;canvas.Invalidate();tabs.SelectedIndex=3;export.Enabled=!openingMode.Checked;openingReview.Enabled=openingMode.Checked;status.Text=openingMode.Checked?"UNCUT opening baseline only; use opening/trim route; export blocked.":"Four mats meet supplied steel/spacing basis only. Code strength, shear, deflection, crack width, corner/lap/anchorage NOT CHECKED.";
        }catch(Exception ex){status.Text=ex.Message;}};
        openingMode.CheckedChanged+=(_,_)=>{reviewed.Text=openingMode.Checked?"Reviewed actual opening-specific geometry, complete signed action roster and steel outside openings. Uncut grid is baseline ONLY.":"I reviewed full rectangular beam-supported geometry (no openings), complete signed concurrent action roster, effective moment transformation, all steel/spacing requirements and cut basis.";Clear();};
        openingReview.Click+=(_,_)=>{if(result!=null&&result.Panel.OpeningBase){using var review=new SlabOpeningForm(result);review.ShowDialog(this);}};
        export.Click+=(_,_)=>{try{if(result!=null)Save(result);}catch(Exception ex){status.Text=ex.Message;}};
        props.PropertyValueChanged+=(_,_)=>Clear();roster.TextChanged+=(_,_)=>Clear();actions.TextChanged+=(_,_)=>Clear();mat.TextChanged+=(_,_)=>Clear();reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear(false);};
        canvas.Paint+=(_,e)=>PaintPlans(e.Graphics);canvas.Resize+=(_,_)=>canvas.Invalidate();
        Controls.AddRange([tabs,fields,controls,status]);status.Text=slab==null?"Enter actual model/panel evidence. No native model writes.":$"Selected screening panel {slab.Name}. Source spans Lx {slab.Lx:0} / Ly {slab.Ly:0} mm are hints only, NOT outer panel extents. Review actual geometry.";
    }
    private static string[][] Rows(TextBox t)=>t.Lines.Where(l=>!string.IsNullOrWhiteSpace(l)).Select(l=>l.Split('\t').Select(v=>v.Trim()).ToArray()).ToArray();
    private static double D(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double d)&&double.IsFinite(d)?d:throw new InvalidDataException("Supply finite numbers (decimal point, no thousands separator); NA only for cut.");
    private void Clear(bool uncheck=true){if(uncheck)reviewed.Checked=false;result=null;schedule.DataSource=null;export.Enabled=false;openingReview.Enabled=false;canvas.Invalidate();}
    private void PaintPlans(Graphics g)
    {
        if(result==null)return;var p=result.Panel;double gap=Math.Max(500,p.X*.15),w=2*p.X+gap;
        double k=Math.Max(.001,Math.Min((canvas.Width-40)/w,(canvas.Height-80)/p.Y));
        foreach(var l in Drawing(result)){using var pen=new Pen(l.Layer.EndsWith("PANEL")?Color.Black:l.Layer.StartsWith("X")?Color.Firebrick:Color.SteelBlue);g.DrawLine(pen,(float)(20+l.X*k),(float)(45+(p.Y-l.Y)*k),(float)(20+l.X2*k),(float)(45+(p.Y-l.Y2)*k));}
        g.DrawString((p.OpeningBase?"UNCUT BASELINE — ":"BOTTOM — ")+p.Id,Font,Brushes.Black,20,15);g.DrawString("TOP — NOT FOR CONSTRUCTION",Font,Brushes.Black,(float)(20+(p.X+gap)*k),15);
    }
    private void Save(Result r)
    {
        using var d=new SaveFileDialog{Filter="Slab review package (*.zip)|*.zip",FileName="Slab-Reviewed-Draft.zip"};
        if(d.ShowDialog(this)!=DialogResult.OK)return;
        // Generate the whole package before replacing a destination selected by the reviewer.
        using var buffer=new MemoryStream();SlabMatPackage.Write(buffer,r);
        string temp=d.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllBytes(temp,buffer.ToArray());File.Move(temp,d.FileName,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
        status.Text="Draft SVG/DXF/XLSX/HTML review package saved. No model changes.";
    }
}
