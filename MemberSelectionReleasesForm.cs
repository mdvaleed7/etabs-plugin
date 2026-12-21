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
        private List<FrameReleaseMember> _members = new();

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
            RefreshMembers();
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
            var screen = new Button { Text = "Find secondary ends", AutoSize = true };
            screen.Click += (_, _) =>
            {
                try
                {
                    UseWaitCursor = true;
                    _secondary = _service.ReviewEnds(_members);
                    _typeFilter.SelectedItem = "Beam";
                    PopulateGrid();
                    _status.Text = $"{_secondary.Count} candidate ends across all storeys. Shared joints only. Check walls, restraints and continuity before any releases.";
                }
                catch (Exception ex) { _status.Text = ex.Message; }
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
            top.Controls.AddRange([screen, group, create]);

            _grid.Dock = DockStyle.Fill;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.RowHeadersVisible = false;
            _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Apply", HeaderText = "Apply", FillWeight = 45 });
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

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 190, Padding = new Padding(8) };
            var localAxisNote = new Label
            {
                Text = "Release flags use member local axes. R2/M2 and R3/M3 are the two bending rotations.",
                AutoSize = true,
                Location = new Point(10, 6)
            };
            bottom.Controls.Add(localAxisNote);

            var iGroup = MakeDofGroup("I end", _iEnd, 10, 28);
            var jGroup = MakeDofGroup("J end", _jEnd, 350, 28);
            bottom.Controls.Add(iGroup);
            bottom.Controls.Add(jGroup);

            var pinBrace = new Button { Text = "Brace preset: release M2 + M3 at both ends", Location = new Point(700, 34), Size = new Size(285, 34) };
            pinBrace.Click += (s, e) =>
            {
                _typeFilter.SelectedItem = "Brace";
                for (int i = 0; i < 6; i++) { _iEnd[i].Checked = false; _jEnd[i].Checked = false; }
                _iEnd[4].Checked = _iEnd[5].Checked = true;
                _jEnd[4].Checked = _jEnd[5].Checked = true;
                _mode.SelectedIndex = 1;
                _status.Text = "Preset loaded. Check the brace rows to change, then apply.";
            };
            bottom.Controls.Add(pinBrace);

            _mode.DropDownStyle = ComboBoxStyle.DropDownList;
            _mode.Items.AddRange(["Add checked releases", "Replace end release pattern"]);
            _mode.SelectedIndex = 0;
            _mode.Location = new Point(700, 76);
            _mode.Width = 285;
            bottom.Controls.Add(_mode);

            var apply = new Button { Text = "Apply to checked members", Location = new Point(700, 110), Size = new Size(180, 34) };
            apply.Click += (s, e) => ApplyChecked(clear: false);
            bottom.Controls.Add(apply);

            var clear = new Button { Text = "Clear releases", Location = new Point(888, 110), Size = new Size(112, 34) };
            clear.Click += (s, e) => ApplyChecked(clear: true);
            bottom.Controls.Add(clear);

            _status.AutoSize = false;
            _status.Dock = DockStyle.Bottom;
            _status.Height = 24;
            _status.TextAlign = ContentAlignment.MiddleLeft;

            Controls.Add(_grid);
            Controls.Add(bottom);
            Controls.Add(_status);
            Controls.Add(top);
        }

        private static GroupBox MakeDofGroup(string title, CheckBox[] checks, int x, int y)
        {
            var group = new GroupBox { Text = title, Location = new Point(x, y), Size = new Size(325, 118) };
            for (int i = 0; i < checks.Length; i++)
            {
                checks[i] = new CheckBox
                {
                    Text = DofNames[i],
                    AutoSize = true,
                    Location = new Point(12 + (i % 3) * 96, 28 + (i / 3) * 34)
                };
                group.Controls.Add(checks[i]);
            }
            return group;
        }

        private void RefreshMembers()
        {
            _secondary.Clear();
            try
            {
                UseWaitCursor = true;
                _members = _service.ReadMembers();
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
                int row = _grid.Rows.Add(false, member.Name, member.Label, member.Story,
                    member.Orientation, member.Section, FormatReleases(member.IEnd), FormatReleases(member.JEnd),
                    string.Join(" ", new[] { "I", "J" }.Where(end => _secondary.Contains((member.Name, end)))
                        .Select(end => $"Review {end}")));
                _grid.Rows[row].Tag = member.Name;
            }
            _status.Text = $"Showing {_grid.Rows.Count} frame objects.";
        }

        private void SelectCheckedInEtabs()
        {
            var names = CheckedNames();
            if (names.Count == 0) { _status.Text = "Check one or more rows first."; return; }
            int selected = 0, failed = 0;
            foreach (string name in names)
            {
                if (_service.Select(name) == 0) selected++; else failed++;
            }
            _status.Text = $"Added {selected} members to ETABS selection; {failed} selection calls failed. Existing ETABS selection was retained.";
        }

        private void ApplyChecked(bool clear)
        {
            var names = CheckedNames();
            if (names.Count == 0) { _status.Text = "Check one or more rows first."; return; }

            bool[] iPattern = _iEnd.Select(x => x.Checked).ToArray();
            bool[] jPattern = _jEnd.Select(x => x.Checked).ToArray();
            if (!clear && !iPattern.Any(x => x) && !jPattern.Any(x => x))
            {
                _status.Text = "Choose at least one release DOF, or use Clear releases.";
                return;
            }

            string action = clear ? "clear all releases" :
                _mode.SelectedIndex == 0 ? "add the checked releases" : "replace the I/J-end release pattern";
            string axes = clear ? "" : $"\r\nI end: {FormatReleases(iPattern)}; J end: {FormatReleases(jPattern)}";
            var confirm = MessageBox.Show(this,
                $"This will {action} for {names.Count} checked member(s).{axes}\r\n\r\n" +
                "ETABS may reject unstable assignments. The tool will not unlock, save, or analyze the model. Continue?",
                "Confirm ETABS release change", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (confirm != DialogResult.Yes) return;

            try
            {
                if (_service.IsLocked())
                {
                    MessageBox.Show(this, "The ETABS model is locked. Unlock it manually in ETABS, review the consequences, then retry.",
                        "Model is locked", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not verify model lock state; no release changes were made.\r\n{ex.Message}",
                    "ETABS API error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            UseWaitCursor = true;
            int succeeded = 0, failed = 0;
            try
            {
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    if (!Equals(row.Cells["Apply"].Value, true)) continue;
                    string name = row.Cells["Name"].Value?.ToString() ?? "";
                    string result = _service.Apply(name, iPattern, jPattern,
                        clear ? ReleaseEdit.Clear : _mode.SelectedIndex == 0 ? ReleaseEdit.Add : ReleaseEdit.Replace);
                    row.Cells["Status"].Value = result;
                    if (result.StartsWith("OK", StringComparison.Ordinal)) succeeded++; else failed++;
                }
                _status.Text = $"Release edits: {succeeded} succeeded, {failed} failed. Readback was checked; analyze and review in ETABS.";
            }
            catch (Exception ex)
            {
                _status.Text = "Release edit stopped after an ETABS API error.";
                MessageBox.Show(this, ex.Message, "ETABS API error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { UseWaitCursor = false; }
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

        public HashSet<(string Frame, string End)> ReviewEnds(List<FrameReleaseMember> members)
        {
            var geometry = new GeometricTopologyAnalyzer(_model, GravityUnits.From(_model.GetPresentUnits()));
            var beams = new List<(string, GeometricTopologyAnalyzer.Point, GeometricTopologyAnalyzer.Point)>();
            var supports = new HashSet<string>();
            foreach (var m in members)
            {
                string a = "", b = "";
                if (_model.FrameObj.GetPoints(m.Name, ref a, ref b) != 0)
                    throw new InvalidOperationException($"Cannot read joints for {m.Name}.");
                if (m.Orientation == eFrameDesignOrientation.Column) { supports.Add(a); supports.Add(b); }
                if (m.Orientation == eFrameDesignOrientation.Beam) beams.Add((m.Name, geometry.ReadPoint(a), geometry.ReadPoint(b)));
            }
            int count = 0;
            string[] panels = [];
            if (_model.AreaObj.GetNameList(ref count, ref panels) != 0 || (panels?.Length ?? 0) != count)
                throw new InvalidOperationException("Cannot check wall supports.");
            foreach (string panel in panels ?? [])
            {
                var orientation = eAreaDesignOrientation.Null;
                if (_model.AreaObj.GetDesignOrientation(panel, ref orientation) != 0)
                    throw new InvalidOperationException($"Cannot check panel {panel}.");
                if (orientation != eAreaDesignOrientation.Wall) continue;
                string[] joints = [];
                int n = 0;
                if (_model.AreaObj.GetPoints(panel, ref n, ref joints) != 0 || joints?.Length != n)
                    throw new InvalidOperationException($"Cannot check wall {panel}.");
                supports.UnionWith(joints);
            }
            return GeometricTopologyAnalyzer.SecondaryEnds(beams, supports);
        }

        public bool IsLocked() => _model.GetModelIsLocked();

        public int Select(string name) => _model.FrameObj.SetSelected(name, true, eItemType.Objects);

        public List<FrameReleaseMember> ReadMembers()
        {
            int count = 0;
            string[] names = Array.Empty<string>();
            int ret = _model.FrameObj.GetNameList(ref count, ref names);
            if (ret != 0 || names is null || names.Length != count)
                throw new InvalidOperationException($"ETABS could not return a consistent frame list (code {ret}).");

            var result = new List<FrameReleaseMember>(count);
            // ponytail: one set of ETABS API reads per frame; switch to bulk GetAllFrames if large-model loading becomes slow.
            foreach (string name in names)
            {
                string label = "", story = "";
                ret = _model.FrameObj.GetLabelFromName(name, ref label, ref story);
                if (ret != 0) throw new InvalidOperationException($"Could not read the label/story for frame '{name}' (code {ret}).");

                eFrameDesignOrientation orientation = eFrameDesignOrientation.Null;
                ret = _model.FrameObj.GetDesignOrientation(name, ref orientation);
                if (ret != 0) throw new InvalidOperationException($"Could not read the design orientation for frame '{name}' (code {ret}).");

                string section = "", autoSelect = "";
                if (_model.FrameObj.GetSection(name, ref section, ref autoSelect) != 0) section = "(unavailable)";

                var iEnd = new bool[DofCount];
                var jEnd = new bool[DofCount];
                var startValue = new double[DofCount];
                var endValue = new double[DofCount];
                ret = _model.FrameObj.GetReleases(name, ref iEnd, ref jEnd, ref startValue, ref endValue);
                if (ret != 0 || iEnd.Length != DofCount || jEnd.Length != DofCount)
                    throw new InvalidOperationException($"Could not read the current releases for frame '{name}' (code {ret}).");

                result.Add(new FrameReleaseMember
                {
                    Name = name, Label = label, Story = story, Section = section,
                    Orientation = orientation, IEnd = (bool[])iEnd.Clone(), JEnd = (bool[])jEnd.Clone()
                });
            }
            return result;
        }

        public string Apply(string name, bool[] iPattern, bool[] jPattern, ReleaseEdit edit)
        {
            var iEnd = new bool[DofCount];
            var jEnd = new bool[DofCount];
            var startValue = new double[DofCount];
            var endValue = new double[DofCount];
            int ret = _model.FrameObj.GetReleases(name, ref iEnd, ref jEnd, ref startValue, ref endValue);
            if (ret != 0 || iEnd.Length != DofCount || jEnd.Length != DofCount ||
                startValue.Length != DofCount || endValue.Length != DofCount)
                return $"FAIL: could not read current releases (code {ret}).";

            var expectedI = (bool[])iEnd.Clone();
            var expectedJ = (bool[])jEnd.Clone();
            var expectedStart = (double[])startValue.Clone();
            var expectedEnd = (double[])endValue.Clone();

            if (edit == ReleaseEdit.Clear)
            {
                Array.Clear(expectedI); Array.Clear(expectedJ);
                Array.Clear(expectedStart); Array.Clear(expectedEnd);
            }
            else
            {
                if (edit == ReleaseEdit.Replace)
                {
                    Array.Clear(expectedI); Array.Clear(expectedJ);
                    Array.Clear(expectedStart); Array.Clear(expectedEnd);
                }
                for (int i = 0; i < DofCount; i++)
                {
                    if (iPattern[i]) { expectedI[i] = true; expectedStart[i] = 0; }
                    if (jPattern[i]) { expectedJ[i] = true; expectedEnd[i] = 0; }
                }
            }

            ret = _model.FrameObj.SetReleases(name, ref expectedI, ref expectedJ,
                ref expectedStart, ref expectedEnd, eItemType.Objects);
            if (ret != 0) return $"FAIL: ETABS rejected the assignment (code {ret}).";

            var actualI = new bool[DofCount];
            var actualJ = new bool[DofCount];
            var actualStart = new double[DofCount];
            var actualEnd = new double[DofCount];
            ret = _model.FrameObj.GetReleases(name, ref actualI, ref actualJ, ref actualStart, ref actualEnd);
            if (ret != 0 || !actualI.SequenceEqual(expectedI) || !actualJ.SequenceEqual(expectedJ) ||
                !actualStart.SequenceEqual(expectedStart) || !actualEnd.SequenceEqual(expectedEnd))
                return "FAIL: ETABS readback did not match the requested release assignment.";

            return "OK: assigned and verified.";
        }
    }
}
