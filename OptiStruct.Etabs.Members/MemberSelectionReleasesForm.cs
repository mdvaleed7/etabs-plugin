using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using ETABSv1;

namespace CSiNET8PluginExample1
{
    internal sealed class MemberSelectionReleasesForm : Form
    {
        private readonly FrameReleaseService _service;
        private readonly ComboBox _storyFilter = new();
        private readonly ComboBox _typeFilter = new();
        private readonly ComboBox _mode = new();
        private readonly DataGridView _grid = new();
        private readonly CheckBox[] _iEnd = new CheckBox[6];
        private readonly CheckBox[] _jEnd = new CheckBox[6];
        private readonly Label _status = new() { Text = "Ready." };
        private HashSet<(string Frame, string End)> _secondary = [];
        private bool _onlySecondary;
        private Dictionary<(string Frame,string End),GeometricTopologyAnalyzer.EndEvidence> _secondaryReasons = [];
        private List<FrameReleaseMember> _members = new();
        private ReportSource? _readSource;

        private static readonly string[] DofNames = ["U1", "U2", "U3", "R1", "R2/M2", "R3/M3"];

        public MemberSelectionReleasesForm(cSapModel sapModel)
        {
            _service = new FrameReleaseService(sapModel);
            Text = "Member Selection & Releases";
            Width = 1120;
            Height = 720;
            MinimumSize = new Size(900, 580);
            StartPosition = FormStartPosition.CenterParent;

            BuildUi();
            if (sapModel != null) RefreshMembers();
            else _status.Text = "Not attached to a live ETABS model.";
        }

        private void BuildUi()
        {
            var top = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(8),
                WrapContents = true
            };
            top.Controls.Add(new Label { Text = "Story", AutoSize = true, Margin = new Padding(4, 8, 3, 0) });
            _storyFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            _storyFilter.Width = 180;
            _storyFilter.SelectedIndexChanged += StoryFilterChanged;
            top.Controls.Add(_storyFilter);

            top.Controls.Add(new Label { Text = "Member type", AutoSize = true, Margin = new Padding(12, 8, 3, 0) });
            _typeFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            _typeFilter.Width = 130;
            _typeFilter.Items.AddRange(["All", "Beam", "Column", "Brace", "Other", "Null"]);
            _typeFilter.SelectedIndex = 0;
            _typeFilter.SelectedIndexChanged += (s, e) => PopulateGrid();
            top.Controls.Add(_typeFilter);

            var refresh = new Button { Text = "Refresh from ETABS", AutoSize = true };
            refresh.Click += (s, e) => RefreshMembers();
            top.Controls.Add(refresh);

