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
        Text = "Columns and wall boundaries • Cage review";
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
        ActionButton("Hoop options…", Options);
        ActionButton("Reviewed mixed cage…", () =>
        {
            var m=(Member)_editor.SelectedObject!;m.Validate();
            var geometry=new MixedPerimeterReview.Geometry(m.Mark,m.Kind.ToString(),m.Width,m.Round?m.Width:m.Depth,m.Across,m.Down,m.RoundCount,m.HoopCover,m.Hoop,m.Height,m.End,m.EndPitch,m.MidPitch,m.FullHeight);
            using var dialog=new MixedPerimeterForm(geometry,m.Layout().Points.Select(p=>p.D).ToArray(),"Review member "+m.Mark+"; enter actual drawing/model revision. Current member values are trial inputs.");
            if(dialog.ShowDialog(this)==DialogResult.OK&&dialog.AcceptedDiameters is { } bars)
            {
                Edit(m with{Diameters=string.Join(",",bars)});
                _note.Text="Reviewed diameters transferred to editor only. Add or Update to commit schedule. Reviewed offsets and cuts stay in separate export; legacy spacing/confinement not approved.";
            }
        });
        ActionButton("Column / wall forces…", () =>
        {
            using var dialog = new DetailForceForm(_model);
            dialog.ShowDialog(this);
        });
        if(model!=null) ActionButton("Connected joint capacities…",()=>{using var dialog=new ConnectedJointForm(model);dialog.ShowDialog(this);});
        ActionButton("Full wall / web detailing…",()=>{using var dialog=new WallWebForm();dialog.ShowDialog(this);});
        ActionButton("Grouped full wall assemblies…",()=>{using var dialog=new WallAssemblyGroupForm(_model);dialog.ShowDialog(this);});
        ActionButton("Grouped confinement review…",()=>{using var dialog=new GroupedConfinementForm(_model);dialog.ShowDialog(this);});
        if(model!=null) ActionButton("Connected confinement trial…",()=>{using var dialog=new ConnectedConfinementForm(model);dialog.ShowDialog(this);});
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
        ActionButton("Cage DXF…", ExportCage);
        ActionButton("Selected BBS…", () =>
        {
            if (_editor.SelectedObject is not Member member) throw new InvalidOperationException("Select a column first.");
            member.Validate();
            using var form = new BarScheduleForm(member.Mark, BarScheduleForm.ColumnSeeds(member));
            form.ShowDialog(this);
        });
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
        Edit(new Member { Mark = column.Mark, Width = column.WidthMm, Depth = column.DepthMm,
            Kind = column.Round ? MemberType.CircularColumn : MemberType.Column });
        MessageBox.Show(this, "Only the mark, shape and dimensions came from ETABS. Review all other sample values before adding.");
    }

    private void RefreshMarks(int index)
    {
        _marks.Items.Clear();
        foreach (var m in _items) _marks.Items.Add($"{m.Mark}   {m.SizeLabel}   {m.Layout().Notation}");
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
        var table = new DataTable("Cage schedule (mm) • Trial geometry • Round column diameter in B");
        foreach (var name in new[] { "Mark", "B", "D", "Main cover", "Hoop cover", "Bars per B face", "Bars per D face",
            "Main bars", "Hoop diameter", "Clear height", "End length", "End pitch limit", "Middle pitch limit", "Member",
            "Area mm²", "Clear B", "Clear D", "Ties per hoop", "Hoops", "Actual end pitch", "Actual middle pitch",
            "Full height", "Clockwise diameters", "Start bar", "Total ties" }) table.Columns.Add(name);
        foreach (var m in _items)
        {
            var cage = m.Layout();
            table.Rows.Add(m.Mark, m.Width, m.Round ? null : m.Depth, m.HoopCover + m.Hoop, m.HoopCover,
                m.Round ? null : m.Across, m.Round ? null : m.Down, cage.Notation, m.Hoop, m.Height, m.FullHeight ? null : m.End, m.EndPitch,
                m.FullHeight ? null : m.MidPitch, m.Kind, cage.MainArea, cage.ClearX, cage.ClearY, cage.Ties,
                cage.Levels.Length, cage.EndSpacing, cage.MidSpacing == 0 ? null : cage.MidSpacing, m.FullHeight,
                string.Join(", ", cage.Points.Select(p => p.D)), m.Round ? "Top" : "Top left", cage.Levels.Length * cage.Ties);
        }
        ScheduleExport.Save(this, table);
    }

    private void ExportCage()
    {
        var member = (Member)_editor.SelectedObject!;
        member.Validate();
        using var dialog = new SaveFileDialog { Filter = "Cage drawing in mm|*.dxf", FileName = "Cage-trial", DefaultExt = "dxf" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        string temp = Path.Combine(Path.GetDirectoryName(dialog.FileName)!, Path.GetRandomFileName());
        try
        {
            using (var writer = new StreamWriter(new FileStream(temp, FileMode.CreateNew, FileAccess.Write)))
                WriteCage(writer, member);
            File.Move(temp, dialog.FileName, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    internal static void WriteCage(TextWriter writer, Member m)
    {
        m.Validate();
        var cage = m.Layout();
        double b = m.Width, d = m.Round ? b : m.Depth, inset = m.HoopCover + m.Hoop / 2d;
        void Pair(int code, object value) => writer.WriteLine(FormattableString.Invariant($"{code}\n{value}"));
        void Entity(string kind, string layer, string type)
        {
            Pair(0, kind); Pair(100, "AcDbEntity"); Pair(8, layer); Pair(100, type);
        }
        void Point(double x, double y) { Pair(10, x); Pair(20, y); Pair(30, 0); }
        void Line(string layer, double x, double y, double xx, double yy)
        {
            Entity("LINE", layer, "AcDbLine"); Point(x, y);
            Pair(11, xx); Pair(21, yy); Pair(31, 0);
        }
        void Rect(string layer, double x, double y, double width, double height)
        {
            Line(layer, x, y, x + width, y);
            Line(layer, x + width, y, x + width, y + height);
            Line(layer, x + width, y + height, x, y + height);
            Line(layer, x, y + height, x, y);
        }
        void Circle(string layer, double x, double y, double radius)
        {
            Entity("CIRCLE", layer, "AcDbCircle"); Point(x, y); Pair(40, radius);
        }
        void Label(double x, double y, string value)
        {
            if (System.Text.Encoding.UTF8.GetByteCount(value) > 255)
                throw new InvalidDataException("Shorten the member mark before exporting the DXF.");
            Entity("TEXT", "ANNOTATIONS", "AcDbText"); Point(x, y);
            Pair(40, 20); Pair(1, value); Pair(100, "AcDbText");
        }
        Pair(0, "SECTION"); Pair(2, "HEADER"); Pair(9, "$ACADVER"); Pair(1, "AC1021");
        Pair(9, "$INSUNITS"); Pair(70, 4); Pair(0, "ENDSEC"); Pair(0, "SECTION"); Pair(2, "ENTITIES");
        Label(0, Math.Max(d, m.Height) + 100, $"{m.Mark}   DRAFT ONLY - NOT FOR CONSTRUCTION   mm   {m.Kind}");
        Label(0, Math.Max(d, m.Height) + 55, "Verify cage, confinement, hooks and clearances. No code checks or bar cut lengths.");
        if (m.Round)
        {
            Circle("SECTION", b / 2, d / 2, b / 2);
            Circle("HOOPS", b / 2, d / 2, b / 2 - inset);
        }
        else
        {
            Rect("SECTION", 0, 0, b, d);
            Rect("HOOPS", inset, inset, b - 2 * inset, d - 2 * inset);
        }
        foreach (var bar in cage.Points) Circle("MAIN", bar.X, d - bar.Y, bar.D / 2d);
        foreach (var tie in cage.CrossTies)
        {
            var a = cage.Points[tie.A];
            var z = cage.Points[tie.B];
            Line("TIES", a.X, d - a.Y, z.X, d - z.Y);
        }
        Label(0, -50, $"{m.SizeLabel}   {cage.Notation}");
        Label(0, -100, $"T{m.Hoop} hoop + {cage.Ties} ties per level");
        double x = b + 700;
        Rect("ELEVATION", x, 0, b, m.Height);
        foreach (double z in cage.Levels) Line("HOOPS", x + inset, z, x + b - inset, z);
        Label(x, -50, $"H = {m.Height}, {cage.Levels.Length} hoops");
        Label(x, -100, m.FullHeight ? $"Full height pitch {cage.EndSpacing:0.##}" :
            $"Ends {m.End} at {cage.EndSpacing:0.##}, middle at {cage.MidSpacing:0.##}");
        Pair(0, "ENDSEC"); Pair(0, "EOF");
    }

    private void Options()
    {
        var current = (Member)_editor.SelectedObject!;
        using var dialog = new Form { Text = "Hoop options • Geometry only, mm", Size = new(970, 360),
            StartPosition = FormStartPosition.CenterParent };
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
            AllowUserToDeleteRows = false, AllowUserToAddRows = false, MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
        var button = new Button { Text = "Use selected trial in editor", Dock = DockStyle.Bottom, Height = 38 };
        dialog.Controls.AddRange([grid, button]);
        foreach (string title in new[] { "Hoop", "Cover", "Core B × D", "Clear B", "Clear D", "Ties per hoop",
            "Hoops", "End pitch", "Mid pitch", "Review" }) grid.Columns.Add(title, title);
        foreach (int dia in new[] { 8, 10, 12, 16, 20, 25 })
        {
            var trial = current with { Hoop = dia };
            try
            {
                trial.Validate();
                var c = trial.Layout();
                string reviewText = c.Points.Select(p=>p.D).Distinct().Count()>1 ? "Mixed-diameter geometry only; confinement NOT CHECKED" : trial.Round
                    ? "Check spiral/circular confinement separately"
                    : DetailEngine.EvaluateColumnConfinement(trial.Width, trial.Depth, trial.HoopCover, trial.ConcreteFck, trial.TieFy,
                        trial.Hoop, Math.Max(2, 2 + Math.Min(trial.Across - 2, trial.Down - 2)), c.EndSpacing, c.Points[0].D).Summary;
                int i = grid.Rows.Add(dia, trial.HoopCover, $"{c.CoreB:g} × {c.CoreD:g}", $"{c.ClearX:F2}",
                    $"{c.ClearY:F2}", c.Ties, c.Levels.Length, $"{c.EndSpacing:F2}",
                    c.MidSpacing == 0 ? "—" : $"{c.MidSpacing:F2}", reviewText);
                grid.Rows[i].Tag = trial;
            }
            catch (InvalidDataException ex)
            {
                int i = grid.Rows.Add(dia);
                grid.Rows[i].Cells["Review"].Value = ex.Message;
                grid.Rows[i].DefaultCellStyle.BackColor = Color.MistyRose;
            }
        }
        button.Click += (_, _) =>
        {
            if (grid.CurrentRow?.Tag is not Member m) return;
            Edit(m);
            dialog.Close();
        };
        dialog.ShowDialog(this);
    }

    private void Draw(Graphics g)
    {
        if (_editor.SelectedObject is not Member m) return;
        try { m.Validate(); }
        catch (InvalidDataException ex) { _note.Text = ex.Message; return; }
        var c = m.Layout();
        string clear = m.Round ? $"min clear {c.ClearX:F1}" : $"clear B / D {c.ClearX:F1} / {c.ClearY:F1}";
        double grossArea = m.Round ? Math.PI * m.Width * m.Width / 4.0 : m.Width * m.Depth;
        double rhoPct = 100.0 * c.MainArea / grossArea;
        string codeLine = c.Points.Select(p=>p.D).Distinct().Count()>1 ? $"ρ={rhoPct:F2}% • Mixed bar code/confinement review NOT CHECKED; use reviewed cage geometry." : m.Round
            ? $"ρ={rhoPct:F2}% (IS 456: 0.8%–4%). Verify spiral/hoop confinement and capacity shear."
            : $"ρ={rhoPct:F2}% ({(rhoPct is >= 0.8 and <= 4.0 ? "OK" : "CHECK 0.8-4%")}) • " +
              DetailEngine.EvaluateColumnConfinement(m.Width, m.Depth, m.HoopCover, m.ConcreteFck, m.TieFy,
                  m.Hoop, Math.Max(2, 2 + Math.Min(m.Across - 2, m.Down - 2)), c.EndSpacing, c.Points[0].D).Summary;
        _note.Text = $"{m.Kind}  •  {c.Notation} = {c.MainArea:F1} mm²  •  {clear} mm  •  " +
            $"{c.Levels.Length} T{m.Hoop} hoops + {c.Ties} ties/level  •  hoop cover {m.HoopCover} mm.\r\n" + codeLine;
        int w = _drawing.Width, h = _drawing.Height;
        if (w < 300 || h < 200) return;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        double depth = m.Round ? m.Width : m.Depth;
        float scale = (float)Math.Min((w * .54 - 50) / m.Width, (h - 130) / depth);
        float b = (float)m.Width * scale, d = (float)depth * scale, x = (w * .54f - b) / 2, y = (h - d) / 2;
        float cover = m.HoopCover * scale;
        using var hoop = new Pen(Color.SteelBlue, Math.Max(1, m.Hoop * scale));
        float inset = cover + m.Hoop * scale / 2;
        if (m.Round)
        {
            g.DrawEllipse(Pens.Black, x, y, b, d);
            g.DrawEllipse(hoop, x + inset, y + inset, b - 2 * inset, d - 2 * inset);
        }
        else
        {
            g.DrawRectangle(Pens.Black, x, y, b, d);
            g.DrawRectangle(hoop, x + inset, y + inset, b - 2 * inset, d - 2 * inset);
        }
        PointF Centre(int i) => new(x + (float)c.Points[i].X * scale, y + (float)c.Points[i].Y * scale);
        using var tie = new Pen(Color.DarkCyan, Math.Max(1, m.Hoop * scale / 2));
        foreach (var pair in c.CrossTies) g.DrawLine(tie, Centre(pair.A), Centre(pair.B));
        for (int i = 0; i < c.Bars; i++)
        {
            var p = Centre(i);
            float dia = c.Points[i].D * scale;
            g.FillEllipse(i == 0 ? Brushes.DarkGoldenrod : Brushes.Firebrick, p.X - dia / 2, p.Y - dia / 2, dia, dia);
        }
        g.DrawString($"{m.Mark}   •   {m.SizeLabel} mm", Font, Brushes.Black, 14, 12);
        g.DrawString($"Section   {c.Notation}", Font, Brushes.Black, x, y + d + 10);
        float left = w * .65f, right = w * .84f, height = h - 128;
        g.DrawRectangle(Pens.Black, left, 60, right - left, height);
        float end = m.FullHeight ? height / 2 : height * m.End / m.Height;
        foreach (var top in new[] { 60f, 60 + height - end })
            g.FillRectangle(Brushes.AliceBlue, left + 1, top, right - left - 2, end);
        foreach (double z in c.Levels)
        {
            float pos = 60 + (float)(z * height / m.Height);
            g.DrawLine(m.FullHeight || z <= m.End || z >= m.Height - m.End ? Pens.SteelBlue : Pens.Purple,
                left, pos, right, pos);
        }
        string zone = m.FullHeight ? "Full" : $"Ends {m.End}";
        g.DrawString($"{zone} @ {c.EndSpacing:0.##}", Font, Brushes.SteelBlue, left, 32);
        g.DrawString($"H = {m.Height} mm", Font, Brushes.Black, left, 70 + height);
        if (c.MidSpacing > 0) g.DrawString($"@ {c.MidSpacing:0.##}", Font, Brushes.Purple, right + 4, h / 2);
    }

    internal enum MemberType { Column, WallBoundary, CircularColumn }

    internal sealed record Member
    {
        [Category("Section")] public MemberType Kind { get; set; }
        [Category("Section")] public string Mark { get; set; } = "C1";
        [Category("Section"), DisplayName("B local 3 or diameter")] public double Width { get; set; } = 400;
        [Category("Section"), DisplayName("D along local 2")] public double Depth { get; set; } = 500;
        [Category("Section")] public int Cover { get; set; } = 40;
        [Category("Section"), DisplayName("Cover to main bars")] public bool ToMain { get; set; } = true;
        [Category("Bars"), DisplayName("Diameter")] public int Main { get; set; } = 20;
        [Category("Bars"), DisplayName("Count per B face")] public int Across { get; set; } = 3;
        [Category("Bars"), DisplayName("Count per D face")] public int Down { get; set; } = 4;
        [Category("Bars"), DisplayName("Circular count")] public int RoundCount { get; set; } = 8;
        [Category("Bars"), DisplayName("Individual diameters"), Description("Optional comma-separated diameters clockwise from top left (top on a circle). Overrides the default diameter.")]
        public string Diameters { get; set; } = "";
        [Category("Hoops"), DisplayName("Diameter")] public int Hoop { get; set; } = 8;
        [Category("Hoops"), DisplayName("Clear height")] public int Height { get; set; } = 3000;
        [Category("Hoops"), DisplayName("End length")] public int End { get; set; } = 500;
        [Category("Hoops"), DisplayName("End pitch")] public int EndPitch { get; set; } = 65;
        [Category("Hoops"), DisplayName("Middle pitch")] public int MidPitch { get; set; } = 200;
        [Category("Hoops"), DisplayName("Full height end pitch")] public bool FullHeight { get; set; }
        [Category("Materials"), DisplayName("Concrete fck (MPa)")] public double ConcreteFck { get; set; } = 30;
        [Category("Materials"), DisplayName("Tie fy (MPa)")] public double TieFy { get; set; } = 500;
        internal int HoopCover => ToMain ? Cover - Hoop : Cover;
        internal bool Round => Kind == MemberType.CircularColumn;
        internal string SizeLabel => Round ? $"Ø{Width:g}" : $"{Width:g} × {Depth:g}";
        internal int Count => Round ? RoundCount : 2 * (Across + Down - 2);
        internal DetailEngine.Cage Layout() => DetailEngine.Layout(Width, Depth, Across, Down, Main, HoopCover, Hoop,
            Height, End, EndPitch, MidPitch, FullHeight, Round ? RoundCount : 0, Diameters);

        internal void Validate()
        {
            if (string.IsNullOrWhiteSpace(Mark) || Mark.Length > 160 || Mark.Any(char.IsControl))
                throw new InvalidDataException("Enter a valid member mark.");
            if (!Enum.IsDefined(Kind) || Cover is < 0 or > 5000 || Round && RoundCount < 3)
                throw new InvalidDataException("Check member type, circular count and cover.");
            Layout();
        }
    }
}
