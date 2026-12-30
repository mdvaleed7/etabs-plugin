using ETABSv1;

namespace CSiNET8PluginExample1;

// Use actual ETABS joint identities: coincident disconnected joints are not supports.
internal sealed class GeometricTopologyAnalyzer(cSapModel model, GravityUnits units)
{
    internal readonly record struct Point(string Id, double X, double Y, double Z)
    {
        internal double Distance(Point p) => Math.Sqrt((p.X-X)*(p.X-X) + (p.Y-Y)*(p.Y-Y));
    }

    private readonly Dictionary<string, Point> points = new();
    private bool preloaded;

    // Conservative per-end topology review: each candidate end must bear on a
    // continuous primary line that itself reaches known lower-column joints.
    // Collinearity traces a load-path hypothesis; it is never a release or capacity decision.
    private sealed record Ray(string Frame, string End, Point From, Point To)
    {
        internal double Dx => (To.X-From.X)/From.Distance(To);
        internal double Dy => (To.Y-From.Y)/From.Distance(To);
    }
    internal sealed record EndEvidence(string Joint,string AnchorA,string AnchorB);
    internal static HashSet<(string Frame,string End)> SecondaryEnds(
        IEnumerable<(string Name,Point I,Point J)> beams,ISet<string> supported,ISet<string>? uncertain=null,ISet<string>? directTerminal=null)
        => SecondaryEvidence(beams,supported,uncertain,directTerminal).Keys.ToHashSet();
    internal static Dictionary<(string Frame,string End),EndEvidence> SecondaryEvidence(
        IEnumerable<(string Name,Point I,Point J)> beams,ISet<string> supported,ISet<string>? uncertain=null,ISet<string>? directTerminal=null)
    {
        var all=beams.ToArray(); var terminal=directTerminal??new HashSet<string>(); var hold=new HashSet<string>(uncertain??new HashSet<string>(),StringComparer.Ordinal);
        if(all.Any(b=>string.IsNullOrWhiteSpace(b.Name))||all.Select(b=>b.Name).Distinct(StringComparer.Ordinal).Count()!=all.Length)
            throw new InvalidDataException("Duplicate or missing beam identity.");
        var nodes=new Dictionary<string,Point>(StringComparer.Ordinal);
        var rays=new Dictionary<string,List<Ray>>(StringComparer.Ordinal);
        var edges=new HashSet<(string,string)>();
        foreach(var b in all)
        {
            foreach(var p in new[]{b.I,b.J})
            {
                if(string.IsNullOrWhiteSpace(p.Id)||!double.IsFinite(p.X)||!double.IsFinite(p.Y)||!double.IsFinite(p.Z))
                    throw new InvalidDataException("Missing or invalid beam endpoint.");
                if(nodes.TryGetValue(p.Id,out var prior)&&prior!=p)
                    throw new InvalidDataException("Contradictory coordinates for one physical joint.");
                nodes[p.Id]=p;
            }
            if(b.I.Id==b.J.Id||!edges.Add(Edge(b.I,b.J)))
                throw new InvalidDataException("Duplicate or zero-length beam connectivity.");
            if(b.I.Distance(b.J)<=.001||Math.Abs(b.I.Z-b.J.Z)>.001)
            {hold.Add(b.I.Id);hold.Add(b.J.Id);continue;}
            void Add(Ray r){if(!rays.TryGetValue(r.From.Id,out var l))rays[r.From.Id]=l=[];l.Add(r);}
            Add(new(b.Name,"I",b.I,b.J)); Add(new(b.Name,"J",b.J,b.I));
        }
        // Coincident distinct physical IDs can mean disconnect or tolerance issues: never bridge them.
        foreach(var g in nodes.Values.GroupBy(p=>(Math.Round(p.X,6),Math.Round(p.Y,6),Math.Round(p.Z,6))).Where(g=>g.Count()>1))
            foreach(var p in g) hold.Add(p.Id);
        const double Opposite=-0.99985;
        static double Dot(Ray a,Ray b)=>a.Dx*b.Dx+a.Dy*b.Dy;
        string? ReachesAnchor(Ray start,string excluded)
        {
            var ray=start; var visited=new HashSet<string>(StringComparer.Ordinal);
            while(visited.Add(ray.Frame))
            {
                string at=ray.To.Id;
                if(hold.Contains(at))return null;
                if(supported.Contains(at))return at;
                if(terminal.Contains(at))return null;
                if(!rays.TryGetValue(at,out var next))return null;
                // Reverse the incoming vector to compare outgoing rays on the same axis.
                var back=new Ray(ray.Frame,"",ray.To,ray.From);
                var matches=next.Where(x=>x.Frame!=excluded&&x.Frame!=ray.Frame&&Dot(back,x)<Opposite).ToArray();
                if(matches.Length!=1)return null;
                ray=matches[0];
            }
            return null;
        }
        EndEvidence? SupportedByPrimary(Ray candidate)
        {
            string at=candidate.From.Id;
            if(supported.Contains(at)||terminal.Contains(at)||hold.Contains(at)||!rays.TryGetValue(at,out var atRays))return null;
            var adjacent=atRays.Where(r=>r.Frame!=candidate.Frame).ToArray();
            // Candidate continuing on its own axis could be a split primary or transfer member: hold this end.
            if(adjacent.Any(r=>Dot(candidate,r)<Opposite))return null;
            var pairs=new List<(Ray Left,Ray Right)>();
            for(int i=0;i<adjacent.Length;i++)for(int j=i+1;j<adjacent.Length;j++)
                if(Dot(adjacent[i],adjacent[j])<Opposite)pairs.Add((adjacent[i],adjacent[j]));
            if(pairs.Count!=1)return null;
            var (left,right)=pairs[0];
            var anchorA=ReachesAnchor(left,candidate.Frame);var anchorB=ReachesAnchor(right,candidate.Frame);
            return anchorA!=null&&anchorB!=null&&anchorA!=anchorB ?new(at,anchorA,anchorB):null;
        }
        // Follow the candidate's own continuous line to its far terminal. A free,
        // corner-only or uncertain termination is not a safe release candidate.
        bool OtherEndSupported(Ray start)
        {
            var ray=start; var visited=new HashSet<string>(StringComparer.Ordinal);
            while(visited.Add(ray.Frame))
            {
                string at=ray.To.Id;
                if(hold.Contains(at))return false;
                if(supported.Contains(at)||terminal.Contains(at))return true;
                if(!rays.TryGetValue(at,out var next))return false;
                var back=new Ray(ray.Frame,"",ray.To,ray.From);
                var matches=next.Where(x=>x.Frame!=ray.Frame&&Dot(back,x)<Opposite).ToArray();
                if(matches.Length>1)return false;
                if(matches.Length==0)return SupportedByPrimary(back)!=null;
                ray=matches[0];
            }
            return false;
        }
        var result=new Dictionary<(string Frame,string End),EndEvidence>();
        foreach(var b in all)
        {
            if(!rays.TryGetValue(b.I.Id,out var ri)||!rays.TryGetValue(b.J.Id,out var rj))continue;
            var i=ri.SingleOrDefault(r=>r.Frame==b.Name);var j=rj.SingleOrDefault(r=>r.Frame==b.Name);
            if(i!=null&&SupportedByPrimary(i) is EndEvidence ei&&OtherEndSupported(i))result.Add((b.Name,"I"),ei);
            if(j!=null&&SupportedByPrimary(j) is EndEvidence ej&&OtherEndSupported(j))result.Add((b.Name,"J"),ej);
        }
        return result;
    }

