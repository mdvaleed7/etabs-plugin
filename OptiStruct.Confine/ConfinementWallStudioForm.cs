using System.ComponentModel;
using System.Data;
using System.Drawing.Drawing2D;
using System.Text;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Interactive IS 13920:2016 Column Confinement &amp; Shear Wall Boundary Element Studio
/// with live GDI+ cross-section &amp; cross-tie drawing and read-only ETABS column/pier lookup.
/// </summary>
internal sealed class ConfinementWallStudioForm : Form
{
    private cSapModel? _model;
    private ToolModelPickerBar _modelBar = null!;
    private Button? _btnEtabs;
    private Button? _btnConnected;
    private readonly ComboBox _cmbKind = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
    private readonly PropertyGrid _propGrid = new() { Dock = DockStyle.Fill, ToolbarVisible = false };
    private readonly Panel _canvas = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly DataGridView _stepsGrid = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };
    private readonly Label _banner = new() { Dock = DockStyle.Top, Height = 50, BackColor = Color.FromArgb(240, 245, 251), ForeColor = Color.FromArgb(15, 58, 108), Padding = new Padding(10, 6, 10, 6), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
    private readonly EditableConfineInput _modelInput = new();
    private readonly CheckBox _reviewed = new() { AutoSize = true, Text = "I checked geometry, reinforcement, forces, signs and capacities", Margin = new Padding(6, 10, 6, 2) };
    private readonly Button _export = MakeBtn("Export Schedule / Add to Report…", Color.White, Color.FromArgb(24, 58, 93));
    private readonly Button _report = MakeBtn("Export Report (HTML/DOCX/PDF)…", Color.White, Color.FromArgb(24, 58, 93));
    private string _source = "Manual inputs. Replace the example values for your member.";
    private ConfinementResult? _last;
    private DataTable? _lastTable;

    internal ConfinementWallStudioForm(cSapModel? model)
    {
        _model = model;
        Text = "IS 13920:2016 — Column Confinement & Shear Wall Boundary Element Studio";
        Size = new Size(1280, 800);
        MinimumSize = new Size(980, 620);
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(10);

        _cmbKind.Items.AddRange([
            "Rectangular Column (IS 13920 Cl. 7)",
            "Circular Column (IS 13920 Cl. 7.6)",
            "Shear Wall & Boundary Element (Cl. 10.4)"
        ]);
        _cmbKind.SelectedIndex = 0;
        _cmbKind.SelectedIndexChanged += (_, _) =>
        {
            ApplyModeDefaults();
            _source = "Member type changed. Review all example values and retained inputs.";
            ClearResults();
        };

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 8) };
        bar.Controls.Add(new Label { Text = "Member Type:", AutoSize = true, Margin = new Padding(2, 7, 4, 2) });
        bar.Controls.Add(_cmbKind);

        var btnDesign = MakeBtn("▶ Design & Verify", Color.FromArgb(15, 76, 129), Color.White);
        var btnEtabs = MakeBtn("Read Column / Pier from ETABS…", Color.FromArgb(24, 98, 62), Color.White);
        btnEtabs.Enabled = _model != null;
        _btnEtabs = btnEtabs;
        _reviewed.CheckedChanged += (_, _) =>
        {
            btnDesign.Enabled = _reviewed.Checked;
            if (!_reviewed.Checked) ClearResults();
        };
        btnDesign.Enabled = false;
        btnDesign.Click += (_, _) => RunDesign();
        btnEtabs.Click += (_, _) => ImportFromEtabs();
        _export.Click += (_, _) => { if (_lastTable != null) ScheduleExport.Save(this, _lastTable); };
        _report.Click += (_, _) => ExportReport();
        var bbs = MakeBtn("Boundary BBS…", Color.White, Color.FromArgb(24, 58, 93));
        bbs.Click += (_, _) =>
        {
            if (_last == null) { MessageBox.Show(this, "Calculate and review the boundary first."); return; }
            using var form = new BarScheduleForm(_last.Input.MemberMark,
                [new(_last.Input.MemberMark, "Boundary hoops", "Enter verified shape and count", _last.HoopDiaMm, 1, "", "")]);
            form.ShowDialog(this);
        };
        var btnConnected=MakeBtn("Connected column trial…",Color.White,Color.FromArgb(24,58,93));btnConnected.Enabled=_model!=null;_btnConnected=btnConnected;btnConnected.Click+=(_,_)=>{if(_model!=null){using var f=new ConnectedConfinementForm(_model);f.ShowDialog(this);}};
        var options=MakeBtn("Compare hoop options…",Color.White,Color.FromArgb(24,58,93));
        options.Click+=(_,_)=>CompareOptions();
        bar.Controls.AddRange([btnEtabs, btnConnected, _reviewed, btnDesign, options, _export, _report, bbs]);

        _propGrid.SelectedObject = _modelInput;
        _propGrid.PropertyValueChanged += (_, _) => ClearResults();

        // Double-buffered GDI+ drawing panel via reflection on protected DoubleBuffered
        typeof(Panel).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(_canvas, true);
        _canvas.Paint += Canvas_Paint;
        _canvas.Resize += (_, _) => _canvas.Invalidate();

        var rightSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 320 };
        rightSplit.Panel1.Controls.Add(_canvas);
        rightSplit.Panel2.Controls.Add(_stepsGrid);

        var mainSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterDistance = 380 };
        mainSplit.Panel1.Controls.Add(_propGrid);
        mainSplit.Panel2.Controls.Add(rightSplit);

        _modelBar = new ToolModelPickerBar(_model, "Connect to any open ETABS model directly from Confinement Studio.");
        _modelBar.ModelChanged += (newModel, _, name) =>
        {
            _model = newModel;
            _source = "Model changed. Previous inputs are unverified. Read this model or review the inputs again.";
            ClearResults();
            if (_btnEtabs != null) _btnEtabs.Enabled = _model != null;
            if (_btnConnected != null) _btnConnected.Enabled = _model != null;
            _banner.Text = _model == null
                ? "Offline manual mode — enter verified section geometry and actions."
                : $"Connected to {name} — click 'Read Column / Pier from ETABS…' to import.";
        };

        Controls.Add(mainSplit);
        Controls.Add(_banner);
        Controls.Add(bar);
        Controls.Add(_modelBar);
        UiTheme.Apply(this);

        ClearResults();
    }

    private void CompareOptions()
    {
        if(_last==null||_lastTable==null){MessageBox.Show(this,"Review inputs and calculate the current trial first.");return;}
        var table=ConfinementWallEngine.HoopOptions(_last.Input);
        using var dialog=new Form{Text="All hoop options • preliminary checks",Size=new(1100,430),StartPosition=FormStartPosition.CenterParent};
        var grid=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
            MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,DataSource=table,
            AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
        var pick=new Button{Text="Use highlighted diameter for next review",AutoSize=true};
        var export=new Button{Text="Export all options…",AutoSize=true};
        var basis=new DataTable("Hoop option basis");basis.Columns.Add("Source");basis.Columns.Add("Inputs");
        basis.Rows.Add(_source,System.Text.Json.JsonSerializer.Serialize(_last.Input));
        export.Click+=(_,_)=>ScheduleExport.Save(dialog,table,basis);
        pick.Click+=(_,_)=>{
            if(grid.CurrentRow?.DataBoundItem is not DataRowView row||row["Reported mm"] is not int d||!Equals(row["Trial mm"],d))return;
            _modelInput.FixedHoopDiaMm=d;_propGrid.Refresh();ClearResults();dialog.Close();
        };
        dialog.Controls.AddRange([grid,new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Controls={pick,export}}]);
        dialog.ShowDialog(this);
    }

    private void ClearResults()
    {
        if (_reviewed.Checked)
        {
            _reviewed.Checked = false;
            return;
        }
        _last = null;
        _lastTable = null;
        _stepsGrid.DataSource = null;
        _export.Enabled = _report.Enabled = false;
        _banner.Text = _source;
        _banner.BackColor = Color.AliceBlue;
        _banner.ForeColor = Color.MidnightBlue;
        _canvas.Invalidate();
    }

    private static Button MakeBtn(string text, Color back, Color fore)
    {
        var b = new Button { Text = text, AutoSize = true, UseMnemonic = false, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore, Padding = new Padding(8, 3, 8, 3), Margin = new Padding(4, 2, 4, 2) };
        b.FlatAppearance.BorderColor = Color.LightSteelBlue;
        return b;
    }

    private void ApplyModeDefaults()
    {
        if (_cmbKind.SelectedIndex == 2)
        {
            _modelInput.MemberMark = "SW-P1";
            _modelInput.WidthBMm = 300;
            _modelInput.DepthDMm = 5000;
            _modelInput.PuMaxKN = 14500;
            _modelInput.WallMuKNm = 18500;
            _modelInput.WallWebMomentCapMuvKNm = 4500;
        }
        else if (_cmbKind.SelectedIndex == 1)
        {
            _modelInput.MemberMark = "C-RND-1";
            _modelInput.WidthBMm = 750;
            _modelInput.DepthDMm = 750;
            _modelInput.BarsAlongB = 12;
            _modelInput.PuMaxKN = 4200;
        }
        else
        {
            _modelInput.MemberMark = "C-GF-1";
            _modelInput.WidthBMm = 600;
            _modelInput.DepthDMm = 600;
            _modelInput.BarsAlongB = 4;
            _modelInput.BarsAlongD = 4;
            _modelInput.PuMaxKN = 3600;
        }
        _propGrid.Refresh();
    }

    private void RunDesign()
    {
        if (!_reviewed.Checked) return;
        try
        {
            var kind = _cmbKind.SelectedIndex switch
            {
                1 => ConfinementMemberKind.CircularColumn,
                2 => ConfinementMemberKind.ShearWallWithBoundaryElement,
                _ => ConfinementMemberKind.RectangularColumn
            };
            var inp = new ConfinementInput
            {
                MemberMark = _modelInput.MemberMark,
                Kind = kind,
                WidthBMm = _modelInput.WidthBMm,
                DepthDMm = _modelInput.DepthDMm,
                ClearHeightMm = _modelInput.ClearHeightMm,
                StoreyHeightMm = _modelInput.StoreyHeightMm,
                CoverToHoopMm = _modelInput.CoverToHoopMm,
                FckMPa = _modelInput.FckMPa,
                FyMainMPa = _modelInput.FyMainMPa,
                FyHoopMPa = _modelInput.FyHoopMPa,
                BarsAlongB = _modelInput.BarsAlongB,
                BarsAlongD = _modelInput.BarsAlongD,
                MainBarDiaMm = _modelInput.MainBarDiaMm,
                MinMainBarDiaMm = _modelInput.MinMainBarDiaMm,
                TieArrangement = _modelInput.TieArrangement,
                UsePreAmd1Caps = _modelInput.UsePreAmd1Caps,
                FullHeightConfinement = _modelInput.FullHeightConfinement,
                CircularSpiral = _modelInput.CircularSpiral,
                FixedHoopDiaMm = _modelInput.FixedHoopDiaMm==0?null:_modelInput.FixedHoopDiaMm,
                PuMaxKN = _modelInput.PuMaxKN,
                PuMinKN = _modelInput.PuMinKN,
                VuAnalysisX_KN = _modelInput.VuAnalysisX_KN,
                VuAnalysisY_KN = _modelInput.VuAnalysisY_KN,
                SumBeamMomentCapX_KNm = _modelInput.SumBeamMomentCapX_KNm,
                SumBeamMomentCapY_KNm = _modelInput.SumBeamMomentCapY_KNm,
                WallMuKNm = _modelInput.WallMuKNm,
                WallWebMomentCapMuvKNm = _modelInput.WallWebMomentCapMuvKNm,
                BoundaryElementRequiredBelow = _modelInput.BoundaryElementRequiredBelow,
                UserBoundaryLengthLbMm = _modelInput.UserBoundaryLengthLbMm > 0 ? _modelInput.UserBoundaryLengthLbMm : null
            };
            if (string.IsNullOrWhiteSpace(inp.MemberMark) || inp.WidthBMm <= 0 || inp.DepthDMm <= 0 ||
                typeof(EditableConfineInput).GetProperties().Any(p => p.GetValue(_modelInput) is double n && !double.IsFinite(n)))
                throw new InvalidDataException("Enter a member mark, positive section dimensions and finite inputs.");
            if(inp.FixedHoopDiaMm is int dia&&!inp.CandidateHoopDiasMm.Contains(dia))throw new InvalidDataException("Choose an allowed hoop option, or 0 for automatic.");
            _last = ConfinementWallEngine.Design(inp);
            string inputs = $"{inp.WidthBMm:G8} × {inp.DepthDMm:G8} mm, Pu = {inp.PuMaxKN:G8} kN, " +
                (_last.IsWall ? $"M3 = {inp.WallMuKNm:G8} kN·m" :
                    $"Vx/y = {inp.VuAnalysisX_KN:G8}/{inp.VuAnalysisY_KN:G8} kN, ΣMb x/y = {inp.SumBeamMomentCapX_KNm:G8}/{inp.SumBeamMomentCapY_KNm:G8} kN·m");
            _last = _last with { Steps = [new("Input history", _source, inputs, "User-reviewed inputs", "REVIEW"), .. _last.Steps] };
            _lastTable = ConfinementWallEngine.ToDataTable(_last);
            _stepsGrid.DataSource = _lastTable;
            SessionReportStore.RecordModuleRun("16  Columns & wall boundaries", _lastTable);

            _banner.BackColor = _last.Passed ? Color.FromArgb(230, 245, 236) : Color.FromArgb(253, 232, 232);
            _banner.ForeColor = _last.Passed ? Color.FromArgb(18, 98, 58) : Color.FromArgb(155, 28, 28);
            if (_last.IsWall)
            {
                _banner.Text = _last.BoundaryElementRequired
                    ? $"WALL {_last.Input.MemberMark} ({_last.Input.DepthDMm:F0}×{_last.Input.WidthBMm:F0}) • BE REQUIRED ({_last.WallExtremeStressMPa:F2} >= {_last.WallTriggerStressMPa:F2} MPa)  |  Lb={_last.BoundaryLengthLbMm:F0} mm, T{_last.HoopDiaMm} @ {_last.SpacingInLoMm:F0} mm  |  {_last.SteelWeightKgPerStorey:F1} kg/storey (both ends)"
                    : $"WALL {_last.Input.MemberMark} ({_last.Input.DepthDMm:F0}×{_last.Input.WidthBMm:F0}) • NO TRIGGER IN THIS PRELIMINARY SCREEN ({_last.WallExtremeStressMPa:F2} < {_last.WallTriggerStressMPa:F2} MPa)";
            }
            else
            {
                _banner.Text = $"{(_last.Passed ? "SCREEN ONLY" : "REVISE SCREEN")}  •  {_last.Input.MemberMark}  |  Hoops: T{_last.HoopDiaMm} @ {_last.SpacingInLoMm:F0} mm in l0={_last.ConfiningZoneLengthLoMm:F0} mm (outside: {_last.SpacingOutsideLoMm:F0} mm)  |  " +
                    $"h_max={_last.MaxPanelWidthHMm:F0} mm, ρs={_last.VolumetricRatioPct:F2}%, {_last.SteelWeightKgPerStorey:F1} kg/storey";
            }
            _banner.Text="PRELIMINARY — NO DESIGN APPROVAL | "+_banner.Text;
            _canvas.Invalidate();
            _export.Enabled = _report.Enabled = true;
        }
        catch (Exception ex)
        {
            ClearResults();
            _banner.Text = "Error: " + ex.Message;
        }
    }

    private void ImportFromEtabs()
    {
        if (_model == null) return;
        ClearResults();
        try
        {
            string file = _model.GetModelFilename(true);
            var display = _model.GetPresentUnits();
            void CheckSession()
            {
                if (_model.GetModelFilename(true) != file || _model.GetPresentUnits() != display)
                    throw new InvalidDataException("The ETABS file or units changed. Repeat the import.");
            }
            if (_cmbKind.SelectedIndex < 2)
            {
                if (ColumnPicker.Select(this, _model) is { } col)
                {
                    CheckSession();
                    _cmbKind.SelectedIndex = col.Round ? 1 : 0;
                    _modelInput.MemberMark = col.Mark;
                    _modelInput.WidthBMm = col.WidthMm;
                    _modelInput.DepthDMm = col.DepthMm;
                    _source = $"{Path.GetFileName(file)} • {col.Mark} • imported section dimensions only. " +
                        "Check the manual heights, materials, bars, forces and beam moment capacities. These may still be example values.";
                }
            }
            else
            {
                if (!_model.GetModelIsLocked()) throw new InvalidOperationException("Run ETABS analysis before reading pier forces.");
                var tbl = AnalysisTables.Read(_model, "Pier Forces");
                var selected = PickPier(this, tbl, display);
                if (selected == null) return;
                CheckSession();
                if (!_model.GetModelIsLocked()) throw new InvalidDataException("ETABS results changed. Repeat the import.");
                var action = LoadStudies.PierAction(selected, display);
                _modelInput.MemberMark = action.Mark;
                _modelInput.PuMaxKN = action.Compression;
                _modelInput.WallMuKNm = action.Moment;
                _source = $"{Path.GetFileName(file)} • {action.Source}. Check the manual geometry, bars and web capacity.";
            }
            _propGrid.Refresh();
            ClearResults();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    internal static DataRow? PickPier(IWin32Window owner, DataTable rows, eUnits display)
    {
        using var dialog = new Form { Text = $"Pier forces • {display}", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(1100, 520), ShowInTaskbar = false };
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, MultiSelect = false, RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoGenerateColumns = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
        };
        foreach (string key in new[] { "Story", "Pier", "OutputCase", "CaseType", "Location", "StepType", "StepNumber", "StepLabel", "P", "M3" })
            if (rows.Columns[key] is { } col)
                grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = key,
                    HeaderText = $"{key} {col.ExtendedProperties["unit"]}".Trim(), SortMode = DataGridViewColumnSortMode.Automatic });
        grid.DataSource = rows;
        var use = new Button { Text = "Use selected −P and M3", AutoSize = true, Enabled = false, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        bar.Controls.AddRange([use, cancel]);
        dialog.Controls.AddRange([grid, bar, new Label { Dock = DockStyle.Top, Height = 48, Padding = new Padding(6),
            Text = "Select one concurrent result. ETABS signs are shown. The design input uses positive compression (−P) and signed M3. " +
                   "Verify local axes and case type. Envelopes and spectrum peaks are unsuitable." }]);
        dialog.CancelButton = cancel;
        grid.SelectionChanged += (_, _) => use.Enabled = grid.SelectedRows.Count == 1;
        dialog.Shown += (_, _) => grid.ClearSelection();
        return dialog.ShowDialog(owner) == DialogResult.OK && grid.SelectedRows.Count == 1 &&
            grid.SelectedRows[0].DataBoundItem is DataRowView item ? item.Row : null;
    }

    private void ExportReport()
    {
        if (_last == null) return;
        using var dlg = new SaveFileDialog { Filter = "HTML Report (*.html)|*.html|Word (*.docx)|*.docx|PDF (*.pdf)|*.pdf", FileName = $"IS13920-{_last.Input.MemberMark}" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        string html = ConfinementWallEngine.BuildHtmlReport(_last);
        if (Path.GetExtension(dlg.FileName).Equals(".html", StringComparison.OrdinalIgnoreCase))
            File.WriteAllText(dlg.FileName, html, new UTF8Encoding(false));
        else
            WordReportExporter.Save(dlg.FileName, html);
        MessageBox.Show(this, "Saved report.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void Canvas_Paint(object? sender, PaintEventArgs e)
    {
        if (_last == null) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);

        int w = _canvas.ClientSize.Width, h = _canvas.ClientSize.Height;
        if (w < 120 || h < 120) return;

        using var concBrush = new SolidBrush(Color.FromArgb(236, 240, 244));
        using var beBrush = new SolidBrush(Color.FromArgb(255, 242, 212));
        using var borderPen = new Pen(Color.FromArgb(40, 56, 76), 2f);
        using var hoopPen = new Pen(Color.FromArgb(15, 92, 168), 2.2f);
        using var tiePen = new Pen(Color.FromArgb(190, 48, 48), 1.6f);
        using var barBrush = new SolidBrush(Color.FromArgb(28, 34, 42));
        using var lblFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        using var txtBrush = new SolidBrush(Color.FromArgb(24, 46, 72));

        double secW = _last.IsWall ? _last.Input.DepthDMm : _last.Input.WidthBMm;
        double secH = _last.IsWall ? _last.Input.WidthBMm : _last.Input.DepthDMm;
        if (_last.Input.Kind == ConfinementMemberKind.CircularColumn) secW = secH = _last.Input.DepthDMm;

        float scale = (float)Math.Min((w - 110) / Math.Max(1.0, secW), (h - 70) / Math.Max(1.0, secH));
        float ox = (w - (float)secW * scale) / 2f;
        float oy = (h - (float)secH * scale) / 2f + 8;

        if (_last.Input.Kind == ConfinementMemberKind.CircularColumn)
        {
            float dPx = (float)secW * scale;
            float cPx = (float)_last.Input.CoverToHoopMm * scale;
            g.FillEllipse(concBrush, ox, oy, dPx, dPx);
            g.DrawEllipse(borderPen, ox, oy, dPx, dPx);
            g.DrawEllipse(hoopPen, ox + cPx, oy + cPx, dPx - 2 * cPx, dPx - 2 * cPx);
            int nb = Math.Max(6, _last.Input.BarsAlongB);
            float rBar = dPx / 2f - cPx - (float)(_last.HoopDiaMm + _last.Input.MainBarDiaMm / 2.0) * scale;
            float br = Math.Max(3.5f, (float)(_last.Input.MainBarDiaMm / 2.0) * scale);
            for (int i = 0; i < nb; i++)
            {
                double ang = 2 * Math.PI * i / nb;
                float bx = ox + dPx / 2f + rBar * (float)Math.Cos(ang);
                float by = oy + dPx / 2f + rBar * (float)Math.Sin(ang);
                g.FillEllipse(barBrush, bx - br, by - br, 2 * br, 2 * br);
            }
            g.DrawString($"D = {secW:F0} mm  •  {nb}-T{_last.Input.MainBarDiaMm}  •  T{_last.HoopDiaMm} @ {_last.SpacingInLoMm:F0} mm", lblFont, txtBrush, 12, 8);
            return;
        }

        float rw = (float)secW * scale, rh = (float)secH * scale;
        g.FillRectangle(concBrush, ox, oy, rw, rh);
        g.DrawRectangle(borderPen, ox, oy, rw, rh);

        if (_last.IsWall)
        {
            if (_last.BoundaryElementRequired && _last.BoundaryLengthLbMm > 0)
            {
                float lbPx = (float)_last.BoundaryLengthLbMm * scale;
                g.FillRectangle(beBrush, ox, oy, lbPx, rh);
                g.FillRectangle(beBrush, ox + rw - lbPx, oy, lbPx, rh);
                g.DrawRectangle(hoopPen, ox + 2, oy + 2, Math.Max(4, lbPx - 4), Math.Max(4, rh - 4));
                g.DrawRectangle(hoopPen, ox + rw - lbPx + 2, oy + 2, Math.Max(4, lbPx - 4), Math.Max(4, rh - 4));
                g.DrawString($"Wall Lw={secW:F0} × t={secH:F0} mm  •  Shaded Boundary Elements Lb={_last.BoundaryLengthLbMm:F0} mm each end  •  T{_last.HoopDiaMm} @ {_last.SpacingInLoMm:F0} mm", lblFont, txtBrush, 12, 8);
            }
            else
            {
                g.DrawString($"Wall Lw={secW:F0} × t={secH:F0} mm  •  No Special Boundary Element Required", lblFont, txtBrush, 12, 8);
            }
            return;
        }

        // Rectangular Column: draw perimeter hoop, longitudinal bars, and restrained cross-ties
        float cPxR = (float)_last.Input.CoverToHoopMm * scale;
        g.DrawRectangle(hoopPen, ox + cPxR, oy + cPxR, rw - 2 * cPxR, rh - 2 * cPxR);

        int nB = Math.Max(2, _last.Input.BarsAlongB), nD = Math.Max(2, _last.Input.BarsAlongD);
        float inset = (float)(_last.Input.CoverToHoopMm + _last.HoopDiaMm + _last.Input.MainBarDiaMm / 2.0) * scale;
        float brR = Math.Max(3.5f, (float)(_last.Input.MainBarDiaMm / 2.0) * scale);

        float XPos(int i) => ox + inset + (rw - 2 * inset) * i / Math.Max(1, nB - 1);
        float YPos(int j) => oy + inset + (rh - 2 * inset) * j / Math.Max(1, nD - 1);

        // Draw cross-ties for restrained intermediate bars
        for (int i = 1; i < nB - 1; i++)
            if (i < _last.RestrainedAlongB.Length && _last.RestrainedAlongB[i])
                g.DrawLine(tiePen, XPos(i), oy + cPxR, XPos(i), oy + rh - cPxR);
        for (int j = 1; j < nD - 1; j++)
            if (j < _last.RestrainedAlongD.Length && _last.RestrainedAlongD[j])
                g.DrawLine(tiePen, ox + cPxR, YPos(j), ox + rw - cPxR, YPos(j));

        // Draw longitudinal bars
        for (int i = 0; i < nB; i++)
        {
            g.FillEllipse(barBrush, XPos(i) - brR, YPos(0) - brR, 2 * brR, 2 * brR);
            g.FillEllipse(barBrush, XPos(i) - brR, YPos(nD - 1) - brR, 2 * brR, 2 * brR);
        }
        for (int j = 1; j < nD - 1; j++)
        {
            g.FillEllipse(barBrush, XPos(0) - brR, YPos(j) - brR, 2 * brR, 2 * brR);
            g.FillEllipse(barBrush, XPos(nB - 1) - brR, YPos(j) - brR, 2 * brR, 2 * brR);
        }

        g.DrawString($"B×D = {secW:F0}×{secH:F0} mm  •  T{_last.HoopDiaMm} @ {_last.SpacingInLoMm:F0} mm (Legs {_last.LegsAlongD}×{_last.LegsAlongB}, max h={_last.MaxPanelWidthHMm:F0} mm)", lblFont, txtBrush, 12, 8);
    }

    private sealed class EditableConfineInput
    {
        [Category("1. Geometry")] public string MemberMark { get; set; } = "C-GF-1";
        [Category("1. Geometry"), Description("Column width B or Wall thickness tw (mm)")] public double WidthBMm { get; set; } = 600;
        [Category("1. Geometry"), Description("Column depth D / Diameter or Wall length Lw (mm)")] public double DepthDMm { get; set; } = 600;
        [Category("1. Geometry")] public double ClearHeightMm { get; set; } = 3200;
        [Category("1. Geometry")] public double StoreyHeightMm { get; set; } = 3600;
        [Category("1. Geometry")] public double CoverToHoopMm { get; set; } = 40;

        [Category("2. Materials & Bars")] public double FckMPa { get; set; } = 35;
        [Category("2. Materials & Bars")] public double FyMainMPa { get; set; } = 500;
        [Category("2. Materials & Bars"),Description("0 for automatic, or one of the values in Compare hoop options.")] public int FixedHoopDiaMm {get;set;}
        [Category("2. Materials & Bars")] public double FyHoopMPa { get; set; } = 500;
        [Category("2. Materials & Bars"), Description("Bars along B (or total bars for Circular)")] public int BarsAlongB { get; set; } = 4;
        [Category("2. Materials & Bars")] public int BarsAlongD { get; set; } = 4;
        [Category("2. Materials & Bars")] public int MainBarDiaMm { get; set; } = 20;
        [Category("2. Materials & Bars")] public int MinMainBarDiaMm { get; set; } = 20;
        [Category("2. Materials & Bars")] public CrossTieArrangement TieArrangement { get; set; } = CrossTieArrangement.CornersAndAlternate;
        [Category("2. Materials & Bars")] public bool UsePreAmd1Caps { get; set; } = false;
        [Category("2. Materials & Bars")] public bool FullHeightConfinement { get; set; } = false;
        [Category("2. Materials & Bars")] public bool CircularSpiral { get; set; } = false;

        [Category("3. Column Forces & Capacity Shear")] public double PuMaxKN { get; set; } = 3600;
        [Category("3. Column Forces & Capacity Shear")] public double PuMinKN { get; set; } = 1200;
        [Category("3. Column Forces & Capacity Shear")] public double VuAnalysisX_KN { get; set; } = 240;
        [Category("3. Column Forces & Capacity Shear")] public double VuAnalysisY_KN { get; set; } = 180;
        [Category("3. Column Forces & Capacity Shear")] public double SumBeamMomentCapX_KNm { get; set; } = 420;
        [Category("3. Column Forces & Capacity Shear")] public double SumBeamMomentCapY_KNm { get; set; } = 360;

        [Category("4. Shear Wall Boundary Element")] public double WallMuKNm { get; set; } = 18500;
        [Category("4. Shear Wall Boundary Element")] public double WallWebMomentCapMuvKNm { get; set; } = 4500;
        [Category("4. Shear Wall Boundary Element"), Description("True if BE was required at storey below (0.15*fck rule)")] public bool BoundaryElementRequiredBelow { get; set; } = false;
        [Category("4. Shear Wall Boundary Element"), Description("0 = auto-size smallest Lb")] public double UserBoundaryLengthLbMm { get; set; } = 0;
    }
}
