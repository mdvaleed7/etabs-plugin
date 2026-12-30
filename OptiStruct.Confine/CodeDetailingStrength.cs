using System.ComponentModel;
using static System.Math;

namespace CSiNET8PluginExample1;

/// <summary>
/// Shear, laps, beam-column joints, coupling beams and flanged walls for <see cref="CodeDetailing"/>: ACI 318M-25 chapters 18, 22 and 25;
/// EN 1998-1:2004 section 5 with the shear and bond rules of EN 1992-1-1:2004 (from printed handbooks). Normal weight concrete, vertical stirrups.
/// A check whose input is left at 0 stays NOT CHECKED.
/// </summary>
internal static partial class CodeDetailing
{
    internal abstract partial class Member
    {
        [Category("7 Laps"), DisplayName("Lap length mm"), Description("0 when there is no lap or it is not decided yet.")] public double LapLength { get; set; }
        [Category("7 Laps"), DisplayName("Lap starts at mm"), Description("From the face of the joint, or for a wall from the critical section.")] public double LapFrom { get; set; }
        [Category("7 Laps"), DisplayName("Hoop spacing over the lap mm")] public double LapSpacing { get; set; }
        [Category("7 Laps"), DisplayName("Bars lapped at one place %"), Description("Eurocode only. ACI laps are taken as Class B.")] public double LapShare { get; set; } = 100;
    }
    internal sealed partial class Beam
    {
        [Category("5 Forces"), DisplayName("Clear span mm")] public double ClearSpan { get; set; }
        [Category("5 Forces"), DisplayName("Gravity shear at the support kN"), Description("With the gravity loads of the earthquake combination. ACI: with 0.2 SDS D.")] public double GravityShear { get; set; }
        [Category("5 Forces"), DisplayName("Compression kN")] public double Compression { get; set; }
        [Category("6 Eurocode"), DisplayName("ΣMRc / ΣMRb at the joints"), Description("Used when below 1.")] public double ColumnRatio { get; set; } = 1;
    }
    internal sealed partial class Column
    {
        [Category("5 Forces"), DisplayName("Smallest compression kN"), Description("In the earthquake combinations, for shear. 0 or less is taken as no compression.")] public double LeastAxial { get; set; }
        [Category("5 Forces"), DisplayName("End moment strength, top kNm"), Description("About the axis of the shear parallel to the depth. ACI: probable strength Mpr with 1.25 fy. Eurocode: MRc. Both ends 0: worked out from the bars.")] public double TopMoment { get; set; }
        [Category("5 Forces"), DisplayName("End moment strength, bottom kNm")] public double BottomMoment { get; set; }
        [Category("5 Forces"), DisplayName("Shear from the analysis kN"), Description("Parallel to the depth.")] public double Shear { get; set; }
    }
    internal sealed partial class Wall
    {
        [Category("2 Materials"), DisplayName("Web horizontal bars fy MPa"), Description("0 takes the strength of the main bars.")] public double HorizontalFy { get; set; }
        [Category("1 Section"), DisplayName("Height of the building mm"), Description("ACI hn for the dynamic shear factor.")] public double BuildingHeight { get; set; }
        [Category("1 Section"), DisplayName("Flange width at this end mm"), Description("Total width across the web. 0 for a rectangular end.")] public double FlangeWidth { get; set; }
        [Category("1 Section"), DisplayName("Flange thickness mm")] public double FlangeThickness { get; set; }
        [Category("1 Section"), DisplayName("Clear distance to the next web mm"), Description("0 when the flange has a free end.")] public double NextWeb { get; set; }
        [Category("5 Forces"), DisplayName("Smallest compression kN"), Description("For shear, Eurocode DCH.")] public double LeastAxial { get; set; }
        internal double StrongRatio { get; set; }
        [Category("6 Eurocode"), DisplayName("Spectrum corner TD s")] public double Td { get; set; } = 2;
    }

    internal sealed class Joint : Member
    {
        [Category("1 Section"), DisplayName("Column size along the beam mm")] public double ColumnDepth { get; set; }
        [Category("1 Section"), DisplayName("Column size across the beam mm")] public double ColumnWidth { get; set; }
        [Category("1 Section"), DisplayName("Beam width mm")] public double BeamWidth { get; set; }
        [Category("1 Section"), DisplayName("Beam depth mm")] public double BeamDepth { get; set; }
        [Category("1 Section"), DisplayName("Beam axis to nearest column side mm"), Description("0 when the beam is centred.")] public double Edge { get; set; }
        [Category("1 Section"), DisplayName("Beams on both sides"), Description("Off for an exterior joint.")] public bool Interior { get; set; } = true;
        [Category("1 Section"), DisplayName("Column goes on above")] public bool ColumnAbove { get; set; } = true;
        [Category("1 Section"), DisplayName("Confined by cross beams"), Description("Beams on both other faces, each at least 3/4 of the column width.")] public bool Confined { get; set; }
        [Category("3 Bars"), DisplayName("Top beam bars")] public int TopBars { get; set; }
        [Category("3 Bars"), DisplayName("Bottom beam bars")] public int BottomBars { get; set; }
        [Category("3 Bars"), DisplayName("Beam bar diameter mm")] public double BarDiameter { get; set; }
        [Category("3 Bars"), DisplayName("Column bar diameter mm")] public double ColumnBar { get; set; }
        [Category("3 Bars"), DisplayName("Column bars between the corners"), Description("On one side face along the beam.")] public int MiddleBars { get; set; }
        [Category("3 Bars"), DisplayName("Embedment of beam bars mm"), Description("Exterior joint: hooked bar from the critical section to the outside of the hook.")] public double Embedment { get; set; }
        [Category("4 Hoops"), DisplayName("Legs along the beam")] public int Legs { get; set; }
        [Category("4 Hoops"), DisplayName("Legs across the beam")] public int CrossLegs { get; set; }
        [Category("4 Hoops"), DisplayName("Hoop spacing in the joint mm")] public double Spacing { get; set; }
        [Category("4 Hoops"), DisplayName("Largest distance between held bars mm")] public double Held { get; set; }
        [Category("5 Forces"), DisplayName("Column shear kN"), Description("With the beams at their strength. 0 is on the safe side.")] public double ColumnShear { get; set; }
        [Category("5 Forces"), DisplayName("Smallest column compression kN")] public double Axial { get; set; }
    }

