using System.Data;
using ETABSv1;
using static CSiNET8PluginExample1.SeismicReviewEngine;
using static CSiNET8PluginExample1.AnalysisTables;

namespace CSiNET8PluginExample1;

internal sealed partial class SeismicReviewForm : Form
{
    private readonly cSapModel _model;
    private readonly int _step;
    private (Mode[] Modes, ReportSource Source, int Pages, string Status)? _participation;
    private string _shapeStatus = "";
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 65, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button _compute = new() { Text = "Review", AutoSize = true, Enabled = false };
    private readonly Button _export = new() { Text = "Export active table…", AutoSize = true, Enabled = false };
    private readonly ComboBox _modal = Choice(), _modalTop = Choice(), _load = Choice(), _floor = Choice(), _scope = Choice(), _direction = Choice("X", "Y"),
        _zone = Choice("II", "III", "IV", "V"), _sx = Systems(), _sy = Systems();
    private readonly TextBox _eccX = new(){Width=130,PlaceholderText="Exact X target names"}, _eccY = new(){Width=130,PlaceholderText="Exact Y target names"};
    private readonly ComboBox _eccSide = Choice("Both candidates","First candidate","Second candidate");
    private readonly NumericUpDown _height = Number(0, 0, 3000), _dx = Number(0), _dy = Number(0),
        _area = Number(0), _ratio = Number(4, 1, 100), _target = Number(2, 0, 100), _rotation = Number(5, 0, 100),
        _limit = Number(1.5m, 1, 3), _drift = Number(250, 1), _displacement = Number(250, 1), _shape = Number(1, 1, 9999, 0);
    private readonly NumericUpDown _driftTolerance=Number(.001m,.001m,50,3);
    private readonly CheckBox _driftToleranceReviewed=new(){Text="Reviewed nondefault XY tolerance",AutoSize=true};
    private readonly ComboBox _signedFrame=Choice("Unreviewed","+1","-1"),_signedPier=Choice("Unreviewed","+1","-1"),_signedStory=Choice("Unreviewed","+1","-1");
    private readonly TextBox _signedBasis=new(){Width=250,PlaceholderText="Independent sign mapping basis"};
    private readonly CheckBox _pair = new() { Text = "Pair sections", AutoSize = true, Checked = true },
        _classify = new() { Text = "Reclassify by L/t", AutoSize = true };
    private GravityInventory.Floor[] _stories = [];
    private GravityUnits _units;
    private eUnits _display;
    private string _file = "";
    private double _base;
    private double Cut => _floor.SelectedIndex <= 0 ? _base : _stories[_floor.SelectedIndex - 1].ElevationM;
    private bool AlongX => _direction.SelectedIndex == 0;

