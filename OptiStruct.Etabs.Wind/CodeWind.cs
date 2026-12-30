using static System.Math;

namespace CSiNET8PluginExample1;

/// <summary>
/// Along-wind storey forces (across-wind, motion and cladding are in CodeWindTall.cs) on the walls of a closed building with a rectangular plan.
/// ASCE/SEI 7-22 chapter 27 (directional procedure) with the gust factor of 26.11, and EN 1991-1-4 with cs cd of Annex B, recommended values.
/// The Eurocode rules were read from printed handbooks, not from the standard; see docs/engineering/CODE_VERIFICATION.md.
/// </summary>
internal static partial class CodeWind
{
    /// <summary>Level is the height above ground. Height is the storey below that level. Widths are plan sizes along global X and Y. Metres.</summary>
    internal sealed record Storey(string Name, double Level, double Height, double WidthX, double WidthY);
    /// <summary>Offset is the distance from the shear centre to the centre of mass, across the wind (ASCE 7-22 27.3.5).</summary>
    internal sealed record Sway(double Frequency, double Offset = 0);
    internal sealed record Asce(double Speed, string Exposure, double Kzt = 1, double Ke = 1, double Kd = .85, double Damping = .01);
    /// <summary>Raised is the height zn of A.4 beside a much taller building.</summary>
    internal sealed record Euro(double Speed, string Terrain, double Orography = 1, double Decrement = .1, double Raised = 0);

    internal sealed record Row(string Storey, double Level, double Area, double Width, double Q, double Pressure, double Force, double TorsionForce, double Torsion);
    internal sealed record Direction(string Name, double H, double B, double L, double Gust, Row[] Rows, string[] Basis) { internal double Shear => Rows.Sum(r => r.Force); }
    internal sealed record Load(string Storey, double Fx, double Fy, double Mz);
    internal sealed record Pattern(string Name, string Meaning, Load[] Loads);
    internal sealed record Result(Direction X, Direction Y, Pattern[] Patterns, string[] Notes);

    internal const double AsceMinimum = .77; // kN/m², ASCE 7-22 27.1.5, walls
    private sealed record Exposure(double Alpha, double Zg, double B, double A, double C, double L, double E, double Zmin);
    // ASCE 7-22 Table 26.11-1, SI: α, zg, b̄, ᾱ, c, l, ε̄, zmin.
    private static readonly Dictionary<string, Exposure> Exposures = new()
    {
        ["B"] = new(7.5, 1000, .47, 1 / 4.5, .30, 97.54, 1 / 3d, 9.14),
        ["C"] = new(9.8, 750, .66, 1 / 6.4, .20, 152.40, 1 / 5d, 4.57),
        ["D"] = new(11.5, 590, .78, 1 / 8d, .15, 198.12, 1 / 8d, 2.13)
    };
    // EN 1991-1-4 Table 4.1: z0, zmin.
    private static readonly Dictionary<string, (double Z0, double Zmin)> Terrains = new() { ["0"] = (.003, 1), ["I"] = (.01, 1), ["II"] = (.05, 2), ["III"] = (.3, 5), ["IV"] = (1, 10) };
    internal static string[] ExposureNames => [.. Exposures.Keys];
    internal static string[] TerrainNames => [.. Terrains.Keys];

    /// <summary>ASCE 7-22 Table 26.10-1, note 1, SI.</summary>
    internal static double Kz(string exposure, double z) { var e = Exposures[exposure]; return z > e.Zg ? 2.41 : 2.41 * Pow(Max(z, 4.6) / e.Zg, 2 / e.Alpha); }

    /// <summary>Peak velocity pressure in kN/m², mean speed and turbulence, EN 1991-1-4 (4.3) to (4.8).</summary>
    internal static (double Qp, double Mean, double Turbulence) Peak(Euro w, double z)
    {
        var (z0, zmin) = Terrains[w.Terrain]; double log = Log(Max(z, zmin) / z0), mean = .19 * Pow(z0 / .05, .07) * log * w.Orography * w.Speed, iv = 1 / (w.Orography * log);
        return ((1 + 7 * iv) * .5 * 1.25 * mean * mean / 1000, mean, iv);
    }

