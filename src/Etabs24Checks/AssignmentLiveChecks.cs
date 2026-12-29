using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;

/// <summary>
/// Live round trip of the member release and stiffness modifier windows: --assign-live &lt;new folder&gt;.
/// Presses the plugin's own buttons (including the confirmation boxes) on scratch models in its own ETABS 24,
/// solves, and compares with beam theory. Expected factors are typed here from the codes, not read from the plugin.
/// </summary>
internal static partial class AssignmentLiveChecks
{
    private const double E = 3e7, G = E / 2.4, P = 1000, L = 6, Hc = 4, W = 10;   // kN, m
    private const string V = "QA_V", Y = "QA_Y", X = "QA_X", T = "QA_T";

    internal static int Run(string folder, int? pid = null)
    {
        using var answers = new DialogAnswers();
        return Session(folder, pid, [("releases", Releases), ("modifiers", Modifiers)]);
    }

    // ---------- shared model pieces ----------
    private static void Start(cSapModel m, int storeys = 2)
    {
        Ok(m.InitializeNewModel(eUnits.kN_m_C), "InitializeNewModel");
        Ok(m.File.NewGridOnly(storeys, Hc, Hc, 2, 2, L, L), "NewGridOnly");
        Ok(m.PropMaterial.SetMaterial("QA_C", eMatType.Concrete), "Material");
        Ok(m.PropMaterial.SetMPIsotropic("QA_C", E, .2, 1e-5), "Material stiffness");
        Ok(m.PropFrame.SetRectangle("QA_COL", "QA_C", .6, .6), "Column");
        Ok(m.PropFrame.SetRectangle("QA_BM", "QA_C", .5, .3), "Beam");
        Ok(m.PropArea.SetSlab("QA_SL", eSlabType.Slab, eShellType.ShellThin, "QA_C", .15), "Slab");
        Ok(m.PropArea.SetWall("QA_WL", eWallPropType.Specified, eShellType.ShellThin, "QA_C", .2), "Wall");
        foreach (string p in new[] { V, Y, X, T }) Ok(m.LoadPatterns.Add(p, eLoadPatternType.Other, 0, true), "Load pattern " + p);
    }

    private static (string Name, string I, string J) Frame(cSapModel m, double x1, double y1, double z1, double x2, double y2, double z2, string section, bool fixJ)
    {
        string name = "", i = "", j = "";
        Ok(m.FrameObj.AddByCoord(x1, y1, z1, x2, y2, z2, ref name, section), "Frame object");
        Ok(m.FrameObj.GetPoints(name, ref i, ref j), "Frame points");
        Fix(m, i); if (fixJ) Fix(m, j);
        return (name, i, j);
    }

    private static void Fix(cSapModel m, string point)
    {
        bool[] all = [true, true, true, true, true, true];
        Ok(m.PointObj.SetRestraint(point, ref all), "Support");
    }

    private static string[] Shell(cSapModel m, double[] x, double[] y, double[] z, string property, out string name)
    {
        name = ""; int n = 0; string[] points = [];
        Ok(m.AreaObj.AddByCoord(x.Length, ref x, ref y, ref z, ref name, property), "Shell object");
        Ok(m.AreaObj.GetPoints(name, ref n, ref points), "Shell points");
        Fix(m, points[0]); Fix(m, points[1]);
        return [points[2], points[3]];
    }

    private static void Load(cSapModel m, string point, string pattern, double fx = 0, double fy = 0, double fz = 0, double mx = 0)
    {
        double[] f = [fx, fy, fz, mx, 0, 0];
        Ok(m.PointObj.SetLoadForce(point, pattern, ref f), "Joint load");
    }

    private static void ShowCases(cSapModel m)
    {
        Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Deselect cases");
        foreach (string p in new[] { V, Y, X, T }) Ok(m.Results.Setup.SetCaseSelectedForOutput(p), "Select case");
    }

    // ---------- window driving ----------
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
    private static IEnumerable<Control> Tree(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(Tree(x)));
    private static T Named<T>(Control form, string label) where T : Control =>
        Tree(form).OfType<T>().Single(c => c.AccessibleName == label || c is not ComboBox && c.Text == label);
    private static void Press(Control form, string caption)
    {
        var button = Tree(form).OfType<Button>().Single(b => b.Text.StartsWith(caption, StringComparison.Ordinal));
        if (!button.Enabled) throw new InvalidOperationException($"Button '{caption}' is disabled.");
        typeof(Control).GetMethod("OnClick", Any)!.Invoke(button, [EventArgs.Empty]); // PerformClick ignores windows that are not on screen
    }

