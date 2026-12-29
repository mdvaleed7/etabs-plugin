using System.Data;
using System.Globalization;
using ETABSv1;
using static CSiNET8PluginExample1.InputChecklist;

namespace CSiNET8PluginExample1;

/// <summary>
/// Concrete high-rise buildings against ASCE/SEI 7-22 and ACI 318M-25, clause by clause. The project values are typed in the window and never taken from the Indian project setup.
/// A rule that rests on something the model does not hold is NOT CHECKED, unless it fails whatever that value is.
/// </summary>
internal static class UsTallChecklist
{
    /// <summary>Table 12.2-1. Heights in ft for categories B to F: infinite without a limit, 0 when not permitted.</summary>
    internal sealed record SeismicSystem(string Name, double R, double Omega, double Cd, double[] Feet, bool FramesOnly = false, bool SpecialFrames = false, bool SpecialWalls = false, bool Dual = false);
    private const double NL = double.PositiveInfinity;
    internal static readonly SeismicSystem[] Systems =
    [
        new("Bearing wall: special walls", 5, 2.5, 5, [NL, NL, 160, 160, 100], SpecialWalls: true),
        new("Bearing wall: ductile coupled walls", 8, 2.5, 8, [NL, NL, 160, 160, 100], SpecialWalls: true),
        new("Bearing wall: ordinary walls", 4, 2.5, 4, [NL, NL, 0, 0, 0]),
        new("Building frame: special walls", 6, 2.5, 5, [NL, NL, 160, 160, 100], SpecialWalls: true),
        new("Building frame: ductile coupled walls", 8, 2.5, 8, [NL, NL, 160, 160, 100], SpecialWalls: true),
        new("Building frame: ordinary walls", 5, 2.5, 4.5, [NL, NL, 0, 0, 0]),
        new("Special moment frame", 8, 3, 5.5, [NL, NL, NL, NL, NL], FramesOnly: true, SpecialFrames: true),
        new("Intermediate moment frame", 5, 3, 4.5, [NL, NL, 0, 0, 0], FramesOnly: true),
        new("Ordinary moment frame", 3, 3, 2.5, [NL, 0, 0, 0, 0], FramesOnly: true),
        new("Dual, special frames: special walls", 7, 2.5, 5.5, [NL, NL, NL, NL, NL], SpecialFrames: true, SpecialWalls: true, Dual: true),
        new("Dual, special frames: ductile coupled walls", 8, 2.5, 8, [NL, NL, NL, NL, NL], SpecialFrames: true, SpecialWalls: true, Dual: true),
        new("Dual, special frames: ordinary walls", 6, 2.5, 5, [NL, NL, 0, 0, 0], SpecialFrames: true, Dual: true),
        new("Dual, intermediate frames: special walls", 6.5, 2.5, 5, [NL, NL, 160, 100, 100], SpecialWalls: true, Dual: true)
    ];
    internal static readonly string[] Risks = ["I or II", "III", "IV"];

    /// <summary>Typed in the window. System and Risk are empty and numbers NaN until entered. HeightM: structural height hn.</summary>
    internal sealed record Project(string System, string Risk, double Sds, double Sd1, double S1, double Tl, double HeightM, double Rho, double WindLimit);
    /// <summary>One automatic ASCE 7-22 earthquake pattern. Direction: X, Y or empty.</summary>
    internal sealed record Pattern(string Name, double R, double Ie, double Omega, double Cd, double Sds, double Sd1, double S1, double Tl, double PeriodUsed, string Direction);
    /// <summary>Largest over average drift of every storey and diaphragm for one static case. Eccentric: 5 % to both sides is in the case.</summary>
    internal sealed record Twist((string Place, double Ratio)[] Ratios, bool Eccentric);
    internal sealed record Facts(Fact<Twist> TwistX, Fact<Twist> TwistY, Fact<Pattern[]> Patterns, double MetresPerUnit);

    private static string Show(double v, string format = "0.###") => v.ToString(format, CultureInfo.InvariantCulture);
    private static string List(IEnumerable<string> names) { var all = names.Distinct().ToArray(); return string.Join(", ", all.Take(6)) + (all.Length > 6 ? $" and {all.Length - 6} more" : ""); }

    // ---------- the equations ----------
    /// <summary>Tables 11.6-1 and 11.6-2 and the S1 rule of 11.6.</summary>
    internal static char Category(string risk, double sds, double sd1, double s1)
    {
        bool four = risk == "IV"; if (s1 >= .75) return four ? 'F' : 'E';
        char Of(double v, double a, double b, double c) => v < a ? 'A' : v < b ? four ? 'C' : 'B' : v < c ? four ? 'D' : 'C' : 'D';
        return (char)Math.Max(Of(sds, .167, .33, .5), Of(sd1, .067, .133, .2));
    }
    internal static double Importance(string risk) => risk switch { "III" => 1.25, "IV" => 1.5, _ => 1 };
    /// <summary>Table 12.12-1, all other structures.</summary>
    internal static double DriftLimit(string risk) => risk switch { "III" => .015, "IV" => .01, _ => .02 };
    /// <summary>12.8.2: Cu Ta, with Table 12.8-1 between its lines.</summary>
    internal static double LongestPeriod(bool framesOnly, double heightM, double sd1)
    {
        (double S, double C)[] t = [(.1, 1.7), (.15, 1.6), (.2, 1.5), (.3, 1.4)]; double cu = sd1 <= .1 ? 1.7 : 1.4;
        for (int i = 1; i < t.Length; i++) if (sd1 > t[i - 1].S && sd1 < t[i].S) cu = t[i - 1].C + (sd1 - t[i - 1].S) / (t[i].S - t[i - 1].S) * (t[i].C - t[i - 1].C);
        return cu * (framesOnly ? .0466 * Math.Pow(heightM, .9) : .0488 * Math.Pow(heightM, .75));
    }
    /// <summary>12.8.1.1 Method 2. Least: the lower bounds (12.8-6) and (12.8-7) alone.</summary>
    internal static (double Cs, double Least) Coefficient(Project p, double r, double t)
    {
        double ie = Importance(p.Risk), k = r / ie, least = Math.Max(.044 * p.Sds * ie, .01); if (p.S1 >= .6) least = Math.Max(least, .5 * p.S1 / k);
        double cs = Math.Min(p.Sds / k, t <= p.Tl ? p.Sd1 / (t * k) : p.Sd1 * p.Tl / (t * t * k)); return (Math.Max(cs, least), least);
    }
    /// <summary>(12.8-19) with its cap of 0.25; it need not be taken below 0.10.</summary>
    internal static double GreatestTheta(double cd, double beta) => Math.Max(.1, Math.Min(.5 / (beta * cd), .25));
    /// <summary>ACI 18.10.3.3: the largest Ωv ωv over φ that a wall of this height and length can need, for a linear analysis.</summary>
    internal static double WallDemand(double heightM, double lengthMm)
    {
        double w = Math.Max(1, .8 + .09 * Math.Cbrt(heightM)); return heightM * 1000 / lengthMm >= 2 ? 1.5 * w / .75 : 1.5 * w / .6;
    }

