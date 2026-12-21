using System.Data;
using System.Globalization;
using ETABSv1;
using static CSiNET8PluginExample1.GravityInventory;

namespace CSiNET8PluginExample1;

internal sealed class EquivalentLoadsForm : Form
{
    private readonly cSapModel _model;
    private readonly CheckedListBox _cases = new() { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
    private readonly NumericUpDown _gamma = new() { Minimum = 1, Maximum = 100, Value = 25, Increment = .5m, DecimalPlaces = 2, Width = 85 };
    private readonly CheckBox _empty = new() { Text = "Include zero-area rows", AutoSize = true };
    private readonly Button _calculate = new() { Text = "Calculate", AutoSize = true, Enabled = false };
    private readonly Button _export = new() { Text = "Export…", AutoSize = true, Enabled = false };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly DataGridView _areas = Grid(), _results = Grid();
    private readonly Panel _chart = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
    private DataTable? _inputs;
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 62, TextAlign = ContentAlignment.MiddleLeft };
    private Floor[] _floors = [];
    private string _file = "";

    internal EquivalentLoadsForm(cSapModel model)
    {
        _model = model;
        Text = "Equivalent storey loads and thickness • gravity review";
        Size = new(1200, 730);
        MinimumSize = new(910, 540);
        StartPosition = FormStartPosition.CenterParent;
        Padding = new(10);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        var read = new Button { Text = "Read ETABS", AutoSize = true };
        bar.Controls.AddRange([read, new Label { AutoSize = true, Text = "Concrete weight (kN/m³)", Margin = new(10, 7, 0, 0) },
            _gamma, _empty, _calculate, _export]);

        var picker = new Panel { Dock = DockStyle.Left, Width = 280, Padding = new(0, 4, 8, 0) };
        var shortcuts = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        foreach (string group in new[] { "Gravity", "Dead only", "None" })
        {
            var button = new Button { Text = group, AutoSize = true };
            button.Click += (_, _) =>
            {
                for (int i = 0; i < _cases.Items.Count; i++)
                    _cases.SetItemChecked(i, group == "Gravity" || group == "Dead only" && ((Case)_cases.Items[i]).Kind == "Dead");
            };
            shortcuts.Controls.Add(button);
        }
        picker.Controls.Add(_cases);
        picker.Controls.Add(shortcuts);
        picker.Controls.Add(new Label { Dock = DockStyle.Top, Height = 45, Text = "Linear gravity cases\nCheck for overlapping load patterns." });
        _tabs.TabPages.Add(new TabPage("Areas • blank override restores ETABS") { Controls = { _areas } });
        _tabs.TabPages.Add(new TabPage("Storey results") { Controls = { _results } });
        _tabs.TabPages.Add(new TabPage("Total equivalent • mm") { Controls = { _chart } });
        _chart.Paint += (_, e) => DrawChart(e.Graphics);
        _chart.Resize += (_, _) => _chart.Invalidate();
        _chart.Scroll += (_, _) => _chart.Invalidate();
        _areas.Columns.Add("Story", "Storey");
        _areas.Columns.Add("Z", "Level (m)");
        _areas.Columns.Add("Area", "ETABS (m²)");
        _areas.Columns.Add("Override", "Override (m²)");
        _areas.Columns.Add("Source", "Area source");
        _areas.ReadOnly = false;
        foreach (DataGridViewColumn column in _areas.Columns)
        {
            column.ReadOnly = column.Name != "Override";
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        }
        _areas.Columns["Override"]!.DefaultCellStyle.BackColor = Color.AliceBlue;
        Controls.AddRange([_tabs, picker, bar, _status]);
        _status.Text = "Read a model with analysed linear static gravity cases. Results use ETABS display filters. No model changes.";
        read.Click += (_, _) => Run(Read);
        _calculate.Click += (_, _) => Run(Compute);
        _cases.ItemCheck += (_, _) => ClearResults();
        _gamma.ValueChanged += (_, _) => ClearResults();
        _empty.CheckedChanged += (_, _) => ClearResults();
        _areas.CellValueChanged += (_, _) => ClearResults();
        _export.Click += (_, _) => { if (_results.DataSource is DataTable table) ScheduleExport.Save(this, table, _inputs); };
    }

    private void DrawChart(Graphics g)
    {
        if (_results.DataSource is not DataTable table || _chart.ClientSize.Width < 260) return;
        var rows = table.AsEnumerable().Where(r => !r.IsNull("Level (m)") && !r.IsNull("Total (mm)")).ToArray();
        if (rows.Length == 0) return;
        double max = rows.Max(r => Math.Abs((double)r["Total (mm)"]));
        float x = rows.Any(r => (double)r["Total (mm)"] < 0) ? _chart.ClientSize.Width / 2f + 48 : 120;
        float width = _chart.ClientSize.Width - x - 80;
        g.TranslateTransform(0, _chart.AutoScrollPosition.Y);
        g.DrawLine(Pens.Gray, x, 6, x, rows.Length * 30 + 8);
        for (int i = 0; i < rows.Length; i++)
        {
            var r = rows[i];
            float y = 8 + 30 * i;
            double value = (double)r["Total (mm)"];
            float extent = max == 0 ? 0 : width * (float)(value / max);
            g.DrawString(r[0].ToString(), Font, Brushes.MidnightBlue, new RectangleF(5, y, 110, 22));
            g.FillRectangle(value < 0 ? Brushes.IndianRed : Brushes.Teal, Math.Min(x, x + extent), y, Math.Abs(extent), 17);
            g.DrawString(value.ToString("G5"), Font, Brushes.Black, x + extent + (value < 0 ? -60 : 5), y);
        }
    }