    // ---------- member releases ----------
    private static void Releases(cSapModel m, string folder, string name)
    {
        Start(m);
        // Three equal 6 m beams, both ends built in, 10 kN/m vertical and 10 kN/m sideways.
        var beams = Enumerable.Range(0, 3).Select(k => Frame(m, 0, 10 * k, Hc, L, 10 * k, Hc, "QA_BM", true)).ToArray();
        foreach (var b in beams)
        {
            Ok(m.FrameObj.SetLoadDistributed(b.Name, V, 1, 10, 0, 1, W, W), "Vertical load");
            Ok(m.FrameObj.SetLoadDistributed(b.Name, Y, 1, 5, 0, 1, W, W), "Sideways load");
        }
        // The third beam starts with a J-end M2 release that "Replace" must remove.
        bool[] none = new bool[6], m2 = [false, false, false, false, true, false];
        double[] zi = new double[6], zj = new double[6];
        Ok(m.FrameObj.SetReleases(beams[2].Name, ref none, ref m2, ref zi, ref zj), "Prior release");
        string file = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_releases.EDB");
        SaveNew(m, file);

        void Apply(string frame, int[] i, int[] j, int mode, string button, string? expectedMessage = null)
        {
            using var form = new MemberSelectionReleasesForm(m);
            var grid = Tree(form).OfType<DataGridView>().Single();
            grid.Rows.Cast<DataGridViewRow>().Single(r => $"{r.Cells["Name"].Value}" == frame).Cells["Apply"].Value = true;
            void Tick(string field, int[] dofs)
            {
                var boxes = (CheckBox[])typeof(MemberSelectionReleasesForm).GetField(field, Any)!.GetValue(form)!;
                foreach (int d in dofs) boxes[d].Checked = true;
            }
            Tick("_iEnd", i); Tick("_jEnd", j);
            ((ComboBox)typeof(MemberSelectionReleasesForm).GetField("_mode", Any)!.GetValue(form)!).SelectedIndex = mode;
            DialogAnswers.Problems.Clear();
            Press(form, button);
            string said = string.Join(" | ", DialogAnswers.Problems);
            if (expectedMessage == null) Expect(said.Length == 0, $"window accepted '{button}' on beam {frame} {said}");
            else Expect(said.Contains(expectedMessage), $"window refused: {said}");
        }
        void Pattern(string what, string frame, int[] i, int[] j)
        {
            bool[] a = [], b = []; double[] c = [], d = [];
            Ok(m.FrameObj.GetReleases(frame, ref a, ref b, ref c, ref d), "Read releases");
            Expect(Enumerable.Range(0, 6).All(k => a[k] == i.Contains(k) && b[k] == j.Contains(k)) && c.Concat(d).All(v => v == 0), what);
        }
        void Moments(string what, string frame, string load, double endI, double middle, double endJ)
        {
            int n = 0; string[] o = [], el = [], cs = [], st = []; double[] os = [], es = [], sn = [], p = [], v2 = [], v3 = [], t = [], mm2 = [], mm3 = [];
            Ok(m.Results.FrameForce(frame, eItemTypeElm.ObjectElm, ref n, ref o, ref os, ref el, ref es, ref cs, ref st, ref sn, ref p, ref v2, ref v3, ref t, ref mm2, ref mm3), "Frame forces");
            double At(double x) => Enumerable.Range(0, n).Where(k => cs[k] == load && Math.Abs(os[k] - x) < 1e-6).Select(k => load == V ? mm3[k] : mm2[k]).Distinct().First();
            double sign = Math.Sign(At(L / 2)); // sagging positive whichever way ETABS signs M2
            Compare($"{what} I end (kNm)", sign * At(0), endI, 45);
            Compare($"{what} midspan (kNm)", sign * At(L / 2), middle, 45);
            Compare($"{what} J end (kNm)", sign * At(L), endJ, 45);
        }
        // Propped cantilever with shear flexibility: theta = wL3/24EI = M(L/3EI + 1/GAsL).
        double Prop(double inertia) => W * L * L / 8 / (1 + 3 * E * inertia / (G * .15 * 5 / 6 * L * L));
        const double full = W * L * L / 8, fixedEnd = -W * L * L / 12, fixedMid = W * L * L / 24;

        Apply(beams[1].Name, [5], [5], 0, "Preview & Apply");
        Pattern("Add: M3 released at both ends", beams[1].Name, [5], [5]);
        Apply(beams[1].Name, [4], [4], 0, "Preview & Apply");
        Pattern("Add: M2 joins M3, which is kept", beams[1].Name, [4, 5], [4, 5]);
        Apply(beams[2].Name, [5], [], 1, "Preview & Apply");
        Pattern("Replace: only I-end M3 left, old J-end M2 gone", beams[2].Name, [5], []);
        Pattern("unchecked beam untouched", beams[0].Name, [], []);
        Apply(beams[0].Name, [0], [0], 0, "Preview & Apply", "unstable");
        Pattern("unstable pattern was not written", beams[0].Name, [], []);

        Solve(m, file); ShowCases(m);
        Moments("fixed beam, vertical", beams[0].Name, V, fixedEnd, fixedMid, fixedEnd);
        Moments("fixed beam, sideways", beams[0].Name, Y, fixedEnd, fixedMid, fixedEnd);
        Moments("pinned beam, vertical", beams[1].Name, V, 0, full, 0);
        Moments("pinned beam, sideways", beams[1].Name, Y, 0, full, 0);
        double prop = Prop(.3 * Math.Pow(.5, 3) / 12);
        Moments("I end pinned, vertical", beams[2].Name, V, 0, full - prop / 2, -prop);
        Moments("I end pinned, sideways", beams[2].Name, Y, fixedEnd, fixedMid, fixedEnd);

        Apply(beams[0].Name, [5], [5], 0, "Preview & Apply", "locked");
        Expect(m.GetModelIsLocked(), "analysed model stayed locked");
        Pattern("locked model was not changed", beams[0].Name, [], []);

        Ok(m.SetModelIsLocked(false), "Unlock scratch model");
        Apply(beams[1].Name, [], [], 0, "Preview & Clear");
        Pattern("Clear: all releases removed", beams[1].Name, [], []);
        Solve(m, file); ShowCases(m);
        Moments("cleared beam, vertical", beams[1].Name, V, fixedEnd, fixedMid, fixedEnd);
        Moments("cleared beam, sideways", beams[1].Name, Y, fixedEnd, fixedMid, fixedEnd);
    }

