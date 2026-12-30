using System.ComponentModel;
using static System.Math;

namespace CSiNET8PluginExample1;

/// <summary>
/// Bending strength with axial force for <see cref="CodeDetailing"/>, by strain compatibility with a rectangular stress block:
/// ACI 318M-25 21.2.2, 22.2 and 22.4.2; EN 1992-1-1 3.1.7, 6.1 and 5.8.9 (from printed handbooks). Second-order moments of columns are in CodeDetailingSlender.cs.
/// </summary>
internal static partial class CodeDetailing
{
    internal abstract partial class Member
    {
        [Category("6 Eurocode"), DisplayName("αcc for bending"), Description("1.0 recommended. 0.85 in the UK National Annex.")] public double Acc { get; set; } = 1;
        internal double Fcd => Acc * Fc / 1.5;
    }
    internal sealed partial class Beam
    {
        [Category("5 Forces"), DisplayName("Design moment, top in tension kNm"), Description("At the support.")] public double TopDemand { get; set; }
        [Category("5 Forces"), DisplayName("Design moment, bottom in tension kNm"), Description("At the support or where all the bottom bars run.")] public double BottomDemand { get; set; }
    }
    internal sealed partial class Column
    {
        [Category("5 Forces"), DisplayName("Design moment, parallel to the depth kNm"), Description("First-order, or with second-order effects: see group 8. Checked over the whole range from the smallest to the largest compression.")] public double DepthMoment { get; set; }
        [Category("5 Forces"), DisplayName("Design moment, parallel to the width kNm")] public double WidthMoment { get; set; }
        [Category("5 Forces"), DisplayName("Shear from the analysis, parallel to the width kN")] public double WidthShear { get; set; }
        internal Column Turned()
        {
            var c = (Column)MemberwiseClone(); (c.Width, c.Depth, c.BarsOnWidth, c.BarsOnDepth, c.LegsOnWidth, c.LegsOnDepth, c.Shear, c.WidthShear, c.TopMoment, c.BottomMoment) = (Depth, Width, BarsOnDepth, BarsOnWidth, LegsOnDepth, LegsOnWidth, WidthShear, Shear, 0, 0); return c;
        }
    }
    internal sealed partial class Wall
    {
        [Category("4 Hoops"), DisplayName("Flange bars along its width"), Description("Bars of one face of the flange within the working width.")] public int FlangeBars { get; set; }
        [Category("4 Hoops"), DisplayName("Flange legs across its thickness")] public int FlangeLegs { get; set; }
        [Category("4 Hoops"), DisplayName("Flange bars across its thickness"), Description("At the ends of the flange, faces included. Each one is held by a leg along the width.")] public int FlangeLayers { get; set; } = 2;
        [Category("4 Hoops"), DisplayName("Flange hoops overlap")] public bool FlangeOverlap { get; set; } = true;
        internal Wall Copy() => (Wall)MemberwiseClone();
    }

    /// <summary>Concrete strips and bars, measured from the compression face, mm. The moment is about Centre.</summary>
    internal sealed record Section((double From, double To, double Width)[] Concrete, (double At, double Area)[] Bars, double Depth, bool Narrowing = false)
    {
        internal double Gross => Concrete.Sum(c => (c.To - c.From) * c.Width);
        internal double Centre => Concrete.Sum(c => (c.To - c.From) * c.Width * (c.From + c.To) / 2) / Gross;
        internal Section Turned() => new([.. Concrete.Select(c => (Depth - c.To, Depth - c.From, c.Width))], [.. Bars.Select(b => (Depth - b.At, b.Area))], Depth, Narrowing);
    }
    internal sealed record Law(double Block, double Lambda, double Crush, double Uniform, double Fy, bool Aci, double Compressed = 1);
    internal static Law AciLaw(double fc, double fy, bool spiral = false) => new(.85 * fc, fc <= 28 ? .85 : fc >= 55 ? .65 : .85 - .05 * (fc - 28) / 7, .003, .003, fy, true, spiral ? .75 : .65);
    internal static Law EuroLaw(double fck, double acc, double fy) => new(acc * fck / 1.5 * (fck <= 50 ? 1 : 1 - (fck - 50) / 200), fck <= 50 ? .8 : .8 - (fck - 50) / 400,
        fck <= 50 ? .0035 : (2.6 + 35 * Pow((90 - fck) / 100, 4)) / 1000, fck <= 50 ? .00175 : (1.75 + .55 * (fck - 50) / 40) / 1000, fy / 1.15, false);

