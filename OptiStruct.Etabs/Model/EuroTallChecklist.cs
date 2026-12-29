using System.Data;
using System.Globalization;
using ETABSv1;
using static CSiNET8PluginExample1.InputChecklist;

namespace CSiNET8PluginExample1;

/// <summary>
/// Concrete high-rise buildings against EN 1998-1:2004, clause by clause. Nationally determined values are typed in the window, because each country sets its own.
/// A rule that rests on something the model does not hold is NOT CHECKED, unless it fails whatever that value is.
/// </summary>
internal static class EuroTallChecklist
{
    /// <summary>Table 5.1 with αu/α1 of 5.2.2.2(5). MediumAlpha, HighAlpha: whether the table multiplies by αu/α1. Frames: 4.4.2.3(4) applies. Otherwise kw of 5.2.2.2(11) applies.</summary>
    internal sealed record EuroSystem(string Name, double Medium, bool MediumAlpha, double High, bool HighAlpha, double Alpha, bool Frames = false);
    internal static readonly EuroSystem[] Systems =
    [
        new("Frames, several bays", 3, true, 4.5, true, 1.3, true),
        new("Frames, one bay", 3, true, 4.5, true, 1.2, true),
        new("Dual, frames take more", 3, true, 4.5, true, 1.3, true),
        new("Dual, walls take more", 3, true, 4.5, true, 1.2),
        new("Coupled walls", 3, true, 4.5, true, 1.2),
        new("Uncoupled walls, more than two each way", 3, false, 4, true, 1.1),
        new("Uncoupled walls, two each way", 3, false, 4, true, 1),
        new("Torsionally flexible", 2, false, 3, false, 1)
    ];
    internal static readonly string[] Classes = ["DCL", "DCM", "DCH"], YesNo = ["Yes", "No"];
    /// <summary>4.4.3.2(1).</summary>
    internal static readonly (string Name, double Limit)[] Finishes = [("Brittle", .005), ("Ductile", .0075), ("None, or kept clear", .01)];

    /// <summary>Typed in the window: text empty and numbers NaN until entered. Ag: γI agR in g. Nu: ν of 4.4.3.2(2).</summary>
    internal sealed record Project(string System, string Class, string PlanRegular, string HeightRegular, string Finish, double Ag, double S, double Tb, double Tc, double Td, double Beta, double Q, double Nu, double AlphaCc, double GammaC, double WindLimit);
    /// <summary>One automatic Eurocode 8 earthquake pattern. Ag in g.</summary>
    internal sealed record Pattern(string Name, double Ag, double S, double Tb, double Tc, double Td, double Beta, double Q, double Lambda, double PeriodUsed);
    /// <summary>EccentricX, EccentricY: 5 % to both sides is in the static case.</summary>
    internal sealed record Facts(Fact<bool> EccentricX, Fact<bool> EccentricY, Fact<Pattern[]> Patterns);

    private static string Show(double v, string format = "0.###") => v.ToString(format, CultureInfo.InvariantCulture);
    private static string List(IEnumerable<string> names) { var all = names.Distinct().ToArray(); return string.Join(", ", all.Take(6)) + (all.Length > 6 ? $" and {all.Length - 6} more" : ""); }

    // ---------- the equations ----------
    /// <summary>(3.13) to (3.16), in g.</summary>
    internal static double Spectrum(Project p, double t)
    {
        double top = p.Ag * p.S * 2.5 / p.Q, floor = p.Beta * p.Ag;
        return t < p.Tb ? p.Ag * p.S * (2 / 3d + t / p.Tb * (2.5 / p.Q - 2 / 3d)) : t <= p.Tc ? top : Math.Max(floor, t <= p.Td ? top * p.Tc / t : top * p.Tc * p.Td / (t * t));
    }
    /// <summary>λ of 4.3.3.2.2(1).</summary>
    internal static double Lambda(double t, double tc, int storeys) => t <= 2 * tc && storeys > 2 ? .85 : 1;
    /// <summary>(5.1) with Table 5.1 for DCM and DCH.</summary>
    internal static double GreatestQ(EuroSystem s, bool high, double alpha, double kw, bool heightRegular)
    {
        double q = high ? s.High : s.Medium; if (high ? s.HighAlpha : s.MediumAlpha) q *= alpha; return Math.Max(1.5, q * kw * (heightRegular ? 1 : .8));
    }
    /// <summary>Greatest wall shear in kN by crushing of the struts at 45 degrees: EN 1992-1-1:2004 (6.9) with αcw 1 and ν1 = 0.6 (1 - fck / 250), and the lever arm 0.8 lw of EN 1998-1 5.5.3.4.2.</summary>
    internal static double WallShear(double length, double thickness, double fck, double fcd) => .8 * length * thickness * .6 * (1 - fck / 250) * fcd / 2 / 1000;

