using System.Data;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>Checks the selected steel I-section members with <see cref="SteelMember"/>. Reads sections and results; writes nothing to the ETABS model.</summary>
internal sealed class SteelMemberForm : Form
{
    private const string InPlane = "In-plane KL (m)", TopFlange = "Unbraced, +2 flange (m)", BottomFlange = "Unbraced, -2 flange (m)", Stiffeners = "Stiffener spacing (m)", Made = "Section made by";
    private readonly cSapModel _model;
    private readonly DataGridView _members = Grid(), _rows = Grid();
    private readonly CheckedListBox _combos = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly ComboBox _cladding = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = 44, Padding = new Padding(4), ForeColor = Color.MidnightBlue, Text = "Select steel members in ETABS, then read them. Enter the effective lengths before checking." };
    private readonly Button _export = new() { Text = "Export…", AutoSize = true, MinimumSize = new Size(90, 32), Enabled = false };
    private readonly List<(string Id, string Section)> _read = []; private string _file = ""; private eUnits _units;

    private static DataGridView Grid() => new()
    {
        Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, BackgroundColor = Color.White,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells
    };

    internal SteelMemberForm(cSapModel model)
    {
        _model = model; Text = "IS 800 steel members"; Size = new Size(1280, 800); MinimumSize = new Size(960, 600); Padding = new Padding(12); StartPosition = FormStartPosition.CenterParent;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 6) };
        Button Command(string text, Action run) { var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(90, 32) }; b.Click += (_, _) => Guard(run); return b; }
        _cladding.Items.AddRange([.. SteelMember.Limits.Select(l => l.Name)]); _cladding.SelectedIndex = 0; _cladding.SelectedIndexChanged += (_, _) => Clear(); _combos.ItemCheck += (_, _) => Clear();
        bar.Controls.AddRange([Command("Read selected members", ReadModel), Command("Copy first row down", FillDown), Command("Check strength", Strength), new Label { Text = "Cladding", AutoSize = true, Margin = new Padding(8, 8, 2, 0) }, _cladding, Command("Check deflection", Sway), _export, Command("Close", Close)]);
        _export.Click += (_, _) => { if (_rows.DataSource is DataTable t) ScheduleExport.Save(this, t); };
        foreach (string h in new[] { "Member", "Section", "Length (m)", InPlane, TopFlange, BottomFlange, Stiffeners }) _members.Columns.Add(new DataGridViewTextBoxColumn { Name = h, HeaderText = h, ReadOnly = h is "Member" or "Section" or "Length (m)" });
        _members.Columns.Add(new DataGridViewComboBoxColumn { Name = Made, HeaderText = Made, DataSource = new[] { "Welding", "Hot rolling" } });
        _members.CellValueChanged += (_, _) => Clear(); _members.DataError += (_, e) => e.ThrowException = false; _rows.ReadOnly = true;
        _rows.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex < 0 || _rows.Columns[e.ColumnIndex].Name != "Status" || e.CellStyle is not { } style) return;
            style.ForeColor = (e.Value as string) switch { SteelMember.Pass => Color.DarkGreen, SteelMember.Fail => Color.Firebrick, _ => Color.DimGray };
        };
        var upper = new SplitContainer { Dock = DockStyle.Fill, Size = new(1240, 300), SplitterDistance = 930 }; upper.Panel1.Controls.Add(_members); upper.Panel2.Controls.Add(_combos);
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Size = new(1240, 640), SplitterDistance = 260 };
        split.Panel1.Controls.Add(upper); split.Panel2.Controls.Add(_rows); Controls.AddRange([split, _status, bar]); UiTheme.Apply(this);
    }

    private void Clear() { _rows.DataSource = null; _export.Enabled = false; }
    private void Guard(Action run)
    {
        try { run(); } catch (Exception ex) { _status.Text = ex.Message; MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
    private static void Ok(int code, string what) => ModelWriteGuard.Require(code == 0, $"{what} failed in ETABS (code {code}).");
    private void Same() => ModelWriteGuard.Require(_read.Count > 0 && _file == _model.GetModelFilename(true) && _units == _model.GetPresentUnits(), "Read the selected members first. The model or its units may have changed.");

    // ---------- model ----------
    private void ReadModel()
    {
        Clear(); _members.Rows.Clear(); _read.Clear(); _combos.Items.Clear(); _file = _model.GetModelFilename(true); _units = _model.GetPresentUnits();
        int n = 0; int[] types = []; string[] names = []; Ok(_model.SelectObj.GetSelected(ref n, ref types, ref names), "Read selection");
        var frames = Enumerable.Range(0, n).Where(i => types[i] == 2).Select(i => names[i]).ToArray(); ModelWriteGuard.Require(frames.Length > 0, "Select the steel members in ETABS first.");
        var skipped = new List<string>(); double metre = GravityUnits.From(_units).Metres;
        foreach (string id in frames)
        {
            string label = "", storey = ""; Ok(_model.FrameObj.GetLabelFromName(id, ref label, ref storey), "Read label of frame " + id); string name = $"{label} {storey}";
            try
            {
                var shape = Shape.Read(_model, id, null); var (i, j) = Ends(id); double length = Distance(i, j) / 1000;
                _read.Add((id, shape.Name)); _members.Rows.Add(name, shape.Name, length.ToString("0.###"), "", "", "", "0", shape.FromCatalogue ? "Hot rolling" : "Welding");
            }
            catch (InvalidOperationException ex) { skipped.Add($"{name}: {ex.Message}"); }
        }
        n = 0; names = []; Ok(_model.RespCombo.GetNameList(ref n, ref names), "List combinations"); if (n > 0) _combos.Items.AddRange([.. names.Take(n)]);
        _status.Text = $"{_read.Count} members read. Enter the lengths (0 = held continuously) and tick the combinations." + (skipped.Count > 0 ? $" Not checked: {string.Join("; ", skipped.Take(3))}{(skipped.Count > 3 ? $" and {skipped.Count - 3} more" : "")}." : "");
        if (skipped.Count > 0 && _read.Count == 0) throw new InvalidOperationException(_status.Text);
    }

    private SteelMember.Joint At(string point) { double x = 0, y = 0, z = 0, mm = GravityUnits.From(_units).Metres * 1000; Ok(_model.PointObj.GetCoordCartesian(point, ref x, ref y, ref z), "Read joint " + point); return new(point, x * mm, y * mm, z * mm); }
    private (SteelMember.Joint I, SteelMember.Joint J) Ends(string id) { string i = "", j = ""; Ok(_model.FrameObj.GetPoints(id, ref i, ref j), "Read joints of frame " + id); return (At(i), At(j)); }
    private static double Distance(SteelMember.Joint a, SteelMember.Joint b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));

    private void FillDown()
    {
        _members.EndEdit(); for (int r = 1; r < _members.Rows.Count; r++) foreach (string c in new[] { InPlane, TopFlange, BottomFlange, Stiffeners }) _members.Rows[r].Cells[c].Value = _members.Rows[0].Cells[c].Value;
    }

    /// <summary>Selects the ticked combinations for output, and refuses those that do not give one set of forces acting together.</summary>
    private string[] SelectCombos()
    {
        var chosen = _combos.CheckedItems.Cast<string>().ToArray(); ModelWriteGuard.Require(chosen.Length > 0, "Tick at least one combination."); ModelWriteGuard.Require(_model.GetModelIsLocked(), "Run the analysis first. The model has no results.");
        int n = 0; string[] names = []; int[] states = []; Ok(_model.Analyze.GetCaseStatus(ref n, ref names, ref states), "Read case status"); var finished = TallLiveEvidence.Finished(n, names, states);
        void Finished(string combo, int depth)
        {
            ModelWriteGuard.Require(depth < 20, $"Combination {combo} contains itself."); int k = 0; eCNameType[] kinds = []; string[] parts = []; double[] factors = []; Ok(_model.RespCombo.GetCaseList(combo, ref k, ref kinds, ref parts, ref factors), "Read combination " + combo); ModelWriteGuard.Require(k > 0, $"Combination {combo} is empty.");
            for (int i = 0; i < k; i++) if (kinds[i] == eCNameType.LoadCase) ModelWriteGuard.Require(finished.Contains(parts[i]), $"Load case {parts[i]} in {combo} has not been run."); else Finished(parts[i], depth + 1);
        }
        foreach (string c in chosen) Finished(c, 0);
        Ok(_model.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Clear output cases"); foreach (string c in chosen) Ok(_model.Results.Setup.SetComboSelectedForOutput(c), "Select " + c); return chosen;
    }
    private static void OneState(string[] combos, int n, string[] found, string[] steps, string what)
    {
        ModelWriteGuard.Require(n > 0 && combos.All(found.Take(n).Contains), $"ETABS returned no results for {what}.");
        string? mixed = Enumerable.Range(0, n).Where(i => steps[i] is "Max" or "Min").Select(i => found[i]).FirstOrDefault(); ModelWriteGuard.Require(mixed == null, $"{mixed} is an envelope or a spectrum combination. Its forces do not act together, so tick the separate combinations.");
    }

    private double Length(DataGridViewRow row, string column)
    {
        string text = $"{row.Cells[column].Value}".Trim(); if (text == "") return column == Stiffeners ? 0 : double.NaN;
        ModelWriteGuard.Require(double.TryParse(text, out double v) && double.IsFinite(v) && v >= 0, $"{row.Cells["Member"].Value}: {column} must be a number, 0 or more."); return v * 1000;
    }

    // ---------- checks ----------
    private void Strength()
    {
        Same(); _members.EndEdit(); var combos = SelectCombos(); var scale = GravityUnits.From(_units); double kn = scale.Kilonewtons * 1000, knm = kn * scale.Metres * 1000, mm = scale.Metres * 1000;
        var table = Table(); int members = 0;
        foreach (var (row, i) in _members.Rows.Cast<DataGridViewRow>().Select((r, i) => (r, i)))
        {
            string id = _read[i].Id, name = $"{row.Cells["Member"].Value}"; var shape = Shape.Read(_model, id, $"{row.Cells[Made].Value}" == "Hot rolling"); ModelWriteGuard.Require(shape.Name == _read[i].Section, $"The section of {name} changed. Read the members again.");
            int n = 0; string[] o = [], e = [], lc = [], st = []; double[] at = [], es = [], sn = [], p = [], v2 = [], v3 = [], t = [], m2 = [], m3 = [];
            Ok(_model.Results.FrameForce(id, eItemTypeElm.ObjectElm, ref n, ref o, ref at, ref e, ref es, ref lc, ref st, ref sn, ref p, ref v2, ref v3, ref t, ref m2, ref m3), "Forces of " + name); OneState(combos, n, lc, st, name);
            var (a, b) = Ends(id); double length = Distance(a, b);
            var points = Enumerable.Range(0, n).Select(k => new SteelMember.Point(shape.At(at[k] * mm, length), lc[k], at[k] * mm, -p[k] * kn, v2[k] * kn, v3[k] * kn, m2[k] * knm, m3[k] * knm)).ToArray(); // tension is positive in ETABS
            foreach (var r in SteelMember.Check(points, new(Length(row, InPlane), Length(row, TopFlange), Length(row, BottomFlange), Length(row, Stiffeners)))) Add(table, name, shape.Name, r); members++;
        }
        var delta = AnalysisTables.Read(_model, "P-Delta Option Definition"); string method = AnalysisTables.Required(delta.Rows[0], "AutoMethod");
        table.Rows.Add("Frame", "", "Second-order effects", "", SteelMember.NotChecked, method == "None" ? "P-Delta is off. Allow for sway in the in-plane effective length, or run P-Delta (11.7)" : $"P-Delta: {method}. Confirm that the frame meets 11.7", "11.7");
        Same(); Show(table, $"{members} members, {combos.Length} combinations. Yield stress is the model's: reduce it there for thick plates. Joints, stiffeners and point loads on the web are not checked.");
    }

    private void Sway()
    {
        Same(); var combos = SelectCombos(); double mm = GravityUnits.From(_units).Metres * 1000; var members = _read.Select(r => Ends(r.Id)).ToArray(); var moved = combos.ToDictionary(c => c, _ => new Dictionary<string, SteelMember.Moved>());
        foreach (string joint in members.SelectMany(m => new[] { m.I.Name, m.J.Name }).Distinct())
        {
            int n = 0; string[] o = [], e = [], lc = [], st = []; double[] sn = [], x = [], y = [], z = [], rx = [], ry = [], rz = [];
            Ok(_model.Results.JointDispl(joint, eItemTypeElm.ObjectElm, ref n, ref o, ref e, ref lc, ref st, ref sn, ref x, ref y, ref z, ref rx, ref ry, ref rz), "Movement of joint " + joint); OneState(combos, n, lc, st, "joint " + joint);
            for (int i = 0; i < n; i++) moved[lc[i]][joint] = new(x[i] * mm, y[i] * mm, z[i] * mm);
        }
        var table = Table(); foreach (string c in combos) foreach (var r in SteelMember.Deflection(c, _cladding.SelectedIndex, members, moved[c])) Add(table, "Frame", "", r);
        ModelWriteGuard.Require(table.Rows.Count > 0, "Select the columns and rafters of the frame."); Same();
        Show(table, "Deflection at the joints of the selected members. Tick service combinations; dead load in them makes the check stricter than Table 6 asks.");
    }

    private static DataTable Table() { var t = new DataTable("IS 800 steel members"); foreach (string h in new[] { "Member", "Section", "Check", "Ratio", "Status", "Governing case", "Clause" }) t.Columns.Add(h); return t; }
    private static void Add(DataTable t, string member, string section, SteelMember.Row r) => t.Rows.Add(member, section, r.Check, double.IsFinite(r.Ratio) && r.Status != SteelMember.NotNeeded ? r.Ratio.ToString("0.000") : "", r.Status, r.Where, $"{SteelMember.Edition} {r.Clause}");
    private void Show(DataTable table, string note)
    {
        _rows.DataSource = table; _export.Enabled = true; SessionReportStore.RecordModuleRun("IS 800 steel members", table); int Count(string s) => table.AsEnumerable().Count(r => (string)r["Status"] == s);
        _status.Text = $"{Count(SteelMember.Pass)} pass, {Count(SteelMember.Fail)} fail, {Count(SteelMember.NotChecked)} not checked. {note}";
    }

    /// <summary>The I-section of a frame along its length, in mm and MPa.</summary>
    internal sealed class Shape
    {
        internal string Name = ""; internal bool FromCatalogue; private double _from, _to, _total, _start;
        private readonly List<(SteelMember.Section A, SteelMember.Section B, double Length, bool Share)> _parts = [];

        internal static Shape Read(cSapModel model, string id, bool? rolled)
        {
            var units = GravityUnits.From(model.GetPresentUnits()); double mm = units.Metres * 1000, mpa = units.Kilonewtons / (units.Metres * units.Metres) / 1000; var shape = new Shape(); string auto = "";
            Ok(model.FrameObj.GetSection(id, ref shape.Name, ref auto), "Read section of frame " + id); ModelWriteGuard.Require(string.IsNullOrWhiteSpace(auto), $"auto select list {auto}. Assign one section");
            string overwrite = MaterialOverrideEvidence.Sentinel; int rc = model.FrameObj.GetMaterialOverwrite(id, ref overwrite); bool empty = rc == 1 && overwrite == MaterialOverrideEvidence.Sentinel && MaterialOverrideEvidence.NativeEmptyFrameTable(model);
            ModelWriteGuard.Require(MaterialOverrideEvidence.Resolve(rc, overwrite, true, empty, out string actual, out _), "cannot read the material overwrite"); bool own = string.Equals(actual, "None", StringComparison.OrdinalIgnoreCase);
            SteelMember.Section One(string name)
            {
                eFramePropType type = default; Ok(model.PropFrame.GetTypeOAPI(name, ref type), "Read type of " + name); ModelWriteGuard.Require(type == eFramePropType.I, $"{name} is not an I-section ({type})");
                string file = "", material = "", notes = "", guid = "", inFile = ""; int colour = 0; double d = 0, bt = 0, tf = 0, tw = 0, bb = 0, tb = 0, root = 0; eFramePropType same = default;
                Ok(model.PropFrame.GetISection_1(name, ref file, ref material, ref d, ref bt, ref tf, ref tw, ref bb, ref tb, ref root, ref colour, ref notes, ref guid), "Read sizes of " + name);
                bool catalogue = model.PropFrame.GetNameInPropFile(name, ref inFile, ref file, ref material, ref same) == 0 && !string.IsNullOrWhiteSpace(file); shape.FromCatalogue |= catalogue; if (!own) material = actual;
                eMatType kind = default; int symmetry = 0; Ok(model.PropMaterial.GetTypeOAPI(material, ref kind, ref symmetry), "Read material " + material); ModelWriteGuard.Require(kind == eMatType.Steel, $"{material} is not structural steel");
                double fy = 0, fu = 0, a = 0, b = 0, c = 0, e = 0, f = 0, g = 0; int s = 0, h = 0; Ok(model.PropMaterial.GetOSteel_1(material, ref fy, ref fu, ref a, ref b, ref s, ref h, ref c, ref e, ref f, ref g), "Read strength of " + material);
                double Mm(double x) => Math.Round(x * mm, 6); bool isRolled = rolled ?? catalogue; return new(Mm(d), Mm(bt), Mm(tf), Mm(bb), Mm(tb), Mm(tw), Math.Round(fy * mpa, 6), isRolled, isRolled ? Mm(root) : 0);
            }
            eFramePropType main = default; Ok(model.PropFrame.GetTypeOAPI(shape.Name, ref main), "Read type of " + shape.Name);
            if (main != eFramePropType.Variable) { var s = One(shape.Name); shape._parts.Add((s, s, 1, true)); return shape; }
            int n = 0, colour = 0; string[] starts = [], ends = []; double[] lengths = []; int[] types = [], major = [], minor = []; string notes = "", guid = "", section = "";
            Ok(model.PropFrame.GetNonPrismatic(shape.Name, ref n, ref starts, ref ends, ref lengths, ref types, ref major, ref minor, ref colour, ref notes, ref guid), "Read taper of " + shape.Name);
            for (int i = 0; i < n; i++) { var a = One(starts[i]); var b = One(ends[i]); ModelWriteGuard.Require(a.Rolled == b.Rolled && a.Fy == b.Fy, $"{shape.Name} mixes steels or section types"); shape._parts.Add((a, b, types[i] == 1 ? lengths[i] : lengths[i] * mm, types[i] == 1)); }
            Ok(model.FrameObj.GetSectionNonPrismatic(id, ref section, ref shape._total, ref shape._start), "Read taper length of frame " + id); shape._total *= mm;
            bool automatic = false; double o1 = 0, o2 = 0, zone = 0; Ok(model.FrameObj.GetEndLengthOffset(id, ref automatic, ref o1, ref o2, ref zone), "Read end offsets of frame " + id); (shape._from, shape._to) = (o1 * mm, o2 * mm);
            return shape;
        }

        /// <summary>ETABS spreads a taper over the clear length, or over the longer length given with the assignment. Plate sizes vary in a straight line.</summary>
        internal SteelMember.Section At(double x, double length)
        {
            double all = _total > 0 ? _total : length - _from - _to, at = _total > 0 ? _start * _total + x : x - _from, spare = all - _parts.Where(p => !p.Share).Sum(p => p.Length), shares = _parts.Where(p => p.Share).Sum(p => p.Length), begin = 0;
            ModelWriteGuard.Require(all > 0 && spare >= -1 && (shares > 0 || spare < 1), $"The parts of {Name} do not fit its length.");
            foreach (var p in _parts)
            {
                double l = p.Share ? spare * p.Length / shares : p.Length; if (at > begin + l + .001 && p != _parts[^1]) { begin += l; continue; }
                double t = l <= 0 ? 0 : Math.Clamp((at - begin) / l, 0, 1); double Mix(double a, double b) => a + (b - a) * t;
                return p.A with { D = Mix(p.A.D, p.B.D), Bt = Mix(p.A.Bt, p.B.Bt), Tt = Mix(p.A.Tt, p.B.Tt), Bb = Mix(p.A.Bb, p.B.Bb), Tb = Mix(p.A.Tb, p.B.Tb), Tw = Mix(p.A.Tw, p.B.Tw), Root = Mix(p.A.Root, p.B.Root) };
            }
            throw new InvalidOperationException("Empty section.");
        }
    }
}
