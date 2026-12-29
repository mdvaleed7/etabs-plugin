using System.Globalization;
using ETABSv1;
using static CSiNET8PluginExample1.InputChecklist;

namespace CSiNET8PluginExample1;

/// <summary>
/// Checks the analysis results of one ULS or SLS model. Code limits are from IS 1893 (Part 1):2016 with Amendments 1 and 2;
/// limits the code leaves open come from <see cref="ProjectSetup"/>. No result, no agreed limit or incomplete evidence is NOT CHECKED.
/// </summary>
internal static class OutputChecklist
{
    /// <summary>Case or combination names, empty when the model has none. Terrace is the storey to measure at.</summary>
    internal sealed record Cases(string Gravity, string Modal, string SpecX, string SpecY, string EqX, string EqY, string WindX, string WindY, string Terrace);
    internal sealed record Deflection(double Mm, string Storey);
    /// <summary>Movement in mm along the load at corners 1 to 4 (anticlockwise from least X, least Y), one row per result step.</summary>
    internal sealed record Terrace(string Corners, double[][] Steps);
    internal sealed record Shear(double Static, double Spectrum, double ScaleFactor);
    /// <summary>Storeys from the top down; one value per result step.</summary>
    internal sealed record Stiffness(string Storey, double[] Steps);
    internal sealed record Drift(string Storey, double Ratio);
    internal sealed record Load(string Case, string Kind, double Factor, double TotalKN);
    internal sealed record Loading(double AreaM2, double ComboKN, Load[] Loads, string[] LeftOut);

    internal sealed record Facts(Fact<Deflection> Deflection, Fact<SeismicReviewEngine.Mode[]> Modes, Fact<Terrace> SpecX, Fact<Terrace> SpecY, Fact<Terrace> WindX, Fact<Terrace> WindY,
        Fact<Shear> ShearX, Fact<Shear> ShearY, Fact<Stiffness[]> StiffX, Fact<Stiffness[]> StiffY, Fact<Drift[]> DriftX, Fact<Drift[]> DriftY, Fact<string[]> Storeys, Fact<Loading> Loading);

    private static string Show(double v, string format = "0.###") => v.ToString(format, CultureInfo.InvariantCulture);

