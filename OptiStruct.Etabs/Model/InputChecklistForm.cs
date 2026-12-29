using System.Data;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>Compares the open model with its agreed inputs. Reads only.</summary>
internal sealed class InputChecklistForm(cSapModel model) : ChecklistForm(model, "Input checklist", "Compares the model with the agreed project setup. It does not check that the agreed values satisfy a code.",
    "PASS means the model matches the agreed value, not that the value meets a code.")
{
    protected override InputChecklist.Row[] Check(ProjectSetup setup, bool uls) => InputChecklist.Compare(setup, InputChecklist.Read(Model), uls);
}

/// <summary>Window shared by the checklists: ULS or SLS model, setup file, PASS / FAIL / NOT CHECKED rows and export.</summary>
internal abstract class ChecklistForm : Form
{
    protected readonly cSapModel Model;
    private readonly string scope, meaning;
    protected readonly FlowLayoutPanel Bar = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new(8) };
    private readonly ComboBox kind = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90, AccessibleName = "This model is" };
    private readonly ComboBox show = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130, AccessibleName = "Show" };
    protected readonly DataGridView grid = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells };
    protected readonly Label status = new() { Dock = DockStyle.Bottom, Height = 46, TextAlign = ContentAlignment.MiddleLeft, Padding = new(8, 0, 8, 0) };
    private readonly Label file = new() { AutoSize = true, Margin = new(12, 9, 4, 0) };
    private readonly Button export;
    private string? path;
    private DataTable? result, basis;

    protected abstract InputChecklist.Row[] Check(ProjectSetup setup, bool uls);
    /// <summary>What was chosen in the window, for the exported basis.</summary>
    protected virtual string Chosen => "";
    /// <summary>False when the project values are typed in the window instead of an Indian project setup.</summary>
    protected virtual bool NeedsSetup => true;

    protected ChecklistForm(cSapModel model, string title, string scope, string meaning)
    {
        Model = model; this.scope = scope; this.meaning = meaning;
        Text = title; Size = new(1180, 720); MinimumSize = new(900, 560); StartPosition = FormStartPosition.CenterParent;
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        foreach (var (name, weight) in new[] { ("Ref", 6), ("Item", 20), ("Agreed", 20), ("In the model", 24), ("Result", 9), ("Note", 32) })
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = name, FillWeight = weight, SortMode = DataGridViewColumnSortMode.NotSortable });
        kind.Items.AddRange(["", "ULS", "SLS"]); show.Items.AddRange(["All", InputChecklist.Fail, InputChecklist.NotChecked, InputChecklist.Pass, InputChecklist.NotNeeded]); show.SelectedIndex = 0;

        Button Press(string text, Action action)
        {
            var button = new Button { Text = text, AutoSize = true, MinimumSize = new(80, 32) };
            button.Click += (_, _) => { try { action(); } catch (Exception ex) { status.Text = ex.Message; } };
            return button;
        }
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new(8, 6, 8, 6) };
        Bar.Controls.AddRange([Caption("This model is"), kind, Press("Check model", Run), Caption("Show"), show]);
        if (NeedsSetup) Bar.Controls.AddRange([Press("Choose setup file…", Choose), file]);
        bottom.Controls.AddRange([export = Press("Export…", () => ScheduleExport.Save(this, result!, basis!)), Press("Close", Close)]);
        export.Enabled = false;
        Controls.AddRange([grid, status, Bar, bottom]);
        kind.SelectedIndexChanged += (_, _) => Clear("Press Check model.");
        show.SelectedIndexChanged += (_, _) => { foreach (DataGridViewRow r in grid.Rows) r.Visible = show.SelectedIndex == 0 || r.Cells["Result"].Value is string s && s == show.Text; };
        UiTheme.Apply(this);
        status.Text = "Choose whether this is the ULS or the SLS model, then press Check model. Nothing is changed in ETABS.";
        if (NeedsSetup && model != null) try { Use(ProjectSetup.Find(ReportSource.ModelFile(model))); } catch (Exception ex) { status.Text = ex.Message; } else Use(null);
    }

    protected static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new(8, 9, 2, 0) };
    private void Use(string? found)
    {
        path = found; file.Text = found == null ? "No project setup file found" : Path.GetFileName(found);
    }
    private void Choose()
    {
        using var dialog = new OpenFileDialog { Filter = $"Project setup (*{ProjectSetup.Extension})|*{ProjectSetup.Extension}" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        Use(dialog.FileName); Clear("Press Check model.");
    }
    protected void Clear(string message)
    {
        grid.Rows.Clear(); result = basis = null; export.Enabled = false; status.Text = message;
    }

    private void Run()
    {
        Clear("Reading the model…");
        ModelWriteGuard.Require(kind.Text != "", "Choose ULS or SLS first. The agreed stiffness factors differ.");
        ModelWriteGuard.Require(path != null || !NeedsSetup, "Save a project setup beside this model, or choose the setup file.");
        status.Refresh(); UseWaitCursor = true;
        try
        {
            var (setup, hash) = NeedsSetup ? ProjectSetup.Load(path!) : (null!, "");
            var before = ReportSource.Read(Model);
            var rows = Check(setup, kind.Text == "ULS");
            var table = new DataTable($"{Text}, {kind.Text} model");
            foreach (DataGridViewColumn c in grid.Columns) table.Columns.Add(c.HeaderText);
            foreach (var r in rows) table.Rows.Add(r.Ref, r.Item, r.Expected, r.Model, r.Result, r.Note);
            ReportSource.Stamp(table, before, ReportSource.Read(Model), DateTimeOffset.Now, Text);
            foreach (DataRow r in table.Rows)
            {
                var row = grid.Rows[grid.Rows.Add(r.ItemArray!)];
                (row.Cells["Result"].Style.BackColor, row.Cells["Result"].Style.ForeColor) = $"{r["Result"]}" switch
                {
                    InputChecklist.Pass => (UiTheme.PassBg, UiTheme.PassFg), InputChecklist.Fail => (UiTheme.FailBg, UiTheme.FailFg), InputChecklist.NotNeeded => (grid.DefaultCellStyle.BackColor, grid.DefaultCellStyle.ForeColor), _ => (UiTheme.WarnBg, UiTheme.WarnFg)
                };
            }
            var source = new DataTable("Basis"); source.Columns.Add("Item"); source.Columns.Add("Value");
            source.Rows.Add("Model", ReportSource.Describe(table)); if (NeedsSetup) { source.Rows.Add("Project setup file", path); source.Rows.Add("Setup file SHA-256", hash); }
            source.Rows.Add("Scope", scope);
            if (Chosen != "") source.Rows.Add("Chosen in the window", Chosen);
            (result, basis) = (table, source); export.Enabled = true; show.SelectedIndex = 0; grid.ClearSelection();
            int Count(string s) => rows.Count(r => r.Result == s);
            status.Text = $"{kind.Text} model: {Count(InputChecklist.Pass)} pass, {Count(InputChecklist.Fail)} fail, {Count(InputChecklist.NotChecked)} not checked{(Count(InputChecklist.NotNeeded) is > 0 and var none ? $", {none} not needed" : "")}. {meaning}";
        }
        finally { UseWaitCursor = false; }
    }
}