    internal sealed class Coupling : Member
    {
        [Category("1 Section"), DisplayName("Width mm")] public double Width { get; set; }
        [Category("1 Section"), DisplayName("Depth mm")] public double Depth { get; set; }
        [Category("1 Section"), DisplayName("Clear span mm")] public double ClearSpan { get; set; }
        [Category("3 Bars"), DisplayName("Bars in one diagonal"), Description("0 for a beam without diagonals.")] public int Bars { get; set; }
        [Category("3 Bars"), DisplayName("Layers in one diagonal")] public int Layers { get; set; } = 2;
        [Category("3 Bars"), DisplayName("Diagonal bar diameter mm")] public double BarDiameter { get; set; }
        [Category("3 Bars"), DisplayName("Angle of the diagonals °")] public double Angle { get; set; }
        [Category("4 Hoops"), DisplayName("Hoops round the whole beam"), Description("ACI 18.10.7.4(d). Off: a cage round each diagonal, (c).")] public bool Whole { get; set; }
        [Category("4 Hoops"), DisplayName("Cage size across the width mm"), Description("Outside to outside.")] public double CageWidth { get; set; }
        [Category("4 Hoops"), DisplayName("Cage size in the height mm")] public double CageDepth { get; set; }
        [Category("4 Hoops"), DisplayName("Legs across the width")] public int LegsWidth { get; set; }
        [Category("4 Hoops"), DisplayName("Legs in the height")] public int LegsDepth { get; set; }
        [Category("4 Hoops"), DisplayName("Hoop spacing mm")] public double Spacing { get; set; }
        [Category("5 Forces"), DisplayName("Design shear kN")] public double Shear { get; set; }
    }

    // ---------- ACI 318M-25 ----------
    private const double AciShear = .75, AciJoint = .85;
    private static double Root(double fc) => Min(8.3, Sqrt(fc)); // 22.5.3.1, 25.4.1.4
    private static double ShearSteel(double fyt) => Min(fyt, 420);
    private static double AciLeastAv(double fc, double b, double fyt) => Max(.062 * Sqrt(fc), .35) * b / fyt;

    internal sealed record Capacity(double Vc, double Vs, double Limit, bool Enough);
    /// <summary>Vc and Vs of 22.5 in kN. Vc is Table 22.5.5.1 (a), or (c) with its size effect when there are less than the minimum stirrups.</summary>
    internal static Capacity AciVn(double fc, double b, double d, double legs, double s, double fyt, double axial, double gross, double ratio, bool noConcrete)
    {
        double f = ShearSteel(fyt), root = Root(fc), nu = Clamp(axial * 1000 / (6 * gross), 0, .05 * fc); bool enough = legs / s >= AciLeastAv(fc, b, f) * (1 - 1e-9);
        double vc = enough ? .17 * root + nu : .66 * Min(1, Sqrt(2 / (1 + d / 250))) * Pow(ratio, 1 / 3d) * root + nu; vc = Min(vc, .42 * root) * b * d / 1000; if (noConcrete) vc = 0;
        return new(vc, legs * f * d / s / 1000, .66 * root * b * d / 1000, enough);
    }
    /// <summary>Shear strength against a design shear: 22.5.1.1, with the size limit of 22.5.1.2 and the smallest stirrups.</summary>
    private static void AciShearRows(Sheet s, string where, double shear, Capacity c, string clause)
    {
        s.AtLeast($"Shear strength {where}", AciShear * (c.Vc + Min(c.Vs, c.Limit)), shear, " kN", clause, 1, c.Vc == 0 ? " (Vc = 0)" : $" (Vc {N(c.Vc)} kN)");
        s.AtMost($"Section size for shear {where}", shear, AciShear * (c.Vc + c.Limit), " kN", "(22.5.1.2)", 1);
        s.Add($"Smallest stirrups {where}", c.Enough, "Av,min", c.Enough ? "enough" : "less", "Table 9.6.3.4, 10.6.2.2");
    }
    /// <summary>ℓd of Table 25.4.2.3, uncoated bars in normal weight concrete.</summary>
    internal static double AciDevelopment(double fc, double fy, double db, double clear, double cover, bool top)
    {
        bool good = clear >= db && cover >= db; double grade = fy <= 420 ? 1 : fy <= 550 ? 1.15 : 1.3, k = db <= 19.5 ? good ? 2.1 : 1.4 : good ? 1.7 : 1.1;
        return Max(300, fy * (top ? 1.3 : 1) * grade / (k * Root(fc)) * db);
    }
    private static void AciLap(Sheet s, Member m, double db, double ld, string where)
    {
        if (m.LapLength <= 0) { s.Note("Lap length", $"Class B: {N(Max(300, 1.3 * ld))} mm. {where}", "25.5.2.1"); return; }
        s.Add("Bar size for laps", db <= 36.5, "up to No. 36", $"{N(db, 1)} mm", "25.5.1.1"); s.AtLeast("Lap length", m.LapLength, Max(300, 1.3 * ld), " mm", "Table 25.5.2.1, Class B", 0, $" (ℓd {N(ld)} mm)");
    }

