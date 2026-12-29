using System.Globalization;
using ETABSv1;
using static CSiNET8PluginExample1.InputChecklist;

namespace CSiNET8PluginExample1;

/// <summary>
/// Sizes and stresses of every concrete member against IS 13920:2016 with Amendments 1 (2017) and 2 (2020), and the wall shear limit of IS 16700:2023 8.5.8.
/// Bars, laps and links belong to the detailing tools. A member that could not be read leaves its item NOT CHECKED.
/// </summary>
internal static class DuctileChecklist
{
    /// <summary>A beam that meets a column or wall. Sizes in mm, NaN when not rectangular. Widest: allowed by the columns it meets, infinite without columns. Whole: both ends are on a column or wall.</summary>
    internal sealed record Beam(string Name, double Width, double Depth, double Clear, double Widest, bool Whole);
    /// <summary>Sizes in mm, equal for a round column. AreaMm2 is NaN when the section could not be read.</summary>
    internal sealed record Column(string Name, double Least, double Most, double AreaMm2, double Fck, bool Round);
    internal sealed record Wall(string Name, double Thickness, double StoreyMm, double Fck);
    /// <summary>Wall pier in one storey. Length and Thickness are NaN when its walls are not one straight piece of one thickness.</summary>
    internal sealed record Pier(string Name, double Length, double Thickness, double Fck);
    /// <summary>CompressionKN: greatest in the earthquake combinations.</summary>
    internal sealed record Force(double ShearKN, bool Tension, double CompressionKN = double.NaN);
    internal enum Code { Indian, American, Eurocode }
    internal sealed record Coupling(string Name, double Clear, double Depth, double Thickness, double Fck, double ShearKN);
    /// <summary>ETABS ratios at the top of a column, the worse of both directions: joint shear stress / strength and column / beam strength; NaN when ETABS gives none.</summary>
    internal sealed record Joint(string Name, double Shear, double ColumnBeam, bool Roof = false);

    internal sealed record Facts(Fact<Beam[]> Beams, Fact<Column[]> Columns, Fact<Wall[]> Walls, Fact<Pier[]> Piers, Fact<Dictionary<string, double>> AxialKN, Fact<Dictionary<string, Force>> PierForces,
        Fact<Coupling[]> Couplings, Fact<Joint[]> Joints);

    private static string Show(double v, string format = "0.###") => v.ToString(format, CultureInfo.InvariantCulture);
    private static string List(IEnumerable<string> names) { var all = names.Distinct().ToArray(); return string.Join(", ", all.Take(8)) + (all.Length > 8 ? $" and {all.Length - 8} more" : ""); }

    /// <summary>IS 13920 6.1.4: width of the column across the beam plus, on each side, the smaller of that width and 0.75 times its size along the beam. ACI 318M-25 18.6.2.1 has 0.7.</summary>
    internal static double WidestBeam(double across, double along, double part = .75) => across + 2 * Math.Min(across, part * along);

    /// <summary>IS 456 Table 20: greatest shear stress in N/mm² with shear steel.</summary>
    internal static double ShearMax(double fck) => (fck + .05) switch // 40 N/mm² read in other units is 39.9999
    {
        >= 40 => 4, >= 35 => 3.7, >= 30 => 3.5, >= 25 => 3.1, >= 20 => 2.8, >= 15 => 2.5, _ => double.NaN
    };

    /// <summary>One verdict for many members: value shown is the worst one; any over the limit fails; any NaN leaves the item unchecked.</summary>
    internal static (bool? Ok, string Value, string Note) Every(IEnumerable<(string Name, double Value, bool Ok)> members, bool least, string unit, string none, string about = "")
    {
        var all = members.ToArray(); if (all.Length == 0) return (null, "", none);
        var read = all.Where(m => !double.IsNaN(m.Value)).ToArray(); var unread = all.Where(m => double.IsNaN(m.Value)).Select(m => m.Name).ToArray();
        if (read.Length == 0) return (null, "", $"Not read: {List(unread)}. {about}".Trim());
        var worst = least ? read.MinBy(m => m.Value) : read.MaxBy(m => m.Value); var over = read.Where(m => !m.Ok).Select(m => m.Name).ToArray();
        string note = string.Join(" ", new[] { over.Length > 0 ? $"{over.Length} of {all.Length} outside: {List(over)}." : "", unread.Length > 0 ? $"Not read: {List(unread)}." : "", about }.Where(s => s != ""));
        return (over.Length > 0 ? false : unread.Length > 0 ? null : true, $"{Show(worst.Value)}{unit} at {worst.Name}; {all.Length} checked", note);
    }

