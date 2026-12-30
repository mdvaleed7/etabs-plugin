using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ETABSv1;
using EtabsWindAutomation;

namespace CSiNET8PluginExample1;

/// <summary>
/// Interactive IS 875 (Part 3):2015 &amp; IS 16700:2023 Wind Engineering Studio.
/// Supports static force coefficient (Cl. 7.2/7.4.2), dynamic gust factor (Cl. 10.2),
/// automatic Figs. 10-11 across-wind Cfs (Cl. 10.3), Annex B terrain-change fetch,
/// Annex C topography k3, Cl. 8.3 interference IF, Cl. 7.4.1 frictional drag,
/// multi-return-period peak accelerations vs IS 16700 Table 3, live GDI+ elevation charts,
/// read-only ETABS 24 geometry/modal extraction, previewed ETABS load push, and HTML/DOCX/PDF/XLSX export.
/// </summary>
internal sealed class WindStudioForm : Form
{
    private cSapModel? _model;
    private ToolModelPickerBar _modelBar = null!;
    private Button? _btnReadEtabs;
    private Button? _btnJumpApplyEtabs;
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 34, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 2, 8, 2), BackColor = Color.FromArgb(245, 248, 252) };

    // Header
    private readonly ComboBox _cmbModelRole = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 175 };

    // Tab 1: Site & Wind
    private readonly TextBox _txtProject = new() { Width = 280, Text = "30-Storey Tall Concrete Tower" };
    private readonly ComboBox _cmbCity = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly NumericUpDown _numVbOvr = Num(0, 0, 100, 1);
    private readonly ComboBox _cmbTcNearX = TcBox(2), _cmbTcFarX = TcBox(2);
    private readonly NumericUpDown _numFetchX = Num(0, 0, 100, 2);
    private readonly ComboBox _cmbTcNearY = TcBox(2), _cmbTcFarY = TcBox(2);
    private readonly NumericUpDown _numFetchY = Num(0, 0, 100, 2);
    private readonly CheckBox _chkStrictCat4 = new() { Text = "IS 875 Table 33 strict Cat-4 lower clamp (z >= 30 m)", Checked = true, AutoSize = true };
    private readonly NumericUpDown _numTopoZ = Num(0, 0, 2000, 1), _numTopoL = Num(300, 1, 10000, 1), _numTopoS0 = Num(0, 0, 1, 2), _numK3Ovr = Num(0, 0, 2, 3);
    private readonly ComboBox _cmbK4 = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };
    private readonly ComboBox _cmbIF = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly ComboBox _cmbKd = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly ComboBox _cmbKc = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly ComboBox _cmbKaMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
    private readonly ComboBox _cmbFric = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
    private readonly DataTable _rpTable = CreateReturnPeriodSchema();
    private readonly DataGridView _rpGrid = new() { Dock = DockStyle.Fill, AllowUserToAddRows = true, AllowUserToDeleteRows = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };

    // Tab 2: Storeys & Wind Base
    private readonly NumericUpDown _numBaseElev = Num(0, -100, 500, 2);
    private readonly ComboBox _cmbDepthMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 235 };
    private readonly ComboBox _cmbAcrossSection = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 215 };
    private readonly CheckBox _chkAutoZones = new() { Text = "Auto-detect podium/tower setback zones (<75% area drop)", Checked = true, AutoSize = true };
    private readonly DataTable _storyTable = CreateStorySchema();
    private readonly DataGridView _storyGrid = new() { Dock = DockStyle.Fill, AllowUserToAddRows = true, AllowUserToDeleteRows = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };

    // Tab 3: Periods & Dynamics
    private readonly ComboBox _cmbPeriodMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
    private readonly ComboBox _cmbApproxFormula = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 270 };
    private readonly NumericUpDown _numDesTx = Num(2.65m, 0.05m, 20m, 3), _numDesTy = Num(2.25m, 0.05m, 20m, 3);
    private readonly NumericUpDown _numSvcTx = Num(2.25m, 0.05m, 20m, 3), _numSvcTy = Num(1.90m, 0.05m, 20m, 3);
    private readonly ComboBox _cmbKMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 320 };
    private readonly ComboBox _cmbGustMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 310 };
    private readonly CheckBox _chkAlwaysGust = new() { Text = "Always evaluate Gust Factor (even if H/b_min <= 5 & fa >= 1 Hz)", Checked = true, AutoSize = true };
    private readonly CheckBox _chkTopZoneMass = new() { Text = "Use top setback zone m0 for across-wind acceleration (excludes podium mass)", Checked = true, AutoSize = true };
    private readonly NumericUpDown _numCfsOvrX = Num(0, 0, 1, 5), _numCfsOvrY = Num(0, 0, 1, 5);
    private readonly ComboBox _cmbAccelUse = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 270 };
    private readonly NumericUpDown _numAccelLim = Num(0.18m, 0.05m, 1.0m, 3), _numBetaAcc = Num(0.011m, 0.002m, 0.1m, 4);
    private readonly NumericUpDown _numMeanDispX = Num(0, 0, 5, 4), _numMeanDispY = Num(0, 0, 5, 4);

    // Tab 4: Results & Charts
    private readonly ComboBox _cmbResRp = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 270 };
    private readonly ComboBox _cmbResDir = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly ComboBox _cmbChartKind = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly Label _kpiBanner = new() { Dock = DockStyle.Top, Height = 58, BackColor = Color.FromArgb(240, 245, 251), ForeColor = Color.FromArgb(15, 58, 108), Padding = new Padding(10, 6, 10, 6), Font = new Font("Segoe UI", 8.8f) };
    private readonly Label _warnBanner = new() { Dock = DockStyle.Top, Height = 36, BackColor = Color.FromArgb(255, 248, 225), ForeColor = Color.FromArgb(135, 78, 0), Padding = new Padding(10, 4, 10, 4), Visible = false };
    private readonly DataGridView _resGrid = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };
    private readonly WindProfileChartControl _chart = new() { Dock = DockStyle.Fill };

    // Tab 5: Apply to ETABS
    private readonly ComboBox _cmbPushRp = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly TextBox _txtPrefix = new() { Width = 76, PlaceholderText = "Auto" };
    private readonly ComboBox _cmbApplyMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly ComboBox _cmbComboMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250 };
    private readonly CheckBox _chkPushCombos = new() { Text = "Create along + across wind combinations", Checked = true, AutoSize = true };
    private readonly CheckBox _chkGravityCombos = new() { Text = "Add IS 456 ULS/SLS gravity+wind combos", Checked = false, AutoSize = true };
    private readonly TextBox _txtDeadCases = new() { Width = 95, Text = "DEAD" };
    private readonly TextBox _txtLiveCases = new() { Width = 95, Text = "LIVE" };
    private readonly DataGridView _pushPreviewGrid = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };
    private readonly TextBox _pushLog = new() { Dock = DockStyle.Bottom, Height = 110, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 8.5f), BackColor = Color.FromArgb(22, 27, 34), ForeColor = Color.FromArgb(205, 214, 224) };
    private readonly Button _btnApplyEtabs = MakeBtn("Apply Previewed Wind Loads to ETABS…", Color.FromArgb(165, 42, 42), Color.White);

    // Tab 6: Calculation Trace
    private readonly TextBox _traceBox = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9.0f) };

    private WindStudioReport? _lastReport;
    private string? _sourceFile;
    private (WindReturnPeriodResult.Pattern[] Patterns, LoadCombinationRule[] Combinations)? _preview;
    private DataTable? _lastActiveTable;

    internal WindStudioForm(cSapModel? model)
    {
        _model = model;
        Text = "IS 875 (Part 3):2015 & IS 16700:2023 — Wind Design Automation Studio";
        Size = new Size(1380, 840);
        MinimumSize = new Size(1060, 660);
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(10);

        Shown += (_, _) =>
        {
            for (int i = 0; i < 3; i++) WatchInputs(_tabs.TabPages[i]);
            foreach (var table in new[] { _storyTable, _rpTable })
            {
                table.ColumnChanged += (_, _) => ClearCalculation();
                table.RowDeleted += (_, _) => ClearCalculation();
                table.TableCleared += (_, _) => ClearCalculation();
            }
        };
        PopulateStaticDropdowns();
        SeedSampleData();

        var topBar = BuildHeaderBar();
        _tabs.TabPages.AddRange([
            BuildSiteTab(),
            BuildStoreysTab(),
            BuildDynamicsTab(),
            BuildResultsTab(),
            BuildEtabsPushTab(),
            BuildTraceTab()
        ]);

        _modelBar = new ToolModelPickerBar(_model, "Independent of Hub — pick e.g. SLS model here while Hub stays on ULS.");
        _modelBar.ModelChanged += (newModel, _, name) =>
        {
            _model = newModel;
            _sourceFile = null;
            ClearCalculation();
            if (_btnReadEtabs != null) _btnReadEtabs.Enabled = _model != null;
            if (_btnJumpApplyEtabs != null) _btnJumpApplyEtabs.Enabled = _model != null;
            _btnApplyEtabs.Enabled = false;
            _status.Text = _model == null
                ? "Wind studio switched to Offline Mode."
                : $"Wind studio switched to {name}. Click 'Read Model & Periods from ETABS' to read this model.";
        };

        Controls.Add(_tabs);
        Controls.Add(topBar);
        Controls.Add(_modelBar);
        Controls.Add(_status);
        UiTheme.Apply(this);

        Recalculate(switchToResults: false);
    }

    private static NumericUpDown Num(decimal val, decimal min, decimal max, int digits) =>
        new() { Minimum = min, Maximum = max, DecimalPlaces = digits, Value = val, Width = 86, Increment = digits == 0 ? 1 : (decimal)Math.Pow(10, -Math.Min(digits, 2)) };

    private static ComboBox TcBox(int selectedIndex)
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 84 };
        c.Items.AddRange(["TC 1", "TC 2", "TC 3", "TC 4"]);
        c.SelectedIndex = selectedIndex;
        return c;
    }

    private static Button MakeBtn(string text, Color back, Color fore)
    {
        var b = new Button { Text = text, AutoSize = true, UseMnemonic = false, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore, Padding = new Padding(8, 3, 8, 3), Margin = new Padding(4, 2, 4, 2) };
        b.FlatAppearance.BorderColor = Color.LightSteelBlue;
        return b;
    }

    private void PopulateStaticDropdowns()
    {
        _cmbModelRole.Items.AddRange(["Design (ULS) Model", "Serviceability (SLS) Model"]);
        _cmbModelRole.SelectedIndex = 0;

        foreach (var (city, vb) in Is875CodeTables.IndianCities)
            _cmbCity.Items.Add($"{city} ({vb:0} m/s)");
        _cmbCity.SelectedIndex = Array.FindIndex(Is875CodeTables.IndianCities, c => c.City == "Mumbai");

        foreach (var p in Is875CodeTables.CyclonicK4Presets) _cmbK4.Items.Add(p.Label);
        _cmbK4.SelectedIndex = 0;

        foreach (var p in Is875CodeTables.InterferencePresets) _cmbIF.Items.Add(p.Label);
        _cmbIF.SelectedIndex = 0;

        _cmbKd.Items.AddRange(["0.90 — Rectangular (Cl. 7.2.1)", "1.00 — Cyclone / Circular"]);
        _cmbKd.SelectedIndex = 0;

        _cmbKc.Items.AddRange(["1.00 — No reduction", "0.90 — Clad frames (Cl. 7.3.3.13)"]);
        _cmbKc.SelectedIndex = 0;

        _cmbKaMode.Items.AddRange(["1.00 — Conservative", "Per-Storey Table 4 Ka(Az)", "Area-Weighted Avg Ka"]);
        _cmbKaMode.SelectedIndex = 0;

        foreach (var p in Is875CodeTables.FrictionPresets) _cmbFric.Items.Add(p.Label);
        _cmbFric.SelectedIndex = 0;

        _cmbPeriodMode.Items.AddRange(["ETABS Modal / User Periods", "IS 875 Cl. 9.1 Approximate", "Envelope (Modal & Approx)"]);
        _cmbPeriodMode.SelectedIndex = 0;

        _cmbApproxFormula.Items.AddRange(["0.09 H / sqrt(d) — Base dimension", "0.09 H / sqrt(d) — Top dimension", "0.1 n — Moment frame storeys"]);
        _cmbApproxFormula.SelectedIndex = 0;

        foreach (var p in Is875CodeTables.ModeExponentPresets) _cmbKMode.Items.Add(p.Label);
        _cmbKMode.SelectedIndex = 0;

        _cmbGustMode.Items.AddRange([
            "Envelope max(G0*Fm, dVs) — Conservative",
            "Base Gust Factor G0 (G0 * Fm, Cl. 10.2 s=0)",
            "Incremental Storey Shear (Vs_i - Vs_i+1)",
            "Per-Storey G(s) * Fm",
            "Zoned Cut-Level G(s_zone) * Fm (Podium/Tower)"
        ]);
        _cmbGustMode.SelectedIndex = 0;

        _cmbDepthMode.Items.AddRange([
            "Bounding Box Depth d (Lx / Ly)",
            "Equivalent Slab Depth min(d, Area/b)"
        ]);
        _cmbDepthMode.SelectedIndex = 0;

        _cmbAcrossSection.Items.AddRange([
            "Top Storey (b, d)",
            "Top Setback Zone Average",
            "Full Height Average (b0h, d0h)"
        ]);
        _cmbAcrossSection.SelectedIndex = 0;

        _cmbApplyMode.Items.AddRange([
            "Diaphragm User Loads (Recommended)",
            "Equal Joint Loads (Legacy)"
        ]);
        _cmbApplyMode.SelectedIndex = 0;

        _cmbComboMode.Items.AddRange([
            "IS 875 Cl. 10.4 Full 100% (1.0 AL ± 1.0 AC, 4Q)",
            "Companion 80% (1.0 AL + 0.8 AC / 0.8 + 1.0)"
        ]);
        _cmbComboMode.SelectedIndex = 0;

        _cmbAccelUse.Items.AddRange(["Residential (IS 16700 Table 3: 0.18 m/s²)", "Mercantile (IS 16700 Table 3: 0.25 m/s²)", "Custom Limit"]);
        _cmbAccelUse.SelectedIndex = 0;
        _cmbAccelUse.SelectedIndexChanged += (_, _) =>
        {
            if (_cmbAccelUse.SelectedIndex == 0) _numAccelLim.Value = 0.18m;
            else if (_cmbAccelUse.SelectedIndex == 1) _numAccelLim.Value = 0.25m;
        };

        _cmbResDir.Items.AddRange(["Wind X", "Wind Y"]);
        _cmbResDir.SelectedIndex = 0;

        _cmbChartKind.Items.AddRange([
            "Along vs Across Story Forces (kN)",
            "Cumulative Story Shear (kN)",
            "Design Wind Speed Vz & Vzd (m/s)",
            "Design Wind Pressure pd & pm (kPa)",
            "Gust Factor Profile G(s)"
        ]);
        _cmbChartKind.SelectedIndex = 0;
    }

    private FlowLayoutPanel BuildHeaderBar()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 8) };
        var btnCalc = MakeBtn("▶ Calculate Wind Loads", Color.FromArgb(15, 76, 129), Color.White);
        var btnRead = MakeBtn("Read Model & Periods from ETABS", Color.FromArgb(24, 98, 62), Color.White);
        btnRead.Enabled = _model != null;
        _btnReadEtabs = btnRead;
        var btnJumpApply = MakeBtn("Preview & Apply to ETABS →", Color.FromArgb(165, 42, 42), Color.White);
        btnJumpApply.Enabled = _model != null;
        _btnJumpApplyEtabs = btnJumpApply;
        btnJumpApply.Click += (_, _) => { RefreshPushPreview(); _tabs.SelectedIndex = 4; };
        var btnSample = MakeBtn("30-Storey Tall Sample", Color.White, Color.FromArgb(24, 58, 93));
        var btnExpTable = MakeBtn("Export Active Table / Add to Report…", Color.White, Color.FromArgb(24, 58, 93));
        var btnExpHtml = MakeBtn("Export Full Report (HTML/DOCX/PDF)…", Color.White, Color.FromArgb(24, 58, 93));
        var btnSaveJson = MakeBtn("Save JSON…", Color.White, Color.FromArgb(24, 58, 93));
        var btnLoadJson = MakeBtn("Load JSON…", Color.White, Color.FromArgb(24, 58, 93));

        btnCalc.Click += (_, _) => Recalculate(switchToResults: true);
        btnRead.Click += (_, _) => ReadFromEtabs();
        btnSample.Click += (_, _) => { SeedSampleData(); Recalculate(switchToResults: true); };
        btnExpTable.Click += (_, _) =>
        {
            if (_lastActiveTable == null) { MessageBox.Show(this, "Calculate first.", Text); return; }
            ScheduleExport.Save(this, _lastActiveTable);
        };
        btnExpHtml.Click += (_, _) => ExportFullReport();
        btnSaveJson.Click += (_, _) => SaveInputJson();
        btnLoadJson.Click += (_, _) => LoadInputJson();

        bar.Controls.Add(btnCalc);
        bar.Controls.Add(btnRead);
        bar.Controls.Add(btnJumpApply);
        bar.Controls.Add(new Label { Text = "Connected ETABS role:", AutoSize = true, Margin = new Padding(8, 7, 2, 2) });
        bar.Controls.Add(_cmbModelRole);
        bar.Controls.Add(btnExpTable);
        bar.Controls.Add(btnExpHtml);
        bar.Controls.Add(btnSaveJson);
        bar.Controls.Add(btnLoadJson);
        bar.Controls.Add(btnSample);
        return bar;
    }

    private TabPage BuildSiteTab()
    {
        var tab = new TabPage("1. Site & Wind") { Padding = new Padding(10), AutoScroll = true };
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 360 };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 4, Padding = new Padding(4) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        int r = 0;
        void AddPair(string l1, Control c1, string l2, Control c2)
        {
            grid.Controls.Add(new Label { Text = l1, AutoSize = true, Margin = new Padding(4, 7, 4, 2) }, 0, r);
            grid.Controls.Add(c1, 1, r);
            grid.Controls.Add(new Label { Text = l2, AutoSize = true, Margin = new Padding(12, 7, 4, 2) }, 2, r);
            grid.Controls.Add(c2, 3, r);
            r++;
        }

        AddPair("Project Title:", _txtProject, "IS 875 Annex A City:", _cmbCity);
        AddPair("Manual Vb Override (0=city):", _numVbOvr, "Cyclonic k4 (Cl. 6.3.4):", _cmbK4);
        AddPair("Interference IF (Cl. 8.3):", _cmbIF, "Frictional Drag Cf' (Cl. 7.4.1):", _cmbFric);
        AddPair("Directionality Kd (Cl. 7.2.1):", _cmbKd, "Combination Kc (Cl. 7.3.3.13):", _cmbKc);
        AddPair("Area Averaging Ka (Table 4):", _cmbKaMode, "Table 33 Cat-4 Clamp:", _chkStrictCat4);

        var tcXPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        tcXPanel.Controls.AddRange([new Label { Text = "Near:", AutoSize = true, Margin = new Padding(0, 6, 2, 0) }, _cmbTcNearX,
            new Label { Text = "Far:", AutoSize = true, Margin = new Padding(6, 6, 2, 0) }, _cmbTcFarX,
            new Label { Text = "Fetch(km):", AutoSize = true, Margin = new Padding(6, 6, 2, 0) }, _numFetchX]);
        var tcYPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        tcYPanel.Controls.AddRange([new Label { Text = "Near:", AutoSize = true, Margin = new Padding(0, 6, 2, 0) }, _cmbTcNearY,
            new Label { Text = "Far:", AutoSize = true, Margin = new Padding(6, 6, 2, 0) }, _cmbTcFarY,
            new Label { Text = "Fetch(km):", AutoSize = true, Margin = new Padding(6, 6, 2, 0) }, _numFetchY]);
        void AddWide(string label, Control c) { grid.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(4, 7, 4, 2) }, 0, r); grid.Controls.Add(c, 1, r); grid.SetColumnSpan(c, 3); r++; }
        AddWide("Terrain X (Annex B):", tcXPanel); AddWide("Terrain Y (Annex B):", tcYPanel);

        var topoPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        topoPanel.Controls.AddRange([new Label { Text = "Z(m):", AutoSize = true, Margin = new Padding(0, 6, 2, 0) }, _numTopoZ,
            new Label { Text = "L(m):", AutoSize = true, Margin = new Padding(6, 6, 2, 0) }, _numTopoL,
            new Label { Text = "s0:", AutoSize = true, Margin = new Padding(6, 6, 2, 0) }, _numTopoS0]);
        AddWide("Topography Annex C:", topoPanel); AddWide("Manual k3 Override (0=auto):", _numK3Ovr);

        split.Panel1.Controls.Add(grid);

        var rpGrp = new GroupBox { Text = "Multi-Return-Period Runs (IS 875 Table 1 + IS 16700:2023 Drift & Acceleration)", Dock = DockStyle.Fill, Padding = new Padding(8) };
        _rpGrid.DataSource = _rpTable;
        rpGrp.Controls.Add(_rpGrid);
        split.Panel2.Controls.Add(rpGrp);

        tab.Controls.Add(split);
        return tab;
    }

    private TabPage BuildStoreysTab()
    {
        var tab = new TabPage("2. Storeys & Wind Base") { Padding = new Padding(10) };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 8) };
        bar.Controls.Add(new Label { Text = "Wind Base Elev (m):", AutoSize = true, Margin = new Padding(2, 6, 4, 2) });
        bar.Controls.Add(_numBaseElev);
        bar.Controls.Add(new Label { Text = "  Plan Depth:", AutoSize = true, Margin = new Padding(8, 6, 4, 2) });
        bar.Controls.Add(_cmbDepthMode);
        bar.Controls.Add(new Label { Text = "  Across Section:", AutoSize = true, Margin = new Padding(8, 6, 4, 2) });
        bar.Controls.Add(_cmbAcrossSection);
        bar.Controls.Add(_chkAutoZones);

        _storyGrid.DataSource = _storyTable;
        tab.Controls.Add(_storyGrid);
        tab.Controls.Add(bar);
        return tab;
    }

    private TabPage BuildDynamicsTab()
    {
        var tab = new TabPage("3. Periods & Dynamics") { Padding = new Padding(12), AutoScroll = true };
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Padding = new Padding(6) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        int r = 0;
        void AddPair(string l1, Control c1, string l2, Control c2)
        {
            grid.Controls.Add(new Label { Text = l1, AutoSize = true, Margin = new Padding(4, 7, 4, 2) }, 0, r);
            grid.Controls.Add(c1, 1, r);
            grid.Controls.Add(new Label { Text = l2, AutoSize = true, Margin = new Padding(12, 7, 4, 2) }, 2, r);
            grid.Controls.Add(c2, 3, r);
            r++;
        }

        AddPair("Period Basis:", _cmbPeriodMode, "Cl. 9.1 Approx Period Formula:", _cmbApproxFormula);
        AddPair("Design (ULS) Period Tx (s):", _numDesTx, "Design (ULS) Period Ty (s):", _numDesTy);
        AddPair("Service (SLS) Period Tx (s):", _numSvcTx, "Service (SLS) Period Ty (s):", _numSvcTy);
        AddPair("Mode Shape Exponent k (Cl. 10.3):", _cmbKMode, "Along-Wind Gust Mode (Cl. 10.2):", _cmbGustMode);
        AddPair("Override Cfs X (0=auto Fig 10/11):", _numCfsOvrX, "Override Cfs Y (0=auto Fig 10/11):", _numCfsOvrY);
        AddPair("Cl. 9.1 Sensitivity Option:", _chkAlwaysGust, "Comfort Class (IS 16700 Table 3):", _cmbAccelUse);
        AddPair("Peak Acceleration Limit (m/s²):", _numAccelLim, "Acceleration Damping beta (Cl. 10.2.1):", _numBetaAcc);
        AddPair("ETABS Mean Top Disp X (m, 0=est):", _numMeanDispX, "ETABS Mean Top Disp Y (m, 0=est):", _numMeanDispY);
        AddPair("Podium/Tower Acceleration Mass m0:", _chkTopZoneMass, "", new Label { AutoSize = true });

        tab.Controls.Add(grid);
        return tab;
    }

    private void ReviewPaths()
    {
        var result=ActiveDirectionResult();
        if(result==null||_lastReport==null){MessageBox.Show(this,"Calculate and select a direction and return period first.");return;}
        using var form=new Form{Text="Wind transfer review • "+_cmbResRp.Text+" • "+result.Direction,Size=new(1200,700),StartPosition=FormStartPosition.CenterParent};
        var grid=new DataGridView{Dock=DockStyle.Fill,AllowUserToAddRows=true,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
        foreach(string field in new[]{"Storey","Zone","Receiving path","Area m²","Along fraction","Across fraction"})grid.Columns.Add(field,field);
        foreach(var s in result.Stories)grid.Rows.Add(s.StoryName,"","",s.TributaryAreaAz_M2.ToString("R",CultureInfo.InvariantCulture),"1","1");
        var output=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
        var split=new SplitContainer{Dock=DockStyle.Fill,Height=560,Orientation=Orientation.Horizontal,SplitterDistance=280};
        split.Panel1.Controls.Add(grid);split.Panel2.Controls.Add(output);
        var export=new Button{Text="Export reviewed allocation…",AutoSize=true,Enabled=false};
        var preview=new Button{Text="Check coverage",AutoSize=true};
        var basis=new TextBox{Width=380,PlaceholderText="Reviewed load path basis / drawing revision"};
        const string scope="Allocate existing global forces by reviewed fractions. Split each storey's area once and total both share columns to one. Static Pd is for reference. No local cladding pressure, diaphragm design or native assignment.";
        var note=new Label{Text=scope,Dock=DockStyle.Top,Height=52};
        void Clear(){export.Enabled=false;output.DataSource=null;}
        grid.CellBeginEdit+=(_,_)=>Clear();grid.RowsRemoved+=(_,_)=>Clear();grid.RowsAdded+=(_,_)=>Clear();basis.TextChanged+=(_,_)=>Clear();
        preview.Click+=(_,_)=>{
            try
            {
                Clear();
                if(!grid.EndEdit()||string.IsNullOrWhiteSpace(basis.Text))throw new InvalidDataException("Enter an explicit reviewed basis.");
                var rows=grid.Rows.Cast<DataGridViewRow>().Where(r=>!r.IsNewRow).Select(r=>{
                    string Cell(int i)=>r.Cells[i].Value?.ToString()?.Trim()??"";
                    double Number(int i)=>double.Parse(Cell(i),NumberStyles.Float,CultureInfo.InvariantCulture);
                    return new Is875WindStudioEngine.WindPath(Cell(0),Cell(1),Cell(2),Number(3),Number(4),Number(5));
                }).ToArray();
                output.DataSource=Is875WindStudioEngine.AllocatePaths(result,rows);export.Enabled=true;
            }catch(Exception ex){MessageBox.Show(form,ex.Message,"Wind path review");}
        };
        export.Click+=(_,_)=>{
            if(output.DataSource is not DataTable rows)return;
            var inputs=new DataTable("Wind source and allocation basis");inputs.Columns.Add("Item");inputs.Columns.Add("Value");
            inputs.Rows.Add("Scope",scope);inputs.Rows.Add("Basis",basis.Text);inputs.Rows.Add("Return period",_cmbResRp.Text);
            inputs.Rows.Add("Project",_lastReport.Input.ProjectTitle);
            foreach(var story in result.Stories)inputs.Rows.Add(story.StoryName,FormattableString.Invariant(
                $"z={story.ElevationAboveBaseM:R} m, A={story.TributaryAreaAz_M2:R} m², static Pd={story.StaticPdPa:R} Pa, along={story.FinalAlongForceKN:R} kN, across={story.FinalAcrossForceKN:R} kN"));
            ScheduleExport.Save(form,rows,inputs);
        };
        form.Controls.AddRange([split,new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Controls={basis,preview,export}},note]);
        form.ShowDialog(this);
    }

    private TabPage BuildResultsTab()
    {
        var tab = new TabPage("4. Results & Charts") { Padding = new Padding(8) };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 6) };
        bar.Controls.Add(new Label { Text = "Return Period:", AutoSize = true, Margin = new Padding(2, 6, 4, 2) });
        bar.Controls.Add(_cmbResRp);
        bar.Controls.Add(new Label { Text = "Direction:", AutoSize = true, Margin = new Padding(10, 6, 4, 2) });
        bar.Controls.Add(_cmbResDir);
        bar.Controls.Add(new Label { Text = "Profile Chart:", AutoSize = true, Margin = new Padding(10, 6, 4, 2) });
        bar.Controls.Add(_cmbChartKind);
        var paths=MakeBtn("Zones and load paths…",Color.White,Color.FromArgb(24,58,93));
        paths.Click+=(_,_)=>ReviewPaths();bar.Controls.Add(paths);

        _cmbResRp.SelectedIndexChanged += (_, _) => RefreshResultsView();
        _cmbResDir.SelectedIndexChanged += (_, _) => RefreshResultsView();
        _cmbChartKind.SelectedIndexChanged += (_, _) => RefreshResultsView();

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterDistance = 760 };
        split.Panel1.Controls.Add(_resGrid);
        split.Panel2.Controls.Add(_chart);

        tab.Controls.Add(split);
        tab.Controls.Add(_warnBanner);
        tab.Controls.Add(_kpiBanner);
        tab.Controls.Add(bar);
        return tab;
    }

    private TabPage BuildEtabsPushTab()
    {
        var tab = new TabPage("5. Apply to ETABS") { Padding = new Padding(10) };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 8) };
        var btnPreview = MakeBtn("Preview ETABS Patterns & Combos", Color.White, Color.FromArgb(24, 58, 93));
        _btnApplyEtabs.Enabled = false;

        _cmbPushRp.SelectedIndexChanged += (_, _) => RefreshPushPreview();
        _txtPrefix.TextChanged += (_, _) => RefreshPushPreview();
        _cmbApplyMode.SelectedIndexChanged += (_, _) => RefreshPushPreview();
        _cmbComboMode.SelectedIndexChanged += (_, _) => RefreshPushPreview();
        _chkPushCombos.CheckedChanged += (_, _) => RefreshPushPreview();
        _chkGravityCombos.CheckedChanged += (_, _) => RefreshPushPreview();
        _txtDeadCases.TextChanged += (_, _) => RefreshPushPreview();
        _txtLiveCases.TextChanged += (_, _) => RefreshPushPreview();
        btnPreview.Click += (_, _) => RefreshPushPreview();
        _btnApplyEtabs.Click += (_, _) => ApplyWindLoadsToEtabs();

        bar.Controls.Add(new Label { Text = "Return period:", AutoSize = true, Margin = new Padding(2, 6, 4, 2) });
        bar.Controls.Add(_cmbPushRp);
        bar.Controls.Add(new Label { Text = "Prefix:", AutoSize = true, Margin = new Padding(6, 6, 4, 2) });
        bar.Controls.Add(_txtPrefix);
        bar.Controls.Add(new Label { Text = "Write mode:", AutoSize = true, Margin = new Padding(6, 6, 4, 2) });
        bar.Controls.Add(_cmbApplyMode);
        bar.Controls.Add(_chkPushCombos);
        bar.Controls.Add(_cmbComboMode);
        bar.Controls.Add(_chkGravityCombos);
        bar.Controls.Add(new Label { Text = "DL:", AutoSize = true, Margin = new Padding(6, 6, 2, 2) });
        bar.Controls.Add(_txtDeadCases);
        bar.Controls.Add(new Label { Text = "LL:", AutoSize = true, Margin = new Padding(4, 6, 2, 2) });
        bar.Controls.Add(_txtLiveCases);
        bar.Controls.Add(btnPreview);
        bar.Controls.Add(_btnApplyEtabs);

        tab.Controls.Add(_pushPreviewGrid);
        tab.Controls.Add(_pushLog);
        tab.Controls.Add(bar);
        return tab;
    }

    private TabPage BuildTraceTab()
    {
        var tab = new TabPage("6. Calculation Trace") { Padding = new Padding(10) };
        tab.Controls.Add(_traceBox);
        return tab;
    }

    // -------------------------------------------------------------------------
    // Calculation & Visualization Binding
    // -------------------------------------------------------------------------
    // Floors read from ETABS with two or more separate diaphragms, e.g. twin towers above a podium.
    private readonly Dictionary<string, (string Label, double Lx, double Ly, WindDiaphragmPart[] Parts)> _parts = new(StringComparer.OrdinalIgnoreCase);

    internal static WindDiaphragmPart[]? SeparateDiaphragms(
        IReadOnlyDictionary<string, (string Label, double Lx, double Ly, WindDiaphragmPart[] Parts)> read,
        string story, string diaphragm, double widthX, double widthY)
    {
        if (!read.TryGetValue(story, out var p) || p.Label != diaphragm) return null; // renamed by the user: one diaphragm
        if (Math.Abs(p.Lx - widthX) > .001 || Math.Abs(p.Ly - widthY) > .001)
            throw new InvalidDataException($"{story} has separate diaphragms ({p.Label}), each with its own width. Read ETABS again, or enter one diaphragm name to use the typed widths.");
        return p.Parts;
    }

    private WindDiaphragmPart[] ReadDiaphragmParts(string story, double toM)
    {
        int count = 0;
        string[] areas = [];
        if (_model!.AreaObj.GetNameListOnStory(story, ref count, ref areas) != 0 || count == 0 || areas?.Length != count) return [];
        var corners = new Dictionary<string, List<(double X, double Y)>>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in areas)
        {
            string name = "";
            if (_model.AreaObj.GetDiaphragm(id, ref name) != 0 || string.IsNullOrWhiteSpace(name) ||
                name.Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
            int n = 0;
            string[] points = [];
            if (_model.AreaObj.GetPoints(id, ref n, ref points) != 0 || n < 3 || points?.Length != n)
                throw new InvalidDataException($"Cannot read the outline of slab {id} on {story}.");
            if (!corners.TryGetValue(name, out var list)) corners[name] = list = [];
            foreach (string p in points)
            {
                double x = 0, y = 0, z = 0;
                if (_model.PointObj.GetCoordCartesian(p, ref x, ref y, ref z, "Global") != 0)
                    throw new InvalidDataException($"Cannot read joint {p} on {story}.");
                list.Add((x * toM, y * toM));
            }
        }
        return corners.OrderBy(c => c.Key, StringComparer.OrdinalIgnoreCase).Select(c =>
        {
            double x1 = c.Value.Min(p => p.X), x2 = c.Value.Max(p => p.X), y1 = c.Value.Min(p => p.Y), y2 = c.Value.Max(p => p.Y);
            // ponytail: load acts at the middle of each diaphragm's outline, the centre of its exposed face
            return new WindDiaphragmPart(c.Key, x1, x2, y1, y2, (x1 + x2) / 2, (y1 + y2) / 2, (x2 - x1) * (y2 - y1));
        }).ToArray();
    }

    private WindStudioInput BuildInput()
    {
        if (!_rpGrid.EndEdit() || !_storyGrid.EndEdit()) throw new InvalidDataException("Finish editing the input grids.");
        BindingContext?[_rpTable]?.EndCurrentEdit();
        BindingContext?[_storyTable]?.EndCurrentEdit();

        string cityName = _cmbCity.SelectedIndex >= 0 ? Is875CodeTables.IndianCities[_cmbCity.SelectedIndex].City : "Mumbai";
        var rps = new List<WindReturnPeriodSpec>();
        foreach (DataRow r in _rpTable.Rows)
        {
            if (r.RowState == DataRowState.Deleted) continue;
            int yrs = ToInt(r["Years"], 50);
            if (yrs < 1) continue;
            double? k1Ovr = ToNullableDouble(r["K1 Override"]);
            rps.Add(new WindReturnPeriodSpec(
                yrs, Convert.ToString(r["Purpose"]) ?? $"{yrs} yr",
                ToBool(r["Enabled"], true),
                Math.Max(0.002, ToDouble(r["Beta"], 0.02)),
                ToBool(r["Use SLS Periods"], yrs < 50),
                k1Ovr is > 0 ? k1Ovr : null));
        }

        var stories = new List<WindStudioStoryInput>();
        foreach (DataRow r in _storyTable.Rows)
        {
            if (r.RowState == DataRowState.Deleted) continue;
            string name = Convert.ToString(r["Story"])?.Trim() ?? "";
            if (string.IsNullOrEmpty(name)) continue;
            string diaphragm = Convert.ToString(r["Diaphragm"])?.Trim() ?? "";
            double wx = Math.Max(1.0, ToDouble(r["Width X (m)"], 30)), wy = Math.Max(1.0, ToDouble(r["Width Y (m)"], 24));
            WindDiaphragmPart[]? parts = SeparateDiaphragms(_parts, name, diaphragm, wx, wy);
            stories.Add(new WindStudioStoryInput(
                name,
                ToDouble(r["Elevation (m)"], 0),
                ToDouble(r["Height (m)"], 3.2),
                wx,
                wy,
                ToDouble(r["Mass (t)"], 0),
                ToBool(r["Apply"], true),
                ToNullableDouble(r["Cf X Ovr"]),
                ToNullableDouble(r["Cf Y Ovr"]),
                ToNullableInt(r["TC X Ovr"]),
                ToNullableInt(r["TC Y Ovr"]),
                Math.Max(0.0, ToDouble(r["Slab Area (m²)"], 0)),
                diaphragm, parts));
        }

        return new WindStudioInput
        {
            ProjectTitle = _txtProject.Text.Trim(),
            City = cityName,
            VbOverrideMps = _numVbOvr.Value > 0 ? (double)_numVbOvr.Value : null,
            BaseElevationM = (double)_numBaseElev.Value,
            TerrainNearX = _cmbTcNearX.SelectedIndex + 1,
            TerrainFarX = _cmbTcFarX.SelectedIndex + 1,
            FetchKmX = (double)_numFetchX.Value,
            TerrainNearY = _cmbTcNearY.SelectedIndex + 1,
            TerrainFarY = _cmbTcFarY.SelectedIndex + 1,
            FetchKmY = (double)_numFetchY.Value,
            StrictCat4HeightClamp = _chkStrictCat4.Checked,
            TopoFeatureHeightM = (double)_numTopoZ.Value,
            TopoSlopeLengthM = (double)_numTopoL.Value,
            TopoLocationFactorS0 = (double)_numTopoS0.Value,
            K3Override = _numK3Ovr.Value > 0 ? (double)_numK3Ovr.Value : null,
            CyclonicK4 = Is875CodeTables.CyclonicK4Presets[Math.Max(0, _cmbK4.SelectedIndex)].Value,
            InterferenceIF = Is875CodeTables.InterferencePresets[Math.Max(0, _cmbIF.SelectedIndex)].Value,
            DirectionalityKd = _cmbKd.SelectedIndex == 0 ? 0.90 : 1.00,
            CombinationKc = _cmbKc.SelectedIndex == 0 ? 1.00 : 0.90,
            KaMode = (KaCalculationMode)Math.Max(0, _cmbKaMode.SelectedIndex),
            FrictionalDragCfPrime = Is875CodeTables.FrictionPresets[Math.Max(0, _cmbFric.SelectedIndex)].Value,
            PeriodMode = (WindPeriodMode)Math.Max(0, _cmbPeriodMode.SelectedIndex),
            ApproxFormula = (WindApproxPeriodFormula)Math.Max(0, _cmbApproxFormula.SelectedIndex),
            DesignTxSec = (double)_numDesTx.Value,
            DesignTySec = (double)_numDesTy.Value,
            ServiceTxSec = (double)_numSvcTx.Value,
            ServiceTySec = (double)_numSvcTy.Value,
            ModeShapeExponentK = Is875CodeTables.ModeExponentPresets[Math.Max(0, _cmbKMode.SelectedIndex)].Value,
            GustMode = (GustForceDistributionMode)Math.Max(0, _cmbGustMode.SelectedIndex),
            AlwaysUseGustFactor = _chkAlwaysGust.Checked,
            DepthMode = (WindDepthMode)Math.Max(0, _cmbDepthMode.SelectedIndex),
            AcrossSectionMode = (WindAcrossSectionMode)Math.Max(0, _cmbAcrossSection.SelectedIndex),
            AutoDetectSetbackZones = _chkAutoZones.Checked,
            UseTopZoneMassForAcceleration = _chkTopZoneMass.Checked,
            CfsOverrideX = _numCfsOvrX.Value > 0 ? (double)_numCfsOvrX.Value : null,
            CfsOverrideY = _numCfsOvrY.Value > 0 ? (double)_numCfsOvrY.Value : null,
            AccelLimitMps2 = (double)_numAccelLim.Value,
            AccelDampingBeta = (double)_numBetaAcc.Value,
            EtabsMeanTopDispXM = _numMeanDispX.Value > 0 ? (double)_numMeanDispX.Value : null,
            EtabsMeanTopDispYM = _numMeanDispY.Value > 0 ? (double)_numMeanDispY.Value : null,
            ReturnPeriods = rps,
            Stories = stories
        };
    }

    private void Recalculate(bool switchToResults)
    {
        try
        {
            ClearCalculation();
            var input = BuildInput();
            _lastReport = Is875WindStudioEngine.Evaluate(input);

            int prevResIdx = Math.Max(0, _cmbResRp.SelectedIndex);
            int prevPushIdx = Math.Max(0, _cmbPushRp.SelectedIndex);
            _cmbResRp.Items.Clear();
            _cmbPushRp.Items.Clear();
            foreach (var r in _lastReport.ReturnPeriodResults)
            {
                string label = $"{r.ReturnPeriod.Years} yr — {r.ReturnPeriod.Purpose}";
                _cmbResRp.Items.Add(label);
                _cmbPushRp.Items.Add(label);
            }
            if (_cmbResRp.Items.Count > 0)
            {
                _cmbResRp.SelectedIndex = Math.Min(prevResIdx, _cmbResRp.Items.Count - 1);
                _cmbPushRp.SelectedIndex = Math.Min(prevPushIdx, _cmbPushRp.Items.Count - 1);
            }

            RefreshResultsView();
            RefreshPushPreview();
            BuildTraceText();

            _status.Text = $"Calculated {_lastReport.ReturnPeriodResults.Count} return period(s) for H={_lastReport.TotalExposedHeightM:F1} m, Vb={input.ResolvedVbMps:F1} m/s ({input.City}).";
            if (switchToResults) _tabs.SelectedIndex = 3;
        }
        catch (Exception ex)
        {
            _status.Text = "Calculation error: " + ex.Message;
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private WindStudioDirectionResult? ActiveDirectionResult()
    {
        if (_lastReport == null || _lastReport.ReturnPeriodResults.Count == 0 || _cmbResRp.SelectedIndex < 0) return null;
        var rp = _lastReport.ReturnPeriodResults[_cmbResRp.SelectedIndex];
        return _cmbResDir.SelectedIndex == 1 ? rp.Y : rp.X;
    }

    private void RefreshResultsView()
    {
        var d = ActiveDirectionResult();
        if (d == null) return;

        _chart.Visible = true;
        _lastActiveTable = Is875WindStudioEngine.ToStoreyDataTable(d);
        _resGrid.DataSource = _lastActiveTable;
        SessionReportStore.RecordModuleRun("12  Wind loads", _lastActiveTable);

        string accTxt = !d.HasMassData ? "NOT CHECKED (review each exposed storey mass)"
            : $"{d.AccelCombinedMps2:F3} m/s² (Al={d.AccelAlongMps2:F3}, Ac={d.AccelAcrossMps2:F3}) vs {d.AccelLimitMps2:F2} -> {(d.AccelPassed ? "PASS" : "FAIL")}";

        _kpiBanner.Text =
            $"WIND {d.Direction}  •  {d.ReturnPeriod.Years} yr  •  {(d.UsedStaticMethod ? "STATIC Cl. 7.4.2" : "DYNAMIC GUST Cl. 10.2/10.3")}  |  " +
            $"k1={d.K1:F3}, Vh={d.TopHourlyVhMps:F2} m/s, G0={d.GustBaseG0:F3}, Gtop={d.GustTopG:F3}, Vr={d.ReducedVelocityVr:F2}, Cfs={d.CfsUsed:G4}\r\n" +
            $"Along Shear={d.BaseShearAlongKN:F1} kN (M={d.OverturningAlongKNm:F0} kNm)  |  Across Shear={d.BaseShearAcrossKN:F1} kN (Mc={d.CrossBaseMomentMcKNm:F0}, Check={d.OverturningAcrossCheckKNm:F0} kNm)  |  Peak Accel: {accTxt}";

        var allWarns = (_lastReport?.GlobalWarnings ?? []).Concat(d.Warnings).ToArray();
        _warnBanner.Visible = allWarns.Length > 0;
        _warnBanner.Text = allWarns.Length > 0 ? "WARNINGS: " + string.Join("  |  ", allWarns) : "";

        // Update GDI+ chart
        switch (_cmbChartKind.SelectedIndex)
        {
            case 1:
                _chart.SetData($"Cumulative Story Shear — Wind {d.Direction} ({d.ReturnPeriod.Years} yr)", "Story Shear (kN)", [
                    new("Along-Wind Shear V_along", Color.FromArgb(15, 76, 129), d.Stories.Select(s => (s.CumulativeAlongShearKN, s.ElevationAboveBaseM)).ToArray()),
                    new("Across-Wind Shear V_across", Color.FromArgb(180, 50, 50), d.Stories.Select(s => (s.CumulativeAcrossShearKN, s.ElevationAboveBaseM)).ToArray(), Dashed: true)
                ]);
                break;
            case 2:
                _chart.SetData($"Design Wind Speed — Wind {d.Direction} ({d.ReturnPeriod.Years} yr)", "Wind Speed (m/s)", [
                    new("3-s Gust Vz (Table 2)", Color.FromArgb(15, 76, 129), d.Stories.Select(s => (s.StaticVzMps, s.ElevationAboveBaseM)).ToArray()),
                    new("Hourly Mean Vzd (Cl. 6.4)", Color.FromArgb(24, 128, 76), d.Stories.Select(s => (s.HourlyVzdMps, s.ElevationAboveBaseM)).ToArray(), Dashed: true)
                ]);
                break;
            case 3:
                _chart.SetData($"Design Wind Pressure — Wind {d.Direction} ({d.ReturnPeriod.Years} yr)", "Wind Pressure (kPa)", [
                    new("Static Design pd (Cl. 7.2)", Color.FromArgb(15, 76, 129), d.Stories.Select(s => (s.StaticPdPa / 1000.0, s.ElevationAboveBaseM)).ToArray()),
                    new("Hourly Mean pm (Cl. 10.2)", Color.FromArgb(24, 128, 76), d.Stories.Select(s => (s.HourlyPmPa / 1000.0, s.ElevationAboveBaseM)).ToArray(), Dashed: true)
                ]);
                break;
            case 4:
                _chart.SetData($"Gust Factor Profile G(s) — Wind {d.Direction} ({d.ReturnPeriod.Years} yr)", "Gust Factor G(s)", [
                    new("G(s) at Cut Level s", Color.FromArgb(106, 56, 134), d.Stories.Select(s => (s.GustFactorGs, s.ElevationAboveBaseM)).ToArray())
                ]);
                break;
            default:
                _chart.SetData($"Story Wind Forces — Wind {d.Direction} ({d.ReturnPeriod.Years} yr)", "Story Force (kN)", [
                    new("Along-Wind F_along", Color.FromArgb(15, 76, 129), d.Stories.Select(s => (s.FinalAlongForceKN, s.ElevationAboveBaseM)).ToArray()),
                    new("Across-Wind F_across", Color.FromArgb(180, 50, 50), d.Stories.Select(s => (s.FinalAcrossForceKN, s.ElevationAboveBaseM)).ToArray(), Dashed: true)
                ]);
                break;
        }
    }

    private void BuildTraceText()
    {
        if (_lastReport == null) return;
        var sb = new StringBuilder();
        sb.AppendLine("=== IS 875 (Part 3):2015 & IS 16700:2023 WIND CALCULATION TRACE ===");
        sb.AppendLine($"Project: {_lastReport.Input.ProjectTitle}  |  City: {_lastReport.Input.City} (Vb={_lastReport.Input.ResolvedVbMps:F1} m/s)");
        sb.AppendLine($"Exposed Height H = {_lastReport.TotalExposedHeightM:F2} m  |  Approx Periods: {_lastReport.ApproxNote}");
        foreach (string w in _lastReport.GlobalWarnings) sb.AppendLine("GLOBAL WARNING: " + w);
        sb.AppendLine();

        foreach (var rp in _lastReport.ReturnPeriodResults)
        {
            sb.AppendLine($"--- RETURN PERIOD: {rp.ReturnPeriod.Years} YEARS ({rp.ReturnPeriod.Purpose}) ---");
            foreach (var d in new[] { rp.X, rp.Y })
            {
                sb.AppendLine($"  [Wind {d.Direction}] Method={(d.UsedStaticMethod ? "Static Cl. 7.4.2" : "Gust Factor Cl. 10.2/10.3")}, H/b_min={d.HOverMinDim:F2}, Ta={d.PeriodAlongSec:F3}s (fa={d.FreqAlongHz:F3}Hz), Tc={d.PeriodAcrossSec:F3}s (fc={d.FreqAcrossHz:F3}Hz)");
                sb.AppendLine($"    k1={d.K1:F4} ({d.K1Source}), k3={d.K3:F3}, k4={d.K4:F2}, IF={d.InterferenceIF:F2}");
                sb.AppendLine($"    Vh={d.TopHourlyVhMps:F2} m/s, ph={d.TopHourlyPhPa:F1} Pa, Ih={d.TopTurbulenceIh:F4}, r={d.RoughnessFactorR:F4}, Lh={d.LengthScaleLhM:F1} m, b0h={d.AvgBreadthB0hM:F2} m");
                sb.AppendLine($"    G0={d.GustBaseG0:F4}, Gtop={d.GustTopG:F4}, Along Base Shear={d.BaseShearAlongKN:F2} kN, Overturning M={d.OverturningAlongKNm:F1} kNm (Static V={d.BaseShearStaticKN:F2} kN, Friction={d.FrictionTotalKN:F2} kN)");
                sb.AppendLine($"    Across-Wind: {d.AcrossSectionNote} | Vr={d.ReducedVelocityVr:F3}, I(2h/3)={d.Turbulence2hOver3:F4}, CfsAuto={d.CfsAuto:G5}, CfsUsed={d.CfsUsed:G5}, Mc={d.CrossBaseMomentMcKNm:F1} kNm, Sum(z*Fc)={d.OverturningAcrossCheckKNm:F1} kNm, Across Base Shear={d.BaseShearAcrossKN:F2} kN");
                if (d.AppliedZones is { Count: > 0 })
                    sb.AppendLine($"    Setback Zones ({d.AppliedZones.Count}): " + string.Join(", ", d.AppliedZones.Select((z, idx) => $"Z{idx + 1}[S{z.FromStorey1Based}..S{z.ToStorey1Based}, base={z.BaseStorey1Based}]")));
                foreach (string step in d.CfsTrace) sb.AppendLine($"      Cfs step: {step}");
                if (d.HasMassData)
                    sb.AppendLine($"    Peak Accel (beta={_lastReport.Input.AccelDampingBeta:F4}, {d.LinearMassM0Note}): m0={d.LinearMassM0KgPerM:F0} kg/m, M*={d.ModalMassMStarKg:F0} kg, x_mean={d.MeanTopDispM * 1000:F2} mm -> a_along={d.AccelAlongMps2:F4}, a_across={d.AccelAcrossMps2:F4}, a_comb={d.AccelCombinedMps2:F4} vs {d.AccelLimitMps2:F3} m/s² [{(d.AccelPassed ? "PASS" : "FAIL")}]");
                foreach (string w in d.Warnings) sb.AppendLine("    WARNING: " + w);
            }
            sb.AppendLine();
        }
        _traceBox.Text = sb.ToString();
    }

    // -------------------------------------------------------------------------
    // Read-Only ETABS 24 Extractor (Storeys, Widths, Modal Periods, Masses)
    // -------------------------------------------------------------------------
    internal static (Dictionary<string, double> Mass, string Basis) ReadStoreyMasses(
        Func<string, DataTable> read, eUnits display, string[] floors)
    {
        var expected = new HashSet<string>(floors, StringComparer.OrdinalIgnoreCase);
        if (expected.Count != floors.Length || expected.Count == 0 || floors.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("The wind storey list is missing or ambiguous.");
        var units = GravityUnits.From(display);
        var labels = display.ToString().Split('_');
        double Scale(DataColumn column)
        {
            string u = (column.ExtendedProperties["unit"]?.ToString() ?? "").ToLowerInvariant()
                .Replace(" ", "").Replace("sec", "s").Replace("²", "2").Replace("^", "")
                .Replace("·", "").Replace("*", "").Replace("-", "");
            if (u is "kg") return .001;
            if (u is "t" or "tonne" or "tonnes" or "metricton") return 1;
            if (u == $"{labels[0]}s2/{labels[1]}".ToLowerInvariant()) return units.Kilonewtons / units.Metres;
            throw new InvalidDataException($"Unverified mass units for {column.ColumnName}.");
        }

        foreach (var table in new[] { "Mass Summary by Story", "Centers Of Mass And Rigidity", "Mass Summary by Diaphragm" })
        {
            DataTable data;
            try { data = read(table); }
            catch (InvalidOperationException) { continue; } // Table unavailable in this ETABS version or analysis state.
            if (data.Rows.Count == 0) continue;
            string? Field(params string[] names) => data.Columns.Cast<DataColumn>().Select(c => c.ColumnName)
                .SingleOrDefault(key => names.Contains(key.Replace(" ", ""), StringComparer.OrdinalIgnoreCase));
            string? level = Field("Story"), x = Field("UX", "MassX"), y = Field("UY", "MassY");
            bool byStory = table == "Mass Summary by Story";
            string? diaphragm = byStory ? null : Field("Diaphragm", "Diaph");
            if (level == null || x == null || !byStory && diaphragm == null) continue;
            var source = Field("MassSource", "MassSourceName");
            double fx = Scale(data.Columns[x]!), fy = y == null ? 0 : Scale(data.Columns[y]!);
            var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<(string, string)>();
            string? basis = null;
            foreach (DataRow row in data.Rows)
            {
                string story = AnalysisTables.Required(row, level);
                if (!expected.Contains(story)) continue;
                string part = diaphragm == null ? "" : AnalysisTables.Required(row, diaphragm).ToUpperInvariant();
                if (part is "ALL" or "TOTAL" or "NONE" || !seen.Add((story.ToUpperInvariant(), part)))
                    throw new InvalidDataException($"Ambiguous mass entries at {story} in {table}.");
                if (source != null)
                {
                    string name = AnalysisTables.Required(row, source);
                    basis ??= name;
                    if (!string.Equals(basis, name, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Multiple mass sources in one wind storey table.");
                }
                double mass = AnalysisTables.Value(row, x) * fx;
                if (!double.IsFinite(mass) || mass <= 0)
                    throw new InvalidDataException($"Invalid mass at {story} in {table}.");
                if (y != null)
                {
                    double other = AnalysisTables.Value(row, y) * fy;
                    if (!double.IsFinite(other) || Math.Abs(mass - other) > 1e-8 * mass)
                        throw new InvalidDataException($"Different X and Y masses at {story}. Review the scalar wind mass.");
                }
                double total = result.GetValueOrDefault(story) + mass;
                if (!double.IsFinite(total)) throw new InvalidDataException($"Mass overflow at {story}.");
                result[story] = total;
            }
            if (result.Count > 0)
                return (result, $"{table}{(basis == null ? "" : $" ({basis})")}, {result.Count}/{expected.Count} storeys.");
        }
        throw new InvalidDataException("No usable storey mass table was available.");
    }

    private void ReadFromEtabs()
    {
        if (_model == null) return;
        try
        {
            UseWaitCursor = true;
            _sourceFile = null;
            ClearCalculation();
            string file = _model.GetModelFilename(true);
            var display = _model.GetPresentUnits();
            var units = GravityUnits.From(display);
            double toM = units.Metres;

            var floors = GravityInventory.Floors(_model).OrderBy(f => f.ElevationM).ToArray();
            double h0 = 0;
            if (_model.Story.GetHeight(floors[0].Name, ref h0) != 0 || !(h0 > 0))
                throw new InvalidDataException("Cannot read the first storey height.");
            double baseZ = floors[0].ElevationM - Math.Max(0.1, h0 * toM);

            // Global point coordinates per elevation for actual storey Lx/Ly extents
            int ptCount = 0;
            string[] ptNames = [];
            double[] px = [], py = [], pz = [];
            var pts = new List<(double X, double Y, double Z)>();
            if (_model.PointObj.GetAllPoints(ref ptCount, ref ptNames, ref px, ref py, ref pz, "Global") != 0 ||
                ptCount < 2 || px?.Length != ptCount || py?.Length != ptCount || pz?.Length != ptCount)
                throw new InvalidDataException("Cannot verify ETABS plan coordinates.");
            for (int i = 0; i < ptCount; i++)
            {
                if (!double.IsFinite(px[i]) || !double.IsFinite(py[i]) || !double.IsFinite(pz[i]))
                    throw new InvalidDataException("Invalid ETABS coordinates.");
                pts.Add((px[i] * toM, py[i] * toM, pz[i] * toM));
            }

            Dictionary<string, double> storyMassTonnes;
            string massNote;
            try
            {
                (storyMassTonnes, massNote) = ReadStoreyMasses(key => AnalysisTables.Read(_model, key),
                    display, floors.Select(f => f.Name).ToArray());
            }
            catch (Exception ex)
            {
                storyMassTonnes = [];
                massNote = $"Acceleration NOT CHECKED. {ex.Message} Enter reviewed masses in tonnes.";
            }

            _storyTable.Rows.Clear();
            _parts.Clear();
            for (int i = 0; i < floors.Length; i++)
            {
                double hi = 0;
                _model.Story.GetHeight(floors[i].Name, ref hi);
                double heightM = hi > 0 ? hi * toM : (i == 0 ? floors[i].ElevationM - baseZ : floors[i].ElevationM - floors[i - 1].ElevationM);
                var levelPts = pts.Where(p => Math.Abs(p.Z - floors[i].ElevationM) <= 0.15).ToArray();
                if (levelPts.Length < 2)
                    throw new InvalidDataException($"Insufficient plan points at {floors[i].Name}.");
                double lx = levelPts.Max(p => p.X) - levelPts.Min(p => p.X);
                double ly = levelPts.Max(p => p.Y) - levelPts.Min(p => p.Y);
                if (lx < 1 || ly < 1)
                    throw new InvalidDataException($"Cannot infer a width of at least 1 m in both directions at {floors[i].Name}.");
                double massT = storyMassTonnes.GetValueOrDefault(floors[i].Name, 0.0);
                var parts = ReadDiaphragmParts(floors[i].Name, toM);
                string diaph = string.Join(" + ", parts.Select(p => p.DiaphragmName));
                if (parts.Length > 1) _parts[floors[i].Name] = (diaph, Math.Round(lx, 2), Math.Round(ly, 2), parts);
                _storyTable.Rows.Add(floors[i].Name, Math.Round(floors[i].ElevationM, 3), Math.Round(heightM, 3),
                    Math.Round(lx, 2), Math.Round(ly, 2), Math.Round(lx * ly, 1), diaph, massT > 0 ? massT : DBNull.Value, true, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value);
            }

            _numBaseElev.Value = (decimal)Math.Clamp(Math.Round(baseZ, 2), -100, 500);
            if (!string.IsNullOrWhiteSpace(file)) _txtProject.Text = Path.GetFileNameWithoutExtension(file);

            // Read fundamental periods from ETABS modal table if analyzed
            string modalNote = "Model unlocked (periods kept as entered).";
            if (_model.GetModelIsLocked())
            {
                try
                {
                    var selected = DirectionSweep.SelectedModalCases(_model);
                    modalNote = "Modal periods NOT CHECKED. Select one finished modal case for output or review the entered periods.";
                    if (selected.Length == 1)
                    {
                        string firstCase = selected[0];
                        var modes = TallSetupNativeAudit.SeismicModes(_model, firstCase);
                        var (tx, ty, _) = SeismicReviewEngine.Fundamental(modes);
                        if (tx is > 0.05 and <= 20 && ty is > 0.05 and <= 20)
                        {
                            if (_cmbModelRole.SelectedIndex == 0)
                            {
                                _numDesTx.Value = (decimal)Math.Round(tx.Value, 3);
                                _numDesTy.Value = (decimal)Math.Round(ty.Value, 3);
                                modalNote = $"Design (ULS) periods updated from '{firstCase}': Tx={tx:F3}s, Ty={ty:F3}s.";
                            }
                            else
                            {
                                _numSvcTx.Value = (decimal)Math.Round(tx.Value, 3);
                                _numSvcTy.Value = (decimal)Math.Round(ty.Value, 3);
                                modalNote = $"Service (SLS) periods updated from '{firstCase}': Tx={tx:F3}s, Ty={ty:F3}s.";
                            }
                        }
                    }
                }
                catch (Exception ex) { modalNote = $"Modal period read skipped: {ex.Message}"; }
            }

            if (file != _model.GetModelFilename(true) || display != _model.GetPresentUnits())
                throw new InvalidOperationException("Model or units changed during extraction. Read again.");
            _sourceFile = file;
            Recalculate(switchToResults: true);
            if (_lastReport == null) return;
            _status.Text = $"Read {floors.Length} storeys from {Path.GetFileName(file)} ({display}). {massNote} {modalNote}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"ETABS extraction error:\r\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    // -------------------------------------------------------------------------
    // Tab 5: Preview & Apply Wind Loads to ETABS
    // -------------------------------------------------------------------------
    private void ClearCalculation()
    {
        if (_lastReport == null) return;
        _lastReport = null;
        _lastActiveTable = null;
        _preview = null;
        _btnApplyEtabs.Enabled = false;
        _pushPreviewGrid.DataSource = _resGrid.DataSource = null;
        _chart.Visible = _warnBanner.Visible = false;
        _traceBox.Clear();
        _kpiBanner.Text = _status.Text = "Inputs changed. Calculate again before exporting or applying.";
    }

    private void WatchInputs(Control parent)
    {
        foreach (Control child in parent.Controls)
            switch (child)
            {
                case ComboBox box: box.SelectedIndexChanged += (_, _) => ClearCalculation(); break;
                case CheckBox check: check.CheckedChanged += (_, _) => ClearCalculation(); break;
                case NumericUpDown value: value.ValueChanged += (_, _) => ClearCalculation(); break;
                case TextBox text: text.TextChanged += (_, _) => ClearCalculation(); break;
                case DataGridView: break;
                default: WatchInputs(child); break;
            }
    }

    private void RefreshPushPreview()
    {
        _preview = null;
        _btnApplyEtabs.Enabled = false;
        _pushPreviewGrid.DataSource = null;
        if (_lastReport == null || _cmbPushRp.SelectedIndex < 0 || _cmbPushRp.SelectedIndex >= _lastReport.ReturnPeriodResults.Count) return;
        var rp = _lastReport.ReturnPeriodResults[_cmbPushRp.SelectedIndex];
        string prefix = string.IsNullOrWhiteSpace(_txtPrefix.Text) ? $"W{rp.ReturnPeriod.Years}" : _txtPrefix.Text.Trim();
        var t = new DataTable("ETABS Wind Push Preview");
        foreach (string column in new[] { "Pattern / Combo", "Type", "Direction or terms", "Base shear (kN)", "Method" })
            t.Columns.Add(column);
        try
        {
            var comboMode = _cmbComboMode.SelectedIndex == 0
                ? WindCombinationRuleMode.Is875Clause10_4Full100
                : WindCombinationRuleMode.Companion80Percent;
            var dlCases = _txtDeadCases.Text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var llCases = _txtLiveCases.Text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var plan = rp.Plan(prefix, _chkPushCombos.Checked, comboMode, _chkGravityCombos.Checked, dlCases, llCases);
            var applyMode = (WindLoadApplicationMode)Math.Max(0, _cmbApplyMode.SelectedIndex);
            foreach (var p in plan.Patterns)
                t.Rows.Add(p.Name, "Wind + linear case", $"Global {(p.GlobalX ? "X" : "Y")}",
                    p.Source.Stories.Sum(p.Force).ToString("F2", CultureInfo.InvariantCulture),
                    $"Wind {p.Source.Direction} {(p.Across ? "across" : "along")} ({(applyMode == WindLoadApplicationMode.DiaphragmUserLoads ? "Diaphragm User Loads" : "Equal Joints")})");
            foreach (var combo in plan.Combinations)
                t.Rows.Add(combo.Name, "Linear combination",
                    string.Join(" + ", combo.Terms.Select(term => $"{term.ScaleFactor} × {term.CaseName}")), "-",
                    comboMode == WindCombinationRuleMode.Is875Clause10_4Full100 ? "IS 875 Cl. 10.4 (100%+100%)" : "Companion 80%");
            _preview = plan;
            _pushPreviewGrid.DataSource = t;
            if (_model == null || string.IsNullOrWhiteSpace(_sourceFile))
            {
                _pushLog.Text = "Offline preview. Read the saved ETABS model before applying wind loads.";
                return;
            }
            _btnApplyEtabs.Enabled = EtabsLoadApplier.CanTarget(_model, _sourceFile);
            _pushLog.Text = _btnApplyEtabs.Enabled
                ? $"Target {_sourceFile}. New names only. Mode: {(applyMode == WindLoadApplicationMode.DiaphragmUserLoads ? "Native ETABS Diaphragm User Loads (with readback)" : "Equal joint share (legacy)")}. Click 'Apply Previewed Wind Loads to ETABS…' to write and verify."
                : "Preview only. Applying wind loads requires the same saved, unlocked model in kN_m_C units.";
        }
        catch (ArgumentException ex) { _pushLog.Text = ex.Message; }
        catch (Exception ex)
        {
            _btnApplyEtabs.Enabled = false;
            _pushLog.Text = $"Preview only. Cannot verify the wind load target. {ex.Message}";
        }
    }

    internal static WindRecord RecordOf(double speed, IEnumerable<WindReturnPeriodResult.Pattern> patterns) => new(speed, patterns.SelectMany(p => p.Source.Stories.Where(s => p.Force(s) != 0)
        .Select(s => new WindRecord.Load(p.Name, s.StoryName, p.GlobalX ? p.Force(s) : 0, p.GlobalX ? 0 : p.Force(s)))).ToArray());

    private void ApplyWindLoadsToEtabs()
    {
        try
        {
            if (_model == null || _sourceFile == null || !Path.IsPathFullyQualified(_sourceFile))
                throw new InvalidOperationException("Read the saved ETABS model before assigning wind.");
            var entered = BuildInput();
            if (_preview is not { } plan || _lastReport == null)
                throw new InvalidOperationException("Calculate and review the requested wind patterns first.");
            if (JsonSerializer.Serialize(entered) != JsonSerializer.Serialize(_lastReport.Input))
                throw new InvalidOperationException("Inputs changed. Calculate again.");
            var applyMode = (WindLoadApplicationMode)Math.Max(0, _cmbApplyMode.SelectedIndex);
            string modeNote = applyMode == WindLoadApplicationMode.DiaphragmUserLoads
                ? "Storey forces will be written as native ETABS Diaphragm User Loads (every loaded floor needs a diaphragm) and independently read back."
                : "Every joint on a storey receives an equal share (legacy mode).";
            if (MessageBox.Show(this,
                $"Create {plan.Patterns.Length} wind patterns and linear cases and {plan.Combinations.Length} combinations in {_sourceFile}?\r\n" +
                $"{modeNote} Check diaphragm connectivity, eccentricities and input warnings. Use a backup.",
                "Confirm ETABS Wind Load Write", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            UseWaitCursor = true;
            var log = new StringBuilder();
            var applier = new EtabsLoadApplier(_model, log);
            applier.ApplyStudio(_sourceFile, _lastReport.Input.BaseElevationM, plan.Patterns, plan.Combinations, applyMode);
            if (applyMode == WindLoadApplicationMode.DiaphragmUserLoads)
                RecordOf(_lastReport.Input.ResolvedVbMps, plan.Patterns).Save(_sourceFile);
            _pushLog.Text = log.ToString();
            MessageBox.Show(this, "Wind loads applied. Verify in ETABS before rerunning analysis.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            _pushLog.Text = ex.Message;
            MessageBox.Show(this, ex.Message, "ETABS Wind Push", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { UseWaitCursor = false; }
    }

    // -------------------------------------------------------------------------
    // Export & JSON Persistence
    // -------------------------------------------------------------------------
    private void ExportFullReport()
    {
        if (_lastReport == null) { MessageBox.Show(this, "Calculate first.", Text); return; }
        using var dlg = new SaveFileDialog
        {
            Title = "Export IS 875 Wind Engineering Report",
            Filter = "HTML Report (*.html)|*.html|Word Document (*.docx)|*.docx|PDF via Desktop Word (*.pdf)|*.pdf",
            AddExtension = true,
            FileName = $"IS875-WindReport-{DateTime.Now:yyyyMMdd-HHmm}"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            string ext = dlg.FilterIndex switch { 2 => ".docx", 3 => ".pdf", _ => ".html" };
            if (!Path.GetExtension(dlg.FileName).Equals(ext, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Use the {ext} extension for the selected format.");
            string html = Is875WindStudioEngine.BuildHtmlReport(_lastReport);
            if (ext == ".html") File.WriteAllText(dlg.FileName, html, new UTF8Encoding(false));
            else WordReportExporter.Save(dlg.FileName, html);
            MessageBox.Show(this, $"Wind report saved:\r\n{dlg.FileName}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Export Report", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SaveInputJson()
    {
        using var dlg = new SaveFileDialog { Filter = "Wind Studio JSON|*.json", FileName = "wind-studio-input.json" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dlg.FileName, JsonSerializer.Serialize(BuildInput(), new JsonSerializerOptions { WriteIndented = true }));
        _status.Text = $"Saved inputs to {dlg.FileName}";
    }

    private void LoadInputJson()
    {
        using var dlg = new OpenFileDialog { Filter = "Wind Studio JSON|*.json" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            _sourceFile = null;
            ClearCalculation();
            var inp = JsonSerializer.Deserialize<WindStudioInput>(File.ReadAllText(dlg.FileName))
                ?? throw new InvalidDataException("Empty wind JSON file.");
            _txtProject.Text = inp.ProjectTitle;
            int ci = Array.FindIndex(Is875CodeTables.IndianCities, c => c.City.Equals(inp.City, StringComparison.OrdinalIgnoreCase));
            if (ci >= 0) _cmbCity.SelectedIndex = ci;
            _numVbOvr.Value = (decimal)(inp.VbOverrideMps ?? 0);
            _numBaseElev.Value = (decimal)inp.BaseElevationM;
            _cmbTcNearX.SelectedIndex = Math.Clamp(inp.TerrainNearX - 1, 0, 3);
            _cmbTcFarX.SelectedIndex = Math.Clamp(inp.TerrainFarX - 1, 0, 3);
            _numFetchX.Value = (decimal)inp.FetchKmX;
            _cmbTcNearY.SelectedIndex = Math.Clamp(inp.TerrainNearY - 1, 0, 3);
            _cmbTcFarY.SelectedIndex = Math.Clamp(inp.TerrainFarY - 1, 0, 3);
            _numFetchY.Value = (decimal)inp.FetchKmY;
            _numDesTx.Value = (decimal)Math.Clamp(inp.DesignTxSec, 0.05, 20);
            _numDesTy.Value = (decimal)Math.Clamp(inp.DesignTySec, 0.05, 20);
            _numSvcTx.Value = (decimal)Math.Clamp(inp.ServiceTxSec, 0.05, 20);
            _numSvcTy.Value = (decimal)Math.Clamp(inp.ServiceTySec, 0.05, 20);
            _storyTable.Rows.Clear();
            _parts.Clear();
            foreach (var s in inp.Stories.Where(s => s.DiaphragmParts is { Count: > 1 }))
                _parts[s.Name] = (s.DiaphragmName ?? "", s.WidthXM, s.WidthYM, s.DiaphragmParts!.ToArray());
            foreach (var s in inp.Stories)
                _storyTable.Rows.Add(s.Name, s.ElevationM, s.StoryHeightM, s.WidthXM, s.WidthYM,
                    s.SlabAreaM2 > 0 ? s.SlabAreaM2 : Math.Round(s.WidthXM * s.WidthYM, 1), s.DiaphragmName ?? "",
                    s.MassTonnes, s.ApplyLoad,
                    (object?)s.CfXOverride ?? DBNull.Value, (object?)s.CfYOverride ?? DBNull.Value,
                    (object?)s.TerrainXOverride ?? DBNull.Value, (object?)s.TerrainYOverride ?? DBNull.Value);
            Recalculate(switchToResults: true);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    // -------------------------------------------------------------------------
    // Schemas & Sample Tall Building Seed
    // -------------------------------------------------------------------------
    private static DataTable CreateReturnPeriodSchema()
    {
        var t = new DataTable("ReturnPeriods");
        t.Columns.Add("Enabled", typeof(bool));
        t.Columns.Add("Years", typeof(int));
        t.Columns.Add("Purpose", typeof(string));
        t.Columns.Add("Beta", typeof(double));
        t.Columns.Add("Use SLS Periods", typeof(bool));
        t.Columns.Add("K1 Override", typeof(double));
        return t;
    }

    private static DataTable CreateStorySchema()
    {
        var t = new DataTable("Storeys");
        t.Columns.Add("Story", typeof(string));
        t.Columns.Add("Elevation (m)", typeof(double));
        t.Columns.Add("Height (m)", typeof(double));
        t.Columns.Add("Width X (m)", typeof(double));
        t.Columns.Add("Width Y (m)", typeof(double));
        t.Columns.Add("Slab Area (m²)", typeof(double));
        t.Columns.Add("Diaphragm", typeof(string));
        t.Columns.Add("Mass (t)", typeof(double));
        t.Columns.Add("Apply", typeof(bool));
        t.Columns.Add("Cf X Ovr", typeof(double));
        t.Columns.Add("Cf Y Ovr", typeof(double));
        t.Columns.Add("TC X Ovr", typeof(int));
        t.Columns.Add("TC Y Ovr", typeof(int));
        return t;
    }

    private void SeedSampleData()
    {
        _sourceFile = null;
        ClearCalculation();
        _rpTable.Rows.Clear();
        foreach (var rp in WindStudioInput.DefaultReturnPeriods())
            _rpTable.Rows.Add(rp.Enabled, rp.Years, rp.Purpose, rp.DampingBeta, rp.UseServicePeriods, DBNull.Value);

        _storyTable.Rows.Clear();
        _parts.Clear();
        double elev = 0;
        for (int i = 1; i <= 30; i++)
        {
            double h = i == 1 ? 4.2 : 3.2;
            elev += h;
            double wx = i <= 3 ? 36.0 : 28.0; // 3-storey podium + 27-storey tower setback
            double wy = i <= 3 ? 30.0 : 22.0;
            double mass = i <= 3 ? 1150.0 : 720.0;
            _storyTable.Rows.Add($"L{i:00}", Math.Round(elev, 2), h, wx, wy, Math.Round(wx * wy, 1), "D1", mass, true, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value);
        }
        _numBaseElev.Value = 0;
    }

    private static double ToDouble(object? v, double fallback) =>
        v != null && v != DBNull.Value && double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && double.IsFinite(d) ? d : fallback;
    private static double? ToNullableDouble(object? v) =>
        v != null && v != DBNull.Value && double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && double.IsFinite(d) && d > 0 ? d : null;
    private static int ToInt(object? v, int fallback) =>
        v != null && v != DBNull.Value && int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out int i) ? i : fallback;
    private static int? ToNullableInt(object? v) =>
        v != null && v != DBNull.Value && int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out int i) && i is >= 1 and <= 4 ? i : null;
    private static bool ToBool(object? v, bool fallback) =>
        v is bool b ? b : (v != null && v != DBNull.Value && bool.TryParse(v.ToString(), out bool p) ? p : fallback);
}
