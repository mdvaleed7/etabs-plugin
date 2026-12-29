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
    private readonly WindProfileChartControl _chart = new() { Dock = DockStyle.Fill, YAxisLabel = "Elevation (m)" };
    private readonly DataTable _inputTable = CreateStackSchema();
    private readonly DataGridView _inputGrid = new() { Dock = DockStyle.Fill, AllowUserToAddRows = true, AllowUserToDeleteRows = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };

    private readonly CheckBox _reviewed = new() { AutoSize = true, Text = "Manual inputs reviewed (not design approval)", Margin = new Padding(7, 8, 0, 0) };
    private readonly Button _exportTable = MakeBtn("Export preliminary schedule", Color.White, Color.FromArgb(24, 58, 93));
    private readonly Button _exportReport = MakeBtn("Export preliminary report", Color.White, Color.FromArgb(24, 58, 93));
    private readonly NumericUpDown _numSlabLag = Num(3, 1, 120, 0), _numSdlLag = Num(45, 0, 2000, 0),
        _numLiveLag = Num(90, 0, 2000, 0), _numLiveFraction = Num(.25m, 0, 1, 2),
        _numChi = Num(.80m, 0, 1, 2), _numEs = Num(200000, 100000, 300000, 0),
        _numTilt = Num(.002m, .0001m, .02m, 4), _numRound = Num(5, 1, 50, 0);
    private bool _demo, _seeding, _invalidCell;
    private ShorteningAuditReport? _last;
    private DataTable? _lastTable,_lastBasis;

    internal AxialShorteningStudioForm() : this(null) { }

    internal AxialShorteningStudioForm(ETABSv1.cSapModel? model)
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
        var btnSample = MakeBtn("Load 30-storey synthetic demo", Color.White, Color.FromArgb(24, 58, 93));

        btnCalc.Click += (_, _) => Calculate();
        btnSample.Click += (_, _) => SeedSample();
        _exportTable.Click += (_, _) => { if (_lastTable != null) ScheduleExport.Save(this, _lastTable,_lastBasis); };
        _exportReport.Click += (_, _) => ExportReport();
        _reviewed.CheckedChanged += (_, _) => InvalidateResults();
        foreach(var combo in new[]{_cmbModel,_cmbCement}) combo.SelectedIndexChanged += (_,_)=>SettingsChanged();
        foreach(var num in new[]{_numRh,_numTargetDays,_numCycle,_numBay,_numGroup,_numSlabLag,_numSdlLag,_numLiveLag,_numLiveFraction,_numChi,_numEs,_numTilt,_numRound})
        { num.ValueChanged += (_,_)=>SettingsChanged(); num.TextChanged += (_,_)=>SettingsChanged(); }
        _inputGrid.CellBeginEdit += (_,_)=>InvalidateResults();
        _inputGrid.DataError += (_,e)=>{_invalidCell=true;e.ThrowException=false;InvalidateResults();_banner.Text="NOT CHECKED: correct the invalid cell before calculating.";};
        _inputTable.RowChanged += (_,_)=>InputsChanged();
        _inputTable.RowDeleted += (_,_)=>InputsChanged();

        bar.Controls.Add(btnCalc);
        bar.Controls.Add(new Label { Text = "Model:", AutoSize = true, Margin = new Padding(8, 7, 2, 0) }); bar.Controls.Add(_cmbModel);
        bar.Controls.Add(new Label { Text = "Cement:", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_cmbCement);
        bar.Controls.Add(new Label { Text = "RH%:", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_numRh);
        bar.Controls.Add(new Label { Text = "Day:", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_numTargetDays);
        bar.Controls.Add(new Label { Text = "Cycle(d):", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_numCycle);
        bar.Controls.Add(new Label { Text = "Bay(m):", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_numBay);
        bar.Controls.Add(new Label { Text = "Preset grp:", AutoSize = true, Margin = new Padding(6, 7, 2, 0) }); bar.Controls.Add(_numGroup);
        bar.SetFlowBreak(_numGroup, true);
        void Add(string label, Control input){bar.Controls.Add(new Label {Text=label,AutoSize=true,Margin=new Padding(6,7,2,0)});bar.Controls.Add(input);}
        Add("Slab lag(d)",_numSlabLag); Add("SDL lag(d)",_numSdlLag); Add("Occupancy lag(d)",_numLiveLag);
        Add("Sustained LL",_numLiveFraction); Add("AAEM chi",_numChi); Add("Es(MPa)",_numEs); Add("Tilt limit",_numTilt); Add("Preset round(mm)",_numRound);
        bar.SetFlowBreak(_numRound,true);
        bar.Controls.AddRange([btnSample, _reviewed, _exportTable, _exportReport, new Label { Text = "Chart:", AutoSize = true, Margin = new Padding(12, 7, 2, 0) }, _cmbChart]);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        var tabRes = new TabPage("1. Shortening Results & Charts");
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
        Shown += (_, _) => split.SplitterDistance = split.ClientSize.Width * 3 / 5;
        split.Panel1.Controls.Add(_resGrid);
        split.Panel2.Controls.Add(_chart);
        tabRes.Controls.Add(split);

        var tabIn = new TabPage("2. Column & Wall Stack Inputs");
        _inputGrid.DataBindingComplete += (_, _) =>
        {
            if (_inputGrid.Columns["ETABS snapshot"] is { } col) col.ReadOnly = true;
        };
        _inputGrid.DataSource = _inputTable;
        tabIn.Controls.Add(_inputGrid);

        tabs.TabPages.AddRange([tabRes, tabIn]);
        if (model != null)
        {
            var import = MakeBtn("Read ETABS stacks…", Color.White, Color.FromArgb(24, 58, 93));
            import.Click += (_, _) => ChooseStacks(model, tabs);
            bar.Controls.Add(import);
        }
        Controls.Add(tabs);
        Controls.Add(_banner);
        Controls.Add(bar);
        UiTheme.Apply(this);

        InvalidateResults();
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
        t.Columns.Add("Col fck (MPa)", typeof(double));
        t.Columns.Add("Wall fck (MPa)", typeof(double));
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
        foreach(string stage in new[]{"Cast day","Slab day","SDL day","Live day"})t.Columns.Add(stage,typeof(double));
        t.Columns.Add("ETABS snapshot");
        return t;
    }

    private string? _snapshot;

    private void ChooseStacks(ETABSv1.cSapModel model, TabControl tabs)
    {
        try
        {
            var choices = ShorteningModelRead.Choices(model);
            using var dialog = new Form { Text = "Read ETABS stacks", StartPosition = FormStartPosition.CenterParent,
                Size = new Size(700, 460), MinimumSize = new Size(560, 400), ShowInTaskbar = false };
            var selectors = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
            ComboBox Choose(string title, string[] entries)
            {
                var list = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 175 };
                list.Items.AddRange(entries);
                selectors.Controls.Add(new Label { Text = title, AutoSize = true, Margin = new Padding(5, 8, 5, 0) });
                selectors.Controls.Add(list);
                return list;
            }
            var column = Choose("Column label", choices.Columns);
            var pier = Choose("Wall pier", choices.Piers);
            var loads = new CheckedListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true, CheckOnClick = true };
            foreach (var c in choices.Cases) loads.Items.Add($"{ShorteningModelRead.Category(c)}   {c}");
            var note = new Label { Dock = DockStyle.Top, Padding = new Padding(10), Height = 92,
                Text = "Choose a continuous rectangular column and a single-panel wall pier. Select separate, finished Dead, SuperDead and Live cases enabled for ETABS results. Checked cases sum within their category. Verify the native bottom stations and drying surfaces before use." };
            var read = new Button { Text = "Read selected pair into inputs", AutoSize = true, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
            buttons.Controls.AddRange([read, cancel]);
            dialog.Controls.AddRange([loads, selectors, note, buttons]);
            dialog.CancelButton = cancel;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            var names = loads.CheckedIndices.Cast<int>().Select(i => choices.Cases[i].Name).ToArray();
            var pair = ShorteningModelRead.Capture(model, choices, column.Text, pier.Text, names);
            if (_inputTable.Rows.Count != 0 && MessageBox.Show(this, "Replace the current studio inputs with this pair? Unsaved edits will be lost.",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (ReportSource.Read(model) != choices.Source) throw new InvalidDataException("Model changed. Read the pair again.");
            LoadPair(pair);
            tabs.SelectedIndex = 1;
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Stack import held", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void LoadPair(ShorteningModelRead.Pair pair)
    {
        _seeding = true;
        try
        {
            _inputGrid.CancelEdit();
            _inputTable.Clear();
            for (int i = 0; i < pair.Column.Length; i++)
            {
                var c = pair.Column[i];
                var w = pair.Wall[i];
                // ETABS Fc is an observation. Do not infer cube strength, steel or pour dates.
                var row = _inputTable.Rows.Add(c.Story, c.Height, null, null,
                    c.Area, c.H0, null, c.Dead, c.Sdl, c.Live, w.Area, w.H0, null, w.Dead, w.Sdl, w.Live);
                row["ETABS snapshot"] = $"{c.Label} ({c.Id}) {c.Section} {c.Material}, Fc {c.Fc:G8} MPa, {c.Location}. " +
                    $"{w.Label} {w.Section} {w.Material}, Fc {w.Fc:G8} MPa, {w.Location}.";
            }
            _snapshot = pair.Basis;
        }
        finally
        {
            _seeding = false;
            _demo = false;
            _invalidCell = false;
            _reviewed.Checked = false;
            InvalidateResults();
        }
    }

    private void SeedSample()
    {
        _seeding=true;
        try {
        _snapshot = null;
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
            _inputTable.Rows.Add($"L{i:00}", h, fck, fck,
                colA, Math.Round(colH0, 0), 0.025, rem * 380.0, rem * 110.0, rem * 140.0,
                wallA, wallH0, 0.010, rem * 520.0, rem * 150.0, rem * 180.0);
        }
        } finally {_seeding=false;}
        _demo=true;_invalidCell=false;_reviewed.Checked=false;InvalidateResults();
    }

    private void InputsChanged()
    {
        if(_seeding)return;
        _demo=false;_invalidCell=false;_reviewed.Checked=false;InvalidateResults();
    }
    private void SettingsChanged()
    {
        if(_seeding)return;
        _reviewed.Checked=false;InvalidateResults();
    }
    private void InvalidateResults()
    {
        _last=null;_lastTable=_lastBasis=null;_resGrid.DataSource=null;
        _exportTable.Enabled=_exportReport.Enabled=false;
        _chart.SetData("No current shortening result","Shortening (mm)",[]);
        _banner.Text=_snapshot != null
            ? "NOT CHECKED — editable ETABS snapshot. Enter verified cube strengths and steel ratios. Check bottom forces, drying faces, bay span, dates and load fractions. Blank dates use the assumed sequence."
            : _demo?"SYNTHETIC DEMO loaded — calculate explicitly; not project data.":"NOT CHECKED — enter/review complete bottom-to-top inputs; optional all four stage days per story, otherwise assumed sequence.";
    }

    private void Calculate()
    {
        InvalidateResults();
        try
        {
            if(!_inputGrid.EndEdit()||_invalidCell)throw new InvalidDataException("Correct malformed input cells before calculating.");
            if(!_demo&&!_reviewed.Checked)throw new InvalidDataException("Review all current manual inputs before calculating. Synthetic sample is clearly labelled.");
            if(_cmbModel.SelectedIndex<0||_cmbCement.SelectedIndex<0)throw new InvalidDataException("Select concrete model and cement class.");
            static decimal N(NumericUpDown n)
            {
                if(!decimal.TryParse(n.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var value)||value<n.Minimum||value>n.Maximum||
                    (n.DecimalPlaces==0&&value!=decimal.Truncate(value)))
                    throw new InvalidDataException("Invalid or out-of-range numeric study setting; no default substitution.");
                return value;
            }
            static double D(DataRow r,string k)
            {
                if(r[k] is not double v||!double.IsFinite(v))throw new InvalidDataException($"Missing or invalid numeric input: {k}. Enter explicit 0 only where intended.");
                return v;
            }
            static double? O(DataRow r,string k)=>r[k]==DBNull.Value?null:D(r,k);
            var colStack=new List<ShorteningSegmentInput>();var wallStack=new List<ShorteningSegmentInput>();
            foreach(DataRow r in _inputTable.Rows)
            {
                if(r.RowState==DataRowState.Deleted)continue;
                string name=Convert.ToString(r["Story"])?.Trim()??"";
                if(name.Length==0)throw new InvalidDataException("Every input row requires a unique story name.");
                double h=D(r,"Height (m)");
                double? c=O(r,"Cast day"),sl=O(r,"Slab day"),sd=O(r,"SDL day"),l=O(r,"Live day");
                colStack.Add(new(name,h,D(r,"Col fck (MPa)"),D(r,"Col Area (m²)"),D(r,"Col h0 (mm)"),D(r,"Col Rho"),D(r,"Col Dead (kN)"),D(r,"Col SDL (kN)"),D(r,"Col Live (kN)"),c,sl,sd,l));
                wallStack.Add(new(name,h,D(r,"Wall fck (MPa)"),D(r,"Wall Area (m²)"),D(r,"Wall h0 (mm)"),D(r,"Wall Rho"),D(r,"Wall Dead (kN)"),D(r,"Wall SDL (kN)"),D(r,"Wall Live (kN)"),c,sl,sd,l));
            }
            var set=new ShorteningSettings
            {
                InputProvenance=_demo ? "SYNTHETIC DEMO — NOT A PROJECT" : _snapshot == null
                    ? "MANUAL USER-REVIEWED INPUTS — NOT NATIVE OR ENGINEERING-APPROVED"
                    : "MANUALLY REVIEWED EDITABLE INPUTS. Original source only, no live link or approval. " + _snapshot,
                CreepModel=_cmbModel.SelectedIndex==1?ConcreteCreepModel.Is456_2000:ConcreteCreepModel.FibModelCode2010,
                CementClass=(CementStrengthClass)_cmbCement.SelectedIndex,
                RelativeHumidityPct=(double)N(_numRh),TargetTimeDays=(double)N(_numTargetDays),FloorCycleDays=(double)N(_numCycle),
                BaySpanBetweenStacksM=(double)N(_numBay),CamberGroupSizeStoreys=(int)N(_numGroup),
                SlabCastLagDays=(double)N(_numSlabLag),SdlLagDaysAfterSlab=(double)N(_numSdlLag),OccupancyLagDaysAfterTop=(double)N(_numLiveLag),
                SustainedLiveFraction=(double)N(_numLiveFraction),AgingCoefficientChi=(double)N(_numChi),SteelModulusEsMPa=(double)N(_numEs),
                MaxAllowedTilt=(double)N(_numTilt),CamberRoundingMm=(double)N(_numRound)
            };
            _last=AxialShorteningEngine.Evaluate(set,colStack,wallStack);
            _lastBasis=_inputTable.Copy();
            _lastBasis.TableName="Shortening stack inputs and settings";
            _lastBasis.Columns.Add("Settings (SI, days)");
            _lastBasis.Rows[0]["Settings (SI, days)"]=System.Text.Json.JsonSerializer.Serialize(set);
            _lastTable=AxialShorteningEngine.ToDataTable(_last);_resGrid.DataSource=_lastTable;
            _banner.Text=$"{(_snapshot == null ? set.InputProvenance : "EDITABLE SNAPSHOT + REVIEWED INPUTS")} | PRELIMINARY ONLY | Max diff {_last.MaxDifferentialMm:F1} mm | Tilt screen {(_last.AllTiltPassed?"within assumed limit":"review required")} | Residual {_last.MaxResidualDiffMm:F1} mm";
            _exportTable.Enabled=_exportReport.Enabled=true;
            UpdateChart();
        }
        catch(Exception ex){InvalidateResults();_banner.Text="NOT CHECKED — "+ex.Message;MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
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
