using System.Data;
using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;

/// <summary>
/// Live round trip of the load combination and mass source windows: --loads-live &lt;new folder&gt;.
/// One 4 m column carries a different load in every pattern, so each combination has its own base reaction and each
/// mass source its own period. Factors expected here come from IS 456 Table 18 and the 100/30 rule, not the plugin.
/// </summary>
internal static partial class AssignmentLiveChecks
{
    private const double Self = .36 * Hc * 25, DeadTip = 100, Sdl = 40, Live = 50, Wx = 10, Wy = 7, Ex = 20, Ey = 13, Gravity = 9.80665;

    internal static int RunLoads(string folder, int? pid = null)
    {
        using var answers = new DialogAnswers();
        return Session(folder, pid, [("combinations", Combinations), ("mass source", MassSources),
            ("asce combinations", (m, dir, _) => CodeSets(m, dir, CodeCombinations.Asce)), ("en combinations", (m, dir, _) => CodeSets(m, dir, CodeCombinations.Euro)),
            ("asce wind", (m, dir, _) => CodeWinds(m, dir, CodeWindForm.Asce, 0)), ("en wind", (m, dir, _) => CodeWinds(m, dir, CodeWindForm.Euro, 4)), ("detailing", Detailing),
            ("asce roof and earth", (m, dir, _) => RoofAndEarth(m, dir, CodeCombinations.Asce)), ("en roof and earth", (m, dir, _) => RoofAndEarth(m, dir, CodeCombinations.Euro)),
            ("wind pairs", WindPairs), ("bulk reads", BulkReads), ("two diaphragms", (m, dir, _) => WindRefused(m, dir, 2)), ("no diaphragm", (m, dir, _) => WindRefused(m, dir, 0))]);
    }

    private static (string File, string Tip) LoadedColumn(cSapModel m, string folder, string name)
    {
        Start(m);
        Ok(m.PropMaterial.SetWeightAndMass("QA_C", 1, 25), "Unit weight");
        foreach (var (p, kind) in new[] { ("SDL", eLoadPatternType.SuperDead), ("WLX", eLoadPatternType.Wind), ("WLY", eLoadPatternType.Wind),
            ("EQX", eLoadPatternType.Other), ("EQY", eLoadPatternType.Other) })
            Ok(m.LoadPatterns.Add(p, kind, 0, true), "Load pattern " + p);
        string tip = Frame(m, 0, 0, 0, 0, 0, Hc, "QA_COL", false).J;
        Load(m, tip, "Dead", fz: -DeadTip); Load(m, tip, "SDL", fz: -Sdl); Load(m, tip, "Live", fz: -Live);
        Load(m, tip, "WLX", fx: Wx); Load(m, tip, "WLY", fy: Wy); Load(m, tip, "EQX", fx: Ex); Load(m, tip, "EQY", fy: Ey);
        string file = Path.Combine(folder, $"NOT_FOR_CONSTRUCTION_{name}.EDB");
        SaveNew(m, file);
        return (file, tip);
    }

    private readonly record struct Push(double X, double Y, double Z);
    private static Push Mix(double dead, double live, double x = 0, double y = 0) => new(x, y, dead * (Self + DeadTip + Sdl) + live * Live);

