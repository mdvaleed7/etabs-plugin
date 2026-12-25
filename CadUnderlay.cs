using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CSiNET8PluginExample1;

// Flattened ASCII drawing review. All registered output is in model millimetres.
internal static class CadUnderlay
{
    internal readonly record struct Point(double X, double Y);
    internal readonly record struct Line(string Layer, Point A, Point B);
    internal sealed record Drawing(string FileName,string Sha256,IReadOnlyList<Line> Lines,int? DeclaredUnits);
    internal sealed record Control(Point Cad,Point ModelMm);
    internal sealed record Registration(double LevelMm,string Source,string Hash,string LayerList,double MmPerUnit,
        Control A,Control B,Control Witness,double ErrorMm,double ToleranceMm,IReadOnlyList<Line> Lines)
    {
        public string Basis => FormattableString.Invariant($"CAD underlay {Source} | SHA256 {Hash} | layers {LayerList} | level {LevelMm} mm | {MmPerUnit} mm/unit | controls {A.Cad.X},{A.Cad.Y} -> {A.ModelMm.X},{A.ModelMm.Y}; {B.Cad.X},{B.Cad.Y} -> {B.ModelMm.X},{B.ModelMm.Y}; independent witness {Witness.Cad.X},{Witness.Cad.Y} -> {Witness.ModelMm.X},{Witness.ModelMm.Y} | residual {ErrorMm:G8} mm <= {ToleranceMm:G8} mm | display only");
    }
    private static InvalidDataException Bad(string why)=>new("CAD underlay NOT CHECKED: "+why);
    private static double Number(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)&&Math.Abs(n)<1e12?n:throw Bad("invalid numeric value.");
    private static double Dist(Point a,Point b)=>Math.Sqrt(Math.Pow(a.X-b.X,2)+Math.Pow(a.Y-b.Y,2));
    private static bool Valid(Point p)=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&Math.Abs(p.X)<1e12&&Math.Abs(p.Y)<1e12;
    public static Drawing Read(byte[] contents,string fileName,IReadOnlySet<string> layers)
    {
        if(contents.Length==0||contents.Length>25_000_000||contents.Any(b=>b==0)||layers.Count==0)throw Bad("invalid file size/encoding or no selected layers.");
        string body;
        try{ body=new UTF8Encoding(false,true).GetString(contents); }catch(DecoderFallbackException){throw Bad("not UTF-8/ASCII DXF.");}
        var raw=body.TrimStart('\uFEFF').Replace("\r\n","\n").Replace("\r","\n").TrimEnd('\n').Split('\n');
        if(raw.Length%2!=0)throw Bad("incomplete group codes.");
        var pairs=new List<(int Code,string Value)>();
        for(int i=0;i<raw.Length;i+=2){
            if(!int.TryParse(raw[i].Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out int code))throw Bad("invalid group code.");
            pairs.Add((code,raw[i+1].Trim()));
        }
        if(pairs.Count<3||pairs[^1]!=(0,"EOF"))throw Bad("missing EOF.");
        var result=new List<Line>(); int? declared=null;bool entities=false,seen=false;
        for(int i=0;i<pairs.Count;){
            var p=pairs[i];
            if(p==(9,"$INSUNITS")&&i+1<pairs.Count&&pairs[i+1].Code==70){
                if(!int.TryParse(pairs[i+1].Value,out int u)||declared.HasValue)throw Bad("ambiguous units."); declared=u;
            }
            if(p==(0,"SECTION")&&i+1<pairs.Count&&pairs[i+1]==(2,"ENTITIES")){
                if(seen||entities)throw Bad("multiple entity sections.");
                entities=seen=true;i+=2;continue;
            }
            if(p==(0,"ENDSEC")&&entities){entities=false;i++;continue;}
            if(!entities){i++;continue;}
            if(p.Code!=0)throw Bad("orphan entity data.");
            int end=i+1;
            while(end<pairs.Count&&pairs[end].Code!=0)end++;
            var g=pairs.GetRange(i+1,end-i-1);i=end;
            string One(int code,string? fallback=null){
                var matches=g.Where(q=>q.Code==code).Select(q=>q.Value).ToArray();
                if(matches.Length==1)return matches[0];if(matches.Length==0&&fallback!=null)return fallback;
                throw Bad($"missing or ambiguous group {code} in {p.Value}.");
            }
            var layer=One(8);
            if(!layers.Contains(layer))continue;
            if(g.Any(q=>(q.Code is 30 or 31 or 38 or 39 or 40 or 41 or 42 or 43 or 210 or 220)&&Number(q.Value)!=0 || q.Code==230&&Number(q.Value)!=1))
                throw Bad("only unbulged zero-width XY entities with default extrusion are supported.");
            void Add(Point a,Point b){if(!Valid(a)||!Valid(b)||Dist(a,b)<=1e-9)throw Bad("invalid or zero segment.");result.Add(new(layer,a,b));if(result.Count>100_000)throw Bad("too many segments.");}
            if(p.Value=="LINE")Add(new(Number(One(10)),Number(One(20))),new(Number(One(11)),Number(One(21))));
            else if(p.Value=="LWPOLYLINE"){
                if(!int.TryParse(One(70,"0"),out int flags)||flags is not (0 or 1 or 128 or 129))throw Bad("unsupported polyline flag.");
                var pts=new List<Point>();double? x=null;
                foreach(var q in g.Where(q=>q.Code is 10 or 20)){
                    if(q.Code==10&&x==null)x=Number(q.Value);
                    else if(q.Code==20&&x.HasValue){pts.Add(new(x.Value,Number(q.Value)));x=null;}
                    else throw Bad("invalid vertex ordering.");
                }
                if(x!=null||!int.TryParse(One(90),out int count)||count!=pts.Count||count<2)throw Bad("invalid polyline count.");
                for(int j=1;j<pts.Count;j++)Add(pts[j-1],pts[j]);
                if((flags&1)!=0)Add(pts[^1],pts[0]);
            }else throw Bad($"unsupported selected-layer entity {p.Value}; flatten drawing first.");
        }
        if(!seen||entities||result.Count==0||layers.Any(l=>!result.Any(s=>s.Layer==l)))throw Bad("empty/missing selected entity layer or incomplete ENTITIES.");
        return new(Path.GetFileName(fileName),Convert.ToHexString(SHA256.HashData(contents)),result.AsReadOnly(),declared);
    }
    public static Registration Align(Drawing drawing,double levelMm,double mmPerUnit,double toleranceMm,Control a,Control b,Control witness,IReadOnlyCollection<Point> modelPoints)
    {
        if(!double.IsFinite(levelMm)||mmPerUnit is not (1 or 10 or 1000 or 25.4 or 304.8)||!double.IsFinite(toleranceMm)||toleranceMm<=0||toleranceMm>100)
            throw Bad("explicit supported units and tolerance 0–100 mm required.");
        double? expected=drawing.DeclaredUnits switch{null or 0=>null,1=>25.4,2=>304.8,4=>1,5=>10,6=>1000,_=>throw Bad("unsupported declared DXF unit.")};
        if(expected.HasValue&&expected.Value!=mmPerUnit)throw Bad("chosen units conflict with DXF header.");
        var controls=new[]{a,b,witness};
        if(controls.Any(c=>!Valid(c.Cad)||!Valid(c.ModelMm)||!modelPoints.Contains(c.ModelMm)||!drawing.Lines.Any(l=>Dist(l.A,c.Cad)<=1e-7||Dist(l.B,c.Cad)<=1e-7)))
            throw Bad("controls must be exact vertices from selected CAD and model plan.");
        double dx=(b.Cad.X-a.Cad.X)*mmPerUnit,dy=(b.Cad.Y-a.Cad.Y)*mmPerUnit;
        double ex=b.ModelMm.X-a.ModelMm.X,ey=b.ModelMm.Y-a.ModelMm.Y;
        double d=Math.Sqrt(dx*dx+dy*dy),e=Math.Sqrt(ex*ex+ey*ey);
        if(d<10*toleranceMm||e<10*toleranceMm||Math.Abs(d-e)>toleranceMm)throw Bad("control baseline incompatible with explicit units.");
        double c=(dx*ex+dy*ey)/(d*e),s=(dx*ey-dy*ex)/(d*e);
        Point Apply(Point p){double x=(p.X-a.Cad.X)*mmPerUnit,y=(p.Y-a.Cad.Y)*mmPerUnit;return new(a.ModelMm.X+c*x-s*y,a.ModelMm.Y+s*x+c*y);}
        double perpendicular=Math.Abs(dx*(witness.Cad.Y-a.Cad.Y)*mmPerUnit-dy*(witness.Cad.X-a.Cad.X)*mmPerUnit)/d;
        double modelPerpendicular=Math.Abs(ex*(witness.ModelMm.Y-a.ModelMm.Y)-ey*(witness.ModelMm.X-a.ModelMm.X))/e;
        double error=Dist(Apply(witness.Cad),witness.ModelMm);
        if(perpendicular<10*toleranceMm||modelPerpendicular<10*toleranceMm||error>toleranceMm)throw Bad("independent non-collinear witness failed.");
        var lines=drawing.Lines.Select(l=>new Line(l.Layer,Apply(l.A),Apply(l.B))).ToArray();
        if(lines.Any(l=>!Valid(l.A)||!Valid(l.B)))throw Bad("transformed coordinates out of bounds.");
        return new(levelMm,drawing.FileName,drawing.Sha256,string.Join(", ",drawing.Lines.Select(l=>l.Layer).Distinct().Order()),mmPerUnit,a,b,witness,error,toleranceMm,Array.AsReadOnly(lines));
    }
}

