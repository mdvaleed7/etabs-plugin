using System.Data;
using System.Globalization;
using System.Xml.Linq;
namespace CSiNET8PluginExample1;
internal static class SlabOpeningReview
{
    internal const string Notice="OPENING TRIM GEOMETRY ONLY — NOT FOR CONSTRUCTION. Actual opening redistribution, shear/punching, required additional reinforcement, code development and fabrication NOT CHECKED.";
    internal static readonly string[] Sides=["S","N","W","E"];
    internal record Opening(string Id,double X,double Y,double W,double H,string Basis);
    internal record Trim(string OpeningId,string Side,string Face,int Count,double Offset,double Pitch,double StartExtension,double EndExtension,double ReviewedDevelopment,double RequiredArea,string Basis);
    internal record Bar(string Id,string SourceId,string Mat,string Kind,string OpeningSide,double Dia,double FaceDepth,double X1,double Y1,double X2,double Y2,double Length,double Mass);
    internal record Line(string Layer,double X,double Y,double X2,double Y2);
    internal record Result(SlabMatReview.Result Base,Opening[] Openings,Bar[] Bars,DataTable Schedule,DataTable Basis);
    static bool Pos(double x)=>double.IsFinite(x)&&x>0;
    static bool Named(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    static void Need(bool v,string why){if(!v)throw new InvalidDataException(why);}
    static string F(double x)=>x.ToString("0.###",CultureInfo.InvariantCulture);
    static bool XBar(Bar b)=>b.Mat.StartsWith("X");
    static double Along0(Bar b)=>XBar(b)?b.X1:b.Y1;
    static double Along1(Bar b)=>XBar(b)?b.X2:b.Y2;
    static double Perp(Bar b)=>XBar(b)?b.Y1:b.X1;
    internal static Result Build(SlabMatReview.Result baseline,Opening[] holes,Trim[] trims,double minLigament,double minStraightSegment,string basis,bool reviewed)
    {
        var p=baseline.Panel;Need(p.OpeningBase&&reviewed&&Named(basis)&&Pos(minLigament)&&Pos(minStraightSegment)&&minLigament>=2*p.Cover,
            "Use explicit reviewed opening baseline, actual opening-specific action/steel, ligament and minimum straight segment basis.");
        Need(holes.Length is >0 and <=10&&holes.Select(h=>h.Id).Distinct(StringComparer.Ordinal).Count()==holes.Length&&holes.All(h=>Named(h.Id)&&Named(h.Basis)&&new[]{h.X,h.Y,h.W,h.H}.All(Pos)&&
            h.X>=minLigament&&h.Y>=minLigament&&p.X-h.X-h.W>=minLigament&&p.Y-h.Y-h.H>=minLigament),
            "Only reviewed interior rectangular openings with sufficient actual edge ligaments; unique IDs, no touching/boundary openings.");
        for(int i=0;i<holes.Length;i++)for(int j=i+1;j<holes.Length;j++)
        {
            var a=holes[i];var b=holes[j];double dx=Math.Max(0,Math.Max(a.X-b.X-b.W,b.X-a.X-a.W)),dy=Math.Max(0,Math.Max(a.Y-b.Y-b.H,b.Y-a.Y-a.H));
            Need(Math.Sqrt(dx*dx+dy*dy)>=minLigament,"Openings overlap, touch or lack reviewed inter-opening ligament.");
        }
        Need(baseline.Mats.Length==4&&baseline.Mats.Sum(m=>m.Count)<=10000,"Base mat roster invalid or excessive for reviewed individual clipping.");
        var required=holes.SelectMany(h=>Sides.SelectMany(side=>new[]{"T","B"}.Select(face=>(h.Id,side,face)))).ToHashSet();
        Need(trims.Length==required.Count&&trims.Select(t=>(t.OpeningId,t.Side,t.Face)).Distinct().Count()==trims.Length&&required.SetEquals(trims.Select(t=>(t.OpeningId,t.Side,t.Face))),
            "Every opening needs explicit trim review at all four sides on both faces; no default missing row.");
        var bars=new List<Bar>();
        Bar Make(string id,string source,SlabMatReview.Mat m,string kind,string side,double a,double b,double v)
        {
            double len=b-a;Need(len>=minStraightSegment,"Straight bar fragment shorter than reviewed minimum: "+id);
            bool x=m.Id.StartsWith("X");double area=Math.PI*m.Dia*m.Dia/4;
            return new(id,source,m.Id,kind,side,m.Dia,m.FaceDepth,x?a:v,x?v:a,x?b:v,x?v:b,len,len*area*p.Density/1e9);
        }
        // Conservatively reserve a rectangular clearance envelope around each actual hole.
        (double A,double B)[] Cuts(SlabMatReview.Mat m,double v,double low,double high)
        {
            bool x=m.Id.StartsWith("X");double clearance=p.Cover+m.Dia/2;
            return holes.Where(h=>v>(x?h.Y:h.X)-clearance&&v<(x?h.Y+h.H:h.X+h.W)+clearance)
                .Select(h=>(A:Math.Max(low,(x?h.X:h.Y)-clearance),B:Math.Min(high,(x?h.X+h.W:h.Y+h.H)+clearance)))
                .Where(c=>c.B>c.A).OrderBy(c=>c.A).ToArray();
        }
        foreach(var m in baseline.Mats)
        {
            bool x=m.Id.StartsWith("X");double lo=p.Cover,hi=(x?p.X:p.Y)-p.Cover;
            for(int j=0;j<m.Count;j++)
            {
                double v=m.EdgeOffset+j*m.Pitch;string source=m.Id+"-"+(j+1).ToString("D4",CultureInfo.InvariantCulture);var cuts=Cuts(m,v,lo,hi);double cursor=lo;int serial=0;
                foreach(var c in cuts){
                    if(c.A>cursor)bars.Add(Make(source+"-"+(++serial).ToString("D2"),source,m,"BASE CLIPPED","",cursor,c.A,v));
                    cursor=Math.Max(cursor,c.B);
                }
                if(hi>cursor)bars.Add(Make(source+"-"+(++serial).ToString("D2"),source,m,cuts.Length==0?"BASE UNCUT":"BASE CLIPPED","",cursor,hi,v));
                Need(serial>0,"Opening eliminated whole base bar; unsupported. "+source);
            }
        }
        int baseCount=bars.Count;Need(baseCount<=40000,"Clipped bar count exceeds bounded preview limit.");
        foreach(var t in trims)
        {
            var h=holes.Single(h=>h.Id==t.OpeningId);bool x=t.Side is "S" or "N";bool positive=t.Side is "N" or "E";
            var m=baseline.Mats.Single(m=>m.Id==(x?"X":"Y")+t.Face);double dia=m.Dia,clearance=p.Cover+dia/2;
            Need(Named(t.Basis)&&t.Count is >0 and <=12&&new[]{t.Offset,t.Pitch,t.StartExtension,t.EndExtension,t.ReviewedDevelopment,t.RequiredArea}.All(Pos)
                &&t.Offset>=clearance&&t.Pitch-dia>=p.MinimumClear&&t.StartExtension>=t.ReviewedDevelopment&&t.EndExtension>=t.ReviewedDevelopment
                &&t.Count*Math.PI*dia*dia/4+1e-9>=t.RequiredArea,"Trim count/area, offset, pitch, straight reviewed development or basis inadequate for "+h.Id+"/"+t.Side+"/"+t.Face);
            double a=(x?h.X:h.Y)-t.StartExtension,b=(x?h.X+h.W:h.Y+h.H)+t.EndExtension;
            double edge=positive?(x?h.Y+h.H:h.X+h.W):(x?h.Y:h.X),across=x?p.Y:p.X,along=x?p.X:p.Y;
            Need(a>=p.Cover&&b<=along-p.Cover,"Trim extensions must fit inside actual panel; other anchorage not supported.");
            for(int j=0;j<t.Count;j++)
            {
                double v=edge+(positive?1:-1)*(t.Offset+j*t.Pitch);
                Need(v>=clearance&&v<=across-clearance&&Cuts(m,v,a,b).Length==0,"Trim bar enters opening clearance envelope or outer cover; revise reviewed geometry.");
                string source=h.Id+"-"+t.Side+"-"+t.Face;var bar=Make("TRIM-"+source+"-"+(j+1).ToString("D2"),source,m,"TRIM",h.Id+"/"+t.Side,a,b,v);
                foreach(var other in bars.Where(q=>q.Mat==bar.Mat))
                {
                    double transverse=Math.Abs(Perp(other)-v),longitudinal=Math.Max(0,Math.Max(Along0(other)-b,a-Along1(other)));
                    // Same-plane parallel bars including end-to-end gaps; X/Y crossing layers already reviewed in base.
                    Need(Math.Sqrt(transverse*transverse+longitudinal*longitudinal)+1e-8>=dia+p.MinimumClear,
                        "Trim clashes with parallel base/trim bar "+other.Id+"; revise reviewed offsets/count/pitch.");
                }
                bars.Add(bar);
            }
        }
        var schedule=new DataTable("Individual base segments and trim bar geometry");
        foreach(string c in new[]{"Bar ID","Original bar / trim source","Mat","Kind","Opening side","Dia mm","Depth from face mm","X1 mm","Y1 mm","X2 mm","Y2 mm","Straight in-panel mm","In-panel kg","Cut / anchorage status"})schedule.Columns.Add(c);
        foreach(var b in bars)schedule.Rows.Add(b.Id,b.SourceId,b.Mat,b.Kind,b.OpeningSide,F(b.Dia),F(b.FaceDepth),F(b.X1),F(b.Y1),F(b.X2),F(b.Y2),F(b.Length),F(b.Mass),"Straight shown only — fabrication NOT CHECKED");
        var evidence=baseline.Basis.Copy();evidence.TableName="Actual openings, trim review and source actions";
        evidence.Rows.Add("Actual opening scope",$"Reviewed min ligament {F(minLigament)} mm; minimum segment {F(minStraightSegment)} mm; individual clearance envelope cover + radius",basis);
        foreach(var h in holes)evidence.Rows.Add("Opening "+h.Id,$"Local X/Y {F(h.X)}/{F(h.Y)} mm; W/H {F(h.W)}/{F(h.H)} mm",h.Basis);
        foreach(var t in trims)evidence.Rows.Add("Trim "+t.OpeningId+"/"+t.Side+"/"+t.Face,$"Count {t.Count}; offset {F(t.Offset)}; pitch {F(t.Pitch)}; extensions {F(t.StartExtension)}/{F(t.EndExtension)}; reviewed straight development {F(t.ReviewedDevelopment)} mm; required total area {F(t.RequiredArea)} mm²",t.Basis);
        foreach(var m in baseline.Mats)
        {
            var bs=bars.Where(b=>b.Mat==m.Id&&b.Kind!="TRIM").ToArray();var ts=bars.Where(b=>b.Mat==m.Id&&b.Kind=="TRIM").ToArray();
            evidence.Rows.Add(m.Id+" quantities",$"Uncut reference {F(m.InPanelLength*m.Count)} mm; clipped retained {F(bs.Sum(b=>b.Length))} mm; trim {F(ts.Sum(b=>b.Length))} mm; combined in-panel kg {F(bs.Sum(b=>b.Mass)+ts.Sum(b=>b.Mass))}","Original base external cut lengths invalidated; no multi-panel/fabrication quantities.");
        }
        foreach(string check in new[]{"Opening demand redistribution / required trim / interrupted bar replacement","Local shear / crack width / structural integrity / corner diagonal steel","Development / laps / actual code opening limits","Nonrectangular, boundary, slab-column punching and transfer openings"})evidence.Rows.Add(check,"NOT CHECKED",Notice);
        return new(baseline,holes.ToArray(),bars.ToArray(),schedule,evidence);
    }
    internal static Line[] Drawing(Result r)
    {
        var p=r.Base.Panel;double gap=Math.Max(500,p.X*.15);var lines=new List<Line>();
        void Rect(string layer,double x,double y,double w,double h)=>lines.AddRange([new(layer,x,y,x+w,y),new(layer,x+w,y,x+w,y+h),new(layer,x+w,y+h,x,y+h),new(layer,x,y+h,x,y)]);
        foreach(string face in new[]{"B","T"})
        {
            double o=face=="T"?p.X+gap:0;Rect(face+"_PANEL",o,0,p.X,p.Y);
            foreach(var h in r.Openings)Rect(face+"_OPENING",o+h.X,h.Y,h.W,h.H);
            foreach(var b in r.Bars.Where(b=>b.Mat.EndsWith(face)))lines.Add(new(b.Kind=="TRIM"?"TRIM_"+b.Mat:b.Mat,o+b.X1,b.Y1,o+b.X2,b.Y2));
        }
        // Exact transverse section at each opening's center Y. Only geometrically intersected bars are drawn.
        for(int j=0;j<r.Openings.Length;j++)
        {
            var h=r.Openings[j];double y=h.Y+h.H/2,sy=-(j+1)*(p.D+gap),cursor=0;
            foreach(var v in r.Openings.Where(v=>y>v.Y&&y<v.Y+v.H).OrderBy(v=>v.X))
            {if(v.X>cursor)Rect("SECTION_CONCRETE",cursor,sy,v.X-cursor,p.D);cursor=v.X+v.W;}
            if(cursor<p.X)Rect("SECTION_CONCRETE",cursor,sy,p.X-cursor,p.D);
            foreach(var b in r.Bars)
            {
                double z=sy+(b.Mat.EndsWith("T")?p.D-b.FaceDepth:b.FaceDepth);
                if(XBar(b)){if(Math.Abs(b.Y1-y)<1e-8)lines.Add(new("SECTION_"+b.Mat,b.X1,z,b.X2,z));}
                else if(y>=b.Y1&&y<=b.Y2)lines.Add(new("SECTION_"+b.Mat,b.X1-b.Dia/2,z,b.X1+b.Dia/2,z));
            }
        }
        return lines.ToArray();
    }
    internal static string Svg(Result r)
    {
        var p=r.Base.Panel;double gap=Math.Max(500,p.X*.15);XNamespace s="http://www.w3.org/2000/svg";double min=-(r.Openings.Length)*(p.D+gap);
        var svg=new XElement(s+"svg",new XAttribute("width",1200),new XAttribute("viewBox",FormattableString.Invariant($"-200 {-p.Y-500} {2*p.X+gap+400} {p.Y-min+800}")),new XElement(s+"title",Notice),
            new XElement(s+"text",new XAttribute("x",0),new XAttribute("y",-p.Y-300),new XAttribute("font-size",140),"BOTTOM — NOT FOR CONSTRUCTION"),new XElement(s+"text",new XAttribute("x",p.X+gap),new XAttribute("y",-p.Y-150),new XAttribute("font-size",140),"TOP — TRIM REVIEW"));
        foreach(var l in Drawing(r))svg.Add(new XElement(s+"line",new XAttribute("x1",l.X),new XAttribute("x2",l.X2),new XAttribute("y1",-l.Y),new XAttribute("y2",-l.Y2),new XAttribute("class",l.Layer),new XAttribute("stroke",l.Layer.StartsWith("TRIM")?"#e27c24":l.Layer.Contains("OPENING")||l.Layer.Contains("CONCRETE")||l.Layer.Contains("PANEL")?"black":l.Layer.Contains("X")?"#b52d38":"#2463a8"),new XAttribute("stroke-width",l.Layer.Contains("OPENING")||l.Layer.Contains("PANEL")?8:4)));
        for(int j=0;j<r.Openings.Length;j++)svg.Add(new XElement(s+"text",new XAttribute("x",0),new XAttribute("y",(j+1)*(p.D+gap)+160),new XAttribute("font-size",130),$"SECTION {r.Openings[j].Id}, Y={F(r.Openings[j].Y+r.Openings[j].H/2)} mm"));
        return svg.ToString();
    }
    internal static string Dxf(Result r)
    {
        var sb=new System.Text.StringBuilder();void B(int n,object v)=>sb.Append(n).Append("\r\n").Append(Convert.ToString(v,CultureInfo.InvariantCulture)).Append("\r\n");
        B(0,"SECTION");B(2,"HEADER");B(9,"$INSUNITS");B(70,4);B(0,"ENDSEC");B(0,"SECTION");B(2,"ENTITIES");
        foreach(var l in Drawing(r)){B(0,"LINE");B(8,l.Layer);B(10,l.X);B(20,l.Y);B(30,0);B(11,l.X2);B(21,l.Y2);B(31,0);}
        B(0,"TEXT");B(8,"REVIEW_ONLY");B(10,0);B(20,r.Base.Panel.Y+230);B(30,0);B(40,140);B(1,"OPENING TRIM REVIEW: NOT FOR CONSTRUCTION");B(0,"ENDSEC");B(0,"EOF");return sb.ToString();
    }
}