    // ---------- EN 1992-1-1 ----------
    /// <summary>VRd,s and VRd,max of (6.8) and (6.9) at the best strut angle up to the given cot θ, in kN.</summary>
    internal static (double V, double Cot) EuroVrd(double fck, double b, double z, double legs, double s, double fywd, double flattest)
    {
        double steel = legs / s * z * fywd, strut = b * z * .6 * (1 - fck / 250) * fck / 1.5, cot = Clamp(Sqrt(Max(0, strut / steel - 1)), 1, flattest);
        return (Min(steel * cot, strut / (cot + 1 / cot)) / 1000, cot);
    }
    /// <summary>VRd,c of (6.2a) and (6.2b), kN.</summary>
    internal static double EuroVrdc(double fck, double b, double d, double steel, double axial, double gross)
    {
        double k = Min(2, 1 + Sqrt(200 / d)), cp = Clamp(axial * 1000 / gross, 0, .2 * fck / 1.5), rho = Min(.02, steel / (b * d));
        return Max(.12 * k * Pow(100 * rho * fck, 1 / 3d), .035 * Pow(k, 1.5) * Sqrt(fck)) * b * d / 1000 + .15 * cp * b * d / 1000;
    }
    /// <summary>Lap length of (8.10) and (8.11) for a bar at full design stress; the cover and hoop factors α1 to α5 are taken as 1.</summary>
    internal static double EuroLap(double fck, double fy, double db, double share, bool poor)
    {
        double bond = 2.25 * (poor ? .7 : 1) * (db > 32 ? (132 - db) / 100 : 1) * .7 * Tension(Min(fck, 60)) / 1.5, basic = db / 4 * fy / 1.15 / bond, a6 = Clamp(Sqrt(share / 25), 1, 1.5);
        return new[] { a6 * basic, .3 * a6 * basic, 15 * db, 200 }.Max();
    }
    private static void EuroLaps(Sheet s, Member m, double db, bool poor, double least)
    {
        ModelWriteGuard.Require(m.LapShare is > 0 and <= 100, "Check the share of lapped bars."); double need = EuroLap(m.Fc, m.Fy, db, m.LapShare, poor);
        if (m.LapLength <= 0) { s.Note("Lap length", $"{N(need)} mm. Hoops over the lap at {N(Min(least / 4, 100))} mm or less. No welded laps in the end zones.", "EN 1992-1-1 (8.10), EN 1998-1 5.6.3"); return; }
        s.AtLeast("Lap length", m.LapLength, need, " mm", "EN 1992-1-1 (8.10), (8.11)"); Need((m.LapSpacing, "hoop spacing over the lap")); s.AtMost("Hoop spacing over the lap", m.LapSpacing, Min(least / 4, 100), " mm", "EN 1998-1 (5.51)");
    }

    private static void BeamStrength(Sheet s, Beam m, string code, double d, double pitch)
    {
        double b = m.Width, h = m.Depth, db = m.BarDiameter, bar = Area(db), legs = m.HoopLegs * Area(m.HoopDiameter), span = m.ClearSpan / 1000; bool aci = code == Aci, known = m.ClearSpan > 0; ModelWriteGuard.Require(m.GravityShear >= 0 && m.Compression >= 0 && m.ClearSpan >= 0, "Check the beam forces and clear span.");
        if (known) ModelWriteGuard.Require(2 * m.EndLength < m.ClearSpan, "The end zones are longer than the clear span.");
        if (aci)
        {
            double Mpr(int bars) { double t = bars * bar * 1.25 * m.Fy; return t * (d - t / (1.7 * m.Fc * b)) / 1e6; }
            if (!known) s.Note("Shear", "Enter the clear span and the gravity shear", "18.6.5");
            else
            {
                double quake = (Mpr(m.TopBars) + Mpr(m.BottomBars)) / span, ve = quake + m.GravityShear, away = quake + m.GravityShear * (1 - 2 * m.EndLength / m.ClearSpan); bool none = quake >= ve / 2 && m.Compression * 1000 < b * h * m.Fc / 20;
                AciShearRows(s, "in the end zone", ve, AciVn(m.Fc, b, d, legs, m.EndSpacing, m.HoopFy, m.Compression, b * h, m.BottomBars * bar / (b * d), none), "18.6.5.1, 18.6.5.2");
                AciShearRows(s, "elsewhere", away, AciVn(m.Fc, b, d, legs, m.MiddleSpacing, m.HoopFy, m.Compression, b * h, Min(m.TopThrough, m.BottomThrough) * bar / (b * d), false), "18.6.5.1, 22.5");
            }
            AciLap(s, m, db, AciDevelopment(m.Fc, m.Fy, db, pitch - db, m.Cover + m.HoopDiameter, h - m.Cover > 300), $"Outside the joints and {N(2 * h)} mm from them, hoops at {N(Min(d / 4, 100))} mm or less (18.6.3.3).");
            if (m.LapLength > 0) { Need((m.LapSpacing, "hoop spacing over the lap")); s.AtLeast("Lap away from the joint", m.LapFrom, 2 * h, " mm", "18.6.3.3"); s.AtMost("Hoop spacing over the lap", m.LapSpacing, Min(d / 4, 100), " mm", "18.6.3.3"); }
            return;
        }
        bool high = code == Dch; double fcd = m.Fcd, fyd = m.Fy / 1.15, fywd = m.HoopFy / 1.15, z = .9 * d;
        double Mrd(int bars) { double t = bars * bar * fyd; return t * (d - t / (2 * b * fcd)) / 1e6; }
        s.AtLeast("Smallest stirrup ratio", legs / (b * Max(m.EndSpacing, m.MiddleSpacing)), .08 * Sqrt(m.Fc) / m.HoopFy, "", "EN 1992-1-1 (9.4), (9.5N)", 5); s.AtMost("Stirrup spacing elsewhere", m.MiddleSpacing, .75 * d, " mm", "EN 1992-1-1 (9.6N)");
        if (!known) s.Note("Shear", "Enter the clear span and the gravity shear", "EN 1998-1 (5.8)");
        else
        {
            Need((m.ColumnRatio, "ΣMRc / ΣMRb")); double quake = (high ? 1.2 : 1) * (Mrd(m.TopBars) + Mrd(m.BottomBars)) * Min(1, m.ColumnRatio) / span, end = quake + m.GravityShear, away = quake + m.GravityShear * (1 - 2 * m.EndLength / m.ClearSpan);
            var (v, cot) = EuroVrd(m.Fc, b, z, legs, m.EndSpacing, fywd, high ? 1 : 2.5); s.AtLeast("Shear strength in the end zone", v, end, " kN", high ? "EN 1998-1 (5.8), 5.5.3.1.2(2)" : "EN 1998-1 (5.8), EN 1992-1-1 (6.8), (6.9)", 1, $" (cot θ {cot:0.##})");
            var (w, cot2) = EuroVrd(m.Fc, b, z, legs, m.MiddleSpacing, fywd, 2.5); s.AtLeast("Shear strength elsewhere", w, away, " kN", "EN 1992-1-1 (6.8), (6.9)", 1, $" (cot θ {cot2:0.##})");
            if (high)
            {
                double ratio = (m.GravityShear - quake) / end, limit = (2 + ratio) * .7 * Tension(m.Fc) / 1.5 * b * d / 1000;
                if (ratio >= -.5) s.Note("Shear reversal", $"ζ {ratio:0.##} is not below -0.5", "EN 1998-1 5.5.3.1.2(3)", NotNeeded); else s.AtMost("Shear reversal", end, limit, " kN", "EN 1998-1 (5.27)", 1, $" without inclined bars (ζ {ratio:0.##}); above it, bars both ways for half of the shear, (5.28)");
            }
        }
        EuroLaps(s, m, db, h > 250, Min(b, h));
    }

