using System.Data;
using System.Globalization;
using ETABSv1;
using static CSiNET8PluginExample1.InputChecklist;

namespace CSiNET8PluginExample1;

/// <summary>
/// IS 16700:2023 clause by clause, in the order of the code. Amendment 1 (2025) was not available and is not covered.
/// A row is calculated where the model or an agreed number shows it; otherwise it is an answer from section K of <see cref="ProjectSetup"/> and says so.
/// </summary>
internal static class TallComplianceChecklist
{
    /// <summary>One storey: gravity load at its bottom, spectrum shears in kN.</summary>
    internal sealed record Cut(string Storey, double GravityKN, double ShearX, double ShearY);

    // Tables 1 and 2: greatest height in m and slenderness, in the order of ProjectSetup.TallSystems. 0: not allowed.
    internal static readonly Dictionary<string, (double[] Height, double[] Slender)> Limits = new()
    {
        ["V"] = ([0, 120, 150, 150, 180], [0, 8, 8, 9, 9]), ["IV"] = ([0, 150, 200, 200, 225], [0, 8, 8, 9, 9]),
        ["III"] = ([60, 200, 225, 225, 250], [4, 8, 8, 9, 10]), ["II"] = ([80, 250, 250, 250, 250], [5, 9, 9, 10, 10])
    };

    private static string Show(double v, string format = "0.###") => v.ToString(format, CultureInfo.InvariantCulture);

