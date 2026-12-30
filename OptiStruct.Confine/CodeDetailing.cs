using System.ComponentModel;
using static System.Math;

namespace CSiNET8PluginExample1;

/// <summary>
/// Reinforcement detailing of earthquake-resisting beams, columns and walls: ACI 318M-25 chapter 18 (special systems) and
/// EN 1998-1:2004 section 5 with the minimum steel of EN 1992-1-1:2004 (read from a printed handbook, not from the standard).
/// Shear, laps, joints, coupling beams and flanges are in CodeDetailingStrength.cs. Bending strength is in CodeDetailingBending.cs.
/// </summary>
internal static partial class CodeDetailing
{
    internal const string Aci = "ACI 318M-25, special", Dcm = "EN 1998-1, DCM", Dch = "EN 1998-1, DCH";
    internal const string Pass = "PASS", Fail = "FAIL", NotChecked = "NOT CHECKED", NotNeeded = "NOT NEEDED";
    internal static readonly string[] Codes = [Aci, Dcm, Dch];
    internal sealed record Row(string Check, string Required, string Provided, string Clause, string Status);

    internal abstract partial class Member
    {
        [Category("1 Section"), DisplayName("Mark")] public string Mark { get; set; } = "";
        [Category("1 Section"), DisplayName("Cover to hoop mm")] public double Cover { get; set; }
        [Category("2 Materials"), DisplayName("Concrete f'c or fck MPa"), Description("Cylinder strength.")] public double Fc { get; set; }
        [Category("2 Materials"), DisplayName("Main bars fy MPa")] public double Fy { get; set; }
        [Category("2 Materials"), DisplayName("Hoops fy MPa")] public double HoopFy { get; set; }
        [Category("4 Hoops"), DisplayName("Hoop diameter mm")] public double HoopDiameter { get; set; }
        [Category("6 Eurocode"), DisplayName("Basic behaviour factor q0")] public double Q0 { get; set; }
        [Category("6 Eurocode"), DisplayName("First period T1 s")] public double T1 { get; set; }
        [Category("6 Eurocode"), DisplayName("Spectrum corner TC s")] public double Tc { get; set; }
        [Category("6 Eurocode"), DisplayName("Main bars are class B")] public bool ClassB { get; set; }
    }

    internal sealed partial class Beam : Member
    {
        [Category("1 Section"), DisplayName("Width mm")] public double Width { get; set; }
        [Category("1 Section"), DisplayName("Depth mm")] public double Depth { get; set; }
        [Category("3 Bars"), DisplayName("Top bars at support")] public int TopBars { get; set; }
        [Category("3 Bars"), DisplayName("Bottom bars at support")] public int BottomBars { get; set; }
        [Category("3 Bars"), DisplayName("Top bars full length")] public int TopThrough { get; set; }
        [Category("3 Bars"), DisplayName("Bottom bars full length")] public int BottomThrough { get; set; }
        [Category("3 Bars"), DisplayName("Bar diameter mm"), Description("One diameter, one layer top and bottom.")] public double BarDiameter { get; set; }
        [Category("4 Hoops"), DisplayName("Hoop legs across the width")] public int HoopLegs { get; set; }
        [Category("4 Hoops"), DisplayName("First hoop from support mm")] public double FirstHoop { get; set; }
        [Category("4 Hoops"), DisplayName("End zone length mm")] public double EndLength { get; set; }
        [Category("4 Hoops"), DisplayName("Spacing in end zone mm")] public double EndSpacing { get; set; }
        [Category("4 Hoops"), DisplayName("Spacing elsewhere mm")] public double MiddleSpacing { get; set; }
    }

    internal sealed partial class Column : Member
    {
        [Category("1 Section"), DisplayName("Round")] public bool Round { get; set; }
        [Category("1 Section"), DisplayName("Width or diameter mm")] public double Width { get; set; }
        [Category("1 Section"), DisplayName("Depth mm")] public double Depth { get; set; }
        [Category("1 Section"), DisplayName("Clear height mm")] public double ClearHeight { get; set; }
        [Category("3 Bars"), DisplayName("Bars on width face"), Description("Corner bars included. For a round column, all the bars.")] public int BarsOnWidth { get; set; }
        [Category("3 Bars"), DisplayName("Bars on depth face"), Description("Corner bars included.")] public int BarsOnDepth { get; set; }
        [Category("3 Bars"), DisplayName("Bar diameter mm")] public double BarDiameter { get; set; }
        [Category("4 Hoops"), DisplayName("Legs holding the width face"), Description("Hoop and tie legs parallel to the depth.")] public int LegsOnWidth { get; set; }
        [Category("4 Hoops"), DisplayName("Legs holding the depth face"), Description("Hoop and tie legs parallel to the width.")] public int LegsOnDepth { get; set; }
        [Category("4 Hoops"), DisplayName("Spiral")] public bool Spiral { get; set; }
        [Category("4 Hoops"), DisplayName("End zone length mm")] public double EndLength { get; set; }
        [Category("4 Hoops"), DisplayName("Spacing in end zone mm")] public double EndSpacing { get; set; }
        [Category("4 Hoops"), DisplayName("Spacing elsewhere mm")] public double MiddleSpacing { get; set; }
        [Category("5 Forces"), DisplayName("Largest compression kN"), Description("ACI: Pu with earthquake. Eurocode: NEd of the seismic design situation.")] public double Axial { get; set; }
        [Category("6 Eurocode"), DisplayName("At the column base")] public bool AtBase { get; set; }
    }

