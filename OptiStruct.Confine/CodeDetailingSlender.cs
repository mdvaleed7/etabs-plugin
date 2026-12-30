using System.ComponentModel;
using static System.Math;

namespace CSiNET8PluginExample1;

/// <summary>
/// Second-order moments of columns for <see cref="CodeDetailing"/>: moment magnification of ACI 318M-25 6.2.5 and 6.6.4;
/// slenderness limit, imperfections and nominal curvature of EN 1992-1-1 5.2, 5.8.3 and 5.8.8 (from printed handbooks).
/// </summary>
internal static partial class CodeDetailing
{
    internal const string Included = "INCLUDED";
    internal sealed partial class Column
    {
        [Category("8 Slenderness"), DisplayName("Typed moments hold second-order effects"), Description("On: from a P-Delta analysis that also bends the column between its ends. Off: the moments are first-order and are enlarged here.")] public bool SecondOrder { get; set; }
        [Category("8 Slenderness"), DisplayName("Braced against sway"), Description("By walls or bracing. ACI 6.6.4.3: storey stability index Q up to 0.05.")] public bool Braced { get; set; }
        [Category("8 Slenderness"), DisplayName("Effective length factor, bending along the depth"), Description("Times the clear height. 0 for a braced column takes 1.0. A column that sways needs 1.0 or more.")] public double DepthFactor { get; set; }
        [Category("8 Slenderness"), DisplayName("Effective length factor, bending along the width")] public double WidthFactor { get; set; }
        [Category("8 Slenderness"), DisplayName("Smaller end moment, along the depth kNm"), Description("Negative when the column bends in double curvature. Blank takes a constant moment, on the safe side.")] public double? DepthSmaller { get; set; }
        [Category("8 Slenderness"), DisplayName("Smaller end moment, along the width kNm")] public double? WidthSmaller { get; set; }
        [Category("8 Slenderness"), DisplayName("Storey stability index Q"), Description("ACI, column that sways, first-order moments: ΣPu Δo / (Vus lc). 0 when sway is already in the moments.")] public double Stability { get; set; }
        [Category("8 Slenderness"), DisplayName("Sway is already in the moments"), Description("The building was analysed with P-Delta. Only the bending between the ends is added here.")] public bool SwayIncluded { get; set; }
        [Category("8 Slenderness"), DisplayName("Sustained share of the axial force"), Description("ACI βdns.")] public double Sustained { get; set; } = .6;
        [Category("8 Slenderness"), DisplayName("Effective creep ratio"), Description("Eurocode φef.")] public double Creep { get; set; } = 2;
    }

    /// <summary>Full holds the smallest eccentricity or the imperfection, Plain does not: codes ask for them in one direction at a time. NaN when the column buckles.</summary>
    internal sealed record Enlarged(double Full, double Plain, double Slender, double Limit, string Note);

    /// <summary>ACI 318M-25: kN, mm, MPa in; kNm out. Ratio is the smaller end moment over the larger one, negative in double curvature.</summary>
    internal static Enlarged AciSecond(double fc, double axial, double moment, double ratio, double k, double height, double h, double gyration, double inertia, double steel, bool braced, double sustained, double sway)
    {
        double slender = k * height / gyration, limit = braced ? Min(40, 34 - 12 * ratio) : 22, m2 = moment * sway, least = axial * (15 + .03 * h) / 1000; string moved = sway > 1 ? $", sway x {sway:0.###}" : "";
        if (slender <= limit) return new(m2, m2, slender, limit, "not slender" + moved);
        // The ends hold still in this step, so a swaying column is not longer than its height (6.6.4.6.4).
        double ec = 4700 * Sqrt(fc), ei = Max(.4 * ec * inertia, .2 * ec * inertia + 2e5 * steel) / (1 + sustained), pc = PI * PI * ei / Pow((braced ? k : Min(k, 1)) * height, 2) / 1000;
        if (axial >= .75 * pc) return new(double.NaN, double.NaN, slender, limit, $"Pu is above 0.75 Pc = {N(.75 * pc)} kN");
        double Grow(double cm) => Max(1, cm / (1 - axial / (.75 * pc))); double cm = .6 + .4 * ratio, plain = Grow(cm) * m2;
        return new(Max(plain, Grow(least > m2 ? 1 : cm) * least), plain, slender, limit, $"Pc {N(pc)} kN, δ {Grow(cm):0.###}{moved}");
    }

