using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static CSiNET8PluginExample1.DetailEngine;
namespace CSiNET8PluginExample1;
internal static class BeamDrawingPackage
{
    internal sealed record Span(string Mark,string NativeId,string Section,string I,string J,double Xi,double Yi,double Xj,double Yj,bool Reversed);
    internal sealed record Plan(string Source,string Story,string ModelHash,string Units,string Numbering,Span[] Spans);
    internal sealed record Section(int Member,int Zone,double Cut,BeamCageReview.Review Drawing);
    internal sealed record Entry(string File,string Description,string Sha256,int Bytes);
    private static InvalidDataException Bad(string s)=>new("Beam package NOT CHECKED: "+s);
    private static string N(double x)=>x.ToString("G17",CultureInfo.InvariantCulture);
    private static string H(string x)=>WebUtility.HtmlEncode(x);
    private static bool Valid(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    public static Plan Select(Plan basis,(BeamInput Beam,Trial Trial)[] members)
    {
        if(!Valid(basis.Source)||!Valid(basis.Story)||!Valid(basis.Units)||!Valid(basis.Numbering)||basis.ModelHash.Length!=64||
            !basis.ModelHash.All(Uri.IsHexDigit)||members.Length is <1 or >20||members.Select(m=>m.Beam.Mark).Distinct().Count()!=members.Length||
            basis.Spans.Select(s=>s.Mark).Distinct().Count()!=basis.Spans.Length||basis.Spans.Select(s=>s.NativeId).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=basis.Spans.Length)
            throw Bad("exact saved selected line source and unique mark/native ID roster required (max 20 spans).");
        var spans=members.Select(m=>basis.Spans.SingleOrDefault(s=>s.Mark==m.Beam.Mark)??throw Bad("Missing exact selected plan mark "+m.Beam.Mark)).ToArray();
        for(int i=0;i<spans.Length;i++)
        {
            var s=spans[i];var b=members[i].Beam;
            if(new[]{s.Mark,s.NativeId,s.Section,s.I,s.J}.Any(x=>!Valid(x))||s.I==s.J||!new[]{s.Xi,s.Yi,s.Xj,s.Yj}.All(double.IsFinite)||
                Math.Abs(double.Hypot(s.Xj-s.Xi,s.Yj-s.Yi)-b.Length)>1e-5||s.Reversed!=b.Reversed)throw Bad("plan-to-longitudinal length or native direction mismatch "+s.Mark);
            if(i>0)
            {
                var prior=spans[i-1];string end=prior.Reversed?prior.I:prior.J,start=s.Reversed?s.J:s.I;
                double ex=prior.Reversed?prior.Xi:prior.Xj,ey=prior.Reversed?prior.Yi:prior.Yj,sx=s.Reversed?s.Xj:s.Xi,sy=s.Reversed?s.Yj:s.Yi;
                if(end!=start||double.Hypot(ex-sx,ey-sy)>1e-5)throw Bad("selected grouped spans do not share exact end joint.");
            }
        }
        return basis with{Spans=spans};
    }
    private static (double Left,double Bottom,double Right,double Top) Limits(Plan p)
    {
        if(p.Spans.Length==0||!Valid(p.Source)||!Valid(p.Story)||p.ModelHash.Length!=64||!p.ModelHash.All(Uri.IsHexDigit)||
            p.Spans.Select(s=>s.Mark).Distinct().Count()!=p.Spans.Length||p.Spans.Select(s=>s.NativeId).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=p.Spans.Length||
            p.Spans.Any(s=>new[]{s.Mark,s.NativeId,s.I,s.J,s.Section}.Any(v=>!Valid(v))||!new[]{s.Xi,s.Yi,s.Xj,s.Yj}.All(double.IsFinite)||double.Hypot(s.Xj-s.Xi,s.Yj-s.Yi)<=0))
            throw Bad("invalid or ambiguous source plan.");
        return(p.Spans.Min(s=>Math.Min(s.Xi,s.Xj)),p.Spans.Min(s=>Math.Min(s.Yi,s.Yj)),p.Spans.Max(s=>Math.Max(s.Xi,s.Xj)),p.Spans.Max(s=>Math.Max(s.Yi,s.Yj)));
    }
    public static string PlanSvg(Plan p)
    {
        var b=Limits(p);double pad=Math.Max(250,Math.Max(b.Right-b.Left,b.Top-b.Bottom)*.04);
        var h=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' role='img' viewBox='{N(b.Left-pad)} {N(-b.Top-pad)} {N(b.Right-b.Left+2*pad)} {N(b.Top-b.Bottom+2*pad)}'><title>Selected beam plan — NOT FOR CONSTRUCTION</title><desc>{H(p.Source)}; model SHA {H(p.ModelHash)}; native global XY mm; {H(p.Numbering)}</desc>");
        foreach(var s in p.Spans)
        {
            h.Append($"<line data-native='{H(s.NativeId)}' x1='{N(s.Xi)}' y1='{N(-s.Yi)}' x2='{N(s.Xj)}' y2='{N(-s.Yj)}' stroke='#174785' stroke-width='2' vector-effect='non-scaling-stroke'/>");
            h.Append($"<text x='{N((s.Xi+s.Xj)/2)}' y='{N(-(s.Yi+s.Yj)/2-pad*.12)}' text-anchor='middle' font-size='{N(pad*.28)}'>{H(s.Mark)} ({H(s.NativeId)})</text>");
        }
        return h.Append($"<text x='{N(b.Left)}' y='{N(-b.Top-pad*.5)}' font-size='{N(pad*.28)}' fill='#a32929'>NOT FOR CONSTRUCTION — selected beam plan</text></svg>").ToString();
    }
    // All coordinates in millimetres; combined sheet translates each view independently.
    private sealed class Dxf
    {
        private readonly StringBuilder body=new();
        private readonly HashSet<string> layers=new(StringComparer.Ordinal);
        private void P(int c,object v)=>body.Append(FormattableString.Invariant($"{c}\n{v}\n"));
        private void Entity(string type,string layer){layers.Add(layer);P(0,type);P(8,layer);}
        public void Line(string layer,double x1,double y1,double x2,double y2){Entity("LINE",layer);P(10,x1);P(20,y1);P(30,0);P(11,x2);P(21,y2);P(31,0);}
        public void Text(string layer,double x,double y,double height,string text){Entity("TEXT",layer);P(10,x);P(20,y);P(30,0);P(40,height);P(1,new string(text.Select(c=>char.IsControl(c)?' ':c).ToArray()));}
        public void Circle(string layer,double x,double y,double radius){Entity("CIRCLE",layer);P(10,x);P(20,y);P(30,0);P(40,radius);}
        public string Finish()
        {
            var e=body.ToString();body.Clear();
            P(0,"SECTION");P(2,"HEADER");P(9,"$ACADVER");P(1,"AC1021");P(9,"$INSUNITS");P(70,4);P(0,"ENDSEC");
            P(0,"SECTION");P(2,"TABLES");P(0,"TABLE");P(2,"LAYER");P(5,"A0");P(330,"0");P(100,"AcDbSymbolTable");P(70,layers.Count+1);
            int layerHandle=0xA1;
            foreach(var layer in layers.Order().Prepend("0")){P(0,"LAYER");P(5,(layerHandle++).ToString("X",CultureInfo.InvariantCulture));P(330,"A0");P(100,"AcDbSymbolTableRecord");P(100,"AcDbLayerTableRecord");P(2,layer);P(70,0);P(62,7);P(6,"CONTINUOUS");}
            P(0,"ENDTAB");P(0,"ENDSEC");P(0,"SECTION");P(2,"ENTITIES");body.Append(e);P(0,"ENDSEC");P(0,"EOF");return body.ToString();
        }
    }
    private static void PlanEntities(Dxf d,Plan p,double dx,double dy)
    {
        foreach(var s in p.Spans){d.Line("BEAM_PLAN",s.Xi+dx,s.Yi+dy,s.Xj+dx,s.Yj+dy);d.Text("PLAN_NOTE",(s.Xi+s.Xj)/2+dx,(s.Yi+s.Yj)/2+dy+80,100,$"{s.Mark} / {s.NativeId} / {s.I} to {s.J}");}
        var b=Limits(p);d.Text("PLAN_NOTE",b.Left+dx,b.Top+dy+320,150,"NOT FOR CONSTRUCTION - SELECTED BEAM PLAN");
        d.Text("PLAN_NOTE",b.Left+dx,b.Top+dy+520,100,p.Story+" | saved model SHA "+p.ModelHash+" | "+p.Numbering);
    }
    public static string PlanDxf(Plan p){var d=new Dxf();PlanEntities(d,p,0,0);return d.Finish();}
    private static string Combined(Plan p,(BeamInput Beam,Trial Trial)[] members,BeamLongitudinalReview.Sheet s,Section[] sections,BeamBendingReview.Sheet bbs)
    {
        var d=new Dxf();var l=Limits(p);PlanEntities(d,p,-l.Left,-l.Bottom);
        double y=-s.Top-1000,x=-s.Left;
        foreach(var v in s.Lines)d.Line("LONG_"+v.Layer,v.X1+x,v.Y1+y,v.X2+x,v.Y2+y);
        foreach(var v in s.Labels)d.Text("LONG_NOTE",v.X+x,v.Y+y,Math.Max(50,(s.Top-s.Bottom)/35),v.Text);
        d.Text("LONG_NOTE",0,y+s.Top+300,150,"LONGITUDINAL - SHEET TRANSLATED mm");
        double rowY=y+s.Bottom-1600,rowX=0;
        foreach(var sec in sections)
        {
            var (beam,t)=members[sec.Member];double a=rowX,c=rowY;
            d.Line("SECTION",a,c,a+beam.Width,c);d.Line("SECTION",a+beam.Width,c,a+beam.Width,c+beam.Depth);d.Line("SECTION",a+beam.Width,c+beam.Depth,a,c+beam.Depth);d.Line("SECTION",a,c+beam.Depth,a,c);
            var bars=BeamCageReview.Bars(beam,t).Where(v=>v.A.X<=sec.Cut&&v.B.X>=sec.Cut).ToArray();
            if(bars.Length!=sec.Drawing.CutBars)throw Bad("section geometry and reviewed bar register disagree.");
            foreach(var bar in bars)d.Circle("SECTION_"+bar.Group,a+bar.A.Y,c+bar.A.Z,bar.Dia/2);
            if(sec.Drawing.AtLink)foreach(var link in BeamCageReview.LinkAt(beam,t,sec.Cut))d.Line("SECTION_LINK",a+link.A.Y,c+link.A.Z,a+link.B.Y,c+link.B.Z);
            d.Text("SECTION_NOTE",a,c+beam.Depth+100,75,$"{beam.Mark} native I={sec.Cut:0.###} mm zone {sec.Zone+1}");
            d.Text("SECTION_NOTE",a,c-110,65,sec.Drawing.AtLink?"Exact reviewed link plane":"No link at this exact cut");
            rowX+=beam.Width+1000;
        }
        double tableY=rowY-500;
        d.Text("BBS_NOTE",0,tableY,120,"REVIEWED GEOMETRIC BBS - NOT FOR CONSTRUCTION - SEE XLSX INPUTS");
        foreach(var cut in bbs.Cuts){tableY-=180;d.Text("BBS_NOTE",0,tableY,90,FormattableString.Invariant($"{cut.Item.Id} | {cut.Item.Member} | {cut.Item.Count} T{cut.Item.Dia} | {cut.Rounded:0.###} mm each | {cut.Kg:0.###} kg"));}
        d.Text("BBS_NOTE",0,tableY-350,100,"Plan, longitudinal and sections translated independently for sheet readability; all geometry mm. No fabrication, anchorage or code approval.");
        return d.Finish();
    }
    public static Entry[] Write(Stream output,Plan plan,(BeamInput Beam,Trial Trial)[] members,BeamLongitudinalReview.Sheet longitudinal,BeamBendingReview.Sheet bbs,bool confirmed)
    {
        if(!confirmed)throw Bad("Confirm representative native zone cut sections and selected group.");
        plan=Select(plan,members);
        if(longitudinal.Basis.AsEnumerable().SingleOrDefault(r=>(string)r[0]=="Model/source")?[1]?.ToString()!=plan.Source)
            throw Bad("Review sheet source differs from exact captured plan; retain model/source and use separate support review basis.");
        var roster=BeamBendingReview.Roster(members,longitudinal);
        if(roster.Length!=bbs.Cuts.Length||!roster.SequenceEqual(bbs.Cuts.Select(c=>c.Item)))throw Bad("BBS marks/quantities do not match this longitudinal sheet.");
        double density=double.Parse((string)longitudinal.Basis.Rows.Cast<DataRow>().Single(r=>(string)r[0]=="Steel density kg/m³")[1],CultureInfo.InvariantCulture);
        var verified=BeamBendingReview.Build(roster,bbs.Cuts.Select(c=>c.Input).ToArray(),density,longitudinal,true);
        if(!verified.Cuts.Select(c=>(c.Geometric,c.Rounded,c.Metres,c.Kg)).SequenceEqual(bbs.Cuts.Select(c=>(c.Geometric,c.Rounded,c.Metres,c.Kg)))||
            !ScheduleExport.Rows(verified.Schedule).Select(r=>string.Join("\u001f",r)).SequenceEqual(ScheduleExport.Rows(bbs.Schedule).Select(r=>string.Join("\u001f",r))))
            throw Bad("BBS schedule or cut quantities changed after build.");
        if(roster.Length>500||longitudinal.Schedule.AsEnumerable().Where(r0=>r0["Item"].ToString()!.Contains("link stations")).Sum(r0=>(long)(int)r0["Count"])>5000)
            throw Bad("Selected package exceeds 500 shapes or 5000 link stations; export smaller reviewed groups.");
        var sections=new List<Section>();
        for(int i=0;i<members.Length;i++)
        for(int j=0;j<members[i].Trial.Zones.Length;j++)
        {
            var z=members[i].Trial.Zones[j];double cut=(z.Start+z.End)/2;
            sections.Add(new(i,j,cut,BeamCageReview.Build(members,longitudinal,i,0,members[i].Beam.Length,cut,"Exact",true)));
        }
        var entries=new List<Entry>();long totalBytes=0;
        using var zip=new ZipArchive(output,ZipArchiveMode.Create,true);
        void Add(string file,string desc,byte[] bytes)
        {
            if(bytes.Length==0||bytes.Length>25_000_000||(totalBytes+=bytes.Length)>100_000_000)throw Bad("empty or excessive package data; export smaller reviewed group.");
            var entry=zip.CreateEntry(file,CompressionLevel.Optimal);using(var stream=entry.Open())stream.Write(bytes);
            entries.Add(new(file,desc,Convert.ToHexString(SHA256.HashData(bytes)),bytes.Length));
        }
        void Text(string file,string desc,string value)=>Add(file,desc,Encoding.UTF8.GetBytes(value));
        void Book(string file,string desc,Action<Stream> writer){using var stream=new MemoryStream();writer(stream);Add(file,desc,stream.ToArray());}
        Text("plan.svg","Selected source beam plan",PlanSvg(plan));Text("plan.dxf","Selected global XY plan mm",PlanDxf(plan));
        Text("combined-plan-longitudinal-sections.dxf","Single combined drawing, translated views in mm",Combined(plan,members,longitudinal,sections.ToArray(),verified));
        Text("longitudinal.svg","Longitudinal geometry in mm",BeamLongitudinalReview.Svg(longitudinal));Text("longitudinal.dxf","Longitudinal mm",BeamLongitudinalReview.Dxf(longitudinal));
        Text("longitudinal.html","Longitudinal geometry and reviewed quantity basis",BeamLongitudinalReview.Html(longitudinal));
        Book("longitudinal-quantities.xlsx","Nominal and reviewed quantity register plus input basis",stream=>ScheduleExport.WriteExcel(stream,longitudinal.Schedule,longitudinal.Basis,"Quantities"));
        Text("bbs.html","Reviewed shape and geometric quantity schedule",BeamBendingReview.Html(verified));Book("bbs.xlsx","Numeric BBS and reviewed basis",stream=>BeamBendingReview.WriteWorkbook(stream,verified));
        foreach(var sec in sections){string id=$"member-{sec.Member+1:D2}-zone-{sec.Zone+1}";string desc=$"{members[sec.Member].Beam.Mark} native I section {sec.Cut:G17} mm / full-span front and isometric";Text(id+".svg",desc,BeamCageReview.Svg(sec.Drawing));Text(id+".html",desc+" and source",BeamCageReview.Html(sec.Drawing));}
        for(int i=0;i<verified.Cuts.Length;i++)Text($"shape-{i+1:D3}.svg",verified.Cuts[i].Item.Id+" reviewed centreline shape",BeamBendingReview.Svg(verified.Cuts[i]));
        var html=new StringBuilder($"<!doctype html><html><meta charset='utf-8'><title>Selected beam package</title><h1>Selected beam detailing package — NOT FOR CONSTRUCTION</h1><p>{H(plan.Source)} | SHA {H(plan.ModelHash)}. {plan.Spans.Length} selected spans only. Combined DXF contains translated review views; no fabrication, anchorage, splice or engineering design approval.</p><ul>");
        foreach(var e in entries)html.Append($"<li><a href='{e.File}'>{H(e.Description)}</a> ({e.Bytes} bytes)</li>");
        Text("index.html","Package file index",html.Append("</ul></html>").ToString());
        // Manifest describes all preceding files; the manifest itself is deliberately not self-hashed.
        var manifest=JsonSerializer.Serialize(new{Plan=plan,SectionPolicy="Full span, representative midpoint of each native demand zone; no assumed link at section",Files=entries.ToArray(),Scope="Selected reviewed group only; NOT FOR CONSTRUCTION"},new JsonSerializerOptions{WriteIndented=true});
        Text("manifest.json","Source lineage and SHA256 per package file",manifest);
        return entries.ToArray();
    }
}
