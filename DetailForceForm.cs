using System.Data;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal sealed class DetailForceForm : Form
{
    private readonly DataTable _rows = new("Column and pier actions • Original ETABS output signs");
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        RowHeadersVisible = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
    };
    private readonly NumericUpDown _thickness = Input(1, 100000, 200), _length = Input(1, 100000, 2500),
        _compression = Input(-100000000, 100000000, 0), _moment = Input(-100000000, 100000000, 0),
        _fck = Input(15, 120, 30);
    private readonly Label _stress = new() { AutoSize = true, ForeColor = Color.MidnightBlue };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 42, ForeColor = Color.Maroon };

    private static NumericUpDown Input(int min, int max, int value) =>
        new() { Minimum = min, Maximum = max, DecimalPlaces = 3, Width = 115, Value = value };

    internal DetailForceForm(cSapModel? model)
    {
        Text = "Column and wall forces • Rectangular gross stress review";
        Size = new(1170, 640);
        MinimumSize = new(900, 500);
        StartPosition = FormStartPosition.CenterParent;
        Padding = new(7);
        SetupColumns(_rows);
        _grid.DataSource = _rows;

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        void Field(string label, Control control)
        {
            bar.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new(4, 8, 0, 0) });
            bar.Controls.Add(control);
        }
        void Button(string name, Action fn)
        {
            var btn = new Button { Text = name, AutoSize = true };
            btn.Click += (_, _) =>
            {
                try { UseWaitCursor = true; fn(); }
                catch (Exception ex) { _status.Text = ex.Message; }
                finally { UseWaitCursor = false; }
            };
            bar.Controls.Add(btn);
        }
        if (model != null)
        {
            var id = new TextBox { Width = 115 };
            Field("ETABS frame ID", id);
            Button("Read column", () =>
            {
                if (string.IsNullOrWhiteSpace(id.Text)) throw new InvalidDataException("Enter a column object ID.");
                Read(model, id.Text.Trim());
            });
            Button("Read pier results", () => Read(model, null));
            Button("Export actions…", () => ScheduleExport.Save(this, _rows));
            Button("Use selected −P, M3", () =>
            {
                if (_grid.CurrentRow?.DataBoundItem is not DataRowView r) throw new InvalidDataException("Select a result row.");
                _compression.Value = -(decimal)(double)r["P (kN)"];
                _moment.Value = (decimal)(double)r["M3 (kNm)"];
                _status.Text = $"Copied {r[0]} • {r[1]} • {r[2]} • {r[3]} • {r[4]}. Verify compression sign, bending axis, dimensions and load simultaneity.";
            });
            bar.SetFlowBreak(bar.Controls[bar.Controls.Count - 1], true);
        }
        Field("Thickness (mm)", _thickness);
        Field("Length (mm)", _length);
        Field("Compression (kN)", _compression);
        Field("Moment (kNm)", _moment);
        Field("fck (MPa)", _fck);
        bar.SetFlowBreak(_fck, true);
        bar.Controls.Add(_stress);
        bar.SetFlowBreak(_stress, true);
        bar.Controls.Add(new Label { AutoSize = true, Text = "Gross rectangle P/A ± |M|/Z with IS 13920:2016 Cl. 10.4.1 (0.2·fck) boundary-element trigger screening. " +
            "Use concurrent forces about the axis with length as bending depth; do not combine independent peaks." });
        void Update()
        {
            var (max, min) = DetailEngine.EdgeStress((double)_thickness.Value, (double)_length.Value,
                (double)_compression.Value, (double)_moment.Value);
            var (_, _, verdict) = DetailEngine.EvaluateWallBoundary(max, (double)_fck.Value);
            _stress.Text = $"Gross edge stresses: {max:F4} and {min:F4} N/mm² (comp +)   |   {verdict}";
        }
        foreach (var input in new[] { _thickness, _length, _compression, _moment, _fck })
            input.ValueChanged += (_, _) => { _status.Text = "Review manually entered values and force conventions."; Update(); };
        _status.Text = "Illustrative dimensions. Enter the actual dimensions and actions. ETABS result selection is left unchanged.";
        Update();
        Controls.AddRange([_grid, _status, bar]);
    }

    private static void SetupColumns(DataTable table)
    {
        foreach (string h in new[] { "Object", "Storey", "Case / combo", "Station / location", "Step" })
            table.Columns.Add(h);
        foreach (string h in new[] { "P (kN)", "V2 (kN)", "V3 (kN)", "T (kNm)", "M2 (kNm)", "M3 (kNm)" })
            table.Columns.Add(h, typeof(double));
    }

    private void Read(cSapModel model, string? id)
    {
        _rows.Clear();
        var snapshot=ReadTable(model,id);
        _rows.Merge(snapshot);
        _status.Text = $"{snapshot.Rows.Count} rows with original ETABS signs. Stress inputs change only when copied. Confirm compatible axes, combination type and positive compression.";
    }

    private static DataTable ReadTable(cSapModel model,string? id)
    {
        if (!model.GetModelIsLocked()) throw new InvalidDataException("Run analysis in ETABS first.");
        var display = model.GetPresentUnits();
        var units = GravityUnits.From(display);
        int n = 0, code;
        string[] cases = [], objects = [], stories = [], locations = [], steps = [], elements = [];
        double[] x = [], y = [], number = [], p = [], v2 = [], v3 = [], torsion = [], m2 = [], m3 = [];
        if (id == null)
        {
            code = model.Results.PierForce(ref n, ref stories, ref objects, ref cases, ref locations,
                ref p, ref v2, ref v3, ref torsion, ref m2, ref m3);
        }
        else
        {
            eFrameDesignOrientation kind = default;
            string label = "", story = "";
            if (model.FrameObj.GetDesignOrientation(id, ref kind) != 0 || kind != eFrameDesignOrientation.Column ||
                model.FrameObj.GetLabelFromName(id, ref label, ref story) != 0)
                throw new InvalidDataException("Cannot verify a column with that ID.");
            code = model.Results.FrameForce(id, eItemTypeElm.ObjectElm, ref n, ref objects, ref x, ref elements, ref y,
                ref cases, ref steps, ref number, ref p, ref v2, ref v3, ref torsion, ref m2, ref m3);
            if (code != 0 || n <= 0 || objects?.Length != n || objects.Any(s => s != id) ||
                x?.Length != n || steps?.Length != n || number?.Length != n ||
                x.Any(v => !double.IsFinite(v)) || number.Any(v => !double.IsFinite(v)))
                throw new InvalidDataException("Missing or incomplete column results. Check ETABS output selection.");
            stories = Enumerable.Repeat(story, n).ToArray();
            locations = x.Select(v => FormattableString.Invariant($"{v * units.Metres:R} m from I")).ToArray();
        }
        Array[] arrays = [objects, stories, cases, locations, p, v2, v3, torsion, m2, m3];
        if (code != 0 || n <= 0 || arrays.Any(a => a?.Length != n) || display != model.GetPresentUnits())
            throw new InvalidDataException("Missing or inconsistent results. Check ETABS analysis and output selection.");
        double f = units.Kilonewtons, moment = f * units.Metres;
        var snapshot=new DataTable();SetupColumns(snapshot);
        for (int i = 0; i < n; i++)
        {
            if (string.IsNullOrWhiteSpace(cases[i]) || string.IsNullOrWhiteSpace(objects[i]) ||
                !double.IsFinite(f * (Math.Abs(p[i]) + Math.Abs(v2[i]) + Math.Abs(v3[i])) +
                    moment * (Math.Abs(torsion[i]) + Math.Abs(m2[i]) + Math.Abs(m3[i]))))
                throw new InvalidDataException($"Missing force or identity in output row {i + 1}.");
            snapshot.Rows.Add(objects[i], stories[i], cases[i], locations[i], id == null ? "Not supplied" : FormattableString.Invariant($"{steps[i]} {number[i]:R}"),
                f * p[i], f * v2[i], f * v3[i], moment * torsion[i], moment * m2[i], moment * m3[i]);
        }
        return snapshot;
    }

    internal static (string Keys,string Actions,string Source) ReadGroup(cSapModel model,GroupedConfinementReview.Member[] members)
    {
        if(members.Length==0||members.Any(m=>m.Wall==null&&m.Cage.Geometry.Kind=="WallBoundary")||
            members.Any(m=>(m.Wall==null)!=(members[0].Wall==null)))
            throw new InvalidDataException("Read columns or full walls separately. Use exact native member IDs and storeys.");
        var source=ReportSource.Read(model);
        if(!source.Locked||source.DiskSha256.Length!=64)throw new InvalidDataException("Use a saved, analysed model.");
        string[] Cases()
        {
            int count=0;string[] names=[];int[] states=[];
            ModelWriteGuard.Check(model.Analyze.GetCaseStatus(ref count,ref names,ref states),"Read analysis status");
            var finished=TallLiveEvidence.Finished(count,names,states);
            var cases=new List<string>();
            foreach(string name in names)
            {
                bool selected=false;
                ModelWriteGuard.Check(model.Results.Setup.GetCaseSelectedForOutput(name,ref selected),"Check output selection");
                if(!selected)continue;
                eLoadCaseType type=default;int sub=0;
                ModelWriteGuard.Check(model.LoadCases.GetTypeOAPI(name,ref type,ref sub),"Check case type");
                if(type!=eLoadCaseType.LinearStatic)continue;
                if(!finished.Contains(name)||name.Any(char.IsControl))throw new InvalidDataException("Invalid or unfinished selected static case.");
                cases.Add(name);
            }
            if(cases.Count is 0 or >1000)throw new InvalidDataException("Select 1 to 1000 finished linear static cases for output in ETABS.");
            return cases.ToArray();
        }
        var selected=Cases();
        var pier=members[0].Wall==null?null:ReadTable(model,null);
        string[] ends=pier==null?["I","J"]:["Bottom","Top"];
        var keys=selected.SelectMany(c=>ends.Select(e=>new GroupedConfinementReview.Key(c,"Static",e))).ToArray();
        var actions=new List<string>();
        foreach(var member in members)
        {
            var table=pier??ReadTable(model,member.Id);
            double length=0;
            if(pier==null)
            {
                string a="",b="";
                ModelWriteGuard.Check(model.FrameObj.GetPoints(member.Id,ref a,ref b),"Read column joints");
                (double X,double Y,double Z) Point(string id)
                {
                    double x=0,y=0,z=0;
                    ModelWriteGuard.Check(model.PointObj.GetCoordCartesian(id,ref x,ref y,ref z),"Read column coordinates");
                    return (x,y,z);
                }
                var i=Point(a);var j=Point(b);
                length=double.Hypot(double.Hypot(i.X-j.X,i.Y-j.Y),i.Z-j.Z)*GravityUnits.From(model.GetPresentUnits()).Metres;
                if(!double.IsFinite(length)||length<=.00001)throw new InvalidDataException("Invalid member span.");
            }
            var roster=table.AsEnumerable().Where(r=>r[0].Equals(member.Id)&&r[1].Equals(member.Story)).ToArray();
            foreach(var key in keys)
            {
                var r=Match(roster,key,length);
                var vector=Enumerable.Range(5,6).Select(i=>((double)r[i]).ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                string evidence=$"{source.DiskSha256} | {r[3]} | step {r[4]}";
                actions.Add(string.Join("\t",new[]{member.Id,key.Case,key.Step,key.Station}.Concat(vector).Append(evidence)));
            }
        }
        if(!selected.SequenceEqual(Cases())||source!=ReportSource.Read(model))throw new InvalidDataException("Result scope changed during acquisition.");
        return (string.Join(Environment.NewLine,keys.Select(k=>$"{k.Case}\t{k.Step}\t{k.Station}")),string.Join(Environment.NewLine,actions),
            $"{source.Path} | {source.Units} | {source.DiskSha256} | selected linear static cases only");
    }
    internal static DataRow Match(DataRow[] rows,GroupedConfinementReview.Key key,double length)
    {
        bool At(DataRow r)
        {
            if(!r[2].Equals(key.Case))return false;
            if(length==0)return r[3].Equals(key.Station);
            string station=(string)r[3];
            return station.EndsWith(" m from I",StringComparison.Ordinal)&&
                double.TryParse(station[..^9],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out double x)&&
                Math.Abs(x-(key.Station=="I"?0:length))<=1e-6;
        }
        var hits=rows.Where(At).ToArray();
        if(hits.Length!=1||length!=0&&((string)hits[0][4]).Trim() is not ("0" or "Step 0"))
            throw new InvalidDataException($"Need one exact static row for {key.Case} at {key.Station}. Check IDs, offsets, steps and output stations.");
        return hits[0];
    }
}
