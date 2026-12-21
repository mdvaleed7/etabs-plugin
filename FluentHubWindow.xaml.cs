using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ETABSv1;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using Color = System.Windows.Media.Color;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;
using TextBlock = Wpf.Ui.Controls.TextBlock;

namespace CSiNET8PluginExample1;

public partial class FluentHubWindow : FluentWindow
{
    private cSapModel? _sapModel;
    private cPluginCallback? _pluginCallback;
    private bool _initializing = true;
    private string _activeCategory = "All";
    private readonly List<Button> _categoryButtons = new();
    private readonly List<(FrameworkElement Card, string Category, string SearchMeta)> _toolCards = new();

    private static readonly string[] Categories =
    [
        "All",
        "Tall Building",
        "Seismic & Wind",
        "RC Detailing",
        "Loads & Slabs",
        "Reports & Model"
    ];

    public FluentHubWindow()
    {
        FluentThemeHelper.ApplyToWindow(this, ApplicationTheme.Dark);
        InitializeComponent();
        BuildCategoryButtons();
        BuildToolCatalog();
        _initializing = false;

        Closed += (_, _) =>
        {
            try { _pluginCallback?.Finish(0); }
            catch { }
        };
    }

    public void SetSapModel(ref cSapModel sapModel, ref cPluginCallback callback, string? titleSuffix = null)
    {
        _sapModel = sapModel;
        _pluginCallback = callback;

        if (!string.IsNullOrWhiteSpace(titleSuffix))
        {
            Title = $"EtabsHelper v2.2 — {titleSuffix}";
            MainTitleBar.Title = Title;
        }

        RefreshModelTelemetry();
    }