    /// <summary>Column shear along the depth, or along the width with the turned column. Without typed end moments the bars give them, which is the most the column can ask for.</summary>
    private static void ColumnShear(Sheet s, Column m, string code, string way)
    {
        double b = m.Width, h = m.Round ? b : m.Depth, d = .8 * h, gross = m.Round ? Area(b) : b * h, legs = (m.Round ? 2 : m.LegsOnWidth) * Area(m.HoopDiameter), least = Clamp(m.LeastAxial, 0, m.Axial), end = 0; bool typed = m.TopMoment > 0 && m.BottomMoment > 0;
        ModelWriteGuard.Require(m.TopMoment >= 0 && m.BottomMoment >= 0 && m.Shear >= 0, "Check the column moments and shear."); ModelWriteGuard.Require(typed || m.TopMoment + m.BottomMoment == 0, "Enter the moment strength at both ends, or at neither.");
        if (code != Aci && m.Round) { s.Note("Shear", "Round columns are not covered", "EN 1992-1-1 6.2.3"); return; }
        if (!typed) end = Range(Shape(m), LawOf(code, m, m.Round && m.Spiral, 1.25), least, m.Axial, false).High;
        double sum = typed ? m.TopMoment + m.BottomMoment : 2 * end;
        Sheet Rows(double ve)
        {
            var t = new Sheet();
            if (code == Aci)
            {
                bool none = least * 1000 < gross * m.Fc / 20;
                AciShearRows(t, "in the end zone" + way, ve, AciVn(m.Fc, b, d, legs, m.EndSpacing, m.HoopFy, least, gross, .01, none), "18.7.6.1.1, 18.7.6.2.1"); AciShearRows(t, "elsewhere" + way, ve, AciVn(m.Fc, b, d, legs, m.MiddleSpacing, m.HoopFy, least, gross, .01, false), "18.7.6.1.1, 22.5"); return t;
            }
            double fywd = m.HoopFy / 1.15, z = .9 * d; const string from = "EN 1998-1 (5.9), EN 1992-1-1 (6.8), (6.9)";
            var (v, cot) = EuroVrd(m.Fc, b, z, legs, m.EndSpacing, fywd, 2.5); t.AtLeast("Shear strength in the end zone" + way, v, ve, " kN", from, 1, $" (cot θ {cot:0.##})"); var (w, cot2) = EuroVrd(m.Fc, b, z, legs, m.MiddleSpacing, fywd, 2.5); t.AtLeast("Shear strength elsewhere" + way, w, ve, " kN", from, 1, $" (cot θ {cot2:0.##})"); return t;
        }
        var rows = Rows(Max(m.Shear, (code == Aci ? 1 : code == Dch ? 1.3 : 1.1) * sum / (m.ClearHeight / 1000))).Rows; var low = typed ? rows : Rows(m.Shear).Rows;
        // The beams can limit the end moments, so a shear from the column's own bars proves a pass but not a failure.
        for (int i = 0; i < rows.Count; i++) s.Rows.Add(rows[i].Status == Fail && low[i].Status == Pass ? rows[i] with { Required = rows[i].Required + $", with {N(end)} kNm at both ends from the bars. Enter smaller end moments if the beams limit them", Status = NotChecked } : rows[i]);
    }

    private static void ColumnStrength(Sheet s, Column m, string code, double clear)
    {
        double db = m.BarDiameter; ColumnShear(s, m, code, ""); if (!m.Round) ColumnShear(s, m.Turned(), code, ", width direction");
        if (code == Aci)
        {
            double ld = AciDevelopment(m.Fc, m.Fy, db, clear, m.Cover + m.HoopDiameter, false);
            if (1.25 * ld <= m.ClearHeight / 2) s.AtMost("Bar size for the clear height, 1.25 ℓd", 1.25 * ld, m.ClearHeight / 2, " mm", "18.7.4.3(a)"); else s.Note("Bar size for the clear height, 1.25 ℓd", $"{N(1.25 * ld)} mm is more than half of the height: use smaller bars or show Ktr of 1.2 db or more", "18.7.4.3(b)");
            AciLap(s, m, db, ld, "In the middle half of the height, with hoops as in the end zone (18.7.4.4).");
            if (m.LapLength > 0)
            {
                Need((m.LapSpacing, "hoop spacing over the lap")); double quarter = m.ClearHeight / 4; s.Add("Lap in the middle half", m.LapFrom >= quarter - 1e-6 && m.LapFrom + m.LapLength <= 3 * quarter + 1e-6, $"from {N(quarter)} to {N(3 * quarter)} mm", $"{N(m.LapFrom)} to {N(m.LapFrom + m.LapLength)} mm", "18.7.4.4");
                s.AtMost("Hoop spacing over the lap", m.LapSpacing, m.EndSpacing, " mm", "18.7.4.4", 0, " (the end zone spacing)");
            }
            return;
        }
        EuroLaps(s, m, db, false, m.Round ? m.Width : Min(m.Width, m.Depth)); if (m.LapLength > 0) s.AtLeast("One hoop leg over the lap", Area(m.HoopDiameter), m.LapSpacing * db / 50 * m.Fy / m.HoopFy, " mm²", "EN 1998-1 (5.52)", 1);
    }

