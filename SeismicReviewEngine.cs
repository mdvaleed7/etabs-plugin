using System.Data;

namespace CSiNET8PluginExample1;

// Read-only comparison workflow. Indian project conventions (IS 1893-1:2016,
// IS 16700) are benchmarks, not a determination of the governing edition or amendments.
// SI input fixtures and expected values are in SeismicReviewChecks.
internal static class SeismicReviewEngine
{
    internal static DataTable Sheet(string title, params string[] columns)
    {
        var table = new DataTable(title);
        foreach (string name in columns) table.Columns.Add(name, typeof(object));
        return table;
    }

    internal sealed record Mode(int Number, double Period, double X, double Y, double R, double SumX, double SumY)
    {
        internal string Axis => X + Y + R <= 1e-12 ? "Other" : R > Math.Max(X, Y) ? "RZ" : X >= Y ? "X" : "Y";
        internal double? Rotation => Axis == "Other" ? null : 100 * R / (X + Y + R);
    }

    internal static Mode[] Modes(DataTable source, string selected)
    {
        var modes = source.AsEnumerable().Where(r => AnalysisTables.Required(r, "Case") == selected)
            .Select(r =>
            {
                double Value(string key) => AnalysisTables.Value(r, key);
                double Fraction(string key) => Value(key) is >= 0 and <= 1.0001 ? Value(key) :
                    throw new InvalidDataException($"Expected a fraction for {key}.");
                double n = Value("Mode");
                if (n < 1 || n != Math.Truncate(n) || Value("Period") <= 0)
                    throw new InvalidDataException("Invalid modal number or period.");
                return new Mode(checked((int)n), Value("Period"), Fraction("UX"), Fraction("UY"),
                    Fraction("RZ"), Fraction("SumUX"), Fraction("SumUY"));
            }).OrderBy(m => m.Number).ToArray();
        if (modes.Length == 0 || modes.Where((m, i) => m.Number != i + 1).Any())
            throw new InvalidDataException("Choose one complete case with consecutive modes starting at 1.");
        return modes;
    }