    internal sealed record Point(double P, double M, double Strain, double Phi);
    /// <summary>Axial force in kN and moment in kNm without strength reduction at neutral axis depth c.</summary>
    internal static Point At(Section s, Law w, double c)
    {
        double a = Min(w.Lambda * c, s.Depth), block = w.Block * (!w.Aci && s.Narrowing ? .9 : 1), centre = s.Centre, p = 0, m = 0;
        // EN 1992-1-1 Figure 6.1: with the whole section compressed the strain turns about the point where it stays at εc3.
        double top = !w.Aci && c > s.Depth ? w.Uniform * c / (c - (1 - w.Uniform / w.Crush) * s.Depth) : w.Crush;
        foreach (var (from, to, width) in s.Concrete) { double end = Min(to, a); if (end <= from) continue; double f = block * width * (end - from); p += f; m += f * (centre - (from + end) / 2); }
        foreach (var (at, area) in s.Bars) { double f = area * (Clamp(top * (c - at) / c * 2e5, -w.Fy, w.Fy) - (at < a ? block : 0)); p += f; m += f * (centre - at); }
        double strain = top * (s.Bars.Max(b => b.At) - c) / c;
        return new(p / 1000, m / 1e6, strain, w.Aci ? Clamp(w.Compressed + (.9 - w.Compressed) * (strain - w.Fy / 2e5) / .003, w.Compressed, .9) : 1);
    }

    /// <summary>Largest axial force: Table 22.4.2.1 with φ, or fcd Ac + fyd As at εc3.</summary>
    internal static double Squash(Section s, Law w, bool reduce) => w.Aci ? (reduce ? w.Compressed : 1) * (w.Compressed > .7 ? .85 : .8) * (w.Block * (s.Gross - s.Bars.Sum(b => b.Area)) + Min(w.Fy, 550) * s.Bars.Sum(b => b.Area)) / 1000 : At(s, w, 1e9).P;

    /// <summary>Moment strength at an axial force, kNm; NaN when the force alone is too large. The smallest of the solutions, if φ gives more than one.</summary>
    internal static double Bending(Section s, Law w, double axial, bool reduce = true)
    {
        if (axial > Squash(s, w, reduce) + 1e-6) return double.NaN;
        double floor = .1 * w.Block / .85 * s.Gross / 1000, yield = w.Fy / 2e5, balance = At(s, w, s.Bars.Max(b => b.At) * w.Crush / (w.Crush + yield)).P;
        (double P, double M) Reduced(double c)
        {
            var q = At(s, w, c); double phi = reduce ? q.Phi : 1;
            if (reduce && w.Aci && balance > floor && q.P >= floor && q.P <= balance) phi = Min(phi, .9 - (.9 - w.Compressed) * (q.P - floor) / (balance - floor)); // 21.2.2.3
            return (phi * q.P, phi * q.M);
        }
        const int steps = 3000; double low = s.Depth / 2000, high = s.Depth * 50, best = double.NaN; var before = Reduced(low); if (axial < before.P) return double.NaN;
        for (int i = 1; i <= steps; i++)
        {
            var now = Reduced(low * Pow(high / low, (double)i / steps));
            if ((before.P - axial) * (now.P - axial) <= 0 && now.P != before.P) { double at = before.M + (now.M - before.M) * (axial - before.P) / (now.P - before.P); best = double.IsNaN(best) ? at : Min(best, at); }
            before = now;
        }
        return double.IsNaN(best) ? 0 : Max(0, best);
    }
    /// <summary>Neutral axis depth at nominal strength for an axial force, mm.</summary>
    internal static double Axis(Section s, Law w, double axial)
    {
        double low = 1e-3, high = s.Depth * 100; if (At(s, w, high).P < axial) return double.NaN;
        for (int i = 0; i < 100; i++) { double mid = (low + high) / 2; if (At(s, w, mid).P < axial) low = mid; else high = mid; } return high;
    }
    /// <summary>Smallest and largest moment strength between two axial forces.</summary>
    private static (double Low, double High) Range(Section s, Law w, double from, double to, bool reduce)
    {
        var all = Enumerable.Range(0, from == to ? 1 : 25).Select(i => Bending(s, w, from + (to - from) * i / 24, reduce)).ToArray(); return all.Any(double.IsNaN) ? (0, all.Where(double.IsFinite).DefaultIfEmpty(0).Max()) : (all.Min(), all.Max());
    }

