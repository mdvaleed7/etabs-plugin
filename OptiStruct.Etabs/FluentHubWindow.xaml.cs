using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Button = System.Windows.Controls.Button;
using Control = System.Windows.Controls.Control;
using System.Windows.Media;
using ETABSv1;
using Color = System.Windows.Media.Color;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;

namespace CSiNET8PluginExample1;

public partial class FluentHubWindow : Window
{
    private cSapModel? _sapModel;
    private cOAPI? _ownedEtabsApp;
    private int _attachedPid;
    private string _attachedVersion = "";
    private string _lastKnownModelPath = "";
    private bool _modalOpen;
    private bool _modelReady;
    private readonly DispatcherTimer _aliveTimer;
    private PluginCompletion? _hostCompletion;
    private bool _initializing = true;
    private string _activeCategory = "Home";
    private readonly List<Button> _categoryButtons = new();
    private readonly List<(FrameworkElement Card, string Category, string SearchMeta, Button Open, bool NeedsModel)> _toolCards = new();

    internal static readonly string[] Categories =
    ["Home", "Seismic", "Loads", "Model Tools", "Detailing", "Foundations", "Advanced", "Reports"];
    public FluentHubWindow()
    {
        FluentThemeHelper.ApplyToWindow(this, ApplicationTheme.Dark);
        InitializeComponent();
        BuildCategoryButtons();
        BuildToolCatalog();
        ToolCardsPanel.SizeChanged += (_, e) => FitCardWidths(e.NewSize.Width);
        _aliveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _aliveTimer.Tick += (_, _) => PollConnectionHealth();
        SessionReportStore.SessionActive = true;
        SessionReportStore.Changed += OnSessionReportChanged;
        _initializing = false;
        RefreshModelTelemetry();
        RefreshReportAndBrandingSummary();
        Loaded += (_, _) =>
        {
            NativeWindowFit.FitInitialWindow(this);
            if (_sapModel != null) _aliveTimer.Start();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.K && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
            {
                SelectCategory(AllWorkflows);
                TxtSearch.Focus(); TxtSearch.SelectAll(); e.Handled = true;
            }
            else if (e.Key == System.Windows.Input.Key.Escape && TxtSearch.IsKeyboardFocusWithin)
            {
                TxtSearch.Clear();
                if (_activeCategory == AllWorkflows) SelectCategory("Home");
                _categoryButtons.Single(b => (string)b.Tag == _activeCategory).Focus(); e.Handled = true;
            }
        };

        Closed += (_, _) =>
        {
            _aliveTimer.Stop();
            SessionReportStore.Changed -= OnSessionReportChanged;
            ReleaseOwnedEtabsApp();
            try { _hostCompletion?.Complete(0); }
            catch { }
        };
    }

    internal void SetHostCompletion(PluginCompletion completion) => _hostCompletion = completion;

    public void SetSapModel(ref cSapModel sapModel, ref cPluginCallback callback, string? titleSuffix = null) =>
        SetSapModel(ref sapModel, ref callback, titleSuffix, pid: 0, etabsApp: null);

    internal void SetSapModel(ref cSapModel sapModel, ref cPluginCallback callback, string? titleSuffix, int pid, cOAPI? etabsApp)
    {
        ReleaseOwnedEtabsApp();
        _sapModel = sapModel;
        _ownedEtabsApp = etabsApp;
        _attachedPid = pid > 0 ? pid : EtabsInstanceDiscovery.GuessCurrentPid(sapModel);
        var callbackCopy = callback;
        if (callbackCopy != null) _hostCompletion = new PluginCompletion(code => callbackCopy.Finish(code));

        if (!string.IsNullOrWhiteSpace(titleSuffix))
            Title = $"OptiStruct EtabsHelper - {titleSuffix}";

        RefreshModelTelemetry();
        if (IsLoaded && _sapModel != null && !_aliveTimer.IsEnabled) _aliveTimer.Start();
    }

    private void ReleaseOwnedEtabsApp()
    {
        if (_ownedEtabsApp != null && Marshal.IsComObject(_ownedEtabsApp))
        {
            try { Marshal.ReleaseComObject(_ownedEtabsApp); } catch { }
        }
        _ownedEtabsApp = null;
    }

    private void OnSessionReportChanged()
    {
        if (!Dispatcher.HasShutdownStarted)
            Dispatcher.BeginInvoke(RefreshReportAndBrandingSummary);
    }

    private Button? NextSeismicTool() => _toolCards
        .Where(t => t.Category == "Seismic" && t.Open.Tag is string name && char.IsDigit(name[0]) &&
                    SessionReportStore.TryGetModuleRun(name) == null)
        .Select(t => t.Open).FirstOrDefault();

    private void RefreshNextSeismic()
    {
        var next = NextSeismicTool();
        NextSeismic.Content = next == null ? "All numbered seismic steps have captures" : $"Next seismic step   ›   {next.Tag}";
        NextSeismic.IsEnabled = _sapModel != null && next?.IsEnabled == true;
    }