    internal static Row[] Compare(Project p, InputChecklist.Facts input, OutputChecklist.Facts output, DuctileChecklist.Facts members, Fact<TallComplianceChecklist.Cut[]> cuts, Facts f, bool uls)
    {
        var rows = new List<Row>();
        double Need(double v, string what) => double.IsFinite(v) && v > 0 ? v : throw new InvalidOperationException($"Enter {what}.");
        EuroSystem Sys() => Systems.FirstOrDefault(s => s.Name == p.System) ?? throw new InvalidOperationException("Choose the structural system.");
        string Class() => Classes.Contains(p.Class) ? p.Class : throw new InvalidOperationException("Choose the ductility class.");
        bool Yes(string v, string what) => YesNo.Contains(v) ? v == "Yes" : throw new InvalidOperationException($"Choose whether the building is regular in {what}.");
        double Q() => p.Q >= 1 ? Need(p.Q, "q") : throw new InvalidOperationException("Enter q, at least 1.");
        void Action() { Need(p.Ag, "ag"); Need(p.S, "S"); Need(p.Tb, "TB"); Need(p.Tc, "TC"); Need(p.Td, "TD"); Need(p.Beta, "β"); Q(); if (!(p.Tb < p.Tc && p.Tc < p.Td)) throw new InvalidOperationException("TB, TC and TD must rise in this order."); }
        double Fcd(double fck) => Need(p.AlphaCc, "αcc") * fck / Need(p.GammaC, "γC");
        void Add(string clause, string item, string limit, bool? needUls, Func<(string Result, string Value, string Note)> test)
        {
            (string Result, string Value, string Note) r;
            if (needUls is bool u && u != uls) r = (NotChecked, "", $"Check this with the {(u ? "ULS" : "SLS")} model open.");
            else try { r = test(); } catch (InvalidOperationException ex) { r = (NotChecked, "", ex.Message); }
            rows.Add(new(clause, item, limit, r.Value, r.Result, r.Note));
        }
        static (string, string, string) As((bool? Ok, string Value, string Note) r, string more = "") => (r.Ok == null ? NotChecked : r.Ok == true ? Pass : Fail, r.Value, $"{r.Note} {more}".Trim());

        // ---------- system and seismic action ----------
        Add("EN 1998-1 5.2.1, 5.3.1", "Ductility class", "DCL only in low seismicity", null, () =>
        {
            string c = Class(); if (c != "DCL") return (Pass, c, "Some countries limit the use of a class; see the National Annex.");
            double ag = Need(p.Ag, "ag"), s = Need(p.S, "S"); string value = $"DCL; ag {Show(ag)} g, ag S {Show(ag * s)} g"; bool one = ag <= .08 + 1e-9, two = ag * s <= .1 + 1e-9;
            return one && two ? (Pass, value, "Low seismicity by both recommended limits, 0.08 g and 0.10 g.") : (NotChecked, value, (one || two ? "Only one of the two recommended limits, 0.08 g for ag and 0.10 g for ag S, is met." : "Above both recommended limits, 0.08 g for ag and 0.10 g for ag S.") + " Use DCM or DCH, or show that the National Annex allows DCL.");
        });
        Add("EN 1998-1 5.2.2.2, 5.3.3", "Behaviour factor q", "Table 5.1", null, () =>
        {
            double q = Q(); string c = Class(); if (c == "DCL") return (q <= 1.5 + 1e-9 ? Pass : Fail, $"{Show(q)}; limit 1.5", "Class DCL.");
            var s = Sys(); bool high = c == "DCH", plan = Yes(p.PlanRegular, "plan"), height = Yes(p.HeightRegular, "elevation"); double alpha = plan ? s.Alpha : (1 + s.Alpha) / 2;
            double Limit(double a, double kw) => GreatestQ(s, high, a, kw, height); string about = $"{s.Name}, {c}{(height ? "" : ", reduced by 20 % for elevation")}.", unsure = "";
            if (!s.Frames)
            {
                // kw = (1 + αo) / 3, at most 1: it is 1 when even the longest wall is at least twice as high as long.
                double tall = 0; try { var st = input.Storeys.Value; if (members.Piers.Value.All(w => double.IsFinite(w.Length))) tall = (st.Storeys.Max(x => x.TopM) - st.BaseM) * 1000 / members.Piers.Value.Max(w => w.Length); } catch (InvalidOperationException) { }
                if (!(tall >= 2)) { if (q <= Limit(alpha, .5) + 1e-9) return (Pass, $"{Show(q)}; limit {Show(Limit(alpha, .5))} or more", about + " Within the limit with the least kw of 0.5."); unsure = " The factor kw is not known: the walls need pier names and a height of at least twice their length."; }
            }
            double limit = Limit(alpha, 1); string value = $"{Show(q)}; limit {Show(limit)}"; if (q <= limit + 1e-9) return (unsure == "" ? Pass : NotChecked, value, about + unsure);
            return (high ? s.HighAlpha : s.MediumAlpha) && q <= Limit(1.5, 1) + 1e-9 ? (NotChecked, value, about + " Above the limit with the approximate αu/α1. Show the higher ratio, at most 1.5, by a pushover analysis (5.2.2.2(7))." + unsure) : (Fail, value, about);
        });
        double Storeys() => input.Storeys.Value.Storeys.Length;
        Add("EN 1998-1 3.2.2.5", "Earthquake values in the model", "as entered", null, () =>
        {
            Action(); var all = f.Patterns.Value; if (all.Length == 0) return (NotChecked, "", "No automatic Eurocode 8 pattern. Other patterns hold no ag, S or q."); int n = (int)Storeys(); var wrong = new List<string>();
            (string, double, Func<Pattern, double>)[] want = [("ag", p.Ag, x => x.Ag), ("S", p.S, x => x.S), ("TB", p.Tb, x => x.Tb), ("TC", p.Tc, x => x.Tc), ("TD", p.Td, x => x.Td), ("β", p.Beta, x => x.Beta), ("q", p.Q, x => x.Q)];
            foreach (var x in all)
            {
                foreach (var (name, value, get) in want) if (!(Math.Abs(get(x) - value) <= .0006 + .001 * value)) wrong.Add($"{x.Name}: {name} {Show(get(x), "0.####")}, entered {Show(value, "0.####")}");
                double least = double.IsFinite(x.PeriodUsed) ? Lambda(x.PeriodUsed, p.Tc, n) : 1; if (!(x.Lambda >= least - 1e-3)) wrong.Add($"{x.Name}: λ {Show(x.Lambda)}, needs {Show(least)} at {Show(x.PeriodUsed)} s (4.3.3.2.2)");
            }
            return (wrong.Count > 0 ? Fail : Pass, List(all.Select(x => x.Name)), string.Join("; ", wrong.Take(8)));
        });

        // ---------- analysis ----------
        double Period(bool x) { var (tx, ty, _) = SeismicReviewEngine.Fundamental(output.Modes.Value); return (x ? tx : ty) ?? throw new InvalidOperationException($"No mode along {(x ? "X" : "Y")} was found."); }
        foreach (string axis in new[] { "X", "Y" })
        {
            bool x = axis == "X"; var shear = x ? output.ShearX : output.ShearY; var stiff = x ? output.StiffX : output.StiffY;
            Add("EN 1998-1 4.2.3.3", $"Storey stiffness, {axis}", "constant or falling gently upwards", true, () =>
            {
                if (!Yes(p.HeightRegular, "elevation")) return (NotNeeded, "", "Taken as not regular in elevation: modal analysis, and q reduced by 20 %."); var s = stiff.Value;
                if (s.Length < 2 || s.Any(k => k.Steps.Length != s[0].Steps.Length || k.Steps.Length == 0 || k.Steps.Any(v => !(v > 0)))) return (NotChecked, "", "Storey stiffness is not complete.");
                // The code gives no number, so this is for the engineer.
                var all = Enumerable.Range(1, s.Length - 1).Select(i => (s[i].Storey, Low: s[i].Steps.Select((k, j) => k / s[i - 1].Steps[j]).Min(), High: s[i].Steps.Select((k, j) => k / s[i - 1].Steps[j]).Max())).ToArray(); var low = all.MinBy(r => r.Low); var high = all.MaxBy(r => r.High);
                string value = $"over the storey above: {Show(low.Low)} at {low.Storey} to {Show(high.High)} at {high.Storey}"; const string also = "The mass must also stay even, with setbacks within Figure 4.1.";
                return (NotChecked, value, $"{(low.Low < 1 - 1e-6 ? "A storey is less stiff than the one above." : "No storey is less stiff than the one above.")} The code sets no number: judge whether any change is abrupt. {also}");
            });
            Add("EN 1998-1 4.3.3.2.1", $"Static method allowed, {axis}", "T1 ≤ 4 TC and 2.0 s", true, () =>
            {
                double tc = Need(p.Tc, "TC"), t = Period(x); bool regular = Yes(p.HeightRegular, "elevation"); string value = $"T1 {Show(t)} s; limit {Show(Math.Min(4 * tc, 2))} s"; if (t <= Math.Min(4 * tc, 2) + 1e-9 && regular) return (Pass, value, "Also needs the regularity in elevation that was entered.");
                return (NotChecked, value, $"{(regular ? "The period is too long." : "Not regular in elevation.")} The static method is not allowed. Confirm that the design combinations use the response spectrum cases.");
            });
            Add("EN 1998-1 4.3.3.2.2", $"Static base shear / Fb, {axis}", "≥ 1", true, () =>
            {
                Action(); double t = Period(x), fb = Spectrum(p, t) * output.WeightKN.Value * Lambda(t, p.Tc, (int)Storeys()), have = shear.Value.Static;
                return (have >= .99 * fb ? Pass : Fail, $"{Show(have / fb)}; {Show(have, "0")} of {Show(fb, "0")} kN, T1 {Show(t)} s", "Fb = Sd(T1) m λ with the mass of the model.");
            });
            Add("EN 1998-1 3.2.2.5, 4.3.3.3", $"Spectrum base shear / share of one mode, {axis}", "≥ 1", true, () =>
            {
                Action(); double w = output.WeightKN.Value, have = shear.Value.Spectrum; if (!(have > 0)) return (NotChecked, "", "The spectrum case has no base shear."); var top = output.Modes.Value.MaxBy(m => Spectrum(p, m.Period) * (x ? m.X : m.Y))!; double one = Spectrum(p, top.Period) * (x ? top.X : top.Y) * w;
                string value = $"{Show(have / one)}; {Show(have, "0")} of {Show(one, "0")} kN, mode of {Show(top.Period)} s"; const string about = "The code sets no least value from the static method.";
                return have >= .99 * one ? (Pass, value, about) : (Fail, value, "All modes together cannot give less than one mode. The spectrum function, q, ag or the scale factor is not the one entered. " + about);
            });
            Add("EN 1998-1 4.3.3.3.1", $"Mass in all modes, {axis}", "≥ 90 %", true, () => { double sum = 100 * output.Modes.Value.Max(m => x ? m.SumX : m.SumY); return (double.IsFinite(sum) ? sum >= 90 - 1e-6 ? Pass : Fail : NotChecked, $"{Show(sum, "0.0")} %", sum >= 90 - 1e-6 ? "" : "Add modes, or meet 4.3.3.3.1(3) b or (5) by hand."); });
            Add("EN 1998-1 4.3.2", $"Accidental eccentricity, {axis}", "± 5 %", null, () => (x ? f.EccentricX : f.EccentricY).Value ? (Pass, "5 % to both sides", "In the static earthquake case. Confirm the same in the spectrum case.") : (NotChecked, "", "The static case does not hold 5 % to both sides. Confirm how accidental torsion enters the design."));
        }
        Add("EN 1998-1 4.3.1(6), (7)", "Stiffness factors, ULS model", "0.50 in bending and in shear", true, () =>
        {
            var all = input.Members.Value.Where(m => m.Concrete != false && m.Role != Role.Slab).ToArray(); if (all.Length == 0) return (NotChecked, "", "The model has no concrete columns, beams or walls.");
            static double[] Bending(Member m) => m.Role == Role.Wall ? m.Factors![0..2] : m.Factors![4..6]; static double[] Shear(Member m) => m.Role == Role.Wall ? m.Factors![2..3] : m.Factors![1..3];
            var unread = all.Where(m => m.Factors == null || m.Concrete == null).Select(m => m.Name).ToArray(); var read = all.Where(m => m.Factors != null && m.Concrete == true).ToArray();
            string value = string.Join("; ", read.GroupBy(m => m.Role).OrderBy(g => g.Key).Select(g => $"{g.Key} {string.Join(", ", g.SelectMany(Bending).Distinct().Order().Take(5).Select(v => Show(v)))}, shear {string.Join(", ", g.SelectMany(Shear).Distinct().Order().Take(5).Select(v => Show(v)))}"));
            var whole = read.Where(m => Bending(m).Max() > .994).Select(m => m.Name).ToArray(); if (whole.Length > 0) return (Fail, value, "Uncracked in bending: " + List(whole));
            var stiffer = read.Where(m => Bending(m).Max() > .506).Select(m => m.Name).ToArray(); var shearing = read.Where(m => Shear(m).Max() > .506).Select(m => m.Name).ToArray(); var softer = read.Where(m => Bending(m).Concat(Shear(m)).Min() < .494).Select(m => m.Name).ToArray();
            string note = string.Join(" ", new[] { unread.Length > 0 ? $"Not read: {List(unread)}." : "", stiffer.Length > 0 ? $"Above 0.5 in bending; show it by an analysis of the cracked members: {List(stiffer)}." : "", shearing.Length > 0 ? $"Shear stiffness above 0.5; the clause halves it too: {List(shearing)}." : "", softer.Length > 0 ? $"Below 0.5, which lowers the earthquake force; show the reason: {List(softer)}." : "" }.Where(n => n != ""));
            return (note == "" ? Pass : NotChecked, value, note);
        });

        // ---------- drift and stability ----------
        foreach (var (axis, drift) in new[] { ("X", output.DriftX), ("Y", output.DriftY) })
        {
            Add("EN 1998-1 4.4.3.2", $"Storey drift dr ν / h, {axis}", "0.005, 0.0075 or 0.010", true, () =>
            {
                double limit = Finishes.FirstOrDefault(x => x.Name == p.Finish).Limit; if (limit == 0) throw new InvalidOperationException("Choose the kind of non-structural elements."); double q = Q(), nu = Need(p.Nu, "ν (0.5 is recommended for importance classes I and II, 0.4 for III and IV)");
                var all = drift.Value; if (all.Length == 0 || all.Any(d => !double.IsFinite(d.Ratio))) return (NotChecked, "", "The drifts are not complete."); var top = all.MaxBy(d => d.Ratio)!; double v = top.Ratio * q * nu; string value = $"{Show(v, "0.0000")} at {top.Storey}; limit {Show(limit, "0.0000")}";
                if (v > limit + 1e-7) return (Fail, value, $"dr = q de with q {Show(q)}, times ν {Show(nu)}."); double t = Period(axis == "X");
                return t < Need(p.Tc, "TC") ? (NotChecked, value, "T1 is below TC, where the displacement factor is above q (4.3.4, Annex B).") : (Pass, value, $"dr = q de with q {Show(q)}, times ν {Show(nu)}.");
            });
            Add("EN 1998-1 4.4.2.2", $"Second-order coefficient θ, {axis}", "≤ 0.10; never above 0.30", true, () =>
            {
                double q = Q(); var theta = Theta(axis == "X", q); var unread = theta.Where(t => !double.IsFinite(t.Value)).Select(t => t.Storey).ToArray(); if (unread.Length == theta.Length) return (NotChecked, "", "No storey has both drift and shear.");
                var top = theta.Where(t => double.IsFinite(t.Value)).MaxBy(t => t.Value); string value = $"{Show(top.Value, "0.0000")} at {top.Storey}", missing = unread.Length > 0 ? $" No value at {List(unread)}." : ""; if (top.Value > .3 + 1e-9) return (Fail, value, "Above 0.30. Stiffen the building." + missing);
                if (top.Value > .2 + 1e-9) return (NotChecked, value, "Above 0.20, where the simple factor no longer holds. Use a second-order analysis." + missing); if (top.Value <= .1 + 1e-9) return (unread.Length > 0 ? NotChecked : Pass, value, "P-Delta may be left out." + missing);
                return input.PDelta.Value.Method == "None" ? (NotChecked, value, $"Above 0.10 without P-Delta. Multiply the earthquake effects by 1 / (1 - θ) = {Show(1 / (1 - top.Value))}.{missing}") : (NotChecked, value, $"Above 0.10. P-Delta in ETABS uses the elastic drift, not q times it. Compare with earthquake effects multiplied by 1 / (1 - θ) = {Show(1 / (1 - top.Value))}.{missing}");
            });
        }
        (string Storey, double Value)[] Theta(bool x, double q)
        {
            var by = (x ? output.DriftX : output.DriftY).Value.ToDictionary(d => d.Storey, d => d.Ratio);
            return cuts.Value.Select(c => (c.Storey, by.TryGetValue(c.Storey, out double d) && (x ? c.ShearX : c.ShearY) is > 0 and var v ? c.GravityKN * d * q / v : double.NaN)).ToArray();
        }
        foreach (var (axis, drift) in new[] { ("X", output.WindDriftX), ("Y", output.WindDriftY) })
            Add("Project limit", $"Storey drift in wind, {axis}", "agreed limit", false, () =>
            {
                var all = drift.Value; if (all.Length == 0 || all.Any(d => !double.IsFinite(d.Ratio))) return (NotChecked, "", "The drifts are not complete."); var top = all.MaxBy(d => d.Ratio)!; double n = Need(p.WindLimit, "the wind drift limit agreed for the project");
                return (top.Ratio <= 1 / n + 1e-9 ? Pass : Fail, $"1 / {(top.Ratio > 0 ? Show(1 / top.Ratio, "0") : "∞")} at {top.Storey}; limit 1 / {Show(n)}", "Take the limit from the National Annex or the project. Use a service wind.");
            });

        // ---------- members ----------
        const string noColumns = "The model has no concrete columns.", noBeams = "No concrete beam meets a column or wall.", noPiers = "The model has no wall piers.";
        // DCL follows EN 1992-1-1 alone (5.3.1).
        (string, string, string) Ductile(Func<bool, (string, string, string)> test) => Class() is var c && c == "DCL" ? (NotNeeded, "", "Class DCL follows EN 1992-1-1 alone.") : test(c == "DCH");
        Add("EN 1998-1 5.4.1.1, 5.5.1.1", "Concrete strength fck", "≥ 16 MPa in DCM, 20 MPa in DCH", null, () => Ductile(high =>
        {
            double need = high ? 20 : 16; return As(DuctileChecklist.Every(input.Members.Value.Where(m => m.Concrete != false).Select(m => { double g = m.Concrete == true ? m.GradeMPa : double.NaN; return (m.Name, g, g >= need - .05); }), true, " MPa", "The model has no concrete members."), "The model must hold the cylinder strength, not the cube strength.");
        }));
        Add("EN 1998-1 5.5.1.2.1", "Beam width", "≥ 200 mm in DCH", null, () => Ductile(high => high ? As(DuctileChecklist.Every(members.Beams.Value.Select(b => (b.Name, b.Width, b.Width >= 200 - .5)), true, " mm", noBeams)) : (NotNeeded, "", "Only for DCH.")));
        Add("EN 1998-1 5.4.1.2.1(3)", "Beam width / width allowed by the column", "≤ 1", null, () => Ductile(_ => As(DuctileChecklist.Every(members.Beams.Value.Select(b => (b.Name, b.Width / b.Widest, b.Width <= b.Widest + .5)), false, "", noBeams), "The beam axis must also lie within a quarter of the column width of the column axis (5.4.1.2.1(2)).")));
        Add("EN 1998-1 5.5.1.2.2", "Least column size", "≥ 250 mm in DCH", null, () => Ductile(high => high ? As(DuctileChecklist.Every(members.Columns.Value.Select(c => (c.Name, c.Least, c.Least >= 250 - .5)), true, " mm", noColumns)) : (NotNeeded, "", "Only for DCH.")));
        Add("EN 1998-1 5.4.1.2.2", "Column size / tenth of its height", "≥ 1 where θ is above 0.10", true, () => Ductile(_ =>
        {
            double q = Q(), worst = Theta(true, q).Concat(Theta(false, q)).Max(t => double.IsFinite(t.Value) ? t.Value : double.PositiveInfinity); if (worst <= .1 + 1e-9) return (NotNeeded, "", "θ is at most 0.10 in every storey.");
            // The clause measures to the point of contraflexure, which lies within the storey: the whole storey height is on the safe side.
            var heights = input.Storeys.Value.Storeys; var r = DuctileChecklist.Every(members.Columns.Value.Select(c => { double h = heights.Where(s => c.Name.EndsWith(" " + s.Name, StringComparison.Ordinal)).Select(s => s.HeightM * 1000).DefaultIfEmpty(double.NaN).First(); return (c.Name, c.Least * 10 / h, c.Least * 10 >= h - .5); }), true, "", noColumns);
            return r.Ok == false ? (NotChecked, r.Value, r.Note + " With the whole storey height. Use the distance from the point of contraflexure to the column end.") : As(r);
        }));
        double Axial(DuctileChecklist.Column c) => members.AxialKN.Value.TryGetValue(c.Name, out double kn) ? kn * 1000 / c.AreaMm2 / Fcd(c.Fck) : double.NaN;
        Add("EN 1998-1 5.4.3.2.1, 5.5.3.2.1", "Column axial load νd", "≤ 0.65 in DCM, 0.55 in DCH", true, () => Ductile(high => { double most = high ? .55 : .65; return As(DuctileChecklist.Every(members.Columns.Value.Select(c => { double v = Axial(c); return (c.Name, v, v <= most + 1e-6); }), false, "", noColumns)); }));
        Add("EN 1998-1 5.4.3.4.1, 5.5.3.4.1", "Wall axial load νd", "≤ 0.40 in DCM, 0.35 in DCH", true, () => Ductile(high =>
        {
            double most = high ? .35 : .4; var force = members.PierForces.Value;
            return As(DuctileChecklist.Every(members.Piers.Value.Select(w => { double v = force.TryGetValue(w.Name, out var n) ? n.CompressionKN * 1000 / (w.Length * w.Thickness) / Fcd(w.Fck) : double.NaN; return (w.Name, v, v <= most + 1e-6); }), false, "", noPiers));
        }));
        Add("EN 1998-1 4.4.2.3(4)", "Column strength / beam strength at joints, from ETABS", "≥ 1.3", true, () => Ductile(_ =>
        {
            if (!Sys().Frames) return (NotNeeded, "", "For frames and dual systems in which the frames take more.");
            var all = members.Joints.Value.Where(j => !double.IsNaN(j.ColumnBeam)).ToArray(); if (all.Length == 0) return (NotChecked, "", "ETABS gives no ratio. It does so for DCM and DCH frames whose beams have beam bars.");
            var joints = all.Where(j => !j.Roof).ToArray(); string roof = joints.Length < all.Length ? $"{all.Length - joints.Length} roof joints left out (4.4.2.3(6))." : "";
            var r = DuctileChecklist.Every(joints.Select(j => (j.Name, j.ColumnBeam, j.ColumnBeam >= 1.3 - 1e-3)), true, "", "Only roof joints have a ratio.", roof);
            return r.Ok == true ? (NotChecked, r.Value, $"Within the limit in ETABS, but the clause asks for the lowest column strength in the earthquake combinations. Check the lowest joints with the column P-M tool. {roof}".Trim()) : As(r, r.Ok == false ? "In a plane frame with four or more similar columns, one column in four may miss this (5.2.3.3(2))." : "");
        }));
        Add("EN 1998-1 5.5.3.3", "Joint shear / strength, from ETABS", "≤ 1 in DCH", true, () => Ductile(high => high ?
            As(DuctileChecklist.Every(members.Joints.Value.Where(j => !double.IsNaN(j.Shear)).Select(j => (j.Name, j.Shear, j.Shear <= 1 + 1e-3)), false, "", "ETABS gives no ratio. Check expression (5.33) by hand.")) : (NotNeeded, "", "Only for DCH. DCM needs the joint links of 5.4.3.3.")));
        Add("EN 1998-1 5.4.1.2.3", "Wall thickness", "≥ 150 mm and clear storey height / 20", null, () => Ductile(_ =>
        {
            var r = DuctileChecklist.Every(members.Walls.Value.Select(w => { double need = Math.Max(150, w.StoreyMm / 20); return (w.Name, w.Thickness / need, w.Thickness >= need - .5); }), true, "", "The model has no concrete walls.");
            return r.Ok == false && members.Walls.Value.All(w => !(w.Thickness < 150 - .5)) ? (NotChecked, r.Value, r.Note + " With the whole storey height. Use the clear height.") : As(r);
        }));
        Add("EN 1998-1 5.4.3.4.2(10)", "Wall thickness / least at the confined ends", "≥ 200 mm and storey height / 10 or / 15", null, () => Ductile(_ =>
        {
            var r = DuctileChecklist.Every(members.Walls.Value.Select(w => { double need = Math.Max(200, w.StoreyMm / 10); return (w.Name, w.Thickness / need, w.Thickness >= need - .5); }), true, "", "The model has no concrete walls.");
            return r.Ok == false ? (NotChecked, r.Value, r.Note + " Compared with height / 10. Height / 15 is enough where the confined end is no longer than twice its thickness and a fifth of the wall. Thicken the ends where needed.") : As(r);
        }));
        Add("EN 1998-1 5.4.2.4, 5.5.2.4.1, 5.5.3.4.2", "Wall shear / greatest strength", "raised for overstrength ≤ VRd,max", true, () =>
        {
            string c = Class(); var force = members.PierForces.Value; var all = members.Piers.Value.Select(w => (w.Name, Raw: force.TryGetValue(w.Name, out var v) ? v.ShearKN / WallShear(w.Length, w.Thickness, w.Fck, Fcd(w.Fck)) : double.NaN)).ToArray();
            const string basis = "VRd,max of EN 1992-1-1 (6.9) at 45 degrees. All combinations.";
            var sure = DuctileChecklist.Every(all.Select(w => (w.Name, w.Raw, w.Raw <= 1 + 1e-9)), false, " of the limit", noPiers, basis); if (sure.Ok != true || c == "DCL") return As(sure, sure.Ok == false && c != "DCL" ? "Over the limit before any increase for overstrength." : "");
            // DCM: 1.5. DCH: ε between 1.5 and q, and only 40 % of the strength in the critical region.
            double up = c == "DCM" ? 1.5 : Math.Max(1.5, Q()) / .4; var r = DuctileChecklist.Every(all.Select(w => (w.Name, w.Raw * up, w.Raw * up <= 1 + 1e-9)), false, " of the limit", noPiers, basis);
            return r.Ok == false ? (NotChecked, r.Value, r.Note + (c == "DCM" ? " With the whole shear raised by 1.5. Raise only the shear of the earthquake combinations." : " With the whole shear raised by q, and 40 % of the strength as in the critical region. Work out ε (5.25) and the critical region of each wall.")) : As(r, c == "DCM" ? "Shear raised by 1.5." : "Shear raised by q, with 40 % of the strength.");
        });
        Add("EN 1998-1 5.5.3.5", "Coupling beams that need diagonal bars", "clear span / depth < 3 in DCH", null, () => Ductile(high =>
        {
            if (!high) return (NotNeeded, "", "Only for DCH."); var all = members.Couplings.Value; if (all.Length == 0) return (NotChecked, "", "The model has no spandrels."); var unread = all.Where(c => !double.IsFinite(c.Clear / c.Depth)).Select(c => c.Name).ToArray(); var need = all.Where(c => c.Clear / c.Depth < 3 - 1e-9).Select(c => c.Name).ToArray();
            return (need.Length + unread.Length > 0 ? NotChecked : Pass, $"{need.Length} of {all.Length}", need.Length > 0 ? $"Confirm diagonal bars, or a shear of at most fctd bw d (5.48), in {List(need)}." : unread.Length > 0 ? "Not read: " + List(unread) : "");
        }));
        Add("EN 1998-1 4.2.3.2, 4.3.3.5, 4.4.2.5 to 4.4.2.7, 5.4 to 5.10; EN 1990; EN 1991; EN 1992-1-1", "Regularity in plan, system type, combinations, both directions together, diaphragms, joints between buildings, bars, links, confined ends and foundations", "", null, () => (NotChecked, "", "Not covered here. For combinations use Numbered load combinations; for bars, links and wall ends use the code detailing window in Detailing. Check the regularity and the system that were entered."));
        return rows.ToArray();
    }

    // ---------- ETABS ----------
    internal static Facts Read(cSapModel model, OutputChecklist.Cases pick)
    {
        static Fact<T> Try<T>(Func<T> read) { try { return new(read()); } catch (Exception ex) { return new(ex.Message, false); } }
        var auto = UsTallChecklist.Table(model, "Load Pattern Definitions - Auto Seismic - Eurocode8 2004"); var plain = UsTallChecklist.Table(model, "Load Pattern Definitions - Auto Seismic - User Coefficient");
        Fact<bool> Both(string name, bool x) => Try(() => { ModelWriteGuard.Require(name != "", $"Choose the static earthquake case {(x ? "X" : "Y")}."); return UsTallChecklist.Eccentric(model, name, x, [.. auto, .. plain]); });
        static double Of(DataRow r, string field) => UsTallChecklist.Of(r, field);
        return new(Both(pick.EqX, true), Both(pick.EqY, false), Try(() => auto.Where(r => UsTallChecklist.Parent(r) == "").Select(r => new Pattern($"{r["Name"]}", Of(r, "Ag"), Of(r, "S"), Of(r, "Tb"), Of(r, "Tc"), Of(r, "Td"), Of(r, "Beta"), Of(r, "q"), Of(r, "Lambda"),
            auto.Where(q => $"{q["Name"]}" == $"{r["Name"]}" || UsTallChecklist.Parent(q) == $"{r["Name"]}").Select(q => Of(q, "TUsed")).Where(t => t > 0).DefaultIfEmpty(double.NaN).Max())).Where(q => !double.IsNaN(q.Q)).ToArray()));
    }
}

/// <summary>EN 1998-1:2004 for the open model with <see cref="EuroTallChecklist"/>. Reads only.</summary>
internal sealed class EuroTallForm : OutputChecklistForm
{
    private readonly Dictionary<string, ComboBox> choices = [];
    private readonly Dictionary<string, TextBox> values = [];
    protected override bool NeedsSetup => false;

