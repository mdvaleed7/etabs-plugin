using System.Data;
using ETABSv1;
using static CSiNET8PluginExample1.SeismicReviewEngine;
namespace CSiNET8PluginExample1;

internal sealed partial class SeismicReviewForm
{
    private void Geometry(double height, Mode[] modes)
    {
        if (height <= 0 || Cut >= _stories[^1].ElevationM)
            throw new InvalidDataException("Choose a base below the roof and a positive height.");
        var (walls, measured, outline, floorLevel, floorEvidence) = WallCut(_step == 11 || _sx.SelectedIndex == 3 || _sy.SelectedIndex == 3);
        if(_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display)throw new InvalidDataException("Model or display units changed during wall/floor capture. Reload.");
        if (_step == 11)
        {
            double area = _area.Value > 0 ? (double)_area.Value : measured;
            var density = Density(walls, area, (double)_ratio.Value, (double)_target.Value, _zone.Text);
            density.Summary.Columns.Add("Evidence status",typeof(string));
            FloorAreaGeometry.Ownership? ownership=null;string ownershipError="";
            try
            {
                ownership=FloorAreaGeometry.Walls(walls.Where(w=>w.Include((double)_ratio.Value))
                    .Select(w=>new FloorAreaGeometry.Run(w.Name,w.StartX,w.StartY,w.Dx,w.Dy,w.Thickness)).ToArray());
            }
            catch(InvalidDataException ex){ownershipError=ex.Message;}
            bool overlap=ownership==null||ownership.Overlap>Math.Max(1e-8,ownership.Union*1e-8);
            foreach(DataRow row in density.Summary.Rows)
            {
                // Raw projections are not a qualified reference comparison when footprints overlap or ownership is unresolved.
                if(overlap)row["Area to reference (m²)"]=DBNull.Value;
                row["Evidence status"]=$"Raw projected geometry only; {(_area.Value>0?"manual reviewed floor area":"selected level polygon union minus openings")}; "+(overlap?"reference shortfall held (overlap or unresolved ownership).":"no centered-strip overlap detected; code applicability NOT CHECKED.");
            }
            ShowTable("Raw projected density (not code compliance)",density.Summary);
            if(walls.Length>0)ShowTable("Wall inventory",density.Detail);
            var evidence=Sheet("Floor denominator evidence","Source","Selected elevation (m)","Solid union m²","Opening union m²","Net floor m²","Raw solid sum m²","Overlap excess m²","Review");
            evidence.Rows.Add((_area.Value>0?"Manual user area":"Automatic straight polygon")+$" • {_file} • {_display}",_area.Value>0?null:floorLevel,floorEvidence?.Solid,floorEvidence?.Openings,area,floorEvidence?.RawSolid,floorEvidence?.Overlap,
                "Geometric denominator only; native floor shape/extent and code applicability NOT CHECKED.");
            ShowTable("Floor denominator evidence",evidence);
            var owned=Sheet("Centered wall footprint allocation","Wall","Raw strip m²","Owned strip m²","Owned X m²","Owned Y m²","Review");
            var total=Sheet("Owned wall footprint diagnostic","Raw total m²","Centered union m²","Overlap excess m²","Owned X m²","Owned Y m²","X density %","Y density %","Review");
            if(ownership!=null&&ownership.MaxOwners<=2)
            {
                foreach(var w in ownership.Rows)owned.Rows.Add(w.Name,w.Raw,w.Owned,w.X,w.Y,"Equal share of covered intersection by number of included runs; geometric convention, not code.");
                double ax=ownership.Rows.Sum(r=>r.X),ay=ownership.Rows.Sum(r=>r.Y);
                total.Rows.Add(ownership.Raw,ownership.Union,ownership.Overlap,ax,ay,100*ax/area,100*ay/area,"Diagnostic allocation only. Centerline offsets/junction ownership and code density NOT CHECKED.");
            }
            else total.Rows.Add(null,null,null,null,null,null,null,"NOT CHECKED: "+(ownership?.MaxOwners>2?"Three or more coincident wall footprints need independent ownership review.":ownershipError));
            if(owned.Rows.Count==0)owned.Rows.Add(null,null,null,null,null,ownership?.MaxOwners>2?"NOT CHECKED: triple overlap requires independent review.":ownership==null?"NOT CHECKED: "+ownershipError:"No included wall runs for the reviewed filter.");
            ShowTable("Wall footprint allocation",owned);ShowTable("Owned density diagnostic",total);
            _status.Text=$"Cut at {Cut+.02:G6} m • {walls.Length} runs. Geometric floor area {area:G6} m². Raw and owned wall projections separate; centered strips use explicit equal-share intersections. Review native offsets, actual junctions and code applicability.";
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

    private (Wall[] Walls, double Area, List<Stroke> Outline, double FloorLevel, FloorAreaGeometry.Net? FloorEvidence) WallCut(bool read)
    {
        if (!read) return ([], 0, [], 0,null);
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
        var lowerPolygons=new List<FloorAreaGeometry.Polygon>();
        var upperPolygons=new List<FloorAreaGeometry.Polygon>();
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
                bool lowerCandidate=zMin<=lower+.05&&zMax>=lower-.05,upperCandidate=zMin<=upper+.05&&zMax>=upper-.05;
                if(!lowerCandidate&&!upperCandidate)continue;
                if(zMax-zMin>.001||lowerCandidate&&upperCandidate)throw new InvalidDataException("Nonflat or ambiguous selected-level floor polygon "+names[i]+". Supply a reviewed manual net floor area.");
                bool opening=false;
                if(areas.GetOpening(names[i],ref opening)!=0)throw new InvalidDataException("Cannot verify opening "+names[i]+". Supply reviewed manual floor area.");
                var verticesXY=Enumerable.Range(begin,start-begin).Select(j=>new FloorAreaGeometry.P(x[j]*m,y[j]*m)).ToArray();
                (lowerCandidate?lowerPolygons:upperPolygons).Add(new(names[i],opening,verticesXY));
                var edges=lowerCandidate?lowerEdges:upperEdges;
                for(int j=begin;j<start;j++){int k=j+1<start?j+1:begin;edges.Add(new(x[j]*m,y[j]*m,x[k]*m,y[k]*m));}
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
        bool baseSelected=lowerPolygons.Count>0;
        var chosen=baseSelected?lowerPolygons:upperPolygons;
        var evidence=_step==11&&_area.Value<=0?FloorAreaGeometry.Floor(chosen.ToArray()):null;
        return (walls.ToArray(),evidence?.NetArea??0,baseSelected?lowerEdges:upperEdges,baseSelected?lower:upper,evidence);
    }

}
