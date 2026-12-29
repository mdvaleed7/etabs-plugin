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
        return Session(folder, pid, [("combinations", Combinations), ("mass source", MassSources)]);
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
