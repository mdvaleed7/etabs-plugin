using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;
using Check = CSiNET8PluginExample1.InputChecklist;
using Mode = CSiNET8PluginExample1.SeismicReviewEngine.Mode;
using Out = CSiNET8PluginExample1.OutputChecklist;
using Setup = CSiNET8PluginExample1.ProjectSetup;
using Tall = CSiNET8PluginExample1.TallComplianceChecklist;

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
            Fact<Out.Drift[]>([new("S3", .001), new("S2", .004), new("S1", .002)]), Fact<Out.Drift[]>([new("S3", .001), new("S2", .003), new("S1", .002)]), Fact<string[]>(["S3", "S2", "S1"]), Fact(new Out.Loading(90, 900, [dead, live], [])),
            Fact<Out.Floor[]>([new("S3 T1", [[10, 10, 10, 10]]), new("S3 T2", [[8, 8, 8, 8]])]), Fact<Out.Floor[]>([new("S3 T1", [[10, 10, 10, 10]])]), Fact<Out.Drift[]>([new("S3", .001), new("S2", .002), new("S1", .001)]), Fact<Out.Drift[]>([new("S3", .001), new("S2", .001), new("S1", .001)]), Fact(10000d));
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
        // Every floor and every tower.
        const string every = "Twist at every floor, spectrum X", total = "Load in the gravity combination";
        Out.Facts F(params Out.Floor[] floors) => good with { FloorsX = Fact(floors) };
        Is(Check.Pass, every, good, "no twist on two towers");
        Is(Check.Fail, every, F(new("S3 T1", [[10, 10, 10, 10]]), new("S1 T2", [[24, 24, 10, 10]])), "a lower floor of the second tower twists", says: "S1 T2");
        Is(Check.NotChecked, every, F(new("S3 T1", [[10, 10, 10, 10]]), new("S1 T2", null)), "a floor that could not be measured", says: "S1 T2");
        Is(Check.Pass, every, F(new("S3 T1", [[10, 10, 10, 10]]), new("B2", [[.001, .004, .004, .001]])), "a held basement does not move");
        Is(Check.NotChecked, every, F(new Out.Floor("B2", [[0, 0, 0, 0]])), "nothing moves");
        Is(Check.NotChecked, twist, good with { SpecX = Fact(At([16, 16, 10, 10]) with { Diaphragms = 2 }) }, "corners of two towers are not one floor", says: "2 separate floors");

        // IS 16700:2023, limits typed from 5.4.1, 5.5.1, 5.5.2 and Table 4.
        const string ratio = "Twisting period / shorter sideways period", longest = "Longest sideways period", least = "Least base shear X, spectrum", sway = "Storey drift, wind X";
        Setup High(string h, string z = "III") => Change(Zone(z), "Building height used for the period", i => i with { Value = h });
        foreach (string item in new[] { ratio, longest, least, sway }) foreach (bool uls in new[] { true, false }) Is(Check.NotChecked, item, good, "a 7 m building", uls);
        Is(Check.Pass, ratio, good, "1.5 / 1.7", s: High("60")); // 0.882
        Is(Check.Fail, ratio, good with { Modes = Fact(Modes((2, .7, 0, 0), (1.7, 0, .7, 0), (1.54, 0, 0, .7))) }, "1.54 / 1.7 = 0.906", s: High("60"));
        Is(Check.Pass, longest, good with { Modes = Fact(Modes((8, .7, 0, 0), (7, 0, .7, 0), (5, 0, 0, .7))) }, "8 s", false, High("60"));
        Is(Check.Fail, longest, good with { Modes = Fact(Modes((8.1, .7, 0, 0), (7, 0, .7, 0), (5, 0, 0, .7))) }, "8.1 s", false, High("60"));
        foreach (var (z, h, percent) in new[] { ("II", "100", .7), ("III", "120", 1.1), ("IV", "160", 1.425), ("V", "200", 1.75), ("II", "240", .5), ("III", "140", 1.0125) })
        {
            Is(Check.Pass, least, good with { ShearX = Fact(new Out.Shear(1, 100.1 * percent, 9.81)) }, $"zone {z}, {h} m, {percent} %", s: High(h, z));
            Is(Check.Fail, least, good with { ShearX = Fact(new Out.Shear(1, 99 * percent, 9.81)) }, $"zone {z}, {h} m, under {percent} %", s: High(h, z));
        }
        Is(Check.Pass, sway, good, "1 / 500", false, High("60"));
        Is(Check.Pass, sway, good with { WindDriftX = Fact<Out.Drift[]>([new("S3", .001), new("S2", .0025), new("S1", .001)]) }, "one storey at 1 / 400", false, High("60"), "Only S2");
        Is(Check.Fail, sway, good with { WindDriftX = Fact<Out.Drift[]>([new("S3", .001), new("S2", .0026), new("S1", .001)]) }, "one storey over 1 / 400", false, High("60"));
        Is(Check.Fail, sway, good with { WindDriftX = Fact<Out.Drift[]>([new("S3", .001), new("S2", .0021), new("S1", .0021)]) }, "two storeys over 1 / 500", false, High("60"));
        Is(Check.NotChecked, sway, good with { WindDriftX = Fact<Out.Drift[]>([new("S1", .001)]) }, "storeys without drift", false, High("60"));

        Setup Range(string a, string b) => Change(Change(setup, "Lowest expected gravity load on the floors", i => i with { Value = a, Status = Setup.Closed }), "Highest expected gravity load on the floors", i => i with { Value = b, Status = Setup.Closed });
        Is(Check.NotChecked, total, good, "no agreed range"); Is(Check.Pass, total, good, "900 / 90 = 10 kN/m²", s: Range("10", "14")); Is(Check.Fail, total, good, "10 kN/m² under 10.1", s: Range("10.1", "14")); Is(Check.Fail, total, good, "10 kN/m² over 9.9", s: Range("8", "9.9"));
        must(Out.Compare(setup, good, true).Single(r => r.Item.StartsWith("Load Dead")).Model == "600 kN = 6.67 kN/m²", "output checklist: load per square metre");

        Check.Fact<T> None<T>() => new("Choose the case.", false);
        var empty = new Out.Facts(None<Out.Deflection>(), None<Mode[]>(), None<Out.Terrace>(), None<Out.Terrace>(), None<Out.Terrace>(), None<Out.Terrace>(), None<Out.Shear>(), None<Out.Shear>(), None<Out.Stiffness[]>(), None<Out.Stiffness[]>(),
            None<Out.Drift[]>(), None<Out.Drift[]>(), None<string[]>(), None<Out.Loading>(), None<Out.Floor[]>(), None<Out.Floor[]>(), None<Out.Drift[]>(), None<Out.Drift[]>(), None<double>());
        foreach (bool uls in new[] { true, false }) must(Out.Compare(setup, empty, uls).All(r => r.Result == Check.NotChecked && r.Note != ""), "output checklist: nothing read, nothing passes");
        must(Out.Compare(AgreedSetup(), good, true).Length == Out.Compare(AgreedSetup(), good, false).Length, "output checklist: same rows for both models");

        // Setup files saved before the output limits existed.
        string folder = Directory.CreateTempSubdirectory("older-").FullName;
        try
        {
            string file = Path.Combine(folder, "a.setup.json"); setup.Save(file);
            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!; var items = json["Items"]!.AsArray();
            void Older(Func<string, bool> gone, string what)
            {
                foreach (var g in items.Where(i => gone($"{i!["Ref"]}")).ToArray()) items.Remove(g);
                File.WriteAllText(file, json.ToJsonString());
                var old = Setup.Load(file).Setup;
                must(old.Items.Select(i => i.Ref).SequenceEqual(Setup.Definitions.Select(d => d.Ref)) && old.Items.Where(i => gone(i.Ref)).All(i => i.Status == Setup.Open) && old.Items.Where(i => !gone(i.Ref)).SequenceEqual(setup.Items.Where(i => !gone(i.Ref))),
                    $"project setup: a file {what} opens, keeps its items and gets the later ones as open items");
            }
            Older(r => r[0] == 'K', "without the IS 16700 answers"); Older(r => r[0] is 'H' or 'J' || r is "G4" or "G5", "with only the first three output limits"); Older(r => r[0] is 'G' or 'H' or 'J', "from before the output limits");
            items.Remove(items.Single(i => $"{i!["Ref"]}" == "D2")); File.WriteAllText(file, json.ToJsonString()); string refused = "";
            try { Setup.Load(file); } catch (Exception ex) { refused = ex.Message; }
            must(refused.Contains("expected list"), "project setup: a file without an earlier item is refused: " + refused);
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
        return Session(folder, pid, [("output checklist", OutputLive), ("two towers", Towers)]);
    }

    /// <summary>Two towers of 20 storeys, the second with walls along one edge only: every floor of each, the time it takes, and the exported file.</summary>
    private static void Towers(cSapModel m, string folder, string name)
    {
        const int storeys = 20, bays = 3; const double b = 6, side = bays * b, gap = 40;
        Start(m, storeys); Ok(m.PropMaterial.SetWeightAndMass("QA_C", 1, 25), "Unit weight");
        foreach (string d in new[] { "T1", "T2" }) Ok(m.Diaphragm.SetDiaphragm(d, true), "Semi-rigid diaphragm");
        for (int t = 0; t < 2; t++) for (int k = 0; k < storeys; k++)
        {
            double z = Hc * (k + 1), x0 = t * gap;
            for (int i = 0; i <= bays; i++) for (int j = 0; j <= bays; j++) { string id = "", p = "", q = ""; Ok(m.FrameObj.AddByCoord(x0 + i * b, j * b, z - Hc, x0 + i * b, j * b, z, ref id, "QA_COL"), "Column"); if (k == 0) { Ok(m.FrameObj.GetPoints(id, ref p, ref q), "Joints"); Fix(m, p); } }
            for (int i = 0; i < bays; i++) for (int j = 0; j < bays; j++)
            {
                double xa = x0 + i * b, ya = j * b; double[] xs = [xa, xa + b, xa + b, xa], ys = [ya, ya, ya + b, ya + b], zs = [z, z, z, z]; string slab = "";
                Ok(m.AreaObj.AddByCoord(4, ref xs, ref ys, ref zs, ref slab, "QA_SL"), "Slab"); Ok(m.AreaObj.SetDiaphragm(slab, t == 0 ? "T1" : "T2"), "Slab diaphragm");
            }
            for (int i = 0; t == 1 && i < bays; i++) { double[] xs = [x0 + i * b, x0 + i * b + b, x0 + i * b + b, x0 + i * b], ys = [0, 0, 0, 0], zs = [z - Hc, z - Hc, z, z]; string wall = ""; Ok(m.AreaObj.AddByCoord(4, ref xs, ref ys, ref zs, ref wall, "QA_WL"), "Wall"); }
        }
        foreach (var (c, u) in new[] { ("SPECX", "U1"), ("SPECY", "U2") })
        {
            string[] d = [u], fn = ["UnifRS"], axes = ["Global"]; double[] sf = [1], ang = [0];
            Ok(m.LoadCases.ResponseSpectrum.SetCase(c), "Spectrum case"); Ok(m.LoadCases.ResponseSpectrum.SetLoads(c, 1, ref d, ref fn, ref sf, ref axes, ref ang), "Spectrum load");
        }
        var deadCase = eCNameType.LoadCase; Ok(m.RespCombo.Add("101", 0), "Combination"); Ok(m.RespCombo.SetCaseList("101", ref deadCase, "Dead", 1), "Combination part");
        string file = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_towers.EDB"); SaveNew(m, file); Close(TallSetup(), ("Building height used for the period", "80")).Save(Setup.PathFor(file));
        Solve(m, file);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var form = Shown(new OutputChecklistForm(m)); Named<ComboBox>(form, "This model is").SelectedItem = "ULS"; Press(form, "Check model"); clock.Stop();
        Expect(Status(form).StartsWith("ULS model:"), $"two towers of {storeys} storeys read in {clock.Elapsed.TotalSeconds:0.0} s: {Status(form)}");
        var rows = GridOf(form, "grid").Rows.Cast<DataGridViewRow>().ToDictionary(q => $"{q.Cells["Item"].Value}", q => (Model: $"{q.Cells["In the model"].Value}", Result: $"{q.Cells["Result"].Value}", Note: $"{q.Cells["Note"].Value}"));
        Expect(rows["Twist at terrace, spectrum X"].Note.Contains("2 separate floors"), "terrace: " + rows["Twist at terrace, spectrum X"].Note);
        var twist = rows["Twist at every floor, spectrum X"]; Expect(twist.Result == Check.Fail && twist.Model.EndsWith("T2") && twist.Note.Contains("floors") && !twist.Note.Contains("T1"), $"every floor along X: {twist}");
        var other = rows["Twist at every floor, spectrum Y"]; Expect(other.Result == Check.Pass, $"every floor along Y, both towers symmetric: {other}");
        var r = Out.Read(m, new("", "Modal", "SPECX", "SPECY", "", "", "", "", "Story20"));
        Expect(r.FloorsX.Value.Length == 2 * storeys && r.FloorsX.Value.All(p => p.Steps != null), "all 40 floors measured");
        double weight = 2 * storeys * side * side * .15 * 25 + 2 * 16 * .36 * Hc * (storeys - .5) * 25 + side * .2 * Hc * (storeys - .5) * 25;
        Compare("weight of both towers above the base (kN)", r.WeightKN.Value, weight, weight);

        Compliance(m, file, weight + 25 * Hc / 2 * (2 * 16 * .36 + side * .2));

        // What Export writes, and the save window closed without a choice.
        var any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var table = (System.Data.DataTable)typeof(ChecklistForm).GetField("result", any)!.GetValue(form)!; var basis = (System.Data.DataTable)typeof(ChecklistForm).GetField("basis", any)!.GetValue(form)!;
        using var stream = new MemoryStream(); typeof(ScheduleExport).GetMethod("WriteExcel", any)!.Invoke(null, [stream, table, basis, null]);
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(stream.ToArray())); string all = string.Concat(zip.Entries.Where(e => e.Name.EndsWith(".xml")).Select(e => { using var text = new StreamReader(e.Open()); return text.ReadToEnd(); }));
        Expect(table.Rows.Count == rows.Count && rows.Keys.All(k => all.Contains(System.Security.SecurityElement.Escape(k))) && all.Contains("SHA-256"), $"exported workbook holds all {rows.Count} rows and the basis");
        int files = Directory.GetFiles(folder).Length; Press(form, "Export…"); Expect(Directory.GetFiles(folder).Length == files && Named<Button>(form, "Export…").Enabled, "save window cancelled: nothing written, the result stays");
    }

    /// <summary>The IS 16700 window on the two towers. The load at the foot is the whole weight and the shear there is the base shear.</summary>
    private static void Compliance(cSapModel m, string file, double weight)
    {
        Out.Cases pick = new("101", "Modal", "SPECX", "SPECY", "", "", "", "", "Story20"); string before = Setup.Hash(file);
        double Base(string c, bool x) { int n = 0; string[] lc = [], st = []; double[] sn = [], fx = [], fy = [], fz = [], mx = [], my = [], mz = []; double a = 0, b = 0, d = 0; Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Output"); Ok(m.Results.Setup.SetCaseSelectedForOutput(c), "Output"); Ok(m.Results.BaseReact(ref n, ref lc, ref st, ref sn, ref fx, ref fy, ref fz, ref mx, ref my, ref mz, ref a, ref b, ref d), "Base"); return Math.Abs(x ? fx[0] : fy[0]); }
        double vx = Base("SPECX", true), vy = Base("SPECY", false);
        string[] table = ["Modal"]; Ok(m.DatabaseTables.SetLoadCasesSelectedForDisplay(ref table), "Table cases"); // after the base shears: choosing output cases changes this list too
        foreach (var units in new[] { eUnits.kN_m_C, eUnits.kip_ft_F })
        {
            Ok(m.SetPresentUnits(units), "Units"); var cuts = Tall.Read(m, pick).Value; var foot = cuts.Single(c => c.Storey == "Story1");
            Expect(cuts.Length == 20, $"storey forces of {cuts.Length} storeys"); Compare("load at the foot, combination 101 (kN)", foot.GravityKN, weight, weight); Compare("spectrum shear at the foot X (kN)", foot.ShearX, vx, vx); Compare("spectrum shear at the foot Y (kN)", foot.ShearY, vy, vy);
        }
        int shown = 0; string[] cases = []; Ok(m.DatabaseTables.GetLoadCasesSelectedForDisplay(ref shown, ref cases), "Table cases"); Expect(shown == 1 && cases[0] == "Modal", "table cases put back: " + string.Join(", ", cases));
        Ok(m.SetPresentUnits(eUnits.kN_m_C), "Units");
        var clock = System.Diagnostics.Stopwatch.StartNew(); using var form = Shown(new TallComplianceForm(m)); Named<ComboBox>(form, "This model is").SelectedItem = "ULS"; Press(form, "Check model"); clock.Stop();
        Expect(Status(form).StartsWith("ULS model:"), $"IS 16700 window, {clock.Elapsed.TotalSeconds:0.0} s: {Status(form)}");
        var rows = GridOf(form, "grid").Rows.Cast<DataGridViewRow>().Select(q => (Ref: $"{q.Cells["Ref"].Value}", Item: $"{q.Cells["Item"].Value}", Model: $"{q.Cells["In the model"].Value}", Result: $"{q.Cells["Result"].Value}", Note: $"{q.Cells["Note"].Value}")).ToArray();
        void Is(string want, string clause, string item, string says = "") { var q = rows.Single(x => x.Ref == clause && x.Item == item); Expect(q.Result == want && $"{q.Model} {q.Note}".Contains(says), $"{want}: {clause} {item} = {q.Result} {q.Model} {q.Note}"); }
        Is(Check.Pass, "5.1.1", "Height for the structural system", "225"); Is(Check.Pass, "5.1.2", "Height / width", "4"); Is(Check.Fail, "7.2", "Stiffness factors, ULS model"); Is(Check.Pass, "8.5.1", "Wall thickness"); Is(Check.NotNeeded, "7.3.13", "Construction sequence"); Is(Check.NotChecked, "5.3 a", "Storey stiffness / storey above, X", "Choose");
        // The coefficient of the worst storey, worked out again from drift, load and shear.
        var r = Out.Read(m, pick); var c2 = Tall.Read(m, pick).Value; double theta = c2.Max(c => c.GravityKN * r.DriftX.Value.Single(d => d.Storey == c.Storey).Ratio / c.ShearX); var row = rows.Single(q => q.Item == "Drift stability coefficient, X");
        Expect(row.Model.StartsWith((theta / 5).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)), $"stability coefficient {theta / 5:0.0000}: {row}"); Expect(m.GetModelIsLocked() && Setup.Hash(file) == before, "results and model file unchanged");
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

        // One floor per storey here, so the top one repeats the terrace; weight above the base by hand; wind drift = movement / height.
        Expect(r.FloorsX.Value.Select(p => p.Place).SequenceEqual(["Story2 " + Dia, "Story1 " + Dia]) && r.FloorsX.Value[0].Steps!.Single().SequenceEqual(r.SpecX.Value.Steps.Single()), "floors found: " + string.Join(", ", r.FloorsX.Value.Select(p => p.Place)));
        Compare("weight above the base (kN)", r.WeightKN.Value, self - 4 * .36 * Hc / 2 * 25, self);
        double sway = Corners("WX", true, 1).Max() / Hc;
        Expect(Math.Abs(r.WindDriftX.Value.Single(s => s.Storey == "Story1").Ratio / sway - 1) < 1e-3, $"wind drift Story1 X: {sway:0.000000}");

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
