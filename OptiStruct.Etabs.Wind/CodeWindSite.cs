using static System.Math;

namespace CSiNET8PluginExample1;

/// <summary>
/// Effects round and above the walls for <see cref="CodeWind"/>: neighbouring buildings, plan shapes, twisting, measured load coefficients and roof uplift.
/// Across-wind and twisting response from measured coefficients follow the example of ASCE 7-22 Table C26.11-3 (Zhou, Kijewski and Kareem);
/// the formulas were worked back from that table, which prints results but not equations. Interference factors and shape coefficients are those of
/// IS 875-3:2015 8.3 and Table 25, since ASCE 7 and EN 1991-1-4 give none; EN 1991-1-4 A.4 (from a handbook) covers a low building beside a tall one.
/// </summary>
internal static partial class CodeWind
{
    /// <summary>X and Y from the centre of this building to the centre of the other one. Width is its larger plan size. Metres.</summary>
    internal sealed record Neighbour(double X, double Y, double Height, double Width);
    internal const string Rectangle = "Rectangle", Notched = "L, T, U or cross", Hexagon = "Hexagon", Octagon = "Octagon", Round = "Circle", Triangle = "Triangle";
    // IS 875-3:2015 Table 25, any smoothness, at h/b 0.5, 1, 2, 5, 10, 20.
    private static readonly double[] Slender = [.5, 1, 2, 5, 10, 20];
    private static readonly Dictionary<string, double[]?> Shapes = new() { [Rectangle] = null, [Notched] = null, [Hexagon] = [1, 1.1, 1.2, 1.3, 1.4, 1.4], [Octagon] = [1, 1, 1.1, 1.2, 1.2, 1.3], [Round] = [.7, .7, .7, .8, .9, 1], [Triangle] = [1.2, 1.2, 1.2, 1.4, 1.6, 1.7] };
    internal static string[] ShapeNames => [.. Shapes.Keys];
    /// <summary>Average is the mean height of the buildings around, 0 when unknown.</summary>
    internal sealed record Site(Neighbour[] Around, string Shape = Rectangle, double Average = 0);

    internal static double ShapeForce(string shape, double hOverB) => Shapes[shape] is { } c ? Between(hOverB, [.. Slender.Zip(c)]) : 0;
    /// <summary>IS 875-3:2015 Figure 8 and the heights of 8.3. Up is the distance towards the wind, side across it, b the width of this building across the wind.</summary>
    internal static (double Factor, string Zone) Interference(double up, double side, double b, double h, double other)
    {
        double s = up / b, t = Min(1, Abs(side) / (5 * b)); bool beside = Abs(side) > 5 * b;
        var (zone, k) = beside ? ("Z4", 1.07) : s >= 4 + t && s <= 10 ? ("Z1", 1.35) : s > 10 && s <= 15 || s < 4 + t && s > -(2 + t) ? ("Z2", 1.25) : s > 15 && s <= 20 || s <= -(2 + t) && s >= -4 ? ("Z3", 1.15) : ("Z4", 1.07);
        return (1 + (k - 1) * Clamp((other / h - 1 / 3d) / (2 / 3d), 0, 1), zone);
    }
    /// <summary>Height zn of EN 1991-1-4 (A.14) for a building of height h beside a tall one; 0 when it does not apply.</summary>
    internal static double NearTall(Neighbour n, double h, double average)
    {
        if (n.Height <= h || average > 0 && n.Height <= 2 * average) return 0; double r = Min(n.Height, 2 * n.Width), x = Sqrt(n.X * n.X + n.Y * n.Y);
        double zn = x <= r ? r / 2 : x < 2 * r ? .5 * (r - (1 - 2 * h / r) * (x - r)) : h; return zn > h ? zn : 0;
    }
    private static void Check(Site site)
    {
        ModelWriteGuard.Require(Shapes.ContainsKey(site.Shape), "Choose the plan shape."); ModelWriteGuard.Require(double.IsFinite(site.Average) && site.Average >= 0, "Check the average height of the buildings around.");
        ModelWriteGuard.Require(site.Around.All(n => double.IsFinite(n.X + n.Y) && n.X * n.X + n.Y * n.Y > 1 && n.Height is > 0 and < 1000 && n.Width is > 0 and < 1000), "Each neighbouring building needs its position from the centre of this building, its height and its larger plan size.");
    }
    /// <summary>Factor on the frame force of one wind direction, both ways of the wind.</summary>
    private static (double Factor, string[] Basis) SiteFactor(Site? site, string name, double b, double h, double net)
    {
        if (site == null) return (1, []); var basis = new List<string>(); double k = 1, cf = ShapeForce(site.Shape, h / b);
        if (cf > net) { k = cf / net; basis.Add($"{site.Shape}: force coefficient {net:0.###} raised to {cf:0.##}, IS 875-3:2015 Table 25"); }
        else if (site.Shape != Rectangle) basis.Add($"{site.Shape}: enclosing rectangle with {net:0.###}" + (cf > 0 ? $"; IS 875-3:2015 Table 25 has {cf:0.##}" : ""));
        var (most, from) = Worst(site, name, b, h);
        if (most > 1) basis.Add($"Neighbours: forces x {most:0.###} ({from}), IS 875-3:2015 8.3, for preliminary design");
        return (k * most, [.. basis]);
    }