// Independent legacy two-point VISUAL PREVIEW. No alignment witness or engineering credit.
internal sealed record CadPath(string Layer, (double X,double Y)[] Points, bool Closed);
internal sealed record CadDrawing(CadPath[] Paths, string[] Omitted)
{
    internal static CadDrawing Read(string file)
    {
        if (new FileInfo(file).Length > 20_000_000) throw new InvalidDataException("DXF exceeds 20 MB.");
        return Parse(File.ReadAllLines(file));
    }

    internal static CadDrawing Parse(string[] lines)
    {
        if (lines.Length % 2 != 0) throw new InvalidDataException("Expected an ASCII DXF group-code/value pair.");
        var pairs = new List<(int Code,string Value)>();
        for (int i=0;i<lines.Length;i+=2)
        {
            if (!int.TryParse(lines[i].Trim(),out int code)) throw new InvalidDataException("Invalid DXF group code.");
            pairs.Add((code,lines[i+1].Trim()));
        }
        var paths=new List<CadPath>(); var omitted=new List<string>(); bool entities=false;
        for(int i=0;i<pairs.Count;)
        {
            if(pairs[i].Code!=0){i++;continue;}
            string kind=pairs[i++].Value; int start=i;
            while(i<pairs.Count&&pairs[i].Code!=0)i++;
            var data=pairs.GetRange(start,i-start);
            if(kind=="SECTION"){entities=data.Any(p=>p.Code==2&&p.Value=="ENTITIES");continue;}
            if(kind=="ENDSEC"){entities=false;continue;}
            if(!entities)continue;
            string layer=data.FirstOrDefault(p=>p.Code==8).Value??"0";
            double Number(int code,double? fallback=null)
            {
                var match=data.FirstOrDefault(p=>p.Code==code);
                if(match.Value==null&&fallback.HasValue)return fallback.Value;
                if(!double.TryParse(match.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double v)||!double.IsFinite(v))
                    throw new InvalidDataException($"Invalid {kind} coordinate on layer {layer}.");
                return v;
            }
            if(kind is not ("LINE" or "LWPOLYLINE" or "CIRCLE" or "ARC"))
            {omitted.Add($"{kind} ({layer})");continue;}
            if(Number(210,0)!=0||Number(220,0)!=0||Number(230,1)!=1||Number(30,0)!=0||Number(31,0)!=0||Number(38,0)!=0)
            {omitted.Add($"Non-XY {kind} ({layer})");continue;}
            if(kind=="LINE")paths.Add(new(layer,[(Number(10),Number(20)),(Number(11),Number(21))],false));
            else if(kind=="LWPOLYLINE")
            {
                if(data.Any(p=>p.Code==42&&(!double.TryParse(p.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var b)||b!=0)))
                {omitted.Add($"Bulged {kind} ({layer})");continue;}
                var points=new List<(double,double)>(); double? x=null;
                foreach(var p in data.Where(p=>p.Code is 10 or 20))
                {
                    if(!double.TryParse(p.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var v)||!double.IsFinite(v))
                        throw new InvalidDataException("Invalid polyline vertex.");
                    if(p.Code==10){if(x.HasValue)throw new InvalidDataException("Missing polyline Y.");x=v;}
                    else {if(!x.HasValue)throw new InvalidDataException("Missing polyline X.");points.Add((x.Value,v));x=null;}
                }
                if(x.HasValue||points.Count<2||Number(90,points.Count)!=points.Count)throw new InvalidDataException("Invalid polyline vertex count.");
                paths.Add(new(layer,points.ToArray(),((int)Number(70,0)&1)!=0));
            }
            else
            {
                double x=Number(10),y=Number(20),r=Number(40);
                if(r<=0)throw new InvalidDataException("Invalid arc radius.");
                double a=kind=="CIRCLE"?0:Number(50),b=kind=="CIRCLE"?360:Number(51);
                double sweep=((b-a)%360+360)%360;
                if(kind=="CIRCLE")sweep=360;
                if(sweep<=0)throw new InvalidDataException("Invalid arc sweep.");
                int steps=(int)Math.Ceiling(sweep/5); bool closed=kind=="CIRCLE";
                var pts=Enumerable.Range(0,closed?steps:steps+1).Select(j=>
                {double angle=(a+sweep*j/steps)*Math.PI/180;return (x+r*Math.Cos(angle),y+r*Math.Sin(angle));}).ToArray();
                paths.Add(new(layer,pts,closed)); // ponytail: arcs are sampled every 5 degrees for overlay and export.
            }
        }
        if(paths.Count==0)throw new InvalidDataException("No supported 2D DXF entities in ENTITIES.");
        return new(paths.ToArray(),omitted.Distinct().ToArray());
    }
}