    /// <summary>Peak velocity pressure for a design height, not below the one of A.4.</summary>
    internal static double Pressure(Euro w, double z) => Peak(w, Max(z, w.Raised)).Qp;

    /// <summary>Straight lines between the points of a code table.</summary>
    private static double Between(double x, params (double X, double Y)[] p)
    {
        if (x <= p[0].X) return p[0].Y;
        for (int i = 1; i < p.Length; i++) if (x <= p[i].X) return p[i - 1].Y + (p[i].Y - p[i - 1].Y) * (x - p[i - 1].X) / (p[i].X - p[i - 1].X);
        return p[^1].Y;
    }
    internal static double AsceLeeward(double lOverB) => Between(lOverB, (1, -.5), (2, -.3), (4, -.2));
    internal static double EuroWindward(double hOverD) => Between(hOverD, (.25, .7), (1, .8));
    internal static double EuroLeeward(double hOverD) => Between(hOverD, (.25, -.3), (1, -.5), (5, -.7));
    internal static double EuroCorrelation(double hOverD) => Between(hOverD, (1, .85), (5, 1));
    private static double Admittance(double n) => n <= 1e-9 ? 1 : 1 / n - (1 - Exp(-2 * n)) / (2 * n * n);

    internal sealed record GustFactor(double G, double Iz, double Background, double Resonance, double Gr, bool Flexible);
    /// <summary>ASCE 7-22 26.11.4 for 1 Hz and above, else 26.11.5.</summary>
    internal static GustFactor AsceGust(Asce w, double h, double b, double l, double n)
    {
        var e = Exposures[w.Exposure]; const double g = 3.4;
        double z = Max(.6 * h, e.Zmin), iz = e.C * Pow(10 / z, 1 / 6d), lz = e.L * Pow(z / 10, e.E), q2 = 1 / (1 + .63 * Pow((b + h) / lz, .63));
        if (n >= 1) return new(.85, iz, Sqrt(q2), 0, 0, false);
        double v = e.B * Pow(z / 10, e.A) * w.Speed, n1 = n * lz / v, rn = 7.47 * n1 / Pow(1 + 10.3 * n1, 5 / 3d);
        double r = Sqrt(rn * Admittance(4.6 * n * h / v) * Admittance(4.6 * n * b / v) * (.53 + .47 * Admittance(15.4 * n * l / v)) / w.Damping);
        double root = Sqrt(2 * Log(3600 * n)), gr = root + .577 / root;
        return new(.925 * (1 + 1.7 * iz * Sqrt(g * g * q2 + gr * gr * r * r)) / (1 + 1.7 * g * iz), iz, Sqrt(q2), r, gr, true);
    }

    internal sealed record Structural(double CsCd, double B2, double R2, double Kp);
    /// <summary>EN 1991-1-4 (6.1) with Annex B. Aerodynamic damping is left out, on the safe side.</summary>
    internal static Structural EuroStructural(Euro w, double h, double b, double n)
    {
        var (z0, zmin) = Terrains[w.Terrain]; double zs = Max(.6 * h, zmin); var (_, vm, iv) = Peak(w, zs);
        double length = 300 * Pow(zs / 200, .67 + .05 * Log(z0)), b2 = 1 / (1 + .9 * Pow((b + h) / length, .63)), f = n * length / vm, s = 6.8 * f / Pow(1 + 10.2 * f, 5 / 3d);
        double r2 = PI * PI / (2 * w.Decrement) * s * Admittance(4.6 * h / length * f) * Admittance(4.6 * b / length * f);
        double root = Sqrt(2 * Log(600 * Max(.08, n * Sqrt(r2 / (b2 + r2))))), kp = Max(3, root + .6 / root);
        return new((1 + 2 * kp * iv * Sqrt(b2 + r2)) / (1 + 7 * iv), b2, r2, kp);
    }

