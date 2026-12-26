using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using ETABSv1;
using Joint = CSiNET8PluginExample1.GeometricTopologyAnalyzer.Point;

namespace CSiNET8PluginExample1;

internal sealed class BeamPlanForm : Form
{
    private sealed record Beam(string Name, string Label, string Section, Joint A, Joint B)
    {
        public int Group => Math.Abs(A.Y - B.Y) < 0.0001 ? 0 : Math.Abs(A.X - B.X) < 0.0001 ? 1 : 2;
        public double X => (A.X + B.X) / 2;
        public double Y => (A.Y + B.Y) / 2;
    }

    private readonly cSapModel _model;
    private readonly ComboBox _story = new() { Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _verticalOrder = new() { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Y beam numbering order" };
    private readonly NumericUpDown _lineTolerance = new() { Width = 75, Minimum = 0, Maximum = 5000, Value = 300, Increment = 50, AccessibleName = "Line tolerance in millimetres" };
    private BeamPlanNumbering.Options _numbering = new(300, false);
    private readonly ListBox _list = new() { Dock = DockStyle.Left, Width = 270, HorizontalScrollbar = true };
    private readonly Panel _view = new() { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly PictureBox _plan = new() { BackColor = Color.White };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 32, TextAlign = ContentAlignment.MiddleLeft };
    private readonly DataGridView _results = new()
    {
        Dock = DockStyle.Bottom, Height = 195, ReadOnly = true, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells
    };
    private Beam[] _beams = [];
    private float _zoom = 1;
    private double _minX, _maxY, _width, _height;

    public BeamPlanForm(cSapModel model,string? initialStory=null)
    {
        _model = model;
        Text = "Beam plan and numbering";
        Size = new Size(1200, 800);
        MinimumSize = new Size(900, 570);
        StartPosition = FormStartPosition.CenterParent;
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        toolbar.Controls.Add(new Label { Text = "Story", AutoSize = true, Margin = new Padding(4, 7, 5, 0) });
        toolbar.Controls.Add(_story);
        toolbar.Controls.Add(new Label { Text = "Y beams", AutoSize = true, Margin = new Padding(4, 7, 5, 0) });
        _verticalOrder.Items.AddRange(["Columns left to right", "Rows bottom to top"]);
        _verticalOrder.SelectedIndex = 0;
        toolbar.Controls.Add(_verticalOrder);
        toolbar.Controls.Add(new Label { Text = "Line tolerance (mm)", AutoSize = true, Margin = new Padding(4, 7, 5, 0) });
        toolbar.Controls.Add(_lineTolerance);
        _verticalOrder.SelectedIndexChanged += (_, _) => NumberingChanged();
        _lineTolerance.ValueChanged += (_, _) => NumberingChanged();
        void Add(string caption, Action action)
        {
            var button = new Button { Text = caption, AutoSize = true };
            button.Click += (_, _) => action();
            toolbar.Controls.Add(button);
        }
        Add("Scan beams", Scan);
        Add("Detail selected…", () => Detail(false));
        Add("Detail straight line…", () => Detail(false, true));
        Add("Detail floor…", () => Detail(true));
        Add("Zoom in", () => Zoom(_zoom * 1.4f));
        Add("Zoom out", () => Zoom(_zoom / 1.4f));
        Add("Fit", () => Zoom(1));
        Add("Save PNG…", () => SavePlan(false));
        Add("Export DXF…", () => SavePlan(true));
        Add("Export SVG…", SavePlanSvg);
        Add("Export design table…", () =>
        {
            if (_list.SelectedIndex < 0 || _results.Rows.Count == 0)
            {
                MessageBox.Show(this, "Select a beam with ETABS design results first.");
                return;
            }
            var table = new System.Data.DataTable($"{_story.Text} • {_list.SelectedItem}");
            foreach (DataGridViewColumn column in _results.Columns) table.Columns.Add(column.HeaderText);
            foreach (DataGridViewRow row in _results.Rows)
                table.Rows.Add(row.Cells.Cast<DataGridViewCell>().Select(c => c.Value).ToArray());
            SessionReportStore.RecordModuleRun("15  RC beam detailing", table);
            ScheduleExport.Save(this, table);
        });
        _view.Controls.Add(_plan);
        Controls.AddRange([_view, _list, _status, _results, toolbar]);
        foreach (var heading in new[] { "From I (m)", "Top (mm²)", "Bottom (mm²)", "Shear (mm²/m)",
            "Torsion L (mm²)", "Torsion T (mm²/m)", "ETABS errors", "ETABS warnings",
            "Top combo", "Bottom combo", "Shear combo", "Torsion L combo", "Torsion T combo" })
            _results.Columns.Add(heading, heading);

        _plan.Paint += (_, e) => DrawPlan(e.Graphics, _plan.Size, _list.SelectedIndex);
        _view.Resize += (_, _) => Zoom(_zoom);
        _plan.MouseClick += (_, e) => PickBeam(e.Location);
        _list.SelectedIndexChanged += (_, _) => ReadResults();
        _story.SelectedIndexChanged += (_, _) => Scan();
        Shown += (_, _) =>
        {
            try
            {
                int n = 0;
                string[] stories = [];
                if (_model.Story.GetNameList(ref n, ref stories) != 0 || n < 1 || stories?.Length != n)
                    throw new InvalidOperationException("No ETABS story list available.");
                _story.Items.AddRange(stories);
                _story.SelectedItem = initialStory!=null&&_story.Items.Contains(initialStory)?initialStory:_story.Items[0];
            }
            catch (Exception ex) { _status.Text = ex.Message; }
        };
    }

    private void ClearScannedPlan()
    {
        _beams = [];
        _list.Items.Clear();
        _results.Rows.Clear();
        _plan.Invalidate();
    }

    private void NumberingChanged()
    {
        ClearScannedPlan();
        _status.Text = "Numbering settings changed. Scan beams again before detailing or export.";
    }

    private void Scan()
    {
        if (_story.SelectedItem is not string story) return;
        ClearScannedPlan();
        try
        {
            UseWaitCursor = true;
            int count = 0;
            string[] names = [];
            var frames = _model.FrameObj;
            if (frames.GetNameListOnStory(story, ref count, ref names) != 0 || (names?.Length ?? 0) != count)
                throw new InvalidOperationException($"Cannot read frames on {story}.");
            var display = _model.GetPresentUnits();
            var geometry = new GeometricTopologyAnalyzer(_model, GravityUnits.From(display));
            var beams = new List<Beam>();
            foreach (string name in names ?? [])
            {
                eFrameDesignOrientation type = default;
                if (frames.GetDesignOrientation(name, ref type) != 0)
                    throw new InvalidOperationException($"Cannot read frame type for {name}.");
                if (type != eFrameDesignOrientation.Beam) continue;
                string i = "", j = "", section = "", auto = "", label = "", floor = "";
                if (frames.GetPoints(name, ref i, ref j) != 0 ||
                    frames.GetSection(name, ref section, ref auto) != 0 ||
                    frames.GetLabelFromName(name, ref label, ref floor) != 0)
                    throw new InvalidOperationException($"Cannot read beam {name}.");
                var a = geometry.ReadPoint(i);
                var b = geometry.ReadPoint(j);
                if (Math.Abs(a.Z - b.Z) < 0.0001 && a.Distance(b) > 0.001)
                    beams.Add(new Beam(name, label, section, a, b));
            }
            if (beams.Count == 0) { _status.Text = $"No level beams on {story}."; return; }
            if (_model.GetPresentUnits() != display) throw new InvalidOperationException("Display units changed during the scan. Scan again.");
            var settings = new BeamPlanNumbering.Options((double)_lineTolerance.Value, _verticalOrder.SelectedIndex == 1);
            var order = BeamPlanNumbering.Order(beams.Select(b => new BeamPlanNumbering.Item(b.Name, b.Group, b.X, b.Y)), settings);
            var byName = beams.ToDictionary(b => b.Name, StringComparer.Ordinal);
            _beams = order.Select(id => byName[id]).ToArray();
            _numbering = settings;
            var points = _beams.SelectMany(b => new[] { b.A, b.B }).ToArray();
            _minX = points.Min(p => p.X);
            _maxY = points.Max(p => p.Y);
            _width = points.Max(p => p.X) - _minX;
            _height = _maxY - points.Min(p => p.Y);
            for (int k = 0; k < _beams.Length; k++)
            {
                var b = _beams[k];
                var direction = b.Group == 0 ? "X" : b.Group == 1 ? "Y" : "Angled";
                _list.Items.Add($"B{k + 1}  {direction}   {b.Label} [{b.Name}]   {b.Section}");
            }
            Zoom(1);
            _status.Text = $"{_beams.Length} level beams on {story}. Draft marks only; ETABS labels unchanged. {_numbering.Description}.";
        }
        catch (Exception ex) { ClearScannedPlan(); _status.Text = ex.Message; }
        finally { UseWaitCursor = false; }
    }

    private void ReadResults()
    {
        _results.Rows.Clear();
        _plan.Invalidate();
        int index = _list.SelectedIndex;
        if (index < 0 || index >= _beams.Length) return;
        var beam = _beams[index];
        string prefix = $"B{index + 1} · ETABS {beam.Name} · ";
        try
        {
            var rows = Summary(beam);
            static string Number(double x) => double.IsFinite(x) ? x.ToString("G7") : "Unavailable";
            foreach (var row in rows)
                _results.Rows.Add(Number(row.X / 1000), Number(row.Top), Number(row.Bottom),
                    Number(row.Shear), Number(row.TorsionL), Number(row.TorsionT),
                    row.Error, row.Warning, row.TopCase, row.BottomCase, row.ShearCase, row.LongCase, row.TransverseCase);
            _status.Text = prefix + "Existing ETABS results. Flexural areas exclude torsion. Review errors and warnings.";
        }
        catch (Exception ex) { _results.Rows.Clear(); _status.Text = prefix + ex.Message; }
    }

    private DetailEngine.Station[] Summary(Beam beam)
    {
        var display = _model.GetPresentUnits();
        var design = _model.DesignConcrete;
        if (!design.GetResultsAvailable())
        {
            throw new InvalidOperationException("No concrete design results available in ETABS.");
        }
        double m = GravityUnits.From(display).Metres;
        double mm2 = m * m * 1e6, mm2PerM = m * 1e6;
        int n = 0;
        string[] frames = [], tc = [], bc = [], vc = [], lc = [], xc = [], errors = [], warnings = [];
        double[] distances = [], top = [], bottom = [], shear = [], longitudinal = [], transverse = [];
        int ret = design.GetSummaryResultsBeam(beam.Name, ref n, ref frames, ref distances,
            ref tc, ref top, ref bc, ref bottom, ref vc, ref shear, ref lc, ref longitudinal,
            ref xc, ref transverse, ref errors, ref warnings, eItemType.Objects);
        if (ret != 0 || n < 1)
        {
            throw new InvalidOperationException($"No ETABS beam summary returned (code {ret}).");
        }
        Array[] arrays = [frames, distances, tc, top, bc, bottom, vc, shear, lc, longitudinal, xc, transverse, errors, warnings];
        if (arrays.Any(a => a?.Length != n) || frames.Any(f => f != beam.Name))
            throw new InvalidOperationException("Incomplete or mismatched beam results.");
        if (_model.GetPresentUnits() != display) throw new InvalidOperationException("Display units changed.");
        return Enumerable.Range(0, n).Select(i => new DetailEngine.Station(distances[i] * m * 1000,
            top[i] * mm2, bottom[i] * mm2, shear[i] * mm2PerM, longitudinal[i] * mm2, transverse[i] * mm2PerM,
            errors[i], warnings[i], tc[i], bc[i], vc[i], lc[i], xc[i])).ToArray();
    }

    private void Detail(bool floor, bool line = false)
    {
        if (_beams.Length == 0 || (!floor && _list.SelectedIndex < 0))
        {
            _status.Text = "Scan a floor or select a beam first.";
            return;
        }
        try
        {
            if (!_model.DesignConcrete.GetResultsAvailable())
                throw new InvalidOperationException("Run ETABS concrete frame design first.");
            UseWaitCursor = true;
            var units = _model.GetPresentUnits();
            double mm = GravityUnits.From(units).Metres * 1000;
            var geometry = new GeometricTopologyAnalyzer(_model, GravityUnits.From(units));
            ReportSource? captured=null;
            try{captured=ReportSource.Read(_model);}catch(InvalidOperationException){/* existing individual drawings remain available; grouped source is held */}
            var capturedSpans=new List<BeamDrawingPackage.Span>();
            var input = new List<DetailEngine.BeamInput>();
            var failed = new Dictionary<string, string>();
            var sequence = line ? DetailEngine.LineThrough(_beams.Select((b, i) =>
                new DetailEngine.Segment(i, b.A.Id, b.B.Id, b.A.X, b.A.Y, b.B.X, b.B.Y)).ToArray(), _list.SelectedIndex)
                : Enumerable.Range(0, _beams.Length).Where(i => floor || i == _list.SelectedIndex).Select(i => (i, false)).ToArray();
            foreach (var (k, reversed) in sequence)
            {
                var beam = _beams[k];
                string mark = _list.Items[k]!.ToString()!;
                try
                {
                    string idI = "", idJ = "", section = "", material = "";
                    double width = 0, depth = 0;
                    string error = ColumnPicker.ReadSection(_model, beam.Name, mm, ref section, ref material, ref width, ref depth);
                    if (error.Length > 0) throw new InvalidDataException(error);
                    if (section != beam.Section || _model.FrameObj.GetPoints(beam.Name, ref idI, ref idJ) != 0 ||
                        geometry.ReadPoint(idI) != beam.A || geometry.ReadPoint(idJ) != beam.B)
                        throw new InvalidDataException("Scan again. Geometry or section changed.");
                    input.Add(new(mark, width, depth, beam.A.Distance(beam.B) * 1000, Summary(beam), reversed));
                    capturedSpans.Add(new(mark,beam.Name,section,beam.A.Id,beam.B.Id,beam.A.X*1000,beam.A.Y*1000,beam.B.X*1000,beam.B.Y*1000,reversed));
                }
                catch (Exception ex) { failed[mark] = ex.Message; }
            }
            if (_model.GetPresentUnits() != units) throw new InvalidOperationException("Display units changed. Scan again.");
            UseWaitCursor = false;
            if (line && failed.Count > 0)
                throw new InvalidDataException($"Incomplete line. {failed.First().Key} • {failed.First().Value}");
            string reference=_model.GetModelFilename(true)+" | story "+_story.Text;
            BeamDrawingPackage.Plan? package=null;
            if(captured!=null)
            {
                if(captured!=ReportSource.Read(_model))throw new InvalidDataException("Model source changed during detailing read.");
                if(captured.Locked&&captured.DiskSha256.Length==64)package=new(reference,_story.Text,captured.DiskSha256,captured.Units,_numbering.Description,capturedSpans.ToArray());
            }
            using var dialog = new DetailBeamForm(_story.Text, input, failed, line, reference,package);
            dialog.ShowDialog(this);
        }
        catch (Exception ex) { _status.Text = ex.Message; }
        finally { UseWaitCursor = false; }
    }

    private void Zoom(float zoom)
    {
        _zoom = Math.Clamp(zoom, 1, 8);
        _plan.Size = new Size((int)(Math.Max(100, _view.Width - 4) * _zoom),
            (int)(Math.Max(100, _view.Height - 4) * _zoom));
        _plan.Invalidate();
    }

    private PointF Project(Joint p, Size size)
    {
        double scale = Math.Min((size.Width - 80) / Math.Max(_width, 0.001),
            (size.Height - 80) / Math.Max(_height, 0.001));
        return new PointF((float)(size.Width / 2.0 + (p.X - _minX - _width / 2) * scale),
            (float)(size.Height / 2.0 + (_maxY - p.Y - _height / 2) * scale));
    }

    private void PickBeam(Point point)
    {
        using var pen = new Pen(Color.Black, 14);
        for (int i = 0; i < _beams.Length; i++)
        {
            using var path = new GraphicsPath();
            path.AddLine(Project(_beams[i].A, _plan.Size), Project(_beams[i].B, _plan.Size));
            if (!path.IsOutlineVisible(point, pen)) continue;
            _list.SelectedIndex = i;
            break;
        }
    }

    private void DrawPlan(Graphics g, Size size, int selected)
    {
        if (_beams.Length == 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var line = new Pen(Color.SteelBlue, 3);
        using var highlight = new Pen(Color.OrangeRed, 6);
        using var font = new Font(Font, FontStyle.Bold);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString($"{_story.Text}  |  {_beams.Length} level beams  |  +X right, +Y up", font, Brushes.MidnightBlue, 6, 5);
        g.DrawString($"Draft marks only | {_numbering.Description}", Font, Brushes.MidnightBlue, 6, 22);
        for (int i = 0; i < _beams.Length; i++)
        {
            var beam = _beams[i];
            g.DrawLine(i == selected ? highlight : line, Project(beam.A, size), Project(beam.B, size));
        }
        for (int i = 0; i < _beams.Length; i++)
        {
            var a = Project(_beams[i].A, size);
            var b = Project(_beams[i].B, size);
            string mark = $"B{i + 1}";
            var extent = g.MeasureString(mark, font);
            var box = new RectangleF((a.X + b.X - extent.Width) / 2, (a.Y + b.Y - extent.Height) / 2,
                extent.Width, extent.Height);
            g.FillRectangle(i == selected ? Brushes.OrangeRed : Brushes.White, box);
            g.DrawString(mark, font, i == selected ? Brushes.White : Brushes.MidnightBlue, box, center);
        }
    }

    private void SavePlanSvg()
    {
        try
        {
            var before=ReportSource.Read(_model);Scan();
            if(_beams.Length==0||before!=ReportSource.Read(_model)||before.DiskSha256.Length!=64)throw new InvalidDataException("Exact saved plan source unavailable or changed.");
            var spans=_beams.Select((beam,i)=>new BeamDrawingPackage.Span(_list.Items[i]!.ToString()!,beam.Name,beam.Section,beam.A.Id,beam.B.Id,beam.A.X*1000,beam.A.Y*1000,beam.B.X*1000,beam.B.Y*1000,false)).ToArray();
            var plan=new BeamDrawingPackage.Plan(before.Path+" | story "+_story.Text,_story.Text,before.DiskSha256,before.Units,_numbering.Description,spans);
            using var dialog=new SaveFileDialog{Filter="Beam plan vector drawing (*.svg)|*.svg",DefaultExt="svg",FileName="Beam-plan"};
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            if(!Path.GetExtension(dialog.FileName).Equals(".svg",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use SVG extension.");
            File.WriteAllText(dialog.FileName,BeamDrawingPackage.PlanSvg(plan),new UTF8Encoding(false));
            _status.Text="SVG plan saved; drafting review only.";
        }catch(Exception ex){_status.Text=ex.Message;}
    }

    private void SavePlan(bool dxf)
    {
        if (_beams.Length == 0) { _status.Text = "Scan a story with beams first."; return; }
        using var dialog = new SaveFileDialog
        {
            FileName = "Beam-plan", Filter = dxf ? "DXF drawing|*.dxf" : "PNG image|*.png",
            DefaultExt = dxf ? "dxf" : "png"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            if (dxf) File.WriteAllText(dialog.FileName, PlanDxf());
            else
            {
                using var bitmap = new Bitmap(2400, 1600);
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                    DrawPlan(g, bitmap.Size, -1);
                }
                bitmap.Save(dialog.FileName, ImageFormat.Png);
            }
            _status.Text = $"Saved {dialog.FileName}";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not save beam plan"); }
    }

    private string PlanDxf()
    {
        var file = new StringBuilder();
        void Pair(int code, object value) => file.Append(CultureInfo.InvariantCulture, $"{code}\n{value}\n");
        void Entity(string name, string type)
        {
            Pair(0, name); Pair(100, "AcDbEntity"); Pair(8, "0"); Pair(100, type);
        }
        void TextAt(string label, double x, double y, double height)
        {
            Entity("TEXT", "AcDbText");
            Pair(10, x * 1000); Pair(20, y * 1000); Pair(30, 0);
            Pair(40, height); Pair(1, label); Pair(100, "AcDbText");
        }
        Pair(0, "SECTION"); Pair(2, "HEADER");
        Pair(9, "$ACADVER"); Pair(1, "AC1021"); Pair(9, "$INSUNITS"); Pair(70, 4); Pair(0, "ENDSEC");
        Pair(0, "SECTION"); Pair(2, "ENTITIES");
        var story = new string(_story.Text.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        TextAt($"Beam plan | {story} | mm | draft marks only", _minX, _maxY + 0.6, 250);
        TextAt(_numbering.Description, _minX, _maxY + 0.35, 150);
        for (int i = 0; i < _beams.Length; i++)
        {
            var beam = _beams[i];
            Entity("LINE", "AcDbLine");
            Pair(10, beam.A.X * 1000); Pair(20, beam.A.Y * 1000); Pair(30, 0);
            Pair(11, beam.B.X * 1000); Pair(21, beam.B.Y * 1000); Pair(31, 0);
            TextAt($"B{i + 1}", (beam.A.X + beam.B.X) / 2 + 0.07, (beam.A.Y + beam.B.Y) / 2 + 0.07, 150);
        }
        Pair(0, "ENDSEC"); Pair(0, "EOF");
        return file.ToString();
    }
}