    internal sealed partial class Wall : Member
    {
        [Category("1 Section"), DisplayName("Length mm")] public double Length { get; set; }
        [Category("1 Section"), DisplayName("Thickness mm")] public double Thickness { get; set; }
        [Category("1 Section"), DisplayName("Height above critical section mm")] public double Height { get; set; }
        [Category("1 Section"), DisplayName("Clear storey height mm")] public double StoreyHeight { get; set; }
        [Category("1 Section"), DisplayName("Storeys above critical section")] public int Storeys { get; set; }
        [Category("3 Bars"), DisplayName("Web layers")] public int Curtains { get; set; }
        [Category("3 Bars"), DisplayName("Web vertical diameter mm")] public double VerticalDiameter { get; set; }
        [Category("3 Bars"), DisplayName("Web vertical spacing mm")] public double VerticalSpacing { get; set; }
        [Category("3 Bars"), DisplayName("Web horizontal diameter mm")] public double HorizontalDiameter { get; set; }
        [Category("3 Bars"), DisplayName("Web horizontal spacing mm")] public double HorizontalSpacing { get; set; }
        [Category("3 Bars"), DisplayName("Boundary bars along length")] public int BarsAlong { get; set; }
        [Category("3 Bars"), DisplayName("Boundary bars across thickness")] public int BarsAcross { get; set; }
        [Category("3 Bars"), DisplayName("Boundary bar diameter mm")] public double BarDiameter { get; set; }
        [Category("4 Hoops"), DisplayName("Boundary length mm")] public double BoundaryLength { get; set; }
        [Category("4 Hoops"), DisplayName("Boundary height mm"), Description("Height above the critical section that has the boundary hoops.")] public double BoundaryHeight { get; set; }
        [Category("4 Hoops"), DisplayName("Legs across thickness"), Description("Hoop and tie legs parallel to the thickness.")] public int LegsAcross { get; set; }
        [Category("4 Hoops"), DisplayName("Legs along length"), Description("Hoop legs parallel to the wall length, usually 2.")] public int LegsAlong { get; set; }
        [Category("4 Hoops"), DisplayName("Boundary hoop spacing mm")] public double HoopSpacing { get; set; }
        [Category("4 Hoops"), DisplayName("Overlapping hoops")] public bool Overlapping { get; set; }
        [Category("5 Forces"), DisplayName("Compression kN")] public double Axial { get; set; }
        [Category("5 Forces"), DisplayName("Moment kNm")] public double Moment { get; set; }
        [Category("5 Forces"), DisplayName("Shear with the same moment kN")] public double Shear { get; set; }
        [Category("5 Forces"), DisplayName("Design shear Ve kN"), Description("ACI: shear with overstrength and dynamic amplification, 18.10.3.")] public double DesignShear { get; set; }
        [Category("5 Forces"), DisplayName("Neutral axis depth c mm"), Description("ACI: largest c for the factored axial force and nominal moment strength. 0: worked out from the bars.")] public double NeutralAxis { get; set; }
        [Category("5 Forces"), DisplayName("Design displacement at top mm")] public double Displacement { get; set; }
        [Category("6 Eurocode"), DisplayName("MEd / MRd at the base"), Description("0: worked out from the moment and the bars.")] public double MomentRatio { get; set; }
    }

    private static double Area(double d) => PI * d * d / 4;
    private static string N(double v, int places = 0) => v.ToString(places == 0 ? "#,0" : "0." + new string('#', places));
    private static void Need(params (double Value, string Name)[] inputs)
    {
        var bad = inputs.Where(i => !double.IsFinite(i.Value) || i.Value <= 0).Select(i => i.Name).ToArray();
        ModelWriteGuard.Require(bad.Length == 0, "Enter: " + string.Join(", ", bad) + ".");
    }

    private sealed class Sheet
    {
        internal readonly List<Row> Rows = [];
        internal void Add(string check, bool ok, string required, string provided, string clause) => Rows.Add(new(check, required, provided, clause, ok ? Pass : Fail));
        internal void AtLeast(string check, double provided, double required, string unit, string clause, int places = 0, string why = "") => Add(check, provided >= required * (1 - 1e-9), $"at least {N(required, places)}{unit}{why}", N(provided, places) + unit, clause);
        internal void AtMost(string check, double provided, double limit, string unit, string clause, int places = 0, string why = "") => Add(check, provided <= limit * (1 + 1e-9), $"at most {N(limit, places)}{unit}{why}", N(provided, places) + unit, clause);
        internal void Note(string check, string required, string clause, string status = NotChecked) => Rows.Add(new(check, required, "", clause, status));
    }

    /// <summary>Distances between the held bars of one face when the held bars are spread as evenly as the bars allow. The corners are always held.</summary>
    internal static double[] Gaps(int bars, int held, double pitch)
    {
        ModelWriteGuard.Require(bars >= 2 && held >= 2 && held <= bars, "Each face needs at least 2 bars and 2 hoop legs, and not more legs than bars.");
        var at = Enumerable.Range(0, held).Select(i => (int)Round((double)i * (bars - 1) / (held - 1), MidpointRounding.AwayFromZero)).ToArray();
        return [.. at.Skip(1).Select((p, i) => (p - at[i]) * pitch)];
    }

    private static double Pitch(double size, double cover, double hoop, double bar, int bars, string face)
    {
        ModelWriteGuard.Require(bars >= 2, $"Enter at least 2 bars on the {face}.");
        double pitch = (size - 2 * cover - 2 * hoop - bar) / (bars - 1);
        ModelWriteGuard.Require(pitch > bar, $"The bars do not fit on the {face}."); return pitch;
    }

    // ACI 318M-25 names bars by grade: 6, 5 and 4 bar diameters go with 420, 550 and 690.
    private static int Grade(double fy, int highest)
    {
        ModelWriteGuard.Require(fy <= highest, $"Main bars above {highest} MPa are not covered."); return fy <= 420 ? 420 : fy <= 550 ? 550 : 690;
    }
    /// <summary>so of 18.7.5.3: 100 mm at hx 350, 150 mm at hx 200.</summary>
    internal static double So(double hx) => Clamp(100 + (350 - hx) / 3, 100, 150);
    /// <summary>Curvature ductility of EN 1998-1 (5.4) and (5.5), with 5.2.3.4(4) for class B bars.</summary>
    internal static double Curvature(double q0, double t1, double tc, bool classB) => (t1 >= tc ? 2 * q0 - 1 : 1 + 2 * (q0 - 1) * tc / t1) * (classB ? 1.5 : 1);
    private static double Tension(double fck) => fck <= 50 ? .3 * Pow(fck, 2 / 3d) : 2.12 * Log(1 + (fck + 8) / 10);