    private static (double Factor, string From) Worst(Site? site, string name, double b, double h)
    {
        double most = 1; string from = "";
        foreach (var (n, i) in (site?.Around ?? []).Select((n, i) => (n, i)))
            foreach (int sign in new[] { 1, -1 })
            {
                var (f, zone) = Interference(sign * (name == "X" ? n.X : n.Y), name == "X" ? n.Y : n.X, b, h, n.Height); if (f > most) { most = f; from = $"building {i + 1} in {zone}"; }
            }
        return (most, from);
    }

    /// <summary>What the site and the shape leave open.</summary>
    internal static Finding[] Surroundings(Result r, Site site, Euro? eu, double filled)
    {
        var found = new List<Finding>();
        if (site.Shape == Rectangle && filled is > 0 and < .95) found.Add(new("both", "Plan shape", "Choose the plan shape", $"the floors fill {filled * 100:0} % of the rectangle round them", NotChecked, "the rules used are for rectangles"));
        else if (site.Shape == Notched) found.Add(new("both", "Plan shape", "Enclosing rectangle", "the inner corners also bring sideways force and twist that no code here gives", r.X.H / Min(r.X.B, r.Y.B) >= 3 ? NotChecked : Estimate, "wind tunnel for a tall or important building"));
        else if (site.Shape != Rectangle) found.Add(new("both", "Plan shape", site.Shape, "force coefficient not below IS 875-3:2015 Table 25", Estimate, "ASCE 7-22 27.1.3 asks for recognised literature or a wind tunnel"));
        foreach (var d in new[] { r.X, r.Y })
            foreach (var (n, i) in site.Around.Select((n, i) => (n, i)))
            {
                var (up, side) = d.Name == "X" ? (n.X, n.Y) : (n.Y, n.X); var a = Interference(up, side, d.B, d.H, n.Height); var c = Interference(-up, side, d.B, d.H, n.Height); double zn = eu == null ? 0 : NearTall(n, d.H, site.Average);
                found.Add(new("along " + d.Name, $"Neighbouring building {i + 1}", "preliminary, wind tunnel for the final design", $"factor {a.Factor:0.###} ({a.Zone}) and {c.Factor:0.###} ({c.Zone}) for the two ways of the wind" + (zn > 0 ? $"; pressure taken at zn {zn:0.#} m" : ""), Estimate, "IS 875-3:2015 8.3" + (zn > 0 ? ", EN 1991-1-4 A.4" : "") + (eu == null ? ". ASCE 7-22 27.1.4 allows no reduction for shelter" : "")));
            }
        return [.. found];
    }

    /// <summary>Measured data of one component. Sigma and the two C are σCM and CM(f) of the aerodynamic database or a force balance; Moment (kNm, peak) and Peak (milli-g at the top corner) come straight from a wind tunnel report.</summary>
    internal sealed record Measured(double Sigma = 0, double Design = 0, double Service = 0, double Moment = 0, double Peak = 0) { internal bool Any => Sigma > 0 || Moment > 0 || Peak > 0; }
    /// <summary>Across and twisting data for wind along X and along Y. Frequency in Hz and radius of gyration of the floor mass in metres.</summary>
    internal sealed record Tunnel(Measured AcrossX, Measured TwistX, Measured AcrossY, Measured TwistY, double Frequency = 0, double Gyration = 0);
    private static double PeakFactor(double n) { double root = Sqrt(2 * Log(3600 * n)); return root + .5772 / root; }
    /// <summary>Peak base moment or torque from σCM and CM(f): background with a peak factor of 3.4, resonance with π CM / 4ζ. Reference is the moment of the wind pressure at the top.</summary>
    internal static double Response(double reference, double sigma, double c, double damping, double n) => reference * sigma * Sqrt(3.4 * 3.4 + Pow(PeakFactor(n), 2) * PI / (4 * damping) * c);
    /// <summary>Root mean square of the resonant part only, which is what moves the top.</summary>
    internal static double Resonant(double reference, double sigma, double c, double damping) => reference * sigma * Sqrt(PI / (4 * damping) * c);
    /// <summary>Reference moments in kNm for a mean speed at the top: sway ½ρU²BH², twist ½ρU²B²H.</summary>
    internal static (double Sway, double Twist) Reference(double speed, double b, double h) => (.5 * 1.25 * speed * speed * b * h * h / 1000, .5 * 1.25 * speed * speed * b * b * h / 1000);

