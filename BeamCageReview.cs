using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
using static CSiNET8PluginExample1.DetailEngine;
namespace CSiNET8PluginExample1;

internal static class BeamCageReview
{
    internal readonly record struct P3(double X,double Y,double Z);
    internal readonly record struct P2(double X,double Y);
    internal sealed record Bar(string Id,string Group,double Dia,P3 A,P3 B);
    internal sealed record Segment(string Group,P3 A,P3 B);
    internal sealed record Line(string Group,P2 A,P2 B,bool Dash=false);
    internal sealed record Dot(string Id,string Group,P2 P,double Radius);
    internal sealed record Text(string Value,double X,double Y);
    internal sealed record Review(Line[] Lines,Dot[] Dots,Text[] Labels,DataTable Register,DataTable Basis,int CutBars,int Links,bool AtLink);
    internal const int Width=1200,Height=710;
    static bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
    static string R(double x)=>x.ToString("G17",CultureInfo.InvariantCulture);
    static string F(double x)=>x.ToString("0.###",CultureInfo.InvariantCulture);
    internal static string Color(string g)=>g switch{"TOP_THROUGH"=>"#174785","TOP_EXTRA"=>"#5784d0","BOTTOM_THROUGH"=>"#a84f18","BOTTOM_EXTRA"=>"#e59b38","SIDE"=>"#168252","LINK"=>"#7b8592","CUT"=>"#b53146",_=>"#a7adb4"};
    internal static P2 Isometric(P3 p)=>new(Math.Sqrt(3)/2*(p.X-p.Y),.5*(p.X+p.Y)-p.Z);
    internal static Bar[] Bars(BeamInput b,Trial t)
    {
        var list=new List<Bar>();double offset=t.Cover+t.Link;
        foreach(bool top in new[]{true,false})
        {
            var face=top?t.Top:t.Bottom;
            for(int i=-1;i<t.Zones.Length;i++)
            {
                var bars=i<0?face.Through:face.Extra[i];double inset=offset+bars.D/2d,z=inset+(i<0?0:face.Through.D+t.Gap);
                if(top)z=b.Depth-z;
                string group=(top?"TOP":"BOTTOM")+(i<0?"_THROUGH":"_EXTRA");
                for(int k=0;k<bars.N;k++)
                {
                    double y=bars.N==1?b.Width/2:inset+(b.Width-2*inset)*k/(bars.N-1);
                    list.Add(new($"{group}-{i+1}-{k+1}",group,bars.D,new(i<0?0:t.Zones[i].Start,y,z),new(i<0?b.Length:t.Zones[i].End,y,z)));
                }
            }
        }
        int j=0;foreach(double z in t.SideLevels){double a=offset+t.Side.D/2d;foreach(double y in new[]{a,b.Width-a})list.Add(new($"SIDE-{++j}","SIDE",t.Side.D,new(0,y,z),new(b.Length,y,z)));}
        return list.ToArray();
    }
    internal static Segment[] LinkAt(BeamInput b,Trial t,double x)
    {
        double a=t.Cover+t.Link/2d;var list=new List<Segment>();
        foreach(double z in new[]{a,b.Depth-a})list.Add(new("LINK",new(x,a,z),new(x,b.Width-a,z)));
        for(int k=0;k<t.Legs;k++){double y=a+(b.Width-2*a)*k/(t.Legs-1);list.Add(new("LINK",new(x,y,a),new(x,y,b.Depth-a)));}
        return list.ToArray();
    }
    internal static Segment? Clip(Bar b,double lo,double hi){double a=Math.Max(b.A.X,lo),z=Math.Min(b.B.X,hi);return z>a?new(b.Group,b.A with{X=a},b.B with{X=z}):null;}
    internal static Review Build((BeamInput Beam,Trial Trial)[] members,BeamLongitudinalReview.Sheet approved,int index,double lo,double hi,double cut,string seam,bool reviewed)
    {
        if(!reviewed||index<0||index>=members.Length)throw new InvalidDataException("Review selected member, clip/cut and support/link sheet.");
        var (b,t)=members[index];
        if(!new[]{b.Width,b.Depth,b.Length,lo,hi,cut}.All(double.IsFinite)||b.Width<=0||b.Depth<=0||lo<0||hi>b.Length||hi<=lo||cut<lo||cut>hi||
           seam is not("Exact" or "I-side" or "J-side")||t.Zones.Length!=3||t.Legs<2||t.Link<=0||t.Cover<=0||
           t.Top.Extra.Length!=3||t.Bottom.Extra.Length!=3||t.Cover+t.Link/2d>=Math.Min(b.Width,b.Depth)/2)
            throw new InvalidDataException("Invalid native-I range, cut convention or current cage.");
        if(t.Zones.Any(z=>!double.IsFinite(z.Start)||!double.IsFinite(z.End)||z.End<=z.Start)||!Near(t.Zones[0].Start,0)||!Near(t.Zones[^1].End,b.Length)||t.Zones.Zip(t.Zones.Skip(1)).Any(p=>!Near(p.First.End,p.Second.Start)))
            throw new InvalidDataException("Invalid native I-zone roster.");
        if(t.Side.N!=t.SideLevels.Length||new[]{t.Top.Through,t.Bottom.Through,t.Side}.Concat(t.Top.Extra).Concat(t.Bottom.Extra).Any(a=>a.N<0||a.N>100||a.N>0&&a.D<=0))throw new InvalidDataException("Invalid bar groups.");
        double start=members.Take(index).Sum(m=>m.Beam.Length),end=start+b.Length;
        var selected=approved.Lines.Where(l=>l.Layer=="LINK"&&l.X1>start&&l.X1<end).ToArray();
        if(selected.Any(l=>!Near(l.X1,l.X2)||!Near(l.Y1,t.Cover)||!Near(l.Y2,b.Depth-t.Cover)))throw new InvalidDataException("Inconsistent reviewed link graphics.");
        int count=approved.Schedule.AsEnumerable().Where(r=>r["Span / group"].Equals(b.Mark)&&r["Item"].ToString()!.Contains("link stations")).Sum(r=>(int)r["Count"]);
        var links=selected.Select(l=>b.Reversed?end-l.X1:l.X1-start).Order().ToArray();
        if(links.Length<2||links.Length>5000||links.Length!=count||links.Zip(links.Skip(1)).Any(z=>Near(z.First,z.Second)))throw new InvalidDataException("Incomplete or duplicate reviewed link stations.");
        var all=Bars(b,t);
        if(all.Length==0||all.Length>1000||all.Any(a=>!new[]{a.Dia,a.A.X,a.B.X,a.A.Y,a.A.Z}.All(double.IsFinite)||a.Dia<=0||a.A.X<0||a.B.X>b.Length||a.B.X<=a.A.X||
           a.A.Y-a.Dia/2<0||a.A.Y+a.Dia/2>b.Width||a.A.Z-a.Dia/2<0||a.A.Z+a.Dia/2>b.Depth))throw new InvalidDataException("Invalid trial bar positions.");
        bool boundary=t.Zones.Skip(1).Any(z=>Near(z.Start,cut));
        if(boundary&&seam=="Exact")throw new InvalidDataException("Choose I-side or J-side at an exact demand-zone seam.");
        if(Near(cut,0)&&seam=="I-side"||Near(cut,b.Length)&&seam=="J-side")throw new InvalidDataException("Section side outside beam.");
        bool Active(Bar a)=>boundary?(seam=="I-side"?a.A.X<cut-1e-6&&a.B.X>=cut-1e-6:a.A.X<=cut+1e-6&&a.B.X>cut+1e-6):a.A.X<=cut+1e-6&&a.B.X>=cut-1e-6;
        var at=all.Where(Active).ToArray();if(at.Length==0)throw new InvalidDataException("No bars in selected section.");
        double min=double.PositiveInfinity;
        for(int i=0;i<at.Length;i++)for(int j=i+1;j<at.Length;j++)
        {double c=double.Hypot(at[i].A.Y-at[j].A.Y,at[i].A.Z-at[j].A.Z)-(at[i].Dia+at[j].Dia)/2;if(c<=1e-8)throw new InvalidDataException("Section trial bars touch or overlap.");min=Math.Min(min,c);}
        double[] visible=links.Where(a=>a>=lo-1e-6&&a<=hi+1e-6).ToArray();bool atLink=links.Any(a=>Near(a,cut));
        var segments=all.Select(a=>Clip(a,lo,hi)).OfType<Segment>().Concat(visible.SelectMany(x=>LinkAt(b,t,x))).ToArray();
        var lines=new List<Line>();var dots=new List<Dot>();var text=new List<Text>();void L(string group,P2 a,P2 z,bool dash=false){if(a!=z)lines.Add(new(group,a,z,dash));}
        double fs=Math.Min(780/(hi-lo),200/b.Depth),isok=Math.Min(780/(Math.Sqrt(3)/2*(hi-lo+b.Width)),230/(.5*(hi-lo+b.Width)+b.Depth)),es=Math.Min(320/b.Width,245/b.Depth);
        P2 Front(P3 p)=>new(30+(p.X-lo)*fs,266-p.Z*fs);
        P2 Iso(P3 p){var v=Isometric(p with{X=p.X-lo});return new(30+(v.X+Math.Sqrt(3)/2*b.Width)*isok,410+(v.Y+b.Depth)*isok);}
        P2 Cut(P3 p)=>new(860+p.Y*es,330-p.Z*es);
        void Rect(Func<P3,P2> map,double x){P3[] q=[new(x,0,0),new(x,b.Width,0),new(x,b.Width,b.Depth),new(x,0,b.Depth),new(x,0,0)];for(int i=0;i<4;i++)L("CONCRETE",map(q[i]),map(q[i+1]),true);}
        foreach(var map in new Func<P3,P2>[]{Front,Iso})
        {
            Rect(map,lo);Rect(map,hi);foreach(double y in new[]{0d,b.Width})foreach(double z in new[]{0d,b.Depth})L("CONCRETE",map(new(lo,y,z)),map(new(hi,y,z)),true);
            foreach(var s in segments.OrderByDescending(s=>s.Group=="LINK"))L(s.Group,map(s.A),map(s.B));L("CUT",map(new(cut,0,0)),map(new(cut,0,b.Depth)),true);
        }
        Rect(Cut,cut);if(atLink)foreach(var s in LinkAt(b,t,cut))L("LINK",Cut(s.A),Cut(s.B));
        foreach(var a in at)dots.Add(new(a.Id,a.Group,Cut(a.A),a.Dia*es/2));
        text.Add(new($"FRONT • {b.Mark} • native I→J",30,25));text.Add(new($"Displayed I {F(lo)}–{F(hi)} mm; cut {F(cut)} mm",30,45));
        text.Add(new("END SECTION • local schematic Y/Z",840,25));text.Add(new($"{F(b.Width)}×{F(b.Depth)} mm, {at.Length} longitudinal bars",840,48));
        text.Add(new(atLink?"Exact reviewed link plane":"No reviewed link centre plane",850,350));text.Add(new(boundary?$"Exact zone seam: {seam}":"Within demand zone",850,370));
        int k=0;foreach(string g in new[]{"TOP_THROUGH","TOP_EXTRA","BOTTOM_THROUGH","BOTTOM_EXTRA","SIDE","LINK"}){double y=410+k++*24;L(g,new(850,y),new(890,y));text.Add(new(g,900,y+4));}
        text.Add(new("TRUE ISOMETRIC • clipped trial",30,365));text.Add(new($"{visible.Length} reviewed link planes visible; clip is display only.",30,680));text.Add(new("NOT FOR CONSTRUCTION — no anchorage, fabrication or design approval",30,700));
        var reg=new DataTable("Trial bar positions and display intervals");foreach(string c in new[]{"ID","Group","Diameter mm","Original start I","Original end I","Y mm","Z mm","Clipped start I","Clipped end I","Section bar"})reg.Columns.Add(c);
        foreach(var a in all){var s=Clip(a,lo,hi);reg.Rows.Add(a.Id,a.Group,R(a.Dia),R(a.A.X),R(a.B.X),R(a.A.Y),R(a.A.Z),s==null?"":R(s.A.X),s==null?"":R(s.B.X),at.Contains(a)?"Yes":"No");}
        var basis=approved.Basis.Copy();basis.TableName="Reviewed support/link and clipped view basis";basis.Rows.Add("Member",b.Mark);basis.Rows.Add("Orientation",b.Reversed?"Reversed line transformed to native I→J.":"Native I→J. Schematic section Y/Z.");basis.Rows.Add("Clip/cut",$"{R(lo)}–{R(hi)}, cut {R(cut)}, {seam}");basis.Rows.Add("Reviewed links from I",string.Join(", ",links.Select(R)));basis.Rows.Add("Minimum section bar clear mm",double.IsFinite(min)?R(min):"NOT CHECKED");basis.Rows.Add("Scope","Original main intervals retained; clip not fabrication. Exact section link plane within 1e-6 mm. No actual code clearance, restraint, anchorage, supports penetration or fabrication approval.");
        return new(lines.ToArray(),dots.ToArray(),text.ToArray(),reg,basis,at.Length,visible.Length,atLink);
    }
    internal static string Svg(Review s)
    {
        var h=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' role='img' viewBox='0 0 {Width} {Height}'><title>Beam front/end/isometric — NOT FOR CONSTRUCTION</title><desc>{WebUtility.HtmlEncode(string.Join("; ",s.Basis.AsEnumerable().Select(r=>r[0]+"="+r[1])))}</desc>");
        foreach(var l in s.Lines)h.Append($"<line data-group='{l.Group}' x1='{F(l.A.X)}' y1='{F(l.A.Y)}' x2='{F(l.B.X)}' y2='{F(l.B.Y)}' stroke='{Color(l.Group)}' stroke-width='1.5' {(l.Dash?"stroke-dasharray='4 3'":"")}/>");
        foreach(var d in s.Dots)h.Append($"<circle data-id='{d.Id}' cx='{F(d.P.X)}' cy='{F(d.P.Y)}' r='{F(d.Radius)}' fill='{Color(d.Group)}'/>");
        foreach(var t in s.Labels)h.Append($"<text x='{F(t.X)}' y='{F(t.Y)}' font-size='13'>{WebUtility.HtmlEncode(t.Value)}</text>");
        return h.Append("</svg>").ToString();
    }
    internal static string Html(Review s)
    {
        var h=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Beam clipped review</title><style>svg{width:100%}table{width:100%;border-collapse:collapse;table-layout:fixed}td,th{border:1px solid #aaa;overflow-wrap:anywhere}</style><body><h1>Beam front/end/isometric — NOT FOR CONSTRUCTION</h1>");
        h.Append(Svg(s));using var w=new StringWriter(h,CultureInfo.InvariantCulture);foreach(var t in new[]{s.Register,s.Basis})ScheduleExport.WriteReportTable(w,t.TableName,ScheduleExport.Rows(t),"Reviewed source geometry, NOT FOR CONSTRUCTION.");return h.Append("</body></html>").ToString();
    }
}