    // ---------- load combinations ----------
    private static void Combinations(cSapModel m, string folder, string name)
    {
        string file = LoadedColumn(m, folder, "combinations").File;

        string Apply(string prefix)
        {
            using var form = new LoadStudiesForm(m, 13);
            var grid = (DataGridView)typeof(LoadStudiesForm).GetField("_input", Any)!.GetValue(form)!;
            var roles = new Dictionary<string, string> { ["Dead"] = "Dead", ["SDL"] = "Dead", ["Live"] = "Live", ["WLX"] = "Wind", ["WLY"] = "Wind", ["EQX"] = "Static X", ["EQY"] = "Static Y" };
            foreach (DataGridViewRow r in grid.Rows) r.Cells[1].Value = roles.GetValueOrDefault($"{r.Cells[0].Value}", "Ignore");
            Named<CheckBox>(form, "Envelopes").Checked = true;
            Tree(form).OfType<TextBox>().Single(t => t.Text == "REV_").Text = prefix;
            DialogAnswers.Problems.Clear();
            Press(form, "Calculate");
            var confirm = Named<CheckBox>(form, "Reviewed project code edition, factors and concurrency");
            if (!confirm.Enabled) return "Apply disabled " + string.Join(" | ", DialogAnswers.Problems);
            confirm.Checked = true;
            Press(form, "Apply combinations");
            return string.Join(" | ", DialogAnswers.Problems);
        }
        string said = Apply("QA_");
        Expect(said.StartsWith("Read back 64 combinations"), "window: " + said);
        said = Apply("QA_");
        Expect(said.Contains("Name conflict"), "second Apply with the same names refused: " + said);

        // The older workspace writes its own fixed list to the same model.
        string log = new LoadCombinationCreator(m).CreateAllCombinations(new BuildingConfig());
        foreach (string line in log.Split('\n').Where(l => l.Contains("SKIP") || l.Contains("WARN") || l.Contains("FAIL"))) Console.WriteLine("     classic: " + line.Trim());

        Solve(m, file);
        int nc = 0; string[] combos = [];
        Ok(m.RespCombo.GetNameList(ref nc, ref combos), "Combination names");
        Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Deselect cases");
        foreach (string c in combos) Ok(m.Results.Setup.SetComboSelectedForOutput(c), "Select combination");
        int n = 0; string[] cases = [], types = []; double[] steps = [], fx = [], fy = [], fz = [], mx = [], my = [], mz = []; double gx = 0, gy = 0, gz = 0;
        Ok(m.Results.BaseReact(ref n, ref cases, ref types, ref steps, ref fx, ref fy, ref fz, ref mx, ref my, ref mz, ref gx, ref gy, ref gz), "Base reactions");
        Push[] Of(string combo) => Enumerable.Range(0, n).Where(i => cases[i] == combo).Select(i => new Push(-fx[i], -fy[i], fz[i])).ToArray();

        // Signed lateral sets: each wind alone; earthquake 100% one way with 30% the other.
        var lateral = new List<(double X, double Y)> { (Wx, 0), (-Wx, 0), (0, Wy), (0, -Wy) };
        foreach (int sx in new[] { 1, -1 }) foreach (int sy in new[] { 1, -1 }) { lateral.Add((sx * Ex, sy * .3 * Ey)); lateral.Add((sx * .3 * Ex, sy * Ey)); }
        var uls = lateral.SelectMany(h => new[] { Mix(1.2, 1.2, 1.2 * h.X, 1.2 * h.Y), Mix(1.5, 0, 1.5 * h.X, 1.5 * h.Y), Mix(.9, 0, 1.5 * h.X, 1.5 * h.Y) }).Append(Mix(1.5, 1.5)).ToArray();
        var sls = lateral.SelectMany(h => new[] { Mix(1, 0, h.X, h.Y), Mix(1, 1, h.X, h.Y) }).Append(Mix(1, 1)).ToArray();
        static bool Near(Push a, Push b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z) < .01;
        void Family(string what, Push[] expected, Push[] got) => Expect(got.Length == expected.Length && expected.All(e => got.Count(g => Near(e, g)) == 1),
            $"{what}: {expected.Count(e => got.Any(g => Near(e, g)))} of {expected.Length} expected base reactions found among {got.Length}");
        Family("design combinations", uls, combos.Where(c => c.StartsWith("QA_2")).SelectMany(Of).ToArray());
        Family("service combinations", sls, combos.Where(c => c.StartsWith("QA_1")).SelectMany(Of).ToArray());

        void Envelope(string combo, Push[] members)
        {
            var rows = Of(combo);
            Expect(rows.Length == 2, $"{combo} has a maximum and a minimum");
            foreach (var (axis, pick) in new (string, Func<Push, double>)[] { ("Fx", p => p.X), ("Fy", p => p.Y), ("Fz", p => p.Z) })
            {
                Compare($"{combo} largest {axis} (kN)", rows.Max(pick), members.Max(pick), 100);
                Compare($"{combo} smallest {axis} (kN)", rows.Min(pick), members.Min(pick), 100);
            }
        }
        Envelope("QA_ENV_ULS", uls); Envelope("QA_ENV_SLS", sls);

        // Classic list, IS 456 Table 18, one direction at a time.
        var classic = new Dictionary<string, Push> { ["IS875_G1_ULS"] = Mix(1.5, 1.5), ["IS875_G2_ULS_NoLL"] = Mix(1.5, 0), ["IS456_SLS1_Total"] = Mix(1, 1), ["IS456_SLS2_Perm"] = Mix(1, 0),
            ["IS456_SLS3_EQX"] = Mix(1, .8, .8 * Ex), ["IS456_SLS4_EQY"] = Mix(1, .8, 0, .8 * Ey), ["IS456_SLS5_DL_EQX"] = Mix(1, 0, Ex), ["IS456_SLS6_DL_EQY"] = Mix(1, 0, 0, Ey) };
        foreach (var (letter, tag, hx, hy) in new[] { ("S", "EQ", Ex, Ey), ("W", "WL", Wx, Wy) })
            foreach (var (first, lead, d, l, f) in new[] { (1, "", 1.2, 1.2, 1.2), (5, "09DL", .9, 0, 1.5), (9, "15DL", 1.5, 0, 1.5) })
                for (int k = 0; k < 4; k++)
                {
                    string axis = k < 2 ? "X" : "Y", sign = k % 2 == 0 ? "+" : "-"; double s = k % 2 == 0 ? f : -f;
                    classic[lead == "" ? $"IS875_{letter}{first + k}_{tag}{axis}{sign}" : $"IS875_{letter}{first + k}_{lead}{sign}{tag}{axis}"] = Mix(d, l, k < 2 ? s * hx : 0, k < 2 ? 0 : s * hy);
                }
        var wrong = classic.Where(c => Of(c.Key) is not [var got] || !Near(got, c.Value)).Select(c => c.Key).ToArray();
        Expect(wrong.Length == 0, $"classic list: {classic.Count - wrong.Length} of {classic.Count} base reactions correct {string.Join(", ", wrong)}");
        Envelope("ENV_ULS", classic.Where(c => c.Key.StartsWith("IS875")).Select(c => c.Value).ToArray());
        Envelope("ENV_SLS", classic.Where(c => c.Key.StartsWith("IS456")).Select(c => c.Value).ToArray());

        Expect(Apply("QB_").StartsWith("Apply disabled"), "locked model: Apply stays disabled");
    }

    // The inputs of a window are laid out as label, control.
    private static T After<T>(Control form, string label) where T : Control =>
        Tree(form).OfType<Label>().Where(l => l.Text == label).Select(l => l.Parent!.Controls[l.Parent.Controls.IndexOf(l) + 1]).OfType<T>().Single();

    private static Dictionary<string, (double Fx, double Fy, double Fz, double Mx, double My, double Mz)> Reactions(cSapModel m, string[] cases, bool combos)
    {
        Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Deselect cases");
        foreach (string c in cases) Ok(combos ? m.Results.Setup.SetComboSelectedForOutput(c) : m.Results.Setup.SetCaseSelectedForOutput(c), "Select " + c);
        int n = 0; string[] names = [], types = []; double[] steps = [], fx = [], fy = [], fz = [], mx = [], my = [], mz = []; double gx = 0, gy = 0, gz = 0;
        Ok(m.Results.BaseReact(ref n, ref names, ref types, ref steps, ref fx, ref fy, ref fz, ref mx, ref my, ref mz, ref gx, ref gy, ref gz), "Base reactions");
        return Enumerable.Range(0, n).ToDictionary(i => names[i], i => (fx[i], fy[i], fz[i], mx[i], my[i], mz[i]));
    }

