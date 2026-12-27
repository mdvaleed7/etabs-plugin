using System.Data;
using ETABSv1;
using static CSiNET8PluginExample1.GroupedActionImport;
using static CSiNET8PluginExample1.AnalysisTables;

namespace CSiNET8PluginExample1;

// A snapshot of one continuous pair. No section design, analysis run or ETABS write.
internal static class ShorteningModelRead
{
    internal sealed record Inventory(ReportSource Source, string[] Columns, string[] Piers, GravityInventory.Case[] Cases);
    internal sealed record Segment(string Label, string Story, string Id, string Section, string Material,
        double X, double Y, double Height, double Area, double H0, double Fc, double Dead, double Sdl, double Live,
        string Location);
    internal sealed record Pair(Segment[] Column, Segment[] Wall, string Basis);

    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidDataException(reason);
    }

    internal static string Category(GravityInventory.Case c)
    {
        if (c.Patterns.Length == 0 || c.Patterns.Length != c.ReviewedTerms.Length ||
            c.ReviewedTerms.Any(t => t.Factor != 1 || t.SelfWeightMultiplier < 0)) return "";
        if (c.ReviewedTerms.All(t => t.Kind == "Dead")) return "Dead";
        if (c.ReviewedTerms.All(t => t.Kind == "SuperDead")) return "SDL";
        return c.Kind == "Live" ? "Live" : "";
    }

    private static IEnumerable<(string Label, string Story, string Id)> Columns(cSapModel m, string? selected = null)
    {
        int n = 0;
        string[] ids = [], labels = [], stories = [];
        Require(m.FrameObj.GetLabelNameList(ref n, ref ids, ref labels, ref stories) == 0 && n > 0 &&
            ids.Length == n && labels.Length == n && stories.Length == n && ids.Distinct().Count() == n,
            "Incomplete native frame inventory.");
        for (int i = 0; i < n; i++)
        {
            if (selected != null && labels[i] != selected) continue;
            eFrameDesignOrientation orientation = default;
            Require(m.FrameObj.GetDesignOrientation(ids[i], ref orientation) == 0, "Cannot read frame " + ids[i]);
            if (orientation == eFrameDesignOrientation.Column && !string.IsNullOrWhiteSpace(labels[i]))
                yield return (labels[i], stories[i], ids[i]);
        }
    }

    internal static Inventory Choices(cSapModel m)
    {
        var source = ReportSource.Read(m);
        Require(source.Locked && source.DiskSha256.Length == 64, "Save and analyse a working copy before reading stacks.");
        var columns = Columns(m).Select(f => f.Label).Distinct().Order().ToArray();
        var piers = Read(m, "Pier Section Properties").AsEnumerable().Select(r => Required(r, "Pier")).Distinct().Order().ToArray();
        var cases = GravityInventory.Cases(m).Where(c => Category(c) != "").ToArray();
        Require(columns.Length > 0 && piers.Length > 0 && source == ReportSource.Read(m),
            "Check column labels, wall piers and model identity.");
        return new(source, columns, piers, cases);
    }

    internal static Pair Capture(cSapModel m, Inventory inventory, string label, string pier, string[] selected)
    {
        var source = inventory.Source;
        Require(source.Locked && source.DiskSha256.Length == 64 && source == ReportSource.Read(m) &&
            inventory.Columns.Contains(label) && inventory.Piers.Contains(pier), "Model or stack selection changed. Reload.");
        var cases = GravityInventory.Cases(m).Where(c => selected.Contains(c.Name)).ToArray();
        Require(cases.Length == selected.Length && cases.All(c => inventory.Cases.Any(old => old.Name == c.Name &&
            old.ReviewedTerms.SequenceEqual(c.ReviewedTerms))) &&
            new[] { "Dead", "SDL", "Live" }.ToHashSet().SetEquals(cases.Select(Category)),
            "Select separate Dead, SuperDead and Live cases with unchanged pattern terms.");
        GravityInventory.ValidateReviewedSelection(cases);

        var units = GravityUnits.From(m.GetPresentUnits());
        double mm = units.Metres * 1000;
        var geo = new GeometricTopologyAnalyzer(m, units);
        var floors = GravityInventory.Floors(m).OrderBy(f => f.ElevationM).ToArray();
        var frames = Columns(m, label).ToDictionary(f => f.Story, f => f.Id);
        var props = Read(m, "Pier Section Properties").AsEnumerable().Where(r => Required(r, "Pier") == pier)
            .ToDictionary(r => Required(r, "Story"));
        Require(frames.Keys.ToHashSet().SetEquals(props.Keys) && frames.Keys.ToHashSet().SetEquals(floors.Select(f => f.Name)),
            "Use one column and one pier with one complete segment at each storey. For partial stacks enter reviewed inputs manually.");

        var targets = new List<Target>();
        var mappings = new List<Mapping>();
        foreach (var floor in floors)
        {
            string story = floor.Name, id = frames[story];
            string colKey = "C:" + story, wallKey = "W:" + story;
            targets.Add(new(colKey, story, "Column", 0, 0, colKey));
            mappings.Add(new(colKey, id, ["frame:" + id], label));
            targets.Add(new(wallKey, story, "WallPier", Value(props[story], "WidthBot") * mm, Value(props[story], "ThickBot") * mm, wallKey));
            mappings.Add(new(wallKey, pier, [], pier));
        }
        // Read the raw port only. Confinement key checks and approvals do not transfer to this preview.
        var observed = new GroupedActionNativePort(m).Read(targets.ToArray(), mappings.ToArray(), selected);
        var entities = observed.Entities.ToDictionary(e => e.Member);
        var rows = observed.Rows.ToLookup(r => (r.Member, r.Case));
        var concrete = new EtabsDataExtractor(m);
        var columns = new List<Segment>();
        var walls = new List<Segment>();
        bool? emptyTable = null;
        string? previousColumn = null;
        string[]? previousWall = null;

        foreach (var floor in floors)
        {
            string story = floor.Name;
            string id = frames[story], iPoint = "", jPoint = "";
            Require(m.FrameObj.GetPoints(id, ref iPoint, ref jPoint) == 0, "Check column joints at " + story);
            var col = entities["C:" + story];
            var wall = entities["W:" + story];
            var bot = geo.ReadPoint(col.IAtBottom ? iPoint : jPoint);
            var top = geo.ReadPoint(col.IAtBottom ? jPoint : iPoint);
            double height = top.Z - bot.Z;
            Require((previousColumn == null || previousColumn == bot.Id) && height > 0 &&
                Math.Abs(top.Z - floor.ElevationM) <= 1e-6 && Math.Abs(col.LengthMm - height * 1000) <= .001,
                "Disconnected or misplaced column at " + story);
            previousColumn = top.Id;

            bool auto = false;
            double i = double.NaN, j = double.NaN, rigid = 0;
            Require(m.FrameObj.GetEndLengthOffset(id, ref auto, ref i, ref j, ref rigid) == 0 &&
                i >= 0 && j >= 0 && (i + j) * mm < col.LengthMm, "Cannot verify column offsets at " + story);
            double station = col.IAtBottom ? i * mm : col.LengthMm - j * mm;

            Segment SegmentFor(Entity e, string section, string material, double x, double y, double area, double h0)
            {
                double fc = concrete.ReadConcrete(material, units).Item1;
                Require(double.IsFinite(fc) && fc > 0 && double.IsFinite(area) && area > 0 && double.IsFinite(h0) && h0 > 0,
                    "Verify normal-weight concrete and section geometry at " + story);
                double Compression(GravityInventory.Case c)
                {
                    var matches = rows[(e.Member, c.Name)].Where(r => e == col
                        ? r.StationMm.HasValue && Math.Abs(r.StationMm.Value - station) <= .001
                        : r.Location == "Bottom").ToArray();
                    Require(matches.Length == 1 && matches[0].NativeId == e.NativeId &&
                        TallLiveEvidence.SingleValue(matches[0].StepType, matches[0].Step) &&
                        double.IsFinite(matches[0].P) && matches[0].P <= 0,
                        $"Expected one static compressive bottom force at {story}, {e.NativeId}, {c.Name}.");
                    return -matches[0].P;
                }
                double Load(string kind) => cases.Where(c => Category(c) == kind).Sum(Compression);
                return new(e == col ? label : pier, story, e.NativeId, section, material, x, y, height, area, h0, fc,
                    Load("Dead"), Load("SDL"), Load("Live"), e == col ? $"From I {station:G12} mm" : "Pier bottom");
            }

            string section = "", material = "";
            double b = 0, d = 0;
            string issue = ColumnPicker.ReadSection(m, id, mm, ref section, ref material, ref b, ref d, ref emptyTable);
            Require(issue == "" && b == col.Width && d == col.Depth,
                "Column section changed or unavailable at " + story + ". " + issue);
            columns.Add(SegmentFor(col, section, material, bot.X, bot.Y, b * d / 1e6, b * d / (b + d)));

            var prop = props[story];
            Require(wall.PhysicalIds.Length == 1 && Value(prop, "NumAreaObj") == 1 && Value(prop, "NumLineObj") == 0 &&
                Value(prop, "WidthTop") == Value(prop, "WidthBot") && Value(prop, "ThickTop") == Value(prop, "ThickBot"),
                "This preview requires one straight rectangular wall per pier and storey.");
            string areaId = wall.PhysicalIds.Single()["area:".Length..];
            int n = 0;
            string[] ids = [];
            Require(m.AreaObj.GetPoints(areaId, ref n, ref ids) == 0 && n == 4 && ids.Length == 4 && ids.Distinct().Count() == 4,
                "Cannot verify wall corners at " + story);
            var corners = ids.Select(geo.ReadPoint).OrderBy(p => p.Z).ToArray();
            var lower = corners.Take(2).ToArray();
            var upper = corners.Skip(2).ToArray();
            double length = lower[0].Distance(lower[1]);
            Require(length > 0 && lower.All(a => Math.Abs(a.Z - bot.Z) <= 1e-6 && upper.Count(b => a.Distance(b) <= 1e-6) == 1) &&
                upper.All(a => Math.Abs(a.Z - top.Z) <= 1e-6) &&
                (previousWall == null || previousWall.ToHashSet().SetEquals(lower.Select(a => a.Id))),
                "Disconnected, tapered or misplaced wall at " + story);
            previousWall = upper.Select(p => p.Id).ToArray();

            eWallPropType kind = default;
            eShellType shell = default;
            int color = 0;
            string wallSection = "", wallMaterial = "", notes = "", guid = "";
            double thickness = 0;
            Require(m.AreaObj.GetProperty(areaId, ref wallSection) == 0 &&
                m.PropArea.GetWall(wallSection, ref kind, ref shell, ref wallMaterial, ref thickness, ref color, ref notes, ref guid) == 0 &&
                kind == eWallPropType.Specified && shell is eShellType.ShellThin or eShellType.ShellThick &&
                wallMaterial == Required(prop, "Material") && Math.Abs(thickness * mm - wall.Depth) <= .001 &&
                Math.Abs(length * 1000 - wall.Width) <= .001, "Check wall assignment and pier dimensions at " + story);
            walls.Add(SegmentFor(wall, wallSection, wallMaterial, lower.Average(a => a.X), lower.Average(a => a.Y),
                length * thickness * units.Metres, thickness * mm));
        }

        Require(emptyTable != true || MaterialOverrideEvidence.NativeEmptyFrameTable(m), "Material overwrites changed during capture.");
        Require(source == ReportSource.Read(m), "Model identity, saved checksum, units or lock changed during capture.");
        string basis = $"ETABS snapshot {Path.GetFileName(source.Path)} ({source.Units}), SHA-256 {source.DiskSha256}. " +
            $"Column {label}, pier {pier}. " + string.Join(", ", cases.Select(c => Category(c) + " = " + c)) +
            ". Static bottom compression at native stations. Assumed drying on four column faces and two broad wall faces.";
        return new(columns.ToArray(), walls.ToArray(), basis);
    }
}
