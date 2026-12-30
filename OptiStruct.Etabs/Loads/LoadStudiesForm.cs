using System.Data;
using System.Text;
using EtabsWindAutomation;
using ETABSv1;
using static CSiNET8PluginExample1.LoadStudies;

namespace CSiNET8PluginExample1;

internal sealed class LoadStudiesForm : Form
{
    private readonly cSapModel _model;
    private readonly int _step;
    private readonly string _file;
    private readonly FlowLayoutPanel _controls = new() { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 4, 0, 4) };
    private readonly FlowLayoutPanel _bottomBar = new() { AutoSize = true, Dock = DockStyle.Bottom, Padding = new Padding(0, 6, 0, 2) };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 30, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.DimGray, Text = "1. Review inputs  →  2. Click Calculate  →  3. Confirm & Apply to ETABS" };
    private readonly DataGridView _input = Grid(false), _output = Grid(true);
    private readonly Label _note = new() { Dock = DockStyle.Top, Height = 55, ForeColor = Color.MidnightBlue };
    private readonly Button _export = new() { Text = "Export results…", AutoSize = true, MinimumSize = new Size(120, 32), Enabled = false };
    private readonly Button _apply = new() { Text = "Apply combinations to ETABS…", AutoSize = true, MinimumSize = new Size(190, 32), Enabled = false, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
    private static DataGridView Grid(bool readOnly) => new()
    {
        Dock = DockStyle.Fill, ReadOnly = readOnly, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
        BackgroundColor = Color.White
    };

    internal LoadStudiesForm(cSapModel model, int step)
    {
        _model = model;
        _step = step;
        _file = model?.GetModelFilename(true) ?? string.Empty;
        Size = new Size(1120, 780);
        MinimumSize = new Size(760, 580);
        Padding = new Padding(12);
        StartPosition = FormStartPosition.CenterParent;
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Size = new(1010, 520), SplitterDistance = 210 };
        split.Panel1.Controls.Add(_input);
        split.Panel2.Controls.Add(_output);
        Controls.AddRange([split, _controls, _note, _status, _bottomBar]);
        _input.CellValueChanged += (_, _) => ResetResults();
        _input.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_input.IsCurrentCellDirty && _input.CurrentCell is DataGridViewComboBoxCell)
                _input.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _export.Click += (_, _) => { if (_output.DataSource is DataTable t) ScheduleExport.Save(this, t); };
        switch (step)
        {
            case 12: Wind(); break;
            case 13: Combinations(); break;
            case 18: Schedule(); break;
            default: Stages(); break;
        }
        var closeBtn = new Button { Text = "Close", AutoSize = true, MinimumSize = new Size(80, 32) };
        closeBtn.Click += (_, _) => Close();
        _bottomBar.Controls.Add(_export);
        _bottomBar.Controls.Add(closeBtn);
        Text += " • " + Path.GetFileName(_file);
        UiTheme.Apply(this);
    }

    private void ResetResults()
    {
        _output.DataSource = null;
        _export.Enabled = _apply.Enabled = false;
        _status.Text = "Inputs modified. Click Calculate to refresh preview before applying.";
    }

    private void Guard(Action action)
    {
        try
        {
            if (!_input.EndEdit()) throw new InvalidOperationException("Finish editing the current cell.");
            if (_file != _model.GetModelFilename(true)) throw new InvalidOperationException("Reopen this tool on the current model.");
            action();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private string? AutoReportModuleKey() => _step switch
    {
        12 => "12  Wind loads",
        13 => "13  Load combinations",
        17 or 18 => "Construction sequence & shortening",
        _ => null
    };

    private void CalculateButton(Func<DataTable> run)
    {
        var button = new Button { Text = "Calculate", AutoSize = true };
        button.Click += (_, _) => Guard(() =>
        {
            ResetResults();
            var dt = run();
            _output.DataSource = dt;
            _export.Enabled = true;
            if (AutoReportModuleKey() is { } mk) SessionReportStore.RecordModuleRun(mk, dt);
        });
        _controls.Controls.Add(button);
    }

    private void Field(string name, Control control)
    {
        _controls.Controls.Add(new Label { Text = name, Margin = new(7, 7, 1, 0), AutoSize = true });
        _controls.Controls.Add(control);
        control.TextChanged += (_, _) => ResetResults();
    }

    private NumericUpDown Number(string name, decimal value, decimal min = .01m, int places = 2)
    {
        var n = new NumericUpDown { Minimum = min, Maximum = 100000, Width = 76, DecimalPlaces = places,
            Value = value, Increment = places == 0 ? 1 : .05m };
        Field(name, n);
        n.ValueChanged += (_, _) => ResetResults();
        return n;
    }

    private CheckBox Flag(string name, bool value)
    {
        var flag = new CheckBox { Text = name, Checked = value, AutoSize = true };
        _controls.Controls.Add(flag);
        flag.CheckedChanged += (_, _) => ResetResults();
        return flag;
    }

    private void Wind()
    {
        Text = "Static wind • storey forces";
        _note.Text = "Enter Vz including site and height factors. Base at global zero. For optional assignment enter comma-separated ETABS joint unique names on every level. Each receives an equal share. Check diaphragm connectivity, eccentricities and plan widths.";
        foreach (string label in new[] { "Storey", "Top m", "Exposed height m", "Width X m", "Width Y m", "Vz m/s", "Receiving joints" })
            _input.Columns.Add(label, label);
        _input.Columns[0].ReadOnly = true;
        eUnits display = default;
        if (_model != null)
        {
            display = _model.GetPresentUnits();
            var length = GravityUnits.From(display).Metres;
            var stories = EtabsModelExtractor.ReadStories(_model, new WindSettings(), new StringBuilder());
            if (display != _model.GetPresentUnits()) throw new InvalidOperationException("ETABS display units changed.");
            foreach (var s in stories) _input.Rows.Add(s.Name, s.HeightAboveGroundM * length,
                Math.Min(s.StoryHeightM, s.HeightAboveGroundM) * length, s.WidthXM * length, s.WidthYM * length, "");
        }
        var kd = Number("Kd", 1);
        var ka = Number("Ka", 1);
        var kc = Number("Kc", 1);
        var cx = Number("Cf X", 1);
        var cy = Number("Cf Y", 1);
        var prefix = new TextBox { Width = 88, Text = "SW_" };
        Field("Pattern prefix", prefix);
        var fillJoints = new Button { Text = "Read storey joints from ETABS", AutoSize = true };
        fillJoints.Click += (_, _) => Guard(() =>
        {
            int filled = 0;
            foreach (DataGridViewRow row in _input.Rows)
            {
                string storyName = row.Cells[0].Value?.ToString() ?? "";
                int cnt = 0; string[] ids = [];
                if (_model.PointObj.GetNameListOnStory(storyName, ref cnt, ref ids) == 0 && cnt > 0 && ids?.Length == cnt)
                {
                    row.Cells[6].Value = string.Join(", ", ids);
                    filled++;
                }
            }
            ResetResults();
            _status.Text = $"Populated receiving joints on {filled} storey(s). Enter Vz (m/s) and click Calculate to preview & enable Apply.";
        });
        _controls.Controls.Add(fillJoints);
        CalculateButton(() =>
        {
            Face Parse(DataGridViewRow row)
            {
                double Read(int index) => double.TryParse(row.Cells[index].Value?.ToString(),
                    System.Globalization.NumberStyles.Float, null, out double n) ? n :
                    throw new ArgumentException($"Check {_input.Columns[index].HeaderText} for {row.Cells[0].Value}.");
                return new(row.Cells[0].Value.ToString()!, Read(1), Read(2), Read(3), Read(4), Read(5));
            }
            var inputs = _input.Rows.Cast<DataGridViewRow>().ToArray();
            var preview = StaticWind(inputs.Select(Parse).ToArray(), (double)kd.Value,
                (double)ka.Value, (double)kc.Value, (double)cx.Value, (double)cy.Value);
            var receivers = inputs.ToDictionary(r => r.Cells[0].Value.ToString()!,
                r => r.Cells[6].Value?.ToString()?.Trim() ?? "");
            if (receivers.Values.Any(s => s.Length > 0))
            {
                WindReceivers(preview, receivers, prefix.Text.Trim());
                _apply.Enabled = _model != null && Path.IsPathFullyQualified(_file) &&
                    _file == _model.GetModelFilename(true) && !_model.GetModelIsLocked() && display == _model.GetPresentUnits();
                _status.Text = _apply.Enabled
                    ? "Preview ready. Review the joint assignments before applying wind patterns."
                    : "Preview only. Applying requires the same saved, unlocked model and display units.";
            }
            else
            {
                _status.Text = "Preview calculated. Click 'Read storey joints from ETABS' (or enter Receiving joints) and recalculate to enable Apply.";
            }
            return preview;
        });
        _apply.Text = "Apply X & Y Wind Patterns to ETABS…";
        _apply.Click += (_, _) => Guard(() =>
        {
            if (_output.DataSource is not DataTable preview) return;
            string stem = prefix.Text.Trim();
            if (MessageBox.Show(this, $"Create {stem}X and {stem}Y wind patterns and linear cases in {_file}?\n" +
                "Check every joint and storey force in the preview. These are separate positive global actions. " +
                "Partial writes can remain if ETABS rejects a change. Save a backup first.",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            _apply.Enabled = false;
            int count = StaticWindAssignment.Apply(_model, _file, display, preview, stem);
            _status.Text = $"Applied & verified {count} wind joint force assignments ({stem}X, {stem}Y).";
            MessageBox.Show(this, $"Verified {count} force assignments across {stem}X and {stem}Y. Review the model before analysis.", Text);
        });
        _bottomBar.Controls.Add(_apply);
    }

    private string[] CaseNames()
    {
        int n = 0;
        string[] cases = [];
        if (_model.LoadCases.GetNameList(ref n, ref cases) != 0 || n < 1 || cases?.Length != n)
            throw new InvalidOperationException("No ETABS cases available.");
        return cases;
    }

    private void Combinations()
    {
        Text = "Numbered load combinations";
        _note.Text = "GENERIC DRAFT — not adopted-code verified. Verify case roles, actions/signs and every factor against the project standard. Other gravity appears only in pure-gravity templates: review lateral companion loads explicitly. Static signs/spectrum treatment need review. Calculate discards edits.";
        _input.Columns.Add("Name", "ETABS load case");
        _input.Columns[0].ReadOnly = true;
        _input.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "Role • click to assign", DataSource = (string[])[.. Roles, .. CodeCombinations.MoreRoles] });
        _input.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        if (_model != null)
        {
            var defaults = GravityInventory.Cases(_model).Where(c => c.Kind is "Dead" or "Live").ToArray();
            var preferred = GravityInventory.DefaultCases(defaults);
            var lookup = defaults.Where(c => preferred.Contains(c.Name)).ToDictionary(c => c.Name, c => c.Kind);
            foreach (string c in CaseNames()) _input.Rows.Add(c, lookup.GetValueOrDefault(c, "Ignore"));
        }
        var code = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
        code.Items.AddRange(CodeCombinations.Codes); code.SelectedIndex = 0;
        Field("Code", code);
        var parts = new Dictionary<string, List<Control>>();
        T Only<T>(string name, Func<T> add)
        {
            int first = _controls.Controls.Count;
            var made = add();
            if (!parts.TryGetValue(name, out var list)) parts[name] = list = [];
            list.AddRange(_controls.Controls.Cast<Control>().Skip(first));
            return made;
        }
        var uls = Flag("Design", true);
        var sls = Flag("Service", true);
        var orth = Flag("100/30 directions", true);
        var reduced = Only(CodeCombinations.Indian, () => Flag("Service 0.8", false));
        var sds = Only(CodeCombinations.Asce, () => Number("SDS (g)", 0, 0, 3));
        var rho = Only(CodeCombinations.Asce, () => Number("Redundancy factor ρ", 1, 1, 1)); rho.Maximum = 1.3m; rho.Increment = .3m;
        var halfLive = Only(CodeCombinations.Asce, () => Flag("0.5 live load (4.78 kN/m² or less, no garage or assembly)", false));
        var permanent = Only(CodeCombinations.Asce, () => Flag("Earth pressure is permanent", false));
        var category = Only(CodeCombinations.Euro, () => { var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 }; c.Items.AddRange(CodeCombinations.LiveCategories); c.SelectedIndex = 0; Field("Live load category", c); return c; });
        var highSnow = Only(CodeCombinations.Euro, () => Flag("Snow above 1000 m", false));
        var split = Only(CodeCombinations.Euro, () => Flag("Use (6.10a) and (6.10b)", false));
        var envelopes = Flag("Envelopes", false);
        var prefix = new TextBox { Width = 74, Text = "REV_" };
        Field("Prefix", prefix);
        _controls.SetFlowBreak(prefix, true);
        var u = Number("Design start", 2001, 1, 0);
        var s = Number("Service start", 1001, 1, 0);
        var special = Only(CodeCombinations.Indian, () => Flag("Scaled design copies", false));
        var sp = Only(CodeCombinations.Indian, () => Number("Start", 3001, 1, 0));
        var x = Only(CodeCombinations.Indian, () => Number("X", 1));
        var y = Only(CodeCombinations.Indian, () => Number("Y", 1));
        var z = Only(CodeCombinations.Indian, () => Number("Z", 1));
        string indianNote = _note.Text;
        code.SelectedIndexChanged += (_, _) =>
        {
            foreach (var (name, list) in parts) foreach (var c in list) c.Visible = name == code.Text;
            _note.Text = code.Text == CodeCombinations.Asce
                ? "Strength combinations of ASCE 7-22 2.3.1 and 2.3.6, and allowable stress combinations of 2.4.1 and 2.4.5 as the service set. Flood, ice, tornado, overstrength and self-straining loads are not included. Every wall wind case is used with both signs: define the cases of Figure 27.3-8 as separate load cases. Roof patterns of the wind window join the wall wind that blows the same way; across-wind and twisting patterns join the full force of their direction, at full value. Spectrum cases must already be scaled."
                : code.Text == CodeCombinations.Euro
                ? "EN 1990 with the recommended γ and ψ values: strength (STR, Set B), seismic 6.4.3.4 and the three service sets. Roof patterns of the wind window join the wall wind that blows the same way; across-wind and twisting patterns join the full force of their direction, at full value. Your National Annex can change them: use Edit factors. The balance check (EQU, Set A: 0.9 and 1.1 on dead load) and the ground sets are not included. γI must already be in the earthquake cases."
                : indianNote;
        };
        foreach (var (name, list) in parts) foreach (var c in list) c.Visible = name == CodeCombinations.Indian;
        var edit = new Button { Text = "Edit factors…", AutoSize = true, Enabled = false };
        _output.DataSourceChanged += (_, _) => edit.Enabled = _output.DataSource != null;
        List<Combination> pending = [];
        DataTable factors = new();
        Dictionary<string, string> roles = new();
        bool scaledInDesign = false;
        string gravityEvidence="", used = CodeCombinations.Indian;
        Dictionary<string, Combination> made = new();
        var confirmCode = new CheckBox { Text = "Reviewed project code edition, factors and concurrency",
            AutoSize = true, Margin = new Padding(6, 7, 8, 2), Enabled = false };
        _output.DataSourceChanged += (_, _) =>
        {
            confirmCode.Checked = false;
            _apply.Enabled = confirmCode.Enabled = false;
            if (_output.DataSource is not DataTable) return;
            confirmCode.Enabled = _model != null && Path.IsPathFullyQualified(_file) &&
                _file == _model.GetModelFilename(true) && !_model.GetModelIsLocked();
            _status.Text = confirmCode.Enabled
                ? "Preview ready. Review project factors, actions and signs before confirming."
                : "Preview only. Reopen on a saved, unlocked working copy to apply combinations.";
        };
        confirmCode.CheckedChanged += (_, _) =>
        {
            _apply.Enabled = confirmCode.Checked && confirmCode.Enabled && _output.DataSource is DataTable;
            if (confirmCode.Enabled) _status.Text = _apply.Enabled
                ? "Confirmed — ready to click Apply combinations to ETABS."
                : "Check confirmation box after reviewing combinations to enable Apply.";
        };
        DataTable Preview(DataTable matrix, bool includeScaled)
        {
            gravityEvidence=GravityRoleEvidence(roles,GravityInventory.Cases(_model));
            var rows = ReadCombinations(matrix, prefix.Text.Trim(), includeScaled);
            var preview = new DataTable(used == CodeCombinations.Indian ? "GENERIC DRAFT — NOT PROJECT CODE VERIFIED" : used + " — check against the project standard");
            string Basis(Combination row) => row.Family == "Envelope" ? "Envelope of the family" : !made.TryGetValue(row.Name, out var first) ? "Added by hand" :
                first.Terms.Count == row.Terms.Count && first.Terms.All(t => row.Terms.TryGetValue(t.Key, out double f) && f == t.Value) ? first.Basis : "Changed by hand, first " + first.Basis;
            foreach (string heading in new[] { "Name", "Family", "Terms", "Qualification" }) preview.Columns.Add(heading);
            foreach (var row in rows)
                preview.Rows.Add(row.Name, row.Family, string.Join("  ", row.Terms.Select(t =>
                    $"{(t.Value > 0 ? "+" : "")}{t.Value:R} × {t.Key}")),
                    used == CodeCombinations.Indian ? "GENERIC DRAFT — confirm project code edition/signs/companions" : Basis(row));
            pending = rows;
            factors = matrix;
            scaledInDesign = includeScaled;
            _apply.Enabled = false;
            return preview;
        }
        CalculateButton(() =>
        {
            string stem = prefix.Text.Trim();
            if (stem.Length == 0 || stem.Length > 25 || stem.Any(c => !char.IsLetterOrDigit(c) && c != '_' && c != '-'))
                throw new ArgumentException("Enter a short letters, digits, hyphen or underscore prefix.");
            roles = _input.Rows.Cast<DataGridViewRow>().ToDictionary(r => r.Cells[0].Value.ToString()!, r => r.Cells[1].Value.ToString()!);
            used = code.Text;
            var rows = used != CodeCombinations.Indian
                ? CodeCombinations.Generate(used, roles, new(uls.Checked, sls.Checked, orth.Checked, (double)sds.Value, (double)rho.Value, halfLive.Checked,
                    permanent.Checked, category.Text, highSnow.Checked, split.Checked), stem, (int)u.Value, (int)s.Value)
                : Generate(roles, uls.Checked, sls.Checked, orth.Checked, reduced.Checked ? .8 : 1,
                stem, (int)u.Value, (int)s.Value, (int)sp.Value, special.Checked ? [(double)x.Value, (double)y.Value, (double)z.Value] : null);
            made = rows.ToDictionary(r => r.Name, StringComparer.OrdinalIgnoreCase);
            return Preview(FactorMatrix(rows, roles, envelopes.Checked), false);
        });
        edit.Click += (_, _) => Guard(() =>
        {
            using var dialog = new Form { Text = "Combination factors • review before applying", Size = new(1020, 640),
                StartPosition = FormStartPosition.CenterParent, MinimumSize = new(700, 400), Padding = new(10) };
            var grid = Grid(false);
            var draft = factors.Copy();
            var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
            var hint = new Label { Dock = DockStyle.Top, Height = 52, Text = "Uncheck Use to omit a row. Zero or blank omits a term. Envelope includes the row in its family. Paste tab-separated factors from the active factor cell. Changes stay in the preview until you add combinations." };
            var include = new CheckBox { Text = "Also include enveloped scaled rows in ULS", AutoSize = true, Checked = scaledInDesign };
            dialog.Controls.AddRange([grid, tools, hint]);
            grid.DataSource = draft;
            grid.Columns["Family"]!.ReadOnly = true;
            grid.Columns["Name"]!.Frozen = true;
            foreach (DataGridViewColumn col in grid.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;
            void Command(string text, Action action)
            {
                var button = new Button { Text = text, AutoSize = true };
                button.Click += (_, _) =>
                {
                    try
                    {
                        if (!grid.EndEdit()) return;
                        grid.BindingContext![draft]!.EndCurrentEdit();
                        action();
                    }
                    catch (Exception ex) { MessageBox.Show(dialog, ex.Message, dialog.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                };
                tools.Controls.Add(button);
            }
            string Numbered(string family, int index)
            {
                int start = family switch { "ULS" => (int)u.Value, "SLS" => (int)s.Value, _ => (int)sp.Value };
                return prefix.Text.Trim() + (start + index);
            }
            foreach (string family in new[] { "ULS", "SLS", "Scaled" })
                Command("Add " + family, () =>
                {
                    if (draft.Rows.Count >= 5000) throw new InvalidOperationException("The 5,000-row limit was reached.");
                    var used = draft.AsEnumerable().Select(r => r["Name"].ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    int next = 0;
                    while (used.Contains(Numbered(family, next))) next++;
                    draft.Rows.Add(true, Numbered(family, next), family, envelopes.Checked);
                    grid.CurrentCell = grid[4, draft.Rows.Count - 1];
                });
            Command("Renumber", () =>
            {
                foreach (var group in draft.AsEnumerable().Where(r => (bool)r["Use"]).GroupBy(r => (string)r["Family"]))
                {
                    int index = 0;
                    foreach (var row in group) row["Name"] = Numbered(group.Key, index++);
                }
            });
            Command("Paste factors", () =>
            {
                var cell = grid.CurrentCell;
                if (cell == null || cell.ColumnIndex < 4 || !Clipboard.ContainsText())
                    throw new ArgumentException("Copy numbers, then choose the first destination factor.");
                var lines = Clipboard.GetText().Replace("\r", "").TrimEnd('\n').Split('\n').Select(line => line.Split('\t')).ToArray();
                if (cell.RowIndex + lines.Length > draft.Rows.Count || cell.ColumnIndex + lines[0].Length > draft.Columns.Count ||
                    lines.Any(line => line.Length != lines[0].Length))
                    throw new ArgumentException("Paste a rectangular block that fits in the factor grid.");
                foreach (var line in lines) foreach (string value in line) Factor(value);
                for (int i = 0; i < lines.Length; i++)
                    for (int j = 0; j < lines[i].Length; j++)
                        draft.Rows[cell.RowIndex + i][cell.ColumnIndex + j] = lines[i][j].Trim();
            });
            Command("Make spectrum factors positive", () => PositiveSpectra(draft, roles));
            tools.Controls.Add(include);
            Command("Update preview", () =>
            {
                var dt = Preview(draft, include.Checked);
                _output.DataSource = dt;
                if (AutoReportModuleKey() is { } mk) SessionReportStore.RecordModuleRun(mk, dt);
                dialog.DialogResult = DialogResult.OK;
            });
            Command("Cancel", () => dialog.DialogResult = DialogResult.Cancel);
            dialog.ShowDialog(this);
        });
        _apply.Click += (_, _) => Guard(() =>
        {
            if(!confirmCode.Checked||gravityEvidence!=GravityRoleEvidence(roles,GravityInventory.Cases(_model)))
                throw new InvalidOperationException("Review the adopted project combination basis and refresh changed gravity cases before any application.");
            Apply(pending);
        });
        var strength=new Button{Text="Concrete strength selection…",AutoSize=true,MinimumSize=new Size(175,32)};
        strength.Click+=(_,_)=>Guard(ConcreteStrength);
        _controls.Controls.Add(edit);
        _bottomBar.Controls.AddRange([confirmCode, _apply, strength]);
    }

    internal static HashSet<string> StrengthRoster(EccentricityWriteForm.Table table,string[] names)
    {
        int type=Array.IndexOf(table.Fields,"ComboType"),name=Array.IndexOf(table.Fields,"ComboName");
        if(type<0||name<0||names.Length==0||names.Any(string.IsNullOrWhiteSpace)||names.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=names.Length)
            throw new InvalidDataException("Incomplete concrete combination schema or definition list.");
        var selected=new HashSet<string>(StringComparer.Ordinal);
        foreach(var row in table.Rows)
        {
            if(!row[type].Equals("Strength",StringComparison.OrdinalIgnoreCase)||!names.Contains(row[name])||!selected.Add(row[name]))
                throw new InvalidDataException("Unrecognized, automatic or duplicate design combination. Review in ETABS.");
        }
        return selected;
    }

    private void ConcreteStrength()
    {
        const string key="Concrete Frame Design Load Combination Data";
        var source=ReportSource.Read(_model);
        ModelWriteGuard.Model(_model,source);
        string[] Names()
        {
            int count=0;string[] list=[];
            ModelWriteGuard.Check(_model.RespCombo.GetNameList(ref count,ref list),"Read combinations");
            ModelWriteGuard.Require(count>0&&list.Length==count,"Create and review load combinations first.");
            return list;
        }
        var names=Names();
        var definitions=EccentricityWriteForm.ReadTable(_model,"Load Combination Definitions");
        var table=EccentricityWriteForm.ReadTable(_model,key);
        var before=StrengthRoster(table,names);
        var list=new System.Windows.Controls.ListBox{SelectionMode=System.Windows.Controls.SelectionMode.Multiple,ItemsSource=names};
        foreach(string item in before)list.SelectedItems.Add(item);
        var preview=new System.Windows.Controls.Button{Content="Preview changes",Padding=new System.Windows.Thickness(12,6,12,6),Margin=new System.Windows.Thickness(0,10,0,0)};
        var box=new System.Windows.Controls.DockPanel{Margin=new System.Windows.Thickness(18)};
        var help=new System.Windows.Controls.TextBlock{Text="Select concrete frame strength combinations. Click a row to toggle it. Review all additions and removals before applying.",TextWrapping=System.Windows.TextWrapping.Wrap,Margin=new System.Windows.Thickness(0,0,0,10)};
        System.Windows.Controls.DockPanel.SetDock(help,System.Windows.Controls.Dock.Top);
        System.Windows.Controls.DockPanel.SetDock(preview,System.Windows.Controls.Dock.Bottom);
        box.Children.Add(help);box.Children.Add(preview);box.Children.Add(list);
        var window=new System.Windows.Window{Title="ETABS Helper  /  Concrete strength combinations",Width=520,Height=600,MinWidth=360,MinHeight=300,
            WindowStartupLocation=System.Windows.WindowStartupLocation.CenterOwner,Content=box};
        new System.Windows.Interop.WindowInteropHelper(window).Owner=Handle;
        preview.Click+=(_,_)=>window.DialogResult=true;
        if(window.ShowDialog()!=true)return;
        var after=list.SelectedItems.Cast<string>().ToHashSet(StringComparer.Ordinal);
        ModelWriteGuard.Require(after.Count>0&&!before.SetEquals(after),"Choose a changed, nonempty set.");
        var changes=after.Except(before).Concat(before.Except(after)).ToArray();
        string summary=string.Join(Environment.NewLine,changes.Select(n=>(after.Contains(n)?"Add   ":"Remove   ")+n));
        using var review=new Form{Text="Confirm reviewed strength combinations",Size=new(590,480),StartPosition=FormStartPosition.CenterParent};
        var apply=new Button{Text="Apply reviewed selection to ETABS",Dock=DockStyle.Bottom,AutoSize=true,DialogResult=DialogResult.OK};
        review.Controls.AddRange([new TextBox{Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Both,WordWrap=false,
            Text=source.Path+Environment.NewLine+"Check adopted code and all factors. Partial changes can remain on failure."+Environment.NewLine+summary},apply]);
        if(review.ShowDialog(this)!=DialogResult.OK)return;
        ModelWriteGuard.Model(_model,source);
        ModelWriteGuard.Require(source==ReportSource.Read(_model)&&names.SequenceEqual(Names())&&
            EccentricityWriteForm.Same(definitions,EccentricityWriteForm.ReadTable(_model,"Load Combination Definitions"))&&
            EccentricityWriteForm.Same(table,EccentricityWriteForm.ReadTable(_model,key)),"Definitions or selection changed. Preview again.");
        foreach(string name in changes)ModelWriteGuard.Check(_model.DesignConcrete.SetComboStrength(name,after.Contains(name)),"Update "+name+" (check partial changes)");
        ModelWriteGuard.Require(after.SetEquals(StrengthRoster(EccentricityWriteForm.ReadTable(_model,key),names)),"Strength selection differs on readback. Inspect ETABS.");
        MessageBox.Show(this,"Selection matched on readback. Design was not run.",Text);
    }

    private void Apply(List<Combination> rows)
    {
        if (_model.GetModelIsLocked()) throw new InvalidOperationException("The model is locked. No changes made.");
        var api = _model.RespCombo;
        int count = 0;
        string[] existing = [];
        if (api.GetNameList(ref count, ref existing) != 0 || count < 0 || count > 0 && existing?.Length != count)
            throw new InvalidOperationException("Cannot check current combination names.");
        var cases = CaseNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var reserved = cases.Concat((existing ?? []).Take(count)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
            if (!reserved.Add(row.Name) || row.Family != "Envelope" && !row.Terms.Keys.All(cases.Contains))
                throw new InvalidOperationException($"Name conflict or missing input at {row.Name}. Use fresh numbering and review cases.");
        if (MessageBox.Show(this, $"Add {rows.Count} definitions to {_file}? Review the entire preview first. Failed operations can leave partial additions. No automatic rollback.",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        if (_file != _model.GetModelFilename(true) || _model.GetModelIsLocked())
            throw new InvalidOperationException("Model changed before confirmation.");
        _apply.Enabled = false;
        int verified = 0;
        foreach (var row in rows)
        {
            var kind = row.Family == "Envelope" ? eCNameType.LoadCombo : eCNameType.LoadCase;
            int type = row.Family == "Envelope" ? 1 : 0;
            void Require(bool ok)
            {
                if (!ok) throw new InvalidOperationException($"Stopped at {row.Name}. {verified} verified. Check any partial definition in ETABS.");
            }
            Require(api.Add(row.Name, type) == 0);
            foreach (var term in row.Terms)
            {
                var inputType = kind;
                Require(api.SetCaseList(row.Name, ref inputType, term.Key, term.Value) == 0);
            }
            eCNameType[] kinds = [];
            string[] names = [];
            double[] factors = [];
            int n = 0, actual = -1;
            Require(api.GetTypeCombo(row.Name, ref actual) == 0 && type == actual &&
                api.GetCaseList(row.Name, ref n, ref kinds, ref names, ref factors) == 0 && n == row.Terms.Count &&
                kinds?.Length == n && names?.Length == n && factors?.Length == n &&
                names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == n);
            for (int i = 0; i < n; i++)
                Require(kinds[i] == kind && row.Terms.TryGetValue(names[i], out var f) &&
                    Math.Abs(factors[i] - f) <= Math.Abs(f) * 1e-8);
            verified++;
        }
        MessageBox.Show(this, $"Read back {verified} combinations. Review design assignments separately.", Text);
    }

    private void Schedule()
    {
        Text = "Construction schedule";
        _note.Text = "Proposed days from start. Fill dates uses the cycle and lags. Zero slab lag combines pours. Finishes follow the last slab of each batch. For CSV use the four grid headings. Match actual ETABS steps separately.";
        var levels = GravityInventory.Floors(_model).OrderBy(f => f.ElevationM).Select(f => f.Name).ToArray();
        foreach (string name in new[] { "Storey", "Verticals day", "Slab day", "Finishes day" })
        {
            int i = _input.Columns.Add(name, name);
            _input.Columns[i].SortMode = DataGridViewColumnSortMode.NotSortable;
        }
        _input.Columns[0].ReadOnly = true;
        var cycle = Number("Cycle", 7, 1, 0);
        var lag = Number("Slab lag", 3, 0, 0);
        var finish = Number("Finishes lag", 28, 0, 0);
        var batch = Number("Floors per batch", 1, 1, 0);
        var fill = new Button { Text = "Fill dates", AutoSize = true };
        var import = new Button { Text = "Import CSV…", AutoSize = true };
        _controls.Controls.AddRange([fill, import]);
        _controls.SetFlowBreak(import, true);
        var occupy = Number("Occupancy day", 0, 0, 0);
        var final = Number("Final day", 0, 0, 0);
        var reviews = new TextBox { Width = 170 };
        Field("Extra review days (comma separated)", reviews);
        void Populate(Pour[] pours)
        {
            int last = pours.Max(p => p.Finish);
            if (last < 0 || last > final.Maximum - 365)
                throw new ArgumentException("Check the proposed duration.");
            ConstructionSequence(pours, last, last + 365);
            ResetResults();
            _input.Rows.Clear();
            foreach (var p in pours) _input.Rows.Add(p.Story, p.Vertical, p.Slab, p.Finish);
            occupy.Value = last;
            final.Value = last + 365;
            reviews.Clear();
        }
        void Fill() => Populate(PlanPours(levels, (int)cycle.Value, (int)lag.Value, (int)finish.Value, (int)batch.Value));
        fill.Click += (_, _) => Guard(Fill);
        import.Click += (_, _) => Guard(() =>
        {
            using var dialog = new OpenFileDialog { Filter = "Pour calendar (*.csv)|*.csv" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            using var file = File.OpenText(dialog.FileName);
            Populate(ReadPours(file, levels));
        });
        Fill();
        CalculateButton(() =>
        {
            var pours = _input.Rows.Cast<DataGridViewRow>().Select(row =>
            {
                int Day(int column) => int.TryParse(row.Cells[column].Value?.ToString(), out int d) ? d :
                    throw new ArgumentException($"Enter a whole day for {row.Cells[0].Value}.");
                return new Pour(row.Cells[0].Value.ToString()!, Day(1), Day(2), Day(3));
            }).ToArray();
            var days = reviews.Text.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s, out int day) ? day : throw new ArgumentException("Enter review days as whole numbers."));
            return ConstructionSequence(pours, (int)occupy.Value, (int)final.Value, days.ToArray());
        });
    }

    private void Stages()
    {
        Text = "Construction stages • differential shortening";
        var planning=new Button{Text="Staged case and material plan…",AutoSize=true};
        planning.Click+=(_,_)=>Guard(()=>{using var plan=new StagedConstructionPlanForm(_model);plan.ShowDialog(this);});
        _controls.Controls.Add(planning);
        _note.Text = "Enter ETABS unique joints (comma separated) per stack and slab casting step. Leave unused levels blank. Confirm the two staged cases have matching operations. Post-cast means are positive down. Trial offsets are positive up and never applied to the model.";
        var cases = CaseNames();
        ComboBox Pick(string label)
        {
            var combo = new ComboBox { DataSource = cases.ToArray(), DropDownStyle = ComboBoxStyle.DropDownList, Width = 165 };
            Field(label, combo);
            return combo;
        }
        var elastic = Pick("Elastic");
        var timed = Pick("Time-dependent");
        var offsets = Flag("Trial offsets at one step", false);
        _controls.SetFlowBreak(offsets, true);
        var stepNumber = Number("Target step", 2, 1, 0);
        var block = Number("Floors per block", 1, 1, 0);
        var increment = Number("Round to mm", 5);
        void Toggle() => stepNumber.Enabled = block.Enabled = increment.Enabled = offsets.Checked;
        offsets.CheckedChanged += (_, _) => Toggle();
        Toggle();
        foreach (var name in new[] { "Storey", "Stack A joints", "Stack B joints", "Cast step" })
        {
            var index = _input.Columns.Add(name, name);
            _input.Columns[index].SortMode = DataGridViewColumnSortMode.NotSortable;
            if (index is 1 or 2) _input.Columns[index].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        }
        _input.Columns[0].ReadOnly = true;
        foreach (var level in GravityInventory.Floors(_model).OrderBy(f => f.ElevationM))
            _input.Rows.Add(level.Name);
        var raw = new DataTable("ETABS joint readings • vertical local 3 axis • positive up");
        foreach (string key in new[] { "Storey", "Joint", "Case", "Step type" }) raw.Columns.Add(key);
        raw.Columns.Add("Output step", typeof(double));
        raw.Columns.Add("UZ mm", typeof(double));
        DataTable? stagedReadback=null;
        var source = new Button { Text = "Export joint readings + stage setup…", AutoSize = true, Enabled = false };
        _export.EnabledChanged += (_, _) => source.Enabled = _export.Enabled;
        source.Click += (_, _) => ScheduleExport.Save(this, raw,stagedReadback);
        CalculateButton(() =>
        {
            raw.Rows.Clear();stagedReadback=null;
            if (!_model.GetModelIsLocked()) throw new InvalidOperationException("Run both staged cases in ETABS first.");
            if (elastic.Text == timed.Text) throw new ArgumentException("Choose different staged cases.");
            var pairs = new List<StackPair>();
            int last = -1;
            foreach (DataGridViewRow row in _input.Rows)
            {
                string Cell(int column) => row.Cells[column].Value?.ToString()?.Trim() ?? "";
                if (Cell(1) == "" && Cell(2) == "" && Cell(3) == "") continue;
                if (!int.TryParse(Cell(3), out int cast) || cast < 0 || Cell(1) == "" || Cell(2) == "")
                    throw new ArgumentException($"Complete both stacks and cast step at {Cell(0)}.");
                if (offsets.Checked && block.Value > 1 && last >= 0 && row.Index != last + 1)
                    throw new ArgumentException("For grouped offsets choose consecutive storeys.");
                last = row.Index;
                pairs.Add(new(Cell(0), Cell(1).Split(',', StringSplitOptions.TrimEntries),
                    Cell(2).Split(',', StringSplitOptions.TrimEntries), cast));
            }
            if (pairs.Count == 0) throw new ArgumentException("Enter at least one pair of joint sets.");
            int caseCount = 0;
            string[] analyzed = [];
            int[] states = [];
            if (_model.Analyze.GetCaseStatus(ref caseCount, ref analyzed, ref states) != 0 ||
                analyzed?.Length != caseCount || states?.Length != caseCount ||
                !new[] { elastic.Text, timed.Text }.All(name =>
                    Enumerable.Range(0, caseCount).Any(i => analyzed[i] == name && states[i] == 4)))
                throw new InvalidOperationException("Both staged cases must have finished analysis.");
            foreach(string name in new[]{elastic.Text,timed.Text}){bool selected=false;if(_model.Results.Setup.GetCaseSelectedForOutput(name,ref selected)!=0||!selected)throw new InvalidOperationException("Select both exact staged cases for output in ETABS.");}
            var stagedPair=StagedAssignmentNative.ReadPair(_model,elastic.Text,timed.Text);
            var display = _model.GetPresentUnits();
            double mm = GravityUnits.From(display).Metres * 1000;
            var values = new List<Movement>();
            string? stepType = null;
            foreach (var pair in pairs)
            foreach (string joint in pair.A.Concat(pair.B))
            {
                string label = "", story = "";
                if (_model.PointObj.GetLabelFromName(joint, ref label, ref story) != 0 || story != pair.Story)
                    throw new InvalidOperationException($"Joint '{joint}' does not match storey {pair.Story}.");
                double angleA = 0, angleB = 0, angleC = 0;
                bool advanced = false;
                if (joint.Length == 0 || _model.PointObj.GetLocalAxes(joint, ref angleA, ref angleB, ref angleC, ref advanced) != 0 ||
                    advanced || !(Math.Abs(angleB) + Math.Abs(angleC) < 1e-8))
                    throw new InvalidOperationException($"Cannot verify vertical local 3 axis for joint '{joint}'.");
                int n = 0;
                string[] objects = [], elements = [], names = [], types = [];
                double[] step = [], x = [], y = [], z = [], rx = [], ry = [], rz = [];
                int rc = _model.Results.JointDispl(joint, eItemTypeElm.ObjectElm, ref n, ref objects, ref elements,
                    ref names, ref types, ref step, ref x, ref y, ref z, ref rx, ref ry, ref rz);
                if (joint.Length == 0 || rc != 0 || n == 0 || names?.Length != n || z?.Length != n ||
                    step?.Length != n || objects?.Length != n || types?.Length != n)
                    throw new InvalidOperationException($"Missing joint output for '{joint}'. Select both analysed cases for output in ETABS.");
                for (int i = 0; i < n; i++)
                {
                    if (names[i] != elastic.Text && names[i] != timed.Text) continue;
                    stepType ??= types[i];
                    if (objects[i] != joint || types[i] is not ("Step" or "Stage") || types[i] != stepType ||
                        !double.IsFinite(step[i]) || !double.IsFinite(z[i] * mm))
                        throw new InvalidOperationException($"Check step output and joint identity at {joint}.");
                    values.Add(new(joint, names[i], step[i], z[i] * mm));
                    raw.Rows.Add(pair.Story, joint, names[i], types[i], step[i], z[i] * mm);
                }
            }
            if (display != _model.GetPresentUnits()||stagedPair.Source!=ReportSource.Read(_model)) throw new InvalidOperationException("ETABS source or units changed during extraction.");
            var freshPair=StagedAssignmentNative.ReadPair(_model,elastic.Text,timed.Text);
            if(freshPair.Digest!=stagedPair.Digest||freshPair.Source!=stagedPair.Source)throw new InvalidOperationException("Native staged pair changed during extraction.");
            if (_model.Analyze.GetCaseStatus(ref caseCount,ref analyzed,ref states)!=0||analyzed.Length!=caseCount||states.Length!=caseCount||!new[]{elastic.Text,timed.Text}.All(name=>Enumerable.Range(0,caseCount).Any(k=>analyzed[k]==name&&states[k]==4)))throw new InvalidOperationException("Staged result case status changed during extraction.");
            foreach(string name in new[]{elastic.Text,timed.Text}){bool selected=false;if(_model.Results.Setup.GetCaseSelectedForOutput(name,ref selected)!=0||!selected)throw new InvalidOperationException("Staged output selection changed during extraction.");}
            stagedReadback=freshPair.Detail;
            var profiles=StageProfiles(values, elastic.Text, timed.Text, pairs.ToArray(), offsets.Checked ? (double)stepNumber.Value : null,
                (int)block.Value, (double)increment.Value);
            profiles.Columns.Add("Staged setup readback SHA256");profiles.Columns.Add("Material qualification");
            foreach(DataRow profile in profiles.Rows){profile["Staged setup readback SHA256"]=stagedPair.Digest;profile["Material qualification"]="Compared stage/options/group setup only; concrete time-dependent parameters NOT CHECKED."; }
            return profiles;
        });
        _controls.Controls.Add(source);
    }
}