    private static DataGridView Grid() => new()
    {
        Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, ReadOnly = true,
        RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
        DefaultCellStyle = new DataGridViewCellStyle { Format = "G8" }
    };

    private void ClearResults()
    {
        _results.DataSource = null;
        _inputs = null;
        _chart.Invalidate();
        _export.Enabled = false;
        _status.Text = "Review floor areas and gravity cases, then calculate. Mixed cases contribute to total only.";
    }

    private void Run(Action action)
    {
        ClearResults();
        try { UseWaitCursor = true; action(); }
        catch (Exception ex) { _status.Text = ex.Message; }
        finally { UseWaitCursor = false; }
    }

    private void Read()
    {
        _calculate.Enabled = false;
        _areas.Rows.Clear();
        _cases.Items.Clear();
        _tabs.SelectedIndex = 0;
        _file = _model.GetModelFilename();
        var cases = Cases(_model).Where(c => c.Kind != "Other").ToArray();
        if (cases.Length == 0) throw new InvalidOperationException("No linear static gravity cases found.");
        _floors = Floors(_model);
        var defaults = DefaultCases(cases);
        foreach (var item in cases) _cases.Items.Add(item, defaults.Contains(item.Name));
        foreach (var floor in _floors) _areas.Rows.Add(floor.Name, floor.ElevationM, floor.AreaM2, "", floor.Note);
        _calculate.Enabled = true;
        _status.Text = $"{Path.GetFileName(_file)} • {_floors.Length} levels. Check the largest reported floor area at each level. " +
            "Defaults skip cases that repeat a selected pattern. Review factors, then enter missing areas in the blue column.";
    }

    private void Compute()
    {
        if (!_areas.EndEdit()) throw new InvalidOperationException("Finish editing the current floor area.");
        if (!_model.GetModelIsLocked()) throw new InvalidOperationException("Run the gravity analysis in ETABS first.");
        var chosen = _cases.CheckedItems.Cast<Case>().ToArray();
        if (chosen.Length == 0) throw new InvalidOperationException("Select at least one gravity case.");
        static (string, string, string) Identity(Case c) => (c.Name, c.Kind, c.Terms);
        if (_model.GetModelFilename() != _file || !Floors(_model).SequenceEqual(_floors) ||
            chosen.Select(Identity).Except(Cases(_model).Select(Identity)).Any())
            throw new InvalidOperationException("The model, levels or cases changed. Read ETABS again.");
        var edited = _floors.ToArray();
        for (int i = 0; i < edited.Length; i++)
        {
            string? text = _areas.Rows[i].Cells["Override"].Value?.ToString();
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double area) ||
                !double.IsFinite(area) || area < 0)
                throw new InvalidDataException($"Enter a nonnegative area in m² for {edited[i].Name}.");
            edited[i] = edited[i] with { AreaM2 = area, Note = "Manual override" };
        }
        string[] names = chosen.Select(c => c.Name).ToArray();
        var cuts = AnalysisTables.VerticalForces(_model, names);
        var table = Calculate(edited, chosen, cuts, (double)_gamma.Value, _empty.Checked);
        string comparison;
        try
        {
            comparison = CompareBase((double)table.ExtendedProperties["loadKN"]!, AnalysisTables.BaseForce(_model, names));
        }
        catch (Exception ex) { comparison = $"Base reaction comparison unavailable. {ex.Message}"; }
        var repeated = chosen.SelectMany(c => c.Patterns).GroupBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
        if (repeated.Length > 0) comparison = $"Possible double count of {string.Join(", ", repeated)}. " + comparison;
        table.TableName = $"{Path.GetFileName(_file)} • {comparison} • {table.TableName}";
        var inputs = new DataTable($"Gravity inputs • {Path.GetFileName(_file)} • concrete {(double)_gamma.Value:G} kN/m³");
        foreach (string key in new[] { "Storey", "Case", "Category", "Pattern factors", "Area source" })
            inputs.Columns.Add(key);
        foreach (string key in new[] { "ETABS area (m²)", "Used area (m²)", "Bottom P (kN)" })
            inputs.Columns.Add(key, typeof(double));
        for (int i = 0; i < edited.Length; i++)
        foreach (var item in chosen)
            inputs.Rows.Add(edited[i].Name, item.Name, item.Kind, item.Terms, edited[i].Note, _floors[i].AreaM2,
                edited[i].AreaM2, cuts[(item.Name, edited[i].Name)]);
        _inputs = inputs;
        _chart.AutoScrollMinSize = new Size(0, table.Rows.Count * 30 + 15);
        _chart.Invalidate();
        _tabs.SelectedIndex = 1;
        _results.DataSource = table;
        _results.Columns[0].Frozen = true;
        foreach (DataGridViewColumn col in _results.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;
        _export.Enabled = true;
        _status.Text = comparison + Environment.NewLine +
            "Zero-area floors are excluded from averages. Mixed cases affect total only. Review negative increments.";
    }
}