    internal static (DataTable Summary, DataTable Details) Modal(Mode[] modes, string zone, double height, double rotation)
    {
        var summary = Sheet($"Modal review • zone {zone} • H {height:G6} m", "Quantity", "Value", "Reference", "Review");
        var rows = Sheet("Participating mass", "Mode", "Period (s)", "Frequency (Hz)", "Dominant",
            "UX (%)", "UY (%)", "RZ (%)", "Cumulative X (%)", "Cumulative Y (%)", "Rotation share (%)");
        void Compare(string key, double? n, double limit, bool lower = true)
        {
            bool outside = lower ? n < limit - 1e-9 : n > limit + 1e-9;
            summary.Rows.Add(key, n, $"{(lower ? "≥" : "≤")} {limit:G6}", !n.HasValue ? "Unavailable" :
                outside ? "Outside reference" : "Within reference");
        }
        foreach (var m in modes)
        {
            rows.Rows.Add(m.Number, m.Period, 1 / m.Period, m.Axis, 100 * m.X, 100 * m.Y, 100 * m.R,
                100 * m.SumX, 100 * m.SumY, m.Rotation);
            if (m.Number <= 2) Compare($"Mode {m.Number} rotation share (%)", m.Rotation, rotation, false);
        }
        foreach (string axis in new[] { "X", "Y" })
        {
            var firstOverall = modes.Take(3).ToArray();
            Compare($"{axis} participation in first 3 overall modes (legacy IS 1893:2016 Table 6(vii); global axes screen only) (%)",
                firstOverall.Length != 3 ? null : 100 * firstOverall.Sum(m => axis == "X" ? m.X : m.Y), 65);
            var first = modes.Where(m => m.Axis == axis).Take(3).ToArray();
            summary.Rows.Add($"{axis} participation in {first.Length} of first 3 axis-dominant modes (%)",
                first.Length == 0 ? null : 100 * first.Sum(m => axis == "X" ? m.X : m.Y), "Informational only", "Not the first-three-overall-modes criterion");
            var cumulative = modes.Select(m => axis == "X" ? m.SumX : m.SumY).ToArray();
            double sum = modes.Sum(m => axis == "X" ? m.X : m.Y);
            Compare($"{axis} final cumulative mass (%)", 100 * cumulative[^1], 90);
            if (Math.Abs(sum - cumulative[^1]) > .001 || cumulative.Zip(cumulative.Skip(1)).Any(pair => pair.First > pair.Second + .0001))
                summary.Rows.Add($"{axis} summed individual mass (%)", 100 * sum, "Compare cumulative",
                    "Inconsistent data or precision. Verify full case.");
        }
        var (x, y, torsion) = Fundamental(modes);
        double? separation=x.HasValue&&y.HasValue?100*Math.Abs(x.Value-y.Value)/Math.Max(x.Value,y.Value):null;
        if(zone is "IV" or "V") Compare($"Period separation (%) • zone {zone} (legacy reference, principal axes to review)",separation,10);
        else summary.Rows.Add($"Period separation (%) • zone {zone}",separation,"Informational only","Legacy 10% reference applies to IV/V; adopted edition and principal axes to review.");
        if (height > 50)
        {
            Compare("Torsional modes among first two", modes.Length < 2 ? null : modes.Take(2).Count(m => m.Axis == "RZ"), 0, false);
            Compare("Longer fundamental period (s)", x.HasValue && y.HasValue ? Math.Max(x.Value, y.Value) : null, 8, false);
        }
        Compare("Torsional / shorter fundamental period", x.HasValue && y.HasValue ?
            torsion / Math.Min(x.Value, y.Value) : null, .9, false);
        return (summary, rows);
    }

    internal static (double? X, double? Y, double? R) Fundamental(Mode[] modes) =>
        (modes.FirstOrDefault(m => m.Axis == "X")?.Period, modes.FirstOrDefault(m => m.Axis == "Y")?.Period,
         modes.Where(m => m.Axis == "RZ").MaxBy(m => m.Period)?.Period);

    internal sealed record Wall(string Name, double Dx, double Dy, double Thickness, double StartX = 0, double StartY = 0)
    {
        internal double Length => double.Hypot(Dx, Dy);
        internal double Area(bool x) => Thickness * Math.Pow(x ? Dx : Dy, 2) / Length;
        internal bool Include(double ratio) => Thickness >= .15 - 1e-9 && Length >= Thickness * ratio - 1e-9;
        internal double Effective(double h, bool x) => Include(4) ? Area(x) * (.2 + Math.Pow(Math.Min(Length / h, .9), 2)) : 0;
    }

