using System.Globalization;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Compares an ETABS model with the closed items of its <see cref="ProjectSetup"/>. PASS needs an agreed value and complete
/// evidence from the model; anything open, unreadable or outside what ETABS stores is NOT CHECKED.
/// </summary>
internal static class InputChecklist
{
    internal const string Pass = "PASS", Fail = "FAIL", NotChecked = "NOT CHECKED";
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
    internal sealed record Spectrum(string Name, string Zone, string Soil, double DampingPercent);
    internal sealed record DeltaLoad(string Pattern, double Factor, bool Lateral, bool SelfWeight);
    internal sealed record Bars(string Section, Role Role, bool Read, double MainMPa, double ShearMPa, double[] CoverMm);

    internal sealed record Facts(Fact<(double BaseM, Storey[] Storeys)> Storeys, Fact<Member[]> Members, Fact<Seismic[]> Seismic, Fact<string[]> OtherSeismic,
        Fact<Spectrum[]> Spectra, Fact<(string Name, double Percent)[]> CaseDamping, Fact<string[]> VerticalCases, Fact<(string Name, double Speed)[]> Wind,
        Fact<(string Method, DeltaLoad[] Loads)> PDelta, Fact<string[]> Staged, Fact<double> MergeMm, Fact<(string Name, bool SemiRigid)[]> Diaphragms,
        Fact<(double SizeM, (string Wall, string Option)[] Walls)> Mesh, Fact<Bars[]> Bars);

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
        void Factor(string name, string model, Role role, int[] which, string? other = null)
        {
            Check($"{name}, {model} model", value =>
            {
                if (uls != (model == "ULS")) return new(null, "", $"Check this with the {model} model open.");
                double want = Num(value);
                var otherItem = other == null ? null : Item($"{other}, {model} model");
                double alternative = otherItem?.Status == ProjectSetup.Closed ? Num(otherItem.Value) : double.NaN;
                bool Has(Member m, double v) => which.All(i => Near(m.Factors![i], v));
                return Each(Concrete(role).Select(m => (m.Name, m.Factors == null || m.Concrete == null ? "not readable" : string.Join(" / ", which.Select(i => Show(m.Factors[i])).Distinct()),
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
        const string statics = "Static patterns only; spectrum scale factors are not compared. ";
        Found Static(Found x) => x with { Note = x.Ok == null ? x.Note : statics + x.Note };
        Check("Importance factor I", value => Static(Patterns(p => (p.I, Near(Num(p.I), Num(value))))));
        Check("Response reduction factor R", value => Static(Patterns(p => (p.R, Near(Num(p.R), Num(value))))));
        ByHand("Period formula", "Confirm by hand.");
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
        Check("Basic wind speed", value => Each(f.Wind.Value.Select(w => (w.Name, Show(w.Speed) + " m/s", (bool?)Near(w.Speed, Num(value), .05))).ToArray(),
            "No automatic IS 875:2015 wind pattern. Loads typed or written as user loads do not hold a wind speed."));
        Check("P-Delta", value => new(value switch { "Based on loads" => "Iterative Based on Loads", "Based on mass" => "Non-iterative Based on Mass", _ => "None" } == f.PDelta.Value.Method, f.PDelta.Value.Method));
        ByHand("Temperature change", "Not read from the model.");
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
        ByHand("Wall cover, to face of bar", "Check in the pier design overwrites.");
        foreach (string model in new[] { "ULS", "SLS" }) Factor("Column bending", model, Role.Column, [4, 5]);
        foreach (string model in new[] { "ULS", "SLS" }) Factor("Wall in-plane", model, Role.Wall, [0, 1], "Retaining wall");
        foreach (string model in new[] { "ULS", "SLS" }) Factor("Beam bending", model, Role.Beam, [4, 5]);
        foreach (string model in new[] { "ULS", "SLS" }) Factor("Slab in-plane", model, Role.Slab, [0, 1, 2]);
        foreach (string model in new[] { "ULS", "SLS" }) Factor("Slab bending", model, Role.Slab, [3, 4, 5]);
        foreach (string model in new[] { "ULS", "SLS" }) ByHand($"Retaining wall, {model} model", "ETABS does not mark which walls are retaining walls.");

        ByHand("Earth pressure in ULS combinations", "Combinations are not compared yet.");
        ByHand("Fire tender factor in ULS combinations", "Combinations are not compared yet.");
        Factor("Beam torsion", "ULS", Role.Beam, [3]);
        Check("Loads in P-Delta", _ =>
        {
            var (method, loads) = f.PDelta.Value;
            if (method != "Iterative Based on Loads") return new(null, method, "Only P-Delta based on loads has a load list.");
            string text = string.Join(" + ", loads.Select(l => $"{Show(l.Factor)} {l.Pattern}"));
            string[] wrong = [.. loads.Where(l => l.Lateral && l.Factor != 0).Select(l => $"{l.Pattern} is a wind or earthquake load"), .. loads.Any(l => l.SelfWeight && l.Factor > 0) ? [] : new[] { "no pattern with self-weight" }];
            return new(wrong.Length == 0, text, string.Join("; ", wrong));
        });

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
        var missed = ProjectSetup.Definitions.Where(d => "DEF".Contains(d.Ref[0]) && !used.Contains(d.Ref)).Select(d => d.Description).ToArray();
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
        Dictionary<string, string>[] Table(string key)
        {
            ModelWriteGuard.Require(isEmpty.TryGetValue(key, out bool none), $"ETABS does not offer the table '{key}'.");
            if (none) return [];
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
            int n = 0; string[] names = [];
            Ok(model.FrameObj.GetNameList(ref n, ref names), "List frames");
            foreach (string id in n > 0 ? names : [])
            {
                eFrameDesignOrientation kind = default; string label = "", storey = "", section = "", auto = "", material = "";
                Ok(model.FrameObj.GetDesignOrientation(id, ref kind), "Read direction of frame " + id);
                if (kind is not (eFrameDesignOrientation.Column or eFrameDesignOrientation.Beam)) continue;
                Ok(model.FrameObj.GetLabelFromName(id, ref label, ref storey), "Read storey of frame " + id);
                Ok(model.FrameObj.GetSection(id, ref section, ref auto), "Read section of frame " + id);
                if (section is "" or "None") continue;
                string own = frames.GetValueOrDefault(id, "None");
                if (own == "None" && model.PropFrame.GetMaterial(section, ref material) != 0) material = "";
                var (concrete, grade) = Material(own == "None" ? material : own);
                list.Add(new($"{label} {storey}", kind == eFrameDesignOrientation.Column ? Role.Column : Role.Beam, storey, section, concrete, grade, factors.GetValueOrDefault(("Frame object", id))));
            }
            n = 0; names = [];
            Ok(model.AreaObj.GetNameList(ref n, ref names), "List shells");
            foreach (string id in n > 0 ? names : [])
            {
                eAreaDesignOrientation kind = default; string label = "", storey = "", section = "", material = "", notes = "", guid = "";
                Ok(model.AreaObj.GetDesignOrientation(id, ref kind), "Read direction of shell " + id);
                if (kind is not (eAreaDesignOrientation.Wall or eAreaDesignOrientation.Floor)) continue;
                Ok(model.AreaObj.GetLabelFromName(id, ref label, ref storey), "Read storey of shell " + id);
                Ok(model.AreaObj.GetProperty(id, ref section), "Read section of shell " + id);
                if (section is "" or "None") continue; // an opening
                string own = shells.GetValueOrDefault(id, "None");
                eShellType shell = default; double t = 0; int colour = 0; eWallPropType wall = default; eSlabType slab = default; eDeckType deck = default;
                if (own == "None" && (kind == eAreaDesignOrientation.Wall ? model.PropArea.GetWall(section, ref wall, ref shell, ref material, ref t, ref colour, ref notes, ref guid) != 0 :
                    model.PropArea.GetSlab(section, ref slab, ref shell, ref material, ref t, ref colour, ref notes, ref guid) != 0 &&
                    model.PropArea.GetDeck(section, ref deck, ref shell, ref material, ref t, ref colour, ref notes, ref guid) != 0)) material = "";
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
                .Select(n => known.TryGetValue(n, out var r) ? new Spectrum(n, Get(r, "Zone"), Get(r, "SoilType"), Num(Get(r, "DampRatio")) * 100) : new Spectrum(n, "", "", double.NaN)).ToArray();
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
            var table = Table("P-Delta Option Definition"); ModelWriteGuard.Require(table.Length > 0 && Get(table[0], "AutoMethod") != "", "The P-Delta setting could not be read.");
            var patterns = Patterns().ToDictionary(p => p.Name);
            return (Get(table[0], "AutoMethod"), table.Where(r => Get(r, "LoadPattern") != "").Select(r =>
            {
                var p = patterns[Get(r, "LoadPattern")];
                return new DeltaLoad(p.Name, Num(Get(r, "ScaleFactor")), p.Type is eLoadPatternType.Quake or eLoadPatternType.Wind or eLoadPatternType.QuakeDrift, p.Self > 0);
            }).ToArray());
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
        ModelWriteGuard.Require(GravityUnits.From(model.GetPresentUnits()) == units, "ETABS units changed while reading.");
        return new(storeys, members, seismic, other, spectra, damping, vertical, wind, delta, staged, merge, diaphragms, mesh, bars);
    }
}
