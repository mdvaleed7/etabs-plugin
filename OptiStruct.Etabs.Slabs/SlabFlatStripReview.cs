using System.Data;
using System.Globalization;
using System.Xml.Linq;
namespace CSiNET8PluginExample1;
internal static class SlabFlatStripReview
{
    internal const string Notice="INTERIOR FLAT-SLAB STRIP DETAIL REVIEW — NOT FOR CONSTRUCTION. No DDM, adopted code resistance, unbalanced moment transfer, development or punching qualification.";
    internal static readonly string[] Strips=["XC","XML","XMR","YC","YML","YMR"];
    internal static readonly string[] Zones=["NearSpan","Support","FarSpan"];
    internal record Panel(string Id,string Story,string Property,string SourceHash,string Code,string GeometryBasis,string ColumnId,string NeighbourSupportBasis,string AxesBasis,
        double X,double Y,double D,double ColumnX,double ColumnY,double XColumnStripWidth,double YColumnStripWidth,double XSupportBand,double YSupportBand,double Cover,double Clear,double Fck,double Fy,double Density,bool Reviewed);
    internal record Action(string Case,string Strip,string Zone,double Moment,double Shear,double TopSteel,double BottomSteel,string Basis);
    internal record Input(string Strip,string Face,double Dia,double MaxPitch,double MinimumSteel,double? ReviewedCut,string Basis);
    internal record Punch(string Case,double Offset,double Depth,double V,double Mx,double My,double? ReviewedMaxStress,double? ReviewedLimit,string Basis);
    internal record Band(string Strip,double Lo,double Hi);
    internal record Mat(string Strip,string Face,double Dia,double Pitch,double Provided,double Required,string Governing,int Count,double FaceDepth,double First,double Last,double InCellLength,double InCellMass,double? Cut,double? CutMass);
    internal record PunchResult(string Case,double Perimeter,double AreaInside,double AverageStress,string Status);
    internal record Line(string Layer,double X,double Y,double X2,double Y2);
    internal record Result(Panel Panel,Band[] Bands,Mat[] Mats,Punch[] PunchRows,PunchResult[] Punching,DataTable Schedule,DataTable Basis);
    static void Need(bool v,string why){if(!v)throw new InvalidDataException(why);}
    static bool Pos(double x)=>double.IsFinite(x)&&x>0;
    static bool Nonneg(double x)=>double.IsFinite(x)&&x>=0;
    static bool Named(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    static string F(double x)=>x.ToString("0.###",CultureInfo.InvariantCulture);
    internal static Result Build(Panel p,string[] cases,Action[] actions,Input[] inputs,Punch[] punches)
    {
        Need(p.Reviewed&&new[]{p.Id,p.Story,p.Property,p.Code,p.GeometryBasis,p.ColumnId,p.NeighbourSupportBasis,p.AxesBasis}.All(Named)&&p.SourceHash.Length==64&&p.SourceHash.All(Uri.IsHexDigit),
            "Review actual centered interior support, continuous adjacent bays, rectangular midspan-bounded cell, exact file SHA and axes.");
        Need(new[]{p.X,p.Y,p.D,p.ColumnX,p.ColumnY,p.XColumnStripWidth,p.YColumnStripWidth,p.XSupportBand,p.YSupportBand,p.Cover,p.Clear,p.Fck,p.Fy,p.Density}.All(Pos)&&p.X<=30000&&p.Y<=30000
            &&p.ColumnX<p.YColumnStripWidth&&p.ColumnY<p.XColumnStripWidth&&p.XColumnStripWidth<p.Y&&p.YColumnStripWidth<p.X
            &&p.ColumnX<p.XSupportBand&&p.XSupportBand<p.X&&p.ColumnY<p.YSupportBand&&p.YSupportBand<p.Y,
            "Invalid rectangular column, strip width or central support-band extents.");
        Need(cases.Length is >0 and <=500&&cases.All(Named)&&cases.Distinct(StringComparer.Ordinal).Count()==cases.Length,"Declare exact reviewed case/step roster.");
        var expected=cases.SelectMany(c=>Strips.SelectMany(s=>Zones.Select(z=>(c,s,z)))).ToHashSet();
        Need(actions.Length==expected.Count&&actions.Select(a=>(a.Case,a.Strip,a.Zone)).Distinct().Count()==actions.Length&&expected.SetEquals(actions.Select(a=>(a.Case,a.Strip,a.Zone))),
            "Every case/step × six strips × three zones must occur once; no missing, duplicate or invented zero rows.");
        Need(actions.All(a=>Named(a.Basis)&&double.IsFinite(a.Moment)&&double.IsFinite(a.Shear)&&Nonneg(a.TopSteel)&&Nonneg(a.BottomSteel)
            &&(a.Moment>=0||a.TopSteel>0)&&(a.Moment<=0||a.BottomSteel>0)),"Signed support/span moments need reviewed tension-face steel and same-row shear evidence.");
        var expectedMats=Strips.SelectMany(s=>new[]{"T","B"}.Select(f=>(s,f))).ToHashSet();
        Need(inputs.Length==12&&inputs.Select(i=>(i.Strip,i.Face)).Distinct().Count()==12&&expectedMats.SetEquals(inputs.Select(i=>(i.Strip,i.Face)))&&
            inputs.All(i=>Named(i.Basis)&&Pos(i.Dia)&&Pos(i.MaxPitch)&&Pos(i.MinimumSteel)&&(i.ReviewedCut is null||Pos(i.ReviewedCut.Value))),
            "Supply exactly each of 12 strip-face mat inputs, reviewed minimum steel/maximum pitch/diameter/basis.");
        double MaxDia(string axis,string face)=>inputs.Where(i=>i.Strip.StartsWith(axis)&&i.Face==face).Max(i=>i.Dia);
        Need(p.D-2*p.Cover-MaxDia("X","T")-MaxDia("Y","T")-MaxDia("X","B")-MaxDia("Y","B")>=p.Clear,"Crossed top/bottom planes lack central clearance.");
        var bands=new List<Band>();
        void Add(string axis,double total,double central){double l=(total-central)/2,h=l+central;bands.AddRange([new(axis+"ML",0,l),new(axis+"C",l,h),new(axis+"MR",h,total)]);}
        Add("X",p.Y,p.XColumnStripWidth);Add("Y",p.X,p.YColumnStripWidth);
        var mats=new List<Mat>();
        foreach(var band in bands)foreach(var face in new[]{"T","B"})
        {
            var i=inputs.Single(i=>i.Strip==band.Strip&&i.Face==face);
            bool x=band.Strip.StartsWith("X");double run=x?p.X:p.Y;
            double left=band.Lo+i.Dia/2+p.Clear/2,right=band.Hi-i.Dia/2-p.Clear/2,span=right-left;
            var relevant=actions.Where(a=>a.Strip==band.Strip).ToArray();double Ask(Action a)=>face=="T"?a.TopSteel:a.BottomSteel;
            var g=relevant.OrderByDescending(Ask).ThenBy(a=>a.Case,StringComparer.Ordinal).ThenBy(a=>a.Zone,StringComparer.Ordinal).First();
            double req=Math.Max(i.MinimumSteel,Ask(g)),a=Math.PI*i.Dia*i.Dia/4,max=Math.Min(i.MaxPitch,1000*a/req);
            Need(span>0&&max>0&&span/max<=4999,"Strip too narrow / invalid or excessive bar grid.");
            int intervals=(int)Math.Ceiling(span/max);double pitch=span/intervals,provided=1000*a/pitch;
            Need(pitch-i.Dia+1e-9>=p.Clear,"Required steel and pitch cannot fit with reviewed clear spacing.");
            // Entire cell is covered, never infer splice or support termination at a cell boundary.
            double length=run;
            Need(length>0&&(i.ReviewedCut is null||i.ReviewedCut.Value>=length),"Reviewed cut shorter than displayed in-cell segment.");
            double depth=p.Cover+(x?0:MaxDia("X",face))+i.Dia/2,weight=(intervals+1)*a*p.Density/1e9;
            mats.Add(new(band.Strip,face,i.Dia,pitch,provided,req,Ask(g)>=i.MinimumSteel?g.Case+" / "+g.Zone:"REVIEWED MINIMUM",intervals+1,depth,left,right,length,length*weight,i.ReviewedCut,i.ReviewedCut*weight));
        }
        foreach(string axis in new[]{"X","Y"})foreach(string face in new[]{"T","B"})
        {
            var m=mats.Where(m=>m.Strip.StartsWith(axis)&&m.Face==face).OrderBy(m=>m.First).ToArray();
            for(int j=0;j<m.Length-1;j++){
                double center=m[j+1].First-m[j].Last,clear=center-(m[j].Dia+m[j+1].Dia)/2;
                var a=inputs.Single(i=>i.Strip==m[j].Strip&&i.Face==face);var b=inputs.Single(i=>i.Strip==m[j+1].Strip&&i.Face==face);
                double max=Math.Min(Math.Min(a.MaxPitch,b.MaxPitch),Math.Min(1000*Math.PI*m[j].Dia*m[j].Dia/4/m[j].Required,1000*Math.PI*m[j+1].Dia*m[j+1].Dia/4/m[j+1].Required));
                Need(clear+1e-9>=p.Clear&&center<=max+1e-9,"Adjacent strip transition violates stricter reviewed pitch/steel or clear gap.");
            }
        }
        Need(punches.Length==0||punches.Length==cases.Length&&punches.Select(r=>r.Case).Distinct().Count()==cases.Length&&cases.ToHashSet().SetEquals(punches.Select(r=>r.Case)),
            "Punching evidence must cover every exact case or remain NOT CHECKED.");
        var punching=new List<PunchResult>();
        foreach(var r in punches)
        {
            Need(Named(r.Basis)&&Pos(r.Offset)&&Pos(r.Depth)&&r.Depth<p.D-p.Cover&&new[]{r.V,r.Mx,r.My}.All(double.IsFinite)&&r.ReviewedMaxStress.HasValue==r.ReviewedLimit.HasValue,
                "Review actual perimeter offset, effective depth, concurrent V/Mx/My and both or neither externally reviewed max stress/limit.");
            double width=p.ColumnX+2*r.Offset,height=p.ColumnY+2*r.Offset;
            Need(width<p.X&&height<p.Y,"Full closed interior rectangular perimeter must fit inside actual cell without openings/drop/edge.");
            double perimeter=2*(width+height),average=Math.Abs(r.V)*1000/(perimeter*r.Depth);
            string status="NOT CHECKED — average stress only; no transfer distribution or code limit.";
            if(r.ReviewedMaxStress is double max&&r.ReviewedLimit is double limit)
            {
                Need(Nonneg(max)&&Pos(limit)&&max+1e-9>=average,"Reviewed maximum absolute stress cannot be below absolute average; verify transfer, units and source.");
                status=max<=limit?"WITHIN SUPPLIED LIMIT — not code-qualified":"EXCEEDS SUPPLIED LIMIT";
            }
            punching.Add(new(r.Case,perimeter,width*height,average,status));
        }
        var t=new DataTable("Flat slab strip mats — draft");
        foreach(string c in new[]{"Strip","Face","Dia mm","Actual pitch mm","Provided mm²/m","Reviewed required mm²/m","Governing case/zone","Count","Face depth mm","In-cell length mm","In-cell kg","Reviewed cut mm","Reviewed cut kg","Status"})t.Columns.Add(c);
        foreach(var m in mats)t.Rows.Add(m.Strip,m.Face,F(m.Dia),F(m.Pitch),F(m.Provided),F(m.Required),m.Governing,m.Count,F(m.FaceDepth),F(m.InCellLength),F(m.InCellMass),m.Cut is double c?F(c):"NOT CHECKED",m.CutMass is double w?F(w):"NOT CHECKED","Continuous in-cell segment; boundary continuity held");
        var btable=new DataTable("Strip action and punching evidence");btable.Columns.Add("Item");btable.Columns.Add("Value");btable.Columns.Add("Basis");
        btable.Rows.Add("Identity",p.Id+" / "+p.Story+" / "+p.Property,p.SourceHash);btable.Rows.Add("Geometry",$"{F(p.X)}×{F(p.Y)}×{F(p.D)} mm",p.GeometryBasis);
        btable.Rows.Add("Support",p.ColumnId+" / centered column "+F(p.ColumnX)+"×"+F(p.ColumnY)+" mm",p.NeighbourSupportBasis);
        btable.Rows.Add("Axes","Positive moment bottom tension; negative top; reviewed effective signed actions incl twist",p.AxesBasis);
        btable.Rows.Add("Materials and code",$"fck {F(p.Fck)} MPa; fy {F(p.Fy)} MPa; cover/clear {F(p.Cover)}/{F(p.Clear)} mm; density {F(p.Density)} kg/m³",p.Code+" — adopted limits NOT CHECKED");
        btable.Rows.Add("Central support zones",$"X along-run band {F(p.XSupportBand)} mm; Y along-run band {F(p.YSupportBand)} mm","Reviewed physical zones; full-length uniform bar envelope, no automatic curtailment");
        foreach(var band in bands)btable.Rows.Add(band.Strip,$"Transverse coordinates {F(band.Lo)}–{F(band.Hi)} mm","Non-overlapping exact strip partition");
        foreach(var a in actions)btable.Rows.Add(a.Case+" / "+a.Strip+" / "+a.Zone,$"M {F(a.Moment)} kNm/m; V {F(a.Shear)} kN/m; Top/Bottom {F(a.TopSteel)}/{F(a.BottomSteel)} mm²/m",a.Basis);
        foreach(var i in inputs)btable.Rows.Add(i.Strip+" / "+i.Face,$"Dia/max pitch/min steel {F(i.Dia)}/{F(i.MaxPitch)}/{F(i.MinimumSteel)}; reviewed cut {(i.ReviewedCut is double c?F(c):"not supplied")}",i.Basis);
        foreach(var r in punches){var pr=punching.Single(x=>x.Case==r.Case);btable.Rows.Add("Punch "+r.Case,$"offset/d {F(r.Offset)}/{F(r.Depth)} mm; b0 {F(pr.Perimeter)} mm; inside area {F(pr.AreaInside)} mm²; concurrent net V/Mx/My {F(r.V)}/{F(r.Mx)}/{F(r.My)} kN/kNm; |V|/(b0d) {F(pr.AverageStress)} MPa; reviewed max/limit {(r.ReviewedMaxStress is double max?F(max)+"/"+F(r.ReviewedLimit!.Value):"not supplied")}; "+pr.Status,r.Basis);}
        if(punches.Length==0)btable.Rows.Add("Punching","NOT CHECKED","No reviewed concurrent perimeter evidence");
        foreach(string check in new[]{"Code flexural and membrane/twist resistance","Code punching transfer/capacity and shear reinforcement","One-way shear","Deflection / creep / crack width","Code strip width and DDM applicability","Development / laps / continuity / structural integrity bars"})btable.Rows.Add(check,"NOT CHECKED",Notice);
        return new(p,bands.ToArray(),mats.ToArray(),punches.ToArray(),punching.ToArray(),t,btable);
    }
    internal static Line[] Drawing(Result r)
    {
        var p=r.Panel;var lines=new List<Line>();double gap=Math.Max(500,p.X*.15);
        void Rect(string layer,double x,double y,double w,double h)=>lines.AddRange([new(layer,x,y,x+w,y),new(layer,x+w,y,x+w,y+h),new(layer,x+w,y+h,x,y+h),new(layer,x,y+h,x,y)]);
        foreach(string face in new[]{"T","B"})
        {
            double o=face=="T"?0:p.X+gap;
            Rect(face+"_CELL",o,0,p.X,p.Y);Rect(face+"_COLUMN",o+(p.X-p.ColumnX)/2,(p.Y-p.ColumnY)/2,p.ColumnX,p.ColumnY);
            foreach(var b in r.Bands.Where(b=>b.Strip.EndsWith("C"))){
                if(b.Strip.StartsWith("X"))Rect(face+"_XC_ZONE",o,b.Lo,p.X,b.Hi-b.Lo);
                else Rect(face+"_YC_ZONE",o+b.Lo,0,b.Hi-b.Lo,p.Y);
            }
            Rect(face+"_X_SUPPORT_BAND",o+(p.X-p.XSupportBand)/2,0,p.XSupportBand,p.Y);
            Rect(face+"_Y_SUPPORT_BAND",o,(p.Y-p.YSupportBand)/2,p.X,p.YSupportBand);
            foreach(var m in r.Mats.Where(m=>m.Face==face))for(int j=0;j<m.Count;j++){
                double v=m.First+j*m.Pitch;string layer=m.Strip+"_"+face;
                lines.Add(m.Strip.StartsWith("X")?new(layer,o,v,o+p.X,v):new(layer,o+v,0,o+v,p.Y));
            }
        }
        // Different reviewed offsets are drawn once each; only on top plan.
        foreach(var offset in r.PunchRows.Select(x=>x.Offset).Distinct())
            Rect("PUNCH_REVIEW", (p.X-p.ColumnX)/2-offset,(p.Y-p.ColumnY)/2-offset,p.ColumnX+2*offset,p.ColumnY+2*offset);
        return lines.ToArray();
    }
    internal static string Svg(Result r)
    {
        var p=r.Panel;double gap=Math.Max(500,p.X*.15);XNamespace s="http://www.w3.org/2000/svg";
        var svg=new XElement(s+"svg",new XAttribute("width",1200),new XAttribute("viewBox",FormattableString.Invariant($"-200 -550 {2*p.X+gap+400} {p.Y+800}")),new XElement(s+"title",Notice),
            new XElement(s+"text",new XAttribute("x",0),new XAttribute("y",-350),new XAttribute("font-size",150),"TOP — interior cell / support bands — NOT FOR CONSTRUCTION"),
            new XElement(s+"text",new XAttribute("x",p.X+gap),new XAttribute("y",-150),new XAttribute("font-size",150),"BOTTOM — span bands / continuous review"));
        foreach(var l in Drawing(r)){
            bool band=l.Layer.Contains("ZONE")||l.Layer.Contains("BAND");var line=new XElement(s+"line",new XAttribute("x1",l.X),new XAttribute("x2",l.X2),new XAttribute("y1",p.Y-l.Y),new XAttribute("y2",p.Y-l.Y2),new XAttribute("class",l.Layer),
                new XAttribute("stroke",l.Layer=="PUNCH_REVIEW"?"#e88722":band?"#777777":l.Layer.EndsWith("CELL")||l.Layer.EndsWith("COLUMN")?"black":l.Layer.StartsWith("X")?"#ae3942":"#2463a8"),new XAttribute("stroke-width",band?6:l.Layer=="PUNCH_REVIEW"?10:4));
            if(band)line.Add(new XAttribute("stroke-dasharray","50 30"));svg.Add(line);
        }return svg.ToString();
    }
    internal static string Dxf(Result r)
    {
        var sb=new System.Text.StringBuilder();void B(int n,object v)=>sb.Append(n).Append("\r\n").Append(Convert.ToString(v,CultureInfo.InvariantCulture)).Append("\r\n");
        B(0,"SECTION");B(2,"HEADER");B(9,"$INSUNITS");B(70,4);B(0,"ENDSEC");B(0,"SECTION");B(2,"ENTITIES");
        foreach(var l in Drawing(r)){B(0,"LINE");B(8,l.Layer);B(10,l.X);B(20,l.Y);B(30,0);B(11,l.X2);B(21,l.Y2);B(31,0);}
        B(0,"TEXT");B(8,"REVIEW_ONLY");B(10,0);B(20,r.Panel.Y+250);B(30,0);B(40,150);B(1,"INTERIOR FLAT SLAB REVIEW - TOP LEFT / BOTTOM RIGHT - NOT FOR CONSTRUCTION");
        B(0,"ENDSEC");B(0,"EOF");return sb.ToString();
    }
}
