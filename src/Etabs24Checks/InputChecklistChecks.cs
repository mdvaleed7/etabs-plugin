using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;
using Check = CSiNET8PluginExample1.InputChecklist;
using Setup = CSiNET8PluginExample1.ProjectSetup;

/// <summary>Input checklist: every rule offline with one fault at a time, and the window on a scratch model (--checklist-live).</summary>
internal static partial class AssignmentLiveChecks
{
    private static readonly Dictionary<string, string> Agreed = new()
    {
        ["Minimum concrete grade"] = "M30", ["Maximum concrete grade"] = "M40",
        ["Building height used for the period"] = "7", ["Seismic zone"] = "III", ["Soil type"] = "II (medium)", ["Importance factor I"] = "1.2", ["Response reduction factor R"] = "5",
        ["Period formula"] = "0.075 h^0.75", ["Period used, X"] = "0.8", ["Period used, Y"] = "0.6", ["Damping"] = "5", ["Vertical earthquake applied"] = "Yes", ["Basic wind speed"] = "39",
        ["P-Delta"] = "Based on loads", ["Temperature change"] = "25", ["Staged construction analysed"] = "Yes",
        ["Merge tolerance"] = "1", ["Floor diaphragms"] = "Semi-rigid", ["Wall auto-mesh size"] = "1", ["Steel for main bars"] = "Fe 500D", ["Steel for shear bars"] = "Fe 415",
        ["Beam cover, to centre of bar"] = "60", ["Column cover"] = "40", ["Wall cover, to face of bar"] = "30",
        ["Slab bending, ULS model"] = "0.3", ["Slab bending, SLS model"] = "0.5", ["Retaining wall, ULS model"] = "0.65", ["Retaining wall, SLS model"] = "0.8",
        ["Earth pressure in ULS combinations"] = "1.0", ["Fire tender factor in ULS combinations"] = "1.5", ["Beam torsion, ULS model"] = "0.1", ["Loads in P-Delta"] = "Gravity with self-weight",
        ["Gravity deflection limit"] = "120", ["Terrace movement limit in earthquake: height divided by"] = "250", ["Terrace movement limit in wind: height divided by"] = "500"
    };
    /// <summary>Items ETABS cannot confirm, whatever the model holds.</summary>
    private static readonly string[] ByHand = ["Period formula", "Temperature change", "Wall cover, to face of bar", "Retaining wall, ULS model", "Retaining wall, SLS model",
        "Earth pressure in ULS combinations", "Fire tender factor in ULS combinations"];

    private static Setup AgreedSetup(params Setup.Floor[] floors) => new()
    {
        Items = Setup.New().Items.Select(i =>
        {
            var d = Setup.Definitions.Single(x => x.Ref == i.Ref); string value = Agreed.GetValueOrDefault(d.Description, i.Value);
            return value == "" ? i : i with { Value = value, Status = Setup.Closed };
        }).ToArray(), Floors = floors
    };
    private static Setup Change(Setup s, string item, Func<Setup.Item, Setup.Item> edit)
    {
        string id = Setup.Definitions.Single(d => d.Description == item).Ref;
        return new() { Items = s.Items.Select(i => i.Ref == id ? edit(i) : i).ToArray(), Floors = s.Floors };
    }