    // ---------- stiffness modifiers ----------
    private static void Modifiers(cSapModel m, string folder, string name)
    {
        Start(m);
        // Cantilevers, so every stiffness term shows in one tip displacement.
        var beam = Frame(m, 0, 0, Hc, L, 0, Hc, "QA_BM", false);
        var other = Frame(m, 0, 10, Hc, L, 10, Hc, "QA_BM", false);
        var column = Frame(m, 0, 20, 0, 0, 20, Hc, "QA_COL", false);
        string[] wallTop = Shell(m, [10, 14, 14, 10], [0, 0, 0, 0], [0, 0, Hc, Hc], "QA_WL", out string wall);
        string[] slabTip = Shell(m, [10, 10, 14, 14], [10, 12, 12, 10], [Hc, Hc, Hc, Hc], "QA_SL", out string slab);
        foreach (string p in new[] { beam.J, other.J, column.J }.Concat(wallTop).Concat(slabTip))
        {
            Load(m, p, V, fz: -P); Load(m, p, Y, fy: P); Load(m, p, X, fx: P); Load(m, p, T, mx: P);
        }
        double[] massWeight = [1, 1, 1, 1, 1, 1, .8, .7];
        Ok(m.FrameObj.SetModifiers(beam.Name, ref massWeight), "Prior mass and weight factors");
        string file = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_modifiers.EDB");
        SaveNew(m, file);

        bool Apply(string basis, bool section, string[] frames, string[] areas)
        {
            foreach (string f in new[] { beam.Name, other.Name, column.Name }) Ok(m.FrameObj.SetSelected(f, frames.Contains(f)), "Select frame");
            foreach (string a in new[] { wall, slab }) Ok(m.AreaObj.SetSelected(a, areas.Contains(a)), "Select shell");
            using var form = new SetupReviewForm(m, 2);
            Named<ComboBox>(form, "1  Member type").SelectedItem = "All Concrete";
            Named<ComboBox>(form, "Code / stiffness basis").SelectedItem = basis;
            Named<ComboBox>(form, "2  Assignment level").SelectedIndex = section ? 1 : 0;
            Named<CheckBox>(form, "Selected objects only").Checked = !section;
            Named<CheckBox>(form, "Confirm ETABS 24 default section materials (no frame material overwrites)").Checked = true;
            string Status() => ((Label)typeof(SetupReviewForm).GetField("_status", Any)!.GetValue(form)!).Text;
            Press(form, "6  Preview");
            if (!((Button)typeof(SetupReviewForm).GetField("_apply", Any)!.GetValue(form)!).Enabled)
            {
                Console.WriteLine($"     Apply disabled: {Status().Split('\n')[0]}");
                return false;
            }
            DialogAnswers.Problems.Clear();
            Press(form, "Apply preview");
            Expect(DialogAnswers.Problems.Count == 0 && Status().Contains("matched on readback"), $"window applied {basis}, {(section ? "section" : "object")} level: {Status()}");
            // ETABS clears the selection on every table read; the window must put it back.
            Expect(new[] { beam.Name, other.Name, column.Name }.All(f => { bool on = false; return m.FrameObj.GetSelected(f, ref on) == 0 && on == frames.Contains(f); }) &&
                new[] { wall, slab }.All(a => { bool on = false; return m.AreaObj.GetSelected(a, ref on) == 0 && on == areas.Contains(a); }), "ETABS selection unchanged");
            return true;
        }
        void Factors(string what, bool frame, bool section, string id, params double[] want)
        {
            double[] got = [];
            Ok(section ? frame ? m.PropFrame.GetModifiers(id, ref got) : m.PropArea.GetModifiers(id, ref got)
                : frame ? m.FrameObj.GetModifiers(id, ref got) : m.AreaObj.GetModifiers(id, ref got), "Read modifiers");
            Expect(got.Length == want.Length && got.Zip(want).All(z => Math.Abs(z.First - z.Second) < 1e-9), $"{what}: {string.Join("/", got.Select(v => v.ToString("G5")))}");
        }
        double Move(string point, string load, int dof)
        {
            int n = 0; string[] o = [], el = [], cs = [], st = []; double[] sn = [], u1 = [], u2 = [], u3 = [], r1 = [], r2 = [], r3 = [];
            Ok(m.Results.JointDispl(point, eItemTypeElm.ObjectElm, ref n, ref o, ref el, ref cs, ref st, ref sn, ref u1, ref u2, ref u3, ref r1, ref r2, ref r3), "Joint displacement");
            int k = Enumerable.Range(0, n).Single(q => cs[q] == load);
            return 1e6 * Math.Abs(new[] { u1[k], u2[k], u3[k], r1[k] }[dof]); // micrometres or microradians
        }
        void Same(string what, double got, double want) => Compare(what, got, want, want);
        double Tip(double length, double area, double inertia, double fi, double fs) =>
            1e6 * (P * Math.Pow(length, 3) / (3 * E * inertia * fi) + P * length / (G * area * 5 / 6 * fs));
        const double ab = .15, ac = .36, i33 = .3 * .5 * .5 * .5 / 12, i22 = .5 * .3 * .3 * .3 / 12, ic = .6 * .6 * .6 * .6 / 12;

        double twist = 0, wallIn = 0, wallOut = 0, slabIn = 0, slabOut = 0;
        void Check(string what, (double B, double O, double C, double S) bend, double shear, double wallInPlane, double wallBending, double slabBending)
        {
            Solve(m, file); ShowCases(m);
            Same($"{what}: beam down (um)", Move(beam.J, V, 2), Tip(L, ab, i33, bend.B, shear));
            Same($"{what}: beam sideways (um)", Move(beam.J, Y, 1), Tip(L, ab, i22, bend.B, shear));
            Same($"{what}: beam stretch (um)", Move(beam.J, X, 0), 1e6 * P * L / (E * ab));
            Same($"{what}: second beam down (um)", Move(other.J, V, 2), Tip(L, ab, i33, bend.O, shear));
            Same($"{what}: column sway X (um)", Move(column.J, X, 0), Tip(Hc, ac, ic, bend.C, shear));
            Same($"{what}: column sway Y (um)", Move(column.J, Y, 1), Tip(Hc, ac, ic, bend.C, shear));
            Same($"{what}: column shortening (um)", Move(column.J, V, 2), 1e6 * P * Hc / (E * ac));
            double t = Move(beam.J, T, 3), wi = Move(wallTop[0], X, 0), wo = Move(wallTop[0], Y, 1), si = Move(slabTip[0], Y, 1), so = Move(slabTip[0], V, 2);
            if (twist == 0) (twist, wallIn, wallOut, slabIn, slabOut) = (t, wi, wo, si, so); // unreduced model is the reference for shells and torsion
            Same($"{what}: beam twist (urad)", t, twist);
            if (wallInPlane > 0) Same($"{what}: wall in plane (um)", wi, wallIn / wallInPlane);
            Same($"{what}: wall out of plane (um)", wo, wallOut / wallBending);
            Same($"{what}: slab in plane (um)", si, slabIn);
            Same($"{what}: slab bending (um)", so, slabOut / slabBending);
        }

        Check("before", (1, 1, 1, 1), 1, 1, 1, 1);
        Expect(!Apply("ACI 318 ULS (Cracked Wall)", false, [beam.Name], []), "locked model: Apply stays disabled");
        Ok(m.SetModelIsLocked(false), "Unlock scratch model");

        // ACI 318-19 Table 6.6.3.1.1(a): beam 0.35Ig, column 0.70Ig, cracked wall 0.35Ig, flat plate 0.25Ig.
        Apply("ACI 318 ULS (Cracked Wall)", false, [beam.Name, column.Name], [wall, slab]);
        Factors("beam object, own mass and weight kept", true, false, beam.Name, 1, 1, 1, 1, .35, .35, .8, .7);
        Factors("column object", true, false, column.Name, 1, 1, 1, 1, .7, .7, 1, 1);
        Factors("wall object", false, false, wall, .35, .35, 1, .35, .35, .35, 1, 1, 1, 1);
        Factors("slab object", false, false, slab, 1, 1, 1, .25, .25, .25, 1, 1, 1, 1);
        Factors("unselected beam untouched", true, false, other.Name, 1, 1, 1, 1, 1, 1, 1, 1);
        // Wall f11/f22 and f12 differ here, so its in-plane movement has no single factor; the Eurocode run checks it.
        Check("ACI object", (.35, 1, .7, 1), 1, 0, .35, .25);
        Ok(m.SetModelIsLocked(false), "Unlock scratch model");

        Apply("Reset", false, [beam.Name, column.Name], [wall, slab]);
        Factors("reset beam keeps mass and weight", true, false, beam.Name, 1, 1, 1, 1, 1, 1, .8, .7);
        Factors("reset wall", false, false, wall, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1);

        // EN 1998-1 4.3.1(7): half the flexural and shear stiffness. Section level reaches both beams.
        Apply("Eurocode 8 ULS", true, [], []);
        Factors("beam section", true, true, "QA_BM", 1, .5, .5, 1, .5, .5, 1, 1);
        Factors("column section", true, true, "QA_COL", 1, .5, .5, 1, .5, .5, 1, 1);
        Factors("wall section", false, true, "QA_WL", .5, .5, .5, .5, .5, .5, 1, 1, 1, 1);
        Factors("slab section", false, true, "QA_SL", 1, 1, 1, .5, .5, .5, 1, 1, 1, 1);
        Expect(!Apply("Eurocode 8 ULS", false, [beam.Name, column.Name], [wall, slab]), "object factors on top of section factors are refused (would give 0.25)");
        Check("EC8 section", (.5, .5, .5, 1), .5, .5, .5, .5);
        Ok(m.SetModelIsLocked(false), "Unlock scratch model");

        Apply("Reset", true, [], []);
        Check("after reset", (1, 1, 1, 1), 1, 1, 1, 1);
    }

