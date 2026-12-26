using System.ComponentModel;
using System.Globalization;
using static CSiNET8PluginExample1.SlabFlatStripReview;
namespace CSiNET8PluginExample1;
internal sealed class SlabFlatStripForm:Form
{
 private sealed class Fields
 {
    [Category("Source")]public string Id{get;set;}="";
    [Category("Source")]public string Story{get;set;}="";
    [Category("Source")]public string Property{get;set;}="";
    [Category("Source")]public string ModelSha256{get;set;}="";
    [Category("Source")]public string AdoptedCode{get;set;}="IS 456:2000 (review amendments)";
    [Category("Review")]public string ActualGeometryBasis{get;set;}="";
    [Category("Review")]public string CenterColumnId{get;set;}="";
    [Category("Review")]public string AdjacentColumnIdsAndContinuityBasis{get;set;}="";
    [Category("Review")]public string AxisSignTwistBasis{get;set;}="";
    [Category("Geometry"),Description("Actual center-column cell from midspan to midspan in X")]public double XCellMm{get;set;}
    [Category("Geometry")]public double YCellMm{get;set;}
    [Category("Geometry")]public double ThicknessMm{get;set;}
    [Category("Geometry")]public double CenterColumnXmm{get;set;}
    [Category("Geometry")]public double CenterColumnYmm{get;set;}
    [Category("Strips"),Description("Width transverse to X bars, centered on column")]public double XColumnStripWidthMm{get;set;}
    [Category("Strips"),Description("Width transverse to Y bars, centered on column")]public double YColumnStripWidthMm{get;set;}
    [Category("Zones"),Description("Length along X over center support; remainder two span zones")]public double XSupportZoneLengthMm{get;set;}
    [Category("Zones")]public double YSupportZoneLengthMm{get;set;}
    [Category("Materials")]public double ClearCoverMm{get;set;}
    [Category("Materials")]public double MinimumClearMm{get;set;}
    [Category("Materials")]public double FckMPa{get;set;}
    [Category("Materials")]public double FyMPa{get;set;}
    [Category("Materials")]public double DensityKgM3{get;set;}=7850;
 }
 private readonly Fields f=new();private readonly PropertyGrid fields=new(){Dock=DockStyle.Fill,ToolbarVisible=false};
 private readonly TextBox cases=Box(),actions=Box(),mats=Box(),punch=Box();
 private readonly Label status=new(){Dock=DockStyle.Bottom,Height=70};
 private readonly CheckBox reviewed=new(){Text="Reviewed centered interior column, regular adjacent continuous bays, no edge/corner/drop/opening, exact signed strip/steel and punching evidence.",AutoSize=true,MaximumSize=new Size(1000,0)};
 private readonly Button save=new(){Text="Export SVG/DXF/XLSX/HTML ZIP…",AutoSize=true,Enabled=false};
 private readonly DataGridView schedule=Grid(), basis=Grid();private readonly PictureBox canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};private Result? result;
 static DataGridView Grid()=>new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
 static TextBox Box()=>new(){Dock=DockStyle.Fill,Multiline=true,WordWrap=false,ScrollBars=ScrollBars.Both,Font=new Font("Consolas",10)};
 internal SlabFlatStripForm(SlabData? slab=null)
 {
    Text="Interior flat slab: column/middle strips and punching evidence";Size=new(1340,810);MinimumSize=new(900,650);StartPosition=FormStartPosition.CenterParent;
    if(slab!=null){f.Id=slab.Name;f.Story=slab.StoryName;f.Property=slab.SourceProperty;f.ThicknessMm=slab.ModelThickness;f.FckMPa=slab.Fck;f.FyMPa=slab.Fy;f.ClearCoverMm=slab.Cover;}
    fields.SelectedObject=f;var tabs=new TabControl{Dock=DockStyle.Fill};
    void Tab(string title,Control c,string help)=>tabs.TabPages.Add(new TabPage(title){Controls={c,new Label{Text=help,Dock=DockStyle.Top,Height=75}}});
    Tab("Exact case/step roster",cases,"One exact case/step identity per line. All 6 strips × 3 zones required per case. No envelope-only mixed steps.");
    Tab("Reviewed strip actions",actions,"TSV: case/step | XC/XML/XMR/YC/YML/YMR | NearSpan/Support/FarSpan | effective signed M kNm/m | concurrent V kN/m | required top As mm²/m | bottom As mm²/m | independent source. No DDM or shell force averaging.");
    Tab("12 reviewed mats",mats,"TSV: strip | T/B | dia mm | max pitch mm | minimum steel mm²/m | reviewed actual cut mm or NA | basis. Full-cell bars, no inferred curtailment. X outer; Y plane clears largest X diameter.");
    mats.Text=string.Join("\r\n",Strips.SelectMany(s=>new[]{"T","B"}.Select(face=>$"{s}\t{face}\t\t\t\tNA\t")));
    Tab("Optional punching evidence",punch,"TSV: exact case/step | reviewed offset mm | effective depth mm | concurrent net V kN | unbalanced Mx kNm | My kNm | reviewed max abs stress MPa or NA | limit MPa or NA | detailed source. Full interior rectangle only. Empty = NOT CHECKED.");
    Tab("Mat schedule",schedule,Notice);Tab("Basis and punching review",basis,"Average |V|/(b0 d) not peak stress or code capacity. External reviewed max/limit comparison only.");
    Tab("Top/bottom plans",canvas,"Top left, bottom right. Dashed strip/support bands; central column and optional punching outline. Midspan cell boundaries are not actual edges or cut points.");
    var left=new TabControl{Dock=DockStyle.Left,Width=345};left.TabPages.Add(new TabPage("Cell geometry"){Controls={fields}});
    var top=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(5)};var template=new Button{Text="Create blank case / strip / zone rows",AutoSize=true};var build=new Button{Text="Calculate reviewed strip detail",AutoSize=true};top.Controls.AddRange([reviewed,template,build,save]);
    template.Click+=(_,_)=>{if(!string.IsNullOrWhiteSpace(actions.Text)){status.Text="Clear existing actions manually before generating blank rows.";return;}actions.Text=string.Join("\r\n",Rows(cases).SelectMany(c=>Strips.SelectMany(s=>Zones.Select(z=>$"{c[0]}\t{s}\t{z}\t\t\t\t\t"))));tabs.SelectedIndex=1;};
    build.Click+=(_,_)=>{try{Clear(false);result=Build(new(f.Id,f.Story,f.Property,f.ModelSha256,f.AdoptedCode,f.ActualGeometryBasis,f.CenterColumnId,f.AdjacentColumnIdsAndContinuityBasis,f.AxisSignTwistBasis,f.XCellMm,f.YCellMm,f.ThicknessMm,f.CenterColumnXmm,f.CenterColumnYmm,f.XColumnStripWidthMm,f.YColumnStripWidthMm,f.XSupportZoneLengthMm,f.YSupportZoneLengthMm,f.ClearCoverMm,f.MinimumClearMm,f.FckMPa,f.FyMPa,f.DensityKgM3,reviewed.Checked),
        Rows(cases).Select(a=>a.Length==1?a[0]:throw new InvalidDataException("One exact case/step per line.")).ToArray(),
        Rows(actions).Select(a=>a.Length==8?new SlabFlatStripReview.Action(a[0],a[1],a[2],D(a[3]),D(a[4]),D(a[5]),D(a[6]),a[7]):throw new InvalidDataException("8 fields per action.")).ToArray(),
        Rows(mats).Select(a=>a.Length==7?new Input(a[0],a[1],D(a[2]),D(a[3]),D(a[4]),Opt(a[5]),a[6]):throw new InvalidDataException("7 fields per mat.")).ToArray(),
        Rows(punch).Select(a=>a.Length==9?new Punch(a[0],D(a[1]),D(a[2]),D(a[3]),D(a[4]),D(a[5]),Opt(a[6]),Opt(a[7]),a[8]):throw new InvalidDataException("9 fields per punching row.")).ToArray());
        schedule.DataSource=result.Schedule;basis.DataSource=result.Basis;canvas.Invalidate();save.Enabled=true;tabs.SelectedIndex=4;status.Text="12 mats meet supplied geometry and steel only. Actual punching transfer/resistance, deflection and adopted code NOT CHECKED.";
    }catch(Exception ex){status.Text=ex.Message;}};
    save.Click+=(_,_)=>{try{if(result!=null)Export(result);}catch(Exception ex){status.Text=ex.Message;}};
    fields.PropertyValueChanged+=(_,_)=>Clear();foreach(var t in new[]{cases,actions,mats,punch})t.TextChanged+=(_,_)=>Clear();reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear(false);};
    canvas.Paint+=(_,e)=>PaintPlans(e.Graphics);canvas.Resize+=(_,_)=>canvas.Invalidate();
    Controls.AddRange([tabs,left,top,status]);status.Text="Actual centered interior cell only; no native model write, DDM or code certification.";
 }
 static string[][] Rows(TextBox t)=>t.Lines.Where(l=>!string.IsNullOrWhiteSpace(l)).Select(l=>l.Split('\t').Select(v=>v.Trim()).ToArray()).ToArray();
 static double D(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double v)&&double.IsFinite(v)?v:throw new InvalidDataException("Use finite decimal values; NA for optional inputs only.");
 static double? Opt(string s)=>s=="NA"?null:D(s);
 void Clear(bool uncheck=true){if(uncheck)reviewed.Checked=false;result=null;schedule.DataSource=null;basis.DataSource=null;save.Enabled=false;canvas.Invalidate();}
 void PaintPlans(Graphics g)
 {
    if(result==null)return;var p=result.Panel;double gap=Math.Max(500,p.X*.15),k=Math.Max(.001,Math.Min((canvas.Width-50)/(2*p.X+gap),(canvas.Height-70)/p.Y));
    foreach(var l in Drawing(result)){bool band=l.Layer.Contains("ZONE")||l.Layer.Contains("BAND");using var pen=new Pen(l.Layer=="PUNCH_REVIEW"?Color.DarkOrange:band?Color.Gray:l.Layer.EndsWith("CELL")||l.Layer.EndsWith("COLUMN")?Color.Black:l.Layer.StartsWith("X")?Color.Firebrick:Color.SteelBlue);
        if(band)pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
        g.DrawLine(pen,(float)(25+l.X*k),(float)(35+(p.Y-l.Y)*k),(float)(25+l.X2*k),(float)(35+(p.Y-l.Y2)*k));}
    g.DrawString("TOP — review only",Font,Brushes.Black,25,10);g.DrawString("BOTTOM — NOT FOR CONSTRUCTION",Font,Brushes.Black,(float)(25+(p.X+gap)*k),10);
 }
 void Export(Result r){using var d=new SaveFileDialog{FileName="FlatSlab-Reviewed-Draft.zip",Filter="Flat slab review ZIP (*.zip)|*.zip"};if(d.ShowDialog(this)!=DialogResult.OK)return;
    using var buffer=new MemoryStream();SlabFlatStripPackage.Write(buffer,r);string temp=d.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllBytes(temp,buffer.ToArray());File.Move(temp,d.FileName,true);}finally{if(File.Exists(temp))File.Delete(temp);}status.Text="Review-only package saved.";}
}
