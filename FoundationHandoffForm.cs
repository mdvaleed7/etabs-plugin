using System.Data;
using System.Globalization;
using System.Text;
using ETABSv1;
using static CSiNET8PluginExample1.FoundationDemandEngine;

namespace CSiNET8PluginExample1;

/// <summary>
/// Read-only ETABS 24 Foundation Demand Extraction, Isolated Footing Screening (IS 456 / ACI 318),
/// and verified Foundation Designer / CSI SAFE 22 Handoff studio.
/// </summary>
internal sealed class FoundationHandoffForm : Form
{
    private readonly cSapModel? _model;
    private readonly TabControl _tabs = new() { Name = "FoundationTabs", Dock = DockStyle.Fill };
    private readonly Label _status = new() { Name = "LblStatus", Dock = DockStyle.Bottom, Height = 44, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 2, 8, 2) };

    // Tab 1: Reactions & Combo Mapping
    private readonly DataGridView _comboGrid = Grid(false);
    private readonly DataGridView _reactionGrid = Grid(true);
    private readonly ComboBox _cmbSupport = new() { Name = "CmbSupport", AccessibleName = "Support Joint", DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly Button _btnExtract = new() { Name = "BtnExtractReactions", Text = "Read Support Reactions from ETABS", AutoSize = true, MinimumSize = new Size(210, 32), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
    private readonly Button _btnLoadSample = new() { Name = "BtnLoadSample", Text = "Load Biaxial Footing Benchmark", AutoSize = true, MinimumSize = new Size(195, 32) };

    // Tab 2: Isolated Footing Screening
    private readonly ComboBox _cmbCode = new() { Name = "CmbCode", AccessibleName = "Governing Code", DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly NumericUpDown _numLx = Num(3.0m, 0.5m, 20m, 2, "NumLx"), _numBy = Num(2.6m, 0.5m, 20m, 2, "NumBy"),
        _numThick = Num(0.60m, 0.15m, 5m, 2, "NumThick"), _numDf = Num(1.50m, 0m, 10m, 2, "NumDf"),
        _numCx = Num(0.50m, 0.15m, 5m, 2, "NumCx"), _numCy = Num(0.50m, 0.15m, 5m, 2, "NumCy"),
        _numCover = Num(0.05m, 0.02m, 0.15m, 3, "NumCover"), _numFck = Num(25m, 15m, 80m, 0, "NumFck"),
        _numFy = Num(500m, 250m, 600m, 0, "NumFy"), _numSbc = Num(200m, 20m, 2000m, 1, "NumSbc"),
        _numMu = Num(0.50m, 0.10m, 1.0m, 2, "NumMu"), _numKs = Num(15000m, 500m, 200000m, 0, "NumKs");
    private readonly CheckBox _chkGrossConfirmed = new() { Name = "ChkGrossConfirmed", Text = "Gross allowable bearing capacity (SBC) independently confirmed", AutoSize = true, Checked = true };
    private readonly DataGridView _checksGrid = Grid(true, "GridScreeningChecks");
    private readonly Label _screenBanner = new() { Name = "LblScreenBanner", Dock = DockStyle.Top, Height = 52, Padding = new Padding(8, 6, 8, 6), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };

    // Tab 3: Handoff JSON & CSV
    private readonly TextBox _handoffPreview = new() { Name = "TxtHandoffPreview", Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f) };
    private readonly Button _btnExportJson = new() { Name = "BtnExportJson", Text = "Export SAFE / Foundation Designer JSON…", AutoSize = true, MinimumSize = new Size(240, 32), Enabled = false };
    private readonly Button _btnExportCsv = new() { Name = "BtnExportCsv", Text = "Export Support Reactions CSV…", AutoSize = true, MinimumSize = new Size(195, 32), Enabled = false };
    private readonly Button _btnExportReport = new() { Name = "BtnExportReport", Text = "Export Screening Table / Add to Report…", AutoSize = true, MinimumSize = new Size(235, 32), Enabled = false };

    private ExtractionBundle? _bundle;
    private SignedReaction[] _reactions = [];
    private ScreeningResult? _lastScreening;

    internal FoundationHandoffForm(cSapModel? model)
    {
        _model = model;
        Text = "Foundation Demands, Footing Screening & SAFE / Foundation Designer Handoff";
        Size = new Size(1280, 800);
        MinimumSize = new Size(920, 620);
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(10);

        _cmbCode.Items.AddRange(["IS 456:2000 & IS 1904:1986", "ACI 318-19 & ASCE 7 (SI)"]);
        _cmbCode.SelectedIndex = 0;

        _tabs.TabPages.AddRange([BuildReactionsTab(), BuildScreeningTab(), BuildHandoffTab()]);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 6, 0, 2) };
        var btnClose = new Button { Text = "Close", AutoSize = true, MinimumSize = new Size(80, 32) };
        btnClose.Click += (_, _) => Close();
        bottom.Controls.AddRange([_btnExportJson, _btnExportCsv, _btnExportReport, btnClose]);

        Controls.AddRange([_tabs, _status, bottom]);
        WireEvents();
        UiTheme.Apply(this);

        if (_model == null)
        {
            _btnExtract.Enabled = false;
            LoadBenchmarkSample();
        }
        Shown += (_, _) => { if (_model != null) PopulateComboCatalog(); };
    }

    private static DataGridView Grid(bool ro, string? name = null) => new()
    {
        Name = name ?? string.Empty,
        Dock = DockStyle.Fill, ReadOnly = ro, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
    };

    private static NumericUpDown Num(decimal val, decimal min, decimal max, int digits, string? name = null) => new()
    {
        Name = name ?? string.Empty,
        Minimum = min, Maximum = max, Value = val, DecimalPlaces = digits, Width = 78,
        Increment = digits == 0 ? 5m : (decimal)Math.Pow(10, -Math.Min(digits, 2))
    };

    private TabPage BuildReactionsTab()
    {
        var tab = new TabPage("1. Support Reactions & Combo Mapping") { Padding = new Padding(8) };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 6) };
        var btnRefreshCatalog = new Button { Text = "Refresh Cases / Combos", AutoSize = true, MinimumSize = new Size(155, 32), Enabled = _model != null };
        btnRefreshCatalog.Click += (_, _) => PopulateComboCatalog();
        bar.Controls.AddRange([btnRefreshCatalog, _btnExtract, _btnLoadSample]);

        _comboGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Source", HeaderText = "ETABS Case / Combo", ReadOnly = true });
        _comboGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Kind", HeaderText = "Type", ReadOnly = true });
        _comboGrid.Columns.Add(new DataGridViewComboBoxColumn { Name = "LimitState", HeaderText = "Limit State (SLS / ULS)", DataSource = new[] { "Ignore", "Service", "Ultimate" } });
        _comboGrid.CurrentCellDirtyStateChanged += (_, _) => { if (_comboGrid.IsCurrentCellDirty) _comboGrid.CommitEdit(DataGridViewDataErrorContexts.Commit); };

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 210 };
        split.Panel1.Controls.Add(_comboGrid);
        split.Panel2.Controls.Add(_reactionGrid);

        var note = new Label
        {
            Dock = DockStyle.Top, Height = 38, ForeColor = Color.MidnightBlue,
            Text = "Read-only extraction: assign Service (SLS) and Ultimate (ULS) limit states explicitly. Fz > 0 = downward compression on footing; uplift (Fz <= 0) is never masked."
        };
        tab.Controls.AddRange([split, note, bar]);
        return tab;
    }

    private TabPage BuildScreeningTab()
    {
        var tab = new TabPage("2. Isolated Footing Screening (IS 456 / ACI 318)") { Padding = new Padding(8) };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 6) };
        void Field(string text, Control c) { bar.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(6, 7, 2, 2) }); bar.Controls.Add(c); }
        Field("Support Joint", _cmbSupport);
        Field("Governing Code", _cmbCode);
        Field("Lx (m)", _numLx); Field("By (m)", _numBy); Field("Thick (m)", _numThick); Field("Df (m)", _numDf);
        bar.SetFlowBreak(_numDf, true);
        Field("Col cx (m)", _numCx); Field("Col cy (m)", _numCy); Field("Cover (m)", _numCover);
        Field("fck/fc' (MPa)", _numFck); Field("fy (MPa)", _numFy); Field("Gross SBC (kPa)", _numSbc);
        Field("mu", _numMu); Field("ks (kN/m³)", _numKs);
        bar.SetFlowBreak(_numKs, true);
        var btnScreen = new Button { Name = "BtnRunScreening", AccessibleName = "Run Isolated Footing Screening", Text = "Run Isolated Footing Screening", AutoSize = true, MinimumSize = new Size(210, 32), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
        btnScreen.Click += (_, _) => RunScreening();
        bar.Controls.AddRange([_chkGrossConfirmed, btnScreen]);

        tab.Controls.AddRange([_checksGrid, _screenBanner, bar]);
        return tab;
    }

    private TabPage BuildHandoffTab()
    {
        var tab = new TabPage("3. SAFE 22 & Foundation Designer Handoff") { Padding = new Padding(8) };
        var banner = new Label
        {
            Dock = DockStyle.Top, Height = 54, ForeColor = Color.Maroon,
            Text = "HANDOFF BOUNDARY: ETABS Helper exports verified signed support reactions, coordinates, and preliminary isolated footing screening. Flexible 2D raft-soil FEA, pile caps, settlement, and final construction drawings are performed in Foundation Designer or CSI SAFE 22."
        };
        tab.Controls.AddRange([_handoffPreview, banner]);
        return tab;
    }

    private void WireEvents()
    {
        _btnExtract.Click += (_, _) => ExtractLive();
        _btnLoadSample.Click += (_, _) => LoadBenchmarkSample();
        _btnExportJson.Click += (_, _) => SaveFile("SAFE / Foundation Designer Handoff JSON|*.json", "foundation-handoff.json", _handoffPreview.Text);
        _btnExportCsv.Click += (_, _) => SaveFile("Support Reactions CSV|*.csv", "foundation-reactions.csv", BuildReactionsCsv(_reactions, _bundle?.Source));
        _btnExportReport.Click += (_, _) =>
        {
            if (_lastScreening == null) { MessageBox.Show(this, "Run isolated footing screening first.", Text); return; }
            ScheduleExport.Save(this, ToChecksTable(_lastScreening));
        };
    }

    private void PopulateComboCatalog()
    {
        if (_model == null) return;
        try
        {
            _comboGrid.Rows.Clear();
            var catalog = ListCandidateSources(_model);
            foreach (var (name, kind) in catalog)
            {
                string guess = name.Contains("SLS", StringComparison.OrdinalIgnoreCase) || name.Contains("SERV", StringComparison.OrdinalIgnoreCase)
                    ? "Service"
                    : name.Contains("ULS", StringComparison.OrdinalIgnoreCase) || name.Contains("1.5", StringComparison.OrdinalIgnoreCase) || name.Contains("1.2", StringComparison.OrdinalIgnoreCase)
                        ? "Ultimate" : "Ignore";
                _comboGrid.Rows.Add(name, kind, guess);
            }
            _status.Text = $"Found {catalog.Length} linear static cases / additive combinations. Confirm SLS/ULS mapping and click 'Read Support Reactions from ETABS'.";
        }
        catch (Exception ex) { _status.Text = "Could not list ETABS cases/combinations: " + ex.Message; }
    }

    private void ExtractLive()
    {
        if (_model == null) return;
        try
        {
            UseWaitCursor = true;
            _comboGrid.EndEdit();
            var map = new Dictionary<string, LimitState>(StringComparer.Ordinal);
            foreach (DataGridViewRow row in _comboGrid.Rows)
            {
                string name = row.Cells[0].Value?.ToString() ?? "";
                string ls = row.Cells[2].Value?.ToString() ?? "Ignore";
                if (Enum.TryParse<LimitState>(ls, out var parsed) && parsed != LimitState.Ignore)
                    map[name] = parsed;
            }
            _bundle = ExtractSupportReactions(_model, map);
            _reactions = _bundle.Reactions;
            BindReactions();
            _status.Text = $"Extracted {_reactions.Length} verified signed reaction rows across {_bundle.Supports.Length} restrained base support(s). Warnings: {_bundle.Warnings.Length}.";
        }
        catch (Exception ex)
        {
            _status.Text = "Extraction stopped: " + ex.Message;
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { UseWaitCursor = false; }
    }

    private void LoadBenchmarkSample()
    {
        _bundle = null;
        _reactions =
        [
            new("C1_BASE", "SLS_DL_LL", LimitState.Service, 25.0, 15.0, 950.0, 40.0, 55.0, 0.0, "Single Value", 0, "C1_BASE", true, true),
            new("C1_BASE", "ULS_1.5DL_LL", LimitState.Ultimate, 37.5, 22.5, 1425.0, 60.0, 82.5, 0.0, "Single Value", 0, "C1_BASE", true, true),
            new("C2_UPLIFT", "SLS_UPLIFT", LimitState.Service, 10.0, 0.0, -80.0, 15.0, 20.0, 0.0, "Single Value", 0, "C2_UPLIFT", true, true)
        ];
        BindReactions();
        RunScreening();
        _status.Text = "Loaded offline biaxial benchmark reactions (C1_BASE compressive + C2_UPLIFT uplift witness). Connect ETABS 24 for live extraction.";
    }

    private void BindReactions()
    {
        var t = new DataTable("Extracted Support Reactions (kN, kN*m)");
        foreach (string c in new[] { "Support", "Case / Combo", "Limit State", "Fx (kN)", "Fy (kN)", "Fz Comp (kN)", "Mx (kN·m)", "My (kN·m)", "Mz (kN·m)", "Uplift?", "Global Axes" })
            t.Columns.Add(c);
        foreach (var r in _reactions)
            t.Rows.Add(r.JointId, r.CaseName, r.LimitState, r.FxKn.ToString("F2"), r.FyKn.ToString("F2"), r.FzCompressionKn.ToString("F2"),
                r.MxKnM.ToString("F2"), r.MyKnM.ToString("F2"), r.MzKnM.ToString("F2"), r.IsCompressive ? "No" : "YES (UPLIFT)", r.LocalAxesGlobal ? "Yes" : "ROTATED");
        _reactionGrid.DataSource = t;

        var supports = _reactions.Select(r => r.JointId).Distinct(StringComparer.Ordinal).ToArray();
        _cmbSupport.Items.Clear();
        _cmbSupport.Items.AddRange(supports.Cast<object>().ToArray());
        if (_cmbSupport.Items.Count > 0) _cmbSupport.SelectedIndex = 0;

        _btnExportJson.Enabled = _btnExportCsv.Enabled = _reactions.Length > 0;
        RefreshHandoffPreview(null);
    }

    private FootingScreeningInput ReadScreeningInput() => new(
        _cmbSupport.Text,
        _cmbCode.SelectedIndex == 1 ? FoundationCode.ACI318_19 : FoundationCode.IS456_2000_IS1904,
        (double)_numLx.Value, (double)_numBy.Value, (double)_numThick.Value, (double)_numDf.Value,
        (double)_numCx.Value, (double)_numCy.Value, (double)_numCover.Value,
        (double)_numFck.Value, (double)_numFy.Value, (double)_numSbc.Value, _chkGrossConfirmed.Checked,
        25.0, 18.0, (double)_numMu.Value, (double)_numKs.Value);

    private void RunScreening()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_cmbSupport.Text)) throw new InvalidOperationException("Select a support joint first.");
            var input = ReadScreeningInput();
            var scoped = _reactions.Where(r => r.JointId == input.SupportId).ToArray();
            if (scoped.Length == 0) throw new InvalidOperationException($"No reactions available for support '{input.SupportId}'.");
            _lastScreening = EvaluateIsolatedFooting(input, scoped);
            var checksTable = ToChecksTable(_lastScreening);
            _checksGrid.DataSource = checksTable;
            SessionReportStore.RecordModuleRun("Foundation demands & SAFE handoff", checksTable);
            _btnExportReport.Enabled = true;

            _screenBanner.Text = $"Support {input.SupportId}  •  {input.Code}  •  OVERALL: {StatusLabel(_lastScreening.OverallStatus)}  |  Governing: {_lastScreening.GoverningCheck} (Util={_lastScreening.MaxUtilization:F3})  |  Rebar X: {_lastScreening.RebarX}  /  Y: {_lastScreening.RebarY}";
            _screenBanner.BackColor = _lastScreening.OverallStatus == CheckStatus.Pass ? Color.FromArgb(228, 246, 232)
                : _lastScreening.OverallStatus == CheckStatus.Fail ? Color.FromArgb(253, 231, 233)
                : Color.FromArgb(255, 247, 224);
            _screenBanner.ForeColor = _lastScreening.OverallStatus == CheckStatus.Pass ? Color.FromArgb(20, 92, 46)
                : _lastScreening.OverallStatus == CheckStatus.Fail ? Color.FromArgb(145, 24, 34)
                : Color.FromArgb(128, 74, 0);

            RefreshHandoffPreview(input);
            _status.Text = $"Screened {input.SupportId} under {scoped.Length} load case(s). Status: {StatusLabel(_lastScreening.OverallStatus)}. Flexible raft / settlement NOT CHECKED — use SAFE 22 / Foundation Designer.";
        }
        catch (Exception ex)
        {
            _status.Text = "Screening error: " + ex.Message;
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void RefreshHandoffPreview(FootingScreeningInput? screening)
    {
        string project = _bundle != null ? Path.GetFileNameWithoutExtension(_bundle.Source.Path) : "OfflineBenchmark";
        _handoffPreview.Text = BuildHandoffJson(_bundle, screening, _reactions, project);
    }

    private void SaveFile(string filter, string defaultName, string content)
    {
        using var d = new SaveFileDialog { Filter = filter, FileName = defaultName };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        string temp = Path.Combine(Path.GetDirectoryName(d.FileName)!, Path.GetRandomFileName());
        try
        {
            File.WriteAllText(temp, content, new UTF8Encoding(false));
            File.Move(temp, d.FileName, true);
            _status.Text = "Saved " + d.FileName;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