    internal static Section Shape(Column m)
    {
        double b = m.Width, edge = m.Cover + m.HoopDiameter + m.BarDiameter / 2, bar = Area(m.BarDiameter);
        if (m.Round)
        {
            const int n = 200; double r = b / 2, ring = r - edge;
            return new([.. Enumerable.Range(0, n).Select(i => { double y0 = b * i / n, y1 = b * (i + 1) / n, y = (y0 + y1) / 2 - r; return (y0, y1, 2 * Sqrt(r * r - y * y)); })],
                [.. Enumerable.Range(0, m.BarsOnWidth).Select(i => (r - ring * Cos(2 * PI * i / m.BarsOnWidth), bar))], b, true);
        }
        double h = m.Depth, pitch = (h - 2 * edge) / (m.BarsOnDepth - 1);
        return new([(0, h, b)], [.. Enumerable.Range(0, m.BarsOnDepth).Select(i => (edge + i * pitch, bar * (i == 0 || i == m.BarsOnDepth - 1 ? m.BarsOnWidth : 2)))], h);
    }
    internal static Section Shape(Beam m, bool topTension)
    {
        double at = m.Cover + m.HoopDiameter + m.BarDiameter / 2, bar = Area(m.BarDiameter); int tension = topTension ? m.TopBars : m.BottomBars, compression = topTension ? m.BottomBars : m.TopBars;
        return new([(0, m.Depth, m.Width)], [(at, compression * bar), (m.Depth - at, tension * bar)], m.Depth);
    }
    /// <summary>The wall with this end in compression. The flange outside the web is given the web's vertical bars.</summary>
    internal static Section Shape(Wall m)
    {
        double l = m.Length, t = m.Thickness, edge = m.Cover + m.HoopDiameter + m.BarDiameter / 2, bar = Area(m.BarDiameter), pitch = (m.BoundaryLength - 2 * edge) / (m.BarsAlong - 1), flange = Flange(m.FlangeWidth, t, m.NextWeb, m.Height), web = l - 2 * m.BoundaryLength;
        var bars = new List<(double, double)>();
        for (int i = 0; i < m.BarsAlong; i++) { double a = bar * (i == 0 || i == m.BarsAlong - 1 ? m.BarsAcross : 2); bars.Add((edge + i * pitch, a)); bars.Add((l - edge - i * pitch, a)); }
        int rows = (int)Floor(web / m.VerticalSpacing); for (int i = 0; i < rows; i++) bars.Add((m.BoundaryLength + web * (i + .5) / rows, m.Curtains * Area(m.VerticalDiameter)));
        if (flange <= t) return new([(0, l, t)], [.. bars], l);
        bars.Add((m.FlangeThickness / 2, (flange - t) / m.VerticalSpacing * m.Curtains * Area(m.VerticalDiameter))); return new([(0, m.FlangeThickness, flange), (m.FlangeThickness, l, t)], [.. bars], l);
    }

    private static Law LawOf(string code, Member m, bool spiral = false, double over = 1) => code == Aci ? AciLaw(m.Fc, over * m.Fy, spiral) : EuroLaw(m.Fc, m.Acc, m.Fy);
    private static string BendingClause(string code) => code == Aci ? "21.2.2, 22.2 to 22.4" : "EN 1992-1-1 6.1";

    private static void BeamBending(Sheet s, Beam m, string code)
    {
        ModelWriteGuard.Require(m.TopDemand >= 0 && m.BottomDemand >= 0, "Enter the design moments as positive numbers.");
        foreach (var (name, demand, top) in new[] { ("Bending strength, top in tension", m.TopDemand, true), ("Bending strength, bottom in tension", m.BottomDemand, false) })
            if (demand > 0) s.AtLeast(name, Bending(Shape(m, top), LawOf(code, m), 0), demand, " kNm", BendingClause(code), 1); else s.Note(name, $"Enter the design moment. Strength {N(Bending(Shape(m, top), LawOf(code, m), 0), 1)} kNm", BendingClause(code));
    }

