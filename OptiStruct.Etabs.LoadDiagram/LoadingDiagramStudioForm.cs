using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text.Json;
using System.Windows.Forms;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Interactive Floor &amp; Wall Loading Diagram Studio with full StructDesk parity:
/// - Independent per-tool ETABS model switcher (ToolModelPickerBar)
/// - Tab 1: Floor selection (All/None/Loaded), Find typical floors, Group selected rows, One sheet per floor, load pattern filter
/// - Tab 2: Load types &amp; rooms — auto-classified slab (S1..Sn) &amp; beam/wall (W1..Wn) types with color+hatch swatches,
///          editable descriptions persisted locally, and interactive "Pick panels on preview" room-wise areas
/// - Tab 3: Sheet layout (A4–A1, Portrait/Landscape), Title Block, and architectural/DXF underlays
/// - Right pane: Live hatched vector preview with click-to-pick room tagging, on-canvas legend, DXF, native PDF and printable HTML export.
/// </summary>
internal sealed class LoadingDiagramStudioForm : Form
{
    private cSapModel? _model;
    private ToolModelPickerBar _modelBar = null!;
    private FloorLoadDiagramExporter.DiagramBundle? _bundle;
    private List<FloorLoadDiagramExporter.FloorPlanRow> _floors = [];
    private FloorLoadDiagramExporter.LoadLegendConfig? _legend;
    private readonly List<FloorLoadDiagramExporter.RoomAreaOverride> _roomAreas = [];
    private Dictionary<string, string> _savedDescriptions = LoadSavedDescriptions();
    private string[] _allPatterns = [];
    private bool _loading, _patternsChanged, _dragged;
    private float _zoom = 1;
    private PointF _pan, _panAtStart, _planCenter;
    private Point? _dragStart;
    private RectangleF _planBounds;
    private readonly List<(PointF A, PointF B, string Key)> _hitBeams = [];
    private string? _highlightKey;
    private int _roomCounter;
    private FloorLoadDiagramExporter.RoomAreaOverride? _lastPickedRoom;

    private readonly Dictionary<double, PlanUnderlay> _planUnderlays = [];
    private readonly Dictionary<double, CadPreviewUnderlay> _cadPreviewUnderlays = [];
    private CadUnderlay.Registration? _reviewedCad;

    private readonly DataGridView _gridFloors = new()
    {
        Dock = DockStyle.Top,
        Height = 235,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = true,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };

    private readonly CheckedListBox _patterns = new()
    {
        Dock = DockStyle.Fill,
        CheckOnClick = true,
        IntegralHeight = false
    };

