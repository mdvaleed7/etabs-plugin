using System.Globalization;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Compares an ETABS model with the closed items of its <see cref="ProjectSetup"/>. PASS needs an agreed value and complete
/// evidence from the model; anything open, unreadable or outside what ETABS stores is NOT CHECKED.
/// </summary>
internal static class InputChecklist
{
    internal const string Pass = "PASS", Fail = "FAIL", NotChecked = "NOT CHECKED", NotNeeded = "NOT NEEDED";
    internal enum Role { Column, Beam, Wall, Slab }
    internal sealed record Row(string Ref, string Item, string Expected, string Model, string Result, string Note);

    /// <summary>A value read from the model, or why it could not be read.</summary>
    internal sealed class Fact<T>
    {
        private readonly T? value; private readonly string? why;
        internal Fact(T value) => this.value = value;
        internal Fact(string why, bool _) => this.why = why;
        internal T Value => why == null ? value! : throw new InvalidOperationException(why);
    }

    internal sealed record Storey(string Name, double HeightM, double TopM);
    /// <summary>Concrete: null when the material could not be read. GradeMPa: concrete strength. Factors: section times object, null when unreadable.</summary>
    internal sealed record Member(string Name, Role Role, string Storey, string Section, bool? Concrete, double GradeMPa, double[]? Factors);
    internal sealed record Seismic(string Name, string Z, string Soil, string I, string R, string PeriodType, string Period, bool X, bool Y, string Top, string Bottom);
    /// <summary>Zone, Soil and DampingPercent are empty or NaN when the function is not an IS 1893:2016 one.</summary>
    internal sealed record Spectrum(string Name, string Zone, string Soil, double DampingPercent, string I = "", string R = "");
    /// <summary>Kind: dead, live or empty. Dead and live patterns missing from the P-Delta list have factor 0.</summary>
    internal sealed record DeltaLoad(string Pattern, double Factor, bool Lateral, bool SelfWeight, string Kind = "");
    /// <summary>A linear sum expanded to load patterns. Lateral: has a wind, earthquake or spectrum part. Unread: why the expansion is not complete, or empty.</summary>
    internal sealed record Combination(string Name, Dictionary<string, double> Factors, bool Lateral, string Unread);
    internal sealed record Bars(string Section, Role Role, bool Read, double MainMPa, double ShearMPa, double[] CoverMm);

    internal sealed record Facts(Fact<(double BaseM, Storey[] Storeys)> Storeys, Fact<Member[]> Members, Fact<Seismic[]> Seismic, Fact<string[]> OtherSeismic,
        Fact<Spectrum[]> Spectra, Fact<(string Name, double Percent)[]> CaseDamping, Fact<string[]> VerticalCases, Fact<(string Name, double Speed)[]> Wind,
        Fact<(string Method, DeltaLoad[] Loads)> PDelta, Fact<string[]> Staged, Fact<double> MergeMm, Fact<(string Name, bool SemiRigid)[]> Diaphragms,
        Fact<(double SizeM, (string Wall, string Option)[] Walls)> Mesh, Fact<Bars[]> Bars, Fact<(string Name, double Degrees)[]> Temperature, Fact<(string Name, double? CoverMm)[]> Piers,
        Fact<Combination[]> Combinations, Fact<Dictionary<string, string[]>> Groups, Fact<(string Text, double Speed, bool? Ok)> WindRecord, Fact<string[]> LoadPatterns);

