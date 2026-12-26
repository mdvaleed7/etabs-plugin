using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Text;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Integrated multi-jurisdiction Tall Concrete Building Design Automation Studio.
/// Supports strictly isolated verification under:
///   • Indian Standards (IS 16700:2023 / IS 1893:2016 / IS 13920:2016 / IS 456:2000)
///   • US Standards (ACI 318-19 / ASCE 7-22 / TBI)
///   • Eurocode Standards (EN 1992-1-1 / EN 1998-1 DCM)
/// Operates both read-only against a live ETABS 24 model and standalone offline.
/// </summary>
internal sealed class TallBuildingStudioForm : Form
{
    private readonly cSapModel? _model;
    private readonly ComboBox _jurisdiction = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 315 };
    private readonly Panel _codeParamsPanel = new() { AutoSize = true, Height = 30 };
    // Indian params
    private readonly ComboBox _inEdition = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 245 };
    private readonly ComboBox _inZone = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 64 };
    private readonly ComboBox _inSystem = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 185 };
    // US params
    private readonly NumericUpDown _usCd = new() { Minimum = 1m, Maximum = 10m, DecimalPlaces = 1, Increment = 0.5m, Value = 5.5m, Width = 62 };
    private readonly NumericUpDown _usIe = new() { Minimum = 0.75m, Maximum = 2.0m, DecimalPlaces = 2, Increment = 0.25m, Value = 1.00m, Width = 62 };
    private readonly NumericUpDown _usDriftLim = new() { Minimum = 0.005m, Maximum = 0.030m, DecimalPlaces = 3, Increment = 0.005m, Value = 0.020m, Width = 72 };
    // Eurocode params
    private readonly NumericUpDown _ecQ = new() { Minimum = 1.0m, Maximum = 8.0m, DecimalPlaces = 2, Increment = 0.1m, Value = 3.90m, Width = 62 };
    private readonly NumericUpDown _ecNu = new() { Minimum = 0.30m, Maximum = 1.00m, DecimalPlaces = 2, Increment = 0.05m, Value = 0.50m, Width = 62 };
    private readonly NumericUpDown _ecDriftLim = new() { Minimum = 0.003m, Maximum = 0.015m, DecimalPlaces = 4, Increment = 0.0025m, Value = 0.0050m, Width = 76 };

    private readonly ComboBox _modTier = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly ComboBox _resultFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly Label _profileBanner = new()
    {
        Dock = DockStyle.Top, Height = 50, BackColor = Color.FromArgb(240, 245, 251),
        ForeColor = Color.FromArgb(15, 60, 110), Padding = new Padding(10, 6, 10, 6),
        Font = new Font("Segoe UI", 9.0f, FontStyle.Regular)
    };
    private readonly Label _status = new()
    {
        Dock = DockStyle.Bottom, Height = 44, TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(8, 2, 8, 2), BackColor = Color.FromArgb(248, 250, 252)
    };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly DataGridView _resultsGrid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
    };
    private readonly PropertyGrid _globalPropGrid = new() { Dock = DockStyle.Fill, HelpVisible = true, ToolbarVisible = true };
    private readonly PropertyGrid _memberPropGrid = new() { Dock = DockStyle.Fill, HelpVisible = true, ToolbarVisible = true };
    private readonly DataGridView _storiesGrid = new()
    {
        Dock = DockStyle.Fill, AllowUserToAddRows = true, AllowUserToDeleteRows = true,
        RowHeadersVisible = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
    };

    // ETABS 24 Read-Only Case Mapping Controls
    private readonly ComboBox _cmbModal = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ComboBox _cmbStatEqX = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ComboBox _cmbStatEqY = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ComboBox _cmbDynEqX = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ComboBox _cmbDynEqY = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ComboBox _cmbWindX = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ComboBox _cmbWindY = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ComboBox _cmbGravity = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly TextBox _extractLog = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
        WordWrap = false, Font = new Font("Consolas", 9.0f), BackColor = Color.FromArgb(24, 30, 38),
        ForeColor = Color.FromArgb(215, 224, 234)
    };

    private readonly EditableTallGlobalModel _globalModel = new();
    private readonly EditableTallMemberModel _memberModel = new();
    private readonly DataTable _storiesTable = CreateStoriesSchema();
    private TallBuildingAuditReport? _lastReport;
    private (string File, eUnits Units, bool Locked, string CaseMap)? _liveSnapshot;
    private DataTable? _lastTable;

    internal TallBuildingStudioForm(cSapModel? model, TallCodeJurisdiction initialJurisdiction = TallCodeJurisdiction.Indian_IS16700)
    {
        _model = model;
        Text = "Tall Concrete Building Design Automation Studio (IS 16700 / ACI 318 / Eurocode)";
        Size = new Size(1340, 820);
        MinimumSize = new Size(1020, 640);
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(10);

        // Configure selectors
        _jurisdiction.Items.AddRange([
            "Indian — IS 16700:2023 / IS 1893 / IS 13920 / IS 456",
            "US — ACI 318-19 / ASCE 7-22 / TBI",
            "Eurocode — EN 1992-1-1 / EN 1998-1 (DCM)"
        ]);
        _inEdition.Items.AddRange(["Current editions pending review", "Legacy IS 1893:2016 reference"]);
        _inEdition.SelectedIndex = 0;
        _inZone.Items.AddRange(["II", "III", "IV", "V"]);
        _inZone.SelectedIndex = 1;
        _inSystem.Items.AddRange(["RC Structural Wall / Dual", "RC Moment Frame"]);
        _inSystem.SelectedIndex = 0;

        _modTier.Items.AddRange(["ULS", "SLS", "Upper Bound", "Lower Bound"]);
        _modTier.SelectedIndex = 0;

        _resultFilter.Items.AddRange(["All checks", "Failures & Reviews only", "Global & Stability", "Storey Drift / Torsion / P-Delta", "RC Members / SCWB / Shortening"]);
        _resultFilter.SelectedIndex = 0;
        _resultFilter.SelectedIndexChanged += (_, _) => ApplyResultFilter();

        // Top toolbar
        var topBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 6) };
        topBar.Controls.Add(new Label { Text = "Code Jurisdiction:", AutoSize = true, Margin = new Padding(2, 7, 4, 2), Font = new Font("Segoe UI", 9f, FontStyle.Bold) });
        topBar.Controls.Add(_jurisdiction);
        topBar.Controls.Add(_codeParamsPanel);
        topBar.SetFlowBreak(_codeParamsPanel, true);

        var btnRun = MakeButton("▶ Run All Checks", Color.FromArgb(15, 76, 129), Color.White);
        var btnExtract = MakeButton("Read from ETABS 24", Color.FromArgb(24, 98, 62), Color.White);
        btnExtract.Enabled = _model != null;
        var btnModifiers = MakeButton("Stiffness Modifiers…", Color.White, Color.FromArgb(24, 58, 93));
        var btnIsStability = MakeButton("IS stability / overturning / sliding…", Color.White, Color.FromArgb(24, 58, 93));
        btnModifiers.Enabled = true;
        var btnExportSchedule = MakeButton("Export Schedule / Add to Report…", Color.White, Color.FromArgb(24, 58, 93));
        var btnExportAudit = MakeButton("Export Audit Report (HTML/DOCX/PDF)…", Color.White, Color.FromArgb(24, 58, 93));
        var btnSample = MakeButton("Load 20-Storey Tall Sample", Color.White, Color.FromArgb(24, 58, 93));

        topBar.Controls.Add(btnRun);
        topBar.Controls.Add(btnExtract);
        topBar.Controls.Add(new Label { Text = "Modifier tier:", AutoSize = true, Margin = new Padding(8, 7, 2, 2) });
        topBar.Controls.Add(_modTier);
        topBar.Controls.Add(btnModifiers);
        topBar.Controls.Add(btnIsStability);
        topBar.Controls.Add(btnExportSchedule);
        topBar.Controls.Add(btnExportAudit);
        topBar.Controls.Add(btnSample);

        // Tabs
        var tabResults = new TabPage("1. Verification Results");
        var resFilterBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        resFilterBar.Controls.Add(new Label { Text = "Filter:", AutoSize = true, Margin = new Padding(2, 6, 4, 2) });
        resFilterBar.Controls.Add(_resultFilter);
        _resultsGrid.CellFormatting += ResultsGrid_CellFormatting;
        tabResults.Controls.Add(_resultsGrid);
        tabResults.Controls.Add(resFilterBar);

        var tabGlobal = new TabPage("2. Global, Modal & Base Shears");
        _globalPropGrid.SelectedObject = _globalModel;
        tabGlobal.Controls.Add(_globalPropGrid);

        var tabStories = new TabPage("3. Per-Storey Data (Drifts, Torsion, P-Delta)");
        _storiesGrid.DataSource = _storiesTable;
        var storyBtnBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        var btnResetStories = MakeButton("Reset to 20-Storey Sample", Color.White, Color.FromArgb(24, 58, 93));
        btnResetStories.Click += (_, _) => { SeedSampleStories(); _status.Text = "Loaded 20-storey tall concrete sample dataset."; };
        storyBtnBar.Controls.Add(btnResetStories);
        storyBtnBar.Controls.Add(new Label
        {
            Text = "Edit cells directly or populate automatically from ETABS 24 via the 'ETABS 24 Mapping' tab.",
            AutoSize = true, Margin = new Padding(10, 7, 2, 2), ForeColor = Color.DimGray
        });
        tabStories.Controls.Add(_storiesGrid);
        tabStories.Controls.Add(storyBtnBar);

        var tabMembers = new TabPage("4. RC Members, SCWB & Shortening");
        _memberPropGrid.SelectedObject = _memberModel;
        tabMembers.Controls.Add(_memberPropGrid);

        var tabEtabs = BuildEtabsMappingTab();

        _tabs.TabPages.AddRange([tabResults, tabGlobal, tabStories, tabMembers, tabEtabs]);

        Controls.Add(_tabs);
        Controls.Add(_profileBanner);
        Controls.Add(topBar);
        Controls.Add(_status);

        // Events
        _jurisdiction.SelectedIndexChanged += (_, _) => { RebuildCodeParamsPanel(); UpdateProfileBanner(); RunChecks(); };
        _inEdition.SelectedIndexChanged += (_, _) => { UpdateProfileBanner(); };
        _inZone.SelectedIndexChanged += (_, _) => { UpdateProfileBanner(); };
        _inSystem.SelectedIndexChanged += (_, _) => { UpdateProfileBanner(); };
        _usCd.ValueChanged += (_, _) => UpdateProfileBanner();
        _usIe.ValueChanged += (_, _) => UpdateProfileBanner();
        _usDriftLim.ValueChanged += (_, _) => UpdateProfileBanner();
        _ecQ.ValueChanged += (_, _) => UpdateProfileBanner();
        _ecNu.ValueChanged += (_, _) => UpdateProfileBanner();
        _ecDriftLim.ValueChanged += (_, _) => UpdateProfileBanner();

        btnRun.Click += (_, _) => { if (_model is not null) ExtractFromEtabs(tabResults); else { RunChecks(); _tabs.SelectedTab = tabResults; } };
        btnSample.Enabled = _model is null;
        btnResetStories.Enabled = _model is null;
        _storiesGrid.ReadOnly = _model is not null;
        _globalPropGrid.PropertyValueChanged += (_, _) => { if (_model is not null) ResetLiveEvidence(); else InvalidateAudit(); };
        _memberPropGrid.PropertyValueChanged += (_, _) => InvalidateAudit();
        _storiesTable.RowChanged += (_, _) => InvalidateAudit();
        _storiesTable.RowDeleted += (_, _) => InvalidateAudit();
        foreach (var box in CaseBoxes()) box.SelectedIndexChanged += (_, _) => { if (_model is not null && _liveSnapshot is not null) ResetLiveEvidence(); };
        btnSample.Click += (_, _) => { SeedSampleData(); RunChecks(); _tabs.SelectedTab = tabResults; };
        btnExtract.Click += (_, _) => ExtractFromEtabs(tabResults);
        btnModifiers.Click += (_, _) => OpenJurisdictionModifiers();
        btnIsStability.Click += (_, _) => {using var review=new IsTallStabilityForm();review.ShowDialog(this);};
        btnExportSchedule.Click += (_, _) => ExportSchedule();
        btnExportAudit.Click += (_, _) => ExportAuditReport();

        if (_model is null) SeedSampleData(); else ResetLiveEvidence();
        _jurisdiction.SelectedIndex = initialJurisdiction switch
        {
            TallCodeJurisdiction.US_ACI318_ASCE7 => 1,
            TallCodeJurisdiction.Eurocode_EC2_EC8 => 2,
            _ => 0
        };
        RebuildCodeParamsPanel();
        UpdateProfileBanner();
        UiTheme.Apply(this);
        if (_model != null) TryPopulateEtabsCaseDropdowns();
        RunChecks();
    }

    private TabPage BuildEtabsMappingTab()
    {
        var tab = new TabPage("5. ETABS 24 Read-Only Mapping") { Padding = new Padding(8) };
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 8) };

        void AddPicker(string label, ComboBox box)
        {
            top.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(6, 7, 2, 2) });
            top.Controls.Add(box);
        }

        AddPicker("Modal:", _cmbModal);
        AddPicker("Static EQX:", _cmbStatEqX);
        AddPicker("Static EQY:", _cmbStatEqY);
        AddPicker("Dynamic RSX:", _cmbDynEqX);
        top.SetFlowBreak(_cmbDynEqX, true);
        AddPicker("Dynamic RSY:", _cmbDynEqY);
        AddPicker("Wind X:", _cmbWindX);
        AddPicker("Wind Y:", _cmbWindY);
        AddPicker("Gravity P:", _cmbGravity);
        top.SetFlowBreak(_cmbGravity, true);

        var btnScan = MakeButton("Scan ETABS Cases", Color.White, Color.FromArgb(24, 58, 93));
        btnScan.Enabled = _model != null;
        btnScan.Click += (_, _) => TryPopulateEtabsCaseDropdowns();
        var btnPull = MakeButton("Extract Geometry & Analysis Results (Read-Only)", Color.FromArgb(24, 98, 62), Color.White);
        btnPull.Enabled = _model != null;
        btnPull.Click += (_, _) => ExtractFromEtabs(_tabs.TabPages[0]);

        top.Controls.Add(btnScan);
        top.Controls.Add(btnPull);
        var btnSetupAudit = MakeButton("Read setup evidence…", Color.White, Color.FromArgb(24,58,93));
        btnSetupAudit.Enabled = _model != null;
        btnSetupAudit.Click += (_,_) => { if(_model is null)return; try {
            string Selected(ComboBox c)=>c.SelectedIndex>0?c.Text:"";
            var data=TallSetupNativeAudit.Read(_model,Selected(_cmbModal),[(Selected(_cmbDynEqX),"X"),(Selected(_cmbDynEqY),"Y")]);
            using var dialog = new Form { Text="Tall-building setup evidence (read-only, review only)",Size=new Size(1200,720),StartPosition=FormStartPosition.CenterParent };
            dialog.Controls.Add(new DataGridView {Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells,DataSource=data});
            UiTheme.Apply(dialog); dialog.ShowDialog(this);
        } catch(Exception e){MessageBox.Show(this,e.Message,"Setup NOT CHECKED",MessageBoxButtons.OK,MessageBoxIcon.Warning);} };
        top.Controls.Add(btnSetupAudit);
        var btnIssuedReview = MakeButton("Issued IS 1893:2025 evidence…", Color.White, Color.FromArgb(24,58,93));
        btnIssuedReview.Click += (_,_) => {using var form = new Issued2025ReviewForm(); form.ShowDialog(this);};
        top.Controls.Add(btnIssuedReview);
        top.Controls.Add(new Label
        {
            Text = _model == null
                ? "Offline mode — attach to ETABS 24 to extract live model data."
                : "Read-only extraction: never unlocks or modifies the ETABS model.",
            AutoSize = true, Margin = new Padding(10, 7, 2, 2), ForeColor = Color.MidnightBlue
        });

        tab.Controls.Add(_extractLog);
        tab.Controls.Add(top);
        return tab;
    }

    private static Button MakeButton(string text, Color back, Color fore)
    {
        var b = new Button
        {
            Text = text, AutoSize = true, UseMnemonic = false, FlatStyle = FlatStyle.Flat,
            BackColor = back, ForeColor = fore, Padding = new Padding(6, 2, 6, 2), Margin = new Padding(4, 3, 4, 3)
        };
        b.FlatAppearance.BorderColor = Color.LightSteelBlue;
        return b;
    }

    private void RebuildCodeParamsPanel()
    {
        _codeParamsPanel.SuspendLayout();
        _codeParamsPanel.Controls.Clear();
        var flow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        void Add(string label, Control c)
        {
            flow.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(8, 6, 2, 2) });
            flow.Controls.Add(c);
        }
        switch (_jurisdiction.SelectedIndex)
        {
            case 0:
                Add("Basis:", _inEdition);
                Add("Legacy zone:", _inZone);
                Add("System:", _inSystem);
                break;
            case 1:
                Add("Cd:", _usCd);
                Add("Ie:", _usIe);
                Add("Drift lim:", _usDriftLim);
                break;
            default:
                Add("q:", _ecQ);
                Add("nu:", _ecNu);
                Add("Damage lim:", _ecDriftLim);
                break;
        }
        _codeParamsPanel.Controls.Add(flow);
        _codeParamsPanel.ResumeLayout(true);
    }

    private TallCodeProfile ActiveProfile() => _jurisdiction.SelectedIndex switch
    {
        1 => TallCodeProfile.UsAciAsceStandards((double)_usCd.Value, (double)_usIe.Value, (double)_usDriftLim.Value),
        2 => TallCodeProfile.EurocodeStandards((double)_ecQ.Value, (double)_ecNu.Value, (double)_ecDriftLim.Value),
        _ => TallCodeProfile.IndianStandards(
            _inZone.Text.Length > 0 ? _inZone.Text : "III",
            _inSystem.SelectedIndex == 1 ? TallStructuralSystem.RcMomentFrame : TallStructuralSystem.RcStructuralWallOrDual,
            _inEdition.SelectedIndex == 1 ? IndianTallEditionBasis.Legacy2016Reference : IndianTallEditionBasis.CurrentDocumentsPending)
    };

    private void UpdateProfileBanner()
    {
        InvalidateAudit();
        var p = ActiveProfile();
        _profileBanner.Text = $"NUMERICAL SCREEN ONLY • ACTIVE JURISDICTION: {p.DisplayName}  |  Governing Codes: {p.GoverningStandards}\r\n" +
            $"Modifiers: ULS='{p.UlsModifierBasis}', SLS='{p.SlsModifierBasis}', Bounds='{p.UpperBoundModifierBasis}' / '{p.LowerBoundModifierBasis}'  •  SCWB ≥ {p.StrongColumnWeakBeamMinRatio:F2}";
    }

    private void OpenJurisdictionModifiers()
    {
        if (_model == null && _modTier.SelectedIndex is 2 or 3)
        {
            using var bounds = new TallBoundStudyForm(ActiveProfile().Jurisdiction);
            LegacyDialogPresentation.Show(bounds,Handle,LegacyDialogPresentation.IsDark(this));
            return;
        }
        if (_model == null)
        {
            MessageBox.Show(this, "Connect to an ETABS 24 model first to inspect or assign stiffness modifiers.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var p = ActiveProfile();
        string basis = _modTier.SelectedIndex switch
        {
            1 => p.SlsModifierBasis,
            2 => p.UpperBoundModifierBasis,
            3 => p.LowerBoundModifierBasis,
            _ => p.UlsModifierBasis
        };
        using var form = new SetupReviewForm(_model, 2, basis);
        form.ShowDialog(this);
    }

    private ComboBox[] CaseBoxes() => [_cmbModal,_cmbStatEqX,_cmbStatEqY,_cmbDynEqX,_cmbDynEqY,_cmbWindX,_cmbWindY,_cmbGravity];
    private string CaseMap() => string.Join("\u001f", CaseBoxes().Select(x=>x.Text));
    private bool LiveSnapshotCurrent()
    {
        if(_model is null) return true;
        return _liveSnapshot is { } z && z.File==_model.GetModelFilename() && z.Units==_model.GetPresentUnits()
            && z.Locked==_model.GetModelIsLocked() && z.CaseMap==CaseMap();
    }

    private void ResetLiveEvidence()
    {
        _liveSnapshot=null;
        _lastReport=null;
        _lastTable=null;
        _resultsGrid.DataSource=null;
        _storiesTable.Rows.Clear();
        foreach(var property in typeof(EditableTallGlobalModel).GetProperties().Where(p=>p.PropertyType==typeof(double)&&p.CanWrite))
            property.SetValue(_globalModel,double.NaN);
        _globalModel.BuildingTitle="Live ETABS — no verified extraction";
        _globalModel.FirstTwoModesContainTorsion=false;
        _globalPropGrid.Refresh();
        _status.Text="No live evidence. Select cases explicitly, then extract from the active model.";
    }

    private void InvalidateAudit(){_lastReport=null;_lastTable=null;_resultsGrid.DataSource=null;_status.Text="Inputs changed: recalculate screens before export. NOT CHECKED.";}
    private void RunChecks()
    {
        try
        {
            if (!LiveSnapshotCurrent()) { ResetLiveEvidence(); return; }
            InvalidateAudit();_storiesGrid.EndEdit();
            var profile = ActiveProfile();
            var global = BuildGlobalInput();
            var stories = ReadStoriesFromTable();
            var members = _model is null ? BuildMemberInput() : null;
            _lastReport = TallBuildingAutomationEngine.Evaluate(profile, global, stories, members);
            _lastTable = TallBuildingAutomationEngine.ToDataTable(_lastReport);
            SessionReportStore.RecordModuleRun("Tall-building code review", _lastTable);
            ApplyResultFilter();

            _status.Text = $"[{profile.ProfileId}]  {_lastReport.PassedCount} / {_lastReport.Checks.Count} numerical screens within limits " +
                $"({_lastReport.Checks.Count(c=>c.Status=="NOT_CHECKED")} unverified; {_lastReport.Checks.Count(c=>!c.Passed&&c.Status!="NOT_CHECKED")} adverse)  |  Base-Shear Scale X={_lastReport.BaseShearScaleX:F3}, Y={_lastReport.BaseShearScaleY:F3}  |  " +
                $"Automated calculation aid — independent engineer-of-record review required. Live member checks are not automatic.";
        }
        catch (Exception ex)
        {
            InvalidateAudit();_status.Text = "Evaluation error: " + ex.Message;
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ApplyResultFilter()
    {
        if (_lastTable == null) return;
        var view = _lastTable.DefaultView;
        view.RowFilter = _resultFilter.SelectedIndex switch
        {
            1 => "Status = 'NOT_CHECKED' OR Status LIKE '*FAIL*' OR Status LIKE '*REVIEW*' OR Status LIKE '*SOFT*' OR Status LIKE '*IRREGULAR*' OR Status LIKE '*REQUIRED*' OR Status LIKE '*SCALE_BY*'",
            2 => "Category IN ('Geometry & Slenderness', 'Modal Participation', 'Fundamental Period', 'Torsional Mode Check', 'Base Shear Scaling', 'Base Shear Minimum', 'Overturning Stability', 'Wind Serviceability', 'Wall Plan Density')",
            3 => "Category IN ('Seismic Drift', 'Wind Drift', 'Torsional Regularity', 'P-Delta Stability', 'Soft-Storey Stiffness')",
            4 => "Category IN ('RC Beam Design', 'RC Column Ductility', 'RC Column Design', 'RC Column Confinement', 'Strong-Col / Weak-Beam', 'RC Shear Wall', 'Axial Shortening')",
            _ => ""
        };
        _resultsGrid.DataSource = view;
    }

    private void ResultsGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || _resultsGrid.Columns[e.ColumnIndex].Name != "Status") return;
        string status = Convert.ToString(e.Value, CultureInfo.InvariantCulture) ?? "";
        if (status.Contains("FAIL", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("SOFT_STOREY", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("EXTREME", StringComparison.OrdinalIgnoreCase))
        {
            e.CellStyle!.BackColor = Color.FromArgb(253, 226, 226);
            e.CellStyle.ForeColor = Color.FromArgb(155, 28, 28);
            e.CellStyle.Font = new Font(_resultsGrid.Font, FontStyle.Bold);
        }
        else if (status.Contains("REVIEW", StringComparison.OrdinalIgnoreCase) ||
                 status.Contains("IRREGULAR", StringComparison.OrdinalIgnoreCase) ||
                 status.Contains("SCALE_BY", StringComparison.OrdinalIgnoreCase) ||
                 status.Contains("REQUIRED", StringComparison.OrdinalIgnoreCase) ||
                 status.Contains("AMPLIFY", StringComparison.OrdinalIgnoreCase))
        {
            e.CellStyle!.BackColor = Color.FromArgb(255, 244, 214);
            e.CellStyle.ForeColor = Color.FromArgb(138, 83, 0);
            e.CellStyle.Font = new Font(_resultsGrid.Font, FontStyle.Bold);
        }
        else if (status.Contains("PASS", StringComparison.OrdinalIgnoreCase) ||
                 status.Equals("REGULAR", StringComparison.OrdinalIgnoreCase) ||
                 status.Equals("NOT_REQUIRED", StringComparison.OrdinalIgnoreCase) ||
                 status.Equals("NO_SCALING_NEEDED", StringComparison.OrdinalIgnoreCase))
        {
            e.CellStyle!.BackColor = Color.FromArgb(224, 245, 232);
            e.CellStyle.ForeColor = Color.FromArgb(20, 108, 67);
            e.CellStyle.Font = new Font(_resultsGrid.Font, FontStyle.Bold);
        }
    }

    private void ExportSchedule()
    {
        if (!LiveSnapshotCurrent()) { ResetLiveEvidence(); return; }
        if (_lastTable == null) { MessageBox.Show(this, "Run checks first.", Text); return; }
        ScheduleExport.Save(this, _lastTable);
    }

    private void ExportAuditReport()
    {
        if (!LiveSnapshotCurrent()) { ResetLiveEvidence(); return; }
        if (_lastReport == null) { MessageBox.Show(this, "Run checks first.", Text); return; }
        using var dialog = new SaveFileDialog
        {
            Title = "Export Tall Building Design Audit Report",
            Filter = "HTML Audit Report (*.html)|*.html|Word Document (*.docx)|*.docx|PDF via Desktop Word (*.pdf)|*.pdf",
            AddExtension = true,
            FileName = $"TallBuildingAudit-{_lastReport.Profile.ProfileId}-{DateTime.Now:yyyyMMdd-HHmm}"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            string ext = dialog.FilterIndex switch { 2 => ".docx", 3 => ".pdf", _ => ".html" };
            if (!Path.GetExtension(dialog.FileName).Equals(ext, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Use the {ext} extension for the selected format.");
            string html = TallBuildingAutomationEngine.BuildHtmlReport(_lastReport);
            if (ext == ".html")
                File.WriteAllText(dialog.FileName, html, new UTF8Encoding(false));
            else
                WordReportExporter.Save(dialog.FileName, html);
            MessageBox.Show(this, $"Audit report saved to:\r\n{dialog.FileName}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not export audit report.\r\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // -------------------------------------------------------------------------
    // Live ETABS 24 Read-Only Model & Results Extractor
    // -------------------------------------------------------------------------
    private void TryPopulateEtabsCaseDropdowns()
    {
        if (_model == null) return;
        var log = new StringBuilder();
        try
        {
            string file = _model.GetModelFilename();
            var display = _model.GetPresentUnits();
            log.AppendLine($"Connected: {Path.GetFileName(file)}  |  Units: {display}  |  Locked (Analyzed): {_model.GetModelIsLocked()}");

            int n = 0;
            string[] allCases = [];
            if (_model.LoadCases.GetNameList(ref n, ref allCases) != 0 || n < 0) allCases = [];
            var caseList = allCases?.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToArray() ?? [];

            int nc = 0;
            string[] combos = [];
            if (_model.RespCombo.GetNameList(ref nc, ref combos) != 0 || nc < 0) combos = [];
            var casesAndCombos = caseList.Concat(combos ?? []).Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToArray();

            string[] modalCases = [];
            int nm = 0;
            if (_model.LoadCases.GetNameList(ref nm, ref modalCases, eLoadCaseType.Modal) != 0 || nm <= 0)
                modalCases = caseList.Where(c => c.Contains("MOD", StringComparison.OrdinalIgnoreCase)).ToArray();

            FillCombo(_cmbModal, modalCases, "MODAL");
            FillCombo(_cmbStatEqX, caseList, "EQX", "EX", "SEISX");
            FillCombo(_cmbStatEqY, caseList, "EQY", "EY", "SEISY");
            FillCombo(_cmbDynEqX, caseList, "RSX", "SPECX", "RSAX", "EQX");
            FillCombo(_cmbDynEqY, caseList, "RSY", "SPECY", "RSAY", "EQY");
            FillCombo(_cmbWindX, caseList, "WLX", "WX", "WINDX");
            FillCombo(_cmbWindY, caseList, "WLY", "WY", "WINDY");
            FillCombo(_cmbGravity, casesAndCombos, "DEAD", "DL", "GRAV", "1.0DL", "D+L");

            log.AppendLine($"Scanned {caseList.Length} load cases and {(combos?.Length ?? 0)} combinations.");
        }
        catch (Exception ex)
        {
            log.AppendLine("Case scan warning: " + ex.Message);
        }
        _extractLog.Text = log.ToString();
    }

    private static void FillCombo(ComboBox box, string[] options, params string[] preferredTokens)
    {
        box.Items.Clear();
        box.Items.Add("(none)");
        box.Items.AddRange(options);
        box.SelectedIndex = 0; // Names alone never prove the intended analysis case.
    }

    private void ExtractFromEtabs(TabPage targetTab)
    {
        if (_model == null)
        {
            MessageBox.Show(this, "Not connected to ETABS 24.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var log = new StringBuilder();
        try
        {
            UseWaitCursor = true;
            ResetLiveEvidence();
            string file = _model.GetModelFilename();
            if(string.IsNullOrWhiteSpace(file)) throw new InvalidDataException("Open a saved model for live extraction.");
            bool wasLocked=_model.GetModelIsLocked();
            string verifiedCaseMap=CaseMap();
            var display = _model.GetPresentUnits();
            var units = GravityUnits.From(display);
            double toM = units.Metres;
            double toKN = units.Kilonewtons;
            double toKNm = units.Kilonewtons * units.Metres;

            log.AppendLine($"=== ETABS 24 Read-Only Extraction ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");
            log.AppendLine($"Model: {file}");
            log.AppendLine($"Units: {display} (toM={toM:G6}, toKN={toKN:G6}, toKNm={toKNm:G6})");

            // 1. Stories & Height & Floor Area
            var floors = GravityInventory.Floors(_model).OrderBy(f => f.ElevationM).ToArray();
            if(floors.Length==0) throw new InvalidDataException("No positively identified storeys.");
            double h0 = 0;
            if (_model.Story.GetHeight(floors[0].Name, ref h0) != 0 || !double.IsFinite(h0) || h0 <= 0)
                throw new InvalidDataException($"Cannot read base storey height for {floors[0].Name}.");
            double baseZ = floors[0].ElevationM - h0 * toM;
            double totalHeightM = floors[^1].ElevationM - baseZ;

            _globalModel.BuildingTitle = "LIVE ETABS bounded extraction — " + Path.GetFileNameWithoutExtension(file);
            _globalModel.TotalHeightM = Math.Round(totalHeightM, 3);
            double typicalArea = floors.Where(f => f.AreaM2 > 0).Select(f => f.AreaM2).DefaultIfEmpty(double.NaN).Max();
            _globalModel.FloorAreaM2 = Math.Round(typicalArea, 2);
            log.AppendLine($"Storeys: {floors.Length}, BaseZ={baseZ:F3} m, TopZ={floors[^1].ElevationM:F3} m, TotalH={totalHeightM:F3} m, MaxFloorArea={typicalArea:F2} m²");

            // 2. Plan extents from global points
            int ptCount = 0;
            string[] ptNames = [];
            double[] px = [], py = [], pz = [];
            var ptMap = new Dictionary<string, (double X, double Y, double Z)>(StringComparer.OrdinalIgnoreCase);
            if (_model.PointObj.GetAllPoints(ref ptCount, ref ptNames, ref px, ref py, ref pz, "Global") == 0 && ptCount > 1 &&
                ptNames.Length==ptCount && px.Length==ptCount && py.Length==ptCount && pz.Length==ptCount &&
                px.All(double.IsFinite) && py.All(double.IsFinite) && pz.All(double.IsFinite))
            {
                double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
                double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
                for (int i = 0; i < ptCount; i++)
                {
                    double gx = px[i] * toM, gy = py[i] * toM, gz = pz[i] * toM;
                    ptMap[ptNames[i]] = (gx, gy, gz);
                    if (gx < minX) minX = gx; if (gx > maxX) maxX = gx;
                    if (gy < minY) minY = gy; if (gy > maxY) maxY = gy;
                }
                if (maxX > minX && maxY > minY)
                {
                    _globalModel.PlanDimX_M = Math.Round(maxX - minX, 3);
                    _globalModel.PlanDimY_M = Math.Round(maxY - minY, 3);
                    log.AppendLine($"Plan Extents: Lx={_globalModel.PlanDimX_M:F2} m, Ly={_globalModel.PlanDimY_M:F2} m");
                }
            }

            // 3. Concrete Structural Wall Plan Density at lowest storey
            log.AppendLine("Wall-density compliance not checked live: bounding extents do not prove qualified wall projections.");

            // 4. Populate per-storey baseline heights & elevations
            var storyLookup = new Dictionary<string, MutableStoryRow>(StringComparer.OrdinalIgnoreCase);
            var orderedRows = new List<MutableStoryRow>();
            for (int i = 0; i < floors.Length; i++)
            {
                double hi = 0;
                double heightM = _model.Story.GetHeight(floors[i].Name, ref hi)==0 && double.IsFinite(hi) && hi>0 ? hi*toM : double.NaN;
                var row = new MutableStoryRow { StoryName = floors[i].Name, ElevationM = floors[i].ElevationM, HeightM = heightM };
                storyLookup[row.StoryName] = row;
                orderedRows.Add(row);
            }

            // 5. If model is analyzed (locked), extract modal, drifts, displacements, story forces, base reactions
            if (!wasLocked)
            {
                log.AppendLine("Model is unlocked (no analysis results available). Geometry extracted; run analysis in ETABS to pull modal/drift/force results.");
            }
            else
            {
                ExtractAnalysisTables(storyLookup, toM, toKN, display, log);
            }
            if (_model.GetPresentUnits()!=display || _model.GetModelFilename()!=file || _model.GetModelIsLocked()!=wasLocked || CaseMap()!=verifiedCaseMap)
                throw new InvalidOperationException("ETABS model or display units changed during extraction. Retry extraction.");

            // Write stories back to editable grid
            _storiesTable.Rows.Clear();
            foreach (var r in orderedRows)
            {
                _storiesTable.Rows.Add(r.StoryName, Math.Round(r.ElevationM, 3), Math.Round(r.HeightM, 3),
                    Math.Round(r.SeisDriftX, 6), Math.Round(r.SeisDriftY, 6),
                    Math.Round(r.WindDriftX, 6), Math.Round(r.WindDriftY, 6),
                    Math.Round(r.EdgeMaxX, 5), Math.Round(r.EdgeMinX, 5),
                    Math.Round(r.EdgeMaxY, 5), Math.Round(r.EdgeMinY, 5),
                    Math.Round(r.ShearX_KN, 2), Math.Round(r.ShearY_KN, 2), Math.Round(r.CumGravityP_KN, 2));
            }
            _globalPropGrid.Refresh();
            _extractLog.Text = log.ToString();
            _liveSnapshot=(file, display, wasLocked, verifiedCaseMap);
            RunChecks();
            _tabs.SelectedTab = targetTab;
        }
        catch (Exception ex)
        {
            ResetLiveEvidence();
            log.AppendLine("Extraction error: " + ex.Message);
            _extractLog.Text = log.ToString();
            MessageBox.Show(this, ex.Message, "ETABS 24 Extraction", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private void ExtractAnalysisTables(Dictionary<string, MutableStoryRow> stories, double toM, double toKN, eUnits units, StringBuilder log)
    {
        if (_model is null) return;
        int count=0;string[] names=[];int[] states=[];
        if (_model.Analyze.GetCaseStatus(ref count,ref names,ref states)!=0)
        {
            log.AppendLine("Live results NOT_CHECKED: case status unavailable.");
            return;
        }
        var finished=TallLiveEvidence.Finished(count,names,states);
        string Select(ComboBox box,eLoadCaseType expected)
        {
            string text=box.SelectedIndex>0?box.Text:"";
            int subtype=0;eLoadCaseType kind=default;
            if(!string.IsNullOrWhiteSpace(text)&&finished.Contains(text)&&_model.LoadCases.GetTypeOAPI(text,ref kind,ref subtype)==0&&kind==expected)
                return text;
            if(!string.IsNullOrWhiteSpace(text))log.AppendLine($"{text}: NOT_CHECKED, expected finished exact {expected} case.");
            return "";
        }
        string modal=Select(_cmbModal,eLoadCaseType.Modal), staticX=Select(_cmbStatEqX,eLoadCaseType.LinearStatic),
            staticY=Select(_cmbStatEqY,eLoadCaseType.LinearStatic), responseX=Select(_cmbDynEqX,eLoadCaseType.ResponseSpectrum),
            responseY=Select(_cmbDynEqY,eLoadCaseType.ResponseSpectrum), windX=Select(_cmbWindX,eLoadCaseType.LinearStatic),
            windY=Select(_cmbWindY,eLoadCaseType.LinearStatic);
        string eqX=_cmbDynEqX.SelectedIndex>0?responseX:staticX, eqY=_cmbDynEqY.SelectedIndex>0?responseY:staticY;
        try
        {
            if(modal.Length>0)
            {
                var mt=AnalysisTables.Read(_model,"Modal Participating Mass Ratios");
                if(!TallLiveEvidence.Unit(mt,"Period","s","sec")||new[]{"UX","UY","RZ","SumUX","SumUY"}.Any(k=>!TallLiveEvidence.Unit(mt,k,"","1","Unitless","Ratio")))
                    throw new InvalidDataException("Unverified modal units.");
                var modes=SeismicReviewEngine.Modes(mt,modal);
                double sumX=0,sumY=0;
                foreach(var mode in modes)
                {
                    sumX+=mode.X;sumY+=mode.Y;
                    if(Math.Abs(sumX-mode.SumX)>.001||Math.Abs(sumY-mode.SumY)>.001)
                        throw new InvalidDataException("Individual and cumulative modal mass differ.");
                }
                var (tx,ty,tr)=SeismicReviewEngine.Fundamental(modes);
                _globalModel.FundamentalTx_Sec=tx??double.NaN;
                _globalModel.FundamentalTy_Sec=ty??double.NaN;
                _globalModel.FundamentalTorsion_Sec=tr??double.NaN;
                _globalModel.FirstTwoModesContainTorsion=modes.Take(2).Any(m=>m.Axis=="RZ");
                _globalModel.TotalModalMassUX=modes[^1].SumX;
                _globalModel.TotalModalMassUY=modes[^1].SumY;
                if(modes.Length>=3)
                {
                    _globalModel.FirstThreeModesUX=modes.Take(3).Sum(m=>m.X);
                    _globalModel.FirstThreeModesUY=modes.Take(3).Sum(m=>m.Y);
                }
                log.AppendLine($"Modal {modal}: {modes.Length} consecutive modes verified.");
            }
        }
        catch(Exception e){log.AppendLine("Modal NOT_CHECKED: "+e.Message);}

        var byCase = new Dictionary<string, TallTypedResults.Snapshot>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[] {staticX,staticY,responseX,responseY,windX,windY,eqX,eqY}
            .Where(n=>n.Length>0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try { byCase.Add(name,TallTypedResults.Read(_model,name,units,msg=>log.AppendLine(msg))); }
            catch(Exception e) when(e is not TallTypedResults.SelectionRestoreException) { log.AppendLine($"{name}: typed results NOT_CHECKED: {e.Message}"); }
        }
        TallTypedResults.Snapshot For(string name)=>byCase.TryGetValue(name,out var found)?found:TallTypedResults.Snapshot.Unavailable();
        _globalModel.StaticBaseShearX_KN=For(staticX).Fx*toKN;
        _globalModel.StaticBaseShearY_KN=For(staticY).Fy*toKN;
        _globalModel.DynamicBaseShearX_KN=For(responseX).Fx*toKN;
        _globalModel.DynamicBaseShearY_KN=For(responseY).Fy*toKN;
        _globalModel.WindBaseShearX_KN=For(windX).Fx*toKN;
        _globalModel.WindBaseShearY_KN=For(windY).Fy*toKN;

        foreach(var story in stories.Values)
        {
            story.SeisDriftX=For(eqX).Drift(story.StoryName,"X");
            story.SeisDriftY=For(eqY).Drift(story.StoryName,"Y");
            story.WindDriftX=For(windX).Drift(story.StoryName,"X");
            story.WindDriftY=For(windY).Drift(story.StoryName,"Y");
        }

        if(windX.Length>0||windY.Length>0)
        {
            var roof=stories.Values.OrderByDescending(s=>s.ElevationM).First().StoryName;
            double Roof(string name,string axis)
            {
                if(name.Length==0)return double.NaN;
                try { return TallTypedResults.Roof(_model,name,roof,axis,units)*toM; }
                catch(Exception e) when(e is not TallTypedResults.SelectionRestoreException) { log.AppendLine($"{name}: wind roof NOT_CHECKED: {e.Message}"); return double.NaN; }
            }
            _globalModel.WindRoofDispX_M=Roof(windX,"X");
            _globalModel.WindRoofDispY_M=Roof(windY,"Y");
        }

        log.AppendLine("Torsional edge pairs, associated-story gravity/shear, seismic weight, overturning, soft-storey and member demands are NOT_CHECKED live. Independent reviewed load combinations and location/concurrency are required.");
    }

    // -------------------------------------------------------------------------
    // Data Binding & Sample Benchmark Seed
    // -------------------------------------------------------------------------
    private static DataTable CreateStoriesSchema()
    {
        var t = new DataTable("Storeys");
        t.Columns.Add("Story", typeof(string));
        t.Columns.Add("Elevation (m)", typeof(double));
        t.Columns.Add("Height (m)", typeof(double));
        t.Columns.Add("EQ Drift X", typeof(double));
        t.Columns.Add("EQ Drift Y", typeof(double));
        t.Columns.Add("Wind Drift X", typeof(double));
        t.Columns.Add("Wind Drift Y", typeof(double));
        t.Columns.Add("Edge Max X (m)", typeof(double));
        t.Columns.Add("Edge Min X (m)", typeof(double));
        t.Columns.Add("Edge Max Y (m)", typeof(double));
        t.Columns.Add("Edge Min Y (m)", typeof(double));
        t.Columns.Add("Shear X (kN)", typeof(double));
        t.Columns.Add("Shear Y (kN)", typeof(double));
        t.Columns.Add("Cum Gravity P (kN)", typeof(double));
        t.Columns.Add("Reviewed concurrent state evidence (offline)", typeof(string));
        t.Columns.Add("Reviewed relative edge drift evidence (offline)", typeof(string));
        return t;
    }

    private void SeedSampleData()
    {
        _globalModel.ReviewedPrincipalAxesEvidence = null;
        _globalModel.ReviewedIndianResponseReductionR = double.NaN;
        _globalModel.BuildingTitle = "20-Storey RC Dual Tall Tower (64 m Sample)";
        _globalModel.TotalHeightM = 64.0;
        _globalModel.PlanDimX_M = 32.0;
        _globalModel.PlanDimY_M = 24.0;
        _globalModel.FloorAreaM2 = 768.0;
        _globalModel.WallAreaX_M2 = 18.5;
        _globalModel.WallAreaY_M2 = 17.2;
        _globalModel.FundamentalTx_Sec = 2.05;
        _globalModel.FundamentalTy_Sec = 1.72;
        _globalModel.FundamentalTorsion_Sec = 1.38;
        _globalModel.FirstTwoModesContainTorsion = false;
        _globalModel.TotalModalMassUX = 0.945;
        _globalModel.TotalModalMassUY = 0.938;
        _globalModel.FirstThreeModesUX = 0.72;
        _globalModel.FirstThreeModesUY = 0.69;
        _globalModel.SeismicWeightW_KN = 185000.0;
        _globalModel.StaticBaseShearX_KN = 3850.0;
        _globalModel.DynamicBaseShearX_KN = 3420.0;
        _globalModel.StaticBaseShearY_KN = 4100.0;
        _globalModel.DynamicBaseShearY_KN = 3980.0;
        _globalModel.WindBaseShearX_KN = 2650.0;
        _globalModel.WindBaseShearY_KN = 3100.0;
        _globalModel.WindRoofDispX_M = 0.095;
        _globalModel.WindRoofDispY_M = 0.105;
        _globalModel.OverturningMomentSeismic_KNm = 165000.0;
        _globalModel.OverturningMomentWind_KNm = 118000.0;
        _globalModel.StabilizingMomentGravity_KNm = 2220000.0;

        _memberModel.FckOrFc_MPa = 40.0;
        _memberModel.Fy_MPa = 500.0;
        _memberModel.FyTie_MPa = 500.0;
        _memberModel.BeamId = "B-L5-12";
        _memberModel.BeamWidthMm = 350.0;
        _memberModel.BeamDepthMm = 650.0;
        _memberModel.BeamEffDepthMm = 600.0;
        _memberModel.BeamMuKNm = 320.0;
        _memberModel.BeamVuKN = 240.0;
        _memberModel.BeamAsProvMm2 = 1885.0;
        _memberModel.BeamAsvOverSv_Mm2PerMm = 1.57;
        _memberModel.ColId = "C-GF-A1";
        _memberModel.ColBMm = 800.0;
        _memberModel.ColHMm = 800.0;
        _memberModel.ColClearCoverMm = 40.0;
        _memberModel.ColPuKN = 7800.0;
        _memberModel.ColMuxKNm = 480.0;
        _memberModel.ColMuyKNm = 360.0;
        _memberModel.ColAsProvMm2 = 12800.0;
        _memberModel.ColTieAshOverS_Mm2PerMm = 6.28;
        _memberModel.ColTiePitchMm = 100.0;
        _memberModel.ColMainBarDiaMm = 25;
        _memberModel.JointSumBeamMomentCapKNm = 950.0;
        _memberModel.WallId = "SW-CORE-1";
        _memberModel.WallLwMm = 6000.0;
        _memberModel.WallTwMm = 350.0;
        _memberModel.WallHwMm = 64000.0;
        _memberModel.WallPuKN = 18500.0;
        _memberModel.WallVuKN = 2850.0;
        _memberModel.WallMuKNm = 24500.0;
        _memberModel.WallRhoV = 0.008;
        _memberModel.WallRhoH = 0.005;
        _memberModel.ShorteningStack1Mm = 24.5;
        _memberModel.ShorteningStack2Mm = 16.2;
        _memberModel.ShorteningBaySpanM = 7.5;

        SeedSampleStories();
        _globalPropGrid.Refresh();
        _memberPropGrid.Refresh();
    }

    private void SeedSampleStories()
    {
        _storiesTable.Rows.Clear();
        // Representative 5-level summary profile (Ground, L5, L10, L15, Roof at 64 m)
        (string Name, double Elev, double H, double Dx, double Dy, double Wx, double Wy, double ExMax, double ExMin, double EyMax, double EyMin, double Vx, double Vy, double P)[] rows =
        [
            ("L01-GF", 4.0, 4.0, 0.0014, 0.0012, 0.0009, 0.0010, 0.0062, 0.0054, 0.0055, 0.0049, 3850, 4100, 185000),
            ("L05",   16.0, 3.0, 0.0021, 0.0019, 0.0014, 0.0015, 0.0305, 0.0265, 0.0280, 0.0250, 3520, 3780, 148000),
            ("L10",   32.0, 3.2, 0.0024, 0.0022, 0.0017, 0.0018, 0.0680, 0.0595, 0.0620, 0.0550, 2860, 3050, 102000),
            ("L15",   48.0, 3.2, 0.0022, 0.0020, 0.0016, 0.0017, 0.1040, 0.0910, 0.0950, 0.0850, 1820, 1950,  55000),
            ("L20-RF",64.0, 3.2, 0.0018, 0.0016, 0.0013, 0.0014, 0.1340, 0.1180, 0.1220, 0.1100,  640,  700,   9200)
        ];
        foreach (var r in rows)
            _storiesTable.Rows.Add(r.Name, r.Elev, r.H, r.Dx, r.Dy, r.Wx, r.Wy, r.ExMax, r.ExMin, r.EyMax, r.EyMin, r.Vx, r.Vy, r.P);
    }

    private TallGlobalInput BuildGlobalInput() => new(
        BuildingTitle: _globalModel.BuildingTitle,
        TotalHeightM: _globalModel.TotalHeightM,
        PlanDimX_M: _globalModel.PlanDimX_M,
        PlanDimY_M: _globalModel.PlanDimY_M,
        FloorAreaM2: _globalModel.FloorAreaM2,
        WallAreaX_M2: _globalModel.WallAreaX_M2,
        WallAreaY_M2: _globalModel.WallAreaY_M2,
        FundamentalTx_Sec: _globalModel.FundamentalTx_Sec,
        FundamentalTy_Sec: _globalModel.FundamentalTy_Sec,
        FundamentalTorsion_Sec: _globalModel.FundamentalTorsion_Sec > 0 ? _globalModel.FundamentalTorsion_Sec : null,
        FirstTwoModesContainTorsion: _globalModel.FirstTwoModesContainTorsion,
        TotalModalMassUX: _globalModel.TotalModalMassUX,
        TotalModalMassUY: _globalModel.TotalModalMassUY,
        FirstThreeModesUX: _globalModel.FirstThreeModesUX,
        FirstThreeModesUY: _globalModel.FirstThreeModesUY,
        SeismicWeightW_KN: _globalModel.SeismicWeightW_KN,
        StaticBaseShearX_KN: _globalModel.StaticBaseShearX_KN,
        DynamicBaseShearX_KN: _globalModel.DynamicBaseShearX_KN,
        StaticBaseShearY_KN: _globalModel.StaticBaseShearY_KN,
        DynamicBaseShearY_KN: _globalModel.DynamicBaseShearY_KN,
        WindBaseShearX_KN: _globalModel.WindBaseShearX_KN,
        WindBaseShearY_KN: _globalModel.WindBaseShearY_KN,
        WindRoofDispX_M: _globalModel.WindRoofDispX_M,
        WindRoofDispY_M: _globalModel.WindRoofDispY_M,
        OverturningMomentSeismic_KNm: _globalModel.OverturningMomentSeismic_KNm,
        OverturningMomentWind_KNm: _globalModel.OverturningMomentWind_KNm,
        StabilizingMomentGravity_KNm: _globalModel.StabilizingMomentGravity_KNm,
        IndianZone: _inZone.Text.Length > 0 ? _inZone.Text : "III",
        StructuralSystem: _inSystem.SelectedIndex == 1 ? TallStructuralSystem.RcMomentFrame : TallStructuralSystem.RcStructuralWallOrDual,
        ReviewedIndianResponseReductionR: _model is null && double.IsFinite(_globalModel.ReviewedIndianResponseReductionR) && _globalModel.ReviewedIndianResponseReductionR>0 ? _globalModel.ReviewedIndianResponseReductionR : null,
        ReviewedPrincipalAxesEvidence: _model is null ? _globalModel.ReviewedPrincipalAxesEvidence : null);

    private List<TallStoryData> ReadStoriesFromTable()
    {
        static double D(DataRow r,int col) => TallLiveEvidence.Parse(r[col]);
        var list = new List<TallStoryData>();
        foreach (DataRow r in _storiesTable.Rows)
        {
            if (r.RowState == DataRowState.Deleted) continue;
            string name = Convert.ToString(r[0])?.Trim() ?? "";
            if (string.IsNullOrEmpty(name)) continue;
            list.Add(new TallStoryData(
                name, D(r, 1), D(r, 2), D(r, 3), D(r, 4), D(r, 5), D(r, 6),
                D(r, 7), D(r, 8), D(r, 9), D(r, 10), D(r, 11), D(r, 12), D(r, 13),
                _model is null ? Convert.ToString(r[14]) : null,
                _model is null ? Convert.ToString(r[15]) : null));
        }
        return list;
    }

    private TallMemberChecksInput BuildMemberInput() => new(
        _memberModel.FckOrFc_MPa, _memberModel.Fy_MPa, _memberModel.FyTie_MPa,
        _memberModel.BeamId, _memberModel.BeamWidthMm, _memberModel.BeamDepthMm, _memberModel.BeamEffDepthMm,
        _memberModel.BeamMuKNm, _memberModel.BeamVuKN, _memberModel.BeamAsProvMm2, _memberModel.BeamAsvOverSv_Mm2PerMm,
        _memberModel.ColId, _memberModel.ColBMm, _memberModel.ColHMm, _memberModel.ColClearCoverMm,
        _memberModel.ColPuKN, _memberModel.ColMuxKNm, _memberModel.ColMuyKNm,
        _memberModel.ColAsProvMm2, _memberModel.ColTieAshOverS_Mm2PerMm, _memberModel.ColTiePitchMm, _memberModel.ColMainBarDiaMm,
        _memberModel.JointSumBeamMomentCapKNm,
        _memberModel.WallId, _memberModel.WallLwMm, _memberModel.WallTwMm, _memberModel.WallHwMm,
        _memberModel.WallPuKN, _memberModel.WallVuKN, _memberModel.WallMuKNm,
        _memberModel.WallRhoV, _memberModel.WallRhoH,
        _memberModel.ShorteningStack1Mm, _memberModel.ShorteningStack2Mm, _memberModel.ShorteningBaySpanM);

    private sealed class MutableStoryRow
    {
        public string StoryName = "";
        public double ElevationM, HeightM;
        public double SeisDriftX=double.NaN, SeisDriftY=double.NaN, WindDriftX=double.NaN, WindDriftY=double.NaN;
        public double EdgeMaxX=double.NaN, EdgeMinX=double.NaN, EdgeMaxY=double.NaN, EdgeMinY=double.NaN, ShearX_KN=double.NaN, ShearY_KN=double.NaN, CumGravityP_KN=double.NaN;
    }

    private sealed class EditableTallGlobalModel
    {
        [Category("1. Geometry & Walls")] public string BuildingTitle { get; set; } = "";
        [Category("1. Geometry & Walls"), Description("Total building height above base (m)")] public double TotalHeightM { get; set; }
        [Category("1. Geometry & Walls"), Description("Plan width along Global X (m)")] public double PlanDimX_M { get; set; }
        [Category("1. Geometry & Walls"), Description("Plan width along Global Y (m)")] public double PlanDimY_M { get; set; }
        [Category("1. Geometry & Walls"), Description("Typical floor plan area (m²)")] public double FloorAreaM2 { get; set; }
        [Category("1. Geometry & Walls"), Description("RC structural wall projected area in X at base (m²)")] public double WallAreaX_M2 { get; set; }
        [Category("1. Geometry & Walls"), Description("RC structural wall projected area in Y at base (m²)")] public double WallAreaY_M2 { get; set; }

        [Category("2. Modal & Periods"), Description("Offline engineering evidence reference establishing reported global UX/UY as the principal plan directions. Live mapping is not yet verified.")] public string? ReviewedPrincipalAxesEvidence { get; set; }
        [Category("2. Modal & Periods")] public double FundamentalTx_Sec { get; set; }
        [Category("2. Modal & Periods")] public double FundamentalTy_Sec { get; set; }
        [Category("2. Modal & Periods"), Description("0 if not checked")] public double FundamentalTorsion_Sec { get; set; }
        [Category("2. Modal & Periods")] public bool FirstTwoModesContainTorsion { get; set; }
        [Category("2. Modal & Periods"), Description("Cumulative modal mass fraction UX (0..1)")] public double TotalModalMassUX { get; set; }
        [Category("2. Modal & Periods"), Description("Cumulative modal mass fraction UY (0..1)")] public double TotalModalMassUY { get; set; }
        [Category("2. Modal & Periods"), Description("Sum of UX in first 3 overall modes (0..1)")] public double FirstThreeModesUX { get; set; }
        [Category("2. Modal & Periods"), Description("Sum of UY in first 3 overall modes (0..1)")] public double FirstThreeModesUY { get; set; }

        [Category("3. Base Shears & Seismic Weight"),Description("Offline reviewed legacy Indian response reduction R, with signed concurrent state evidence supplied per story. No guessed live value.")] public double ReviewedIndianResponseReductionR { get; set; } = double.NaN;
        [Category("3. Base Shears & Seismic Weight")] public double SeismicWeightW_KN { get; set; }
        [Category("3. Base Shears & Seismic Weight")] public double StaticBaseShearX_KN { get; set; }
        [Category("3. Base Shears & Seismic Weight")] public double DynamicBaseShearX_KN { get; set; }
        [Category("3. Base Shears & Seismic Weight")] public double StaticBaseShearY_KN { get; set; }
        [Category("3. Base Shears & Seismic Weight")] public double DynamicBaseShearY_KN { get; set; }

        [Category("4. Wind & Overturning")] public double WindBaseShearX_KN { get; set; }
        [Category("4. Wind & Overturning")] public double WindBaseShearY_KN { get; set; }
        [Category("4. Wind & Overturning"), Description("Roof lateral wind displacement X (m)")] public double WindRoofDispX_M { get; set; }
        [Category("4. Wind & Overturning"), Description("Roof lateral wind displacement Y (m)")] public double WindRoofDispY_M { get; set; }
        [Category("4. Wind & Overturning")] public double OverturningMomentSeismic_KNm { get; set; }
        [Category("4. Wind & Overturning")] public double OverturningMomentWind_KNm { get; set; }
        [Category("4. Wind & Overturning")] public double StabilizingMomentGravity_KNm { get; set; }
    }

    private sealed class EditableTallMemberModel
    {
        [Category("1. Materials"), Description("Concrete fck (IS/EC) or f'c (ACI) in MPa")] public double FckOrFc_MPa { get; set; }
        [Category("1. Materials"), Description("Main reinforcement yield fy in MPa")] public double Fy_MPa { get; set; }
        [Category("1. Materials"), Description("Transverse tie/stirrup yield fyt in MPa")] public double FyTie_MPa { get; set; }

        [Category("2. Controlling RC Beam")] public string BeamId { get; set; } = "";
        [Category("2. Controlling RC Beam")] public double BeamWidthMm { get; set; }
        [Category("2. Controlling RC Beam")] public double BeamDepthMm { get; set; }
        [Category("2. Controlling RC Beam")] public double BeamEffDepthMm { get; set; }
        [Category("2. Controlling RC Beam")] public double BeamMuKNm { get; set; }
        [Category("2. Controlling RC Beam")] public double BeamVuKN { get; set; }
        [Category("2. Controlling RC Beam")] public double BeamAsProvMm2 { get; set; }
        [Category("2. Controlling RC Beam")] public double BeamAsvOverSv_Mm2PerMm { get; set; }

        [Category("3. Controlling RC Column & SCWB")] public string ColId { get; set; } = "";
        [Category("3. Controlling RC Column & SCWB")] public double ColBMm { get; set; }
        [Category("3. Controlling RC Column & SCWB")] public double ColHMm { get; set; }
        [Category("3. Controlling RC Column & SCWB")] public double ColClearCoverMm { get; set; }
        [Category("3. Controlling RC Column & SCWB")] public double ColPuKN { get; set; }
        [Category("3. Controlling RC Column & SCWB")] public double ColMuxKNm { get; set; }
        [Category("3. Controlling RC Column & SCWB")] public double ColMuyKNm { get; set; }
        [Category("3. Controlling RC Column & SCWB")] public double ColAsProvMm2 { get; set; }
        [Category("3. Controlling RC Column & SCWB")] public double ColTieAshOverS_Mm2PerMm { get; set; }
        [Category("3. Controlling RC Column & SCWB")] public double ColTiePitchMm { get; set; }
        [Category("3. Controlling RC Column & SCWB")] public int ColMainBarDiaMm { get; set; }
        [Category("3. Controlling RC Column & SCWB"), Description("Sum of beam design moment capacities framing into joint (kN·m)")] public double JointSumBeamMomentCapKNm { get; set; }

        [Category("4. Controlling RC Shear Wall")] public string WallId { get; set; } = "";
        [Category("4. Controlling RC Shear Wall")] public double WallLwMm { get; set; }
        [Category("4. Controlling RC Shear Wall")] public double WallTwMm { get; set; }
        [Category("4. Controlling RC Shear Wall")] public double WallHwMm { get; set; }
        [Category("4. Controlling RC Shear Wall")] public double WallPuKN { get; set; }
        [Category("4. Controlling RC Shear Wall")] public double WallVuKN { get; set; }
        [Category("4. Controlling RC Shear Wall")] public double WallMuKNm { get; set; }
        [Category("4. Controlling RC Shear Wall")] public double WallRhoV { get; set; }
        [Category("4. Controlling RC Shear Wall")] public double WallRhoH { get; set; }

        [Category("5. Differential Axial Shortening")] public double ShorteningStack1Mm { get; set; }
        [Category("5. Differential Axial Shortening")] public double ShorteningStack2Mm { get; set; }
        [Category("5. Differential Axial Shortening")] public double ShorteningBaySpanM { get; set; }
    }
}
