using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;

/// <summary>
/// Live round trip of the seismic, eccentricity and static storey wind windows: --seismic-live &lt;new folder&gt; [PID].
/// A symmetric two-storey 6 m bay with rigid floors, so every base shear, overturning moment and torsion is a hand sum.
/// Zone, spectrum and eccentricity values are typed here from IS 1893 (Part 1):2016, not read from the plugin.
/// </summary>
internal static partial class AssignmentLiveChecks
{
    private const string Auto = "Load Pattern Definitions - Auto Seismic - IS 1893 2016", Dia = "QA_D";
    // Seismic weight: 0.15 m slab, four 0.6 m columns, half of each adjoining storey height, 25 kN/m3.
    private const double W1 = 36 * .15 * 25 + 4 * .36 * 25 * Hc, W2 = 36 * .15 * 25 + 4 * .36 * 25 * Hc / 2, Mid = L / 2;

    internal static int RunSeismic(string folder, int? pid = null)
    {
        using var answers = new DialogAnswers();
        return Session(folder, pid, [("static seismic forces", SeismicForces), ("native seismic and eccentricity", NativeSeismic), ("static storey wind", StoreyWind)]);
    }

    private static T Field<T>(object form, string name) => (T)form.GetType().GetField(name, Any)!.GetValue(form)!;
    private static T Shown<T>(T form) where T : Form { typeof(Form).GetMethod("OnShown", Any)!.Invoke(form, [EventArgs.Empty]); return form; }
    /// <summary>Presses a button and returns what the window said: its message boxes, else its status line.</summary>
    private static string Say(Form form, string caption)
    {
        DialogAnswers.Problems.Clear();
        Press(form, caption);
        return string.Join(" | ", DialogAnswers.Problems.DefaultIfEmpty(form.GetType().GetField("status", Any)?.GetValue(form) is Label l ? l.Text : ""));
    }

    private static (string File, string[] Joints) Frame2(cSapModel m, string folder, string name)
    {
        Start(m);
        Ok(m.PropMaterial.SetWeightAndMass("QA_C", 1, 25), "Unit weight and mass");
        Ok(m.Diaphragm.SetDiaphragm(Dia, false), "Rigid diaphragm");
        var receivers = new string[2];
        for (int k = 0; k < 2; k++)
        {
            double z = Hc * (k + 1);
            foreach (var (x, y) in new[] { (0d, 0d), (L, 0), (L, L), (0, L) })
            {
                string id = "", i = "", j = "";
                Ok(m.FrameObj.AddByCoord(x, y, z - Hc, x, y, z, ref id, "QA_COL"), "Column");
                Ok(m.FrameObj.GetPoints(id, ref i, ref j), "Column joints");
                if (k == 0) Fix(m, i);
                if (x == 0 && y == 0) receivers[k] = j;
            }
            double[] xs = [0, L, L, 0], ys = [0, 0, L, L], zs = [z, z, z, z]; string slab = "";
            Ok(m.AreaObj.AddByCoord(4, ref xs, ref ys, ref zs, ref slab, "QA_SL"), "Slab");
            Ok(m.AreaObj.SetDiaphragm(slab, Dia), "Slab diaphragm");
        }
        string file = Path.Combine(folder, $"NOT_FOR_CONSTRUCTION_{name}.EDB");
        SaveNew(m, file);
        return (file, receivers);
    }

    /// <summary>Applied base actions (reactions with the sign turned round): Fx, Fy, Fz, Mx, My, Mz about the origin.</summary>
    private static double[][] Reactions(cSapModel m, string load, bool combo = false)
    {
        Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Deselect cases");
        Ok(combo ? m.Results.Setup.SetComboSelectedForOutput(load) : m.Results.Setup.SetCaseSelectedForOutput(load), "Select " + load);
        int n = 0; string[] cases = [], types = []; double[] steps = [], fx = [], fy = [], fz = [], mx = [], my = [], mz = []; double gx = 0, gy = 0, gz = 0;
        Ok(m.Results.BaseReact(ref n, ref cases, ref types, ref steps, ref fx, ref fy, ref fz, ref mx, ref my, ref mz, ref gx, ref gy, ref gz), "Base reactions");
        if (n < 1) throw new InvalidOperationException("No base reaction for " + load);
        return Enumerable.Range(0, n).Select(i => new[] { fx, fy, fz, mx, my, mz }.Select(v => -v[i]).ToArray()).ToArray();
    }
    private static double[] Base(cSapModel m, string load, bool combo = false) => Reactions(m, load, combo)[^1];