    internal static Row[] Compare(Project p, InputChecklist.Facts input, OutputChecklist.Facts output, DuctileChecklist.Facts members, Fact<TallComplianceChecklist.Cut[]> cuts, Facts f, bool uls)
    {
        var rows = new List<Row>();
        double Need(double v, string what) => double.IsFinite(v) && v > 0 ? v : throw new InvalidOperationException($"Enter {what}.");
        SeismicSystem Sys() => Systems.FirstOrDefault(s => s.Name == p.System) ?? throw new InvalidOperationException("Choose the structural system.");
        string Risk() => Risks.Contains(p.Risk) ? p.Risk : throw new InvalidOperationException("Choose the risk category.");
        double Height() => Need(p.HeightM, "the structural height hn");
        double S1() => double.IsFinite(p.S1) && p.S1 >= 0 ? p.S1 : throw new InvalidOperationException("Enter S1.");
        char Sdc() => Category(Risk(), Need(p.Sds, "SDS"), Need(p.Sd1, "SD1"), S1());
        void Add(string clause, string item, string limit, bool? needUls, Func<(string Result, string Value, string Note)> test)
        {
            (string Result, string Value, string Note) r;
            if (needUls is bool u && u != uls) r = (NotChecked, "", $"Check this with the {(u ? "ULS" : "SLS")} model open.");
            else try { r = test(); } catch (InvalidOperationException ex) { r = (NotChecked, "", ex.Message); }
            rows.Add(new(clause, item, limit, r.Value, r.Result, r.Note));
        }
        static (string, string, string) As((bool? Ok, string Value, string Note) r, string more = "") => (r.Ok == null ? NotChecked : r.Ok == true ? Pass : Fail, r.Value, $"{r.Note} {more}".Trim());

        // ---------- ASCE 7-22 ----------
        Add("ASCE 11.6", "Seismic design category", "B to F", null, () => Sdc() is var c && c == 'A' ? (NotChecked, "A", "Category A has its own rules (1.4). The earthquake rows below do not apply.") : (Pass, $"{c}", "From SDS, SD1, S1 and the risk category."));
        double Worst(Fact<Twist> t) => t.Value.Ratios.Max(r => r.Ratio);
        Add("ASCE Table 12.2-1", "Height for the structural system", "Table 12.2-1, 12.2.5.4", null, () =>
        {
            var s = Sys(); char c = Sdc(); double h = Height(); if (c == 'A') return (NotNeeded, "", "Category A.");
            double limit = s.Feet[c - 'B'], m = limit * .3048; string value = $"{Show(h, "0.#")} m", which = $"{s.Name}, category {c}";
            if (limit == 0) return (Fail, value, which + ": not permitted."); if (h <= m + .005) return (Pass, value, $"{which}: {(double.IsInfinity(m) ? "no limit" : Show(m, "0.#") + " m")}.");
            // 12.2.5.4 raises the limit for special and ductile coupled walls outside dual systems.
            double raised = s.SpecialWalls && !s.Dual ? (c == 'F' ? 160 : 240) * .3048 : 0; string other = "Above the limit another system, or approval as an alternative (12.2.1.1), is needed.";
            if (h > raised + .005) return (Fail, value, $"{which}: {Show(m, "0.#")} m. {other}");
            double twist = Math.Max(Worst(f.TwistX), Worst(f.TwistY)); if (twist > 1.4) return (Fail, value, $"{which}: {Show(m, "0.#")} m. The increase of 12.2.5.4 is lost: torsional ratio {Show(twist)} is above 1.4.");
            return (NotChecked, value, $"{which}: {Show(m, "0.#")} m, or {Show(raised, "0.#")} m by 12.2.5.4 when the torsional ratio is at most 1.4 and no wall line takes more than 60 % of the earthquake force. Check the wall lines by hand.");
        });
        Add("ASCE 12.2.5.1", "Dual system: share of the moment frames", "≥ 25 % of the earthquake forces", null, () => Sys().Dual ? (NotChecked, "", "Not calculated. Check the frames alone for 25 % of the forces.") : (NotNeeded, "", "Not a dual system."));
        Add("ASCE Table 12.2-1", "Earthquake values in the model", "as entered", null, () =>
        {
            var s = Sys(); double ie = Importance(Risk()); var all = f.Patterns.Value; if (all.Length == 0) return (NotChecked, "", "No automatic ASCE 7-22 pattern. User loads hold no R, Cd or SDS.");
            var wrong = new List<string>(); (string, double, Func<Pattern, double>)[] want = [("R", s.R, x => x.R), ("Ω0", s.Omega, x => x.Omega), ("Cd", s.Cd, x => x.Cd), ("Ie", ie, x => x.Ie), ("SDS", Need(p.Sds, "SDS"), x => x.Sds), ("SD1", Need(p.Sd1, "SD1"), x => x.Sd1), ("S1", S1(), x => x.S1), ("TL", Need(p.Tl, "TL"), x => x.Tl)];
            foreach (var x in all) foreach (var (name, value, get) in want) if (!(Math.Abs(get(x) - value) <= .0006 + .001 * value)) wrong.Add($"{x.Name}: {name} {Show(get(x), "0.####")}, entered {Show(value, "0.####")}");
            return (wrong.Count > 0 ? Fail : Pass, List(all.Select(x => x.Name)), string.Join("; ", wrong.Take(8)));
        });
        Add("ASCE 12.8.2", "Period in the earthquake patterns", "≤ Cu Ta", null, () =>
        {
            double most = LongestPeriod(Sys().FramesOnly, Height(), Need(p.Sd1, "SD1")); var all = f.Patterns.Value; if (all.Length == 0) return (NotChecked, $"Cu Ta {Show(most)} s", "No automatic ASCE 7-22 pattern.");
            var over = all.Where(x => !(x.PeriodUsed <= most + .005)).ToArray(); return (over.Any(x => x.PeriodUsed > most) ? Fail : over.Length > 0 ? NotChecked : Pass, $"{string.Join("; ", all.Select(x => $"{x.Name} {Show(x.PeriodUsed)} s"))}; limit {Show(most)} s", over.Length > 0 ? "Outside or not read: " + List(over.Select(x => x.Name)) : "");
        });
        foreach (var (axis, twist) in new[] { ("X", f.TwistX), ("Y", f.TwistY) })
            Add("ASCE 12.3.2.1", $"Torsional irregularity ratio, {axis}", "≤ 1.2 regular", true, () =>
            {
                var t = twist.Value; if (t.Ratios.Length == 0 || t.Ratios.Any(r => !double.IsFinite(r.Ratio))) return (NotChecked, "", "The drift ratios are not complete.");
                var top = t.Ratios.MaxBy(r => r.Ratio); string value = $"{Show(top.Ratio)} at {top.Place}"; const string half = "Also irregular when more than 75 % of a storey's strength is on one side of the centre of mass; not checked here.";
                if (!t.Eccentric) return (NotChecked, value, (top.Ratio > 1.2 ? "Already irregular. " : "") + "The static case does not hold 5 % eccentricity to both sides, so the ratio can be larger.");
                if (top.Ratio <= 1.2 + 1e-6) return (Pass, value, half);
                double ax = Math.Clamp(Math.Pow(top.Ratio / 1.2, 2), 1, 3);
                return (NotChecked, value, $"Irregular, which is allowed. Confirm that the design has: the accidental torsion raised by Ax in category C and above (12.8.4.3, about {Show(ax, "0.00")} here), drift at the plan edges and both directions together (12.5).{(top.Ratio > 1.4 ? " Above 1.4: see the redundancy factor." : "")}{(top.Ratio > 1.6 ? " Above 1.6 in categories D to F: accidental torsion as a static case, not as a shifted mass (12.9.1.5)." : "")}");
            });
        Add("ASCE 12.3.4", "Redundancy factor ρ", "1.0 in B and C; 1.3 in D to F unless shown", null, () =>
        {
            char c = Sdc(); double rho = Need(p.Rho, "the redundancy factor ρ"); if (Math.Abs(rho - 1.3) < 1e-6) return (Pass, "1.3", ""); if (Math.Abs(rho - 1) > 1e-6) return (Fail, Show(rho), "The factor is 1.0 or 1.3."); if (c <= 'C') return (Pass, "1.0", $"Category {c}.");
            bool both = false; string unread = ""; try { var y = f.TwistY.Value.Ratios.ToLookup(r => r.Place, r => r.Ratio); both = f.TwistX.Value.Ratios.Any(r => r.Ratio > 1.4 && y[r.Place].Any(v => v > 1.4)); } catch (InvalidOperationException ex) { unread = " " + ex.Message; }
            return both ? (Fail, "1.0", "The torsional ratio is above 1.4 in both directions at one level, so ρ is 1.3 (12.3.4.2.1).") : (NotChecked, "1.0", $"Category {c}: show that one of the conditions of 12.3.4.2 is met.{unread}");
        });
        foreach (var (axis, stiff, drift) in new[] { ("X", output.StiffX, output.DriftX), ("Y", output.StiffY, output.DriftY) })
            Add("ASCE Table 12.3-2", $"Soft storey, {axis}", "≥ 70 % of the storey above, 80 % of the three above", true, () =>
            {
                var s = stiff.Value; char c = Sdc(); if (s.Length < 2 || s.Any(x => x.Steps.Length != s[0].Steps.Length || x.Steps.Length == 0 || x.Steps.Any(k => !(k > 0)))) return (NotChecked, "", "Storey stiffness is not complete.");
                // Per storey: the ratio to the one above, and to the average of three above, the worst of the steps.
                var all = Enumerable.Range(1, s.Length - 1).Select(i => (s[i].Storey, One: s[i].Steps.Select((k, j) => k / s[i - 1].Steps[j]).Min(), Three: i < 3 ? double.PositiveInfinity : s[i].Steps.Select((k, j) => k / ((s[i - 1].Steps[j] + s[i - 2].Steps[j] + s[i - 3].Steps[j]) / 3)).Min())).ToArray();
                var least = all.MinBy(x => x.One); string value = $"{Show(least.One)} at {least.Storey}{(all.Any(x => double.IsFinite(x.Three)) ? $"; three above {Show(all.Min(x => x.Three))}" : "")}";
                var soft = all.Where(x => x.One < .7 - 1e-6 || x.Three < .8 - 1e-6).ToArray(); if (soft.Length == 0) return (Pass, value, "From the static earthquake case.");
                bool extreme = soft.Any(x => x.One < .6 - 1e-6 || x.Three < .7 - 1e-6); string which = $"{(extreme ? "Type 1b, extreme" : "Type 1a")}: {List(soft.Select(x => x.Storey))}.";
                bool exempt = false; try { var d = drift.Value.ToDictionary(x => x.Storey, x => x.Ratio); exempt = Enumerable.Range(2, Math.Max(0, s.Length - 2)).All(i => d[s[i].Storey] <= 1.3 * d[s[i - 1].Storey]); } catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException) { }
                if (exempt) return (Pass, value, which + " It does not count: no storey drift is above 130 % of the next storey (12.3.2.2).");
                return extreme && c >= 'E' ? (Fail, value, $"{which} Not permitted in category {c} (12.3.3.1).") : (Pass, value, $"{which} Irregular; not prohibited in category {c}, with a modal analysis.");
            });
        Add("ASCE 12.7.3, ACI 6.6.3", $"Stiffness factors, {(uls ? "ULS" : "SLS")} model", uls ? "Columns 0.70, walls 0.35, beams 0.35, slabs 0.25, or all 0.50" : "up to 1.4 times those of the ULS model", null, () =>
        {
            var all = input.Members.Value.Where(m => m.Concrete != false).ToArray(); if (all.Length == 0) return (NotChecked, "", "The model has no concrete members."); double up = uls ? 1 : 1.4;
            double[]? Bending(Member m) => m.Factors is { } k && m.Concrete == true ? m.Role switch { Role.Column or Role.Beam => k[4..6], Role.Wall => k[0..2], _ => k[3..5] } : null;
            static double Table(Role r) => r switch { Role.Column => .7, Role.Slab => .25, _ => .35 };
            var unread = all.Where(m => Bending(m) == null).Select(m => m.Name).ToArray(); var read = all.Where(m => Bending(m) != null).ToArray(); bool Is(Member m, double v) => Bending(m)!.All(k => Math.Abs(k - v * up) < .006);
            string value = string.Join("; ", read.GroupBy(m => m.Role).OrderBy(g => g.Key).Select(g => $"{g.Key} {string.Join(", ", g.SelectMany(m => Bending(m)!).Distinct().Order().Take(5).Select(v => Show(v)))}"));
            if (read.Length > 0 && unread.Length == 0 && read.All(m => Is(m, .5))) return (Pass, value, "0.5 for every member, for sideways deflection (6.6.3.1.2). Two-way slabs without beams follow their own rule.");
            var above = read.Where(m => Bending(m)!.Max() > (m.Role == Role.Wall ? .7 : Table(m.Role)) * up + .006).Select(m => m.Name).ToArray(); if (above.Length > 0) return (Fail, value, "Stiffer than the table: " + List(above));
            var other = read.Where(m => !Is(m, Table(m.Role)) && !(m.Role == Role.Wall && Is(m, .7))).Select(m => m.Name).ToArray(); var whole = read.Where(m => m.Role == Role.Wall && Is(m, .7)).Select(m => m.Name).ToArray();
            string note = string.Join(" ", new[] { unread.Length > 0 ? $"Not read: {List(unread)}." : "", other.Length > 0 ? $"Softer than the table; record the reason: {List(other)}." : "", whole.Length > 0 ? $"Walls at the uncracked value; show that they stay uncracked: {List(whole)}." : "" }.Where(x => x != ""));
            return (note == "" ? Pass : NotChecked, value, note);
        });

        // Base shear of 12.8.1 with the period of the model, not longer than Cu Ta.
        (double V, double Least, double T) BaseShear(bool x)
        {
            var s = Sys(); double h = Height(); _ = Risk(); _ = Need(p.Sds, "SDS"); _ = Need(p.Sd1, "SD1"); _ = S1(); _ = Need(p.Tl, "TL"); if (Sdc() == 'A') throw new InvalidOperationException("Category A has its own forces (1.4).");
            var (tx, ty, _) = SeismicReviewEngine.Fundamental(output.Modes.Value); double t = (x ? tx : ty) ?? throw new InvalidOperationException($"No mode along {(x ? "X" : "Y")} was found."); t = Math.Min(t, LongestPeriod(s.FramesOnly, h, p.Sd1));
            var (cs, least) = Coefficient(p, s.R, t); double w = output.WeightKN.Value; return (cs * w, least * w, t);
        }
        foreach (var (axis, shear) in new[] { ("X", output.ShearX), ("Y", output.ShearY) })
        {
            Add("ASCE 12.8.1", $"Static base shear / V, {axis}", "≥ 1", true, () =>
            {
                var (v, least, t) = BaseShear(axis == "X"); double have = shear.Value.Static; string value = $"{Show(have / v)}; {Show(have, "0")} of {Show(v, "0")} kN, T {Show(t)} s"; if (have >= .99 * v) return (Pass, value, "V by Method 2, with the mass of the model as weight.");
                return have < .99 * least ? (Fail, value, "Below the least base shear of 12.8.1.1. Check the weight, R and the period.") : (NotChecked, value, "Below Method 2 but above the least value. Method 1, with the multi-period spectrum, may allow it.");
            });
            Add("ASCE 12.9.1.4", $"Spectrum base shear / V, {axis}", "≥ 1", true, () =>
            {
                var (v, least, t) = BaseShear(axis == "X"); double have = shear.Value.Spectrum; if (!(have > 0)) return (NotChecked, "", "The spectrum case has no base shear."); string value = $"{Show(have / v)}; {Show(have, "0")} of {Show(v, "0")} kN, T {Show(t)} s"; if (have >= .995 * v) return (Pass, value, "V by Method 2.");
                string scale = $"Multiply the spectrum forces by {Show(v / have)}."; return have < .995 * least ? (Fail, value, scale) : (NotChecked, value, scale + " Method 1, with the multi-period spectrum, may give a lower V.");
            });
        }
        foreach (string axis in new[] { "X", "Y" })
            Add("ASCE 12.9.1.1", $"Mass in all modes, {axis}", "≥ 90 %", true, () => { double sum = 100 * output.Modes.Value.Max(m => axis == "X" ? m.SumX : m.SumY); return (double.IsFinite(sum) ? sum >= 90 - 1e-6 ? Pass : Fail : NotChecked, $"{Show(sum, "0.0")} %", ""); });

        foreach (var (axis, drift, shear) in new[] { ("X", output.DriftX, output.ShearX), ("Y", output.DriftY, output.ShearY) })
            Add("ASCE 12.12.1", $"Design storey drift, {axis}", "Table 12.12-1", true, () =>
            {
                var s = Sys(); char c = Sdc(); double limit = DriftLimit(Risk()), k = s.Cd / Importance(p.Risk), rho = 1; if (s.FramesOnly && c >= 'D') limit /= rho = Need(p.Rho, "the redundancy factor ρ");
                var all = drift.Value; if (all.Length == 0 || all.Any(d => !double.IsFinite(d.Ratio))) return (NotChecked, "", "The drifts are not complete.");
                string about = $"Cd / Ie = {Show(k)}{(rho > 1 ? $", limit divided by ρ {Show(rho)} (12.12.1.1)" : "")}. The case must hold the elastic forces divided by R / Ie."; double more = 1;
                // 12.9.1.4.2: only (12.8-7), for S1 of 0.6 and above, raises the drift.
                if (p.S1 >= .6) { double floor = .5 * p.S1 / (s.R / Importance(p.Risk)) * output.WeightKN.Value; more = Math.Max(1, floor / shear.Value.Spectrum); if (more > 1) about += $" Raised by {Show(more)} (12.9.1.4.2)."; }
                var top = all.MaxBy(d => d.Ratio)!; double d = top.Ratio * k * more; string value = $"{Show(d, "0.0000")} at {top.Storey}; limit {Show(limit, "0.0000")}"; if (d <= limit + 1e-7) return (Pass, value, about);
                // Forces scaled up to V need not be used for drift.
                double scaled = 1; try { scaled = shear.Value.ScaleFactor * f.MetresPerUnit / (9.80665 * Importance(p.Risk) / s.R); } catch (InvalidOperationException) { }
                return scaled > 1.005 && p.S1 < .6 && d / scaled <= limit ? (NotChecked, value, $"Over the limit, but this case looks scaled up by {Show(scaled)} to reach V, which drift does not need (12.9.1.4.2). Check with an unscaled spectrum case.") : (Fail, value, about);
            });
        foreach (var (axis, drift) in new[] { ("X", output.DriftX), ("Y", output.DriftY) })
            Add("ASCE 12.8.7", $"Stability coefficient θ, {axis}", "≤ 0.10, else P-Delta and ≤ θmax", true, () =>
            {
                var s = Sys(); var by = drift.Value.ToDictionary(d => d.Storey, d => d.Ratio); var all = cuts.Value; bool included = input.PDelta.Value.Method != "None";
                var theta = all.Select(c => (c.Storey, Value: by.TryGetValue(c.Storey, out double d) && (axis == "X" ? c.ShearX : c.ShearY) is > 0 and var v ? c.GravityKN * d / v : double.NaN)).ToArray();
                var unread = theta.Where(t => !double.IsFinite(t.Value)).Select(t => t.Storey).ToArray(); if (unread.Length == theta.Length) return (NotChecked, "", "No storey has both drift and shear."); var top = theta.Where(t => double.IsFinite(t.Value)).MaxBy(t => t.Value);
                double at = included ? top.Value / (1 + top.Value) : top.Value, sure = GreatestTheta(s.Cd, 1), most = GreatestTheta(s.Cd, 1.25 / s.Omega); string value = $"{Show(top.Value, "0.0000")} at {top.Storey}; θmax {Show(sure)}", missing = unread.Length > 0 ? $" No value at {List(unread)}." : "";
                if (at > most + 1e-6) return (Fail, value, $"Above θmax {Show(most)} even with the least β of 1.25 / Ω0. Potentially unstable; redesign.{missing}"); if (top.Value <= .1 + 1e-6) return (unread.Length > 0 ? NotChecked : Pass, value, "P-Delta may be left out." + missing);
                if (at > sure + 1e-6) return (NotChecked, value, $"Above θmax for β = 1. Work out β, the storey shear over its capacity.{missing}"); if (!included) return (NotChecked, value, $"Above 0.10 without P-Delta in the analysis. Add it, or multiply forces and deflections by {Show(1 / (1 - top.Value))}.{missing}");
                return (unread.Length > 0 ? NotChecked : Pass, value, "P-Delta is in the analysis." + missing);
            });
        foreach (var (axis, drift) in new[] { ("X", output.WindDriftX), ("Y", output.WindDriftY) })
            Add("ASCE CC.2.2", $"Storey drift in wind, {axis}", "agreed limit; usual 1 / 600 to 1 / 400", false, () =>
            {
                var all = drift.Value; if (all.Length == 0 || all.Any(d => !double.IsFinite(d.Ratio))) return (NotChecked, "", "The drifts are not complete."); var top = all.MaxBy(d => d.Ratio)!; double n = Need(p.WindLimit, "the wind drift limit agreed for the project");
                return (top.Ratio <= 1 / n + 1e-9 ? Pass : Fail, $"1 / {(top.Ratio > 0 ? Show(1 / top.Ratio, "0") : "∞")} at {top.Storey}; limit 1 / {Show(n)}", "The standard sets no limit; the range is from its commentary. Use a service wind, not the strength wind.");
            });

        // ---------- ACI 318M-25 ----------
        const string noColumns = "The model has no concrete columns.", noBeams = "No concrete beam meets a column or wall.", noPiers = "The model has no wall piers.";
        (string, string, string) Special(Func<(string, string, string)> test) => Sys().SpecialFrames ? test() : (NotNeeded, "", $"{Sys().Name} has no special moment frame. Other frames follow 18.3, 18.4 or 18.14.");
        Add("ACI 19.2.1", "Concrete strength f'c", "≥ 21 MPa in special systems, else 17", null, () =>
        {
            var s = Sys(); double need = s.SpecialFrames || s.SpecialWalls ? 21 : 17; return As(DuctileChecklist.Every(input.Members.Value.Where(m => m.Concrete != false).Select(m => { double g = m.Concrete == true ? m.GradeMPa : double.NaN; return (m.Name, g, g >= need - .05); }), true, " MPa", "The model has no concrete members."), "Grade 690 bars need 35 MPa.");
        });
        Add("ACI 20.2.2.4", "Steel strength in beams and columns", "Table 20.2.2.4(a)", null, () =>
        {
            var s = Sys(); double main = s.SpecialFrames || s.FramesOnly ? 550 : 690, links = s.SpecialFrames ? 550 : 420;
            return As(DuctileChecklist.Every(input.Bars.Value.SelectMany(b => new[] { (b.MainMPa, main), (b.ShearMPa, links) }.Select(x => (b.Section, b.Read ? x.Item1 / x.Item2 : double.NaN, x.Item1 <= x.Item2 + .5))), false, " of the limit", "No concrete column or beam sections in use."), $"Main bars {Show(main)}, shear bars {Show(links)} MPa. Special systems need ASTM A706 bars, or the tests of 20.2.2.5.");
        });
        Add("ACI 18.6.2.1 a", "Beam clear span / depth", "≥ 4 d", null, () => Special(() =>
        {
            // d is not in the model: 4 h is always enough, and 4 x 0.8 h is too short for any usual cover.
            var r = DuctileChecklist.Every(members.Beams.Value.Select(b => { double x = b.Clear / b.Depth; return (b.Name, x >= 4 - 1e-6 || b.Whole && x < 3.2 ? x : double.NaN, x >= 4 - 1e-6); }), true, "", noBeams);
            return As(r, r.Ok == null && members.Beams.Value.Length > 0 ? "Here a beam between 3.2 and 4 depths long, or drawn in pieces: compare its full clear span with 4 d by hand." : "");
        }));
        Add("ACI 18.6.2.1 b", "Beam width / least width", "≥ 0.3 h and 250 mm", null, () => Special(() => As(DuctileChecklist.Every(members.Beams.Value.Select(b => { double need = Math.Max(250, .3 * b.Depth); return (b.Name, b.Width / need, b.Width >= need - .5); }), true, "", noBeams))));
        Add("ACI 18.6.2.1 c", "Beam width / width allowed by the column", "≤ 1", null, () => Special(() => As(DuctileChecklist.Every(members.Beams.Value.Select(b => (b.Name, b.Width / b.Widest, b.Width <= b.Widest + .5)), false, "", noBeams))));
        Add("ACI 18.7.2.1", "Least column size", "≥ 300 mm", null, () => Special(() => As(DuctileChecklist.Every(members.Columns.Value.Select(c => (c.Name, c.Least, c.Least >= 300 - .5)), true, " mm", noColumns))));
        Add("ACI 18.7.2.1", "Column width / depth", "≥ 0.4", null, () => Special(() => As(DuctileChecklist.Every(members.Columns.Value.Where(c => !c.Round).Select(c => (c.Name, c.Least / c.Most, c.Least / c.Most >= .4 - 1e-6)), true, "", "The model has no rectangular columns."))));
        double Axial(DuctileChecklist.Column c) => members.AxialKN.Value.TryGetValue(c.Name, out double kn) ? kn * 1000 / c.AreaMm2 / c.Fck : double.NaN;
        Add("ACI 18.7.3.2", "Column strength / beam strength at joints, from ETABS", "≥ 1.2", true, () => Special(() =>
        {
            var all = members.Joints.Value.Where(j => !double.IsNaN(j.ColumnBeam)).ToArray(); if (all.Length == 0) return (NotChecked, "", "ETABS gives no ratio. It does so for special frames whose beams have beam bars.");
            // 18.7.3.1: not needed where the column ends and carries less than 0.1 Ag f'c.
            var light = members.Columns.Value.Where(c => Axial(c) < .1).Select(c => c.Name).ToHashSet(); var joints = all.Where(j => !(j.Roof && light.Contains(j.Name))).ToArray(); string roof = joints.Length < all.Length ? $"{all.Length - joints.Length} roof joints left out (18.7.3.1)." : "";
            var r = DuctileChecklist.Every(joints.Select(j => (j.Name, j.ColumnBeam, j.ColumnBeam >= 1.2 - 1e-3)), true, "", "Only roof joints have a ratio.", roof);
            return r.Ok == true ? (NotChecked, r.Value, $"Within the limit in ETABS, but the clause asks for the lowest column strength of all combinations. Check the lowest joints with the column P-M tool. {roof}".Trim()) : As(r);
        }));
        Add("ACI 18.7.5.4", "Column axial load / (Ag f'c), earthquake combinations", "≤ 0.30, else more links", true, () => Special(() =>
        {
            var r = DuctileChecklist.Every(members.Columns.Value.Select(c => { double s = Axial(c); return (c.Name, s, s <= .3 + 1e-6 && c.Fck <= 70.05); }), false, "", noColumns);
            return r.Ok == false ? (NotChecked, r.Value, r.Note + " Not a failure: above 0.30, or with f'c above 70 MPa, links must also meet expression (c) and support every bar.") : As(r);
        }));
        Add("ACI 18.8.4", "Joint shear / strength, from ETABS", "≤ 1", true, () => Special(() =>
            As(DuctileChecklist.Every(members.Joints.Value.Where(j => !double.IsNaN(j.Shear)).Select(j => (j.Name, j.Shear, j.Shear <= 1 + 1e-3)), false, "", "ETABS gives no ratio. It does so for special and intermediate frames."), "φ 0.85. By ETABS rules on which beams confine the joint.")));
        Add(Systems.FirstOrDefault(s => s.Name == p.System)?.SpecialWalls == false ? "ACI 11.5.4.2" : "ACI 18.10.4.4", "Wall shear / greatest strength", "φ 0.66 √f'c Acv", true, () =>
        {
            var s = Sys(); var force = members.PierForces.Value; double Shear(DuctileChecklist.Pier q) => force.TryGetValue(q.Name, out var v) ? v.ShearKN * 1000 / (q.Length * q.Thickness * Math.Sqrt(Math.Min(q.Fck, s.SpecialWalls ? 85 : double.PositiveInfinity))) : double.NaN;
            if (!s.SpecialWalls) return As(DuctileChecklist.Every(members.Piers.Value.Select(q => { double r = Shear(q) / (.75 * .66); return (q.Name, r, r <= 1 + 1e-9); }), false, " of the limit", noPiers, "All combinations."));
            double h = Height(); var all = members.Piers.Value.Select(q => (q.Name, Raw: Shear(q), Up: WallDemand(h, q.Length))).ToArray();
            // Fails without any increase at the most one segment may take (0.83, αsh 1.2); passes with the largest increase at 0.66.
            var sure = DuctileChecklist.Every(all.Select(q => (q.Name, q.Raw / (.75 * .83 * 1.2), q.Raw <= .75 * .83 * 1.2 + 1e-9)), false, " of 0.83 √f'c with αsh 1.2", noPiers); if (sure.Ok == false) return (Fail, sure.Value, sure.Note + " Over the limit before any increase for overstrength.");
            var r = DuctileChecklist.Every(all.Select(q => (q.Name, q.Raw * q.Up / .66, q.Raw * q.Up <= .66 + 1e-9)), false, " of the limit", noPiers, "With the whole shear raised by Ωv ωv of 18.10.3.3 for this height.");
            return r.Ok == false ? (NotChecked, r.Value, r.Note + " Raise only the earthquake part, and use 0.83 for one segment where the sum of all segments is within 0.66.") : As(r);
        });
        Add("ACI 18.10.4.5", "Coupling beam shear / greatest strength", "φ 0.83 √f'c Acw", true, () =>
        {
            if (!Sys().SpecialWalls) return (NotChecked, "", "This clause is for special walls. Check the beams over openings as beams (22.5.1.2).");
            double Ratio(DuctileChecklist.Coupling c) => c.ShearKN * 1000 / (c.Depth * c.Thickness * Math.Sqrt(c.Fck)) / (.83 * .75);
            var r = DuctileChecklist.Every(members.Couplings.Value.Select(c => { double x = Ratio(c); return (c.Name, x, x <= 1 + 1e-9); }), false, " of the limit", "The model has no spandrels.", "φ 0.75.");
            return r.Ok == false && members.Couplings.Value.All(c => !(Ratio(c) > .85 / .75)) ? (NotChecked, r.Value, r.Note + " Within the limit only with φ 0.85, which is for diagonal bars.") : As(r);
        });
        Add("ACI 18.10.7.2", "Coupling beams that need diagonal bars", "clear span / h < 2 and Vu ≥ 0.33 √f'c Acw", true, () =>
        {
            if (!Sys().SpecialWalls) return (NotNeeded, "", "No special walls."); var all = members.Couplings.Value; if (all.Length == 0) return (NotChecked, "", "The model has no spandrels.");
            var unread = all.Where(c => !double.IsFinite(c.Clear / c.Depth) || !double.IsFinite(c.ShearKN * c.Fck * c.Thickness)).Select(c => c.Name).ToArray(); var need = all.Where(c => c.Clear / c.Depth < 2 && c.ShearKN * 1000 >= .33 * Math.Sqrt(c.Fck) * c.Depth * c.Thickness * (1 - 1e-6)).Select(c => c.Name).ToArray();
            return (need.Length + unread.Length > 0 ? NotChecked : Pass, $"{need.Length} of {all.Length}", need.Length > 0 ? $"Confirm diagonal bars in {List(need)}." : unread.Length > 0 ? "Not read: " + List(unread) : "Normal-weight concrete.");
        });
        Add("ACI 18.10.6.4", "Wall thickness / least at a boundary element", "≥ storey height / 16 and 300 mm", null, () =>
        {
            if (!Sys().SpecialWalls) return (NotNeeded, "", "No special walls."); var r = DuctileChecklist.Every(members.Walls.Value.Select(w => { double need = Math.Max(300, w.StoreyMm / 16); return (w.Name, w.Thickness / need, w.Thickness >= need - .5); }), true, "", "The model has no concrete walls.");
            return r.Ok == false ? (NotChecked, r.Value, r.Note + " Not a failure: the height rule counts where 18.10.6 asks for a special boundary element, and 300 mm where the compressed zone is 3/8 of the wall length or more. Thicken the ends there.") : As(r);
        });
        Add("ASCE 2.3, 12.3 to 12.10; ACI 18.6 to 18.14", "Combinations, vertical earthquake, weak storeys, diaphragms, bars, links, boundary elements and foundations", "", null, () => (NotChecked, "", "Not covered here. For combinations use Numbered load combinations; for bars, links and wall ends use the code detailing window in Detailing."));
        return rows.ToArray();
    }

    // ---------- ETABS ----------
    internal static DataRow[] Table(cSapModel model, string key) { try { return [.. AnalysisTables.Read(model, key).Rows.Cast<DataRow>()]; } catch (InvalidOperationException) { return []; } } // a table without rows
    internal static bool Yes(DataRow r, string field) => r.Table.Columns.Contains(field) && $"{r[field]}".Equals("Yes", StringComparison.OrdinalIgnoreCase);
    internal static double Of(DataRow r, string field) => r.Table.Columns.Contains(field) && double.TryParse($"{r[field]}", NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN;
    /// <summary>A pattern with several positions of the load is solved as NAME(1/3), NAME(2/3) and so on; only those rows show the period.</summary>
    internal static string Parent(DataRow r) => Yes(r, "IsAuto") && System.Text.RegularExpressions.Regex.Match($"{r["Name"]}", @"^(.+)\(\d+/\d+\)$") is { Success: true } m ? m.Groups[1].Value : "";
    /// <summary>Whether every pattern of a static case holds 5 % eccentricity to both sides. Patterns: rows of the automatic earthquake tables.</summary>
    internal static bool Eccentric(cSapModel model, string name, bool x, DataRow[] patterns)
    {
        string axis = x ? "X" : "Y"; int n = 0; string[] kinds = [], loads = []; double[] sf = []; ModelWriteGuard.Check(model.LoadCases.StaticLinear.GetLoads(name, ref n, ref kinds, ref loads, ref sf), "Read loads of " + name);
        bool Both(string pattern) => patterns.Where(r => $"{r["Name"]}" == pattern).ToArray() is { Length: > 0 } own && own.Any(r => Yes(r, $"{axis}DirPlusE")) && own.Any(r => Yes(r, $"{axis}DirMinusE")) && own.Where(r => Yes(r, $"{axis}DirPlusE") || Yes(r, $"{axis}DirMinusE")).All(r => Of(r, "EccRatio") >= .05 - 1e-6);
        return n > 0 && loads.Take(n).All(Both);
    }
    internal static Facts Read(cSapModel model, OutputChecklist.Cases pick)
    {
        using var selection = new KeepSelection(model); double metres = GravityUnits.From(model.GetPresentUnits()).Metres;
        static Fact<T> Try<T>(Func<T> read) { try { return new(read()); } catch (Exception ex) { return new(ex.Message, false); } }
        var auto = Table(model, "Load Pattern Definitions - Auto Seismic - ASCE 7-22"); var plain = Table(model, "Load Pattern Definitions - Auto Seismic - User Coefficient");
        Fact<Twist> Turning(string name, bool x) => Try(() =>
        {
            string axis = x ? "X" : "Y"; ModelWriteGuard.Require(model.GetModelIsLocked(), "Run the analysis first. The model has no results."); ModelWriteGuard.Require(name != "", $"Choose the static earthquake case {axis}.");
            string[] shown = []; bool eccentric = Eccentric(model, name, x, [.. auto, .. plain]); var tables = model.DatabaseTables; int k = 0; ModelWriteGuard.Check(tables.GetLoadCasesSelectedForDisplay(ref k, ref shown), "Read table cases"); shown = k == 0 ? [] : shown;
            try
            {
                string[] only = [name]; ModelWriteGuard.Check(tables.SetLoadCasesSelectedForDisplay(ref only), "Choose table case");
                var rows = AnalysisTables.Read(model, "Diaphragm Max Over Avg Drifts").Rows.Cast<DataRow>().Where(r => $"{r["OutputCase"]}" == name && $"{r["Item"]}".EndsWith(" " + axis, StringComparison.Ordinal)).ToArray();
                ModelWriteGuard.Require(rows.Length > 0, $"No diaphragm drifts along {axis} for {name}.");
                return new Twist(rows.GroupBy(r => $"{r["Story"]} {$"{r["Item"]}"[..^2]}").Select(g => (g.Key, g.Max(r => Of(r, "Ratio")))).ToArray(), eccentric);
            }
            finally { ModelWriteGuard.Check(tables.SetLoadCasesSelectedForDisplay(ref shown), "Restore table cases"); }
        });
        return new(Turning(pick.EqX, true), Turning(pick.EqY, false), Try(() => auto.Where(r => Parent(r) == "").Select(r =>
            new Pattern($"{r["Name"]}", Of(r, "R"), Of(r, "I"), Of(r, "Omega"), Of(r, "Cd"), Of(r, "Sds"), Of(r, "Sd1"), Of(r, "S1"), Of(r, "TL"), auto.Where(q => $"{q["Name"]}" == $"{r["Name"]}" || Parent(q) == $"{r["Name"]}").Select(q => Of(q, "TUsed")).Where(t => t > 0).DefaultIfEmpty(double.NaN).Max(), Yes(r, "XDir") || Yes(r, "XDirPlusE") || Yes(r, "XDirMinusE") ? "X" : Yes(r, "YDir") || Yes(r, "YDirPlusE") || Yes(r, "YDirMinusE") ? "Y" : ""))
            .Where(q => !double.IsNaN(q.R)).ToArray()), metres);
    }
}

/// <summary>ASCE 7-22 and ACI 318M-25 for the open model with <see cref="UsTallChecklist"/>. Reads only.</summary>
internal sealed class UsTallForm : OutputChecklistForm
{
    private readonly ComboBox system = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 270, AccessibleName = "Structural system" }, risk = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70, AccessibleName = "Risk category" };
    private readonly Dictionary<string, TextBox> values = [];
    protected override bool NeedsSetup => false;

    internal UsTallForm(cSapModel model) : base(model, "ASCE 7 and ACI 318 high-rise",
        "ASCE/SEI 7-22 (12.2 to 12.12, commentary CC.2.2) and ACI 318M-25 (6.6, 11.5, 18.6 to 18.10, 19.2, 20.2) for concrete buildings. The ACI 318-19 design code of ETABS gives the joint ratios. Combinations, bars, links, boundary elements, diaphragms and foundations are not covered in this window.",
        "Bars, combinations and diaphragms are not covered here.")
    {
        system.Items.Add(""); system.Items.AddRange(UsTallChecklist.Systems.Select(s => s.Name).ToArray()); risk.Items.Add(""); risk.Items.AddRange(UsTallChecklist.Risks);
        Bar.SetFlowBreak(Bar.Controls[^1], true); Bar.Controls.AddRange([Caption("Structural system"), system, Caption("Risk category"), risk]);
        foreach (string name in new[] { "SDS", "SD1", "S1", "TL (s)", "Height hn (m)", "ρ", "Wind drift 1 /" })
        {
            var box = new TextBox { Width = 55, AccessibleName = name }; box.TextChanged += (_, _) => Clear("Press Check model."); values.Add(name, box); Bar.Controls.AddRange([Caption(name), box]);
        }
        foreach (var box in new[] { system, risk }) box.SelectedIndexChanged += (_, _) => Clear("Press Check model.");
        UiTheme.Apply(this);
    }

    protected override string Chosen => $"{base.Chosen}; Structural system: {system.Text}; Risk category: {risk.Text}; {string.Join("; ", values.Select(v => $"{v.Key}: {v.Value.Text}"))}";

    protected override Row[] Check(ProjectSetup setup, bool uls)
    {
        double Number(string name)
        {
            string text = values[name].Text.Trim(); if (text == "") return double.NaN;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) && v >= 0 ? v : throw new InvalidOperationException($"{name} is not a number.");
        }
        var project = new UsTallChecklist.Project(system.Text, risk.Text, Number("SDS"), Number("SD1"), Number("S1"), Number("TL (s)"), Number("Height hn (m)"), Number("ρ"), Number("Wind drift 1 /"));
        var input = InputChecklist.Read(Model);
        return UsTallChecklist.Compare(project, input, OutputChecklist.Read(Model, Picked), DuctileChecklist.Read(Model, input, DuctileChecklist.Code.American), TallComplianceChecklist.Read(Model, Picked), UsTallChecklist.Read(Model, Picked), uls);
    }
}