    private static (Storey[] Rows, double[] Trib, double H) Check(IEnumerable<Storey> storeys)
    {
        var s = storeys.OrderByDescending(x => x.Level).ToArray();
        ModelWriteGuard.Require(s.Length > 0 && s.All(x => !string.IsNullOrWhiteSpace(x.Name)) && s.DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Count() == s.Length, "Enter each storey once.");
        for (int i = 0; i < s.Length; i++)
        {
            ModelWriteGuard.Require(new[] { s[i].Level, s[i].Height, s[i].WidthX, s[i].WidthY }.All(v => double.IsFinite(v) && v > 0), $"Check the level, height and widths of {s[i].Name}.");
            ModelWriteGuard.Require(Abs(s[i].Level - s[i].Height - (i + 1 < s.Length ? s[i + 1].Level : 0)) <= .01, $"The storey below {s[i].Name} must start where the next one ends, and the lowest at ground level.");
        }
        return (s, [.. s.Select((x, i) => (x.Height + (i > 0 ? s[i - 1].Height : 0)) / 2)], s[0].Level);
    }

    private static Direction Along(string name, Storey[] s, double[] trib, double h, Func<double, double, double, (double Gust, string[] Basis, Func<int, double, (double Q, double P, double KeepTorsion, double Arm)> At)> rules)
    {
        bool x = name == "X"; double Across(Storey t) => x ? t.WidthY : t.WidthX; double Depth(Storey t) => x ? t.WidthX : t.WidthY;
        double b = s.Sum(t => t.Height * Across(t)) / h, l = s.Sum(t => t.Height * Depth(t)) / h;
        var (gust, basis, at) = rules(b, l, h);
        return new(name, h, b, l, gust, [.. s.Select((t, i) =>
        {
            // Half the storey below at its own width, half the storey above at that storey's width.
            double area = (t.Height * Across(t) + (i > 0 ? s[i - 1].Height * Across(s[i - 1]) : 0)) / 2, width = area / trib[i];
            var (q, p, keep, arm) = at(i, width); double f = p * area;
            return new Row(t.Name, t.Level, area, width, q, p, f, f * keep, f * arm);
        })], basis);
    }

    private static Pattern Make(string name, string meaning, Direction x, Direction y, double fx, double fy, double mx, double my) =>
        new(name, meaning, [.. x.Rows.Select((r, i) => new Load(r.Storey, fx * r.Force, fy * y.Rows[i].Force, mx * r.Torsion + my * y.Rows[i].Torsion))]);