    /// <summary>Compares with storey forces q at their own lever arm from the origin (positive Y for X forces, positive X for Y forces).</summary>
    private static void Storeys(cSapModel m, string load, bool x, double[] q, double[] arm)
    {
        var got = Base(m, load); double v = q.Sum(), m2 = q[0] * Hc + q[1] * 2 * Hc, t = q[0] * arm[0] + q[1] * arm[1];
        Compare($"{load}: base shear (kN)", got[x ? 0 : 1], v, v);
        Compare($"{load}: cross shear (kN)", got[x ? 1 : 0], 0, v);
        Compare($"{load}: overturning (kNm)", x ? got[4] : got[3], x ? m2 : -m2, m2);
        Compare($"{load}: torsion about the origin (kNm)", got[5], x ? -t : t, Math.Abs(t));
    }

    /// <summary>IS 1893 (Part 1):2016 7.6.3: base shear shared by W h squared.</summary>
    private static double[] Share(double v, double w1, double w2) { double a = w1 * Hc * Hc, b = w2 * 4 * Hc * Hc; return [v * a / (a + b), v * b / (a + b)]; }

    // ---------- equivalent static forces typed floor by floor ----------
    private static void SeismicForces(cSapModel m, string folder, string name)
    {
        var (file, joints) = Frame2(m, folder, "seismic_forces");

        SeismicWriteForm Open(string prefix, string topJoint)
        {
            var form = Shown(new SeismicWriteForm(m));
            Field<ComboBox>(form, "zone").Text = "III"; Field<ComboBox>(form, "soil").Text = "Type_I_Hard"; Field<ComboBox>(form, "importance").Text = "Cat_II_Important";
            Field<NumericUpDown>(form, "r").Value = 5; Field<NumericUpDown>(form, "tx").Value = .5m; Field<NumericUpDown>(form, "ty").Value = 2.5m;
            Field<TextBox>(form, "prefix").Text = prefix;
            var grid = Field<DataGridView>(form, "input");
            Compare("window: upper floor height read from the model (m)", Convert.ToDouble(grid.Rows[1].Cells[1].Value), 2 * Hc, 2 * Hc);
            object[][] values = [["300", "3.6", "2.4", "3", "3", "6", "6", joints[0]], ["200", "3.6", "2.4", "3", "3", "6", "6", topJoint]];
            for (int r = 0; r < 2; r++) for (int c = 0; c < 8; c++) grid.Rows[r].Cells[c + 2].Value = values[r][c];
            return form;
        }

        using (var wrong = Open("QA_BAD", joints[0]))
        {
            string said = Say(wrong, "Preview forces");
            Expect(!Field<Button>(wrong, "apply").Enabled && said.Contains("unique"), "one joint for two floors refused: " + said);
        }
        int na = 0; string[] slabs = [];
        Ok(m.AreaObj.GetNameList(ref na, ref slabs), "Slabs");
        Ok(m.Diaphragm.SetDiaphragm("QA_SEMI", true), "Semi-rigid diaphragm");
        foreach (string s in slabs) Ok(m.AreaObj.SetDiaphragm(s, "QA_SEMI"), "Slab diaphragm");
        using (var semi = Open("QA_U", joints[1]))
        {
            string said = Say(semi, "Preview forces");
            Expect(Field<Label>(semi, "status").Text.Contains("User Loads"), "semi-rigid floors: the window says how it writes them");
            Field<CheckBox>(semi, "reviewed").Checked = true; said = Say(semi, "Apply Seismic Patterns");
            Expect(said.StartsWith("Assignments read back"), "semi-rigid window: " + said);
        }
        // Storey forces of ETABS on semi-rigid floors against the same hand values as the rigid ones below.
        Solve(m, file); Hand("QA_U");
        Ok(m.SetModelIsLocked(false), "Unlock scratch model");
        foreach (string s in slabs) Ok(m.AreaObj.SetDiaphragm(s, Dia), "Slab diaphragm");
        using (var form = Open("QA_S", joints[1]))
        {
            string said = Say(form, "Preview forces"); Console.WriteLine("     " + said);
            Field<CheckBox>(form, "reviewed").Checked = true;
            said = Say(form, "Apply Seismic Patterns");
            Expect(said.StartsWith("Assignments read back"), "window: " + said);
        }

        Solve(m, file); Hand("QA_S");
        void Hand(string p)
        {
        // Zone III 0.16, I 1.2, R 5, hard soil: Sa/g = 1/T beyond 0.40 s. Y falls below the Table 7 minimum of 1.1% W.
        double vx = 500 * .16 / 2 * 1.2 / 5 * (1 / .5), vy = 500 * .011;
        // Static offset 0.6 m between CM and CR; accidental 5% of 6 m: 1.5e + 0.05b and e - 0.05b.
        Storeys(m, p + "X1", true, Share(vx, 300, 200), [3 - 1.2, 3 - 1.2]);
        Storeys(m, p + "X2", true, Share(vx, 300, 200), [3 - .3, 3 - .3]);
        Storeys(m, p + "Y1", false, Share(vy, 300, 200), [3 + 1.2, 3 + 1.2]);
        Storeys(m, p + "Y2", false, Share(vy, 300, 200), [3 + .3, 3 + .3]);
        }
    }

