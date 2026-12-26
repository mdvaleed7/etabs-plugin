using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
namespace CSiNET8PluginExample1;
internal static class MixedPerimeterReview
{
    internal sealed record Geometry(string Mark,string Kind,double Width,double Depth,int Across,int Down,int RoundCount,int HoopCover,int Hoop,
        int Height,int End,int EndPitch,int MidPitch,bool FullHeight);
    internal sealed record Cut(double? Length,string Evidence);
    internal sealed record Settings(string Source,double MinClear,double EndCover,double FirstOffset,double LastOffset,double Density,Cut[] MainCuts,Cut HoopCut,Cut[] TieCuts,bool Reviewed,int? CrossTieDia=null,string TieMode="All");
    internal sealed record Result(Geometry Geometry,DetailEngine.BarPoint[] Points,(int A,int B)[] Ties,double[] Levels,double Area,double MinClear,
        double MinMainCover,double EndSpacing,double MidSpacing,DataTable Schedule,DataTable Basis,int CrossTieDia,string TieMode,Settings Inputs);
    private static readonly int[] Diameters=[8,10,12,16,20,25,32];
    private static InvalidDataException Bad(string s)=>new("Mixed perimeter review NOT CHECKED: "+s);
    private static bool Fin(double x)=>double.IsFinite(x);
    private static bool Valid(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    internal static int Count(Geometry g)=>g.Kind=="CircularColumn"?g.RoundCount:2*(g.Across+g.Down-2);
    internal static DetailEngine.Cage Positions(Geometry g,int[] bars)
    {
        if(g.Kind is not("Column" or "WallBoundary" or "CircularColumn")||!Valid(g.Mark)||bars.Length<3||bars.Length>200||g.Kind!="CircularColumn"&&(g.Across is <2 or >100||g.Down is <2 or >100)||bars.Length!=Count(g)||
            bars.Any(d=>!Diameters.Contains(d)))throw Bad("explicit mixed bar roster and supported section geometry required.");
        if(g.Kind=="CircularColumn"&&g.Depth!=g.Width)throw Bad("circular diameter must be consistent.");
        return DetailEngine.Layout(g.Width,g.Depth,g.Across,g.Down,bars[0],g.HoopCover,g.Hoop,g.Height,g.End,g.EndPitch,g.MidPitch,g.FullHeight,
            g.Kind=="CircularColumn"?g.RoundCount:0,string.Join(",",bars));
    }
    internal static (int A,int B)[] TiePairs(Geometry g,DetailEngine.Cage cage,string mode)
    {
        if(mode is not("All" or "AlongWidth" or "AlongDepth" or "None")||g.Kind=="CircularColumn"&&mode is "AlongWidth" or "AlongDepth")
            throw Bad("unsupported schematic tie mode for reviewed section.");
        if(mode=="None")return [];
        if(mode=="All")return cage.CrossTies.ToArray();
        int alongDepth=Math.Max(0,g.Across-2);
        return (mode=="AlongDepth"?cage.CrossTies.Take(alongDepth):cage.CrossTies.Skip(alongDepth)).ToArray();
    }
    public static Result Build(Geometry g,int[] bars,Settings s)
    {
        if(!s.Reviewed||!Valid(s.Source)||!new[]{s.MinClear,s.EndCover,s.FirstOffset,s.LastOffset,s.Density}.All(Fin)||
            s.MinClear<=0||s.EndCover<0||s.FirstOffset<=0||s.LastOffset<=0||s.FirstOffset<s.EndCover+g.Hoop/2d||s.LastOffset<s.EndCover+g.Hoop/2d||
            s.FirstOffset+s.LastOffset>=g.Height||s.Density<=0||s.Density>20000)
            throw Bad("reviewed source, explicit spacing, end cover, first/last offsets and density required.");
        var cage=Positions(g,bars);var points=cage.Points;var pairs=TiePairs(g,cage,s.TieMode);int tieDia=s.CrossTieDia??g.Hoop;
        if(tieDia<=0||tieDia>g.Hoop)throw Bad("reviewed schematic cross-tie diameter must be eligible and no larger than outer hoop; actual hook/restraint unqualified.");
        if(s.MainCuts.Length!=points.Length||s.TieCuts.Length!=pairs.Length)throw Bad("cut-length roster does not match actual bars and ties.");
        double min=double.PositiveInfinity,cover=double.PositiveInfinity;
        for(int i=0;i<points.Length;i++)
        {
            var p=points[i];double r=p.D/2d;
            double edge=g.Kind=="CircularColumn"?g.Width/2-double.Hypot(p.X-g.Width/2,p.Y-g.Width/2)-r:
                Math.Min(Math.Min(p.X,g.Width-p.X),Math.Min(p.Y,g.Depth-p.Y))-r;
            cover=Math.Min(cover,edge);
            if(edge<g.HoopCover+g.Hoop-1e-6)throw Bad($"Bar {i+1} violates reviewed cover / hoop envelope.");
            for(int j=i+1;j<points.Length;j++)
            {
                var q=points[j];double clear=double.Hypot(p.X-q.X,p.Y-q.Y)-(p.D+q.D)/2d;
                min=Math.Min(min,clear);
                if(clear<s.MinClear-1e-7||clear<=0)throw Bad($"Bars {i+1} and {j+1}: actual clear {clear:G8} mm below reviewed {s.MinClear:G8} mm.");
            }
        }
        double first=s.FirstOffset,last=g.Height-s.LastOffset;
        if(s.FirstOffset>g.EndPitch||s.LastOffset>g.EndPitch||!g.FullHeight&&(first>g.End||last<g.Height-g.End))
            throw Bad("reviewed hoop end gaps conflict with selected end-zone pitch/length.");
        var levels=new List<double>{first};
        double Fill(double lo,double hi,int pitch)
        {
            if(hi<lo-1e-9||pitch<=0)throw Bad("invalid hoop zone.");
            if(hi-lo<=1e-9)return 0;
            int intervals=checked((int)Math.Ceiling((hi-lo)/pitch));
            if(intervals>10000||levels.Count+intervals>10000)throw Bad("too many hoop planes.");
            for(int j=1;j<=intervals;j++)levels.Add(j==intervals?hi:lo+(hi-lo)*j/intervals);
            return (hi-lo)/intervals;
        }
        double ep=Fill(first,g.FullHeight?last:g.End,g.EndPitch),mp=0;
        if(!g.FullHeight){mp=Fill(g.End,g.Height-g.End,g.MidPitch);ep=Math.Max(ep,Fill(g.Height-g.End,last,g.EndPitch));}
        if(levels.Zip(levels.Skip(1)).Any(p=>p.Second<=p.First))throw Bad("duplicated physical hoop plane.");
        var register=new DataTable("Reviewed individual bar and hoop quantity register");
        foreach(string c in new[]{"Mark","Role","Diameter mm","Count","X mm","Y mm","To X mm","To Y mm","Nominal centreline mm","Reviewed cut each mm","Reviewed total length m","Reviewed mass kg","Review / cut basis"})register.Columns.Add(c,typeof(object));
        var basis=new DataTable("Reviewed perimeter cage basis");basis.Columns.Add("Input");basis.Columns.Add("Value / review");
        void Add(string mark,string role,int dia,int count,double? x,double? y,double? tx,double? ty,double? nominal,Cut cut)
        {
            if(cut.Length.HasValue&&(!Fin(cut.Length.Value)||cut.Length.Value<=0||nominal.HasValue&&cut.Length.Value<nominal.Value-1e-6||!Valid(cut.Evidence)))throw Bad("Reviewed positive cut length and evidence required for "+mark);
            double? length=cut.Length*count/1000,kg=length*s.Density*Math.PI*Math.Pow(dia/1000d,2)/4;
            register.Rows.Add(mark,role,dia,count,x,y,tx,ty,nominal,cut.Length,length,kg,cut.Length.HasValue?"Manually reviewed cut: "+cut.Evidence:"Nominal geometry / count only; cut and weight NOT CHECKED");
        }
        for(int i=0;i<points.Length;i++)Add($"M{i+1:D3}","Longitudinal",points[i].D,1,points[i].X,points[i].Y,null,null,g.Height,s.MainCuts[i]);
        Add("H001","Outer hoop",g.Hoop,levels.Count,null,null,null,null,null,s.HoopCut);
        for(int i=0;i<pairs.Length;i++)
        {
            var pair=pairs[i];var a=points[pair.A];var b=points[pair.B];
            Add($"T{i+1:D3}","Cross tie schematic",tieDia,levels.Count,a.X,a.Y,b.X,b.Y,double.Hypot(a.X-b.X,a.Y-b.Y),s.TieCuts[i]);
        }
        var known=register.AsEnumerable().Where(row=>!row.IsNull("Reviewed mass kg")).ToArray();
        int missing=register.Rows.Count-known.Length;
        register.Rows.Add("TOTAL","Reviewed cut subtotal",null,null,null,null,null,null,null,null,
            known.Length==0?null:known.Sum(row=>(double)row["Reviewed total length m"]),known.Length==0?null:known.Sum(row=>(double)row["Reviewed mass kg"]),
            missing==0?"All listed cut groups reviewed; no fabrication approval.":$"{missing} cut groups missing; subtotal is not total reinforcement.");
        basis.Rows.Add("Source",s.Source);basis.Rows.Add("Member",$"{g.Mark} | {g.Kind} | {g.Width} × {g.Depth} mm | height {g.Height} mm");
        basis.Rows.Add("Reviewed minimum spacing",s.MinClear);basis.Rows.Add("Actual all-pair minimum clear",min);basis.Rows.Add("Actual closest main cover",cover);
        basis.Rows.Add("Reviewed cross-tie option",s.TieMode+" | T"+tieDia+" | schematic pairs; restraint NOT CHECKED");
        basis.Rows.Add("Hoop cover / dia",$"{g.HoopCover} / {g.Hoop} mm");
        basis.Rows.Add("End cover and centre-plane offsets",$"{s.EndCover}; {s.FirstOffset} / {s.LastOffset} mm");
        basis.Rows.Add("Hoop plane roster",string.Join(", ",levels.Select(N)));
        basis.Rows.Add("Zone pitch",$"End max actual {N(ep)} mm; middle actual {N(mp)} mm; full height {g.FullHeight}");
        basis.Rows.Add("Density kg/m³",s.Density);basis.Rows.Add("Scope","Independent reviewed geometry only. Cross-tie centre lines are schematic; no hook, lateral restraint, spacing code, splice, lap, bar fabrication or confinement/capacity approval.");
        return new(g,points.ToArray(),pairs,levels.ToArray(),cage.MainArea,min,cover,ep,mp,register,basis,tieDia,s.TieMode,s);
    }
    private static string N(double d)=>d.ToString("G17",CultureInfo.InvariantCulture);
    private static string H(string? x)=>WebUtility.HtmlEncode(x??"");
    public static string Svg(Result r)
    {
        var g=r.Geometry;double w=g.Width,d=g.Depth,height=g.Height,pad=Math.Max(100,Math.Max(w,d)*.25),off=w+pad*2;
        var b=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='{N(-pad)} {N(-pad)} {N(off+w+2*pad)} {N(Math.Max(d,height)+2*pad)}' role='img'><title>{H(g.Mark)} reviewed perimeter cage — NOT FOR CONSTRUCTION</title><desc>{H(string.Join("; ",r.Basis.AsEnumerable().Select(x=>x[0]+"="+x[1])))}</desc>");
        void Rect(double x,double y,double width,double h,string role)=>b.Append($"<rect data-role='{role}' x='{N(x)}' y='{N(y)}' width='{N(width)}' height='{N(h)}' fill='none' stroke='#516978' vector-effect='non-scaling-stroke'/>");
        void Circle(double x,double y,double rad,string role,string color)=>b.Append($"<circle data-role='{role}' cx='{N(x)}' cy='{N(y)}' r='{N(rad)}' fill='{color}' stroke='#365b72' vector-effect='non-scaling-stroke'/>");
        void Line(double x1,double y1,double x2,double y2,string role)=>b.Append($"<line data-role='{role}' x1='{N(x1)}' y1='{N(y1)}' x2='{N(x2)}' y2='{N(y2)}' stroke='#416e92' vector-effect='non-scaling-stroke'/>");
        double inset=g.HoopCover+g.Hoop/2d;
        if(g.Kind=="CircularColumn"){Circle(w/2,d/2,w/2,"concrete","none");Circle(w/2,d/2,w/2-inset,"hoop","none");}
        else{Rect(0,0,w,d,"concrete");Rect(inset,inset,w-2*inset,d-2*inset,"hoop");}
        foreach(var t in r.Ties){var a=r.Points[t.A];var z=r.Points[t.B];Line(a.X,a.Y,z.X,z.Y,"tie");}
        b.Append($"<text x='0' y='{N(d+pad*.3)}' font-size='{N(pad/8)}'>Tie schematic {H(r.TieMode)} T{r.CrossTieDia}; restraint NOT CHECKED</text>");
        for(int i=0;i<r.Points.Length;i++){var p=r.Points[i];Circle(p.X,p.Y,p.D/2d,"bar","#b65a30");b.Append($"<text x='{N(p.X)}' y='{N(p.Y-p.D/2-3)}' font-size='{N(Math.Max(10,pad/12))}' text-anchor='middle'>M{i+1}:T{p.D}</text>");}
        Rect(off,0,w,height,"elevation");
        foreach(var z in r.Levels)Line(off+inset,height-z,off+w-inset,height-z,"hoop-plane");
        b.Append($"<text x='0' y='{N(-pad*.5)}' font-size='{N(pad/6)}'>{H(g.Mark)} section — NOT FOR CONSTRUCTION</text><text x='{N(off)}' y='{N(-pad*.5)}' font-size='{N(pad/7)}'>Hoop elevation • {r.Levels.Length} planes</text>");
        return b.Append("</svg>").ToString();
    }
    public static string Html(Result r)
    {
        var s=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Reviewed mixed perimeter cage</title><style>svg{max-width:100%;height:650px}table{border-collapse:collapse;width:100%;table-layout:fixed}td,th{border:1px solid #aab;overflow-wrap:anywhere}</style><body><h1>Reviewed mixed perimeter cage — NOT FOR CONSTRUCTION</h1>");
        s.Append(Svg(r));using var writer=new StringWriter(s,CultureInfo.InvariantCulture);foreach(var t in new[]{r.Schedule,r.Basis})ScheduleExport.WriteReportTable(writer,t.TableName,ScheduleExport.Rows(t),"Geometry and reviewed cut quantities only.");return s.Append("</body></html>").ToString();
    }
    public static string Dxf(Result r)
    {
        var g=r.Geometry;double w=g.Width,d=g.Depth,off=w+700,inset=g.HoopCover+g.Hoop/2d;var b=new StringBuilder();void P(int c,object v)=>b.Append(FormattableString.Invariant($"{c}\n{v}\n"));
        void Line(string l,double x,double y,double x2,double y2){P(0,"LINE");P(8,l);P(10,x);P(20,y);P(30,0);P(11,x2);P(21,y2);P(31,0);}
        void Rect(string l,double x,double y,double a,double h){Line(l,x,y,x+a,y);Line(l,x+a,y,x+a,y+h);Line(l,x+a,y+h,x,y+h);Line(l,x,y+h,x,y);}
        void Circle(string l,double x,double y,double rad){P(0,"CIRCLE");P(8,l);P(10,x);P(20,y);P(30,0);P(40,rad);}
        void Text(double x,double y,string t){P(0,"TEXT");P(8,"NOTE");P(10,x);P(20,y);P(30,0);P(40,25);P(1,t);}
        P(0,"SECTION");P(2,"HEADER");P(9,"$ACADVER");P(1,"AC1021");P(9,"$INSUNITS");P(70,4);P(0,"ENDSEC");P(0,"SECTION");P(2,"ENTITIES");
        if(g.Kind=="CircularColumn"){Circle("CONCRETE",w/2,d/2,w/2);Circle("HOOP",w/2,d/2,w/2-inset);}
        else{Rect("CONCRETE",0,0,w,d);Rect("HOOP",inset,inset,w-2*inset,d-2*inset);}
        foreach(var t in r.Ties){var a=r.Points[t.A];var q=r.Points[t.B];Line("TIE",a.X,d-a.Y,q.X,d-q.Y);}
        for(int i=0;i<r.Points.Length;i++){var p=r.Points[i];Circle("BAR",p.X,d-p.Y,p.D/2d);Text(p.X,d-p.Y+p.D/2d+5,$"M{i+1} T{p.D}");}
        Rect("ELEVATION",off,0,w,g.Height);foreach(var z in r.Levels)Line("HOOP_PLANE",off+inset,z,off+w-inset,z);
        Text(0,Math.Max(d,g.Height)+100,g.Mark+" - NOT FOR CONSTRUCTION - geometry only");Text(0,-100,$"Tie schematic {r.TieMode} T{r.CrossTieDia}; restraint NOT CHECKED");
        Text(off,-100,$"H {g.Height} mm; {r.Levels.Length} reviewed planes");P(0,"ENDSEC");P(0,"EOF");return b.ToString();
    }
}
