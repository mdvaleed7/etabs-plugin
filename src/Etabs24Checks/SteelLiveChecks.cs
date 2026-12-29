using System.Data;
using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;

/// <summary>Live check of the steel member window: --steel-live &lt;new folder&gt;. One tapered gable frame, one simple beam and one cantilever with known moments.</summary>
internal static partial class AssignmentLiveChecks
{
    internal static int RunSteel(string folder, int? pid = null) { using var answers = new DialogAnswers(); return Session(folder, pid, [("steel members", Steel)]); }

    private static void Steel(cSapModel m, string folder, string name)
    {
        const double unit = 76.97, w = 10, span = 6, tip = 30, reach = 3, bay = 20, eave = 6, rise = 1;
        Start(m); Ok(m.PropMaterial.SetMaterial("QA_S", eMatType.Steel), "Steel"); Ok(m.PropMaterial.SetMPIsotropic("QA_S", 2e8, .3, 1.2e-5), "Steel stiffness"); Ok(m.PropMaterial.SetWeightAndMass("QA_S", 1, unit), "Steel weight");
        Ok(m.PropMaterial.SetOSteel_1("QA_S", 350e3, 490e3, 350e3, 490e3, 1, 1, .02, .1, .2, -.1), "Steel strength");
        void I(string s, double d, double bt, double tt, double tw, double bb, double tb) => Ok(m.PropFrame.SetISection(s, "QA_S", d, bt, tt, tw, bb, tb), "Section " + s);
        I("I6", .6, .25, .012, .006, .25, .012); I("C3", .3, .2, .010, .006, .2, .012); I("C7", .7, .2, .010, .006, .2, .012); I("R4", .4, .2, .010, .006, .2, .010);
        void Taper(string s, params (string A, string B, double Length, int Type)[] parts)
        {
            string[] a = [.. parts.Select(p => p.A)], b = [.. parts.Select(p => p.B)]; double[] l = [.. parts.Select(p => p.Length)]; int[] t = [.. parts.Select(p => p.Type)], ei = [.. parts.Select(_ => 2)], ey = [.. parts.Select(_ => 1)];
            Ok(m.PropFrame.SetNonPrismatic(s, parts.Length, ref a, ref b, ref l, ref t, ref ei, ref ey), "Taper " + s);
        }
        Taper("TC", ("C3", "C7", 1, 1)); I("R7", .7, .2, .010, .006, .2, .010); Taper("TR", ("R7", "R4", 4, 2), ("R4", "R4", 1, 1));
        bool[] pin = [true, true, true, false, false, false]; string Add(double x1, double z1, double x2, double z2, double y, string s) { string f = ""; Ok(m.FrameObj.AddByCoord(x1, y, z1, x2, y, z2, ref f, s), "Frame " + s); return f; }
        void Hold(string frame, bool atJ, bool[] dof) { string i = "", j = ""; Ok(m.FrameObj.GetPoints(frame, ref i, ref j), "Joints"); Ok(m.PointObj.SetRestraint(atJ ? j : i, ref dof), "Support"); }
        string left = Add(0, 0, 0, eave, 0, "TC"), right = Add(bay, 0, bay, eave, 0, "TC"), rl = Add(0, eave, bay / 2, eave + rise, 0, "TR"), rr = Add(bay, eave, bay / 2, eave + rise, 0, "TR"); foreach (string c in new[] { left, right }) Hold(c, false, pin);
        string beam = Add(0, Hc, span, Hc, 20, "I6"), arm = Add(0, Hc, reach, Hc, 30, "I6"), concrete = Add(0, Hc, span, Hc, 40, "QA_BM"); bool[] twist = [true, true, true, true, false, false]; Hold(beam, false, twist); Hold(beam, true, pin); Hold(arm, false, [true, true, true, true, true, true]); Hold(concrete, false, twist); Hold(concrete, true, pin);
        // The frame stands alone out of its plane.
        foreach (string f in new[] { rl, rr }) foreach (bool end in new[] { false, true }) Hold(f, end, [false, true, false, false, false, false]);
        Ok(m.LoadPatterns.Add("G", eLoadPatternType.Other, 0, true), "Pattern"); Ok(m.LoadPatterns.Add("H", eLoadPatternType.Other, 0, true), "Pattern"); Ok(m.LoadPatterns.Add("SW", eLoadPatternType.Other, 1, true), "Self weight");
        Ok(m.FrameObj.SetLoadDistributed(beam, "G", 1, 10, 0, 1, w, w), "Beam load"); foreach (string f in new[] { rl, rr }) Ok(m.FrameObj.SetLoadDistributed(f, "G", 1, 10, 0, 1, 6, 6), "Rafter load");
        string armI = "", armJ = "", top = "", foot = ""; Ok(m.FrameObj.GetPoints(arm, ref armI, ref armJ), "Joints"); Load(m, armJ, "G", fz: -tip); Ok(m.FrameObj.GetPoints(left, ref foot, ref top), "Joints"); Load(m, top, "H", fx: 25);
        void Combo(string c, int type, params (string Case, double F)[] parts) { Ok(m.RespCombo.Add(c, type), "Combination"); foreach (var (k, f) in parts) { var kind = eCNameType.LoadCase; Ok(m.RespCombo.SetCaseList(c, ref kind, k, f), "Combination case"); } }
        Combo("C1", 0, ("G", 1.5)); Combo("C2", 0, ("G", 1.2), ("H", 1.2)); Combo("S1", 0, ("G", 1), ("H", 1)); Combo("ENV", 1, ("G", 1), ("H", 1));
        string file = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_steel.EDB"); SaveNew(m, file); Ok(m.View.RefreshView(0, false), "Refresh");
        void Pick(params string[] frames) { Ok(m.SelectObj.ClearSelection(), "Clear selection"); foreach (string f in frames) Ok(m.FrameObj.SetSelected(f, true), "Select frame"); }
        string Said() => string.Join(" | ", DialogAnswers.Problems);
        T Part<T>(Form f, string field) => (T)typeof(SteelMemberForm).GetField(field, Any)!.GetValue(f)!;
        void Tick(Form f, params string[] combos) { var list = Part<CheckedListBox>(f, "_combos"); for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, combos.Contains(list.Items[i])); }