    /// <summary>Largest V / (t × 0.8 L) over τc,max. In walls with tension the limit of IS 16700 8.5.8 is half.</summary>
    internal static (bool? Ok, string Value, string Note) WallShear(Facts f, bool tall)
    {
        var force = f.PierForces.Value;
        return Every(f.Piers.Value.Select(p =>
        {
            if (!force.TryGetValue(p.Name, out var v)) return (p.Name, double.NaN, false);
            double ratio = v.ShearKN * 1000 / (.8 * p.Length * p.Thickness) / (ShearMax(p.Fck) * (tall && v.Tension ? .5 : 1)); return (p.Name, ratio, ratio <= 1 + 1e-9);
        }), false, " of the limit", "The model has no wall piers.", $"All combinations; d is 0.8 of the length.{(tall ? $" In tension: {force.Values.Count(v => v.Tension)} piers." : "")}");
    }

    internal static (bool? Ok, string Value, string Note) CouplingShear(Facts f) => Every(f.Couplings.Value.Select(c =>
    {
        double ratio = c.ShearKN * 1000 / (.9 * c.Depth * c.Thickness) / (.5 * ShearMax(c.Fck)); return (c.Name, ratio, ratio <= 1 + 1e-9);
    }), false, " of the limit", "The model has no spandrels.", "All combinations; d is 0.9 of the depth.");

