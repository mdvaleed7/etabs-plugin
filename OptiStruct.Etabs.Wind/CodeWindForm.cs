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
    private readonly DataGridView _storeys = Grid(false), _rows = Grid(true), _loads = Grid(true), _motion = Grid(true), _cladding = Grid(true);
    private readonly TextBox _basis = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly ComboBox _code = List(110, Asce, Euro), _exposure = List(60, CodeWind.ExposureNames), _terrain = List(60, CodeWind.TerrainNames), _enclosure = List(120, CodeWind.Enclosed, CodeWind.Partly);
    private readonly NumericUpDown _ground, _speed, _vb, _kzt, _ke, _kd, _beta, _co, _delta, _fx, _fy, _ex, _ey, _service, _density, _mode, _calm, _limit, _panel, _parapet;
    private readonly CheckBox _across = new() { Text = "Across-wind estimate", AutoSize = true, Margin = new(7, 5, 1, 0) };
    private readonly TextBox _prefix = new() { Text = "W50_", Width = 80 };
    private readonly Button _apply = Action("Apply wind patterns to ETABS…"), _export = Action("Export…");
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private string? _file;
    private CodeWind.Result? _result;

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

        Control Field(string label, Control c, string only = "")
        {
            var l = new Label { Text = label, AutoSize = true, Margin = new(7, 7, 1, 0) };
            _controls.Controls.AddRange([l, c]); c.TextChanged += (_, _) => Clear();
            if (only != "") { void Show() => l.Visible = c.Visible = _code.Text == only; _code.SelectedIndexChanged += (_, _) => Show(); Show(); }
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
        _controls.Controls.Add(_across); _across.CheckedChanged += (_, _) => Clear();
        Field("Pattern prefix", _prefix);
        _storeys.CellValueChanged += (_, _) => Clear(); _code.SelectedIndexChanged += (_, _) => Clear();

        var read = Action("Read storeys from ETABS"); read.Enabled = true; read.Click += (_, _) => Guard(ReadModel);
        var calculate = Action("Calculate"); calculate.Enabled = true; calculate.Click += (_, _) => Guard(Calculate);
        var close = Action("Close"); close.Enabled = true; close.Click += (_, _) => Close();
        _apply.Click += (_, _) => Guard(Apply); _export.Click += (_, _) => { if (((_tabs.SelectedTab?.Controls[0] as DataGridView)?.DataSource ?? _loads.DataSource) is DataTable t) ScheduleExport.Save(this, t); };
        _bottom.Controls.AddRange([read, calculate, _apply, _export, close]);

        foreach (var (title, c) in new (string, Control)[] { ("Pressures", _rows), ("Loads for ETABS", _loads), ("Motion and across-wind", _motion), ("Cladding", _cladding), ("Basis and limits", _basis) }) { var page = new TabPage(title); page.Controls.Add(c); _tabs.TabPages.Add(page); }
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Size = new(1010, 460), SplitterDistance = 180 };
        split.Panel1.Controls.Add(_storeys); split.Panel2.Controls.Add(_tabs);
        Controls.AddRange([split, _controls, _status, _bottom]);
        UiTheme.Apply(this);
    }

    private void Clear()
    {
        _result = null; _apply.Enabled = _export.Enabled = false; _rows.DataSource = _loads.DataSource = _motion.DataSource = _cladding.DataSource = null; _basis.Clear();
    }

    private void Guard(Action run)
    {
        try { ModelWriteGuard.Require(_storeys.EndEdit(), "Finish editing the current cell."); run(); }
        catch (Exception ex) { _status.Text = ex.Message; MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void ReadModel()
    {
        Clear(); _file = null; _storeys.Rows.Clear();
        string file = _model.GetModelFilename(true);
        ModelWriteGuard.Require(_model.GetPresentUnits() == eUnits.kN_m_C, "Set the ETABS units to kN, m, C first.");
        double ground = (double)_ground.Value;
        foreach (var s in EtabsModelExtractor.ReadStories(_model, new WindSettings(), new StringBuilder(), ground))
        {
            double level = Math.Round(s.HeightAboveGroundM - ground, 4);
            _storeys.Rows.Add(s.Name, level, Math.Round(Math.Min(s.StoryHeightM, level), 4), Math.Round(s.WidthXM, 3), Math.Round(s.WidthYM, 3));
        }
        string note = "Enter the first frequencies.";
        if (_model.GetModelIsLocked() && DirectionSweep.SelectedModalCases(_model) is { Length: 1 } modal)
        {
            var (tx, ty, _) = SeismicReviewEngine.Fundamental(TallSetupNativeAudit.SeismicModes(_model, modal[0]));
            if (tx is > .02 && ty is > .02) { _fx.Value = (decimal)Math.Round(1 / tx.Value, 4); _fy.Value = (decimal)Math.Round(1 / ty.Value, 4); note = $"Frequencies read from {modal[0]}."; }
        }
        _file = file; _status.Text = $"Read {_storeys.Rows.Count} storeys. Widths are between the outer joints: add the facade. {note}";
    }

    private void Calculate()
    {
        Clear(); ModelWriteGuard.Require(_storeys.Rows.Count > 0, "Read the storeys first.");
        double Cell(DataGridViewRow r, int i) => double.TryParse(r.Cells[i].Value?.ToString(), NumberStyles.Float, CultureInfo.CurrentCulture, out double v) ? v : throw new ArgumentException($"Check {_storeys.Columns[i].HeaderText} for {r.Cells[0].Value}.");
        var storeys = _storeys.Rows.Cast<DataGridViewRow>().Select(r => new CodeWind.Storey(r.Cells[0].Value!.ToString()!, Cell(r, 1), Cell(r, 2), Cell(r, 3), Cell(r, 4))).ToArray();
        CodeWind.Sway x = new((double)_fx.Value, (double)_ex.Value), y = new((double)_fy.Value, (double)_ey.Value);
        CodeWind.Asce? us = _code.Text == Asce ? new((double)_speed.Value, _exposure.Text, (double)_kzt.Value, (double)_ke.Value, (double)_kd.Value, (double)_beta.Value) : null;
        CodeWind.Euro? eu = us == null ? new((double)_vb.Value, _terrain.Text, (double)_co.Value, (double)_delta.Value) : null;
        var result = us != null ? CodeWind.American(storeys, us, x, y) : CodeWind.European(storeys, eu!, x, y);
        var (extra, findings) = CodeWind.Motion(result, us, eu, x, y, new(_across.Checked, (double)_service.Value, (double)_density.Value, (double)_mode.Value, (double)_calm.Value, (double)_limit.Value));
        var panels = us != null ? CodeWind.AmericanCladding(result, us, (double)_panel.Value, (double)_parapet.Value, _enclosure.Text) : CodeWind.EuropeanCladding(result, eu!, (double)_panel.Value, (double)_parapet.Value);
        result = result with { Patterns = [.. result.Patterns, .. extra], Notes = [.. result.Notes, .. extra.Length == 0 ? [] : new[] { "Patterns starting with A or V are across-wind forces. Combine each one, with both signs, with the full along-wind pattern of the same wind direction." },
            "Cladding pressures are for panels and their fixings, not for the frame." + (us != null && result.X.H <= 18.3 ? " Roof cladding of buildings up to 18.3 m (Figure 30.3-2) is not covered." : "")] };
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
        if (MessageBox.Show(this, $"Create {_result!.Patterns.Length} wind patterns and linear cases in {_file}?\r\nThe forces act at the middle of each floor's plan, on its diaphragm, and are read back. Save a backup first.",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _apply.Enabled = false; var log = new StringBuilder(); var levels = _result.X.Rows.ToDictionary(r => r.Storey, r => r.Level);
        new EtabsLoadApplier(_model, log).ApplyStoreyLoads(_file!, (double)_ground.Value, [.. _result.Patterns.Select(p => (prefix + p.Name, p.Loads.Select(l => (l.Storey, levels[l.Storey], l.Fx, l.Fy, l.Mz)).ToArray()))]);
        _status.Text = $"{_result.Patterns.Length} wind patterns written and read back. Use them with both signs in the combinations.";
        MessageBox.Show(this, _status.Text, Text);
    }
}
