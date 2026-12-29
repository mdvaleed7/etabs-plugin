using System.Globalization;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal sealed partial class SetupReviewForm
{
    internal sealed record ModalVector(string Type, string Name, double Target, bool Correction, int Cycles)
    {
        internal string Display(bool ritz) => $"{Type} {Name}, {Target:R}%, " +
            (ritz ? $"{Cycles} cycles" : $"static correction {(Correction ? "on" : "off")}");
    }

    internal sealed record EigenOptions(double Shift, double Cutoff, double Tolerance, int AutoShift)
    {
        public override string ToString() => $"Shift {Shift:R} Hz, cutoff {Cutoff:R} Hz, tolerance {Tolerance:R}, auto {AutoShift}";
    }

    internal static void ValidateModalEdit(bool ritz, ModalVector[] rows, EigenOptions? eigen,
        string[] patterns, string[] links)
    {
        if (ritz) Require(eigen == null && rows.Length > 0, "Ritz needs at least one starting load and no Eigen parameters.");
        else Require(eigen != null && double.IsFinite(eigen.Shift) && double.IsFinite(eigen.Cutoff) && eigen.Cutoff >= 0 &&
            double.IsFinite(eigen.Tolerance) && eigen.Tolerance > 0 && eigen.AutoShift is 0 or 1, "Check Eigen frequencies, positive tolerance and shift option.");
        var used = new HashSet<(string, string)>();
        foreach (var row in rows)
        {
            if (row == null) throw new InvalidDataException("Missing modal vector.");
            Require(!string.IsNullOrWhiteSpace(row.Name) && !row.Name.Any(char.IsControl) && used.Add((row.Type, row.Name)),
                "Use a unique type and exact name for each vector.");
            Require(row.Type switch
            {
                "Accel" => row.Name is "UX" or "UY" or "UZ" or "RX" or "RY" or "RZ",
                "Load" => patterns.Count(n => n == row.Name) == 1,
                "Link" => links.Count(n => n == row.Name) == 1,
                _ => false
            }, $"Unrecognised or ambiguous modal vector {row.Type} {row.Name}.");
            Require(double.IsFinite(row.Target) && row.Target is >= 0 and <= 100 &&
                (ritz ? !row.Correction && row.Cycles >= 0 : row.Cycles == 0), "Check target percentage and method-specific vector settings.");
        }
    }

    private ModalVector[] ReadModalVectors(string c, bool ritz)
    {
        int n = 0;
        string[] types = [], names = [];
        int[] cycles = [];
        double[] targets = [];
        bool[] correction = [];
        var cases = _model.LoadCases;
        Check(ritz ? cases.ModalRitz.GetLoads(c, ref n, ref types, ref names, ref cycles, ref targets)
            : cases.ModalEigen.GetLoads(c, ref n, ref types, ref names, ref targets, ref correction), $"Read vectors of {c}");
        if (n == 0 && (types == null || types.Length == 0) && (names == null || names.Length == 0) &&
            (targets == null || targets.Length == 0) && (ritz ? cycles?.Length : correction?.Length) is null or 0) return [];
        Require(n > 0 && types?.Length == n && names?.Length == n && targets?.Length == n &&
            (ritz ? cycles?.Length : correction?.Length) == n, $"Incomplete modal vectors for {c}.");
        return Enumerable.Range(0, n).Select(i => new ModalVector(types![i], names![i], targets![i],
            !ritz && correction![i], ritz ? cycles![i] : 0)).ToArray();
    }

    private EigenOptions? ReadEigenOptions(string c, bool ritz)
    {
        if (ritz) return null;
        double shift = 0, cutoff = 0, tolerance = 0;
        int auto = 0;
        Check(_model.LoadCases.ModalEigen.GetParameters(c, ref shift, ref cutoff, ref tolerance, ref auto), $"Read Eigen parameters of {c}");
        return new(shift, cutoff, tolerance, auto);
    }

    private void CheckModalEdit(bool ritz, ModalVector[] rows, EigenOptions? settings)
    {
        string[] Roster(string type)
        {
            if (!rows.Any(q => q.Type == type)) return [];
            int n = 0;
            string[] names = [];
            Check(type == "Load" ? _model.LoadPatterns.GetNameList(ref n, ref names) : _model.LinkObj.GetNameList(ref n, ref names),
                $"Read {type} names");
            Require(n > 0 && names?.Length == n, $"Missing {type} names.");
            return names!;
        }
        ValidateModalEdit(ritz, rows, settings, Roster("Load"), Roster("Link"));
    }

    private void WriteVectors(string name, bool ritz, ModalVector[] rows)
    {
        var types = rows.Select(v => v.Type).ToArray();
        var names = rows.Select(v => v.Name).ToArray();
        var targets = rows.Select(v => v.Target).ToArray();
        var cycles = rows.Select(v => v.Cycles).ToArray();
        var corrections = rows.Select(v => v.Correction).ToArray();
        var cases = _model.LoadCases;
        Check(ritz ? cases.ModalRitz.SetLoads(name, rows.Length, ref types, ref names, ref cycles, ref targets)
            : cases.ModalEigen.SetLoads(name, rows.Length, ref types, ref names, ref targets, ref corrections), "Set modal vectors");
    }

    private void EditModalVectors(string c)
    {
        Snapshot();
        var source = ReportSource.Read(_model);
        ModelWriteGuard.Model(_model, source);
        Require(CaseNames(eLoadCaseType.Modal).Count(x => x == c) == 1, "Select an exact existing modal case.");
        bool ritz = IsRitz(c);
        var modes = ReadModes(c, ritz);
        var original = ReadModalVectors(c, ritz);
        var previous = ReadEigenOptions(c, ritz);
        CheckModalEdit(ritz, original, previous);

        using var editor = new Form { Text = $"{c} • {(ritz ? "Ritz starting vectors" : "Eigen load data and parameters")}",
            Size = new(865, 488), MinimumSize = new(715, 440), StartPosition = FormStartPosition.CenterParent };
        var grid = new DataGridView { Dock = DockStyle.Fill, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
        var types = new DataGridViewComboBoxColumn { HeaderText = "Type" };
        types.Items.AddRange("Accel", "Load", "Link");
        grid.Columns.Add(types);
        grid.Columns.Add("vector", "Direction or exact name");
        grid.Columns.Add("target", "Target (%)");
        grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Static correction", Visible = !ritz });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Max cycles", Visible = ritz });
        foreach (var v in original) grid.Rows.Add(v.Type, v.Name, v.Target.ToString("R"), v.Correction, v.Cycles);
        var note = new Label { Dock = DockStyle.Top, Height = 52, Padding = new(6),
            Text = "Accel uses UX, UY, UZ, RX, RY or RZ. Load and Link require the exact pattern or link object name.\n" +
            (ritz ? "Ritz needs at least one starting vector." : "Delete all rows to request standard Eigen without load vectors. Review every removal in the preview.") };
        var options = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Visible = !ritz, Padding = new(4) };
        TextBox NumberBox(string label, double? value)
        {
            var box = new TextBox { AccessibleName = label, Text = value?.ToString("R") ?? "", Width = 102 };
            options.Controls.AddRange([new Label { Text = label, AutoSize = true, Margin = new(4, 7, 2, 3) }, box]);
            return box;
        }
        var shift = NumberBox("Shift (Hz)", previous?.Shift);
        var cutoff = NumberBox("Cutoff (Hz)", previous?.Cutoff);
        var tolerance = NumberBox("Tolerance", previous?.Tolerance);
        var auto = new CheckBox { Text = "Auto shift", AutoSize = true, Checked = previous?.AutoShift == 1 };
        options.Controls.Add(auto);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var review = new Button { Text = "Preview changes", AutoSize = true };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        editor.CancelButton = cancel;
        actions.Controls.AddRange([review, cancel]);
        editor.Controls.AddRange([grid, options, note, actions]);
        UiTheme.Apply(editor);

        ModalVector[] proposed = [];
        EigenOptions? settings = null;
        review.Click += (_, _) =>
        {
            try
            {
                Require(grid.EndEdit(), "Complete the current cell.");
                double Parse(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.CurrentCulture);
                proposed = grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).Select(row =>
                {
                    string Cell(int i) => row.Cells[i].Value?.ToString()?.Trim() ?? "";
                    return new ModalVector(Cell(0), Cell(1), Parse(Cell(2)), !ritz && row.Cells[3].Value is true,
                        ritz ? int.Parse(Cell(4), CultureInfo.CurrentCulture) : 0);
                }).ToArray();
                settings = ritz ? null : new(Parse(shift.Text), Parse(cutoff.Text), Parse(tolerance.Text), auto.Checked ? 1 : 0);
                CheckSnapshot();
                CheckModalEdit(ritz, proposed, settings);
                Require(!original.SequenceEqual(proposed) || previous != settings, "No fields changed.");
                editor.DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { MessageBox.Show(editor, ex.Message, "Cannot preview", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        if (editor.ShowDialog(this) != DialogResult.OK) return;

        void VerifyOriginal()
        {
            CheckSnapshot();
            ModelWriteGuard.Model(_model, source);
            Require(source == ReportSource.Read(_model) && IsRitz(c) == ritz && ReadModes(c, ritz) == modes &&
                ReadModalVectors(c, ritz).SequenceEqual(original) && ReadEigenOptions(c, ritz) == previous,
                "Model or case changed. Read the case again.");
            CheckModalEdit(ritz, proposed, settings);
        }
        VerifyOriginal();
        var table = Table("Modal load data", "Case", "Row", "Before", "Proposed");
        for (int i = 0; i < Math.Max(proposed.Length, original.Length); i++)
            table.Rows.Add(c, i + 1, i < original.Length ? original[i].Display(ritz) : "New",
                i < proposed.Length ? proposed[i].Display(ritz) : "Remove");
        if (!ritz) table.Rows.Add(c, "Parameters", previous, settings);
        bool replace = !original.SequenceEqual(proposed);
        string operation = !replace ? "Keep all load vectors." : proposed.Length == 0
            ? "Remove ALL Eigen load vectors." : $"Replace {original.Length} load vectors with the {proposed.Length} shown.";
        Present(table, $"{c} • {operation} {(previous != settings ? "Update Eigen parameters." : "")}", () =>
        {
            VerifyOriginal();
            if (replace)
            {
                WriteVectors(c, ritz, proposed);
                Require(ReadModalVectors(c, ritz).SequenceEqual(proposed), "Modal load readback differs. Inspect the case before continuing.");
            }
            if (settings != null && settings != previous)
                Check(_model.LoadCases.ModalEigen.SetParameters(c, settings.Shift, settings.Cutoff, settings.Tolerance, settings.AutoShift),
                    "Set Eigen parameters");
            Require(IsRitz(c) == ritz && ReadModes(c, ritz) == modes && ReadModalVectors(c, ritz).SequenceEqual(proposed) &&
                ReadEigenOptions(c, ritz) == settings, "Modal case differs on readback. Inspect ETABS.");
        });
    }
}