    private static void Common(Member m, string code)
    {
        ModelWriteGuard.Require(Codes.Contains(code), "Choose a code.");
        Need((m.Cover, "cover"), (m.Fc, "concrete strength"), (m.Fy, "main bar strength"), (m.HoopFy, "hoop strength"), (m.HoopDiameter, "hoop diameter"));
        if (code != Aci)
        {
            Need((m.Q0, "behaviour factor q0"), (m.T1, "first period"), (m.Tc, "corner period TC"));
            ModelWriteGuard.Require(m.Q0 is >= 1.5 and <= 8 && m.Fc is >= 12 and <= 90 && m.Acc is >= .8 and <= 1, "Check q0 (1.5 to 8), fck (12 to 90 MPa) and αcc (0.8 to 1).");
        }
        else ModelWriteGuard.Require(m.Fc >= 21, "Special systems need f'c of 21 MPa or more (19.2.1).");
    }

    /// <summary>Steel class and concrete limits that go with the ductility class.</summary>
    private static void Materials(Sheet s, Member m, string code)
    {
        if (code == Dch) { s.Add("Steel class", !m.ClassB, "class C", m.ClassB ? "class B" : "class C", "EN 1998-1 5.5.1.1(3)P"); s.AtLeast("Concrete class", m.Fc, 20, " MPa", "EN 1998-1 5.5.1.1(1)P"); }
    }

    internal static Row[] Check(string code, Beam m)
    {
        Common(m, code); Need((m.Width, "width"), (m.Depth, "depth"), (m.TopBars, "top bars"), (m.BottomBars, "bottom bars"), (m.BarDiameter, "bar diameter"), (m.EndLength, "end zone length"), (m.EndSpacing, "end zone spacing"), (m.MiddleSpacing, "spacing elsewhere"), (m.FirstHoop, "first hoop"));
        ModelWriteGuard.Require(m.TopThrough >= 0 && m.BottomThrough >= 0 && m.TopThrough <= m.TopBars && m.BottomThrough <= m.BottomBars, "The full length bars are part of the bars at the support.");
        var s = new Sheet(); double b = m.Width, h = m.Depth, db = m.BarDiameter, bar = Area(db), d = h - m.Cover - m.HoopDiameter - db / 2; ModelWriteGuard.Require(d > 0, "The bars do not fit in the depth.");
        double pitch = Pitch(b, m.Cover, m.HoopDiameter, db, Max(m.TopBars, m.BottomBars), "width"), top = m.TopBars * bar, bottom = m.BottomBars * bar;
        if (code == Aci)
        {
            int grade = Grade(m.Fy, 550), k = grade == 420 ? 6 : 5; double least = Max(.25 * Sqrt(m.Fc), 1.4) / m.Fy * b * d;
            double Mn(int bars) { double t = bars * bar * m.Fy; return t * (d - t / (1.7 * m.Fc * b)) / 1e6; }
            double strongest = Max(Mn(m.TopBars), Mn(m.BottomBars));
            s.Add("Bars along the whole beam", m.TopThrough >= 2 && m.BottomThrough >= 2, "2 top and 2 bottom", $"{m.TopThrough} top, {m.BottomThrough} bottom", "18.6.3.1");
            s.AtLeast("Smallest steel, full length bars", Min(m.TopThrough, m.BottomThrough) * bar, least, " mm²", "18.6.3.1, 9.6.1.2");
            s.AtMost("Steel ratio at each face", Max(top, bottom) / (b * d), grade == 420 ? .025 : .02, "", "18.6.3.1", 4);
            s.AtLeast("Bottom strength at the support", Mn(m.BottomBars), .5 * Mn(m.TopBars), " kNm", "18.6.3.2", 1, " (half of the top)");
            s.AtLeast("Strength along the beam", Min(Mn(m.TopThrough), Mn(m.BottomThrough)), .25 * strongest, " kNm", "18.6.3.2", 1, " (quarter of the largest)");
            s.AtLeast("Clear distance between bars", pitch - db, Max(25, db), " mm", "25.2.1", 0, " (also 4/3 of the aggregate size)");
            s.AtLeast("Hoop diameter", m.HoopDiameter, db <= 32.5 ? 9.5 : 12.7, " mm", "18.6.4.2, 25.7.2.2", 1);
            s.AtLeast("End zone length", m.EndLength, 2 * h, " mm", "18.6.4.1");
            s.AtMost("First hoop", m.FirstHoop, 50, " mm", "18.6.4.4");
            s.AtMost("Hoop spacing in the end zone", m.EndSpacing, Min(Min(d / 4, 150), k * db), " mm", "18.6.4.4");
            s.AtMost("Distance between held bars", Gaps(Max(m.TopBars, m.BottomBars), m.HoopLegs, pitch).Max(), 350, " mm", "18.6.4.2");
            s.AtMost("Stirrup spacing elsewhere", m.MiddleSpacing, d / 2, " mm", "18.6.4.5");
            BeamBending(s, m, code); BeamStrength(s, m, code, d, pitch);
            return [.. s.Rows];
        }
        double fyd = m.Fy / 1.15, fcd = m.Fcd, mu = Curvature(m.Q0, m.T1, m.Tc, m.ClassB), fctm = Tension(m.Fc), rho = top / (b * d), under = bottom / (b * d); bool high = code == Dch; Materials(s, m, code);
        s.AtLeast("Bottom steel at the support", bottom, .5 * top, " mm²", "EN 1998-1 5.4.3.1.2(4)", 0, " (half of the top)");
        double most = under + .0018 / (mu * fyd / 2e5) * fcd / fyd;
        s.AtMost("Top steel ratio at the support", rho, most, "", $"EN 1998-1 (5.11), μφ {mu:0.##}", 5);
        s.AtLeast("Tension steel ratio, top at support and bottom along", Min(m.TopBars, m.BottomThrough) * bar / (b * d), .5 * fctm / m.Fy, "", "EN 1998-1 (5.12)", 5);
        s.AtMost("Largest steel area", Max(top, bottom), .04 * b * h, " mm²", "EN 1992-1-1 9.2.1.1(3)");
        if (high)
        {
            s.Add("Bars along the whole beam", m.TopThrough >= 2 && m.BottomThrough >= 2 && db >= 14, "2 top and 2 bottom of 14 mm", $"{m.TopThrough} top, {m.BottomThrough} bottom of {N(db, 1)} mm", "EN 1998-1 5.5.3.1.3(5)P b");
            s.AtLeast("Top steel along the whole beam", m.TopThrough * bar, .25 * top, " mm²", "EN 1998-1 5.5.3.1.3(5)P c", 0, " (quarter of the support)");
        }
        s.AtLeast("End zone length", m.EndLength, (high ? 1.5 : 1) * h, " mm", high ? "EN 1998-1 5.5.3.1.3(1)P" : "EN 1998-1 5.4.3.1.2(1)P");
        s.AtLeast("Hoop diameter", m.HoopDiameter, 6, " mm", "EN 1998-1 5.4.3.1.2(6)P a");
        s.AtMost("First hoop", m.FirstHoop, 50, " mm", "EN 1998-1 5.4.3.1.2(6)P c");
        s.AtMost("Hoop spacing in the end zone", m.EndSpacing, new[] { h / 4, 24 * m.HoopDiameter, high ? 175 : 225, (high ? 6 : 8) * db }.Min(), " mm", high ? "EN 1998-1 (5.29)" : "EN 1998-1 (5.13)");
        BeamBending(s, m, code); BeamStrength(s, m, code, d, pitch);
        return [.. s.Rows];
    }