    // ---------- ETABS's own IS 1893 patterns, their periods and eccentricity overwrites ----------
    private static void NativeSeismic(cSapModel m, string folder, string name)
    {
        var (file, _) = Frame2(m, folder, "native_seismic");
        foreach (string p in new[] { "QA_TX", "QA_TY", "QA_TA" }) Ok(m.LoadPatterns.Add(p, eLoadPatternType.Quake, 0, true), "Template " + p);
        // One row per pattern in the code's own table makes it an automatic IS 1893 pattern.
        var native = EccentricityWriteForm.ReadTable(m, Auto);
        string[] Row(string pattern, string direction, string period, string seconds)
        {
            var d = new Dictionary<string, string> { ["Name"] = pattern, ["IsAuto"] = "No", ["EccRatio"] = "0.05", ["TopStory"] = "Story2", ["BotStory"] = "Base", ["PeriodType"] = period, ["UserT"] = seconds, ["Ct"] = seconds == "" ? "0.075" : "", ["Z"] = "0.16", ["SiteType"] = "II", ["I"] = "1.2", ["R"] = "5" };
            foreach (string k in new[] { "XDir", "XDirPlusE", "XDirMinusE", "YDir", "YDirPlusE", "YDirMinusE" }) d[k] = k == direction ? "Yes" : "No";
            return native.Fields.Select(f => d.GetValueOrDefault(f, "")).ToArray();
        }
        EccentricityWriteForm.Import(m, Auto, native, [Row("QA_TX", "XDirPlusE", "User Defined", "0.8"), Row("QA_TY", "YDirMinusE", "User Defined", "0.8"), Row("QA_TA", "XDirPlusE", "Program Calculated", "")]);

        string New(params string[][] rows)
        {
            using var form = Shown(new NativeSeismicForm(m));
            Expect(Field<ComboBox>(form, "tables").Text == Auto, "window lists the IS 1893:2016 table");
            foreach (var r in rows) Field<DataGridView>(form, "grid").Rows.Add(r);
            string said = Say(form, "Preview patterns");
            return Field<Button>(form, "apply").Enabled ? Say(form, "Apply Native") : said;
        }
        string Period(string pattern, string seconds, bool convert)
        {
            using var form = Shown(new NativeSeismicForm(m));
            Field<DataGridView>(form, "grid").Rows.Add(pattern, "", seconds);
            Field<CheckBox>(form, "convertPeriods").Checked = convert;
            return Say(form, "Apply Existing Period");
        }
        string answer = New(["QA_TX", "QA_NX", ""], ["QA_TY", "QA_NY", "Z=0.36;I=1.5;UserT=1.6;EccRatio=0.1"]);
        Expect(answer.StartsWith("Native patterns and definitions read back"), "window: " + answer);
        answer = New(["QA_TX", "QA_NX", ""]); Expect(answer.StartsWith("Stopped"), "existing name refused: " + answer);
        answer = New(["QA_TA", "QA_NA", "UserT=1"]); Expect(answer.StartsWith("Stopped"), "period override on an automatic period refused: " + answer);
        answer = Period("QA_TA", "1.36", false); Expect(answer.StartsWith("Stopped"), "automatic period kept without the tick box: " + answer);
        answer = Period("QA_TA", "1.36", true); Expect(answer.StartsWith("Period table matched"), "window: " + answer);
        answer = Period("QA_TX", "1", false); Expect(answer.StartsWith("Period table matched"), "window: " + answer);

        // Medium soil: Sa/g = 1.36/T beyond 0.55 s.
        static double[] Q(double z, double i, double t) => Share((W1 + W2) * z / 2 * i / 5 * 1.36 / t, W1, W2);
        Solve(m, file);
        Storeys(m, "QA_NX", true, Q(.16, 1.2, .8), [Mid + .3, Mid + .3]);
        Storeys(m, "QA_NY", false, Q(.36, 1.5, 1.6), [Mid - .6, Mid - .6]);
        Storeys(m, "QA_TA", true, Q(.16, 1.2, 1.36), [Mid + .3, Mid + .3]);
        Storeys(m, "QA_TX", true, Q(.16, 1.2, 1), [Mid + .3, Mid + .3]);
        Ok(m.SetModelIsLocked(false), "Unlock scratch model");

        // Different lengths on each floor, on a pattern and on a response spectrum case.
        Ok(m.LoadCases.ResponseSpectrum.SetCase("QA_RS"), "Spectrum case");
        string[] dir = ["U1"], fun = ["UnifRS"], csys = ["Global"]; double[] sf = [1], ang = [0];
        Ok(m.LoadCases.ResponseSpectrum.SetLoads("QA_RS", 1, ref dir, ref fun, ref sf, ref csys, ref ang), "Spectrum load");
        string floorName = Dia;
        string Overwrite(string table, string target, params (string Story, string Metres)[] rows)
        {
            using var form = Shown(new EccentricityWriteForm(m));
            var tables = Field<ComboBox>(form, "tables");
            if (!tables.Items.Contains(table)) return $"Table '{table}' is not offered: " + string.Join(", ", tables.Items.Cast<string>());
            tables.SelectedItem = table;
            string said = Say(form, "Read schema");
            if (Field<ComboBox>(form, "target").Text == "" || Field<ComboBox>(form, "length").Text == "") return "Fields not found: " + Field<TextBox>(form, "previewText").Text.ReplaceLineEndings("; ");
            foreach (var (s, v) in rows) Field<DataGridView>(form, "grid").Rows.Add(target, s, floorName, v);
            said = Say(form, "Preview edits");
            return Field<Button>(form, "apply").Enabled ? Say(form, "Apply Reviewed") : said;
        }
        answer = Overwrite(Auto, "QA_NX", ("Story1", "0.5"), ("Story2", "0.9")); Expect(answer.StartsWith("Eccentricity lengths read back"), "window: " + answer);
        answer = Overwrite(Auto, "QA_NX", ("Story1", "-0.5")); Expect(answer.StartsWith("Stopped"), "negative length refused: " + answer);
        const string spectrum = "Load Case Definitions - Response Spectrum";
        answer = Overwrite(spectrum, "QA_RS", ("Story1", "0.5"), ("Story2", "0.9")); Expect(answer.StartsWith("Eccentricity lengths read back"), "spectrum window: " + answer);

        Solve(m, file);
        Storeys(m, "QA_NX", true, Q(.16, 1.2, .8), [Mid + .5, Mid + .9]);
        Storeys(m, "QA_NY", false, Q(.36, 1.5, 1.6), [Mid - .6, Mid - .6]);
        Storeys(m, "QA_TX", true, Q(.16, 1.2, 1), [Mid + .3, Mid + .3]);

        // The same on semi-rigid floors.
        Ok(m.SetModelIsLocked(false), "Unlock scratch model");
        Ok(m.Diaphragm.SetDiaphragm("QA_SEMI", true), "Semi-rigid diaphragm"); int na = 0; string[] slabs = [];
        Ok(m.AreaObj.GetNameList(ref na, ref slabs), "Slabs"); foreach (string s in slabs) Ok(m.AreaObj.SetDiaphragm(s, "QA_SEMI"), "Slab diaphragm");
        floorName = "QA_SEMI";
        answer = Overwrite(Auto, "QA_NY", ("Story1", "0.4"), ("Story2", "0.7")); Expect(answer.StartsWith("Eccentricity lengths read back"), "semi-rigid window: " + answer);
        Solve(m, file);
        Storeys(m, "QA_NY", false, Q(.36, 1.5, 1.6), [Mid - .4, Mid - .7]);
    }