    // ---------- comparison ----------
    private static double Num(string text) => ProjectSetup.Parse(text) ?? double.NaN;
    private static bool Near(double a, double b, double by = 1e-4) => Math.Abs(a - b) <= by; // false for NaN
    private static string Show(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
    private static string List(IEnumerable<string> names)
    {
        var all = names.Distinct().ToArray();
        return string.Join(", ", all.Take(6)) + (all.Length > 6 ? $" and {all.Length - 6} more" : "");
    }

    private readonly record struct Found(bool? Ok, string Model, string Note = "");
    /// <summary>One verdict for many objects: any that differs fails, any unreadable leaves the item unchecked.</summary>
    private static Found Each(IReadOnlyCollection<(string Name, string Text, bool? Ok)> list, string none)
    {
        if (list.Count == 0) return new(null, "", none);
        string model = string.Join("; ", list.GroupBy(x => x.Text).OrderByDescending(g => g.Count()).Select(g => list.Count == 1 ? g.Key : $"{g.Key} ({g.Count()})").Take(6));
        if (list.Any(x => x.Ok == false)) return new(false, model, "Differs: " + List(list.Where(x => x.Ok == false).Select(x => x.Name)));
        return list.Any(x => x.Ok == null) ? new(null, model, "Not verified: " + List(list.Where(x => x.Ok == null).Select(x => x.Name))) : new(true, model);
    }

    internal static Row[] Compare(ProjectSetup setup, Facts f, bool uls)
    {
        setup.Validate();
        var rows = new List<Row>();
        var used = new HashSet<string>();
        ProjectSetup.Definition Definition(string item) => ProjectSetup.Definitions.Single(d => d.Description == item);
        ProjectSetup.Item Item(string item) => setup.Items.Single(i => i.Ref == Definition(item).Ref);

        void Check(string name, Func<string, Found> test)
        {
            var d = Definition(name); var item = Item(name); used.Add(d.Ref);
            Found found;
            try { found = test(item.Value); }
            catch (InvalidOperationException ex) { found = new(null, "", ex.Message); }
            var (result, note) =
                item.Status == ProjectSetup.NotNeeded ? (NotChecked, "Marked not needed: " + item.Note) :
                item.Value.Trim() == "" ? (NotChecked, "No value agreed in Project setup.") :
                item.Value == ProjectSetup.Other ? (NotChecked, "Compare by hand: " + item.Note) :
                found.Ok == null ? (NotChecked, found.Note) :
                item.Status == ProjectSetup.Open ? (NotChecked, (found.Ok == true ? "The model agrees, but" : "The model differs, and") + " the item is still open in Project setup. " + found.Note) :
                (found.Ok == true ? Pass : Fail, found.Note);
            rows.Add(new(d.Ref, name, $"{item.Value} {(item.Value == "" ? "" : d.Unit)}".Trim(), found.Model, result, note.Trim()));
        }
        void ByHand(string name, string why) => Check(name, _ => new(null, "", why));

        Member[] Concrete(params Role[] roles) => f.Members.Value.Where(m => roles.Contains(m.Role) && m.Concrete != false).ToArray();
        /// Members of the agreed retaining wall group.
        HashSet<string> Retaining()
        {
            var item = Item("ETABS group that holds the retaining walls");
            if (item.Status != ProjectSetup.Closed) throw new InvalidOperationException($"ETABS does not mark which walls are retaining walls. Put them in a group and close its name in Project setup ({item.Ref}).");
            return f.Groups.Value.TryGetValue(item.Value.Trim(), out var names) ? [.. names] : throw new InvalidOperationException($"The model has no group '{item.Value}'.");
        }
        void Factor(string name, string model, Role role, int[] which, string? other = null)
        {
            Check($"{name}, {model} model", value =>
            {
                if (uls != (model == "ULS")) return new(null, "", $"Check this with the {model} model open.");
                double want = Num(value);
                var otherItem = other == null ? null : Item($"{other}, {model} model");
                double alternative = otherItem?.Status == ProjectSetup.Closed ? Num(otherItem.Value) : double.NaN;
                bool Has(Member m, double v) => which.All(i => Near(m.Factors![i], v));
                HashSet<string> apart = []; if (other != null) try { apart = Retaining(); alternative = double.NaN; } catch (InvalidOperationException) { }
                return Each(Concrete(role).Where(m => !apart.Contains(m.Name)).Select(m => (m.Name, m.Factors == null || m.Concrete == null ? "not readable" : string.Join(" / ", which.Select(i => Show(m.Factors[i])).Distinct()),
                    m.Factors == null || m.Concrete == null ? null : Has(m, want) ? true : Has(m, alternative) ? null : (bool?)false)).ToArray(), "The model has no concrete members of this kind.");
            });
        }
        // An earthquake pattern of any other kind (user loads, another code) cannot confirm a seismic item.
        Found Patterns(Func<Seismic, (string Text, bool? Ok)> test, IEnumerable<(string, string, bool?)>? more = null) =>
            Each([.. f.Seismic.Value.Select(p => { var (text, ok) = test(p); return (p.Name, text, ok); }), .. f.OtherSeismic.Value.Select(n => (n, "not an IS 1893:2016 pattern", (bool?)null)), .. more ?? []],
                "No automatic IS 1893:2016 pattern or spectrum in the model.");

        var documents = setup.Items.Where(i => "PABC".Contains(i.Ref[0]) && !i.Ref.Equals(Definition("Minimum concrete grade").Ref) && !i.Ref.Equals(Definition("Maximum concrete grade").Ref)).ToArray();
        rows.Add(new("P, A to C", "Project data and documents", $"{documents.Length} items", "", NotChecked,
            $"{documents.Count(i => i.Status == ProjectSetup.Open)} still open in Project setup. ETABS does not hold these."));
        void Grade(string name, Func<double, double, bool> ok) => Check(name, value =>
            Each(Concrete(Enum.GetValues<Role>()).Select(m => (m.Name, m.Concrete == null ? "not readable" : "M" + Show(m.GradeMPa), m.Concrete == null ? null : (bool?)ok(m.GradeMPa, Num(value.TrimStart('M'))))).ToArray(), "The model has no concrete members."));
        Grade("Minimum concrete grade", (g, limit) => g >= limit - .05);
        Grade("Maximum concrete grade", (g, limit) => g <= limit + .05);

        Check("Building height used for the period", value =>
        {
            var (bottom, storeys) = f.Storeys.Value;
            double Level(string name) => name.Equals("Base", StringComparison.OrdinalIgnoreCase) ? bottom : storeys.SingleOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.TopM ?? double.NaN;
            return Patterns(p => { double h = Level(p.Top) - Level(p.Bottom); return ($"{(double.IsNaN(h) ? "?" : Show(h))} m ({p.Bottom} to {p.Top})", double.IsNaN(h) ? null : Near(h, Num(value), .05)); });
        });
        var zones = new Dictionary<string, double> { ["II"] = .10, ["III"] = .16, ["IV"] = .24, ["V"] = .36 };
        Check("Seismic zone", value => Patterns(p => ($"Z {p.Z}", Near(Num(p.Z), zones.GetValueOrDefault(value, double.NaN))),
            f.Spectra.Value.Select(s => (s.Name, s.Zone == "" ? "own spectrum" : "zone " + s.Zone, s.Zone == "" ? null : (bool?)(s.Zone == value)))));
        Check("Soil type", value => Patterns(p => ("type " + p.Soil, p.Soil == value.Split(' ')[0]),
            f.Spectra.Value.Select(s => (s.Name, s.Soil == "" ? "own spectrum" : "type " + s.Soil, s.Soil == "" ? null : (bool?)(s.Soil == value.Split(' ')[0])))));
        // ETABS holds I and R in its IS 1893:2016 spectrum functions as well.
        IEnumerable<(string, string, bool?)> Functions(Func<Spectrum, string> read, string value) =>
            f.Spectra.Value.Select(s => (s.Name, read(s) == "" ? "own spectrum" : read(s), read(s) == "" ? null : (bool?)Near(Num(read(s)), Num(value))));
        Check("Importance factor I", value => Patterns(p => (p.I, Near(Num(p.I), Num(value))), Functions(s => s.I, value)));
        Check("Response reduction factor R", value => Patterns(p => (p.R, Near(Num(p.R), Num(value))), Functions(s => s.R, value)));
        ByHand("Period formula", "A free note. The item 'Period rule' is the one compared.");
        double Agreed(string name) => Item(name) is { Status: ProjectSetup.Closed } i && ProjectSetup.Parse(i.Value) is double v ? v : throw new InvalidOperationException($"'{name}' ({Definition(name).Ref}) is not closed in Project setup.");
        string AgreedText(string name) => Item(name) is { Status: ProjectSetup.Closed } i && i.Value != ProjectSetup.Other ? i.Value : throw new InvalidOperationException($"'{name}' ({Definition(name).Ref}) is not closed in Project setup.");
        Check("Period rule", value =>
        {
            double h = Agreed("Building height used for the period"); var rule = ProjectSetup.PeriodRules.Single(r => r.Name == value);
            if (value.Contains("50 m and more") && h < 50) return new(false, $"height {Show(h)} m", "IS 16700 6.3.4 gives this rule for 50 m and more.");
            // A shorter period than the rule gives is on the safe side.
            return Each(new[] { "X", "Y" }.Select(a => { double t = Agreed("Period used, " + a), ta = rule.Seconds(h, value.Contains('√') ? Agreed("Base dimension along " + a) : 0); return ($"{a}: longer than the rule gives", $"{a} {Show(t)} s, rule {ta.ToString("0.000", CultureInfo.InvariantCulture)} s", (bool?)(t <= ta + .005)); }).ToArray(), "");
        });
        foreach (string a in new[] { "X", "Y" }) ByHand("Base dimension along " + a, "Used by the period rule. Measured at plinth level (IS 1893 7.6.2); not read from the model.");
        foreach (bool x in new[] { true, false })
            Check(x ? "Period used, X" : "Period used, Y", value =>
            {
                var list = f.Seismic.Value.Where(p => x ? p.X : p.Y).Select(p => (p.Name, p.PeriodType == "User Defined" ? p.Period + " s" : p.PeriodType,
                    p.PeriodType == "User Defined" ? (bool?)Near(Num(p.Period), Num(value), .005) : null)).ToArray();
                return Each(list, "No automatic IS 1893:2016 pattern in this direction.");
            });
        Check("Damping", value => Each([.. f.Spectra.Value.Select(s => ("function " + s.Name, double.IsNaN(s.DampingPercent) ? "own spectrum" : Show(s.DampingPercent) + " %", double.IsNaN(s.DampingPercent) ? null : (bool?)Near(s.DampingPercent, Num(value), .005))),
            .. f.CaseDamping.Value.Select(c => ("case " + c.Name, double.IsNaN(c.Percent) ? "not constant" : Show(c.Percent) + " %", double.IsNaN(c.Percent) ? null : (bool?)Near(c.Percent, Num(value), .005)))],
            "No response spectrum case in the model."));
        Check("Vertical earthquake applied", value => f.VerticalCases.Value is { Length: > 0 } v ? new(value == "Yes", "Spectrum in U3: " + List(v)) :
            new(null, "No spectrum case in U3", "A vertical earthquake can also be a static pattern. Confirm by hand."));
        Check("Basic wind speed", value =>
        {
            var list = f.Wind.Value.Select(w => (w.Name, Show(w.Speed) + " m/s", (bool?)Near(w.Speed, Num(value), .05))).ToList();
            // Storey loads hold no speed. The wind window leaves a record beside the model, which counts while the loads still match it.
            string none = "No automatic IS 875:2015 wind pattern. Loads typed or written as user loads do not hold a wind speed.";
            try { var (text, speed, ok) = f.WindRecord.Value; list.Add((text, Show(speed) + " m/s", ok == true ? Near(speed, Num(value), .05) : null)); }
            catch (InvalidOperationException ex) { none += " " + ex.Message; }
            return Each(list, none);
        });
        Check("P-Delta", value => new(value switch { "Based on loads" => "Iterative Based on Loads", "Based on mass" => "Non-iterative Based on Mass", _ => "None" } == f.PDelta.Value.Method, f.PDelta.Value.Method));
        Check("Temperature change", value => Each(f.Temperature.Value.Select(t => (t.Name, Show(t.Degrees) + " °C", (bool?)Near(Math.Abs(t.Degrees), Num(value), .05))).ToArray(), "No temperature load on frames or shells."));
        Check("Staged construction analysed", value => new((value == "Yes") == f.Staged.Value.Length > 0, f.Staged.Value.Length > 0 ? List(f.Staged.Value) : "No staged case"));

        Check("Merge tolerance", value => new(Near(f.MergeMm.Value, Num(value), .001), Show(f.MergeMm.Value) + " mm"));
        Check("Floor diaphragms", value => f.Diaphragms.Value.Length == 0 && f.Members.Value.Any(m => m.Role == Role.Slab) ? new(false, "None assigned", "No floor or joint has a diaphragm.") :
            Each(f.Diaphragms.Value.Select(d => (d.Name, d.SemiRigid ? "Semi-rigid" : "Rigid", (bool?)(d.SemiRigid == (value == "Semi-rigid")))).ToArray(), "The model has no floors."));
        Check("Wall auto-mesh size", value =>
        {
            var (size, walls) = f.Mesh.Value;
            if (walls.Length == 0) return new(null, "", "The model has no walls.");
            if (!Near(size, Num(value), .0005)) return new(false, $"{Show(size)} m");
            return Each(walls.Select(w => (w.Wall, $"{Show(size)} m, {w.Option}", w.Option == "Auto Rectangular" ? true : (bool?)null)).ToArray(), "");
        });
        void Steel(string name, Func<Bars, double> strength) => Check(name, value =>
        {
            double want = Num(new string(value.Where(char.IsDigit).ToArray()));
            var found = Each(f.Bars.Value.Select(b => (b.Section, b.Read ? "Fe " + Show(strength(b)) : "not readable", b.Read ? (bool?)Near(strength(b), want, .5) : null)).ToArray(), "No concrete column or beam sections in use.");
            return found with { Note = $"{found.Note}{(found.Note == "" ? "" : ". ")}Beams and columns only.{(value.EndsWith('D') ? " ETABS holds the strength, not the D grade." : "")}" };
        });
        Steel("Steel for main bars", b => b.MainMPa);
        Steel("Steel for shear bars", b => b.ShearMPa);
        void Cover(string name, Role role) => Check(name, value => Each(f.Bars.Value.Where(b => b.Role == role).Select(b => (b.Section,
            b.Read ? string.Join(" / ", b.CoverMm.Select(Show).Distinct()) + " mm" : "not readable", b.Read ? (bool?)b.CoverMm.All(c => Near(c, Num(value), .5)) : null)).ToArray(), "No concrete sections of this kind in use."));
        Cover("Beam cover, to centre of bar", Role.Beam);
        Cover("Column cover", Role.Column);
        Check("Wall cover, to face of bar", value => Each(f.Piers.Value.Select(p => (p.Name, p.CoverMm is double c ? Show(c) + " mm" : "not in the overwrites", p.CoverMm is double v ? (bool?)Near(v, Num(value), .5) : null)).ToArray(),
            "No wall pier with IS 456 design overwrites in the model."));
        foreach (string model in new[] { "ULS", "SLS" }) Factor("Column bending", model, Role.Column, [4, 5]);
        foreach (string model in new[] { "ULS", "SLS" }) Factor("Wall in-plane", model, Role.Wall, [0, 1], "Retaining wall");
        foreach (string model in new[] { "ULS", "SLS" }) Factor("Beam bending", model, Role.Beam, [4, 5]);
        foreach (string model in new[] { "ULS", "SLS" }) Factor("Slab in-plane", model, Role.Slab, [0, 1, 2]);
        foreach (string model in new[] { "ULS", "SLS" }) Factor("Slab bending", model, Role.Slab, [3, 4, 5]);
        foreach (string model in new[] { "ULS", "SLS" }) Check($"Retaining wall, {model} model", value =>
        {
            if (uls != (model == "ULS")) return new(null, "", $"Check this with the {model} model open.");
            var group = Retaining(); double want = Num(value);
            return Each(Concrete(Role.Wall).Where(m => group.Contains(m.Name)).Select(m => (m.Name, m.Factors == null ? "not readable" : $"{Show(m.Factors[0])} / {Show(m.Factors[1])}",
                m.Factors == null || m.Concrete == null ? null : (bool?)(Near(m.Factors[0], want) && Near(m.Factors[1], want)))).ToArray(), "The group holds no concrete walls.");
        });
        Check("ETABS group that holds the retaining walls", value => new(true, $"{Retaining().Count} walls or slabs"));

        // ---------- combinations ----------
        string[] Named(string item) => AgreedText(item).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // Factored: the self-weight, or the dead load when no pattern has self-weight, is not at 1.0.
        double Dead(Combination c) => f.PDelta.Value.Loads.Where(l => l.SelfWeight).Select(l => c.Factors.GetValueOrDefault(l.Pattern)).DefaultIfEmpty(double.NaN).Max();
        Found InCombinations(string patterns, string rule, Func<Combination, double, double, bool> ok)
        {
            var names = Named(patterns); var all = f.Combinations.Value;
            var absent = names.Where(n => !f.LoadPatterns.Value.Contains(n, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (absent.Length > 0) return new(null, "", $"The model has no load pattern {List(absent)}. See '{patterns}' in Project setup.");
            var list = new List<(string, string, bool?)>(); int used = 0;
            foreach (var c in all)
            {
                double dead = Dead(c); if (c.Unread == "" && (double.IsNaN(dead) || Near(dead, 1) || Near(dead, 0))) continue;
                if (c.Unread != "") { list.Add((c.Name, "not readable", null)); continue; }
                foreach (string n in names)
                {
                    double k = c.Factors.FirstOrDefault(p => p.Key.Equals(n, StringComparison.OrdinalIgnoreCase)).Value; if (k != 0) used++;
                    list.Add((c.Name, k == 0 ? "left out" : $"{Show(k)} with dead {Show(dead)}", ok(c, k, dead)));
                }
            }
            if (list.Count == 0) return new(null, "", "The model has no factored combination.");
            if (used == 0) return new(false, "In no factored combination", rule);
            var found = Each(list, ""); return found with { Note = found.Ok == true ? found.Note : $"{found.Note}. {rule}" };
        }
        Check("Earth pressure in ULS combinations", value => value == "1.0"
            ? InCombinations("Earth pressure load patterns, separated by commas", "", (_, k, _) => Near(Math.Abs(k), 1)) is var e && e.Ok == true ? e with { Note = "As agreed, but IS 456 Table 18 has no collapse factor of 1.0 for a load in these combinations." } : e
            : InCombinations("Earth pressure load patterns, separated by commas", "Expected: the factor of the dead load, or 1.5 where it adds to the lateral load.", (_, k, dead) => Near(Math.Abs(k), dead) || Near(Math.Abs(k), 1.5)));
        Check("Fire tender factor in ULS combinations", value => value == "1.5"
            ? InCombinations("Fire tender load patterns, separated by commas", "Expected: 1.5 with dead 1.5, and 1.2 or nothing with wind or earthquake (IS 456 Table 18).",
                (c, k, dead) => c.Lateral ? k == 0 || Near(k, 1.2) && Near(dead, 1.2) : Near(k, 1.5) && Near(dead, 1.5) || k == 0 && dead < 1)
            : InCombinations("Fire tender load patterns, separated by commas", "", (_, k, _) => k == 0 || Near(k, .9) || Near(k, 1.05)) is var t && t.Ok == true ? t with { Note = "As agreed, but IS 456 Table 18 gives an imposed load 1.5 and IS 875-2 3.2.1.1 allows no reduction for garages." } : t);
        ByHand("Earth pressure load patterns, separated by commas", "Used by the combination check above.");
        ByHand("Fire tender load patterns, separated by commas", "Used by the combination check above.");
        Check("Beam torsion, ULS model", value =>
        {
            if (!uls) return new(null, "", "Check this with the ULS model open.");
            bool none = Concrete(Role.Beam).All(m => m.Factors != null && Near(m.Factors[3], 1)); // no beam was set at all
            var found = Each(Concrete(Role.Beam).Select(m => (m.Name, m.Factors == null ? "not readable" : Show(m.Factors[3]), m.Factors == null || m.Concrete == null ? null : Near(m.Factors[3], Num(value)) ? true : Near(m.Factors[3], 1) && !none ? null : (bool?)false)).ToArray(), "The model has no concrete beams.");
            return found.Ok == null && Concrete(Role.Beam).Any(m => m.Factors != null && Near(m.Factors[3], 1)) ? found with { Note = found.Note + ". Full torsional stiffness belongs only to beams that need torsion for equilibrium (IS 456 41.1); confirm these." } : found;
        });
        Check("Loads in P-Delta", value =>
        {
            var (method, loads) = f.PDelta.Value;
            if (method != "Iterative Based on Loads") return new(null, method, "Only P-Delta based on loads has a load list.");
            string text = string.Join(" + ", loads.Where(l => l.Factor != 0).Select(l => $"{Show(l.Factor)} {l.Pattern}"));
            string[] wrong = [.. loads.Where(l => l.Lateral && l.Factor != 0).Select(l => $"{l.Pattern} is a wind or earthquake load"), .. loads.Any(l => l.SelfWeight && l.Factor > 0) ? [] : new[] { "no pattern with self-weight" }];
            if (value != ProjectSetup.DeltaIs16700) return new(wrong.Length == 0, text, string.Join("; ", wrong));
            wrong = [.. wrong, .. loads.Where(l => l.Kind == "dead" && !Near(l.Factor, 1.2)).Select(l => $"{l.Pattern} is at {Show(l.Factor)}, not 1.2"), .. loads.Where(l => l.Kind == "live" && !Near(l.Factor, .5)).Select(l => $"{l.Pattern} is at {Show(l.Factor)}, not 0.5")];
            return new(wrong.Length == 0, text, wrong.Length > 0 ? string.Join("; ", wrong) : "The clause also lists ± 1.5 EL/WL. ETABS takes one list for all cases, so it cannot hold both signs; state this in the design basis.");
        });

        // ---------- geotechnical report: agreed values against each other ----------
        void Report(string name, Func<string, Found> test) => Check(name, test);
        Report("Corrected N, weighted average of the top 30 m", value =>
        {
            double n = Num(value); string soil = AgreedText("Soil type"); int chosen = soil.Split(' ')[0].Length, byN = n > 30 ? 1 : n >= 10 ? 2 : 3;
            const string silt = "Silts and clays of intermediate or high compressibility are type III whatever N is (IS 1893 Table 4).";
            return new(chosen >= byN ? true : chosen == 1 && byN == 2 ? null : false, $"N {Show(n)}; soil type {soil}", chosen >= byN ? silt : chosen == 1 && byN == 2 ? "Type I with N of 30 or less needs well graded gravel or sand (IS 1893 Table 4). Confirm the strata." : $"N below 10 is soft soil, type III. {silt}");
        });
        Report("Foundation type", value => value.StartsWith("Isolated") ? Agreed("Corrected N, weighted average of the top 30 m") < 10
            ? new(false, value, "Not allowed on soft soil with N below 10 unless tied (IS 1893 7.12.1).") : new(null, value, "Ties between footings are needed in zones IV and V except on rock (IS 1893 7.12.1). Confirm by hand.") : new(null, value, "A choice for the engineer; used by the depth and settlement checks."));
        Report("Foundation depth below ground, without pile length", value =>
        {
            string type = AgreedText("Foundation type"); double h = Agreed("Building height used for the period"), need = h / (type == "Raft" ? 15 : 20);
            if (type.StartsWith("Isolated")) return new(Num(value) >= .5 ? true : AgreedText("Foundation on hard rock") == "Yes" ? null : false, $"{Show(Num(value))} m; needed 0.5 m (IS 1904 7.2)", "On rock, clearing and stepping the surface may be enough (IS 1904 7.2). IS 16700 9.4 covers rafts and piles only.");
            string found = $"{Show(Num(value))} m; needed {need.ToString("0.00", CultureInfo.InvariantCulture)} m (height / {(type == "Raft" ? 15 : 20)}, IS 16700 9.4)";
            if (Num(value) >= need - 1e-9) return new(true, found);
            return h <= 50 ? new(null, found, "IS 16700 covers buildings above 50 m.") : Item("Foundation on hard rock") is { Status: ProjectSetup.Closed, Value: "Yes" } ? new(null, found, "The clause may be relaxed on hard rock. Record the reason.") : new(false, found, "May be relaxed only on hard rock, or with no uplift in any service combination.");
        });
        // IS 16700 9.8.1 asks for IS 1904 and IS 12070 as well as its own limits. IS 1904 Table 1 (multi-storeyed framed building) is a guide, so a value above it is left to the engineer.
        const string noPiles = "IS 1904 16.4 leaves the limits of deep foundations to the designer.";
        Report("Largest calculated settlement under gravity", value =>
        {
            string type = AgreedText("Foundation type"); double s = Num(value); bool raft = type is "Raft" or "Piled raft"; if (type == "Piles") return new(null, "", noPiles);
            bool rock = AgreedText("Foundation on hard rock") == "Yes"; double most = !raft ? double.PositiveInfinity : rock ? 50 : 125;
            if (s > most) return new(false, $"{Show(s)} mm; limit {Show(most)} mm (IS 16700 9.8.1)");
            double guide = rock ? 12 : s <= (raft ? 75 : 60) ? (raft ? 75 : 60) : AgreedText("Soil at founding level") == "Plastic clay" ? (raft ? 125 : 75) : (raft ? 75 : 60);
            string found = $"{Show(s)} mm; {Show(guide)} mm in {(rock ? "IS 12070 3.3" : "IS 1904 Table 1")}";
            return s <= guide ? new(true, found, rock ? "" : "On sand and gravel IS 1904 16.3.1 also counts wind or earthquake load.") : new(null, found, "Above this value. The code leaves a higher one to the designer; record the reason.");
        });
        Report("Angular distortion: 1 divided by", value =>
        {
            string type = AgreedText("Foundation type"); if (type == "Piles") return new(null, "", noPiles);
            bool raft = type is "Raft" or "Piled raft"; double a = Num(value);
            return new(a >= 500 ? true : raft ? false : null, $"1 / {Show(a)}; limit 1 / 500 ({(raft ? "IS 16700 9.8.1" : "IS 1904 Table 1")})", a >= 500 || raft ? "" : "Above this value. The code leaves a higher one to the designer; record the reason.");
        });
        Report("Boreholes at this building", value =>
        {
            double n = Num(value); bool tall = Agreed("Building height used for the period") > 50; int need = tall ? 3 : 2; string found = $"{Show(n)}; needed {need} (IS 1892 Table 2)";
            return n < need ? new(false, found) : tall ? new(true, found, "Add boreholes where the strata vary much (IS 1892 5.6.2).") : new(null, found, "Also not more than 50 m apart and covering the built-up area. Confirm on the layout.");
        });
        Report("Least borehole depth below founding level, or below pile tips", value =>
        {
            double depth = Num(value); string type = AgreedText("Foundation type"); const string stress = "Confirm that the added stress there is below 10 % of the stress in the ground (IS 1892 5.6.3.1).";
            if (AgreedText("Foundation on hard rock") == "Yes") return new(depth >= 5, $"{Show(depth)} m; needed 5 m into rock (IS 1892 5.6.3.2 f)");
            if (type.StartsWith("Pile")) { double least = Math.Max(5, 5 * Agreed("Largest pile diameter") / 1000); return new(depth < least ? false : type == "Piles" ? true : null, $"{Show(depth)} m; needed {Show(least)} m below the pile tips (IS 1892 5.6.3.2 c)", type == "Piles" ? "" : "The raft has its own rule, 1 to 2 times its width below founding level (IS 1892 5.6.3.2 b)."); }
            double b = Agreed("Width of the raft, or of the largest footing"), low = type == "Raft" ? Math.Max(6, b) : 2 * b, high = type == "Raft" ? 2 * low : 3 * b;
            return new(depth >= high ? true : depth >= low ? null : false, $"{Show(depth)} m; {Show(low)} to {Show(high)} m (IS 1892 5.6.3.2 {(type == "Raft" ? "b" : "a")})", depth >= high ? "" : stress);
        });
        Report("Liquefaction expected", value => value == "No" ? new(null, value, "From the geotechnical report. IS 1893 Annex F gives a method.") : new(false, value, "Improve the ground, or use piles anchored well below these layers (IS 1893 6.3.5.3)."));
        foreach (string name in new[] { "Boreholes: number, spacing and layout (IS 1892)", "Strata met", "Water table, highest expected depth below ground", "Foundation on hard rock", "Net allowable bearing pressure", "Bearing pressure governed by",
            "Modulus of subgrade reaction, by zone", "Angle of friction for retaining walls", "Pile capacity and initial load tests", "Soil at founding level", "Width of the raft, or of the largest footing", "Largest pile diameter", "Sulphate, chloride and pH of soil and ground water" })
            ByHand(name, "From the geotechnical report; ETABS does not hold it.");

        // ---------- floors ----------
        Storey[] storeys = []; string? unread = null;
        try { storeys = f.Storeys.Value.Storeys; _ = f.Members.Value; } catch (InvalidOperationException ex) { unread = ex.Message; }
        if (setup.Floors.Length == 0) rows.Add(new("Floors", "Floor list", "", $"{storeys.Length} storeys", NotChecked, "No floors entered in Project setup."));
        foreach (var floor in setup.Floors)
        {
            string expected = $"{Show(floor.HeightM)} m; columns {Blank(floor.ColumnGrade)}, walls {Blank(floor.WallGrade)}, beams and slabs {Blank(floor.SlabGrade)}";
            if (unread != null) { rows.Add(new("Floor", floor.Name, expected, "", NotChecked, unread)); continue; }
            var storey = storeys.SingleOrDefault(s => s.Name.Equals(floor.Name.Trim(), StringComparison.OrdinalIgnoreCase));
            var wrong = new List<string>(); var unsure = new List<string>(); var seen = new List<string>();
            if (storey == null) wrong.Add("no storey with this name in the model");
            else
            {
                seen.Add(Show(storey.HeightM) + " m");
                if (!Near(storey.HeightM, floor.HeightM, .0005)) wrong.Add("height");
                foreach (var (part, grade, roles) in new[] { ("columns", floor.ColumnGrade, new[] { Role.Column }), ("walls", floor.WallGrade, [Role.Wall]), ("beams and slabs", floor.SlabGrade, [Role.Beam, Role.Slab]) })
                {
                    var here = Concrete(roles).Where(m => m.Storey.Equals(storey.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (here.Length > 0) seen.Add($"{part} {string.Join(" / ", here.Select(m => m.Concrete == null ? "?" : "M" + Show(m.GradeMPa)).Distinct())}");
                    if (grade == "") { unsure.Add($"no grade entered for {part}"); continue; }
                    var differs = here.Where(m => m.Concrete == true && (grade == "None" || !Near(m.GradeMPa, Num(grade[1..]), .05))).Select(m => m.Name).ToArray();
                    if (differs.Length > 0) wrong.Add($"{part}: {List(differs)}");
                    if (here.Any(m => m.Concrete == null)) unsure.Add($"material of some {part} not readable");
                }
            }
            string note = string.Join("; ", wrong.Concat(unsure));
            rows.Add(new("Floor", floor.Name, expected, string.Join("; ", seen), !floor.Confirmed || wrong.Count == 0 && unsure.Count > 0 ? NotChecked : wrong.Count > 0 ? Fail : Pass,
                floor.Confirmed ? note : $"Not yet checked against drawings in Project setup. {(note == "" ? "The model agrees." : "Found: " + note)}"));
        }
        if (setup.Floors.Length > 0)
            foreach (var extra in storeys.Where(s => !setup.Floors.Any(x => x.Name.Trim().Equals(s.Name, StringComparison.OrdinalIgnoreCase))))
                rows.Add(new("Floor", extra.Name, "", Show(extra.HeightM) + " m", Fail, "This storey is not in Project setup."));

        // Nothing in the design sections may be left out silently.
        var missed = ProjectSetup.Definitions.Where(d => "DEFHJ".Contains(d.Ref[0]) && !used.Contains(d.Ref)).Select(d => d.Description).ToArray();
        if (missed.Length > 0) throw new InvalidOperationException("The checklist has no rule for: " + string.Join(", ", missed));
        return rows.ToArray();
    }
    private static string Blank(string grade) => grade == "" ? "not entered" : grade;

    // ---------- ETABS ----------
    internal static Facts Read(cSapModel model)
    {
        using var selection = new KeepSelection(model);
        var units = GravityUnits.From(model.GetPresentUnits());
        double mpa = units.Kilonewtons / (units.Metres * units.Metres) / 1000;
        static void Ok(int code, string what) => ModelWriteGuard.Check(code, what);
        static Fact<T> Try<T>(Func<T> read) { try { return new(read()); } catch (Exception ex) { return new(ex.Message, false); } }

        int count = 0; string[] keys = [], titles = []; int[] types = []; bool[] empty = [];
        Ok(model.DatabaseTables.GetAllTables(ref count, ref keys, ref titles, ref types, ref empty), "List tables");
        ModelWriteGuard.Require(count > 0 && keys?.Length == count && empty?.Length == count, "Incomplete table list.");
        var isEmpty = Enumerable.Range(0, count).ToDictionary(i => keys![i], i => empty![i]);
        Dictionary<string, string>[] Table(string key, bool always = false)
        {
            ModelWriteGuard.Require(isEmpty.TryGetValue(key, out bool none), $"ETABS does not offer the table '{key}'.");
            if (none && !always) return [];
            int version = 0, n = 0; string[] want = [], fields = [], flat = [];
            Ok(model.DatabaseTables.GetTableForDisplayArray(key, ref want, "All", ref version, ref fields, ref n, ref flat), "Read " + key);
            ModelWriteGuard.Require(n > 0 && fields?.Length > 0 && flat?.Length == n * fields.Length, "Incomplete table " + key);
            return Enumerable.Range(0, n).Select(r => fields!.Select((name, c) => (name, text: flat![r * fields!.Length + c] ?? "")).ToDictionary(x => x.name, x => x.text)).ToArray();
        }
        static string Get(Dictionary<string, string> row, string field) => row.GetValueOrDefault(field, "").Trim();
        static bool Yes(Dictionary<string, string> row, params string[] fields) => fields.Any(x => Get(row, x) == "Yes");

        var storeys = Try(() =>
        {
            int n = 0; double z0 = 0; string[] names = [], similar = []; double[] z = [], h = [], sh = []; bool[] master = [], splice = []; int[] colour = [];
            Ok(model.Story.GetStories_2(ref z0, ref n, ref names, ref z, ref h, ref master, ref similar, ref splice, ref sh, ref colour), "Read storeys");
            ModelWriteGuard.Require(n > 0 && names?.Length == n && z?.Length == n && h?.Length == n, "Incomplete storey list.");
            return (z0 * units.Metres, Enumerable.Range(0, n).OrderByDescending(i => z![i]).Select(i => new Storey(names![i], h![i] * units.Metres, z![i] * units.Metres)).ToArray());
        });

        var materials = new Dictionary<string, (bool? Concrete, double Grade)>();
        (bool? Concrete, double Grade) Material(string name)
        {
            if (materials.TryGetValue(name, out var known)) return known;
            eMatType type = default; int symmetry = 0, a = 0, b = 0; double fc = 0, x = 0, s1 = 0, s2 = 0, s3 = 0, s4 = 0, s5 = 0; bool light = false;
            if (name == "" || model.PropMaterial.GetTypeOAPI(name, ref type, ref symmetry) != 0) known = (null, double.NaN);
            else if (type != eMatType.Concrete) known = (false, double.NaN);
            else known = model.PropMaterial.GetOConcrete_1(name, ref fc, ref light, ref x, ref a, ref b, ref s1, ref s2, ref s3, ref s4, ref s5, 0) == 0 && fc > 0 ? (true, fc * mpa) : (null, double.NaN);
            return materials[name] = known;
        }
        var members = Try(() =>
        {
            var factors = ModelAssignmentReview.EffectiveFactors(model).ToDictionary(m => (m.Scope, m.Name), m => m.Effective);
            var list = new List<Member>();
            // GetMaterialOverwrite returns an error for every frame when no frame has an overwrite, so read the tables, which say when they are empty.
            Dictionary<string, string> Overwrites(string kind) => Table(kind + " Assignments - Material Overwrites").ToDictionary(r => Get(r, "UniqueName"), r => Get(r, "Material"));
            Dictionary<string, string> frames = Overwrites("Frame"), shells = Overwrites("Area");
            var allFrames = BulkRead.Frames(model); var allAreas = BulkRead.Areas(model); var made = new Dictionary<string, string>(StringComparer.Ordinal); // section to material: read once
            int n = 0; string[] names = [];
            Ok(model.FrameObj.GetNameList(ref n, ref names), "List frames");
            foreach (string id in n > 0 ? names : [])
            {
                eFrameDesignOrientation kind = default; string label = "", storey = "", section = "", auto = "", material = "";
                Ok(model.FrameObj.GetDesignOrientation(id, ref kind), "Read direction of frame " + id);
                if (kind is not (eFrameDesignOrientation.Column or eFrameDesignOrientation.Beam)) continue;
                var known = allFrames?.GetValueOrDefault(id);
                if (known != null) (label, storey) = (known.Label, known.Story); else Ok(model.FrameObj.GetLabelFromName(id, ref label, ref storey), "Read storey of frame " + id);
                if (known?.Section != null) section = known.Section; else Ok(model.FrameObj.GetSection(id, ref section, ref auto), "Read section of frame " + id);
                if (section is "" or "None") continue;
                string own = frames.GetValueOrDefault(id, "None");
                if (own == "None" && !made.TryGetValue("F" + section, out material!)) made["F" + section] = material = model.PropFrame.GetMaterial(section, ref material) != 0 ? "" : material;
                var (concrete, grade) = Material(own == "None" ? material : own);
                list.Add(new($"{label} {storey}", kind == eFrameDesignOrientation.Column ? Role.Column : Role.Beam, storey, section, concrete, grade, factors.GetValueOrDefault(("Frame object", id))));
            }
            n = 0; names = [];
            Ok(model.AreaObj.GetNameList(ref n, ref names), "List shells");
            foreach (string id in n > 0 ? names : [])
            {
                eAreaDesignOrientation kind = default; string label = "", storey = "", section = "", material = "", notes = "", guid = "";
                var known = allAreas?.GetValueOrDefault(id);
                if (known != null) (kind, label, storey) = (known.Kind, known.Label, known.Story); else Ok(model.AreaObj.GetDesignOrientation(id, ref kind), "Read direction of shell " + id);
                if (kind is not (eAreaDesignOrientation.Wall or eAreaDesignOrientation.Floor)) continue;
                if (known == null) Ok(model.AreaObj.GetLabelFromName(id, ref label, ref storey), "Read storey of shell " + id);
                Ok(model.AreaObj.GetProperty(id, ref section), "Read section of shell " + id);
                if (section is "" or "None") continue; // an opening
                string own = shells.GetValueOrDefault(id, "None");
                eShellType shell = default; double t = 0; int colour = 0; eWallPropType wall = default; eSlabType slab = default; eDeckType deck = default;
                if (own == "None" && made.TryGetValue($"{kind}{section}", out string? before)) material = before;
                else if (own == "None" && (kind == eAreaDesignOrientation.Wall ? model.PropArea.GetWall(section, ref wall, ref shell, ref material, ref t, ref colour, ref notes, ref guid) != 0 :
                    model.PropArea.GetSlab(section, ref slab, ref shell, ref material, ref t, ref colour, ref notes, ref guid) != 0 &&
                    model.PropArea.GetDeck(section, ref deck, ref shell, ref material, ref t, ref colour, ref notes, ref guid) != 0)) material = "";
                if (own == "None") made[$"{kind}{section}"] = material ?? "";
                var (concrete, grade) = Material(own == "None" ? material ?? "" : own);
                list.Add(new($"{label} {storey}", kind == eAreaDesignOrientation.Wall ? Role.Wall : Role.Slab, storey, section, concrete, grade, factors.GetValueOrDefault(("Shell object", id))));
            }
            return list.ToArray();
        });

        const string code2016 = "Load Pattern Definitions - Auto Seismic - IS 1893 2016";
        var seismic = Try(() => Table(code2016).Where(r => Get(r, "IsAuto") != "Yes" && Get(r, "Z") != "").Select(r => new Seismic(Get(r, "Name"), Get(r, "Z"), Get(r, "SiteType"), Get(r, "I"), Get(r, "R"),
            Get(r, "PeriodType"), Get(r, "UserT"), Yes(r, "XDir", "XDirPlusE", "XDirMinusE"), Yes(r, "YDir", "YDirPlusE", "YDirMinusE"), Get(r, "TopStory"), Get(r, "BotStory"))).ToArray());
        (string Name, eLoadPatternType Type, double Self)[] Patterns()
        {
            int n = 0; string[] names = []; Ok(model.LoadPatterns.GetNameList(ref n, ref names), "List load patterns");
            return names.Take(n).Select(p =>
            {
                eLoadPatternType type = default; double self = 0;
                Ok(model.LoadPatterns.GetLoadType(p, ref type), "Read type of " + p); Ok(model.LoadPatterns.GetSelfWTMultiplier(p, ref self), "Read self-weight of " + p);
                return (p, type, self);
            }).ToArray();
        }
        static bool Lateral(eLoadPatternType t) => t is eLoadPatternType.Quake or eLoadPatternType.Wind or eLoadPatternType.QuakeDrift;
        var other = Try(() => Patterns().Where(p => p.Type == eLoadPatternType.Quake).Select(p => p.Name).Where(p =>
        {
            string code = ""; Ok(model.LoadPatterns.GetAutoSeismicCode(p, ref code), "Read code of " + p);
            return !((code ?? "").Contains("1893") && code!.Contains("2016"));
        }).ToArray());

        const string spectrumCases = "Load Case Definitions - Response Spectrum";
        static T[] ByName<T>(IEnumerable<Dictionary<string, string>> rows, Func<Dictionary<string, string>, T> make) =>
            rows.Where(r => Get(r, "Name") != "").GroupBy(r => Get(r, "Name")).Select(g => make(g.First())).ToArray();
        var spectra = Try(() =>
        {
            var known = Table("Functions - Response Spectrum - IS1893 2016").Where(r => Get(r, "Zone") != "").ToDictionary(r => Get(r, "Name"));
            return Table(spectrumCases).Select(r => Get(r, "Function")).Where(n => n != "").Distinct()
                .Select(n => known.TryGetValue(n, out var r) ? new Spectrum(n, Get(r, "Zone"), Get(r, "SoilType"), Num(Get(r, "DampRatio")) * 100, Get(r, "I"), Get(r, "R")) : new Spectrum(n, "", "", double.NaN)).ToArray();
        });
        var damping = Try(() => ByName(Table(spectrumCases), r => Get(r, "Name")).Select(c =>
        {
            int type = 0; double damp = 0; var api = model.LoadCases.ResponseSpectrum;
            return (c, api.GetDampType(c, ref type) == 0 && type == 4 && api.GetDampConstant(c, ref damp) == 0 ? damp * 100 : double.NaN);
        }).ToArray());
        var vertical = Try(() =>
        {
            string name = ""; var list = new List<string>();   // the case name is on its first row only
            foreach (var r in Table(spectrumCases)) { if (Get(r, "Name") != "") name = Get(r, "Name"); if (Get(r, "LoadName") == "U3") list.Add(name); }
            return list.Distinct().ToArray();
        });
        var wind = Try(() => Table("Load Pattern Definitions - Auto Wind - Indian IS 875 2015").Where(r => Get(r, "IsAuto") != "Yes" && Get(r, "WindSpeed") != "").Select(r => (Get(r, "Name"), Num(Get(r, "WindSpeed")))).ToArray());
        var delta = Try(() =>
        {
            var table = Table("P-Delta Option Definition", always: true); // ETABS lists it as empty when P-Delta is off, yet it says None
            ModelWriteGuard.Require(table.Length > 0 && Get(table[0], "AutoMethod") != "", "The P-Delta setting could not be read.");
            var patterns = Patterns().ToDictionary(p => p.Name);
            var used = table.Where(r => Get(r, "LoadPattern") != "").ToDictionary(r => Get(r, "LoadPattern"), r => Num(Get(r, "ScaleFactor")));
            return (Get(table[0], "AutoMethod"), patterns.Values.Select(p => new DeltaLoad(p.Name, used.GetValueOrDefault(p.Name), Lateral(p.Type), p.Self > 0,
                p.Self > 0 || p.Type is eLoadPatternType.Dead or eLoadPatternType.SuperDead ? "dead" : p.Type is eLoadPatternType.Live or eLoadPatternType.ReduceLive or eLoadPatternType.Rooflive ? "live" : ""))
                .Where(l => l.Factor != 0 || l.Kind != "").ToArray());
        });
        var staged = Try(() => ByName(Table("Load Case Definitions - Nonlinear Staged Construction"), r => Get(r, "Name")));
        var merge = Try(() => { double tolerance = 0; Ok(model.GetMergeTol(ref tolerance), "Read merge tolerance"); return tolerance * units.Metres * 1000; });
        var diaphragms = Try(() =>
        {
            int n = 0; string[] names = []; Ok(model.Diaphragm.GetNameList(ref n, ref names), "List diaphragms");
            var kinds = names.Take(n).ToDictionary(d => d, d => { bool semi = false; Ok(model.Diaphragm.GetDiaphragm(d, ref semi), "Read diaphragm " + d); return semi; });
            return Table("Area Assignments - Diaphragms").Concat(Table("Joint Assignments - Diaphragms")).Select(r => Get(r, "Diaphragm")).Where(kinds.ContainsKey).Distinct().Select(d => (d, kinds[d])).ToArray();
        });
        var mesh = Try(() =>
        {
            var size = Table("Analysis Options - Automatic Rectangular Mesh Options for Walls"); ModelWriteGuard.Require(size.Length == 1, "The wall mesh size could not be read.");
            return (Num(Get(size[0], "MaxMeshSize")) * units.Metres, Table("Area Assignments - Wall Auto Mesh Options").Select(r => ($"{Get(r, "Label")} {Get(r, "Story")}", Get(r, "MeshOption"))).ToArray());
        });
        var bars = Try(() =>
        {
            double Strength(string name)
            {
                double fy = 0, fu = 0, efy = 0, efu = 0, s1 = 0, s2 = 0, s3 = 0; int a = 0, b = 0; bool c = false;
                Ok(model.PropMaterial.GetORebar_1(name, ref fy, ref fu, ref efy, ref efu, ref a, ref b, ref s1, ref s2, ref s3, ref c, 0), "Read bar material " + name);
                return fy * mpa;
            }
            return members.Value.Where(m => m.Role is Role.Column or Role.Beam && m.Concrete != false).Select(m => (m.Section, m.Role)).Distinct().Select(s =>
            {
                string main = "", tie = "", size = "", tieSize = ""; double[] v = new double[7]; int[] k = new int[8]; bool design = false;
                try
                {
                    if (s.Role == Role.Beam)
                    {
                        Ok(model.PropFrame.GetRebarBeam(s.Section, ref main, ref tie, ref v[0], ref v[1], ref v[2], ref v[3], ref v[4], ref v[5]), "Read bars");
                        return new Bars(s.Section, s.Role, true, Strength(main), Strength(tie), [v[0] * units.Metres * 1000, v[1] * units.Metres * 1000]);
                    }
                    Ok(model.PropFrame.GetRebarColumn(s.Section, ref main, ref tie, ref k[0], ref k[1], ref v[0], ref k[2], ref k[3], ref k[4], ref size, ref tieSize, ref v[1], ref k[5], ref k[6], ref design), "Read bars");
                    return new Bars(s.Section, s.Role, true, Strength(main), Strength(tie), [v[0] * units.Metres * 1000]);
                }
                catch (InvalidOperationException) { return new Bars(s.Section, s.Role, false, double.NaN, double.NaN, []); }
            }).ToArray();
        });
        double degree = model.GetPresentUnits().ToString().EndsWith("_F") ? 5 / 9d : 1; // a temperature change, so no offset
        var temperature = Try(() => Table("Area Load Assignments - Temperature").Select(r => (Get(r, "LoadPattern"), Num(Get(r, "TempChange")))).Concat(Table("Frame Loads Assignments - Temperature").Select(r => (Get(r, "LoadPattern"), Num(Get(r, "Temp")))))
            .Where(t => !double.IsNaN(t.Item2)) // rows with only a gradient
            .Select(t => (Name: t.Item1, Degrees: Math.Round(t.Item2 * degree, 4))).Distinct().ToArray());
        // ETABS uses the cover of this pier type only, and shows 0 where none was set.
        var piers = Try(() => Table("Shear Wall Pier Design Overwrites - IS 456-2000").Select(r => ($"{Get(r, "Pier")} {Get(r, "Story")}", Get(r, "PierSecType") != "Uniform Reinforcing Section" || !(Num(Get(r, "ClearCover")) > 0) ? null : (double?)(Num(Get(r, "ClearCover")) * units.Metres * 1000))).ToArray());
        var groups = Try(() =>
        {
            int n = 0; string[] names = []; Ok(model.GroupDef.GetNameList(ref n, ref names), "List groups");
            return names.Take(n).Where(g => g != "All").ToDictionary(g => g, g =>
            {
                int k = 0; int[] types = []; string[] ids = []; Ok(model.GroupDef.GetAssignments(g, ref k, ref types, ref ids), "Read group " + g);
                return Enumerable.Range(0, k).Where(i => types[i] == 5).Select(i => { string label = "", storey = ""; Ok(model.AreaObj.GetLabelFromName(ids[i], ref label, ref storey), "Read storey of shell " + ids[i]); return $"{label} {storey}"; }).ToArray();
            }, StringComparer.OrdinalIgnoreCase);
        });
        var combinations = Try(() => ReadCombinations(model, Patterns().Where(p => Lateral(p.Type)).Select(p => p.Name).ToHashSet()));
        var record = Try(() => WindRecord.Compare(ReportSource.ModelFile(model), Table(WindRecord.Key), units.Kilonewtons));
        ModelWriteGuard.Require(GravityUnits.From(model.GetPresentUnits()) == units, "ETABS units changed while reading.");
        return new(storeys, members, seismic, other, spectra, damping, vertical, wind, delta, staged, merge, diaphragms, mesh, bars, temperature, piers, combinations, groups, record, Try(() => Patterns().Select(p => p.Name).ToArray()));
    }

    /// <summary>Every linear sum, expanded through its cases and nested sums to load patterns. Envelopes and other kinds are not sums, so their parts are read on their own.</summary>
    private static Combination[] ReadCombinations(cSapModel model, HashSet<string> lateral)
    {
        static void Ok(int code, string what) => ModelWriteGuard.Check(code, what);
        int n = 0; string[] names = []; Ok(model.RespCombo.GetNameList(ref n, ref names), "List combinations"); names = n == 0 ? [] : names.Take(n).ToArray();
        var cases = new Dictionary<string, (Dictionary<string, double> Factors, bool Lateral, string Unread)>(); var sums = new Dictionary<string, Combination?>();
        (Dictionary<string, double> Factors, bool Lateral, string Unread) Case(string name)
        {
            if (cases.TryGetValue(name, out var known)) return known;
            eLoadCaseType kind = default; int sub = 0; Ok(model.LoadCases.GetTypeOAPI(name, ref kind, ref sub), "Read type of " + name);
            if (kind == eLoadCaseType.ResponseSpectrum) return cases[name] = ([], true, "");
            int k = 0; string[] types = [], loads = []; double[] sf = [];
            if (kind != eLoadCaseType.LinearStatic || model.LoadCases.StaticLinear.GetLoads(name, ref k, ref types, ref loads, ref sf) != 0) return cases[name] = ([], false, name + " is not a linear static or spectrum case");
            var parts = Enumerable.Range(0, k).Where(i => types[i] == "Load").GroupBy(i => loads[i]).ToDictionary(g => g.Key, g => g.Sum(i => sf[i]));
            return cases[name] = (parts, parts.Keys.Any(lateral.Contains), "");
        }
        Combination? Sum(string name)
        {
            if (sums.TryGetValue(name, out var known)) return known;
            sums[name] = null; // a sum that contains itself cannot be expanded
            int type = -1; Ok(model.RespCombo.GetTypeOAPI(name, ref type), "Read kind of " + name); if (type != 0) return null;
            int k = 0; eCNameType[] kinds = []; string[] parts = []; double[] sf = []; Ok(model.RespCombo.GetCaseList(name, ref k, ref kinds, ref parts, ref sf), "Read combination " + name);
            var factors = new Dictionary<string, double>(); bool side = false; string unread = "";
            for (int i = 0; i < k; i++)
            {
                var (f, l, u) = kinds[i] == eCNameType.LoadCase ? Case(parts[i]) : Sum(parts[i]) is { } c ? (c.Factors, c.Lateral, c.Unread) : ([], false, parts[i] + " is not a linear sum");
                foreach (var (p, v) in f) factors[p] = Math.Round(factors.GetValueOrDefault(p) + v * sf[i], 9);
                side |= l; if (u != "") unread = u;
            }
            return sums[name] = new(name, factors, side, unread);
        }
        return names.Select(Sum).OfType<Combination>().ToArray();
    }
}