    /// <summary>Flange width that works with the web: ACI 18.10.5.2, EN 1998-1 5.4.3.4.1(4).</summary>
    internal static double Flange(double width, double web, double nextWeb, double height) => width <= web ? web : web + 2 * new[] { (width - web) / 2, nextWeb > 0 ? nextWeb / 2 : double.MaxValue, .25 * height }.Min();
    /// <summary>Compression at the flanged end of a T section, uncracked, MPa.</summary>
    internal static double EdgeStress(double l, double t, double flange, double tf, double axial, double moment)
    {
        double web = l * t, extra = (flange - t) * tf, a = web + extra, y = (web * l / 2 + extra * tf / 2) / a, i = t * Pow(l, 3) / 12 + web * Pow(l / 2 - y, 2) + (flange - t) * Pow(tf, 3) / 12 + extra * Pow(tf / 2 - y, 2);
        return axial * 1000 / a + Abs(moment) * 1e6 * y / i;
    }
    /// <summary>Ωv and ωv of Table 18.10.3.3.3; hn in metres.</summary>
    internal static (double Over, double Dynamic) AciWallShear(double slender, double hn) => slender >= 2 ? (1.5, Max(1, .8 + .09 * Cbrt(hn))) : slender <= 1 ? (1, 1) : (1 + .5 * (slender - 1), 1);

    private static void AciWallStrength(Sheet s, Wall m, double vertical, double horizontal, double clear)
    {
        double l = m.Length, t = m.Thickness, slender = m.Height / l, acv = l * t, db = m.BarDiameter;
        if (slender >= 2 && m.BuildingHeight <= 0) s.Note("Design shear Ve", "Enter the height of the building for ωv", "18.10.3.3");
        else { var (over, dynamic) = AciWallShear(slender, m.BuildingHeight / 1000); s.AtLeast("Design shear Ve", m.DesignShear, over * dynamic * m.Shear, " kN", "Table 18.10.3.3.3", 1, $" (Ωv {over:0.##} x ωv {dynamic:0.##} x the shear of the analysis; Ωo is also allowed as the limit)"); }
        double alpha = slender >= 2 ? .17 : slender <= 1.5 ? .25 : .25 - .08 * (slender - 1.5) / .5, phi = slender >= 2 ? .75 : .6, root = Root(m.Fc);
        double vn = (alpha * root + horizontal * ShearSteel(m.HorizontalFy > 0 ? m.HorizontalFy : m.Fy)) * acv / 1000;
        s.AtLeast("Shear strength of the wall", phi * vn, m.DesignShear, " kN", slender >= 2 ? "(18.10.4.1), φ 0.75" : "(18.10.4.1), φ 0.60 (21.2.4.1)", 1); s.AtMost("Section size for shear", m.DesignShear, phi * .66 * root * acv / 1000, " kN", "18.10.4.4, αsh 1.0", 1);
        if (slender <= 2) s.AtLeast("Vertical ratio against horizontal", vertical, horizontal, "", "18.10.4.3", 5);
        double region = Min(m.StoreyHeight, 6000), ld = AciDevelopment(m.Fc, m.Fy, db, clear, m.Cover + m.HoopDiameter, false); AciLap(s, m, db, ld, $"Not in the boundary within {N(region)} mm above the critical section and {N(ld)} mm below it (18.10.2.3).");
        if (m.LapLength > 0) s.AtLeast("Boundary laps above the critical section", m.LapFrom, region, " mm", "18.10.2.3(c)");
    }