    /// <summary>Called by --apply-ui-offline.</summary>
    internal static void ChecklistOffline(Action<bool, string> must)
    {
        static Check.Fact<T> Fact<T>(T value) => new(value);
        double[] frame = [1, 1, 1, .1, .7, .7, 1, 1], beam = [1, 1, 1, .1, .35, .35, 1, 1], wall = [.7, .7, 1, 1, 1, 1, 1, 1, 1, 1], slab = [.25, .25, .25, .3, .3, .3, 1, 1, 1, 1];
        Check.Member[] members = [new("C1", Check.Role.Column, "S1", "COL", true, 40, frame), new("B1", Check.Role.Beam, "S1", "BM", true, 30, beam),
            new("W1", Check.Role.Wall, "S1", "WL", true, 40, wall), new("F1", Check.Role.Slab, "S1", "SL", true, 30, slab), new("ST", Check.Role.Beam, "S1", "ISMB", false, double.NaN, null)];
        Check.Seismic eqx = new("EQX", "0.16", "II", "1.2", "5", "User Defined", "0.8", true, false, "S2", "Base"), eqy = eqx with { Name = "EQY", Period = "0.6", X = false, Y = true };
        Check.DeltaLoad dead = new("Dead", 1.2, false, true), live = new("Live", .5, false, false);
        Check.Bars column = new("COL", Check.Role.Column, true, 500, 415, [40]), beamBars = new("BM", Check.Role.Beam, true, 500, 415, [60, 60]);
        var good = new Check.Facts(Fact((0d, new Check.Storey[] { new("S2", 3, 7), new("S1", 4, 4) })), Fact(members), Fact<Check.Seismic[]>([eqx, eqy]), Fact<string[]>([]),
            Fact<Check.Spectrum[]>([new("RS", "III", "II", 5)]), Fact<(string, double)[]>([("SPEC", 5)]), Fact<string[]>(["SPEC"]), Fact<(string, double)[]>([("WX", 39)]),
            Fact(("Iterative Based on Loads", new[] { dead, live })), Fact<string[]>(["SEQ"]), Fact(1d), Fact<(string, bool)[]>([("D1", true)]),
            Fact<(double, (string, string)[])>((1, [("W1", "Auto Rectangular")])), Fact<Check.Bars[]>([column, beamBars]));
        Setup.Floor s1 = new("S1", 4, "", "M40", "M40", "M30", true), s2 = new("s2", 3, "", "None", "None", "None", true);
        var setup = AgreedSetup(s2, s1);
        Check.Row Of(Setup s, Check.Facts f, string item, bool uls = true) => Check.Compare(s, f, uls).Single(r => r.Item == item);

        var all = Check.Compare(setup, good, true);
        foreach (var d in Setup.Definitions.Where(d => "DEF".Contains(d.Ref[0]) || d.Description.Contains("concrete grade")))
        {
            var row = all.Single(r => r.Ref == d.Ref);
            string want = ByHand.Contains(d.Description) || d.Description.EndsWith("SLS model") ? Check.NotChecked : Check.Pass;
            must(row.Result == want, $"checklist, matching model: {d.Description} = {row.Result} {row.Note}");
        }
        must(all.Where(r => r.Ref == "Floor").Select(r => r.Result).SequenceEqual([Check.Pass, Check.Pass]), "checklist: matching floors pass");

        // One fault each. The named item must fail.
        void Fails(string item, Check.Facts f, string why) { var row = Of(setup, f, item); must(row.Result == Check.Fail, $"checklist fault, {why}: {row.Result} {row.Note}"); }
        Check.Facts M(int i, Func<Check.Member, Check.Member> edit) => good with { Members = Fact(members.Select((m, k) => k == i ? edit(m) : m).ToArray()) };
        double[] With(double[] v, int i, double x) { var c = (double[])v.Clone(); c[i] = x; return c; }
        Check.Facts Q(Check.Seismic p) => good with { Seismic = Fact<Check.Seismic[]>([eqx, p]) };
        Fails("Minimum concrete grade", M(1, m => m with { GradeMPa = 25 }), "M25 beam");
        Fails("Maximum concrete grade", M(0, m => m with { GradeMPa = 45 }), "M45 column");
        Fails("Building height used for the period", Q(eqy with { Top = "S1" }), "pattern stops at a lower storey");
        Fails("Seismic zone", Q(eqy with { Z = "0.24" }), "zone IV in one pattern");
        Fails("Seismic zone", good with { Spectra = Fact<Check.Spectrum[]>([new("RS", "IV", "II", 5)]) }, "zone IV in the spectrum");
        Fails("Soil type", Q(eqy with { Soil = "III" }), "soft soil in one pattern");
        Fails("Importance factor I", Q(eqy with { I = "1" }), "I = 1");
        Fails("Response reduction factor R", Q(eqy with { R = "3" }), "R = 3");
        Fails("Period used, X", good with { Seismic = Fact<Check.Seismic[]>([eqx with { Period = "0.9" }, eqy]) }, "X period");
        Fails("Period used, Y", Q(eqy with { Period = "0.8" }), "Y period");
        Fails("Damping", good with { CaseDamping = Fact<(string, double)[]>([("SPEC", 2)]) }, "2 % in the case");
        Fails("Damping", good with { Spectra = Fact<Check.Spectrum[]>([new("RS", "III", "II", 2)]) }, "2 % in the function");
        Fails("Basic wind speed", good with { Wind = Fact<(string, double)[]>([("WX", 39), ("WY", 44)]) }, "44 m/s in Y");
        Fails("P-Delta", good with { PDelta = Fact(("None", Array.Empty<Check.DeltaLoad>())) }, "P-Delta off");
        Fails("Loads in P-Delta", good with { PDelta = Fact(("Iterative Based on Loads", new[] { live })) }, "no self-weight");
        Fails("Loads in P-Delta", good with { PDelta = Fact(("Iterative Based on Loads", new[] { dead, new("EQX", 1, true, false) })) }, "earthquake load in P-Delta");
        Fails("Staged construction analysed", good with { Staged = Fact<string[]>([]) }, "no staged case");
        Fails("Merge tolerance", good with { MergeMm = Fact(10d) }, "10 mm");
        Fails("Floor diaphragms", good with { Diaphragms = Fact<(string, bool)[]>([("D1", true), ("D2", false)]) }, "one rigid diaphragm");
        Fails("Floor diaphragms", good with { Diaphragms = Fact<(string, bool)[]>([]) }, "floors without a diaphragm");
        Fails("Wall auto-mesh size", good with { Mesh = Fact<(double, (string, string)[])>((1.25, [("W1", "Auto Rectangular")])) }, "1.25 m");
        Fails("Steel for main bars", good with { Bars = Fact<Check.Bars[]>([column with { MainMPa = 415 }, beamBars]) }, "Fe 415 column bars");
        Fails("Steel for shear bars", good with { Bars = Fact<Check.Bars[]>([column, beamBars with { ShearMPa = 500 }]) }, "Fe 500 stirrups");
        Fails("Beam cover, to centre of bar", good with { Bars = Fact<Check.Bars[]>([column, beamBars with { CoverMm = [60, 50] }]) }, "bottom cover");
        Fails("Column cover", good with { Bars = Fact<Check.Bars[]>([column with { CoverMm = [50] }, beamBars]) }, "column cover");
        foreach (var (item, i, k) in new[] { ("Column bending", 0, 4), ("Column bending", 0, 5), ("Wall in-plane", 2, 0), ("Wall in-plane", 2, 1), ("Beam bending", 1, 5), ("Beam torsion", 1, 3), ("Slab in-plane", 3, 2), ("Slab bending", 3, 5) })
            Fails($"{item}, ULS model", M(i, m => m with { Factors = With(m.Factors!, k, 1) }), $"{item} factor {k} left at 1");

        // Nothing unread or undecided may pass.
        void Open(string item, Setup s, Check.Facts f, string why, bool uls = true) { var row = Of(s, f, item, uls); must(row.Result == Check.NotChecked && row.Note != "", $"checklist not checked, {why}: {row.Result} {row.Note}"); }
        Open("Seismic zone", Change(setup, "Seismic zone", i => i with { Status = Setup.Open }), good, "open item although the model agrees");
        Open("Seismic zone", Change(setup, "Seismic zone", i => i with { Status = Setup.Open }), Q(eqy with { Z = "0.24" }), "open item that differs");
        Open("Seismic zone", Change(setup, "Seismic zone", i => i with { Status = Setup.Open, Value = "" }), good, "empty item");
        Open("P-Delta", Change(setup, "P-Delta", i => i with { Status = Setup.NotNeeded, Note = "Low rise" }), good, "not needed");
        Open("Loads in P-Delta", Change(setup, "Loads in P-Delta", i => i with { Value = Setup.Other, Note = "Site rule" }), good, "'Other' decision");
        Open("Merge tolerance", setup, good with { MergeMm = new("ETABS refused", false) }, "failed read");
        Open("Seismic zone", setup, good with { OtherSeismic = Fact<string[]>(["EQZ"]) }, "a pattern of another kind");
        Open("Seismic zone", setup, good with { Seismic = Fact<Check.Seismic[]>([]), Spectra = Fact<Check.Spectrum[]>([]) }, "no seismic pattern");
        Open("Period used, X", setup, good with { Seismic = Fact<Check.Seismic[]>([eqx with { PeriodType = "Program Calculated" }, eqy]) }, "period left to the program");
        Open("Damping", setup, good with { CaseDamping = Fact<(string, double)[]>([("SPEC", double.NaN)]) }, "damping not constant");
        Open("Vertical earthquake applied", setup, good with { VerticalCases = Fact<string[]>([]) }, "no vertical spectrum");
        Open("Basic wind speed", setup, good with { Wind = Fact<(string, double)[]>([]) }, "user wind loads");
        Open("Wall auto-mesh size", setup, good with { Mesh = Fact<(double, (string, string)[])>((1, [("W1", "Default")])) }, "wall without rectangular meshing");
        Open("Column cover", setup, good with { Bars = Fact<Check.Bars[]>([column with { Read = false, CoverMm = [] }]) }, "bars not readable");
        Open("Column bending, ULS model", setup, M(0, m => m with { Factors = null }), "factors not readable");
        Open("Minimum concrete grade", setup, M(0, m => m with { Concrete = null, GradeMPa = double.NaN }), "material not readable");
        Open("Column bending, ULS model", setup, good, "ULS factors on the SLS model", uls: false);
        Open("Wall in-plane, ULS model", setup, M(2, m => m with { Factors = [.65, .65, 1, 1, 1, 1, 1, 1, 1, 1] }), "wall with the retaining wall factor");

        string Floor(Setup s, Check.Facts f, string name) => Check.Compare(s, f, true).Single(r => r.Ref == "Floor" && r.Item == name).Result;
        must(Floor(AgreedSetup(s2, s1 with { HeightM = 4.2 }), good, "S1") == Check.Fail, "checklist: storey height differs");
        must(Floor(AgreedSetup(s2, s1 with { WallGrade = "M50" }), good, "S1") == Check.Fail, "checklist: wall grade differs");
        must(Floor(AgreedSetup(s2, s1 with { ColumnGrade = "None" }), good, "S1") == Check.Fail, "checklist: column where none is agreed");
        must(Floor(AgreedSetup(s2, s1 with { Confirmed = false }), good, "S1") == Check.NotChecked, "checklist: unconfirmed floor is not checked");
        must(Floor(AgreedSetup(s1), good, "S2") == Check.Fail, "checklist: extra storey in the model");
        must(Floor(AgreedSetup(s2, s1, s1 with { Name = "S9" }), good, "S9") == Check.Fail, "checklist: storey missing from the model");
        must(Check.Compare(AgreedSetup(), good, true).Single(r => r.Ref == "Floors").Result == Check.NotChecked, "checklist: no floors entered");

        using var form = new InputChecklistForm(null!);
        _ = form.Handle; foreach (var c in Tree(form)) _ = c.Handle;
        Press(form, "Check model");
        must(Status(form).Contains("ULS or SLS") && !Named<Button>(form, "Export…").Enabled, "checklist window: asks which model this is");
        Named<ComboBox>(form, "This model is").SelectedItem = "ULS"; Press(form, "Check model");
        must(Status(form).Contains("project setup"), "checklist window: needs a setup file");
    }

