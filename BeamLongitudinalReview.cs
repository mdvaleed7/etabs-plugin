using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
using static CSiNET8PluginExample1.DetailEngine;
namespace CSiNET8PluginExample1;

/// <summary>Reviewed support-face geometry and nominal reinforcement trial, not fabrication or design.</summary>
internal static class BeamLongitudinalReview
{
    internal sealed record Support(string Name,double Width,bool FreeEnd,string Basis);
    internal sealed record LinkInput(double FirstOffset,double LastOffset,double? ReviewedCut,string CutBasis);
    internal sealed record Line(double X1,double Y1,double X2,double Y2,string Layer);
    internal sealed record Label(double X,double Y,string Text);
    internal sealed record Sheet(Line[] Lines,Label[] Labels,DataTable Schedule,DataTable Basis,double Left,double Right,double Bottom,double Top);
    static string F(double x)=>x.ToString("G17",CultureInfo.InvariantCulture);
    static bool Valid(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    internal static Sheet Build((BeamInput Beam,Trial Trial)[] members,Support[] supports,LinkInput[] link,string source,double density,bool reviewed)
    {
        if(!reviewed||!Valid(source)||!double.IsFinite(density)||density<=0||density>20000||members.Length is <1 or >100||
           supports.Length!=members.Length+1||link.Length!=members.Length||members.Select(x=>x.Beam.Mark).Distinct().Count()!=members.Length)
            throw new InvalidDataException("Review complete member/support/link roster, source and density.");
        var (first,ft)=members[0];
        double[] x=new double[members.Length+1];
        for(int i=0;i<members.Length;i++)
        {
            var (b,t)=members[i];
            if(!double.IsFinite(b.Length)||b.Length<=0||!double.IsFinite(b.Width)||!double.IsFinite(b.Depth)||b.Width<=0||b.Depth<=0||
               b.Width!=first.Width||b.Depth!=first.Depth||t.Cover!=ft.Cover||t.Link!=ft.Link||t.Link<=0||t.Cover<=0||t.Legs<2||
               t.Top.Through!=ft.Top.Through||t.Bottom.Through!=ft.Bottom.Through||t.Zones.Length!=3||t.Pitch.Length!=3||
               t.Top.Extra.Length!=3||t.Bottom.Extra.Length!=3||t.Pitch.Any(p=>p<=0)||
               t.Zones.Any(z=>!double.IsFinite(z.Start)||!double.IsFinite(z.End)||z.End<=z.Start)||Math.Abs(t.Zones[0].Start)>1e-6||
               Math.Abs(t.Zones[^1].End-b.Length)>1e-6||t.Zones.Zip(t.Zones.Skip(1)).Any(a=>Math.Abs(a.First.End-a.Second.Start)>1e-6))
                throw new InvalidDataException("Unsupported shared trial geometry/through bars or native zone roster.");
            x[i+1]=x[i]+b.Length;if(!double.IsFinite(x[i+1])||x[i+1]>1e7)throw new InvalidDataException("Excessive line length.");
        }
        var lines=new List<Line>();var labels=new List<Label>();double d=first.Depth;
        var schedule=new DataTable("Reviewed longitudinal bar and link station register");
        foreach(string c in new[]{"Mark","Span / group","Item","Count","Diameter mm","Nominal displayed length each mm","Reviewed cut length each mm","Reviewed total length m","Reviewed mass kg","Geometric interval mm","Basis / status"})schedule.Columns.Add(c,typeof(object));
        var basis=new DataTable("Reviewed longitudinal support and link basis");basis.Columns.Add("Item");basis.Columns.Add("Input / review");
        basis.Rows.Add("Model/source",source);basis.Rows.Add("Steel density kg/m³",F(density));basis.Rows.Add("Limits","NOT FOR CONSTRUCTION. Main bars are nominal demand intervals, link offsets manually reviewed. No actual anchorage, hook, lap, curtailment or fabrication/design approval.");
        void Rect(double a,double b,double c,double e,string layer){lines.Add(new(a,c,b,c,layer));lines.Add(new(b,c,b,e,layer));lines.Add(new(b,e,a,e,layer));lines.Add(new(a,e,a,c,layer));}
        for(int i=0;i<supports.Length;i++)
        {
            var s=supports[i];if(!Valid(s.Name)||!Valid(s.Basis)||!double.IsFinite(s.Width)||s.Width<0||s.FreeEnd!=(s.Width==0)||s.FreeEnd&&i>0&&i<supports.Length-1)
                throw new InvalidDataException("Positive support width, or zero only for reviewed terminal free end; source required.");
            if(s.Width>0)Rect(x[i]-s.Width/2,x[i]+s.Width/2,-d*.3,d*1.3,"SUPPORT");
            labels.Add(new(x[i],d*1.4,$"{s.Name} ({F(s.Width)} mm)"));basis.Rows.Add("Support "+i,$"{s.Name}; chainage {F(x[i])}, width {F(s.Width)}, {s.Basis}");
        }
        int id=0;
        void Main(string member,string item,Bars b,double a,double e,double y,string layer,int multiplier=1)
        {
            if(b.N==0)return;if(b.N<0||b.D<=0||e<=a)throw new InvalidDataException("Invalid bar trial.");
            string mark=$"B{++id:000}";int count=checked(b.N*multiplier);
            lines.Add(new(a,y,e,y,layer));labels.Add(new((a+e)/2,y,$"{mark} {count}T{b.D}"));
            schedule.Rows.Add(mark,member,item,count,b.D,e-a,null,null,null,$"{F(a)}–{F(e)}","Nominal interval; actual cut/anchorage NOT CHECKED");
        }
        Main("Line","Top through trial",ft.Top.Through,0,x[^1],d-ft.Cover-ft.Link-ft.Top.Through.D/2d,"TOP");
        Main("Line","Bottom through trial",ft.Bottom.Through,0,x[^1],ft.Cover+ft.Link+ft.Bottom.Through.D/2d,"BOTTOM");
        for(int i=0;i<members.Length;i++)
        {
            var (b,t)=members[i];var l=link[i];double ca=x[i]+supports[i].Width/2,cb=x[i+1]-supports[i+1].Width/2;
            if(!double.IsFinite(l.FirstOffset)||!double.IsFinite(l.LastOffset)||l.FirstOffset<=0||l.LastOffset<=0||ca+l.FirstOffset>=cb-l.LastOffset)
                throw new InvalidDataException("Invalid clear span/link offsets for "+b.Mark);
            double a=ca+l.FirstOffset,e=cb-l.LastOffset;
            double Map(double u)=>x[i]+(b.Reversed?b.Length-u:u);
            var zones=t.Zones.Select((z,j)=>(z,j,A:Math.Min(Map(z.Start),Map(z.End)),B:Math.Max(Map(z.Start),Map(z.End)))).OrderBy(z=>z.A).ToArray();
            if(l.FirstOffset>zones.Where(z=>z.B>ca&&z.A<a).Min(z=>t.Pitch[z.j])||l.LastOffset>zones.Where(z=>z.B>e&&z.A<cb).Min(z=>t.Pitch[z.j]))
                throw new InvalidDataException("Reviewed terminal link gap exceeds applicable pitch.");
            if(l.ReviewedCut is double cut&&(!double.IsFinite(cut)||cut<=0||t.Legs!=2||!Valid(l.CutBasis)))throw new InvalidDataException("Reviewed cut only for two-leg link with positive length and source.");
            Rect(x[i],x[i+1],0,d,"CONCRETE");
            labels.Add(new((x[i]+x[i+1])/2,d*1.62,$"{b.Mark}  {(b.Reversed?"J→I":"I→J")}  CLEAR {F(cb-ca)} mm"));
            lines.Add(new(ca,-d*.5,cb,-d*.5,"DIM"));
            basis.Rows.Add(b.Mark+" support/link",$"Clear span {F(cb-ca)}; first/last link offset {F(l.FirstOffset)}/{F(l.LastOffset)}; prior cut {l.ReviewedCut}; {l.CutBasis}");
            double? previous=null;
            foreach(var z in zones)
            {
                var top=t.Top.Extra[z.j];var bottom=t.Bottom.Extra[z.j];
                Main(b.Mark,z.z.Name+" top extra trial",top,z.A,z.B,d-t.Cover-t.Link-t.Top.Through.D-t.Gap-top.D/2d,"TOP_EXTRA");
                Main(b.Mark,z.z.Name+" bottom extra trial",bottom,z.A,z.B,t.Cover+t.Link+t.Bottom.Through.D+t.Gap+bottom.D/2d,"BOTTOM_EXTRA");
                basis.Rows.Add(b.Mark+" "+z.z.Name,$"Native I {F(z.z.Start)}–{F(z.z.End)}; top {F(z.z.Top.Top)} ({z.z.Top.TopCase}); bottom {F(z.z.Bottom.Bottom)} ({z.z.Bottom.BottomCase}); shear {F(z.z.Shear.Shear)} ({z.z.Shear.ShearCase}); pitch {t.Pitch[z.j]}");
                double lo=Math.Max(a,z.A),hi=Math.Min(e,z.B);if(hi<=lo)continue;
                int spaces=checked((int)Math.Ceiling((hi-lo)/t.Pitch[z.j]));if(spaces>10000)throw new InvalidDataException("Too many link stations.");
                int count=0;
                for(int j=0;j<=spaces;j++){double pos=j==spaces?hi:lo+(hi-lo)*j/spaces;if(previous.HasValue&&Math.Abs(pos-previous.Value)<1e-6)continue;previous=pos;lines.Add(new(pos,t.Cover,pos,d-t.Cover,"LINK"));count++;}
                if(count==0)continue;
                string mark=$"L{++id:000}";double? total=l.ReviewedCut.HasValue?count*l.ReviewedCut/1000:null;
                double? mass=total*density*Math.PI*Math.Pow(t.Link/1000d,2)/4;
                schedule.Rows.Add(mark,b.Mark,z.z.Name+" link stations",count,t.Link,null,l.ReviewedCut,total,mass,$"{F(lo)}–{F(hi)}",l.ReviewedCut.HasValue?"Prior reviewed cut: "+l.CutBasis:"Station count only; cut/hooks/inner ties NOT CHECKED");
                labels.Add(new((lo+hi)/2,-d*.25,$"{mark} {count}×T{t.Link}"));
            }
            if(t.Side.N>0)Main(b.Mark,"Side trial both faces",t.Side,x[i],x[i+1],d*.5,"SIDE",2);
        }
        return new(lines.ToArray(),labels.ToArray(),schedule,basis,-supports[0].Width/2-d/2,x[^1]+supports[^1].Width/2+d/2,-d*.8,d*1.9);
    }
    internal static string Svg(Sheet s)
    {
        var h=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' role='img' viewBox='{F(s.Left)} {F(-s.Top)} {F(s.Right-s.Left)} {F(s.Top-s.Bottom)}'><title>Reviewed beam longitudinal — NOT FOR CONSTRUCTION</title><desc>{WebUtility.HtmlEncode(string.Join("; ",s.Basis.AsEnumerable().Select(r=>r[0]+"="+r[1])))}</desc>");
        foreach(var l in s.Lines)h.Append($"<line data-layer='{WebUtility.HtmlEncode(l.Layer)}' x1='{F(l.X1)}' y1='{F(-l.Y1)}' x2='{F(l.X2)}' y2='{F(-l.Y2)}' stroke='{(l.Layer.StartsWith("TOP")?"#174785":l.Layer.StartsWith("BOTTOM")?"#b76617":"#809099")}' vector-effect='non-scaling-stroke'/>");
        foreach(var l in s.Labels)h.Append($"<text x='{F(l.X)}' y='{F(-l.Y)}' font-size='{F((s.Top-s.Bottom)/35)}' text-anchor='middle'>{WebUtility.HtmlEncode(l.Text)}</text>");
        h.Append($"<text x='{F(s.Left+(s.Right-s.Left)/2)}' y='{F(-s.Bottom-(s.Top-s.Bottom)/35)}' font-size='{F((s.Top-s.Bottom)/35)}' text-anchor='middle' fill='#a32929'>NOT FOR CONSTRUCTION — geometry only</text>");
        return h.Append("</svg>").ToString();
    }
    internal static string Html(Sheet s)
    {
        var h=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Reviewed beam longitudinal</title><style>svg{width:100%}table{border-collapse:collapse;width:100%;table-layout:fixed}td,th{border:1px solid #aaa;overflow-wrap:anywhere}</style><body><h1>Reviewed beam longitudinal — NOT FOR CONSTRUCTION</h1>");
        h.Append(Svg(s));using var w=new StringWriter(h,CultureInfo.InvariantCulture);foreach(var table in new[]{s.Schedule,s.Basis})ScheduleExport.WriteReportTable(w,table.TableName,ScheduleExport.Rows(table),"Reviewed geometry only; no fabrication approval.");return h.Append("</body></html>").ToString();
    }
    internal static string Dxf(Sheet s)
    {
        var b=new StringBuilder();void P(int c,object v)=>b.Append(FormattableString.Invariant($"{c}\n{v}\n"));
        P(0,"SECTION");P(2,"HEADER");P(9,"$ACADVER");P(1,"AC1021");P(9,"$INSUNITS");P(70,4);P(0,"ENDSEC");P(0,"SECTION");P(2,"ENTITIES");
        foreach(var l in s.Lines){P(0,"LINE");P(8,l.Layer);P(10,l.X1);P(20,l.Y1);P(30,0);P(11,l.X2);P(21,l.Y2);P(31,0);}
        foreach(var l in s.Labels.Append(new(s.Left,s.Top,"NOT FOR CONSTRUCTION - REVIEWED GEOMETRY ONLY"))){P(0,"TEXT");P(8,"NOTE");P(10,l.X);P(20,l.Y);P(30,0);P(40,(s.Top-s.Bottom)/35);P(1,l.Text.Replace('\n',' ').Replace('\r',' '));}
        P(0,"ENDSEC");P(0,"EOF");return b.ToString();
    }
}