    private void NextSeismic_Click(object sender, RoutedEventArgs e)
    {
        if (_modalOpen || _sapModel == null) return;
        var next = NextSeismicTool();
        if (next?.IsEnabled == true) next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private void RefreshReportAndBrandingSummary()
    {
        RefreshNextSeismic();
        SessionReportSummary.Text = SessionReportStore.SummaryText();
        var brand = ReportBranding.Load();
        TitleBlockSummary.Text = brand.HasAny
            ? $"Title block: {brand.SummaryLine()}"
            : "Title block: not configured yet — click 'Edit Title Block & Logo…' to save company logo, project and engineers.";
    }

    private void PollConnectionHealth()
    {
        if (_modalOpen || _sapModel == null) return;
        if (!EtabsInstanceDiscovery.ProbeAlive(_sapModel, out string currentPath, out string ver))
        {
            if (!_modelReady) return;
            _modelReady = false;
            KpiConnDot.Fill = new SolidColorBrush(Color.FromRgb(239, 68, 68));
            KpiModelLock.Text = "ETABS not answering";
            KpiInventory.Text = KpiUnits.Text = "Not verified";
            AnalysisSummary.Text = "Results NOT CHECKED while disconnected.";
            StatusBannerTitle.Text = "ETABS connection interrupted";
            StatusBannerMessage.Text = "Close any open ETABS dialog, or click Change model… to reconnect.";
            ApplyFilter();
            return;
        }
        if (!_modelReady || ver != _attachedVersion ||
            !string.Equals(currentPath, _lastKnownModelPath, StringComparison.OrdinalIgnoreCase))
            RefreshModelTelemetry();
    }

    private void RefreshModelTelemetry()
    {
        _modelReady = false;
        if (_sapModel == null)
        {
            _lastKnownModelPath = "";
            SessionReportStore.SelectWorkspace("");
            _attachedPid = 0;
            _attachedVersion = "";
            KpiConnDot.Fill = new SolidColorBrush(Color.FromRgb(148, 163, 184));
            StatusBannerTitle.Text = "Offline Studio Mode";
            StatusBannerMessage.Text = "Not attached to a live ETABS model. Click Change model… to connect to any running ETABS instance, or use offline studios.";
            KpiModelName.Text = "Offline Mode";
            KpiModelLock.Text = "No live ETABS handle";
            KpiUnits.Text = "SI (Offline)";
            KpiInventory.Text = "Not available"; AnalysisSummary.Text = "No connected model; analysis results NOT CHECKED.";
            Title = "OptiStruct EtabsHelper - Offline Mode";
            ApplyFilter();
            return;
        }

        try
        {
            if (!EtabsInstanceDiscovery.ProbeAlive(_sapModel, out string fullPath, out _attachedVersion))
                throw new InvalidOperationException("ETABS did not confirm its model and version. Close any open ETABS dialog or reconnect.");
            _lastKnownModelPath = fullPath;
            SessionReportStore.SelectWorkspace(SessionReportStore.ModelKey(_attachedPid, fullPath, _sapModel));
            string file = string.IsNullOrWhiteSpace(fullPath) ? "(Unsaved Model)" : Path.GetFileName(fullPath);
            string units = _sapModel.GetPresentUnits().ToString();
            bool locked = _sapModel.GetModelIsLocked();

            int? stories = null, frames = null, areas = null;
            int nStories = 0;
            string[] storyNames = [];
            try { if (_sapModel.Story.GetNameList(ref nStories, ref storyNames) == 0 && nStories >= 0 && (nStories == 0 || storyNames?.Length == nStories)) stories = nStories; } catch { }

            int nFrames = 0;
            try { nFrames = _sapModel.FrameObj.Count(); if (nFrames >= 0) frames = nFrames; } catch { }

            int nAreas = 0;
            try { nAreas = _sapModel.AreaObj.Count(); if (nAreas >= 0) areas = nAreas; } catch { }

            KpiConnDot.Fill = new SolidColorBrush(Color.FromRgb(34, 197, 94));
            string pidMeta = _attachedPid > 0 ? $"PID {_attachedPid}" : "";
            string verMeta = !string.IsNullOrWhiteSpace(_attachedVersion) ? $"ETABS {_attachedVersion}" : "";
            string metaPrefix = string.Join(" · ", new[] { verMeta, pidMeta }.Where(x => x.Length > 0));
            AnalysisSummary.Text = ReadAnalysisSummary(_sapModel, locked);
            KpiModelName.Text = file;
            KpiModelName.ToolTip = string.IsNullOrWhiteSpace(fullPath) ? file : fullPath;
            KpiModelLock.Text = (metaPrefix.Length > 0 ? metaPrefix + " · " : "") + (locked ? "Locked" : "Unlocked");
            KpiUnits.Text = units;
            KpiInventory.Text = string.Format("{0} stories | {1} frames | {2} areas", stories?.ToString() ?? "?", frames?.ToString("N0") ?? "?", areas?.ToString("N0") ?? "?");
            StatusBannerTitle.Text = locked ? $"Connected (Locked) — {file}" : $"Connected — {file}";
            StatusBannerMessage.Text = locked
                ? "Locked model. Individual tools verify requested case, output and applicable review gates; no automatic unlock."
                : $"Live ETABS connection verified ({units}). Choose a workflow or click Change model… to switch instances.";
            Title = _attachedPid > 0 ? $"OptiStruct EtabsHelper - {file} (PID {_attachedPid})" : $"OptiStruct EtabsHelper - {file}";
            _modelReady = true;
        }
        catch (Exception ex)
        {
            KpiConnDot.Fill = new SolidColorBrush(Color.FromRgb(239, 68, 68));
            KpiModelName.Text = "Unknown"; KpiModelLock.Text = "Not verified"; KpiUnits.Text = "Not verified"; KpiInventory.Text = "Not verified";
            StatusBannerTitle.Text = "Connection telemetry incomplete"; AnalysisSummary.Text = "Analysis status NOT CHECKED: connection telemetry incomplete.";
            StatusBannerMessage.Text = ex.Message;
        }
        ApplyFilter();
    }

    private static string ReadAnalysisSummary(cSapModel model, bool locked)
    {
        try
        {
            int count = 0;
            string[] names = [];
            int[] status = [];
            if (model.Analyze.GetCaseStatus(ref count, ref names, ref status) != 0 || count < 0 ||
                names == null || status == null || names.Length != count || status.Length != count ||
                names.Any(string.IsNullOrWhiteSpace) || names.Distinct().Count() != count ||
                status.Any(x => x < 1 || x > 4))
                return "Analysis status NOT CHECKED: native case roster could not be verified.";
            int done = status.Count(x => x == 4);
            return $"{count} cases | {done} Finished | {status.Count(x => x == 1)} Not Run | {count - done - status.Count(x => x == 1)} other/incomplete. " +
                (locked && done > 0 ? "Locked model; candidate result availability only, check each selected case." : "Result evidence NOT CHECKED.");
        }
        catch { return "Analysis status NOT CHECKED: native case status unavailable."; }
    }

    private void BuildCategoryButtons()
    {
        CategoryPanel.Children.Clear();
        _categoryButtons.Clear();

        foreach (string cat in Categories)
        {
            var btn = new Button
            {
                Content = cat,
                Tag = cat,
                Margin = new Thickness(0, 0, 0, 6), HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
                Padding = new Thickness(10, 5, 10, 5),
            };
            btn.Click += (_, _) => SelectCategory(cat);
            btn.SetResourceReference(Control.BackgroundProperty, cat == "Home" ? "PluginAccent" : "PluginControl");
            _categoryButtons.Add(btn);
            CategoryPanel.Children.Add(btn);
        }
    }

    internal const string AllWorkflows = "All workflows"; // Ctrl+K: search every section

    internal void SelectCategory(string category)
    {
        _activeCategory = category; TxtSearch.Clear();
        foreach (var b in _categoryButtons)
            b.SetResourceReference(Control.BackgroundProperty, (string)b.Tag == category ? "PluginAccent" : "PluginControl");
        ApplyFilter();
    }

    private void BuildToolCatalog()
    {
        ToolCardsPanel.Children.Clear();
        _toolCards.Clear();

        Color seismic = Color.FromRgb(13, 148, 136), loads = Color.FromRgb(37, 99, 235);
        Color model = Color.FromRgb(100, 116, 139), detail = Color.FromRgb(217, 119, 6), foundation = Color.FromRgb(180, 83, 9), advanced = Color.FromRgb(124, 58, 237);
        void S(string title, string description, Action action, string scope = "Native review") =>
            AddTool(title, "Seismic", seismic, description, action, scope: scope);
        S("01  Mass source & loads", "Inspect source definition, seismic weight and load setup.", () => OpenLiveForm(sap => new SetupReviewForm(sap, 1)), "Setup review");
        S("Named mass sources", "Inspect, preview and write named ETABS mass sources with self-weight and pattern multipliers.", () => OpenLiveForm(sap => new NamedMassSourceForm(sap)), "Setup review");
        S("02  Stiffness modifiers", "ULS/SLS profiles and region-specific upper/lower bound studies in one studio.", () => OpenLiveForm(sap => new SetupReviewForm(sap, 2)), "Setup review");
        S("03  Modal case", "Inspect and preview Eigen or Ritz load vectors, mode counts and Eigen parameters.", () => OpenLiveForm(sap => new SetupReviewForm(sap, 3)), "Setup review");
        S("04  Modal check", "Participation, period and exact-mode evidence; classified directions require reviewed evidence.", () => OpenLiveForm(sap => new SeismicReviewForm(sap, 4)), "Results required");
        S("05  Fundamental period", "Compare observed modal periods with reviewed empirical estimates.", () => OpenLiveForm(sap => new SeismicReviewForm(sap, 5)), "Results required");
        S("06  Principal axes", "Directional modal sweep and sensitivity; not automatic compliance.", () => OpenLiveForm(sap => new PrincipalAxesForm(sap)), "Results required");
        S("07  Response spectrum", "Review case setup, function, base shear and reviewed scaling.", () => OpenLiveForm(sap => new SetupReviewForm(sap, 7)), "Setup review");
        S("08  Torsional irregularity", "Compare matched physical diaphragm edge drift evidence; unsupported result scope held.", () => OpenLiveForm(sap => new SeismicReviewForm(sap, 8)), "Results required");
        S("09  Drift & displacement", "Review selected case movements, drift and concurrent static evidence.", () => OpenLiveForm(sap => new SeismicReviewForm(sap, 9)), "Results required");
        S("10  Base shear share", "Inspect signed pier forces and directional diagnostics; not automatic dual-system capacity.", () => OpenLiveForm(sap => new SeismicReviewForm(sap, 10)), "Results required");
        S("11  Wall density", "Audit wall geometry and reviewed directional area reference.", () => OpenLiveForm(sap => new SeismicReviewForm(sap, 11)));
        S("Diaphragm CM / CR", "Compare actual signed centre offsets and verified physical diaphragm geometry.", () => OpenLiveForm(sap => new SeismicReviewForm(sap, 0)));
        S("Automatic seismic loads", "Preview and write reviewed IS 1893 equivalent-static forces with signed eccentricity.", () => OpenLiveForm(sap => new SeismicWriteForm(sap)), "Setup review");
        S("Native seismic patterns", "Create IS 1893:2016 patterns from reviewed templates or preview period mode and value edits.", () => OpenLiveForm(sap => new NativeSeismicForm(sap)), "Setup review");
        S("Eccentricity overwrites", "Preview and write floor-wise eccentricity lengths to an exposed ETABS table.", () => OpenLiveForm(sap => new EccentricityWriteForm(sap)), "Setup review");
        AddTool("12  Wind loads", "Loads", loads, "Design studio, static storey forces or legacy JSON runner from one workflow.", OpenWindWorkflow, needsModel: false, scope: "Setup review");
        AddTool("13  Load combinations", "Loads", loads, "Review factors, directional cases, envelopes and scoped confirmation.", () => OpenLiveForm(sap => new LoadStudiesForm(sap, 13)), scope: "Setup review");
        AddTool("14  Loading diagrams", "Loads", loads, "Interactive floor grouping (typical floors, manual grouping, sheet preview), CAD underlays, direct multi-sheet PDF, DXF and printable HTML.", OpenLoadingDiagrams, scope: "Export");
        AddTool("Equivalent loads & thickness", "Loads", loads, "Inspect gravity cases, floor areas and equivalent storey loads.", () => OpenLiveForm(sap => new EquivalentLoadsForm(sap)), scope: "Results required");
        AddTool("Project setup", "Model Tools", model, "Record project data, design basis, modelling rules, floor grades and special loads in one file beside the model; no model changes.", () => OpenModelStudio(sap => new ProjectSetupForm(sap)), false, "Project data");
        AddTool("Input checklist", "Model Tools", model, "Compare the open model with its project setup: seismic and wind inputs, P-Delta, covers, stiffness factors, storeys and concrete grades. PASS, FAIL or NOT CHECKED per item; no model changes.", () => OpenLiveForm(sap => new InputChecklistForm(sap)), scope: "Review only");
        AddTool("Output checklist", "Model Tools", model, "Check the analysis results: gravity deflection, modes, terrace movement and torsion, base shear, soft storeys, drift and load per square metre. PASS, FAIL or NOT CHECKED per item; no model changes.", () => OpenLiveForm(sap => new OutputChecklistForm(sap)), scope: "Review only");
        AddTool("IS 16700 compliance", "Model Tools", model, "Tall buildings above 50 m, clause by clause: calculated from the results where possible, else answered in the project setup. No model changes.", () => OpenLiveForm(sap => new TallComplianceForm(sap)), scope: "Review only");
        AddTool("IS 13920 members", "Model Tools", model, "Member sizes, column axial stress, joints, wall and coupling beam shear against IS 13920:2016 with Amendments 1 and 2. No model changes.", () => OpenLiveForm(sap => new DuctileChecklistForm(sap)), scope: "Review only");
        AddTool("ASCE 7 / ACI 318 high-rise", "Model Tools", model, "Concrete high-rise buildings against ASCE/SEI 7-22 and ACI 318M-25: system height, base shear, drift, torsion, stability, member sizes, wall and joint shear. No model changes.", () => OpenLiveForm(sap => new UsTallForm(sap)), scope: "Review only");
        AddTool("Eurocode 8 high-rise", "Model Tools", model, "Concrete high-rise buildings against EN 1998-1:2004: behaviour factor, base shear, drift, second-order effects, member sizes, axial load, wall shear and joints. No model changes.", () => OpenLiveForm(sap => new EuroTallForm(sap)), scope: "Review only");
        AddTool("IS 800 steel members", "Model Tools", model, "Welded and hot-rolled I-section columns and rafters, prismatic or tapered, against IS 800:2026: section class, shear, bending, buckling, sway and rafter deflection. No model changes.", () => OpenLiveForm(sap => new SteelMemberForm(sap)), scope: "Review only");
        AddTool("Mesh Designer / QA (Read-only)", "Model Tools", model, "Preview manual rectangles or read local floor/wall meshes and native elements; no apply.", () => OpenModelStudio(sap => new MeshDesignerStudioForm(sap)), false, "Preview");
        AddTool("Member selection & releases", "Model Tools", model, "Filter exact members and review releases before any confirmed action.", () => OpenLiveForm(sap => new MemberSelectionReleasesForm(sap)), scope: "Setup review");
        AddTool("Model evidence review", "Model Tools", model, "Review mass overlap, effective modifiers, modal ratios and advisory base-shear scaling.", () => OpenModelStudio(sap => new ModelEvidenceReviewForm(sap)), false, "Review only");
        AddTool("Model tables", "Model Tools", model, "Inspect available database tables with current model context.", () => OpenClassicWorkspace("Model Tables"));
        AddTool("15  RC beam detailing", "Detailing", detail, "Read demands and prepare review drawings and schedules.", () => OpenLiveForm(sap => new BeamPlanForm(sap)), scope: "Drafting aid");
        AddTool("16  Columns & wall boundaries", "Detailing", detail, "Draft cage geometry and review member forces.", () => OpenModelStudio(sap => new ColumnScheduleForm(sap)), false, "Drafting aid");
        AddTool("Confinement & wall boundary", "Detailing", detail, "Review confinement and boundary geometry with project inputs.", () => OpenModelStudio(sap => new ConfinementWallStudioForm(sap)), false, "Review only");
        AddTool("ACI 318 / Eurocode 8 detailing", "Detailing", detail, "Check beams, columns, walls, joints and coupling beams against ACI 318M-25 chapter 18 or EN 1998-1 DCM and DCH: bending with axial force, hoops, confinement, shear, laps, boundary elements. No model changes.", () => OpenModelStudio(sap => new CodeDetailingForm(sap)), false, "Review only");
        AddTool("Plan & joint detailing", "Detailing", detail, "View beam, column and wall plans and joint elevations; export schematic drawings.", () => OpenLiveForm(sap => new DetailPlanForm(sap)), scope: "Drafting aid");
        AddTool("Grouped column & wall cages", "Detailing", detail, "Share, split or regroup common column and wall confinement cages with JSON save/open and action import.", () => OpenModelStudio(sap => new GroupedConfinementForm(sap)), false, "Drafting aid");
        AddTool("Grouped full wall assemblies", "Detailing", detail, "Inspect multi-pier full wall assemblies, boundary zones and web reinforcement.", () => OpenModelStudio(sap => new WallAssemblyGroupForm(sap)), false, "Drafting aid");
        AddTool("Slab detailing & strips", "Detailing", detail, "Review slab mats/openings, cantilever slabs, flat-slab punching and native ETABS strips.", OpenSlabDetailingWorkflow, false, "Review only");
        AddTool("Bar bending schedule", "Detailing", detail, "Calculate reviewed bar lengths, quantities and mass.", () => OpenWinForm(new BarScheduleForm()), false, "Drafting aid");
        AddTool("Foundation demands & SAFE handoff", "Foundations", foundation, "Extract live ETABS support reactions, screen isolated footings (IS 456 / ACI 318), and export SAFE 22 / Foundation Designer JSON/CSV handoff packages.", () => OpenModelStudio(sap => new FoundationHandoffForm(sap)), false, "Review & handoff");
        AddTool("Tall-building code review", "Advanced", advanced, "Select Indian, US or Eurocode basis inside the studio; results remain scope-limited.", () => OpenModelStudio(sap => new TallBuildingStudioForm(sap)), false, "Review only");
        AddTool("IS 16700 stability & backstay", "Advanced", advanced, "Review IS 16700 overall stability, overturning/sliding and backstay upper/lower-bound transfer plans.", OpenIsTallWorkflow, false, "Review only");
        AddTool("Construction sequence", "Advanced", advanced, "Build and inspect pours, finishes and occupancy calendar.", () => OpenLiveForm(sap => new LoadStudiesForm(sap, 18)));
        AddTool("Staged setup writes (native NOT CHECKED)", "Advanced", advanced, "Existing reviewed staged setup creation; native assignments not qualified.", () => OpenLiveForm(sap => new StagedConstructionForm(sap)), scope: "Setup review");
        AddTool("Staged case and material plan", "Advanced", advanced, "Review groups, concrete ageing/creep/shrinkage and staged loads; paired export only.", () => OpenLiveForm(sap => new StagedConstructionPlanForm(sap)));
        AddTool("Differential shortening", "Advanced", advanced, "Compare reviewed analysed stages.", () => OpenLiveForm(sap => new LoadStudiesForm(sap, 17)), scope: "Results required");
        AddTool("Time-dependent axial shortening", "Advanced", advanced, "Read column and pier stacks from ETABS and review shortening inputs.", () => OpenWinForm(new AxialShorteningStudioForm(_sapModel)), false, "Review only");
        AddTool("Slab screening", "Advanced", advanced, "Review preliminary sizing, inputs and separately guarded assignments.", () => OpenClassicWorkspace("Slab Screening"), false, "Review only");
        AddTool("Building configuration", "Advanced", advanced, "Review legacy setup inputs; not automatic current-code design.", () => OpenClassicWorkspace("Building Configuration"), false, "Review only");
        AddTool("Load definition (legacy)", "Advanced", advanced, "Review legacy configuration, patterns and assignments with existing guards.", () => OpenClassicWorkspace("Load Definition"), scope: "Setup review");
        AddTool("Reports", "Reports", advanced, "Combined Word (.docx without Word), PDF and HTML report composer with Title Block, Summary/Detailed modes and live preview.", OpenReportComposer, false, "Export");
        AddTool("Review worksheets", "Reports", advanced, "Inspect independent comparison worksheets before exporting.", () => OpenClassicWorkspace("Review and drafting"), false, "Review only");
    }

    private void OpenWindWorkflow()
    {
        using var picker = new System.Windows.Forms.Form { Text = "Wind loads", Width = 420, Height = 225, StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen };
        var list = new System.Windows.Forms.FlowLayoutPanel { Dock = System.Windows.Forms.DockStyle.Fill, FlowDirection = System.Windows.Forms.FlowDirection.TopDown, Padding = new System.Windows.Forms.Padding(12) };
        Action? selected = null;
        void Choice(string label, Action route, bool live = false)
        {
            var button = new System.Windows.Forms.Button { Text = label, Width = 360, Height = 34, Enabled = !live || _sapModel != null };
            button.Click += (_, _) => { selected = route; picker.DialogResult = System.Windows.Forms.DialogResult.OK; };
            list.Controls.Add(button);
        }
        Choice("Wind design studio", () => OpenModelStudio(sap => new WindStudioForm(sap)));
        Choice("ASCE 7-22 or EN 1991-1-4 wind loads", () => OpenLiveForm(sap => new CodeWindForm(sap)), true);
        Choice("Static storey forces", () => OpenLiveForm(sap => new LoadStudiesForm(sap, 12)), true);
        Choice("Legacy JSON batch runner", () => OpenClassicWorkspace("Wind Automation"), true);
        picker.Controls.Add(list);
        if (LegacyDialogPresentation.Show(picker, new System.Windows.Interop.WindowInteropHelper(this).Handle, ThemeToggle.IsChecked == true) == System.Windows.Forms.DialogResult.OK) selected?.Invoke();
    }

    private void OpenSlabDetailingWorkflow()
    {
        using var picker = new System.Windows.Forms.Form { Text = "Slab detailing & strips", Width = 440, Height = 230, StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen };
        var list = new System.Windows.Forms.FlowLayoutPanel { Dock = System.Windows.Forms.DockStyle.Fill, FlowDirection = System.Windows.Forms.FlowDirection.TopDown, Padding = new System.Windows.Forms.Padding(12) };
        Action? selected = null;
        void Choice(string label, Action route, bool live = false)
        {
            var button = new System.Windows.Forms.Button { Text = label, Width = 384, Height = 34, Enabled = !live || _sapModel != null };
            button.Click += (_, _) => { selected = route; picker.DialogResult = System.Windows.Forms.DialogResult.OK; };
            list.Controls.Add(button);
        }
        Choice("Slab mat & openings review", () => OpenWinForm(new SlabMatReviewForm()));
        Choice("Cantilever slab review", () => OpenWinForm(new SlabCantileverForm()));
        Choice("Flat slab strips & punching review", () => OpenWinForm(new SlabFlatStripForm()));
        Choice("Native ETABS slab strip reader (live ETABS)", () => OpenLiveForm(sap => new SlabNativeStripForm(sap)), true);
        picker.Controls.Add(list);
        if (LegacyDialogPresentation.Show(picker, new System.Windows.Interop.WindowInteropHelper(this).Handle, ThemeToggle.IsChecked == true) == System.Windows.Forms.DialogResult.OK) selected?.Invoke();
    }

    private void OpenIsTallWorkflow()
    {
        using var picker = new System.Windows.Forms.Form { Text = "IS 16700 stability & backstay", Width = 440, Height = 160, StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen };
        var list = new System.Windows.Forms.FlowLayoutPanel { Dock = System.Windows.Forms.DockStyle.Fill, FlowDirection = System.Windows.Forms.FlowDirection.TopDown, Padding = new System.Windows.Forms.Padding(12) };
        Action? selected = null;
        void Choice(string label, Action route)
        {
            var button = new System.Windows.Forms.Button { Text = label, Width = 384, Height = 34 };
            button.Click += (_, _) => { selected = route; picker.DialogResult = System.Windows.Forms.DialogResult.OK; };
            list.Controls.Add(button);
        }
        Choice("IS 16700 overall stability, overturning & sliding", () => OpenWinForm(new IsTallStabilityForm()));
        Choice("IS 16700 backstay upper/lower-bound transfer plan", () => OpenWinForm(new IsBackstayBoundPlanForm()));
        picker.Controls.Add(list);
        if (LegacyDialogPresentation.Show(picker, new System.Windows.Interop.WindowInteropHelper(this).Handle, ThemeToggle.IsChecked == true) == System.Windows.Forms.DialogResult.OK) selected?.Invoke();
    }

    private void OpenLoadingDiagrams() => OpenLiveForm(sap => new LoadingDiagramStudioForm(sap));

    private void OpenReportComposer() => OpenModelStudio(sap => new ReportComposerForm(sap, KpiModelName.Text));

    private bool PickModel(IntPtr owner, bool reopening, out EtabsInstanceDiscovery.AttachedEtabsConnection? next)
    {
        next = null;
        using var picker = new ModelSwitcherDialog(_attachedPid, EtabsInstanceDiscovery.IsHostedInsideEtabsProcess());
        if (LegacyDialogPresentation.Show(picker, owner, ThemeToggle.IsChecked == true) != System.Windows.Forms.DialogResult.OK)
            return false;
        if (!picker.SwitchToOffline && picker.SelectedTarget == null) return false;
        if (reopening)
        {
            string destination = picker.SwitchToOffline ? "return to the offline hub" :
                $"reopen this tool on {picker.SelectedTarget!.DisplayModel} (PID {picker.SelectedTarget.Pid})";
            var answer = MessageBox.Show($"Switch the hub and {destination}? Unsaved entries in this tool will close. " +
                "Report captures stay with their original model. No ETABS file will be closed.",
                "Switch model", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return false;
        }
        if (!picker.SwitchToOffline) next = EtabsInstanceDiscovery.AttachToSelection(picker.SelectedTarget!);
        return true;
    }

    private void UseConnection(EtabsInstanceDiscovery.AttachedEtabsConnection? next)
    {
        ReleaseOwnedEtabsApp();
        _ownedEtabsApp = next?.App;
        _sapModel = next?.Model;
        _attachedPid = next?.Pid ?? 0;
        _attachedVersion = next?.VersionText ?? "";
        _aliveTimer.IsEnabled = next != null;
        RefreshModelTelemetry();
    }

    private void SwitchModel()
    {
        _modalOpen = true;
        try
        {
            if (PickModel(new System.Windows.Interop.WindowInteropHelper(this).Handle, false, out var next))
                UseConnection(next);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not switch ETABS model:\r\n{ex.Message}", "Change model", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { _modalOpen = false; }
    }

    private void AddTool(string title, string category, Color accent, string description, Action launch, bool needsModel = true, string scope = "Native review")
    {
        var borderStrip = new Border
        {
            Height = 3,
            Background = new SolidColorBrush(accent),
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(0, 0, 0, 8)
        };

        var catBadge = new TextBlock
        {
            Text = scope.ToUpperInvariant(),
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,

            Margin = new Thickness(0, 0, 0, 4)
        };

        var titleBlock = new TextBlock
        {
            Text = title,
            FontWeight = FontWeights.SemiBold,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6)
        };

        var descBlock = new TextBlock
        {
            Text = description,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 54,

        };

        var openBtn = new Button
        {
            Tag = title,
            Content = "Open",
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0),
        };
        openBtn.Click += (_, _) =>
        {
            try
            {
                if (_sapModel != null)
                {
                    string previous = _lastKnownModelPath;
                    PollConnectionHealth();
                    if (!_modelReady || !string.Equals(previous, _lastKnownModelPath, StringComparison.OrdinalIgnoreCase))
                        return;
                }
                launch();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };

        var content = new StackPanel();
        content.Children.Add(borderStrip);
        content.Children.Add(catBadge);
        content.Children.Add(titleBlock);
        content.Children.Add(descBlock);
        content.Children.Add(openBtn);

        var card = new Border
        {
            Width = 280,
            Margin = new Thickness(0, 0, 12, 12),
            Padding = new Thickness(14),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Child = content
        };

        card.SetResourceReference(Border.BackgroundProperty, "PluginSurface");
        card.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        descBlock.SetResourceReference(TextBlock.ForegroundProperty, "PluginMuted");
        ToolCardsPanel.Children.Add(card);
        _toolCards.Add((card, category, $"{category} {title} {description} {scope}", openBtn, needsModel));
    }

    private void ApplyFilter()
    {
        string q = TxtSearch?.Text?.Trim() ?? string.Empty;
        bool home = _activeCategory == "Home";
        int shown = 0;
        foreach (var (card, cat, meta, open, needsModel) in _toolCards)
        {
            bool catOk = _activeCategory == AllWorkflows || !home && string.Equals(cat, _activeCategory, StringComparison.OrdinalIgnoreCase);
            bool textOk = q.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .All(term => meta.Contains(term, StringComparison.OrdinalIgnoreCase));
            card.Visibility = catOk && textOk ? Visibility.Visible : Visibility.Collapsed;
            if (catOk && textOk) shown++;
            open.IsEnabled = _sapModel == null ? !needsModel : _modelReady;
            open.Content = open.IsEnabled ? "Open" : "Connect model";
            System.Windows.Controls.ToolTipService.SetShowOnDisabled(open, true);
            open.ToolTip = open.IsEnabled ? "Open workflow; result validity is checked in the studio" : "Connect to an ETABS model first";
        }
        RefreshNextSeismic();
        SearchLabel.Text = _activeCategory == AllWorkflows ? "Search all workflows" : "Search this section";
        SectionTitle.Text = home ? "Model dashboard" : _activeCategory;
        HomeDashboard.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
        SearchPanel.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        ToolCardsPanel.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        SectionSummary.Text = home ? "Review current model status; select a category on the left." : $"{shown} workflow{(shown == 1 ? "" : "s")} | Open a tool to review its evidence and scope.";
        EmptyState.Visibility = !home && shown == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void FitCardWidths(double available)
    {
        if (!double.IsFinite(available) || available < 240) return;
        int cols = Math.Max(1, (int)(available / 246));
        double width = Math.Floor(available / cols) - 12;
        foreach (var (card, _, _, _, _) in _toolCards)
            if (Math.Abs(card.Width - width) >= 1) card.Width = width;
    }
    private void OpenLiveForm(Func<cSapModel, System.Windows.Forms.Form> factory)
    {
        if (_sapModel == null)
            throw new InvalidOperationException("Connect EtabsHelper to a live ETABS model first to use this studio.");
        OpenModelStudio(model => factory(model!));
    }

    // The hub displays one modal studio at a time. Rebuild that studio on a confirmed switch.
    private void OpenModelStudio(Func<cSapModel?, System.Windows.Forms.Form> factory)
    {
        _modalOpen = true;
        try
        {
            while (true)
            {
                EtabsInstanceDiscovery.AttachedEtabsConnection? next = null;
                bool requested = false;
                using (var form = factory(_sapModel))
                {
                    form.Controls.OfType<ToolModelPickerBar>().FirstOrDefault()?.UseHubPid(_attachedPid);
                    AddModelSwitch(form, () =>
                    {
                        try
                        {
                            if (!PickModel(form.Handle, true, out next)) return;
                            requested = true;
                            form.DialogResult = System.Windows.Forms.DialogResult.Retry;
                        }
                        catch (Exception e)
                        {
                            System.Windows.Forms.MessageBox.Show(form, e.Message, "Change model",
                                System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning);
                        }
                    });
                    var result = LegacyDialogPresentation.Show(form, new System.Windows.Interop.WindowInteropHelper(this).Handle, ThemeToggle.IsChecked == true);
                    if (!requested || result != System.Windows.Forms.DialogResult.Retry)
                    {
                        if (next?.App != null && Marshal.IsComObject(next.App)) Marshal.ReleaseComObject(next.App);
                        break;
                    }
                }
                UseConnection(next);
                if (_sapModel == null) break;
            }
        }
        finally
        {
            _modalOpen = false;
            RefreshModelTelemetry();
            RefreshReportAndBrandingSummary();
        }
    }

    internal static void AddModelSwitch(System.Windows.Forms.Form form, Action change)
    {
        var button = new System.Windows.Forms.Button { Text = "Switch hub model and reopen…", AutoSize = true, Name = "ReopenOnModel" };
        button.Click += (_, _) => change();
        UiTheme.StyleSecondaryButton(button);
        var picker = form.Controls.OfType<ToolModelPickerBar>().FirstOrDefault();
        if (picker?.Controls.OfType<System.Windows.Forms.FlowLayoutPanel>().FirstOrDefault() is { } row)
            row.Controls.Add(button);
        else
        {
            var bar = new System.Windows.Forms.FlowLayoutPanel { AutoSize = true, Dock = System.Windows.Forms.DockStyle.Top };
            bar.Controls.Add(button);
            form.Controls.Add(bar);
            bar.SendToBack();
        }
    }

    private void OpenWinForm(System.Windows.Forms.Form form)
    {
        _modalOpen = true;
        try
        {
            using (form)
            {
                LegacyDialogPresentation.Show(form, new System.Windows.Interop.WindowInteropHelper(this).Handle, ThemeToggle.IsChecked == true);
            }
        }
        finally { _modalOpen = false; }
        RefreshModelTelemetry();
        RefreshReportAndBrandingSummary();
    }

    private void OpenClassicWorkspace(string? initialTab = null)
    {
        _modalOpen = true;
        try
        {
            using var form = new Form1();
            if (_sapModel != null)
            {
                cSapModel model = _sapModel;
                cPluginCallback noHostCallback = null!; // FluentHubWindow owns the one host completion on close.
                form.SetSapModel(ref model, ref noHostCallback);
            }
            if (!string.IsNullOrWhiteSpace(initialTab))
                form.SelectTabByTitle(initialTab);
            LegacyDialogPresentation.Show(form, new System.Windows.Interop.WindowInteropHelper(this).Handle, ThemeToggle.IsChecked == true);
        }
        finally { _modalOpen = false; }
        RefreshModelTelemetry();
        RefreshReportAndBrandingSummary();
    }

    private void OnThemeToggled(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var theme = ThemeToggle.IsChecked == true ? ApplicationTheme.Dark : ApplicationTheme.Light;
        FluentThemeHelper.ApplyToWindow(this, theme);
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_initializing) return;
        ApplyFilter();
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => RefreshModelTelemetry();

    private void BtnChangeModel_Click(object sender, RoutedEventArgs e) => SwitchModel();

    private void BtnTitleBlock_Click(object sender, RoutedEventArgs e)
    {
        OpenWinForm(new TitleBlockSettingsForm());
        RefreshReportAndBrandingSummary();
    }

    private void BtnOpenReports_Click(object sender, RoutedEventArgs e) => OpenReportComposer();

    private void BtnOpenClassicWorkspace_Click(object sender, RoutedEventArgs e) => OpenClassicWorkspace();
}