    private void RefreshModelTelemetry()
    {
        if (_sapModel == null)
        {
            StatusBanner.Severity = InfoBarSeverity.Informational;
            StatusBanner.Title = "Offline Studio Mode";
            StatusBanner.Message = "Not attached to a live ETABS model. Parametric & offline design studios remain available.";
            KpiModelName.Text = "Offline Mode";
            KpiModelLock.Text = "No live ETABS handle";
            KpiUnits.Text = "SI (Offline)";
            KpiInventory.Text = "—";
            return;
        }

        try
        {
            string fullPath = _sapModel.GetModelFilename(true);
            string file = string.IsNullOrWhiteSpace(fullPath) ? "(Unsaved Model)" : Path.GetFileName(fullPath);
            string units = _sapModel.GetPresentUnits().ToString();
            bool locked = _sapModel.GetModelIsLocked();

            int nStories = 0;
            string[] storyNames = [];
            try { _sapModel.Story.GetNameList(ref nStories, ref storyNames); } catch { }

            int nFrames = 0;
            try { nFrames = _sapModel.FrameObj.Count(); } catch { }

            int nAreas = 0;
            try { nAreas = _sapModel.AreaObj.Count(); } catch { }

            KpiModelName.Text = file;
            KpiModelLock.Text = locked ? "LOCKED (Analysis results preserved)" : "UNLOCKED (Editable working copy)";
            KpiUnits.Text = units;
            KpiInventory.Text = $"{nStories} Stories • {nFrames:N0} Frames • {nAreas:N0} Areas";

            StatusBanner.Severity = locked ? InfoBarSeverity.Warning : InfoBarSeverity.Success;
            StatusBanner.Title = locked ? $"Connected (Locked) — {file}" : $"Connected — {file}";
            StatusBanner.Message = locked
                ? "Model is locked: read-only review & reporting studios work immediately; unlock manually in ETABS before applying model writes."
                : $"Live ETABS connection verified ({units}). Select any specialized studio card below or open the Full Tabbed Workspace.";
        }
        catch (Exception ex)
        {
            StatusBanner.Severity = InfoBarSeverity.Warning;
            StatusBanner.Title = "Connected (Partial Telemetry)";
            StatusBanner.Message = ex.Message;
        }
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
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(10, 5, 10, 5),
                Appearance = cat == "All" ? ControlAppearance.Primary : ControlAppearance.Secondary
            };
            btn.Click += (_, _) =>
            {
                _activeCategory = cat;
                foreach (var b in _categoryButtons)
                    b.Appearance = (string)b.Tag == _activeCategory ? ControlAppearance.Primary : ControlAppearance.Secondary;
                ApplyFilter();
            };
            _categoryButtons.Add(btn);
            CategoryPanel.Children.Add(btn);
        }
    }

    private void BuildToolCatalog()
    {
        ToolCardsPanel.Children.Clear();
        _toolCards.Clear();

        // Tall Building Design & Stiffness Modifiers (IS 16700, ACI 318/ASCE 7, Eurocode 2/8)
        AddTool("00A • Tall Building Suite (IS 16700:2023)", "Tall Building", Color.FromRgb(14, 116, 144),
            "Indian Standards (IS 16700:2023 / IS 1893:2016 / IS 13920:2016 / IS 456:2000): H/B, T<=8s, 65% first-3 modes, Δmax/Δmin<=1.5, SCWB>=1.4, wall density >=2%, P-Delta.",
            () => OpenWinForm(new TallBuildingStudioForm(_sapModel, TallCodeJurisdiction.Indian_IS16700)));

        AddTool("00B • Tall Building Suite (ACI 318-19 / ASCE 7-22)", "Tall Building", Color.FromRgb(22, 163, 74),
            "US Standards (ACI 318-19 Ch. 18 / ASCE 7-22 Ch. 12 / TBI): Cd*δxe/Ie drift, Type 1a/1b torsion, θmax P-Delta, SCWB>=1.2, SMF confinement & SBE.",
            () => OpenWinForm(new TallBuildingStudioForm(_sapModel, TallCodeJurisdiction.US_ACI318_ASCE7)));

        AddTool("00C • Tall Building Suite (Eurocode 2 & 8 DCM)", "Tall Building", Color.FromRgb(147, 51, 234),
            "Eurocode (EN 1992-1-1 / EN 1998-1 DCM): q*ν*dre damage drift, L/B<=4.0 regularity, θ<=0.10/0.20 P-Delta, SCWB>=1.3, normalized axial load νd.",
            () => OpenWinForm(new TallBuildingStudioForm(_sapModel, TallCodeJurisdiction.Eurocode_EC2_EC8)));

        AddTool("02A • Stiffness Modifiers — IS 16700:2023", "Tall Building", Color.FromRgb(14, 116, 144),
            "Table 5 & 6 concrete cracked modifiers (ULS, SLS, Upper/Lower Bound) for beams, columns, walls & slabs with double-cracking guard.",
            () => OpenLiveForm(sap => new SetupReviewForm(sap, 2, "Tall ULS")));

        AddTool("02B • Stiffness Modifiers — ACI 318-19", "Tall Building", Color.FromRgb(22, 163, 74),
            "ACI 318-19 Table 6.6.3.1.1 cracked/uncracked wall, beam, column & slab modifiers (ULS, SLS & TBI bounds) with object/section mode.",
            () => OpenLiveForm(sap => new SetupReviewForm(sap, 2, "ACI 318 ULS (Cracked Wall)")));

        AddTool("02C • Stiffness Modifiers — Eurocode 8", "Tall Building", Color.FromRgb(147, 51, 234),
            "EN 1998-1 Cl. 4.3.1(7) 0.50 flexural & shear stiffness modifiers plus EC2 SLS and bound presets with verification readback.",
            () => OpenLiveForm(sap => new SetupReviewForm(sap, 2, "Eurocode 8 ULS")));

        AddTool("Time-Dependent Axial Shortening", "Tall Building", Color.FromRgb(2, 132, 199),
            "fib MC2010 & IS 456 AAEM elastic + creep + shrinkage shortening, differential column-wall tilt check (<= 1/500) & camber presetting charts.",
            () => OpenWinForm(new AxialShorteningStudioForm()));

        AddTool("Construction Sequence Calendar", "Tall Building", Color.FromRgb(2, 132, 199),
            "Build a staged construction calendar of pours, finishes and occupancy directly from ETABS story elevations.",
            () => OpenLiveForm(sap => new LoadStudiesForm(sap, 18)));

        AddTool("Differential Shortening (ETABS Stages)", "Tall Building", Color.FromRgb(2, 132, 199),
            "Compare post-cast joint axial shortening across analysed sequential construction stages in ETABS.",
            () => OpenLiveForm(sap => new LoadStudiesForm(sap, 17)));

        // Seismic & Wind
        AddTool("Wind • IS 875 (Part 3):2015 Design Studio", "Seismic & Wind", Color.FromRgb(13, 148, 136),
            "Static Cl. 7.4.2, dynamic gust factor Cl. 10.2, auto Figs. 10-11 across-wind, IS 16700 accelerations, interactive charts & ETABS push.",
            () => OpenWinForm(new WindStudioForm(_sapModel)));

        AddTool("03 • Modal Case Review", "Seismic & Wind", Color.FromRgb(13, 148, 136),
            "Inspect Eigen and Ritz modal case settings, mass source coupling and mode count adequacy.",
            () => OpenLiveForm(sap => new SetupReviewForm(sap, 3)));

        AddTool("04 • Modal Participation", "Seismic & Wind", Color.FromRgb(13, 148, 136),
            "Review modal periods, UX/UY/RZ participating mass ratios and cumulative participation by case.",
            () => OpenLiveForm(sap => new SeismicReviewForm(sap, 4)));

        AddTool("05 • Fundamental Time Period", "Seismic & Wind", Color.FromRgb(13, 148, 136),
            "Compare ETABS analytical fundamental periods against empirical code estimates (IS 1893 Cl. 7.6.2).",
            () => OpenLiveForm(sap => new SeismicReviewForm(sap, 5)));

        AddTool("06 • Principal Axes Sweep", "Seismic & Wind", Color.FromRgb(13, 148, 136),
            "Sweep signed modal directional factors using CQC or SRSS to locate governing orthogonal earthquake axes.",
            () => OpenLiveForm(sap => new PrincipalAxesForm(sap)));

        AddTool("07 • Response Spectrum & Base Shear Scaling", "Seismic & Wind", Color.FromRgb(13, 148, 136),
            "Audit response spectrum definitions, dynamic-to-static base shear scale factors and minimum VB/W.",
            () => OpenLiveForm(sap => new SetupReviewForm(sap, 7)));

        AddTool("08 • Torsional Response", "Seismic & Wind", Color.FromRgb(13, 148, 136),
            "Evaluate story edge displacement ratios (Δmax/Δmin & Δmax/Δavg) across directions and steps.",
            () => OpenLiveForm(sap => new SeismicReviewForm(sap, 8)));

        AddTool("09 • Drift & Displacement", "Seismic & Wind", Color.FromRgb(13, 148, 136),
            "Review seismic story drifts, wind inter-story drift and roof lateral deflection limits.",
            () => OpenLiveForm(sap => new SeismicReviewForm(sap, 9)));

        AddTool("10 • Base Shear Share", "Seismic & Wind", Color.FromRgb(13, 148, 136),
            "Compare shear wall vs. frame column lateral shear distribution for dual-system compliance.",
            () => OpenLiveForm(sap => new SeismicReviewForm(sap, 10)));

        AddTool("11 • Wall Plan Density", "Seismic & Wind", Color.FromRgb(13, 148, 136),
            "Inspect shear wall geometry and directional wall-to-floor plan area density ratios.",
            () => OpenLiveForm(sap => new SeismicReviewForm(sap, 11)));

        AddTool("Diaphragm Eccentricity", "Seismic & Wind", Color.FromRgb(13, 148, 136),
            "Compare center of mass (CM) and center of rigidity (CR) eccentricities at each story diaphragm.",
            () => OpenLiveForm(sap => new SeismicReviewForm(sap, 0)));

        // RC Detailing & Member Releases
        AddTool("16B • IS 13920 Confinement & Wall BE", "RC Detailing", Color.FromRgb(217, 119, 6),
            "Rect/circular column confining hoops, auto <=300 mm cross-ties, Cl. 7.5 capacity shear, Cl. 10.4 wall boundary elements & section graphic.",
            () => OpenWinForm(new ConfinementWallStudioForm(_sapModel)));

        AddTool("15 • RC Beam Detailing & Plans", "RC Detailing", Color.FromRgb(217, 119, 6),
            "Extract ETABS concrete beam design demands, draft reinforcement cages, inspect sections and export beam plans.",
            () => OpenLiveForm(sap => new BeamPlanForm(sap)));

        AddTool("16 • Column & Wall Boundary Schedules", "RC Detailing", Color.FromRgb(217, 119, 6),
            "Draft rectangular/circular column cages, review axial/biaxial demands and prepare printable schedules (live or offline).",
            () => OpenWinForm(new ColumnScheduleForm(_sapModel)));

        AddTool("Member Selection & End Releases", "RC Detailing", Color.FromRgb(217, 119, 6),
            "Filter frames by story and design type, identify secondary beam ends, assign/clear releases with readback verification.",
            () => OpenLiveForm(sap => new MemberSelectionReleasesForm(sap)));

        // Loads & Slabs
        AddTool("01 • Mass Sources & Seismic Setup", "Loads & Slabs", Color.FromRgb(37, 99, 235),
            "Review mass source definitions, seismic weight multipliers and static load setup.",
            () => OpenLiveForm(sap => new SetupReviewForm(sap, 1)));

        AddTool("12 • Static Wind Story Forces", "Loads & Slabs", Color.FromRgb(37, 99, 235),
            "Enter design wind speeds by story and calculate horizontal story forces.",
            () => OpenLiveForm(sap => new LoadStudiesForm(sap, 12)));

        AddTool("13 • Load Combinations Studio", "Loads & Slabs", Color.FromRgb(37, 99, 235),
            "Review directional load combination sets, envelopes, numbered factors and scaled copies.",
            () => OpenLiveForm(sap => new LoadStudiesForm(sap, 13)));

        AddTool("Equivalent Loads & Slab Thickness", "Loads & Slabs", Color.FromRgb(37, 99, 235),
            "Read gravity cases, audit floor areas and compare equivalent story loads per square meter.",
            () => OpenLiveForm(sap => new EquivalentLoadsForm(sap)));

        AddTool("Building Config, Load Definition & Slab Screening", "Loads & Slabs", Color.FromRgb(37, 99, 235),
            "Open the integrated Load Pattern/Case/Combo generator, IS 875 JSON batch wind runner and IS 456 Slab Screening workbench.",
            () => OpenClassicWorkspace("Slab Screening"));

        // Reports & Model Tables
        AddTool("Model Tables, Worksheets & Reports (HTML/DOCX/PDF/DXF)", "Reports & Model", Color.FromRgb(124, 58, 237),
            "Preview ETABS database tables, export floor & wall loading diagrams (DXF/PDF) and compile full project session reports.",
            () => OpenClassicWorkspace("Reports"));
    }

    private void AddTool(string title, string category, Color accent, string description, Action launch)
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
            Text = category.ToUpperInvariant(),
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(accent),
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
            Appearance = TextColor.Secondary,
            TextWrapping = TextWrapping.Wrap,
            Height = 54,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var openBtn = new Button
        {
            Content = "Open Studio",
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0),
            Appearance = ControlAppearance.Secondary
        };
        openBtn.Click += (_, _) =>
        {
            try { launch(); }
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

        var card = new Card
        {
            Width = 310,
            Margin = new Thickness(0, 0, 12, 12),
            Padding = new Thickness(14),
            Content = content
        };

        ToolCardsPanel.Children.Add(card);
        _toolCards.Add((card, category, $"{category} {title} {description}"));
    }

    private void ApplyFilter()
    {
        string q = TxtSearch?.Text?.Trim() ?? string.Empty;
        foreach (var (card, cat, meta) in _toolCards)
        {
            bool catOk = _activeCategory == "All" || string.Equals(cat, _activeCategory, StringComparison.OrdinalIgnoreCase);
            bool textOk = q.Length == 0 || meta.Contains(q, StringComparison.OrdinalIgnoreCase);
            card.Visibility = catOk && textOk ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void OpenLiveForm(Func<cSapModel, System.Windows.Forms.Form> factory)
    {
        if (_sapModel == null)
            throw new InvalidOperationException("Connect EtabsHelper to a live ETABS model first to use this studio.");
        using var form = factory(_sapModel);
        form.ShowDialog();
        RefreshModelTelemetry();
    }

    private void OpenWinForm(System.Windows.Forms.Form form)
    {
        using (form)
        {
            form.ShowDialog();
        }
        RefreshModelTelemetry();
    }

    private void OpenClassicWorkspace(string? initialTab = null)
    {
        using var form = new Form1();
        if (_sapModel != null)
        {
            cSapModel model = _sapModel;
            cPluginCallback noHostCallback = null!; // FluentHubWindow owns _pluginCallback.Finish(0) on close.
            form.SetSapModel(ref model, ref noHostCallback);
        }
        if (!string.IsNullOrWhiteSpace(initialTab))
            form.SelectTabByTitle(initialTab);
        form.ShowDialog();
        RefreshModelTelemetry();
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

    private void BtnOpenClassicWorkspace_Click(object sender, RoutedEventArgs e) => OpenClassicWorkspace();
}