    private static void ColumnBending(Sheet s, Column m, string code)
    {
        ModelWriteGuard.Require(m.DepthMoment >= 0 && m.WidthMoment >= 0, "Enter the design moments as positive numbers."); double least = Clamp(m.LeastAxial, 0, m.Axial); var law = LawOf(code, m, m.Round && m.Spiral); var one = Shape(m); var other = m.Round ? one : Shape(m.Turned());
        double squash = Squash(one, law, true); s.AtLeast("Axial strength", squash, m.Axial, " kN", code == Aci ? "Table 22.4.2.1" : "EN 1992-1-1 6.1", 0); if (squash < m.Axial) return;
        double depth = Range(one, law, least, m.Axial, true).Low, width = Range(other, law, least, m.Axial, true).Low; string between = $" with {N(least)} to {N(m.Axial)} kN";
        // EN 1992-1-1 6.1(4): eccentricity of h/30 and 20 mm at least. ACI covers it with Pn,max.
        double Demand(double moment, double size) => moment > 0 && code != Aci ? Max(moment, m.Axial * Max(size / 30, 20) / 1000) : moment;
        double x = Demand(m.DepthMoment, m.Round ? m.Width : m.Depth), y = Demand(m.WidthMoment, m.Width);
        if (x <= 0 && y <= 0) { s.Note("Bending strength", $"Enter the design moments. Strength {N(depth, 1)} kNm parallel to the depth, {N(width, 1)} kNm parallel to the width{between}", BendingClause(code)); return; }
        double plainX = m.DepthMoment, plainY = m.WidthMoment;
        if (Second(s, m, code, m.DepthMoment, m.WidthMoment) is { } more)
        {
            if (double.IsNaN(more.X.Full) || double.IsNaN(more.Y.Full)) return; between += ", second-order moment included";
            if (m.Round) { s.AtLeast("Bending strength", depth, more.X.Full, " kNm", BendingClause(code), 1, between); return; } (x, y, plainX, plainY) = (more.X.Full, more.Y.Full, more.X.Plain, more.Y.Plain);
        }
        if (m.Round) { double both = Sqrt(m.DepthMoment * m.DepthMoment + m.WidthMoment * m.WidthMoment); s.AtLeast("Bending strength", depth, Demand(both, m.Width), " kNm", BendingClause(code), 1, between); return; }
        if (x > 0) s.AtLeast("Bending strength, parallel to the depth", depth, x, " kNm", BendingClause(code), 1, between); if (y > 0) s.AtLeast("Bending strength, parallel to the width", width, y, " kNm", BendingClause(code), 1, between);
        if (x <= 0 || y <= 0) return;
        double share = least * 1000 / (m.Fcd * one.Gross + law.Fy * one.Bars.Sum(b => b.Area)), power = code == Aci ? 1 : 1 + .5 * Clamp((share - .1) / .6, 0, 1) + .5 * Clamp((share - .7) / .3, 0, 1);
        double Sum(double a, double b) => Pow(a / depth, power) + Pow(b / width, power);
        // Smallest eccentricity and imperfection in one direction at a time: ACI R6.6.4.5.4, EN 1992-1-1 5.8.9(2).
        double sum = Max(Sum(x, plainY), Sum(plainX, y)); bool single = x <= depth && y <= width;
        // The straight line used for ACI is on the safe side: it can show a pass, not a failure.
        s.Rows.Add(new("Bending both ways", "at most 1", $"{N(sum, 3)} (power {N(power, 2)})", code == Aci ? "22.4, straight line between the two strengths" : "EN 1992-1-1 (5.39)", sum <= 1 + 1e-9 ? Pass : code == Aci && single ? NotChecked : Fail));
    }

    /// <summary>Strength of the wall against the typed moment, both ways, and what follows from it.</summary>
    private static (double Low, double High) WallBending(Sheet s, Wall m, string code)
    {
        var one = Shape(m); var other = one.Turned(); var law = LawOf(code, m); double least = m.LeastAxial > 0 ? Min(m.LeastAxial, m.Axial) : m.Axial, squash = Squash(one, law, true); s.AtLeast("Axial strength", squash, m.Axial, " kN", code == Aci ? "Table 22.4.2.1" : "EN 1992-1-1 6.1", 0); if (squash < m.Axial) return (0, 0);
        var here = Range(one, law, least, m.Axial, true); var there = Range(other, law, least, m.Axial, true); string between = least == m.Axial ? $" with {N(m.Axial)} kN" : $" with {N(least)} to {N(m.Axial)} kN", about = Flange(m.FlangeWidth, m.Thickness, m.NextWeb, m.Height) > m.Thickness ? ", about the centroid of the T section" : "";
        if (Abs(m.Moment) <= 0) s.Note("Bending strength", $"Enter the moment. Strength {N(Min(here.Low, there.Low))} kNm{between}", BendingClause(code));
        else { s.AtLeast("Bending strength, this end compressed", here.Low, Abs(m.Moment), " kNm", BendingClause(code), 0, between + about); s.AtLeast("Bending strength, other end compressed", there.Low, Abs(m.Moment), " kNm", BendingClause(code), 0, between + about); }
        return (Min(here.Low, there.Low), Max(here.High, there.High));
    }

