using System.Globalization;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>Edits a <see cref="ProjectSetup"/>. Reads storeys from ETABS on request and never writes to the model.</summary>
internal sealed class ProjectSetupForm : Form
{
    private const string All = "All sections", OpenOnly = "Open items only";
    private readonly cSapModel? model;
    private readonly DataGridView items = Grid(false), floors = Grid(true);
    private readonly ComboBox show = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, AccessibleName = "Show" };
    private readonly Label status = new() { Dock = DockStyle.Bottom, Height = 46, TextAlign = ContentAlignment.MiddleLeft, Padding = new(8, 0, 8, 0) };
    private readonly Label file = new() { AutoSize = true, Margin = new(12, 9, 4, 0) };
    private string? path, hash;
    private bool dirty, filling;

    private static DataGridView Grid(bool addRows) => new()
    {
        Dock = DockStyle.Fill, AllowUserToAddRows = addRows, AllowUserToDeleteRows = addRows, RowHeadersVisible = addRows,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, EditMode = DataGridViewEditMode.EditOnEnter
    };

    internal ProjectSetupForm(cSapModel? model)
    {
        this.model = model;
        Text = "Project setup"; Size = new(1180, 720); MinimumSize = new(900, 560); StartPosition = FormStartPosition.CenterParent;

        void Column(DataGridView g, DataGridViewColumn c, string name, int weight, bool readOnly = false)
        {
            c.Name = c.HeaderText = name; c.FillWeight = weight; c.ReadOnly = readOnly; c.SortMode = DataGridViewColumnSortMode.NotSortable;
            g.Columns.Add(c);
        }
        DataGridViewTextBoxColumn Box() => new();
        DataGridViewComboBoxColumn List(string[] choices) { var c = new DataGridViewComboBoxColumn { FlatStyle = FlatStyle.Flat }; c.Items.AddRange(choices); return c; }
        Column(items, Box(), "Ref", 5, true); Column(items, Box(), "Section", 13, true); Column(items, Box(), "Item", 36, true);
        Column(items, Box(), "Value", 24); Column(items, Box(), "Unit", 7, true); Column(items, Box(), "Action by", 11);
        Column(items, List(ProjectSetup.Statuses), "Status", 11); Column(items, Box(), "Note", 24);
        Column(floors, Box(), "Floor", 18); Column(floors, Box(), "Height (m)", 10); Column(floors, Box(), "Special loading", 30);
        foreach (string part in new[] { "Columns", "Walls", "Beams and slabs" }) Column(floors, List(ProjectSetup.Grades), part, 12);
        Column(floors, new DataGridViewCheckBoxColumn(), "Checked against drawings", 18);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        var a = new TabPage("Project data and basis"); a.Controls.Add(items);
        var b = new TabPage("Floors, grades and special loads"); b.Controls.Add(floors);
        tabs.TabPages.AddRange([a, b]);

        show.Items.AddRange([All, OpenOnly, .. ProjectSetup.Definitions.Select(d => d.Section).Distinct()]);
        show.SelectedIndex = 0;
        show.SelectedIndexChanged += (_, _) => Filter();
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new(8) };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new(8, 6, 8, 6) };
        Button Press(string text, Action action, bool enabled = true)
        {
            var button = new Button { Text = text, AutoSize = true, MinimumSize = new(80, 32), Enabled = enabled };
            button.Click += (_, _) => Try(action);
            return button;
        }
        bar.Controls.AddRange([new Label { Text = "Show", AutoSize = true, Margin = new(4, 9, 2, 0) }, show,
            Press("Read floors from ETABS", ReadFloors, model != null), file]);
        bottom.Controls.AddRange([Press("Save", () => Save(false)), Press("Save as…", () => Save(true)), Press("Open…", OpenFile), Press("Close", Close)]);
        Controls.AddRange([tabs, status, bar, bottom]);

        foreach (var g in new[] { items, floors })
        {
            // Lists and tick boxes take effect at once; typed text when the cell is left.
            g.CurrentCellDirtyStateChanged += (_, _) => { if (g.IsCurrentCellDirty && g.CurrentCell is DataGridViewComboBoxCell or DataGridViewCheckBoxCell) g.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            g.DataError += (_, e) => { e.ThrowException = false; Say("That value is not in the list."); };
        }
        items.CellValueChanged += (_, e) => { if (!filling && e.RowIndex >= 0) ItemEdited(items.Rows[e.RowIndex], items.Columns[e.ColumnIndex].Name); };
        floors.CellValueChanged += (_, e) => { if (!filling && e.RowIndex >= 0) FloorEdited(floors.Rows[e.RowIndex], e.ColumnIndex); };
        floors.RowsRemoved += (_, _) => { if (!filling) Changed(); };
        FormClosing += (_, e) => e.Cancel = !MayDiscard();
        UiTheme.Apply(this);

        Fill(ProjectSetup.New());
        if (model != null) Try(() => { if (ProjectSetup.Find(ReportSource.ModelFile(model)) is string found) OpenFrom(found); });
    }

    private void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) { Say(ex.Message); }
    }
    private void Say(string message) => status.Text = message;
    private static string Cell(DataGridViewRow row, string column) => $"{row.Cells[column].Value}".Trim();

    // ---------- grids ----------
    private void Fill(ProjectSetup setup)
    {
        filling = true;
        try
        {
            items.CancelEdit(); floors.CancelEdit(); items.Rows.Clear();
            foreach (var (d, i) in ProjectSetup.Definitions.Zip(setup.Items))
            {
                var row = items.Rows[items.Rows.Add(d.Ref, d.Section, d.Description, "", d.Unit, i.ActionBy, i.Status, i.Note)];
                if (d.Kind == "choice")
                {
                    var list = new DataGridViewComboBoxCell { FlatStyle = FlatStyle.Flat };
                    list.Items.AddRange(["", .. d.Choices]);
                    row.Cells["Value"] = list;
                }
                row.Cells["Value"].Value = i.Value;
            }
            FillFloors(setup.Floors);
        }
        finally { filling = false; }
        dirty = false;
        Filter(); Summary();
    }

    private void FillFloors(IEnumerable<ProjectSetup.Floor> list)
    {
        bool before = filling; filling = true;
        try
        {
            floors.Rows.Clear();
            foreach (var f in list) floors.Rows.Add(f.Name, f.HeightM.ToString("0.####", CultureInfo.InvariantCulture), f.SpecialLoading, f.ColumnGrade, f.WallGrade, f.SlabGrade, f.Confirmed);
        }
        finally { filling = before; }
    }

    private static ProjectSetup.Item ItemOf(DataGridViewRow r) => new(Cell(r, "Ref"), Cell(r, "Value"), Cell(r, "Action by"), Cell(r, "Status"), Cell(r, "Note"));
    private static ProjectSetup.Floor FloorOf(DataGridViewRow r) => new(Cell(r, "Floor"), ProjectSetup.Parse(Cell(r, "Height (m)")) ?? double.NaN, Cell(r, "Special loading"),
        Cell(r, "Columns"), Cell(r, "Walls"), Cell(r, "Beams and slabs"), r.Cells[^1].Value is true);
    private IEnumerable<DataGridViewRow> FloorRows => floors.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow);

    private ProjectSetup Current()
    {
        items.EndEdit(); floors.EndEdit();
        return new() { Items = items.Rows.Cast<DataGridViewRow>().Select(ItemOf).ToArray(), Floors = FloorRows.Select(FloorOf).ToArray() };
    }

    private void Set(DataGridViewCell cell, object value)
    {
        filling = true;
        try { cell.Value = value; } finally { filling = false; }
        cell.DataGridView?.RefreshEdit(); // a list or tick box still being edited would show the old value
    }

    private void ItemEdited(DataGridViewRow row, string column)
    {
        string? note = null;
        if (column == "Value" && Cell(row, "Status") != ProjectSetup.Open)
        {
            Set(row.Cells["Status"], ProjectSetup.Open); note = $"{Cell(row, "Ref")} is open again because its value changed.";
        }
        if (ProjectSetup.Problem(ItemOf(row)) is string why && Cell(row, "Status") != ProjectSetup.Open)
        {
            Set(row.Cells["Status"], ProjectSetup.Open); note = why;
        }
        Changed(); if (note != null) Say(note);
    }

    private void FloorEdited(DataGridViewRow row, int column)
    {
        string? note = null;
        if (row.Cells[^1].Value is true)
        {
            if (column != row.Cells.Count - 1) note = $"{Cell(row, "Floor")} needs checking again because it changed.";
            else note = ProjectSetup.Problem(FloorOf(row));
            if (note != null) Set(row.Cells[^1], false);
        }
        Changed(); if (note != null) Say(note);
    }

    private void Changed() { dirty = true; Summary(); }

    private void Filter()
    {
        items.EndEdit(); items.CurrentCell = null; // the current row cannot be hidden
        foreach (DataGridViewRow r in items.Rows)
            r.Visible = show.Text switch { All => true, OpenOnly => Cell(r, "Status") == ProjectSetup.Open, _ => Cell(r, "Section") == show.Text };
    }

    private void Summary()
    {
        var states = items.Rows.Cast<DataGridViewRow>().Select(r => Cell(r, "Status")).ToArray();
        var list = FloorRows.Select(FloorOf).ToArray();
        Say($"{states.Length} items: {states.Count(s => s == ProjectSetup.Closed)} closed, {states.Count(s => s == ProjectSetup.NotNeeded)} not needed, {states.Count(s => s == ProjectSetup.Open)} open. " +
            (list.Length == 0 ? "No floors yet." : $"{list.Length} floors, {list.Sum(f => f.HeightM).ToString("0.###", CultureInfo.InvariantCulture)} m in total, {list.Count(f => !f.Confirmed)} not yet checked against drawings."));
        file.Text = (path == null ? "Not saved yet" : Path.GetFileName(path)) + (dirty ? " (unsaved changes)" : "");
    }

    // ---------- ETABS ----------
    private void ReadFloors()
    {
        floors.EndEdit();
        var units = model!.GetPresentUnits(); double metres = GravityUnits.From(units).Metres;
        int n = 0; double baseZ = 0; string[] names = [], similar = []; double[] z = [], heights = [], spliceHeight = []; bool[] master = [], splice = []; int[] colours = [];
        ModelWriteGuard.Check(model.Story.GetStories_2(ref baseZ, ref n, ref names, ref z, ref heights, ref master, ref similar, ref splice, ref spliceHeight, ref colours), "Read storeys");
        ModelWriteGuard.Require(n > 0 && names?.Length == n && z?.Length == n && heights?.Length == n && heights.All(h => double.IsFinite(h) && h > 0) &&
            model.GetPresentUnits() == units, "ETABS returned an incomplete storey list.");
        var entered = FloorRows.Select(FloorOf).ToArray();
        ModelWriteGuard.Require(entered.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == entered.Length, "Two floors have the same name. Correct them first.");
        var (merged, dropped) = ProjectSetup.Merge(entered, Enumerable.Range(0, n).OrderByDescending(i => z![i]).Select(i => (names![i], Math.Round(heights![i] * metres, 4))));
        if (dropped.Length > 0 && MessageBox.Show(this, "These floors are not in the ETABS model and will be removed from the list, with their grades and loads:\n\n" +
            string.Join("\n", dropped.Select(f => f.Name)) + "\n\nContinue?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        FillFloors(merged); Changed();
        Say($"Read {n} floors. {status.Text}");
    }

    // ---------- file ----------
    private bool MayDiscard()
    {
        items.EndEdit(); floors.EndEdit();
        return !dirty || MessageBox.Show(this, "Discard unsaved changes to the project setup?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private void OpenFile()
    {
        using var dialog = new OpenFileDialog { Filter = $"Project setup (*{ProjectSetup.Extension})|*{ProjectSetup.Extension}" };
        if (dialog.ShowDialog(this) == DialogResult.OK && MayDiscard()) OpenFrom(dialog.FileName);
    }

    internal void OpenFrom(string from)
    {
        try
        {
            var (setup, read) = ProjectSetup.Load(from);
            (path, hash) = (from, read); Fill(setup);
        }
        catch (Exception ex) { throw new InvalidDataException($"{Path.GetFileName(from)} was not opened. {ex.Message}", ex); }
    }

    private void Save(bool choose)
    {
        var setup = Current(); setup.Validate();
        string? target = path ?? (model != null && ReportSource.ModelFile(model) is string m && Path.IsPathFullyQualified(m) ? ProjectSetup.PathFor(m) : null);
        // A file this window did not open is replaced only through the dialog, which asks first.
        if (choose || target == null || path == null && File.Exists(target))
        {
            using var dialog = new SaveFileDialog { Filter = $"Project setup (*{ProjectSetup.Extension})|*{ProjectSetup.Extension}", OverwritePrompt = true,
                FileName = Path.GetFileName(target) ?? "project" + ProjectSetup.Extension, InitialDirectory = Path.GetDirectoryName(target) ?? "" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            target = dialog.FileName;
        }
        else if (path != null && File.Exists(path) && ProjectSetup.Hash(path) != hash)
            throw new InvalidOperationException("The setup file was changed by someone else after you opened it. Use Save as to keep both, or Open to read theirs.");
        hash = setup.Save(target); path = target; dirty = false;
        Summary(); Say("Saved to " + target);
    }
}
