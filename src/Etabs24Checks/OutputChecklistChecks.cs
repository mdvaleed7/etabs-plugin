using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;
using Check = CSiNET8PluginExample1.InputChecklist;
using Mode = CSiNET8PluginExample1.SeismicReviewEngine.Mode;
using Out = CSiNET8PluginExample1.OutputChecklist;
using Setup = CSiNET8PluginExample1.ProjectSetup;

/// <summary>
/// Output checklist: every rule offline at and beyond its limit, and the window on a solved scratch model (--output-live).
/// Limits are typed here from IS 1893 (Part 1):2016 with Amendment 2, not read from the plugin.
/// </summary>
internal static partial class AssignmentLiveChecks
{
    private static Mode[] Modes(params (double T, double X, double Y, double R)[] v)
    {
        double x = 0, y = 0, r = 0;
        return v.Select((m, i) => new Mode(i + 1, m.T, m.X, m.Y, m.R, x += m.X, y += m.Y) { SumR = r += m.R }).ToArray();
    }

    /// <summary>Called by --apply-ui-offline.</summary>
    internal static void OutputOffline(Action<bool, string> must)
    {
        static Check.Fact<T> Fact<T>(T value) => new(value);
        static Out.Terrace At(params double[][] steps) => new("corners", steps);
        var setup = AgreedSetup(); // zone III, height 7 m, limits 120 mm, H/250 = 28 mm, H/500 = 14 mm
        Setup Zone(string z) => Change(setup, "Seismic zone", i => i with { Value = z });
        var level = Fact(At([10, 10, 10, 10]));
        Out.Load dead = new("Dead", "self-weight", 1, 600), live = new("Live", "live", 1, 300);
        var good = new Out.Facts(Fact(new Out.Deflection(100, "S1")), Fact(Modes((2, .7, 0, 0), (1.7, 0, .7, 0), (1.5, 0, 0, .7), (.5, .25, 0, 0), (.4, 0, .25, 0))), level, level, level, level,
            Fact(new Out.Shear(100, 100, 9.81)), Fact(new Out.Shear(100, 120, 9.81)), Fact<Out.Stiffness[]>([new("S3", [100]), new("S2", [100]), new("S1", [150])]), Fact<Out.Stiffness[]>([new("S3", [100]), new("S2", [110]), new("S1", [150])]),
            Fact<Out.Drift[]>([new("S3", .001), new("S2", .004), new("S1", .002)]), Fact<Out.Drift[]>([new("S3", .001), new("S2", .003), new("S1", .002)]), Fact<string[]>(["S3", "S2", "S1"]), Fact(new Out.Loading(90, 900, [dead, live], [])));
        void Is(string want, string item, Out.Facts f, string why, bool uls = true, Setup? s = null, string says = "")
        {
            var row = Out.Compare(s ?? setup, f, uls).Single(r => r.Item == item);
            must(row.Result == want && $"{row.Model} {row.Note}".Contains(says) && (want != Check.NotChecked || row.Note != ""), $"output checklist, {why}: {item} = {row.Result} {row.Model} {row.Note}");
        }
        const string gravity = "Largest vertical deflection, gravity combination", twist = "Twist at terrace, spectrum X", twistY = "Twist at terrace, spectrum Y", complete = "Gravity combination is complete and unfactored",
            separate = "Difference between the two sideways periods", shear = "Base shear X, spectrum against static", soft = "Soft storey X, static earthquake", drift = "Storey drift, spectrum X", below = "Drift at and below soft storeys, spectrum X";

        // The matching model: every item with a limit passes in the model it belongs to.
        foreach (string item in new[] { "First three translational modes, X", "First three translational modes, Y", "Mass in all modes, X", "Mass in all modes, Y", "Terrace movement, spectrum X", "Terrace movement, spectrum Y",
            twist, twistY, shear, "Base shear Y, spectrum against static", soft, "Soft storey Y, static earthquake", drift, "Storey drift, spectrum Y", complete })
        {
            Is(Check.Pass, item, good, "at or within the limit");
            if (item != complete) Is(Check.NotChecked, item, good, "ULS item in the SLS model", uls: false, says: "ULS model");
        }
        foreach (string item in new[] { gravity, "Terrace movement, wind X", "Terrace movement, wind Y" })
        {
            Is(Check.Pass, item, good, "within the agreed limit", uls: false);
            Is(Check.NotChecked, item, good, "SLS item in the ULS model", says: "SLS model");
        }

        Is(Check.Fail, gravity, good with { Deflection = Fact(new Out.Deflection(120.1, "S2")) }, "deflection over the limit", uls: false, says: "S2");
        Is(Check.NotChecked, gravity, good, "limit still open", uls: false, s: Change(setup, "Gravity deflection limit", i => i with { Status = Setup.Open }), says: "not closed");
        Is(Check.Fail, "First three translational modes, X", good with { Modes = Fact(Modes((2, .6, 0, 0), (1.7, 0, .7, 0), (1.5, 0, 0, .7), (.2, .049, 0, 0), (.1, 0, .25, 0))) }, "64.9 % in X");
        Is(Check.Fail, "Mass in all modes, Y", good with { Modes = Fact(Modes((2, .7, 0, 0), (1.7, 0, .7, 0), (1.5, .25, 0, .7), (.4, 0, .199, 0))) }, "89.9 % in Y");
        Is(Check.Pass, separate, good, "periods 15 % apart in zone IV", s: Zone("IV"));
        Is(Check.NotChecked, separate, good, "zone III has no such limit", says: "zone III");
        var near = good with { Modes = Fact(Modes((2, .7, 0, 0), (1.85, 0, .7, 0), (1.5, .25, .25, .7))) };
        Is(Check.Fail, separate, near, "periods 7.5 % apart in zone V", s: Zone("V"));
        Is(Check.NotChecked, separate, near, "zone still open", s: Change(setup, "Seismic zone", i => i with { Status = Setup.Open }), says: "not closed");

        Is(Check.Pass, "Terrace movement, spectrum X", good with { SpecX = Fact(At([28, 27, 27, 28])) }, "28 mm is height / 250");
        Is(Check.Fail, "Terrace movement, spectrum X", good with { SpecX = Fact(At([28.1, 27, 27, 28])) }, "28.1 mm");
        Is(Check.Fail, "Terrace movement, wind Y", good with { WindY = Fact(At([1, 1, 1, 1], [-14.1, 14, 14, 14])) }, "14.1 mm in a later step, other way", uls: false);
        Is(Check.NotChecked, "Terrace movement, wind Y", good, "height still open", uls: false, s: Change(setup, "Building height used for the period", i => i with { Status = Setup.Open }), says: "not closed");
        // The office sheet divided the same way round every time and so passed 0.888; it is 1.126.
        Is(Check.Pass, twist, good with { SpecX = Fact(At([8.88, 10, 10, 10])) }, "smaller end first", says: "1.126");
        Is(Check.Pass, twist, good with { SpecX = Fact(At([15, 15, 10, 10])) }, "ratio 1.5");
        Is(Check.Pass, twist, good with { SpecX = Fact(At([10, 30, 30, 10])) }, "ends of one X face are not compared for load along X");
        Is(Check.Fail, twistY, good with { SpecY = Fact(At([10, 30, 30, 10])) }, "the same ends are compared for load along Y", says: "revised layout");
        Is(Check.NotChecked, twist, good with { SpecX = Fact(At([16, 16, 10, 10])) }, "ratio 1.6 with a short twisting period", says: "3D dynamic");
        Is(Check.Fail, twist, good with { SpecX = Fact(At([16, 16, 10, 10])), Modes = Fact(Modes((2, .7, 0, 0), (1.8, 0, 0, .7), (1.7, 0, .7, 0))) }, "ratio 1.6 with a twisting period between the two");
        Is(Check.Fail, twist, good with { SpecX = Fact(At([23.4, 23.4, 10, 10])) }, "ratio 2.34, over 1.4 times the average", says: "revised layout");
        Is(Check.Fail, twist, good with { SpecX = Fact(At([5, 5, -5, -5])) }, "ends move opposite ways");
        Is(Check.NotChecked, twist, good with { SpecX = Fact(At([0, 0, 0, 0])) }, "no movement");
        Is(Check.NotChecked, "Twist at terrace, wind X", good with { WindX = Fact(At([30, 30, 10, 10])) }, "wind twist is shown only", uls: false, says: "3 ");

        Is(Check.Fail, shear, good with { ShearX = Fact(new Out.Shear(100, 80, 9.81)) }, "spectrum at 80 %", says: "12.2625 would match");
        Is(Check.NotChecked, shear, good with { ShearX = Fact(new Out.Shear(0, 80, 9.81)) }, "no static shear");
        var weak = good with { StiffX = Fact<Out.Stiffness[]>([new("S3", [100, 100]), new("S2", [100, 99]), new("S1", [150, 150])]) };
        Is(Check.Fail, soft, weak, "1 % softer in one step", says: "S2");
        Is(Check.NotChecked, soft, good with { StiffX = Fact<Out.Stiffness[]>([new("S3", [100]), new("S2", []), new("S1", [150])]) }, "a storey without stiffness");
        Is(Check.NotChecked, soft, good with { StiffX = Fact<Out.Stiffness[]>([new("S3", [100]), new("S2", [0]), new("S1", [150])]) }, "zero stiffness");
        Is(Check.NotChecked, below, good, "no soft storey", says: "does not apply");
        Is(Check.Fail, below, weak, "0.004 in a soft storey", says: "S2");
        Is(Check.Pass, below, weak with { DriftX = Fact<Out.Drift[]>([new("S3", .004), new("S2", .002), new("S1", .001)]) }, "0.002 there; the storey above keeps 0.004");
        Is(Check.Fail, drift, good with { DriftX = Fact<Out.Drift[]>([new("S3", .001), new("S2", .0041), new("S1", .002)]) }, "0.0041", says: "S2");
        Is(Check.Fail, drift, good with { DriftX = Fact<Out.Drift[]>([new("S3", .001), new("S2", double.NaN), new("S1", .002)]) }, "a value that is not a number");
        Is(Check.NotChecked, drift, good with { DriftX = Fact<Out.Drift[]>([new("S3", .001), new("S1", .002)]) }, "a storey without drift", says: "S2");
        Is(Check.NotChecked, drift, good with { DriftX = Fact<Out.Drift[]>([]) }, "no drift at all");
        Is(Check.Fail, complete, good with { Loading = Fact(new Out.Loading(90, 1050, [dead, live with { Factor = 1.5 }], [])) }, "live load factor 1.5", says: "factor 1.5");
        Is(Check.Fail, complete, good with { Loading = Fact(new Out.Loading(90, 900, [dead, live], ["Wall load"])) }, "a load left out", says: "Wall load");
        Is(Check.Fail, complete, good with { Loading = Fact(new Out.Loading(90, 910, [dead, live], [])) }, "loads that do not add up");
        must(Out.Compare(setup, good, true).Single(r => r.Item.StartsWith("Load Dead")).Model == "600 kN = 6.67 kN/m²", "output checklist: load per square metre");

        Check.Fact<T> None<T>() => new("Choose the case.", false);
        var empty = new Out.Facts(None<Out.Deflection>(), None<Mode[]>(), None<Out.Terrace>(), None<Out.Terrace>(), None<Out.Terrace>(), None<Out.Terrace>(), None<Out.Shear>(), None<Out.Shear>(), None<Out.Stiffness[]>(), None<Out.Stiffness[]>(),
            None<Out.Drift[]>(), None<Out.Drift[]>(), None<string[]>(), None<Out.Loading>());
        foreach (bool uls in new[] { true, false }) must(Out.Compare(setup, empty, uls).All(r => r.Result == Check.NotChecked && r.Note != ""), "output checklist: nothing read, nothing passes");
        must(Out.Compare(AgreedSetup(), good, true).Length == Out.Compare(AgreedSetup(), good, false).Length, "output checklist: same rows for both models");

        // Setup files saved before the output limits existed.
        string folder = Directory.CreateTempSubdirectory("older-").FullName;
        try
        {
            string file = Path.Combine(folder, "a.setup.json"); setup.Save(file);
            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!; var items = json["Items"]!.AsArray();
            foreach (var g in items.Where(i => $"{i!["Ref"]}"[0] == 'G').ToArray()) items.Remove(g);
            File.WriteAllText(file, json.ToJsonString());
            var old = Setup.Load(file).Setup;
            must(old.Items.Length == Setup.Definitions.Length && old.Items.Where(i => i.Ref[0] == 'G').All(i => i.Status == Setup.Open && i.Value == "") && old.Items.Where(i => i.Ref[0] != 'G').SequenceEqual(setup.Items.Where(i => i.Ref[0] != 'G')),
                "project setup: an older file opens, keeps its items and gets the output limits as open items");
        }
        finally { Directory.Delete(folder, true); }

        using var form = new OutputChecklistForm(null!);
        _ = form.Handle; foreach (var c in Tree(form)) _ = c.Handle;
        Press(form, "Check model");
        must(Status(form).Contains("ULS or SLS") && !Named<Button>(form, "Export…").Enabled, "output checklist window: asks which model this is");
    }