    private static ComboBox Choice(params string[] values)
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 142 };
        if (values.Length > 0) { c.Items.AddRange(values); c.SelectedIndex = 0; }
        return c;
    }

    private static ComboBox Systems() => Choice("Bare RC frame", "Composite frame", "Steel frame", "Structural walls", "General");

    private static NumericUpDown Number(decimal value, decimal min = 0, decimal max = 10000000, int places = 2) =>
        new() { Minimum = min, Maximum = max, DecimalPlaces = places, Value = value, Width = 95, Increment = places == 0 ? 1 : .1m };

    internal SeismicReviewForm(cSapModel model, int step)
    {
        _model = model;
        _step = step;
        Text = step switch
        {
            0 => "Diaphragm centres and eccentricities", 4 => "Modal participation and shapes",
            5 => "Approximate periods", 8 => "Torsional response", 9 => "Drift and displacement",
            10 => "Column and pier shear share", 11 => "Wall plan density", _ => throw new ArgumentOutOfRangeException(nameof(step))
        };
        Size = new(1220, 735);
        MinimumSize = new(905, 525);
        StartPosition = FormStartPosition.CenterParent;
        Padding = new(12);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new(0, 0, 0, 8) };
        var read = new Button { Text = "Reload ETABS", AutoSize = true };
        bar.Controls.AddRange([read, _compute, _export]);
        void Field(string label, Control control)
        {
            if (label.Length > 0) bar.Controls.Add(new Label { AutoSize = true, Text = label, Margin = new(9, 8, 0, 0) });
            bar.Controls.Add(control);
            bool shapeOnly = step == 4 && (control == _shape || control == _scope);
            if (control is ComboBox c) c.SelectedIndexChanged += (_, _) => ResetResults(shapeOnly);
            if (control is NumericUpDown n) n.ValueChanged += (_, _) => ResetResults(shapeOnly);
            if (control is CheckBox b) b.CheckedChanged += (_, _) => ResetResults();
        }
        _zone.SelectedIndex = step == 4 ? 2 : 1;
        if (step is 4 or 5) Field("Modal case", _modal);
        if (step is 8 or 9 or 10) { Field("Output case", _load); Field("Axis", _direction); }
        if (step is 4 or 5 or 9 or 10 or 11) Field(step == 10 ? "Storey" : "Base", _floor);
        if (step is 0 or 4 or 8) Field(step == 4 ? "Shape plan" : "Storey", _scope);
        if (step==0)
        {
            Field("X targets (comma-separated)",_eccX);Field("Y targets",_eccY);Field("Export side",_eccSide);
            _eccX.TextChanged+=(_,_)=>ResetResults();_eccY.TextChanged+=(_,_)=>ResetResults();
        }
        if (step == 4) bar.SetFlowBreak(_scope, true);
        if (step is 4 or 11) Field("Zone", _zone);
        if (step == 4) Field("Top", _modalTop);
        if (step is 4 or 5) Field("Height (m) • 0 auto", _height);
        if (step == 4)
        {
            Field("Rotation (%)", _rotation);
            Field("Shape mode", _shape);
            var show = new Button { AutoSize = true, Text = "Read shape" };
            show.Click += (_, _) => Run(ReadShape, shapeOnly: true);
            bar.Controls.Add(show);
        }
        if (step == 5) { Field("System X", _sx); Field("System Y", _sy); }
        if (step==5)
        {
            Field("X span (m) • 0 auto", _dx);
            Field("Y span (m) • 0 auto", _dy);
        }
        // Torsion tool uses exact concurrent typed diaphragm edge drift, without unreviewed code thresholds.
        if (step == 9) { Field("Drift h /", _drift); Field("Movement H /", _displacement);
            Field("XY pair tol. (mm)",_driftTolerance);Field("",_driftToleranceReviewed);
            _driftTolerance.ValueChanged+=(_,_)=>_driftToleranceReviewed.Checked=false; }
        if(step==10){Field("Frame bottom sign",_signedFrame);Field("Pier bottom sign",_signedPier);Field("Story bottom sign",_signedStory);Field("Reviewed sign basis",_signedBasis);_signedBasis.TextChanged+=(_,_)=>ResetResults();}
        if (step == 10) Field("", _classify);
        if (step is 10 or 11) Field("L/t", _ratio);
        if (step == 11) { Field("Floor area (m²) • 0 auto", _area); Field("Reference (%)", _target); }
        Controls.AddRange([_tabs, _status, bar]);
        _tabs.SelectedIndexChanged += (_, _) =>
        {
            _export.Enabled = _tabs.SelectedTab?.Tag is DataTable;
            if (_participation is { } review)
                _status.Text = _tabs.SelectedIndex < review.Pages ? review.Status : _shapeStatus;
        };
        Shown += (_, _) => Run(Reload);
        read.Click += (_, _) => Run(Reload);
        _compute.Click += (_, _) => Run(Calculate);
        _export.Click += (_, _) =>
        {
            if (_tabs.SelectedTab?.Tag is DataTable data) ScheduleExport.Save(this, data);
        };
        UiTheme.Apply(this);
    }

    private void ReadShape()
    {
        int start = _tabs.TabCount;
        var source = ReportSource.Read(_model);
        var at = DateTimeOffset.UtcNow;
        Shape();
        // A different analysis can have the same filename, units and modal case name.
        if (_participation is { } review && (source != review.Source ||
            !TallSetupNativeAudit.SeismicModes(_model, _modal.Text).SequenceEqual(review.Modes)))
            throw new InvalidDataException("Modal results changed. Review participation again.");
        var after = ReportSource.Read(_model);
        _shapeStatus = $"{_modal.Text} • mode {_shape.Value} • {_scope.Text}. {_status.Text}";
        foreach (TabPage page in _tabs.TabPages.Cast<TabPage>().Skip(start))
            if (page.Tag is DataTable data) ReportSource.Stamp(data, source, after, at, _shapeStatus);
        if (_tabs.SelectedIndex < start) _tabs.SelectedIndex = start;
        _status.Text = _shapeStatus;
    }

    private void ResetResults(bool shapeOnly = false)
    {
        if (!shapeOnly) _participation = null;
        _shapeStatus = "";
        int keep = _participation?.Pages ?? 0;
        if (keep > 0 && _tabs.SelectedIndex >= keep) _tabs.SelectedIndex = 0;
        while (_tabs.TabCount > keep) _tabs.TabPages[_tabs.TabCount - 1].Dispose();
        _export.Enabled = _tabs.SelectedTab?.Tag is DataTable;
        _status.Text = _participation?.Status ?? "Review the settings, then calculate. Existing ETABS output filters apply.";
    }

    private void Run(Action action, bool shapeOnly = false)
    {
        ResetResults(shapeOnly);
        try
        {
            UseWaitCursor = true;
            action();
            if (_model.GetPresentUnits() != _display || _model.GetModelFilename() != _file)
                throw new InvalidOperationException("ETABS model or units changed. Reload ETABS.");
            _export.Enabled = _tabs.SelectedTab?.Tag is DataTable;
        }
        catch (Exception ex)
        {
            ResetResults();
            _status.Text = ex.Message;
        }
        finally { UseWaitCursor = false; }
    }

    private void ShowTable(string name, DataTable table)
    {
        if (table.Rows.Count == 0) throw new InvalidDataException($"No {name} results. Check ETABS output filters.");
        string basis = _step is 8 or 9 or 10 ? $"{_load.Text} {_direction.Text}" : "";
        string level = _step is 0 or 8 ? _scope.Text : _step != 4 ? _floor.Text :
            _height.Value > 0 ? $"H {_height.Value} m (manual)" : $"{_floor.Text} to {_modalTop.Text}";
        table.TableName = $"{Path.GetFileName(_file)} • {Text} • {basis} {_modal.Text} {level} • {table.TableName} • preliminary";
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, DataSource = table,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            DefaultCellStyle = new DataGridViewCellStyle { Format = name == "ETABS ratios" ? "G12" : "G8" } };
        if (_step == 4)
        {
            grid.BackgroundColor = Color.White;
            if (name == "Indicators") grid.CellFormatting += (_, e) =>
            {
                if (e.ColumnIndex < 0 || grid.Columns[e.ColumnIndex].Name != "Review" ||
                    e.Value is not string status || e.CellStyle == null || SystemInformation.HighContrast) return;
                if (status == "Outside reference") e.CellStyle.BackColor = Color.MistyRose;
                else if (status.Contains("Outside") || status.Contains("Unavailable") || status.EndsWith("Review"))
                    e.CellStyle.BackColor = Color.LemonChiffon;
            };
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            grid.DataBindingComplete += (_, _) =>
            {
                if (grid.Columns.Count == 0) return;
                grid.AutoResizeColumns(table.Rows.Count <= 100 ? DataGridViewAutoSizeColumnsMode.AllCells : DataGridViewAutoSizeColumnsMode.DisplayedCells);
                int pad = TextRenderer.MeasureText("0", grid.Font).Width;
                foreach (DataGridViewColumn c in grid.Columns)
                {
                    int min = 0;
                    if (name == "ETABS ratios" && c.Index >= 2) min = TextRenderer.MeasureText("0.0000123456789012", grid.Font).Width;
                    if (name == "Modes (%)" && c.Index > 0) min = TextRenderer.MeasureText("0.000012345678", grid.Font).Width;
                    c.Width = Math.Max(min, c.Width) + pad;
                }
                grid.Columns[0].Frozen = true;
                if (name == "ETABS ratios" && grid.Columns.Count > 1) grid.Columns[1].Frozen = true;
            };
        }
        _tabs.TabPages.Add(new TabPage(name) { Tag = table, Controls = { grid } });
    }

    private void RecordReview(ReportSource source, DateTimeOffset acquired)
    {
        // Record once after a successful calculation. A later diagnostic tab must
        // neither replace the primary result nor register a partially failed run.
        var after = ReportSource.Read(_model);
        if (source != after) throw new InvalidOperationException("Model changed during review. Reload ETABS.");
        var tables = _tabs.TabPages.Cast<TabPage>().Where(p => p.Tag is DataTable)
            .Select(p => (p.Text, Data: (DataTable)p.Tag!)).ToArray();
        if (tables.Length == 0) return;
        foreach (var tab in tables)
            ReportSource.Stamp(tab.Data, source, after, acquired, $"{tab.Text}. {_status.Text}");
        string? modKey = _step switch
        {
            0 => "Diaphragm CM / CR",
            4 => "04  Modal check",
            5 => "05  Fundamental period",
            8 => "08  Torsional irregularity",
            9 => "09  Drift & displacement",
            10 => "10  Base shear share",
            11 => "11  Wall density",
            _ => null
        };
        if (modKey == null) return;
        string primary = _step switch
        {
            0 => "Native diaphragm centres",
            8 => "Concurrent edge displacements",
            9 => "Level comparisons",
            10 => "Relative shares - magnitude only",
            _ => tables[0].Text
        };
        var result = tables.SingleOrDefault(t => t.Text == primary).Data ?? tables[0].Data;
        // The native fractions duplicate the percentage columns. Keep the full mode schedule tabular in reports.
        var other = tables.Where(t => t.Data != result && (_step != 4 || t.Text != "ETABS ratios")).ToArray();
        DataTable? inputs = other.Length == 1 ? other[0].Data : null;
        if (other.Length > 1)
        {
            inputs = Sheet("Supporting rows and review limits", "Tab", "Row", "Values in displayed units");
            foreach (var tab in other)
            {
                int i = 0;
                foreach (DataRow row in tab.Data.Rows)
                    inputs.Rows.Add(tab.Text, ++i, string.Join(" | ", tab.Data.Columns.Cast<DataColumn>()
                        .Where(c => !row.IsNull(c)).Select(c => FormattableString.Invariant($"{c.ColumnName} = {row[c]}"))));
            }
            ReportSource.Stamp(inputs, source, after, acquired, "Supporting observations. " + _status.Text);
        }
        if (SessionReportStore.RecordModuleRun(modKey, result, inputs, acquired) == null)
            _status.Text += " Report capture failed. The displayed review was not added.";
    }

    private void Reload()
    {
        _compute.Enabled = false;
        _file = _model.GetModelFilename();
        _display = _model.GetPresentUnits();
        _units = GravityUnits.From(_display);
        _stories = GravityInventory.Floors(_model).OrderBy(f => f.ElevationM).ToArray();
        double h = 0;
        if (_model.Story.GetHeight(_stories[0].Name, ref h) != 0 || !double.IsFinite(h) || h <= 0)
            throw new InvalidDataException("Cannot determine the base elevation.");
        _base = _stories[0].ElevationM - h * _units.Metres;
        _floor.Items.Clear();
        _floor.Items.Add("Base");
        _floor.Items.AddRange(_stories.Select(f => f.Name).ToArray());
        if (_step == 10) _floor.Items.RemoveAt(0);
        _floor.SelectedIndex = 0;
        if (_step == 4)
        {
            _modalTop.Items.Clear();
            _modalTop.Items.AddRange(_stories.Select(f => f.Name).ToArray());
            _modalTop.SelectedIndex = _stories.Length - 1;
        }
        if (_step is 0 or 4 or 8)
        {
            _scope.Items.Clear();
            if (_step != 4) _scope.Items.Add("All levels");
            _scope.Items.AddRange(_stories.Reverse().Select(f => f.Name).ToArray());
            _scope.SelectedIndex = 0;
        }
        void SetCases(ComboBox box, string table, string field, bool optional)
        {
            box.Items.Clear();
            if (optional) box.Items.Add("(none)");
            try
            {
                var cases = box == _modal ? DirectionSweep.SelectedModalCases(_model) :
                    Read(_model, table).AsEnumerable().Select(r => Required(r, field)).Distinct().ToArray();
                if (!optional && cases.Length == 0) throw new InvalidOperationException("Select a finished case for output in ETABS.");
                box.Items.AddRange(cases);
            }
            catch (InvalidOperationException) when (optional) { }
            box.SelectedIndex = optional && box.Items.Count > 1 ? 1 : 0;
        }
        if (_step is 4 or 5) SetCases(_modal, "Modal Participating Mass Ratios", "Case", _step != 4);
        if (_step is 8 or 9 or 10) SetCases(_load, _step == 10 ? "Story Forces" : "Joint Displacements", "OutputCase", false);
        _compute.Enabled = true;
        _status.Text = $"{Path.GetFileName(_file)} • {_stories.Length} storeys. Verify inputs and ETABS output filters before review. " +
            "All comparisons are read-only. Project standards and amendments require independent review.";
    }

    private void Calculate()
    {
        if (_model.GetModelFilename() != _file || _model.GetPresentUnits() != _display)
            throw new InvalidOperationException("Model or units changed. Reload ETABS.");
        if (_step is not (5 or 11) && !_model.GetModelIsLocked()) throw new InvalidOperationException("Run analysis in ETABS first.");
        var source = ReportSource.Read(_model);
        var acquired = DateTimeOffset.UtcNow;
        if (!GravityInventory.Floors(_model).OrderBy(f => f.ElevationM).Select(f => (f.Name, f.ElevationM))
            .SequenceEqual(_stories.Select(f => (f.Name, f.ElevationM))))
            throw new InvalidOperationException("Storeys changed. Reload ETABS.");
        Mode[] modes = _step == 4 || _modal.SelectedIndex > 0
            ? TallSetupNativeAudit.SeismicModes(_model, _modal.Text)
            : [];
        double top = _step == 4 ? _stories[_modalTop.SelectedIndex].ElevationM : _stories[^1].ElevationM;
        double height = _height.Value > 0 ? (double)_height.Value : top - Cut;
        if (_step == 4 && height <= 0) throw new InvalidDataException("Select a top above the base or enter a height.");
        switch (_step)
        {
            case 0: Centres(); break;
            case 4:
                var modal = Modal(modes, _zone.Text, height, (double)_rotation.Value);
                var ratios = NativeRatios(modes, _modal.Text);
                ShowTable("Indicators", modal.Summary);
                ShowTable("Modes (%)", modal.Details);
                ShowTable("ETABS ratios", ratios);
                MassParticipation(modes);
                _status.Text = $"{_modal.Text} • {modes.Length} modes • H {height:G6} m • Zone {_zone.Text}. " +
                    "ETABS ratios are fractions. Rotation share = RZ / (UX + UY + RZ). " +
                    "Preliminary global-axis comparison only. Verify principal directions, mode shapes and governing edition independently.";
                break;
            case 5: case 11: Geometry(height, modes); break;
            case 8: case 9: Movements(modes); break;
            case 10: Shears(); break;
        }
        RecordReview(source, acquired);
        if (_step == 4) _participation = (modes, source, _tabs.TabCount, _status.Text);
    }
}
