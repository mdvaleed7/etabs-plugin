using System.ComponentModel;

namespace CSiNET8PluginExample1;

// Draft geometry against supplied demands. No material factors or code acceptance.
internal static class DetailEngine
{
    private static readonly int[] Diameters = [8, 10, 12, 16, 20, 25, 32];
    private static readonly int[] Pitches = [75, 90, 100, 125, 150, 175, 200, 225, 250, 300];
    internal static double Area(int diameter) => Math.PI * diameter * diameter / 4;

    // IS 456:2000 Cl. 26.2.1.1 design bond stress (deformed bars in tension = 1.6 * tau_bd)
    internal static double DesignBondStressMPa(double fckMPa)
    {
        double tauBd = fckMPa <= 20 ? 1.2 : fckMPa <= 25 ? 1.4 : fckMPa <= 30 ? 1.5 : fckMPa <= 35 ? 1.7 : 1.9;
        return 1.6 * tauBd;
    }

    // IS 456:2000 Cl. 26.2.1 tension development length Ld = phi * (0.87*fy) / (4 * tau_bd_deformed)
    internal static double DevelopmentLengthMm(int barDiaMm, double fckMPa, double fyMPa) =>
        barDiaMm * (0.87 * fyMPa) / (4.0 * DesignBondStressMPa(fckMPa));

    internal static int MinBeamStirrupDia(int maxMainBarDiaMm) =>
        maxMainBarDiaMm > 25 ? 12 : maxMainBarDiaMm > 16 ? 10 : 8;

    internal sealed class Options
    {
        [Category("Fit (mm)"), DisplayName("Cover to link")] public int Cover { get; set; } = 25;
        [Category("Fit (mm)"), DisplayName("Side-by-side gap")] public int Horizontal { get; set; } = 75;
        [Category("Fit (mm)"), DisplayName("Vertical gap")] public int Vertical { get; set; } = 25;
        [Category("Bars (mm)"), DisplayName("Through min")] public int MinThrough { get; set; } = 16;
        [Category("Bars (mm)"), DisplayName("Through max")] public int MaxThrough { get; set; } = 25;
        [Category("Bars (mm)"), DisplayName("Extra min")] public int MinExtra { get; set; } = 12;
        [Category("Bars (mm)"), DisplayName("Extra max")] public int MaxExtra { get; set; } = 20;
        [Category("Bars (mm)"), DisplayName("Max bars per layer")] public int LayerLimit { get; set; } = 8;
        [Category("Links (mm)"), DisplayName("End pitch limit")] public int EndPitch { get; set; } = 100;
        [Category("Links (mm)"), DisplayName("Middle pitch limit")] public int MiddlePitch { get; set; } = 150;
        [Category("Links (mm)")] public int Legs { get; set; } = 2;
        [Category("Links (mm)"), DisplayName("Diameter min")] public int MinLink { get; set; } = 8;
        [Category("Links (mm)"), DisplayName("Diameter max")] public int MaxLink { get; set; } = 12;
        [Category("Web trial"), DisplayName("Bars per side (0 off)")] public int SideCount { get; set; }
        [Category("Web trial"), DisplayName("Side bar diameter")] public int SideDiameter { get; set; } = 12;
        [Category("Web trial"), DisplayName("Max pitch (0 off)")] public int SidePitch { get; set; }
        [Category("Code rules"), DisplayName("Include torsion steel")] public bool IncludeTorsion { get; set; } = true;
        [Category("Code rules"), DisplayName("Enforce IS 13920 beam rules")] public bool EnforceIs13920 { get; set; } = false;
        [Category("Code rules"), DisplayName("Concrete fck (MPa)")] public double ConcreteFck { get; set; } = 30;
        [Category("Code rules"), DisplayName("Steel fy (MPa)")] public double SteelFy { get; set; } = 500;

