using System.Data;
using System.Globalization;
using System.Text;
using EtabsWindAutomation;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>Storey wind forces to ASCE/SEI 7-22 or EN 1991-1-4 from the open model, written as User Loads after a preview.</summary>
internal sealed class CodeWindForm : Form
{
    internal const string Asce = "ASCE/SEI 7-22", Euro = "EN 1991-1-4";
    private readonly cSapModel _model;
    private readonly FlowLayoutPanel _controls = new() { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 4, 0, 4) };
    private readonly FlowLayoutPanel _bottom = new() { AutoSize = true, Dock = DockStyle.Bottom, Padding = new Padding(0, 6, 0, 2) };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 34, ForeColor = Color.DimGray, TextAlign = ContentAlignment.MiddleLeft, Text = "1. Read the storeys   2. Check the inputs and calculate   3. Review and apply" };
    private readonly DataGridView _storeys = Grid(false), _rows = Grid(true), _loads = Grid(true), _motion = Grid(true), _cladding = Grid(true), _roofs = Grid(true), _around = Grid(false), _data = Grid(false), _brief = Grid(true);
    private readonly TextBox _basis = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly ComboBox _code = List(110, Asce, Euro), _exposure = List(60, CodeWind.ExposureNames), _terrain = List(60, CodeWind.TerrainNames), _enclosure = List(120, CodeWind.Enclosed, CodeWind.Partly), _shape = List(120, CodeWind.ShapeNames);
    private readonly NumericUpDown _ground, _speed, _vb, _kzt, _ke, _kd, _beta, _co, _delta, _fx, _fy, _ex, _ey, _service, _density, _mode, _calm, _limit, _panel, _parapet, _average, _spin, _gyration, _notchX, _notchY;
    private readonly CheckBox _across = new() { Text = "Across-wind estimate", AutoSize = true, Margin = new(7, 5, 1, 0) }, _uplift = new() { Text = "Roof uplift patterns", AutoSize = true, Margin = new(7, 5, 1, 0) };
    private readonly TextBox _prefix = new() { Text = "W50_", Width = 80 };
    private readonly Button _apply = Action("Apply wind patterns to ETABS…"), _export = Action("Export…");
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private string? _file;
    private CodeWind.Result? _result;
    private double _filled;
    private (string Name, CodeWind.Direction Wind, int Sign, CodeWind.Patch[] Zones)[] _roof = [];

    private static DataGridView Grid(bool readOnly) => new()
    {
        Dock = DockStyle.Fill, ReadOnly = readOnly, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells, BackgroundColor = Color.White
    };
    private static ComboBox List(int width, params string[] items) { var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width }; c.Items.AddRange(items); c.SelectedIndex = 0; return c; }
    private static Button Action(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(90, 32), Enabled = false };

    internal CodeWindForm(cSapModel model)
    {
        _model = model;
        Text = "Wind loads to ASCE 7-22 or EN 1991-1-4"; Size = new Size(1160, 780); MinimumSize = new Size(960, 620); Padding = new Padding(12); StartPosition = FormStartPosition.CenterParent;
        foreach (string h in new[] { "Storey", "Level above ground m", "Storey height m", "Width X m", "Width Y m" }) _storeys.Columns.Add(h, h);
        for (int i = 0; i < 3; i++) _storeys.Columns[i].ReadOnly = true; // levels come from the model; widths can include the facade

        foreach (string h in new[] { "X from our centre m", "Y from our centre m", "Height m", "Larger plan size m" }) _around.Columns.Add(h, h); _around.AllowUserToAddRows = _around.AllowUserToDeleteRows = true;
        foreach (string h in new[] { "Component", "σCM", "CM(f) design", "CM(f) service", "or test moment kNm", "or test peak milli-g" }) _data.Columns.Add(h, h); _data.Columns[0].ReadOnly = true;
        foreach (string r in new[] { "Wind X, across", "Wind X, twisting", "Wind Y, across", "Wind Y, twisting", "Wind X, along (test moment only)", "Wind Y, along (test moment only)" }) _data.Rows.Add(r);

        Control Field(string label, Control c, string only = "")
        {
            var l = new Label { Text = label, AutoSize = true, Margin = new(7, 7, 1, 0) };
            var pair = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0) }; pair.Controls.AddRange([l, c]); _controls.Controls.Add(pair); c.TextChanged += (_, _) => Clear();
            if (only != "") { void Show() => pair.Visible = _code.Text == only; _code.SelectedIndexChanged += (_, _) => Show(); Show(); }
            return c;
        }
        NumericUpDown Number(string label, decimal value, decimal min, decimal max, int places, string only = "")
        {
            var n = new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = places, Value = value, Width = 72, Increment = places == 0 ? 1 : .05m };
            n.ValueChanged += (_, _) => Clear(); return (NumericUpDown)Field(label, n, only);
        }
        Field("Code", _code);
        _ground = Number("Ground level in ETABS m", 0, -100, 1000, 3);
        _speed = Number("Basic speed V, 3-second gust m/s", 0, 0, 120, 2, Asce); Field("Exposure", _exposure, Asce); _exposure.SelectedIndex = 1;
        _kzt = Number("Kzt", 1, 1, 10, 2, Asce); _ke = Number("Ke", 1, .5m, 1.2m, 2, Asce); _kd = Number("Kd", .85m, .85m, 1, 2, Asce); _beta = Number("Damping ratio", .01m, .005m, .05m, 3, Asce);
        _vb = Number("Speed vb, 10-minute mean m/s", 0, 0, 80, 2, Euro); Field("Terrain", _terrain, Euro); _terrain.SelectedIndex = 2;
        _co = Number("Orography co", 1, 1, 2, 2, Euro); _delta = Number("Logarithmic decrement", .1m, .02m, .5m, 3, Euro);
        _fx = Number("First frequency X Hz", 0, 0, 50, 4); _fy = Number("Y Hz", 0, 0, 50, 4);
        _ex = Number("Shear centre to mass centre, wind X m", 0, 0, 100, 2, Asce); _ey = Number("wind Y m", 0, 0, 100, 2, Asce);
        _service = Number("Service speed for comfort m/s", 0, 0, 80, 2); _density = Number("Building density kg/m³", 0, 0, 800, 0); _mode = Number("Mode shape exponent", 1, .5m, 2.5m, 2);
        _calm = Number("Damping for comfort", .01m, .003m, .05m, 3); _limit = Number("Acceleration limit milli-g", 0, 0, 100, 1);
        _panel = Number("Cladding panel area m²", 2, .1m, 1000, 2); _parapet = Number("Parapet m", 0, 0, 10, 2); Field("Enclosure", _enclosure, Asce);
        Field("Plan shape", _shape); _notchX = Number("Inner corner X m", 0, 0, 300, 2); _notchY = Number("Inner corner Y m", 0, 0, 300, 2); _average = Number("Average height around m", 0, 0, 500, 1, Euro); _spin = Number("Twisting frequency Hz", 0, 0, 50, 4); _gyration = Number("Radius of gyration m", 0, 0, 200, 2);
        foreach (var box in new[] { _across, _uplift }) { _controls.Controls.Add(box); box.CheckedChanged += (_, _) => Clear(); }
        Field("Pattern prefix", _prefix);
        foreach (var g in new[] { _storeys, _around, _data }) g.CellValueChanged += (_, _) => Clear(); _around.RowsRemoved += (_, _) => Clear(); _code.SelectedIndexChanged += (_, _) => Clear();

        var read = Action("Read storeys from ETABS"); read.Enabled = true; read.Click += (_, _) => Guard(ReadModel);
        var calculate = Action("Calculate"); calculate.Enabled = true; calculate.Click += (_, _) => Guard(Calculate);
        var close = Action("Close"); close.Enabled = true; close.Click += (_, _) => Close();
        _apply.Click += (_, _) => Guard(Apply); _export.Click += (_, _) => { if (((_tabs.SelectedTab?.Controls[0] as DataGridView)?.DataSource ?? _loads.DataSource) is DataTable t) ScheduleExport.Save(this, t); };
        _bottom.Controls.AddRange([read, calculate, _apply, _export, close]);

        foreach (var (title, c) in new (string, Control)[] { ("Pressures", _rows), ("Loads for ETABS", _loads), ("Motion and across-wind", _motion), ("Cladding", _cladding), ("Roof uplift", _roofs), ("Neighbours", _around), ("Wind tunnel data", _data), ("Wind tunnel brief", _brief), ("Basis and limits", _basis) }) { var page = new TabPage(title); page.Controls.Add(c); _tabs.TabPages.Add(page); }
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Size = new(1010, 460), SplitterDistance = 180 };
        split.Panel1.Controls.Add(_storeys); split.Panel2.Controls.Add(_tabs);
        Controls.AddRange([split, _controls, _status, _bottom]);
        UiTheme.Apply(this);
    }

    private void Clear()
    {
        _result = null; _apply.Enabled = _export.Enabled = false; _rows.DataSource = _loads.DataSource = _motion.DataSource = _cladding.DataSource = _roofs.DataSource = _brief.DataSource = null; _roof = []; _basis.Clear();
    }

    private void Guard(Action run)
    {
        try { ModelWriteGuard.Require(_storeys.EndEdit() && _around.EndEdit() && _data.EndEdit(), "Finish editing the current cell."); run(); }
        catch (Exception ex) { _status.Text = ex.Message; MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void ReadModel()
    {
        Clear(); _file = null; _filled = 0; _storeys.Rows.Clear();
        string file = _model.GetModelFilename(true);
        ModelWriteGuard.Require(_model.GetPresentUnits() == eUnits.kN_m_C, "Set the ETABS units to kN, m, C first.");
        double ground = (double)_ground.Value;
        foreach (var s in EtabsModelExtractor.ReadStories(_model, new WindSettings(), new StringBuilder(), ground))
        {
            double level = Math.Round(s.HeightAboveGroundM - ground, 4);
            _storeys.Rows.Add(s.Name, level, Math.Round(Math.Min(s.StoryHeightM, level), 4), Math.Round(s.WidthXM, 3), Math.Round(s.WidthYM, 3));
        }
        // How much of its own rectangle the roof and a middle floor fill: a guard against plans that are not rectangles.
        string plan = ""; int count = _storeys.Rows.Count;
        try { _filled = new[] { 0, count / 2 }.Where(i => i < count).Distinct().Select(i => Filled(_storeys.Rows[i].Cells[0].Value!.ToString()!)).Where(v => v > 0).DefaultIfEmpty(0).Min(); } catch (InvalidOperationException ex) { plan = " Plan shape not read: " + ex.Message; }
        if (_filled is > 0 and < .95) plan = $" The floors fill {_filled * 100:0} % of their rectangle: choose the plan shape.";
        string note = "Enter the first frequencies.";
        if (_model.GetModelIsLocked() && DirectionSweep.SelectedModalCases(_model) is { Length: 1 } modal)
        {
            var (tx, ty, _) = SeismicReviewEngine.Fundamental(TallSetupNativeAudit.SeismicModes(_model, modal[0]));
            if (tx is > .02 && ty is > .02) { _fx.Value = (decimal)Math.Round(1 / tx.Value, 4); _fy.Value = (decimal)Math.Round(1 / ty.Value, 4); note = $"Frequencies read from {modal[0]}."; }
        }
        _file = file; _status.Text = $"Read {_storeys.Rows.Count} storeys. Widths are between the outer joints: add the facade. {note}{plan}";
    }

    private double Filled(string storey)
    {
        var floors = EtabsLoadApplier.FloorsOn(_model, storey); if (floors.Length == 0) return 0; var all = floors.SelectMany(f => f.Corners).ToArray();
        return floors.Sum(f => CodeWind.PlanArea(f.Corners)) / ((all.Max(c => c.X) - all.Min(c => c.X)) * (all.Max(c => c.Y) - all.Min(c => c.Y)));
    }

    private static double Entry(DataGridView g, DataGridViewRow r, int i, bool blank) => r.Cells[i].Value?.ToString()?.Trim() is not { Length: > 0 } t ? blank ? 0 : throw new ArgumentException($"Enter {g.Columns[i].HeaderText}.") : double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out double v) && double.IsFinite(v) ? v : throw new ArgumentException($"Check {g.Columns[i].HeaderText}.");

    private void Calculate()
    {
        Clear(); ModelWriteGuard.Require(_storeys.Rows.Count > 0, "Read the storeys first.");
        double Cell(DataGridViewRow r, int i) => double.TryParse(r.Cells[i].Value?.ToString(), NumberStyles.Float, CultureInfo.CurrentCulture, out double v) ? v : throw new ArgumentException($"Check {_storeys.Columns[i].HeaderText} for {r.Cells[0].Value}.");
        var storeys = _storeys.Rows.Cast<DataGridViewRow>().Select(r => new CodeWind.Storey(r.Cells[0].Value!.ToString()!, Cell(r, 1), Cell(r, 2), Cell(r, 3), Cell(r, 4))).ToArray();
        CodeWind.Sway x = new((double)_fx.Value, (double)_ex.Value), y = new((double)_fy.Value, (double)_ey.Value);
        CodeWind.Asce? us = _code.Text == Asce ? new((double)_speed.Value, _exposure.Text, (double)_kzt.Value, (double)_ke.Value, (double)_kd.Value, (double)_beta.Value) : null;
        CodeWind.Euro? eu = us == null ? new((double)_vb.Value, _terrain.Text, (double)_co.Value, (double)_delta.Value) : null;
        var site = new CodeWind.Site([.. _around.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).Select(r => new CodeWind.Neighbour(Entry(_around, r, 0, false), Entry(_around, r, 1, false), Entry(_around, r, 2, false), Entry(_around, r, 3, false)))], _shape.Text, (double)_average.Value, (double)_notchX.Value, (double)_notchY.Value);
        CodeWind.Measured Data(int i) { double V(int c) => Entry(_data, _data.Rows[i], c, true) is >= 0 and var v ? v : throw new ArgumentException("The wind tunnel data must be positive."); return new(V(1), V(2), V(3), V(4), V(5)); }
        var data = new CodeWind.Tunnel(Data(0), Data(1), Data(2), Data(3), (double)_spin.Value, (double)_gyration.Value, Data(4).Moment, Data(5).Moment);
        ModelWriteGuard.Require(new[] { Data(4), Data(5) }.All(d => d with { Moment = 0 } == new CodeWind.Measured()), "Along the wind only the test moment is used.");
        var tall = new CodeWind.Tall(_across.Checked, (double)_service.Value, (double)_density.Value, (double)_mode.Value, (double)_calm.Value, (double)_limit.Value, data);
        var result = us != null ? CodeWind.American(storeys, us, x, y, site) : CodeWind.European(storeys, eu!, x, y, site);
        if (eu != null) eu = eu with { Raised = site.Around.Select(n => CodeWind.NearTall(n, result.X.H, site.Average)).DefaultIfEmpty(0).Max() };
        var (extra, findings) = CodeWind.Motion(result, us, eu, x, y, tall, site); findings = [.. CodeWind.Surroundings(result, site, eu, _filled), .. findings];
        var why = CodeWind.TunnelReasons(result, site, findings, new[] { x.Frequency, y.Frequency, data.Frequency > 0 ? data.Frequency : double.MaxValue }.Min(), eu); findings = [new("both", "Wind tunnel test", "", why.Length > 0 ? string.Join("; ", why) : "no reason found by these checks", why.Length > 0 ? "NEEDED" : CodeWind.NotNeeded, "judgement of this window; see the tab Wind tunnel brief"), .. findings];
        var brief = new DataTable("Wind tunnel brief"); brief.Columns.Add("Item"); brief.Columns.Add("Value"); foreach (var (item, value) in CodeWind.Brief(result, site, us, eu, x, y, tall, why)) brief.Rows.Add(item, value); _brief.DataSource = brief;
        var panels = us != null ? CodeWind.AmericanCladding(result, us, (double)_panel.Value, (double)_parapet.Value, _enclosure.Text) : CodeWind.EuropeanCladding(result, eu!, (double)_panel.Value, (double)_parapet.Value);
        result = result with { Patterns = [.. result.Patterns, .. extra], Notes = [.. result.Notes, .. extra.Length == 0 ? [] : new[] { "Patterns starting with A or V are across-wind forces, T twisting, N and K the bound for inner corners. In the combination window give them the role Across or twisting wind: they join the full along-wind pattern of the same direction with every sign. Use the factors of a wind tunnel report instead where there is one." },
            "Cladding pressures are for panels and their fixings, not for the frame.", .. _uplift.Checked ? new[] { "Patterns starting with R are the roof pressure for wind towards +X (RXP), -X (RXN), +Y (RYP) and -Y (RYN), with the internal pressure. Their sign must not be reversed. In the combination window give them the role Roof wind, one way: each one joins the wall wind that blows the same way." } : []] };
        if (_uplift.Checked)
        {
            double lengthX = storeys[0].WidthX, lengthY = storeys[0].WidthY;
            foreach (var (d, along, wide, name) in new[] { (result.X, lengthX, lengthY, "RX"), (result.Y, lengthY, lengthX, "RY") })
            {
                var zones = us != null ? CodeWind.AmericanRoof(d, us, along, wide, _enclosure.Text) : CodeWind.EuropeanRoof(d, eu!, along, wide, (double)_parapet.Value); _roof = [.. _roof, (name + "P", d, 1, zones), (name + "N", d, -1, zones)];
            }
            var roofs = new DataTable(_code.Text + " roof uplift"); foreach (string h in new[] { "Wind", "Zone", "From windward edge m", "To m", "Across, from m", "To m ", "Net kN/m² (up is negative)", "Force kN" }) roofs.Columns.Add(h);
            foreach (var r in _roof.Where(r => r.Sign > 0)) foreach (var z in r.Zones) roofs.Rows.Add("along " + r.Wind.Name, z.Zone, $"{z.From:0.##}", $"{z.To:0.##}", $"{z.Left:0.##}", $"{z.Right:0.##}", $"{z.Net:0.###}", $"{z.Net * (z.To - z.From) * (z.Right - z.Left):0.#}"); _roofs.DataSource = roofs;
        }
        var motion = new DataTable(_code.Text + " motion and across-wind"); foreach (string h in new[] { "Wind", "Check", "Required", "Provided", "Status", "Basis" }) motion.Columns.Add(h);
        foreach (var f in findings) motion.Rows.Add(f.Wind, f.Check, f.Required, f.Provided, f.Status, f.Basis);
        var cladding = new DataTable(_code.Text + " cladding pressures"); foreach (string h in new[] { "Zone", "Where", "Level m", "Pressure kN/m²", "Suction kN/m²", "Basis" }) cladding.Columns.Add(h);
        foreach (var p in panels) cladding.Rows.Add(p.Zone, p.Where, $"{p.Level:0.###}", $"{p.Pressure:0.###}", $"{p.Suction:0.###}", p.Basis);
        var rows = new DataTable(_code.Text + " wind pressures"); foreach (string h in new[] { "Wind", "Storey", "Level m", "Wall area m²", "Pressure q kN/m²", "Net pressure kN/m²", "Force kN" }) rows.Columns.Add(h);
        foreach (var d in new[] { result.X, result.Y }) foreach (var r in d.Rows) rows.Rows.Add(d.Name, r.Storey, $"{r.Level:0.###}", $"{r.Area:0.##}", $"{r.Q:0.####}", $"{r.Pressure:0.####}", $"{r.Force:0.##}");
        var loads = new DataTable(_code.Text + " storey wind loads"); foreach (string h in new[] { "Pattern", "Meaning", "Storey", "FX kN", "FY kN", "MZ kNm" }) loads.Columns.Add(h);
        foreach (var p in result.Patterns) foreach (var l in p.Loads) loads.Rows.Add(_prefix.Text.Trim() + p.Name, p.Meaning, l.Storey, $"{l.Fx:0.##}", $"{l.Fy:0.##}", $"{l.Mz:0.##}");
        _rows.DataSource = rows; _loads.DataSource = loads; _motion.DataSource = motion; _cladding.DataSource = cladding;
        _basis.Text = string.Join("\r\n", [.. result.X.Basis, $"Base shear {result.X.Shear:0.#} kN", "", .. result.Y.Basis, $"Base shear {result.Y.Shear:0.#} kN", "", .. result.Notes]);
        SessionReportStore.RecordModuleRun("12  Wind loads", loads);
        _result = result; _export.Enabled = true;
        _apply.Enabled = _file != null && EtabsLoadApplier.CanTarget(_model, _file);
        _status.Text = $"Base shear {result.X.Shear:0.#} kN along X, {result.Y.Shear:0.#} kN along Y. {findings.Count(f => f.Status == CodeWind.Fail)} motion checks fail, {findings.Count(f => f.Status == CodeWind.NotChecked)} not checked. " + (_apply.Enabled ? "Review the loads before applying." : "Preview only: applying needs the same saved, unlocked model in kN, m, C.");
    }

    private void Apply()
    {
        ModelWriteGuard.Require(_result != null && _file != null, "Calculate first."); string prefix = _prefix.Text.Trim();
        ModelWriteGuard.Require(prefix.Length is > 0 and <= 20 && prefix.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'), "Use 1 to 20 letters, digits, underscores or hyphens for the prefix.");
        var roof = RoofLoads(prefix); var applier = new EtabsLoadApplier(_model, new StringBuilder()); applier.ReserveNames(_result!.Patterns.Select(p => prefix + p.Name).Concat(roof.Select(r => r.Name)));
        if (MessageBox.Show(this, $"Create {_result!.Patterns.Length + roof.Length} wind patterns and linear cases in {_file}?\r\nThe forces act at the middle of each floor's plan, on its diaphragm{(roof.Length > 0 ? ", and the roof pressures on the roof slabs" : "")}. All are read back. Save a backup first.",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _apply.Enabled = false; var log = new StringBuilder(); var levels = _result.X.Rows.ToDictionary(r => r.Storey, r => r.Level);
        new EtabsLoadApplier(_model, log).ApplyStoreyLoads(_file!, (double)_ground.Value, [.. _result.Patterns.Select(p => (prefix + p.Name, p.Loads.Select(l => (l.Storey, levels[l.Storey], l.Fx, l.Fy, l.Mz)).ToArray()))]);
        if (roof.Length > 0) new EtabsLoadApplier(_model, log).ApplyRoofLoads(_file!, roof);
        _status.Text = $"{_result.Patterns.Length + roof.Length} wind patterns written and read back. In the combination window give wall patterns the role Wind{(_result.Patterns.Any(p => p.Name.Length == 2 && p.Name[0] is 'A' or 'V' or 'T' or 'N' or 'K') ? ", A, V, T, N and K patterns the role Across or twisting wind" : "")}{(roof.Length > 0 ? ", roof patterns the role Roof wind, one way" : "")}.";
        MessageBox.Show(this, _status.Text, Text);
    }

    /// <summary>One upward value for each roof slab, averaged over the zones it covers.</summary>
    private (string Name, (string Area, double Up)[] Loads)[] RoofLoads(string prefix)
    {
        if (_roof.Length == 0) return []; string storey = _result!.X.Rows[0].Storey; var floors = EtabsLoadApplier.FloorsOn(_model, storey); ModelWriteGuard.Require(floors.Length > 0, $"{storey} has no slabs for the roof pressure. Nothing was written.");
        var all = floors.SelectMany(f => f.Corners).ToArray(); double x0 = all.Min(c => c.X), x1 = all.Max(c => c.X), y0 = all.Min(c => c.Y), y1 = all.Max(c => c.Y), cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
        ModelWriteGuard.Require(floors.Sum(f => CodeWind.PlanArea(f.Corners)) <= 1.02 * (x1 - x0) * (y1 - y0), $"Slabs overlap on {storey}. Nothing was written.");
        return [.. _roof.Select(r =>
        {
            bool x = r.Wind.Name == "X"; double length = r.Zones.Max(z => z.To);
            return (prefix + r.Name, floors.Select(f => (f.Name, -CodeWind.OnPanel([.. f.Corners.Select(c => (length / 2 + r.Sign * (x ? c.X - cx : c.Y - cy), x ? c.Y - cy : c.X - cx))], r.Zones).Mean)).ToArray());
        })];
    }
}