    // ---------- ASCE 7-22 and EN 1990 combinations; the factors here are typed from the codes ----------
    private static void CodeSets(cSapModel m, string folder, string code)
    {
        string file = LoadedColumn(m, folder, code == CodeCombinations.Asce ? "asce_combinations" : "en_combinations").File;
        using (var form = new LoadStudiesForm(m, 13))
        {
            After<ComboBox>(form, "Code").SelectedItem = code;
            var grid = (DataGridView)typeof(LoadStudiesForm).GetField("_input", Any)!.GetValue(form)!;
            var roles = new Dictionary<string, string> { ["Dead"] = "Dead", ["SDL"] = "Dead", ["Live"] = "Live", ["WLX"] = "Wind", ["WLY"] = "Wind", ["EQX"] = "Static X", ["EQY"] = "Static Y" };
            foreach (DataGridViewRow r in grid.Rows) r.Cells[1].Value = roles.GetValueOrDefault($"{r.Cells[0].Value}", "Ignore");
            if (code == CodeCombinations.Asce) { After<NumericUpDown>(form, "SDS (g)").Value = 1; After<NumericUpDown>(form, "Redundancy factor ρ").Value = 1.3m; }
            Tree(form).OfType<TextBox>().Single(t => t.Text == "REV_").Text = "QA_";
            DialogAnswers.Problems.Clear(); Press(form, "Calculate");
            Named<CheckBox>(form, "Reviewed project code edition, factors and concurrency").Checked = true;
            Press(form, "Apply combinations"); Console.WriteLine("     window: " + string.Join(" | ", DialogAnswers.Problems));
        }
        Solve(m, file); int nc = 0; string[] combos = []; Ok(m.RespCombo.GetNameList(ref nc, ref combos), "Combination names");
        var got = Reactions(m, [.. combos.Where(c => c.StartsWith("QA_"))], true).ToDictionary(r => r.Key, r => new Push(-r.Value.Fx, -r.Value.Fy, r.Value.Fz));

        var wind = new (double X, double Y)[] { (Wx, 0), (-Wx, 0), (0, Wy), (0, -Wy) }; var quake = new List<(double X, double Y)>();
        foreach (int sx in new[] { 1, -1 }) foreach (int sy in new[] { 1, -1 }) { quake.Add((sx * Ex, sy * .3 * Ey)); quake.Add((sx * .3 * Ex, sy * Ey)); }
        List<Push> uls, sls;
        IEnumerable<Push> By(IEnumerable<(double X, double Y)> set, params (double Dead, double Live, double Side)[] factors) => set.SelectMany(h => factors.Select(f => Mix(f.Dead, f.Live, f.Side * h.X, f.Side * h.Y)));
        if (code == CodeCombinations.Asce)
        {
            // 2.3.1, 2.3.6, 2.4.1, 2.4.5 with 0.2 SDS = 0.2 and ρ 1.3.
            uls = [Mix(1.4, 0), Mix(1.2, 1.6), .. By(wind, (1.2, 1, 1), (1.2, 0, 1), (.9, 0, 1)), .. By(quake, (1.4, 1, 1.3), (1.4, 0, 1.3), (.7, 0, 1.3))];
            sls = [Mix(1, 0), Mix(1, 1), .. By(wind, (1, 0, .6), (1, .75, .45), (.6, 0, .6)), .. By(quake, (1.14, 0, .91), (1.105, .75, .6825), (.46, 0, .91))];
        }
        else
        {
            // (6.10), 6.4.3.4 and Table A1.4 with ψ 0.7, 0.5, 0.3 for category A or B and 0.6, 0.2 for wind.
            uls = [Mix(1.35, 0), Mix(1.35, 1.5), .. By(wind, (1.35, 1.5, .9), (1.35, 1.05, 1.5), (1.35, 0, 1.5), (1, 0, 1.5)), .. By(quake, (1, .3, 1), (1, 0, 1))];
            sls = [Mix(1, 0), Mix(1, 1), Mix(1, .5), Mix(1, .3), .. By(wind, (1, 1, .6), (1, .7, 1), (1, .3, .2), (1, 0, 1))];
        }
        foreach (var (what, start, want) in new[] { ("strength", "QA_2", uls), ("service", "QA_1", sls) })
        {
            var have = got.Where(g => g.Key.StartsWith(start)).Select(g => g.Value).ToArray(); bool Same(Push a, Push b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z) < .01;
            Expect(have.Length == want.Count && want.All(e => have.Count(g => Same(e, g)) == 1), $"{code} {what}: {want.Count(e => have.Any(g => Same(e, g)))} of {want.Count} expected base reactions among {have.Length}");
        }
    }