    internal EuroTallForm(cSapModel model) : base(model, "Eurocode 8 high-rise",
        "EN 1998-1:2004 (3.2, 4.2 to 4.4, 5.2 to 5.5) for concrete buildings. Type the values of the National Annex; ag is γI agR. The Eurocode 2-2004 design code of ETABS gives the joint ratios. Combinations, bars, links, confined ends, diaphragms and foundations are not covered in this window.",
        "Bars, combinations and diaphragms are not covered here.")
    {
        Bar.SetFlowBreak(Bar.Controls[^1], true);
        foreach (var (name, width, list) in new (string, int, string[])[] { ("Structural system", 260, EuroTallChecklist.Systems.Select(s => s.Name).ToArray()), ("Ductility class", 65, EuroTallChecklist.Classes), ("Regular in plan", 55, EuroTallChecklist.YesNo), ("Regular in elevation", 55, EuroTallChecklist.YesNo), ("Non-structural elements", 145, EuroTallChecklist.Finishes.Select(x => x.Name).ToArray()) })
        {
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, AccessibleName = name }; box.Items.Add(""); box.Items.AddRange(list); box.SelectedIndexChanged += (_, _) => Clear("Press Check model."); choices.Add(name, box); Bar.Controls.AddRange([Caption(name), box]);
        }
        foreach (string name in new[] { "ag (g)", "S", "TB (s)", "TC (s)", "TD (s)", "β", "q", "ν", "αcc", "γC", "Wind drift 1 /" })
        {
            var box = new TextBox { Width = 50, AccessibleName = name }; box.TextChanged += (_, _) => Clear("Press Check model."); values.Add(name, box); Bar.Controls.AddRange([Caption(name), box]);
        }
        UiTheme.Apply(this);
    }