    internal static (DataTable Summary, DataTable Detail) Density(Wall[] walls, double floorArea, double ratio,
        double target, string zone)
    {
        if (!double.IsFinite(floorArea) || floorArea <= 0)
            throw new InvalidDataException("A positive net floor area is required. Enter the area in m².");
        if(walls.Any(w=>!double.IsFinite(w.Length)||w.Length<=0||!double.IsFinite(w.Thickness)||w.Thickness<=0))
            throw new InvalidDataException("Invalid wall length or thickness.");
        var detail = Sheet("Wall panel projections", "Wall", "Length (m)", "Thickness (m)", "L/t",
            "Included", "X area (m²)", "Y area (m²)", "X1 (m)", "Y1 (m)", "X2 (m)", "Y2 (m)","Owned footprint (m²)");
        var included=walls.Select((w,i)=>(w,i)).Where(v=>v.w.Include(ratio)).ToArray();
        var owned=WallDensityGeometry.OwnedAreas(included.Select(v=>v.w).ToArray());
        var share=included.Select((v,i)=>(v.i,Area:owned[i])).ToDictionary(v=>v.i,v=>v.Area);
        double xTotal=0,yTotal=0;
        for(int i=0;i<walls.Length;i++)
        {
            var w=walls[i];double area=share.GetValueOrDefault(i),fraction=area/(w.Length*w.Thickness);
            double x=w.Area(true)*fraction,y=w.Area(false)*fraction;xTotal+=x;yTotal+=y;
            detail.Rows.Add(w.Name, w.Length, w.Thickness, w.Length / w.Thickness,
                w.Include(ratio), x,y, w.StartX, w.StartY, w.StartX + w.Dx, w.StartY + w.Dy,area);
        }
        var summary = Sheet($"Wall density • zone {zone}", "Axis", "Included area (m²)", "Floor area (m²)",
            "Density (%)", "Reference (%)", "Area to reference (m²)");
        foreach (bool x in new[] { true, false })
        {
            double area = x?xTotal:yTotal;
            summary.Rows.Add(x ? "X" : "Y", area, floorArea, 100 * area / floorArea,
                zone == "II" ? null : target, zone == "II" ? null : Math.Max(0, target * floorArea / 100 - area));
        }
        return (summary, detail);
    }

    internal static DataTable WallPeriods(Wall[] walls, double height)
    {
        var data = Sheet("Effective wall area", "Wall", "Length (m)", "Thickness (m)", "L / H", "Included",
            "Effective X (m²)", "Effective Y (m²)");
        foreach (var w in walls)
            data.Rows.Add(w.Name, w.Length, w.Thickness, w.Length / height, w.Include(4),
                w.Effective(height, true), w.Effective(height, false));
        return data;
    }

    internal static DataTable Periods(double height, double dx, double dy, int systemX, int systemY,
        Wall[] walls, Mode[] modes)
    {
        if (!double.IsFinite(height) || height <= 0) throw new InvalidDataException("Check height above base.");
        var data = Sheet($"Periods • H {height:G6} m", "Axis", "Basis", "Dimension (m)", "Effective wall area (m²)",
            "General (s)", "Peak mass mode", "Modal (s)", "Upper reference (s)", "Comparison period (s)");
        foreach (bool x in new[] { true, false })
        {
            int system = x ? systemX : systemY;
            double length = x ? dx : dy;
            if (!double.IsFinite(length) || length <= 0) throw new InvalidDataException("Check plan dimensions in m.");
            double general = .09 * height / Math.Sqrt(length);
            double effective = walls.Sum(w => w.Effective(height, x));
            var mode = modes.Where(m => (x ? m.X : m.Y) > 0).MaxBy(m => x ? m.X : m.Y);
            double? cap = null;
            double? period;
            string basis;
            if (height > 50)
            {
                cap = system == 0 ? .0644 * Math.Pow(height, .9) : .0672 * Math.Pow(height, .75);
                basis = mode is null ? "Modal result required" : system == 0 ? "Tall RC frame" : "Tall other";
                period = mode is null ? null : Math.Min(mode.Period, cap.Value);
            }
            else
            {
                double power = Math.Pow(height, .75);
                (basis, period) = system switch
                {
                    0 => ("Bare RC", .075 * power),
                    1 => ("Composite", .08 * power),
                    2 => ("Steel", .085 * power),
                    3 when effective > 0 => ("Walls with lower bound", Math.Max(general, .075 * power / Math.Sqrt(effective))),
                    3 => ("General • no qualifying walls", general),
                    4 => ("General", general),
                    _ => throw new InvalidDataException("Unknown structural system.")
                };
            }
            data.Rows.Add(x ? "X" : "Y", basis, length, effective, general, mode?.Number, mode?.Period, cap, period);
        }
        return data;
    }