        internal void Validate()
        {
            bool Range(int lo, int hi) => lo <= hi && Diameters.Contains(lo) && Diameters.Contains(hi);
            if (!Range(MinThrough, MaxThrough) || !Range(MinExtra, MaxExtra) || !Range(MinLink, MaxLink))
                throw new InvalidDataException("Choose ordered diameter limits from 8, 10, 12, 16, 20, 25, 32 mm.");
            if (!Diameters.Contains(SideDiameter) || SideCount is < 0 or > 60 || SidePitch is < 0 or > 5000)
                throw new InvalidDataException("Check side diameter, count per face (0–60) and optional pitch limit.");
            if (Cover is < 1 or > 500 || Vertical is < 1 or > 500 || Horizontal is < 1 or > 500 ||
                LayerLimit is < 2 or > 40 || Legs is < 2 or > 12 || !Pitches.Contains(EndPitch) || !Pitches.Contains(MiddlePitch))
                throw new InvalidDataException("Check cover, clear gaps, 2–40 bars, 2–12 legs and standard pitch limits (75–300 mm).");
            if (!double.IsFinite(ConcreteFck) || ConcreteFck < 15 || !double.IsFinite(SteelFy) || SteelFy < 250)
                throw new InvalidDataException("Concrete fck (>= 15 MPa) and steel fy (>= 250 MPa) must be valid.");
        }
    }

    internal sealed record Station(double X, double Top, double Bottom, double Shear, double TorsionL = 0, double TorsionT = 0,
        string Error = "", string Warning = "", string TopCase = "", string BottomCase = "", string ShearCase = "",
        string LongCase = "", string TransverseCase = "");

    internal sealed record BeamInput(string Mark, double Width, double Depth, double Length, Station[] Rows, bool Reversed = false);
    internal sealed record Segment(int Index, string I, string J, double Xi, double Yi, double Xj, double Yj);

    // Plan geometry in metres. Only extend at a common object joint on the selected axis.
    internal static (int Index, bool Reversed)[] LineThrough(Segment[] floor, int selected)
    {
        var origin = floor.Single(s => s.Index == selected);
        double dx = origin.Xj - origin.Xi, dy = origin.Yj - origin.Yi;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (!double.IsFinite(length) || length <= .001) throw new InvalidDataException("Invalid selected span.");
        bool OnAxis(double x, double y) => Math.Abs((x - origin.Xi) * dy - (y - origin.Yi) * dx) <= .0001 * length;
        var line = floor.Where(s => OnAxis(s.Xi, s.Yi) && OnAxis(s.Xj, s.Yj));
        var incident = line.SelectMany(s => new[] { (Joint: s.I, Beam: s), (Joint: s.J, Beam: s) })
            .ToLookup(x => x.Joint, x => x.Beam, StringComparer.Ordinal);
        var visited = new HashSet<int> { selected };
        var result = new LinkedList<(int, bool)>();
        result.AddLast((selected, false));
        void Extend(string joint, bool after)
        {
            int previous = selected;
            while (true)
            {
                var matches = incident[joint].Where(s => s.Index != previous).ToArray();
                if (matches.Length == 0) return;
                var next = matches[0];
                bool reverse = (next.Xj - next.Xi) * dx + (next.Yj - next.Yi) * dy < 0;
                string start = reverse ? next.J : next.I, end = reverse ? next.I : next.J;
                if (matches.Length != 1 || !visited.Add(next.Index) || (after ? start : end) != joint)
                    throw new InvalidDataException($"Ambiguous or overlapping line at joint {joint}. Review spans individually.");
                if (after) result.AddLast((next.Index, reverse));
                else result.AddFirst((next.Index, reverse));
                joint = after ? end : start;
                previous = next.Index;
            }
        }
        Extend(origin.I, false);
        Extend(origin.J, true);
        return result.ToArray();
    }
    internal sealed record Bars(int N, int D)
    {
        internal double Provided => N * Area(D);
        public override string ToString() => N == 0 ? "—" : $"{N}T{D}";
    }
    internal sealed record Face(Bars Through, Bars[] Extra)
    {
        internal double Provided(int zone) => Through.Provided + Extra[zone].Provided;
        internal double BuildUp(int zone, int gap) => Through.D + (Extra[zone].N == 0 ? 0 : gap + Extra[zone].D);
    }
    internal sealed record Zone(string Name, double Start, double End, Station Top, Station Bottom, Station Shear,
        double TorsionL, double TorsionT);
    internal sealed record Trial(Zone[] Zones, Face Top, Face Bottom, int Link, int Legs, int[] Pitch, int Cover, int Gap,
        string Notice, Bars Side, double[] SideLevels)
    {
        internal double ProvidedShear(int i) => Legs * Area(Link) * 1000 / Pitch[i];
        internal int Spaces(int i) => (int)Math.Ceiling((Zones[i].End - Zones[i].Start) / Pitch[i]);
        internal double LinkStep(int i) => (Zones[i].End - Zones[i].Start) / Spaces(i);
    }