    internal static int RunOutput(string folder, int? pid = null)
    {
        using var answers = new DialogAnswers();
        return Session(folder, pid, [("output checklist", OutputLive)]);
    }

    private static void OutputLive(cSapModel m, string folder, string name)
    {
        var (file, floor) = Frame2(m, folder, name);
        // Columns twice as stiff along Y, so the sideways modes are apart; no torsion, so twist is a hand sum.
        double[] f = [1, 1, 1, 1e-3, 1, .5, 1, 1];
        int n = 0; string[] frames = [], areas = [];
        Ok(m.FrameObj.GetNameList(ref n, ref frames), "Columns"); foreach (string c in frames) Ok(m.FrameObj.SetModifiers(c, ref f), "Column factors");
        Ok(m.AreaObj.GetNameList(ref n, ref areas), "Slabs");
        // A cantilever at Story1, away from the building, gives the largest deflection by hand.
        const double tip = 1000, reach = 3.02; // no total falls on a rounding edge
        var beam = Frame(m, 12, Mid, Hc, 12 + reach, Mid, Hc, "QA_BM", false);
        foreach (var (p, type) in new[] { ("QA_SDL", eLoadPatternType.SuperDead), ("QA_LL", eLoadPatternType.Live), ("EQX", eLoadPatternType.Quake), ("EQY", eLoadPatternType.Quake), ("WX", eLoadPatternType.Wind), ("WY", eLoadPatternType.Wind) })
            Ok(m.LoadPatterns.Add(p, type, 0, true), "Pattern " + p);
        foreach (string a in areas) { Ok(m.AreaObj.SetLoadUniform(a, "QA_SDL", -1.01, 6, true, "Global"), "SIDL"); Ok(m.AreaObj.SetLoadUniform(a, "QA_LL", -3, 6, true, "Global"), "Live load"); }
        Load(m, beam.J, "QA_SDL", fz: -tip);
        foreach (string j in floor) { Load(m, j, "EQX", fx: 100); Load(m, j, "EQY", fy: 100); Load(m, j, "WX", fx: 60); Load(m, j, "WY", fy: 60); }
        SetSpectrum(9.81, 9.81);
        void SetSpectrum(double x, double y)
        {
            foreach (var (c, d0, s) in new[] { ("SPECX", "U1", x), ("SPECY", "U2", y) })
            {
                string[] d = [d0], fn = ["QA_RS"], axes = ["Global"]; double[] sf = [s], ang = [0];
                if (s == 9.81 && c == "SPECX")
                {
                    string key = "Functions - Response Spectrum - IS1893 2016"; string[] fields = ["Name", "Zone", "I", "SoilType", "R", "DampRatio"];
                    EccentricityWriteForm.Import(m, key, new(EccentricityWriteForm.ReadTable(m, key).Version, fields, [], [], []), [["QA_RS", "III", "1", "II", "5", "0.05"]]);
                }
                Ok(m.LoadCases.ResponseSpectrum.SetCase(c), "Spectrum case"); Ok(m.LoadCases.ResponseSpectrum.SetLoads(c, 1, ref d, ref fn, ref sf, ref axes, ref ang), "Spectrum load");
            }
        }
        void Combo(string c, double factor) { var t = eCNameType.LoadCase; Ok(m.RespCombo.SetCaseList("101", ref t, c, factor), "Combination part " + c); }
        Ok(m.RespCombo.Add("101", 0), "Combination"); foreach (string c in new[] { "Dead", "QA_SDL", "QA_LL" }) Combo(c, 1);
        var setup = Change(AgreedSetup(), "Building height used for the period", i => i with { Value = "8" });
        setup.Save(Setup.PathFor(file));

        string Refused() { using var form = Shown(new OutputChecklistForm(m)); Named<ComboBox>(form, "This model is").SelectedItem = "ULS"; Press(form, "Check model"); return Status(form); }
        Expect(Refused().Contains("Run the analysis first") && !m.GetModelIsLocked(), "without results: asks for the analysis and does not run it");
        Solve(m, file);
        string before = Setup.Hash(file);
        Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Output"); Ok(m.Results.Setup.SetCaseSelectedForOutput("Dead"), "Output"); Ok(m.Results.Setup.SetComboSelectedForOutput("101"), "Output");

        Out.Cases pick = new("101", "Modal", "SPECX", "SPECY", "EQX", "EQY", "WX", "WY", "Story2");
        var r = Out.Read(m, pick);
        double ei = E * .3 * .125 / 12, gas = G * .15 / 1.2, w = .15 * 25, down = 1000 * (tip * Math.Pow(reach, 3) / (3 * ei) + w * Math.Pow(reach, 4) / (8 * ei) + (tip * reach + w * reach * reach / 2) / gas);
        Compare("cantilever tip (mm)", r.Deflection.Value.Mm, down, down);
        Expect(r.Deflection.Value.Storey.StartsWith("Story1, X 15.0"), "place of the largest deflection: " + r.Deflection.Value.Storey);
        double self = 2 * (36 * .15 + 4 * .36 * Hc) * 25 + w * reach;
        var load = r.Loading.Value;
        Compare("floor area (m²)", load.AreaM2, 72, 72); Compare("combination 101 (kN)", load.ComboKN, self + 72.72 + tip + 216, 2000);
        foreach (var (c, total) in new[] { ("Dead", self), ("QA_SDL", 72.72 + tip), ("QA_LL", 216d) }) Compare($"load {c} (kN)", load.Loads.Single(l => l.Case == c).TotalKN, total, total);
        Compare("static base shear X (kN)", r.ShearX.Value.Static, 200, 200); Compare("static base shear Y (kN)", r.ShearY.Value.Static, 200, 200);
        // A rigid square floor pushed along one edge: movement 1 ± 1 / (1 + kOther / kAlong) about the average.
        double Ratio(Check.Fact<Out.Terrace> t, int a, int b) { var s = t.Value.Steps.Single(); return Math.Max(s[a] / s[b], s[b] / s[a]); }
        double rx = Ratio(r.WindX, 0, 3), ry = Ratio(r.WindY, 0, 1);
        Expect(Math.Abs(rx / 2 - 1) < .1 && Math.Abs(ry / 5 - 1) < .1, $"pushing one edge twists the floor: {rx:0.00} along X (2 for rigid beams), {ry:0.00} along Y (5)");
        double[] Corners(string c, bool x, int storey) => new[] { (0d, 0d), (L, 0), (L, L), (0, L) }.Select(p =>
        {
            string at = m.PointObj.GetNameList(ref n, ref frames) == 0 ? frames.First(q => { double a = 0, b = 0, z = 0; Ok(m.PointObj.GetCoordCartesian(q, ref a, ref b, ref z), "Joint"); return Math.Abs(a - p.Item1) + Math.Abs(b - p.Item2) + Math.Abs(z - storey * Hc) < 1e-6; }) : "";
            Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Output"); Ok(m.Results.Setup.SetCaseSelectedForOutput(c), "Output");
            int k = 0; string[] o = [], e = [], lc = [], st = []; double[] sn = [], u1 = [], u2 = [], u3 = [], r1 = [], r2 = [], r3 = [];
            Ok(m.Results.JointDispl(at, eItemTypeElm.ObjectElm, ref k, ref o, ref e, ref lc, ref st, ref sn, ref u1, ref u2, ref u3, ref r1, ref r2, ref r3), "Movement");
            return (x ? u1 : u2)[0];
        }).ToArray();
        foreach (bool x in new[] { true, false })
        {
            string axis = x ? "X" : "Y";
            var wind = Corners("W" + axis, x, 2); for (int i = 0; i < 4; i++) Expect(Math.Abs((x ? r.WindX : r.WindY).Value.Steps[0][i] - 1000 * wind[i]) < 1e-6, $"wind {axis}, corner {i + 1}: {1000 * wind[i]:0.000} mm");
            // Storey stiffness = storey shear / average movement between floors; drift of the first storey = its movement / height.
            double u1 = Corners("EQ" + axis, x, 1).Average(), u2 = Corners("EQ" + axis, x, 2).Average();
            var k = (x ? r.StiffX : r.StiffY).Value;
            Compare($"stiffness Story1 {axis} (kN/m)", k.Single(s => s.Storey == "Story1").Steps.Single(), 200 / u1, 200 / u1);
            Compare($"stiffness Story2 {axis} (kN/m)", k.Single(s => s.Storey == "Story2").Steps.Single(), 100 / (u2 - u1), 100 / (u2 - u1));
            double first = Corners("SPEC" + axis, x, 1).Max() / Hc;
            Expect(Math.Abs((x ? r.DriftX : r.DriftY).Value.Single(s => s.Storey == "Story1").Ratio / first - 1) < 1e-3, $"spectrum drift Story1 {axis}: {first:0.000000}");
        }

        Dictionary<string, (string Model, string Result, string Note)> Run(string kind)
        {
            using var form = Shown(new OutputChecklistForm(m));
            Named<ComboBox>(form, "This model is").SelectedItem = kind; Press(form, "Check model");
            Expect(Status(form).StartsWith(kind + " model:"), Status(form));
            return GridOf(form, "grid").Rows.Cast<DataGridViewRow>().ToDictionary(q => $"{q.Cells["Item"].Value}", q => ($"{q.Cells["In the model"].Value}", $"{q.Cells["Result"].Value}", $"{q.Cells["Note"].Value}"));
        }
        void Are(Dictionary<string, (string Model, string Result, string Note)> rows, string want, params string[] items)
        {
            foreach (string i in items) Expect(rows[i].Result == want, $"{want}: {i} = {rows[i].Result} {rows[i].Model} {rows[i].Note}");
        }
        const string shearX = "Base shear X, spectrum against static", shearY = "Base shear Y, spectrum against static", complete = "Gravity combination is complete and unfactored", soft = "Soft storey X, static earthquake", below = "Drift at and below soft storeys, spectrum X";
        string[] uls = ["First three translational modes, X", "First three translational modes, Y", "Mass in all modes, X", "Mass in all modes, Y", "Terrace movement, spectrum X", "Terrace movement, spectrum Y", "Twist at terrace, spectrum X", "Twist at terrace, spectrum Y",
            soft, "Soft storey Y, static earthquake", "Storey drift, spectrum X", "Storey drift, spectrum Y", complete];
        Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Output"); Ok(m.Results.Setup.SetCaseSelectedForOutput("Dead"), "Output"); Ok(m.Results.Setup.SetComboSelectedForOutput("101"), "Output");
        Dictionary<string, (string Model, string Result, string Note)>? first1 = null;
        foreach (var units in new[] { eUnits.kN_m_C, eUnits.N_mm_C, eUnits.kip_ft_F })
        {
            Ok(m.SetPresentUnits(units), "Units");
            var rows = Run("ULS"); first1 ??= rows;
            Are(rows, Check.Pass, uls); Are(rows, Check.Fail, shearX, shearY);
            var differ = rows.Where(q => q.Value.Model != first1[q.Key].Model).Select(q => $"{q.Key}: {first1[q.Key].Model} / {q.Value.Model}").ToArray();
            Expect(differ.Length == 0, $"same values with the model shown in {units} {string.Join("; ", differ)}");
            Expect(m.GetPresentUnits() == units, "units unchanged");
        }
        Ok(m.SetPresentUnits(eUnits.kN_m_C), "Units");
        // Height / 500 = 16 mm: the wind movements read above are 21.6 mm along X and 14.8 mm along Y.
        var sls = Run("SLS"); Are(sls, Check.Pass, "Largest vertical deflection, gravity combination", "Terrace movement, wind Y", complete); Are(sls, Check.Fail, "Terrace movement, wind X");
        bool deadOn = false, comboOn = false, other = true;
        Ok(m.Results.Setup.GetCaseSelectedForOutput("Dead", ref deadOn), "Output"); Ok(m.Results.Setup.GetComboSelectedForOutput("101", ref comboOn), "Output"); Ok(m.Results.Setup.GetCaseSelectedForOutput("EQX", ref other), "Output");
        Expect(deadOn && comboOn && !other && m.GetModelIsLocked() && Setup.Hash(file) == before, "output choice, results and model file unchanged");

        // Use the scale factors the checklist gives, weaken the first storey and spoil the combination.
        var sx = r.ShearX.Value; var sy = r.ShearY.Value;
        Ok(m.SetModelIsLocked(false), "Unlock the scratch model");
        SetSpectrum(sx.ScaleFactor * sx.Static / sx.Spectrum, sy.ScaleFactor * sy.Static / sy.Spectrum);
        Combo("QA_LL", 1.5); Ok(m.RespCombo.DeleteCase("101", eCNameType.LoadCase, "QA_SDL"), "Fault: load left out");
        Solve(m, file); var scaled = Run("ULS");
        Are(scaled, Check.Pass, shearX, shearY, soft); Are(scaled, Check.Fail, complete);
        Expect(scaled[complete].Note.Contains("QA_LL has factor 1.5") && scaled[complete].Note.Contains("QA_SDL is left out"), "both faults of the combination are named: " + scaled[complete].Note);

        Ok(m.SetModelIsLocked(false), "Unlock the scratch model");
        double[] thin = [1, 1, 1, 1e-3, .004, .004, 1, 1];
        Ok(m.FrameObj.GetNameList(ref n, ref frames), "Columns");
        foreach (string c in frames)
        {
            string i = "", j = ""; double a = 0, b = 0, z = 0; Ok(m.FrameObj.GetPoints(c, ref i, ref j), "Joints"); Ok(m.PointObj.GetCoordCartesian(i, ref a, ref b, ref z), "Joint");
            if (z < .01) Ok(m.FrameObj.SetModifiers(c, ref thin), "Fault: soft first storey");
        }
        Solve(m, file); var weak = Run("ULS");
        Are(weak, Check.Fail, soft, "Soft storey Y, static earthquake"); Expect(weak[soft].Note.Contains("Story1") && !weak[soft].Note.Contains("Story2"), "the soft storey is named: " + weak[soft].Note);
        Expect(weak[below].Result != Check.NotChecked, $"the tighter drift limit is now checked: {weak[below]}");
    }
}