    internal static (double First, double Second, double Absolute) Eccentricity(double signed, double width)
    {
        if (width <= 0 || !double.IsFinite(width) || !double.IsFinite(signed))
            throw new InvalidDataException("Check signed centre offset and transverse extent.");
        double accidental = Math.CopySign(.05 * width, signed == 0 ? 1 : signed);
        double a = 1.5 * signed + accidental, b = signed - accidental;
        if (!double.IsFinite(a) || !double.IsFinite(b)) throw new InvalidDataException("Eccentricity exceeds numerical range.");
        return (a, b, Math.Max(Math.Abs(a), Math.Abs(b)));
    }

    internal sealed record Motion(string Name, double X, double Y, double U);

    internal const int ModePeakPercent = 12, ModeMaxPercent = 30, ModePreviewSeconds = 3;

    // All joints share one phase. Playback time and display amplitude are independent of model units.
    internal static double ModePreviewFactor(double seconds, double percent)
    {
        if (!double.IsFinite(seconds) || seconds < 0 || !double.IsFinite(percent) || percent < 0 || percent > ModeMaxPercent)
            throw new ArgumentException("Check mode preview time and amplitude.");
        return Math.Cos(Math.Tau * (seconds % ModePreviewSeconds) / ModePreviewSeconds) * percent / ModePeakPercent;
    }

    // ETABS returns local joint ordinates, with local axes as rows of the transform matrix.
    internal static (double X, double Y) GlobalMode(double[] axes, double u1, double u2, double u3)
    {
        if (axes.Length != 9 || axes.Any(v => !double.IsFinite(v)) ||
            !double.IsFinite(u1) || !double.IsFinite(u2) || !double.IsFinite(u3))
            throw new InvalidDataException("Incomplete modal vector or point axes.");
        for (int i = 0; i < 3; i++)
        for (int j = i; j < 3; j++)
        {
            double dot = axes[i] * axes[j] + axes[i + 3] * axes[j + 3] + axes[i + 6] * axes[j + 6];
            if (Math.Abs(dot - (i == j ? 1 : 0)) > 1e-6)
                throw new InvalidDataException("Invalid local point axes.");
        }
        return (axes[0] * u1 + axes[3] * u2 + axes[6] * u3, axes[1] * u1 + axes[4] * u2 + axes[7] * u3);
    }