    internal static Result American(IEnumerable<Storey> storeys, Asce w, Sway swayX, Sway swayY, Site? site = null)
    {
        if (site != null) Check(site);
        ModelWriteGuard.Require(Exposures.ContainsKey(w.Exposure), "Choose exposure B, C or D."); var (s, trib, h) = Check(storeys);
        ModelWriteGuard.Require(w.Speed is >= 20 and <= 120 && w.Kzt is >= 1 and <= 10 && w.Ke is > .5 and <= 1.2 && w.Kd is >= .85 and <= 1 && w.Damping is >= .005 and <= .05,
            "Check the wind speed (20 to 120 m/s), Kzt (1 or more), Ke, Kd (0.85 to 1.0) and damping ratio (0.005 to 0.05).");
        Direction Dir(string name, Sway sway) => Along(name, s, trib, h, (b, l, _) =>
        {
            ModelWriteGuard.Require(sway.Frequency is > .02 and < 50 && double.IsFinite(sway.Offset) && sway.Offset >= 0, $"Enter the first frequency along {name} from the analysis.");
            var g = AsceGust(w, h, b, l, sway.Frequency); double Q(double z) => .613 * Kz(w.Exposure, z) * w.Kzt * w.Ke * w.Speed * w.Speed / 1000;
            double cp = AsceLeeward(l / b), qh = Q(h);
            var (k, more) = SiteFactor(site, name, b, h, .8 - cp); double back = 1.7 * g.Iz, a = 3.4 * g.Background, r = g.Gr * g.Resonance;
            double Ecc(double width)
            {
                double eq = .15 * width; // (27.3-4) can give less than the rigid value; the larger is used
                return g.Flexible ? Max(eq, (eq + back * Sqrt(Pow(a * eq, 2) + Pow(r * sway.Offset, 2))) / (1 + back * Sqrt(a * a + r * r))) : Max(eq, sway.Offset);
            }
            return (g.G, [$"Wind along {name}: h {h:0.##} m, B {b:0.##} m, L {l:0.##} m, L/B {l / b:0.###}",
                g.Flexible ? $"Flexible (n1 {sway.Frequency:0.###} Hz, below 1 Hz): Gf {g.G:0.####} from 26.11.5, Iz {g.Iz:0.####}, Q {g.Background:0.####}, R {g.Resonance:0.####}, gR {g.Gr:0.###}" : $"Rigid (n1 {sway.Frequency:0.###} Hz): G 0.85, 26.11.1",
                $"Kh {Kz(w.Exposure, h):0.####}, qh {qh:0.####} kN/m² (26.10-1); Cp windward 0.8, leeward {cp:0.###} (Figure 27.3-1); Kd {w.Kd:0.##}", .. more],
                (i, width) => { double q = Q(s[i].Level), p = k * Max(AsceMinimum, w.Kd * g.G * (.8 * q - cp * qh)); return (q, p, 1, Ecc(width)); });
        });
        Direction x = Dir("X", swayX), y = Dir("Y", swayY);
        return new(x, y,
        [
            Make("C1X", "Case 1 along X", x, y, 1, 0, 0, 0), Make("C1Y", "Case 1 along Y", x, y, 0, 1, 0, 0),
            Make("C2XP", "Case 2 along X, +Mz", x, y, .75, 0, .75, 0), Make("C2XN", "Case 2 along X, -Mz", x, y, .75, 0, -.75, 0),
            Make("C2YP", "Case 2 along Y, +Mz", x, y, 0, .75, 0, .75), Make("C2YN", "Case 2 along Y, -Mz", x, y, 0, .75, 0, -.75),
            Make("C3A", "Case 3, +X +Y", x, y, .75, .75, 0, 0), Make("C3B", "Case 3, +X -Y", x, y, .75, -.75, 0, 0),
            Make("C4AP", "Case 4, +X +Y, +Mz", x, y, .563, .563, .563, .563), Make("C4AN", "Case 4, +X +Y, -Mz", x, y, .563, .563, -.563, -.563),
            Make("C4BP", "Case 4, +X -Y, +Mz", x, y, .563, -.563, .563, .563), Make("C4BN", "Case 4, +X -Y, -Mz", x, y, .563, -.563, -.563, -.563)
        ],
        [
            "Strength-level loads from the basic speed of the risk category (factor 1.0 in 2.3.1, 0.6 in 2.4.1). For drift, calculate again with a service speed and another prefix.",
            "Use every case with both signs: the opposite direction is the same pattern with factor -1.",
            "ASCE 7-22 27.1.2 sends buildings with across-wind, vortex or galloping effects to recognised literature or a wind tunnel: see the motion checks. Roof uplift has its own patterns. Not covered: open buildings and twisting without measured coefficients. Internal pressure cancels between the two walls."
        ]);
    }