    internal static Zone[] Envelopes(BeamInput beam)
    {
        double length = beam.Length;
        if (!double.IsFinite(beam.Width + beam.Depth + length) || beam.Width <= 0 || beam.Depth <= 0 ||
            beam.Width > 100000 || beam.Depth > 100000 || length <= 0 || length > 1e6 || beam.Rows.Length == 0)
            throw new InvalidDataException("Missing stations or invalid beam dimensions.");
        foreach (var s in beam.Rows)
        {
            if (!string.IsNullOrWhiteSpace(s.Error)) throw new InvalidDataException($"ETABS error at {s.X:g} mm. {s.Error}");
            if (!double.IsFinite(s.X + s.Top + s.Bottom + s.Shear + s.TorsionL + s.TorsionT) ||
                s.X < -1e-4 || s.X > length + 1e-4 || s.Top < 0 || s.Bottom < 0 || s.Shear < 0 ||
                s.TorsionL < 0 || s.TorsionT < 0)
                throw new InvalidDataException("Check station distances and steel demands.");
        }
        double[] cuts = [0, length / 4, 3 * length / 4, length];
        string[] labels = ["I end", "Middle", "J end"];
        int Region(Station s) => s.X <= cuts[1] ? 0 : s.X >= cuts[2] ? 2 : 1;
        return Enumerable.Range(0, 3).Select(i =>
        {
            var rows = beam.Rows.Where(s => Region(s) == i).ToArray();
            if (rows.Length == 0) throw new InvalidDataException($"No design stations in {labels[i]}.");
            return new Zone(labels[i], cuts[i], cuts[i+1], rows.MaxBy(s => s.Top)!, rows.MaxBy(s => s.Bottom)!,
                rows.MaxBy(s => s.Shear)!, rows.Max(s => s.TorsionL), rows.Max(s => s.TorsionT));
        }).ToArray();

    }

    internal static Trial Draft(BeamInput beam, Options o) => DraftLine([beam], o)[0];