    internal static Row[] Compare(ProjectSetup setup, Facts f, bool uls)
    {
        setup.Validate();
        var rows = new List<Row>();
        // An agreed value counts only when it is closed.
        (double? Value, string Why) Agreed(string item)
        {
            var i = setup.Items.Single(x => x.Ref == ProjectSetup.Definitions.Single(d => d.Description == item).Ref);
            return i.Status == ProjectSetup.Closed ? (ProjectSetup.Parse(i.Value), "") : (null, $"'{item}' ({i.Ref}) is not closed in Project setup.");
        }
        var zoneItem = setup.Items.Single(x => x.Ref == ProjectSetup.Definitions.Single(d => d.Description == "Seismic zone").Ref);
        string zone = zoneItem.Status == ProjectSetup.Closed ? zoneItem.Value : "";

        void Add(string id, string item, string limit, bool? needUls, Func<(bool? Ok, string Value, string Note)> test)
        {
            (bool? Ok, string Value, string Note) r;
            if (needUls is bool u && u != uls) r = (null, "", $"Check this with the {(u ? "ULS" : "SLS")} model open.");
            else try { r = test(); } catch (InvalidOperationException ex) { r = (null, "", ex.Message); }
            rows.Add(new(id, item, limit, r.Value, r.Ok == null ? NotChecked : r.Ok == true ? Pass : Fail, r.Note));
        }

        var deflection = Agreed("Gravity deflection limit");
        Add("1", "Largest vertical deflection, gravity combination", deflection.Value is double d0 ? $"{Show(d0)} mm" : "Not agreed", false, () =>
        {
            var v = f.Deflection.Value;
            return (deflection.Value is double limit ? v.Mm <= limit : null, $"{Show(v.Mm, "0.0")} mm at {v.Storey}", (deflection.Why + " Total movement, including column shortening.").Trim());
        });

        // Reuses the modal review: translational and torsional modes by largest mass share.
        System.Data.DataTable? modal = null;
        (bool? Ok, string Value, string Note) Modal(string quantity, string unit)
        {
            modal ??= SeismicReviewEngine.Modal(f.Modes.Value, zone == "" ? "V" : zone, 0, 100).Summary;
            var row = modal.Rows.Cast<System.Data.DataRow>().Single(r => $"{r["Quantity"]}".StartsWith(quantity, StringComparison.Ordinal));
            string review = $"{row["Review"]}";
            return (review.EndsWith("Within reference") ? true : review.EndsWith("Outside reference") ? false : null, row["Value"] is double v ? $"{Show(v, "0.0")} {unit}" : "", $"{row["Modes / basis"]}");
        }
        Add("2", "Periods and mass of the first three modes", "", true, () =>
        {
            var m = f.Modes.Value;
            return (null, string.Join("; ", m.Take(3).Select(x => $"{Show(x.Period)} s: X {Show(100 * x.X, "0.0")}, Y {Show(100 * x.Y, "0.0")}, RZ {Show(100 * x.R, "0.0")} %")),
                $"For review. Sum of the three: X {Show(100 * m.Take(3).Sum(x => x.X), "0.0")}, Y {Show(100 * m.Take(3).Sum(x => x.Y), "0.0")}, RZ {Show(100 * m.Take(3).Sum(x => x.R), "0.0")} %.");
        });
        foreach (string axis in new[] { "X", "Y" })
            Add("2", $"First three translational modes, {axis}", "≥ 65 % (IS 1893 Table 6 vii)", true, () =>
            {
                var r = Modal($"{axis} first three translational", "%");
                return r.Ok == true && r.Note.Contains("only") ? r with { Note = "Modes " + r.Note } : r with { Note = r.Note == "" ? "" : "Modes " + r.Note };
            });
        foreach (string axis in new[] { "X", "Y" }) Add("2", $"Mass in all modes, {axis}", "≥ 90 % (IS 1893 7.7.5.2)", true, () => Modal($"{axis} final cumulative", "%"));
        Add("2", "Difference between the two sideways periods", "≥ 10 % in zones IV and V (IS 1893 Table 6 vii)", true, () =>
        {
            var r = Modal("Period separation", "%");
            return zone == "" ? (null, r.Value, r.Note + ". The seismic zone is not closed in Project setup.") : zone is "II" or "III" ? (null, r.Value, $"{r.Note}. Not required in zone {zone}.") : r;
        });

        var height = Agreed("Building height used for the period");
        void AtTerrace(string name, bool x, Fact<Terrace> fact, bool wind)
        {
            var divisor = Agreed($"Terrace movement limit in {(wind ? "wind" : "earthquake")}: height divided by");
            double? limit = 1000 * height.Value / divisor.Value;
            Add("3", $"Terrace movement, {name}", limit is double l ? $"{Show(l, "0.0")} mm (height / {Show(divisor.Value!.Value)})" : "Not agreed", !wind, () =>
            {
                var t = fact.Value; double largest = t.Steps.Max(s => s.Max(Math.Abs));
                var worst = t.Steps.MaxBy(s => s.Max(Math.Abs))!;
                return (limit == null ? null : largest <= limit, string.Join(" / ", worst.Select(v => Show(Math.Abs(v), "0.0"))) + " mm", $"{divisor.Why} {height.Why} Corners 1 to 4: {t.Corners}".Trim());
            });
            // Ends that a twist moves by different amounts: same X, different Y for a load along X, and the other way round.
            var pairs = x ? new[] { (0, 3), (1, 2) } : [(0, 1), (2, 3)];
            Add("3", $"Twist at terrace, {name}", wind ? "" : "Largest / smallest ≤ 1.5 (IS 1893 Table 5 i)", !wind, () =>
            {
                double worst = 1;
                foreach (var s in fact.Value.Steps) foreach (var (a, b) in pairs)
                {
                    double p = Math.Abs(s[a]), q = Math.Abs(s[b]);
                    // Opposite movement or a still end is more twist than any ratio can show.
                    if (Math.Max(p, q) > 0) worst = Math.Max(worst, s[a] * s[b] < 0 || Math.Min(p, q) == 0 ? double.PositiveInfinity : Math.Max(p, q) / Math.Min(p, q));
                }
                if (fact.Value.Steps.All(s => s.All(v => v == 0))) return (null, "", "No movement in this direction.");
                string value = double.IsInfinity(worst) ? "ends move in opposite directions" : Show(worst);
                if (wind) return (null, value, "For review. The code limit is for earthquake.");
                // Largest / average of 1.2 and 1.4 in the code are largest / smallest of 1.5 and 7/3.
                if (worst <= 1.5 + 1e-9) return (true, value, "This storey only.");
                if (worst > 7 / 3d) return (false, value, "Above 1.4 times the average: the code asks for a revised layout.");
                var (tx, ty, twist) = SeismicReviewEngine.Fundamental(f.Modes.Value);
                return twist < tx && twist < ty ? (null, value, $"Irregular in twist. The twisting period {Show(twist.Value)} s is the shorter one, as required; confirm the design uses a 3D dynamic analysis.")
                    : (false, value, "Irregular in twist, and the twisting period is not shown to be shorter than both sideways periods.");
            });
        }
        AtTerrace("spectrum X", true, f.SpecX, false); AtTerrace("spectrum Y", false, f.SpecY, false);
        AtTerrace("wind X", true, f.WindX, true); AtTerrace("wind Y", false, f.WindY, true);

        foreach (var (axis, fact) in new[] { ("X", f.ShearX), ("Y", f.ShearY) })
            Add("4", $"Base shear {axis}, spectrum against static", "Spectrum ≥ static (IS 1893 7.7.3)", true, () =>
            {
                var s = fact.Value;
                if (!(s.Static > 0 && s.Spectrum > 0)) return (null, $"{Show(s.Spectrum, "0.#")} / {Show(s.Static, "0.#")} kN", "A base shear is zero.");
                bool ok = s.Spectrum >= .999 * s.Static;
                return (ok, $"{Show(s.Spectrum, "0.#")} / {Show(s.Static, "0.#")} kN = {Show(s.Spectrum / s.Static)}",
                    $"Scale factor now {Show(s.ScaleFactor, "0.####")}{(ok ? "" : $"; {Show(s.ScaleFactor * s.Static / s.Spectrum, "0.####")} would match")}, in the units shown.");
            });

        // Storeys softer than the one above, from the top down.
        string[] Soft(Stiffness[] s) => Enumerable.Range(1, Math.Max(0, s.Length - 1)).Where(i => s[i].Steps.Zip(s[i - 1].Steps).Any(p => p.First < p.Second * (1 - 1e-6))).Select(i => s[i].Storey).ToArray();
        foreach (var (axis, stiff, drift) in new[] { ("X", f.StiffX, f.DriftX), ("Y", f.StiffY, f.DriftY) })
        {
            Add("5", $"Soft storey {axis}, static earthquake", "Not softer than the storey above (IS 1893 Table 6 i)", true, () =>
            {
                var s = stiff.Value;
                if (s.Length < 2 || s.Any(x => x.Steps.Length != s[0].Steps.Length || x.Steps.Any(k => !(k > 0)))) return (null, "", "Storey stiffness is not complete.");
                var soft = Soft(s);
                double least = Enumerable.Range(1, s.Length - 1).Min(i => s[i].Steps.Zip(s[i - 1].Steps).Min(p => p.First / p.Second));
                return (soft.Length == 0, $"Least ratio {Show(least)}", soft.Length == 0 ? "" : $"Softer than above: {string.Join(", ", soft)}. The code then asks for dynamic analysis and drift within 0.002 in and below that storey (item 6); low service storeys and outrigger storeys are exempt.");
            });
            Add("6", $"Storey drift, spectrum {axis}", "≤ 0.004 (IS 1893 7.11.1.1)", true, () => Limit(drift.Value, .004, f.Storeys.Value));
            Add("6", $"Drift at and below soft storeys, spectrum {axis}", "≤ 0.002 (IS 1893 Table 6 i)", true, () =>
            {
                var soft = Soft(stiff.Value);
                if (soft.Length == 0) return (null, "", "No soft storey found, so this limit does not apply.");
                var below = f.Storeys.Value.SkipWhile(s => s != soft[0]).ToArray();
                return Limit(drift.Value.Where(r => below.Contains(r.Storey)).ToArray(), .002, below);
            });
        }
        static (bool? Ok, string Value, string Note) Limit(Drift[] all, double limit, string[] storeys)
        {
            if (all.Length == 0) return (null, "", "No drift results.");
            var top = all.MaxBy(r => r.Ratio)!; var over = all.Where(r => !(r.Ratio <= limit)).Select(r => r.Storey).Distinct().ToArray(); var missing = storeys.Except(all.Select(r => r.Storey)).ToArray();
            return (over.Length > 0 ? false : missing.Length > 0 ? null : true, $"{Show(top.Ratio, "0.00000")} at {top.Storey}",
                over.Length > 0 ? "Over: " + string.Join(", ", over) + ". If this case is scaled to the static base shear, the code allows drift without that scaling (7.11.1.2)." : missing.Length > 0 ? "ETABS gives no drift for " + string.Join(", ", missing) : "");
        }

        Loading? loading = null; string? failed = null;
        try { loading = f.Loading.Value; } catch (InvalidOperationException ex) { failed = ex.Message; }
        Add("7", "Gravity combination is complete and unfactored", "", null, () =>
        {
            if (loading == null) return (null, "", failed!);
            double sum = loading.Loads.Sum(l => l.Factor * l.TotalKN);
            string[] wrong = [.. loading.Loads.Where(l => Math.Abs(l.Factor - 1) > 1e-9).Select(l => $"{l.Case} has factor {Show(l.Factor)}"), .. loading.LeftOut.Select(l => l + " is left out"),
                .. Math.Abs(sum - loading.ComboKN) > .001 * Math.Abs(loading.ComboKN) ? new[] { $"the loads add up to {Show(sum, "0.#")} kN" } : []];
            return (wrong.Length == 0, $"{Show(loading.ComboKN, "0.#")} kN", string.Join("; ", wrong));
        });
        if (loading != null)
        {
            string Intensity(double kn) => loading.AreaM2 > 0 ? $"{Show(kn, "0.#")} kN = {Show(kn / loading.AreaM2, "0.00")} kN/m²" : $"{Show(kn, "0.#")} kN";
            foreach (var l in loading.Loads) Add("7", $"Load {l.Case} ({l.Kind})", "", null, () => (null, Intensity(l.TotalKN), "For review; no agreed limit."));
            Add("7", "Load in the gravity combination", "", null, () => (null, Intensity(loading.ComboKN), $"For review. Floor area by ETABS {Show(loading.AreaM2, "0.#")} m²."));
        }
        return rows.ToArray();
    }

    // ---------- ETABS ----------
    internal static (string[] Cases, string[] Combos, string[] Storeys) Lists(cSapModel model)
    {
        int n = 0; string[] cases = [], combos = [];
        ModelWriteGuard.Check(model.LoadCases.GetNameList(ref n, ref cases), "List load cases"); cases = cases.Take(n).ToArray();
        n = 0; ModelWriteGuard.Check(model.RespCombo.GetNameList(ref n, ref combos), "List combinations"); combos = n == 0 ? [] : combos.Take(n).ToArray();
        return (cases, combos, StoreyLevels(model).Storeys.Select(s => s.Name).ToArray());
    }
    private static (double Base, (string Name, double Z)[] Storeys) StoreyLevels(cSapModel model)
    {
        int n = 0; double z0 = 0; string[] names = [], similar = []; double[] z = [], h = [], sh = []; bool[] master = [], splice = []; int[] colour = [];
        ModelWriteGuard.Check(model.Story.GetStories_2(ref z0, ref n, ref names, ref z, ref h, ref master, ref similar, ref splice, ref sh, ref colour), "Read storeys");
        ModelWriteGuard.Require(n > 0 && names?.Length == n && z?.Length == n, "Incomplete storey list.");
        return (z0, names!.Zip(z!).OrderByDescending(s => s.Second).ToArray());
    }

    internal static Facts Read(cSapModel model, Cases pick)
    {
        using var selection = new KeepSelection(model);
        using var output = new KeepOutput(model);
        ModelWriteGuard.Require(model.GetModelIsLocked(), "Run the analysis first. The model has no results.");
        var units = GravityUnits.From(model.GetPresentUnits()); double mm = units.Metres * 1000;
        var results = model.Results; var setup = results.Setup;
        static void Ok(int code, string what) => ModelWriteGuard.Check(code, what);
        static Fact<T> Try<T>(Func<T> read) { try { return new(read()); } catch (Exception ex) { return new(ex.Message, false); } }

        int count = 0; string[] names = []; int[] states = [];
        Ok(model.Analyze.GetCaseStatus(ref count, ref names, ref states), "Read case status");
        var finished = TallLiveEvidence.Finished(count, names, states);
        void Case(string name, string what, eLoadCaseType? type = null)
        {
            ModelWriteGuard.Require(name != "", $"Choose the {what}.");
            ModelWriteGuard.Require(finished.Contains(name), $"{name} has not been run.");
            eLoadCaseType kind = default; int sub = 0; Ok(model.LoadCases.GetTypeOAPI(name, ref kind, ref sub), "Read type of " + name);
            ModelWriteGuard.Require(type == null || kind == type, $"{name} is not a {(type == eLoadCaseType.ResponseSpectrum ? "response spectrum" : type == eLoadCaseType.Modal ? "modal" : "linear static")} case.");
            Ok(setup.DeselectAllCasesAndCombosForOutput(), "Clear output cases"); Ok(setup.SetCaseSelectedForOutput(name), "Select " + name);
        }
        // Largest absolute base reactions of the selected case: FX, FY, FZ (signed) in kN.
        double[] Reaction(string name)
        {
            int n = 0; string[] c = [], s = []; double[] t = [], fx = [], fy = [], fz = [], mx = [], my = [], mz = []; double gx = 0, gy = 0, gz = 0;
            Ok(results.BaseReact(ref n, ref c, ref s, ref t, ref fx, ref fy, ref fz, ref mx, ref my, ref mz, ref gx, ref gy, ref gz), "Base reactions of " + name);
            ModelWriteGuard.Require(n > 0 && fx?.Length == n && fy?.Length == n && fz?.Length == n, "No base reaction for " + name + ".");
            return new[] { fx, fy, fz }.Select(v => v!.MaxBy(Math.Abs) * units.Kilonewtons).ToArray();
        }
        var levels = Try(() => StoreyLevels(model));
        string StoreyAt(double z) => levels.Value.Storeys.Where(s => Math.Abs(s.Z - z) * units.Metres < .005).Select(s => s.Name).FirstOrDefault() ?? $"level {Show(z * units.Metres)} m";

        var gravity = Try(() =>
        {
            ModelWriteGuard.Require(pick.Gravity != "", "Choose the gravity combination.");
            int n = 0; eCNameType[] kinds = []; string[] parts = []; double[] factors = [];
            Ok(model.RespCombo.GetCaseList(pick.Gravity, ref n, ref kinds, ref parts, ref factors), "Read combination " + pick.Gravity);
            ModelWriteGuard.Require(n > 0 && kinds?.Length == n && kinds.All(k => k == eCNameType.LoadCase), $"{pick.Gravity} must be made of load cases only.");
            ModelWriteGuard.Require(parts!.All(finished.Contains), $"A load case in {pick.Gravity} has not been run.");
            return parts!.Zip(factors!).ToArray();
        });
        void Gravity()
        {
            _ = gravity.Value; Ok(setup.DeselectAllCasesAndCombosForOutput(), "Clear output cases"); Ok(setup.SetComboSelectedForOutput(pick.Gravity), "Select " + pick.Gravity);
        }
        var deflection = Try(() =>
        {
            Gravity();
            int n = 0; string[] obj = [], elm = [], c = [], s = []; double[] t = [], u1 = [], u2 = [], u3 = [], r1 = [], r2 = [], r3 = [];
            Ok(results.JointDispl("ALL", eItemTypeElm.GroupElm, ref n, ref obj, ref elm, ref c, ref s, ref t, ref u1, ref u2, ref u3, ref r1, ref r2, ref r3), "Joint movements");
            ModelWriteGuard.Require(n > 0 && elm?.Length == n && u3?.Length == n && u3.All(double.IsFinite), "No joint movements for " + pick.Gravity + ".");
            int i = Array.IndexOf(u3!, u3!.Min()); double x = 0, y = 0, z = 0;
            Ok(model.PointElm.GetCoordCartesian(elm![i], ref x, ref y, ref z), "Read joint position");
            return new Deflection(Math.Max(0, -u3![i] * mm), $"{StoreyAt(z)}, X {Show(x * units.Metres, "0.0")}, Y {Show(y * units.Metres, "0.0")} m");
        });
        var modes = Try(() =>
        {
            Case(pick.Modal, "modal case", eLoadCaseType.Modal);
            return TallSetupNativeAudit.ReadModes(model, pick.Modal).Select(m => new SeismicReviewEngine.Mode(m.Number, m.Period, m.UX, m.UY, m.RZ, m.SumUX, m.SumUY) { SumR = m.SumRZ }).ToArray();
        });

        var corners = Try(() =>
        {
            int n = 0; string[] points = [];
            ModelWriteGuard.Require(pick.Terrace != "", "Choose the terrace storey.");
            Ok(model.PointObj.GetNameListOnStory(pick.Terrace, ref n, ref points), "List terrace joints");
            var all = points.Take(n).Select(p => { double x = 0, y = 0, z = 0; Ok(model.PointObj.GetCoordCartesian(p, ref x, ref y, ref z), "Read joint position"); return (Name: p, X: x, Y: y, Z: z); }).ToArray();
            double level = levels.Value.Storeys.Single(s => s.Name == pick.Terrace).Z;
            all = all.Where(p => Math.Abs(p.Z - level) * units.Metres < .005).ToArray();
            ModelWriteGuard.Require(all.Length >= 4, "The terrace storey has fewer than four joints.");
            double x0 = all.Min(p => p.X), x1 = all.Max(p => p.X), y0 = all.Min(p => p.Y), y1 = all.Max(p => p.Y);
            var four = new[] { (x0, y0), (x1, y0), (x1, y1), (x0, y1) }.Select(c => all.MinBy(p => double.Hypot(p.X - c.Item1, p.Y - c.Item2))).ToArray();
            ModelWriteGuard.Require(four.Select(p => p.Name).Distinct().Count() == 4, "Four separate corner joints were not found on the terrace storey.");
            return four;
        });
        Fact<Terrace> AtTerrace(string name, string what, bool x, eLoadCaseType type) => Try(() =>
        {
            Case(name, what, type);
            var at = corners.Value.Select(p =>
            {
                int n = 0; string[] obj = [], elm = [], c = [], s = []; double[] t = [], u1 = [], u2 = [], u3 = [], r1 = [], r2 = [], r3 = [];
                Ok(results.JointDispl(p.Name, eItemTypeElm.ObjectElm, ref n, ref obj, ref elm, ref c, ref s, ref t, ref u1, ref u2, ref u3, ref r1, ref r2, ref r3), "Movement of joint " + p.Name);
                ModelWriteGuard.Require(n > 0 && u1?.Length == n && u2?.Length == n, "No movement for joint " + p.Name + ".");
                return (x ? u1! : u2!).Select(v => v * mm).ToArray();
            }).ToArray();
            ModelWriteGuard.Require(at.All(a => a.Length == at[0].Length), "The corner joints have different result steps.");
            return new Terrace(string.Join(", ", corners.Value.Select(p => $"({Show(p.X * units.Metres, "0.#")}, {Show(p.Y * units.Metres, "0.#")})")), Enumerable.Range(0, at[0].Length).Select(k => at.Select(a => a[k]).ToArray()).ToArray());
        });
        Fact<Shear> Base(string spectrum, string fixedCase, bool x) => Try(() =>
        {
            string axis = x ? "X" : "Y";
            Case(fixedCase, "static earthquake case " + axis, eLoadCaseType.LinearStatic); double v = Math.Abs(Reaction(fixedCase)[x ? 0 : 1]);
            Case(spectrum, "spectrum case " + axis, eLoadCaseType.ResponseSpectrum); double d = Math.Abs(Reaction(spectrum)[x ? 0 : 1]);
            int n = 0; string[] dir = [], fn = [], cs = []; double[] sf = [], ang = [];
            Ok(model.LoadCases.ResponseSpectrum.GetLoads(spectrum, ref n, ref dir, ref fn, ref sf, ref cs, ref ang), "Read loads of " + spectrum);
            int i = Array.IndexOf(dir, x ? "U1" : "U2"); ModelWriteGuard.Require(i >= 0 && ang[i] == 0, $"{spectrum} has no {(x ? "U1" : "U2")} acceleration along global {axis}.");
            return new Shear(v, d, sf[i]);
        });
        Fact<Drift[]> Drifts(string name, bool x) => Try(() =>
        {
            Case(name, "spectrum case " + (x ? "X" : "Y"), eLoadCaseType.ResponseSpectrum);
            int n = 0; string[] s = [], c = [], st = [], dir = [], label = []; double[] t = [], v = [], px = [], py = [], pz = [];
            Ok(results.StoryDrifts(ref n, ref s, ref c, ref st, ref t, ref dir, ref v, ref label, ref px, ref py, ref pz), "Storey drifts of " + name);
            return Enumerable.Range(0, n).GroupBy(i => s[i]).Select(g => new Drift(g.Key, g.Max(i => double.IsFinite(v[i]) ? Math.Abs(v[i]) : double.NaN))).ToArray();
        });
        Fact<Stiffness[]> Stiff(string name, bool x) => Try(() =>
        {
            Case(name, "static earthquake case " + (x ? "X" : "Y"), eLoadCaseType.LinearStatic);
            var tables = model.DatabaseTables; int n = 0; string[] shown = [];
            Ok(tables.GetLoadCasesSelectedForDisplay(ref n, ref shown), "Read table cases"); shown = n == 0 ? [] : shown;
            try
            {
                string[] only = [name]; Ok(tables.SetLoadCasesSelectedForDisplay(ref only), "Choose table case");
                var rows = AnalysisTables.Read(model, "Story Stiffness").Rows.Cast<System.Data.DataRow>().Where(r => $"{r["OutputCase"]}" == name).ToArray();
                return levels.Value.Storeys.Select(s => new Stiffness(s.Name, rows.Where(r => $"{r["Story"]}" == s.Name).Select(r => AnalysisTables.Value(r, x ? "StiffX" : "StiffY")).ToArray())).ToArray();
            }
            finally { Ok(tables.SetLoadCasesSelectedForDisplay(ref shown), "Restore table cases"); }
        });
        var loading = Try(() =>
        {
            var parts = gravity.Value; Gravity(); double total = Reaction(pick.Gravity)[2];
            var kinds = new Dictionary<string, (eLoadPatternType Type, double Self)>(); int n = 0; string[] patterns = [];
            Ok(model.LoadPatterns.GetNameList(ref n, ref patterns), "List load patterns");
            foreach (string p in patterns.Take(n))
            {
                eLoadPatternType type = default; double self = 0; Ok(model.LoadPatterns.GetLoadType(p, ref type), "Read type of " + p); Ok(model.LoadPatterns.GetSelfWTMultiplier(p, ref self), "Read self-weight of " + p);
                kinds.Add(p, (type, self));
            }
            string[] In(string name)
            {
                int k = 0; string[] t = [], l = []; double[] sf = [];
                Ok(model.LoadCases.StaticLinear.GetLoads(name, ref k, ref t, ref l, ref sf), "Read loads of " + name); return k == 0 ? [] : l;
            }
            string Kind(string name) => string.Join(" + ", In(name).Where(kinds.ContainsKey).Select(p => kinds[p].Self > 0 ? "self-weight" : kinds[p].Type switch
                { eLoadPatternType.SuperDead => "superimposed dead", eLoadPatternType.Live or eLoadPatternType.ReduceLive => "live", eLoadPatternType.Rooflive => "roof live", var t => t.ToString().ToLowerInvariant() }).Distinct());
            var loads = parts.Select(p => { Case(p.First, "load case", eLoadCaseType.LinearStatic); return new Load(p.First, Kind(p.First), p.Second, Reaction(p.First)[2]); }).ToArray();
            var used = parts.SelectMany(p => In(p.First)).ToHashSet();
            // Gravity patterns that carry load but are missing from the combination.
            var left = new List<string>();
            foreach (var (p, k) in kinds)
            {
                if (used.Contains(p) || k.Type is not (eLoadPatternType.Dead or eLoadPatternType.SuperDead or eLoadPatternType.Live or eLoadPatternType.ReduceLive or eLoadPatternType.Rooflive)) continue;
                if (!finished.Contains(p)) { left.Add(p + " (not run)"); continue; }
                Case(p, "load case"); if (Math.Abs(Reaction(p)[2]) > 1e-3) left.Add(p);
            }
            var area = AnalysisTables.Read(model, "Material List by Story").Rows.Cast<System.Data.DataRow>().Where(r => $"{r["Story"]}" == "Total").ToArray();
            ModelWriteGuard.Require(area.Length == 1, "The floor area could not be read.");
            return new Loading(AnalysisTables.Value(area[0], "FloorArea") * units.Metres * units.Metres, total, loads, left.ToArray());
        });
        var all = new Facts(deflection, modes, AtTerrace(pick.SpecX, "spectrum case X", true, eLoadCaseType.ResponseSpectrum), AtTerrace(pick.SpecY, "spectrum case Y", false, eLoadCaseType.ResponseSpectrum),
            AtTerrace(pick.WindX, "wind case X", true, eLoadCaseType.LinearStatic), AtTerrace(pick.WindY, "wind case Y", false, eLoadCaseType.LinearStatic),
            Base(pick.SpecX, pick.EqX, true), Base(pick.SpecY, pick.EqY, false), Stiff(pick.EqX, true), Stiff(pick.EqY, false), Drifts(pick.SpecX, true), Drifts(pick.SpecY, false),
            Try(() => levels.Value.Storeys.Select(s => s.Name).ToArray()), loading);
        ModelWriteGuard.Require(model.GetModelIsLocked() && GravityUnits.From(model.GetPresentUnits()) == units, "The model or its units changed while reading.");
        return all;
    }

    /// <summary>Puts back the cases and combinations chosen for output.</summary>
    private sealed class KeepOutput : IDisposable
    {
        private readonly cAnalysisResultsSetup setup; private readonly string[] cases, combos;
        internal KeepOutput(cSapModel model)
        {
            setup = model.Results.Setup; var (allCases, allCombos, _) = Lists(model);
            cases = allCases.Where(c => { bool on = false; return setup.GetCaseSelectedForOutput(c, ref on) == 0 && on; }).ToArray();
            combos = allCombos.Where(c => { bool on = false; return setup.GetComboSelectedForOutput(c, ref on) == 0 && on; }).ToArray();
        }
        public void Dispose()
        {
            _ = setup.DeselectAllCasesAndCombosForOutput();
            foreach (string c in cases) _ = setup.SetCaseSelectedForOutput(c);
            foreach (string c in combos) _ = setup.SetComboSelectedForOutput(c);
        }
    }
}