    // ---------- roof ----------
    /// <summary>Part of a roof seen from the windward edge: from and to along the wind, left and right across it from the middle. Net is in kN/m², negative upwards.</summary>
    internal sealed record Patch(string Zone, double From, double To, double Left, double Right, double Net);
    /// <summary>ASCE 7-22 Figure 27.3-1, flat roof, with the internal pressure that pushes up.</summary>
    internal static Patch[] AmericanRoof(Direction d, Asce w, double depth, double width, string enclosure)
    {
        double h = d.H, qh = .613 * Kz(w.Exposure, h) * w.Kzt * w.Ke * w.Speed * w.Speed / 1000, inside = enclosure == Partly ? .55 : .18, ratio = h / depth;
        double edge = 1.3 * Between(width * Min(h / 2, depth), (9.3, 1), (23.2, .9), (92.9, .8)); double Cp(double low, double high) => Between(ratio, (.5, low), (1, high));
        (string, double, double, double)[] zones = [("first h/2", 0, h / 2, Cp(.9, edge)), ("h/2 to h", h / 2, h, Cp(.9, .7)), ("h to 2h", h, 2 * h, Cp(.5, .7)), ("beyond 2h", 2 * h, double.MaxValue, Cp(.3, .7))];
        return [.. zones.Where(z => z.Item2 < depth).Select(z => new Patch(z.Item1, z.Item2, Min(z.Item3, depth), -width / 2, width / 2, -qh * w.Kd * (d.Gust * z.Item4 + inside)))];
    }
    /// <summary>EN 1991-1-4 Table 7.2, cpe,10 with cpi +0.2 and cs cd on the outside pressure.</summary>
    internal static Patch[] EuropeanRoof(Direction d, Euro w, double depth, double width, double parapet)
    {
        double e = Min(width, 2 * d.H), q = Pressure(w, d.H + parapet); double P(params (double, double)[] p) => Between(parapet / d.H, p); double Net(double cpe) => -q * (d.Gust * cpe + .2);
        double f = Net(P((.025, 1.8), (.05, 1.6), (.1, 1.2))), g = Net(P((.025, 1.2), (.05, 1.1), (.1, .8))), first = Min(e / 10, depth), second = Min(e / 2, depth);
        var all = new List<Patch> { new("F", 0, first, -width / 2, -width / 2 + e / 4, f), new("F", 0, first, width / 2 - e / 4, width / 2, f), new("G", 0, first, -width / 2 + e / 4, width / 2 - e / 4, g) };
        if (second > first) all.Add(new("H", first, second, -width / 2, width / 2, Net(.7))); if (depth > second) all.Add(new("I", second, depth, -width / 2, width / 2, Net(.2))); return [.. all];
    }
    /// <summary>Mean pressure on a floor object: its corners measured along the wind from the windward edge and across it from the middle.</summary>
    internal static (double Mean, double Area) OnPanel((double Along, double Across)[] corners, Patch[] roof)
    {
        double area = PlanArea(corners), sum = 0, covered = 0;
        foreach (var p in roof) { double a = PlanArea(Cut(Cut(Cut(Cut(corners, c => c.Along - p.From), c => p.To - c.Along), c => c.Across - p.Left), c => p.Right - c.Across)); sum += a * p.Net; covered += a; }
        return (covered > 0 ? sum / covered : 0, area);
    }
    internal static double PlanArea((double X, double Y)[] p) { double s = 0; for (int i = 0; i < p.Length; i++) { var q = p[(i + 1) % p.Length]; s += p[i].X * q.Y - q.X * p[i].Y; } return Abs(s) / 2; }
    private static (double Along, double Across)[] Cut((double Along, double Across)[] p, Func<(double Along, double Across), double> inside)
    {
        var kept = new List<(double, double)>();
        for (int i = 0; i < p.Length; i++)
        {
            var a = p[i]; var b = p[(i + 1) % p.Length]; double x = inside(a), y = inside(b); if (x >= 0) kept.Add(a);
            if (x * y < 0) { double t = x / (x - y); kept.Add((a.Along + t * (b.Along - a.Along), a.Across + t * (b.Across - a.Across))); }
        }
        return [.. kept];
    }
}
