using ETABSv1;
using System.Data;

namespace CSiNET8PluginExample1;

internal sealed class ReviewTab : TabPage
{
    private readonly ComboBox _type = new() { Width = 250, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly DataGridView _input = new() { Dock = DockStyle.Fill, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
    private readonly DataGridView _output = new() { Dock = DockStyle.Fill, ReadOnly = true,
        AllowUserToAddRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };
    private readonly Label _note = new() { Dock = DockStyle.Top, Height = 65, Padding = new Padding(6) };
    private readonly DataTable[] _inputs = ReviewSheets.Sheets.Select(sheet =>
    {
        var table = new DataTable(sheet.Name);
        table.Columns.Add("Storey / case / step");
        foreach (string field in sheet.Inputs) table.Columns.Add(field);
        return table;
    }).ToArray();

    internal void SelectSheet(int index) => _type.SelectedIndex = index;

    internal ReviewTab(Func<cSapModel> getModel) : base("Review and drafting")
    {
        var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(5) };
        void ButtonFor(string text, Action run)
        {
            var button = new Button { Text = text, AutoSize = true };
            button.Click += (_, _) =>
            {
                try { run(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            tools.Controls.Add(button);
        }
        ButtonFor("Beam plan and results…", () => { using var form = new BeamPlanForm(getModel()); form.ShowDialog(this); });
        ButtonFor("Column schedule…", () => { using var form = new ColumnScheduleForm(getModel()); form.ShowDialog(this); });
        tools.SetFlowBreak(tools.Controls[tools.Controls.Count - 1], true);
        tools.Controls.Add(_type);
        ButtonFor("Paste rows", Paste);
        ButtonFor("Calculate", () => Calculate());
        ButtonFor("Export…", () => ScheduleExport.Save(this, Calculate()));
        ButtonFor("Clear rows", () =>
        {
            if (MessageBox.Show(this, "Clear the current input rows?", Text, MessageBoxButtons.YesNo) == DialogResult.Yes)
            {
                _inputs[_type.SelectedIndex].Clear();
                _output.DataSource = null;
            }
        });
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Height = 440, SplitterDistance = 210 };
        split.Panel1.Controls.Add(_input);
        split.Panel2.Controls.Add(_output);
        Controls.AddRange([split, _note, tools]);
        _input.CellBeginEdit += (_, _) => _output.DataSource = null;
        _input.UserDeletedRow += (_, _) => _output.DataSource = null;
        _type.SelectedIndexChanged += (_, _) =>
        {
            _output.DataSource = null;
            _input.DataSource = _inputs[_type.SelectedIndex];
            foreach (DataGridViewColumn c in _input.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            _note.Text = ReviewSheets.Sheets[_type.SelectedIndex].Note +
                "\r\nManual review only • Paste tab-separated rows without headers. No model updates or compliance verdicts.";
        };
        _type.Items.AddRange(ReviewSheets.Sheets.Select(s => s.Name).ToArray());
        _type.SelectedIndex = 0;
    }

    private void Paste()
    {
        var table = _inputs[_type.SelectedIndex];
        var rows = Clipboard.GetText().ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('\t')).ToArray();
        if (rows.Length == 0 || rows.Any(row => row.Length != table.Columns.Count))
            throw new InvalidOperationException($"Paste {table.Columns.Count} columns, including the identifier.");
        _output.DataSource = null;
        foreach (var row in rows) table.Rows.Add(row);
    }

    private DataTable Calculate()
    {
        _output.DataSource = null;
        _input.EndEdit();
        var data = _inputs[_type.SelectedIndex];
        BindingContext![data]!.EndCurrentEdit();
        var output = ReviewSheets.Calculate(_type.SelectedIndex, data.AsEnumerable()
            .Select(r => r.ItemArray.Select(c => c?.ToString() ?? "").ToArray()));
        _output.DataSource = output;
        return output;
    }
}
