namespace CSiNET8PluginExample1;

/// <summary>Independent geometric/response diagnostics; not a modal-code classification, stiffness centroid, or torsion design check.</summary>
internal static class DiaphragmEvidenceMath
{
    internal sealed record Joint(string Id,double X,double Y);
    internal sealed record SignedMotion(string Id,double X,double Y,double Ux,double Uy);
    internal sealed record PlanFit(double Tx,double Ty,double TwistPerMetre,double TranslationMagnitude,double TwistRms,double RelativeResidual,int Count);
    internal sealed record EdgePair(string A,string B,double DriftA,double DriftB,double? MaxOverMin,double? MaxOverAverage,double Width);
    internal sealed record Shell(string Id,string Diaphragm,string[] Vertices);
    internal sealed record Partition(string Name,string[] Members,bool EdgeConnected);
    internal static Partition[] Partitions(Shell[] shells)
    {
        if(shells.Length==0||shells.Select(s=>s.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=shells.Length)throw new InvalidDataException("Empty or duplicated floor shell inventory.");
        var ownership=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);var polygons=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var s in shells){if(string.IsNullOrWhiteSpace(s.Id)||string.IsNullOrWhiteSpace(s.Diaphragm)||s.Vertices.Length<3||s.Vertices.Any(string.IsNullOrWhiteSpace)||s.Vertices.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=s.Vertices.Length)throw new InvalidDataException("Invalid physical floor shell identity/vertices.");if(!polygons.Add(string.Join("\u001f",s.Vertices.OrderBy(v=>v,StringComparer.OrdinalIgnoreCase))))throw new InvalidDataException("Duplicate floor shell polygon "+s.Id);foreach(var v in s.Vertices){if(ownership.TryGetValue(v,out var old)&&!old.Equals(s.Diaphragm,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Conflicting diaphragm ownership of joint "+v);ownership[v]=s.Diaphragm;}}
        static (string,string) Edge(string a,string b)=>StringComparer.OrdinalIgnoreCase.Compare(a,b)<=0?(a.ToUpperInvariant(),b.ToUpperInvariant()):(b.ToUpperInvariant(),a.ToUpperInvariant());
        List<Partition> result=[];
        foreach(var g in shells.GroupBy(s=>s.Diaphragm,StringComparer.OrdinalIgnoreCase)){
            var a=g.ToArray();var graph=new List<int>[a.Length];for(int i=0;i<graph.Length;i++)graph[i]=[];var edges=new Dictionary<(string,string),List<int>>();
            for(int i=0;i<a.Length;i++)for(int j=0;j<a[i].Vertices.Length;j++){var key=Edge(a[i].Vertices[j],a[i].Vertices[(j+1)%a[i].Vertices.Length]);if(!edges.TryGetValue(key,out var owners))edges[key]=owners=[];owners.Add(i);}
            if(edges.Values.Any(v=>v.Count>2))throw new InvalidDataException("Nonmanifold/overlapping shell edge in diaphragm "+g.Key);
            foreach(var v in edges.Values.Where(v=>v.Count==2)){graph[v[0]].Add(v[1]);graph[v[1]].Add(v[0]);}var reached=new HashSet<int>();var queue=new Queue<int>();queue.Enqueue(0);while(queue.TryDequeue(out var n)){if(reached.Add(n))foreach(int m in graph[n])queue.Enqueue(m);}
            result.Add(new(g.Key,a.SelectMany(s=>s.Vertices).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray(),reached.Count==a.Length));
        }
        return result.OrderBy(p=>p.Name,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    private static void Validate(SignedMotion[] rows,string[] expected)
    {
        if(expected.Length<3||expected.Any(string.IsNullOrWhiteSpace)||expected.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=expected.Length||rows.Length!=expected.Length||rows.Select(x=>x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=rows.Length||!rows.Select(x=>x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(expected)||rows.Any(r=>!new[]{r.X,r.Y,r.Ux,r.Uy}.All(double.IsFinite)))throw new InvalidDataException("Require complete finite exact unique diaphragm joint result roster.");
        if(rows.Select(r=>(r.X,r.Y)).Distinct().Count()!=rows.Length)throw new InvalidDataException("Coincident diaphragm joint coordinates: resolve duplicate points before diagnostic.");
    }
    internal static PlanFit Fit(SignedMotion[] rows,string[] expected)
    {
        Validate(rows,expected);double cx=rows.Average(r=>r.X),cy=rows.Average(r=>r.Y),tx=rows.Average(r=>r.Ux),ty=rows.Average(r=>r.Uy);
        double xx=0,yy=0,xy=0,num=0,sum=0,err=0;foreach(var r in rows){double x=r.X-cx,y=r.Y-cy;xx+=x*x;yy+=y*y;xy+=x*y;num+=x*(r.Uy-ty)-y*(r.Ux-tx);sum+=r.Ux*r.Ux+r.Uy*r.Uy;}
        if(xx+yy<=1e-12||xx*yy-xy*xy<=1e-10*(xx+yy)*(xx+yy)||sum<=1e-24||!double.IsFinite(sum)||!double.IsFinite(xx+yy))throw new InvalidDataException("Degenerate plan geometry or zero horizontal response.");
        double twist=num/(xx+yy);foreach(var r in rows){double dx=r.Ux-(tx-twist*(r.Y-cy)),dy=r.Uy-(ty+twist*(r.X-cx));err+=dx*dx+dy*dy;}
        return new(tx,ty,twist,double.Hypot(tx,ty),Math.Abs(twist)*Math.Sqrt((xx+yy)/rows.Length),Math.Sqrt(err/sum),rows.Length);
    }
    internal static EdgePair[] EdgeDrifts(SignedMotion[] rows,string[] expected,bool x,double toleranceM=.001)
    {
        Validate(rows,expected);if(!double.IsFinite(toleranceM)||toleranceM<=0||toleranceM>.05)throw new ArgumentException("Bounded physical edge tolerance required.");
        double Along(SignedMotion r)=>x?r.X:r.Y;double Cross(SignedMotion r)=>x?r.Y:r.X;double D(SignedMotion r)=>x?r.Ux:r.Uy;
        double low=rows.Min(Cross),high=rows.Max(Cross),width=high-low;if(width<10*toleranceM)throw new InvalidDataException("No resolved opposing transverse edges.");
        var left=rows.Where(r=>Math.Abs(Cross(r)-low)<=toleranceM).ToArray();var right=rows.Where(r=>Math.Abs(Cross(r)-high)<=toleranceM).ToArray();List<EdgePair> pairs=[];var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var a in left){var match=right.Where(b=>Math.Abs(Along(b)-Along(a))<=toleranceM).ToArray();if(match.Length!=1||!used.Add(match[0].Id))throw new InvalidDataException("Opposite edge station not uniquely matched; do not compare unmatched or cross-tower joints.");var b=match[0];double da=D(a),db=D(b),max=Math.Max(Math.Abs(da),Math.Abs(db)),min=Math.Min(Math.Abs(da),Math.Abs(db));pairs.Add(new(a.Id,b.Id,da,db,max>1e-12&&min>1e-12?max/min:null,max>1e-12?2*max/(max+min):null,width));}
        if(pairs.Count==0||used.Count!=right.Length)throw new InvalidDataException("Incomplete opposing edge station coverage.");return pairs.ToArray();
    }
}
