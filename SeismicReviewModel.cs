using System.Data;
using ETABSv1;
using static CSiNET8PluginExample1.SeismicReviewEngine;
using static CSiNET8PluginExample1.AnalysisTables;

namespace CSiNET8PluginExample1;

internal sealed partial class SeismicReviewForm
{
    private Dictionary<string, (double X, double Y, double Z)> Points()
    {
        int count = 0;
        string[] names = [];
        double[] x = [], y = [], z = [];
        if (_model.PointObj.GetAllPoints(ref count, ref names, ref x, ref y, ref z, "Global") != 0 ||
            count < 1 || names?.Length != count || x?.Length != count || y?.Length != count || z?.Length != count)
            throw new InvalidDataException("Cannot read global model point coordinates.");
        var result = new Dictionary<string, (double, double, double)>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < count; i++)
        {
            if (!double.IsFinite(x[i]) || !double.IsFinite(y[i]) || !double.IsFinite(z[i]))
                throw new InvalidDataException($"Invalid coordinates at joint {names[i]}.");
            result.Add(names[i], (x[i] * _units.Metres, y[i] * _units.Metres, z[i] * _units.Metres));
        }
        return result;
    }

    private void CheckUnits(DataTable table, bool force, params string[] keys)
    {
        string expected = _display.ToString().Split('_')[force ? 0 : 1];
        foreach (string key in keys)
            if (!string.Equals(table.Columns[key]?.ExtendedProperties["unit"]?.ToString()?.Trim(), expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Cannot verify {table.TableName} {key} in {expected}.");
    }

    private void Shape()
    {
        if (!_compute.Enabled || _modal.SelectedIndex < 0) throw new InvalidDataException("Reload the model first.");
        if(!_model.GetModelIsLocked()||_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display)throw new InvalidDataException("Reload exact locked model before mode shape review.");
        int casesCount=0;string[] caseNames=[];int[] states=[];bool selected=false;
        if(_model.Analyze.GetCaseStatus(ref casesCount,ref caseNames,ref states)!=0||!TallLiveEvidence.Finished(casesCount,caseNames,states).Contains(_modal.Text)||_model.Results.Setup.GetCaseSelectedForOutput(_modal.Text,ref selected)!=0||!selected)throw new InvalidDataException("Exact modal case must be Finished and selected. Reader never changes output selection.");
        var points = Points();
        int n = 0;
        string[] names = [], elements = [], cases = [], steps = [];
        double[] number = [], ux = [], uy = [], uz = [], rx = [], ry = [], rz = [];
        if (_model.Results.ModeShape("ALL", eItemTypeElm.GroupElm, ref n, ref names, ref elements, ref cases, ref steps, ref number,
            ref ux, ref uy, ref uz, ref rx, ref ry, ref rz) != 0 || n == 0 || names?.Length != n || cases?.Length != n ||
            number?.Length != n || steps?.Length != n || elements?.Length != n || ux?.Length != n || uy?.Length != n || uz?.Length != n)
            throw new InvalidDataException("No complete mode shapes. Check ETABS modal output selection.");
        var output = Sheet($"{_modal.Text} • mode {_shape.Value}", "Joint", "X (m)", "Y (m)", "Z (m)", "U1", "U2", "U3");
        var vectors = new List<(double X, double Y, double Ux, double Uy)>();
        var plan = Sheet($"{_scope.Text} • mode {_shape.Value}", "Joint", "X (m)", "Y (m)", "Global X ordinate", "Global Y ordinate");
        double elevation = _stories.Single(s => s.Name == _scope.Text).ElevationM;
        int omitted = 0, missingAxes = 0;
        for (int i = 0; i < n; i++)
        {
            if (cases[i] != _modal.Text || number[i] != (double)_shape.Value) continue;
            if(!steps[i].Equals("Mode",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Unexpected modal shape step type.");
            if (string.IsNullOrEmpty(names[i]) || !points.TryGetValue(names[i], out var p)) { omitted++; continue; }
            if (!double.IsFinite(ux[i]) || !double.IsFinite(uy[i]) || !double.IsFinite(uz[i]))
                throw new InvalidDataException($"Invalid modal ordinate at {names[i]}.");
            output.Rows.Add(names[i], p.X, p.Y, p.Z, ux[i], uy[i], uz[i]);
            if (Math.Abs(p.Z - elevation) > .001) continue;
            double[] axes = [];
            if (_model.PointObj.GetTransformationMatrix(names[i], ref axes, true) != 0 || axes?.Length != 9)
            {
                missingAxes++;
                continue;
            }
            // ETABS 24 can return nine zeros with rc=0. Confirm default axes independently.
            if (axes.All(v => v == 0))
            {
                double a = 0, b = 0, c = 0;
                bool advanced = false;
                if (_model.PointObj.GetLocalAxes(names[i], ref a, ref b, ref c, ref advanced) != 0 ||
                    advanced || a != 0 || b != 0 || c != 0)
                {
                    missingAxes++;
                    continue;
                }
                axes = [1, 0, 0, 0, 1, 0, 0, 0, 1];
            }
            var v = GlobalMode(axes, ux[i], uy[i], uz[i]);
            vectors.Add((p.X, p.Y, v.X, v.Y));
            plan.Rows.Add(names[i], p.X, p.Y, v.X, v.Y);
        }
        var fit=Sheet("Independent diaphragm shape fit","Storey","Diaphragm","Mode","Count","Translation X ordinate","Translation Y ordinate","Twist per metre","Translation magnitude","Twist RMS","Relative residual","Review");
        try{var inventory=PhysicalDiaphragms(_scope.Text);foreach(var partition in inventory.Parts){
            if(!partition.EdgeConnected){fit.Rows.Add(_scope.Text,partition.Name,_shape.Value,null,null,null,null,null,null,null,"NOT CHECKED: disconnected diaphragm shell panels");continue;}
            try{var expected=partition.Members.ToHashSet(StringComparer.OrdinalIgnoreCase);var actual=plan.AsEnumerable().Where(r=>expected.Contains((string)r["Joint"])).Select(r=>new DiaphragmEvidenceMath.SignedMotion((string)r["Joint"],(double)r["X (m)"],(double)r["Y (m)"],(double)r["Global X ordinate"],(double)r["Global Y ordinate"])).ToArray();var f=DiaphragmEvidenceMath.Fit(actual,partition.Members);fit.Rows.Add(_scope.Text,partition.Name,_shape.Value,f.Count,f.Tx,f.Ty,f.TwistPerMetre,f.TranslationMagnitude,f.TwistRms,f.RelativeResidual,"OBSERVED normalised geometric fit only; no mass weighting, principal-axis classification or repeated-eigenspace resolution.");}
            catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException){fit.Rows.Add(_scope.Text,partition.Name,_shape.Value,null,null,null,null,null,null,null,"NOT CHECKED: "+ex.Message);}}}
        catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException){fit.Rows.Add(_scope.Text,"",_shape.Value,null,null,null,null,null,null,null,"NOT CHECKED: "+ex.Message);}
        bool modalStill=false;if(_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display||!_model.GetModelIsLocked()||_model.Results.Setup.GetCaseSelectedForOutput(_modal.Text,ref modalStill)!=0||!modalStill)throw new InvalidDataException("Model or modal output selection changed during shape review.");
        ShowTable("Diaphragm shape fit",fit);
        ShowTable("Joint ordinates", output);
        var span = Extents(vectors.Select(v => (v.X, v.Y)));
        double peak = vectors.Count == 0 ? 0 : vectors.Max(v => double.Hypot(v.Ux, v.Uy));
        if (vectors.Count > 0) ShowTable("Global plan vectors", plan);
        string note = "No drawable horizontal motion on the selected level.";
        if (peak > 1e-12 && Math.Max(span.Width, span.Depth) > 0)
        {
            double scale = (ModePeakPercent / 100.0) * Math.Max(span.Width, span.Depth) / peak;
            var lines = vectors.Select(v => new Stroke(v.X, v.Y, v.X, v.Y)).ToList();
            lines.AddRange(vectors.Select(v => new Stroke(v.X, v.Y, v.X + scale * v.Ux, v.Y + scale * v.Uy, Layer.Arrow)));
            Plot("Mode shape", $"Global XY • +Y up • {ModePreviewSeconds} s display cycle • amplitude as % of plan span",
                [($"{_modal.Text} • mode {_shape.Value} • {_scope.Text}", lines)], animateMode: true);
            _tabs.SelectedIndex = _tabs.TabCount - 1;
            note = $"{vectors.Count} horizontal vectors on {_scope.Text}.";
        }
        _status.Text = $"{note} {omitted} non-model rows omitted. {missingAxes} missing point axes. ETABS normalized shapes have no physical displacement scale.";
    }

    private void Movements(Mode[] modes)
    {
        if(_step==8){NativeEdgeDriftEvidence();return;}
        var points = Points();
        var table = Read(_model, "Joint Displacements");
        string component = AlongX ? "UX" : "UY";
        CheckUnits(table, false, component);
        string Step(DataRow r) => string.Join(" / ", new[] { "StepType", "StepNumber", "StepLabel" }
            .Where(table.Columns.Contains).Select(k => r[k].ToString()!.Trim()).Where(s => s.Length > 0));
        var selectedRows=table.AsEnumerable().Where(r=>Required(r,"OutputCase")==_load.Text).ToArray();
        int count=0;string[] names=[];int[] states=[];eLoadCaseType kind=default;int subtype=0;bool selected=false;
        bool concurrent=_model.GetModelIsLocked()&&_model.Analyze.GetCaseStatus(ref count,ref names,ref states)==0&&
            TallLiveEvidence.Finished(count,names,states).Contains(_load.Text)&&
            _model.LoadCases.GetTypeOAPI(_load.Text,ref kind,ref subtype)==0&&kind==eLoadCaseType.LinearStatic&&
            _model.Results.Setup.GetCaseSelectedForOutput(_load.Text,ref selected)==0&&selected&&
            selectedRows.Select(Step).Distinct().Count()==1&&selectedRows.All(r=>!table.Columns.Contains("StepType")||
                string.IsNullOrWhiteSpace(r["StepType"].ToString())||r["StepType"].ToString() is "None" or "Static");
        var groups = selectedRows.Where(r =>
                (_step != 8 || _scope.SelectedIndex == 0 || Required(r, "Story") == _scope.Text))
            .GroupBy(r => (Story: Required(r, "Story"), Step: Step(r)))
            .Select(g =>
            {
                var motions = g.Select(r =>
                {
                    string name = Required(r, "UniqueName");
                    if (!points.TryGetValue(name, out var p))
                        throw new InvalidDataException($"Joint {name} is absent from global coordinates.");
                    return new Motion(name, p.X, p.Y, Value(r, component) * _units.Metres);
                }).ToArray();
                if (motions.DistinctBy(m => m.Name).Count() != motions.Length)
                    throw new InvalidDataException($"Repeated joint result on {g.Key.Story}. Check case and step.");
                return (g.Key.Story, g.Key.Step, Values: motions);
            }).ToArray();
        if (_step == 8)
        {
            var pairs = Torsion(groups, modes, AlongX, _pair.Checked, (double)_limit.Value);
            ShowTable("Edge pairs", pairs);
            var plots = new List<(string, List<Stroke>)>();
            for (int i = 0; i < groups.Length && plots.Count < 200; i++)
            {
                var group = groups[i];
                var row = pairs.Rows[i];
                if (row.IsNull("Joint A") || row.IsNull("Joint B")) continue;
                var a = points[(string)row["Joint A"]];
                var b = points[(string)row["Joint B"]];
                var lines = group.Values.Select(p => new Stroke(p.X, p.Y, p.X, p.Y)).ToList();
                lines.Add(new(a.X, a.Y, b.X, b.Y, Layer.Solid));
                lines.Add(Mark(a.X, a.Y, $"A • {row["Joint A"]}"));
                lines.Add(Mark(b.X, b.Y, $"B • {row["Joint B"]}"));
                plots.Add(($"{group.Story} • {_load.Text} {_direction.Text} • {group.Step}", lines));
            }
            Plot("Paired joints", "Plan in global XY • +Y up • teal line connects compared points", plots);
            _status.Text = $"Review diaphragm continuity before pairing. {plots.Count} of {groups.Length} case-step plans drawn (first 200 pairs). " +
                "An edge ratio and period comparison alone cannot establish irregularity.";
        }
        else
        {
            var levels = _stories.Select(f => (f.Name, f.ElevationM)).Prepend(("Base", _base)).Skip(_floor.SelectedIndex).ToArray();
            var comparisons = Drifts(levels, groups, (double)_drift.Value, (double)_displacement.Value,concurrent);
            ShowTable("Level comparisons", comparisons);
            var profiles = new List<(string, List<Stroke>)>();
            foreach (var (key, divisor) in new[] { ("|Δu| / h", _drift.Value), ("Δ|u| / h", _drift.Value), ("|u| / H", _displacement.Value) })
            {
                var envelope = comparisons.AsEnumerable().Where(r => !r.IsNull(key)).GroupBy(r => (string)r["Storey"])
                    .ToDictionary(g => g.Key, g => g.Max(r => (double)r[key]));
                if (envelope.Count == 0) continue;
                double height = levels[^1].Item2 - levels[0].Item2;
                double reference = 1 / (double)divisor;
                double scale = height / Math.Max(reference, envelope.Values.Max());
                var lines = new List<Stroke>
                {
                    new(0, 0, 0, height), new(reference * scale, 0, reference * scale, height, Layer.Omitted, $"1/{divisor:G6}")
                };
                int stride = Math.Max(1, levels.Length / 20);
                for (int i = 1; i < levels.Length; i++)
                {
                    var (name, z) = levels[i];
                    if (!envelope.TryGetValue(name, out double value)) continue;
                    string label = i == levels.Length - 1 || i % stride == 0 ? $"{name} • {value:G4}" : "";
                    lines.Add(new(0, z - levels[0].Item2, value * scale, z - levels[0].Item2,
                        value > reference ? Layer.Arrow : Layer.Solid, label));
                }
                profiles.Add(($"{key} • {_load.Text} {_direction.Text}", lines));
            }
            Plot("Level profiles", "Horizontal ratio • independent peak per level • amber reference • vertical elevation above selected base • missing values omitted", profiles);
            string solver;
            try
            {
                var drifts = Read(_model, "Story Drifts");
                var available = levels.Select(level => level.Item1).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var filtered = drifts.Clone();
                foreach (DataRow row in drifts.Rows)
                    if (Required(row, "OutputCase") == _load.Text &&
                        Required(row, "Direction").Equals(AlongX ? "X" : "Y", StringComparison.OrdinalIgnoreCase) &&
                        available.Contains(Required(row, "Story")))
                        filtered.ImportRow(row);
                foreach (DataColumn c in filtered.Columns)
                    if (c.ExtendedProperties["unit"] is string unit && !string.IsNullOrWhiteSpace(unit))
                        c.Caption = $"{c.ColumnName} ({unit})";
                ShowTable("ETABS Story Drifts", filtered);
                solver = "See the ETABS Story Drifts tab for solver drift.";
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or InvalidDataException)
            {
                solver = $"ETABS drift table unavailable. {ex.Message}";
            }
            _status.Text = solver + (concurrent?" Unique vertical joint matches from one finished linear-static case only.":
                " Joint drift differences held: concurrency not established. Use solver drift results for spectrum or envelope cases.");
            NativeConcurrentStoryWitness();
        }
    }

    private void Centres()
    {
        var source=Read(_model,"Centers Of Mass And Rigidity");CheckUnits(source,false,"XCM","YCM","XCR","YCR");
        var data=Sheet("Native centre observations","Storey","Diaphragm","Rigidity type","CM X (m)","CM Y (m)","Native CR X (m)","Native CR Y (m)","CM-CR X (m)","CM-CR Y (m)","Physical span X (m)","Physical span Y (m)","Review");
        var candidates=Sheet("IS 1893 eccentricity candidates","Storey","Diaphragm","Force direction","Signed static offset (m)","Transverse width (m)","1.5e + 0.05b (m)","e - 0.05b (m)","Review");
        var rows=source.AsEnumerable().Where(r=>_scope.SelectedIndex==0||Required(r,"Story")==_scope.Text).ToArray();
        var plans=new List<(string,List<Stroke>)>();
        if(rows.GroupBy(r=>(Required(r,"Story"),Required(r,"Diaphragm"))).Any(g=>g.Count()!=1))throw new InvalidDataException("Repeated centre records for story/diaphragm; cannot identify one native CR result.");
        foreach(var story in _stories.Where(s=>_scope.SelectedIndex==0||_scope.Text==s.Name)){
            try{var roster=PhysicalDiaphragms(story.Name);var expected=roster.Parts.Select(x=>x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);var selected=rows.Where(r=>Required(r,"Story")==story.Name).ToArray();
                if(selected.Length!=expected.Count||!selected.Select(r=>Required(r,"Diaphragm")).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(expected))throw new InvalidDataException("Native centre table not complete for exact physical diaphragm roster.");
                foreach(var row in selected){string name=Required(row,"Diaphragm");var partition=roster.Parts.Single(p=>p.Name.Equals(name,StringComparison.OrdinalIgnoreCase));if(!partition.EdgeConnected)throw new InvalidDataException("Disconnected same-name diaphragm "+name);
                    bool semi=false;if(_model.Diaphragm.GetDiaphragm(name,ref semi)!=0)throw new InvalidDataException("Cannot verify rigidity definition for "+name);
                    double m1=Value(row,"XCM")*_units.Metres,m2=Value(row,"YCM")*_units.Metres;double? r1=string.IsNullOrWhiteSpace(row["XCR"].ToString())?null:Value(row,"XCR")*_units.Metres;double? r2=string.IsNullOrWhiteSpace(row["YCR"].ToString())?null:Value(row,"YCR")*_units.Metres;
                    if(!double.IsFinite(m1)||!double.IsFinite(m2)||r1.HasValue&&!double.IsFinite(r1.Value)||r2.HasValue&&!double.IsFinite(r2.Value))throw new InvalidDataException("Nonfinite native centre result");
                    var span=Extents(partition.Members.Select(id=>(roster.Points[id].X,roster.Points[id].Y)));if(span.Width<=0||span.Depth<=0)throw new InvalidDataException("Degenerate physical diaphragm geometry.");
                    // Global X force uses the Y offset/width; global Y force uses X.
                    // A native CR observation alone does not establish code applicability.
                    foreach (var (axis, offset, width) in new (string, double?, double)[] {
                        ("X", r2.HasValue ? m2-r2.Value : null, span.Depth),
                        ("Y", r1.HasValue ? m1-r1.Value : null, span.Width) })
                    {
                        if (semi || !offset.HasValue)
                            candidates.Rows.Add(story.Name,name,axis,offset,width,null,null,"NOT CHECKED: rigid diaphragm and both native centres required.");
                        else
                        {
                            var e=Eccentricity(offset.Value,width);
                            candidates.Rows.Add(story.Name,name,axis,offset,width,e.First,e.Second,
                                "Conditional 7.8.2 candidates. Verify CR, width, applicability and member effects; no governing force or ETABS assignment inferred.");
                        }
                    }
                    var marks=partition.Members.Select(id=>{var p=roster.Points[id];return new Stroke(p.X,p.Y,p.X,p.Y);}).ToList();marks.Add(Mark(m1,m2,"Native CM"));if(r1 is double cx&&r2 is double cy){marks.Add(new(m1,m2,cx,cy,Layer.Solid));marks.Add(Mark(cx,cy,"Native CR"));}plans.Add(($"{story.Name} / {name} physical shell joint roster",marks));
                    data.Rows.Add(story.Name,name,semi?"Semi-rigid":"Rigid",m1,m2,r1,r2,m1-r1,m2-r2,span.Width,span.Depth,
                        r1.HasValue&&r2.HasValue?"OBSERVED native CM/CR numbers only. Computed-CR option/result provenance and current resistance-centre/force-effect applicability not verified.":"NOT CHECKED: native CR unavailable.");}
            }catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException){data.Rows.Add(story.Name,"",null,null,null,null,null,null,null,null,null,"NOT CHECKED: "+ex.Message);candidates.Rows.Add(story.Name,"","",null,null,null,null,"NOT CHECKED: "+ex.Message);}}
        if(_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display||!_model.GetModelIsLocked())throw new InvalidDataException("Model or result state changed during centre review.");
        var targets=new[]{("X",_eccX.Text), ("Y",_eccY.Text)}.SelectMany(t=>t.Item2.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Select(n=>(Axis:t.Item1,Name:n))).ToArray();
        if(targets.Select(t=>t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=targets.Length)
            throw new InvalidDataException("Use each target name once and in one direction.");
        if(targets.Length>0)
        {
            var export=Sheet("Proposed eccentricity overwrites","Target name (unverified)","Direction","Storey","Diaphragm","Candidate","Signed eccentricity (m)","Magnitude (m)","Review");
            foreach(var t in targets)foreach(DataRow r in candidates.Rows.Cast<DataRow>().Where(r=>Equals(r["Force direction"],t.Axis)))
            {
                foreach(var (label,column) in new[]{("First","1.5e + 0.05b (m)"),("Second","e - 0.05b (m)")})
                {
                    if((_eccSide.SelectedIndex==1&&label!="First")||(_eccSide.SelectedIndex==2&&label!="Second")||r.IsNull(column))continue;
                    double value=Convert.ToDouble(r[column],System.Globalization.CultureInfo.InvariantCulture);
                    export.Rows.Add(t.Name,t.Axis,r["Storey"],r["Diaphragm"],label,value,Math.Abs(value),"Proposal only. Verify target, sign, units and governing effects before ETABS entry.");
                }
            }
            if(export.Rows.Count>0)ShowTable("Eccentricity assignment proposals",export);
        }
        ShowTable("Native diaphragm centres",data);ShowTable("IS 1893 eccentricity candidates",candidates);if(plans.Count>0)Plot("Native centres", "Physical shell membership points and observed native CM/CR; no inferred design eccentricity",plans);_status.Text="Exact physical diaphragm shell membership required. Target names are user supplied and unverified. Export proposals for independent review; no model writes.";
    }
    private void Geometry(double height, Mode[] modes)
    {
        if (height <= 0 || Cut >= _stories[^1].ElevationM)
            throw new InvalidDataException("Choose a base below the roof and a positive height.");
        var (walls, measured, outline, floorLevel) = WallCut(_step == 11 || _sx.SelectedIndex == 3 || _sy.SelectedIndex == 3);
        if (_step == 11)
        {
            double area = _area.Value > 0 ? (double)_area.Value : measured;
            var density = Density(walls, area, (double)_ratio.Value, (double)_target.Value, _zone.Text);
            density.Summary.Columns.Add("Evidence status",typeof(string));foreach(DataRow row in density.Summary.Rows)row["Evidence status"]="GEOMETRIC REVIEW ONLY: two-wall overlaps split equally; skew projection and code applicability require review.";
            ShowTable("Projected density (not code compliance)", density.Summary);
            if (walls.Length > 0) ShowTable("Wall inventory", density.Detail);
            _status.Text = $"Cut at {Cut + .02:G6} m • {walls.Length} runs, {walls.Count(w => !w.Include((double)_ratio.Value))} excluded. Area from " +
                (_area.Value > 0 ? "manual input." : $"floor polygons less openings at {floorLevel:G6} m.") +
                " Floor polygons are unioned and openings removed. Two-wall intersections are split equally. Review wall openings, skew projection and elongated columns separately.";
        }
        else
        {
            var points = Points().Values.Where(p => p.Z >= Cut - .001).ToArray();
            double x = _dx.Value > 0 ? (double)_dx.Value : points.Max(p => p.X) - points.Min(p => p.X);
            double y = _dy.Value > 0 ? (double)_dy.Value : points.Max(p => p.Y) - points.Min(p => p.Y);
            ShowTable("Period comparisons", Periods(height, x, y, _sx.SelectedIndex, _sy.SelectedIndex, walls, modes));
            if (walls.Length > 0) ShowTable("Wall inputs", WallPeriods(walls, height));
            _status.Text = (height > 250 ? "Height above 250 m. Review scope. " : "") +
                "Auto spans use all points from the base up. Verify plan dimensions. Tall comparisons use peak mass modes. No assignment.";
        }
        foreach (var w in walls)
            outline.Add(new(w.StartX, w.StartY, w.StartX + w.Dx, w.StartY + w.Dy,
                w.Include(_step == 11 ? (double)_ratio.Value : 4) ? Layer.Solid : Layer.Omitted));
        Plot("Wall cut", "Global XY • +Y up • teal = included • dashed amber = filtered • thin grey = available floor outlines",
            [($"z = {Cut + .02:G6} m", outline)]);
    }

    private (Wall[] Walls, double Area, List<Stroke> Outline, double FloorLevel) WallCut(bool read)
    {
        if (!read) return ([], 0, [], 0);
        int n = 0, vertices = 0;
        string[] names = [], labels = [];
        int[] ends = [];
        double[] x = [], y = [], z = [];
        eAreaDesignOrientation[] types = [];
        var areas = _model.AreaObj;
        if (areas.GetAllAreas(ref n, ref names, ref types, ref vertices, ref ends, ref labels, ref x, ref y, ref z) != 0 ||
            n == 0 || names?.Length != n || types?.Length != n || ends?.Length != n || x?.Length != vertices ||
            y?.Length != vertices || z?.Length != vertices || ends[^1] < vertices - 1 || ends[^1] > vertices)
            throw new InvalidDataException("A complete area boundary list is required for the selected wall cut.");
        double lower = Cut, upper = _stories.First(f => f.ElevationM > lower).ElevationM;
        var lowerPolygons=new List<((double X,double Y)[] Points,bool Opening)>();
        var upperPolygons=new List<((double X,double Y)[] Points,bool Opening)>();
        var lowerEdges = new List<Stroke>();
        var upperEdges = new List<Stroke>();
        double m = _units.Metres, cut = (lower + .02) / m;
        int start = 0, offset = vertices - ends[^1];
        var runs = new List<(string Name, double Cos, double Sin, double Normal, double T, double Start, double End)>();
        var thickness = new Dictionary<string, double>();
        for (int i = 0; i < n; i++)
        {
            int begin = start;
            start = ends[i] + offset;
            if (start < begin + 3 || start > vertices) throw new InvalidDataException($"Incomplete area {names[i]}.");
            bool floor = types[i] == eAreaDesignOrientation.Floor;
            if (types[i] != eAreaDesignOrientation.Wall && (!floor || _step != 11 || _area.Value > 0)) continue;
            var crossings = new List<(double X, double Y)>();
            double zMin = double.PositiveInfinity, zMax = double.NegativeInfinity;
            for (int j = begin; j < start; j++)
            {
                int k = j + 1 < start ? j + 1 : begin;
                if (!double.IsFinite(x[j]) || !double.IsFinite(y[j]) || !double.IsFinite(z[j]))
                    throw new InvalidDataException($"Invalid area boundary {names[i]}.");
                zMin = Math.Min(zMin, z[j] * m);
                zMax = Math.Max(zMax, z[j] * m);
                if ((z[j] > cut) != (z[k] > cut))
                {
                    double f = (cut - z[j]) / (z[k] - z[j]);
                    crossings.Add(((x[j] + f * (x[k] - x[j])) * m, (y[j] + f * (y[k] - y[j])) * m));
                }
            }
            if (floor)
            {
                if (zMax - zMin > .001 || Math.Min(Math.Abs(zMin - lower), Math.Abs(zMin - upper)) > .05) continue;
                bool opening = false;
                if (areas.GetOpening(names[i], ref opening) != 0)
                    throw new InvalidDataException($"Cannot verify floor opening {names[i]}. Enter net area manually.");
                bool atBase = Math.Abs(zMin - lower) <= .05;
                var edges = atBase ? lowerEdges : upperEdges;
                var polygon=Enumerable.Range(begin,start-begin).Select(j=>(X:x[j]*m,Y:y[j]*m)).ToArray();
                (atBase?lowerPolygons:upperPolygons).Add((polygon,opening));
                for (int j = begin; j < start; j++)
                {
                    int k = j + 1 < start ? j + 1 : begin;
                    edges.Add(new(x[j] * m, y[j] * m, x[k] * m, y[k] * m));
                }
                continue;
            }
            if (crossings.Count == 0) continue;
            bool wallOpening=false;if(areas.GetOpening(names[i],ref wallOpening)!=0||wallOpening)throw new InvalidDataException("Wall cut intersects an opening or unresolved opening record "+names[i]+". Do not count it as wall material; use verified solid cut geometry.");
            if (crossings.Count != 2) throw new InvalidDataException($"Multiple cut intervals at wall {names[i]}. Review openings.");
            var a = crossings[0];
            var b = crossings[1];
            if (a.X > b.X || (a.X == b.X && a.Y > b.Y)) (a, b) = (b, a);
            double length = double.Hypot(b.X - a.X, b.Y - a.Y);
            if(length>1e-6){for(int j=begin;j<start;j++){double normal=((x[j]*m-a.X)*(b.Y-a.Y)-(y[j]*m-a.Y)*(b.X-a.X))/length;if(Math.Abs(normal)>.001)throw new InvalidDataException("Inclined/warped wall plan requires actual cut thickness review "+names[i]);}}
            if (length < 1e-6) continue;
            string property = "";
            if (areas.GetProperty(names[i], ref property) != 0) throw new InvalidDataException($"Cannot read wall {names[i]}.");
            if (!thickness.TryGetValue(property, out double t))
            {
                eWallPropType wall = default;
                eShellType shell = default;
                int colour = 0;
                string material = "", notes = "", guid = "";
                if (_model.PropArea.GetWall(property, ref wall, ref shell, ref material, ref t, ref colour, ref notes, ref guid) != 0 ||
                    wall!=eWallPropType.Specified || !double.IsFinite(t) || t <= 0)
                    throw new InvalidDataException($"Cannot confirm thickness of {property}.");
                thickness[property] = t *= m;
            }
            double c = (b.X - a.X) / length, s = (b.Y - a.Y) / length;
            double along = a.X * c + a.Y * s;
            runs.Add((names[i], c, s, a.Y * c - a.X * s, t, along, along + length));
        }
        var walls = new List<Wall>();
        foreach (var group in runs.GroupBy(v => (Math.Round(v.Cos, 6), Math.Round(v.Sin, 6), Math.Round(v.Normal, 4), v.T)))
        {
            var sorted = group.OrderBy(v => v.Start).ToArray();
            for (int i = 0; i < sorted.Length;)
            {
                var run = sorted[i++];
                var members = new List<string> { run.Name };
                while (i < sorted.Length && sorted[i].Start <= run.End + .0001)
                {
                    members.Add(sorted[i].Name);
                    run.End = Math.Max(run.End, sorted[i++].End);
                }
                double length = run.End - run.Start;
                walls.Add(new Wall(string.Join(", ", members), length * run.Cos, length * run.Sin, run.T,
                    run.Start * run.Cos - run.Normal * run.Sin, run.Start * run.Sin + run.Normal * run.Cos));
            }
        }
        double areaLower=WallDensityGeometry.FloorArea(lowerPolygons),areaUpper=WallDensityGeometry.FloorArea(upperPolygons);
        return areaLower > 0 ? (walls.ToArray(), areaLower, lowerEdges, lower) : (walls.ToArray(), areaUpper, upperEdges, upper);
    }

    private void Shears()
    {
        string story = _floor.Text, selected = _load.Text;
        NativePierBottomEvidence(story,selected);
        NativeSignedShearEvidence(story,selected);
        try {
        var inventory = Sheet("Bottom shear by member", "Source", "Member", "Class", "L/t", "Peak (kN)", "Projection");
        var map = new List<Stroke>();
        var points = Points();
        int missingLocation = 0;
        var notes = new List<string>();
        double columns = 0, walls = 0;
        DataRow[] Selected(DataTable t) => t.AsEnumerable().Where(r =>
            Required(r, "Story") == story && Required(r, "OutputCase") == selected).ToArray();
        double Include(string id, bool pier, DataRow[] rows, double axis2, double axis3, double? ratio)
        {
            bool unsigned = rows.Any(r => r.Table.Columns.Contains("CaseType") &&
                r["CaseType"].ToString()!.Contains("Spec", StringComparison.OrdinalIgnoreCase) ||
                r.Table.Columns.Contains("StepType") && r["StepType"].ToString()!.Trim() is "Max" or "Min");
            double peak = rows.Max(r => Project(Value(r, "V2"), Value(r, "V3"), axis2, axis3, unsigned)) * _units.Kilonewtons;
            bool wall = _classify.Checked && ratio.HasValue ? ratio > (double)_ratio.Value : pier;
            if (wall) walls += peak;
            else columns += peak;
            inventory.Rows.Add(pier ? "Pier" : "Column", id, wall ? "Wall" : "Column", ratio, peak, unsigned ? "RSS" : "Signed");
            return peak;
        }
        DataTable? Optional(string name)
        {
            try { return Read(_model, name); }
            catch (InvalidOperationException) { notes.Add($"{name} unavailable."); return null; }
        }
        if (Optional("Element Forces - Columns") is { } col)
        {
            CheckUnits(col, true, "V2", "V3");
            var frames = _model.FrameObj;
            foreach (var group in Selected(col).GroupBy(r => Required(r, "UniqueName")))
            {
                string id = group.Key;
                double[] transform = [];
                if (frames.GetTransformationMatrix(id, ref transform, true) != 0 || transform?.Length != 9 ||
                    transform.Any(v => !double.IsFinite(v)) || Math.Abs(transform[6]) < .99999)
                    throw new InvalidDataException($"Check axes and vertical alignment for column {id}.");
                double bottom = transform[6] > 0 ? group.Min(r => Value(r, "Station")) : group.Max(r => Value(r, "Station"));
                var rows = group.Where(r => Math.Abs(Value(r, "Station") - bottom) < 1e-6).ToArray();
                double? ratio = null;
                if (_classify.Checked)
                {
                    string section = "", auto = "", file = "", material = "", note = "", guid = "";
                    double b = 0, d = 0;
                    int colour = 0;
                    if (frames.GetSection(id, ref section, ref auto) != 0 ||
                        _model.PropFrame.GetRectangle(section, ref file, ref material, ref b, ref d, ref colour, ref note, ref guid) != 0 ||
                        !(b > 0 && d > 0))
                        throw new InvalidDataException($"Cannot classify column {id} by L/t. Use assigned member classes.");
                    ratio = Math.Max(b, d) / Math.Min(b, d);
                }
                // ETABS frame transform rows are global XYZ. Columns are local 1, 2, 3.
                double peak = Include(id, false, rows, transform[AlongX ? 1 : 4], transform[AlongX ? 2 : 5], ratio);
                string start = "", end = "";
                if (frames.GetPoints(id, ref start, ref end) == 0 && points.TryGetValue(transform[6] > 0 ? start : end, out var p))
                    map.Add(Mark(p.X, p.Y, $"{id} • {peak:G4}"));
                else missingLocation++;
            }
        }
        if (Optional("Pier Forces") is { } pier)
        {
            CheckUnits(pier, true, "V2", "V3");
            var rows = Selected(pier).Where(r => Required(r, "Location").StartsWith("Bot", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (rows.Length > 0)
            {
                var sections = Read(_model, "Pier Section Properties");
                var props = sections.AsEnumerable().Where(r => Required(r, "Story") == story)
                    .ToDictionary(r => Required(r, "Pier"));
                string axis = sections.Columns.Cast<DataColumn>().Single(c =>
                    c.ColumnName.Contains("AxisAngle", StringComparison.OrdinalIgnoreCase)).ColumnName;
                foreach (var group in rows.GroupBy(r => Required(r, "Pier")))
                {
                    if (!props.TryGetValue(group.Key, out var row))
                        throw new InvalidDataException($"Missing geometry for pier {group.Key}.");
                    double angle = Value(row, axis) * Math.PI / 180;
                    var (s, c) = Math.SinCos(angle);
                    double? ratio = null;
                    if (_classify.Checked)
                    {
                        string width = sections.Columns.Contains("WidthBot") ? "WidthBot" : "WidthBottom";
                        string thick = sections.Columns.Contains("ThickBot") ? "ThickBot" :
                            sections.Columns.Contains("ThicknessBot") ? "ThicknessBot" : "ThickBottom";
                        CheckUnits(sections, false, width, thick);
                        if (Value(row, thick) <= 0 || Value(row, width) <= 0)
                            throw new InvalidDataException($"Missing pier dimensions for {group.Key}.");
                        ratio = Value(row, width) / Value(row, thick);
                    }
                    double peak = Include(group.Key, true, group.ToArray(), AlongX ? c : s, AlongX ? -s : c, ratio);
                    string x = sections.Columns.Contains("CGBotX") ? "CGBotX" : "CentroidBotX";
                    string y = sections.Columns.Contains("CGBotY") ? "CGBotY" : "CentroidBotY";
                    string b = sections.Columns.Contains("WidthBot") ? "WidthBot" : "WidthBottom";
                    try
                    {
                        CheckUnits(sections, false, x, y, b);
                        double px = Value(row, x) * _units.Metres, py = Value(row, y) * _units.Metres;
                        double half = .5 * Value(row, b) * _units.Metres;
                        if (half <= 0) { missingLocation++; continue; }
                        map.Add(new(px - half * c, py - half * s, px + half * c, py + half * s,
                            Layer.Solid, $"{group.Key} • {peak:G4}"));
                    }
                    catch (InvalidDataException) { missingLocation++; }
                }
            }
        }
        var forces = Read(_model, "Story Forces");
        string key = AlongX ? "VX" : "VY";
        CheckUnits(forces, true, key);
        double? reference = Selected(forces).Where(r => Required(r, "Location").StartsWith("Bot", StringComparison.OrdinalIgnoreCase))
            .Select(r => (double?)Math.Abs(Value(r, key)) * _units.Kilonewtons).Max();
        var split = Share(columns, walls);
        var summary = Sheet("Share of included member peaks", "Columns (kN)", "Walls (kN)", "Sum (kN)",
            "Story peak (kN)", "Columns (%)", "Walls (%)", "Capacity factor", "Coverage");
        if (!inventory.AsEnumerable().Any(r => r["Source"].Equals("Pier"))) notes.Add("No pier data.");
        if (!inventory.AsEnumerable().Any(r => r["Source"].Equals("Column"))) notes.Add("No column data.");
        summary.Rows.Add(columns, walls, columns + walls, reference, split.ColumnPercent, split.WallPercent,
            null, notes.Count == 0 ? "NOT CHECKED: independent peaks are not signed concurrent equilibrium; verify all resisting systems and axes" : string.Join(" ", notes));
        ShowTable("Relative shares - magnitude only", summary);
        ShowTable("Included members", inventory);
        Plot("Shear plan", "Global XY • model columns in red • labelled pier axes in teal • indicated peaks in kN • classes shown in inventory",
            [($"{story} • {_load.Text} {_direction.Text} • {missingLocation} positions missing", map)]);
        _status.Text = $"{missingLocation} member positions omitted from plan. Only labelled piers and available columns are included. Independent peaks need not balance storey shear. " +
            "No 25% capacity multiplier is inferred from included member peaks. Signed concurrent equilibrium, full scope and capacity require separate verification.";
        }catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException){_status.Text="Peak-share diagnostic unavailable; exact typed pier table retained. "+ex.Message;}
    }
}
