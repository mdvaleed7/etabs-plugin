using ETABSv1;
using System.Data;

namespace CSiNET8PluginExample1
{
    internal sealed class ModelTablesTab : TabPage
    {
        private readonly Func<cSapModel> _getModel;
        private readonly ComboBox _topic = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
        private readonly TextBox _search = new() { PlaceholderText = "Filter table names", Width = 200 };
        private readonly CheckedListBox _tables = new() { Dock = DockStyle.Fill, HorizontalScrollbar = true };
        private readonly DataGridView _preview = new()
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
        };
        private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 48 };
        private readonly HashSet<string> _included = new();
        private readonly Dictionary<string, string> _available = new();
        private static readonly Dictionary<string, string[]> Topics = new()
        {
            ["All available tables"] = [],
            ["Review summaries"] = ["Review •"],
            ["Mass and seismic loads"] = ["mass", "seismic", "quake"],
            ["Stiffness modifiers"] = ["modifier", "property factor"],
            ["Modes and periods"] = ["modal", "period", "participating"],
            ["Spectrum and base shear"] = ["spectrum", "base reaction", "story force", "section cut"],
            ["Torsion and centres"] = ["torsion", "max over avg", "centers", "centres", "eccentricity"],
            ["Drift and displacement"] = ["drift", "displacement"],
            ["Wall and column forces"] = ["pier", "column force", "wall force", "spandrel"],
            ["Wind and combinations"] = ["wind", "combination"],
            ["Floor and wall loads"] = ["uniform", "distributed", "area load", "shell load", "load set"],
            ["Construction sequence"] = ["stage", "time dependent", "creep", "shrinkage"],
            ["Frame assignments"] = ["release", "frame assign", "partial fixity"]
        };

        internal ModelTablesTab(Func<cSapModel> getModel) : base("Model Tables")
        {
            _getModel = getModel;
            var refresh = new Button { Text = "Refresh list", AutoSize = true };
            var preview = new Button { Text = "Preview selected", AutoSize = true };
            var clear = new Button { Text = "Clear checks", AutoSize = true };
            var export = new Button { Text = "Export preview…", AutoSize = true };
            export.Click += (_, _) => Run(() =>
            {
                if (_preview.DataSource is not DataTable table) throw new InvalidOperationException("Preview a table first.");
                ScheduleExport.Save(this, table);
            });
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
            bar.Controls.AddRange([refresh, _topic, _search, preview, clear, export]);
            var split = new SplitContainer { Dock = DockStyle.Fill, Width = 900, SplitterDistance = 320 };
            split.Panel1.Controls.Add(_tables);
            split.Panel2.Controls.Add(_preview);
            Controls.AddRange([split, bar, _status]);
            _topic.Items.AddRange(Topics.Keys.ToArray());
            _topic.SelectedIndex = 0;
            _status.Text = "Refresh the list, then check tables to include in Reports. ETABS display filters apply. No analysis or code checks are run.";
            refresh.Click += (_, _) => Run(RefreshTables);
            _topic.SelectedIndexChanged += (_, _) => Filter();
            _search.TextChanged += (_, _) => Filter();
            clear.Click += (_, _) => { _included.Clear(); Filter(); };
            _tables.ItemCheck += (_, e) =>
            {
                string key = (string)_tables.Items[e.Index];
                if (e.NewValue == CheckState.Checked) _included.Add(key);
                else _included.Remove(key);
                ShowCount();
            };
            _tables.SelectedIndexChanged += (_, _) => { _preview.DataSource = null; ShowCount(); };
            preview.Click += (_, _) => Run(() =>
            {
                if (_tables.SelectedItem is not string key) throw new InvalidOperationException("Select a table first.");
                _preview.DataSource = null;
                var data = ReadSelection(key);
                _preview.DataSource = data;
                _status.Text = $"{key} • {data.Rows.Count} rows • {data.ExtendedProperties["units"]} • {_included.Count} checked for Reports. ETABS display filters apply.";
            });
        }

        private void Run(Action action)
        {
            try { UseWaitCursor = true; action(); }
            catch (Exception ex) { _status.Text = ex.Message; }
            finally { UseWaitCursor = false; }
        }

        internal void FindTable(string filter)
        {
            Run(() =>
            {
                if (_available.Count == 0) RefreshTables();
                _topic.SelectedIndex = 0;
                _search.Text = filter;
                if (_tables.Items.Count == 0)
                    _status.Text = "No matching table is available. Check analysis results, display filters and the current model.";
                else _tables.SelectedIndex = 0;
            });
        }

        private void RefreshTables()
        {
            _available.Clear();
            _included.Clear();
            Filter();
            int count = 0;
            string[] keys = [], names = [];
            int[] types = [];
            if (_getModel().DatabaseTables.GetAvailableTables(ref count, ref keys, ref names, ref types) != 0
                || count < 0 || (count > 0 && (keys is null || keys.Length < count || names is null || names.Length < count)))
                throw new InvalidOperationException("ETABS could not list the available tables.");
            for (int i = 0; i < count; i++) _available[keys[i]] = names[i];
            _available["Review • Mass sources"] = "Mass source definition";
            _available["Review • Stiffness modifiers"] = "Frame and shell modifiers";
            foreach (var (title, source) in ResultReview.Sources)
                if (_available.ContainsKey(source)) _available[title] = source;
            Filter();
        }

        private void ShowCount() => _status.Text =
            $"{_tables.Items.Count} visible • {_included.Count} checked across all topics. Reports rereads checked tables with current ETABS display filters. Refresh clears checks.";

        private void Filter()
        {
            _preview.DataSource = null;
            _tables.BeginUpdate();
            try
            {
                _tables.Items.Clear();
                var terms = Topics[_topic.Text];
                foreach (var key in _available.Keys.OrderBy(k => k))
                {
                    string title = key + " " + _available[key];
                    if (title.Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase)
                        && (terms.Length == 0 || terms.Any(t => title.Contains(t, StringComparison.OrdinalIgnoreCase))))
                        _tables.Items.Add(key, _included.Contains(key));
                }
                ShowCount();
            }
            finally { _tables.EndUpdate(); }
        }

        internal IEnumerable<DataTable> ReadChecked()
        {
            foreach (var key in _included.OrderBy(k => k))
                yield return ReadSelection(key);
        }

        private DataTable ReadSelection(string key)
        {
            var model = _getModel();
            if (key == "Review • Mass sources") return ModelAssignmentReview.Mass(model);
            if (key == "Review • Stiffness modifiers") return ModelAssignmentReview.Modifiers(model);
            if (ResultReview.Sources.TryGetValue(key, out string source))
                return ResultReview.Build(key, Read(model, source));
            return Read(model, key);
        }

        internal static DataTable Read(cSapModel model, string key)
        {
            var sourceBefore = ReportSource.Read(model);
            using var selection = new KeepSelection(model);
            var tables = model.DatabaseTables;
            int version = 0, rows = 0;
            string[] requested = [], fields = [], values = [];
            int code = tables.GetTableForDisplayArray(key, ref requested, "All", ref version,
                ref fields, ref rows, ref values);
            if (code != 0 || rows < 0 || fields is null || fields.Length == 0 ||
                (long)rows * fields.Length != (values?.Length ?? 0))
                throw new InvalidOperationException($"Cannot read a complete table for {key} (ETABS code {code}).");

            int count = 0;
            string[] keys = [], labels = [], descriptions = [], units = [];
            bool[] importable = [];
            if (tables.GetAllFieldsInTable(key, ref version, ref count, ref keys, ref labels,
                ref descriptions, ref units, ref importable) != 0 || count <= 0 ||
                keys?.Length != count || units?.Length != count)
                throw new InvalidOperationException($"Cannot verify the field units for {key}.");

            var data = new DataTable(key);
            data.ExtendedProperties["units"] = model.GetPresentUnits().ToString();
            data.ExtendedProperties["model"] = Path.GetFileName(model.GetModelFilename());
            foreach (var field in fields)
            {
                int i = Array.IndexOf(keys, field);
                if (i < 0 || string.IsNullOrWhiteSpace(field))
                    throw new InvalidOperationException($"Unknown field '{field}' in {key}.");
                var column = data.Columns.Add(string.IsNullOrWhiteSpace(units[i]) ? field : $"{field} ({units[i]})");
                column.ExtendedProperties["key"] = field;
                column.ExtendedProperties["unit"] = units[i];
            }
            for (int r = 0; r < rows; r++)
            {
                var row = data.NewRow();
                for (int c = 0; c < fields.Length; c++)
                    row[c] = values[r * fields.Length + c] ?? "";
                data.Rows.Add(row);
            }
            ReportSource.Stamp(data, sourceBefore, ReportSource.Read(model), DateTimeOffset.UtcNow, $"Native display table {key}; current display filters; case/step only as returned in rows, not independently verified.");
            return data;
        }
    }
}