    protected override string Chosen => $"{base.Chosen}; {string.Join("; ", choices.Select(c => $"{c.Key}: {c.Value.Text}"))}; {string.Join("; ", values.Select(v => $"{v.Key}: {v.Value.Text}"))}";

    protected override Row[] Check(ProjectSetup setup, bool uls)
    {
        double Number(string name)
        {
            string text = values[name].Text.Trim(); if (text == "") return double.NaN;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) && v >= 0 ? v : throw new InvalidOperationException($"{name} is not a number.");
        }
        var project = new EuroTallChecklist.Project(choices["Structural system"].Text, choices["Ductility class"].Text, choices["Regular in plan"].Text, choices["Regular in elevation"].Text, choices["Non-structural elements"].Text,
            Number("ag (g)"), Number("S"), Number("TB (s)"), Number("TC (s)"), Number("TD (s)"), Number("β"), Number("q"), Number("ν"), Number("αcc"), Number("γC"), Number("Wind drift 1 /"));
        var input = InputChecklist.Read(Model);
        return EuroTallChecklist.Compare(project, input, OutputChecklist.Read(Model, Picked), DuctileChecklist.Read(Model, input, DuctileChecklist.Code.Eurocode), TallComplianceChecklist.Read(Model, Picked), EuroTallChecklist.Read(Model, Picked), uls);
    }
}