    internal static Row[] Compare(ProjectSetup setup, InputChecklist.Facts input, Facts f)
    {
        setup.Validate();
        var rows = new List<Row>();
        string Agreed(string item)
        {
            var i = setup.Items.Single(x => x.Ref == ProjectSetup.Definitions.Single(d => d.Description == item).Ref);
            return i.Status == ProjectSetup.Closed ? i.Value : throw new InvalidOperationException($"'{item}' ({i.Ref}) is not closed in Project setup.");
        }
        double Number(string item) => ProjectSetup.Parse(Agreed(item)) ?? throw new InvalidOperationException($"'{item}' is not a number.");
        void Add(string clause, string item, string limit, Func<(bool? Ok, string Value, string Note)> test)
        {
            (bool? Ok, string Value, string Note) r;
            try { r = test(); } catch (InvalidOperationException ex) { r = (null, "", ex.Message); }
            rows.Add(new(clause, item, limit, r.Value, r.Ok == null ? NotChecked : r.Ok == true ? Pass : Fail, r.Note));
        }
        const string noBeams = "No concrete beam meets a column or wall.", noColumns = "The model has no concrete columns.", noWalls = "The model has no concrete walls.", gravity = "Columns left out of the lateral system follow clause 11 instead.";

        Add("5.2", "Concrete grade", "≥ M25 above 15 m in zones III to V, else M20", () =>
        {
            var all = input.Members.Value.Where(m => m.Concrete != false).ToArray(); if (all.Length == 0) return (null, "", "The model has no concrete members.");
            double need = all.All(m => m.GradeMPa >= 24.95) ? 25 : Agreed("Seismic zone") != "II" && Number("Building height used for the period") > 15 ? 25 : 20;
            return Every(all.Select(m => (m.Name, m.GradeMPa, m.GradeMPa >= need - .05)), true, " N/mm²", "");
        });
        Add("5.3.1", "Steel grade of beams and columns", "Fe 415, Fe 500 or Fe 550", () =>
            Every(input.Bars.Value.SelectMany(b => new[] { b.MainMPa, b.ShearMPa }.Select(s => (b.Section, b.Read ? s : double.NaN, new[] { 415, 500, 550 }.Any(g => Math.Abs(s - g) < .5)))), true, " N/mm²", "No concrete column or beam sections in use.",
                "Elongation and strength ratios are for the mill certificates."));

        Add("6.1.1", "Beam width / depth", "> 0.3, preferred", () =>
        {
            var r = Every(f.Beams.Value.Select(b => (b.Name, b.Width / b.Depth, b.Width / b.Depth > .3)), true, "", noBeams);
            return r.Ok == false ? (null, r.Value, r.Note + " The code prefers this but does not demand it.") : r;
        });
        Add("6.1.2", "Beam width", "≥ 200 mm", () => Every(f.Beams.Value.Select(b => (b.Name, b.Width, b.Width >= 200 - .5)), true, " mm", noBeams));
        Add("6.1.3", "Beam depth / clear span", "≤ 1 / 4", () =>
        {
            bool Within(Beam b) => b.Depth / b.Clear <= .25 + 1e-6;
            // A beam drawn in several pieces is longer than each piece, so a short piece proves nothing.
            return Every(f.Beams.Value.Select(b => (b.Name, Within(b) || b.Whole ? b.Depth / b.Clear : double.NaN, Within(b))), false, "", noBeams, f.Beams.Value.Any(b => !b.Whole && !Within(b)) ? "Beams drawn in pieces: measure their full span by hand." : "");
        });
        Add("6.1.4", "Beam width / width allowed by the column", "≤ 1", () => Every(f.Beams.Value.Select(b => (b.Name, b.Width / b.Widest, b.Width <= b.Widest + .5)), false, "", noBeams));

        Add("7.1", "Column axial stress / fck, earthquake combinations", "≤ 0.40 (Amendment 2)", () =>
        {
            var p = f.AxialKN.Value;
            return Every(f.Columns.Value.Select(c => { double s = p.TryGetValue(c.Name, out double kn) ? kn * 1000 / c.AreaMm2 / c.Fck : double.NaN; return (c.Name, s, s <= .4 + 1e-6); }), false, "", noColumns, gravity);
        });
        Add("7.1.1", "Least column size", "≥ 300 mm", () => Every(f.Columns.Value.Select(c => (c.Name, c.Least, c.Least >= 300 - .5)), true, " mm", noColumns, gravity));
        Add("7.1.1, 9.1.3", "Least column size / beam bar", "≥ 20", () =>
        {
            double bar = Number("Largest main bar in beams that meet columns");
            return Every(f.Columns.Value.Select(c => (c.Name, c.Least / bar, c.Least / bar >= 20 - 1e-6)), true, "", noColumns, $"With the largest beam bar, {Show(bar)} mm, at every column.");
        });
        Add("7.1.2", "Column width / depth", "≥ 0.40 (Amendment 1)", () => Every(f.Columns.Value.Where(c => !c.Round).Select(c => (c.Name, c.Least / c.Most, c.Least / c.Most >= .4 - 1e-6)), true, "", "The model has no rectangular columns.", "Longer sections are designed as walls (clause 10)."));
        // ETABS takes the largest column strength of all combinations; the clause asks for the least one. So it can show a failure but not compliance.
        Add("7.2.1", "Column strength / beam strength at joints, from ETABS", "≥ 1.4", () =>
        {
            var all = f.Joints.Value.Where(j => !double.IsNaN(j.ColumnBeam)).ToArray(); if (all.Length == 0) return (null, "", "ETABS gives no ratio. It does so for ductile frames whose beams have beam bars.");
            bool waived = input.Storeys.Value.Storeys.Length > 4; var joints = all.Where(j => !(waived && j.Roof)).ToArray(); string roof = joints.Length < all.Length ? $"{all.Length - joints.Length} roof joints left out (7.2.1.3)." : "";
            var r = Every(joints.Select(j => (j.Name, j.ColumnBeam, j.ColumnBeam >= 1.4 - 1e-3)), true, "", "Only roof joints have a ratio.", roof);
            return r.Ok == true ? (null, r.Value, $"Within the limit in ETABS, but ETABS uses the largest column strength of all combinations and the code asks for the least. Check the lowest joints with the column P-M tool. {roof}".Trim()) : r;
        });
        // ETABS allows 1.2 √fck also with beams on two opposite faces; the clause gives it for three faces only, else 1.0 √fck.
        Add("9.1.1", "Joint shear stress / strength, from ETABS", "≤ 1", () =>
        {
            var joints = f.Joints.Value.Where(j => !double.IsNaN(j.Shear)).ToArray(); var r = Every(joints.Select(j => (j.Name, j.Shear, j.Shear <= 1 + 1e-3)), false, "", "ETABS gives no ratio. It does so for ductile frames only.");
            var near = joints.Where(j => j.Shear > 1 / 1.2 && j.Shear <= 1 + 1e-3).Select(j => j.Name).ToArray();
            return r.Ok == true && near.Length > 0 ? (null, r.Value, $"Above 0.83 at {List(near)}. ETABS allows 1.2 √fck with beams on two opposite faces, where the code allows 1.0 √fck. Confirm these joints.") : r;
        });

        Add("10.1.2", "Wall thickness", "≥ 150 mm; 300 mm with coupled walls", () =>
        {
            var walls = f.Walls.Value; double need = walls.All(w => w.Thickness >= 300 - .5) ? 300 : Agreed("Coupled shear walls in the building") == "Yes" ? 300 : 150;
            return Every(walls.Select(w => (w.Name, w.Thickness, w.Thickness >= need - .5)), true, " mm", noWalls);
        });
        Add("10.1.3", "Wall length / thickness", "≥ 4", () => Every(f.Piers.Value.Select(p => (p.Name, p.Length / p.Thickness, p.Length / p.Thickness >= 4 - 1e-6)), true, "", "The model has no wall piers.", "Straight piers only."));
        Add("10.2.3 a", "Wall shear stress / τc,max", "≤ 1 (IS 456 Table 20)", () => WallShear(f, false));
        Add("10.5.2", "Coupling beam shear stress / 0.1 √fck (Ls / D)", "≤ 1, else diagonal bars", () =>
        {
            var r = Every(f.Couplings.Value.Select(c => { double x = c.ShearKN * 1000 / (.9 * c.Depth * c.Thickness) / (.1 * Math.Sqrt(c.Fck) * c.Clear / c.Depth); return (c.Name, x, x <= 1 + 1e-9); }), false, "", "The model has no spandrels.");
            return r.Ok == false ? (null, r.Value, r.Note + " These need diagonal bars for the whole earthquake shear, unless the earthquake part alone is below the limit. All shear is counted here.") : r;
        });
        Add("6.2, 6.3, 7.3 to 7.6, 9.2, 10.4", "Bars, laps, links and boundary elements", "", () => (null, "", "Not read from the model. Use RC beam detailing and the confinement and wall tools."));
        return rows.ToArray();
    }