    internal static Row[] Check(string code, Column m)
    {
        Common(m, code); Need((m.Width, "width"), (m.Round ? 1 : m.Depth, "depth"), (m.ClearHeight, "clear height"), (m.BarDiameter, "bar diameter"), (m.EndLength, "end zone length"), (m.EndSpacing, "end zone spacing"), (m.MiddleSpacing, "spacing elsewhere"), (m.Axial, "compression"));
        var s = new Sheet(); double b = m.Width, h = m.Round ? b : m.Depth, db = m.BarDiameter, dh = m.HoopDiameter, leg = Area(dh), least = Min(b, h), most = Max(b, h);
        double[] onWidth, onDepth; int bars, held; double clear;
        if (m.Round)
        {
            ModelWriteGuard.Require(m.BarsOnWidth >= 6, "A round column needs at least 6 bars."); double chord = (b - 2 * m.Cover - 2 * dh - db) * Sin(PI / m.BarsOnWidth);
            ModelWriteGuard.Require(chord > db, "The bars do not fit in the round column."); onWidth = onDepth = [chord]; clear = chord - db; bars = held = m.BarsOnWidth;
        }
        else
        {
            onWidth = Gaps(m.BarsOnWidth, m.LegsOnWidth, Pitch(b, m.Cover, dh, db, m.BarsOnWidth, "width face")); onDepth = Gaps(m.BarsOnDepth, m.LegsOnDepth, Pitch(h, m.Cover, dh, db, m.BarsOnDepth, "depth face"));
            clear = Min((b - 2 * (m.Cover + dh) - db) / (m.BarsOnWidth - 1), (h - 2 * (m.Cover + dh) - db) / (m.BarsOnDepth - 1)) - db; bars = 2 * (m.BarsOnWidth + m.BarsOnDepth) - 4; held = 2 * (m.LegsOnWidth + m.LegsOnDepth) - 4;
        }
        double gross = m.Round ? Area(b) : b * h, ratio = bars * Area(db) / gross, hx = Max(onWidth.Max(), onDepth.Max()), n = m.Axial * 1000 / gross;
        if (code == Aci)
        {
            int grade = Grade(m.Fy, 550), k = grade == 420 ? 6 : 5; bool heavy = n > .3 * m.Fc || m.Fc > 70; double bc = b - 2 * m.Cover, hc = h - 2 * m.Cover, core = m.Round ? Area(bc) : bc * hc;
            double fyt = Min(m.HoopFy, 690), kf = Max(1, m.Fc / 175 + .6), kn = held / (held - 2.0), axial = m.Axial * 1000 / (fyt * core);
            s.Add("Steel ratio", ratio is >= .01 and <= .06, "0.01 to 0.06", N(ratio, 4), "18.7.4.1");
            s.AtLeast("End zone length", m.EndLength, Max(Max(most, m.ClearHeight / 6), 450), " mm", "18.7.5.1");
            s.AtLeast("Hoop diameter", dh, db <= 32.5 ? 9.5 : 12.7, " mm", "18.7.5.2, 25.7.2.2", 1);
            if (heavy && !m.Round) s.Add("Every bar held", held == bars, $"all {bars} bars", $"{held} bars", "18.7.5.2(f), " + (m.Fc > 70 ? "f'c above 70 MPa" : "Pu above 0.3 Ag f'c"));
            if (!m.Round) s.AtMost("Distance between held bars hx", hx, heavy ? 200 : 350, " mm", heavy ? "18.7.5.2(f)" : "18.7.5.2(e)");
            double limit = new[] { least / 4, k * db, So(hx) }.Min();
            s.AtMost("Hoop spacing in the end zone", m.EndSpacing, limit, " mm", "18.7.5.3");
            if (m.Round)
            {
                double need = Max(Max(.45 * (gross / core - 1), .12) * m.Fc / fyt, heavy ? .35 * kf * axial : 0);
                s.AtLeast("Hoop volume ratio", 4 * leg / (bc * m.EndSpacing), need, "", "Table 18.7.5.4 (d), (e)" + (heavy ? ", (f)" : ""), 5);
            }
            else
            {
                double need = new[] { .3 * (gross / core - 1) * m.Fc / fyt, .09 * m.Fc / fyt, heavy ? .2 * kf * kn * axial : 0 }.Max(); string from = "Table 18.7.5.4 (a), (b)" + (heavy ? ", (c)" : "");
                s.AtLeast("Hoop area, legs parallel to the depth", m.LegsOnWidth * leg / (m.EndSpacing * bc), need, "", from, 5, " of s bc");
                s.AtLeast("Hoop area, legs parallel to the width", m.LegsOnDepth * leg / (m.EndSpacing * hc), need, "", from, 5, " of s bc");
            }
            s.AtMost("Hoop spacing elsewhere", m.MiddleSpacing, Min(150, k * db), " mm", "18.7.5.5");
            ColumnBending(s, m, code); ColumnStrength(s, m, code, clear);
            return [.. s.Rows];
        }
        bool high = code == Dch; Materials(s, m, code);
        double fcd = m.Fcd, fyd = m.Fy / 1.15, hoop = m.HoopFy / 1.15, nu = n / fcd, bo = b - 2 * m.Cover - dh, ho = h - 2 * m.Cover - dh, small = Min(bo, ho);
        s.AtMost("Axial force ratio νd", nu, high ? .55 : .65, "", high ? "EN 1998-1 5.5.3.2.1(3)P" : "EN 1998-1 5.4.3.2.1(3)P", 3);
        s.Add("Steel ratio", ratio is >= .01 and <= .04, "0.01 to 0.04", N(ratio, 4), "EN 1998-1 5.4.3.2.2(1)P");
        s.AtLeast("Least steel for the axial force", bars * Area(db), Max(.1 * m.Axial * 1000 / fyd, .002 * gross), " mm²", "EN 1992-1-1 9.5.2(2)");
        if (!m.Round) s.Add("Bar between the corners", m.BarsOnWidth >= 3 && m.BarsOnDepth >= 3, "1 on each side", $"{m.BarsOnWidth - 2} and {m.BarsOnDepth - 2}", "EN 1998-1 5.4.3.2.2(2)P");
        double critical = high ? new[] { 1.5 * most, m.ClearHeight / 6, 600 }.Max() : new[] { most, m.ClearHeight / 6, 450 }.Max(); if (m.ClearHeight / most < 3) critical = m.ClearHeight;
        s.AtLeast("End zone length", m.EndLength, critical, " mm", high ? "EN 1998-1 (5.30)" : "EN 1998-1 (5.14)", 0, m.ClearHeight / most < 3 ? " (short column: whole height, 5.4.3.2.2(5)P)" : "");
        s.AtLeast("Hoop diameter", dh, high ? Max(6, .4 * db * Sqrt(fyd / hoop)) : 6, " mm", high ? "EN 1998-1 (5.31)" : "EN 1998-1 5.4.3.2.2(10)P", 1);
        s.AtMost("Hoop spacing in the end zone", m.EndSpacing, high ? new[] { (small - dh) / 3, 125, 6 * db }.Min() : new[] { small / 2, 175, 8 * db }.Min(), " mm", high ? "EN 1998-1 (5.32)" : "EN 1998-1 (5.18)");
        s.AtMost("Distance between held bars", hx, high ? 150 : 200, " mm", high ? "EN 1998-1 5.5.3.2.2(12)c" : "EN 1998-1 5.4.3.2.2(11)b");
        double omega, alpha;
        if (m.Round) { omega = 4 * leg / (bo * m.EndSpacing) * hoop / fcd; alpha = Pow(1 - m.EndSpacing / (2 * bo), m.Spiral ? 1 : 2); }
        else (omega, alpha) = Confinement(bo, ho, m.LegsOnWidth, m.LegsOnDepth, onWidth, onDepth, leg, m.EndSpacing, hoop / fcd);
        // 5.5.3.2.2(7): above the base two thirds of q0 where the columns are stronger than the beams.
        double mu = Curvature(high && !m.AtBase ? Max(1, m.Q0 * 2 / 3) : m.Q0, m.T1, m.Tc, m.ClassB), ask = 30 * mu * nu * fyd / 2e5 * Max(b / bo, h / ho) - .035;
        if (m.AtBase || high) s.AtLeast("Hoop volume ωwd", omega, high && m.AtBase ? .12 : .08, "", high ? "EN 1998-1 5.5.3.2.2(10)" : "EN 1998-1 5.4.3.2.2(9)", 3);
        else s.Note("Hoop volume ωwd", "Only at the column base for DCM", "EN 1998-1 5.4.3.2.2(9)", NotNeeded);
        if (m.AtBase || high) s.AtLeast("Confinement α ωwd", alpha * omega, Max(0, ask), "", $"EN 1998-1 (5.15), μφ {mu:0.##}, α {alpha:0.###}", 4, high && !m.AtBase ? " (columns stronger than beams, (4.29))" : "");
        else s.Note("Confinement α ωwd", "Only at the column base for DCM", "EN 1998-1 5.4.3.2.2(6)P", NotNeeded);
        s.AtMost("Hoop spacing elsewhere", m.MiddleSpacing, new[] { 20 * db, least, 400 }.Min(), " mm", "EN 1992-1-1 9.5.3(3)", 0, " (0.6 of this at laps)");
        if (high) s.Note("Two lowest storeys", $"Carry the end zone hoops on for {N(critical / 2)} mm more.", "EN 1998-1 5.5.3.2.2(13)P");
        ColumnBending(s, m, code); ColumnStrength(s, m, code, clear);
        return [.. s.Rows];
    }