internal sealed record CadPreviewUnderlay(double LevelMm,string Name,string Units,CadPath[] Paths)
{
    internal static double Millimetres(string unit)=>unit switch
    {"mm"=>1,"cm"=>10,"m"=>1000,"in"=>25.4,"ft"=>304.8,_=>throw new InvalidDataException("Select explicit DXF units.")};

    internal static CadPreviewUnderlay Align(double level,string name,string unit,IEnumerable<CadPath> paths,
        (double X,double Y) s1,(double X,double Y) s2,(double X,double Y) t1,(double X,double Y) t2)
    {
        double scale=Millimetres(unit),dx=(s2.X-s1.X)*scale,dy=(s2.Y-s1.Y)*scale;
        double ux=t2.X-t1.X,uy=t2.Y-t1.Y,den=dx*dx+dy*dy;
        if(!double.IsFinite(level+s1.X+s1.Y+s2.X+s2.Y+t1.X+t1.Y+t2.X+t2.Y+den+ux+uy)||den<1||
            Math.Abs(Math.Sqrt(ux*ux+uy*uy)/Math.Sqrt(den)-1)>.01)
            throw new InvalidDataException("Control-point distances must agree within 1% after unit conversion.");
        double a=(ux*dx+uy*dy)/den,b=(uy*dx-ux*dy)/den;
        (double,double) Map((double X,double Y) p)
        {double x=(p.X-s1.X)*scale,y=(p.Y-s1.Y)*scale;return(t1.X+a*x-b*y,t1.Y+b*x+a*y);}
        var mapped=paths.Select(p=>p with{Points=p.Points.Select(Map).ToArray()}).ToArray();
        if(mapped.Length==0||mapped.SelectMany(p=>p.Points).Any(p=>!double.IsFinite(p.Item1)||!double.IsFinite(p.Item2)))
            throw new InvalidDataException("Select valid DXF layers.");
        return new(level,name,unit,mapped);
    }

    internal static string LayerName(string layer)=>"CAD_"+new string(layer.Select(c=>char.IsLetterOrDigit(c)||c=='_'||c=='-'?c:'_')
        .Take(80).ToArray())+"_"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(layer)))[..8];
}