    internal static (double Width, double Depth) Extents(IEnumerable<(double X, double Y)> points)
    {
        var values = points.ToArray();
        if (values.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y)))
            throw new InvalidDataException("Non-finite point coordinate.");
        return values.Length < 2 ? (0, 0) :
            (values.Max(p => p.X) - values.Min(p => p.X), values.Max(p => p.Y) - values.Min(p => p.Y));
    }

    internal static (Motion? A, Motion? B, string Method) Edges(Motion[] joints, bool x, bool pair)
    {
        if (joints.Length < 2) return (null, null, "Insufficient joints");
        double Along(Motion p) => x ? p.X : p.Y;
        double Cross(Motion p) => x ? p.Y : p.X;
        if (pair)
        {
            var ordered = joints.OrderBy(Along).ToArray();
            double tolerance = Math.Max(.5, .02 * (Along(ordered[^1]) - Along(ordered[0])));
            var sections = new List<(Motion A, Motion B, double Width)>();
            for (int i = 0; i < ordered.Length;)
            {
                Motion a = ordered[i], b = a;
                double start = Along(a);
                while (i < ordered.Length && Along(ordered[i]) - start <= tolerance)
                {
                    var p = ordered[i++];
                    if (Cross(p) < Cross(a)) a = p;
                    if (Cross(p) > Cross(b)) b = p;
                }
                sections.Add((a, b, Cross(b) - Cross(a)));
            }
            double min = Math.Max(1e-6, sections.Max(s => s.Width) / 4);
            var best = sections.Where(s => s.Width >= min &&
                    Math.Max(Math.Abs(s.A.U), Math.Abs(s.B.U)) >= 1e-5 &&
                    Math.Min(Math.Abs(s.A.U), Math.Abs(s.B.U)) > 1e-12)
                .OrderByDescending(s => Math.Max(Math.Abs(s.A.U / s.B.U), Math.Abs(s.B.U / s.A.U))).FirstOrDefault();
            if (best.A != null) return (best.A, best.B, "Matched section");
        }
        double low = joints.Min(Cross), high = joints.Max(Cross);
        if (high - low < 1e-6) return (null, null, "No transverse width");
        double strip = Math.Min(.49 * (high - low), Math.Max(.3, .1 * (high - low)));
        return (joints.Where(j => Cross(j) <= low + strip).MaxBy(j => Math.Abs(j.U)),
                joints.Where(j => Cross(j) >= high - strip).MaxBy(j => Math.Abs(j.U)), "Opposite strips");
    }

    internal static DataTable Torsion(IEnumerable<(string Story, string Step, Motion[] Values)> groups,
        Mode[] modes, bool x, bool pair, double threshold)
    {
        var table = Sheet($"Torsional response • max/min reference {threshold:G5}", "Storey", "Step", "Method",
            "Joint A", "Joint B", "A (mm)", "B (mm)", "Max / min", "Max / average",
            "Tx (s)", "Ty (s)", "Tθ (s)", "Comparison");
        var (tx, ty, tr) = Fundamental(modes);
        foreach (var group in groups)
        {
            var (a, b, method) = Edges(group.Values, x, pair);
            double first = Math.Abs(a?.U ?? 0), second = Math.Abs(b?.U ?? 0);
            double max = Math.Max(first, second), min = Math.Min(first, second);
            double? ratio = max >= 1e-5 && min > 1e-12 ? max / min : null;
            double? average = max >= 1e-5 ? 2 * max / (max + min) : null;
            bool periodIrreg = tx.HasValue && ty.HasValue && tr.HasValue && tr > tx && tr > ty;
            string note = ratio is null
                ? (periodIrreg ? "Torsional period exceeds Tx & Ty (IS 1893 Table 5); edge ratio unavailable" : "Insufficient movement or zero edge")
                : ratio > threshold
                    ? (tx is null || ty is null || tr is null
                        ? "Ratio above reference, modal data missing"
                        : periodIrreg ? "Both indicators present" : "Ratio above reference only")
                    : (periodIrreg
                        ? "Torsional period exceeds both translational periods (IS 1893 Table 5)"
                        : "Ratio within reference");
            table.Rows.Add(group.Story, group.Step, method, a?.Name, b?.Name, 1000 * a?.U,
                1000 * b?.U, ratio, average, tx, ty, tr, note);
        }
        return table;
    }

    internal static DataTable Drifts((string Name, double Elevation)[] levels,
        IEnumerable<(string Story, string Step, Motion[] Values)> groups, double driftDivisor, double movementDivisor,
        bool concurrent = false)
    {
        if(!double.IsFinite(driftDivisor)||!double.IsFinite(movementDivisor)||driftDivisor<=0||movementDivisor<=0)
            throw new InvalidDataException("Use positive finite movement reference divisors.");
        var table = Sheet($"Movement • references 1/{driftDivisor:G6}, 1/{movementDivisor:G6}",
            "Storey", "Step", "Interval (m)", "Pairs", "Basis", "Peak |u| (mm)", "|u| / H",
            "Peak Δ|u| (mm)", "Δ|u| / h", "Peak |Δu| (mm)", "|Δu| / h", "Review",
            "Governing upper joint", "Governing lower joint", "Signed Δu (mm)", "Upper joints", "Matched joints");
        foreach (var step in groups.GroupBy(g => g.Step))
        {
            var byStory = step.ToDictionary(g => g.Story, g => g.Values);
            for (int i = 1; i < levels.Length; i++)
            {
                var (level, z) = levels[i];
                double h = z - levels[i - 1].Elevation, height = z - levels[0].Elevation;
                if (h <= 0 || height <= 0) throw new InvalidDataException("Levels must increase from the base.");
                if (!byStory.TryGetValue(level, out var upper))
                {
                    table.Rows.Add(level, step.Key, h, 0, "Upper level absent");
                    continue;
                }
                if(upper.Length==0){table.Rows.Add(level,step.Key,h,0,"Upper joints absent");continue;}
                double movement = upper.Max(j => Math.Abs(j.U));
                var lower = byStory.GetValueOrDefault(levels[i - 1].Name, []);
                // ponytail: 1 micrometre XY tolerance; use a project tolerance only with reviewed geometry.
                const double tolerance=1e-6;
                static (double,double) Cell(Motion j)=>(Math.Floor(j.X/tolerance),Math.Floor(j.Y/tolerance));
                static Dictionary<(double,double),Motion[]> Index(Motion[] items)=>items.GroupBy(Cell).ToDictionary(g=>g.Key,g=>g.ToArray());
                static Motion[] Matches(Dictionary<(double,double),Motion[]> index,Motion j)
                {
                    var (x,y)=Cell(j);var found=new List<Motion>();
                    for(int a=-1;a<=1;a++)for(int b=-1;b<=1;b++)
                        if(index.TryGetValue((x+a,y+b),out var candidates))
                            found.AddRange(candidates.Where(k=>double.Hypot(j.X-k.X,j.Y-k.Y)<=tolerance));
                    return found.ToArray();
                }
                if(upper.Concat(lower).Any(j=>!double.IsFinite(j.X)||!double.IsFinite(j.Y)||!double.IsFinite(j.U)))
                    throw new InvalidDataException("Nonfinite joint displacement or coordinate.");
                var below=Index(lower);var above=Index(upper);
                double? signed = null, magnitude = null, signedWitness=null;
                string? upperId=null,lowerId=null;
                int matched = 0;
                foreach (var j in concurrent?upper:[])
                {
                    var matches=Matches(below,j);
                    if(matches.Length!=1||Matches(above,j).Length!=1)continue;
                    var k=matches[0];
                    matched++;
                    double delta=j.U-k.U;
                    if(!signed.HasValue||Math.Abs(delta)>signed)
                    {signed=Math.Abs(delta);signedWitness=delta;upperId=j.Name;lowerId=k.Name;}
                    magnitude = Math.Max(magnitude ?? 0, Math.Abs(Math.Abs(j.U) - Math.Abs(k.U)));
                }
                string basis = !concurrent?"Concurrency unverified":"Unique XY matches within 1 µm";
                string note = signed is null ? "Drift not checked" :
                    signed / h > 1 / driftDivisor ? "Signed difference exceeds reference" : "Compare solver drift";
                if (matched < upper.Length) note += $" • {upper.Length - matched} unmatched upper joint(s)";
                if (movement / height > 1 / movementDivisor) note += " • Movement exceeds reference";
                table.Rows.Add(level, step.Key, h, matched, basis, 1000 * movement, movement / height,
                    1000 * magnitude, magnitude / h, 1000 * signed, signed / h, note,
                    upperId,lowerId,1000*signedWitness,upper.Length,matched);
            }
        }
        return table;
    }

    internal static double Project(double v2, double v3, double projection2, double projection3, bool unsigned)
    {
        double a = v2 * projection2, b = v3 * projection3;
        return unsigned ? double.Hypot(a, b) : Math.Abs(a + b);
    }

    internal static (double ColumnPercent, double WallPercent, double? Multiplier) Share(double columns, double walls)
    {
        double total = columns + walls;
        if (columns < 0 || walls < 0 || !double.IsFinite(total) || total <= 1e-9)
            throw new InvalidDataException("No attributable horizontal shear. Review the case, storey and pier labels.");
        double pct = 100 * columns / total;
        return (pct, 100 * walls / total, pct > 0 ? Math.Max(1, 25 / pct) : null);
    }
}