    internal static Row[] Compare(ProjectSetup setup, InputChecklist.Facts input, OutputChecklist.Facts output, DuctileChecklist.Facts members, Fact<Cut[]> cuts, bool uls)
    {
        setup.Validate();
        var rows = new List<Row>(); var inputs = InputChecklist.Compare(setup, input, uls); var outputs = OutputChecklist.Compare(setup, output, uls);
        ProjectSetup.Item Item(string item) => setup.Items.Single(x => x.Ref == ProjectSetup.Definitions.Single(d => d.Description == item).Ref);
        string Agreed(string item) => Item(item) is { Status: ProjectSetup.Closed } i ? i.Value : throw new InvalidOperationException($"'{item}' ({Item(item).Ref}) is not closed in Project setup.");
        double Number(string item) => ProjectSetup.Parse(Agreed(item)) ?? throw new InvalidOperationException($"'{item}' is not a number.");
        double Height() => Number("Building height used for the period"); string Zone() => Agreed("Seismic zone");

        void Add(string clause, string item, string limit, Func<(string Result, string Value, string Note)> test)
        {
            (string Result, string Value, string Note) r;
            try { r = test(); if (Height() <= 50) r = (NotChecked, r.Value, "IS 16700 applies above 50 m (1.1)."); } catch (InvalidOperationException ex) { r = (NotChecked, "", ex.Message); }
            rows.Add(new(clause, item, limit, r.Value, r.Result, r.Note));
        }
        static string Verdict(bool? ok) => ok == null ? NotChecked : ok == true ? Pass : Fail;
        void Calc(string clause, string item, string limit, Func<(bool? Ok, string Value, string Note)> test, bool? needUls = null) =>
            Add(clause, item, limit, () => needUls is bool u && u != uls ? (NotChecked, "", $"Check this with the {(u ? "ULS" : "SLS")} model open.") : test() is var (ok, value, note) ? (Verdict(ok), value, note) : default);
        // Rows of the other checklists, taken as one verdict.
        (bool? Ok, string Value, string Note) From(Row[] rows, params string[] items)
        {
            var found = items.Select(i => rows.Single(r => r.Item == i)).ToArray();
            return (found.Any(r => r.Result == Fail) ? false : found.All(r => r.Result == Pass) ? true : null, string.Join("; ", found.Select(r => r.Model).Where(m => m != "").Distinct()), string.Join(" ", found.Select(r => r.Note).Where(n => n != "").Distinct()));
        }
        const string byHand = "Answered by the engineer in Project setup ({0}), not calculated.";
        (string Result, string Value, string Note) Answer(ProjectSetup.Item i) => i.Status == ProjectSetup.NotNeeded ? (NotNeeded, "", i.Note)
            : i.Status == ProjectSetup.Open ? (NotChecked, i.Value, $"Answer {i.Ref} in Project setup and close it.") : (Verdict(i.Value == "Yes"), i.Value, $"{string.Format(byHand, i.Ref)} {i.Note}".Trim());
        int System() => Array.IndexOf(ProjectSetup.TallSystems, Agreed("Structural system (IS 16700 Tables 1 and 2)"));

        Calc("1.1", "Height", "above 50 m, to 250 m", () => (Height() <= 250, $"{Show(Height())} m", Height() <= 250 ? "" : "Outside the scope of the code; it needs a special study."));
        Calc("5.1.1", "Height for the structural system", "Table 1", () =>
        {
            double most = Limits[Zone()].Height[System()]; string which = $"{ProjectSetup.TallSystems[System()]}, zone {Zone()}";
            return (Height() <= most, $"{Show(Height())} m", most == 0 ? which + ": not allowed." : $"{which}: {Show(most)} m.");
        });
        Calc("5.1.2", "Height / width", "Table 2", () =>
        {
            double most = Limits[Zone()].Slender[System()], width = Number("Tower plan above the podium, shorter side"), ratio = Height() / width; bool podium = Item(ProjectSetup.Questions.Single(q => q.Clause == "8.1.3.2.1").Text).Status != ProjectSetup.NotNeeded;
            string note = $"{ProjectSetup.TallSystems[System()]}, zone {Zone()}: {(most == 0 ? "not allowed" : Show(most))}. The whole height is used.";
            return (ratio <= most + 1e-9 ? true : podium && most > 0 ? null : false, Show(ratio), ratio > most && podium && most > 0 ? note + " With a podium the code counts the height above it; work this out by hand." : note);
        });
        Calc("5.2.2", "Plan length / width", "≤ 5", () =>
        {
            double a = Number("Tower plan above the podium, longer side"), b = Number("Tower plan above the podium, shorter side"), ratio = Math.Max(a, b) / Math.Min(a, b); return (ratio <= 5 + 1e-9, Show(ratio), "");
        });
        foreach (var (axis, fact) in new[] { ("X", output.StiffX), ("Y", output.StiffY) })
            Calc("5.3 a", $"Storey stiffness / storey above, {axis}", "≥ 0.70", () =>
            {
                var s = fact.Value; if (s.Length < 2 || s.Any(x => x.Steps.Length != s[0].Steps.Length || x.Steps.Length == 0 || x.Steps.Any(k => !(k > 0)))) return (null, "", "Storey stiffness is not complete.");
                var least = Enumerable.Range(1, s.Length - 1).Select(i => (s[i].Storey, Ratio: s[i].Steps.Zip(s[i - 1].Steps).Min(p => p.First / p.Second))).MinBy(x => x.Ratio);
                return (least.Ratio >= .7 - 1e-6, $"{Show(least.Ratio)} at {least.Storey}", "From the static earthquake case.");
            }, true);
        Calc("5.4.1", "Storey drift in wind", "≤ 1 / 500, one storey 1 / 400", () => From(outputs, "Storey drift, wind X", "Storey drift, wind Y"));
        foreach (var (axis, fact) in new[] { ("X", output.WindX), ("Y", output.WindY) })
            Calc("5.4.1", $"Movement of the top floor, wind {axis}", "≤ height / 500", () =>
            {
                double most = fact.Value.Steps.Max(s => s.Max(Math.Abs)), limit = 1000 * Height() / 500; return (most <= limit, $"{Show(most, "0.0")} mm; limit {Show(limit, "0.0")} mm", "At the storey chosen as terrace. The clause is for the 20-year wind; confirm that this case is.");
            }, false);
        Calc("5.4.1", "Storey drift in earthquake", "≤ 1 / 250", () => From(outputs, "Storey drift, spectrum X", "Storey drift, spectrum Y"));
        Calc("5.5.1", "Twisting period / shorter sideways period", "≤ 0.9", () => From(outputs, "Twisting period / shorter sideways period"));
        Calc("5.5.2", "Longest sideways period", "≤ 8 s", () => From(outputs, "Longest sideways period"));
        (string Name, double Grade, bool Known)[] Grades() => input.Members.Value.Where(m => m.Concrete != false).Select(m => (m.Name, m.Concrete == true ? m.GradeMPa : double.NaN, m.Concrete == true)).ToArray();
        Calc("5.7.1.1", "Lowest concrete grade", "≥ M30", () => DuctileChecklist.Every(Grades().Select(m => (m.Name, m.Grade, m.Grade >= 30 - .05)), true, " N/mm²", "The model has no concrete members."));
        Calc("5.7.1.2", "Highest concrete grade", "≤ M70, or tested", () =>
        {
            var r = DuctileChecklist.Every(Grades().Select(m => (m.Name, m.Grade, m.Grade <= 70 + .05)), false, " N/mm²", "The model has no concrete members."); if (r.Ok != false) return r;
            var i = Item("Concrete above M70 tested for a crushing strain of 0.002"); return (i.Status != ProjectSetup.Closed ? null : i.Value == "Yes" && Grades().All(m => m.Known), r.Value, $"Above M70, tests must show a crushing strain of 0.002: {(i.Status == ProjectSetup.Closed ? i.Value + ". " + string.Format(byHand, i.Ref) : $"answer {i.Ref} in Project setup.")}");
        });

        const string tunnel = "Wind tunnel study done";
        Calc("6.2.1", "Wind tunnel study", "above 150 m, period over 5 s, or complex shape or site", () =>
        {
            var study = Item(tunnel); if (study is { Status: ProjectSetup.Closed, Value: "Yes" }) return (true, "Done", string.Format(byHand, study.Ref));
            var why = new List<string>(); bool known = true; if (Height() > 150) why.Add($"height {Show(Height())} m");
            try { var (tx, ty, _) = SeismicReviewEngine.Fundamental(output.Modes.Value); if (tx == null || ty == null) known = false; else if (Math.Max(tx.Value, ty.Value) > 5) why.Add($"period {Show(Math.Max(tx.Value, ty.Value))} s"); } catch (InvalidOperationException) { known = false; }
            var simple = Item("Plan, elevation and surroundings simple enough to do without a wind tunnel"); if (simple.Status != ProjectSetup.Closed) known = false; else if (simple.Value != "Yes") why.Add("complex shape or site");
            if (why.Count > 0) return (study.Status == ProjectSetup.Closed ? false : null, "Needed: " + string.Join(", ", why), study.Status == ProjectSetup.Closed ? "" : $"Answer {study.Ref} in Project setup.");
            return (known ? true : null, known ? "Not needed" : "", known ? "Height, period and answer " + simple.Ref + " are all within the limits." : $"Needs the modal case and answer {simple.Ref} in Project setup.");
        });
        foreach (var (clause, question) in new[] { ("6.2.2.2", "Tunnel study: design base shear at least 70 % of IS 875 (Part 3)"), ("6.2.2.3", "Tunnel study: twisting velocity below 0.003 rad/s in the 10-year wind") })
            Add(clause, question, "Yes", () => Item(tunnel) is { Status: ProjectSetup.Closed, Value: "No" } or { Status: ProjectSetup.NotNeeded } ? (NotNeeded, "", "No wind tunnel study.") : Answer(Item(question)));
        Calc("6.2.3", "Largest acceleration in the 10-year wind", "Table 3: 0.18 residential, 0.25 mercantile m/s²", () =>
        {
            double a = Number("Largest combined acceleration in the 10-year wind"); string use = Agreed("Building use for the acceleration limit"); return (a <= (use == "Residential" ? .18 : .25), $"{Show(a)} m/s², {use.ToLowerInvariant()}", "From the wind calculation or tunnel study, entered in Project setup.");
        });
        Add("6.3.1", "Vertical earthquake", "in zone V", () =>
        {
            if (Zone() != "V") return (NotNeeded, "", $"Zone {Zone()}."); if (input.VerticalCases.Value is { Length: > 0 } v) return (Pass, "Spectrum in U3: " + string.Join(", ", v), "");
            return Agreed("Vertical earthquake applied") == "No" ? (Fail, "Not applied", "") : (NotChecked, "No spectrum case in U3", "A vertical earthquake can also be a static pattern. Confirm by hand.");
        });
        Calc("6.3.3", "Least base shear", "Table 4", () => From(outputs, "Least base shear X, spectrum", "Least base shear Y, spectrum"));
        Calc("6.3.4", "Period used for the base shear", "≤ 0.0644 H^0.9 moment frame, 0.0672 H^0.75 others", () =>
        {
            double h = Height(), limit = System() == 0 ? .0644 * Math.Pow(h, .9) : .0672 * Math.Pow(h, .75), x = Number("Period used, X"), y = Number("Period used, Y"); var model = From(inputs, "Period used, X", "Period used, Y");
            return (Math.Max(x, y) > limit + .0005 ? false : model.Ok, $"X {Show(x)} s, Y {Show(y)} s; limit {Show(limit)} s", model.Ok == true ? "The model uses these periods." : model.Note);
        });

        string state = uls ? "ULS" : "SLS";
        Calc("7.2", $"Stiffness factors, {state} model", $"Table 5: columns and walls {(uls ? "0.70" : "0.90")}, beams {(uls ? "0.35" : "0.70")}, slabs {(uls ? "0.25" : "0.35")}", () =>
        {
            var names = new[] { "Column bending", "Wall in-plane", "Beam bending", "Slab in-plane", "Slab bending" }.Select(n => $"{n}, {state} model").ToArray();
            // The values offered at the start are those of Table 5.
            var other = names.Where(n => Math.Abs(Number(n) - ProjectSetup.Parse(ProjectSetup.Definitions.Single(d => d.Description == n).Start)!.Value) > 1e-6).ToArray(); var r = From(inputs, names);
            return other.Length > 0 ? (false, string.Join("; ", other.Select(n => $"{n}: {Agreed(n)}")), "The agreed value is not the one in Table 5.") : r;
        });
        Calc("7.2 d", "Loads for P-Delta", "1.2 dead + 0.5 live", () => Agreed("Loads in P-Delta") == ProjectSetup.DeltaIs16700 ? From(inputs, "Loads in P-Delta") : (false, Agreed("Loads in P-Delta"), "The agreed loads are not those of the clause."));
        Calc("7.3.9", "P-Delta effects", "considered", () => (input.PDelta.Value.Method != "None", input.PDelta.Value.Method, ""));
        foreach (var (axis, drift) in new[] { ("X", output.DriftX), ("Y", output.DriftY) })
            Calc("7.3.10", $"Drift stability coefficient, {axis}", "P Δ / (V h R) ≤ 0.20", () =>
            {
                double r = Number("Response reduction factor R"); var by = drift.Value.ToDictionary(d => d.Storey, d => d.Ratio); var all = cuts.Value; if (all.Length == 0) return (null, "", "No storey forces.");
                var theta = all.Select(c => (c.Storey, Value: by.TryGetValue(c.Storey, out double d) && (axis == "X" ? c.ShearX : c.ShearY) is > 0 and var v ? c.GravityKN * d / v : double.NaN)).ToArray();
                var unread = theta.Where(t => double.IsNaN(t.Value)).Select(t => t.Storey).ToArray(); if (unread.Length == theta.Length) return (null, "", "No storey has both drift and shear."); var top = theta.Where(t => !double.IsNaN(t.Value)).MaxBy(t => t.Value);
                // Passes when 1.5 times the gravity load is within the limit without the relief of R; fails when gravity alone is over it with R.
                bool? ok = top.Value / r > .2 ? false : 1.5 * top.Value <= .2 && unread.Length == 0 ? true : null;
                return (ok, $"{Show(top.Value / r, "0.0000")} at {top.Storey}, unfactored gravity", unread.Length > 0 ? "No value at " + string.Join(", ", unread.Take(8)) : ok == true ? $"Also within the limit with 1.5 times gravity and without R: {Show(1.5 * top.Value)}." : ok == null ? "Close to the limit. Use Tall building stability with the design combinations." : "");
            }, true);
        Add("7.3.13", "Construction sequence", "above 150 m", () => Height() <= 150 ? (NotNeeded, "", $"{Show(Height())} m high.") : input.Staged.Value is { Length: > 0 } s ? (Pass, "Staged cases: " + string.Join(", ", s), "") : (Fail, "No staged case", ""));

        Calc("8.5.1", "Wall thickness", "≥ 160 mm and storey height / 20", () => DuctileChecklist.Every(members.Walls.Value.Select(w => { double need = Math.Max(160, w.StoreyMm / 20); return (w.Name, w.Thickness / need, w.Thickness >= need - .5); }), true, " of the least", "The model has no concrete walls.", "The storey height is used; the clause counts the unsupported height."));
        Calc("8.5.8", "Wall shear stress / limit", "τc,max, half with tension (IS 456 Table 20)", () => DuctileChecklist.WallShear(members, true), true);
        Calc("8.5.8", "Coupling beam shear stress / limit", "half τc,max (IS 456 Table 20)", () => DuctileChecklist.CouplingShear(members), true);
        Calc("9.3.1", "Boreholes: number and depth", "IS 1892", () => From(inputs, "Boreholes at this building", "Least borehole depth below founding level, or below pile tips"));
        Calc("9.4", "Foundation depth", "≥ height / 15 raft, height / 20 piles", () => From(inputs, "Foundation depth below ground, without pile length"));
        Calc("9.8.1", "Settlement and angular distortion", "raft 125 mm (rock 50 mm), 1 / 500, IS 1904, IS 12070", () => From(inputs, "Largest calculated settlement under gravity", "Angular distortion: 1 divided by"));
        Add("11.2", "Wind instruments", "above 150 m, optional", () => (NotNeeded, "", "The clause recommends them above 150 m but does not demand them."));

        foreach (var q in ProjectSetup.Questions) Add(q.Clause, q.Text, "Yes", () => q.Skip != null && q.Skip(Height(), Zone()) is string why ? (NotNeeded, "", why) : Answer(Item(q.Text)));
        static string Order(string clause) => string.Join(".", clause.Split('.', ' ').Select(p => p.PadLeft(3, '0')));
        return rows.OrderBy(r => Order(r.Ref), StringComparer.Ordinal).ToArray();
    }

