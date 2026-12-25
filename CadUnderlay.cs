using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CSiNET8PluginExample1;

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

internal sealed record CadUnderlay(double LevelMm,string Name,string Units,CadPath[] Paths)
{
    internal static double Millimetres(string unit)=>unit switch
    {"mm"=>1,"cm"=>10,"m"=>1000,"in"=>25.4,"ft"=>304.8,_=>throw new InvalidDataException("Select explicit DXF units.")};

    internal static CadUnderlay Align(double level,string name,string unit,IEnumerable<CadPath> paths,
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