    // Tab 2: Load Types & Room-wise Areas
    private readonly DataGridView _gridSlabTypes = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };
    private readonly DataGridView _gridBeamTypes = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };
    private readonly TextBox _txtRoomName = new() { Width = 140, Text = "Bedroom" };
    private readonly CheckBox _chkPickPanels = new()
    {
        Text = "Pick panels on preview",
        Appearance = Appearance.Button,
        AutoSize = true,
        TextAlign = ContentAlignment.MiddleCenter
    };
    private readonly CheckBox _chkSeparateRoom = new()
    {
        Text = "Separate area per click (Shift+click adds to last)",
        Checked = true,
        AutoSize = true
    };
    private readonly CheckBox _chkColorHatch = new() { Text = "Colour & hatch panels by load type", Checked = true, AutoSize = true };
    private readonly CheckBox _chkShowKey = new() { Text = "Show key (S1/R1/W1) in plan", Checked = true, AutoSize = true };
    private readonly CheckBox _chkShowValues = new() { Text = "Show load values inside panels", Checked = false, AutoSize = true };

    // Tab 3: Sheet & Underlays
    private readonly ComboBox _paper = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
    private readonly ComboBox _orientation = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly CheckBox _includeWalls = new() { Text = "Include wall elevation sheets", Checked = true, AutoSize = true };
    private readonly CheckBox _compareSets = new() { Text = "PDF comparison only: assume named set values act positive down", AutoSize = true };
    private readonly CheckBox _schedule = new() { Text = "Add load schedule to multi-floor PDFs", Checked = true, AutoSize = true };
    private readonly CheckBox _useTitleBlock = new() { Text = "Include saved Title Block & logo", Checked = true, AutoSize = true };
    private readonly Label _titleBlockSummary = new() { AutoSize = true, MaximumSize = new Size(420, 42) };
    private readonly ListBox _underlayList = new() { Dock = DockStyle.Fill, IntegralHeight = false };

    // Right preview pane
    private readonly ComboBox _previewCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360 };
    private readonly Label _previewWarning = new()
    {
        Dock = DockStyle.Top,
        AutoSize = false,
        Height = 36,
        Visible = false,
        BackColor = UiTheme.WarnBg,
        ForeColor = UiTheme.WarnFg,
        Padding = new Padding(8, 4, 8, 4),
        TextAlign = ContentAlignment.MiddleLeft
    };
    private readonly Panel _canvas = new()
    {
        Dock = DockStyle.Fill,
        BackColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle
    };
    private readonly TextBox _log = new()
    {
        Dock = DockStyle.Bottom,
        Height = 92,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Font = new Font("Consolas", 8.5f)
    };

    private readonly Button _btnReload = new() { Text = "Reload from ETABS", AutoSize = true, MinimumSize = new Size(135, 32) };
    private readonly Button _btnExportDxf = new() { Text = "Export DXF…", AutoSize = true, MinimumSize = new Size(120, 32) };
    private readonly Button _btnExportPrint = new() { Text = "Export Print / PDF Sheets…", AutoSize = true, MinimumSize = new Size(185, 32) };
    private readonly Button _btnClose = new() { Text = "Close", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(84, 32) };

    private List<(string Label, FloorLoadDiagramExporter.Sheet Sheet, string? Warning, int FloorCount)> _previewEntries = [];
    private List<(FloorLoadDiagramExporter.Panel Panel, PointF[] Poly)> _hitPolygons = [];

    private static string DescriptionsPath =>
        Path.Combine(ReportBranding.DefaultFolder, "load-diagram-descriptions.json");

    public LoadingDiagramStudioForm(cSapModel? model)
    {
        _model = model;
        Text = "14  Floor & Wall Loading Diagrams — Floor Grouping, Room Legends & Sheet Studio";
        Size = new Size(1280, 800);
        MinimumSize = new Size(960, 620);
        StartPosition = FormStartPosition.CenterParent;

        BuildLayout();
        UiTheme.Apply(this);
        UiTheme.StylePrimaryButton(_btnExportPrint);
        UiTheme.StyleSecondaryButton(_btnExportDxf);
        RefreshTitleBlockLabel();

        _btnReload.Enabled = _model != null;
        _btnExportDxf.Enabled = false;
        _btnExportPrint.Enabled = false;

        Shown += (_, _) =>
        {
            if (_model != null) ReloadFromEtabs(preserveGrouping: false);
            else AppendLog("Offline preview mode: click 'Switch ETABS model…' above to connect to a running ETABS instance.");
        };
    }

    private void BuildLayout()
    {
        _modelBar = new ToolModelPickerBar(_model, "Switch ETABS model independently of the Hub.");
        _modelBar.ModelChanged += (newModel, _, name) =>
        {
            _model = newModel;
            ClearLoadedSheets();
            _patterns.Items.Clear();
            _allPatterns = [];
            _roomAreas.Clear();
            _roomCounter = 0;
            _lastPickedRoom = null;
            ClearUnderlays();
            _btnReload.Enabled = _model != null;
            if (_model != null)
            {
                AppendLog($"Switched Loading Diagram studio to {name}.");
                ReloadFromEtabs(preserveGrouping: false);
            }
            else
            {
                AppendLog("Switched to Offline Mode.");
            }
        };

        var split = new SplitContainer
        {
            Size = new Size(1240, 650),
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            Panel1MinSize = 390,
            Panel2MinSize = 320,
            SplitterDistance = 530
        };

        var tabs = new TabControl { Dock = DockStyle.Fill };

        // --- TAB 1: FLOORS & LOADS ---
        var tabFloors = new TabPage("1  Floors & Loads") { Padding = new Padding(8) };
        var hint = new Label
        {
            Dock = DockStyle.Top,
            Height = 40,
            ForeColor = UiTheme.Muted,
            Text = "Floors with the same Sheet name are combined on one sheet. Use 'Find typical floors' for consecutive identical floors, or edit the Sheet column directly."
        };

        _gridFloors.Columns.Add(new DataGridViewCheckBoxColumn { Name = "draw", HeaderText = "Draw", FillWeight = 13 });
        _gridFloors.Columns.Add("story", "Storey");
        _gridFloors.Columns.Add("el", "EL (m)");
        _gridFloors.Columns.Add("loads", "Loaded (P / B / J)");
        _gridFloors.Columns.Add("sheet", "Sheet");
        _gridFloors.Columns["story"].FillWeight = 22;
        _gridFloors.Columns["el"].FillWeight = 16;
        _gridFloors.Columns["loads"].FillWeight = 24;
        _gridFloors.Columns["sheet"].FillWeight = 38;
        foreach (DataGridViewColumn col in _gridFloors.Columns)
            col.ReadOnly = col.Name is not ("draw" or "sheet");

        _gridFloors.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_gridFloors.IsCurrentCellDirty && _gridFloors.CurrentCell is DataGridViewCheckBoxCell)
                _gridFloors.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _gridFloors.CellValueChanged += (_, _) =>
        {
            if (_loading) return;
            SyncRowsFromGrid();
            RefreshPreviewList();
        };

        Button FBtn(string text, Action action, bool primary = false)
        {
            var b = new Button { Text = text, AutoSize = true, Margin = new Padding(0, 0, 6, 4) };
            if (primary) UiTheme.StylePrimaryButton(b);
            b.Click += (_, _) => action();
            return b;
        }

        var floorButtons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 6, 0, 6) };
        floorButtons.Controls.AddRange([
            FBtn("All", () => SetDrawAll(true)),
            FBtn("None", () => SetDrawAll(false)),
            FBtn("Floors with loads", TickFloorsWithLoads),
            FBtn("Find typical floors", FindTypicalFloors, primary: true),
            FBtn("Group selected rows…", GroupSelectedRows),
            FBtn("One sheet per floor", UngroupAllRows)
        ]);

        var patHeader = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 6, 0, 2) };
        var lblPats = new Label { Text = "Load patterns to include:", AutoSize = true, Font = new Font("Segoe UI", 9f, FontStyle.Bold), Margin = new Padding(0, 5, 10, 0) };
        patHeader.Controls.AddRange([
            lblPats,
            FBtn("All patterns", () => SetPatternsChecked(true)),
            FBtn("None", () => SetPatternsChecked(false)),
            FBtn("Apply pattern filter", () => ReloadFromEtabs(preserveGrouping: true))
        ]);

        _patterns.ItemCheck += (_, e) =>
        {
            if (_loading || _bundle == null || e.NewValue == e.CurrentValue) return;
            _patternsChanged = true;
            _btnExportDxf.Enabled = _btnExportPrint.Enabled = false;
            UpdatePreviewBannerAndCanvas();
        };
        tabFloors.Controls.Add(_patterns);
        tabFloors.Controls.Add(patHeader);
        tabFloors.Controls.Add(floorButtons);
        tabFloors.Controls.Add(_gridFloors);
        tabFloors.Controls.Add(hint);

        // --- TAB 2: LOAD TYPES & ROOM-TAG LEGENDS ---
        var tabTypes = new TabPage("2  Load types & rooms") { Padding = new Padding(8) };
        var typeSplit = new SplitContainer
        {
            Size = new Size(490, 520),
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            Panel1MinSize = 180,
            Panel2MinSize = 130,
            SplitterDistance = 300
        };

        // Top half of Tab 2: Slab Load Types + Room-Wise Picker
        _gridSlabTypes.Columns.Add("swatch", "Swatch");
        _gridSlabTypes.Columns.Add("key", "Key");
        _gridSlabTypes.Columns.Add("desc", "Room / Description");
        _gridSlabTypes.Columns.Add("loads", "Loads (kN/m²)");
        _gridSlabTypes.Columns.Add("n", "Panels");
        _gridSlabTypes.Columns["swatch"].FillWeight = 14;
        _gridSlabTypes.Columns["key"].FillWeight = 12;
        _gridSlabTypes.Columns["desc"].FillWeight = 34;
        _gridSlabTypes.Columns["loads"].FillWeight = 30;
        _gridSlabTypes.Columns["n"].FillWeight = 10;
        foreach (DataGridViewColumn col in _gridSlabTypes.Columns)
            col.ReadOnly = col.Name != "desc";
        _gridSlabTypes.CellPainting += PaintSlabSwatch;
        _gridSlabTypes.CellEndEdit += (_, e) => OnSlabDescriptionEdited(e.RowIndex);
        _gridSlabTypes.SelectionChanged += (_, _) =>
        {
            if (!_loading && _gridSlabTypes.CurrentRow != null)
            {
                _highlightKey = Convert.ToString(_gridSlabTypes.CurrentRow.Cells["key"].Value);
                _canvas.Invalidate();
            }
        };

        var roomBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 4, 0, 6) };
        var btnClearRooms = FBtn("Clear room areas", () =>
        {
            _roomAreas.Clear();
            _roomCounter = 0;
            _lastPickedRoom = null;
            RebuildLegend();
            RefreshPreviewList();
            AppendLog("Cleared all custom room-wise areas.");
        });
        _chkPickPanels.CheckedChanged += (_, _) =>
        {
            _canvas.Cursor = _chkPickPanels.Checked ? Cursors.Cross : Cursors.Default;
            if (_chkPickPanels.Checked)
                AppendLog($"Room picking active for '{_txtRoomName.Text.Trim()}': click slab panels on the right preview to tag them (click again to untag).");
        };
        roomBar.Controls.AddRange([
            new Label { Text = "Room tag:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) },
            _txtRoomName,
            _chkPickPanels,
            btnClearRooms,
            _chkSeparateRoom
        ]);

        var styleBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 4) };
        _chkColorHatch.CheckedChanged += (_, _) => RebuildLegend();
        _chkShowKey.CheckedChanged += (_, _) => RebuildLegend();
        _chkShowValues.CheckedChanged += (_, _) => RebuildLegend();
        styleBar.Controls.AddRange([_chkColorHatch, _chkShowKey, _chkShowValues]);

        var lblSlabHint = new Label
        {
            Dock = DockStyle.Top,
            Height = 32,
            ForeColor = UiTheme.Muted,
            Text = "Slab load types & custom rooms (edit Description, e.g. 'Residential rooms', 'Toilet (sunken)' — saved automatically):"
        };
        typeSplit.Panel1.Controls.Add(_gridSlabTypes);
        typeSplit.Panel1.Controls.Add(roomBar);
        typeSplit.Panel1.Controls.Add(styleBar);
        typeSplit.Panel1.Controls.Add(lblSlabHint);

        // Bottom half of Tab 2: Beam / Wall Line Load Types
        _gridBeamTypes.Columns.Add("swatch", "Line");
        _gridBeamTypes.Columns.Add("key", "Key");
        _gridBeamTypes.Columns.Add("desc", "Wall / Beam Load Description");
        _gridBeamTypes.Columns.Add("loads", "Loads (kN/m)");
        _gridBeamTypes.Columns.Add("n", "Beams");
        _gridBeamTypes.Columns["swatch"].FillWeight = 14;
        _gridBeamTypes.Columns["key"].FillWeight = 12;
        _gridBeamTypes.Columns["desc"].FillWeight = 34;
        _gridBeamTypes.Columns["loads"].FillWeight = 30;
        _gridBeamTypes.Columns["n"].FillWeight = 10;
        foreach (DataGridViewColumn col in _gridBeamTypes.Columns)
            col.ReadOnly = col.Name != "desc";
        _gridBeamTypes.CellPainting += PaintBeamSwatch;
        _gridBeamTypes.CellEndEdit += (_, e) => OnBeamDescriptionEdited(e.RowIndex);
        _gridBeamTypes.SelectionChanged += (_, _) =>
        {
            if (!_loading && _gridBeamTypes.CurrentRow != null)
            {
                _highlightKey = Convert.ToString(_gridBeamTypes.CurrentRow.Cells["key"].Value);
                _canvas.Invalidate();
            }
        };

        var lblWallHint = new Label
        {
            Dock = DockStyle.Top,
            Height = 26,
            ForeColor = UiTheme.Muted,
            Text = "Wall / parapet line loads on beams (describe e.g. '230 mm brick wall, 2.85 m high'):"
        };
        typeSplit.Panel2.Controls.Add(_gridBeamTypes);
        typeSplit.Panel2.Controls.Add(lblWallHint);
        tabTypes.Controls.Add(typeSplit);

        // --- TAB 3: SHEET & UNDERLAYS ---
        var tabSheet = new TabPage("3  Sheet & Underlays") { Padding = new Padding(10) };
        var sheetTop = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        var paperRow = new FlowLayoutPanel { AutoSize = true };
        _paper.Items.AddRange(["A4", "A3", "A2", "A1"]);
        _orientation.Items.AddRange(["Landscape", "Portrait"]);
        var brand = ReportBranding.Load();
        int paperIdx = _paper.Items.IndexOf(ReportBranding.NormalizePaper(brand.PaperSize));
        _paper.SelectedIndex = paperIdx >= 0 ? paperIdx : 0;
        _orientation.SelectedIndex = 0;
        paperRow.Controls.AddRange([
            new Label { Text = "Paper size:", AutoSize = true, Margin = new Padding(0, 6, 6, 0) }, _paper,
            new Label { Text = "Orientation:", AutoSize = true, Margin = new Padding(12, 6, 6, 0) }, _orientation
        ]);
        var tbRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 6, 0, 4) };
        var btnEditTb = new Button { Text = "Edit Title Block…", AutoSize = true };
        btnEditTb.Click += (_, _) =>
        {
            using var dlg = new TitleBlockSettingsForm();
            if (dlg.ShowDialog(this) == DialogResult.OK) RefreshTitleBlockLabel();
        };
        tbRow.Controls.AddRange([_useTitleBlock, btnEditTb]);
        sheetTop.Controls.AddRange([paperRow, _includeWalls, _schedule, _compareSets, tbRow, _titleBlockSummary]);

        var underlayButtons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 10, 0, 6) };
        underlayButtons.Controls.AddRange([
            FBtn("Add calibrated plan image/PDF…", AddPlanUnderlay),
            FBtn("Add reviewed DXF underlay…", AddReviewedCad),
            FBtn("Add visual DXF preview…", AddCadPreview),
            FBtn("Clear underlays", ClearUnderlays)
        ]);
        var lblUnder = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ForeColor = UiTheme.Muted,
            Text = "Attached underlays (floors with an underlay export on their own sheet to preserve alignment):"
        };

        tabSheet.Controls.Add(_underlayList);
        tabSheet.Controls.Add(lblUnder);
        tabSheet.Controls.Add(underlayButtons);
        tabSheet.Controls.Add(sheetTop);

        tabs.TabPages.AddRange([tabFloors, tabTypes, tabSheet]);
        split.Panel1.Controls.Add(tabs);

        // --- RIGHT PANEL: Live Hatched Preview + Activity Log ---
        var previewBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 6, 6, 4) };
        previewBar.Controls.AddRange([
            new Label { Text = "Preview sheet:", AutoSize = true, Margin = new Padding(0, 6, 6, 0), Font = new Font("Segoe UI", 9f, FontStyle.Bold) },
            _previewCombo, FBtn("Fit", FitPreview),
            new Label { Text = "Wheel to zoom • Drag to pan • Click to locate a load • Double-click to fit", AutoSize = true }
        ]);
        _previewCombo.SelectedIndexChanged += (_, _) => { FitPreview(); UpdatePreviewBannerAndCanvas(); };
        _includeWalls.CheckedChanged += (_, _) => RefreshPreviewList();

        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(_canvas, true);
        _canvas.Paint += (_, e) => PaintPreview(e.Graphics, _canvas.ClientSize);
        _canvas.Resize += (_, _) => _canvas.Invalidate();
        _canvas.MouseWheel += Canvas_MouseWheel;
        _canvas.MouseDown += (_, e) =>
        {
            _dragged = false;
            if (e.Button is not (MouseButtons.Left or MouseButtons.Middle) || !_planBounds.Contains(e.Location)) return;
            _dragStart = e.Location;
            _panAtStart = _pan;
            _canvas.Capture = true;
        };
        _canvas.MouseMove += Canvas_MouseMove;
        _canvas.MouseCaptureChanged += (_, _) =>
        {
            if (_canvas.Capture) return;
            _dragStart = null;
            _canvas.Cursor = _chkPickPanels.Checked ? Cursors.Cross : Cursors.Default;
        };
        _canvas.MouseUp += (_, _) => _canvas.Capture = false;
        _canvas.MouseDoubleClick += (_, _) => { if (!_chkPickPanels.Checked) FitPreview(); };
        _canvas.MouseClick += Canvas_MouseClick;

        split.Panel2.Controls.Add(_canvas);
        split.Panel2.Controls.Add(_previewWarning);
        split.Panel2.Controls.Add(previewBar);
        split.Panel2.Controls.Add(_log);

        // --- DOCKED BOTTOM ACTION BAR (always unclipped) ---
        var bottomBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 10),
            BackColor = Color.White
        };
        _btnReload.Click += (_, _) => ReloadFromEtabs(preserveGrouping: true);
        _btnExportDxf.Click += (_, _) => ExportDxf();
        _btnExportPrint.Click += (_, _) => ExportPrintSheets();
        bottomBar.Controls.AddRange([_btnClose, _btnExportPrint, _btnExportDxf, _btnReload]);
        CancelButton = _btnClose;

        Controls.AddRange([split, _modelBar, bottomBar]);
    }

    internal void LoadOfflineBundle(FloorLoadDiagramExporter.DiagramBundle bundle)
    {
        _patternsChanged = false;
        _bundle = bundle;
        _floors = bundle.Floors.ToList();
        RebuildLegend();
        PopulateFloorGrid();
        RefreshPreviewList();
        _btnExportDxf.Enabled = _floors.Count > 0 || bundle.Walls.Count > 0;
        _btnExportPrint.Enabled = _btnExportDxf.Enabled;
    }

    internal FloorLoadDiagramExporter.LoadLegendConfig? CurrentLegend => _legend;

    private static Dictionary<string, string> LoadSavedDescriptions()
    {
        try
        {
            if (File.Exists(DescriptionsPath))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(DescriptionsPath))
                       ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch { }
        return new Dictionary<string, string>(StringComparer.Ordinal);
    }

    private void SaveDescriptions()
    {
        try
        {
            Directory.CreateDirectory(ReportBranding.DefaultFolder);
            File.WriteAllText(DescriptionsPath, JsonSerializer.Serialize(_savedDescriptions, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private void RebuildLegend()
    {
        if (_roomAreas.Count > 0 && _bundle != null)
        {
            var panels = _floors.SelectMany(f => f.Sheet.Panels.Where(p => !p.Opening).Select(p =>
                (Ref: FloorLoadDiagramExporter.PanelRefKey(f.LevelMm, p.Name), Panel: p)))
                .ToLookup(p => p.Ref, p => p.Panel);
            int removed = 0;
            foreach (var room in _roomAreas)
                removed += room.PanelRefs.RemoveWhere(key => panels[key].Count() != 1 ||
                    FloorLoadDiagramExporter.PanelLoadSignature(panels[key].Single()) != room.LoadSignature);
            _roomAreas.RemoveAll(r => r.PanelRefs.Count == 0);
            if (removed > 0) AppendLog($"Removed {removed} room tag(s) after panel identities or loads changed. Review the legend.");
        }
        _legend = FloorLoadDiagramExporter.ClassifyLoadTypes(
            _floors,
            _savedDescriptions,
            _roomAreas,
            _chkColorHatch.Checked,
            _chkShowKey.Checked,
            _chkShowValues.Checked);
        PopulateLoadTypeGrids();
        _canvas.Invalidate();
    }

    private void PopulateLoadTypeGrids()
    {
        _loading = true;
        try
        {
            _gridSlabTypes.Rows.Clear();
            _gridBeamTypes.Rows.Clear();
            if (_legend == null) return;

            foreach (var st in _legend.SlabTypes)
            {
                int idx = _gridSlabTypes.Rows.Add("", st.Key, st.Description, st.LoadsText, st.PanelCount);
                _gridSlabTypes.Rows[idx].Tag = st;
            }
            foreach (var rm in _legend.RoomAreas)
            {
                int idx = _gridSlabTypes.Rows.Add("", rm.Key, rm.Name, rm.LoadsText, rm.PanelRefs.Count);
                _gridSlabTypes.Rows[idx].Tag = rm;
            }
            foreach (var bt in _legend.BeamTypes)
            {
                int idx = _gridBeamTypes.Rows.Add("", bt.Key, bt.Description, bt.LoadsText, bt.BeamCount);
                _gridBeamTypes.Rows[idx].Tag = bt;
            }
        }
        finally { _loading = false; }
    }

    private void OnSlabDescriptionEdited(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _gridSlabTypes.Rows.Count) return;
        string text = Convert.ToString(_gridSlabTypes.Rows[rowIndex].Cells["desc"].Value)?.Trim() ?? "";
        object? tag = _gridSlabTypes.Rows[rowIndex].Tag;
        if (tag is FloorLoadDiagramExporter.SlabLoadType st)
        {
            _savedDescriptions["S|" + st.LoadSignature] = text;
            SaveDescriptions();
            RebuildLegend();
        }
        else if (tag is FloorLoadDiagramExporter.RoomAreaOverride rm)
        {
            int idx = _roomAreas.FindIndex(x => x.Key == rm.Key);
            if (idx >= 0 && text.Length > 0)
            {
                _roomAreas[idx] = rm with { Name = text };
                if (_lastPickedRoom == rm) _lastPickedRoom = _roomAreas[idx];
                RebuildLegend();
            }
        }
    }

    private void OnBeamDescriptionEdited(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _gridBeamTypes.Rows.Count) return;
        string text = Convert.ToString(_gridBeamTypes.Rows[rowIndex].Cells["desc"].Value)?.Trim() ?? "";
        if (_gridBeamTypes.Rows[rowIndex].Tag is FloorLoadDiagramExporter.BeamLoadType bt)
        {
            _savedDescriptions["W|" + bt.LoadSignature] = text;
            SaveDescriptions();
            RebuildLegend();
        }
    }

    private static HatchStyle GdiHatch(FloorLoadDiagramExporter.HatchStyle style) => style switch
    {
        FloorLoadDiagramExporter.HatchStyle.ForwardDiag => HatchStyle.ForwardDiagonal,
        FloorLoadDiagramExporter.HatchStyle.BackwardDiag => HatchStyle.BackwardDiagonal,
        FloorLoadDiagramExporter.HatchStyle.Cross => HatchStyle.DiagonalCross,
        FloorLoadDiagramExporter.HatchStyle.Horizontal => HatchStyle.Horizontal,
        FloorLoadDiagramExporter.HatchStyle.Vertical => HatchStyle.Vertical,
        _ => HatchStyle.Percent25
    };

    private void PaintSlabSwatch(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 0) return;
        e.PaintBackground(e.CellBounds, true);
        object? tag = _gridSlabTypes.Rows[e.RowIndex].Tag;
        string? fillHex = null, strokeHex = null;
        var hatch = FloorLoadDiagramExporter.HatchStyle.ForwardDiag;
        if (tag is FloorLoadDiagramExporter.SlabLoadType st) { fillHex = st.FillHex; strokeHex = st.StrokeHex; hatch = st.Hatch; }
        else if (tag is FloorLoadDiagramExporter.RoomAreaOverride rm) { fillHex = rm.FillHex; strokeHex = rm.StrokeHex; hatch = rm.Hatch; }

        if (fillHex != null && strokeHex != null)
        {
            var rect = new Rectangle(e.CellBounds.X + 5, e.CellBounds.Y + 4, Math.Max(12, e.CellBounds.Width - 10), Math.Max(10, e.CellBounds.Height - 8));
            Color fill = ColorTranslator.FromHtml(fillHex);
            Color stroke = ColorTranslator.FromHtml(strokeHex);
            using var hb = new HatchBrush(GdiHatch(hatch), Color.FromArgb(145, stroke), fill);
            using var pen = new Pen(stroke, 1.3f);
            e.Graphics!.FillRectangle(hb, rect);
            e.Graphics.DrawRectangle(pen, rect);
        }
        e.Handled = true;
    }

    private void PaintBeamSwatch(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 0) return;
        e.PaintBackground(e.CellBounds, true);
        if (_gridBeamTypes.Rows[e.RowIndex].Tag is FloorLoadDiagramExporter.BeamLoadType bt)
        {
            using var pen = new Pen(ColorTranslator.FromHtml(bt.StrokeHex), 3.2f);
            int midY = e.CellBounds.Y + e.CellBounds.Height / 2;
            e.Graphics!.DrawLine(pen, e.CellBounds.X + 6, midY, e.CellBounds.Right - 6, midY);
        }
        e.Handled = true;
    }

    private void FitPreview()
    {
        _zoom = 1;
        _pan = PointF.Empty;
        _canvas.Invalidate();
    }

    private void Canvas_MouseWheel(object? sender, MouseEventArgs e)
    {
        if (!_planBounds.Contains(e.Location) || _dragStart.HasValue) return;
        float next = Math.Clamp(_zoom * MathF.Pow(1.2f, e.Delta / 120f), 0.25f, 64f);
        float factor = next / _zoom;
        _pan = new(_pan.X * factor + (e.X - _planCenter.X) * (1 - factor),
                   _pan.Y * factor + (e.Y - _planCenter.Y) * (1 - factor));
        _zoom = next;
        _canvas.Invalidate();
    }

    private void Canvas_MouseMove(object? sender, MouseEventArgs e)
    {
        if (_dragStart is not Point start) return;
        int dx = e.X - start.X, dy = e.Y - start.Y;
        if (!_dragged && Math.Abs(dx) + Math.Abs(dy) < 4) return;
        _dragged = true;
        _canvas.Cursor = Cursors.SizeAll;
        _pan = new(_panAtStart.X + dx, _panAtStart.Y + dy);
        _canvas.Invalidate();
    }

    private void LocateLoad(DataGridView grid, string key)
    {
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (!string.Equals(row.Cells[1].Value?.ToString(), key, StringComparison.OrdinalIgnoreCase)) continue;
            for (Control? parent = grid.Parent; parent != null; parent = parent.Parent)
                if (parent is TabPage page && page.Parent is TabControl tabs) tabs.SelectedTab = page;
            grid.ClearSelection();
            grid.CurrentCell = row.Cells[1];
            row.Selected = true;
            _highlightKey = key;
            _canvas.Invalidate();
            return;
        }
    }

    private void Canvas_MouseClick(object? sender, MouseEventArgs e)
    {
        if (_dragged || e.Button != MouseButtons.Left || !_planBounds.Contains(e.Location)) return;
        int i = _previewCombo.SelectedIndex;
        if (i < 0 || i >= _previewEntries.Count) return;
        var sheet = _previewEntries[i].Sheet;
        if (!_chkPickPanels.Checked)
        {
            foreach (var (a, b, key) in _hitBeams)
            {
                float dx = b.X - a.X, dy = b.Y - a.Y;
                float t = Math.Clamp(((e.X - a.X) * dx + (e.Y - a.Y) * dy) / Math.Max(dx * dx + dy * dy, 0.001f), 0, 1);
                float x = e.X - a.X - t * dx, y = e.Y - a.Y - t * dy;
                if (x * x + y * y > 36) continue;
                LocateLoad(_gridBeamTypes, key);
                return;
            }
        }
        if (!sheet.LevelMm.HasValue || _hitPolygons.Any(p => p.Panel.Opening && PointInPolygon(e.Location, p.Poly))) return;
        foreach (var (panel, poly) in _hitPolygons)
        {
            if (panel.Opening || !PointInPolygon(e.Location, poly)) continue;
            if (!_chkPickPanels.Checked)
            {
                var style = FloorLoadDiagramExporter.ResolvePanelStyle(_legend, sheet.LevelMm, panel);
                if (style != null) LocateLoad(_gridSlabTypes, style.Value.Key);
                return;
            }
            string pref = FloorLoadDiagramExporter.PanelRefKey(sheet.LevelMm, panel.Name);

            // Clicking an already-tagged panel removes it from its room area
            var existing = _roomAreas.FirstOrDefault(r => r.PanelRefs.Contains(pref));
            if (existing != null)
            {
                existing.PanelRefs.Remove(pref);
                if (existing.PanelRefs.Count == 0) _roomAreas.Remove(existing);
                RebuildLegend();
                RefreshPreviewList();
                AppendLog($"Removed panel {panel.Name} from room '{existing.Name}'.");
                return;
            }

            bool appendToLast = (ModifierKeys & Keys.Shift) == Keys.Shift || !_chkSeparateRoom.Checked;
            if (appendToLast && _lastPickedRoom != null && _roomAreas.Contains(_lastPickedRoom))
            {
                if (_lastPickedRoom.LoadSignature != FloorLoadDiagramExporter.PanelLoadSignature(panel))
                {
                    AppendLog("Loads differ from the previous room. Use a separate tag so both load values stay visible.");
                    return;
                }
                _lastPickedRoom.PanelRefs.Add(pref);
                RebuildLegend();
                RefreshPreviewList();
                AppendLog($"Added panel {panel.Name} to room '{_lastPickedRoom.Name}' ({_lastPickedRoom.Key}).");
                return;
            }

            _roomCounter++;
            string baseName = string.IsNullOrWhiteSpace(_txtRoomName.Text) ? "Room" : _txtRoomName.Text.Trim();
            string roomName = _chkSeparateRoom.Checked ? $"{baseName} {_roomCounter}" : baseName;
            string key = $"R{_roomCounter}";
            var pal = FloorLoadDiagramExporter.RoomPaletteAt(_roomCounter - 1);
            var created = new FloorLoadDiagramExporter.RoomAreaOverride(
                key,
                roomName,
                FloorLoadDiagramExporter.PanelLoadSignature(panel),
                FloorLoadDiagramExporter.PanelLoadsSummary(panel),
                pal.Fill,
                pal.Stroke,
                pal.Aci,
                pal.Hatch,
                [pref]);
            _roomAreas.Add(created);
            _lastPickedRoom = created;
            RebuildLegend();
            RefreshPreviewList();
            AppendLog($"Tagged panel {panel.Name} as room '{roomName}' ({key}).");
            return;
        }
    }

    private static bool PointInPolygon(PointF pt, PointF[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            if (((poly[i].Y > pt.Y) != (poly[j].Y > pt.Y)) &&
                (pt.X < (poly[j].X - poly[i].X) * (pt.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X))
                inside = !inside;
        }
        return inside;
    }

    private void RefreshTitleBlockLabel()
    {
        var b = ReportBranding.Load();
        _titleBlockSummary.Text = b.HasAny ? $"Title block: {b.SummaryLine()}" : "Title block: not configured yet (optional).";
    }

    private void AppendLog(string message) =>
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");

    private IReadOnlySet<string>? SelectedPatternSet()
    {
        if (_allPatterns.Length == 0 || _patterns.Items.Count == 0) return null;
        if (_patterns.CheckedItems.Count == 0)
            throw new InvalidOperationException("Tick at least one load pattern.");
        if (_patterns.CheckedItems.Count == _allPatterns.Length) return null;
        return _patterns.CheckedItems.Cast<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private void ClearLoadedSheets()
    {
        _btnExportDxf.Enabled = _btnExportPrint.Enabled = false;
        _patternsChanged = false;
        _bundle = null;
        _floors = [];
        _legend = null;
        PopulateFloorGrid();
        PopulateLoadTypeGrids();
        RefreshPreviewList();
    }

    private void ReloadFromEtabs(bool preserveGrouping)
    {
        if (_model == null) return;
        try
        {
            Cursor = Cursors.WaitCursor;
            if (_allPatterns.Length == 0)
            {
                int n = 0;
                string[] pats = [];
                if (_model.LoadPatterns.GetNameList(ref n, ref pats) != 0 || n < 0 || (n > 0 && pats?.Length != n))
                    throw new InvalidOperationException("Cannot verify ETABS load patterns.");
                _allPatterns = (pats ?? []).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
                _loading = true;
                try
                {
                    _patterns.Items.Clear();
                    foreach (string p in _allPatterns) _patterns.Items.Add(p, true);
                }
                finally { _loading = false; }
            }

            var priorSheetByLevel = preserveGrouping
                ? _floors.ToDictionary(f => f.LevelMm, f => (f.Include, f.SheetName))
                : new Dictionary<double, (bool Include, string SheetName)>();

            var selected = SelectedPatternSet();
            _bundle = FloorLoadDiagramExporter.ReadBundle(_model, selected);
            _patternsChanged = false;
            _floors = _bundle.Floors.Select(f =>
                priorSheetByLevel.TryGetValue(f.LevelMm, out var prev)
                    ? f with { Include = prev.Include, SheetName = prev.SheetName }
                    : f).ToList();

            RebuildLegend();
            PopulateFloorGrid();
            RefreshPreviewList();
            _btnExportDxf.Enabled = _floors.Count > 0 || _bundle.Walls.Count > 0;
            _btnExportPrint.Enabled = _btnExportDxf.Enabled;
            AppendLog($"Read {_floors.Count} floor level(s), {_bundle.Walls.Count} wall elevation(s), {_legend?.SlabTypes.Count ?? 0} slab load type(s), {_legend?.BeamTypes.Count ?? 0} beam load type(s); omitted {_bundle.Omitted} unsupported area(s).");
        }
        catch (Exception ex)
        {
            ClearLoadedSheets();
            AppendLog("Error reading ETABS model: " + ex.Message);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { Cursor = Cursors.Default; }
    }

    private void PopulateFloorGrid()
    {
        _loading = true;
        try
        {
            _gridFloors.Rows.Clear();
            foreach (var row in _floors)
            {
                int idx = _gridFloors.Rows.Add(
                    row.Include,
                    row.StoryName,
                    row.ElevationM.ToString("0.###", CultureInfo.InvariantCulture),
                    row.LoadSummary,
                    row.SheetName);
                _gridFloors.Rows[idx].Tag = row.LevelMm;
            }
        }
        finally { _loading = false; }
    }

    private void SyncRowsFromGrid()
    {
        for (int i = 0; i < _gridFloors.Rows.Count && i < _floors.Count; i++)
        {
            bool draw = Convert.ToBoolean(_gridFloors.Rows[i].Cells["draw"].Value ?? false);
            string sheet = Convert.ToString(_gridFloors.Rows[i].Cells["sheet"].Value)?.Trim() ?? "";
            if (sheet.Length == 0) sheet = _floors[i].StoryName;
            _floors[i] = _floors[i] with { Include = draw, SheetName = sheet };
        }
    }

    private void SetDrawAll(bool value)
    {
        SyncRowsFromGrid();
        _floors = _floors.Select(f => f with { Include = value }).ToList();
        PopulateFloorGrid();
        RefreshPreviewList();
    }

    private void TickFloorsWithLoads()
    {
        SyncRowsFromGrid();
        _floors = _floors.Select(f => f with { Include = f.HasLoads }).ToList();
        PopulateFloorGrid();
        RefreshPreviewList();
        AppendLog($"Selected {_floors.Count(f => f.Include)} floor(s) carrying direct loads.");
    }

    private void SetPatternsChecked(bool value)
    {
        for (int i = 0; i < _patterns.Items.Count; i++) _patterns.SetItemChecked(i, value);
    }

    internal void FindTypicalFloors()
    {
        if (_floors.Count == 0) return;
        SyncRowsFromGrid();
        _floors = FloorLoadDiagramExporter.ApplyFindTypicalFloors(_floors, out int groups);
        PopulateFloorGrid();
        RefreshPreviewList();
        AppendLog(groups == 0
            ? "No consecutive typical floors found (no adjacent floors share identical Global-axis loads & geometry)."
            : $"{groups} typical floor group(s) detected — rename any entry in the Sheet column if desired.");
    }

    private void GroupSelectedRows()
    {
        SyncRowsFromGrid();
        var selectedLevels = _gridFloors.SelectedRows.Cast<DataGridViewRow>().Select(r => (double)r.Tag!).ToHashSet();
        if (selectedLevels.Count < 2)
        {
            MessageBox.Show(this, "Select two or more floor rows first (Ctrl+Click or Shift+Click).", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var ordered = _floors.Where(f => selectedLevels.Contains(f.LevelMm)).OrderBy(f => f.LevelMm).ToList();
        string defaultName = $"TYPICAL FLOOR ({ordered[0].StoryName} TO {ordered[^1].StoryName})";
        string? name = PromptText("Group Selected Floors", $"Sheet name for the {ordered.Count} selected floors:", defaultName);
        if (string.IsNullOrWhiteSpace(name)) return;

        _floors = FloorLoadDiagramExporter.ApplyGroupSelected(_floors, selectedLevels, name, out bool differs, out string baseStory);
        PopulateFloorGrid();
        RefreshPreviewList();
        if (differs)
            AppendLog($"WARNING: Grouped floors do not all share identical loads or local axes — drawn from lowest floor ({baseStory}) with explicit mismatch notice.");
        else
            AppendLog($"Grouped {ordered.Count} identical floors onto sheet '{name.Trim()}'.");
    }

    internal void UngroupAllRows()
    {
        if (_floors.Count == 0) return;
        SyncRowsFromGrid();
        _floors = FloorLoadDiagramExporter.ApplyUngroupAll(_floors);
        PopulateFloorGrid();
        RefreshPreviewList();
        AppendLog("Reset to one sheet per floor.");
    }

    private void RefreshPreviewList()
    {
        string? prior = _previewCombo.SelectedItem as string;
        _previewEntries = [];
        var floorGroups = FloorLoadDiagramExporter.BuildFloorGroups(_floors, _legend);
        foreach (var g in floorGroups)
        {
            string label = g.Floors.Count == 1
                ? $"{g.SheetName} (EL {g.Floors[0].ElevationM:0.###} m)"
                : $"{g.SheetName} ({g.Floors.Count} storeys)";
            _previewEntries.Add((label, g.BaseFloor.Sheet, g.Warning, g.Floors.Count));
        }
        if (_includeWalls.Checked && _bundle != null)
        {
            foreach (var wall in _bundle.Walls)
                _previewEntries.Add((wall.Title, wall, null, 1));
        }

        _previewCombo.Items.Clear();
        foreach (var entry in _previewEntries) _previewCombo.Items.Add(entry.Label);
        int idx = prior != null ? _previewCombo.Items.IndexOf(prior) : -1;
        if (_previewCombo.Items.Count > 0) _previewCombo.SelectedIndex = idx >= 0 ? idx : 0;
        UpdatePreviewBannerAndCanvas();
    }

    private void UpdatePreviewBannerAndCanvas()
    {
        int i = _previewCombo.SelectedIndex;
        if (_patternsChanged)
        {
            _previewWarning.Text = "The preview uses the previous selection. Apply the pattern filter before exporting.";
            _previewWarning.Visible = true;
        }
        else if (i >= 0 && i < _previewEntries.Count && !string.IsNullOrWhiteSpace(_previewEntries[i].Warning))
        {
            _previewWarning.Text = _previewEntries[i].Warning;
            _previewWarning.Visible = true;
        }
        else _previewWarning.Visible = false;
        _canvas.Invalidate();
    }

    private void PaintPreview(Graphics g, Size size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);
        _hitPolygons.Clear();
        _hitBeams.Clear();
        _planBounds = RectangleF.Empty;

        int i = _previewCombo.SelectedIndex;
        if (i < 0 || i >= _previewEntries.Count)
        {
            TextRenderer.DrawText(g, "No sheets selected to preview.", Font, new Rectangle(12, 12, size.Width - 24, 30), UiTheme.Muted);
            return;
        }

        var entry = _previewEntries[i];
        var sheet = entry.Sheet;
        var pts = sheet.Extents.ToArray();
        if (pts.Length == 0)
        {
            TextRenderer.DrawText(g, "Selected sheet has no drawable geometry.", Font, new Rectangle(12, 12, size.Width - 24, 30), UiTheme.Muted);
            return;
        }

        double minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X);
        double minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);
        double spanX = Math.Max(maxX - minX, 1.0);
        double spanY = Math.Max(maxY - minY, 1.0);

        const float pad = 42f;
        const float legendFooterH = 54f;
        float availW = Math.Max(40f, size.Width - 2 * pad);
        float availH = Math.Max(40f, size.Height - 2 * pad - legendFooterH - 18f);
        float scale = (float)Math.Min(availW / spanX, availH / spanY) * _zoom;
        _planBounds = new(0, 28, size.Width, Math.Max(0, size.Height - legendFooterH - 28));
        _planCenter = new(size.Width / 2f, (size.Height - legendFooterH + 14f) / 2f);
        float cx = _planCenter.X + _pan.X, cy = _planCenter.Y + _pan.Y;
        var state = g.Save();
        g.SetClip(_planBounds, CombineMode.Intersect);
        const TextFormatFlags planText = TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.NoPrefix;
        float midX = (float)((minX + maxX) / 2.0);
        float midY = (float)((minY + maxY) / 2.0);

        float SX(double x) => cx + (float)(x - midX) * scale;
        float SY(double y) => cy - (float)(y - midY) * scale;

        using var defaultSlabBrush = new SolidBrush(Color.FromArgb(85, 214, 234, 248));
        using var defaultSlabPen = new Pen(Color.FromArgb(23, 82, 122), 1.4f);
        using var openPen = new Pen(Color.FromArgb(164, 59, 67), 1.4f) { DashStyle = DashStyle.Dash };
        using var framePen = new Pen(Color.FromArgb(120, 144, 160), 1.0f);
        using var markBrush = new SolidBrush(Color.FromArgb(180, 33, 55));
        using var labelFont = new Font("Segoe UI", 8.2f, FontStyle.Bold);
        using var valFont = new Font("Segoe UI", 7.2f);
        using var titleFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);

        foreach (var panel in sheet.Panels.OrderBy(q => q.Opening))
        {
            if (panel.Points.Length < 3) continue;
            var poly = panel.Points.Select(p => new PointF(SX(p.X), SY(p.Y))).ToArray();
            _hitPolygons.Add((panel, poly));

            var pStyle = sheet.LevelMm.HasValue ? FloorLoadDiagramExporter.ResolvePanelStyle(_legend, sheet.LevelMm, panel) : null;
            bool highlighted = pStyle != null && string.Equals(pStyle.Value.Key, _highlightKey, StringComparison.OrdinalIgnoreCase);

            if (panel.Opening)
            {
                g.FillPolygon(Brushes.White, poly);
                g.DrawPolygon(openPen, poly);
            }
            else if (pStyle != null && (_legend?.ColorAndHatch ?? true))
            {
                Color fill = ColorTranslator.FromHtml(pStyle.Value.FillHex);
                Color stroke = ColorTranslator.FromHtml(pStyle.Value.StrokeHex);
                using var hb = new HatchBrush(GdiHatch(pStyle.Value.Hatch), Color.FromArgb(135, stroke), fill);
                using var pen = new Pen(stroke, highlighted ? 3.0f : 1.4f);
                g.FillPolygon(hb, poly);
                g.DrawPolygon(pen, poly);
            }
            else
            {
                g.FillPolygon(defaultSlabBrush, poly);
                g.DrawPolygon(defaultSlabPen, poly);
            }

            float px = poly.Average(p => p.X);
            float py = poly.Average(p => p.Y);
            string tag = pStyle != null && (_legend?.ShowPanelKey ?? true) ? pStyle.Value.Key : panel.Name;
            TextRenderer.DrawText(g, tag, labelFont, new Point((int)px - 14, (int)py - 8), Color.FromArgb(18, 57, 82), planText);
            if (pStyle != null && (_legend?.ShowLoadValuesInPanel ?? false))
                TextRenderer.DrawText(g, FloorLoadDiagramExporter.PanelLoadsSummary(panel), valFont, new Point((int)px - 36, (int)py + 6), UiTheme.Muted, planText);
        }

        foreach (var line in sheet.Lines.OrderBy(l => l.Label.Length))
        {
            bool loaded = line.Label.Length > 0;
            if (!loaded)
            {
                g.DrawLine(framePen, SX(line.X1), SY(line.Y1), SX(line.X2), SY(line.Y2));
                continue;
            }
            var bStyle = FloorLoadDiagramExporter.ResolveBeamStyle(_legend, line);
            bool highlighted = bStyle != null && string.Equals(bStyle.Key, _highlightKey, StringComparison.OrdinalIgnoreCase);
            Color stroke = bStyle != null && (_legend?.ColorAndHatch ?? true)
                ? ColorTranslator.FromHtml(bStyle.StrokeHex)
                : Color.FromArgb(217, 119, 6);
            using var lp = new Pen(stroke, highlighted ? 4.5f : 3.0f);
            var a = new PointF(SX(line.X1), SY(line.Y1));
            var b = new PointF(SX(line.X2), SY(line.Y2));
            g.DrawLine(lp, a, b);
            if (bStyle != null) _hitBeams.Add((a, b, bStyle.Key));
            if (bStyle != null && (_legend?.ShowPanelKey ?? true))
            {
                float mx = (SX(line.X1) + SX(line.X2)) / 2f;
                float my = (SY(line.Y1) + SY(line.Y2)) / 2f;
                TextRenderer.DrawText(g, bStyle.Key, valFont, new Point((int)mx - 10, (int)my - 14), stroke, planText);
            }
        }

        foreach (var m in sheet.Marks.Select(x => (x.X, x.Y)).Distinct())
            g.FillEllipse(markBrush, SX(m.X) - 4, SY(m.Y) - 4, 8, 8);

        g.Restore(state);
        TextRenderer.DrawText(g, entry.Label + (_chkPickPanels.Checked ? "   [PICK MODE: CLICK SLAB PANELS TO TAG ROOMS]" : ""),
            titleFont, new Rectangle(10, 6, size.Width - 20, 22),
            _chkPickPanels.Checked ? UiTheme.AmberAccent : UiTheme.NavyDark, TextFormatFlags.EndEllipsis);

        // On-canvas Legend strip at bottom
        int ly = size.Height - (int)legendFooterH;
        using var sepPen = new Pen(UiTheme.Border, 1f);
        g.DrawLine(sepPen, 6, ly, size.Width - 6, ly);
        int lx = 10;
        int rowY = ly + 6;
        if (_legend != null)
        {
            foreach (var st in _legend.SlabTypes.Take(6))
            {
                if (lx > size.Width - 130) { lx = 10; rowY += 22; if (rowY > size.Height - 16) break; }
                Color fill = ColorTranslator.FromHtml(st.FillHex);
                Color stroke = ColorTranslator.FromHtml(st.StrokeHex);
                using var hb = new HatchBrush(GdiHatch(st.Hatch), Color.FromArgb(145, stroke), fill);
                using var pen = new Pen(stroke, 1.2f);
                g.FillRectangle(hb, lx, rowY, 20, 14);
                g.DrawRectangle(pen, lx, rowY, 20, 14);
                string cap = string.IsNullOrWhiteSpace(st.Description) ? $"{st.Key}: {st.LoadsText}" : $"{st.Key}: {st.Description}";
                if (cap.Length > 26) cap = cap[..25] + "…";
                TextRenderer.DrawText(g, cap, valFont, new Point(lx + 24, rowY), UiTheme.Ink);
                lx += 155;
            }
            foreach (var rm in _legend.RoomAreas.Take(4))
            {
                if (lx > size.Width - 130) { lx = 10; rowY += 22; if (rowY > size.Height - 16) break; }
                Color fill = ColorTranslator.FromHtml(rm.FillHex);
                Color stroke = ColorTranslator.FromHtml(rm.StrokeHex);
                using var hb = new HatchBrush(GdiHatch(rm.Hatch), Color.FromArgb(145, stroke), fill);
                using var pen = new Pen(stroke, 1.2f);
                g.FillRectangle(hb, lx, rowY, 20, 14);
                g.DrawRectangle(pen, lx, rowY, 20, 14);
                TextRenderer.DrawText(g, $"{rm.Key}: {rm.Name}", valFont, new Point(lx + 24, rowY), UiTheme.Ink);
                lx += 145;
            }
        }
        else
        {
            TextRenderer.DrawText(g, "Blue = slabs  |  Red dashed = openings  |  Amber = loaded beams  |  Red dot = point loads",
                valFont, new Rectangle(10, rowY + 4, size.Width - 20, 18), UiTheme.Muted);
        }
    }

    private void RefreshUnderlayList()
    {
        _underlayList.Items.Clear();
        if (_reviewedCad != null)
            _underlayList.Items.Add($"Reviewed DXF underlay @ {(_reviewedCad.LevelMm / 1000.0):0.###} m");
        foreach (var kv in _cadPreviewUnderlays.OrderByDescending(x => x.Key))
            _underlayList.Items.Add($"Visual DXF preview (NOT CHECKED) @ {(kv.Key / 1000.0):0.###} m — {kv.Value.Name}");
        foreach (var kv in _planUnderlays.OrderByDescending(x => x.Key))
            _underlayList.Items.Add($"Calibrated plan underlay @ {(kv.Key / 1000.0):0.###} m — {kv.Value.Name}");
    }

    private (string Name, double ElevationM)[] FloorTargets() =>
        _floors.Select(f => (f.StoryName, f.ElevationM)).ToArray();

    private void AddPlanUnderlay()
    {
        if (_floors.Count == 0) return;
        if (_reviewedCad != null) { MessageBox.Show(this, "Clear the reviewed DXF underlay first.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        using var picker = new PlanUnderlayForm(FloorTargets());
        if (picker.ShowDialog(this) != DialogResult.OK || picker.Result == null) return;
        foreach (double level in picker.CopyLevels.Append(picker.Result.LevelMm))
            _planUnderlays[level] = picker.Result with { LevelMm = level };
        RefreshUnderlayList();
        AppendLog($"Added calibrated plan underlay '{picker.Result.Name}'.");
    }

    private void AddReviewedCad()
    {
        if (_bundle == null || _floors.Count == 0) return;
        if (_cadPreviewUnderlays.Count > 0 || _planUnderlays.Count > 0)
        { MessageBox.Show(this, "Clear visual DXF or calibrated plan underlays first.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        try
        {
            var plans = _floors.ToDictionary(
                f => f.LevelMm,
                f => (IReadOnlyCollection<CadUnderlay.Point>)f.Sheet.Panels.SelectMany(p => p.Points)
                    .Concat(f.Sheet.Lines.Where(l => l.Label.Length == 0).SelectMany(l => new[] { (l.X1, l.Y1), (l.X2, l.Y2) }))
                    .Select(p => new CadUnderlay.Point(p.Item1, p.Item2)).Distinct().ToArray());
            _reviewedCad = CadUnderlayForm.Review(this, plans);
            RefreshUnderlayList();
            AppendLog($"Attached reviewed DXF underlay at {_reviewedCad.LevelMm / 1000.0:0.###} m.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void AddCadPreview()
    {
        if (_floors.Count == 0) return;
        if (_reviewedCad != null) { MessageBox.Show(this, "Clear the reviewed DXF underlay first.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        using var picker = new CadPreviewUnderlayForm(FloorTargets());
        if (picker.ShowDialog(this) != DialogResult.OK || picker.Result == null) return;
        _cadPreviewUnderlays[picker.Result.LevelMm] = picker.Result;
        RefreshUnderlayList();
        AppendLog($"Added visual-only DXF preview '{picker.Result.Name}' (alignment NOT CHECKED).");
    }

    private void ClearUnderlays()
    {
        _reviewedCad = null;
        _planUnderlays.Clear();
        _cadPreviewUnderlays.Clear();
        RefreshUnderlayList();
    }

    private void ExportDxf()
    {
        if (_bundle == null || _patternsChanged) return;
        SyncRowsFromGrid();
        using var dlg = new SaveFileDialog
        {
            Title = "Export grouped floor & wall loading diagrams (DXF)",
            Filter = "DXF drawing (*.dxf)|*.dxf",
            AddExtension = true,
            FileName = "ETABS-Floor-Wall-Loads.dxf"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            string dxf = FloorLoadDiagramExporter.BuildDxfFromBundle(
                _bundle, _floors, _includeWalls.Checked,
                _cadPreviewUnderlays.Values.ToArray(),
                _reviewedCad != null ? _ => _reviewedCad : null,
                _legend);
            File.WriteAllText(dlg.FileName, dxf, new System.Text.UTF8Encoding(false));
            int sheetCount = FloorLoadDiagramExporter.PrepareSheets(_bundle, _floors, _includeWalls.Checked, null,
                _cadPreviewUnderlays.Values.ToArray(), _reviewedCad != null ? _ => _reviewedCad : null, _legend).Groups.Count;
            AppendLog($"Saved DXF ({sheetCount} sheet(s) with colour/legend layers): {dlg.FileName}");
            MessageBox.Show(this, $"DXF saved ({sheetCount} sheet(s)).\r\nOmitted {_bundle.Omitted} unsupported area(s).", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            AppendLog("DXF export failed: " + ex.Message);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportPrintSheets()
    {
        if (_bundle == null || _patternsChanged) return;
        SyncRowsFromGrid();
        using var dlg = new SaveFileDialog
        {
            FilterIndex = 1,
            Title = "Save floor and wall loading sheets",
            Filter = "PDF document, all sheets (*.pdf)|*.pdf|Printable HTML sheets (*.html)|*.html",
            AddExtension = true,
            FileName = "ETABS-Floor-Wall-Loads"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var page = new FloorLoadDiagramExporter.PageLayout(_paper.SelectedItem?.ToString() ?? "A4", _orientation.SelectedIndex == 0);
            var titleBlock = _useTitleBlock.Checked ? ReportBranding.Load().ToReportHeader(page.Paper, page.Landscape) : null;
            var images = _planUnderlays.Values.ToArray();
            var cad = _cadPreviewUnderlays.Values.ToArray();
            var ext = Path.GetExtension(dlg.FileName);
            if (ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                int pages = LoadingDiagramPdf.Save(dlg.FileName, _bundle, _floors, _includeWalls.Checked, page,
                    titleBlock, images, cad, _reviewedCad != null ? _ => _reviewedCad : null, _legend, _schedule.Checked, _compareSets.Checked);
                AppendLog($"Saved PDF ({pages} pages, {page.Paper}): {dlg.FileName}");
                MessageBox.Show(this, $"PDF saved ({pages} pages).\r\nOmitted {_bundle.Omitted} unsupported area(s).",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (ext.Equals(".html", StringComparison.OrdinalIgnoreCase))
            {
                string html = FloorLoadDiagramExporter.BuildPrintSheetsFromBundle(
                    _bundle, _floors, _includeWalls.Checked, page, titleBlock, images, cad,
                    _reviewedCad != null ? _ => _reviewedCad : null, _legend);
                File.WriteAllText(dlg.FileName, html, new System.Text.UTF8Encoding(false));
                AppendLog($"Saved printable HTML ({page.Paper}): {dlg.FileName}");
                MessageBox.Show(this, "Printable HTML saved.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else throw new InvalidDataException("Choose a .pdf or .html filename.");
        }
        catch (Exception ex)
        {
            AppendLog("Print sheet export failed: " + ex.Message);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string? PromptText(string title, string prompt, string defaultValue)
    {
        using var f = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(480, 126),
            MinimizeBox = false,
            MaximizeBox = false
        };
        var lbl = new Label { Left = 14, Top = 14, Width = 452, Height = 22, Text = prompt };
        var tb = new TextBox { Left = 14, Top = 40, Width = 452, Text = defaultValue };
        var ok = new Button { Text = "Group", Left = 282, Top = 80, Width = 88, Height = 30, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", Left = 378, Top = 80, Width = 88, Height = 30, DialogResult = DialogResult.Cancel };
        f.Controls.AddRange([lbl, tb, ok, cancel]);
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        return f.ShowDialog() == DialogResult.OK ? tb.Text : null;
    }
}
