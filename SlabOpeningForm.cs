using System.Globalization;
using static CSiNET8PluginExample1.SlabOpeningReview;
namespace CSiNET8PluginExample1;
internal sealed class SlabOpeningForm:Form
{
    private readonly SlabMatReview.Result baseline;
    private readonly TextBox holes=Box(),trims=Box(),basisText=new(){Width=380};
    private readonly NumericUpDown ligament=new(){Minimum=0,Maximum=30000,DecimalPlaces=1,Width=80},segment=new(){Minimum=0,Maximum=30000,DecimalPlaces=1,Width=80};
    private readonly CheckBox reviewed=new(){Text="Actual openings and independently reviewed opening-specific action, trim area and straight extensions verified; no automatic code design.",AutoSize=true,MaximumSize=new Size(1000,0)};
    private readonly Button export=new(){Text="Export SVG/DXF/XLSX/HTML ZIP…",AutoSize=true,Enabled=false};
    private readonly DataGridView bars=Grid(),basis=Grid();
    private readonly PictureBox canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=70};private Result? result;
    static TextBox Box()=>new(){Dock=DockStyle.Fill,Multiline=true,WordWrap=false,ScrollBars=ScrollBars.Both,Font=new Font("Consolas",10)};
    static DataGridView Grid()=>new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    internal SlabOpeningForm(SlabMatReview.Result baseReview)
    {
        baseline=baseReview;Text="Slab openings: individual clipped bars and reviewed trims";Size=new(1320,810);MinimumSize=new(900,650);StartPosition=FormStartPosition.CenterParent;
        var tabs=new TabControl{Dock=DockStyle.Fill};
        void Tab(string title,Control c,string explanation)=>tabs.TabPages.Add(new TabPage(title){Controls={c,new Label{Dock=DockStyle.Top,Height=80,Text=explanation}}});
        Tab("Exact opening rectangles",holes,"TSV: unique opening ID | local X lower left mm | local Y lower left mm | width X mm | height Y mm | exact reviewed geometry source. Beam-supported slab, interior aligned rectangles only, no partial/boundary holes.");
        Tab("Eight trim reviews per opening",trims,"TSV: opening ID | S/N/W/E | T/B | count | first center offset mm | pitch mm | start extension mm | end extension mm | required reviewed straight development mm | required total trim As mm² | exact basis. S/N use same X mat diameter; W/E use Y. No missing row/default.");
        Tab("Each individual clipped / trim bar",bars,Notice);Tab("Evidence and quantities",basis,"Base source demand is retained; actual opening redistribution and code qualification are not computed.");
        Tab("Bottom/top and actual sections",canvas,"Bottom left, top right, orange trims. One section at center Y of each opening below; only actually intersecting bars/voids drawn. No fabricated anchorage.");
        var top=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(5)};var fill=new Button{Text="Create blank side/face trim rows",AutoSize=true};var build=new Button{Text="Clip bars + review trims",AutoSize=true};
        top.Controls.AddRange([new Label{Text="Minimum ligament (mm)",AutoSize=true},ligament,new Label{Text="Minimum straight segment (mm)",AutoSize=true},segment,new Label{Text="Review source",AutoSize=true},basisText,reviewed,fill,build,export]);
        fill.Click+=(_,_)=>{if(!string.IsNullOrWhiteSpace(trims.Text)){status.Text="Clear existing trim rows manually before regenerating.";return;}trims.Text=string.Join("\r\n",Rows(holes).SelectMany(h=>Sides.SelectMany(s=>new[]{"T","B"}.Select(f=>$"{h[0]}\t{s}\t{f}\t\t\t\t\t\t\t\t"))));tabs.SelectedIndex=1;};
        build.Click+=(_,_)=>{try{Clear(false);result=Build(baseline,
            Rows(holes).Select(h=>h.Length==6?new Opening(h[0],D(h[1]),D(h[2]),D(h[3]),D(h[4]),h[5]):throw new InvalidDataException("6 fields per opening.")).ToArray(),
            Rows(trims).Select(t=>t.Length==11&&int.TryParse(t[3],NumberStyles.None,CultureInfo.InvariantCulture,out int count)?new Trim(t[0],t[1],t[2],count,D(t[4]),D(t[5]),D(t[6]),D(t[7]),D(t[8]),D(t[9]),t[10]):throw new InvalidDataException("11 fields per trim, exact integer count.")).ToArray(),
            (double)ligament.Value,(double)segment.Value,basisText.Text,reviewed.Checked);
            bars.DataSource=result.Schedule;basis.DataSource=result.Basis;canvas.Invalidate();export.Enabled=true;tabs.SelectedIndex=2;status.Text=$"{result.Bars.Count(b=>b.Kind=="TRIM")} reviewed trim bars / {result.Bars.Length} total actual straight in-panel segments. Opening code design and fabrication NOT CHECKED.";
        }catch(Exception ex){status.Text=ex.Message;}};
        export.Click+=(_,_)=>{try{if(result!=null)Save(result);}catch(Exception ex){status.Text=ex.Message;}};
        foreach(var t in new[]{holes,trims,basisText})t.TextChanged+=(_,_)=>Clear();
        ligament.ValueChanged+=(_,_)=>Clear();segment.ValueChanged+=(_,_)=>Clear();reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear(false);};
        canvas.Paint+=(_,e)=>PaintPlans(e.Graphics);canvas.Resize+=(_,_)=>canvas.Invalidate();Controls.AddRange([tabs,top,status]);status.Text=$"{baseline.Panel.Id}: {baseline.Panel.X:0}×{baseline.Panel.Y:0} mm opening baseline; unclipped grid not exportable.";
    }
    static string[][] Rows(TextBox t)=>t.Lines.Where(l=>!string.IsNullOrWhiteSpace(l)).Select(l=>l.Split('\t').Select(v=>v.Trim()).ToArray()).ToArray();
    static double D(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double d)&&double.IsFinite(d)?d:throw new InvalidDataException("Finite decimal value required.");
    void Clear(bool uncheck=true){if(uncheck)reviewed.Checked=false;result=null;bars.DataSource=null;basis.DataSource=null;export.Enabled=false;canvas.Invalidate();}
    void PaintPlans(Graphics g)
    {
        if(result==null)return;var ls=Drawing(result);double x0=ls.Min(l=>Math.Min(l.X,l.X2)),x1=ls.Max(l=>Math.Max(l.X,l.X2)),y0=ls.Min(l=>Math.Min(l.Y,l.Y2)),y1=ls.Max(l=>Math.Max(l.Y,l.Y2));
        double k=Math.Max(.001,Math.Min((canvas.Width-50)/(x1-x0),(canvas.Height-70)/(y1-y0)));
        foreach(var l in ls){using var pen=new Pen(l.Layer.StartsWith("TRIM")?Color.DarkOrange:l.Layer.Contains("PANEL")||l.Layer.Contains("OPENING")||l.Layer.Contains("CONCRETE")?Color.Black:l.Layer.Contains("X")?Color.Firebrick:Color.SteelBlue);g.DrawLine(pen,(float)(25+(l.X-x0)*k),(float)(35+(y1-l.Y)*k),(float)(25+(l.X2-x0)*k),(float)(35+(y1-l.Y2)*k));}
        g.DrawString("BOTTOM / TOP — NOT FOR CONSTRUCTION",Font,Brushes.Black,25,10);
    }
    void Save(Result r)
    {
        using var d=new SaveFileDialog{FileName="Slab-Openings-Reviewed-Draft.zip",Filter="Opening review ZIP (*.zip)|*.zip"};if(d.ShowDialog(this)!=DialogResult.OK)return;
        using var buffer=new MemoryStream();SlabOpeningPackage.Write(buffer,r);string temp=d.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllBytes(temp,buffer.ToArray());File.Move(temp,d.FileName,true);}finally{if(File.Exists(temp))File.Delete(temp);}status.Text="Review-only opening package saved.";
    }
}