    /// <summary>The flange as a boundary element of its own: hoops along its working width.</summary>
    private static void FlangeHoops(Sheet s, Wall m, string code, double flange, double ask)
    {
        double tf = m.FlangeThickness, dh = m.HoopDiameter, db = m.BarDiameter, leg = Area(dh);
        if (m.FlangeBars < 2 || m.FlangeLegs < 2) { s.Note("Hoops in the flange", $"Enter the bars and legs of the flange over {N(flange)} mm" + (code == Aci ? "" : $": α ωwd of {N(ask, 4)} or more"), code == Aci ? "18.10.5.2, 18.10.6.4(d)" : "EN 1998-1 5.4.3.4.2(5)"); return; }
        double[] along = Gaps(m.FlangeBars, m.FlangeLegs, Pitch(flange, m.Cover, dh, db, m.FlangeBars, "flange width")), across = Gaps(m.FlangeLayers, m.FlangeLayers, Pitch(tf, m.Cover, dh, db, m.FlangeLayers, "flange thickness")); double hx = Max(along.Max(), across.Max());
        if (code == Aci)
        {
            double bc1 = flange - 2 * m.Cover, bc2 = tf - 2 * m.Cover, fyt = Min(m.HoopFy, 690), ratio = Max(.3 * (flange * tf / (bc1 * bc2) - 1), .09) * m.Fc / fyt, k = Grade(m.Fy, 690) switch { 420 => 6, 550 => 5, _ => 4 };
            s.AtMost("Flange: distance between held bars", hx, Min(350, tf * 2 / 3), " mm", "18.10.6.4(f)"); s.AtMost("Flange: hoop spacing", m.HoopSpacing, new[] { Min(flange, tf) / 3, k * db, 150, So(hx) }.Min(), " mm", "18.10.6.4(e), Table 18.10.6.5(b)");
            s.AtLeast("Flange: hoop area across the thickness", m.FlangeLegs * leg / (m.HoopSpacing * bc1), ratio, "", "Table 18.10.6.4(g)", 5, " of s bc"); s.AtLeast("Flange: hoop area along the width", m.FlangeLayers * leg / (m.HoopSpacing * bc2), ratio, "", "Table 18.10.6.4(g)", 5, " of s bc");
            s.Add("Flange: hoop shape", bc1 <= 2 * bc2 || m.FlangeOverlap, $"one hoop up to {N(2 * bc2)} mm long, else overlapping hoops", $"{N(bc1)} mm" + (m.FlangeOverlap ? ", overlapping" : ""), "18.10.6.4(f)"); return;
        }
        bool high = code == Dch; double bo = flange - 2 * m.Cover - dh, ho = tf - 2 * m.Cover - dh, hoop = m.HoopFy / 1.15; var (omega, alpha) = Confinement(bo, ho, m.FlangeLegs, m.FlangeLayers, along, across, leg, m.HoopSpacing, hoop / m.Fcd);
        s.AtLeast("Flange: hoop volume ωwd", omega, high ? .12 : .08, "", high ? "EN 1998-1 5.5.3.4.5(10)" : "EN 1998-1 5.4.3.4.2(9)", 3); s.AtLeast("Flange: confinement α ωwd", alpha * omega, Max(0, ask), "", $"EN 1998-1 (5.20) with the flange, α {alpha:0.###}", 4);
        s.AtMost("Flange: hoop spacing", m.HoopSpacing, high ? new[] { (Min(bo, ho) - dh) / 3, 125, 6 * db }.Min() : new[] { Min(bo, ho) / 2, 175, 8 * db }.Min(), " mm", high ? "EN 1998-1 (5.32)" : "EN 1998-1 (5.18)"); s.AtMost("Flange: distance between held bars", hx, high ? 150 : 200, " mm", high ? "EN 1998-1 5.5.3.2.2(12)c" : "EN 1998-1 5.4.3.2.2(11)b");
    }
}