    internal static Result European(IEnumerable<Storey> storeys, Euro w, Sway swayX, Sway swayY, Site? site = null)
    {
        if (site != null) Check(site);
        ModelWriteGuard.Require(Terrains.ContainsKey(w.Terrain), "Choose terrain category 0, I, II, III or IV."); var (s, trib, h) = Check(storeys);
        ModelWriteGuard.Require(w.Speed is >= 15 and <= 80 && w.Orography is >= 1 and <= 2 && w.Decrement is >= .02 and <= .5, "Check the 10-minute wind speed (15 to 80 m/s), the orography factor (1 or more) and the logarithmic decrement (0.02 to 0.5).");
        ModelWriteGuard.Require(h <= 200, "EN 1991-1-4 covers buildings up to 200 m.");
        Direction Dir(string name, Sway sway) => Along(name, s, trib, h, (b, d, _) =>
        {
            ModelWriteGuard.Require(sway.Frequency is > .02 and < 50, $"Enter the first frequency along {name} from the analysis.");
            if (site != null) w = w with { Raised = site.Around.Select(n => NearTall(n, h, site.Average)).DefaultIfEmpty(0).Max() };
            var c = EuroStructural(w, h, b, sway.Frequency); double ratio = h / d, front = EuroWindward(ratio), rear = -EuroLeeward(ratio), together = EuroCorrelation(ratio), qh = Pressure(w, h); var (k, more) = SiteFactor(site, name, b, h, together * (front + rear));
            // Figure 7.4: one height up to h = b, two parts up to 2b, strips above that. The top of the loaded band decides, on the safe side.
            double Reference(double top) => h <= b ? h : top <= b ? b : h > 2 * b && top <= h - b ? top : h;
            return (c.CsCd, [$"Wind along {name}: h {h:0.##} m, b {b:0.##} m, d {d:0.##} m, h/d {ratio:0.###}",
                $"cs cd {c.CsCd:0.####} from (6.1) and Annex B: B² {c.B2:0.####}, R² {c.R2:0.####}, kp {c.Kp:0.###}, n1 {sway.Frequency:0.###} Hz",
                $"qp(h) {qh:0.####} kN/m²; cpe,10 windward {front:0.###}, leeward {-rear:0.###} (Table 7.1); both together x {together:0.###} (7.2.2(3))"
                    + (ratio > 5 ? ". h/d is above 5: 7.2.2 also allows the force coefficients of 7.6, not used here" : ""), .. w.Raised > 0 ? [$"Beside a much taller building: pressure at zn {w.Raised:0.#} m, A.4"] : Array.Empty<string>(), .. more],
                (i, width) =>
                {
                    double qe = Pressure(w, Reference(s[i].Level + (i > 0 ? s[i - 1].Height / 2 : 0))), windward = front * qe, both = windward + rear * qh, share = windward / both;
                    // Figure 7.1: the windward pressure falls to zero across the width, which leaves half of it with an arm of b/6.
                    return (qe, k * c.CsCd * together * both, 1 - share / 2, share * width / 12);
                });
        });
        Direction x = Dir("X", swayX), y = Dir("Y", swayY);
        Pattern Twist(string name, string meaning, Direction d, int sign) => new(name, meaning, [.. d.Rows.Select(r => new Load(r.Storey, d.Name == "X" ? r.TorsionForce : 0, d.Name == "X" ? 0 : r.TorsionForce, sign * r.Torsion))]);
        return new(x, y,
        [
            Make("X", "Wind along X", x, y, 1, 0, 0, 0), Make("Y", "Wind along Y", x, y, 0, 1, 0, 0),
            Twist("XTP", "Wind along X, Figure 7.1, +Mz", x, 1), Twist("XTN", "Wind along X, Figure 7.1, -Mz", x, -1),
            Twist("YTP", "Wind along Y, Figure 7.1, +Mz", y, 1), Twist("YTN", "Wind along Y, Figure 7.1, -Mz", y, -1)
        ],
        [
            "Characteristic loads (factor 1.5 in EN 1990). The speed is the 10-minute mean vb, not a 3-second gust. Recommended values: your National Annex can change them.",
            "Use every case with both signs: the opposite direction is the same pattern with factor -1. The coefficients already cover wind up to 45° from each axis.",
            "Roof uplift has its own patterns. Not covered: friction, and twisting without measured coefficients."
        ]);
    }
}
