using ETABSv1;
using System.ComponentModel;
using System.Data;
using System.Text.Json;

namespace CSiNET8PluginExample1;

public sealed class ColumnScheduleForm : Form
{
    private readonly PropertyGrid _editor = new() { Dock = DockStyle.Fill, ToolbarVisible = false };
    private readonly ListBox _marks = new() { Dock = DockStyle.Fill, HorizontalScrollbar = true };
    private readonly PictureBox _drawing = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly Label _note = new() { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(6) };
    private readonly List<Member> _items = [];
    private bool _dirty;
    private readonly cSapModel? _model;

    public ColumnScheduleForm(cSapModel? model)
    {
        _model = model;
        Text = "Rectangular column schedule • Drafting only";
        Size = new Size(1140, 750);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterParent;
        var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        void ActionButton(string title, Action action)
        {
            var button = new Button { Text = title, AutoSize = true };
            button.Click += (_, _) =>
            {
                try { action(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            tools.Controls.Add(button);
        }
        if (model != null) ActionButton("From ETABS…", Import);
        ActionButton("New", () => Edit(new Member { Mark = $"C{_items.Count + 1}" }));
        ActionButton("Add", () => Commit(false));
        ActionButton("Update", () => Commit(true));
        ActionButton("Remove", () =>
        {
            if (_marks.SelectedIndex < 0) return;
            _items.RemoveAt(_marks.SelectedIndex);
            RefreshMarks(-1);
            _dirty = true;
        });
        ActionButton("Open…", Open);
        ActionButton("Save…", Save);
        ActionButton("Export schedule…", Export);
        var left = new SplitContainer { Dock = DockStyle.Left, Orientation = Orientation.Horizontal,
            Width = 355, Height = 600, SplitterDistance = 435 };
        left.Panel1.Controls.Add(_editor);
        left.Panel2.Controls.Add(_marks);
        Controls.AddRange([_drawing, left, _note, tools, new Label { Text =
            "  Illustrative inputs • All dimensions in mm • Enter hoop spacings and end lengths yourself. Add or update to include edits in the schedule.",
            Height = 34, Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.Maroon }]);
        _marks.SelectedIndexChanged += (_, _) =>
        {
            if (_marks.SelectedIndex >= 0) Edit(_items[_marks.SelectedIndex] with { });
        };
        _editor.PropertyValueChanged += (_, _) => _drawing.Invalidate();
        _drawing.Paint += (_, e) => Draw(e.Graphics);
        _drawing.Resize += (_, _) => _drawing.Invalidate();
        FormClosing += (_, e) => e.Cancel = !MayDiscard();
        Edit(new Member());
    }

    private bool MayDiscard() => !_dirty || MessageBox.Show(this, "Discard unsaved schedule changes?", Text,
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void Edit(Member m)
    {
        _editor.SelectedObject = m;
        _drawing.Invalidate();
    }

    private void Import()
    {
        if (ColumnPicker.Select(this, _model!) is not { } column) return;
        Edit(new Member { Mark = column.Mark, Width = column.WidthMm, Depth = column.DepthMm });
        MessageBox.Show(this, "Only the mark and rectangular dimensions came from ETABS. Review all other sample values before adding.");
    }

    private void RefreshMarks(int index)
    {
        _marks.Items.Clear();
        foreach (var m in _items) _marks.Items.Add($"{m.Mark}   {m.Width:g} × {m.Depth:g}   {m.Count}T{m.Main}");
        _marks.SelectedIndex = index;
    }

    private void Commit(bool update)
    {
        var member = (Member)_editor.SelectedObject!;
        member.Validate();
        int index = update ? _marks.SelectedIndex : _items.Count;
        if (index < 0) throw new InvalidOperationException("Select the member to replace.");
        if (_items.Where((_, i) => i != index).Any(m => string.Equals(m.Mark, member.Mark, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("That mark already exists. Use a unique mark.");
        if (update) _items[index] = member with { };
        else _items.Add(member with { });
        _dirty = true;
        RefreshMarks(index);
    }

    private void Save()
    {
        using var dialog = new SaveFileDialog { Filter = "Column schedule (*.json)|*.json", DefaultExt = "json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(_items, new JsonSerializerOptions { WriteIndented = true }));
        _dirty = false;
    }

    private void Open()
    {
        using var dialog = new OpenFileDialog { Filter = "Column schedule (*.json)|*.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK || !MayDiscard()) return;
        var rows = JsonSerializer.Deserialize<List<Member>>(File.ReadAllText(dialog.FileName))
            ?? throw new InvalidDataException("Empty schedule.");
        foreach (var row in rows) row.Validate();
        if (rows.Select(m => m.Mark).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Count)
            throw new InvalidDataException("Duplicate marks in schedule.");
        _items.Clear();
        _items.AddRange(rows);
        RefreshMarks(rows.Count == 0 ? -1 : 0);
        if (rows.Count == 0) Edit(new Member());
        _dirty = false;
    }

    private void Export()
    {
        if (_items.Count == 0) throw new InvalidOperationException("Add a member before exporting.");
        var table = new DataTable("Rectangular column schedule (mm) • User inputs");
        foreach (var name in new[] { "Mark", "B", "D", "Main cover", "Hoop cover", "Bars per B face", "Bars per D face",
            "Main bars", "Hoop diameter", "Clear height", "End length", "End pitch", "Middle pitch" }) table.Columns.Add(name);
        foreach (var m in _items) table.Rows.Add(m.Mark, m.Width, m.Depth, m.HoopCover + m.Hoop, m.HoopCover, m.Across, m.Down,
            $"{m.Count}T{m.Main}", m.Hoop, m.Height, m.End, m.EndPitch, m.MidPitch);
        ScheduleExport.Save(this, table);
    }

    private void Draw(Graphics g)
    {
        if (_editor.SelectedObject is not Member m) return;
        try { m.Validate(); }
        catch (InvalidDataException ex) { _note.Text = ex.Message; return; }
        _note.Text = $"{m.Count}T{m.Main} • Hoop cover {m.HoopCover:g} mm • T{m.Hoop} at {m.EndPitch} ends / {m.MidPitch} middle. " +
            "Schematic only. Cross-ties, hooks, capacity shear and confinement design excluded.";
        int w = _drawing.Width, h = _drawing.Height;
        if (w < 300 || h < 200) return;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float scale = (float)Math.Min((w * .54 - 50) / m.Width, (h - 130) / m.Depth);
        float b = (float)m.Width * scale, d = (float)m.Depth * scale, x = (w * .54f - b) / 2, y = (h - d) / 2;
        float cover = (float)m.HoopCover * scale, dia = m.Main * scale;
        float offset = cover + m.Hoop * scale + dia / 2;
        using var hoop = new Pen(Color.SteelBlue, Math.Max(1, m.Hoop * scale));
        float inset = cover + m.Hoop * scale / 2;
        g.DrawRectangle(Pens.Black, x, y, b, d);
        g.DrawRectangle(hoop, x + inset, y + inset, b - 2 * inset, d - 2 * inset);
        for (int i = 0; i < m.Across; i++)
        for (int j = 0; j < m.Down; j++)
        {
            if (i != 0 && i != m.Across - 1 && j != 0 && j != m.Down - 1) continue;
            float cx = x + offset + i * (b - 2 * offset) / (m.Across - 1);
            float cy = y + offset + j * (d - 2 * offset) / (m.Down - 1);
            g.FillEllipse(Brushes.Firebrick, cx - dia / 2, cy - dia / 2, dia, dia);
        }
        g.DrawString($"{m.Mark}   •   {m.Width:g} × {m.Depth:g} mm", Font, Brushes.Black, 14, 12);
        g.DrawString($"Section   {m.Count}T{m.Main}", Font, Brushes.Black, x, y + d + 10);
        float left = w * .65f, right = w * .84f, height = h - 128;
        g.DrawRectangle(Pens.Black, left, 60, right - left, height);
        float end = height * m.End / m.Height;
        foreach (var top in new[] { 60f, 60 + height - end })
            g.FillRectangle(Brushes.AliceBlue, left + 1, top, right - left - 2, end);
        for (int z = 0; z < m.End; z += m.EndPitch)
        {
            float delta = z * height / m.Height;
            g.DrawLine(Pens.SteelBlue, left, 60 + delta, right, 60 + delta);
            g.DrawLine(Pens.SteelBlue, left, 60 + height - delta, right, 60 + height - delta);
        }
        for (int z = m.End; z <= m.Height - m.End; z += m.MidPitch)
            g.DrawLine(Pens.Purple, left, 60 + z * height / m.Height, right, 60 + z * height / m.Height);
        g.DrawString($"Ends {m.End} @ {m.EndPitch}", Font, Brushes.SteelBlue, left, 32);
        g.DrawString($"H = {m.Height} mm", Font, Brushes.Black, left, 70 + height);
        g.DrawString($"@ {m.MidPitch}", Font, Brushes.Purple, right + 4, h / 2);
    }

    internal sealed record Member
    {
        [Category("Section")] public string Mark { get; set; } = "C1";
        [Category("Section"), DisplayName("B along local 3")] public double Width { get; set; } = 400;
        [Category("Section"), DisplayName("D along local 2")] public double Depth { get; set; } = 500;
        [Category("Section")] public int Cover { get; set; } = 40;
        [Category("Section"), DisplayName("Cover to main bars")] public bool ToMain { get; set; } = true;
        [Category("Bars"), DisplayName("Diameter")] public int Main { get; set; } = 20;
        [Category("Bars"), DisplayName("Count per B face")] public int Across { get; set; } = 3;
        [Category("Bars"), DisplayName("Count per D face")] public int Down { get; set; } = 4;
        [Category("Hoops"), DisplayName("Diameter")] public int Hoop { get; set; } = 8;
        [Category("Hoops"), DisplayName("Clear height")] public int Height { get; set; } = 3000;
        [Category("Hoops"), DisplayName("End length")] public int End { get; set; } = 500;
        [Category("Hoops"), DisplayName("End pitch")] public int EndPitch { get; set; } = 65;
        [Category("Hoops"), DisplayName("Middle pitch")] public int MidPitch { get; set; } = 200;
        internal int HoopCover => ToMain ? Cover - Hoop : Cover;
        internal int Count => 2 * (Across + Down - 2);

        internal void Validate()
        {
            if (string.IsNullOrWhiteSpace(Mark) || Mark.Length > 160 || Mark.Any(char.IsControl))
                throw new InvalidDataException("Enter a valid member mark.");
            if (!double.IsFinite(Width + Depth) || Width <= 0 || Depth <= 0 || Width > 100000 || Depth > 100000 ||
                Cover is < 0 or > 5000 || Main is < 1 or > 100 || Hoop is < 1 or > 100 || HoopCover < 0 ||
                Across is < 2 or > 100 || Down is < 2 or > 100)
                throw new InvalidDataException("Review section dimensions, cover, diameters and face counts.");
            if (Height is < 1 or > 100000 || End <= 0 || End > Height / 2 || EndPitch <= 0 || MidPitch <= 0 ||
                EndPitch > Height || MidPitch > Height)
                throw new InvalidDataException("Check hoop pitches and both end lengths against the clear height.");
            if (Width <= 2 * (HoopCover + Hoop) + Main * Across || Depth <= 2 * (HoopCover + Hoop) + Main * Down)
                throw new InvalidDataException("Bars overlap or touch. Review the section and bar counts.");
        }
    }
}
