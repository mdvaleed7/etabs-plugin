using System.ComponentModel;
using System.Globalization;
using static CSiNET8PluginExample1.SlabCantileverReview;
namespace CSiNET8PluginExample1;
internal sealed class SlabCantileverForm:Form
{
    private sealed class Input
    {
        [Category("Source")]public string Id{get;set;}="";
        [Category("Source")]public string Story{get;set;}="";
        [Category("Source")]public string Property{get;set;}="";
        [Category("Source")]public string SavedModelSha256{get;set;}="";
        [Category("Source")]public string AdoptedCode{get;set;}="IS 456:2000 (confirm amendments)";
        [Category("Support")]public string ExactRootSupportId{get;set;}="";
        [Category("Support")]public string FixityAndFreeEdgesBasis{get;set;}="";
        [Category("Support")]public string AxesAndSignBasis{get;set;}="";
        [Category("Geometry")]public string ReviewedGeometryBasis{get;set;}="";
        [Category("Geometry"),Description("Clear root face to actual free tip; panel local +X")]public double ClearCantileverMm{get;set;}
        [Category("Geometry")]public double WidthMm{get;set;}
        [Category("Geometry")]public double ThicknessMm{get;set;}
        [Category("Geometry"),Description("Actual available straight support width behind root, not beam depth")]public double SupportWidthMm{get;set;}
        [Category("Geometry")]public double ClearCoverMm{get;set;}
        [Category("Geometry")]public double MinimumClearMm{get;set;}
        [Category("Material")]public double FckMPa{get;set;}
        [Category("Material")]public double FyMPa{get;set;}
        [Category("Material")]public double DensityKgM3{get;set;}=7850;
        [Category("Serviceability")]public string SlsCase{get;set;}="";
        [Category("Serviceability")]public double SignedTipDisplacementMm{get;set;}
        [Category("Serviceability")]public double ReviewedLimitMm{get;set;}
        [Category("Serviceability")]public string DisplacementAndLimitBasis{get;set;}="";
    }
    private readonly Input input=new();private readonly PropertyGrid props=new(){Dock=DockStyle.Fill,ToolbarVisible=false};
    private readonly TextBox roster=Box(),actions=Box(),mats=Box();
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=70};
    private readonly CheckBox reviewed=new(){Text="Reviewed actual fixed root, three free edges, no openings, support clearances, signed action and independently supplied criteria.",AutoSize=true};
    private readonly Button save=new(){Text="Export SVG/DXF/XLSX/HTML ZIP…",AutoSize=true,Enabled=false};
    private readonly PictureBox canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly DataGridView grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private Result? result;
    private static TextBox Box()=>new(){Dock=DockStyle.Fill,Multiline=true,WordWrap=false,ScrollBars=ScrollBars.Both,Font=new Font("Consolas",10)};
    internal SlabCantileverForm(SlabData? slab=null)
    {
        Text="Cantilever slab: root / free tip / top main bars";Size=new(1250,800);MinimumSize=new(850,620);StartPosition=FormStartPosition.CenterParent;
        if(slab!=null){input.Id=slab.Name;input.Story=slab.StoryName;input.Property=slab.SourceProperty;input.ThicknessMm=slab.ModelThickness;input.FckMPa=slab.Fck;input.FyMPa=slab.Fy;input.ClearCoverMm=slab.Cover;}
        props.SelectedObject=input;
        var tabs=new TabControl{Dock=DockStyle.Fill};
        void Add(string title,Control c,string explanation)=>tabs.TabPages.Add(new TabPage(title){Controls={c,new Label{Text=explanation,Dock=DockStyle.Top,Height=80}}});
        Add("Exact case/step/root strip roster",roster,"One exact identity per line, e.g. ULS1/static/root X strip. Include all relevant signed load reversals.");
        Add("Concurrent signed root actions",actions,"TSV: exact key | M kNm/m (negative hogging) | upward V kN/m | XT/XB/YT/YB independently required As mm²/m | optional uniform downward pressure kN/m² or NA | optional tip downward line load kN/m or NA | review source. Optional statics is signed pure 1m isolated strip only, not ETABS decomposition.");
        Add("Four mats / straight development",mats,"TSV: mat ID | dia mm | max pitch mm | minimum steel mm²/m | actual straight root embed mm or NA | reviewed required straight development mm or NA | basis. XT/XB require embed and development; YT/YB transverse no root embed. X outer each face.");
        mats.Text="XT\t\t\t\t\t\t\r\nYT\t\t\t\tNA\tNA\t\r\nXB\t\t\t\t\t\t\r\nYB\t\t\t\tNA\tNA\t";
        Add("Schedule",grid,Notice);Add("Top, bottom and section",canvas,"Top left / bottom right / longitudinal section below. Red top X main extends into root, blue bottom X, purple transverse. No shaped anchor or support cage drawn.");
        var fields=new TabControl{Dock=DockStyle.Left,Width=335};fields.TabPages.Add(new TabPage("Geometry and review"){Controls={props}});
        var top=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(4)};var build=new Button{Text="Review and calculate detail",AutoSize=true};top.Controls.AddRange([reviewed,build,save]);
        build.Click+=(_,_)=>{try{Clear(false);
            Service? service=input.SlsCase.Trim()==""&&input.DisplacementAndLimitBasis.Trim()==""&&input.SignedTipDisplacementMm==0&&input.ReviewedLimitMm==0?null:new(input.SlsCase,input.SignedTipDisplacementMm,input.ReviewedLimitMm,input.DisplacementAndLimitBasis);
            result=Build(new(input.Id,input.Story,input.Property,input.SavedModelSha256,input.AdoptedCode,input.ReviewedGeometryBasis,input.ExactRootSupportId,input.FixityAndFreeEdgesBasis,input.AxesAndSignBasis,input.ClearCantileverMm,input.WidthMm,input.ThicknessMm,input.SupportWidthMm,input.ClearCoverMm,input.FckMPa,input.FyMPa,input.MinimumClearMm,input.DensityKgM3,reviewed.Checked),
                Rows(roster).Select(a=>a.Length==1?a[0]:throw new InvalidDataException("One identity per line.")).ToArray(),
                Rows(actions).Select(a=>a.Length==10?new Row(a[0],D(a[1]),D(a[2]),D(a[3]),D(a[4]),D(a[5]),D(a[6]),Optional(a[7]),Optional(a[8]),a[9]):throw new InvalidDataException("10 fields per action row.")).ToArray(),
                Rows(mats).Select(a=>a.Length==7?new MatInput(a[0],D(a[1]),D(a[2]),D(a[3]),Optional(a[4]),Optional(a[5]),a[6]):throw new InvalidDataException("7 fields per mat row.")).ToArray(),service);
            grid.DataSource=result.Schedule;canvas.Invalidate();save.Enabled=true;tabs.SelectedIndex=3;
            status.Text="Root / free tip layout meets supplied geometric and steel/straight development requirements only. Actual code, support fixity, capacity and serviceability NOT CHECKED.";
        }catch(Exception ex){status.Text=ex.Message;}};
        save.Click+=(_,_)=>{try{if(result!=null)Export(result);}catch(Exception ex){status.Text=ex.Message;}};
        props.PropertyValueChanged+=(_,_)=>Clear();roster.TextChanged+=(_,_)=>Clear();actions.TextChanged+=(_,_)=>Clear();mats.TextChanged+=(_,_)=>Clear();reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear(false);};
        canvas.Paint+=(_,e)=>PaintDrawing(e.Graphics);canvas.Resize+=(_,_)=>canvas.Invalidate();
        Controls.AddRange([tabs,fields,top,status]);status.Text="Enter reviewed actual rectangular cantilever geometry; no native model edits.";
    }
    static string[][] Rows(TextBox t)=>t.Lines.Where(l=>!string.IsNullOrWhiteSpace(l)).Select(l=>l.Split('\t').Select(v=>v.Trim()).ToArray()).ToArray();
    static double D(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double d)&&double.IsFinite(d)?d:throw new InvalidDataException("Use finite decimal values or NA where specified.");
    static double? Optional(string s)=>s=="NA"?null:D(s);
    private void Clear(bool uncheck=true){if(uncheck)reviewed.Checked=false;result=null;grid.DataSource=null;save.Enabled=false;canvas.Invalidate();}
    private void PaintDrawing(Graphics g)
    {
        if(result==null)return;var ls=Drawing(result);double minx=ls.Min(l=>Math.Min(l.X,l.X2)),maxx=ls.Max(l=>Math.Max(l.X,l.X2)),miny=ls.Min(l=>Math.Min(l.Y,l.Y2)),maxy=ls.Max(l=>Math.Max(l.Y,l.Y2));
        double k=Math.Max(.001,Math.Min((canvas.Width-60)/(maxx-minx),(canvas.Height-100)/(maxy-miny)));
        foreach(var l in ls){using var pen=new Pen(l.Layer.Contains("XT")?Color.Firebrick:l.Layer is "XB" or "SECTION_XB"?Color.SteelBlue:l.Layer is "YT" or "YB"?Color.Purple:Color.Black);
            g.DrawLine(pen,(float)(30+(l.X-minx)*k),(float)(40+(maxy-l.Y)*k),(float)(30+(l.X2-minx)*k),(float)(40+(maxy-l.Y2)*k));}
        g.DrawString("TOP / root at left — NOT FOR CONSTRUCTION",Font,Brushes.Black,30,10);
    }
    private void Export(Result r)
    {
        using var d=new SaveFileDialog{FileName="Cantilever-Reviewed-Draft.zip",Filter="Cantilever review ZIP (*.zip)|*.zip"};if(d.ShowDialog(this)!=DialogResult.OK)return;
        using var buffer=new MemoryStream();SlabCantileverPackage.Write(buffer,r);
        string temp=d.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllBytes(temp,buffer.ToArray());File.Move(temp,d.FileName,true);}finally{if(File.Exists(temp))File.Delete(temp);}
        status.Text="Review-only package saved; no native model changes.";
    }
}