            var select = new Button { Text = "Add checked to ETABS selection", AutoSize = true };
            select.Click += (s, e) => SelectCheckedInEtabs();
            top.Controls.Add(select);
            var screen = new Button { Text = "Find secondary candidates", AutoSize = true };
            screen.Click += (_, _) =>
            {
                try
                {
                    UseWaitCursor = true;
                    _secondary.Clear(); _onlySecondary = true; PopulateGrid();
                    if (_readSource == null || _readSource != _service.Source()) throw new InvalidOperationException("Model changed; refresh first.");
                    var fresh = _service.ReadMembers();
                    if (fresh.Count != _members.Count || !fresh.Zip(_members).All(p=>ReleasePreview.Same(p.First,p.Second))) throw new InvalidOperationException("Member roster changed; refresh first.");
                    _secondary = _service.ReviewEnds(fresh,out _secondaryReasons);
                    if (_readSource != _service.Source()) { _secondary.Clear(); throw new InvalidOperationException("Model changed during review."); }
                    _typeFilter.SelectedItem = "Beam";
                    PopulateGrid();
                    _status.Text = $"{_secondary.Select(x=>x.Frame).Distinct().Count()} candidate members / {_secondary.Count} I/J ends; each shown end traced to lower-column supports. Review only; no selection or release changed.";
                }
                catch (Exception ex) { _secondary.Clear(); PopulateGrid(); _status.Text = ex.Message; }
                finally { UseWaitCursor = false; }
            };
            var group = new TextBox { PlaceholderText = "New ETABS group", Width = 160 };
            var create = new Button { Text = "Group checked…", AutoSize = true };
            create.Click += (_, _) =>
            {
                string target = group.Text.Trim();
                var names = CheckedNames();
                if (names.Count == 0 || target.Length == 0) { _status.Text = "Enter a group name and check frames."; return; }
                if (MessageBox.Show(this, $"Create group {target} for {names.Count} frames? Partial assignments may remain on failure.",
                    "Confirm new ETABS group", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                try
                {
                    _service.CreateGroup(target, names);
                    _status.Text = $"Verified {names.Count} frame assignments to {target}.";
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Group assignment"); }
            };
            var showAll = new Button { Text = "Show all members", AutoSize = true };
            showAll.Click += (_, _) =>
            {
                _onlySecondary = false;
                _typeFilter.SelectedIndex = 0;
                if (_storyFilter.Items.Count > 0) _storyFilter.SelectedIndex = 0;
                PopulateGrid();
            };
            var checkCandidates = new Button { Text = "Check visible candidates only", AutoSize = true };
            checkCandidates.Click += (_,_) => { if(!_onlySecondary){ _status.Text="Run secondary review first."; return; } foreach(DataGridViewRow row in _grid.Rows) row.Cells["Apply"].Value = row.Tag is string id && GeometricTopologyAnalyzer.IsCandidate(_secondary,id); _status.Text="Checked visible candidates in grid only; no ETABS selection changed."; };
            top.Controls.AddRange([screen, checkCandidates, showAll, group, create]);

            _grid.Dock = DockStyle.Fill;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.RowHeadersVisible = false;
            _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Apply", HeaderText = "Review", FillWeight = 45 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "ETABS name", ReadOnly = true, FillWeight = 75 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Label", HeaderText = "Label", ReadOnly = true, FillWeight = 55 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Story", HeaderText = "Story", ReadOnly = true, FillWeight = 70 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Type", HeaderText = "Type", ReadOnly = true, FillWeight = 55 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Section", HeaderText = "Section", ReadOnly = true, FillWeight = 70 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IEnd", HeaderText = "I-end releases", ReadOnly = true, FillWeight = 100 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "JEnd", HeaderText = "J-end releases", ReadOnly = true, FillWeight = 100 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Status", ReadOnly = true, FillWeight = 100 });
            _grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };

            var bottom = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                ColumnCount = 3,
                RowCount = 2,
                Padding = new Padding(8, 6, 8, 6)
            };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var localAxisNote = new Label
            {
                Text = "Release flags use member local axes. Secondary preview: choose M2/M3; only detected I/J ends are affected.",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(2, 0, 2, 6)
            };
            bottom.Controls.Add(localAxisNote, 0, 0);
            bottom.SetColumnSpan(localAxisNote, 3);

            var iGroup = MakeDofGroup("I end", _iEnd);
            var jGroup = MakeDofGroup("J end", _jEnd);
            bottom.Controls.Add(iGroup, 0, 1);
            bottom.Controls.Add(jGroup, 1, 1);

            var actionBox = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                Padding = new Padding(6, 4, 0, 0)
            };

            var pinBrace = new Button { Text = "Pin braces: M2 + M3 both ends", AutoSize = true, MinimumSize = new Size(240, 30), Margin = new Padding(0, 0, 0, 6) };
            pinBrace.Click += (s, e) =>
            {
                _typeFilter.SelectedItem = "Brace";
                for (int i = 0; i < 6; i++) { _iEnd[i].Checked = false; _jEnd[i].Checked = false; }
                _iEnd[4].Checked = _iEnd[5].Checked = true;
                _jEnd[4].Checked = _jEnd[5].Checked = true;
                _mode.SelectedIndex = 1;
                _status.Text = "Preset loaded. Check the brace rows to change, then click Preview & Apply Releases.";
            };
            actionBox.Controls.Add(pinBrace);

            _mode.DropDownStyle = ComboBoxStyle.DropDownList;
            _mode.Items.AddRange(["Add checked releases", "Replace end release pattern"]);
            _mode.SelectedIndex = 0;
            _mode.Width = 240;
            _mode.Margin = new Padding(0, 0, 0, 8);
            actionBox.Controls.Add(_mode);