    /// <summary>ωwd and α of EN 1998-1 (5.15) and (5.16a), (5.17a) for a rectangular core measured to the hoop centre lines.</summary>
    internal static (double Omega, double Alpha) Confinement(double bo, double ho, int legsParallelToH, int legsParallelToB, double[] onB, double[] onH, double leg, double spacing, double strength)
    {
        double volume = leg * (legsParallelToH * ho + legsParallelToB * bo) / (bo * ho * spacing), arches = 2 * onB.Concat(onH).Sum(x => x * x) / (6 * bo * ho);
        return (volume * strength, Max(0, 1 - arches) * Max(0, 1 - spacing / (2 * bo)) * Max(0, 1 - spacing / (2 * ho)));
    }

    internal static Row[] Check(string code, Wall m)
    {
        Common(m, code); Need((m.Length, "length"), (m.Thickness, "thickness"), (m.Height, "height above critical section"), (m.StoreyHeight, "clear storey height"), (m.Curtains, "web layers"), (m.VerticalDiameter, "web vertical bar"), (m.VerticalSpacing, "web vertical spacing"),
            (m.HorizontalDiameter, "web horizontal bar"), (m.HorizontalSpacing, "web horizontal spacing"), (m.BarDiameter, "boundary bar"), (m.BoundaryLength, "boundary length"), (m.HoopSpacing, "boundary hoop spacing"), (m.Axial, "compression"));
        ModelWriteGuard.Require(m.BoundaryLength <= m.Length / 2, "The boundary length is more than half of the wall."); ModelWriteGuard.Require(m.BoundaryHeight >= 0 && m.BuildingHeight >= 0 && m.FlangeWidth >= 0 && m.NextWeb >= 0, "Check the boundary height, the building height and the flange.");
        if (m.FlangeWidth > 0) ModelWriteGuard.Require(m.FlangeWidth >= m.Thickness && m.FlangeThickness > 0 && m.FlangeThickness < m.Length, "The flange is at least as wide as the web and needs a thickness.");
        var s = new Sheet(); double l = m.Length, t = m.Thickness, db = m.BarDiameter, dh = m.HoopDiameter, leg = Area(dh), lbe = m.BoundaryLength;
        double vertical = m.Curtains * Area(m.VerticalDiameter) / (m.VerticalSpacing * t), horizontal = m.Curtains * Area(m.HorizontalDiameter) / (m.HorizontalSpacing * t);
        // One end of the boundary is the wall end; the other end is its last hoop leg.
        double[] along = Gaps(m.BarsAlong, m.LegsAcross, Pitch(lbe, m.Cover, dh, db, m.BarsAlong, "boundary length")), across = Gaps(m.BarsAcross, m.LegsAlong, Pitch(t, m.Cover, dh, db, m.BarsAcross, "thickness"));
        double hx = Max(along.Max(), across.Max()), edge = (2 * (m.BarsAlong + m.BarsAcross) - 4) * Area(db) / (lbe * t);
        var strength = WallBending(s, m, code);
        // Left blank: the neutral axis at nominal strength, or MEd / MRd, from the section itself.
        m = m.Copy(); if (code == Aci && m.NeutralAxis == 0 && Axis(Shape(m), LawOf(code, m), m.Axial) is var depth && depth < m.Length) m.NeutralAxis = depth; m.StrongRatio = m.MomentRatio;
        if (code != Aci && m.MomentRatio <= 0) { if (strength.Low <= 0) return [.. s.Rows]; Need((Abs(m.Moment), "moment")); m.MomentRatio = Abs(m.Moment) / strength.Low; m.StrongRatio = Abs(m.Moment) / strength.High; }
        if (code == Aci) { AciWall(s, m, vertical, horizontal, hx, edge, leg); AciWallStrength(s, m, vertical, horizontal, Min(Pitch(lbe, m.Cover, dh, db, m.BarsAlong, "boundary length"), Pitch(t, m.Cover, dh, db, m.BarsAcross, "thickness")) - db); } else EuroWall(s, m, code == Dch, vertical, horizontal, along, across, edge, leg);
        return [.. s.Rows];
    }