        using (var form = new SteelMemberForm(m))
        {
            DialogAnswers.Problems.Clear(); Pick(); Press(form, "Read selected"); Expect(Said().Contains("Select the steel members"), "empty selection is refused: " + Said());
            Pick(beam, concrete); Press(form, "Read selected"); Expect(Part<DataGridView>(form, "_members").Rows.Count == 1 && Part<Label>(form, "_status").Text.Contains("Rectangular"), "a concrete beam is left out and named: " + Part<Label>(form, "_status").Text);
            Tick(form, "C1"); DialogAnswers.Problems.Clear(); Press(form, "Check strength"); Expect(Said().Contains("Run the analysis"), "no results is refused: " + Said());
        }
        Solve(m, file);

        // The plugin's taper, integrated, must weigh what ETABS weighs. ETABS stops a taper at the face of the joint, and weighs a beam only between those faces.
        var columnShape = SteelMemberForm.Shape.Read(m, left, false); var rafterShape = SteelMemberForm.Shape.Read(m, rl, false); double slope = Math.Sqrt(100 + rise * rise);
        (double I, double J) Offset(string f) { bool auto = false; double i = 0, j = 0, z = 0; Ok(m.FrameObj.GetEndLengthOffset(f, ref auto, ref i, ref j, ref z), "End offsets"); return (i, j); }
        double knee = Offset(rl).I, face = eave - Offset(left).J; Expect(knee > .3 && eave - face > .6, $"ETABS gave the knee automatic end offsets: {knee:0.000} m and {eave - face:0.000} m");
        static double Volume(Func<double, SteelMember.Section> at, double from, double to) => (to - from) * 1e-6 * Enumerable.Range(0, 4000).Average(i => at((from + (i + .5) / 4000 * (to - from)) * 1000).A);
        double weight = 2 * unit * (Volume(x => columnShape.At(x, eave * 1000), 0, eave) + Volume(x => rafterShape.At(x, slope * 1000), knee, slope)), etabs = 0;
        Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Deselect"); Ok(m.Results.Setup.SetCaseSelectedForOutput("SW"), "Select SW"); string rightFoot = "", rightTop = ""; Ok(m.FrameObj.GetPoints(right, ref rightFoot, ref rightTop), "Joints");
        foreach (string j in new[] { foot, rightFoot })
        {
            int n = 0; string[] o = [], e = [], lc = [], st = []; double[] sn = [], f1 = [], f2 = [], f3 = [], m1 = [], m2 = [], m3 = []; Ok(m.Results.JointReact(j, eItemTypeElm.ObjectElm, ref n, ref o, ref e, ref lc, ref st, ref sn, ref f1, ref f2, ref f3, ref m1, ref m2, ref m3), "Reaction"); etabs += f3[0];
        }
        Compare("weight of the tapered frame (kN)", weight, etabs, etabs);
        var s4 = rafterShape.At(4000, slope * 1000); Compare("rafter depth 4 m from the joint (mm)", s4.D, 400 + 300 * knee / 4, 400); Compare("rafter depth past its 4 m taper (mm)", rafterShape.At((4 + knee) * 1000, slope * 1000).D, 400, 400); Compare("column depth at mid-taper (mm)", columnShape.At(face * 500, eave * 1000).D, 500, 500); Compare("yield stress (MPa)", s4.Fy, 350, 350);