    /// <summary>Storey loads and shears from the Story Forces table: a gravity combination and the two spectrum cases.</summary>
    internal static Fact<Cut[]> Read(cSapModel model, OutputChecklist.Cases pick)
    {
        try
        {
            using var selection = new KeepSelection(model); ModelWriteGuard.Require(model.GetModelIsLocked(), "Run the analysis first. The model has no results.");
            ModelWriteGuard.Require(pick.Gravity != "" && pick.SpecX != "" && pick.SpecY != "", "Choose the gravity combination and both spectrum cases.");
            var tables = model.DatabaseTables; int n = 0, m = 0; string[] cases = [], combos = [];
            ModelWriteGuard.Check(tables.GetLoadCasesSelectedForDisplay(ref n, ref cases), "Read table cases"); int read = tables.GetLoadCombinationsSelectedForDisplay(ref m, ref combos);
            ModelWriteGuard.Require(read == 0 || m == 0, "The table combinations could not be read."); // ETABS 24.0.0 returns 1 when none is chosen
            cases = n == 0 ? [] : cases.Take(n).ToArray(); combos = m == 0 ? [] : combos.Take(m).ToArray();
            try
            {
                string[] both = [pick.SpecX, pick.SpecY], only = [pick.Gravity]; ModelWriteGuard.Check(tables.SetLoadCasesSelectedForDisplay(ref both), "Choose table cases"); ModelWriteGuard.Check(tables.SetLoadCombinationsSelectedForDisplay(ref only), "Choose table combination");
                double kn = GravityUnits.From(model.GetPresentUnits()).Kilonewtons; var rows = AnalysisTables.Read(model, "Story Forces").Rows.Cast<DataRow>().Where(r => $"{r["Location"]}".StartsWith("Bot", StringComparison.OrdinalIgnoreCase)).ToArray();
                double Most(string storey, string name, string field) => rows.Where(r => $"{r["Story"]}" == storey && $"{r["OutputCase"]}" == name).Select(r => AnalysisTables.Value(r, field) * kn).DefaultIfEmpty(double.NaN).MaxBy(Math.Abs);
                return new(rows.Select(r => $"{r["Story"]}").Distinct().Select(s => new Cut(s, Most(s, pick.Gravity, "P"), Math.Abs(Most(s, pick.SpecX, "VX")), Math.Abs(Most(s, pick.SpecY, "VY")))).ToArray());
            }
            finally { ModelWriteGuard.Check(tables.SetLoadCasesSelectedForDisplay(ref cases), "Restore table cases"); ModelWriteGuard.Check(tables.SetLoadCombinationsSelectedForDisplay(ref combos), "Restore table combinations"); }
        }
        catch (Exception ex) { return new(ex.Message, false); }
    }
}

/// <summary>IS 16700:2023 for the open model with <see cref="TallComplianceChecklist"/>. Reads only.</summary>
internal sealed class TallComplianceForm(cSapModel model) : OutputChecklistForm(model, "IS 16700 compliance",
    "IS 16700:2023 by clause. Amendment 1 (2025) was not available and is not covered. Rows marked as answered by the engineer are not calculated. Limits on member forces are in the design tools.",
    "Amendment 1 (2025) is not covered.")
{
    protected override Row[] Check(ProjectSetup setup, bool uls)
    {
        var input = InputChecklist.Read(Model);
        return TallComplianceChecklist.Compare(setup, input, OutputChecklist.Read(Model, Picked), DuctileChecklist.Read(Model, input), TallComplianceChecklist.Read(Model, Picked), uls);
    }
}