            var applyRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0) };
            var apply = new Button
            {
                Text = "Preview & Apply Releases…",
                AutoSize = true,
                MinimumSize = new Size(160, 32),
                BackColor = UiTheme.PrimaryBlue,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Margin = new Padding(0, 0, 6, 4)
            };
            apply.Click += (s, e) => ApplyChecked(clear: false);
            applyRow.Controls.Add(apply);

            var clear = new Button
            {
                Text = "Preview & Clear…",
                AutoSize = true,
                MinimumSize = new Size(110, 32),
                Margin = new Padding(0, 0, 0, 4)
            };
            clear.Click += (s, e) => ApplyChecked(clear: true);
            applyRow.Controls.Add(clear);
            actionBox.Controls.Add(applyRow);
            bottom.Controls.Add(actionBox, 2, 1);

            _status.AutoSize = false;
            _status.Dock = DockStyle.Bottom;
            _status.Height = 26;
            _status.TextAlign = ContentAlignment.MiddleLeft;

            Controls.Add(_grid);
            Controls.Add(bottom);
            Controls.Add(_status);
            Controls.Add(top);
            UiTheme.Apply(this);
        }

        private static GroupBox MakeDofGroup(string title, CheckBox[] checks)
        {
            var group = new GroupBox { Text = title, Dock = DockStyle.Fill, MinimumSize = new Size(250, 108), Padding = new Padding(6) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2 };
            for (int c = 0; c < 3; c++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            for (int r = 0; r < 2; r++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            for (int i = 0; i < checks.Length; i++)
            {
                checks[i] = new CheckBox
                {
                    Text = DofNames[i],
                    AutoSize = true,
                    Anchor = AnchorStyles.Left
                };
                grid.Controls.Add(checks[i], i % 3, i / 3);
            }
            group.Controls.Add(grid);
            return group;
        }

        private void RefreshMembers()
        {
            _secondary.Clear(); _onlySecondary=false;
            try
            {
                UseWaitCursor = true;
                _readSource = null;
                _members.Clear(); _grid.Rows.Clear();
                var before = _service.Source();
                _members = _service.ReadMembers();
                if (before != _service.Source()) throw new InvalidOperationException("Model changed during frame refresh.");
                _readSource = before;
                var previousStory = _storyFilter.SelectedItem?.ToString();
                _storyFilter.Items.Clear();
                _storyFilter.Items.Add("All stories");
                foreach (var story in _members.Select(x => x.Story).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    _storyFilter.Items.Add(story);
                _storyFilter.SelectedIndex = previousStory is not null && _storyFilter.Items.Contains(previousStory)
                    ? _storyFilter.Items.IndexOf(previousStory)
                    : 0;
                PopulateGrid();
                _status.Text = $"Loaded {_members.Count} frame objects. No model edits were made.";
            }
            catch (Exception ex)
            {
                _members.Clear(); _grid.Rows.Clear(); _readSource = null;
                _status.Text = "Could not read the ETABS frame list.";
                MessageBox.Show(this, ex.Message, "Member Selection & Releases", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { UseWaitCursor = false; }
        }

        private void StoryFilterChanged(object? sender, EventArgs e) => PopulateGrid();

        private void PopulateGrid()
        {
            if (_grid.Columns.Count == 0) return;
            var story = _storyFilter.SelectedItem?.ToString();
            var type = _typeFilter.SelectedItem?.ToString() ?? "All";
            _grid.Rows.Clear();
            foreach (var member in _members)
            {
                if (story is not null && story != "All stories" &&
                    !string.Equals(member.Story, story, StringComparison.OrdinalIgnoreCase)) continue;
                if (type != "All" && !string.Equals(member.Orientation.ToString(), type, StringComparison.OrdinalIgnoreCase)) continue;
                if (_onlySecondary && !GeometricTopologyAnalyzer.IsCandidate(_secondary,member.Name)) continue;
                int row = _grid.Rows.Add(false, member.Name, member.Label, member.Story,
                    member.Orientation, member.Section, FormatReleases(member.IEnd), FormatReleases(member.JEnd),
                    string.Join(" ", new[] { "I", "J" }.Where(end => _secondary.Contains((member.Name, end)))
                        .Select(end => _secondaryReasons.TryGetValue((member.Name,end),out var why) ? $"Review {end} joint {why.Joint} -> anchors {why.AnchorA}, {why.AnchorB}" : $"Review {end}")));
                _grid.Rows[row].Tag = member.Name;
            }
            _status.Text = _onlySecondary ? $"Showing {_grid.Rows.Count} reviewed secondary candidates only. No ETABS selection changed." : $"Showing {_grid.Rows.Count} frame objects.";
        }

        private void SelectCheckedInEtabs()
        {
            var names = CheckedNames();
            if (names.Count == 0) { _status.Text = "Check one or more rows first."; return; }
            try
            {
                if(_readSource==null || _readSource!=_service.Source())throw new InvalidOperationException("Model changed; refresh first.");
                var live=_service.ReadMembers().ToDictionary(m=>m.Name,StringComparer.Ordinal);
                var old=_members.ToDictionary(m=>m.Name,StringComparer.Ordinal);
                if(names.Any(n=>!old.TryGetValue(n,out var prev)||!live.TryGetValue(n,out var cur)||!ReleasePreview.Same(prev,cur)))
                    throw new InvalidOperationException("Checked member identity changed; refresh first.");
                if(_onlySecondary)
                {
                    var now=_service.ReviewEnds(live.Values.ToList());
                    if(names.Any(n=>!GeometricTopologyAnalyzer.IsCandidate(_secondary,n)||!new[]{"I","J"}.All(e=>_secondary.Contains((n,e))==now.Contains((n,e)))))
                        throw new InvalidOperationException("Secondary candidate no longer supported; refresh first.");
                }
                if(_readSource!=_service.Source())throw new InvalidOperationException("Model changed before selection.");
                int selected = 0, failed = 0;
                foreach (string name in names)
                {
                    if (_service.Select(name) == 0) selected++; else failed++;
                }
                _status.Text = $"Added {selected} members to ETABS graphical selection; {failed} failed. Previous ETABS selection retained; no release edit.";
            }
            catch(Exception ex){_status.Text=ex.Message;}
        }
        private void ApplyChecked(bool clear)
        {
            var names = CheckedNames();
            if (names.Count == 0) { _status.Text = "Check one or more rows first."; return; }

            bool[] iPattern = _iEnd.Select(x => x.Checked).ToArray();
            bool[] jPattern = _jEnd.Select(x => x.Checked).ToArray();
            if (!clear && !iPattern.Any(x => x) && !jPattern.Any(x => x))
            {
                _status.Text = "Choose at least one release DOF, or use Preview clear.";
                return;
            }

            try
            {
                if (_readSource == null || _readSource != _service.Source())
                    throw new InvalidOperationException("Stale model identity or units. Refresh before preview.");
                var fresh = _service.ReadMembers().ToDictionary(m => m.Name, StringComparer.Ordinal);
                var captured = _members.ToDictionary(m => m.Name, StringComparer.Ordinal);
                var lines = new List<string>();
                var plan = new List<(FrameReleaseMember Member,bool[] I,bool[] J)>();
                var liveCandidates = _onlySecondary ? _service.ReviewEnds(fresh.Values.ToList()) : null;
                if(_onlySecondary && (!clear && iPattern.Take(4).Concat(jPattern.Take(4)).Any(x=>x))) throw new InvalidOperationException("Secondary moment preview accepts only engineer-confirmed local M2/M3.");
                foreach (string name in names)
                {
                    if(!fresh.TryGetValue(name,out var live) || !captured.TryGetValue(name,out var prior) ||
                       !ReleasePreview.Same(prior,live))
                        throw new InvalidOperationException($"Stale frame or releases: {name}. Refresh.");
                    var mode=clear ? ReleaseEdit.Clear : _mode.SelectedIndex==0 ? ReleaseEdit.Add : ReleaseEdit.Replace;
                    bool ci=_secondary.Contains((name,"I")),cj=_secondary.Contains((name,"J"));
                    if(_onlySecondary && (liveCandidates==null||ci!=liveCandidates.Contains((name,"I"))||cj!=liveCandidates.Contains((name,"J"))))
                        throw new InvalidOperationException($"Secondary I/J evidence changed for {name}; refresh first.");
                    // The chosen physical local component (M2/M3) applies only to detected I/J ends.
                    var (i,j) = _onlySecondary
                        ? ReleasePreview.BuildSecondary(live,ci,cj,iPattern[4]||jPattern[4],iPattern[5]||jPattern[5],mode)
                        : ReleasePreview.Build(live,iPattern,jPattern,mode);
                    ReleasePreview.ValidateAssignment(i,j);
                    plan.Add((live,i,j));
                    string why=_onlySecondary ? $" | Applicable ends: {(ci?"I ":"")}{(cj?"J":"")}; local axes rotation {live.LocalAxesDegrees} deg; only chosen local moments, other DOFs preserved." : "";
                    lines.Add($"{name} [{live.Story}/{live.Label}] I joint {live.IPoint}: {FormatReleases(live.IEnd)} -> {FormatReleases(i)}; J joint {live.JPoint}: {FormatReleases(live.JEnd)} -> {FormatReleases(j)}{why}");
                }
                if (_readSource != _service.Source()) throw new InvalidOperationException("Model changed during preview.");
                _status.Text = $"Release preview: {lines.Count} frames. Structural stability requires review.";
                using var dialog = new Form { Text="Review release assignments", Size=new Size(850,520), StartPosition=FormStartPosition.CenterParent, MinimizeBox=false };
                var details = new TextBox { Multiline=true, ReadOnly=true, ScrollBars=ScrollBars.Both, WordWrap=false, Dock=DockStyle.Fill,
                    Text=string.Join(Environment.NewLine,lines)+"\r\n\r\nReview local axes, load paths and stability before applying. ETABS must already be unlocked." };
                var buttons = new FlowLayoutPanel { Dock=DockStyle.Bottom, AutoSize=true, Padding=new Padding(8) };
                var apply = new Button { Text="Apply to ETABS…", AutoSize=true, DialogResult=DialogResult.Yes };
                var cancel = new Button { Text="Cancel", AutoSize=true, DialogResult=DialogResult.Cancel };
                buttons.Controls.AddRange([apply,cancel]);dialog.Controls.Add(details);dialog.Controls.Add(buttons);dialog.CancelButton=cancel;
                if(dialog.ShowDialog(this)!=DialogResult.Yes)return;
                if(_service.IsLocked())throw new InvalidOperationException("ETABS is locked. No changes made. Review and unlock it explicitly before retrying.");
                if(MessageBox.Show(this,$"Apply the reviewed release patterns to {plan.Count} frames? This can change structural stability. Partial changes may remain on failure. No save or analysis will be run.",
                    "Confirm ETABS release assignments",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                int completed=0;
                try{
                    foreach(var item in plan){_service.WriteReleases(item.Member,item.I,item.J,_readSource);completed++;}
                }catch(Exception ex){throw new InvalidOperationException($"Stopped after {completed} verified assignments. The current frame may have changed; inspect ETABS before retrying. {ex.Message}",ex);}
                _status.Text=$"Verified {completed} release assignments. Refresh before further changes; analysis and stability review remain required.";
                RefreshMembers();
            }
            catch(Exception ex)
            {
                _status.Text = "Release operation stopped. Inspect ETABS if an assignment was attempted.";
                MessageBox.Show(this,ex.Message,"Member release preview",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
        private List<string> CheckedNames() =>
            _grid.Rows.Cast<DataGridViewRow>()
                .Where(row => Equals(row.Cells["Apply"].Value, true))
                .Select(row => row.Cells["Name"].Value?.ToString() ?? "")
                .Where(name => name.Length > 0)
                .ToList();

        private static string FormatReleases(bool[] releases)
        {
            var names = Enumerable.Range(0, Math.Min(releases.Length, DofNames.Length))
                .Where(i => releases[i]).Select(i => DofNames[i]);
            var text = string.Join(", ", names);
            return text.Length == 0 ? "—" : text;
        }
    }

    internal enum ReleaseEdit { Add, Replace, Clear }

    internal sealed class FrameReleaseMember
    {
        public string Name { get; init; } = "";
        public string Label { get; init; } = "";
        public string Story { get; init; } = "";
        public string Section { get; init; } = "";
        public eFrameDesignOrientation Orientation { get; init; }
        public bool[] IEnd { get; init; } = new bool[6];
        public bool[] JEnd { get; init; } = new bool[6];
        public double[] IValues { get; init; } = new double[6];
        public double[] JValues { get; init; } = new double[6];
        public string IPoint { get; init; } = "";
        public string JPoint { get; init; } = "";
        public double? LocalAxesDegrees { get; init; }
        public bool AdvancedAxes { get; init; }
    }

    internal sealed class FrameReleaseService
    {
        private readonly cSapModel _model;
        private static readonly int DofCount = 6;

        public FrameReleaseService(cSapModel model) => _model = model;

        public void CreateGroup(string name, List<string> frames)
        {
            int count = 0;
            string[] groups = [];
            if (IsLocked() || _model.GroupDef.GetNameList(ref count, ref groups) != 0 ||
                (groups?.Length ?? 0) != count || (groups ?? []).Contains(name, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("Use a new group name and a verified unlocked model.");
            if (_model.GroupDef.SetGroup(name) != 0) throw new InvalidOperationException("ETABS rejected the new group.");
            foreach (var frame in frames)
            {
                if (_model.FrameObj.SetGroupAssign(frame, name) != 0 ||
                    _model.FrameObj.GetGroupAssign(frame, ref count, ref groups) != 0 ||
                    groups?.Length != count || !groups.Contains(name, StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Stopped at {frame}. Review the partial group in ETABS.");
            }
        }

        public HashSet<(string Frame, string End)> ReviewEnds(List<FrameReleaseMember> members) => ReviewEnds(members,out _);
        public HashSet<(string Frame, string End)> ReviewEnds(List<FrameReleaseMember> members,out Dictionary<(string Frame,string End),GeometricTopologyAnalyzer.EndEvidence> evidence)
        {
            var geometry = new GeometricTopologyAnalyzer(_model, GravityUnits.From(_model.GetPresentUnits()));
            var beams = new List<(string, GeometricTopologyAnalyzer.Point, GeometricTopologyAnalyzer.Point)>();
            var supports = new HashSet<string>(StringComparer.Ordinal);
            var unloadedOrTransfer = new HashSet<string>(StringComparer.Ordinal);
            var uncertain = new HashSet<string>(StringComparer.Ordinal);
            var directTerminal = new HashSet<string>(StringComparer.Ordinal);
            var stories = new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
            var frames = BulkRead.Frames(_model);
            foreach (var m in members)
            {
                string a = "", b = "";
                if (frames?.GetValueOrDefault(m.Name) is { } known) (a, b) = (known.I, known.J);
                else if (_model.FrameObj.GetPoints(m.Name, ref a, ref b) != 0) a = "";
                if (a!=m.IPoint || b!=m.JPoint)
                    throw new InvalidOperationException($"Cannot verify current joints for {m.Name}.");
                var pa=geometry.ReadPoint(a);var pb=geometry.ReadPoint(b);
                if(m.Orientation==eFrameDesignOrientation.Column)
                {
                    // A column ending below the joint supplies a geometric support candidate;
                    // a column beginning above alone may be a transfer load and must not be assumed bearing.
                    if(Math.Abs(pa.Z-pb.Z)<=.001||pa.Distance(pb)>.001){uncertain.Add(a);uncertain.Add(b);continue;}
                    supports.Add(pa.Z>pb.Z?a:b);unloadedOrTransfer.Add(pa.Z>pb.Z?b:a);
                }
                else if(m.Orientation==eFrameDesignOrientation.Beam)
                {
                    beams.Add((m.Name,pa,pb));
                    foreach(string id in new[]{a,b})
                    {
                        if(!stories.TryGetValue(id,out var labels))stories[id]=labels=new(StringComparer.Ordinal);
                        labels.Add(m.Story);
                    }
                }
                else {uncertain.Add(a);uncertain.Add(b);}
            }
            uncertain.UnionWith(unloadedOrTransfer.Except(supports));
            foreach(var entry in stories.Where(p=>p.Value.Count!=1 || p.Value.Contains("")))uncertain.Add(entry.Key);
            foreach(string id in beams.SelectMany(b=>new[]{b.Item2.Id,b.Item3.Id}).Distinct(StringComparer.Ordinal))
            {
                bool[] restraint=[];
                if(_model.PointObj.GetRestraint(id,ref restraint)!=0||restraint.Length!=6)
                    throw new InvalidOperationException($"Cannot verify restraints at {id}.");
                if(restraint.Any(x=>x))directTerminal.Add(id);
            }
            int count = 0;
            string[] panels = [];
            if (_model.AreaObj.GetNameList(ref count, ref panels) != 0 || (panels?.Length ?? 0) != count)
                throw new InvalidOperationException("Cannot check wall supports.");
            var shells = BulkRead.Areas(_model);
            foreach (string panel in panels ?? [])
            {
                var orientation = eAreaDesignOrientation.Null;
                if (shells?.GetValueOrDefault(panel) is { } shell) orientation = shell.Kind;
                else if (_model.AreaObj.GetDesignOrientation(panel, ref orientation) != 0)
                    throw new InvalidOperationException($"Cannot check panel {panel}.");
                if (orientation != eAreaDesignOrientation.Wall) continue;
                string[] joints = [];
                int n = 0;
                if (_model.AreaObj.GetPoints(panel, ref n, ref joints) != 0 || joints?.Length != n)
                    throw new InvalidOperationException($"Cannot check wall {panel}.");
                // Verified non-opening vertical wall upper edge can terminate a line, but cannot anchor a traced primary support.
                bool opening=false;
                if(_model.AreaObj.GetOpening(panel,ref opening)!=0||opening||n<3) { uncertain.UnionWith(joints); continue; }
                var p=joints.Select(geometry.ReadPoint).ToArray();
                double top=p.Max(x=>x.Z),bottom=p.Min(x=>x.Z);
                var upper=p.Where(x=>Math.Abs(x.Z-top)<.001).ToArray(); var lower=p.Where(x=>Math.Abs(x.Z-bottom)<.001).ToArray();
                if(top-bottom<=.001||upper.Length<2||lower.Length<2||upper.Any(x=>!lower.Any(y=>x.Distance(y)<.001))) {uncertain.UnionWith(joints);continue;}
                directTerminal.UnionWith(upper.Select(x=>x.Id)); uncertain.UnionWith(joints.Except(upper.Select(x=>x.Id)));
            }
            evidence=GeometricTopologyAnalyzer.SecondaryEvidence(beams,supports,uncertain,directTerminal);
            return evidence.Keys.ToHashSet();
        }

        public ReportSource Source() => ReportSource.Read(_model);
        public bool IsLocked() => _model.GetModelIsLocked();

        public void WriteReleases(FrameReleaseMember expected,bool[] i,bool[] j,ReportSource source)
        {
            ReleasePreview.ValidateAssignment(i,j);
            if(IsLocked()||Source()!=source)throw new InvalidOperationException("Model locked or source changed.");
            string a="",b="",section="",auto="";bool[] oldI=[],oldJ=[];double[] si=[],sj=[];
            string label="",story="";double angle=0;bool advanced=false;eFrameDesignOrientation orientation=eFrameDesignOrientation.Null;
            if(_model.FrameObj.GetPoints(expected.Name,ref a,ref b)!=0||a!=expected.IPoint||b!=expected.JPoint||
               _model.FrameObj.GetLabelFromName(expected.Name,ref label,ref story)!=0||label!=expected.Label||story!=expected.Story||
               _model.FrameObj.GetDesignOrientation(expected.Name,ref orientation)!=0||orientation!=expected.Orientation||
               _model.FrameObj.GetLocalAxes(expected.Name,ref angle,ref advanced)!=0||!double.IsFinite(angle)||
               expected.LocalAxesDegrees!=angle||expected.AdvancedAxes!=advanced||advanced||
               _model.FrameObj.GetSection(expected.Name,ref section,ref auto)!=0||section!=expected.Section||
               _model.FrameObj.GetReleases(expected.Name,ref oldI,ref oldJ,ref si,ref sj)!=0||
               !oldI.SequenceEqual(expected.IEnd)||!oldJ.SequenceEqual(expected.JEnd)||
               !si.SequenceEqual(expected.IValues)||!sj.SequenceEqual(expected.JValues)||si.Concat(sj).Any(v=>v!=0))
                throw new InvalidOperationException($"Frame {expected.Name} changed or has partial fixity. Refresh first.");
            bool[] setI=(bool[])i.Clone(),setJ=(bool[])j.Clone();double[] zeroI=new double[6],zeroJ=new double[6];
            int code=_model.FrameObj.SetReleases(expected.Name,ref setI,ref setJ,ref zeroI,ref zeroJ,eItemType.Objects);
            if(code!=0||_model.FrameObj.GetReleases(expected.Name,ref oldI,ref oldJ,ref si,ref sj)!=0||
               !oldI.SequenceEqual(i)||!oldJ.SequenceEqual(j)||si.Length!=6||sj.Length!=6||si.Concat(sj).Any(v=>v!=0))
                throw new InvalidOperationException($"Assignment or readback failed for {expected.Name} (code {code}).");
        }

        public int Select(string name) => _model.FrameObj.SetSelected(name, true, eItemType.Objects);

        public List<FrameReleaseMember> ReadMembers()
        {
            int count = 0;
            string[] names = Array.Empty<string>();
            int ret = _model.FrameObj.GetNameList(ref count, ref names);
            if (ret != 0 || names is null || names.Length != count)
                throw new InvalidOperationException($"ETABS could not return a consistent frame list (code {ret}).");

            var result = new List<FrameReleaseMember>(count);
            var bulk = BulkRead.Frames(_model);
            foreach (string name in names)
            {
                string label = "", story = "";
                var known = bulk?.GetValueOrDefault(name);
                if (known != null) (label, story) = (known.Label, known.Story);
                else ret = _model.FrameObj.GetLabelFromName(name, ref label, ref story);
                if (ret != 0) throw new InvalidOperationException($"Could not read the label/story for frame '{name}' (code {ret}).");

                eFrameDesignOrientation orientation = eFrameDesignOrientation.Null;
                ret = _model.FrameObj.GetDesignOrientation(name, ref orientation);
                if (ret != 0) throw new InvalidOperationException($"Could not read the design orientation for frame '{name}' (code {ret}).");

                string section = "", autoSelect = "";
                if (known?.Section != null) section = known.Section;
                else if (_model.FrameObj.GetSection(name, ref section, ref autoSelect) != 0) section = "(unavailable)";

                var iEnd = new bool[DofCount];
                var jEnd = new bool[DofCount];
                var startValue = new double[DofCount];
                var endValue = new double[DofCount];
                ret = _model.FrameObj.GetReleases(name, ref iEnd, ref jEnd, ref startValue, ref endValue);
                if (ret != 0 || iEnd.Length != DofCount || jEnd.Length != DofCount || startValue.Length != DofCount || endValue.Length != DofCount || startValue.Concat(endValue).Any(v => !double.IsFinite(v)))
                    throw new InvalidOperationException($"Could not read the current releases for frame '{name}' (code {ret}).");

                string ip = "", jp = "";
                if (known != null) (ip, jp) = (known.I, known.J);
                else if (_model.FrameObj.GetPoints(name,ref ip,ref jp)!=0) ip = "";
                if (string.IsNullOrWhiteSpace(ip) || string.IsNullOrWhiteSpace(jp)) throw new InvalidOperationException("Missing frame endpoints.");
                double angle=0;bool advanced=false;
                double? localAngle=_model.FrameObj.GetLocalAxes(name,ref angle,ref advanced)==0&&double.IsFinite(angle)?angle:null;
                result.Add(new FrameReleaseMember
                {
                    Name = name, Label = label, Story = story, Section = section,
                    Orientation = orientation, IEnd = (bool[])iEnd.Clone(), JEnd = (bool[])jEnd.Clone(), IValues=(double[])startValue.Clone(), JValues=(double[])endValue.Clone(), IPoint=ip, JPoint=jp, LocalAxesDegrees=localAngle, AdvancedAxes=advanced
                });
            }
            return result;
        }

    }
}