    internal static Trial[] DraftLine(IReadOnlyList<BeamInput> line, Options o)
    {
        o.Validate();
        if (line.Count == 0) throw new InvalidDataException("Select at least one span.");
        var first = line[0];
        if (line.Any(b => b.Width != first.Width || b.Depth != first.Depth))
            throw new InvalidDataException("A common cage needs equal section dimensions. Use individual trials at changes.");
        var zones = line.SelectMany(b =>
        {
            try { return Envelopes(b); }
            catch (InvalidDataException ex) { throw new InvalidDataException($"{b.Mark} • {ex.Message}", ex); }
        }).ToArray();
        double[] weights = zones.Select(z => z.End - z.Start).ToArray();
        // Effective zone demands: include torsion steel when IncludeTorsion=true (0.5*Al per face, Av/s + 2*At/s for closed hoops)
        // and optionally enforce IS 13920:2016 Cl. 6.2.1 / 6.2.3 ductile beam steel floors.
        double[] topDemand = zones.Select(z => z.Top.Top + (o.IncludeTorsion ? 0.5 * z.TorsionL : 0.0)).ToArray();
        double[] botDemand = zones.Select(z => z.Bottom.Bottom + (o.IncludeTorsion ? 0.5 * z.TorsionL : 0.0)).ToArray();
        double[] shearDemand = zones.Select(z => z.Shear.Shear + (o.IncludeTorsion ? 2.0 * z.TorsionT : 0.0)).ToArray();
        double minThroughFloor = 0.0;
        if (o.EnforceIs13920)
        {
            double dEff = Math.Max(50.0, first.Depth - o.Cover - o.MaxLink - o.MinThrough / 2.0);
            double astMin = 0.24 * Math.Sqrt(o.ConcreteFck) / o.SteelFy * first.Width * dEff; // IS 13920 Cl. 6.2.1
            double astMax = 0.025 * first.Width * dEff; // IS 13920 Cl. 6.2.2 (2.5% max tension steel)
            for (int span = 0; span < line.Count; span++)
            {
                int s0 = span * 3;
                double maxTopEnd = Math.Max(topDemand[s0], topDemand[s0 + 2]);
                // Cl. 6.2.3(a): bottom steel at joint face >= 50% of top steel at that joint
                botDemand[s0] = Math.Max(botDemand[s0], 0.50 * topDemand[s0]);
                botDemand[s0 + 2] = Math.Max(botDemand[s0 + 2], 0.50 * topDemand[s0 + 2]);
                // Cl. 6.2.3(b): continuous top & bottom steel >= 25% of max end top steel (and >= astMin)
                double contFloor = Math.Max(astMin, 0.25 * maxTopEnd);
                minThroughFloor = Math.Max(minThroughFloor, contFloor);
                for (int r = 0; r < 3; r++)
                {
                    topDemand[s0 + r] = Math.Max(topDemand[s0 + r], contFloor);
                    botDemand[s0 + r] = Math.Max(botDemand[s0 + r], contFloor);
                    if (topDemand[s0 + r] > astMax || botDemand[s0 + r] > astMax)
                        throw new InvalidDataException($"IS 13920 Cl. 6.2.2 max steel ratio (2.5% = {astMax:F0} mm²) exceeded.");
                }
            }
        }
        bool anyTorsion = zones.Any(z => z.TorsionL > 0 || z.TorsionT > 0);
        int effEndPitchCap = o.EndPitch;
        int effMidPitchCap = o.MiddlePitch;
        int effMinLink = o.MinLink;
        if (o.EnforceIs13920)
        {
            double dEff = Math.Max(50.0, first.Depth - o.Cover - o.MaxLink - o.MinThrough / 2.0);
            // IS 13920:2016 Cl. 6.3.5: end confining zone (2d) pitch <= min(d/4, 8*db_min, 100); midspan <= d/2
            int cl635End = (int)Math.Floor(Math.Min(Math.Min(dEff / 4.0, 8.0 * o.MinThrough), 100.0));
            int cl635Mid = (int)Math.Floor(dEff / 2.0);
            effEndPitchCap = Math.Min(effEndPitchCap, Math.Max(75, cl635End));
            effMidPitchCap = Math.Min(effMidPitchCap, Math.Max(75, cl635Mid));
            effMinLink = Math.Max(effMinLink, MinBeamStirrupDia(o.MaxThrough));
        }
        foreach (int link in Diameters.Where(d => d >= effMinLink && d <= o.MaxLink))
        {
            int[] pitch = zones.Select((z, i) => Pitches.LastOrDefault(p => p <= (i % 3 == 1 ? effMidPitchCap : effEndPitchCap)
                && Area(link) * o.Legs * 1000 / p >= shearDemand[i])).ToArray();
            if (pitch.Contains(0)) continue;
            double inner = first.Width - 2 * (o.Cover + link);
            if (inner <= (o.Legs - 2) * link) continue;
            var tops = Faces(topDemand, weights, inner, o, minThroughFloor).ToArray();
            var bottoms = Faces(botDemand, weights, inner, o, minThroughFloor).ToArray();
            foreach (var top in tops)
            foreach (var bottom in bottoms)
            {
                int inset = o.Cover + link;
                double topDepth = inset + Enumerable.Range(0, zones.Length).Max(i => top.BuildUp(i, o.Vertical));
                double bottomDepth = inset + Enumerable.Range(0, zones.Length).Max(i => bottom.BuildUp(i, o.Vertical));
                double web = first.Depth - topDepth - bottomDepth;
                if (web < o.Vertical) continue;
                int sideCount = o.SideCount;
                if (o.EnforceIs13920 && (first.Depth > 750 || (anyTorsion && first.Depth > 450)))
                {
                    // IS 456 Cl. 26.5.1.3: 0.1% of web area split equally on both faces (0.05% per face), pitch <= 300 mm
                    double reqPerFace = 0.0005 * first.Width * first.Depth;
                    sideCount = Math.Max(sideCount, (int)Math.Ceiling(reqPerFace / Area(o.SideDiameter)));
                    sideCount = Math.Max(sideCount, (int)Math.Ceiling((web + o.SideDiameter) / 300.0) - 1);
                }
                if (o.SidePitch > 0)
                    sideCount = Math.Max(sideCount, (int)Math.Ceiling((web + o.SideDiameter) / o.SidePitch) - 1);
                if (sideCount > 60 || sideCount > 0 && (inner < 2 * o.SideDiameter + o.Horizontal ||
                    web < sideCount * o.SideDiameter + (sideCount + 1) * o.Vertical)) continue;
                // Equal spacing between the inside edges of the two occupied layers.
                double clear = (web - sideCount * o.SideDiameter) / (sideCount + 1);
                var levels = Enumerable.Range(0, sideCount)
                    .Select(k => bottomDepth + clear + o.SideDiameter / 2d + k * (o.SideDiameter + clear)).ToArray();
                Trial Span(int k)
                {
                    int start = k * 3, end = start + 3;
                    var local = zones[start..end];
                    var notes = line[k].Rows.Select(s => s.Warning).Where(w => !string.IsNullOrWhiteSpace(w)).Distinct().ToList();
                    if (local.Any(z => z.TorsionL > 0 || z.TorsionT > 0))
                        notes.Insert(0, o.IncludeTorsion
                            ? "Includes torsion longitudinal (0.5·Al/face) & transverse (Av/s + 2·At/s) steel."
                            : "Torsion steel required and excluded by user option.");
                    if (o.EnforceIs13920)
                    {
                        int maxDia = Math.Max(top.Through.D, bottom.Through.D);
                        double ld = DevelopmentLengthMm(maxDia, o.ConcreteFck, o.SteelFy);
                        notes.Add($"IS 13920 Cl. 6.2/6.3.5 enforced (Ld={ld:F0} mm for T{maxDia}).");
                    }
                    if (pitch[start] < o.EndPitch || pitch[start + 1] < o.MiddlePitch || pitch[start + 2] < o.EndPitch)
                        notes.Add("Link pitch tightened.");
                    Face Slice(Face face) => new(face.Through, face.Extra[start..end]);
                    return new(local, Slice(top), Slice(bottom), link, o.Legs, pitch[start..end], o.Cover, o.Vertical,
                        string.Join(" ", notes.Append("Review anchorage, curtailment, spacing and side steel.")),
                        new(sideCount, o.SideDiameter), levels);
                }
                return Enumerable.Range(0, line.Count).Select(Span).ToArray();
            }
        }
        throw new InvalidDataException("No trial fits the selected bar and link ranges, pitch or available section.");
    }