    internal static bool IsCandidate(ISet<(string Frame,string End)> candidates,string name) =>
        candidates.Contains((name,"I")) || candidates.Contains((name,"J"));

    internal Point ReadPoint(string id)
    {
        if (points.TryGetValue(id, out var p)) return p;
        if (!preloaded)
        {
            preloaded = true;
            foreach (var (name, at) in BulkRead.Points(model) ?? [])
                if (double.IsFinite(at.X) && double.IsFinite(at.Y) && double.IsFinite(at.Z)) points[name] = new(name, at.X * units.Metres, at.Y * units.Metres, at.Z * units.Metres);
            if (points.TryGetValue(id, out p)) return p;
        }
        double x = 0, y = 0, z = 0;
        if (model.PointObj.GetCoordCartesian(id, ref x, ref y, ref z) != 0 ||
            !double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
            throw new InvalidOperationException($"Cannot read joint {id}.");
        return points[id] = new(id, x * units.Metres, y * units.Metres, z * units.Metres);
    }

    internal Point[] Floor(string name)
    {
        bool opening = false;
        int count = 0;
        string[] ids = [];
        if (model.AreaObj.GetOpening(name, ref opening) != 0 || opening ||
            model.AreaObj.GetPoints(name, ref count, ref ids) != 0 ||
            count < 3 || ids?.Length != count) return [];
        var corners = Array.ConvertAll(ids, ReadPoint);
        return corners.All(p => Math.Abs(p.Z - corners[0].Z) < 0.0001) ? corners : [];
    }

    internal IEnumerable<(string Name, Point A, Point B)> Beams()
    {
        int count = 0;
        string[] names = [];
        if (model.FrameObj.GetNameList(ref count, ref names) != 0 || (names?.Length ?? 0) != count)
            throw new InvalidOperationException("Cannot verify frame list.");
        var known = BulkRead.Frames(model);
        foreach (var name in names ?? [])
        {
            string i = "", j = "";
            if (known?.GetValueOrDefault(name) is { } all) (i, j) = (all.I, all.J);
            else if (model.FrameObj.GetPoints(name, ref i, ref j) != 0)
                throw new InvalidOperationException($"Cannot verify endpoints for {name}.");
            var a = ReadPoint(i);
            var b = ReadPoint(j);
            if (Math.Abs(a.Z - b.Z) < 0.0001 && a.Distance(b) > 0.001) yield return (name, a, b);
        }
    }

    internal static (string, string) Edge(Point a, Point b) =>
        string.CompareOrdinal(a.Id, b.Id) < 0 ? (a.Id, b.Id) : (b.Id, a.Id);

    internal void AnalyzeSlabs(Dictionary<SlabData, Point[]> panels)
    {
        var counts = new Dictionary<(string, string), int>();
        foreach (var p in panels.Values)
            for (int i = 0; i < p.Length; i++)
            {
                var edge = Edge(p[i], p[(i + 1) % p.Length]);
                counts[edge] = counts.GetValueOrDefault(edge) + 1;
            }

        var widths = new Dictionary<(string, string), double>();
        foreach (var (name, a, b) in Beams())
        {
            var edge = Edge(a, b);
            if (!counts.ContainsKey(edge)) continue;
            string section = "", auto = "", file = "", mat = "", notes = "", guid = "";
            double depth = 0, width = 0;
            int color = 0;
            if (model.FrameObj.GetSection(name, ref section, ref auto) != 0 ||
                model.PropFrame.GetRectangle(section, ref file, ref mat, ref depth, ref width,
                    ref color, ref notes, ref guid) != 0)
                width = 0;
            double widthMm = width * units.Metres * 1000;
            widths[edge] = widths.TryGetValue(edge, out double existingWidth)
                ? Math.Max(existingWidth, widthMm)
                : widthMm;
        }

        foreach (var (slab, p) in panels)
        {
            if (slab.ReviewReason != "") continue;
            if (!Rectangle(p))
            {
                slab.ReviewReason = "Requires a horizontal rectangular panel.";
                continue;
            }
            var edges = Enumerable.Range(0, 4).Select(i => Edge(p[i], p[(i+1)%4])).ToArray();
            if (edges.Any(e => !(widths.GetValueOrDefault(e) > 0) || counts[e] > 2))
            {
                slab.ReviewReason = "Verify supports manually: four full-edge rectangular beams required.";
                continue;
            }

            double d01 = p[0].Distance(p[1]), d12 = p[1].Distance(p[2]);
            slab.Lx = 1000 * Math.Min(d01, d12);
            slab.Ly = 1000 * Math.Max(d01, d12);
            slab.Type = slab.Ly > 2 * slab.Lx ? SlabType.OneWay : SlabType.TwoWay;

            // Pair opposite edges even when all four sides have the same length.
            int x = d01 <= d12 ? 1 : 0, y = 1 - x;
            slab.SupportWidthX1 = widths[edges[x]];
            slab.SupportWidthX2 = widths[edges[x+2]];
            slab.SupportWidthY1 = widths[edges[y]];
            slab.SupportWidthY2 = widths[edges[y+2]];
            slab.IsContinuousX1 = counts[edges[x]] == 2;
            slab.IsContinuousX2 = counts[edges[x+2]] == 2;
            slab.IsContinuousY1 = counts[edges[y]] == 2;
            slab.IsContinuousY2 = counts[edges[y+2]] == 2;
            int shortDisc = 4 - counts[edges[y]] - counts[edges[y+2]];
            int longDisc = 4 - counts[edges[x]] - counts[edges[x+2]];
            slab.BoundaryCase = (shortDisc, longDisc) switch
            {
                (0,0) => 1, (1,0) => 2, (0,1) => 3, (1,1) => 4, (2,0) => 5,
                (0,2) => 6, (2,1) => 7, (1,2) => 8, (2,2) => 9, _ => 0
            };
        }
    }

    internal static bool Rectangle(Point[] p)
    {
        if (p.Length != 4 || p.Select(v => v.Id).Distinct().Count() != 4) return false;
        for (int i = 0; i < 4; i++)
        {
            var a = p[i];
            var b = p[(i+1)%4];
            var c = p[(i+2)%4];
            double dot = (a.X-b.X)*(c.X-b.X) + (a.Y-b.Y)*(c.Y-b.Y);
            if (a.Distance(b) < 0.001 || Math.Abs(dot) > 1e-6 * a.Distance(b) * b.Distance(c)) return false;
        }
        return true;
    }
}