    private static void AciWall(Sheet s, Wall m, double vertical, double horizontal, double hx, double edge, double leg)
    {
        Need((m.Shear, "shear"), (m.DesignShear, "design shear Ve"), (Abs(m.Moment), "moment"));
        double l = m.Length, t = m.Thickness, db = m.BarDiameter, root = Sqrt(m.Fc), acv = l * t, lbe = m.BoundaryLength, c = m.NeutralAxis, slender = m.Height / l, flange = Flange(m.FlangeWidth, t, m.NextWeb, m.Height); int grade = Grade(m.Fy, 690); bool light = m.DesignShear * 1000 <= .083 * root * acv;
        ModelWriteGuard.Require(double.IsFinite(c) && c >= 0 && c < l && double.IsFinite(m.Displacement) && m.Displacement >= 0, "Check the neutral axis depth and the displacement.");
        if (light) s.Note("Web steel", "Shear below 0.083 √f'c Acv: use the smaller ratios of 11.6", "18.10.2.1");
        else { s.AtLeast("Web vertical ratio", vertical, .0025, "", "18.10.2.1", 5); s.AtLeast("Web horizontal ratio", horizontal, .0025, "", "18.10.2.1", 5); }
        s.AtMost("Web bar spacing", Max(m.VerticalSpacing, m.HorizontalSpacing), light ? Min(3 * t, 450) : 450, " mm", "18.10.2.1, 11.7");
        bool two = m.DesignShear * 1000 > .17 * root * acv || slender >= 2;
        if (two) s.Add("Web layers", m.Curtains >= 2, "2", $"{m.Curtains}", "18.10.2.2"); else s.Note("Web layers", "One layer is allowed", "18.10.2.2", NotNeeded);

        bool byDisplacement = slender >= 2 && c > 0 && m.Displacement > 0, needed;
        if (byDisplacement)
        {
            double drift = Max(.005, m.Displacement / m.Height), limit = l / (600 * 1.5 * drift); needed = c >= limit;
            s.Rows.Add(new("Special boundary element", $"where c is {N(limit)} mm or more", $"c {N(c)} mm: " + (needed ? "needed" : "not needed"), "(18.10.6.2a)", needed ? "NEEDED" : NotNeeded));
        }
        else
        {
            double stress = EdgeStress(l, t, flange, m.FlangeThickness, m.Axial, m.Moment); needed = stress > .2 * m.Fc;
            s.Rows.Add(new("Special boundary element", $"where the edge stress is above {N(.2 * m.Fc, 2)} MPa", $"{N(stress, 2)} MPa: " + (needed ? "needed" : "not needed"), flange > t ? "18.10.6.3, uncracked section with the flange" : "18.10.6.3, uncracked rectangle", needed ? "NEEDED" : NotNeeded));
        }
        double extent = Max(l, Abs(m.Moment) * 1e6 / (4 * m.Shear * 1000)), confine = Max(c - .1 * l, c / 2), k = grade == 420 ? 6 : grade == 550 ? 5 : 4;
        void Length(string clause) { if (c > 0) s.AtLeast("Boundary length", lbe, confine, " mm", clause); else s.Note("Boundary length", "Enter the neutral axis depth c", clause); }
        if (!needed)
        {
            s.Rows.Add(new("Ends of horizontal bars", light ? "No hook needed" : "Standard hook round the edge bars, or U-stirrups lapped to them", "", "18.10.6.5(a)", light ? NotNeeded : NotChecked));
            if (edge <= 2.8 / m.Fy) { s.Note("Boundary ties", $"Edge steel ratio {N(edge, 4)} is not above {N(2.8 / m.Fy, 4)}", "18.10.6.5(b)", NotNeeded); return; }
            Length("18.10.6.5(b), 18.10.6.4(a)"); s.AtMost("Distance between held bars hx", hx, 350, " mm", "18.10.6.5(b), 18.7.5.2(e)");
            s.AtMost("Boundary tie spacing", m.HoopSpacing, Min(k * db, 150), " mm", "Table 18.10.6.5(b)", 0, $" within {N(extent)} mm of the critical section");
            return;
        }
        Length("18.10.6.4(a)");
        s.AtLeast("Boundary thickness", flange > t && c > 0 && confine <= m.FlangeThickness ? flange : t, m.StoreyHeight / 16, " mm", "18.10.6.4(b)");
        if (flange > t)
        {
            s.AtLeast("Boundary carried into the web", lbe - m.FlangeThickness, 300, " mm", "18.10.6.4(d)");
            FlangeHoops(s, m, Aci, flange, 0);
        }
        if (slender >= 2 && c > 0 && c / l >= .375) s.AtLeast("Thickness with a deep compression zone", t, 300, " mm", "18.10.6.4(c)");
        if (byDisplacement)
        {
            s.AtLeast("Boundary height", m.BoundaryHeight, extent, " mm", "18.10.6.2(b)(i)");
            double simple = Sqrt(c * l) / 40, capacity = Max(.015, (4 - l / flange * (c / flange) / 50 - m.DesignShear * 1000 / (.66 * root * acv)) / 100), ask = 1.5 * m.Displacement / m.Height;
            s.Add("Drift capacity", flange >= simple || capacity >= ask, $"thickness {N(simple)} mm, or drift capacity {N(ask, 4)}", $"{N(flange)} mm, {N(capacity, 4)}", "18.10.6.2(b)(ii), (iii)");
        }
        else s.Note("Boundary height", $"Carry on until the edge stress is below {N(.15 * m.Fc, 2)} MPa", "18.10.6.3");
        double limitHx = Min(350, t * 2 / 3), bc1 = lbe - 2 * m.Cover, bc2 = t - 2 * m.Cover, fyt = Min(m.HoopFy, 690), ratio = Max(.3 * (lbe * t / (bc1 * bc2) - 1), .09) * m.Fc / fyt;
        s.AtMost("Distance between held bars hx", hx, limitHx, " mm", "18.10.6.4(f)");
        s.AtMost("Boundary hoop spacing", m.HoopSpacing, new[] { Min(lbe, t) / 3, k * db, 150, So(hx) }.Min(), " mm", "18.10.6.4(e), Table 18.10.6.5(b)");
        s.AtLeast("Hoop area, legs parallel to the thickness", m.LegsAcross * leg / (m.HoopSpacing * bc1), ratio, "", "Table 18.10.6.4(g)", 5, " of s bc");
        s.AtLeast("Hoop area, legs parallel to the length", m.LegsAlong * leg / (m.HoopSpacing * bc2), ratio, "", "Table 18.10.6.4(g)", 5, " of s bc");
        s.Add("Hoop shape", bc1 <= 2 * bc2 || m.Overlapping, $"one hoop up to {N(2 * bc2)} mm long, else overlapping hoops", $"{N(bc1)} mm" + (m.Overlapping ? ", overlapping" : ""), "18.10.6.4(f)");
        s.Note("Drawing items", "Floor concrete at least 0.7 f'c through the boundary; web ties at 300 mm or less; hoops 300 mm into the footing; horizontal bars to within 150 mm of the wall end and anchored in the core.", "18.10.6.4(h) to (k)");
    }