    private static IEnumerable<Face> Faces(double[] demand, double[] weights, double inner, Options o, double minThroughFloor = 0)
    {
        // One through layer and one optional extra layer per face. Compare quarter / half / quarter quantities.
        bool Fits(int n, int d) => n <= o.LayerLimit && n * d + (n - 1) * o.Horizontal <= inner;
        var choices = new List<Face>();
        double minimum = Math.Max(minThroughFloor, demand.Chunk(3).Max(span => span.Min()));
        foreach (int d in Diameters.Where(d => d >= o.MinThrough && d <= o.MaxThrough))
        for (int n = 2; Fits(n, d); n++)
        {
            var through = new Bars(n, d);
            if (through.Provided < minimum) continue;
            var extras = new Bars[demand.Length];
            int i = 0;
            for (; i < demand.Length; i++)
            {
                double shortage = demand[i] - through.Provided;
                if (shortage <= 0) { extras[i] = new(0, 0); continue; }
                var extra = Diameters.Where(x => x >= o.MinExtra && x <= o.MaxExtra)
                    .Select(x => new Bars((int)Math.Min(o.LayerLimit + 1, Math.Ceiling(shortage / Area(x))), x))
                    .Where(b => Fits(b.N, b.D) && b.Provided >= shortage).MinBy(b => b.Provided);
                if (extra == null) break;
                extras[i] = extra;
            }
            if (i == demand.Length) choices.Add(new(through, extras));
        }
        return choices.OrderBy(f => Enumerable.Range(0, weights.Length).Sum(i => weights[i] * f.Provided(i)));
    }