        using (var form = new SteelMemberForm(m))
        {
            var grid = Part<DataGridView>(form, "_members"); var rows = Part<DataGridView>(form, "_rows"); DataRow Row(string member, string check) => ((DataTable)rows.DataSource!).AsEnumerable().Single(r => ((string)r["Member"]).StartsWith(member + " ") && (string)r["Check"] == check);
            double Ratio(string member, string check) => double.Parse((string)Row(member, check)["Ratio"]); string Label(string f) { string l = "", s = ""; Ok(m.FrameObj.GetLabelFromName(f, ref l, ref s), "Label"); return l; }
            Pick(beam, arm); Press(form, "Read selected"); Expect(grid.Rows.Count == 2, "two members read");
            void Lengths(int r, string plane, string plus, string minus) { grid.Rows[r].Cells[3].Value = plane; grid.Rows[r].Cells[4].Value = plus; grid.Rows[r].Cells[5].Value = minus; }
            Tick(form, "ENV"); DialogAnswers.Problems.Clear(); Press(form, "Check strength"); Expect(Said().Contains("envelope"), "an envelope is refused: " + Said());
            // Mel = 651.466 kNm from thin strips. Beam 1.5 x 10 x 36 / 8 = 67.5 kNm, cantilever 1.5 x 30 x 3 = 135 kNm. χLT 1.0 at 1.5 m and 0.77312 at 3 m, on the semi-compact modulus.
            const double yield = 651.466, md = yield; string a = Label(beam), b = Label(arm); int ia = (string)grid.Rows[0].Cells[0].Value == a + " Story1" ? 0 : 1; Lengths(ia, "", "1.5", "3"); Lengths(1 - ia, "", "1.5", "3"); Tick(form, "C1"); DialogAnswers.Problems.Clear(); Press(form, "Check strength"); Expect(Said() == "", "strength check runs " + Said());
            void Close(string what, double got, double want) => Expect(Math.Abs(got - want) <= .0011, $"{what} {got:0.000} (expected {want:0.0000})");
            Close("simple beam, section strength", Ratio(a, "Section strength"), 67.5 / md); Close("simple beam, +2 flange compressed at 1.5 m", Ratio(a, "Lateral torsional buckling"), 67.5 / md);
            Close("cantilever, -2 flange compressed at 3 m", Ratio(b, "Lateral torsional buckling"), 135 / (md * .773124)); Close("cantilever, shear", Ratio(b, "Shear"), 45 / 329.685);
            Expect((string)Row(a, "Compression with bending")["Status"] == SteelMember.NotNeeded, "no compression: buckling not needed"); var second = ((DataTable)rows.DataSource!).Rows.Cast<DataRow>().Last(); Expect($"{second["Governing case"]}".Contains("P-Delta is off"), "P-Delta setting is read: " + second["Governing case"]);

            Pick(left, right, rl, rr); Press(form, "Read selected"); Expect(grid.Rows.Count == 4, "four frame members read"); Tick(form, "C1", "C2"); DialogAnswers.Problems.Clear(); Press(form, "Check strength"); Expect(Said() == "" && (string)Row(Label(left), "Compression with bending")["Status"] == SteelMember.NotChecked, "blank lengths give NOT CHECKED " + Said());
            Lengths(0, "9", "1.5", "3"); Press(form, "Copy first row"); Press(form, "Check strength"); string c = Label(left);
            // Column forces against statics: base shear and axial force from the reactions, moment = shear x height.
            int n = 0; string[] o = [], e = [], lc = [], st = []; double[] sn = [], fx = [], f2 = [], fz = [], m1 = [], m2 = [], m3 = []; Ok(m.Results.JointReact(foot, eItemTypeElm.ObjectElm, ref n, ref o, ref e, ref lc, ref st, ref sn, ref fx, ref f2, ref fz, ref m1, ref m2, ref m3), "Reaction");
            // The base pushes the foot inwards, so the inner flange (+2, towards the bay) is compressed and M3 is positive. The last section is the face of the knee.
            var kneeSection = columnShape.At(face * 1000, 6000); double Statics(int side) => Enumerable.Range(0, n).Max(k => { double p = fz[k] * 1e3, moment = side * fx[k] * face * 1e6; return SteelMember.SectionRatio(new(kneeSection, "", 0, p, fx[k] * 1e3, 0, 0, moment), SteelMember.Flexure(kneeSection, p, moment, Math.Abs(fx[k]) * 1e3, SteelMember.ShearStrength(kneeSection))); });
            Close("column section strength from statics at the knee", Ratio(c, "Section strength"), Statics(1)); Expect(Math.Abs(Statics(1) - Statics(-1)) > .005, $"the test can tell the two flanges apart ({Statics(1):0.0000}, {Statics(-1):0.0000})");
            Expect(Ratio(c, "Compression with bending, in plane") > Ratio(c, "Section strength") * .5 && ((string)Row(c, "Slenderness")["Governing case"]).Contains("KL/r"), $"member checks filled: in plane {Ratio(c, "Compression with bending, in plane"):0.000}, weak axis {Ratio(c, "Compression with bending, weak axis"):0.000}");

            Tick(form, "S1"); DialogAnswers.Problems.Clear(); Press(form, "Check deflection"); Expect(Said() == "", "deflection check runs " + Said()); var moved = (DataTable)rows.DataSource!; Expect(moved.Rows.Count == 3, $"two columns and one span: {moved.Rows.Count} rows");
            (double X, double Z) Move(string j) { int k = 0; string[] o1 = [], e1 = [], l1 = [], s1 = []; double[] q = [], ux = [], uy = [], uz = [], r1 = [], r2 = [], r3 = []; Ok(m.Results.JointDispl(j, eItemTypeElm.ObjectElm, ref k, ref o1, ref e1, ref l1, ref s1, ref q, ref ux, ref uy, ref uz, ref r1, ref r2, ref r3), "Movement"); return (ux[0], uz[0]); }
            string ridge = "", spare = ""; Ok(m.FrameObj.GetPoints(rl, ref spare, ref ridge), "Joints"); var (tl, tr, up) = (Move(top), Move(rightTop), Move(ridge));
            double sway = Math.Max(Math.Abs(tl.X), Math.Abs(tr.X)) / (eave / 150), sag = Math.Abs(up.Z - (tl.Z + tr.Z) / 2) / (bay / 180); Close("column sway ratio", moved.AsEnumerable().Where(r => (string)r["Check"] == "Column sway").Max(r => double.Parse((string)r["Ratio"])), sway); Close("rafter deflection ratio", double.Parse((string)moved.AsEnumerable().Single(r => (string)r["Check"] == "Rafter deflection")["Ratio"]), sag);
            Expect(m.GetModelIsLocked() && m.GetModelFilename(true) == file, "the model stays locked and unchanged");
        }

        // A catalogue section is recognised as hot rolled.
        Ok(m.SetModelIsLocked(false), "Unlock the scratch model"); if (m.PropFrame.ImportProp("QA_CAT", "QA_S", "Indian.xml", "ISMB400") == 0)
        {
            Ok(m.FrameObj.SetSection(beam, "QA_CAT"), "Catalogue section"); var cat = SteelMemberForm.Shape.Read(m, beam, null); var s = cat.At(0, 6000); Expect(cat.FromCatalogue && s.Rolled && s.D == 400 && Math.Abs(s.A - 7755.2) < .1 && !SteelMemberForm.Shape.Read(m, arm, null).FromCatalogue, $"ISMB400 is hot rolled: {s}");
        }
        else Expect(false, "ISMB400 could not be imported from Indian.xml");
    }
}
