using System.Data;
using ETABSv1;
using static CSiNET8PluginExample1.SeismicReviewEngine;
using static CSiNET8PluginExample1.AnalysisTables;

namespace CSiNET8PluginExample1;

internal sealed partial class SeismicReviewForm : Form
{
    private readonly cSapModel _model;
    private readonly int _step;
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 65, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button _compute = new() { Text = "Review", AutoSize = true, Enabled = false };
    private readonly Button _export = new() { Text = "Export active table…", AutoSize = true, Enabled = false };
    private readonly ComboBox _modal = Choice(), _load = Choice(), _floor = Choice(), _scope = Choice(), _direction = Choice("X", "Y"),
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
            if (control is ComboBox c) c.SelectedIndexChanged += (_, _) => ResetResults();
            if (control is NumericUpDown n) n.ValueChanged += (_, _) => ResetResults();
            if (control is CheckBox b) b.CheckedChanged += (_, _) => ResetResults();
        }
        _zone.SelectedIndex = 1;
        if (step is 4 or 5) Field("Modal case", _modal);
        if (step is 8 or 9 or 10) { Field("Output case", _load); Field("Axis", _direction); }
        if (step is 5 or 9 or 10 or 11) Field(step == 10 ? "Storey" : "Base", _floor);
        if (step is 0 or 4 or 8) Field(step == 4 ? "Shape plan" : "Storey", _scope);
        if (step==0)
        {
            Field("X targets (comma-separated)",_eccX);Field("Y targets",_eccY);Field("Export side",_eccSide);
            _eccX.TextChanged+=(_,_)=>ResetResults();_eccY.TextChanged+=(_,_)=>ResetResults();
        }
        if (step is 4 or 11) Field("Zone", _zone);
        if (step is 4 or 5) Field("Height (m) • 0 auto", _height);
        if (step == 4)
        {
            Field("Rotation (%)", _rotation);
            Field("Shape mode", _shape);
            var show = new Button { AutoSize = true, Text = "Read shape" };
            show.Click += (_, _) => Run(Shape);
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
        _tabs.SelectedIndexChanged += (_, _) => _export.Enabled = _tabs.SelectedTab?.Tag is DataTable;
        Shown += (_, _) => Run(Reload);
        read.Click += (_, _) => Run(Reload);
        _compute.Click += (_, _) => Run(Calculate);
        _export.Click += (_, _) =>
        {
            if (_tabs.SelectedTab?.Tag is DataTable data) ScheduleExport.Save(this, data);
        };
        UiTheme.Apply(this);
    }

    private void ResetResults()
    {
        while (_tabs.TabPages.Count > 0) _tabs.TabPages[0].Dispose();
        _export.Enabled = false;
        _status.Text = "Review the settings, then calculate. Existing ETABS output filters apply.";
    }

    private void Run(Action action)
    {
        ResetResults();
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
        string level = _step is 0 or 8 ? _scope.Text : _step == 4 ? "" : _floor.Text;
        table.TableName = $"{Path.GetFileName(_file)} • {Text} • {basis} {_modal.Text} {level} • {table.TableName} • preliminary";
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, DataSource = table,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            DefaultCellStyle = new DataGridViewCellStyle { Format = "G8" } };
        _tabs.TabPages.Add(new TabPage(name) { Tag = table, Controls = { grid } });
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
        if (modKey != null) SessionReportStore.RecordModuleRun(modKey, table);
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
                var cases = Read(_model, table).AsEnumerable().Select(r => Required(r, field)).Distinct().ToArray();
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
        Mode[] modes = _step == 4 || _modal.SelectedIndex > 0 ? Modes(Read(_model, "Modal Participating Mass Ratios"), _modal.Text) : [];
        double height = _height.Value > 0 ? (double)_height.Value : _stories[^1].ElevationM - Cut;
        switch (_step)
        {
            case 0: Centres(); break;
            case 4:
                var modal = Modal(modes, _zone.Text, height, (double)_rotation.Value);
                ShowTable("Indicators", modal.Summary);
                ShowTable("Modes", modal.Details);
                _status.Text = "Values are reference comparisons only. Compare cumulative and individual totals and verify missing modal classes.";
                break;
            case 5: case 11: Geometry(height, modes); break;
            case 8: case 9: Movements(modes); break;
            case 10: Shears(); break;
        }
    }
}
