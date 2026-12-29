using System.Data;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;

/// <summary>
/// Live round trip of the staged construction windows: --staged-live &lt;new folder&gt; [PID].
/// One column, two 4 m storeys. Built in stages, each new storey starts level, so its joint misses the shortening that
/// came before it; that difference from the one-step answer is P h / E A arithmetic.
/// </summary>
internal static partial class AssignmentLiveChecks
{
    private const double Ea = E * .36, D1 = 1000, D2 = 600, L1 = 300, L2 = 200; // kN: dead and live at each floor

    internal static int RunStaged(string folder, int? pid = null)
    {
        using var answers = new DialogAnswers();
        return Session(folder, pid, [("staged cases", StagedCases), ("reviewed elastic plan", StagedPlan)]);
    }

    private static (string File, string[] Columns, string[] Floors) Stack(cSapModel m, string folder, string name)
    {
        Start(m);
        Ok(m.PropMaterial.SetWeightAndMass("QA_C", 1, 25), "Unit weight");
        string[] columns = ["", ""], floors = ["", ""];
        for (int k = 0; k < 2; k++)
        {
            string i = "";
            Ok(m.FrameObj.AddByCoord(0, 0, Hc * k, 0, 0, Hc * (k + 1), ref columns[k], "QA_COL"), "Column");
            Ok(m.FrameObj.GetPoints(columns[k], ref i, ref floors[k]), "Column joints");
            if (k == 0) Fix(m, i);
        }
        Load(m, floors[0], V, fz: -D1); Load(m, floors[1], V, fz: -D2);
        Load(m, floors[0], X, fz: -L1); Load(m, floors[1], X, fz: -L2);
        string file = Path.Combine(folder, $"NOT_FOR_CONSTRUCTION_{name}.EDB");
        SaveNew(m, file);
        return (file, columns, floors);
    }

    /// <summary>Downward movement in micrometres at every saved step of a case.</summary>
    private static double[] Down(cSapModel m, string point, string load)
    {
        Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Deselect cases");
        Ok(m.Results.Setup.SetCaseSelectedForOutput(load), "Select " + load);
        Ok(m.Results.Setup.SetOptionNLStatic(2), "Show every step");
        int n = 0; string[] obj = [], elm = [], cases = [], types = []; double[] steps = [], u1 = [], u2 = [], u3 = [], r1 = [], r2 = [], r3 = [];
        Ok(m.Results.JointDispl(point, eItemTypeElm.ObjectElm, ref n, ref obj, ref elm, ref cases, ref types, ref steps, ref u1, ref u2, ref u3, ref r1, ref r2, ref r3), "Joint movement");
        return u3.Take(n).Select(u => -1e6 * u).ToArray();
    }