    internal static int RunChecklist(string folder, int? pid = null)
    {
        using var answers = new DialogAnswers();
        return Session(folder, pid, [("input checklist", Checklist)]);
    }

    private static void Checklist(cSapModel m, string folder, string name)
    {
        Ok(m.InitializeNewModel(eUnits.kN_m_C), "InitializeNewModel");
        Ok(m.File.NewGridOnly(2, 3, 4, 2, 2, L, L), "Two storeys");
        foreach (var (mat, fc) in new[] { ("QA_M40", 40e3), ("QA_M30", 30e3) })
        {
            Ok(m.PropMaterial.SetMaterial(mat, eMatType.Concrete), "Concrete");
            Ok(m.PropMaterial.SetOConcrete_1(mat, fc, false, 0, 2, 4, .002, .0035, -.1, 0, 0), "Concrete strength");
        }
        foreach (var (mat, fy) in new[] { ("QA_500", 5e5), ("QA_415", 4.15e5) })
        {
            Ok(m.PropMaterial.SetMaterial(mat, eMatType.Rebar), "Bars");
            Ok(m.PropMaterial.SetORebar_1(mat, fy, fy * 1.1, fy, fy * 1.1, 2, 1, .01, .09, -.1, false), "Bar strength");
        }
        Ok(m.PropFrame.SetRectangle("QA_COL", "QA_M40", .6, .6), "Column"); Ok(m.PropFrame.SetRectangle("QA_BM", "QA_M30", .5, .3), "Beam");
        Ok(m.PropFrame.SetRebarColumn("QA_COL", "QA_500", "QA_415", 1, 1, .04, 0, 3, 3, "20", "10", .15, 3, 3, true), "Column bars");
        Ok(m.PropFrame.SetRebarBeam("QA_BM", "QA_500", "QA_415", .06, .06, 0, 0, 0, 0), "Beam bars");
        Ok(m.PropArea.SetWall("QA_WL", eWallPropType.Specified, eShellType.ShellThin, "QA_M40", .2), "Wall");
        Ok(m.PropArea.SetSlab("QA_SL", eSlabType.Slab, eShellType.ShellThin, "QA_M30", .15), "Slab");
        string column = "", beam = "", wall = "", slab = "";
        Ok(m.FrameObj.AddByCoord(0, 0, 0, 0, 0, 4, ref column, "QA_COL"), "Column object");
        Ok(m.FrameObj.AddByCoord(0, 0, 4, L, 0, 4, ref beam, "QA_BM"), "Beam object");
        double[] wx = [0, L, L, 0], wy = [L, L, L, L], wz = [0, 0, 4, 4], sy = [0, 0, L, L], sz = [4, 4, 4, 4];
        Ok(m.AreaObj.AddByCoord(4, ref wx, ref wy, ref wz, ref wall, "QA_WL"), "Wall object");
        Ok(m.AreaObj.AddByCoord(4, ref wx, ref sy, ref sz, ref slab, "QA_SL"), "Slab object");
        // Column factor split between section and object: 0.7 = 0.875 x 0.8.
        double[] cs = [1, 1, 1, 1, .875, .875, 1, 1], co = [1, 1, 1, 1, .8, .8, 1, 1], bo = [1, 1, 1, .1, .35, .35, 1, 1], wo = [.7, .7, 1, 1, 1, 1, 1, 1, 1, 1], so = [.25, .25, .25, .3, .3, .3, 1, 1, 1, 1];
        Ok(m.PropFrame.SetModifiers("QA_COL", ref cs), "Column section factors"); Ok(m.FrameObj.SetModifiers(column, ref co), "Column factors");
        Ok(m.FrameObj.SetModifiers(beam, ref bo), "Beam factors"); Ok(m.AreaObj.SetModifiers(wall, ref wo), "Wall factors"); Ok(m.AreaObj.SetModifiers(slab, ref so), "Slab factors");
        Ok(m.Diaphragm.SetDiaphragm("QA_D", true), "Semi-rigid diaphragm"); Ok(m.AreaObj.SetDiaphragm(slab, "QA_D"), "Slab diaphragm");
        foreach (var (p, type) in new[] { ("QA_EX", eLoadPatternType.Quake), ("QA_EY", eLoadPatternType.Quake), ("QA_WX", eLoadPatternType.Wind) }) Ok(m.LoadPatterns.Add(p, type, 0, true), "Pattern " + p);

        // Tables take text by field name; values are typed here.
        void Table(string key, params Dictionary<string, string>[] rows)
        {
            int version = 0, n = 0; string[] all = [], labels = [], notes = [], units = []; bool[] can = [];
            Ok(m.DatabaseTables.GetAllFieldsInTable(key, ref version, ref n, ref all, ref labels, ref notes, ref units, ref can), "Fields of " + key);
            string[] fields = all.Where(f => rows.Any(r => r.ContainsKey(f))).ToArray();
            Expect(rows.SelectMany(r => r.Keys).All(fields.Contains), "ETABS knows the fields of " + key);
            EccentricityWriteForm.Import(m, key, new(version, fields, [], [], []), rows.Select(r => fields.Select(f => r.GetValueOrDefault(f, "")).ToArray()).ToArray());
        }
        Dictionary<string, string> Earthquake(string pattern, bool x, string z = "0.16") => new()
        {
            ["Name"] = pattern, ["IsAuto"] = "No", ["XDir"] = x ? "Yes" : "No", ["XDirPlusE"] = "No", ["XDirMinusE"] = "No", ["YDir"] = x ? "No" : "Yes", ["YDirPlusE"] = "No", ["YDirMinusE"] = "No",
            ["EccRatio"] = "0.05", ["TopStory"] = "Story2", ["BotStory"] = "Base", ["PeriodType"] = "User Defined", ["UserT"] = x ? "0.8" : "0.6", ["Z"] = z, ["SiteType"] = "II", ["I"] = "1.2", ["R"] = "5"
        };
        static Dictionary<string, string> Spectrum(string damping) => new() { ["Name"] = "QA_RS", ["Zone"] = "III", ["I"] = "1.2", ["SoilType"] = "II", ["R"] = "5", ["DampRatio"] = damping };
        Table(Auto, Earthquake("QA_EX", true), Earthquake("QA_EY", false));
        Table("Functions - Response Spectrum - IS1893 2016", Spectrum("0.05"));
        foreach (var (c, dir) in new[] { ("QA_SX", "U1"), ("QA_SZ", "U3") })
        {
            string[] d = [dir], fn = ["QA_RS"], axes = ["Global"]; double[] sf = [9.81], ang = [0];
            Ok(m.LoadCases.ResponseSpectrum.SetCase(c), "Spectrum case"); Ok(m.LoadCases.ResponseSpectrum.SetLoads(c, 1, ref d, ref fn, ref sf, ref axes, ref ang), "Spectrum load");
        }
        Table("Load Pattern Definitions - Auto Wind - Indian IS 875 2015", new Dictionary<string, string> { ["Name"] = "QA_WX", ["IsAuto"] = "No", ["Exposure"] = "Diaphragms", ["TopStory"] = "Story2", ["BotStory"] = "Base",
            ["Parapet"] = "No", ["CPWindward"] = "0.8", ["CPLeeward"] = "0.5", ["WindSpeed"] = "39", ["Terrain"] = "2", ["Importance"] = "1.00", ["RiskCoeff"] = "1", ["Topography"] = "1", ["Set"] = "1", ["WidthType"] = "Auto", ["Angle"] = "0" });
        Table("P-Delta Option Definition", new() { ["AutoMethod"] = "Iterative Based on Loads", ["RelConTol"] = "0.0001", ["LoadPattern"] = "Dead", ["ScaleFactor"] = "1.2" }, new() { ["LoadPattern"] = "Live", ["ScaleFactor"] = "0.5" });
        Table("Analysis Options - Automatic Rectangular Mesh Options for Walls", new Dictionary<string, string> { ["MaxMeshSize"] = "1" });
        Table("Area Assignments - Wall Auto Mesh Options", new Dictionary<string, string> { ["UniqueName"] = wall, ["MeshOption"] = "Auto Rectangular", ["Restraints"] = "Yes" });
        Ok(m.LoadCases.StaticNonlinearStaged.SetCase("QA_SEQ"), "Staged case");
        Ok(m.SetMergeTol(.001), "Merge tolerance");

        string file = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_checklist.EDB"); SaveNew(m, file);
        AgreedSetup(new("Story2", 3, "", "None", "None", "None", true), new("Story1", 4, "", "M40", "M40", "M30", true)).Save(Setup.PathFor(file));
        string before = Setup.Hash(file);

        Dictionary<string, (string Model, string Result, string Note)> Run(string kind = "ULS")
        {
            using var form = Shown(new InputChecklistForm(m));
            Named<ComboBox>(form, "This model is").SelectedItem = kind; Press(form, "Check model");
            Expect(Status(form).StartsWith(kind + " model:"), Status(form));
            return GridOf(form, "grid").Rows.Cast<DataGridViewRow>().ToDictionary(r => $"{r.Cells["Item"].Value}", r => ($"{r.Cells["In the model"].Value}", $"{r.Cells["Result"].Value}", $"{r.Cells["Note"].Value}"));
        }
        foreach (var units in new[] { eUnits.kN_m_C, eUnits.N_mm_C, eUnits.kip_ft_F })
        {
            Ok(m.SetPresentUnits(units), "Units");
            var rows = Run();
            var wrong = Setup.Definitions.Where(d => "DEF".Contains(d.Ref[0]) || d.Description.Contains("concrete grade")).Select(d => d.Description).Concat(["Story1", "Story2"])
                .Where(i => rows[i].Result != (ByHand.Contains(i) || i.EndsWith("SLS model") ? Check.NotChecked : Check.Pass)).ToArray();
            foreach (string i in wrong) Console.WriteLine($"   {i}: {rows[i]}");
            Expect(wrong.Length == 0, $"matching model shown in {units}: every readable item passes, the rest are NOT CHECKED");
            Expect(m.GetPresentUnits() == units, "units unchanged");
        }
        Ok(m.SetPresentUnits(eUnits.kN_m_C), "Units");
        Expect(Run("SLS")["Column bending, SLS model"].Result == Check.Fail, "ULS factors fail when the model is said to be the SLS one");
        int picked = 0; int[] kinds = []; string[] picks = [];
        Ok(m.FrameObj.SetSelected(beam, true), "Select the beam"); _ = Run();
        Ok(m.SelectObj.GetSelected(ref picked, ref kinds, ref picks), "Selection");
        Expect(picked == 1 && picks[0] == beam && !m.GetModelIsLocked() && Setup.Hash(file) == before, "selection, lock and model file unchanged");

        // Faults made in ETABS itself.
        co = [1, 1, 1, 1, .8, 1, 1, 1];
        Ok(m.FrameObj.SetModifiers(column, ref co), "Fault: column I33"); Ok(m.AreaObj.SetMaterialOverwrite(slab, "QA_M40"), "Fault: slab concrete");
        Ok(m.PropFrame.SetRebarBeam("QA_BM", "QA_415", "QA_415", .06, .05, 0, 0, 0, 0), "Fault: beam bars"); bool semi = true;
        _ = m.Diaphragm.SetDiaphragm("QA_D", false); // changes an existing diaphragm but returns 1, so read it back
        Ok(m.Diaphragm.GetDiaphragm("QA_D", ref semi), "Read diaphragm"); Expect(!semi, "Fault: rigid diaphragm");
       
        Ok(m.SetMergeTol(.01), "Fault: merge tolerance");
        Table(Auto, Earthquake("QA_EX", true), Earthquake("QA_EY", false, "0.24"));
        Table("Functions - Response Spectrum - IS1893 2016", Spectrum("0.02"));
        Table("P-Delta Option Definition", new Dictionary<string, string> { ["AutoMethod"] = "Non-iterative Based on Mass" });
        Ok(m.Story.SetHeight("Story2", 3.5), "Fault: storey height");
        var faults = Run();
        foreach (string i in new[] { "Column bending, ULS model", "Story1", "Steel for main bars", "Beam cover, to centre of bar", "Floor diaphragms", "Merge tolerance", "Damping", "Seismic zone", "P-Delta", "Story2", "Building height used for the period" })
            Expect(faults[i].Result == Check.Fail, $"fault found, {i}: {faults[i].Model}. {faults[i].Note}");
        foreach (string i in new[] { "Beam bending, ULS model", "Column cover", "Soil type", "Basic wind speed", "Wall auto-mesh size" })
            Expect(faults[i].Result == Check.Pass, "untouched item still passes: " + i);
    }
}