    // ---------- the same sets with roof live load, snow, rain and earth pressure; one wind and one earthquake direction ----------
    private static void RoofAndEarth(cSapModel m, string folder, string code)
    {
        const double roof = 8.3, snow = 6.1, rain = 4.7, soil = 3.3; bool us = code == CodeCombinations.Asce;
        var (file, tip) = LoadedColumn(m, folder, us ? "asce_roof_earth" : "en_roof_earth"); var roles = new Dictionary<string, string> { ["Dead"] = "Dead", ["SDL"] = "Dead", ["Live"] = "Live", ["WLX"] = "Wind", ["EQX"] = "Static X" };
        foreach (var (p, kind, role) in new[] { ("LR", eLoadPatternType.Rooflive, CodeCombinations.RoofLive), ("SN", eLoadPatternType.Snow, CodeCombinations.Snow), ("RN", eLoadPatternType.Other, CodeCombinations.Rain), ("SOIL", eLoadPatternType.Other, CodeCombinations.Earth) })
        { Ok(m.LoadPatterns.Add(p, kind, 0, true), "Load pattern " + p); if (us || p != "RN") roles[p] = role; }
        Load(m, tip, "LR", fz: -roof); Load(m, tip, "SN", fz: -snow); Load(m, tip, "RN", fz: -rain); Load(m, tip, "SOIL", fx: soil);
        using (var form = new LoadStudiesForm(m, 13))
        {
            After<ComboBox>(form, "Code").SelectedItem = code; var grid = (DataGridView)typeof(LoadStudiesForm).GetField("_input", Any)!.GetValue(form)!;
            void Roles(Dictionary<string, string> set) { foreach (DataGridViewRow r in grid.Rows) r.Cells[1].Value = set.GetValueOrDefault($"{r.Cells[0].Value}", "Ignore"); }
            if (us) { After<NumericUpDown>(form, "SDS (g)").Value = 1; After<NumericUpDown>(form, "Redundancy factor ρ").Value = 1.3m; }
            Tree(form).OfType<TextBox>().Single(t => t.Text == "REV_").Text = "QA_"; var confirm = Named<CheckBox>(form, "Reviewed project code edition, factors and concurrency");
            if (!us)
            {
                Roles(new(roles) { ["RN"] = CodeCombinations.Rain }); DialogAnswers.Problems.Clear(); Press(form, "Calculate");
                Expect(DialogAnswers.Problems.Any(p => p.Contains("no rain load")) && !confirm.Enabled, "rain refused for EN 1990: " + string.Join(" | ", DialogAnswers.Problems));
            }
            Roles(roles); DialogAnswers.Problems.Clear(); Press(form, "Calculate"); confirm.Checked = true; Press(form, "Apply combinations"); Console.WriteLine("     window: " + string.Join(" | ", DialogAnswers.Problems));
        }
        Solve(m, file); int nc = 0; string[] combos = []; Ok(m.RespCombo.GetNameList(ref nc, ref combos), "Combination names");
        var got = Reactions(m, [.. combos.Where(c => c.StartsWith("QA_"))], true).ToDictionary(r => r.Key, r => new Push(-r.Value.Fx, -r.Value.Fy, r.Value.Fz));

        // D dead, L live, R roof live, S snow, A rain, H earth, W wind, E earthquake.
        Push P(double D, double L = 0, double R = 0, double S = 0, double A = 0, double H = 0, double W = 0, double E = 0) => Mix(D, L, H * soil + W * Wx + E * Ex) with { Z = Mix(D, L).Z + R * roof + S * snow + A * rain };
        var uls = new List<Push>(); var sls = new List<Push>(); int[] both = [1, -1];
        if (us)
        {
            // 2.3.1 and 2.3.6: H at 1.6 where it adds, left out where it resists and is not permanent. 2.4.1 and 2.4.5: 1.0 or left out. SDS 1, ρ 1.3.
            foreach (double h in new[] { 1.6, 0 })
            {
                uls.AddRange([P(1.4, H: h), P(1.2, 1.6, R: .5, H: h), P(1.2, 1.6, S: .3, H: h), P(1.2, 1.6, A: .5, H: h), P(1.2, 1, R: 1.6, H: h), P(1.2, 1, S: 1, H: h), P(1.2, 1, A: 1.6, H: h)]);
                foreach (int w in both) uls.AddRange([P(1.2, R: 1.6, H: h, W: .5 * w), P(1.2, S: 1, H: h, W: .5 * w), P(1.2, A: 1.6, H: h, W: .5 * w), P(1.2, 1, R: .5, H: h, W: w), P(1.2, 1, S: .3, H: h, W: w), P(1.2, 1, A: .5, H: h, W: w), P(1.2, H: h, W: w), P(.9, H: h, W: w), P(1.4, 1, S: .15, H: h, E: 1.3 * w), P(1.4, H: h, E: 1.3 * w), P(.7, H: h, E: 1.3 * w)]);
            }
            foreach (double h in new[] { 1.0, 0 })
            {
                sls.AddRange([P(1, H: h), P(1, 1, H: h), P(1, R: 1, H: h), P(1, S: .7, H: h), P(1, A: 1, H: h), P(1, .75, R: .75, H: h), P(1, .75, S: .525, H: h), P(1, .75, A: .75, H: h)]);
                foreach (int w in both) sls.AddRange([P(1, H: h, W: .6 * w), P(1, .75, R: .75, H: h, W: .45 * w), P(1, .75, S: .525, H: h, W: .45 * w), P(1, .75, A: .75, H: h, W: .45 * w), P(.6, H: h, W: .6 * w), P(1.14, H: h, E: .91 * w), P(1.105, .75, S: .1, H: h, E: .6825 * w), P(.46, H: h, E: .91 * w)]);
            }
        }
        else
        {
            // (6.10), 6.4.3.4 and Table A1.4: live ψ 0.7, 0.5, 0.3; roof 0; snow 0.5, 0.2, 0; wind 0.6, 0.2. Earth pressure as a permanent action.
            uls.AddRange([P(1.35, H: 1.35), P(1, H: 1.35), P(1.35, H: 1)]); sls.AddRange([P(1, H: 1), P(1, .5, H: 1), P(1, .3, H: 1), P(1, .3, S: .2, H: 1)]);
            foreach (int w in new[] { 0, 1, -1 })
            {
                uls.AddRange([P(1.35, 1.5, S: .75, H: 1.35, W: .9 * w), P(1.35, 1.05, R: 1.5, S: .75, H: 1.35, W: .9 * w), P(1.35, 1.05, S: 1.5, H: 1.35, W: .9 * w)]);
                sls.AddRange([P(1, 1, S: .5, H: 1, W: .6 * w), P(1, .7, R: 1, S: .5, H: 1, W: .6 * w), P(1, .7, S: 1, H: 1, W: .6 * w)]);
                if (w == 0) continue;
                uls.AddRange([P(1.35, 1.05, S: .75, H: 1.35, W: 1.5 * w), P(1.35, H: 1.35, W: 1.5 * w), P(1, H: 1, W: 1.5 * w), P(1.35, H: 1, W: 1.5 * w), P(1, H: 1.35, W: 1.5 * w), P(1, .3, H: 1, E: w), P(1, H: 1, E: w)]);
                sls.AddRange([P(1, .7, S: .5, H: 1, W: w), P(1, .3, H: 1, W: .2 * w), P(1, H: 1, W: w)]);
            }
        }
        bool Same(Push a, Push b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z) < .01;
        foreach (var (what, start, want) in new[] { ("strength", "QA_2", uls), ("service", "QA_1", sls) })
        {
            var have = got.Where(g => g.Key.StartsWith(start)).ToArray(); Expect(have.Length == want.Count && want.All(e => have.Count(g => Same(e, g.Value)) == 1), $"{code} {what} with roof and earth loads: {want.Count(e => have.Any(g => Same(e, g.Value)))} of {want.Count} expected base reactions among {have.Length}");
            foreach (var g in have.Where(g => !want.Any(e => Same(e, g.Value))).Take(5)) Console.WriteLine($"     not expected: {g}"); foreach (var e in want.Where(e => !have.Any(g => Same(e, g.Value))).Take(5)) Console.WriteLine($"     missing: {e}");
        }
    }