    /// <summary>ε of (5.25), or γRd MRd / MEd of (5.26) for a squat wall, both up to q.</summary>
    internal static double EuroWallShear(bool high, double slender, double q, double momentRatio, double t1, double tc, double td)
    {
        if (!high) return 1.5; double strong = 1.2 / momentRatio, drop = t1 <= tc ? 1 : t1 <= td ? t1 / tc : t1 * t1 / (tc * td);
        return slender <= 2 ? Min(q, strong) : Max(1.5, Min(q, q * Sqrt(Pow(strong / q, 2) + .1 * drop * drop)));
    }
    private static void EuroWallStrength(Sheet s, Wall m, bool high, double vertical, double horizontal, double nu)
    {
        double l = m.Length, t = m.Thickness, fcd = m.Fcd, fyd = m.Fy / 1.15, web = (m.HorizontalFy > 0 ? m.HorizontalFy : m.Fy) / 1.15, z = .8 * l, slender = m.Height / l;
        EuroLaps(s, m, m.BarDiameter, false, t);
        if (m.Shear <= 0 || m.DesignShear <= 0) { s.Note("Shear", "Enter the shear of the analysis and the design shear", high ? "EN 1998-1 5.5.2.4, 5.5.3.4" : "EN 1998-1 5.4.2.4"); return; }
        Need((m.Td, "corner period TD")); double factor = EuroWallShear(high, slender, m.Q0, m.StrongRatio, m.T1, m.Tc, m.Td), ve = m.DesignShear;
        s.AtLeast("Design shear VEd", ve, factor * m.Shear, " kN", !high ? "EN 1998-1 5.4.2.4(7)" : slender <= 2 ? "EN 1998-1 (5.26)" : "EN 1998-1 (5.24), (5.25)", 1, $" ({factor:0.##} x the shear of the analysis)");
        if (!high) { var (v, cot) = EuroVrd(m.Fc, t, z, horizontal * t, 1, web, 2.5); s.AtLeast("Shear strength of the wall", v, ve, " kN", "EN 1992-1-1 (6.8), (6.9)", 1, $" (cot θ {cot:0.##}, z 0.8 lw)"); return; }
        double strut = .4 * t * z * .6 * (1 - m.Fc / 250) * fcd / 2 / 1000, least = Max(0, m.LeastAxial) * 1000, alpha = Abs(m.Moment) * 1000 / (ve * l), steel = horizontal * web * t * z / 1000;
        s.AtLeast("Web crushing in the critical region", strut, ve, " kN", "EN 1998-1 5.5.3.4.2(1) b", 1);
        if (alpha >= 2) s.AtLeast("Shear strength of the wall", steel, ve, " kN", "EN 1998-1 5.5.3.4.3(2)", 1, $" (αs {alpha:0.##})");
        else
        {
            double concrete = EuroVrdc(m.Fc, t, .9 * l, 0, least / 1000, l * t); s.AtLeast("Shear strength of the wall", concrete + .75 * horizontal * web * t * alpha * l / 1000, ve, " kN", "EN 1998-1 (5.38)", 1, $" (αs {alpha:0.##})");
            s.AtLeast("Vertical web steel for the struts", vertical * fyd * t * z / 1000 + least / 1000, steel, " kN", "EN 1998-1 (5.39)", 1);
        }
        // Sliding, vertical web bars only, smooth joint, neutral axis from the axial force and the web steel.
        double bars = vertical * t * Max(0, l - 2 * m.BoundaryLength), xi = Min(1, nu + vertical * fyd / fcd), dowel = Min(1.3 * bars * Sqrt(fcd * fyd), .25 * fyd * bars), friction = Min(.6 * ((bars * fyd + least) * xi + Abs(m.Moment) * 1e6 / z), .3 * (1 - m.Fc / 250) * fcd * xi * l * t);
        s.AtLeast("Sliding at construction joints", (dowel + friction) / 1000, ve, " kN", "EN 1998-1 (5.40) to (5.43)", 1, " (friction 0.6)");
        s.AtLeast("Vertical ratio across construction joints", vertical, Max(.0025, (1.3 * .7 * Tension(m.Fc) / 1.5 - least / (l * t)) / (fyd * (1 + 1.5 * Sqrt(fcd / fyd)))), "", "EN 1998-1 (5.47)", 5);
    }

