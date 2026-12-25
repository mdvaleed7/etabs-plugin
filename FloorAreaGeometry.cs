using System.Data;
namespace CSiNET8PluginExample1;

/// <summary>Straight-edged simple polygon net area and centred wall-strip ownership. Geometric convention only.</summary>
internal static class FloorAreaGeometry
{
    internal readonly record struct P(double X,double Y);
    internal sealed record Polygon(string Name,bool Opening,P[] Vertices);
    internal sealed record Net(double Solid,double Openings,double NetArea,double RawSolid,double Overlap);
    internal sealed record Run(string Name,double X,double Y,double Dx,double Dy,double Thickness);
    internal sealed record Allocation(string Name,double Raw,double Owned,double X,double Y);
    internal sealed record Ownership(double Union,double Raw,double Overlap,Allocation[] Rows,int MaxOwners);
    private readonly record struct Edge(P A,P B,int Owner);
    private sealed record Sweep(double Solid,double Opening,double Intersection,double[] Raw,double[] Owned,int MaxOwners);
    private const double Eps=1e-9;
    static double Cross(P a,P b)=>a.X*b.Y-a.Y*b.X;
    static P Sub(P a,P b)=>new(a.X-b.X,a.Y-b.Y);
    static double Dist(P a,P b)=>double.Hypot(a.X-b.X,a.Y-b.Y);
    static double Shoelace(P[] p)
    {
        var o=p[0];return Math.Abs(Enumerable.Range(0,p.Length).Sum(i=>Cross(Sub(p[i],o),Sub(p[(i+1)%p.Length],o))))/2;
    }
    static bool On(P p,Edge e)=>Math.Abs(Cross(Sub(p,e.A),Sub(e.B,e.A)))<=Eps*Math.Max(1,Dist(e.A,e.B))&&p.X>=Math.Min(e.A.X,e.B.X)-Eps&&p.X<=Math.Max(e.A.X,e.B.X)+Eps&&p.Y>=Math.Min(e.A.Y,e.B.Y)-Eps&&p.Y<=Math.Max(e.A.Y,e.B.Y)+Eps;
    static bool Intersect(Edge a,Edge b,out double x)
    {
        var u=Sub(a.B,a.A);var v=Sub(b.B,b.A);var w=Sub(b.A,a.A);double det=Cross(u,v);
        x=double.NaN;
        if(det==0)
        {
            if(On(a.A,b)||On(a.B,b)||On(b.A,a)||On(b.B,a))return true;
            return false;
        }
        double t=Cross(w,v)/det,s=Cross(w,u)/det;
        if(!double.IsFinite(t)||!double.IsFinite(s)||t< -Eps||t>1+Eps||s< -Eps||s>1+Eps)return false;
        x=a.A.X+Math.Clamp(t,0,1)*u.X;return true;
    }
    static Sweep Integrate(Polygon[] source)
    {
        if(source.Length==0||source.Length>500||source.Sum(p=>p.Vertices.Length)>1200||source.Any(p=>string.IsNullOrWhiteSpace(p.Name)||p.Vertices.Length<3||p.Vertices.Any(q=>!double.IsFinite(q.X)||!double.IsFinite(q.Y))))
            throw new InvalidDataException("Missing/unsupported floor or wall polygon roster.");
        if(source.Select(p=>p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=source.Length)throw new InvalidDataException("Duplicate polygon identity.");
        double x0=source.SelectMany(p=>p.Vertices).Min(p=>p.X),y0=source.SelectMany(p=>p.Vertices).Min(p=>p.Y);
        var polygons=source.Select(p=>p with{Vertices=p.Vertices.Select(q=>new P(q.X-x0,q.Y-y0)).ToArray()}).ToArray();
        if(polygons.SelectMany(p=>p.Vertices).Any(q=>q.X>1e6||q.Y>1e6))throw new InvalidDataException("Polygon extent unsupported.");
        var edges=new List<Edge>();var events=new List<double>();var expected=new double[polygons.Length];
        for(int i=0;i<polygons.Length;i++)
        {
            var points=polygons[i].Vertices;var local=Enumerable.Range(0,points.Length).Select(k=>new Edge(points[k],points[(k+1)%points.Length],i)).ToArray();
            if(local.Any(e=>Dist(e.A,e.B)<Eps)||!double.IsFinite(expected[i]=Shoelace(points))||expected[i]<=1e-10)throw new InvalidDataException("Degenerate polygon "+polygons[i].Name);
            for(int a=0;a<local.Length;a++)for(int b=a+1;b<local.Length;b++)
            {
                bool adjacent=b==a+1||a==0&&b==local.Length-1;
                if(!adjacent&&Intersect(local[a],local[b],out _))throw new InvalidDataException("Self-intersecting/touching polygon "+polygons[i].Name);
                if(adjacent)
                {
                    var one=local[a];var two=local[b];if(b==local.Length-1&&a==0)(one,two)=(two,one);
                    P u=Sub(one.B,one.A),v=Sub(two.B,two.A);
                    if(Math.Abs(Cross(u,v))<=Eps&&u.X*v.X+u.Y*v.Y<0)throw new InvalidDataException("Polygon edge reverses.");
                }
            }
            edges.AddRange(local);events.AddRange(points.Select(p=>p.X));
        }
        for(int i=0;i<edges.Count;i++)for(int j=i+1;j<edges.Count;j++)
            if(edges[i].Owner!=edges[j].Owner&&Intersect(edges[i],edges[j],out double x)&&double.IsFinite(x))
            {
                events.Add(x);if(events.Count>30000)throw new InvalidDataException("Excessive polygon crossings; split reviewed scope.");
            }
        var perOwner=Enumerable.Range(0,polygons.Length).Select(i=>edges.Where(e=>e.Owner==i).ToArray()).ToArray();
        double[] stations=events.Distinct().Order().ToArray();double solid=0,opening=0,intersection=0;int maxOwners=0;var raw=new double[polygons.Length];var owned=new double[polygons.Length];
        for(int slab=0;slab+1<stations.Length;slab++)
        {
            double dx=stations[slab+1]-stations[slab];if(dx<=Eps)continue;double x=stations[slab]+dx/2;
            if(!(x>stations[slab]&&x<stations[slab+1]))throw new InvalidDataException("Unresolved sweep coordinate.");
            var cuts=new List<(double Y,int Id,int Change)>();
            for(int i=0;i<polygons.Length;i++)
            {
                double[] ys=perOwner[i].Where(e=>Math.Min(e.A.X,e.B.X)<x&&x<Math.Max(e.A.X,e.B.X))
                    .Select(e=>e.A.Y+(x-e.A.X)*(e.B.Y-e.A.Y)/(e.B.X-e.A.X)).Order().ToArray();
                if(ys.Length%2!=0||ys.Any(y=>!double.IsFinite(y)))throw new InvalidDataException("Invalid polygon sweep crossings.");
                for(int j=0;j<ys.Length;j+=2){if(ys[j+1]<=ys[j])throw new InvalidDataException("Degenerate polygon sweep segment.");cuts.Add((ys[j],i,1));cuts.Add((ys[j+1],i,-1));}
            }
            var active=new HashSet<int>();double? previous=null;
            foreach(var g in cuts.GroupBy(c=>c.Y).OrderBy(g=>g.Key))
            {
                if(previous is double y&&g.Key>y&&active.Count>0)
                {
                    double area=(g.Key-y)*dx;
                    var solids=active.Where(i=>!polygons[i].Opening).ToArray();bool hole=active.Any(i=>polygons[i].Opening);
                    foreach(int id in active)raw[id]+=area;
                    if(solids.Length>0){solid+=area;maxOwners=Math.Max(maxOwners,solids.Length);foreach(int id in solids)owned[id]+=area/solids.Length;}
                    if(hole)opening+=area;if(hole&&solids.Length>0)intersection+=area;
                }
                foreach(var c in g.Where(c=>c.Change==-1))if(!active.Remove(c.Id))throw new InvalidDataException("Unbalanced polygon sweep.");
                foreach(var c in g.Where(c=>c.Change==1))if(!active.Add(c.Id))throw new InvalidDataException("Overlapping intervals within one polygon.");
                previous=g.Key;
            }
            if(active.Count!=0)throw new InvalidDataException("Unclosed polygon sweep.");
        }
        bool Equal(double a,double b)=>Math.Abs(a-b)<=Math.Max(1e-8,1e-8*Math.Max(Math.Abs(a),Math.Abs(b)));
        if(raw.Any(a=>!double.IsFinite(a))||!double.IsFinite(solid)||!double.IsFinite(opening)||!double.IsFinite(intersection)||
           raw.Where((a,i)=>!Equal(a,expected[i])).Any()||!Equal(owned.Sum(),solid))throw new InvalidDataException("Sweep does not close against independent shoelace/ownership area.");
        return new(solid,opening,intersection,raw,owned,maxOwners);
    }
    internal static Net Floor(Polygon[] polygons)
    {
        if(!polygons.Any(p=>!p.Opening))throw new InvalidDataException("No solid floor polygons.");
        var r=Integrate(polygons);
        if(r.Opening-r.Intersection>Math.Max(1e-8,r.Solid*1e-8)||r.Solid-r.Intersection<=1e-8)
            throw new InvalidDataException("Opening outside solid floor union or nonpositive net area. Supply reviewed manual floor area.");
        double raw=polygons.Select((p,i)=>(p,i)).Where(v=>!v.p.Opening).Sum(v=>r.Raw[v.i]);
        return new(r.Solid,r.Opening,r.Solid-r.Intersection,raw,Math.Max(0,raw-r.Solid));
    }
    internal static Ownership Walls(Run[] runs)
    {
        if(runs.Length==0)return new(0,0,0,[],0);
        var polys=runs.Select(w=>
        {
            double length=double.Hypot(w.Dx,w.Dy);
            if(!double.IsFinite(length)||!double.IsFinite(w.Thickness)||!double.IsFinite(w.X)||!double.IsFinite(w.Y)||length<=Eps||w.Thickness<=0)throw new InvalidDataException("Invalid wall run.");
            double nx=-w.Dy/length*w.Thickness/2,ny=w.Dx/length*w.Thickness/2;
            return new Polygon(w.Name,false,[new(w.X+nx,w.Y+ny),new(w.X+w.Dx+nx,w.Y+w.Dy+ny),new(w.X+w.Dx-nx,w.Y+w.Dy-ny),new(w.X-nx,w.Y-ny)]);
        }).ToArray();var r=Integrate(polys);
        var rows=runs.Select((w,i)=>{double length=double.Hypot(w.Dx,w.Dy),a=r.Owned[i];return new Allocation(w.Name,r.Raw[i],a,a*Math.Pow(w.Dx/length,2),a*Math.Pow(w.Dy/length,2));}).ToArray();
        double raw=r.Raw.Sum();return new(r.Solid,raw,Math.Max(0,raw-r.Solid),rows,r.MaxOwners);
    }
}