    private static void StagedCases(cSapModel m, string folder, string name)
    {
        var (file, _, floors) = Stack(m, folder, "staged");
        const string stem = "QA_ST";
        string Create(string loads)
        {
            using var form = Shown(new StagedConstructionForm(m));
            Field<TextBox>(form, "prefix").Text = stem; Field<TextBox>(form, "loads").Text = loads;
            Press(form, "Load storeys");
            string said = Say(form, "Preview stages");
            if (!Field<Button>(form, "view").Enabled) return said;
            Field<CheckBox>(form, "reviewed").Checked = true;
            return Say(form, "Apply Elastic & Timed");
        }
        string answer = Create("QA_V=1;NOPE=1"); Expect(answer.Contains("does not exist"), "unknown load pattern refused: " + answer);
        answer = Create("QA_V=1;QA_X=0.25"); Expect(answer.StartsWith("Staged cases and operations read back"), "window: " + answer);
        answer = Create("QA_V=1"); Expect(answer.Contains("already exists"), "second Apply with the same names refused: " + answer);

        Ok(m.RespCombo.Add("QA_U", 0), "Combination");
        foreach (string p in new[] { V, X }) { var kind = eCNameType.LoadCase; Ok(m.RespCombo.SetCaseList("QA_U", ref kind, p, 1.5), "Combination term"); }
        using (var form = Shown(new StagedCombinationForm(m)))
        {
            Press(form, "1. Read cases"); // the window presses this itself, but only when it is on screen
            Expect(Field<ComboBox>(form, "staged").Text == stem + "_TD", "combination window finds the timed case");
            foreach (DataGridViewRow r in Field<DataGridView>(form, "roles").Rows) r.Cells[1].Value = r.Cells[0].Value switch { V => "Dead/finishes", X => "Live", _ => "Ignore" };
            string said = Say(form, "2. Preview copies");
            Field<CheckBox>(form, "confirmed").Checked = true;
            said += Say(form, "Apply Reviewed -SEQ");
            Expect(said == "" && Field<TextBox>(form, "review").Text.Contains("Copies read back"), "combination window: " + said + Field<TextBox>(form, "review").Text.ReplaceLineEndings(" "));
        }

        double p1 = D1 + .25 * L1, p2 = D2 + .25 * L2, unit = 1e6 * Hc / Ea; // sustained load per floor; micrometres per kN per storey
        Solve(m, file);
        void Elastic(string load)
        {
            double[] low = Down(m, floors[0], load), top = Down(m, floors[1], load);
            Expect(low.Any(u => Math.Abs(u - p1 * unit) < .001 * p1 * unit), $"{load}: first floor after stage 1 = {p1 * unit:F1} um in [{string.Join(", ", low.Select(u => u.ToString("F1")))}]");
            Compare($"{load}: first floor at the end (um)", low[^1], (p1 + p2) * unit, p1 * unit);
            Compare($"{load}: second floor at the end (um)", top[^1], 2 * p2 * unit, p1 * unit);
        }
        Elastic(stem + "_EL"); Elastic(stem + "_TD"); // no time effects are set on the material yet
        Compare("one step: second floor under dead load (um)", Down(m, floors[1], V)[^1], (D1 + 2 * D2) * unit, D1 * unit);
        Compare("QA_U: base reaction (kN)", -Base(m, "QA_U", true)[2], 1.5 * (D1 + D2 + L1 + L2), D1);
        double[] seq = Reactions(m, "QA_U-SEQ", true).Select(r => -r[2]).ToArray(); // Max and Min over both stages
        Compare("QA_U-SEQ: finished building carries the same load (kN)", seq.Max(), 1.5 * (D1 + D2 + L1 + L2), D1);
        Compare("QA_U-SEQ: first stage is the other limit (kN)", seq.Min(), 1.5 * p1 + (1.5 - 1.5 * .25) * (L1 + L2), D1);
        Ok(m.SetModelIsLocked(false), "Unlock scratch model");

        using (var form = Shown(new TimeMaterialForm(m)))
        {
            Press(form, "1. Read concrete");
            var list = Field<CheckedListBox>(form, "materials");
            list.SetItemChecked(list.Items.IndexOf("QA_C"), true);
            string said = Say(form, "2. Preview") + Say(form, "Apply Material");
            Expect(said == "" && Field<TextBox>(form, "review").Text.Contains("Settings read back"), "material window: " + said);
        }
        Solve(m, file);
        Elastic(stem + "_EL");
        double slow = Down(m, floors[0], stem + "_TD")[^1], quick = (p1 + p2) * unit;
        Expect(slow > 1.02 * quick, $"{stem}_TD: creep and shrinkage add shortening, {slow:F1} against {quick:F1} um elastic (size not hand-checked)");
        Compare($"{stem}_TD: base reaction unchanged (kN)", -Base(m, stem + "_TD")[2], p1 + p2, p1);

        using (var form = new StagedGeometryForm(m))
        {
            double Z() { double x = 0, y = 0, z = 0; Ok(m.PointObj.GetCoordCartesian(floors[1], ref x, ref y, ref z), "Joint level"); return z; }
            double z0 = Z(), move = Down(m, floors[1], stem + "_TD")[^1] / 1e6;
            Press(form, "1. Read finished");
            Field<ComboBox>(form, "cases").SelectedItem = stem + "_TD";
            Field<NumericUpDown>(form, "factor").Value = -10;
            string said = Say(form, "2. Preview") + Say(form, "Apply Geometry");
            // ETABS 24.0.0 moves the joints by another case; the window has to notice and undo it. If CSI mends it, the size must be right.
            if (said.Contains("something other than the selected case")) Expect(said.Contains("original geometry was put back"), "geometry window noticed the wrong movement and undid it");
            else Compare("second floor raised by ten times its shortening (m)", Z(), z0 + 10 * move, z0);
            said = Say(form, "Restore Original");
            Console.WriteLine("     " + said + Field<TextBox>(form, "log").Text);
            Expect(said == "", "geometry window restored the model");
            Compare("second floor level after restore (m)", Z(), z0, z0);
        }
    }

