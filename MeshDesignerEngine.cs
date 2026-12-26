using FoundationDesigner.Core.Meshing;
using System.Security.Cryptography;
using System.Text.Json;
namespace CSiNET8PluginExample1;
internal static class MeshDesignerEngine
{
    internal readonly record struct XYZ(double X,double Y,double Z)
    {
        public static XYZ operator -(XYZ a,XYZ b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static XYZ operator /(XYZ a,double b)=>new(a.X/b,a.Y/b,a.Z/b);
        public double Dot(XYZ b)=>X*b.X+Y*b.Y+Z*b.Z;
        public XYZ Cross(XYZ b)=>new(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
        public double Norm=>Math.Sqrt(Dot(this));
        public bool Finite=>double.IsFinite(X)&&double.IsFinite(Y)&&double.IsFinite(Z);
    }
    internal sealed record Point(string Id,XYZ P,string? SourceObject=null,int? SourceType=null);
    internal sealed record Shell(string Id,string Label,string Story,string Type,string Property,double NativeAxisDeg,bool AdvancedAxes,Point[] Boundary);
    internal sealed record Element(string Id,string ObjectId,string Property,Point[] Boundary);
    internal sealed record TableEvidence(string Key,int? Version,string[] Fields,string[] Units,bool[] Importable,
        IReadOnlyList<string[]> Rows,string Status);
    internal sealed record ModelStamp(string Path,string DiskSha256,string Version,string Units,bool Locked);
    internal sealed record Scope(Shell Shell,Point[] Points,Shell[] Openings,Element[] Elements,
        TableEvidence[] Settings,string NativeStatus);
    internal sealed record Capture(ModelStamp Model,Scope Scope,string ScopeSha256);
    internal sealed record Request(double TargetM,double MinimumM,double MaxAspect,int MaximumCells,
        double[] ProtectedU,double[] ProtectedV,ConformingTensorMesh.Band[] BandsU,ConformingTensorMesh.Band[] BandsV);
    internal sealed record Readback(int Elements,int Nodes,double AreaM2,double ExpectedAreaM2,double MinimumEdgeM,double MaximumEdgeRatio,
        string MeshSha256,string Status);
    internal sealed record Preview(Capture Capture,ConformingTensorMesh.Plan Plan,Readback? Native,string Status);
    private const double Eps=1e-8;
    private static void Need(bool x,string message){if(!x)throw new InvalidDataException(message);}
    internal static string Hash<T>(T value)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    // The port has no mutators. Never expose a live COM object to a preview or planner.
    internal interface IReadPort {ModelStamp Stamp();Scope Read(string exactArea);}
    internal static Capture ReadVerified(IReadPort port,string exactArea)
    {
        if(string.IsNullOrWhiteSpace(exactArea))throw new ArgumentException("Exact unique area name required.");
        var a=port.Stamp();Need(Path.IsPathFullyQualified(a.Path)&&a.DiskSha256 is {Length:64}&&a.DiskSha256.All(Uri.IsHexDigit)&&
            !string.IsNullOrWhiteSpace(a.Version)&&!string.IsNullOrWhiteSpace(a.Units),"Require a saved identifiable model.");
        var s=port.Read(exactArea);var mid=port.Stamp();
        Need(a==mid&&s.Shell.Id==exactArea,"Model identity, units, lock or exact object changed during read.");
        var repeat=port.Read(exactArea);var b=port.Stamp();
        string h=Hash(s);Need(a==b&&Hash(repeat)==h,"Scoped geometry, settings, native mesh or model identity changed during read.");
        return new(a,s,h);
    }
    private sealed record Frame(XYZ Origin,XYZ U,XYZ V,XYZ Normal,double Width,double Height)
    {
        public (double U,double V,double W) Project(XYZ p){var q=p-Origin;return(q.Dot(U),q.Dot(V),q.Dot(Normal));}
    }
    private static Frame Basis(Shell s)
    {
        Need(s.Boundary is {Length:4}&&s.Boundary.All(p=>p.P.Finite)&&s.Boundary.Select(p=>p.Id).Distinct().Count()==4,
            "Only four-corner rectangular shell preview is eligible.");
        Need(s.Type is "Floor" or "Wall","Only horizontal Floor or vertical Wall orientations are eligible.");
        var p=s.Boundary.Select(a=>a.P).ToArray();
        int i=0;
        if(s.Type=="Wall"){
            i=Array.FindIndex(p.Select((a,k)=>p[(k+1)%4]-a).ToArray(),v=>Math.Abs(v.Z)<=Eps&&v.Norm>Eps);
            Need(i>=0,"Straight horizontal wall edge required.");
        }
        var e=p[(i+1)%4]-p[i];var q=p[(i+3)%4]-p[i];double width=e.Norm,height=q.Norm;
        Need(width>Eps&&height>Eps&&Math.Abs(e.Dot(q))<=Eps*width*height,"Skewed or degenerate shell.");
        var u=e/width;var v=q/height;var normal=u.Cross(v);
        Need((p[(i+2)%4]-p[i]-e-q).Norm<=Eps&&Math.Abs(normal.Norm-1)<=Eps,"Nonrectangular or warped shell.");
        if(s.Type=="Floor")Need(Math.Abs(Math.Abs(normal.Z)-1)<=Eps,"Only horizontal floor previews.");
        else Need(Math.Abs(normal.Z)<=Eps&&Math.Abs(Math.Abs(v.Z)-1)<=Eps,"Only planar vertical wall previews; U horizontal, V vertical.");
        return new(p[i],u,v,normal,width,height);
    }
    private sealed record Hole(string Id,double U0,double U1,double V0,double V1);
    private static double Clamp(double a,double min,double max)=>Math.Abs(a-min)<=Eps?min:Math.Abs(a-max)<=Eps?max:a;
    private static Hole? Opening(Frame f,Shell shell)
    {
        var p=shell.Boundary.Select(x=>f.Project(x.P)).ToArray();
        if(p.Length<3||p.Any(x=>!double.IsFinite(x.U)||!double.IsFinite(x.V)||!double.IsFinite(x.W)))
            throw new InvalidDataException("Malformed opening geometry.");
        if(p.Any(x=>Math.Abs(x.W)>Eps)){
            // Entire opening in a different plane safely irrelevant. An intersecting plane requires review.
            if(p.All(x=>x.W>Eps)||p.All(x=>x.W< -Eps))return null;
            if(p.Max(x=>x.U)<0||p.Min(x=>x.U)>f.Width||p.Max(x=>x.V)<0||p.Min(x=>x.V)>f.Height)return null;
            throw new InvalidDataException("Potential intersecting non-coplanar opening.");
        }
        var l=p.Min(x=>x.U);var r=p.Max(x=>x.U);var b=p.Min(x=>x.V);var t=p.Max(x=>x.V);
        if(r<=Eps||t<=Eps||l>=f.Width-Eps||b>=f.Height-Eps)return null;
        Need(p.Length==4&&l>Eps&&r<f.Width-Eps&&b>Eps&&t<f.Height-Eps&&r-l>Eps&&t-b>Eps,
            "Only interior rectangular opening geometry is supported. Boundary intersections require review.");
        Need(p.All(x=>(Math.Abs(x.U-l)<=Eps||Math.Abs(x.U-r)<=Eps)&&(Math.Abs(x.V-b)<=Eps||Math.Abs(x.V-t)<=Eps))&&
            p.Select(x=>(Math.Abs(x.U-l)<=Eps,Math.Abs(x.V-b)<=Eps)).Distinct().Count()==4,
            "Opening is not axis-aligned in reviewed local plane.");
        return new(shell.Id,l,r,b,t);
    }
    private static (double[] U,double[] V,List<ConformingTensorMesh.Tile> Tiles) Partition(string id,double width,double height,Hole[] holes)
    {
        var u=holes.SelectMany(h=>new[]{h.U0,h.U1}).Append(0).Append(width).Distinct().Order().ToArray();
        var v=holes.SelectMany(h=>new[]{h.V0,h.V1}).Append(0).Append(height).Distinct().Order().ToArray();
        Need((long)(u.Length-1)*(v.Length-1)<=256,"Opening partition exceeds bounded tile limit.");
        var tiles=new List<ConformingTensorMesh.Tile>();
        for(int i=0;i<u.Length-1;i++)for(int j=0;j<v.Length-1;j++){
            var hole=holes.SingleOrDefault(h=>u[i]>=h.U0&&u[i+1]<=h.U1&&v[j]>=h.V0&&v[j+1]<=h.V1);
            tiles.Add(new(hole is null?id:"VOID:"+hole.Id,u[i],u[i+1],v[j],v[j+1],hole is not null));
        }
        return (u,v,tiles);
    }

    internal static ConformingTensorMesh.Plan PreviewRectangle(double width,double height,
        (double U0,double U1,double V0,double V1)? opening,Request r)
    {
        Need(double.IsFinite(width)&&double.IsFinite(height)&&width>0&&height>0,"Positive finite panel dimensions required.");
        Hole[] holes=[];
        if(opening is { } h)
        {
            Need(new[]{h.U0,h.U1,h.V0,h.V1}.All(double.IsFinite)&&h.U0>0&&h.U1<width&&h.V0>0&&h.V1<height&&h.U1>h.U0&&h.V1>h.V0,
                "Opening must be a finite rectangle strictly inside the panel.");
            holes=[new("Manual opening",h.U0,h.U1,h.V0,h.V1)];
        }
        var (_,_,tiles)=Partition("Manual panel",width,height,holes);
        return ConformingTensorMesh.Create(new(tiles,r.ProtectedU,r.ProtectedV,r.BandsU,r.BandsV,[],
            r.TargetM,r.MinimumM,r.MaxAspect,r.MaximumCells));
    }

    internal static Preview Plan(Capture c,Request r)
    {
        var s=c.Scope.Shell;var f=Basis(s);
        var holes=c.Scope.Openings.Select(o=>Opening(f,o)).Where(o=>o!=null).Select(o=>o!).ToArray();
        Need(holes.Length<=15,"Too many opening rectangles for bounded tensor preview.");
        for(int i=0;i<holes.Length;i++)for(int j=0;j<i;j++){
            var a=holes[i];var b=holes[j];
            Need(!(a.U0<b.U1&&a.U1>b.U0&&a.V0<b.V1&&a.V1>b.V0),"Overlapping openings require review.");
        }
        var (u,v,tiles)=Partition(s.Id,f.Width,f.Height,holes);
        // Roundoff-only snapping onto known exact boundary stations. Never merge two physical joint IDs.
        double Snap(double a,double[] known)=>known.OrderBy(x=>Math.Abs(x-a)).First() is double k&&Math.Abs(k-a)<=Eps?k:a;
        var anchors=new List<ConformingTensorMesh.Anchor>();
        foreach(var p in c.Scope.Points){
            var q=f.Project(p.P);if(Math.Abs(q.W)>Eps||q.U< -Eps||q.U>f.Width+Eps||q.V< -Eps||q.V>f.Height+Eps)continue;
            double x=Snap(Clamp(q.U,0,f.Width),u),y=Snap(Clamp(q.V,0,f.Height),v);
            if(holes.Any(h=>x>h.U0&&x<h.U1&&y>h.V0&&y<h.V1))continue;
            anchors.Add(new(p.Id,x,y));
        }
        Need(s.Boundary.All(p=>anchors.Any(a=>a.SourceJoint==p.Id)),"Source corner identity missing.");
        var pmesh=ConformingTensorMesh.Create(new(tiles,r.ProtectedU,r.ProtectedV,r.BandsU,r.BandsV,anchors,
            r.TargetM,r.MinimumM,r.MaxAspect,r.MaximumCells));
        var readback=ReadNative(c,f,pmesh.SolidAreaM2,holes);
        return new(c,pmesh,readback,"PREVIEW_ONLY — observed points are breaklines, not proof of connected load paths; native write unavailable.");
    }
    private static Readback? ReadNative(Capture c,Frame f,double expected,Hole[] holes)
    {
        var els=c.Scope.Elements;if(els.Length==0)return null;
        Need(els.Select(e=>e.Id).Distinct().Count()==els.Length,"Duplicate native mesh element IDs.");
        var nodes=new Dictionary<string,XYZ>();double area=0,min=double.PositiveInfinity,ratio=0;
        foreach(var e in els){
            Need(e.ObjectId==c.Scope.Shell.Id&&e.Property==c.Scope.Shell.Property&&e.Boundary.Length is 3 or 4&&
                e.Boundary.Select(p=>p.Id).Distinct().Count()==e.Boundary.Length,"Native element parent/property/connectivity differs.");
            var q=e.Boundary.Select(p=>f.Project(p.P)).ToArray();Need(q.All(p=>Math.Abs(p.W)<=Eps&&p.U>= -Eps&&p.U<=f.Width+Eps&&p.V>= -Eps&&p.V<=f.Height+Eps),"Native mesh lies outside source plane/boundary.");
            double sum=0;var lengths=new List<double>();var turns=new List<double>();
            for(int i=0;i<q.Length;i++){
                var a=q[i];var b=q[(i+1)%q.Length];var d=q[(i+2)%q.Length];
                sum+=a.U*b.V-b.U*a.V;lengths.Add(Math.Sqrt(Math.Pow(a.U-b.U,2)+Math.Pow(a.V-b.V,2)));
                turns.Add((b.U-a.U)*(d.V-b.V)-(b.V-a.V)*(d.U-b.U));
                var n=e.Boundary[i];if(nodes.TryGetValue(n.Id,out var old))Need((old-n.P).Norm<=Eps,"Native point ID has inconsistent coordinates.");else nodes[n.Id]=n.P;
            }
            Need(lengths.All(x=>x>Eps)&&Math.Abs(sum)>Eps*Eps&&(turns.All(x=>x>Eps*Eps)||turns.All(x=>x< -Eps*Eps)),"Degenerate or nonconvex native element.");
            // Polygon-vs-void clipping, not centroid classification.
            foreach(var h in holes)Need(IntersectionArea(q.Select(x=>(x.U,x.V)).ToList(),h)<=Eps*Eps,"Native element overlaps opening.");
            area+=Math.Abs(sum)/2;min=Math.Min(min,lengths.Min());ratio=Math.Max(ratio,lengths.Max()/lengths.Min());
        }
        return new(els.Length,nodes.Count,area,expected,min,ratio,Hash(els),
            Math.Abs(area-expected)<=Math.Max(1e-8,expected*1e-8)?"NATIVE_AREA_MATCH_ONLY — connectivity and load-path convergence NOT_CHECKED":"HOLD_NATIVE_AREA_MISMATCH");
    }
    private static double IntersectionArea(List<(double U,double V)> p,Hole h)
    {
        foreach(var cut in new (int axis,double edge,int sign)[]{(0,h.U0,1),(0,h.U1,-1),(1,h.V0,1),(1,h.V1,-1)}){
            if(p.Count==0)return 0;
            double D((double U,double V) a)=>((cut.axis==0?a.U:a.V)-cut.edge)*cut.sign;
            var next=new List<(double U,double V)>();for(int i=0;i<p.Count;i++){
                var a=p[i];var b=p[(i+1)%p.Count];double da=D(a),db=D(b);
                if(da>=0)next.Add(a);if((da>=0)!=(db>=0)){double t=da/(da-db);next.Add((a.U+t*(b.U-a.U),a.V+t*(b.V-a.V)));}
            }p=next;
        }
        return Math.Abs(p.Select((a,i)=>a.U*p[(i+1)%p.Count].V-p[(i+1)%p.Count].U*a.V).Sum())/2;
    }
}