    internal static Row[] Check(string code, Joint m)
    {
        Common(m, code); Need((m.ColumnDepth, "column size along the beam"), (m.ColumnWidth, "column size across the beam"), (m.BeamWidth, "beam width"), (m.BeamDepth, "beam depth"), (m.TopBars, "top beam bars"), (m.BarDiameter, "beam bar"), (m.ColumnBar, "column bar"), (m.Legs, "legs along the beam"), (m.CrossLegs, "legs across the beam"), (m.Spacing, "hoop spacing"), (m.Held, "distance between held bars"));
        ModelWriteGuard.Require(m.BottomBars >= 0 && m.MiddleBars >= 0 && m.ColumnShear >= 0 && m.Edge >= 0 && m.Edge <= m.ColumnWidth / 2 && m.Axial >= 0 && m.Embedment >= 0, "Check the bars, the beam position and the forces."); if (m.Interior) Need((m.BottomBars, "bottom beam bars"));
        var s = new Sheet(); double hc = m.ColumnDepth, bc = m.ColumnWidth, bw = m.BeamWidth, db = m.BarDiameter, leg = Area(m.HoopDiameter), top = m.TopBars * Area(db), bottom = m.BottomBars * Area(db), side = m.Edge > 0 ? m.Edge : bc / 2, inB = bc - 2 * m.Cover, inH = hc - 2 * m.Cover;
        if (code == Aci)
        {
            int grade = Grade(m.Fy, 550); double width = bw >= bc ? bc : Min(Min(bw + hc, 2 * side), bc), aj = width * hc, factor = (m.ColumnAbove, m.Interior, m.Confined) switch { (true, true, true) => 1.7, (true, true, false) => 1.3, (true, false, true) or (false, true, true) => 1.3, (true, false, false) or (false, true, false) => 1, (false, false, true) => 1, _ => .7 };
            double vu = 1.25 * m.Fy * (top + (m.Interior ? bottom : 0)) / 1000 - m.ColumnShear; s.AtLeast("Joint shear strength", AciJoint * factor * Root(m.Fc) * aj / 1000, vu, " kN", "Table 18.8.4.3, φ 0.85", 1, $" ({factor:0.0} √f'c Aj, width {N(width)} mm)");
            if (m.Interior) s.AtLeast("Joint depth for the beam bars", hc, Max((grade == 420 ? 20 : 26) * db, m.BeamDepth / 2), " mm", "18.8.2.3");
            else
            {
                double hook = new[] { m.Fy * db / (5.4 * Root(m.Fc)), 8 * db, 150 }.Max(); s.AtLeast("Joint depth", hc, m.BeamDepth / 2, " mm", "18.8.2.3");
                if (m.Embedment > 0) s.AtLeast("Hooked beam bars", m.Embedment, hook, " mm", "(18.8.5.1)", 0, " in the confined core"); else s.Note("Hooked beam bars", $"{N(hook)} mm in the confined core, hooks turned into the joint", "(18.8.5.1)");
            }
            double relief = m.Confined ? .5 : 1, fyt = Min(m.HoopFy, 690), need = relief * Max(.3 * (hc * bc / (inB * inH) - 1), .09) * m.Fc / fyt, limit = m.Confined ? 150 : new[] { Min(hc, bc) / 4, (grade == 420 ? 6 : 5) * m.ColumnBar, So(m.Held) }.Min(); const string table = "18.8.3, Table 18.7.5.4 (a), (b)";
            s.AtLeast("Hoop area along the beam", m.Legs * leg / (m.Spacing * inB), need, "", table, 5, " of s bc"); s.AtLeast("Hoop area across the beam", m.CrossLegs * leg / (m.Spacing * inH), need, "", table, 5, " of s bc"); s.AtMost("Hoop spacing in the joint", m.Spacing, limit, " mm", m.Confined ? "18.8.3.2" : "18.8.3.1, 18.7.5.3");
            if (m.Axial * 1000 > .3 * hc * bc * m.Fc || m.Fc > 70) s.Note("Hoop area for a heavy column", "Also Table 18.7.5.4 (c): use the column check", "18.8.3.1"); return [.. s.Rows];
        }
        bool high = code == Dch; Materials(s, m, code); double fcd = m.Fcd, fyd = m.Fy / 1.15, fywd = m.HoopFy / 1.15, fctm = Tension(m.Fc), fctd = .7 * fctm / 1.5, nu = m.Axial * 1000 / (hc * bc * fcd), hjc = hc - 2 * (m.Cover + m.HoopDiameter) - m.ColumnBar, hjw = m.BeamDepth - 2 * (m.Cover + m.HoopDiameter) - db; ModelWriteGuard.Require(hjc > 0 && hjw > 0 && nu < 1, "Check the joint size, the cover and the column force.");
        // (5.50): bars through or into the joint.
        double mu = Curvature(m.Q0, m.T1, m.Tc, m.ClassB), dBeam = hjw + db + m.Cover + m.HoopDiameter - db / 2, under = bottom / (bw * dBeam), most = under + .0018 / (mu * fyd / 2e5) * fcd / fyd, bond = 7.5 * fctm / ((high ? 1.2 : 1) * fyd) * (1 + .8 * nu) / (m.Interior ? 1 + .75 * (high ? 1 : 2 / 3d) * under / most : 1);
        s.AtMost(m.Interior ? "Beam bar diameter through the joint" : "Beam bar diameter into the joint", db, bond * hc, " mm", m.Interior ? "EN 1998-1 (5.50a)" : "EN 1998-1 (5.50b)", 1, m.Interior ? "" : " (else longer beam, plates or added hoops, 5.6.2.2(3))");
        s.Add("Column bar between the corners", m.MiddleBars >= 1, "1 on each side", $"{m.MiddleBars}", high ? "EN 1998-1 5.5.3.3(9)P" : "EN 1998-1 5.4.3.3(3)P");
        {
            double small = Min(bc, hc) - 2 * m.Cover - m.HoopDiameter, column = new[] { small / 2, 175, 8 * m.ColumnBar }.Min(); s.AtMost("Hoop spacing in the joint", m.Spacing, m.Confined ? Min(2 * column, 150) : column, " mm", high ? "EN 1998-1 5.5.3.3(7), (8)" : "EN 1998-1 5.4.3.3(1), (2)");
        }
        if (!high)
        {
            s.Note("Joint shear", "No calculation for DCM: the hoops of the column critical region go through the joint", "EN 1998-1 5.4.3.3", NotNeeded); return [.. s.Rows];
        }
        double vj = 1.2 * (top + (m.Interior ? bottom : 0)) * fyd / 1000 - m.ColumnShear, eta = .6 * (1 - m.Fc / 250), bj = bc > bw ? Min(bc, bw + .5 * hc) : Min(bw, bc + .5 * hc), strut = nu >= eta ? 0 : (m.Interior ? 1 : .8) * eta * fcd * Sqrt(1 - nu / eta) * bj * hjc / 1000;
        s.AtLeast("Joint strut", strut, vj, " kN", m.Interior ? "EN 1998-1 (5.33)" : "EN 1998-1 (5.33), 80 %", 1, $" (bj {N(bj)} mm)");
        double hoops = m.Legs * leg * Max(1, Floor(hjw / m.Spacing)), stress = vj * 1000 / (bj * hjc), exact = Max(0, stress * stress / (fctd + nu * fcd) - fctd) * bj * hjw / fywd, truss = m.Interior ? 1.2 * (top + bottom) * fyd * (1 - .8 * nu) / fywd : 1.2 * Max(top, bottom) * fyd * (1 - .8 * nu) / fywd, ash = Min(exact, truss);
        s.AtLeast("Hoop area in the joint", hoops, ash, " mm²", exact <= truss ? "EN 1998-1 (5.35)" : m.Interior ? "EN 1998-1 (5.36a)" : "EN 1998-1 (5.36b)"); s.AtLeast("Column bars between the corners", 2 * m.MiddleBars * Area(m.ColumnBar), 2 / 3d * ash * hjc / hjw, " mm²", "EN 1998-1 (5.37)");
        s.AtLeast("Hoop diameter", m.HoopDiameter, 6, " mm", "EN 1998-1 5.5.3.3(3)", 1); return [.. s.Rows];
    }

