using System.Data;
using System.Drawing.Drawing2D;
using ETABSv1;
using Joint = CSiNET8PluginExample1.GeometricTopologyAnalyzer.Point;

namespace CSiNET8PluginExample1;

internal sealed class PrincipalAxesForm : Form
{
    private readonly cSapModel _model;
    private readonly ComboBox _case = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 175 };
    private readonly ComboBox _story = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly ComboBox _method = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 85 };
    private readonly ComboBox _spectrum = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    private readonly NumericUpDown _limit = new() { Minimum = 1, Maximum = 999, Value = 999, Width = 75 };
    private readonly NumericUpDown _damping = new()
        { DecimalPlaces = 3, Minimum = .001m, Maximum = .999m, Value = .05m, Increment = .005m, Width = 85 };
    private readonly NumericUpDown _step = new()
        { DecimalPlaces = 1, Minimum = .1m, Maximum = 10, Value = 1, Increment = .1m, Width = 75 };
    private readonly Button _run = new() { Text = "Calculate sweep", AutoSize = true, Enabled = false };
    private readonly Button _report=new(){Text="Export graphical report…",AutoSize=true,Enabled=false};
    private ReportSource? _loadedSource;
    private PrincipalDirectionReport.Frozen? _frozen;
    private readonly Button _expand = new() { Text = "Enlarge charts…", AutoSize = true, Enabled = false };
    private readonly Label _status = new()
        { Dock = DockStyle.Top, Height = 45, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.MidnightBlue };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly PictureBox _chart;
    private readonly DataGridView _modes = Grid(), _results = Grid();
    private Dictionary<string, DirectionSweep.Mode[]> _cases = [];
    private DirectionSweep.Result? _result;
    private enum PlanKind { Floor, Beam, Wall, Column }
    private (PointF A, PointF B, PlanKind Kind)[] _plan = [];
    private const double MinSpread = .005;

    public PrincipalAxesForm(cSapModel model)
    {
        _model = model;
        Text = "Principal axes • directional response";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1140, 800);
        MinimumSize = new Size(850, 620);
        Padding = new Padding(10);
        _method.Items.AddRange(["CQC", "SRSS"]);
        _method.SelectedIndex = 0;
        _spectrum.Items.AddRange(["Medium soil", "Hard soil", "Soft soil", "Flat • unit ordinate"]);
        _spectrum.SelectedIndex = 0;

        var inputs = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 4, 0, 4) };
        void Field(string label, Control control)
        {
            inputs.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(6, 7, 0, 0) });
            inputs.Controls.Add(control);
        }
        Field("Modal case", _case);
        Field("Modes", _limit);
        Field("Combination", _method);
        Field("CQC damping", _damping);
        Field("Step (°)", _step);
        inputs.SetFlowBreak(_step, true);
        Field("Spectrum", _spectrum);
        Field("Plan", _story);
        var refresh = new Button { Text = "Reload ETABS", AutoSize = true };
        var setup = new Button { Text = "Modal setup and analysis…", AutoSize = true };
        var export = new Button { Text = "Export active table…", AutoSize = true };
        inputs.Controls.AddRange([refresh, setup, _run, _expand, export,_report]);
        _tabs.TabPages.Add(new TabPage("Modal data") { Controls = { _modes } });
        _tabs.TabPages.Add(new TabPage("Directional sweep") { Controls = { _results } });
        _chart = Chart();
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 56));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 44));
        body.Controls.Add(_chart, 0, 0);
        body.Controls.Add(_tabs, 0, 1);
        var note = new Label
        {
            Dock = DockStyle.Bottom, Height = 48, TextAlign = ContentAlignment.MiddleLeft,
            Text = "Read-only screening of available modal results. Soil spectra use 5% damping. CQC damping affects modal correlation only.\r\n" +
                   "Relative reaction index (model basis) ranks directions only. No design forces or checks. Reload after changing the ETABS model."
        };
        Controls.AddRange([body, note, _status, inputs]);

        Shown += (_, _) => Reload();
        refresh.Click += (_, _) => Reload();
        setup.Click += (_, _) =>
        {
            try
            {
                using var dialog = new SetupReviewForm(_model, 3);
                dialog.ShowDialog(this);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { Reload(); }
        };
        _case.SelectedIndexChanged += (_, _) => SelectCase();
        _limit.ValueChanged += (_, _) => SelectCase();
        _method.SelectedIndexChanged += (_, _) => { _damping.Enabled = _method.SelectedIndex == 0; ClearSweep(); };
        _step.ValueChanged += (_, _) => ClearSweep();
        _damping.ValueChanged += (_, _) => ClearSweep();
        _spectrum.SelectedIndexChanged += (_, _) => SelectCase();
        _story.SelectedIndexChanged += (_, _) => {LoadPlan();ClearSweep();};
        _run.Click += async (_, _) =>
        {
            inputs.Enabled = false;
            try { await CalculateAsync(); }
            finally { if (!IsDisposed) inputs.Enabled = true; }
        };
        _expand.Click += (_, _) =>
        {
            using var window = new Form { Text = _status.Text, Size = new Size(1150, 620),
                MinimumSize = new Size(760, 450), StartPosition = FormStartPosition.CenterParent };
            window.Controls.Add(Chart());
            window.ShowDialog(this);
        };
        _report.Click+=(_,_)=>{
            try{
                if(_frozen==null||_loadedSource==null||ReportSource.Read(_model)!=_loadedSource)throw new InvalidOperationException("Reload and recalculate before exporting.");
                using var dialog=new SaveFileDialog{Filter="Printable HTML (*.html)|*.html",FileName="Principal-Direction-Review.html",AddExtension=true};
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                if(!Path.GetExtension(dialog.FileName).Equals(".html",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use HTML extension.");
                File.WriteAllText(dialog.FileName,PrincipalDirectionReport.Html(_frozen),new System.Text.UTF8Encoding(false));
                _status.Text="Frozen graphical report saved; open in browser to print or save as PDF.";
            }catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
        };
        export.Click += (_, _) =>
        {
            var grid = _tabs.SelectedIndex == 0 ? _modes : _results;
            if (grid.DataSource is DataTable table && table.Rows.Count > 0) ScheduleExport.Save(this, table);
            else MessageBox.Show(this, "No rows in the selected table.", Text);
        };
    }

    private static DataGridView Grid() => new()
    {
        Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells, ReadOnly = true, RowHeadersVisible = false,
        DefaultCellStyle = new DataGridViewCellStyle { Format = "G9" }
    };

    private void ClearSweep()
    {
        if (_result != null && _modes.DataSource is DataTable data)
            foreach (DataRow row in data.Rows)
            {
                row["Refined axis (°)"] = DBNull.Value;
                row["Index at refined axis"] = DBNull.Value;
            }
        _result = null;
        _frozen=null;_report.Enabled=false;
        _status.ForeColor = Color.MidnightBlue;
        _expand.Enabled = false;
        _results.DataSource = null;
        _chart.Invalidate();
        _status.Text = _run.Enabled ? "Calculate a new sweep with these inputs." : "No modal data loaded.";
    }

    private void Reload()
    {
        string previous = _case.Text;
        string story = _story.Text;
        _story.Items.Clear();
        _story.Items.Add("None");
        _story.SelectedIndex = 0;
        _case.Items.Clear();
        _cases.Clear();_loadedSource=null;
        SelectCase();
        try
        {
            UseWaitCursor = true;
            var before=ReportSource.Read(_model);
            _cases = DirectionSweep.Load(_model);
            if(before!=ReportSource.Read(_model))throw new InvalidOperationException("Model changed during modal capture.");
            _loadedSource=before;
            _case.Items.AddRange(_cases.Where(c => c.Value.Length > 0).Select(c => c.Key).ToArray());
            if (_case.Items.Count == 0) throw new InvalidOperationException("No modal results found. Check ETABS analysis and table display filters.");
            _case.SelectedIndex = Math.Max(0, _case.Items.IndexOf(previous));
            int count = 0;
            string[] stories = [];
            if (_model.Story.GetNameList(ref count, ref stories) == 0 && stories?.Length == count)
            {
                _story.Items.AddRange(stories);
                _story.SelectedIndex = Math.Max(0, _story.Items.IndexOf(story));
            }
        }
        catch (Exception ex) { _status.Text = ex.Message; }
        finally { UseWaitCursor = false; }
    }

    private void LoadPlan()
    {
        _plan = [];
        _chart.Invalidate();
        if (_story.SelectedIndex <= 0) return;
        try
        {
            UseWaitCursor = true;
            int count = 0;
            string[] names = [];
            var frames = _model.FrameObj;
            if (frames.GetNameListOnStory(_story.Text, ref count, ref names) != 0 || (names?.Length ?? 0) != count)
                throw new InvalidOperationException($"Cannot read frames on {_story.Text}.");
            var geometry = new GeometricTopologyAnalyzer(_model, GravityUnits.From(_model.GetPresentUnits()));
            var lines = new List<(Joint A, Joint B, PlanKind Kind)>();
            foreach (string name in names ?? [])
            {
                eFrameDesignOrientation type = default;
                if (frames.GetDesignOrientation(name, ref type) != 0)
                    throw new InvalidOperationException($"Cannot read frame type for {name}.");
                if (type is not (eFrameDesignOrientation.Beam or eFrameDesignOrientation.Column)) continue;
                string i = "", j = "";
                if (frames.GetPoints(name, ref i, ref j) != 0)
                    throw new InvalidOperationException($"Cannot read frame {name}.");
                var a = geometry.ReadPoint(i);
                var b = geometry.ReadPoint(j);
                if (type == eFrameDesignOrientation.Column)
                {
                    var top = a.Z >= b.Z ? a : b;
                    lines.Add((top, top, PlanKind.Column));
                }
                else if (Math.Abs(a.Z - b.Z) < .0001 && a.Distance(b) > .001) lines.Add((a, b, PlanKind.Beam));
            }
            var areas = _model.AreaObj;
            count = 0;
            names = [];
            if (areas.GetNameListOnStory(_story.Text, ref count, ref names) != 0 || (names?.Length ?? 0) != count)
                throw new InvalidOperationException($"Cannot read areas on {_story.Text}.");
            foreach (string name in names ?? [])
            {
                eAreaDesignOrientation type = default;
                if (areas.GetDesignOrientation(name, ref type) != 0)
                    throw new InvalidOperationException($"Cannot read area orientation for {name}.");
                if (type is not (eAreaDesignOrientation.Wall or eAreaDesignOrientation.Floor)) continue;
                int n = 0;
                string[] ids = [];
                if (areas.GetPoints(name, ref n, ref ids) != 0 || n < 3 || ids?.Length != n)
                    throw new InvalidOperationException($"Cannot read perimeter of {name}.");
                var vertices = ids.Select(geometry.ReadPoint).ToArray();
                for (int i = 0; i < n; i++)
                {
                    var a = vertices[i];
                    var b = vertices[(i + 1) % n];
                    if (a.Distance(b) > .001)
                        lines.Add((a, b, type == eAreaDesignOrientation.Wall ? PlanKind.Wall : PlanKind.Floor));
                }
            }
            if (lines.Count == 0) throw new InvalidOperationException($"No plan geometry on {_story.Text}.");
            var points = lines.SelectMany(b => new[] { b.A, b.B }).ToArray();
            double cx = (points.Min(p => p.X) + points.Max(p => p.X)) / 2;
            double cy = (points.Min(p => p.Y) + points.Max(p => p.Y)) / 2;
            double radius = Math.Max(.001, points.Max(p => double.Hypot(p.X - cx, p.Y - cy)));
            PointF Map(Joint p) => new((float)((p.X - cx) / radius), (float)((cy - p.Y) / radius));
            _plan = lines.OrderBy(b => b.Kind).Select(b => (Map(b.A), Map(b.B), b.Kind)).ToArray();
        }
        catch (Exception ex)
        {
            _story.SelectedIndex = 0;
            MessageBox.Show(this, ex.Message, "Plan backdrop", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        finally { UseWaitCursor = false; _chart.Invalidate(); }
    }

    private void SelectCase()
    {
        _run.Enabled = false;
        _modes.DataSource = null;
        _tabs.SelectedIndex = 0;
        ClearSweep();
        if (_case.SelectedItem is not string name || !_cases.TryGetValue(name, out var modes)) return;
        int spectrum = _spectrum.SelectedIndex;
        var table = new DataTable($"Modal data • {name} • {_spectrum.Text} • ETABS model basis • ranking only");
        table.Columns.Add("Mode", typeof(int));
        foreach (string column in new[] { "Period (s)", "X participation", "Y participation", "Rz participation",
                     "Modal mass (model basis)", "Direction (°)", "Sa/g", "Index +X", "Index +Y",
                     "Refined axis (°)", "Index at refined axis" })
            table.Columns.Add(column, typeof(double));
        foreach (var mode in modes.OrderBy(m => m.Number).Take((int)_limit.Value))
        {
            if (mode.Number != table.Rows.Count + 1)
            {
                _status.Text = "Expected consecutive modes starting at 1. Review modal case and ETABS table filters.";
                return;
            }
            table.Rows.Add(mode.Number, mode.Period, mode.X, mode.Y, mode.Rz, mode.Mass,
                mode.X == 0 && mode.Y == 0 ? DBNull.Value : mode.Angle,
                mode.Ordinate(spectrum), mode.Reaction(0, spectrum), mode.Reaction(90, spectrum));
        }
        _modes.DataSource = table;
        _run.Enabled = table.Rows.Count > 0;
        _status.Text = $"{table.Rows.Count} of {modes.Length} available modes selected. Calculate the sweep to rank directions.";
    }

    private async Task CalculateAsync()
    {
        ClearSweep();
        if (_case.SelectedItem is not string name || !_cases.TryGetValue(name, out var modes)) return;
        int limit = (int)_limit.Value, spectrum = _spectrum.SelectedIndex;
        bool cqc = _method.SelectedIndex == 0;
        double damping = (double)_damping.Value, step = (double)_step.Value;
        _status.Text = "Calculating directional response…";
        try
        {
            if(_loadedSource==null||ReportSource.Read(_model)!=_loadedSource)throw new InvalidOperationException("Reload the unchanged locked model before calculating.");
            var current=DirectionSweep.Load(_model);
            if(!current.TryGetValue(name,out var verify)||!verify.SequenceEqual(modes))throw new InvalidOperationException("Modal values changed; reload.");
            var result = await Task.Run(() => DirectionSweep.Calculate(modes, limit, cqc, damping, step, spectrum));
            if (IsDisposed) return;
            if(ReportSource.Read(_model)!=_loadedSource)throw new InvalidOperationException("Model changed during sweep.");
            var peak = result.Peak;
            var normal = result.Perpendicular;
            if (result.Samples.Length < 2 || !double.IsFinite(result.Spread) || peak.Reaction <= 0 ||
                result.Samples.Append(peak).Append(normal).Any(s => !double.IsFinite(s.Angle) ||
                    !double.IsFinite(s.Reaction) || s.Reaction < 0))
                throw new InvalidOperationException("Invalid or incomplete directional response.");
            var method = cqc ? $"CQC ξ={damping}" : "SRSS";
            string basis = spectrum == 3 ? _spectrum.Text : $"{_spectrum.Text}, 5%";
            bool ambiguous = result.Spread < MinSpread;
            string verdict = ambiguous ? "No distinct axis (spread below 0.5%)" : "Directional ranking only";
            var table = new DataTable($"{name} • {Math.Min(modes.Length, limit)} modes • {method} • {basis} • step {step}° • spread {result.Spread:P3} • {verdict}");
            table.Columns.Add("Result");
            table.Columns.Add("Angle CCW from +X (°)", typeof(double));
            table.Columns.Add("Relative reaction index (model basis)", typeof(double));
            table.Rows.Add(ambiguous ? "Maximum index; axis NOT CHECKED" : "Refined peak", ambiguous?null:peak.Angle, peak.Reaction);
            if(!ambiguous)table.Rows.Add("Perpendicular", normal.Angle, normal.Reaction);
            foreach (var sample in result.Samples) table.Rows.Add("Grid", sample.Angle, sample.Reaction);
            var source=_loadedSource!;
            if(source.DiskSha256.Length==64)
            {
                var reportBasis=new PrincipalDirectionReport.Basis(source.Path,source.Version,source.Units,source.DiskSha256,name,method,damping,step,basis,limit,modes.Length,_story.Text,DateTimeOffset.UtcNow.ToString("O"));
                var modeRows=modes.OrderBy(m=>m.Number).Take(limit).Select(m=>new PrincipalDirectionReport.Mode(m.Number,m.Period,m.X,m.Y,m.Rz,m.Mass,m.Ordinate(spectrum),m.X==0&&m.Y==0?null:m.Angle,ambiguous?null:m.Reaction(peak.Angle,spectrum)));
                _frozen=PrincipalDirectionReport.Capture(reportBasis,modeRows,result.Samples.Select(s=>new PrincipalDirectionReport.Sample(s.Angle,s.Reaction)),new(peak.Angle,peak.Reaction),new(normal.Angle,normal.Reaction),result.Spread,_plan.Select(p=>new PrincipalDirectionReport.PlanLine(p.A.X,p.A.Y,p.B.X,p.B.Y,p.Kind.ToString())));
                _report.Enabled=true;
            }
            _result = result;
            if (_modes.DataSource is DataTable data && !ambiguous)
            {
                var byNumber = modes.ToDictionary(m => m.Number);
                foreach (DataRow row in data.Rows)
                {
                    row["Refined axis (°)"] = peak.Angle;
                    row["Index at refined axis"] = byNumber[(int)row["Mode"]].Reaction(peak.Angle, spectrum);
                }
            }
            _status.ForeColor = ambiguous ? Color.DarkRed : Color.MidnightBlue;
            _status.Text = $"{verdict}  •  Spread {result.Spread:P3}  •  CCW from global +X\r\n" +
                (ambiguous?$"Maximum relative index {peak.Reaction:G7}; principal angle and perpendicular NOT CHECKED.":$"Refined peak {peak.Reaction:G7} at {peak.Angle:0.###}°  •  Perpendicular {normal.Reaction:G7} at {normal.Angle:0.###}°")+(_frozen==null?" • Save model and reload for graphical report.":"");
            _results.DataSource = table;
            SessionReportStore.RecordModuleRun("06  Principal axes", table);
            _tabs.SelectedIndex = 1;
            _expand.Enabled = true;
            _chart.Invalidate();
        }
        catch (Exception ex)
        {
            if (!IsDisposed) { ClearSweep(); _status.Text = ex.Message; }
        }
    }

    private PictureBox Chart()
    {
        var chart = new PictureBox { Dock = DockStyle.Fill, BackColor = Color.White, AccessibleName = "Principal direction and reaction index" };
        chart.Resize += (_, _) => chart.Invalidate();
        chart.Paint += (_, e) => DrawCharts(e.Graphics, chart.ClientSize);
        return chart;
    }

    private void DrawCharts(Graphics g, Size size)
    {
        if (size.Width < 480 || size.Height < 130) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var curve = new Pen(Color.Teal, 2);
        using var mark = new Pen(Color.DarkOrange, 3);
        float cx = size.Width * .16f, cy = size.Height / 2f + 8;
        float radius = Math.Min(cx - 30, cy - 48);
        float left = size.Width * .34f + 70, right = size.Width - 28, top = 41, bottom = size.Height - 34;
        void Label(string text, float x, float y) => g.DrawString(text, Font, Brushes.MidnightBlue, x, y, centered);
        Label(_plan.Length > 0 ? $"Plan • {_story.Text}" : "Response directions", cx, 15);
        Label("Relative reaction index (model basis)", (left + right) / 2, 15);
        using var wall = new Pen(Color.DarkSlateGray, 2.5f);
        foreach (var (a, b, kind) in _plan)
        {
            if (kind == PlanKind.Column)
                g.FillRectangle(Brushes.SlateGray, cx + a.X * radius - 2, cy + a.Y * radius - 2, 4, 4);
            else
                g.DrawLine(kind == PlanKind.Wall ? wall : kind == PlanKind.Beam ? Pens.LightSteelBlue : Pens.Gainsboro,
                    cx + a.X * radius, cy + a.Y * radius, cx + b.X * radius, cy + b.Y * radius);
        }
        g.DrawLine(Pens.SlateGray, cx - radius, cy, cx + radius, cy);
        g.DrawLine(Pens.SlateGray, cx, cy - radius, cx, cy + radius);
        g.DrawEllipse(Pens.LightSlateGray, cx - radius, cy - radius, 2 * radius, 2 * radius);
        Label("+X", cx + radius + 14, cy);
        Label("+Y", cx, cy - radius - 12);
        float X(double angle) => left + (right - left) * (float)(angle / 180);
        for (int angle = 0; angle <= 180; angle += 30)
        {
            g.DrawLine(Pens.Gainsboro, X(angle), top, X(angle), bottom);
            Label($"{angle}°", X(angle), bottom + 15);
        }
        if (_result == null) return;
        double max = _result.Peak.Reaction;
        var polar=_result.Samples.Concat(_result.Samples.Skip(1).Select(s=>s with{Angle=s.Angle+180})).Select(s=>{
            double a=s.Angle*Math.PI/180,r=radius*s.Reaction/max;return new PointF(cx+(float)(r*Math.Cos(a)),cy-(float)(r*Math.Sin(a)));}).ToArray();
        if(polar.Length>=2)g.DrawLines(curve,polar);
        float Y(double value) => bottom - (bottom - top) * (float)(value / max);
        for (int i = 0; i <= 4; i++)
        {
            double value = max * (i / 4.0);
            g.DrawLine(Pens.Gainsboro, left, Y(value), right, Y(value));
            Label($"{value:G4}", left - 43, Y(value));
        }
        g.DrawLines(curve, _result.Samples.Select(s => new PointF(X(s.Angle), Y(s.Reaction))).ToArray());
        if (_result.Spread < MinSpread) { Label("No distinct axis", cx, cy + radius + 16); return; }
        void Axis(DirectionSweep.Sample sample, Pen pen, Brush brush)
        {
            double radians = sample.Angle * Math.PI / 180;
            float dx = radius * (float)Math.Cos(radians), dy = radius * (float)Math.Sin(radians);
            g.DrawLine(pen, cx - dx, cy + dy, cx + dx, cy - dy);
            g.FillEllipse(brush, cx + dx - 4, cy - dy - 4, 8, 8);
            g.FillEllipse(brush, X(sample.Angle) - 5, Y(sample.Reaction) - 5, 10, 10);
        }
        using var normal = new Pen(Color.RoyalBlue, 2) { DashStyle = DashStyle.Dash };
        Axis(_result.Perpendicular, normal, Brushes.RoyalBlue);
        Axis(_result.Peak, mark, Brushes.DarkOrange);
        Label($"Peak {_result.Peak.Angle:0.###}°  •  ⟂ {_result.Perpendicular.Angle:0.###}°", cx, cy + radius + 16);
    }
}
