using System.Data;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal sealed partial class SetupReviewForm : Form
{
    private cSapModel _model;
    private readonly int _step;
    private ToolModelPickerBar _modelBar = null!;
    private readonly FlowLayoutPanel _inputs = new() { Dock = DockStyle.Top, AutoSize = true, AutoScroll = true, MaximumSize = new Size(0, 215), Padding = new Padding(0, 4, 0, 4) };
    private readonly FlowLayoutPanel _commandBar = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 4, 0, 6) };
    private readonly Label _note = new() { Dock = DockStyle.Top, Height = 48, ForeColor = Color.MidnightBlue };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 54, TextAlign = ContentAlignment.MiddleLeft };
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
        DefaultCellStyle = new DataGridViewCellStyle { Format = "G9" }
    };
    private readonly Button _apply = new() { Text = "Apply preview to ETABS…", AutoSize = true, MinimumSize = new Size(175, 32), Enabled = false, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
    private readonly Button _resetPreview = new() { Text = "Clear preview", AutoSize = true, MinimumSize = new Size(100, 32), Enabled = false };
    private readonly Label _applyHint = new() { AutoSize = true, Margin = new Padding(10, 8, 4, 4), ForeColor = Color.DimGray, Text = "Step 1: Read or Preview changes  →  Step 2: Click Apply preview to ETABS" };
    private readonly ToolTip _tip = new();
    private Action? _write;
    private string _file = "";
    private eUnits _units;
    private readonly string? _initialModifierBasis;

    internal SetupReviewForm(cSapModel model, int step, string? initialModifierBasis = null)
    {
        _model = model;
        _step = step;
        _initialModifierBasis = initialModifierBasis;
        StartPosition = FormStartPosition.CenterParent;
        Size = new(1150, 760);
        MinimumSize = new(870, 610);
        Padding = new(12);
        Text = step switch
        {
            1 => "Mass source and seismic loading",
            2 => "Stiffness modifiers",
            3 => "Modal case setup",
            7 => "Response spectrum and shear scaling",
            _ => throw new ArgumentOutOfRangeException(nameof(step))
        };
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        var export = new Button { Text = "Export table…", AutoSize = true, MinimumSize = new Size(110, 32) };
        var closeBtn = new Button { Text = "Close", AutoSize = true, MinimumSize = new Size(80, 32) };
        closeBtn.Click += (_, _) => Close();
        _resetPreview.Click += (_, _) => { _grid.DataSource = null; InvalidatePreview(); _status.Text = "Preview cleared. Review inputs and preview again before applying."; };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 6, 0, 2) };
        actions.Controls.AddRange([_apply, _resetPreview, export, closeBtn, _applyHint]);
        _tip.SetToolTip(_apply, "Run a Preview first to inspect exact ETABS changes before applying.");
        Disposed += (_, _) => _tip.Dispose();
        Control resultView = _grid;
        if (step == 2)
        {
            var detail = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            var caption = new Label { Text = "Selected preview row | factor-by-factor comparison", Dock = DockStyle.Top, Height = 25 };
            var lower = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 0) };
            lower.Controls.Add(detail); lower.Controls.Add(caption);
            var content = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 2 };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            content.Controls.Add(_grid, 0, 0); content.Controls.Add(lower, 1, 0);
            resultView = content;
            _grid.SelectionChanged += (_, _) =>
            {
                detail.DataSource = _grid.CurrentRow?.DataBoundItem is DataRowView row
                    ? ModifierPreviewDetail.Create(row.Row) : null;
                caption.Text = detail.DataSource == null ? "Selected preview row | choose a current/proposed row"
                    : "Selected preview row | exact values from the guarded preview";
            };
            _grid.DataSourceChanged += (_, _) => { if (_grid.DataSource == null) detail.DataSource = null; };
        }
        _modelBar = new ToolModelPickerBar(_model, "Independent of Hub — switch between ULS / SLS or another open ETABS model.");
        _modelBar.ModelChanged += (newModel, _, name) =>
        {
            _model = newModel!;
            _grid.DataSource = null;
            _file = "";
            InvalidatePreview();
            header.Enabled = _inputs.Enabled = _commandBar.Enabled = newModel != null;
            _status.Text = newModel == null
                ? "Offline. Select a running ETABS model before reading or applying changes."
                : $"Switched to {name}. Read or preview again on this model before applying.";
        };
        Controls.AddRange([resultView, _commandBar, _inputs, _note, header, _modelBar, _status, actions]);
        _apply.Click += (_, _) => Run(Commit);
        export.Click += (_, _) => Run(() =>
        {
            if (!_grid.EndEdit() || _grid.DataSource is not DataTable table)
                throw new InvalidOperationException("Read or preview a table first.");
            ScheduleExport.Save(this, table);
        });

        void View(string title, Action build)
        {
            var button = new Button { Text = title, AutoSize = true };
            header.Controls.Add(button);
            void Open()
            {
                foreach (Button b in header.Controls) b.Enabled = b != button;
                _inputs.SuspendLayout();
                _commandBar.SuspendLayout();
                try
                {
                    foreach (Control c in _inputs.Controls.Cast<Control>().ToArray()) c.Dispose();
                    foreach (Control c in _commandBar.Controls.Cast<Control>().ToArray()) c.Dispose();
                    _grid.DataSource = null;
                    InvalidatePreview();
                    _status.Text = "Preview changes before applying. Verify inputs on a backup. Changes are not transactional.";
                    build();
                }
                finally { _inputs.ResumeLayout(true); _commandBar.ResumeLayout(true); if(LegacyDialogPresentation.IsDark(this)) LegacyDialogPresentation.DarkReview(this); else UiTheme.StyleTree(this); UiTheme.Polish(this); }
            }
            button.Click += (_, _) => Run(Open);
            if (header.Controls.Count == 1) Open();
        }
        switch (step)
        {
            case 1:
                View("Mass source", Mass);
                View("Named mass plans", NamedMassPlans);
                View("Load patterns", Patterns);
                View("Static earthquake", StaticSeismic);
                View("Vertical acceleration", Vertical);
                break;
            case 2:
                View("Modifiers", Modifiers);
                Command("Save working copy…", SaveModifierCopy);
                Command("Reset stiffness to 1.0…", () =>
                {
                    _modifierBasis.SelectedItem = "Reset";
                    _status.Text = "Reset basis selected. Choose object or section scope, preview, then review before applying. Mass and weight are retained.";
                });
                header.Visible = false;
                break;
            case 3:
                View("Eigen and Ritz", ModalSetup);
                View("Analysis", Analysis);
                break;
            case 7:
                View("Function and case", Spectrum);
                View("Multi-case / vertical", SpectrumBatch);
                View("Base shear scaling", ShearScaling);
                View("Measured scaling iterations", SpectrumIterations);
                View("Analysis", Analysis);
                break;
        }
        UiTheme.Apply(this);
    }

    private void SaveModifierCopy()
    {
        Require(_model != null, "Select an ETABS model first.");
        var before = ReportSource.Read(_model);
        ModelWriteGuard.Model(_model, before);
        using var dialog = new SaveFileDialog
        {
            Title = "Select a new working model for stiffness review",
            Filter = "ETABS model (*.EDB)|*.EDB", DefaultExt = "EDB",
            InitialDirectory = Path.GetDirectoryName(before.Path),
            FileName = StiffnessWorkingCopy.SuggestedName(before.Path, _modifierBasis.Text)
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (MessageBox.Show(this, $"Save the active ETABS working model as a new copy?\r\n\r\n{before.Path}\r\n→ {dialog.FileName}\r\n\r\n" +
            "The new file will become active. No modifiers will be applied. Use a disposable working model only.",
            "Confirm ETABS Save As", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try
        {
            StiffnessWorkingCopy.SaveAs(before, dialog.FileName, () => ReportSource.Read(_model), path => _model.File.Save(path));
        }
        finally
        {
            // An API error can occur after ETABS has changed the active path.
            _modelBar.RefreshBinding();
        }
        _status.Text = $"Active copy verified: {dialog.FileName}. Read and preview the modifiers again.";
    }

    private void Run(Action action)
    {
        try { UseWaitCursor = true; action(); }
        catch (Exception ex) { InvalidatePreview(); _status.Text = ex.Message; }
        finally { UseWaitCursor = false; }
    }

    private T Field<T>(string label, T c) where T : Control
    {
        if (label.Length > 0)
            _inputs.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new(7, 7, 1, 3) });
        _inputs.Controls.Add(c);
        c.AccessibleName = label.Length == 0 ? c.Text : label;
        c.TextChanged += (_, _) => InvalidatePreview();
        if (c is CheckBox box) box.CheckedChanged += (_, _) => InvalidatePreview();
        if (c is NumericUpDown number) number.ValueChanged += (_, _) => InvalidatePreview();
        return c;
    }

    private NumericUpDown Number(string label, decimal value, decimal min = 0, decimal max = 1000, int digits = 0) =>
        Field(label, new NumericUpDown { Width = 90, Minimum = min, Maximum = max, DecimalPlaces = digits,
            Value = value, Increment = digits == 0 ? 1 : .01m });

    private ComboBox Choice(string label, string[] options, int selected = 0, bool editable = false)
    {
        var c = new ComboBox { Width = 146, DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList };
        c.Items.AddRange(options);
        c.SelectedIndex = selected;
        return Field(label, c);
    }

    private CheckBox Toggle(string label, bool initial = false) =>
        Field("", new CheckBox { Text = label, AutoSize = true, Checked = initial, Margin = new(8, 7, 2, 3) });

    private void Command(string title, Action action, bool preserveReadOnly = false)
    {
        var button = new Button { Text = title, AutoSize = true };
        button.Click += (_, _) => Run(() => { InvalidateForCommand(preserveReadOnly); action(); });
        _commandBar.Controls.Add(button);
    }

    internal void InvalidateForCommand(bool preserveReadOnly)
    {
        if (!preserveReadOnly || _write != null) InvalidatePreview();
    }

    private void NextLine()
    {
        if (_inputs.Controls.Count > 0)
            _inputs.SetFlowBreak(_inputs.Controls[_inputs.Controls.Count - 1], true);
    }

    private void InvalidatePreview()
    {
        if (_write != null || _grid.ReadOnly && _grid.DataSource != null)
        {
            _grid.DataSource = null;
            _status.Text = "Inputs changed. Preview again before applying.";
        }
        _apply.Enabled = false;
        _resetPreview.Enabled = false;
        _write = null;
        _applyHint.Text = "Preview changes first to enable Apply.";
        _tip.SetToolTip(_apply, "Preview changes first to enable Apply.");
    }

    private void Present(DataTable data, string description, Action? write = null)
    {
        _grid.ReadOnly = true;
        _grid.DataSource = data;
        _status.Text = description;
        bool locked = write != null && (_model == null || _model.GetModelIsLocked());
        // A locked change preview is still a draft. Invalidate it when the inputs or command change.
        _write = write;
        _apply.Enabled = write != null && !locked;
        _resetPreview.Enabled = data.Rows.Count > 0;
        _applyHint.Text = locked
            ? "Read-only preview. Use an unlocked working copy and preview again."
            : _write != null
                ? "Preview ready — verify rows above, then click Apply preview to ETABS."
                : "Read-only preview (Apply disabled for this view or held by validation guard above).";
        _tip.SetToolTip(_apply, _applyHint.Text);
        string? modKey = _step switch
        {
            1 => "01  Mass source & loads",
            2 => "02  Stiffness modifiers",
            3 => "03  Modal case",
            7 => "07  Response spectrum",
            _ => null
        };
        if (modKey != null) SessionReportStore.RecordModuleRun(modKey, data);
    }

    private void Snapshot()
    {
        Require(_model != null, "Select a running ETABS model first.");
        _file = _model.GetModelFilename();
        _units = _model.GetPresentUnits();
    }

    private void CheckSnapshot()
    {
        if (_model == null || _file != _model.GetModelFilename() || _units != _model.GetPresentUnits())
            throw new InvalidOperationException("The model or display units changed. Read again.");
    }

    private void Commit()
    {
        if (_write == null || !_apply.Enabled) return;
        CheckSnapshot();
        if (_model.GetModelIsLocked())
            throw new InvalidOperationException("Locked model. Preserve your results and unlock a working copy in ETABS before editing.");
        if (MessageBox.Show(this, $"{_file}  •  {_units}\n\n{_status.Text}\n\nApply exactly this preview? ETABS may retain partial edits if an operation fails.",
            "Confirm ETABS changes", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        var write = _write;
        _apply.Enabled = false;
        _write = null;
        CheckSnapshot();
        if (_model.GetModelIsLocked()) throw new InvalidOperationException("The model is locked.");
        try
        {
            string previous = _status.Text;
            write();
            if (_status.Text == previous)
                _status.Text = "ETABS accepted the change and the edited fields matched on readback. Check the model and reanalyse before use.";
        }
        catch (Exception ex)
        {
            _status.Text = "Stopped. Review possible partial changes. " + ex.Message;
            MessageBox.Show(this, _status.Text, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static void Check(int code, string operation)
    {
        if (code != 0) throw new InvalidOperationException($"{operation} failed (ETABS {code}).");
    }

    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    private static void WriteText(string path, string text)
    {
        string temp = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
        bool created = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                created = true;
                using var writer = new StreamWriter(stream);
                writer.Write(text);
            }
            File.Move(temp, path, true);
            created = false;
        }
        finally { if (created) File.Delete(temp); }
    }

    private static bool Near(double a, double b) => double.IsFinite(a) && double.IsFinite(b)
        && Math.Abs(a - b) <= 1e-8 * Math.Max(1, Math.Abs(b));

    private static bool Same(double[] a, double[] b) => a != null && b != null && a.Length == b.Length
        && a.Zip(b, Near).All(ok => ok);

    private static DataTable Table(string title, params string[] keys)
    {
        var t = new DataTable(title);
        foreach (string key in keys) t.Columns.Add(key);
        return t;
    }

    private static string NameOf(Control field)
    {
        string name = field.Text.Trim();
        Require(name.Length > 0 && !name.Any(char.IsControl), $"Enter {field.AccessibleName}.");
        return name;
    }

    private string[] CaseNames(eLoadCaseType type = 0)
    {
        int n = 0;
        string[] names = [];
        Check(_model.LoadCases.GetNameList(ref n, ref names, type), "List cases");
        if (n == 0) return [];
        Require(n >= 0 && (names?.Length ?? 0) == n, "Incomplete ETABS case list.");
        return names ?? [];
    }

    private void UnusedName(string name)
    {
        int n = 0;
        string[] combos = [];
        Check(_model.RespCombo.GetNameList(ref n, ref combos), "List combinations");
        if (n == 0) combos = [];
        Require(n >= 0 && (combos?.Length ?? 0) == n &&
            !CaseNames().Concat(combos ?? []).Contains(name, StringComparer.OrdinalIgnoreCase),
            $"Choose an unused case name. Check existing cases and combinations for '{name}'.");
    }

    private Func<BuildingConfig> SeismicInputs()
    {
        var zone = Choice("Zone", Enum.GetNames<SeismicZone>(), 1);
        var soil = Choice("Soil", Enum.GetNames<SiteClass>(), 1);
        var importance = Choice("Importance", Enum.GetNames<ImportanceFactor>());
        var reduction = Number("R", 5, .01m, 100, 2);
        NextLine();
        return () => new BuildingConfig { Zone = (SeismicZone)zone.SelectedIndex, SoilType = (SiteClass)soil.SelectedIndex,
            Importance = (ImportanceFactor)importance.SelectedIndex, R = (double)reduction.Value };
    }
}