    internal readonly record struct BarPoint(double X, double Y, int D);
    internal sealed record Cage(BarPoint[] Points, (int A, int B)[] CrossTies, double ClearX, double ClearY, double MainArea,
        double CoreB, double CoreD, double[] Levels, double EndSpacing, double MidSpacing)
    {
        internal int Bars => Points.Length;
        internal int Ties => CrossTies.Length;
        internal string Notation => string.Join(" + ", Points.GroupBy(p => p.D).Select(g => $"{g.Count()}T{g.Key}"));
    }

    internal static Cage Layout(double b, double d, int nx, int ny, int main, int cover, int link, int height,
        int end, int pitch, int middle, bool full, int roundBars = 0, string? individual = null)
    {
        bool circle = roundBars != 0;
        if (circle) d = b;
        if (!double.IsFinite(b + d) || b <= 0 || d <= 0 || b > 100000 || d > 100000 ||
            (circle ? roundBars is < 3 or > 400 : nx is < 2 or > 100 || ny is < 2 or > 100) ||
            main is < 1 or > 100 || link is < 1 or > 100 || cover is < 0 or > 5000 ||
            height is < 1 or > 100000 || pitch <= 0 || pitch > height ||
            (!full && (end <= 0 || end > height / 2 || middle <= 0 || middle > height)))
            throw new InvalidDataException("Check cage dimensions, counts, clear cover, end zones and maximum pitches.");
        int count = circle ? roundBars : 2 * (nx + ny - 2);
        int[] diameters = Enumerable.Repeat(main, count).ToArray();
        if (!string.IsNullOrWhiteSpace(individual))
        {
            string[] parts = individual.Split(',');
            if (parts.Length != count) throw new InvalidDataException($"Enter exactly {count} comma-separated diameters or leave the list blank.");
            for (int i = 0; i < count; i++)
                if (!int.TryParse(parts[i], out diameters[i]) || !Diameters.Contains(diameters[i]))
                    throw new InvalidDataException($"Check bar {i + 1}. Use 8, 10, 12, 16, 20 or 25 mm.");
        }
        int inset = cover + link;
        if (Math.Min(b, d) <= 2 * inset + diameters.Max())
            throw new InvalidDataException("The specified cover and hoop leave insufficient space for the main bars.");
        var bars = new BarPoint[count];
        var ties = new List<(int, int)>();
        double dx = double.PositiveInfinity, dy = double.PositiveInfinity;
        double Radius(int i) => diameters[i % count] / 2d;
        if (circle)
        {
            for (int i = 0; i < count; i++)
            {
                var (sx, cy) = Math.SinCos(2 * Math.PI * i / count);
                double radius = b / 2 - inset - Radius(i);
                bars[i] = new(b / 2 + radius * sx, b / 2 - radius * cy, diameters[i]);
            }
        }
        else
        {
            // Clockwise from the top left. Each face owns its starting corner only.
            void FaceBars(int start, int intervals, double side, Func<double, double, int, BarPoint> place)
            {
                double first = inset + Radius(start), last = side - inset - Radius(start + intervals);
                if (last <= first) throw new InvalidDataException("Corner bars overlap.");
                for (int i = 0; i < intervals; i++)
                {
                    int index = start + i;
                    bars[index] = place(first + (last - first) * i / intervals, inset + Radius(index), diameters[index]);
                }
            }
            int x = nx - 1, y = ny - 1;
            FaceBars(0, x, b, (a, v, dia) => new(a, v, dia));
            FaceBars(x, y, d, (a, v, dia) => new(b - v, a, dia));
            FaceBars(x + y, x, b, (a, v, dia) => new(b - a, d - v, dia));
            FaceBars(2 * x + y, y, d, (a, v, dia) => new(v, d - a, dia));
            for (int i = 1; i < x; i++) ties.Add((i, 2 * x + y - i));
            for (int i = 1; i < y; i++) ties.Add((x + i, count - i));
        }
        for (int i = 0; i < count; i++)
        for (int j = i + 1; j < count; j++)
        {
            double x = bars[j].X - bars[i].X, y = bars[j].Y - bars[i].Y;
            double clear = Math.Sqrt(x * x + y * y) - Radius(i) - Radius(j);
            if (clear <= 1e-8) throw new InvalidDataException($"Bars {i + 1} and {j + 1} touch or overlap.");
            if (circle) dx = dy = Math.Min(dx, clear);
            else if (j == i + 1 || i == 0 && j == count - 1)
            {
                if (Math.Abs(x) > Math.Abs(y)) dx = Math.Min(dx, clear);
                else dy = Math.Min(dy, clear);
            }
        }
        var levels = new List<double> { 0 };
        double Fill(int from, int to, int max)
        {
            if (from == to) return 0;
            int n = (int)Math.Ceiling((to - from) / (double)max);
            double step = (to - from) / (double)n;
            for (int i = 1; i <= n; i++) levels.Add(i == n ? to : from + i * step);
            return step;
        }
        double e = Fill(0, full ? height : end, pitch);
        double m = full ? 0 : Fill(end, height - end, middle);
        if (!full) Fill(height - end, height, pitch);
        return new(bars, ties.ToArray(), dx, dy, diameters.Sum(Area), b - 2 * cover, d - 2 * cover,
            levels.ToArray(), e, m);
    }

