using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Interactive Floor &amp; Wall Loading Diagram Studio with StructDesk-parity floor grouping:
/// - Floor selection (All / None / Floors with loads)
/// - Automatic consecutive typical-floor grouping ("Find typical floors")
/// - Manual multi-floor grouping ("Group selected rows...") with mismatch warning
/// - Ungroup ("One sheet per floor") and editable Sheet names
/// - Load pattern filtering, paper size (A4–A1) &amp; orientation, persistent Title Block
/// - Architectural &amp; DXF underlays, live vector preview, DXF and Print/PDF HTML export.
/// </summary>
internal sealed class LoadingDiagramStudioForm : Form
{
    private readonly cSapModel? _model;
    private FloorLoadDiagramExporter.DiagramBundle? _bundle;
    private List<FloorLoadDiagramExporter.FloorPlanRow> _floors = [];
    private string[] _allPatterns = [];
    private bool _loading;

    private readonly Dictionary<double, PlanUnderlay> _planUnderlays = [];
    private readonly Dictionary<double, CadPreviewUnderlay> _cadPreviewUnderlays = [];
    private CadUnderlay.Registration? _reviewedCad;

    private readonly DataGridView _gridFloors = new()
    {
        Dock = DockStyle.Top,
        Height = 260,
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

    private readonly ComboBox _paper = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
    private readonly ComboBox _orientation = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly CheckBox _includeWalls = new() { Text = "Include wall elevation sheets", Checked = true, AutoSize = true };
    private readonly CheckBox _useTitleBlock = new() { Text = "Include saved Title Block & logo", Checked = true, AutoSize = true };
    private readonly Label _titleBlockSummary = new() { AutoSize = true, MaximumSize = new Size(420, 42) };
    private readonly ListBox _underlayList = new() { Dock = DockStyle.Fill, IntegralHeight = false };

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
        Height = 96,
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

    public LoadingDiagramStudioForm(cSapModel? model)
    {
        _model = model;
        Text = "14  Floor & Wall Loading Diagrams — Floor Grouping & Sheet Studio";
        Size = new Size(1240, 780);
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
            else AppendLog("Offline preview mode: connect to a live ETABS model to read floor and wall loads.");
        };
    }

    private void BuildLayout()
    {
        var split = new SplitContainer
        {
            Size = new Size(1200, 660),
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            Panel1MinSize = 380,
            Panel2MinSize = 320,
            SplitterDistance = 500
        };

        // --- LEFT PANEL: Tab 1 Floors & Loads | Tab 2 Sheet & Underlays ---
        var tabs = new TabControl { Dock = DockStyle.Fill };

        // Tab 1: Floors & Loads
        var tabFloors = new TabPage("1  Floors & Loads") { Padding = new Padding(8) };
        var hint = new Label
        {
            Dock = DockStyle.Top,
            Height = 42,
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

        var floorButtons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 6, 0, 6) };
        Button FBtn(string text, Action action, bool primary = false)
        {
            var b = new Button { Text = text, AutoSize = true, Margin = new Padding(0, 0, 6, 4) };
            if (primary) UiTheme.StylePrimaryButton(b);
            b.Click += (_, _) => action();
            return b;
        }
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
        var btnPatAll = FBtn("All patterns", () => SetPatternsChecked(true));
        var btnPatNone = FBtn("None", () => SetPatternsChecked(false));
        var btnApplyPats = FBtn("Apply pattern filter", () => ReloadFromEtabs(preserveGrouping: true));
        patHeader.Controls.AddRange([lblPats, btnPatAll, btnPatNone, btnApplyPats]);

        tabFloors.Controls.Add(_patterns);
        tabFloors.Controls.Add(patHeader);
        tabFloors.Controls.Add(floorButtons);
        tabFloors.Controls.Add(_gridFloors);
        tabFloors.Controls.Add(hint);