    private static void EuroWall(Sheet s, Wall m, bool high, double vertical, double horizontal, double[] along, double[] across, double edge, double leg)
    {
        Materials(s, m, high ? Dch : Dcm); Need((m.Storeys, "storeys above critical section"), (m.MomentRatio, "MEd / MRd"));
        if (m.MomentRatio > 1 && s.Rows.Any(r => r.Status == Fail)) return; ModelWriteGuard.Require(m.MomentRatio <= 1, "MEd / MRd is above 1: the wall is not strong enough.");
        double l = m.Length, t = m.Thickness, db = m.BarDiameter, dh = m.HoopDiameter, lbe = m.BoundaryLength, fcd = m.Fcd, fyd = m.Fy / 1.15, hoop = m.HoopFy / 1.15, nu = m.Axial * 1000 / (l * t * fcd), web = Max(150, m.StoreyHeight / 20);
        s.AtMost("Axial force ratio νd", nu, high ? .35 : .4, "", high ? "EN 1998-1 5.5.3.4.1(2)" : "EN 1998-1 5.4.3.4.1(2)", 3);
        s.AtLeast("Web thickness", t, web, " mm", "EN 1998-1 (5.7)");
        s.Add("Web vertical ratio", vertical is >= .002 and <= .04, "0.002 to 0.04", N(vertical, 5), high ? "EN 1998-1 5.5.3.4.5(13)P" : "EN 1992-1-1 9.6.2(1)");
        s.AtLeast("Web horizontal ratio", horizontal, high ? .002 : Max(.25 * vertical, .001), "", high ? "EN 1998-1 5.5.3.4.5(13)P" : "EN 1992-1-1 9.6.3(1)", 5);
        if (high)
        {
            double thin = Min(m.VerticalDiameter, m.HorizontalDiameter), thick = Max(m.VerticalDiameter, m.HorizontalDiameter);
            s.Add("Web layers", m.Curtains >= 2, "2, tied at about 500 mm", $"{m.Curtains}", "EN 1998-1 5.5.3.4.5(14)");
            s.Add("Web bar diameter", thin >= 8 && thick <= t / 8, $"8 to {N(t / 8, 1)} mm", thin == thick ? $"{N(thin, 1)} mm" : $"{N(thin, 1)} and {N(thick, 1)} mm", "EN 1998-1 5.5.3.4.5(15)");
            s.AtMost("Web bar spacing", Max(m.VerticalSpacing, m.HorizontalSpacing), Min(250, 25 * thin), " mm", "EN 1998-1 5.5.3.4.5(15)");
        }
        else { s.AtMost("Web vertical bar spacing", m.VerticalSpacing, Min(3 * t, 400), " mm", "EN 1992-1-1 9.6.2(3)"); s.AtMost("Web horizontal bar spacing", m.HorizontalSpacing, 400, " mm", "EN 1992-1-1 9.6.3(2)"); }

        EuroWallStrength(s, m, high, vertical, horizontal, nu);

        // (5.19): the wall length or a sixth of the height, within two wall lengths and one clear storey (two from 7 storeys).
        double zone = Min(Max(l, m.Height / 6), Min(2 * l, (m.Storeys <= 6 ? 1 : 2) * m.StoreyHeight));
        if (!high && nu <= .15) { s.Note("Confined boundary element", $"νd {N(nu, 3)} is not above 0.15: EN 1992-1-1 is enough", "EN 1998-1 5.4.3.4.2(12)", NotNeeded); return; }
        double flange = Flange(m.FlangeWidth, t, m.NextWeb, m.Height);
        if (flange > t)
        {
            if (!high && m.FlangeThickness >= m.StoreyHeight / 15 && m.FlangeWidth >= m.StoreyHeight / 5) { s.Note("Confined boundary element", "Not needed at this wide flange. The ends of the flange can still need one for bending out of plane", "EN 1998-1 5.4.3.4.2(7)", NotNeeded); return; }
            double core = flange - 2 * m.Cover - dh, force = m.Axial * 1000 / (l * flange * fcd) + vertical * t * l * fyd / (l * flange * fcd), deepest = force * l * flange / core, curve = Max(1, Curvature(m.Q0 * m.MomentRatio, m.T1, m.Tc, m.ClassB));
if (deepest > m.FlangeThickness - m.Cover) { s.Note("Confined flange", $"Neutral axis {N(deepest)} mm, below the flange: use a curvature analysis", "EN 1998-1 5.4.3.4.2(5)"); return; }
            s.Rows.Add(new("Confined flange", $"neutral axis at most {N(m.FlangeThickness - m.Cover)} mm", $"{N(deepest)} mm, inside the flange", "EN 1998-1 5.4.3.4.2(5)", Pass)); FlangeHoops(s, m, high ? Dch : Dcm, flange, 30 * curve * force * fyd / 2e5 * flange / core - .035); return;
        }
        double need = zone + (high ? m.StoreyHeight : 0);
        s.AtLeast("Boundary height", m.BoundaryHeight, need, " mm", high ? "EN 1998-1 (5.19), 5.5.3.4.5(11)" : "EN 1998-1 (5.19)", 0, high ? " (half of the hoops in the last storey)" : "");
        double bo = t - 2 * m.Cover - dh, ho = lbe - 2 * m.Cover - dh, mu = Curvature(m.Q0 * m.MomentRatio, m.T1, m.Tc, m.ClassB); mu = Max(mu, 1);
        var (omega, alpha) = Confinement(bo, ho, m.LegsAlong, m.LegsAcross, across, along, leg, m.HoopSpacing, hoop / fcd);
        double omegaV = vertical * fyd / fcd, ask = 30 * mu * (nu + omegaV) * fyd / 2e5 * t / bo - .035, strain = .0035 + .1 * alpha * omega, deep = (nu + omegaV) * l * t / bo;
        s.AtLeast("Hoop volume ωwd", omega, high ? .12 : .08, "", high ? "EN 1998-1 5.5.3.4.5(10)" : "EN 1998-1 5.4.3.4.2(9)", 3);
        s.AtLeast("Confinement α ωwd", alpha * omega, Max(0, ask), "", $"EN 1998-1 (5.20), μφ {mu:0.##}, α {alpha:0.###}, ωv {omegaV:0.###}", 4);
        double confined = Max(Max(0, deep * (1 - .0035 / strain)), Max(.15 * l, 1.5 * t));
        s.AtLeast("Boundary length", ho, confined, " mm", $"EN 1998-1 5.4.3.4.2(6), xu {N(deep)} mm", 0, " (to the hoop centre lines)");
        s.AtLeast("Boundary thickness", t, Max(200, lbe <= Max(2 * t, .2 * l) ? m.StoreyHeight / 15 : m.StoreyHeight / 10), " mm", "EN 1998-1 5.4.3.4.2(10)");
        s.AtLeast("Boundary steel ratio", edge, .005, "", "EN 1998-1 5.4.3.4.2(8)", 4);
        s.AtLeast("Hoop diameter", dh, high ? Max(6, .4 * db * Sqrt(fyd / hoop)) : 6, " mm", high ? "EN 1998-1 (5.31)" : "EN 1998-1 5.4.3.2.2(10)P", 1);
        s.AtMost("Boundary hoop spacing", m.HoopSpacing, high ? new[] { (Min(bo, ho) - dh) / 3, 125, 6 * db }.Min() : new[] { Min(bo, ho) / 2, 175, 8 * db }.Min(), " mm", high ? "EN 1998-1 (5.32)" : "EN 1998-1 (5.18)");
        s.AtMost("Distance between held bars", Max(along.Max(), across.Max()), high ? 150 : 200, " mm", high ? "EN 1998-1 5.5.3.2.2(12)c" : "EN 1998-1 5.4.3.2.2(11)b");
    }
}
