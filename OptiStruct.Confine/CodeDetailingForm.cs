using System.Data;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>Reviews the bars of one beam, column or wall with <see cref="CodeDetailing"/>. Reads sizes and pier forces; writes nothing to ETABS.</summary>
internal sealed class CodeDetailingForm : Form
{
    private readonly cSapModel? _model;
    private readonly ComboBox _code = List(CodeDetailing.Codes), _kind = List("Beam", "Column", "Wall and boundary element", "Beam-column joint", "Coupling beam");
    private readonly PropertyGrid _inputs = new() { Dock = DockStyle.Fill, ToolbarVisible = false };
    private readonly DataGridView _rows = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        BackgroundColor = Color.White, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells
    };
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = 44, Padding = new Padding(4), ForeColor = Color.MidnightBlue };
    private readonly Button _export = new() { Text = "Export…", AutoSize = true, MinimumSize = new Size(90, 32), Enabled = false };
    private readonly CodeDetailing.Member[] _members = [new CodeDetailing.Beam(), new CodeDetailing.Column(), new CodeDetailing.Wall(), new CodeDetailing.Joint(), new CodeDetailing.Coupling()];
    private string _source = "Typed values";

    private static ComboBox List(params string[] items) { var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 }; c.Items.AddRange(items); c.SelectedIndex = 0; return c; }

    internal CodeDetailingForm(cSapModel? model)
    {
        _model = model; Text = "ACI 318 / Eurocode 8 detailing"; Size = new Size(1240, 780); MinimumSize = new Size(900, 560); Padding = new Padding(12); StartPosition = FormStartPosition.CenterParent;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 6) };
        Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(4, 8, 2, 0) };
        Button Command(string text, Action run) { var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(90, 32) }; b.Click += (_, _) => Guard(run); return b; }
        var read = Command("Read from ETABS", ReadModel); read.Enabled = model != null;
        bar.Controls.AddRange([Caption("Code"), _code, Caption("Member"), _kind, read, Command("Check bars", Run), _export, Command("Close", Close)]);
        _export.Click += (_, _) => { if (_rows.DataSource is DataTable t) ScheduleExport.Save(this, t); };
        _code.SelectedIndexChanged += (_, _) => Clear(); _kind.SelectedIndexChanged += (_, _) => { _source = "Typed values"; Clear(); }; _inputs.PropertyValueChanged += (_, _) => Clear();
        _rows.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex < 0 || _rows.Columns[e.ColumnIndex].Name != "Status" || e.CellStyle is not { } style) return;
            style.ForeColor = (e.Value as string) switch { CodeDetailing.Pass => Color.DarkGreen, CodeDetailing.Fail => Color.Firebrick, _ => Color.DimGray };
        };
        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new(1180, 600), SplitterDistance = 400 };
        split.Panel1.Controls.Add(_inputs); split.Panel2.Controls.Add(_rows); Controls.AddRange([split, _status, bar]); UiTheme.Apply(this); Clear();
    }

    private void Clear()
    {
        _rows.DataSource = null; _export.Enabled = false; if (_inputs.SelectedObject != _members[_kind.SelectedIndex]) _inputs.SelectedObject = _members[_kind.SelectedIndex]; else _inputs.Refresh();
        _status.Text = $"{_source}. Checks bars, bending, shear, laps and joints from the values you enter. Moments must include second-order effects. A check without its input stays not checked." + (_code.Text == CodeDetailing.Aci ? "" : " γC 1.5, γS 1.15 and αcc 1.0: your National Annex can change them.");
    }

    private void Guard(Action run)
    {
        try { run(); } catch (Exception ex) { _status.Text = ex.Message; MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void Run()
    {
        Clear(); var member = _members[_kind.SelectedIndex]; string code = _code.Text;
        var rows = member switch { CodeDetailing.Beam b => CodeDetailing.Check(code, b), CodeDetailing.Column c => CodeDetailing.Check(code, c), CodeDetailing.Wall w => CodeDetailing.Check(code, w), CodeDetailing.Joint j => CodeDetailing.Check(code, j), CodeDetailing.Coupling k => CodeDetailing.Check(code, k), _ => throw new InvalidOperationException("Choose a member.") };
        var table = new DataTable($"{code}, {_kind.Text.ToLowerInvariant()} {member.Mark}".Trim()); foreach (string h in new[] { "Check", "Required", "Provided", "Status", "Clause" }) table.Columns.Add(h);
        foreach (var r in rows) table.Rows.Add(r.Check, r.Required, r.Provided, r.Status, r.Clause);
        _rows.DataSource = table; _export.Enabled = true; SessionReportStore.RecordModuleRun("Confinement & wall boundary", table);
        int Count(string status) => rows.Count(r => r.Status == status);
        _status.Text = $"{Count(CodeDetailing.Pass)} pass, {Count(CodeDetailing.Fail)} fail, {Count(CodeDetailing.NotChecked)} not checked. {_source}.";
    }

    private void ReadModel()
    {
        var model = _model ?? throw new InvalidOperationException("No model."); string file = model.GetModelFilename(true); var units = model.GetPresentUnits(); double mm = GravityUnits.From(units).Metres * 1000;
        switch (_members[_kind.SelectedIndex])
        {
            case CodeDetailing.Column c:
                if (ColumnPicker.Select(this, model) is not { } column) return;
                (c.Mark, c.Width, c.Depth, c.Round) = (column.Mark, column.WidthMm, column.DepthMm, column.Round); _source = "Section size read from ETABS. Enter the rest"; break;
            case CodeDetailing.Beam b:
                int n = 0; int[] types = []; string[] names = []; ModelWriteGuard.Require(model.SelectObj.GetSelected(ref n, ref types, ref names) == 0 && n == 1 && types[0] == 2, "Select one beam in ETABS first.");
                string section = "", material = "", label = "", story = ""; double width = 0, depth = 0; string reason = ColumnPicker.ReadSection(model, names[0], mm, ref section, ref material, ref width, ref depth);
                ModelWriteGuard.Require(reason == "", reason); ModelWriteGuard.Require(model.FrameObj.GetLabelFromName(names[0], ref label, ref story) == 0, "Cannot read the beam label.");
                (b.Mark, b.Width, b.Depth) = ($"{label} - {story}", width, depth); _source = "Section size read from ETABS. Enter the rest"; break;
            case CodeDetailing.Wall w:
                ModelWriteGuard.Require(model.GetModelIsLocked(), "Run the analysis before reading pier forces.");
                if (ConfinementWallStudioForm.PickPier(this, AnalysisTables.Read(model, "Pier Forces"), units) is not { } row) return;
                FillWall(w, row, AnalysisTables.Read(model, "Pier Section Properties"), units); _source = $"{LoadStudies.PierAction(row, units).Source}. Size read from ETABS. Enter the rest"; break;
            default: throw new InvalidOperationException("Joints and coupling beams are typed in, not read from ETABS.");
        }
        ModelWriteGuard.Require(file == model.GetModelFilename(true) && units == model.GetPresentUnits(), "The model or its units changed. Read again.");
        Clear();
    }

    internal static void FillWall(CodeDetailing.Wall w, DataRow force, DataTable sections, eUnits units)
    {
        var action = LoadStudies.PierAction(force, units); var scale = GravityUnits.From(units); string pier = AnalysisTables.Required(force, "Pier"), story = AnalysisTables.Required(force, "Story");
        var size = sections.AsEnumerable().Where(r => AnalysisTables.Required(r, "Pier") == pier && AnalysisTables.Required(r, "Story") == story).ToArray();
        ModelWriteGuard.Require(size.Length == 1, $"Cannot read one section for pier {pier} on {story}."); ModelWriteGuard.Require(action.Compression > 0, "This result has no compression. Choose another one.");
        // A result set that leaves the wall in tension has no compression zone to confine.
        (w.Mark, w.Length, w.Thickness, w.Axial, w.Moment, w.Shear) = (action.Mark, AnalysisTables.Value(size[0], "WidthBot") * scale.Metres * 1000, AnalysisTables.Value(size[0], "ThickBot") * scale.Metres * 1000,
            action.Compression, Math.Abs(action.Moment), Math.Abs(AnalysisTables.Value(force, "V2") * scale.Kilonewtons));
    }
}