    // ---------- wall, roof, across and twisting wind joined by the combination window: reactions of every set, wind only counted from the codes ----------
    private static void WindPairs(cSapModel m, string folder, string name)
    {
        string file = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_wind_pairs.EDB"); Build(m, file, 1); file = m.GetModelFilename(true); const string code = CodeWindForm.Asce;
        using (var form = new CodeWindForm(m))
        {
            After<ComboBox>(form, "Code").SelectedItem = code; After<TextBox>(form, "Pattern prefix").Text = "W_"; After<NumericUpDown>(form, "Basic speed V, 3-second gust m/s").Value = 50; After<NumericUpDown>(form, "First frequency X Hz").Value = .8m; After<NumericUpDown>(form, "Y Hz").Value = .7m;
            After<ComboBox>(form, "Plan shape").SelectedItem = CodeWind.Notched; After<NumericUpDown>(form, "Inner corner X m").Value = 6; After<NumericUpDown>(form, "Inner corner Y m").Value = 4; var data = (DataGridView)typeof(CodeWindForm).GetField("_data", Any)!.GetValue(form)!; data.Rows[1].Cells[4].Value = 300.0; Named<CheckBox>(form, "Roof uplift patterns").Checked = true;
            DialogAnswers.Problems.Clear(); Press(form, "Read storeys"); Press(form, "Calculate"); var brief = (DataTable)((DataGridView)typeof(CodeWindForm).GetField("_brief", Any)!.GetValue(form)!).DataSource!; Expect(brief.Rows.Count > 10, $"wind tunnel brief has {brief.Rows.Count} lines"); Press(form, "Apply wind"); Console.WriteLine("     window: " + string.Join(" | ", DialogAnswers.Problems));
        }
        using (var form = new LoadStudiesForm(m, 13))
        {
            After<ComboBox>(form, "Code").SelectedItem = CodeCombinations.Asce; var grid = (DataGridView)typeof(LoadStudiesForm).GetField("_input", Any)!.GetValue(form)!; string Role(string c) => c == "Dead" ? "Dead" : c is "W_C1X" or "W_C2YP" ? "Wind" : c is "W_NX" or "W_KX" or "W_TX" ? CodeCombinations.SideWind : c.StartsWith("W_R") ? CodeCombinations.RoofWind : "Ignore";
            void Go(Func<string, string> role) { foreach (DataGridViewRow r in grid.Rows) r.Cells[1].Value = role($"{r.Cells[0].Value}"); DialogAnswers.Problems.Clear(); Press(form, "Calculate"); }
            Tree(form).OfType<TextBox>().Single(t => t.Text == "REV_").Text = "QA_"; var confirm = Named<CheckBox>(form, "Reviewed project code edition, factors and concurrency");
            Go(c => c == "W_RXP" ? "Wind" : Role(c)); Expect(DialogAnswers.Problems.Any(p => p.Contains("must not change its sign")) && !confirm.Enabled, "roof pattern refused as ordinary wind: " + string.Join(" | ", DialogAnswers.Problems));
            Go(Role); confirm.Checked = true; Press(form, "Apply combinations"); Console.WriteLine("     window: " + string.Join(" | ", DialogAnswers.Problems));
        }
        Solve(m, file); int nc = 0; string[] combos = []; Ok(m.RespCombo.GetNameList(ref nc, ref combos), "Combination names"); var got = Reactions(m, [.. combos.Where(c => c.StartsWith("QA_2"))], true); var one = Reactions(m, ["Dead", "W_C1X", "W_C2YP", "W_NX", "W_KX", "W_TX", "W_RXP", "W_RXN", "W_RYP", "W_RYN"], false);
        // Strength: 1.4 D, 1.2 D (combination 2 without live load), 1.2 D + W and 0.9 D + W for every set of winds.
        var winds = new List<(string, double)[]>(); foreach (int w in new[] { 1, -1 })
        {
            string roof = w > 0 ? "W_RXP" : "W_RXN", lift = w > 0 ? "W_RYP" : "W_RYN"; winds.AddRange([[("W_C1X", w)], [("W_C1X", w), (roof, 1)], [("W_C2YP", w)], [("W_C2YP", w), (lift, .75)]]);
            foreach (string corner in new[] { "W_NX", "W_KX" }) foreach (int a in new[] { 1, -1 }) foreach (int t in new[] { 1, -1 }) { winds.Add([("W_C1X", w), (corner, a), ("W_TX", t)]); winds.Add([("W_C1X", w), (corner, a), ("W_TX", t), (roof, 1)]); }
        }
        double[] Add(double dead, (string Case, double K)[] set) { double[] s = new double[6]; foreach (var (c, k) in set.Append(("Dead", dead))) { var r = one[c]; double[] v = [r.Fx, r.Fy, r.Fz, r.Mx, r.My, r.Mz]; for (int i = 0; i < 6; i++) s[i] += k * v[i]; } return s; }
        var want = new List<double[]> { Add(1.4, []), Add(1.2, []) }; foreach (var w in winds) { want.Add(Add(1.2, w)); want.Add(Add(.9, w)); }
        int found = want.Count(e => got.Values.Count(r => new[] { r.Fx, r.Fy, r.Fz, r.Mx, r.My, r.Mz }.Zip(e).All(q => Math.Abs(q.First - q.Second) < .02 + 1e-6 * Math.Abs(q.Second))) == 1);
        Expect(want.Count == 82 && got.Count == want.Count && found == want.Count, $"wind pairs: {found} of {want.Count} expected strength sets among {got.Count}, all six base reactions"); Expect(one["W_RXP"].Fz < -10 && got.Values.Min(r => r.Fz) < .9 * one["Dead"].Fz - 10, "uplift reduces the smallest base force");
    }

    // ---------- the wind window needs one diaphragm on each floor ----------
    private static void WindRefused(cSapModel m, string folder, int diaphragms)
    {
        Build(m, Path.Combine(folder, $"NOT_FOR_CONSTRUCTION_wind_{diaphragms}_diaphragms.EDB"), diaphragms); int n = 0; string[] before = [], after = []; Ok(m.LoadPatterns.GetNameList(ref n, ref before), "Read patterns");
        foreach (string code in new[] { CodeWindForm.Asce, CodeWindForm.Euro })
        {
            using var form = new CodeWindForm(m); After<ComboBox>(form, "Code").SelectedItem = code; After<NumericUpDown>(form, code == CodeWindForm.Asce ? "Basic speed V, 3-second gust m/s" : "Speed vb, 10-minute mean m/s").Value = 40;
            After<NumericUpDown>(form, "First frequency X Hz").Value = .8m; After<NumericUpDown>(form, "Y Hz").Value = .7m; DialogAnswers.Problems.Clear(); Press(form, "Read storeys"); Press(form, "Calculate"); Press(form, "Apply wind");
            Expect(DialogAnswers.Problems.Any(p => p.Contains($"has {diaphragms} diaphragms. Nothing was written")), $"{code} refuses floors with {diaphragms} diaphragms: " + string.Join(" | ", DialogAnswers.Problems)); if (diaphragms == 2) Expect(((Label)typeof(CodeWindForm).GetField("_status", Any)!.GetValue(form)!).Text.Length > 0 && (double)typeof(CodeWindForm).GetField("_filled", Any)!.GetValue(form)! is > .69 and < .70, "the gap between the two blocks shows as an open plan, 324 of 468 m²");
        }
        Ok(m.LoadPatterns.GetNameList(ref n, ref after), "Read patterns"); Expect(after.SequenceEqual(before), $"no load pattern was added: {string.Join(", ", after)}");
    }

