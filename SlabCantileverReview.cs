using System.Data;
using System.Globalization;
using System.Xml.Linq;
namespace CSiNET8PluginExample1;
internal static class SlabCantileverReview
{
    internal const string Notice="CANTILEVER REVIEW — NOT FOR CONSTRUCTION. Supplied requirements only; adopted design, anchorage, shear and serviceability compliance NOT CHECKED.";
    internal record Panel(string Id,string Story,string Property,string SourceHash,string Code,string GeometryBasis,string RootSupportId,string FixityBasis,
        string AxisBasis,double L,double W,double D,double SupportWidth,double Cover,double Concrete,double Steel,double Clear,double Density,bool Reviewed);
    // Signed root section M (hogging negative); upward root V reaction positive. Independent reviewed values per metre.
    internal record Row(string Key,double M,double V,double RequiredTopX,double RequiredBottomX,double RequiredTopY,double RequiredBottomY,
        double? UniformDownward,double? TipDownward,string Basis);
    internal record MatInput(string Id,double Dia,double MaxPitch,double MinimumSteel,double? RootEmbed,double? RequiredDevelopment,string Basis);
    internal record Service(string Case,double TipDeflection,double ReviewedLimit,string Basis);
    internal record Mat(string Id,double Dia,double Pitch,double Provided,double Required,string Governing,int Count,double FaceDepth,double Cut,double Mass,double Offset,double Embed);
    internal record Line(string Layer,double X,double Y,double X2,double Y2);
    internal record Result(Panel Panel,Mat[] Mats,DataTable Schedule,DataTable Basis);
    static readonly string[] IDs=["XT","YT","XB","YB"];
    static bool Positive(double x)=>double.IsFinite(x)&&x>0;
    static bool Nonnegative(double x)=>double.IsFinite(x)&&x>=0;
    static bool Named(string x)=>!string.IsNullOrWhiteSpace(x)&&!x.Any(char.IsControl);
    static void Need(bool v,string why){if(!v)throw new InvalidDataException(why);}
    internal static (double M,double V) Root(double lengthM,double uniformDownward,double tipDownward)
    {
        Need(Positive(lengthM)&&double.IsFinite(uniformDownward)&&double.IsFinite(tipDownward),"Invalid cantilever statics input.");
        // 1 m width: w in kN/m² gives w kN/m; tip line load kN/m gives P kN.
        return (-uniformDownward*lengthM*lengthM/2-tipDownward*lengthM,uniformDownward*lengthM+tipDownward);
    }
    internal static Result Build(Panel p,string[] roster,Row[] rows,MatInput[] inputs,Service? service)
    {
        Need(p.Reviewed&&new[]{p.Id,p.Story,p.Property,p.Code,p.GeometryBasis,p.RootSupportId,p.FixityBasis,p.AxisBasis}.All(Named)&&p.SourceHash.Length==64&&p.SourceHash.All(Uri.IsHexDigit),
            "Review exact slab, support ID, fixed-root/free-tip orientation, model SHA and adopted code basis.");
        Need(new[]{p.L,p.W,p.D,p.SupportWidth,p.Cover,p.Concrete,p.Steel,p.Clear,p.Density}.All(Positive)&&p.L>2*p.Cover&&p.W>2*p.Cover&&p.SupportWidth>p.Cover&&p.L<=30000&&p.W<=30000,
            "Invalid rectangular cantilever geometry/materials; one fixed support edge and three free edges only.");
        Need(roster.Length is >0 and <=10000&&roster.All(Named)&&roster.Distinct(StringComparer.Ordinal).Count()==roster.Length&&rows.Select(r=>r.Key).Distinct(StringComparer.Ordinal).Count()==rows.Length&&roster.ToHashSet().SetEquals(rows.Select(r=>r.Key)),
            "Exact complete case/step/root strip roster required.");
        Need(rows.All(r=>Named(r.Basis)&&new[]{r.M,r.V}.All(double.IsFinite)&&new[]{r.RequiredTopX,r.RequiredBottomX,r.RequiredTopY,r.RequiredBottomY}.All(Nonnegative)
            &&(r.M>=0||r.RequiredTopX>0)&&(r.M<=0||r.RequiredBottomX>0)&&(r.UniformDownward.HasValue==r.TipDownward.HasValue))&&rows.Any(r=>r.M<0),
            "Gravity hogging case and reviewed tension-face requirements needed; positive reversal requires bottom X steel. Supply both or neither statics load.");
        foreach(var r in rows.Where(r=>r.UniformDownward.HasValue))
        {
            var (m,v)=Root(p.L/1000,r.UniformDownward!.Value,r.TipDownward!.Value);
            bool Match(double a,double b)=>Math.Abs(a-b)<=Math.Max(.001,Math.Abs(b)*.001);
            Need(Match(r.M,m)&&Match(r.V,v),"Reviewed equivalent one-metre strip statics disagrees for "+r.Key);
        }
        Need(inputs.Length==4&&inputs.Select(i=>i.Id).Distinct(StringComparer.Ordinal).Count()==4&&IDs.ToHashSet().SetEquals(inputs.Select(i=>i.Id))&&
            inputs.All(i=>Named(i.Basis)&&Positive(i.Dia)&&Positive(i.MaxPitch)&&Positive(i.MinimumSteel)),"Supply distinct four reviewed mats, bar diameter, max pitch, minimum steel and basis.");
        var by=inputs.ToDictionary(i=>i.Id);Need(p.D-2*p.Cover-inputs.Sum(i=>i.Dia)>=p.Clear,"Top/bottom crossed mats lack central clearance.");
        var result=new List<Mat>();
        foreach(var id in IDs)
        {
            var i=by[id];bool x=id[0]=='X';string face=id[1].ToString();
            if(x)Need(i.RootEmbed is double embed&&Positive(embed)&&i.RequiredDevelopment is double dev&&Positive(dev)&&embed>=dev&&embed<=p.SupportWidth-p.Cover,
                "X bars require separately reviewed actual straight root embed, required development length, and sufficient support depth; held if hooked/other anchorage required.");
            else Need(i.RootEmbed is null&&i.RequiredDevelopment is null,"Y distribution runs transverse, no X direction root embed input.");
            double As(Row r)=>id switch{"XT"=>r.RequiredTopX,"XB"=>r.RequiredBottomX,"YT"=>r.RequiredTopY,_=>r.RequiredBottomY};
            var g=rows.OrderByDescending(As).ThenBy(r=>r.Key,StringComparer.Ordinal).First();double req=Math.Max(i.MinimumSteel,As(g)),a=Math.PI*i.Dia*i.Dia/4;
            double offset=p.Cover+i.Dia/2,spread=(x?p.W:p.L)-2*offset,run=x?p.L-p.Cover+i.RootEmbed!.Value:p.W-2*p.Cover;
            double max=Math.Min(i.MaxPitch,1000*a/req);Need(spread>0&&run>0&&max>0&&spread/max<=4999,"Invalid or excessive bar grid.");
            int intervals=(int)Math.Ceiling(spread/max);double pitch=spread/intervals;
            Need(pitch-i.Dia+1e-9>=p.Clear,"Cannot meet reviewed steel, pitch and clear spacing.");
            double depth=p.Cover+(x?0:by["X"+face].Dia)+i.Dia/2;
            double mass=(intervals+1)*run*a*p.Density/1e9;
            result.Add(new(id,i.Dia,pitch,1000*a/pitch,req,As(g)>=i.MinimumSteel?g.Key:"REVIEWED MINIMUM",intervals+1,depth,run,mass,offset,i.RootEmbed??0));
        }
        var t=new DataTable("Cantilever straight bar schedule — review only");
        foreach(string c in new[]{"Mat","Dia mm","Pitch mm","Provided mm²/m","Required mm²/m","Governing case","Count","Depth from face mm","Root embed mm","Straight length each mm","Straight kg","Status"})t.Columns.Add(c);
        string N(double x)=>x.ToString("0.###",CultureInfo.InvariantCulture);
        foreach(var m in result)t.Rows.Add(m.Id,N(m.Dia),N(m.Pitch),N(m.Provided),N(m.Required),m.Governing,m.Count,N(m.FaceDepth),N(m.Embed),N(m.Cut),N(m.Mass),"Meets supplied quantities only");
        var b=new DataTable("Cantilever geometry, actions and reviewed criteria");b.Columns.Add("Item");b.Columns.Add("Value");b.Columns.Add("Basis");
        b.Rows.Add("Identity",p.Id+" / "+p.Story+" / "+p.Property,p.SourceHash);
        b.Rows.Add("Geometry",$"L {N(p.L)} mm, W {N(p.W)} mm, D {N(p.D)} mm; root width {N(p.SupportWidth)}; cover {N(p.Cover)} mm",p.GeometryBasis);
        b.Rows.Add("Fixity",p.RootSupportId+" at X=0; free tip at +X",p.FixityBasis);
        b.Rows.Add("Axes", "Negative root M = top X tension; positive root M = bottom X tension; upward V positive",p.AxisBasis);
        b.Rows.Add("Materials",$"fck {p.Concrete} MPa / fy {p.Steel} MPa / clear gap {p.Clear} mm / density {p.Density} kg/m³",p.Code);
        foreach(var row in rows)b.Rows.Add(row.Key,$"M {N(row.M)} kNm/m; V {N(row.V)} kN/m; XT/XB/YT/YB required {N(row.RequiredTopX)}/{N(row.RequiredBottomX)}/{N(row.RequiredTopY)}/{N(row.RequiredBottomY)} mm²/m"+
            (row.UniformDownward.HasValue?$"; independently checked strip statics w={N(row.UniformDownward.Value)} kN/m² P={N(row.TipDownward!.Value)} kN/m":"; statics not supplied"),row.Basis);
        foreach(var m in inputs)b.Rows.Add(m.Id,$"Max pitch {N(m.MaxPitch)} mm; minimum steel {N(m.MinimumSteel)} mm²/m; required straight development {(m.RequiredDevelopment is double d?N(d):"NA")}",m.Basis);
        if(service is not null)
        {
            Need(Named(service.Case)&&Named(service.Basis)&&double.IsFinite(service.TipDeflection)&&Positive(service.ReviewedLimit),"Review signed SLS deflection, positive supplied limit and source.");
            b.Rows.Add("SLS tip displacement",service.Case+" / "+N(service.TipDeflection)+" mm vs "+N(service.ReviewedLimit)+" mm: "+(Math.Abs(service.TipDeflection)<=service.ReviewedLimit?"WITHIN SUPPLIED LIMIT":"EXCEEDS SUPPLIED LIMIT"),service.Basis+"; code criterion not verified");
        }
        else b.Rows.Add("SLS tip displacement","NOT CHECKED","No reviewed serviceability result");
        foreach(string status in new[]{"Adopted-code flexural resistance and minimum reinforcement/spacing","One-way shear capacity","Code development length / anchorage / support fixity","Crack width / long-term deflection","Re-entrant or unsupported geometry / punching"})b.Rows.Add(status,"NOT CHECKED",Notice);
        return new(p,result.ToArray(),t,b);
    }
    internal static Line[] Drawing(Result r)
    {
        var p=r.Panel;double gap=Math.Max(500,p.L*.15),shift=p.L+p.SupportWidth+gap;
        var lines=new List<Line>();
        void Rect(string layer,double x,double y,double w,double h)=>lines.AddRange([new(layer,x,y,x+w,y),new(layer,x+w,y,x+w,y+h),new(layer,x+w,y+h,x,y+h),new(layer,x,y+h,x,y)]);
        foreach(var face in new[]{"T","B"})
        {
            double o=face=="T"?0:shift;
            Rect(face+"_PANEL",o,0,p.L,p.W);Rect(face+"_ROOT",o-p.SupportWidth,0,p.SupportWidth,p.W);
            foreach(var m in r.Mats.Where(m=>m.Id.EndsWith(face)))
                for(int j=0;j<m.Count;j++){
                    double v=m.Offset+j*m.Pitch;
                    lines.Add(m.Id[0]=='X'?new(m.Id,o-m.Embed,v,o+p.L-p.Cover,v):new(m.Id,o+v,p.Cover,o+v,p.W-p.Cover));
                }
        }
        double sy=-p.D-gap;Rect("SECTION_SLAB",0,sy,p.L,p.D);Rect("SECTION_ROOT",-p.SupportWidth,sy,p.SupportWidth,p.D);
        foreach(var m in r.Mats.Where(m=>m.Id[0]=='X'))
        {
            double z=sy+(m.Id=="XT"?p.D-m.FaceDepth:m.FaceDepth);
            lines.Add(new("SECTION_"+m.Id,-m.Embed,z,p.L-p.Cover,z));
        }
        return lines.ToArray();
    }
    internal static string Svg(Result r)
    {
        var p=r.Panel;var lines=Drawing(r);double xmin=-p.SupportWidth-250,xmax=lines.Max(l=>Math.Max(l.X,l.X2))+250,ymin=lines.Min(l=>Math.Min(l.Y,l.Y2))-250,ymax=p.W+700;
        XNamespace s="http://www.w3.org/2000/svg";var svg=new XElement(s+"svg",new XAttribute("viewBox",FormattableString.Invariant($"{xmin} {-ymax} {xmax-xmin} {ymax-ymin}")),new XAttribute("width",1200),
            new XElement(s+"title",Notice),new XElement(s+"text",new XAttribute("x",0),new XAttribute("y",-p.W-400),new XAttribute("font-size",150),"TOP / root left / free tip right — NOT FOR CONSTRUCTION"),
            new XElement(s+"text",new XAttribute("x",p.L+p.SupportWidth+Math.Max(500,p.L*.15)),new XAttribute("y",-p.W-100),new XAttribute("font-size",140),"BOTTOM"),new XElement(s+"text",new XAttribute("x",0),new XAttribute("y",p.D+Math.Max(500,p.L*.15)+190),new XAttribute("font-size",130),"SECTION — straight embed only"));
        foreach(var l in lines)svg.Add(new XElement(s+"line",new XAttribute("x1",l.X),new XAttribute("y1",-l.Y),new XAttribute("x2",l.X2),new XAttribute("y2",-l.Y2),new XAttribute("class",l.Layer),new XAttribute("stroke",l.Layer.Contains("XT")?"#b52d38":l.Layer is "XB" or "SECTION_XB"?"#2463a8":l.Layer is "YT" or "YB"?"#8d55a3":"black"),new XAttribute("stroke-width",l.Layer.Contains("PANEL")||l.Layer.Contains("ROOT")?8:4)));
        return svg.ToString();
    }
    internal static string Dxf(Result r)
    {
        var sb=new System.Text.StringBuilder();void B(int n,object v)=>sb.Append(n).Append("\r\n").Append(Convert.ToString(v,CultureInfo.InvariantCulture)).Append("\r\n");
        B(0,"SECTION");B(2,"HEADER");B(9,"$INSUNITS");B(70,4);B(0,"ENDSEC");B(0,"SECTION");B(2,"ENTITIES");
        foreach(var l in Drawing(r)){B(0,"LINE");B(8,l.Layer);B(10,l.X);B(20,l.Y);B(30,0);B(11,l.X2);B(21,l.Y2);B(31,0);}
        B(0,"TEXT");B(8,"REVIEW_ONLY");B(10,0);B(20,r.Panel.W+300);B(30,0);B(40,150);B(1,"CANTILEVER: TOP left / BOTTOM right / SECTION below - NOT FOR CONSTRUCTION");
        B(0,"ENDSEC");B(0,"EOF");return sb.ToString();
    }
}