    /// <summary>Answers this process's own dialogs: Yes to the plugin's confirmations, closes and records its messages.</summary>
    private sealed class DialogAnswers : IDisposable
    {
        internal static readonly List<string> Problems = [];
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 50, Enabled = true };
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr h, int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetDlgItemText(IntPtr h, int id, StringBuilder text, int max);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        internal DialogAnswers() => _timer.Tick += (_, _) =>
        {
            foreach (Form f in Application.OpenForms.Cast<Form>().Where(f => f.Text == "Review release assignments").ToArray()) f.DialogResult = DialogResult.Yes;
            for (IntPtr h = FindWindowEx(0, 0, "#32770", null); h != 0; h = FindWindowEx(0, h, "#32770", null))
            {
                GetWindowThreadProcessId(h, out int pid);
                if (pid != Environment.ProcessId) continue;
                if (GetDlgItem(h, 6) != 0) { PostMessage(h, 0x111, 6, 0); continue; }   // a question: Yes
                var text = new StringBuilder(2000); GetDlgItemText(h, 0xFFFF, text, 2000);
                if (!Problems.Contains(text.ToString())) Problems.Add(text.ToString());
                PostMessage(h, 0x10, 0, 0);   // close
            }
        };
        public void Dispose() => _timer.Dispose();
    }
}