    // ---------- ASCE 7-22 and EN 1991-1-4 wind, written by the window ----------
    private static void CodeWinds(cSapModel m, string folder, string code, double ground)
    {
        string name = code == CodeWindForm.Asce ? "asce_wind" : "en_wind", file = Path.Combine(folder, $"NOT_FOR_CONSTRUCTION_{name}.EDB"); Build(m, file, 1); file = m.GetModelFilename(true);
        double cx = X0 + 1.5 * Bay, cy = Y0 + Bay; const string motion = "_motion";
        // The real 18 x 12 m plan, then the same model typed as a slender 3.2 m square for the across-wind and vortex patterns.
        CodeWind.Result Write(string prefix, double width)
        {
            using var form = new CodeWindForm(m);
            After<ComboBox>(form, "Code").SelectedItem = code; After<NumericUpDown>(form, "Ground level in ETABS m").Value = (decimal)ground; After<TextBox>(form, "Pattern prefix").Text = prefix;
            After<NumericUpDown>(form, code == CodeWindForm.Asce ? "Basic speed V, 3-second gust m/s" : "Speed vb, 10-minute mean m/s").Value = code == CodeWindForm.Asce ? 50 : 28;
            After<NumericUpDown>(form, "First frequency X Hz").Value = .8m; After<NumericUpDown>(form, "Y Hz").Value = .7m;
            if (code == CodeWindForm.Asce) { After<NumericUpDown>(form, "Shear centre to mass centre, wind X m").Value = 1; After<NumericUpDown>(form, "wind Y m").Value = 1.5m; }
            After<NumericUpDown>(form, "Building density kg/m³").Value = 200; Named<CheckBox>(form, "Across-wind estimate").Checked = true; DialogAnswers.Problems.Clear(); Press(form, "Read storeys");
            var storeys = (DataGridView)typeof(CodeWindForm).GetField("_storeys", Any)!.GetValue(form)!; int above = Floors - (int)(ground / H);
            Expect(storeys.Rows.Count == above && storeys.Rows.Cast<DataGridViewRow>().All(r => $"{r.Cells[3].Value}" == "18" && $"{r.Cells[4].Value}" == "12"), $"{code} reads {storeys.Rows.Count} storeys of 18 x 12 m above ground {ground} m");
            Named<CheckBox>(form, "Roof uplift patterns").Checked = width == 0;
            if (width > 0)
            {
                foreach (DataGridViewRow r in storeys.Rows) r.Cells[3].Value = r.Cells[4].Value = width;
                After<NumericUpDown>(form, "Twisting frequency Hz").Value = .9m; var data = (DataGridView)typeof(CodeWindForm).GetField("_data", Any)!.GetValue(form)!; data.Rows[1].Cells[1].Value = .044; data.Rows[1].Cells[2].Value = .04; data.Rows[3].Cells[4].Value = 250.0;
            }
            Press(form, "Calculate"); var result = (CodeWind.Result?)typeof(CodeWindForm).GetField("_result", Any)!.GetValue(form) ?? throw new InvalidOperationException("No wind: " + string.Join(" | ", DialogAnswers.Problems));
            if (width == 0) Expect(result.Patterns.All(p => p.Name[0] is not ('A' or 'V' or 'T')) && ((DataTable)((DataGridView)typeof(CodeWindForm).GetField(motion, Any)!.GetValue(form)!).DataSource!).Select("Check = 'Across-wind force' AND Provided = 'h/b below 3' AND Status = 'NOT CHECKED'").Length == 2, $"{code} gives no across-wind estimate for a squat building, and says why");
            Press(form, "Apply wind"); Console.WriteLine("     window: " + string.Join(" | ", DialogAnswers.Problems)); return result;
        }
        var wide = Write("W50_", 0); var slender = Write("W51_", 3.2); string[] extra = code == CodeWindForm.Asce ? ["AX", "AY", "TX", "TY"] : ["AX", "AY", "VX", "VY", "TX", "TY"];
        Expect(extra.All(a => slender.Patterns.Any(p => p.Name == a)), $"{code} slender building has {string.Join(", ", extra)}: {string.Join(", ", slender.Patterns.Select(p => p.Name))}"); Expect(wide.Patterns.Any(p => p.Loads.Any(l => Math.Abs(l.Mz) > 1)), $"{code} has patterns with torsion");
        var level = wide.X.Rows.ToDictionary(r => r.Storey, r => r.Level + ground); Solve(m, file);
        var written = new[] { ("W50_", wide), ("W51_", slender) }.SelectMany(w => w.Item2.Patterns.Select(p => p with { Name = w.Item1 + p.Name })).ToArray(); string[] roofs = ["W50_RXP", "W50_RXN", "W50_RYP", "W50_RYN"]; var react = Reactions(m, [.. written.Select(p => p.Name), .. roofs], false);
        foreach (var p in written)
        {
            var r = react[p.Name]; double fx = p.Loads.Sum(l => l.Fx), fy = p.Loads.Sum(l => l.Fy), mz = p.Loads.Sum(l => l.Mz), top = Math.Abs(fx) + Math.Abs(fy); if (p.Name[4] is 'A' or 'V') Expect(top > 1, $"{p.Name} is not empty: {top:0.#} kN"); if (p.Name[4] == 'T') Expect(top == 0 && mz > 1, $"{p.Name} is pure torque: {mz:0.#} kNm");
            Compare($"{code} {p.Name} Fx (kN)", -r.Fx, fx, top); Compare($"{code} {p.Name} Fy (kN)", -r.Fy, fy, top);
            Compare($"{code} {p.Name} torsion about origin (kNm)", -r.Mz, mz + fy * cx - fx * cy, top * 10 + Math.Abs(mz));
            Compare($"{code} {p.Name} overturning about X (kNm)", r.Mx, p.Loads.Sum(l => l.Fy * level[l.Storey]), top * 10); Compare($"{code} {p.Name} overturning about Y (kNm)", -r.My, p.Loads.Sum(l => l.Fx * level[l.Storey]), top * 10);
        }
        // Roof: 18 x 12 m slabs of 6 x 6 m. Each slab carries the mean of the pressures sampled over it, so the total and both moments are known.
        CodeWind.Asce? asce = code == CodeWindForm.Asce ? new(50, "C") : null; CodeWind.Euro? euro = asce == null ? new(28, "II") : null;
        foreach (string name50 in roofs)
        {
            bool x = name50[5] == 'X'; int sign = name50[6] == 'P' ? 1 : -1; var d = x ? wide.X : wide.Y; double along = x ? 18 : 12, across = x ? 12 : 18, fz = 0, mx = 0, my = 0;
            var zones = asce != null ? CodeWind.AmericanRoof(d, asce, along, across, CodeWind.Enclosed) : CodeWind.EuropeanRoof(d, euro!, along, across, 0); const int n = 120;
            for (int i = 0; i < 3; i++) for (int j = 0; j < 2; j++)
                {
                    double sum = 0; for (int a = 0; a < n; a++) for (int b = 0; b < n; b++) { double px = i * Bay + (a + .5) * Bay / n - 9, py = j * Bay + (b + .5) * Bay / n - 6, u = along / 2 + sign * (x ? px : py), v = x ? py : px; sum += zones.Single(z => u >= z.From && u < z.To && v >= z.Left && v < z.Right).Net; }
                    double f = sum / (n * n) * Bay * Bay; fz += f; mx += f * (Y0 + (j + .5) * Bay); my += f * (X0 + (i + .5) * Bay);
                }
            var r = react[name50]; Expect(fz < -10, $"{code} {name50} pulls the roof up: {fz:0.#} kN"); Compare($"{code} {name50} vertical force (kN)", r.Fz, fz, 5 * fz); Compare($"{code} {name50} moment about X (kNm)", r.Mx, mx, 5 * mx); Compare($"{code} {name50} moment about Y (kNm)", -r.My, my, 5 * my);
        }
        using var locked = new CodeWindForm(m); After<ComboBox>(locked, "Code").SelectedItem = code; After<NumericUpDown>(locked, code == CodeWindForm.Asce ? "Basic speed V, 3-second gust m/s" : "Speed vb, 10-minute mean m/s").Value = 40;
        After<NumericUpDown>(locked, "First frequency X Hz").Value = .8m; After<NumericUpDown>(locked, "Y Hz").Value = .7m; Press(locked, "Read storeys"); Press(locked, "Calculate");
        Expect(!Tree(locked).OfType<Button>().Single(b => b.Text.StartsWith("Apply wind")).Enabled, "locked model: Apply stays disabled");
    }

