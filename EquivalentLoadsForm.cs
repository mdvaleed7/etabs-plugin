using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using ETABSv1;
using static CSiNET8PluginExample1.GravityInventory;

namespace CSiNET8PluginExample1;

internal sealed class EquivalentLoadsForm : Form
{
    private readonly cSapModel _model;
    private readonly CheckedListBox _cases = new() { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
    private readonly NumericUpDown _gamma = new() { Minimum = 1, Maximum = 100, Value = 25, Increment = .5m, DecimalPlaces = 2, Width = 85 };
    private readonly CheckBox _empty = new() { Text = "Include zero-area rows", AutoSize = true };
    private readonly CheckBox _reviewed = new() { Text = "Review areas, unit gravity cases, gamma and sign basis", AutoSize = true };
    private readonly Button _calculate = new() { Text = "Calculate", AutoSize = true, Enabled = false };
    private readonly Button _export = new() { Text = "Export…", AutoSize = true, Enabled = false };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly DataGridView _areas = Grid(), _results = Grid();
    private readonly Panel _chart = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
    private DataTable? _inputs;
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 62, TextAlign = ContentAlignment.MiddleLeft };
    private Floor[] _floors = [];
    private string _file = "", _savedHash = "", _resultHash = "";
    private eUnits _units;
    private string[] _resultCases=[];
    private Dictionary<(string Case,string Story),double>? _resultCuts;
    private Dictionary<string,double>? _resultBase;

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
            _gamma, _empty, _reviewed, _calculate, _export]);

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
        picker.Controls.Add(new Label { Dock = DockStyle.Top, Height = 45, Text = "Unit-factor gravity cases\nNo shared load patterns or duplicate self-weight." });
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
        _cases.ItemCheck += (_, _) => InvalidateReview();
        _gamma.ValueChanged += (_, _) => InvalidateReview();
        _gamma.TextChanged += (_, _) => InvalidateReview();
        _empty.CheckedChanged += (_, _) => InvalidateReview();
        _areas.CellBeginEdit += (_, _) => InvalidateReview();
        _areas.CellValueChanged += (_, _) => InvalidateReview();
        _reviewed.CheckedChanged += (_,_)=>ClearResults();
        _export.Click += (_, _) =>
        {
            try { if (_results.DataSource is DataTable table){GuardModel();RequireFinished(_resultCases);
                if(_resultHash!=_savedHash||_resultCuts==null||_resultBase==null||
                    !Same(_resultCuts,AnalysisTables.VerticalForces(_model,_resultCases))||!Same(_resultBase,AnalysisTables.BaseForces(_model,_resultCases)))
                    throw new InvalidOperationException("Saved/native result roster changed. Recalculate current review.");
                GuardModel();ScheduleExport.Save(this,table,_inputs);} }
            catch(Exception ex){ClearResults();_status.Text=ex.Message;}
        };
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
        _resultHash = "";_resultCases=[];_resultCuts=null;_resultBase=null;
        _chart.Invalidate();
        _export.Enabled = false;
        _status.Text = "NOT CHECKED — review reported/overridden floor area, selected unit-factor gravity cases and gamma. Equivalent load/weight thickness only, not slab design.";
    }
    private static bool Same<T>(Dictionary<T,double> a,Dictionary<T,double> b) where T:notnull =>
        a.Count==b.Count&&a.All(k=>b.TryGetValue(k.Key,out var v)&&v==k.Value);
    private void InvalidateReview(){_reviewed.Checked=false;ClearResults();}
    private string HashModel()
    {
        string path=_model.GetModelFilename(true);
        if(string.IsNullOrWhiteSpace(path)||!Path.IsPathFullyQualified(path)||!File.Exists(path))
            throw new InvalidOperationException("An exact saved local ETABS model is required; no implicit save.");
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
    private void GuardModel()
    {
        if(_file!=_model.GetModelFilename(true)||_units!=_model.GetPresentUnits()||!_model.GetModelIsLocked()||_savedHash!=HashModel())
            throw new InvalidOperationException("Saved model path, hash, display units or analysed lock state changed. Read ETABS again.");
    }
    private void RequireFinished(string[] chosen)
    {
        if(!_model.GetModelIsLocked())throw new InvalidOperationException("Run analysis first.");
        int n=0;string[] names=[];int[] states=[];
        if(_model.Analyze.GetCaseStatus(ref n,ref names,ref states)!=0||n<1||names.Length!=n||states.Length!=n||
            names.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=n||chosen.Any(c=>!Enumerable.Range(0,n).Any(i=>names[i].Equals(c,StringComparison.OrdinalIgnoreCase)&&states[i]==4)))
            throw new InvalidOperationException("Every selected exact linear gravity case must be Finished; unavailable results not assumed zero.");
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
        _reviewed.Checked=false;
        _file = _model.GetModelFilename(true);
        _units = _model.GetPresentUnits();
        _savedHash=HashModel();
        GuardModel();
        var cases = Cases(_model).Where(c => c.Kind != "Other").ToArray();
        if (cases.Length == 0) throw new InvalidOperationException("No linear static gravity cases found.");
        _floors = Floors(_model);
        var defaults = DefaultCases(cases);
        foreach (var item in cases) _cases.Items.Add(item, defaults.Contains(item.Name));
        foreach (var floor in _floors) _areas.Rows.Add(floor.Name, floor.ElevationM, floor.AreaM2, "", floor.Note);
        GuardModel();
        _calculate.Enabled = true;
        _status.Text = $"{Path.GetFileName(_file)} | {_floors.Length} levels. Reported maximum material-table floor area is not a geometric footprint union. Review or override, then confirm exact case factors and unit weight.";
    }

    private void Compute()
    {
        if (!_areas.EndEdit()) throw new InvalidOperationException("Finish editing the current floor area.");
        GuardModel();
        var source = ReportSource.Read(_model);
        if(!_reviewed.Checked)throw new InvalidOperationException("Confirm current floor area, pattern factors/self-weight and equivalent unit-weight basis before calculation.");
        if(!decimal.TryParse(_gamma.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var gamma)||gamma<_gamma.Minimum||gamma>_gamma.Maximum)
            throw new InvalidDataException("Enter a finite equivalent unit weight in kN/m³.");
        var chosen = _cases.CheckedItems.Cast<Case>().ToArray();
        if (chosen.Length == 0) throw new InvalidOperationException("Select at least one gravity case.");
        static string Identity(Case c)=>string.Join("|",c.Name,c.Kind,c.Terms,string.Join(";",c.ReviewedTerms.Select(t=>FormattableString.Invariant($"{t.Pattern}:{t.Kind}:{t.Factor:R}:{t.SelfWeightMultiplier:R}"))));
        if (_model.GetModelFilename(true) != _file || !Floors(_model).SequenceEqual(_floors) ||
            chosen.Select(Identity).Except(Cases(_model).Select(Identity)).Any())
            throw new InvalidOperationException("The model, levels or cases changed. Read ETABS again.");
        ValidateReviewedSelection(chosen);
        var edited = _floors.ToArray();
        for (int i = 0; i < edited.Length; i++)
        {
            string? text = _areas.Rows[i].Cells["Override"].Value?.ToString();
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double area) ||
                !double.IsFinite(area) || area < 0)
                throw new InvalidDataException($"Enter a nonnegative area in m² for {edited[i].Name}.");
            edited[i] = edited[i] with { AreaM2 = area, Note = "User-reviewed plan-area override" };
        }
        string[] names = chosen.Select(c => c.Name).ToArray();
        RequireFinished(names);
        var cuts=AnalysisTables.VerticalForces(_model,names);
        var baseReactions=AnalysisTables.BaseForces(_model,names);
        RequireSignedBaseBalance(edited,chosen,cuts,baseReactions);
        RequireFinished(names);GuardModel();
        var table=Calculate(edited,chosen,cuts,(double)gamma,_empty.Checked);
        var comparison=CompareBase((double)table.ExtendedProperties["loadKN"]!,baseReactions.Values.Sum());
        table.TableName=$"Signed equivalent load review | {Path.GetFileName(_file)} | {comparison}";
        var inputs = new DataTable($"Gravity inputs • {Path.GetFileName(_file)} • concrete {gamma:G} kN/m³");
        foreach (string key in new[] { "Storey", "Case", "Category", "Pattern factors", "Area source", "Saved EDB SHA256", "Native units", "Self-weight multiplier", "Basis" })
            inputs.Columns.Add(key);
        foreach (string key in new[] { "ETABS area (m²)", "Used area (m²)", "Bottom P (kN)", "Base FZ upward (kN)", "Gamma (kN/m³)" })
            inputs.Columns.Add(key, typeof(double));
        for (int i = 0; i < edited.Length; i++)
        foreach (var item in chosen)
            inputs.Rows.Add(edited[i].Name,item.Name,item.Kind,item.Terms,edited[i].Note,_savedHash,_units.ToString(),
                item.ReviewedTerms.Sum(t=>t.SelfWeightMultiplier).ToString("R",CultureInfo.InvariantCulture),"User-reviewed unit-factor linear gravity only; signed P and base FZ, equivalent arithmetic NOT slab thickness or adopted code design",
                _floors[i].AreaM2,edited[i].AreaM2,cuts[(item.Name,edited[i].Name)],baseReactions[item.Name],(double)gamma);
        var after = ReportSource.Read(_model);
        var acquired = DateTimeOffset.UtcNow;
        ReportSource.Stamp(table, source, after, acquired, "Equivalent gravity loads, selected finished linear cases");
        ReportSource.Stamp(inputs, source, after, acquired, "Equivalent gravity loads, reviewed input basis");
        _inputs = inputs;
        _resultHash = _savedHash;_resultCases=names;_resultCuts=cuts;_resultBase=baseReactions;
        _chart.AutoScrollMinSize = new Size(0, table.Rows.Count * 30 + 15);
        _chart.Invalidate();
        _tabs.SelectedIndex = 1;
        _results.DataSource = table;
        SessionReportStore.RecordModuleRun("Equivalent loads & thickness", table, inputs);
        _results.Columns[0].Frozen = true;
        foreach (DataGridViewColumn col in _results.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;
        _export.Enabled = true;
        _status.Text = comparison + Environment.NewLine +
            "Zero-area levels excluded from average, signed negative increments retained as review diagnostics; mixed cases total only. Equivalent mm = load/area/gamma, NOT construction/design thickness.";
    }
}
