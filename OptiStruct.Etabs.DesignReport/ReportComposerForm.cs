using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Unified Engineering Report Composer (full StructDesk parity + ETABS Helper SHA-256 provenance):
/// - Automatically lists all 20 canonical toolkit modules with live "Ready" vs "not run yet" status
/// - Also includes manual "Add to session report" captures, reviewed drawings, and ETABS model tables
/// - Persistent Title Block &amp; Logo branding editor
/// - Paper size (A4 / A3), Orientation (Portrait / Landscape), Number format
/// - Per-section Detailed vs Summary mode (retaining 100% of FAIL/WARNING/NOT CHECKED rows)
/// - Live HTML Preview + Print Preview, zero-Word native OOXML (.docx), PDF (Word COM with .docx fallback) &amp; HTML.
/// </summary>
internal sealed class ReportComposerForm : Form
{
    private readonly cSapModel? _model;
    private readonly string _activeModelName;
    private readonly List<object> _manualItems = [];
    private readonly List<DataTable> _extraTables = [];
    private readonly Dictionary<int, SessionReportStore.ModuleRunEntry?> _moduleSlots = [];
    private ReportBranding _branding;
    private bool _updatingChecks;

    private readonly Label _brandingSummary = new() { AutoSize = true, MaximumSize = new Size(760, 36), ForeColor = UiTheme.Ink };
    private readonly Label _readinessBanner = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 6), Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = UiTheme.NavyDark };

    private readonly CheckedListBox _modulesList = new()
    {
        Dock = DockStyle.Fill,
        CheckOnClick = true,
        IntegralHeight = false,
        HorizontalScrollbar = true,
        Font = new Font("Segoe UI", 9.1f)
    };

    private readonly CheckedListBox _manualList = new()
    {
        Dock = DockStyle.Fill,
        CheckOnClick = true,
        IntegralHeight = false,
        HorizontalScrollbar = true,
        Font = new Font("Segoe UI", 9.0f)
    };

    private readonly TextBox _reportTitle = new() { Dock = DockStyle.Fill, Text = "ETABS Structural Engineering Report" };
    private readonly ComboBox _paper = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
    private readonly ComboBox _orientation = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly CheckBox _roundResults = new() { Text = "Format decimals:", AutoSize = true };
    private readonly NumericUpDown _decimals = new() { Minimum = 0, Maximum = 6, Width = 54 };
    private readonly CheckBox _trimZeros = new() { Text = "Trim zeros", AutoSize = true };

    private readonly DataGridView _detailGrid = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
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

    private readonly Button _btnPreview = new() { Text = "Preview Report…", AutoSize = true, MinimumSize = new Size(135, 32) };
    private readonly Button _btnDocx = new() { Text = "Export Word (.docx)…", AutoSize = true, MinimumSize = new Size(155, 32) };
    private readonly Button _btnPdf = new() { Text = "Export PDF (.pdf)…", AutoSize = true, MinimumSize = new Size(140, 32) };
    private readonly Button _btnHtml = new() { Text = "Export HTML…", AutoSize = true, MinimumSize = new Size(120, 32) };
    private readonly Button _btnClose = new() { Text = "Close", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(84, 32) };

    private Form? _previewWindow;
    private string? _previewTempDir;

    public ReportComposerForm(cSapModel? model = null, string? activeModelName = null)
    {
        _model = model;
        _activeModelName = activeModelName ?? "";
        _branding = ReportBranding.Load();

        Text = "Engineering Reports — Combined Document Composer";
        Size = new Size(1180, 780);
        MinimumSize = new Size(920, 600);
        StartPosition = FormStartPosition.CenterParent;

        BuildUi();
        UiTheme.Apply(this);
        UiTheme.StylePrimaryButton(_btnDocx);
        UiTheme.StyleSecondaryButton(_btnPreview);
        UiTheme.StyleSecondaryButton(_btnPdf);
        UiTheme.StyleSecondaryButton(_btnHtml);

        ApplyBrandingToControls();
        RefreshRoster(preserveChecks: false);

        SessionReportStore.Changed += OnStoreChanged;
        FormClosed += (_, _) =>
        {
            SessionReportStore.Changed -= OnStoreChanged;
            CleanupPreviewDir();
        };
    }

    private void OnStoreChanged()
    {
        if (!IsDisposed && IsHandleCreated)
            BeginInvoke(() => RefreshRoster(preserveChecks: true));
    }

    private void BuildUi()
    {
        // Top Title Block bar
        var topBar = new Panel { Dock = DockStyle.Top, Height = 58, Padding = new Padding(14, 10, 14, 8), BackColor = Color.White };
        var btnTitleBlock = new Button { Text = "Title Block & Logo…", AutoSize = true, Dock = DockStyle.Right, MinimumSize = new Size(150, 32) };
        btnTitleBlock.Click += (_, _) =>
        {
            using var dlg = new TitleBlockSettingsForm(_branding);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _branding = dlg.Result;
                ApplyBrandingToControls();
                Log("Updated saved Title Block & formatting preferences.");
            }
        };
        var topLeft = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        topLeft.Controls.Add(new Label { Text = "SAVED TITLE BLOCK & BRANDING", AutoSize = true, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), ForeColor = UiTheme.Muted });
        topLeft.Controls.Add(_brandingSummary);
        topBar.Controls.Add(topLeft);
        topBar.Controls.Add(btnTitleBlock);

        // Main Split
        var split = new SplitContainer
        {
            Size = new Size(1140, 560),
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            Panel1MinSize = 380,
            Panel2MinSize = 320,
            SplitterDistance = 570
        };

        // Left Pane: Split vertically between Auto-Collected Modules & Manual Captures/Drawings/Tables
        var leftSplit = new SplitContainer
        {
            Size = new Size(550, 540),
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            Panel1MinSize = 200,
            Panel2MinSize = 130,
            SplitterDistance = 320
        };

        // Top-left: Auto-Collected Toolkit Modules
        var modPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 8, 4) };
        var modHint = new Label
        {
            Dock = DockStyle.Top,
            Height = 32,
            ForeColor = UiTheme.Muted,
            Text = "Auto-collected session modules (populated automatically when you calculate/read results; unrun modules cannot be ticked):"
        };
        _modulesList.ItemCheck += (_, e) =>
        {
            if (_updatingChecks) return;
            if (e.NewValue == CheckState.Checked && (!_moduleSlots.TryGetValue(e.Index, out var entry) || entry == null))
            {
                e.NewValue = CheckState.Unchecked;
                Log($"Cannot include '{SessionReportStore.CanonicalModules[e.Index]}' — run that tool first to generate verified results.");
            }
        };
        Button LBtn(string text, Action act)
        {
            var b = new Button { Text = text, AutoSize = true, Margin = new Padding(0, 0, 6, 4) };
            b.Click += (_, _) => act();
            return b;
        }
        var modBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 4, 0, 0) };
        modBtns.Controls.AddRange([
            LBtn("Refresh", () => RefreshRoster(preserveChecks: true)),
            LBtn("Select All Ready", SelectAllReady),
            LBtn("Select None", SelectNoneAll)
        ]);
        modPanel.Controls.Add(_modulesList);
        modPanel.Controls.Add(modHint);
        modPanel.Controls.Add(_readinessBanner);
        modPanel.Controls.Add(modBtns);
        leftSplit.Panel1.Controls.Add(modPanel);

        // Bottom-left: Manual Captures, Drawings & ETABS Model Tables
        var manPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 8, 8) };
        var manLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 22,
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
            Text = "Additional manual captures, reviewed drawings & ETABS model tables:"
        };
        var manBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 4, 0, 0) };
        manBtns.Controls.AddRange([
            LBtn("Move Up", () => MoveManual(-1)),
            LBtn("Move Down", () => MoveManual(1)),
            LBtn("Remove", RemoveManual),
            LBtn("Add reviewed drawing…", AddReviewedDrawing),
            LBtn("Add ETABS model table…", AddModelTable)
        ]);
        manPanel.Controls.Add(_manualList);
        manPanel.Controls.Add(manLabel);
        manPanel.Controls.Add(manBtns);
        leftSplit.Panel2.Controls.Add(manPanel);
        split.Panel1.Controls.Add(leftSplit);

        // Right Pane: Report Options & Per-Section Detail
        var rightPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 8, 12, 8) };
        var optsPanel = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        optsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        optsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        optsPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        optsPanel.Controls.Add(new Label { Text = "Report title:", AutoSize = true, Margin = new Padding(0, 6, 6, 6) }, 0, 0);
        _reportTitle.Margin = new Padding(0, 3, 0, 8);
        optsPanel.Controls.Add(_reportTitle, 1, 0);

        _paper.Items.AddRange(["A4", "A3"]);
        _orientation.Items.AddRange(["Portrait", "Landscape"]);
        var paperRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        paperRow.Controls.AddRange([_paper, new Label { Text = "Orientation:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _orientation]);
        optsPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        optsPanel.Controls.Add(new Label { Text = "Paper:", AutoSize = true, Margin = new Padding(0, 6, 6, 6) }, 0, 1);
        optsPanel.Controls.Add(paperRow, 1, 1);

        var decRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        decRow.Controls.AddRange([_roundResults, _decimals, _trimZeros]);
        _roundResults.CheckedChanged += (_, _) => _decimals.Enabled = _trimZeros.Enabled = _roundResults.Checked;
        optsPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        optsPanel.Controls.Add(new Label { Text = "Numbers:", AutoSize = true, Margin = new Padding(0, 6, 6, 6) }, 0, 2);
        optsPanel.Controls.Add(decRow, 1, 2);

        var detailHeader = new Label
        {
            Dock = DockStyle.Top,
            Height = 36,
            Padding = new Padding(0, 10, 0, 4),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Text = "Per-section report detail (Summary keeps key + 100% of FAIL / WARNING / NOT CHECKED rows):"
        };

        _detailGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "title", HeaderText = "Ready Module / Capture", ReadOnly = true, FillWeight = 58 });
        _detailGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "rows", HeaderText = "Rows", ReadOnly = true, FillWeight = 16 });
        var modeCol = new DataGridViewComboBoxColumn
        {
            Name = "mode",
            HeaderText = "Detail Level",
            FillWeight = 26,
            FlatStyle = FlatStyle.Flat
        };
        modeCol.Items.AddRange("Detailed", "Summary");
        _detailGrid.Columns.Add(modeCol);
        _detailGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_detailGrid.IsCurrentCellDirty) _detailGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _detailGrid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != _detailGrid.Columns["mode"].Index) return;
            if (_detailGrid.Rows[e.RowIndex].Tag is string digest)
            {
                bool summary = string.Equals(Convert.ToString(_detailGrid.Rows[e.RowIndex].Cells["mode"].Value), "Summary", StringComparison.OrdinalIgnoreCase);
                SessionReportStore.SetSummary(digest, summary);
            }
        };

        rightPanel.Controls.Add(_detailGrid);
        rightPanel.Controls.Add(detailHeader);
        rightPanel.Controls.Add(optsPanel);
        split.Panel2.Controls.Add(rightPanel);

        // Docked bottom bar (never clipped)
        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 10),
            BackColor = Color.White
        };
        _btnPreview.Click += (_, _) => PreviewReport();
        _btnDocx.Click += (_, _) => ExportDocx();
        _btnPdf.Click += (_, _) => ExportPdf();
        _btnHtml.Click += (_, _) => ExportHtml();
        bottom.Controls.AddRange([_btnClose, _btnDocx, _btnPdf, _btnHtml, _btnPreview]);
        CancelButton = _btnClose;

        Controls.AddRange([split, _log, topBar, bottom]);
    }

    private void ApplyBrandingToControls()
    {
        _brandingSummary.Text = _branding.HasAny
            ? _branding.SummaryLine()
            : "No company title block saved yet — click 'Title Block & Logo…' to configure.";
        _paper.SelectedIndex = string.Equals(_branding.PaperSize, "A3", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _orientation.SelectedIndex = _branding.Landscape ? 1 : 0;
        _roundResults.Checked = _branding.RoundResults;
        _decimals.Value = Math.Clamp(_branding.DecimalPlaces, 0, 6);
        _trimZeros.Checked = _branding.TrimTrailingZeros;
        _decimals.Enabled = _trimZeros.Enabled = _roundResults.Checked;
    }

    private void Log(string msg) =>
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");

    private void RefreshRoster(bool preserveChecks)
    {
        var uncheckedModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (preserveChecks)
        {
            for (int i = 0; i < _modulesList.Items.Count && i < SessionReportStore.CanonicalModules.Length; i++)
                if (_moduleSlots.TryGetValue(i, out var e) && e != null && !_modulesList.GetItemChecked(i))
                    uncheckedModules.Add(SessionReportStore.CanonicalModules[i]);
        }

        var uncheckedManual = new HashSet<object>();
        if (preserveChecks)
        {
            for (int i = 0; i < _manualList.Items.Count && i < _manualItems.Count; i++)
                if (!_manualList.GetItemChecked(i)) uncheckedManual.Add(_manualItems[i]);
        }

        var runs = SessionReportStore.SnapshotModuleRuns();
        _updatingChecks = true;
        try
        {
            _modulesList.Items.Clear();
            _moduleSlots.Clear();
            int readyCount = 0;
            for (int i = 0; i < SessionReportStore.CanonicalModules.Length; i++)
            {
                string key = SessionReportStore.CanonicalModules[i];
                runs.TryGetValue(key, out var entry);
                _moduleSlots[i] = entry;
                if (entry != null)
                {
                    readyCount++;
                    string text = $"{key}   — Ready ({entry.Capture.Result.Size} · {entry.RecordedAt:HH:mm:ss})";
                    _modulesList.Items.Add(text, !uncheckedModules.Contains(key));
                }
                else
                {
                    _modulesList.Items.Add($"{key}   — not run yet", false);
                }
            }

            _manualItems.Clear();
            _manualItems.AddRange(SessionReportStore.Snapshot());
            _manualItems.AddRange(_extraTables);
            _manualList.Items.Clear();
            foreach (var item in _manualItems)
            {
                string label = item is DataTable dt ? $"Model table   •   {dt.TableName} ({dt.Rows.Count} rows)" : item.ToString() ?? "";
                _manualList.Items.Add(label, !uncheckedManual.Contains(item));
            }

            _readinessBanner.Text = $"{readyCount} of {SessionReportStore.CanonicalModules.Length} toolkit modules ready (auto-collected)  ·  {_manualItems.Count} additional item(s)";
            _readinessBanner.ForeColor = readyCount > 0 || _manualItems.Count > 0 ? UiTheme.PassFg : UiTheme.AmberAccent;

            _detailGrid.Rows.Clear();
            foreach (string key in SessionReportStore.CanonicalModules)
            {
                if (runs.TryGetValue(key, out var entry) && entry != null)
                {
                    int idx = _detailGrid.Rows.Add(
                        $"[Auto] {key}",
                        entry.Capture.Result.Size,
                        SessionReportStore.IsSummary(entry.Capture.Digest) ? "Summary" : "Detailed");
                    _detailGrid.Rows[idx].Tag = entry.Capture.Digest;
                }
            }
            foreach (var cap in _manualItems.OfType<ReportCapture>())
            {
                int idx = _detailGrid.Rows.Add(
                    cap.Title,
                    cap.Result.Size,
                    SessionReportStore.IsSummary(cap.Digest) ? "Summary" : "Detailed");
                _detailGrid.Rows[idx].Tag = cap.Digest;
            }
        }
        finally { _updatingChecks = false; }

        Log($"Refreshed report roster: {SessionReportStore.ReadyModuleCount} ready module(s), {SessionReportStore.CaptureCount} manual capture(s), {SessionReportStore.DrawingCount} drawing(s), {_extraTables.Count} model table(s).");
    }

    private void SelectAllReady()
    {
        _updatingChecks = true;
        try
        {
            for (int i = 0; i < _modulesList.Items.Count; i++)
                _modulesList.SetItemChecked(i, _moduleSlots.TryGetValue(i, out var e) && e != null);
            for (int i = 0; i < _manualList.Items.Count; i++)
                _manualList.SetItemChecked(i, true);
        }
        finally { _updatingChecks = false; }
    }

    private void SelectNoneAll()
    {
        _updatingChecks = true;
        try
        {
            for (int i = 0; i < _modulesList.Items.Count; i++) _modulesList.SetItemChecked(i, false);
            for (int i = 0; i < _manualList.Items.Count; i++) _manualList.SetItemChecked(i, false);
        }
        finally { _updatingChecks = false; }
    }

    private void MoveManual(int delta)
    {
        int i = _manualList.SelectedIndex;
        int storeCount = SessionReportStore.Count;
        if (i < 0 || i >= storeCount) return;
        if (SessionReportStore.Move(i, delta))
        {
            RefreshRoster(preserveChecks: true);
            _manualList.SelectedIndex = Math.Clamp(i + delta, 0, _manualList.Items.Count - 1);
        }
    }

    private void RemoveManual()
    {
        int i = _manualList.SelectedIndex;
        if (i < 0 || i >= _manualItems.Count) return;
        int storeCount = SessionReportStore.Count;
        if (i < storeCount)
        {
            if (!SessionReportStore.RemoveAt(i, out string? reason))
                MessageBox.Show(this, reason ?? "Cannot remove item.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        else
        {
            _extraTables.RemoveAt(i - storeCount);
            RefreshRoster(preserveChecks: true);
        }
    }

    private void AddReviewedDrawing()
    {
        ReportCapture? selectedCapture = _manualList.SelectedIndex >= 0 && _manualList.SelectedIndex < _manualItems.Count
            ? _manualItems[_manualList.SelectedIndex] as ReportCapture
            : null;
        if (selectedCapture == null && _modulesList.SelectedIndex >= 0 && _moduleSlots.TryGetValue(_modulesList.SelectedIndex, out var entry))
            selectedCapture = entry?.Capture;

        using var dlg = new ReportDrawingForm(selectedCapture);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Drawing == null) return;
        try
        {
            SessionReportStore.AddDrawing(dlg.Drawing);
            Log($"Added reviewed drawing: {dlg.Drawing.Caption}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void AddModelTable()
    {
        if (_model == null)
        {
            MessageBox.Show(this, "Connect to a live ETABS model first to read ETABS database tables.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            int n = 0;
            string[] keys = [], names = [];
            int[] importTypes = [];
            if (_model.DatabaseTables.GetAvailableTables(ref n, ref keys, ref names, ref importTypes) != 0 || n <= 0 ||
                keys == null || keys.Length < n)
                throw new InvalidOperationException("No available ETABS database tables returned.");

            var available = Enumerable.Range(0, n)
                .Where(i => !string.IsNullOrWhiteSpace(keys[i]))
                .Select(i => keys[i])
                .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            using var picker = new Form
            {
                Text = "Select ETABS Model Table to Add",
                Size = new Size(560, 440),
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false
            };
            var filter = new TextBox { Dock = DockStyle.Top, PlaceholderText = "Filter tables (e.g. Modal, Story Drifts, Base Reactions)…" };
            var lb = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
            void Refill()
            {
                string q = filter.Text.Trim();
                lb.Items.Clear();
                foreach (string k in available.Where(a => q.Length == 0 || a.Contains(q, StringComparison.OrdinalIgnoreCase)))
                    lb.Items.Add(k);
                if (lb.Items.Count > 0) lb.SelectedIndex = 0;
            }
            filter.TextChanged += (_, _) => Refill();
            Refill();
            var ok = new Button { Text = "Add Table", DialogResult = DialogResult.OK, AutoSize = true };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(8) };
            bar.Controls.AddRange([cancel, ok]);
            lb.DoubleClick += (_, _) => { if (lb.SelectedItem != null) { picker.DialogResult = DialogResult.OK; picker.Close(); } };
            picker.Controls.AddRange([lb, filter, bar]);
            picker.AcceptButton = ok;
            picker.CancelButton = cancel;
            if (picker.ShowDialog(this) != DialogResult.OK || lb.SelectedItem is not string chosenKey) return;

            var table = ModelTablesTab.Read(_model, chosenKey);
            _extraTables.Add(table);
            RefreshRoster(preserveChecks: true);
            Log($"Added ETABS table '{chosenKey}' ({table.Rows.Count} rows).");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    internal (List<object> RosterItems, List<DataTable> Tables, ReportHeader Header, Dictionary<string, bool> SummaryModes) CollectSelection()
    {
        var roster = new List<object>();
        var tables = new List<DataTable>();

        // 1. Checked auto-collected modules in canonical workflow order
        for (int i = 0; i < _modulesList.Items.Count; i++)
        {
            if (_modulesList.GetItemChecked(i) && _moduleSlots.TryGetValue(i, out var entry) && entry != null)
                roster.Add(entry.Capture);
        }

        // 2. Checked manual captures, drawings, and model tables
        for (int i = 0; i < _manualList.Items.Count && i < _manualItems.Count; i++)
        {
            if (!_manualList.GetItemChecked(i)) continue;
            var item = _manualItems[i];
            if (item is DataTable dt) tables.Add(dt);
            else roster.Add(item);
        }

        if (roster.Count == 0 && tables.Count == 0)
            throw new InvalidOperationException("Tick at least one ready module, captured result, drawing, or model table first.");

        ReportDrawing.ValidateRoster(roster);

        string paper = _paper.SelectedItem?.ToString() ?? "A4";
        bool landscape = _orientation.SelectedIndex == 1;
        int? decimals = _roundResults.Checked ? (int)_decimals.Value : null;
        var header = _branding.ToReportHeader(paper, landscape, decimals, _trimZeros.Checked);
        var modes = SessionReportStore.SnapshotSummaryModes();
        return (roster, tables, header, modes);
    }

    // MSHTML shares the ETABS UI thread. Keep large tables in the complete local file.
    internal static string EmbeddedPreview(string html)
    {
        const int maxEmbeddedRows = 300;
        if (html.AsSpan().Count("<tr>".AsSpan()) <= maxEmbeddedRows) return html;
        int contents = html.IndexOf("<h2>Contents</h2>", StringComparison.Ordinal);
        int first = html.IndexOf("<section id=\"item1\">", StringComparison.Ordinal);
        if (contents < 0 || first < contents) throw new InvalidDataException("Missing report contents.");
        string index = System.Text.RegularExpressions.Regex.Replace(
            html[contents..first], @"<a href=""#item\d+"">|</a>", "");
        return html[..contents] +
            "<p class=\"note\"><strong>Contents only.</strong> Open the full report in your browser to review all tables, warnings and print options. Exports include the selected sections.</p>" +
            index + "</body></html>";
    }

    private void PreviewReport()
    {
        try
        {
            var (roster, tables, header, modes) = CollectSelection();
            string html = HtmlReportGenerator.Build(
                DateTimeOffset.Now, null, null, null, tables, _reportTitle.Text,
                header, items: roster, wordCompatible: false, summaryModes: modes);

            _previewTempDir ??= Directory.CreateTempSubdirectory("EtabsHelper_Preview_").FullName;
            string htmlPath = Path.Combine(_previewTempDir, $"report_{Guid.NewGuid():N}.html");
            File.WriteAllText(htmlPath, html, new System.Text.UTF8Encoding(false));
            string embedded = EmbeddedPreview(html);
            bool outline = embedded != html;
            string viewPath = htmlPath;
            if (outline)
            {
                viewPath = Path.ChangeExtension(htmlPath, ".contents.html");
                File.WriteAllText(viewPath, embedded, new System.Text.UTF8Encoding(false));
            }

            _previewWindow?.Close();
            var preview = new Form
            {
                Text = "Report Preview — ETABS Helper",
                Size = new Size(1040, 820),
                StartPosition = FormStartPosition.CenterParent
            };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8, 6, 8, 6), BackColor = Color.White };
            var browser = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true, AllowWebBrowserDrop = false };
            if (!outline)
            {
                var print = new Button { Text = "Print Preview…", AutoSize = true };
                print.Click += (_, _) => browser.ShowPrintPreviewDialog();
                bar.Controls.Add(print);
            }
            var open = new Button { Text = "Open full report in browser", AutoSize = true };
            open.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(htmlPath) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(preview, ex.Message, "Open report", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            var bDocx = new Button { Text = "Export Word (.docx)…", AutoSize = true };
            var bPdf = new Button { Text = "Export PDF…", AutoSize = true };
            bDocx.Click += (_, _) => ExportDocx();
            bPdf.Click += (_, _) => ExportPdf();
            bar.Controls.AddRange([open, bDocx, bPdf]);
            preview.Controls.AddRange([browser, bar]);
            preview.FormClosed += (_, _) => _previewWindow = null;
            _previewWindow = preview;
            preview.Show(this);
            browser.Navigate(new Uri(viewPath));
            Log($"Opened {(outline ? "contents preview" : "live preview")} ({roster.Count} section(s), {tables.Count} model table(s), {header.PaperSize} {(header.Landscape ? "Landscape" : "Portrait")}).");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ExportDocx()
    {
        try
        {
            var (roster, tables, header, modes) = CollectSelection();
            using var dlg = new SaveFileDialog
            {
                Title = "Export native Word report (.docx — no Microsoft Word required)",
                Filter = "Word document (*.docx)|*.docx",
                AddExtension = true,
                FileName = $"ETABS-Report-{DateTime.Now:yyyyMMdd-HHmm}.docx"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            byte[] docxBytes = NativeDocxReportWriter.Build(
                DateTimeOffset.Now, _reportTitle.Text, header,
                items: roster, modelTables: tables, summaryModes: modes, activeModelName: _activeModelName);
            File.WriteAllBytes(dlg.FileName, docxBytes);
            Log($"Saved native OOXML Word report ({docxBytes.Length:N0} bytes): {dlg.FileName}");
            MessageBox.Show(this, $"Word report saved (native OpenXML, no Word install required):\r\n{dlg.FileName}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Log("DOCX export failed: " + ex.Message);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportPdf()
    {
        try
        {
            var (roster, tables, header, modes) = CollectSelection();
            using var dlg = new SaveFileDialog
            {
                Title = "Export PDF report",
                Filter = "PDF document (*.pdf)|*.pdf",
                AddExtension = true,
                FileName = $"ETABS-Report-{DateTime.Now:yyyyMMdd-HHmm}.pdf"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            Cursor = Cursors.WaitCursor;
            byte[] docxBytes = NativeDocxReportWriter.Build(
                DateTimeOffset.Now, _reportTitle.Text, header,
                items: roster, modelTables: tables, summaryModes: modes, activeModelName: _activeModelName);

            string tempDocx = Path.Combine(Path.GetTempPath(), $"EtabsHelper_{Guid.NewGuid():N}.docx");
            try
            {
                File.WriteAllBytes(tempDocx, docxBytes);
                if (WordReportExporter.TryConvertDocxToPdf(tempDocx, dlg.FileName, out string? error))
                {
                    Log($"Saved PDF report: {dlg.FileName}");
                    MessageBox.Show(this, $"PDF report saved:\r\n{dlg.FileName}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    string fallbackDocx = Path.ChangeExtension(dlg.FileName, ".docx");
                    if (File.Exists(fallbackDocx))
                        fallbackDocx = Path.ChangeExtension(dlg.FileName, $"{Guid.NewGuid():N}.docx");
                    using (var output = new FileStream(fallbackDocx, FileMode.CreateNew, FileAccess.Write))
                        output.Write(docxBytes);
                    Log($"PDF conversion needs Microsoft Word ({error}); saved native Word (.docx) instead: {fallbackDocx}");
                    MessageBox.Show(this,
                        $"Direct PDF conversion requires desktop Microsoft Word ({error}).\r\n\r\n" +
                        $"Saved a native Word (.docx) report instead:\r\n{fallbackDocx}\r\n\r\n" +
                        "You can also open the full HTML report in your browser and print to PDF.",
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            finally
            {
                try { if (File.Exists(tempDocx)) File.Delete(tempDocx); } catch { }
            }
        }
        catch (Exception ex)
        {
            Log("PDF export failed: " + ex.Message);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { Cursor = Cursors.Default; }
    }

    private void ExportHtml()
    {
        try
        {
            var (roster, tables, header, modes) = CollectSelection();
            string html = HtmlReportGenerator.Build(
                DateTimeOffset.Now, null, null, null, tables, _reportTitle.Text,
                header, items: roster, wordCompatible: false, summaryModes: modes);
            using var dlg = new SaveFileDialog
            {
                Title = "Export HTML report",
                Filter = "HTML report (*.html)|*.html",
                AddExtension = true,
                FileName = $"ETABS-Report-{DateTime.Now:yyyyMMdd-HHmm}.html"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            File.WriteAllText(dlg.FileName, html, new System.Text.UTF8Encoding(false));
            Log($"Saved HTML report: {dlg.FileName}");
            MessageBox.Show(this, $"HTML report saved:\r\n{dlg.FileName}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Log("HTML export failed: " + ex.Message);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void CleanupPreviewDir()
    {
        try
        {
            if (_previewTempDir != null && Directory.Exists(_previewTempDir))
                Directory.Delete(_previewTempDir, recursive: true);
        }
        catch { }
    }
}