    internal static Row[] Check(string code, Coupling m)
    {
        Common(m, code); Need((m.Width, "width"), (m.Depth, "depth"), (m.ClearSpan, "clear span"), (m.Shear, "design shear")); ModelWriteGuard.Require(m.Bars >= 0, "Check the diagonal bars.");
        var s = new Sheet(); double b = m.Width, h = m.Depth, ratio = m.ClearSpan / h, acw = b * h, root = Root(m.Fc), diagonal = m.Bars * Area(m.BarDiameter), leg = Area(m.HoopDiameter); bool aci = code == Aci, high = code == Dch; Materials(s, m, code);
        double fctd = aci ? 0 : .7 * Tension(m.Fc) / 1.5, d = h - m.Cover - m.HoopDiameter - 10; // 20 mm flexural bars assumed for (5.48)
        bool must = aci ? ratio < 2 && m.Shear * 1000 >= .33 * root * acw : ratio < 3 && m.Shear * 1000 > fctd * b * d, may = aci ? ratio < 4 : ratio < 3;
        string clause = aci ? must ? "18.10.7.2" : may ? "18.10.7.3" : "18.10.7.1" : "EN 1998-1 5.5.3.5(2)", facts = $"ln/h {ratio:0.##}, shear stress {m.Shear * 1000 / acw:0.##} MPa"; if (code == Dcm) s.Note("Ductility class", "The coupling beam rules are for DCH; used here for DCM on the safe side", "EN 1998-1 5.5.3.5", NotNeeded);
        if (must) s.Add("Diagonal bars", m.Bars > 0, "needed", (m.Bars > 0 ? $"{m.Bars} in each diagonal" : "none") + ", " + facts, clause); else s.Rows.Add(new("Diagonal bars", may ? "allowed, not needed" : "design as a beam", facts, clause, NotNeeded));
        if (m.Bars == 0)
        {
            if (!must) s.Note("Beam bars, hoops and shear", "Use the beam check" + (aci && may ? $"; hoops all along at {N(Min((Grade(m.Fy, 690) == 420 ? 6 : m.Fy <= 550 ? 5 : 4), 6))} bar diameters or 150 mm (Table 18.10.7.4)" : ""), aci ? "18.6" : "EN 1998-1 5.5.3.1"); return [.. s.Rows];
        }
        Need((m.BarDiameter, "diagonal bar"), (m.Angle, "angle")); ModelWriteGuard.Require(m.Angle < 60, "Check the angle of the diagonals."); double sin = Sin(m.Angle * PI / 180);
        double steepest = Atan(h / m.ClearSpan) * 180 / PI; s.Add("Angle of the diagonals", m.Angle < steepest, $"below {steepest:0.#}°, the corners of the beam", $"{m.Angle:0.#}°", "geometry");
        if (aci)
        {
            s.AtLeast("Shear strength of the diagonals", AciJoint * Min(2 * diagonal * m.Fy * sin, .83 * root * acw) / 1000, m.Shear, " kN", "(18.10.7.4), φ 0.85", 1); s.Add("Bars in each diagonal", m.Bars >= 4 && m.Layers >= 2, "4 in 2 layers", $"{m.Bars} in {m.Layers}", "18.10.7.4(b)");
            Need((m.LegsWidth, "legs across the width"), (m.LegsDepth, "legs in the height"), (m.Spacing, "hoop spacing")); int grade = Grade(m.Fy, 690); double fyt = Min(m.HoopFy, 690); s.AtMost("Hoop spacing", m.Spacing, Min(150, (grade == 420 ? 6 : grade == 550 ? 5 : 4) * m.BarDiameter), " mm", "Table 18.10.7.4");
            double w = m.Whole ? b - 2 * m.Cover : m.CageWidth, t = m.Whole ? h - 2 * m.Cover : m.CageDepth; Need((w, "cage width"), (t, "cage depth"));
            if (!m.Whole) { s.AtLeast("Cage across the width", w, b / 2, " mm", "18.10.7.4(c)"); s.AtLeast("Cage in the height", t, b / 5, " mm", "18.10.7.4(c)"); }
            else { s.AtMost("Distance between legs in the height", (h - 2 * m.Cover - m.HoopDiameter) / Max(1, m.LegsWidth - 1), 200, " mm", "18.10.7.4(d)"); s.AtMost("Distance between legs across the width", (b - 2 * m.Cover - m.HoopDiameter) / Max(1, m.LegsDepth - 1), 200, " mm", "18.10.7.4(d)"); }
            // Ag of a cage has the cover on all four sides.
            double ag = m.Whole ? acw : (w + 2 * m.Cover) * (t + 2 * m.Cover), need = Max(.09, .3 * (ag / (w * t) - 1)) * m.Fc / fyt; string from = m.Whole ? "18.10.7.4(d)" : "18.10.7.4(c)";
            s.AtLeast("Hoop area, legs across the width", m.LegsWidth * leg / (m.Spacing * t), need, "", from, 5, " of s bc"); s.AtLeast("Hoop area, legs in the height", m.LegsDepth * leg / (m.Spacing * w), need, "", from, 5, " of s bc");
            s.Note("Into the wall", $"Each diagonal bar develops 1.25 fy in the wall: {N(1.25 * AciDevelopment(m.Fc, m.Fy, m.BarDiameter, m.BarDiameter, m.BarDiameter, false))} mm straight", "18.10.2.5"); if (!m.Whole) s.Note("Steel round the cages", "0.002 bw s in each direction at 300 mm or less", "18.10.7.4(c)"); return [.. s.Rows];
        }
        double fyd = m.Fy / 1.15; s.AtLeast("Shear strength of the diagonals", 2 * diagonal * fyd * sin / 1000, m.Shear, " kN", "EN 1998-1 (5.49)", 1); if (m.CageWidth > 0) s.AtLeast("Cage across the width", m.CageWidth, b / 2, " mm", "EN 1998-1 5.5.3.5(3) b"); else s.Note("Cage across the width", $"at least {N(b / 2)} mm", "EN 1998-1 5.5.3.5(3) b");
        s.Note("Into the wall", $"Anchorage {N(1.5 * EuroLap(m.Fc, m.Fy, m.BarDiameter, 25, false))} mm, which is 50 % more than EN 1992-1-1", "EN 1998-1 5.5.3.5(3)"); s.Note("Hoops round the diagonals", $"Against buckling, as in a DCH column: {N(Min(125, 6 * m.BarDiameter))} mm or less", "EN 1998-1 5.5.3.2.2(12)"); return [.. s.Rows];
    }
}