    // ---------- sizes and forces for the detailing window ----------
    private static void Detailing(cSapModel m, string folder, string name)
    {
        Start(m); Ok(m.PropFrame.SetRectangle("QA_B", "QA_C", .6, .35), "Beam"); Ok(m.PropArea.SetWall("QA_WL", eWallPropType.Specified, eShellType.ShellThin, "QA_C", .3), "Wall section"); Ok(m.LoadPatterns.Add("H", eLoadPatternType.Other, 0, true), "Pattern");
        Ok(m.LoadPatterns.Add("G", eLoadPatternType.Other, 0, true), "Pattern"); string beam = Frame(m, 0, 0, Hc, 5, 0, Hc, "QA_B", true).Name, wall = "";
        double[] x = [20, 24, 24, 20], y = [0, 0, 0, 0], z = [0, 0, Hc, Hc]; Ok(m.AreaObj.AddByCoord(4, ref x, ref y, ref z, ref wall, "QA_WL"), "Wall"); if (m.PierLabel.GetPier("P1") != 0) Ok(m.PierLabel.SetPier("P1"), "Pier"); Ok(m.AreaObj.SetPier(wall, "P1"), "Pier label");
        int n = 0; string[] joints = []; Ok(m.AreaObj.GetPoints(wall, ref n, ref joints), "Wall joints"); var tops = new List<string>();
        foreach (string j in joints) { double a = 0, b = 0, c = 0; Ok(m.PointObj.GetCoordCartesian(j, ref a, ref b, ref c), "Joint"); if (c == 0) Fix(m, j); else tops.Add(j); }
        foreach (string j in tops) { Load(m, j, "G", fz: -900); Load(m, j, "H", fx: 150); }
        Ok(m.LoadCases.StaticLinear.SetCase("GH"), "Case"); int two = 2; string[] kinds = ["Load", "Load"], loads = ["G", "H"]; double[] factors = [1, 1]; Ok(m.LoadCases.StaticLinear.SetLoads("GH", two, ref kinds, ref loads, ref factors), "Case loads");
        string file = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_detailing.EDB"); SaveNew(m, file); Ok(m.SelectObj.ClearSelection(), "Clear selection"); Ok(m.FrameObj.SetSelected(beam, true), "Select the beam");
        using (var form = new CodeDetailingForm(m))
        {
            After<ComboBox>(form, "Member").SelectedIndex = 0; Press(form, "Read from ETABS"); var b = ((CodeDetailing.Member[])typeof(CodeDetailingForm).GetField("_members", Any)!.GetValue(form)!).OfType<CodeDetailing.Beam>().Single();
            Compare("beam width (mm)", b.Width, 350, 1); Compare("beam depth (mm)", b.Depth, 600, 1); Expect(b.Mark.Contains(" - "), "beam mark " + b.Mark);
            After<ComboBox>(form, "Member").SelectedIndex = 2; DialogAnswers.Problems.Clear(); Press(form, "Read from ETABS"); Expect(DialogAnswers.Problems.Any(p => p.Contains("Run the analysis")), "wall forces need results: " + string.Join(" | ", DialogAnswers.Problems));
        }
        Solve(m, file); Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Deselect cases"); string[] shown = ["GH"]; Ok(m.DatabaseTables.SetLoadCasesSelectedForDisplay(ref shown), "Show the case");
        var row = AnalysisTables.Read(m, "Pier Forces").AsEnumerable().Single(r => $"{r["Pier"]}" == "P1" && $"{r["OutputCase"]}" == "GH" && $"{r["Location"]}" == "Bottom");
        var w = new CodeDetailing.Wall(); CodeDetailingForm.FillWall(w, row, AnalysisTables.Read(m, "Pier Section Properties"), m.GetPresentUnits());
        Compare("wall length (mm)", w.Length, 4000, 1); Compare("wall thickness (mm)", w.Thickness, 300, 1); Compare("wall compression (kN)", w.Axial, 1800, 1800); Compare("wall shear (kN)", w.Shear, 300, 300); Compare("wall moment (kNm)", w.Moment, 300 * Hc, 1200);
        using var typed = new CodeDetailingForm(m);
        foreach (int kind in new[] { 3, 4 }) { After<ComboBox>(typed, "Member").SelectedIndex = kind; DialogAnswers.Problems.Clear(); Press(typed, "Read from ETABS"); Expect(DialogAnswers.Problems.Any(p => p.Contains("typed in")), "joints and coupling beams are typed in: " + string.Join(" | ", DialogAnswers.Problems)); }
    }

