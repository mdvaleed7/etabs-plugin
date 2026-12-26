using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using static CSiNET8PluginExample1.DetailEngine;
namespace CSiNET8PluginExample1;

internal static class BeamBendingReview
{
    internal enum Role{Main,Hoop,Tie}
    internal enum Shape{Unset,Straight,OneBend,TwoBends,HookedHoop,HookedTie}
    internal sealed record Item(string Id,string SourceMark,string Member,string Interval,Role Role,int Count,int Dia,double? Nominal,double? W,double? H,int Planes,int InternalLegs,double? PreviousCut);
    internal sealed record Input(Shape Shape,double StartExtension,double EndExtension,double TieTangent,double W,double H,double CornerRadius,double Gap,
        double StartTurn,double StartRadius,double StartTail,double EndTurn,double EndRadius,double EndTail,double RoundIncrement,bool SeparateTieReviewed,string Evidence);
    internal readonly record struct P(double X,double Y)
    {
        public static P operator +(P a,P b)=>new(a.X+b.X,a.Y+b.Y);
        public static P operator -(P a,P b)=>new(a.X-b.X,a.Y-b.Y);
        public static P operator *(P a,double k)=>new(a.X*k,a.Y*k);
    }
    internal sealed record Part(string Kind,double Length,P[] Points);
    internal sealed record Cut(Item Item,Input Input,Part[] Parts,double Geometric,double Rounded,double Metres,double Kg);
    internal sealed record Sheet(Cut[] Cuts,DataTable Schedule,DataTable Basis);
    static string N(double d)=>d.ToString("G17",CultureInfo.InvariantCulture);
    static string F(double d)=>d.ToString("0.###",CultureInfo.InvariantCulture);
    static bool Finite(params double[] a)=>a.All(double.IsFinite);
    static bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
    static P Dir(double degrees){var(s,c)=Math.SinCos(degrees*Math.PI/180);return new(c,s);}
    static P Delta(double heading,double turn,double radius){double a=heading*Math.PI/180,b=(heading+turn)*Math.PI/180,sg=Math.Sign(turn);return new(sg*radius*(Math.Sin(b)-Math.Sin(a)),sg*radius*(Math.Cos(a)-Math.Cos(b)));}
    internal static Item[] Roster((BeamInput Beam,Trial Trial)[] members,BeamLongitudinalReview.Sheet source)
    {
        var rows=new List<Item>();
        foreach(DataRow r in source.Schedule.Rows)
        {
            string id=(string)r["Mark"],member=(string)r["Span / group"],interval=(string)r["Geometric interval mm"];
            int count=(int)r["Count"],dia=(int)r["Diameter mm"];
            if(count<=0||dia<=0)throw new InvalidDataException("Invalid existing source roster.");
            if(r["Nominal displayed length each mm"] is double nominal){rows.Add(new(id,id,member,interval,Role.Main,count,dia,nominal,null,null,0,0,null));continue;}
            if(!r["Item"].ToString()!.Contains("link stations"))throw new InvalidDataException("Unknown schedule row.");
            var (b,t)=members.Single(x=>x.Beam.Mark==member);
            double w=b.Width-2*t.Cover-t.Link,h=b.Depth-2*t.Cover-t.Link;
            if(t.Link!=dia||t.Legs<2||w<=0||h<=0)throw new InvalidDataException("Invalid trial hoop dimensions.");
            rows.Add(new(id+"-H",id,member,interval,Role.Hoop,count,dia,null,w,h,count,t.Legs-2,r["Reviewed cut length each mm"] is double cut?cut:null));
            if(t.Legs>2)rows.Add(new(id+"-T",id,member,interval,Role.Tie,checked(count*(t.Legs-2)),dia,null,w,h,count,t.Legs-2,null));
        }
        if(rows.Count is <1 or >2000||rows.Select(r=>r.Id).Distinct().Count()!=rows.Count)throw new InvalidDataException("Invalid or excessive source roster.");
        return rows.ToArray();
    }
    internal static Cut Measure(Item item,Input i,double density)
    {
        if(item.Count<=0||item.Dia<=0||!Finite(density,i.RoundIncrement)||density<=0||density>20000||i.RoundIncrement<0||i.RoundIncrement>1000||
           string.IsNullOrWhiteSpace(i.Evidence)||i.Evidence.Any(char.IsControl))throw new InvalidDataException("Explicit reviewed shape, density and rounding source required.");
        bool start=i.StartTurn!=0,end=i.EndTurn!=0;
        void CheckEnd(bool has,double turn,double radius,double tail)
        {
            if(!Finite(turn,radius,tail)||has&&(Math.Abs(turn)<1||Math.Abs(turn)>180||radius<=item.Dia/2d||tail<=0)||!has&&(radius!=0||tail!=0))
                throw new InvalidDataException("Explicit signed bend, centreline radius > bar radius and positive tangent tail; unused fields zero.");
        }
        CheckEnd(start,i.StartTurn,i.StartRadius,i.StartTail);CheckEnd(end,i.EndTurn,i.EndRadius,i.EndTail);
        var parts=new List<Part>();P p=new(0,0);double heading=0;
        void Straight(double len){if(!Finite(len)||len<=0||len>1e7)throw new InvalidDataException("Positive reviewed tangent length required.");P q=p+Dir(heading)*len;parts.Add(new("Straight",len,[p,q]));p=q;}
        void Bend(double angle,double radius){int n=(int)Math.Ceiling(Math.Abs(angle)/2.5);parts.Add(new("Bend",Math.Abs(angle)*Math.PI/180*radius,Enumerable.Range(0,n+1).Select(k=>p+Delta(heading,angle*k/n,radius)).ToArray()));p+=Delta(heading,angle,radius);heading+=angle;}
        void Begin(P at,double direction){heading=direction-i.StartTurn;p=at-(start?Delta(heading,i.StartTurn,i.StartRadius)+Dir(heading)*i.StartTail:new P(0,0));if(start){Straight(i.StartTail);Bend(i.StartTurn,i.StartRadius);}}
        void End(){if(end){Bend(i.EndTurn,i.EndRadius);Straight(i.EndTail);}}
        if(item.Role==Role.Main)
        {
            if(i.Shape is not(Shape.Straight or Shape.OneBend or Shape.TwoBends)||!item.Nominal.HasValue||!Finite(i.StartExtension,i.EndExtension)||i.StartExtension<0||i.EndExtension<0||
               i.Shape==Shape.Straight&&(start||end)||i.Shape==Shape.OneBend&&start==end||i.Shape==Shape.TwoBends&&(!start||!end)||
               i.W!=0||i.H!=0||i.Gap!=0||i.CornerRadius!=0||i.TieTangent!=0)throw new InvalidDataException("Main path: explicit low/high chainage straight extensions plus selected bend(s).");
            Begin(new(0,0),0);Straight(item.Nominal.Value+i.StartExtension+i.EndExtension);End();
        }
        else if(item.Role==Role.Hoop)
        {
            if(i.Shape!=Shape.HookedHoop||!start||!end||i.StartTurn<=0||i.EndTurn<=0||!item.W.HasValue||!item.H.HasValue||
               !Finite(i.W,i.H,i.CornerRadius,i.Gap)||!Near(i.W,item.W.Value)||!Near(i.H,item.H.Value)||i.CornerRadius<=item.Dia/2d||i.Gap<=0||i.TieTangent!=0||i.StartExtension!=0||i.EndExtension!=0)
                throw new InvalidDataException("Hoop: matching centreline W/H, corner R, seam gap, two explicit inward hooks.");
            double r=i.CornerRadius,top=(i.W-i.Gap)/2-r;
            if(top<=0||i.H<=2*r)throw new InvalidDataException("Invalid hoop tangent geometry.");
            Begin(new((i.W-i.Gap)/2,i.H),180);Straight(top);Bend(90,r);Straight(i.H-2*r);Bend(90,r);Straight(i.W-2*r);Bend(90,r);Straight(i.H-2*r);Bend(90,r);Straight(top);End();
            if(parts.SelectMany(x=>x.Points).Any(q=>q.X< -1e-6||q.X>i.W+1e-6||q.Y< -1e-6||q.Y>i.H+1e-6))
                throw new InvalidDataException("Hook/tail leaves centreline hoop envelope.");
        }
        else
        {
            if(i.Shape!=Shape.HookedTie||!start||!end||!i.SeparateTieReviewed||!Finite(i.TieTangent)||i.TieTangent<=0||
               i.W!=0||i.H!=0||i.Gap!=0||i.CornerRadius!=0||i.StartExtension!=0||i.EndExtension!=0||!item.W.HasValue||!item.H.HasValue)
                throw new InvalidDataException("Confirm each separate tie/leg and reviewed tangent and hooks.");
            Begin(new(0,0),0);Straight(i.TieTangent);End();var pts=parts.SelectMany(x=>x.Points).ToArray();
            if(pts.Max(q=>q.X)-pts.Min(q=>q.X)>item.H.Value+1e-6||pts.Max(q=>q.Y)-pts.Min(q=>q.Y)>item.W.Value+1e-6)
                throw new InvalidDataException("Tie exceeds reviewed hoop envelope.");
        }
        // Screen nonadjacent crossings in rendered path; not fabrication clearance qualification.
        var seg=parts.SelectMany(q=>q.Points.Zip(q.Points.Skip(1))).ToArray();
        double Cross(P a,P b)=>a.X*b.Y-a.Y*b.X;
        for(int a=0;a<seg.Length;a++)for(int b=a+2;b<seg.Length;b++)
        {
            var(s,t)=seg[a];var(u,v)=seg[b];P q=t-s,r=v-u;double den=Cross(q,r);
            if(Math.Abs(den)<1e-8)
            {
                double l=q.X*q.X+q.Y*q.Y;
                if(l>1e-12&&Math.Abs(Cross(u-s,q))<1e-8)
                {
                    double f0=((u.X-s.X)*q.X+(u.Y-s.Y)*q.Y)/l,f1=((v.X-s.X)*q.X+(v.Y-s.Y)*q.Y)/l;
                    if(Math.Min(1,Math.Max(f0,f1))-Math.Max(0,Math.Min(f0,f1))>1e-8)throw new InvalidDataException("Overlapping centreline segments.");
                }
                continue;
            }
            double f=Cross(u-s,r)/den,g=Cross(u-s,q)/den;
            if(f>1e-8&&f<1-1e-8&&g>1e-8&&g<1-1e-8)throw new InvalidDataException("Crossing shape centreline segments.");
        }
        double geometric=parts.Sum(x=>x.Length),rounded=i.RoundIncrement==0?geometric:Math.Ceiling(geometric/i.RoundIncrement)*i.RoundIncrement,
            m=item.Count*rounded/1000,kg=m*Math.PI*Math.Pow(item.Dia/1000d,2)/4*density;
        if(!Finite(geometric,rounded,m,kg)||rounded<geometric-1e-6||geometric>1e7)throw new InvalidDataException("Invalid length/mass.");
        return new(item,i,parts.ToArray(),geometric,rounded,m,kg);
    }
    internal static Sheet Build(Item[] items,Input[] inputs,double density,BeamLongitudinalReview.Sheet source,bool reviewed)
    {
        if(!reviewed||items.Length==0||items.Length!=inputs.Length||items.Select(x=>x.Id).Distinct().Count()!=items.Length)
            throw new InvalidDataException("Review entire roster.");
        var original=source.Schedule.Rows.Cast<DataRow>().ToDictionary(r=>(string)r["Mark"]);
        if(!original.Keys.ToHashSet().SetEquals(items.Select(x=>x.SourceMark)))throw new InvalidDataException("Missing original schedule rows.");
        foreach(var group in items.GroupBy(x=>x.SourceMark))
        {
            var r=original[group.Key];int count=(int)r["Count"],dia=(int)r["Diameter mm"];
            if(group.Any(x=>x.Dia!=dia||x.Member!=(string)r["Span / group"]||x.Interval!=(string)r["Geometric interval mm"]))throw new InvalidDataException("Source geometry/spacing roster mismatch.");
            if(r["Nominal displayed length each mm"] is double length)
            {if(group.Count()!=1||group.Single().Role!=Role.Main||group.Single().Count!=count||group.Single().Nominal!=length)throw new InvalidDataException("Main source group mismatch.");}
            else
            {
                var h=group.Where(x=>x.Role==Role.Hoop).ToArray();var t=group.Where(x=>x.Role==Role.Tie).ToArray();
                if(h.Length!=1||h[0].Count!=count||h[0].Planes!=count||h[0].PreviousCut!=(r["Reviewed cut length each mm"] is double previous?previous:null)||group.Count()!=1+(h[0].InternalLegs>0?1:0)||t.Length!=(h[0].InternalLegs>0?1:0)||
                   t.Any(x=>x.Count!=checked(count*h[0].InternalLegs)||x.Planes!=count||x.InternalLegs!=h[0].InternalLegs))
                    throw new InvalidDataException("Incomplete reviewed hoop and separate internal tie roster.");
            }
        }
        var cuts=items.Select((r,i)=>Measure(r,inputs[i],density)).ToArray();
        var table=new DataTable("Reviewed BBS — NOT FOR CONSTRUCTION");
        foreach(string c in new[]{"Mark","Source mark","Member","Source interval","Shape","Count","Diameter mm","Nominal mm","Geometric mm","Rounded mm","Total m","Mass kg","Prior manual cut mm","Difference mm","Review"})
            table.Columns.Add(c,typeof(object));
        foreach(var c in cuts)table.Rows.Add(c.Item.Id,c.Item.SourceMark,c.Item.Member,c.Item.Interval,c.Input.Shape.ToString(),c.Item.Count,c.Item.Dia,c.Item.Nominal,c.Geometric,c.Rounded,c.Metres,c.Kg,
            c.Item.PreviousCut,c.Item.PreviousCut-c.Rounded,c.Input.Evidence+(c.Item.PreviousCut is double prior&&!Near(prior,c.Rounded)?" • Prior cut differs; NOT CHECKED":""));
        table.Rows.Add("TOTAL","","","","",null,null,null,null,null,cuts.Sum(c=>c.Metres),cuts.Sum(c=>c.Kg),null,null,"Reviewed geometry only");
        var basis=source.Basis.Copy();basis.TableName="Reviewed BBS geometry and original source";
        basis.Rows.Add("Geometry","Analytic tangent + |angle radians|*centreline radius. Explicit straight extensions from displayed chainage, one reviewed piece per trial bar. No universal hook/anchorage/splice/stock/curtailment rules.");
        basis.Rows.Add("Density",N(density));foreach(var c in cuts){basis.Rows.Add(c.Item.Id,JsonSerializer.Serialize(c.Input));basis.Rows.Add(c.Item.Id+" component lengths",string.Join("; ",c.Parts.Select(p=>p.Kind+" "+N(p.Length)+" mm")));}
        return new(cuts,table,basis);
    }
    internal static void WriteWorkbook(Stream output,Sheet s)
    {
        var basis=s.Basis.Copy();basis.Rows.Add("BBS snapshot SHA256",ReportEvidence.Digest(s.Schedule.TableName,"Reviewed geometry",ScheduleExport.Rows(s.Schedule)));
        basis.Rows.Add("Shape drawings","See paired HTML shape report; reviewed shape inputs and analytic components above.");
        ScheduleExport.WriteExcel(output,s.Schedule,basis,"BBS");
    }
    internal static string Svg(Cut c)
    {
        var pts=c.Parts.SelectMany(p=>p.Points).ToArray();double x=pts.Min(p=>p.X),y=pts.Min(p=>p.Y),w=pts.Max(p=>p.X)-x,h=pts.Max(p=>p.Y)-y,pad=Math.Max(10,Math.Max(w,h)*.06);
        var b=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' role='img' viewBox='{N(x-pad)} {N(-y-h-pad*2)} {N(w+2*pad)} {N(h+3*pad)}'><title>{WebUtility.HtmlEncode(c.Item.Id+" "+c.Item.Member)} — NOT FOR CONSTRUCTION</title><desc>{WebUtility.HtmlEncode(c.Input.Evidence)}; reviewed centreline lengths only.</desc>");
        foreach(var p in c.Parts)b.Append($"<polyline data-kind='{p.Kind}' points='{string.Join(" ",p.Points.Select(q=>N(q.X)+","+N(-q.Y)))}' fill='none' stroke='{(p.Kind=="Bend"?"#bc641b":"#174785")}' vector-effect='non-scaling-stroke' stroke-width='2'/>");
        b.Append($"<text x='{N(x+w/2)}' y='{N(-y-h-pad)}' text-anchor='middle' font-size='{N(pad*.4)}' fill='#a32929'>{WebUtility.HtmlEncode(c.Item.Id)} — NOT FOR CONSTRUCTION</text>");
        return b.Append("</svg>").ToString();
    }
    internal static string Html(Sheet s)
    {
        var b=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Reviewed BBS</title><style>svg{width:95%;max-width:640px;border:1px solid #bbb}table{border-collapse:collapse;width:100%;table-layout:fixed}td,th{border:1px solid #aaa;overflow-wrap:anywhere}</style><body><h1>Reviewed geometric BBS — NOT FOR CONSTRUCTION</h1>");
        foreach(var c in s.Cuts)b.Append($"<figure><figcaption>{WebUtility.HtmlEncode(c.Item.Id+" "+c.Item.Member)} • {c.Item.Count} × T{c.Item.Dia}; {F(c.Geometric)} mm / {F(c.Rounded)} mm</figcaption>").Append(Svg(c)).Append("</figure>");
        using var writer=new StringWriter(b,CultureInfo.InvariantCulture);
        foreach(var t in new[]{s.Schedule,s.Basis})ScheduleExport.WriteReportTable(writer,t.TableName,ScheduleExport.Rows(t),"Geometry only. NOT FOR CONSTRUCTION.");
        return b.Append("</body></html>").ToString();
    }
}