    // ---------- static storey wind ----------
    private static void StoreyWind(cSapModel m, string folder, string name)
    {
        var (file, _) = Frame2(m, folder, "storey_wind");
        string Apply(string prefix)
        {
            using var form = Shown(new LoadStudiesForm(m, 12));
            foreach (DataGridViewRow r in Field<DataGridView>(form, "_input").Rows)
            {
                double top = Convert.ToDouble(r.Cells[1].Value);
                Compare($"{r.Cells[0].Value}: exposed height and widths read (m)", Convert.ToDouble(r.Cells[2].Value) + Convert.ToDouble(r.Cells[3].Value) + Convert.ToDouble(r.Cells[4].Value), Hc + L + L, L);
                r.Cells[3].Value = "8"; r.Cells[5].Value = top > Hc + 1 ? "44" : "40"; // an 8 m wide cladding face, so X and Y differ
            }
            foreach (var (label, v) in new[] { ("Kd", .9m), ("Ka", .95m), ("Kc", .9m), ("Cf X", 1.2m), ("Cf Y", 1.3m) }) { var l = Named<Label>(form, label); ((NumericUpDown)l.Parent!.Controls[l.Parent.Controls.IndexOf(l) + 1]).Value = v; }
            Tree(form).OfType<TextBox>().Single(t => t.Text == "SW_").Text = prefix;
            Press(form, "Read storey joints");
            string said = Say(form, "Calculate");
            var apply = Field<Button>(form, "_apply");
            if (apply.Enabled) said = Say(form, "Apply X & Y Wind");
            return said.Length > 0 ? said : Field<Label>(form, "_status").Text;
        }
        string answer = Apply("QA_W"); Expect(answer.StartsWith("Verified 16 force assignments"), "window: " + answer);
        answer = Apply("QA_W"); Expect(answer.Contains("fresh names"), "second Apply with the same names refused: " + answer);
        Solve(m, file);
        // IS 875 (Part 3):2015 7.2: pz = 0.6 Vz2, pd = Kd Ka Kc pz. Half of each adjoining storey goes to a floor.
        static double Pd(double v) => .0006 * v * v * .9 * .95 * .9;
        double[] fx = [4 * 6 * Pd(40) * 1.2, 2 * 6 * Pd(44) * 1.2], fy = [4 * 8 * Pd(40) * 1.3, 2 * 8 * Pd(44) * 1.3];
        Storeys(m, "QA_WX", true, fx, [Mid, Mid]);
        Storeys(m, "QA_WY", false, fy, [Mid, Mid]);
    }
}