    // ---------- mass source ----------
    private static void MassSources(cSapModel m, string folder, string name)
    {
        var (file, tip) = LoadedColumn(m, folder, "mass");

        string Quick(bool element, params (string Pattern, double Factor)[] factors)
        {
            using var form = new SetupReviewForm(m, 1);
            string Status() => ((Label)typeof(SetupReviewForm).GetField("_status", Any)!.GetValue(form)!).Text;
            var grid = (DataGridView)typeof(SetupReviewForm).GetField("_grid", Any)!.GetValue(form)!;
            DialogAnswers.Problems.Clear();
            Press(form, "Read editable factors");
            if (grid.DataSource is not DataTable t || !t.Columns.Contains("Factor")) return Status();
            Named<CheckBox>(form, "Element mass").Checked = element;
            Named<CheckBox>(form, "Added mass").Checked = false;
            foreach (DataRow r in t.Rows) r["Factor"] = factors.FirstOrDefault(f => f.Pattern == (string)r["Pattern"]).Factor.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Press(form, "Preview mass");
            if (!((Button)typeof(SetupReviewForm).GetField("_apply", Any)!.GetValue(form)!).Enabled) return "Apply disabled: " + Status();
            Press(form, "Apply preview");
            return Status() + string.Join(" | ", DialogAnswers.Problems);
        }
        string NamedSource(string from, string to, bool setDefault, bool element, double? live)
        {
            using var form = new NamedMassSourceForm(m);
            var grid = Tree(form).OfType<DataGridView>().Single();
            DialogAnswers.Problems.Clear();
            string Said() => string.Join(" | ", DialogAnswers.Problems);
            Press(form, "1. Read"); if (Said() != "") return Said();
            Tree(form).OfType<ComboBox>().Single().SelectedItem = from;
            Press(form, "2. Load"); if (Said() != "") return Said();
            Tree(form).OfType<TextBox>().Single(b => !b.ReadOnly && b.Parent is FlowLayoutPanel).Text = to;
            Tree(form).OfType<CheckBox>().Single().Checked = setDefault;
            foreach (DataGridViewRow r in grid.Rows)
            {
                if (r.IsNewRow) continue;
                if (element) r.Cells["SourceSelf"].Value = "Yes";
                if (live is double f && $"{r.Cells["LoadPattern"].Value}" == "Live") r.Cells["Multiplier"].Value = f.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            Press(form, "3. Preview"); if (Said() != "") return Said();
            Press(form, "Apply Reviewed");
            return Said();
        }
        // Half the column's weight and the joint loads act at the top; tonnes.
        double Mass(double live) => (Self / 2 + DeadTip + Sdl + live * Live) / Gravity;
        void Tip(string what, string source, double live)
        {
            int n = 0; string[] p = [], s = []; double[] u1 = [], u2 = [], u3 = [], r1 = [], r2 = [], r3 = [];
            Ok(m.Results.AssembledJointMass_1(source, tip, eItemTypeElm.ObjectElm, ref n, ref p, ref s, ref u1, ref u2, ref u3, ref r1, ref r2, ref r3), "Joint mass");
            Compare($"{what}: {source} mass at top (t)", n == 1 ? u1[0] : double.NaN, Mass(live), Mass(live));
        }
        void Period(string what, double live)
        {
            int n = 0; string[] c = [], s = []; double[] sn = [], t = [], f = [], w = [], e = [];
            Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Deselect cases");
            Ok(m.Results.Setup.SetCaseSelectedForOutput("Modal"), "Select modal case");
            Ok(m.Results.ModalPeriod(ref n, ref c, ref s, ref sn, ref t, ref f, ref w, ref e), "Periods");
            double flexibility = Hc * Hc * Hc / (3 * E * Math.Pow(.6, 4) / 12) + Hc / (G * .36 * 5 / 6);
            double want = 1e3 * 2 * Math.PI * Math.Sqrt(Mass(live) * flexibility);
            Compare($"{what}: first period (ms)", n > 0 ? 1e3 * t[0] : double.NaN, want, want);
        }

        string said = Quick(true, ("Dead", 1), ("SDL", 1));
        Expect(said.Contains("both include self-weight"), "quick editor refused element mass plus Dead: " + said);
        said = Quick(false, ("Dead", 1), ("SDL", 1), ("Live", .25));
        Expect(said.Contains("matched on readback"), "quick editor applied Dead + SDL + 0.25 Live: " + said);
        var table = EccentricityWriteForm.ReadTable(m, "Mass Source Definition");
        string first = table.Rows.Select(r => r[Array.IndexOf(table.Fields, "Name")]).Distinct().Single();
        Solve(m, file);
        Tip("quick editor", first, .25); Period("quick editor", .25);
        Expect(Quick(false, ("Dead", 1)).StartsWith("Apply disabled"), "quick editor: locked model cannot be changed");
        said = NamedSource(first, "QA_MASS2", true, false, .5);
        Expect(said.Contains("lock", StringComparison.OrdinalIgnoreCase), "named editor refused the locked model: " + said);
        Ok(m.SetModelIsLocked(false), "Unlock scratch model");

        said = NamedSource(first, "QA_MASS2", true, true, .5);
        Expect(said.Contains("both include self-weight"), "named editor refused element mass plus Dead: " + said);
        said = NamedSource(first, "QA_MASS2", true, false, .5);
        Expect(said == "", "named editor added QA_MASS2 with 0.50 Live as default " + said);
        said = NamedSource(first, first, false, false, .3);
        Expect(said == "", "named editor changed the first source to 0.30 Live " + said);
        said = Quick(false, ("Dead", 1));
        Expect(said.Contains("multiple mass sources"), "quick editor refused a model with two sources: " + said);
        Solve(m, file);
        Tip("named editor", "QA_MASS2", .5);
        Expect(SetupReviewForm.ObservedModalMass(m, "Modal", false) == "QA_MASS2", "modal case follows the new default");
        Period("second source", .5);

        // ETABS reports zero mass for a source no case uses, so the edited one is proved by making it the default, factors untouched.
        Ok(m.SetModelIsLocked(false), "Unlock scratch model");
        said = NamedSource(first, first, true, false, null);
        Expect(said == "", "named editor made the first source the default " + said);
        Solve(m, file);
        Tip("edited source", first, .3); Period("edited source", .3);
    }
}
