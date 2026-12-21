using System.Data;
using System.Globalization;
using System.Text;

namespace CSiNET8PluginExample1;

/// <summary>
/// Interactive Time-Dependent Axial Shortening &amp; Camber Presetting Studio
/// (IS 456:2000 Cl. 6.2.4/6.2.5 and fib Model Code 2010 AAEM elastic + creep + shrinkage).
/// </summary>
internal sealed class AxialShorteningStudioForm : Form
{
    private readonly ComboBox _cmbModel = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 175 };
    private readonly ComboBox _cmbCement = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly NumericUpDown _numRh = Num(65, 20, 99, 0);
    private readonly NumericUpDown _numTargetDays = Num(3650, 30, 36500, 0);
    private readonly NumericUpDown _numCycle = Num(7, 1, 60, 0);
    private readonly NumericUpDown _numBay = Num(7.5m, 1, 30, 2);
    private readonly NumericUpDown _numGroup = Num(3, 1, 15, 0);
    private readonly ComboBox _cmbChart = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
    private readonly Label _banner = new() { Dock = DockStyle.Top, Height = 48, BackColor = Color.FromArgb(240, 245, 251), ForeColor = Color.FromArgb(15, 58, 108), Padding = new Padding(10, 6, 10, 6), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
    private readonly DataGridView _resGrid = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };
    private readonly WindProfileChartControl _chart = new() { Dock = DockStyle.Fill };
    private readonly DataTable _inputTable = CreateStackSchema();
    private readonly DataGridView _inputGrid = new() { Dock = DockStyle.Fill, AllowUserToAddRows = true, AllowUserToDeleteRows = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };

    private ShorteningAuditReport? _last;
    private DataTable? _lastTable;

    internal AxialShorteningStudioForm()
    {
        Text = "Time-Dependent Axial Shortening & Camber Presetting Studio (fib MC2010 / IS 456)";
        Size = new Size(1340, 800);
        MinimumSize = new Size(1020, 620);
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(10);

        _cmbModel.Items.AddRange(["fib Model Code 2010", "IS 456:2000 Cl. 6.2"]);
        _cmbModel.SelectedIndex = 0;
        _cmbCement.Items.AddRange(["Class N (Normal)", "Class R (Rapid)", "Class S (Slow)"]);
        _cmbCement.SelectedIndex = 0;
        _cmbChart.Items.AddRange([
            "Column vs Core Wall Post-Cast Shortening (mm)",
            "Column Breakdown: Elastic / Creep / Shrinkage (mm)",
            "Differential Shortening: Uncompensated vs Residual (mm)"
        ]);
        _cmbChart.SelectedIndex = 0;
        _cmbChart.SelectedIndexChanged += (_, _) => UpdateChart();

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 8) };
        var btnCalc = MakeBtn("▶ Calculate Shortening", Color.FromArgb(15, 76, 129), Color.White);
        var btnSample = MakeBtn("30-Storey Tall Sample", Color.White, Color.FromArgb(24, 58, 93));
        var btnExpTable = MakeBtn("Export Schedule / Add to Report…", Color.White, Color.FromArgb(24, 58, 93));
        var btnExpReport = MakeBtn("Export Report (HTML/DOCX/PDF)…", Color.White, Color.FromArgb(24, 58, 93));

        btnCalc.Click += (_, _) => Calculate();
        btnSample.Click += (_, _) => { SeedSample(); Calculate(); };
        btnExpTable.Click += (_, _) => { if (_lastTable != null) ScheduleExport.Save(this, _lastTable); };
        btnExpReport.Click += (_, _) => ExportReport();

        bar.Controls.Add(btnCalc);
        bar.Controls.Add(new Label { Text = "Model:", AutoSize = true, Margin = new Padding(8, 7, 2, 0) }); bar.Controls.Add(_cmbModel);
        bar.Controls.Add(new Label { Text = "Cement:", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_cmbCement);
        bar.Controls.Add(new Label { Text = "RH%:", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_numRh);
        bar.Controls.Add(new Label { Text = "Day:", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_numTargetDays);
        bar.Controls.Add(new Label { Text = "Cycle(d):", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_numCycle);
        bar.Controls.Add(new Label { Text = "Bay(m):", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_numBay);
        bar.Controls.Add(new Label { Text = "Preset grp:", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_numGroup);
        bar.SetFlowBreak(_numGroup, true);
        bar.Controls.AddRange([btnSample, btnExpTable, btnExpReport, new Label { Text = "Chart:", AutoSize = true, Margin = new Padding(12, 7, 2, 0) }, _cmbChart]);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        var tabRes = new TabPage("1. Shortening Results & Charts");
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterDistance = 780 };
        split.Panel1.Controls.Add(_resGrid);
        split.Panel2.Controls.Add(_chart);
        tabRes.Controls.Add(split);

        var tabIn = new TabPage("2. Column & Wall Stack Inputs");
        _inputGrid.DataSource = _inputTable;
        tabIn.Controls.Add(_inputGrid);

        tabs.TabPages.AddRange([tabRes, tabIn]);
        Controls.Add(tabs);
        Controls.Add(_banner);
        Controls.Add(bar);
        UiTheme.Apply(this);

        SeedSample();
        Calculate();
    }

    private static NumericUpDown Num(decimal val, decimal min, decimal max, int d) =>
        new() { Minimum = min, Maximum = max, DecimalPlaces = d, Value = val, Width = 72 };

    private static Button MakeBtn(string text, Color back, Color fore)
    {
        var b = new Button { Text = text, AutoSize = true, UseMnemonic = false, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore, Padding = new Padding(8, 3, 8, 3), Margin = new Padding(4, 2, 4, 2) };
        b.FlatAppearance.BorderColor = Color.LightSteelBlue;
        return b;
    }

    private static DataTable CreateStackSchema()
    {
        var t = new DataTable("Stacks");
        t.Columns.Add("Story", typeof(string));
        t.Columns.Add("Height (m)", typeof(double));
        t.Columns.Add("fck (MPa)", typeof(double));
        t.Columns.Add("Col Area (m²)", typeof(double));
        t.Columns.Add("Col h0 (mm)", typeof(double));
        t.Columns.Add("Col Rho", typeof(double));
        t.Columns.Add("Col Dead (kN)", typeof(double));
        t.Columns.Add("Col SDL (kN)", typeof(double));
        t.Columns.Add("Col Live (kN)", typeof(double));
        t.Columns.Add("Wall Area (m²)", typeof(double));
        t.Columns.Add("Wall h0 (mm)", typeof(double));
        t.Columns.Add("Wall Rho", typeof(double));
        t.Columns.Add("Wall Dead (kN)", typeof(double));
        t.Columns.Add("Wall SDL (kN)", typeof(double));
        t.Columns.Add("Wall Live (kN)", typeof(double));
        return t;
    }

    private void SeedSample()
    {
        _inputTable.Rows.Clear();
        const int n = 30;
        for (int i = 1; i <= n; i++)
        {
            int rem = n - i + 1;
            double h = i == 1 ? 4.2 : 3.2;
            double fck = i <= 10 ? 50 : (i <= 20 ? 40 : 35);
            double colA = i <= 10 ? 0.64 : (i <= 20 ? 0.49 : 0.36); // 800->700->600 square column
            double colH0 = 2.0 * colA * 1e6 / (4.0 * Math.Sqrt(colA) * 1000.0);
            double wallA = 2.10; // 6.0m x 0.35m core wall segment
            double wallH0 = 350.0;
            _inputTable.Rows.Add($"L{i:00}", h, fck,
                colA, Math.Round(colH0, 0), 0.025, rem * 380.0, rem * 110.0, rem * 140.0,
                wallA, wallH0, 0.010, rem * 520.0, rem * 150.0, rem * 180.0);
        }
    }

    private void Calculate()
    {
        try
        {
            _inputGrid.EndEdit();
            var colStack = new List<ShorteningSegmentInput>();
            var wallStack = new List<ShorteningSegmentInput>();
            static double D(DataRow r, string k, double fb) =>
                r[k] != DBNull.Value && double.TryParse(Convert.ToString(r[k], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fb;

            foreach (DataRow r in _inputTable.Rows)
            {
                if (r.RowState == DataRowState.Deleted) continue;
                string name = Convert.ToString(r["Story"])?.Trim() ?? "";
                if (string.IsNullOrEmpty(name)) continue;
                double h = D(r, "Height (m)", 3.2), fck = D(r, "fck (MPa)", 40);
                colStack.Add(new(name, h, fck, D(r, "Col Area (m²)", 0.5), D(r, "Col h0 (mm)", 350), D(r, "Col Rho", 0.02),
                    D(r, "Col Dead (kN)", 0), D(r, "Col SDL (kN)", 0), D(r, "Col Live (kN)", 0)));
                wallStack.Add(new(name, h, fck, D(r, "Wall Area (m²)", 2.0), D(r, "Wall h0 (mm)", 350), D(r, "Wall Rho", 0.01),
                    D(r, "Wall Dead (kN)", 0), D(r, "Wall SDL (kN)", 0), D(r, "Wall Live (kN)", 0)));
            }

            var set = new ShorteningSettings
            {
                CreepModel = _cmbModel.SelectedIndex == 1 ? ConcreteCreepModel.Is456_2000 : ConcreteCreepModel.FibModelCode2010,
                CementClass = (CementStrengthClass)Math.Max(0, _cmbCement.SelectedIndex),
                RelativeHumidityPct = (double)_numRh.Value,
                TargetTimeDays = (double)_numTargetDays.Value,
                FloorCycleDays = (double)_numCycle.Value,
                BaySpanBetweenStacksM = (double)_numBay.Value,
                CamberGroupSizeStoreys = (int)_numGroup.Value
            };

            _last = AxialShorteningEngine.Evaluate(set, colStack, wallStack);
            _lastTable = AxialShorteningEngine.ToDataTable(_last);
            _resGrid.DataSource = _lastTable;

            _banner.Text = $"{set.CreepModel} (T={set.TargetTimeDays:F0}d, RH={set.RelativeHumidityPct:F0}%)  |  " +
                $"Max Col Post: {_last.MaxColPostShorteningMm:F1} mm  •  Max Wall Post: {_last.MaxWallPostShorteningMm:F1} mm  •  " +
                $"Max Diff: {_last.MaxDifferentialMm:F1} mm (Tilt 1/{(1.0 / Math.Max(_last.MaxTilt, 1e-9)):F0} -> {(_last.AllTiltPassed ? "PASS" : "PRESET REQUIRED")})  •  Residual after Preset: {_last.MaxResidualDiffMm:F1} mm";
            UpdateChart();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void UpdateChart()
    {
        if (_last == null) return;
        switch (_cmbChart.SelectedIndex)
        {
            case 1:
                _chart.SetData("Column Post-Cast Shortening Components", "Shortening (mm)", [
                    new("Creep", Color.FromArgb(180, 50, 50), _last.Rows.Select(r => (r.ColPostCreepMm, r.ElevationM)).ToArray()),
                    new("Elastic", Color.FromArgb(15, 76, 129), _last.Rows.Select(r => (r.ColPostElasticMm, r.ElevationM)).ToArray(), Dashed: true),
                    new("Shrinkage", Color.FromArgb(24, 128, 76), _last.Rows.Select(r => (r.ColPostShrinkMm, r.ElevationM)).ToArray(), Dashed: true)
                ]);
                break;
            case 2:
                _chart.SetData("Differential Shortening: Raw vs Post-Preset Residual", "|Differential| (mm)", [
                    new("Uncompensated |Col - Wall|", Color.FromArgb(180, 50, 50), _last.Rows.Select(r => (Math.Abs(r.DifferentialMm), r.ElevationM)).ToArray()),
                    new("Residual after Presetting", Color.FromArgb(24, 128, 76), _last.Rows.Select(r => (Math.Abs(r.ResidualDiffMm), r.ElevationM)).ToArray(), Dashed: true)
                ]);
                break;
            default:
                _chart.SetData("Post-Cast Axial Shortening: Column vs Core Wall", "Post-Cast Shortening (mm)", [
                    new("Column Stack", Color.FromArgb(15, 76, 129), _last.Rows.Select(r => (r.ColPostTotalMm, r.ElevationM)).ToArray()),
                    new("Core Wall Stack", Color.FromArgb(24, 128, 76), _last.Rows.Select(r => (r.WallPostTotalMm, r.ElevationM)).ToArray(), Dashed: true)
                ]);
                break;
        }
    }

    private void ExportReport()
    {
        if (_last == null) return;
        using var dlg = new SaveFileDialog { Filter = "HTML (*.html)|*.html|Word (*.docx)|*.docx|PDF (*.pdf)|*.pdf", FileName = $"AxialShortening-{DateTime.Now:yyyyMMdd}" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        string html = AxialShorteningEngine.BuildHtmlReport(_last);
        if (Path.GetExtension(dlg.FileName).Equals(".html", StringComparison.OrdinalIgnoreCase))
            File.WriteAllText(dlg.FileName, html, new UTF8Encoding(false));
        else
            WordReportExporter.Save(dlg.FileName, html);
        MessageBox.Show(this, "Saved shortening report.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