    // ---------- ETABS ----------
    /// <summary>A combination down to its load cases. Quake: largest factor on an earthquake case, 0 without one.</summary>
    private sealed record Combo(string Name, HashSet<string> Cases, double Quake);

    /// <summary>Forces need a solved model; sizes do not. American: earthquake at 1.0 (ASCE 7), wide beams and joint ratios by ACI 318. Eurocode: earthquake at 1.0, wide beams by EN 1998-1 (5.6), joint ratios by Eurocode 2-2004.</summary>
    internal static Facts Read(cSapModel model, InputChecklist.Facts input, Code code = Code.Indian)
    {
        double quakeFactor = code == Code.Indian ? 1.2 : 1; string designCode = code switch { Code.American => "ACI 318", Code.Eurocode => "Eurocode 2-2004", _ => "IS 456" };
        using var selection = new KeepSelection(model);
        using var output = new OutputChecklist.KeepOutput(model);
        var units = GravityUnits.From(model.GetPresentUnits()); double mm = units.Metres * 1000, mpa = units.Kilonewtons / (units.Metres * units.Metres) / 1000;
        static void Ok(int code, string what) => ModelWriteGuard.Check(code, what);
        static Fact<T> Try<T>(Func<T> read) { try { return new(read()); } catch (Exception ex) { return new(ex.Message, false); } }

        var points = new Dictionary<string, (double X, double Y, double Z)>();
        (double X, double Y, double Z) At(string p)
        {
            if (points.TryGetValue(p, out var c)) return c;
            double x = 0, y = 0, z = 0; Ok(model.PointObj.GetCoordCartesian(p, ref x, ref y, ref z), "Read joint " + p); return points[p] = (x * mm, y * mm, z * mm);
        }
        var sizes = new Dictionary<string, (double T3, double T2, bool Round)>();
        (double T3, double T2, bool Round) Size(string section)
        {
            if (sizes.TryGetValue(section, out var s)) return s;
            string file = "", material = "", notes = "", guid = ""; double t3 = 0, t2 = 0; int colour = 0;
            return sizes[section] = model.PropFrame.GetRectangle(section, ref file, ref material, ref t3, ref t2, ref colour, ref notes, ref guid) == 0 ? (t3 * mm, t2 * mm, false) :
                model.PropFrame.GetCircle(section, ref file, ref material, ref t3, ref colour, ref notes, ref guid) == 0 ? (t3 * mm, t3 * mm, true) : (double.NaN, double.NaN, false);
        }
        var grades = Try(() => input.Members.Value.Where(m => m.Concrete != false).ToDictionary(m => m.Name, m => m.Concrete == true ? m.GradeMPa : double.NaN));

        var walls = Try(() =>
        {
            var heights = input.Storeys.Value.Storeys.ToDictionary(s => s.Name, s => s.HeightM * 1000);
            var list = new List<(Wall Wall, string Pier, string[] Points)>(); int n = 0; string[] names = []; Ok(model.AreaObj.GetNameList(ref n, ref names), "List shells");
            foreach (string id in n == 0 ? [] : names.Take(n))
            {
                eAreaDesignOrientation kind = default; Ok(model.AreaObj.GetDesignOrientation(id, ref kind), "Read direction of shell " + id); if (kind != eAreaDesignOrientation.Wall) continue;
                string label = "", storey = "", section = "", pier = "", material = "", notes = "", guid = ""; int k = 0, colour = 0; string[] corners = []; eWallPropType type = default; eShellType shell = default; double t = 0;
                Ok(model.AreaObj.GetLabelFromName(id, ref label, ref storey), "Read storey of shell " + id); if (!grades.Value.TryGetValue($"{label} {storey}", out double fck)) continue;
                Ok(model.AreaObj.GetProperty(id, ref section), "Read section of shell " + id); Ok(model.AreaObj.GetPier(id, ref pier), "Read pier of shell " + id); Ok(model.AreaObj.GetPoints(id, ref k, ref corners), "Read joints of shell " + id);
                if (model.PropArea.GetWall(section, ref type, ref shell, ref material, ref t, ref colour, ref notes, ref guid) != 0) t = double.NaN;
                list.Add((new($"{label} {storey}", t * mm, heights.GetValueOrDefault(storey, double.NaN), fck), pier is null or "" or "None" ? "" : $"{pier} {storey}", corners.Take(k).ToArray()));
            }
            return list;
        });
        var piers = Try(() => walls.Value.Where(w => w.Pier != "").GroupBy(w => w.Pier).Select(g =>
        {
            var ends = g.SelectMany(w => w.Points).Select(At).ToArray(); var a = ends[0]; var b = ends.MaxBy(e => double.Hypot(e.X - a.X, e.Y - a.Y)); double far = double.Hypot(b.X - a.X, b.Y - a.Y);
            double Along(string p) { var c = At(p); return ((c.X - a.X) * (b.X - a.X) + (c.Y - a.Y) * (b.Y - a.Y)) / far; }
            bool straight = far > 1 && ends.All(e => Math.Abs((e.X - a.X) * (b.Y - a.Y) - (e.Y - a.Y) * (b.X - a.X)) / far < 1) && g.All(w => Math.Abs(w.Wall.Thickness - g.First().Wall.Thickness) < .5);
            double length = 0, reached = double.NaN;
            if (straight) foreach (var (from, to) in g.Select(w => (w.Points.Min(Along), w.Points.Max(Along))).OrderBy(s => s.Item1))
            {
                if (double.IsNaN(reached)) { length = to - from; reached = to; continue; }
                if (from > reached + 1) { straight = false; break; } // a gap: two walls under one name
                if (to > reached) { length += to - reached; reached = to; }
            }
            return new Pier(g.Key, straight ? length : double.NaN, straight ? g.First().Wall.Thickness : double.NaN, g.Min(w => w.Wall.Fck));
        }).ToArray());

        var frames = Try(() =>
        {
            var list = new List<(string Id, string Name, bool Column, string I, string J, (double T3, double T2, bool Round) Size, double Angle, double Fck)>(); int n = 0; string[] names = []; Ok(model.FrameObj.GetNameList(ref n, ref names), "List frames");
            foreach (string id in n == 0 ? [] : names.Take(n))
            {
                eFrameDesignOrientation kind = default; Ok(model.FrameObj.GetDesignOrientation(id, ref kind), "Read direction of frame " + id); if (kind is not (eFrameDesignOrientation.Column or eFrameDesignOrientation.Beam)) continue;
                string label = "", storey = "", section = "", auto = "", i = "", j = ""; double angle = 0; bool advanced = false;
                Ok(model.FrameObj.GetLabelFromName(id, ref label, ref storey), "Read storey of frame " + id); if (!grades.Value.TryGetValue($"{label} {storey}", out double fck)) continue;
                Ok(model.FrameObj.GetSection(id, ref section, ref auto), "Read section of frame " + id); Ok(model.FrameObj.GetPoints(id, ref i, ref j), "Read joints of frame " + id); Ok(model.FrameObj.GetLocalAxes(id, ref angle, ref advanced), "Read axes of frame " + id);
                list.Add((id, $"{label} {storey}", kind == eFrameDesignOrientation.Column, i, j, Size(section), advanced ? double.NaN : angle, fck));
            }
            return list;
        });
        var columns = Try(() => frames.Value.Where(c => c.Column).Select(c => new Column(c.Name, Math.Min(c.Size.T3, c.Size.T2), Math.Max(c.Size.T3, c.Size.T2), c.Size.Round ? Math.PI * c.Size.T3 * c.Size.T3 / 4 : c.Size.T3 * c.Size.T2, c.Fck, c.Size.Round)).ToArray());
        var beams = Try(() =>
        {
            var posts = frames.Value.Where(c => c.Column).SelectMany(c => new[] { (Point: c.I, Post: c), (Point: c.J, Post: c) }).ToLookup(c => c.Point, c => c.Post); var wall = walls.Value.SelectMany(w => w.Points).ToHashSet();
            return frames.Value.Where(b => !b.Column && (posts.Contains(b.I) || posts.Contains(b.J) || wall.Contains(b.I) || wall.Contains(b.J))).Select(b =>
            {
                var p = At(b.I); var q = At(b.J); double way = Math.Atan2(q.Y - p.Y, q.X - p.X) * 180 / Math.PI, clear = Math.Sqrt(Math.Pow(q.X - p.X, 2) + Math.Pow(q.Y - p.Y, 2) + Math.Pow(q.Z - p.Z, 2)), widest = double.PositiveInfinity;
                foreach (string end in new[] { b.I, b.J })
                {
                    if (!posts.Contains(end)) continue;
                    var met = posts[end].Select(c =>
                    {
                        // Local axis 2 of a column at angle 0 is global X, and T3 is measured along it.
                        double turn = Math.Abs(Math.IEEERemainder(way - c.Angle, 180)); bool along3 = turn < 5, along2 = turn > 85;
                        return c.Size.Round || along3 ? (Along: c.Size.T3, Across: c.Size.T2, Known: true) : along2 ? (Along: c.Size.T2, Across: c.Size.T3, Known: true) : (Along: Math.Max(c.Size.T3, c.Size.T2), Across: Math.Min(c.Size.T3, c.Size.T2), Known: false);
                    }).ToArray();
                    clear -= met.Max(c => c.Along) / 2;
                    // A beam no wider than the column is within the clause at any angle.
                    double here = met.Min(c => c.Known || b.Size.T2 <= c.Across ? code == Code.Eurocode ? Math.Min(c.Across + b.Size.T3, 2 * c.Across) : WidestBeam(c.Across, c.Along, code == Code.American ? .7 : .75) : double.NaN); widest = double.IsNaN(here) || double.IsNaN(widest) ? double.NaN : Math.Min(widest, here);
                }
                bool On(string end) => posts.Contains(end) || wall.Contains(end);
                return b.Size.Round ? new Beam(b.Name, double.NaN, double.NaN, double.NaN, double.NaN, false) : new Beam(b.Name, b.Size.T2, b.Size.T3, clear, widest, On(b.I) && On(b.J));
            }).ToArray();
        });

        // ---------- forces ----------
        var results = model.Results; bool solved = model.GetModelIsLocked();
        var combos = Try(() =>
        {
            ModelWriteGuard.Require(solved, "Run the analysis first. The model has no results.");
            var quake = new Dictionary<string, bool>(); var known = new Dictionary<string, Combo>(); int n = 0; string[] names = []; int[] states = [];
            Ok(model.Analyze.GetCaseStatus(ref n, ref names, ref states), "Read case status"); var finished = TallLiveEvidence.Finished(n, names, states);
            bool Quake(string c)
            {
                if (quake.TryGetValue(c, out bool q)) return q;
                eLoadCaseType type = default; eLoadPatternType design = default; int sub = 0, option = 0, auto = 0; Ok(model.LoadCases.GetTypeOAPI_1(c, ref type, ref sub, ref design, ref option, ref auto), "Read type of " + c);
                return quake[c] = type == eLoadCaseType.ResponseSpectrum || design == eLoadPatternType.Quake;
            }
            Combo Expand(string name, int depth)
            {
                if (known.TryGetValue(name, out var done)) return done; ModelWriteGuard.Require(depth < 20, $"Combination {name} contains itself.");
                int k = 0; eCNameType[] kinds = []; string[] parts = []; double[] factors = []; Ok(model.RespCombo.GetCaseList(name, ref k, ref kinds, ref parts, ref factors), "Read combination " + name);
                var cases = new HashSet<string>(); double most = 0;
                for (int i = 0; i < k; i++)
                    if (kinds[i] == eCNameType.LoadCase) { cases.Add(parts[i]); if (Quake(parts[i])) most = Math.Max(most, Math.Abs(factors[i])); }
                    else { var inner = Expand(parts[i], depth + 1); cases.UnionWith(inner.Cases); most = Math.Max(most, Math.Abs(factors[i]) * inner.Quake); }
                return known[name] = new(name, cases, most);
            }
            n = 0; names = []; Ok(model.RespCombo.GetNameList(ref n, ref names), "List combinations"); var all = (n == 0 ? [] : names.Take(n)).Select(c => Expand(c, 0)).Where(c => c.Cases.Count > 0).ToArray();
            ModelWriteGuard.Require(all.Any(c => c.Quake >= quakeFactor - 1e-6), $"The model has no combination with an earthquake case at {quakeFactor.ToString("0.0", CultureInfo.InvariantCulture)} or more.");
            var waiting = all.Where(c => !c.Cases.All(finished.Contains)).Select(c => c.Name).ToArray(); ModelWriteGuard.Require(waiting.Length == 0, $"Combinations with cases that have not been run: {List(waiting)}.");
            return all;
        });
        void Select(Func<Combo, bool> which)
        {
            var chosen = combos.Value.Where(which).ToArray(); Ok(results.Setup.DeselectAllCasesAndCombosForOutput(), "Clear output cases");
            foreach (var c in chosen) Ok(results.Setup.SetComboSelectedForOutput(c.Name), "Select " + c.Name);
        }
        var axial = Try(() =>
        {
            Select(c => c.Quake > 0); var found = new Dictionary<string, double>();
            foreach (var c in frames.Value.Where(c => c.Column))
            {
                int n = 0; string[] o = [], e = [], lc = [], st = []; double[] at = [], es = [], sn = [], p = [], v2 = [], v3 = [], t = [], m2 = [], m3 = [];
                Ok(results.FrameForce(c.Id, eItemTypeElm.ObjectElm, ref n, ref o, ref at, ref e, ref es, ref lc, ref st, ref sn, ref p, ref v2, ref v3, ref t, ref m2, ref m3), "Forces of column " + c.Name);
                if (n > 0 && p.All(double.IsFinite)) found[c.Name] = Math.Max(0, -p.Min()) * units.Kilonewtons; // compression is negative in ETABS
            }
            return found;
        });
        static string Place(string storey, string name) => $"{name} {storey}";
        var pierForces = Try(() =>
        {
            Select(_ => true); int n = 0; string[] s = [], q = [], lc = [], loc = []; double[] p = [], v2 = [], v3 = [], t = [], m2 = [], m3 = [];
            if (piers.Value.Length == 0) return []; var quakes = combos.Value.Where(c => c.Quake > 0).Select(c => c.Name).ToHashSet();
            Ok(results.PierForce(ref n, ref s, ref q, ref lc, ref loc, ref p, ref v2, ref v3, ref t, ref m2, ref m3), "Pier forces");
            return Enumerable.Range(0, n).Where(i => double.IsFinite(v2[i]) && double.IsFinite(p[i])).GroupBy(i => Place(s[i], q[i])).ToDictionary(g => g.Key, g => new Force(g.Max(i => Math.Abs(v2[i])) * units.Kilonewtons, g.Any(i => p[i] * units.Kilonewtons > .01), g.Where(i => quakes.Contains(lc[i])).Select(i => Math.Max(0, -p[i]) * units.Kilonewtons).DefaultIfEmpty(double.NaN).Max()));
        });
        var couplings = Try(() =>
        {
            int count = 0; string[] labels = []; bool[] multi = []; Ok(model.SpandrelLabel.GetNameList(ref count, ref labels, ref multi), "List spandrels"); var list = new List<Coupling>();
            foreach (string label in count == 0 ? [] : labels.Take(count))
            {
                int k = 0; string[] st = [], mat = []; int[] na = [], nl = []; double[] len = [], dl = [], tl = [], dr = [], tr = [], x1 = [], y1 = [], z1 = [], x2 = [], y2 = [], z2 = [];
                Ok(model.SpandrelLabel.GetSectionProperties(label, ref k, ref st, ref na, ref nl, ref len, ref dl, ref tl, ref dr, ref tr, ref mat, ref x1, ref y1, ref z1, ref x2, ref y2, ref z2), "Read sizes of spandrel " + label);
                for (int i = 0; i < k; i++)
                {
                    double fc = 0, a = 0, b = 0, c = 0, d = 0, e = 0, h = 0; bool light = false; int u = 0, v = 0; bool read = model.PropMaterial.GetOConcrete_1(mat[i], ref fc, ref light, ref a, ref u, ref v, ref b, ref c, ref d, ref e, ref h, 0) == 0 && fc > 0;
                    list.Add(new(Place(st[i], label), len[i] * mm, Math.Min(dl[i], dr[i]) * mm, Math.Min(tl[i], tr[i]) * mm, read ? fc * mpa : double.NaN, double.NaN));
                }
            }
            if (list.Count == 0) return [];
            Select(_ => true); int n = 0; string[] s = [], q = [], lc = [], loc = []; double[] p = [], v2 = [], v3 = [], t = [], m2 = [], m3 = [];
            Ok(results.SpandrelForce(ref n, ref s, ref q, ref lc, ref loc, ref p, ref v2, ref v3, ref t, ref m2, ref m3), "Spandrel forces");
            var most = Enumerable.Range(0, n).GroupBy(i => Place(s[i], q[i])).ToDictionary(g => g.Key, g => g.Max(i => double.IsFinite(v2[i]) ? Math.Abs(v2[i]) * units.Kilonewtons : double.NaN));
            return list.Select(c => c with { ShearKN = most.GetValueOrDefault(c.Name, double.NaN) }).ToArray();
        });
        var joints = Try(() =>
        {
            string inUse = ""; Ok(model.DesignConcrete.GetCode(ref inUse), "Read concrete design code"); ModelWriteGuard.Require(inUse.Contains(designCode, StringComparison.OrdinalIgnoreCase), $"The concrete frame design code is {inUse}, not {designCode}.");
            ModelWriteGuard.Require(solved && model.DesignConcrete.GetResultsAvailable(), "Run the concrete frame design first. ETABS then gives this ratio.");
            string roof = input.Storeys.Value.Storeys.MaxBy(s => s.TopM)!.Name;
            return frames.Value.Where(c => c.Column).Select(c =>
            {
                int n = 0; string[] f = [], l1 = [], l2 = [], l3 = [], l4 = [], error = [], warning = []; double[] j1 = [], j2 = [], b1 = [], b2 = [];
                bool read = model.DesignConcrete.GetSummaryResultsJoint(c.Id, ref n, ref f, ref l1, ref j1, ref l2, ref j2, ref l3, ref b1, ref l4, ref b2, ref error, ref warning, eItemType.Objects) == 0 && n > 0;
                double[] shear = read ? [.. j1.Concat(j2).Where(v => v > 0)] : [], strength = read ? [.. b1.Concat(b2).Where(v => v > 0)] : [];
                // Seen live in 24.0.0: the BCC value of the API is column / beam strength, while the ETABS table shows 1.4 x beam / column.
                return new Joint(c.Name, shear.DefaultIfEmpty(double.NaN).Max(), strength.DefaultIfEmpty(double.NaN).Min(), c.Name.EndsWith(" " + roof, StringComparison.Ordinal));
            }).ToArray();
        });
        var facts = new Facts(beams, columns, Try(() => walls.Value.Select(w => w.Wall).ToArray()), piers, axial, pierForces, couplings, joints);
        ModelWriteGuard.Require(model.GetModelIsLocked() == solved && GravityUnits.From(model.GetPresentUnits()) == units, "The model or its units changed while reading.");
        return facts;
    }
}

/// <summary>Checks the concrete members of the open model with <see cref="DuctileChecklist"/>. Reads only.</summary>
internal sealed class DuctileChecklistForm(cSapModel model) : ChecklistForm(model, "IS 13920 members",
    "IS 13920:2016 with Amendments 1 and 2: sizes, axial stress, joints, wall and coupling beam shear. Bars, laps, links and boundary elements are not covered. Beams that meet no column or wall are left out. The code is optional in zone II.",
    "Bars and links are not covered.")
{
    protected override Row[] Check(ProjectSetup setup, bool uls)
    {
        ModelWriteGuard.Require(uls, "Open the ULS model. These clauses are about strength.");
        var input = InputChecklist.Read(Model); return DuctileChecklist.Compare(setup, input, DuctileChecklist.Read(Model, input));
    }
}