    // Uncracked, gross rectangular axial + uniaxial bending comparison. Compression positive at input.
    internal static (double Max, double Min) EdgeStress(double thickness, double length, double compressionKN, double momentKNm)
    {
        if (!double.IsFinite(thickness + length + compressionKN + momentKNm) || thickness <= 0 || length <= 0)
            throw new InvalidDataException("Check rectangular dimensions and simultaneous forces.");
        double axial = compressionKN * 1000 / (thickness * length);
        double bending = Math.Abs(momentKNm) * 1e6 * 6 / (thickness * length * length);
        if (!double.IsFinite(Math.Abs(axial) + bending)) throw new InvalidDataException("Stress out of range.");
        return (axial + bending, axial - bending);
    }

    // IS 13920:2016 Cl. 10.4.1 special boundary element trigger:
    //   • Initial trigger: extreme fiber compression > 0.20 * fck
    //   • Upward continuation (when boundaryElementBelow = true): continues until stress drops below 0.15 * fck
    internal static (bool Required, double TriggerMPa, string Verdict) EvaluateWallBoundary(
        double maxEdgeStressMPa, double fckMPa, bool boundaryElementBelow = false)
    {
        if (!double.IsFinite(maxEdgeStressMPa) || !double.IsFinite(fckMPa) || fckMPa <= 0)
            throw new InvalidDataException("Check edge stress and positive fck.");
        double coeff = boundaryElementBelow ? 0.15 : 0.20;
        double trigger = coeff * fckMPa;
        bool required = maxEdgeStressMPa >= trigger - 1e-9;
        string basis = boundaryElementBelow ? "0.15·fck continuation" : "0.20·fck";
        string verdict = required
            ? $"IS 13920 Cl. 10.4.1: BOUNDARY ELEMENT REQUIRED ({maxEdgeStressMPa:F2} >= {basis} = {trigger:F2} MPa)"
            : $"IS 13920 Cl. 10.4.1: Boundary element not triggered ({maxEdgeStressMPa:F2} < {basis} = {trigger:F2} MPa)";
        return (required, trigger, verdict);
    }