        // Tab 2: Sheet & Underlays
        var tabSheet = new TabPage("2  Sheet & Underlays") { Padding = new Padding(10) };
        var sheetTop = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        var paperRow = new FlowLayoutPanel { AutoSize = true };
        _paper.Items.AddRange(["A4", "A3", "A2", "A1"]);
        _orientation.Items.AddRange(["Landscape", "Portrait"]);
        var brand = ReportBranding.Load();
        int paperIdx = _paper.Items.IndexOf(ReportBranding.NormalizePaper(brand.PaperSize));
        _paper.SelectedIndex = paperIdx >= 0 ? paperIdx : 0;
        _orientation.SelectedIndex = 0; // Landscape default for floor loading plans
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
        sheetTop.Controls.AddRange([paperRow, _includeWalls, tbRow, _titleBlockSummary]);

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
            Text = "Attached underlays (floors with an underlay are exported on their own sheet so alignment stays exact):"
        };

        tabSheet.Controls.Add(_underlayList);
        tabSheet.Controls.Add(lblUnder);
        tabSheet.Controls.Add(underlayButtons);
        tabSheet.Controls.Add(sheetTop);

        tabs.TabPages.AddRange([tabFloors, tabSheet]);
        split.Panel1.Controls.Add(tabs);

        // --- RIGHT PANEL: Live Sheet Preview + Activity Log ---
        var previewBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 6, 6, 4) };
        previewBar.Controls.AddRange([
            new Label { Text = "Preview sheet:", AutoSize = true, Margin = new Padding(0, 6, 6, 0), Font = new Font("Segoe UI", 9f, FontStyle.Bold) },
            _previewCombo
        ]);
        _previewCombo.SelectedIndexChanged += (_, _) => UpdatePreviewBannerAndCanvas();
        _includeWalls.CheckedChanged += (_, _) => RefreshPreviewList();

        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(_canvas, true);
        _canvas.Paint += (_, e) => PaintPreview(e.Graphics, _canvas.ClientSize);
        _canvas.Resize += (_, _) => _canvas.Invalidate();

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

        Controls.AddRange([split, bottomBar]);
    }

    internal void LoadOfflineBundle(FloorLoadDiagramExporter.DiagramBundle bundle)
    {
        _bundle = bundle;
        _floors = bundle.Floors.ToList();
        PopulateFloorGrid();
        RefreshPreviewList();
        _btnExportDxf.Enabled = _floors.Count > 0 || bundle.Walls.Count > 0;
        _btnExportPrint.Enabled = _btnExportDxf.Enabled;
    }

    private void RefreshTitleBlockLabel()
    {
        var b = ReportBranding.Load();
        _titleBlockSummary.Text = b.HasAny ? $"Title block: {b.SummaryLine()}" : "Title block: not configured yet (optional).";
    }

    private void AppendLog(string message)
    {
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    private IReadOnlySet<string>? SelectedPatternSet()
    {
        if (_allPatterns.Length == 0 || _patterns.Items.Count == 0) return null;
        if (_patterns.CheckedItems.Count == 0)
            throw new InvalidOperationException("Tick at least one load pattern.");
        if (_patterns.CheckedItems.Count == _allPatterns.Length) return null;
        return _patterns.CheckedItems.Cast<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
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
            _floors = _bundle.Floors.Select(f =>
                priorSheetByLevel.TryGetValue(f.LevelMm, out var prev)
                    ? f with { Include = prev.Include, SheetName = prev.SheetName }
                    : f).ToList();

            PopulateFloorGrid();
            RefreshPreviewList();
            _btnExportDxf.Enabled = _floors.Count > 0 || _bundle.Walls.Count > 0;
            _btnExportPrint.Enabled = _btnExportDxf.Enabled;
            AppendLog($"Read {_floors.Count} floor level(s) and {_bundle.Walls.Count} wall elevation(s); omitted {_bundle.Omitted} unsupported area(s).");
        }
        catch (Exception ex)
        {
            AppendLog("Error reading ETABS model: " + ex.Message);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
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
        for (int i = 0; i < _patterns.Items.Count; i++)
            _patterns.SetItemChecked(i, value);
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
        var selectedLevels = _gridFloors.SelectedRows
            .Cast<DataGridViewRow>()
            .Select(r => (double)r.Tag!)
            .ToHashSet();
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
        var floorGroups = FloorLoadDiagramExporter.BuildFloorGroups(_floors);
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
        foreach (var entry in _previewEntries)
            _previewCombo.Items.Add(entry.Label);

        int idx = prior != null ? _previewCombo.Items.IndexOf(prior) : -1;
        if (_previewCombo.Items.Count > 0)
            _previewCombo.SelectedIndex = idx >= 0 ? idx : 0;
        UpdatePreviewBannerAndCanvas();
    }

    private void UpdatePreviewBannerAndCanvas()
    {
        int i = _previewCombo.SelectedIndex;
        if (i >= 0 && i < _previewEntries.Count && !string.IsNullOrWhiteSpace(_previewEntries[i].Warning))
        {
            _previewWarning.Text = _previewEntries[i].Warning;
            _previewWarning.Visible = true;
        }
        else
        {
            _previewWarning.Visible = false;
        }
        _canvas.Invalidate();
    }

    private void PaintPreview(Graphics g, Size size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);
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
        float availW = Math.Max(40f, size.Width - 2 * pad);
        float availH = Math.Max(40f, size.Height - 2 * pad - 24f);
        float scale = (float)Math.Min(availW / spanX, availH / spanY);
        float cx = size.Width / 2f;
        float cy = (size.Height + 18f) / 2f;
        float midX = (float)((minX + maxX) / 2.0);
        float midY = (float)((minY + maxY) / 2.0);

        float SX(double x) => cx + (float)(x - midX) * scale;
        float SY(double y) => cy - (float)(y - midY) * scale;

        using var slabBrush = new SolidBrush(Color.FromArgb(85, 214, 234, 248));
        using var slabPen = new Pen(Color.FromArgb(23, 82, 122), 1.4f);
        using var openPen = new Pen(Color.FromArgb(164, 59, 67), 1.4f) { DashStyle = DashStyle.Dash };
        using var framePen = new Pen(Color.FromArgb(120, 144, 160), 1.0f);
        using var loadedPen = new Pen(Color.FromArgb(217, 119, 6), 2.8f);
        using var markBrush = new SolidBrush(Color.FromArgb(180, 33, 55));
        using var labelFont = new Font("Segoe UI", 8f, FontStyle.Bold);
        using var titleFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);

        foreach (var panel in sheet.Panels)
        {
            if (panel.Points.Length < 3) continue;
            var poly = panel.Points.Select(p => new PointF(SX(p.X), SY(p.Y))).ToArray();
            if (panel.Opening)
            {
                g.FillPolygon(Brushes.White, poly);
                g.DrawPolygon(openPen, poly);
            }
            else
            {
                g.FillPolygon(slabBrush, poly);
                g.DrawPolygon(slabPen, poly);
            }
            float px = poly.Average(p => p.X);
            float py = poly.Average(p => p.Y);
            TextRenderer.DrawText(g, panel.Name, labelFont, new Point((int)px - 14, (int)py - 8), Color.FromArgb(18, 57, 82));
        }

        foreach (var line in sheet.Lines.OrderBy(l => l.Label.Length))
        {
            bool loaded = line.Label.Length > 0;
            g.DrawLine(loaded ? loadedPen : framePen, SX(line.X1), SY(line.Y1), SX(line.X2), SY(line.Y2));
        }

        foreach (var m in sheet.Marks.Select(x => (x.X, x.Y)).Distinct())
            g.FillEllipse(markBrush, SX(m.X) - 4, SY(m.Y) - 4, 8, 8);

        TextRenderer.DrawText(g, entry.Label, titleFont, new Rectangle(10, 6, size.Width - 20, 22), UiTheme.NavyDark, TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, "Blue = slabs  |  Red dashed = openings  |  Amber = loaded beams  |  Red dot = point loads",
            new Font("Segoe UI", 7.8f), new Rectangle(10, size.Height - 20, size.Width - 20, 18), UiTheme.Muted);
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
        if (_reviewedCad != null)
        {
            MessageBox.Show(this, "Clear the reviewed DXF underlay first before adding a calibrated raster/PDF underlay.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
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
        {
            MessageBox.Show(this, "Clear visual DXF or calibrated plan underlays before attaching a reviewed DXF underlay.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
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
        if (_reviewedCad != null)
        {
            MessageBox.Show(this, "Clear the reviewed DXF underlay first.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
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
        AppendLog("Cleared all attached underlays.");
    }

    private void ExportDxf()
    {
        if (_bundle == null) return;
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
                _reviewedCad != null ? _ => _reviewedCad : null);
            File.WriteAllText(dlg.FileName, dxf, new System.Text.UTF8Encoding(false));
            int sheetCount = FloorLoadDiagramExporter.BuildFloorGroups(_floors).Count + (_includeWalls.Checked ? _bundle.Walls.Count : 0);
            AppendLog($"Saved DXF ({sheetCount} sheet(s)): {dlg.FileName}");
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
        if (_bundle == null) return;
        SyncRowsFromGrid();
        using var dlg = new SaveFileDialog
        {
            Title = "Export grouped floor & wall loading sheets (Print / Save as PDF)",
            Filter = "Printable HTML sheets for Save as PDF (*.html)|*.html",
            AddExtension = true,
            FileName = "ETABS-Floor-Wall-Loads.html"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var page = new FloorLoadDiagramExporter.PageLayout(_paper.SelectedItem?.ToString() ?? "A4", _orientation.SelectedIndex == 0);
            var titleBlock = _useTitleBlock.Checked ? ReportBranding.Load().ToReportHeader(page.Paper, page.Landscape) : null;
            string html = FloorLoadDiagramExporter.BuildPrintSheetsFromBundle(
                _bundle, _floors, _includeWalls.Checked, page, titleBlock,
                _planUnderlays.Values.ToArray(), _cadPreviewUnderlays.Values.ToArray(),
                _reviewedCad != null ? _ => _reviewedCad : null);
            File.WriteAllText(dlg.FileName, html, new System.Text.UTF8Encoding(false));
            int sheetCount = FloorLoadDiagramExporter.BuildFloorGroups(_floors).Count + (_includeWalls.Checked ? _bundle.Walls.Count : 0);
            AppendLog($"Saved printable HTML ({sheetCount} sheet(s), {page.Paper} {(page.Landscape ? "Landscape" : "Portrait")}): {dlg.FileName}");
            MessageBox.Show(this, $"Saved {sheetCount} sheet(s) ({page.Paper} {(page.Landscape ? "Landscape" : "Portrait")}).\r\nOpen in your browser and choose Print / Save as PDF.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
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