    /// <summary>EN 1992-1-1 (5.13N) and nominal curvature (5.33) to (5.37).</summary>
    internal static Enlarged EuroSecond(double fck, double fcd, double fyd, double axial, double moment, double? ratio, double length, double h, double gyration, double area, double steel, double d, bool braced, double creep)
    {
        double slender = length / gyration, n = axial * 1000 / (area * fcd), omega = steel * fyd / (area * fcd), c = braced && ratio is { } r ? 1.7 - r : .7, limit = 20 / (1 + .2 * creep) * Sqrt(1 + 2 * omega) * c / Sqrt(n);
        double tilt = axial * length / 400 / 1000, e0 = axial * Max(h / 30, 20) / 1000, small = moment * (ratio ?? 1), second = 0; string note = "not slender";
        if (slender > limit)
        {
            double kr = Clamp((1 + omega - n) / (1 + omega - .4), 0, 1), creeping = Max(1, 1 + (.35 + fck / 200 - slender / 150) * creep), e2 = kr * creeping * fyd / 2e5 / (.45 * d) * length * length / 10; second = axial * e2 / 1000; note = $"e2 {e2:0.#} mm, Kr {kr:0.##}, Kφ {creeping:0.##}, M2 {N(second, 1)} kNm";
        }
        // Ends that move carry the largest first-order moment together with M2.
        double With(double extra) { double large = moment + extra, other = small + extra, middle = braced ? Max(.6 * large + .4 * other, .4 * large) : large; return Max(Max(large, middle + second), other + second / 2); }
        return new(Max(With(tilt), e0), With(0), slender, limit, note);
    }

    /// <summary>Moments to design for, parallel to the depth and to the width.</summary>
    private static (Enlarged X, Enlarged Y)? Second(Sheet s, Column m, string code, double x, double y)
    {
        const string name = "Slenderness"; string clause = code == Aci ? "6.2.5, 6.6.4" : "EN 1992-1-1 5.8.3, 5.8.8";
        if (m.SecondOrder) { s.Note(name, "Second-order effects are in the typed moments", clause, NotNeeded); return null; }
        ModelWriteGuard.Require(m.DepthFactor is >= 0 and <= 20 && m.WidthFactor is >= 0 and <= 20 && m.Stability is >= 0 and < 1 && m.Sustained is >= 0 and <= 1 && m.Creep is >= 0 and <= 5, "Check the slenderness inputs.");
        if (!m.Braced && (Min(m.DepthFactor, m.WidthFactor) < 1 && !(m.Round && m.DepthFactor >= 1))) { s.Note(name, "Tick braced, or enter effective length factors of 1.0 or more for a column that sways, or tick that the moments hold second-order effects", clause); return null; }
        if (!m.Braced && code == Aci && !m.SwayIncluded && m.Stability == 0) { s.Note(name, "The column sways: enter the storey stability index Q, or tick that sway is already in the moments", "6.6.4.6"); return null; }
        double sway = m.Braced || code != Aci || m.SwayIncluded ? 1 : 1 / (1 - m.Stability); if (sway > 1.4) { s.Rows.Add(new(name, "at most 1.4", $"sway enlarges the moments by {sway:0.##}: stiffen the storey", "6.2.5.3", Fail)); return null; }
        Enlarged One(Column c, double moment, double? smaller, double factor, string way)
        {
            var shape = Shape(c); double h = c.Round ? c.Width : c.Depth, i = code == Aci ? (c.Round ? .25 : .3) * h : c.Round ? h / 4 : h / Sqrt(12), k = factor > 0 ? factor : 1, steel = shape.Bars.Sum(b => b.Area), around = shape.Bars.Sum(b => b.Area * Pow(b.At - h / 2, 2)), inertia = c.Round ? PI * Pow(h, 4) / 64 : c.Width * Pow(h, 3) / 12;
            ModelWriteGuard.Require(smaller is not { } v || Abs(v) <= moment + 1e-9, "The smaller end moment is larger than the design moment."); double? ratio = moment > 0 ? smaller / moment : null;
            // Bars along the sides too: h/2 plus their radius of gyration instead of the outer bar.
            var e = code == Aci ? AciSecond(c.Fc, c.Axial, moment, ratio ?? 1, k, c.ClearHeight, h, i, inertia, around, c.Braced, c.Sustained, sway) : EuroSecond(c.Fc, c.Fcd, c.Fy / 1.15, c.Axial, moment, ratio, k * c.ClearHeight, h, i, shape.Gross, steel, h / 2 + Sqrt(around / steel), c.Braced, c.Creep);
            s.Rows.Add(new(name + way, $"up to {e.Limit:0.#} no second-order moment", $"{e.Slender:0.#}: {e.Note}", clause, double.IsNaN(e.Full) ? Fail : e.Slender > e.Limit ? Included : NotNeeded)); return e;
        }
        if (m.Round) { double both = Sqrt(x * x + y * y); var one = One(m, both, y > 0 ? null : m.DepthSmaller, m.DepthFactor, ""); return (one, one); }
        return (One(m, x, m.DepthSmaller, m.DepthFactor, ", parallel to the depth"), One(m.Turned(), y, m.WidthSmaller, m.WidthFactor, ", parallel to the width"));
    }
}
