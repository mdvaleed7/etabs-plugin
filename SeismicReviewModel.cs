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