    // ---------- the reviewed plan window: self-weight only, frame groups only ----------
    private static void StagedPlan(cSapModel m, string folder, string name)
    {
        var (file, columns, floors) = Stack(m, folder, "staged_plan");
        for (int k = 0; k < 2; k++) { Ok(m.GroupDef.SetGroup($"QA_F{k + 1}"), "Group"); Ok(m.FrameObj.SetGroupAssign(columns[k], $"QA_F{k + 1}"), "Group member"); }
        Ok(m.File.Save(file), "Save groups");
        using var form = Shown(new StagedConstructionPlanForm(m));
        string Status() => Field<Label>(form, "_status").Text;
        foreach (var (f, v) in new[] { ("_names", "QA_F1, QA_F2"), ("_elastic", "QA_PLAN_EL"), ("_timed", "QA_PLAN_TD"), ("_basis", "Scratch test") }) Field<TextBox>(form, f).Text = v;
        Press(form, "Read group/material roster"); Console.WriteLine("     " + Status());
        var material = Field<DataTable>(form, "_materials").Rows[0];
        object[] values = [material[0], "40", "30000", "cube", "CEB-FIP 2010", "Normal", "65", "300", "1", "1", "7", "1", "Yes", "Scratch test"];
        for (int c = 1; c < values.Length; c++) material[c] = values[c];
        Field<DataTable>(form, "_stages").Rows.Add("1", "First storey", "7", "Yes"); Field<DataTable>(form, "_stages").Rows.Add("2", "Second storey", "7", "Yes");
        var ops = Field<DataTable>(form, "_operations");
        ops.Rows.Add("1", "1", "Add", "QA_F1", "", "", "-7", "Scratch test"); ops.Rows.Add("1", "2", "Load", "QA_F1", "Dead", "1", "", "Scratch test");
        ops.Rows.Add("2", "1", "Add", "QA_F2", "", "", "0", "Scratch test"); ops.Rows.Add("2", "2", "Load", "QA_F2", "Dead", "1", "", "Scratch test");
        Field<CheckBox>(form, "_review").Checked = true;
        Press(form, "Review paired plan");
        Expect(Status().StartsWith("Paired plan ready"), "window: " + Status());
        var plan = Field<StagedConstructionPlanning.Plan>(form, "_plan");

        // The button asks for two file names in Windows dialogs; the writer behind it is called directly with the same inputs.
        string original = Path.Combine(folder, "original.EDB"), backup = Path.Combine(folder, "backup.EDB");
        File.Copy(file, original);
        var stamp = ReportSource.Read(m);
        StagedElasticApplyWorkflow.State Now()
        {
            var s = (ITuple)form.GetType().GetMethod("ReadScope", Any)!.Invoke(form, [])!; var r = (ReportSource)s[0]!;
            return new(r.Path, r.Units, r.DiskSha256, r.Locked, (StagedConstructionPlanning.Group[])s[1]!, ((HashSet<string>)s[2]!).Order(StringComparer.Ordinal).ToArray(), ((HashSet<string>)s[3]!).Order(StringComparer.Ordinal).ToArray());
        }
        var approval = new StagedElasticApplyWorkflow.Approval(plan, Now(), original, backup, 0, true, true);
        var receipt = StagedElasticApplyWorkflow.Apply(new StagedElasticNativePort(m, stamp, Now), approval);
        Expect(receipt.CaseName == "QA_PLAN_EL" && File.Exists(backup) && receipt.BackupHash == stamp.DiskSha256, "elastic case written and read back; backup matches the saved model");
        try { StagedElasticApplyWorkflow.Apply(new StagedElasticNativePort(m, stamp, Now), approval); Expect(false, "second write with the same case name refused"); }
        catch (InvalidOperationException ex) { Expect(true, "second write refused: " + ex.Message); }

        Solve(m, file);
        double unit = 1e6 * 9 * Hc * Hc / Ea; // 0.6 m square column: 9 kN/m
        double[] low = Down(m, floors[0], "QA_PLAN_EL"), top = Down(m, floors[1], "QA_PLAN_EL");
        Compare("own weight: first floor (um)", low[^1], 1.5 * unit, unit);
        Compare("own weight: second floor (um)", top[^1], 1.5 * unit, unit);
        Compare("own weight in one step: second floor (um)", Down(m, floors[1], "Dead")[^1], 2 * unit, unit);
    }
}