    // IS 13920:2016 Cl. 7.6.1(c) & Cl. 7.4.2(c) rectangular column special confining reinforcement check:
    //   Single hoop/tie bar cross-sectional area Ash >= max(0.18 * (Ag/Ak - 1), 0.05) * s * h * (fck / fy_tie)
    //   where h = longer outer-to-outer link panel dimension <= 300 mm.
    internal sealed record ColumnConfinementCheck(
        double RequiredAshOverS_Mm2PerMm,
        double ProvidedAshOverS_Mm2PerMm,
        double MaxAllowedPitchMm,
        bool ConfinementOk,
        bool PitchOk,
        string Summary);

    internal static ColumnConfinementCheck EvaluateColumnConfinement(
        double bMm, double dMm, double hoopCoverMm, double fckMPa, double fyTieMPa,
        int linkDiaMm, int legs, double hoopPitchMm, int mainBarDiaMm, double? unsupportedHoopMm = null)
    {
        if (bMm <= 2 * hoopCoverMm || dMm <= 2 * hoopCoverMm || fckMPa <= 0 || fyTieMPa <= 0 ||
            linkDiaMm <= 0 || legs < 2 || hoopPitchMm <= 0 || mainBarDiaMm <= 0)
            throw new InvalidDataException("Check column dimensions, hoop cover, material grades and tie parameters.");
        double ag = bMm * dMm;
        double coreB = bMm - 2 * hoopCoverMm;
        double coreD = dMm - 2 * hoopCoverMm;
        double ak = coreB * coreD;
        // Max outer-to-outer panel dimension h between restrained legs (<= 300 mm required by Cl. 7.4.2(c))
        double h = unsupportedHoopMm ?? (Math.Max(coreB, coreD) / Math.Max(1, legs - 1));
        double coeff = Math.Max(0.18 * Math.Max(0.0, ag / ak - 1.0), 0.05);
        double reqAshOverS = coeff * h * (fckMPa / fyTieMPa);
        // IS 13920 Cl. 7.6.1(c): Ash is the cross-sectional area of ONE confining bar leg (not legs * Ab)!
        double provAshOverS = Area(linkDiaMm) / hoopPitchMm;
        double maxPitch = Math.Min(Math.Min(bMm, dMm) / 4.0, Math.Min(6.0 * mainBarDiaMm, 100.0));
        bool legGapOk = h <= 300.0001;
        bool confOk = legGapOk && provAshOverS >= reqAshOverS - 1e-9;
        bool pitchOk = hoopPitchMm <= maxPitch + 1e-9;
        string summary = $"IS 13920 Cl. 7.6.1(c): single-leg Ash/s prov={provAshOverS:F3} vs req={reqAshOverS:F3} mm²/mm (h={h:F0} mm {(legGapOk ? "<=300" : ">300 FAIL")}, {(confOk ? "OK" : "FAIL")}); " +
                         $"s={hoopPitchMm:F0} vs max {maxPitch:F0} mm ({(pitchOk ? "OK" : "FAIL")}).";
        return new(reqAshOverS, provAshOverS, maxPitch, confOk, pitchOk, summary);
    }
}
