using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using ETABSv1;
using Joint = CSiNET8PluginExample1.GeometricTopologyAnalyzer.Point;

namespace CSiNET8PluginExample1
{
    internal static class FloorLoadDiagramExporter
    {
        internal sealed record Assignment(string Pattern, string System, int Direction, double Value, string Label,
            // Derived display quantity. Grouping uses the original signed value, system and direction.
            [property: System.Text.Json.Serialization.JsonIgnore] double DownKPa = double.NaN);
        internal sealed record Panel(string Name, (double X, double Y)[] Points, Assignment[] Loads, bool Opening, string[] SetLabels)
        {
            internal string? DownwardComparison { get; init; }
            [System.Text.Json.Serialization.JsonIgnore]
            public double DirectDownKPa => Opening || Loads.Length == 0 ? double.NaN : Loads.Sum(l => l.DownKPa);

            public IEnumerable<string> Labels(bool filtered) => Opening ? ["Opening"] : Loads.Select(l => l.Label).DefaultIfEmpty(
                filtered ? "No selected uniform area loads (direct)" : "No uniform area loads (direct)").Concat(SetLabels);
        }
        internal sealed record Segment(string Name, double X1, double Y1, double X2, double Y2, string Label);
        internal sealed record Mark(string Name, double X, double Y, string Label);
        internal sealed record Sheet(string Title, Panel[] Panels, double? LevelMm = null)
        {
            public List<Segment> Lines { get; } = [];
            public List<Mark> Marks { get; } = [];
            public IEnumerable<(double X, double Y)> Extents => Panels.SelectMany(p => p.Points)
                .Concat(Marks.Select(m => (m.X, m.Y)))
                .Concat(Lines.SelectMany(l => new[] { (l.X1, l.Y1), (l.X2, l.Y2) }));
        }

        // ETABS may return a placeholder element for a successful zero-item read.
        private static void Verify(int status, int count, string description, params Array[] arrays)
        {
            if (status != 0 || count < 0 || count > 0 && arrays.Any(a => a?.Length != count))
                throw new InvalidOperationException($"Incomplete {description} (code {status}, count {count}).");
        }

        private static CadUnderlay.Registration? Overlay(List<Sheet> sheets, Func<IReadOnlyDictionary<double,IReadOnlyCollection<CadUnderlay.Point>>,CadUnderlay.Registration>? review)
        {
            if(review==null)return null;
            var plans=sheets.Where(s=>s.LevelMm.HasValue).ToDictionary(s=>s.LevelMm!.Value,s=>(IReadOnlyCollection<CadUnderlay.Point>)s.Panels.SelectMany(p=>p.Points).Concat(s.Lines.Where(l=>l.Label.Length==0).SelectMany(l=>new[]{(l.X1,l.Y1),(l.X2,l.Y2)})).Select(p=>new CadUnderlay.Point(p.Item1,p.Item2)).Distinct().ToArray());
            var result=review(plans);
            if(!plans.ContainsKey(result.LevelMm))throw new InvalidOperationException("Underlay level no longer matches plan.");
            return result;
        }
        internal static IEnumerable<CadUnderlay.Line> OverlayLines(Sheet sheet,CadUnderlay.Registration? underlay)=>
            sheet.LevelMm.HasValue&&underlay!=null&&underlay.LevelMm==sheet.LevelMm?underlay.Lines:Array.Empty<CadUnderlay.Line>();
        internal static IEnumerable<(double X,double Y)> WithOverlay(Sheet sheet,CadUnderlay.Registration? underlay)=>
            sheet.Extents.Concat(OverlayLines(sheet,underlay).SelectMany(l=>new[]{(l.A.X,l.A.Y),(l.B.X,l.B.Y)}));

        private static double Level(double z) => Math.Round(z * 1000, MidpointRounding.AwayFromZero);

        private static List<Sheet> ReadSheets(cSapModel model, out int omitted, IReadOnlySet<string>? selected)
        {
            if (selected?.Count == 0) throw new ArgumentException("Select one or more load patterns.");
            omitted = 0;
            var display = model.GetPresentUnits();
            var units = GravityUnits.From(display);
            var geometry = new GeometricTopologyAnalyzer(model, units);
            int count = 0;
            string[] names = [];
            int ret = model.AreaObj.GetNameList(ref count, ref names);
            Verify(ret, count, "area list", names);

            var sheets = new List<Sheet>();
            var floors = new List<(double LevelMm, Panel Panel)>();
            DiagramLoadSets sets;
            try
            {
                sets = DiagramLoadSets.Project(ModelTablesTab.Read(model, DiagramLoadSets.AssignmentTable),
                    ModelTablesTab.Read(model, DiagramLoadSets.DefinitionTable), count == 0 ? [] : names, selected);
            }
            catch (InvalidOperationException) { sets = DiagramLoadSets.Unavailable(); }
            catch (InvalidDataException) { sets = DiagramLoadSets.Unavailable(); }
            var shells = BulkRead.Areas(model); var areaLoads = AllAreaLoads(model);
            foreach (string name in count == 0 ? Array.Empty<string>() : names)
            {
                bool opening = false;
                if (model.AreaObj.GetOpening(name, ref opening) != 0)
                    throw new InvalidOperationException($"Cannot read opening status for '{name}'.");

                int n = 0;
                string[] ids = [];
                if (shells?.GetValueOrDefault(name) is { } shell) (n, ids) = (shell.Joints.Length, shell.Joints);
                else if (model.AreaObj.GetPoints(name, ref n, ref ids) != 0) n = 0;
                if (n < 3 || ids?.Length != n)
                    throw new InvalidOperationException($"Cannot read corners for '{name}'.");
                var points = Array.ConvertAll(ids, geometry.ReadPoint);
                if (points.Max(p => p.Z) - points.Min(p => p.Z) < 0.0001)
                {
                    var level = Level(points.Average(p => p.Z));
                    var direct = opening ? [] : ReadLoads(model, name, units, selected, areaLoads);
                    floors.Add((level, new Panel(name, points.Select(p => (p.X * 1000, p.Y * 1000)).ToArray(),
                        direct, opening, opening ? [] : sets.For(name))
                    { DownwardComparison = opening ? null : sets.CompareDownward(name, direct) }));
                    continue;
                }

                // A vertical panel projects onto a straight line in plan, including skew walls.
                var a = points[0];
                var b = points.MaxBy(p => a.Distance(p));
                double span = a.Distance(b);
                if (span < 0.0001) { omitted++; continue; }
                double ux = (b.X - a.X) / span, uy = (b.Y - a.Y) / span;
                if (points.Any(p => Math.Abs((p.X - a.X) * uy - (p.Y - a.Y) * ux) > 0.0001))
                {
                    omitted++;
                    continue;
                }
                double Along(Joint p) => (p.X - a.X) * ux + (p.Y - a.Y) * uy;
                var left = points.MinBy(Along);
                double baseZ = points.Min(p => p.Z);
                double start = Along(left);
                var wall = new Panel(name, points.Select(p => ((Along(p) - start) * 1000, (p.Z - baseZ) * 1000)).ToArray(),
                    opening ? [] : ReadLoads(model, name, units, selected, areaLoads), opening, opening ? [] : sets.For(name));
                var kind = opening ? "WALL OPENING" : "WALL";
                sheets.Add(new Sheet($"{kind} {name} | left to right XY (m) ({N(left.X)}, {N(left.Y)}) to ({N(b.X)}, {N(b.Y)}) | base {N(baseZ)} m", [wall]));
            }

            var levels = new Dictionary<double, Sheet>();
            Sheet Plan(double levelMm, Panel[]? panels = null)
            {
                if (!levels.TryGetValue(levelMm, out var sheet))
                    levels.Add(levelMm, sheet = new Sheet($"PLAN | LEVEL {N(levelMm / 1000)} m", panels ?? [], levelMm));
                return sheet;
            }
            foreach (var floor in floors.GroupBy(p => p.LevelMm))
                Plan(floor.Key, floor.Select(f => f.Panel).OrderBy(p => p.Opening).ThenBy(p => p.Points[0]).ToArray());
            int total = 0;
            string[] frames = [];
            int listed = model.FrameObj.GetNameList(ref total, ref frames);
            Verify(listed, total, "frame list", frames);
            // One call for the loads of all frames; without it each frame is asked, as before.
            var ends = BulkRead.Frames(model); int lineCount = 0, pointCount = 0;
            string[] lineOwners = [], linePatterns = [], lineSystems = [], pointOwners = [], pointPatterns = [], pointSystems = []; int[] lineTypes = [], lineDirs = [], pointTypes = [], pointDirs = [];
            double[] lineFrom = [], lineTo = [], lineD1 = [], lineD2 = [], lineQ1 = [], lineQ2 = [], pointAt = [], pointDistance = [], pointValue = [];
            var lineRows = ends == null ? null : BulkRead.ByOwner(model.FrameObj.GetLoadDistributed("All", ref lineCount, ref lineOwners, ref linePatterns, ref lineTypes, ref lineSystems, ref lineDirs, ref lineFrom, ref lineTo, ref lineD1, ref lineD2, ref lineQ1, ref lineQ2, eItemType.Group),
                lineCount, lineOwners, linePatterns, lineTypes, lineSystems, lineDirs, lineFrom, lineTo, lineQ1, lineQ2);
            var pointRows = ends == null ? null : BulkRead.ByOwner(model.FrameObj.GetLoadPoint("All", ref pointCount, ref pointOwners, ref pointPatterns, ref pointTypes, ref pointSystems, ref pointDirs, ref pointAt, ref pointDistance, ref pointValue, eItemType.Group),
                pointCount, pointOwners, pointPatterns, pointTypes, pointSystems, pointDirs, pointAt, pointValue);
            foreach (string frame in total == 0 ? Array.Empty<string>() : frames)
            {
                string start = "", end = "";
                if (ends?.GetValueOrDefault(frame) is { } joined) (start, end) = (joined.I, joined.J);
                else if (model.FrameObj.GetPoints(frame, ref start, ref end) != 0)
                    throw new InvalidOperationException($"Cannot read endpoints of frame {frame}.");
                var a = geometry.ReadPoint(start);
                var b = geometry.ReadPoint(end);
                if (Math.Abs(a.Z - b.Z) > .0001) continue;
                var sheet = Plan(Level((a.Z + b.Z) / 2));
                double X(double t) => 1000 * (a.X + t * (b.X - a.X));
                double Y(double t) => 1000 * (a.Y + t * (b.Y - a.Y));
                sheet.Lines.Add(new(frame, X(0), Y(0), X(1), Y(1), ""));
                int n = 0;
                string[] owners = [], patterns = [], systems = [];
                int[] types = [], dirs = [];
                double[] from = [], to = [], d1 = [], d2 = [], q1 = [], q2 = [];
                int status = 0;
                if (lineRows != null)
                {
                    var rows = lineRows.GetValueOrDefault(frame) ?? []; n = rows.Length;
                    (owners, patterns, types, systems, dirs, from, to, q1, q2) = (lineOwners.Pick(rows), linePatterns.Pick(rows), lineTypes.Pick(rows), lineSystems.Pick(rows), lineDirs.Pick(rows), lineFrom.Pick(rows), lineTo.Pick(rows), lineQ1.Pick(rows), lineQ2.Pick(rows));
                }
                else status = model.FrameObj.GetLoadDistributed(frame, ref n, ref owners, ref patterns, ref types,
                    ref systems, ref dirs, ref from, ref to, ref d1, ref d2, ref q1, ref q2, eItemType.Objects);
                Verify(status, n, $"distributed loads for {frame}", owners, patterns, types, systems, dirs, from, to, q1, q2);
                for (int i = 0; i < n; i++)
                {
                    if (selected != null && !selected.Contains(patterns[i])) continue;
                    if (types[i] is not (1 or 2) || owners[i] != frame || !double.IsFinite(from[i] + to[i] + q1[i] + q2[i]) ||
                        from[i] < 0 || to[i] > 1 || from[i] >= to[i])
                        throw new InvalidOperationException($"Invalid line load locations for {frame}.");
                    double k = types[i] == 1 ? units.Kilonewtons / units.Metres : units.Kilonewtons;
                    string unit = types[i] == 1 ? "kN/m" : "kN·m/m";
                    string label = $"{patterns[i]} | {Q(q1[i] * k)} to {Q(q2[i] * k)} {unit} | dir {dirs[i]} {systems[i]} | I fractions {Q(from[i])} to {Q(to[i])}";
                    sheet.Lines.Add(new(frame, X(from[i]), Y(from[i]), X(to[i]), Y(to[i]), label));
                }

                n = 0;
                double[] relative = [], distance = [], value = [];
                if (pointRows != null)
                {
                    var rows = pointRows.GetValueOrDefault(frame) ?? []; n = rows.Length;
                    (owners, patterns, types, systems, dirs, relative, value) = (pointOwners.Pick(rows), pointPatterns.Pick(rows), pointTypes.Pick(rows), pointSystems.Pick(rows), pointDirs.Pick(rows), pointAt.Pick(rows), pointValue.Pick(rows));
                }
                else status = model.FrameObj.GetLoadPoint(frame, ref n, ref owners, ref patterns, ref types,
                    ref systems, ref dirs, ref relative, ref distance, ref value, eItemType.Objects);
                Verify(status, n, $"point loads for {frame}", owners, patterns, types, systems, dirs, relative, value);
                for (int i = 0; i < n; i++)
                {
                    if (selected != null && !selected.Contains(patterns[i])) continue;
                    double t = relative[i];
                    if (types[i] is not (1 or 2) || owners[i] != frame || !double.IsFinite(t + value[i]) || t < 0 || t > 1)
                        throw new InvalidOperationException($"Invalid point load on frame {frame}.");
                    double k = types[i] == 1 ? units.Kilonewtons : units.Kilonewtons * units.Metres;
                    string unit = types[i] == 1 ? "kN" : "kN·m";
                    sheet.Marks.Add(new($"Frame {frame}", X(t), Y(t),
                        $"{patterns[i]} | {Q(value[i] * k)} {unit} | dir {dirs[i]} {systems[i]} | I fraction {Q(t)}"));
                }
            }
            ReadJointLoads(model, units, level => Plan(level), selected);
            sheets.AddRange(levels.Values.OrderByDescending(s => s.LevelMm));
            if (sheets.Count == 0)
                throw new InvalidOperationException("No drawable areas, level frames or joint loads.");
            if (display != model.GetPresentUnits()) throw new InvalidOperationException("ETABS display units changed during extraction.");
            return sheets;
        }

        private static void ReadJointLoads(cSapModel model, GravityUnits units, Func<double, Sheet> plan, IReadOnlySet<string>? selected)
        {
            int count = 0;
            string[] ids = [];
            double[] x = [], y = [], z = [];
            var points = model.PointObj;
            int status = points.GetAllPoints(ref count, ref ids, ref x, ref y, ref z, "Global");
            Verify(status, count, "joint coordinates", ids, x, y, z);
            int all = 0; string[] allOwners = [], allPatterns = [], allSystems = []; int[] allSteps = []; double[] a1 = [], a2 = [], a3 = [], b1 = [], b2 = [], b3 = [];
            // Joints without a load are then skipped without asking for each one.
            var loaded = BulkRead.ByOwner(BulkRead.Enabled ? points.GetLoadForce("All", ref all, ref allOwners, ref allPatterns, ref allSteps, ref allSystems, ref a1, ref a2, ref a3, ref b1, ref b2, ref b3, eItemType.Group) : 1, all, allOwners);
            for (int j = 0; j < count; j++)
            {
                if (loaded != null && !loaded.ContainsKey(ids[j])) continue;
                int n = 0;
                string[] owners = [], patterns = [], systems = [];
                int[] steps = [];
                double[] f1 = [], f2 = [], f3 = [], m1 = [], m2 = [], m3 = [];
                status = points.GetLoadForce(ids[j], ref n, ref owners, ref patterns, ref steps, ref systems,
                    ref f1, ref f2, ref f3, ref m1, ref m2, ref m3, eItemType.Objects);
                Verify(status, n, $"loads for joint {ids[j]}", owners, patterns, steps, systems, f1, f2, f3, m1, m2, m3);
                for (int i = 0; i < n; i++)
                {
                    if (selected != null && !selected.Contains(patterns[i])) continue;
                    if (owners[i] != ids[j] || !double.IsFinite(x[j] + y[j] + z[j]))
                        throw new InvalidOperationException($"Invalid joint load location for {ids[j]}.");
                    double k = units.Kilonewtons, km = k * units.Metres;
                    string label = $"{patterns[i]} | step {steps[i]} {systems[i]} | F1/2/3 ({Q(k*f1[i])}, {Q(k*f2[i])}, {Q(k*f3[i])}) kN" +
                        $" | M1/2/3 ({Q(km*m1[i])}, {Q(km*m2[i])}, {Q(km*m3[i])}) kN·m";
                    plan(Level(z[j] * units.Metres)).Marks.Add(new($"Joint {ids[j]}",
                        x[j] * units.Metres * 1000, y[j] * units.Metres * 1000, label));
                }
            }
        }

        private static string Q(double value) => double.IsFinite(value) ?
            value.ToString("G10", CultureInfo.InvariantCulture) : throw new InvalidOperationException("Non-finite load.");

        // Preserve vertex and member directions because they define local load axes.
        private static string PanelKey(Panel p)=>System.Text.Json.JsonSerializer.Serialize(new{p.Points,p.Loads,p.Opening,p.SetLabels},
            new System.Text.Json.JsonSerializerOptions{IncludeFields=true});
        private static string LineKey(Segment l)=>System.Text.Json.JsonSerializer.Serialize(new{l.X1,l.Y1,l.X2,l.Y2,l.Label});
        private static string MarkKey(Mark m)=>System.Text.Json.JsonSerializer.Serialize(new{m.X,m.Y,m.Label});

        private static bool IsGlobalOnly(Sheet s) =>
            s.Panels.All(p => p.SetLabels.Length == 0 && p.Loads.All(l =>
                l.Direction == 10 || l.Direction == 6 && l.System.Equals("Global", StringComparison.OrdinalIgnoreCase))) &&
            s.Lines.All(l => l.Label.Length == 0 || l.Label.Contains("dir 6 Global", StringComparison.OrdinalIgnoreCase) ||
                l.Label.Contains("dir 10 Global", StringComparison.OrdinalIgnoreCase)) &&
            s.Marks.All(m => m.Label.Contains(" Global |", StringComparison.OrdinalIgnoreCase));

        private static Sheet Canonicalize(Sheet original)
        {
            var sheet = new Sheet(original.Title, original.Panels.OrderBy(PanelKey, StringComparer.Ordinal)
                .ThenBy(p => p.Name, StringComparer.Ordinal).ToArray(), original.LevelMm);
            sheet.Lines.AddRange(original.Lines.OrderBy(LineKey, StringComparer.Ordinal).ThenBy(l => l.Name, StringComparer.Ordinal));
            sheet.Marks.AddRange(original.Marks.OrderBy(MarkKey, StringComparer.Ordinal).ThenBy(m => m.Name, StringComparer.Ordinal));
            return sheet;
        }

        internal static List<List<Sheet>> GroupSheets(List<Sheet> sheets)
        {
            var groups=new List<List<Sheet>>();
            foreach(var original in sheets.Where(s=>s.LevelMm.HasValue))
            {
                var sheet=Canonicalize(original);
                bool Same(Sheet a,Sheet b)=>a.Panels.Select(PanelKey).SequenceEqual(b.Panels.Select(PanelKey))&&
                    a.Lines.Select(LineKey).SequenceEqual(b.Lines.Select(LineKey))&&a.Marks.Select(MarkKey).SequenceEqual(b.Marks.Select(MarkKey));
                var match=IsGlobalOnly(sheet)?groups.FirstOrDefault(g=>g[0].LevelMm.HasValue&&IsGlobalOnly(g[0])&&Same(g[0],sheet)):null;
                if(match==null)groups.Add([sheet]);else match.Add(sheet);
            }
            foreach(var wall in sheets.Where(s=>!s.LevelMm.HasValue))groups.Add([wall]);
            return groups;
        }

        // --- Storey-aware interactive floor grouping API (StructDesk parity + engineering honesty guards) ---

        internal sealed record PageLayout(string Paper = "A4", bool Landscape = true);

        internal enum HatchStyle { ForwardDiag, BackwardDiag, Cross, Horizontal, Vertical, Dots }

        internal sealed record SlabLoadType(
            string Key,
            string LoadSignature,
            string LoadsText,
            string FillHex,
            string StrokeHex,
            string AciColor,
            HatchStyle Hatch,
            int PanelCount,
            string Description = "");

        internal sealed record BeamLoadType(
            string Key,
            string LoadSignature,
            string LoadsText,
            string StrokeHex,
            string AciColor,
            int BeamCount,
            string Description = "");

        internal sealed record RoomAreaOverride(
            string Key,
            string Name,
            string LoadSignature,
            string LoadsText,
            string FillHex,
            string StrokeHex,
            string AciColor,
            HatchStyle Hatch,
            HashSet<string> PanelRefs);

        internal sealed record LoadLegendConfig(
            IReadOnlyList<SlabLoadType> SlabTypes,
            IReadOnlyList<BeamLoadType> BeamTypes,
            IReadOnlyList<RoomAreaOverride> RoomAreas,
            bool ColorAndHatch = true,
            bool ShowPanelKey = true,
            bool ShowLoadValuesInPanel = false);

        private static readonly (string Fill, string Stroke, string Aci, HatchStyle Hatch)[] SlabPalette =
        [
            ("#D6EAF8", "#1F618D", "5",  HatchStyle.ForwardDiag),
            ("#D5F5E3", "#1E8449", "3",  HatchStyle.BackwardDiag),
            ("#FCF3CF", "#B7950B", "2",  HatchStyle.Cross),
            ("#FADBD8", "#A93226", "1",  HatchStyle.Horizontal),
            ("#E8DAEF", "#6C3483", "6",  HatchStyle.Vertical),
            ("#D1F2EB", "#117A65", "4",  HatchStyle.Dots),
            ("#FDEBD0", "#BA4A00", "30", HatchStyle.ForwardDiag),
            ("#D4E6F1", "#21618C", "150",HatchStyle.BackwardDiag),
            ("#E9F7EF", "#196F3D", "92", HatchStyle.Cross),
            ("#F5EEF8", "#5B2C6F", "210",HatchStyle.Horizontal),
            ("#FEF9E7", "#9A7D0A", "50", HatchStyle.Vertical),
            ("#FDEDEC", "#922B21", "10", HatchStyle.Dots)
        ];

        private static readonly (string Stroke, string Aci)[] BeamPalette =
        [
            ("#D97706", "30"),
            ("#B91C1C", "1"),
            ("#0F766E", "4"),
            ("#7C3AED", "6"),
            ("#1D4ED8", "5"),
            ("#4D7C0F", "3"),
            ("#BE185D", "210"),
            ("#92400E", "34")
        ];

        internal static string PanelRefKey(double? levelMm, string panelName) =>
            $"{(levelMm.HasValue ? RoundMm(levelMm.Value) : "WALL")}|{panelName}";

        internal static string PanelLoadSignature(Panel p)
        {
            if (p.Opening) return "";
            var direct = p.Loads
                .OrderBy(l => l.Pattern, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.System, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.Direction)
                .Select(l =>
                {
                    double v = Math.Round(l.Value, 6, MidpointRounding.AwayFromZero);
                    return $"{l.Pattern}:{l.System}:{l.Direction}:{(v == 0 ? 0 : v).ToString("G10", CultureInfo.InvariantCulture)}";
                });
            var sets = p.SetLabels.OrderBy(s => s, StringComparer.Ordinal);
            return string.Join(" | ", direct.Concat(sets));
        }

        internal static string PanelLoadsSummary(Panel p)
        {
            if (p.Opening) return "Opening";
            var parts = p.Loads.Select(l =>
            {
                int idx = l.Label.IndexOf(" | dir", StringComparison.Ordinal);
                return idx > 0 ? l.Label[..idx] : l.Label;
            }).Concat(p.SetLabels).ToArray();
            return parts.Length == 0 ? "No direct load" : string.Join("; ", parts);
        }

        internal static string BeamLoadSignature(Segment l) => l.Label.Trim();

        internal static string BeamLoadsSummary(Segment l)
        {
            if (string.IsNullOrWhiteSpace(l.Label)) return "";
            int idx = l.Label.IndexOf(" | dir", StringComparison.Ordinal);
            return idx > 0 ? l.Label[..idx] : l.Label;
        }

        internal static (string Fill, string Stroke, string Aci, HatchStyle Hatch) RoomPaletteAt(int index) =>
            SlabPalette[(index + 6) % SlabPalette.Length];

        /// <summary>
        /// Classifies all loaded slab panels into S1, S2, ... and loaded level beams into W1, W2, ...
        /// with distinct colors, hatch styles, and optional user-supplied descriptions.
        /// </summary>
        internal static LoadLegendConfig ClassifyLoadTypes(
            IReadOnlyList<FloorPlanRow> floors,
            IReadOnlyDictionary<string, string>? savedDescriptions = null,
            IReadOnlyList<RoomAreaOverride>? roomAreas = null,
            bool colorAndHatch = true,
            bool showPanelKey = true,
            bool showLoadValuesInPanel = false)
        {
            var slabBuckets = new Dictionary<string, (string Summary, int Count)>(StringComparer.Ordinal);
            var beamBuckets = new Dictionary<string, (string Summary, int Count)>(StringComparer.Ordinal);

            foreach (var row in floors)
            {
                foreach (var p in row.Sheet.Panels)
                {
                    if (p.Opening) continue;
                    string sig = PanelLoadSignature(p);
                    if (sig.Length == 0) continue;
                    if (slabBuckets.TryGetValue(sig, out var cur))
                        slabBuckets[sig] = (cur.Summary, cur.Count + 1);
                    else
                        slabBuckets[sig] = (PanelLoadsSummary(p), 1);
                }
                foreach (var l in row.Sheet.Lines)
                {
                    string sig = BeamLoadSignature(l);
                    if (sig.Length == 0) continue;
                    if (beamBuckets.TryGetValue(sig, out var cur))
                        beamBuckets[sig] = (cur.Summary, cur.Count + 1);
                    else
                        beamBuckets[sig] = (BeamLoadsSummary(l), 1);
                }
            }

            var slabTypes = new List<SlabLoadType>();
            int si = 0;
            foreach (var kv in slabBuckets.OrderByDescending(x => x.Value.Count).ThenBy(x => x.Value.Summary, StringComparer.OrdinalIgnoreCase))
            {
                string key = $"S{si + 1}";
                var pal = SlabPalette[si % SlabPalette.Length];
                string desc = "";
                if (savedDescriptions != null)
                {
                    if (!savedDescriptions.TryGetValue("S|" + kv.Key, out desc!))
                        savedDescriptions.TryGetValue("SK|" + key, out desc!);
                }
                slabTypes.Add(new SlabLoadType(key, kv.Key, kv.Value.Summary, pal.Fill, pal.Stroke, pal.Aci, pal.Hatch, kv.Value.Count, desc ?? ""));
                si++;
            }

            var beamTypes = new List<BeamLoadType>();
            int wi = 0;
            foreach (var kv in beamBuckets.OrderByDescending(x => x.Value.Count).ThenBy(x => x.Value.Summary, StringComparer.OrdinalIgnoreCase))
            {
                string key = $"W{wi + 1}";
                var pal = BeamPalette[wi % BeamPalette.Length];
                string desc = "";
                if (savedDescriptions != null)
                {
                    if (!savedDescriptions.TryGetValue("W|" + kv.Key, out desc!))
                        savedDescriptions.TryGetValue("WK|" + key, out desc!);
                }
                beamTypes.Add(new BeamLoadType(key, kv.Key, kv.Value.Summary, pal.Stroke, pal.Aci, kv.Value.Count, desc ?? ""));
                wi++;
            }

            return new LoadLegendConfig(
                slabTypes,
                beamTypes,
                roomAreas?.ToList() ?? [],
                colorAndHatch,
                showPanelKey,
                showLoadValuesInPanel);
        }

        internal static (string Key, string Label, string FillHex, string StrokeHex, string AciColor, HatchStyle Hatch)?
            ResolvePanelStyle(LoadLegendConfig? legend, double? levelMm, Panel panel)
        {
            if (legend == null || panel.Opening) return null;
            string pref = PanelRefKey(levelMm, panel.Name);
            foreach (var room in legend.RoomAreas)
            {
                if (room.PanelRefs.Contains(pref))
                    return (room.Key, room.Name, room.FillHex, room.StrokeHex, room.AciColor, room.Hatch);
            }
            string sig = PanelLoadSignature(panel);
            if (sig.Length == 0) return null;
            var st = legend.SlabTypes.FirstOrDefault(x => x.LoadSignature == sig);
            if (st == null) return null;
            return (st.Key, string.IsNullOrWhiteSpace(st.Description) ? st.Key : st.Description, st.FillHex, st.StrokeHex, st.AciColor, st.Hatch);
        }

        internal static BeamLoadType? ResolveBeamStyle(LoadLegendConfig? legend, Segment line)
        {
            if (legend == null || string.IsNullOrWhiteSpace(line.Label)) return null;
            string sig = BeamLoadSignature(line);
            return legend.BeamTypes.FirstOrDefault(x => x.LoadSignature == sig);
        }

        internal sealed record FloorPlanRow(
            string StoryName,
            double LevelMm,
            Sheet Sheet,
            bool Include,
            string SheetName,
            string Signature,
            bool SupportsAutoGrouping,
            int LoadedPanels,
            int LoadedLines,
            int LoadedMarks)
        {
            public double ElevationM => LevelMm / 1000.0;
            public bool HasLoads => LoadedPanels > 0 || LoadedLines > 0 || LoadedMarks > 0;
            public string LoadSummary => $"{LoadedPanels} panels / {LoadedLines} beams / {LoadedMarks} joints";
        }

        internal sealed record FloorPlanGroup(
            string SheetName,
            IReadOnlyList<FloorPlanRow> Floors,
            bool LoadsMatch,
            string? Warning)
        {
            public double TopLevelMm => Floors.Max(f => f.LevelMm);
            public FloorPlanRow BaseFloor => Floors[0];
        }

        internal sealed record DiagramBundle(
            ReportSource Capture,
            int Omitted,
            IReadOnlyList<FloorPlanRow> Floors,
            IReadOnlyList<Sheet> Walls,
            IReadOnlySet<string>? SelectedPatterns);

        private static string RoundMm(double v)
        {
            double r = Math.Round(v, 0, MidpointRounding.AwayFromZero);
            return (r == 0 ? 0 : r).ToString("0", CultureInfo.InvariantCulture);
        }

        private static string RoundedPanelSig(Panel p)
        {
            string pts = string.Join("|", p.Points.Select(pt => $"{RoundMm(pt.X)},{RoundMm(pt.Y)}"));
            string loads = string.Join("|", p.Loads
                .OrderBy(l => l.Pattern, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.System, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.Direction)
                .Select(l =>
                {
                    double v = Math.Round(l.Value, 6, MidpointRounding.AwayFromZero);
                    return $"{l.Pattern}:{l.System}:{l.Direction}:{(v == 0 ? 0 : v).ToString("G10", CultureInfo.InvariantCulture)}";
                }));
            string sets = string.Join("|", p.SetLabels.OrderBy(x => x, StringComparer.Ordinal));
            return $"{(p.Opening ? "O" : "S")}[{pts}]<{loads}><{sets}>";
        }

        private static string RoundedLineSig(Segment l) =>
            $"L[{RoundMm(l.X1)},{RoundMm(l.Y1)}->{RoundMm(l.X2)},{RoundMm(l.Y2)}]:{l.Label}";

        private static string RoundedMarkSig(Mark m) =>
            $"M[{RoundMm(m.X)},{RoundMm(m.Y)}]:{m.Label}";

        /// <summary>
        /// Computes a geometry+load signature ignoring ETABS object names (1 mm spatial tolerance).
        /// Sets <paramref name="supportsAutoGrouping"/> to false when local-axis loads or shell load sets
        /// prevent safe automatic grouping without manual user review.
        /// </summary>
        internal static string ComputeFloorSignature(Sheet original, out bool supportsAutoGrouping)
        {
            var sheet = Canonicalize(original);
            supportsAutoGrouping = IsGlobalOnly(sheet);
            var parts = new List<string>();
            parts.AddRange(sheet.Panels.Select(RoundedPanelSig).OrderBy(x => x, StringComparer.Ordinal));
            parts.AddRange(sheet.Lines.Select(RoundedLineSig).OrderBy(x => x, StringComparer.Ordinal));
            parts.AddRange(sheet.Marks.Select(RoundedMarkSig).OrderBy(x => x, StringComparer.Ordinal));
            return string.Join(";", parts);
        }

        internal static List<FloorPlanRow> BuildFloorRows(
            IReadOnlyList<Sheet> horizontalSheets,
            IReadOnlyDictionary<double, string>? storyNamesByLevelMm = null)
        {
            var rows = new List<FloorPlanRow>();
            foreach (var raw in horizontalSheets.Where(s => s.LevelMm.HasValue).OrderByDescending(s => s.LevelMm!.Value))
            {
                var sheet = Canonicalize(raw);
                double levelMm = sheet.LevelMm!.Value;
                string story = ResolveStoryName(levelMm, storyNamesByLevelMm) ?? $"Level {N(levelMm / 1000.0)} m";
                string sig = ComputeFloorSignature(sheet, out bool canAuto);
                int loadedPanels = sheet.Panels.Count(p => !p.Opening && (p.Loads.Length > 0 || p.SetLabels.Length > 0));
                int loadedLines = sheet.Lines.Count(l => l.Label.Length > 0);
                int loadedMarks = sheet.Marks.Count;
                rows.Add(new FloorPlanRow(story, levelMm, sheet, true, story, sig, canAuto, loadedPanels, loadedLines, loadedMarks));
            }
            return rows;
        }

        private static string? ResolveStoryName(double levelMm, IReadOnlyDictionary<double, string>? byLevelMm)
        {
            if (byLevelMm == null || byLevelMm.Count == 0) return null;
            if (byLevelMm.TryGetValue(levelMm, out string? exact)) return exact;
            var near = byLevelMm.FirstOrDefault(kv => Math.Abs(kv.Key - levelMm) <= 5.0);
            return string.IsNullOrWhiteSpace(near.Value) ? null : near.Value;
        }

        /// <summary>
        /// Groups consecutive floors (ordered bottom-to-top) that share identical Global-axis geometry &amp; loads
        /// onto one sheet named "TYPICAL FLOOR (&lt;low&gt; TO &lt;high&gt;)".
        /// </summary>
        internal static List<FloorPlanRow> ApplyFindTypicalFloors(IReadOnlyList<FloorPlanRow> rows, out int typicalGroupCount)
        {
            var asc = rows.OrderBy(r => r.LevelMm).ToList();
            var updated = new FloorPlanRow[asc.Count];
            typicalGroupCount = 0;
            int i = 0;
            while (i < asc.Count)
            {
                int j = i;
                while (j + 1 < asc.Count &&
                       asc[i].SupportsAutoGrouping &&
                       asc[j + 1].SupportsAutoGrouping &&
                       asc[i].Signature.Length > 0 &&
                       string.Equals(asc[i].Signature, asc[j + 1].Signature, StringComparison.Ordinal))
                {
                    j++;
                }
                string sheetName = j > i
                    ? $"TYPICAL FLOOR ({asc[i].StoryName} TO {asc[j].StoryName})"
                    : asc[i].StoryName;
                if (j > i) typicalGroupCount++;
                for (int k = i; k <= j; k++)
                    updated[k] = asc[k] with { SheetName = sheetName };
                i = j + 1;
            }
            return updated.OrderByDescending(r => r.LevelMm).ToList();
        }

        /// <summary>
        /// Manually assigns a shared sheet name to selected floors (at least 2).
        /// Sets <paramref name="loadsDiffer"/> when grouped floors do not have identical verified signatures.
        /// </summary>
        internal static List<FloorPlanRow> ApplyGroupSelected(
            IReadOnlyList<FloorPlanRow> rows,
            IReadOnlySet<double> selectedLevelsMm,
            string sheetName,
            out bool loadsDiffer,
            out string baseStoryName)
        {
            if (selectedLevelsMm == null || selectedLevelsMm.Count < 2)
                throw new InvalidOperationException("Select two or more floor rows to group.");
            string trimmed = sheetName?.Trim() ?? "";
            if (trimmed.Length == 0)
                throw new InvalidOperationException("Enter a non-empty sheet name for the grouped floors.");

            var chosen = rows.Where(r => selectedLevelsMm.Contains(r.LevelMm)).OrderBy(r => r.LevelMm).ToList();
            if (chosen.Count < 2)
                throw new InvalidOperationException("At least two matching floor rows must be selected.");

            baseStoryName = chosen[0].StoryName;
            loadsDiffer = chosen.Any(r => !r.SupportsAutoGrouping) ||
                          chosen.Select(r => r.Signature).Distinct(StringComparer.Ordinal).Count() > 1;

            return rows.Select(r => selectedLevelsMm.Contains(r.LevelMm)
                ? r with { SheetName = trimmed, Include = true }
                : r).ToList();
        }

        internal static List<FloorPlanRow> ApplyUngroupAll(IReadOnlyList<FloorPlanRow> rows) =>
            rows.Select(r => r with { SheetName = r.StoryName }).ToList();

        internal static List<FloorPlanGroup> BuildFloorGroups(IReadOnlyList<FloorPlanRow> rows, LoadLegendConfig? legend = null)
        {
            var included = rows.Where(r => r.Include).ToList();
            var groups = new List<FloorPlanGroup>();
            var tagged = legend?.RoomAreas.SelectMany(r => r.PanelRefs).ToHashSet(StringComparer.Ordinal);
            foreach (var grp in included.GroupBy(r => string.IsNullOrWhiteSpace(r.SheetName) ? r.StoryName : r.SheetName.Trim(),
                StringComparer.OrdinalIgnoreCase))
            {
                var ordered = grp.OrderBy(r => r.LevelMm).ToList();
                // A room tag belongs to an exact floor and panel. Never project it onto a typical storey.
                if (ordered.Count > 1 && tagged is { Count: > 0 } &&
                    ordered.Any(f => f.Sheet.Panels.Any(q => tagged.Contains(PanelRefKey(f.LevelMm, q.Name)))))
                {
                    foreach (var floor in ordered) groups.Add(new(floor.StoryName, [floor], true, null));
                    continue;
                }
                bool match = ordered.Count == 1 ||
                             (ordered.All(r => r.SupportsAutoGrouping) &&
                              ordered.Select(r => r.Signature).Distinct(StringComparer.Ordinal).Count() == 1);
                string? warning = match
                    ? null
                    : $"MANUAL GROUP — LOADS OR LOCAL AXES DIFFER ACROSS STOREYS ({string.Join(", ", ordered.Select(f => f.StoryName))}); drawn from lowest floor ({ordered[0].StoryName}). Verify each level independently.";
                groups.Add(new FloorPlanGroup(grp.Key, ordered, match, warning));
            }
            return groups.OrderByDescending(g => g.TopLevelMm).ToList();
        }

        private static Dictionary<double, string> TryReadStoryNames(cSapModel model)
        {
            var map = new Dictionary<double, string>();
            try
            {
                var units = GravityUnits.From(model.GetPresentUnits());
                int count = 0;
                double baseZ = 0;
                string[] names = [], similar = [];
                double[] z = [], heights = [], spliceHeight = [];
                bool[] master = [], splice = [];
                int[] colours = [];
                if (model.Story.GetStories_2(ref baseZ, ref count, ref names, ref z, ref heights, ref master,
                    ref similar, ref splice, ref spliceHeight, ref colours) == 0 && count > 0 &&
                    names?.Length == count && z?.Length == count)
                {
                    for (int i = 0; i < count; i++)
                    {
                        if (!string.IsNullOrWhiteSpace(names[i]) && double.IsFinite(z[i]))
                            map.TryAdd(Level(z[i] * units.Metres), names[i]);
                    }
                }
            }
            catch
            {
                // Fallback gracefully to elevation labels on minimal fixtures without GetStories_2.
            }
            return map;
        }

        internal static DiagramBundle ReadBundle(cSapModel model, IReadOnlySet<string>? selected = null)
        {
            var capture = ReportSource.Read(model);
            var sheets = ReadSheets(model, out int omitted, selected);
            var storyMap = TryReadStoryNames(model);
            if (capture != ReportSource.Read(model))
                throw new InvalidOperationException("Model source changed during diagram capture.");

            var floorRows = BuildFloorRows(sheets.Where(s => s.LevelMm.HasValue).ToList(), storyMap);
            var walls = sheets.Where(s => !s.LevelMm.HasValue).ToList();
            return new DiagramBundle(capture, omitted, floorRows, walls, selected);
        }

        internal sealed record SheetSet(
            List<(string Title, List<Sheet> Sheets, bool LoadsMatch, string? Warning)> Groups,
            Dictionary<double, PlanUnderlay> Images, Dictionary<double, CadPreviewUnderlay> Cad,
            CadUnderlay.Registration? Reviewed);

        // Split typical floors when a calibrated overlay belongs to one storey only.
        internal static SheetSet PrepareSheets(DiagramBundle bundle, IReadOnlyList<FloorPlanRow> floorRows,
            bool includeWalls, IReadOnlyList<PlanUnderlay>? underlays, IReadOnlyList<CadPreviewUnderlay>? cad,
            Func<IReadOnlyDictionary<double, IReadOnlyCollection<CadUnderlay.Point>>, CadUnderlay.Registration>? review,
            LoadLegendConfig? legend = null)
        {
            if (review != null && cad?.Count > 0)
                throw new InvalidDataException("Choose reviewed CAD OR visual preview; do not combine duplicate underlays.");

            var groups = BuildFloorGroups(floorRows, legend);
            var walls = includeWalls ? bundle.Walls : [];
            if (groups.Count == 0 && walls.Count == 0)
                throw new InvalidOperationException("Tick at least one floor or include wall elevations before exporting.");

            var allSheets = floorRows.Select(r => r.Sheet).Concat(bundle.Walls).ToList();
            var reviewed = Overlay(allSheets, review);
            var overlays = (underlays ?? []).ToDictionary(u => u.LevelMm);
            var cadOverlays = (cad ?? []).ToDictionary(u => u.LevelMm);
            if (overlays.Keys.Concat(cadOverlays.Keys).Any(level => !allSheets.Any(s => s.LevelMm == level)))
                throw new InvalidDataException("An underlay storey has no matching plan level.");

            var renderGroups = new List<(string Title, List<Sheet> Sheets, bool LoadsMatch, string? Warning)>();
            foreach (var g in groups)
            {
                bool hasOverlay = g.Floors.Any(f => overlays.ContainsKey(f.LevelMm) || cadOverlays.ContainsKey(f.LevelMm) || (reviewed != null && f.LevelMm == reviewed.LevelMm));
                if (hasOverlay && g.Floors.Count > 1)
                {
                    foreach (var f in g.Floors.OrderByDescending(x => x.LevelMm))
                        renderGroups.Add(($"{f.StoryName} | EL {N(f.ElevationM)} m", [f.Sheet], true, null));
                }
                else
                {
                    string title = g.Floors.Count == 1
                        ? $"{g.SheetName} | EL {N(g.Floors[0].ElevationM)} m"
                        : $"{g.SheetName} | Storeys: {string.Join(", ", g.Floors.Select(f => $"{f.StoryName} ({N(f.ElevationM)} m)"))}";
                    renderGroups.Add((title, g.Floors.Select(f => f.Sheet).ToList(), g.LoadsMatch, g.Warning));
                }
            }
            foreach (var wall in walls)
                renderGroups.Add((wall.Title, [wall], true, null));

            return new SheetSet(renderGroups, overlays, cadOverlays, reviewed);
        }

        internal static string BuildDxfFromBundle(
            DiagramBundle bundle,
            IReadOnlyList<FloorPlanRow> floorRows,
            bool includeWalls = true,
            IReadOnlyList<CadPreviewUnderlay>? cad = null,
            Func<IReadOnlyDictionary<double, IReadOnlyCollection<CadUnderlay.Point>>, CadUnderlay.Registration>? review = null,
            LoadLegendConfig? legend = null)
        {
            var set = PrepareSheets(bundle, floorRows, includeWalls, null, cad, review, legend);
            return RenderDxfGroups(bundle.Capture, bundle.Omitted, bundle.SelectedPatterns, set.Groups, set.Cad, cad, set.Reviewed, legend);
        }

        internal static string BuildPrintSheetsFromBundle(
            DiagramBundle bundle,
            IReadOnlyList<FloorPlanRow> floorRows,
            bool includeWalls = true,
            PageLayout? page = null,
            ReportHeader? titleBlock = null,
            IReadOnlyList<PlanUnderlay>? underlays = null,
            IReadOnlyList<CadPreviewUnderlay>? cad = null,
            Func<IReadOnlyDictionary<double, IReadOnlyCollection<CadUnderlay.Point>>, CadUnderlay.Registration>? review = null,
            LoadLegendConfig? legend = null)
        {
            var set = PrepareSheets(bundle, floorRows, includeWalls, underlays, cad, review, legend);
            return RenderPrintGroups(bundle.Capture, bundle.Omitted, bundle.SelectedPatterns, set.Groups, page ?? new PageLayout(),
                titleBlock, set.Images, set.Cad, set.Reviewed, legend);
        }

        private static string GroupTitle(List<Sheet> group)=>group.Count==1?group[0].Title:
            "TYPICAL PLAN | Levels (m) "+string.Join(", ",group.Select(s=>N(s.LevelMm!.Value/1000)));
        internal static string ObjectNames(List<Sheet> group, Func<Sheet, string?> name, bool loadsMatch = true)
        {
            if (group.Count == 1 || !loadsMatch) return name(group[0]) ?? "";
            return string.Join(" / ", group.Select(s => N(s.LevelMm!.Value / 1000) + " m: " + (name(s) ?? "")));
        }

        public static string BuildDxf(cSapModel model, out int omitted, IReadOnlySet<string>? selected = null,
            IReadOnlyList<CadPreviewUnderlay>? cad = null, Func<IReadOnlyDictionary<double,IReadOnlyCollection<CadUnderlay.Point>>,CadUnderlay.Registration>? review = null)
        {
            var capture = ReportSource.Read(model);
            var sheets = ReadSheets(model, out omitted, selected);
            if(review!=null && cad?.Count>0)throw new InvalidDataException("Choose reviewed CAD OR visual preview; do not combine duplicate underlays.");
            var reviewed=Overlay(sheets,review);
            if(capture!=ReportSource.Read(model)) throw new InvalidOperationException("Model source changed during diagram capture.");
            var overlays=(cad??[]).ToDictionary(c=>c.LevelMm);
            if(overlays.Keys.Any(level=>!sheets.Any(s=>s.LevelMm==level)))throw new InvalidDataException("DXF underlay has no matching plan level.");
            var groups=GroupSheets(sheets).SelectMany(g=>g.Any(s=>s.LevelMm.HasValue&&(overlays.ContainsKey(s.LevelMm.Value)||reviewed!=null&&s.LevelMm==reviewed.LevelMm))
                ?g.Select(s=>new List<Sheet>{s}):new[]{g})
                .OrderBy(g=>sheets.FindIndex(s=>s.Title==g[0].Title))
                .Select(g=>(GroupTitle(g), g, true, (string?)null))
                .ToList();
            return RenderDxfGroups(capture, omitted, selected, groups, overlays, cad, reviewed);
        }

        private static string RenderDxfGroups(
            ReportSource capture,
            int omitted,
            IReadOnlySet<string>? selected,
            IReadOnlyList<(string Title, List<Sheet> Sheets, bool LoadsMatch, string? Warning)> groups,
            Dictionary<double, CadPreviewUnderlay> overlays,
            IReadOnlyList<CadPreviewUnderlay>? cad,
            CadUnderlay.Registration? reviewed,
            LoadLegendConfig? legend = null)
        {
            var dxf = new StringBuilder();
            AddHeader(dxf);
            AddLayers(dxf, cad, reviewed!=null, legend);
            Pair(dxf, 0, "SECTION"); Pair(dxf, 2, "ENTITIES");
            double rowY = 0;
            foreach (var (groupTitle, group, loadsMatch, warning) in groups)
            {
                var sheet=group[0];
                bool wall = sheet.LevelMm is null;
                var overlay=sheet.LevelMm is double level&&overlays.TryGetValue(level,out var c)?c:null;
                var points = WithOverlay(sheet,reviewed).Concat(overlay?.Paths.SelectMany(p=>p.Points)??[]).ToArray();
                if (points.Length == 0) continue;
                double shiftX = -points.Min(p => p.X);
                double shiftY = rowY - points.Min(p => p.Y);
                double scheduleX = points.Max(p => p.X) + shiftX + 500;
                double lineY = rowY;
                if (!string.IsNullOrWhiteSpace(warning)) { AddText(dxf, warning, scheduleX, lineY, 150, "TITLE"); lineY += 250; }
                foreach(var l in OverlayLines(sheet,reviewed))
                {
                    Pair(dxf,0,"LINE"); Pair(dxf,100,"AcDbEntity"); Pair(dxf,8,"CAD_UNDERLAY_REVIEW");
                    Pair(dxf,100,"AcDbLine");
                    Pair(dxf,10,N(l.A.X+shiftX)); Pair(dxf,20,N(l.A.Y+shiftY));
                    Pair(dxf,11,N(l.B.X+shiftX)); Pair(dxf,21,N(l.B.Y+shiftY));
                }
                if(reviewed!=null&&sheet.LevelMm==reviewed.LevelMm){AddText(dxf,reviewed.Basis,scheduleX,lineY,150,"TITLE");lineY+=250;}
                if(overlay!=null)
                {
                    foreach(var path in overlay.Paths)
                    {
                        var pts=path.Points;
                        for(int j=0;j<pts.Length-(path.Closed?0:1);j++)
                        {
                            var a=pts[j];var b=pts[(j+1)%pts.Length];
                            Pair(dxf,0,"LINE");Pair(dxf,100,"AcDbEntity");Pair(dxf,8,CadPreviewUnderlay.LayerName(path.Layer));Pair(dxf,100,"AcDbLine");
                            Pair(dxf,10,N(a.X+shiftX));Pair(dxf,20,N(a.Y+shiftY));Pair(dxf,11,N(b.X+shiftX));Pair(dxf,21,N(b.Y+shiftY));
                        }
                    }
                    AddText(dxf,$"CAD VISUAL PREVIEW NOT CHECKED {overlay.Name} | source units {overlay.Units} | layer names mapped below",scheduleX,lineY,150,"TITLE");lineY+=250;
                    foreach(string layer in overlay.Paths.Select(p=>p.Layer).Distinct())
                    {AddText(dxf,$"{CadPreviewUnderlay.LayerName(layer)} = {layer}",scheduleX,lineY,150,"TITLE");lineY+=250;}
                }
                for(int pi=0;pi<sheet.Panels.Length;pi++)
                {
                    var panel=sheet.Panels[pi];
                    var pStyle = !wall ? ResolvePanelStyle(legend, sheet.LevelMm, panel) : null;
                    string panelLayer = panel.Opening ? "OPENING" : wall ? "WALL" :
                        (pStyle != null && legend!.ColorAndHatch ? $"SLAB_{pStyle.Value.Key}" : "FLOOR");
                    AddPolyline(dxf, panel.Points.Select(p => (p.X + shiftX, p.Y + shiftY)), panelLayer);
                    if (!wall)
                    {
                        string tagText = pStyle != null && legend!.ShowPanelKey
                            ? (pStyle.Value.Label == pStyle.Value.Key ? pStyle.Value.Key : $"{pStyle.Value.Key} ({pStyle.Value.Label})")
                            : panel.Name;
                        AddText(dxf, tagText, panel.Points.Average(p => p.X) + shiftX,
                            panel.Points.Average(p => p.Y) + shiftY, 180, "LOADTEXT");
                    }
                    foreach (var load in panel.Labels(selected != null))
                    {
                        AddText(dxf, wall ? load : $"{ObjectNames(group, s => pi < s.Panels.Length ? s.Panels[pi].Name : null, loadsMatch)} | {load}", scheduleX, lineY, 150, "LOADTEXT");
                        lineY += 250;
                    }
                }
                for(int li=0;li<sheet.Lines.Count;li++)
                {
                    var line=sheet.Lines[li];
                    bool loaded = line.Label.Length > 0;
                    var bStyle = loaded ? ResolveBeamStyle(legend, line) : null;
                    string lineLayer = !loaded ? "FRAME" :
                        (bStyle != null && legend!.ColorAndHatch ? $"WALL_LOAD_{bStyle.Key}" : "LINELOAD");
                    Pair(dxf, 0, "LINE"); Pair(dxf, 100, "AcDbEntity"); Pair(dxf, 8, lineLayer);
                    Pair(dxf, 100, "AcDbLine");
                    Pair(dxf, 10, N(line.X1 + shiftX)); Pair(dxf, 20, N(line.Y1 + shiftY));
                    Pair(dxf, 11, N(line.X2 + shiftX)); Pair(dxf, 21, N(line.Y2 + shiftY));
                    if (!loaded) continue;
                    string bTag = bStyle != null && legend!.ShowPanelKey ? bStyle.Key : line.Name;
                    AddText(dxf, bTag, (line.X1 + line.X2) / 2 + shiftX, (line.Y1 + line.Y2) / 2 + shiftY, 130, lineLayer);
                    AddText(dxf, ObjectNames(group, s => li < s.Lines.Count ? s.Lines[li].Name : null, loadsMatch) + " | " + line.Label, scheduleX, lineY, 150, "LOADTEXT");
                    lineY += 250;
                }
                foreach (var markGroup in sheet.Marks.GroupBy(m => (m.Name, m.X, m.Y)))
                {
                    double x = markGroup.Key.X + shiftX, y = markGroup.Key.Y + shiftY;
                    Pair(dxf, 0, "CIRCLE"); Pair(dxf, 100, "AcDbEntity"); Pair(dxf, 8, "POINTLOAD");
                    Pair(dxf, 100, "AcDbCircle");
                    Pair(dxf, 10, N(x)); Pair(dxf, 20, N(y)); Pair(dxf, 40, "70");
                    AddText(dxf, markGroup.Key.Name, x + 90, y - 180, 130, "POINTLOAD");
                    foreach (var mark in markGroup)
                    {
                        int mi=sheet.Marks.IndexOf(mark);
                        AddText(dxf, ObjectNames(group, s => mi < s.Marks.Count ? s.Marks[mi].Name : null, loadsMatch) + " | " + mark.Label, scheduleX, lineY, 150, "LOADTEXT");
                        lineY += 250;
                    }
                }
                rowY = Math.Max(points.Max(p => p.Y) + shiftY, lineY) + 700;
                AddText(dxf, groupTitle, 0, rowY, 300, "TITLE");
                rowY += 1100;
            }

            if (legend != null && (legend.SlabTypes.Count > 0 || legend.RoomAreas.Count > 0 || legend.BeamTypes.Count > 0))
            {
                AddText(dxf, "LOAD TYPE & ROOM-TAG LEGEND", 0, rowY += 350, 240, "TITLE");
                foreach (var st in legend.SlabTypes)
                    AddText(dxf, $"SLAB {st.Key} | {(string.IsNullOrWhiteSpace(st.Description) ? "Floor load type" : st.Description)} | {st.LoadsText} | {st.PanelCount} panel(s)", 0, rowY += 260, 160, $"SLAB_{st.Key}");
                foreach (var rm in legend.RoomAreas)
                    AddText(dxf, $"ROOM {rm.Key} | {rm.Name} | {rm.LoadsText} | {rm.PanelRefs.Count} panel(s)", 0, rowY += 260, 160, $"SLAB_{rm.Key}");
                foreach (var bt in legend.BeamTypes)
                    AddText(dxf, $"WALL/BEAM {bt.Key} | {(string.IsNullOrWhiteSpace(bt.Description) ? "Line load type" : bt.Description)} | {bt.LoadsText} | {bt.BeamCount} beam(s)", 0, rowY += 260, 160, $"WALL_LOAD_{bt.Key}");
                rowY += 300;
            }

            AddText(dxf, "NOT FOR CONSTRUCTION - assignment diagram, not load path or structural analysis", 0, rowY += 400, 200, "TITLE");
            AddText(dxf, $"ETABS {capture.Version} | model {capture.Path} | units {capture.Units} | captured {DateTimeOffset.UtcNow:O}", 0, rowY += 400, 160, "TITLE");
            AddText(dxf, $"Saved SHA256 {capture.DiskSha256} | lock {capture.Locked} | unsaved state not certified", 0, rowY += 400, 160, "TITLE");
            AddText(dxf, "Sheets translated for printing; not aligned to a common CAD origin. Wall opening net area not verified.", 0, rowY += 400, 160, "TITLE");
            AddText(dxf, $"UNIFORM AREA, LEVEL FRAME AND JOINT LOADS | drawing in mm | unsupported areas omitted: {omitted}",
                0, rowY, 250, "TITLE");
            AddText(dxf, DiagramLoadSets.Scope, 0, rowY += 400, 160, "TITLE");
            if (selected != null)
                foreach (var pattern in selected.Order())
                    AddText(dxf, $"Selected pattern | {pattern}", 0, rowY += 400, 180, "TITLE");
            Pair(dxf, 0, "ENDSEC");
            Pair(dxf, 0, "EOF");
            return dxf.ToString();
        }

        public static string BuildPrintSheets(cSapModel model, out int omitted, IReadOnlySet<string>? selected = null,
            IReadOnlyList<PlanUnderlay>? underlays=null,IReadOnlyList<CadPreviewUnderlay>? cad=null, Func<IReadOnlyDictionary<double,IReadOnlyCollection<CadUnderlay.Point>>,CadUnderlay.Registration>? review=null)
        {
            var capture = ReportSource.Read(model);
            var sheets = ReadSheets(model, out omitted, selected);
            if(review!=null && cad?.Count>0)throw new InvalidDataException("Choose reviewed CAD OR visual preview; do not combine duplicate underlays.");
            var reviewed=Overlay(sheets,review);
            if(capture!=ReportSource.Read(model)) throw new InvalidOperationException("Model source changed during diagram capture.");
            var groups=GroupSheets(sheets);
            var overlays=(underlays??[]).ToDictionary(u=>u.LevelMm);
            var cadOverlays=(cad??[]).ToDictionary(u=>u.LevelMm);
            if(overlays.Keys.Concat(cadOverlays.Keys).Any(level=>!sheets.Any(s=>s.LevelMm==level)))
                throw new InvalidDataException("An underlay storey has no matching plan level.");
            // Separate sheets when a plan has an underlay, even if their structural loads match.
            groups=groups.SelectMany(g=>g.Any(s=>s.LevelMm.HasValue&&(overlays.ContainsKey(s.LevelMm.Value)||cadOverlays.ContainsKey(s.LevelMm.Value)||reviewed!=null&&s.LevelMm==reviewed.LevelMm))
                ?g.Select(s=>new List<Sheet>{s}):new[]{g}).ToList();
            var renderGroups = groups.Select(g => (GroupTitle(g), g, true, (string?)null)).ToList();
            return RenderPrintGroups(capture, omitted, selected, renderGroups, new PageLayout("A4", true), null, overlays, cadOverlays, reviewed);
        }

        private static string RenderPrintGroups(
            ReportSource capture,
            int omitted,
            IReadOnlySet<string>? selected,
            IReadOnlyList<(string Title, List<Sheet> Sheets, bool LoadsMatch, string? Warning)> groups,
            PageLayout page,
            ReportHeader? titleBlock,
            Dictionary<double, PlanUnderlay> overlays,
            Dictionary<double, CadPreviewUnderlay> cadOverlays,
            CadUnderlay.Registration? reviewed,
            LoadLegendConfig? legend = null)
        {
            string pageCss = ReportPageLayout.CssPageRule(page.Paper, page.Landscape, 12.0);
            var html = new StringBuilder($$$"""
                <!doctype html><html lang="en"><meta charset="utf-8"><title>ETABS loading diagrams</title>
                <style>
                body{margin:auto;max-width:1050px;background:#e7edf2;color:#18324a;font:14px/1.4 Arial,sans-serif}
                button{margin:1rem 0;padding:.75rem 1rem;background:#145179;color:white;border:0;cursor:pointer}
                section{background:white;padding:2rem;margin-bottom:1rem;overflow-wrap:anywhere}
                .tb{display:flex;justify-content:space-between;align-items:center;border:1px solid #b2c3d0;padding:.6rem .9rem;margin-bottom:.8rem;background:#f7fafc;font-size:12px}
                .warn{border-left:4px solid #c27803;background:#fff8e7;padding:.6rem .9rem;margin:.6rem 0;color:#723b13;font-weight:bold}
                .legend-title{margin:.8rem 0 .3rem;font-size:1em;color:#173b70}
                .swatch{display:inline-block;width:36px;height:18px;vertical-align:middle;border:1px solid #18324a}
                h1{margin:0;font-size:1.4em}small{color:#436276}svg.plan{width:100%;height:360px;margin:1rem 0}
                polygon{stroke:#17527a;fill:#f1f7fc;fill-opacity:.35;stroke-width:1.3}text{fill:#123952;font:bold 13px Arial}
                polygon.opening{fill:white;stroke:#a43b43;stroke-dasharray:6 3}
                table{width:100%;border-collapse:collapse;margin-bottom:.8rem}th,td{padding:.4em;text-align:left;border-bottom:1px solid #b2c3d0}
                th{border-top:2px solid #17527a}tr{break-inside:avoid}thead{display:table-header-group}
                {{{pageCss}}}
                @media print{body{background:white;font-size:10pt}button{display:none}section{margin:0;padding:0}
                section+section{break-before:page}svg.plan{height:90mm;break-inside:avoid}}
                </style><body><button onclick="window.print()">Print / Save as PDF</button>
                """);
            static string H(string text) => WebUtility.HtmlEncode(text);
            for (int i = 0; i < groups.Count; i++)
            {
                var (title, group, loadsMatch, warning) = groups[i];
                var sheet = group[0];
                html.Append($"<section><small>ETABS / LOADING DIAGRAMS &nbsp; {i + 1} of {groups.Count} &nbsp; ({H(ReportPageLayout.NormalizePaper(page.Paper))} {(page.Landscape ? "Landscape" : "Portrait")})</small>");
                if (titleBlock != null)
                {
                    html.Append("<div class='tb'><div>");
                    if (titleBlock.Logo is { } logo)
                        html.Append($"<img style='max-height:42px;margin-right:10px;vertical-align:middle' alt='{H(logo.Caption)}' src='{logo.DataUri}'/>");
                    if (!string.IsNullOrWhiteSpace(titleBlock.Company))
                        html.Append($"<strong>{H(titleBlock.Company)}</strong>");
                    html.Append("</div><div>");
                    var meta = new List<string>();
                    if (!string.IsNullOrWhiteSpace(titleBlock.Project)) meta.Add($"Project: {titleBlock.Project}");
                    if (!string.IsNullOrWhiteSpace(titleBlock.Client)) meta.Add($"Client: {titleBlock.Client}");
                    if (!string.IsNullOrWhiteSpace(titleBlock.Reference)) meta.Add($"Ref: {titleBlock.Reference}");
                    if (!string.IsNullOrWhiteSpace(titleBlock.Revision)) meta.Add($"Rev: {titleBlock.Revision}");
                    if (!string.IsNullOrWhiteSpace(titleBlock.Author)) meta.Add($"By: {titleBlock.Author}");
                    html.Append(H(string.Join("  |  ", meta)));
                    html.Append("</div></div>");
                }
                html.Append($"<h1>{H(title)}</h1>");
                if (!string.IsNullOrWhiteSpace(warning))
                    html.Append($"<div class='warn'>{H(warning)}</div>");
                if (selected != null)
                    html.Append($"<b>Selected patterns · {string.Join(", ", selected.Order().Select(H))}</b>");
                html.Append($"<p>Unsupported areas omitted across model: {omitted}. ")
                    .Append("Dashed outlines show openings. Amber lines show distributed loads on level frames. Red dots mark concentrated loads. ")
                    .Append("Frame and joint signs follow the listed ETABS axes. Self-weight, sloping frames and other assignments are excluded. Wall openings may be separate sheets; net wall area and load totals NOT CHECKED.</p>")
                    .Append($"<p>{H(DiagramLoadSets.Scope)}</p>")
                    .Append($"<p><b>NOT FOR CONSTRUCTION.</b> ETABS {H(capture.Version)}; model {H(capture.Path)}; units {H(capture.Units)}; captured {DateTimeOffset.UtcNow:O}; lock {capture.Locked}; saved SHA256 {H(capture.DiskSha256)}. Unsaved state not certified. Assignment display only.</p>");
                var overlay=sheet.LevelMm.HasValue?overlays.GetValueOrDefault(sheet.LevelMm.Value):null;
                var cadOverlay=sheet.LevelMm.HasValue?cadOverlays.GetValueOrDefault(sheet.LevelMm.Value):null;
                if(overlay!=null)html.Append($"<p>Architectural underlay · {H(overlay.Name)} · calibrated using two points. Verify alignment.</p>");
                if(cadOverlay!=null)html.Append($"<p>CAD underlay VISUAL PREVIEW NOT CHECKED · {H(cadOverlay.Name)} · {H(cadOverlay.Units)} · layers {H(string.Join(", ",cadOverlay.Paths.Select(p=>p.Layer).Distinct()))}. Verify alignment. Arcs sampled at 5°.</p>");
                if(reviewed!=null&&sheet.LevelMm==reviewed.LevelMm)html.Append($"<p>{H(reviewed.Basis)}</p>");
                AddSvg(html, sheet, overlay, cadOverlay, reviewed, legend, i);
                if (legend != null && sheet.LevelMm.HasValue)
                    AppendHtmlLegend(html, sheet, legend, i);
                if (sheet.Panels.Length > 0)
                {
                    html.Append("<table><thead><tr><th>Mark</th><th>ETABS area")
                        .Append(group.Count > 1 && loadsMatch ? " by level (m)" : "")
                        .Append("</th><th>Uniform assignments and named load-set rows</th></tr></thead><tbody>");
                    for (int j = 0; j < sheet.Panels.Length; j++)
                    {
                        IEnumerable<string> names = group.Count > 1 && loadsMatch
                            ? group.Select(s => N(s.LevelMm!.Value / 1000) + " m → " + H(s.Panels[j].Name))
                            : [H(sheet.Panels[j].Name)];
                        html.Append($"<tr><td>{j + 1}</td><td>{string.Join("<br>", names)}</td>")
                            .Append($"<td>{string.Join("<br>", sheet.Panels[j].Labels(selected != null).Select(H))}</td></tr>");
                    }
                    html.Append("</tbody></table>");
                }
                if (sheet.Lines.Any(l => l.Label.Length > 0))
                {
                    html.Append("<table><thead><tr><th>Frame</th><th>Distributed force or moment • start to end</th></tr></thead><tbody>");
                    for(int j=0;j<sheet.Lines.Count;j++)
                        if(sheet.Lines[j].Label.Length>0)
                            html.Append($"<tr><td>{H(ObjectNames(group, s => j < s.Lines.Count ? s.Lines[j].Name : null, loadsMatch))}</td><td>{H(sheet.Lines[j].Label)}</td></tr>");
                    html.Append("</tbody></table>");
                }
                if (sheet.Marks.Count > 0)
                {
                    html.Append("<table><thead><tr><th>Object</th><th>Concentrated force or moment</th></tr></thead><tbody>");
                    for(int j=0;j<sheet.Marks.Count;j++)
                        html.Append($"<tr><td>{H(ObjectNames(group, s => j < s.Marks.Count ? s.Marks[j].Name : null, loadsMatch))}</td><td>{H(sheet.Marks[j].Label)}</td></tr>");
                    html.Append("</tbody></table>");
                }
                html.Append("</section>");
            }
            return html.Append("</body></html>").ToString();
        }

        private static string SvgHatchPattern(string id, string fillHex, string strokeHex, HatchStyle hatch)
        {
            string lines = hatch switch
            {
                HatchStyle.ForwardDiag => $"<path d='M0,8 L8,0 M-2,2 L2,-2 M6,10 L10,6' stroke='{strokeHex}' stroke-width='1' opacity='.55'/>",
                HatchStyle.BackwardDiag => $"<path d='M0,0 L8,8 M-2,6 L2,10 M6,-2 L10,2' stroke='{strokeHex}' stroke-width='1' opacity='.55'/>",
                HatchStyle.Cross => $"<path d='M0,8 L8,0 M0,0 L8,8' stroke='{strokeHex}' stroke-width='.9' opacity='.48'/>",
                HatchStyle.Horizontal => $"<path d='M0,4 L8,4' stroke='{strokeHex}' stroke-width='1' opacity='.52'/>",
                HatchStyle.Vertical => $"<path d='M4,0 L4,8' stroke='{strokeHex}' stroke-width='1' opacity='.52'/>",
                _ => $"<circle cx='4' cy='4' r='1.3' fill='{strokeHex}' opacity='.55'/>"
            };
            return $"<pattern id='{id}' width='8' height='8' patternUnits='userSpaceOnUse'><rect width='8' height='8' fill='{fillHex}'/>{lines}</pattern>";
        }

        private static void AppendHtmlLegend(StringBuilder html, Sheet sheet, LoadLegendConfig legend, int sheetIndex)
        {
            static string H(string s) => WebUtility.HtmlEncode(s);
            var usedSlabs = new HashSet<string>(StringComparer.Ordinal);
            var usedRooms = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in sheet.Panels)
            {
                var st = ResolvePanelStyle(legend, sheet.LevelMm, p);
                if (st == null) continue;
                if (legend.RoomAreas.Any(r => r.Key == st.Value.Key)) usedRooms.Add(st.Value.Key);
                else usedSlabs.Add(st.Value.Key);
            }
            var usedBeams = new HashSet<string>(StringComparer.Ordinal);
            foreach (var l in sheet.Lines)
            {
                var bt = ResolveBeamStyle(legend, l);
                if (bt != null) usedBeams.Add(bt.Key);
            }
            if (usedSlabs.Count == 0 && usedRooms.Count == 0 && usedBeams.Count == 0) return;

            html.Append("<h3 class='legend-title'>Floor &amp; Wall Load Legend</h3>")
                .Append("<table><thead><tr><th style='width:58px'>Hatch</th><th style='width:68px'>Key</th><th>Room / Load Description</th><th>Assigned Loads</th><th style='width:72px'>Count</th></tr></thead><tbody>");

            foreach (var st in legend.SlabTypes.Where(s => usedSlabs.Contains(s.Key)))
            {
                string patId = $"sw_{sheetIndex}_{st.Key}";
                string swatch = $"<svg class='swatch' viewBox='0 0 36 18'><defs>{SvgHatchPattern(patId, st.FillHex, st.StrokeHex, st.Hatch)}</defs><rect width='36' height='18' fill='url(#{patId})' stroke='{st.StrokeHex}' stroke-width='1.5'/></svg>";
                string desc = string.IsNullOrWhiteSpace(st.Description) ? "Floor slab loading" : st.Description;
                html.Append($"<tr><td>{swatch}</td><td><strong>{H(st.Key)}</strong></td><td>{H(desc)}</td><td>{H(st.LoadsText)}</td><td>{st.PanelCount}</td></tr>");
            }
            foreach (var rm in legend.RoomAreas.Where(r => usedRooms.Contains(r.Key)))
            {
                string patId = $"sw_{sheetIndex}_{rm.Key}";
                string swatch = $"<svg class='swatch' viewBox='0 0 36 18'><defs>{SvgHatchPattern(patId, rm.FillHex, rm.StrokeHex, rm.Hatch)}</defs><rect width='36' height='18' fill='url(#{patId})' stroke='{rm.StrokeHex}' stroke-width='1.5'/></svg>";
                html.Append($"<tr><td>{swatch}</td><td><strong>{H(rm.Key)}</strong></td><td>{H(rm.Name)} (room area)</td><td>{H(rm.LoadsText)}</td><td>{rm.PanelRefs.Count}</td></tr>");
            }
            foreach (var bt in legend.BeamTypes.Where(b => usedBeams.Contains(b.Key)))
            {
                string swatch = $"<svg class='swatch' viewBox='0 0 36 18'><line x1='2' y1='9' x2='34' y2='9' stroke='{bt.StrokeHex}' stroke-width='4'/></svg>";
                string desc = string.IsNullOrWhiteSpace(bt.Description) ? "Beam / wall line load" : bt.Description;
                html.Append($"<tr><td>{swatch}</td><td><strong>{H(bt.Key)}</strong></td><td>{H(desc)}</td><td>{H(bt.LoadsText)}</td><td>{bt.BeamCount}</td></tr>");
            }
            html.Append("</tbody></table>");
        }

        private static void AddSvg(StringBuilder html, Sheet sheet, PlanUnderlay? underlay = null, CadPreviewUnderlay? cad = null,
            CadUnderlay.Registration? reviewed = null, LoadLegendConfig? legend = null, int sheetIndex = 0)
        {
            var points = WithOverlay(sheet,reviewed).Concat(cad?.Paths.SelectMany(p=>p.Points)??[]).ToArray();
            double left = points.Min(p => p.X), top = points.Max(p => p.Y);
            double width = points.Max(p => p.X) - left, height = top - points.Min(p => p.Y);
            // A level with only one straight beam or one loaded joint may have a zero extent.
            double scale = Math.Min(890 / Math.Max(width, 1), 300 / Math.Max(height, 1));
            double X(double x) => 480 + (x - left - width / 2) * scale;
            double Y(double y) => 180 + (top - y - height / 2) * scale;
            html.Append("<svg class='plan' role='img' viewBox='0 0 960 360'><title>")
                .Append(WebUtility.HtmlEncode(sheet.Title)).Append("</title>");
            if (legend != null && legend.ColorAndHatch && sheet.LevelMm.HasValue)
            {
                html.Append("<defs>");
                foreach (var st in legend.SlabTypes)
                    html.Append(SvgHatchPattern($"p_{sheetIndex}_{st.Key}", st.FillHex, st.StrokeHex, st.Hatch));
                foreach (var rm in legend.RoomAreas)
                    html.Append(SvgHatchPattern($"p_{sheetIndex}_{rm.Key}", rm.FillHex, rm.StrokeHex, rm.Hatch));
                html.Append("</defs>");
            }
            if(underlay!=null)
            {
                var (a,b,tx,ty)=underlay.Transform();
                // Image pixels run downwards; the plan coordinate system runs upwards.
                string V(double n)=>n.ToString("R",CultureInfo.InvariantCulture);
                html.Append($"<image width='{underlay.Width}' height='{underlay.Height}' opacity='.65' "+
                    $"transform='matrix({V(scale*a)} {V(-scale*b)} {V(scale*b)} {V(scale*a)} {V(X(tx))} {V(Y(ty))})' "+
                    $"href='data:image/png;base64,{Convert.ToBase64String(underlay.Png)}'/>");
            }
            if(cad!=null)
                foreach(var path in cad.Paths)
                {
                    html.Append("<polyline fill='none' stroke='#16838b' stroke-width='1' points='");
                    foreach(var p in path.Points)html.Append($"{N(X(p.X))},{N(Y(p.Y))} ");
                    if(path.Closed){var p=path.Points[0];html.Append($"{N(X(p.X))},{N(Y(p.Y))}");}
                    html.Append("'/>");
                }
            foreach(var l in OverlayLines(sheet,reviewed))
                html.Append($"<line class='cad-underlay' x1='{N(X(l.A.X))}' y1='{N(Y(l.A.Y))}' x2='{N(X(l.B.X))}' y2='{N(Y(l.B.Y))}' stroke='#76838b' stroke-width='1' stroke-dasharray='3 2' opacity='.7'/>");
            foreach (var panel in sheet.Panels)
            {
                var pStyle = sheet.LevelMm.HasValue ? ResolvePanelStyle(legend, sheet.LevelMm, panel) : null;
                if (panel.Opening)
                    html.Append("<polygon class='opening' points='");
                else if (pStyle != null && legend!.ColorAndHatch)
                    html.Append($"<polygon style='fill:url(#p_{sheetIndex}_{pStyle.Value.Key});fill-opacity:.85;stroke:{pStyle.Value.StrokeHex};stroke-width:1.4' points='");
                else
                    html.Append("<polygon points='");
                foreach (var p in panel.Points) html.Append($"{N(X(p.X))},{N(Y(p.Y))} ");
                html.Append("'/>");
            }
            foreach (var line in sheet.Lines.OrderBy(l => l.Label.Length))
            {
                bool loaded = line.Label.Length > 0;
                var bStyle = loaded ? ResolveBeamStyle(legend, line) : null;
                string stroke = !loaded ? "#668192" : (bStyle != null && legend!.ColorAndHatch ? bStyle.StrokeHex : "#d97706");
                string style = loaded ? $"stroke='{stroke}' stroke-width='3.2'" : $"stroke='{stroke}' stroke-width='1'";
                html.Append($"<line x1='{N(X(line.X1))}' y1='{N(Y(line.Y1))}' x2='{N(X(line.X2))}' y2='{N(Y(line.Y2))}' {style}/>");
                if (loaded)
                {
                    string lbl = bStyle != null && legend!.ShowPanelKey ? bStyle.Key : line.Name;
                    html.Append($"<text x='{N(X((line.X1 + line.X2) / 2))}' y='{N(Y((line.Y1 + line.Y2) / 2) - 4)}'>{WebUtility.HtmlEncode(lbl)}</text>");
                }
            }
            foreach (var p in sheet.Marks.Select(m => (m.Name, m.X, m.Y)).Distinct())
            {
                double x = X(p.X), y = Y(p.Y);
                string anchor = x > 480 ? "end" : "start";
                html.Append($"<circle cx='{N(x)}' cy='{N(y)}' r='4' fill='#b42137'/>")
                    .Append($"<text text-anchor='{anchor}' x='{N(x)}' y='{N(y + 18)}'>{WebUtility.HtmlEncode(p.Name)}</text>");
            }
            for (int i = 0; i < sheet.Panels.Length; i++)
            {
                var panel = sheet.Panels[i];
                var corners = panel.Points;
                var pStyle = sheet.LevelMm.HasValue ? ResolvePanelStyle(legend, sheet.LevelMm, panel) : null;
                string txt = pStyle != null && legend != null && legend.ShowPanelKey
                    ? pStyle.Value.Key
                    : (i + 1).ToString(CultureInfo.InvariantCulture);
                double cx = X(corners.Average(p => p.X));
                double cy = Y(corners.Average(p => p.Y));
                html.Append($"<text text-anchor='middle' x='{N(cx)}' y='{N(cy + 4)}'>{WebUtility.HtmlEncode(txt)}</text>");
                if (pStyle != null && legend != null && legend.ShowLoadValuesInPanel)
                {
                    string val = PanelLoadsSummary(panel);
                    html.Append($"<text text-anchor='middle' style='font-size:9px;font-weight:normal' x='{N(cx)}' y='{N(cy + 16)}'>{WebUtility.HtmlEncode(val)}</text>");
                }
            }
            html.Append("</svg>");
        }

        /// <summary>Areas that carry a uniform load, or null when ETABS did not answer for the whole model.</summary>
        private static HashSet<string>? AllAreaLoads(cSapModel model)
        {
            if (!BulkRead.Enabled) return null;
            int n = 0; string[] areas = [], patterns = [], systems = []; int[] directions = []; double[] values = [];
            return BulkRead.ByOwner(model.AreaObj.GetLoadUniform("All", ref n, ref areas, ref patterns, ref systems, ref directions, ref values, eItemType.Group), n, areas)?.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private static Assignment[] ReadLoads(cSapModel model, string name, GravityUnits units, IReadOnlySet<string>? selected, HashSet<string>? loaded)
        {
            if (loaded != null && !loaded.Contains(name)) return [];
            int count = 0;
            string[] areas = [], patterns = [], systems = [];
            int[] directions = [];
            double[] values = [];
            int ret = model.AreaObj.GetLoadUniform(name, ref count, ref areas, ref patterns,
                ref systems, ref directions, ref values);
            if (ret == 0 && count == 0) return [];
            if (ret != 0 || count < 0 || areas?.Length != count || patterns?.Length != count ||
                systems?.Length != count || directions?.Length != count || values?.Length != count)
                throw new InvalidOperationException($"Cannot read uniform area loads for '{name}' (code {ret}).");

            var loads = new Assignment[count];
            for (int i = 0; i < count; i++)
            {
                if (!string.Equals(areas[i], name, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Unexpected area object in load results for '{name}'.");
                double pressure = units.Pressure(values[i]);
                if (!double.IsFinite(pressure))
                    throw new InvalidOperationException($"Non-finite area load on '{name}'.");
                double downward = units.Downward(values[i], directions[i], systems[i]);
                string load = double.IsFinite(downward)
                    ? $"{patterns[i]}: {downward.ToString("G10", CultureInfo.InvariantCulture)} kPa (down +)"
                    : $"{patterns[i]}: {pressure.ToString("G10", CultureInfo.InvariantCulture)} kPa";
                loads[i] = new Assignment(patterns[i], systems[i], directions[i], values[i],
                    $"{load} | dir {directions[i]} {systems[i]}", downward);
            }
            return selected == null ? loads : loads.Where(l => selected.Contains(l.Pattern)).ToArray();
        }

        private static void AddHeader(StringBuilder dxf)
        {
            Pair(dxf, 0, "SECTION"); Pair(dxf, 2, "HEADER");
            Pair(dxf, 9, "$ACADVER"); Pair(dxf, 1, "AC1021");
            Pair(dxf, 9, "$INSUNITS"); Pair(dxf, 70, "4");
            Pair(dxf, 0, "ENDSEC");
        }

        private static void AddLayers(StringBuilder dxf, IReadOnlyList<CadPreviewUnderlay>? cad = null, bool reviewed = false, LoadLegendConfig? legend = null)
        {
            Pair(dxf, 0, "SECTION"); Pair(dxf, 2, "TABLES");
            var cadLayers=(cad??[]).SelectMany(c=>c.Paths).Select(p=>CadPreviewUnderlay.LayerName(p.Layer)).Distinct().ToArray();
            var extraLayers = new List<(string Name, string Aci)>();
            if (legend != null)
            {
                foreach (var st in legend.SlabTypes) extraLayers.Add(($"SLAB_{st.Key}", st.AciColor));
                foreach (var rm in legend.RoomAreas) extraLayers.Add(($"SLAB_{rm.Key}", rm.AciColor));
                foreach (var bt in legend.BeamTypes) extraLayers.Add(($"WALL_LOAD_{bt.Key}", bt.AciColor));
            }
            Pair(dxf, 0, "TABLE"); Pair(dxf, 2, "LAYER"); Pair(dxf, 100, "AcDbSymbolTable"); Pair(dxf, 70, (9+cadLayers.Length+extraLayers.Count+(reviewed?1:0)).ToString(CultureInfo.InvariantCulture));
            if(reviewed)AddLayer(dxf,"CAD_UNDERLAY_REVIEW","8");
            AddLayer(dxf, "FRAME", "9");
            AddLayer(dxf, "LINELOAD", "30");
            AddLayer(dxf, "OPENING", "6");
            AddLayer(dxf, "POINTLOAD", "1");
            AddLayer(dxf, "0", "7");
            AddLayer(dxf, "FLOOR", "8");
            AddLayer(dxf, "WALL", "4");
            AddLayer(dxf, "TITLE", "2");
            AddLayer(dxf, "LOADTEXT", "3");
            foreach(string layer in cadLayers)AddLayer(dxf,layer,"4");
            foreach(var (name, aci) in extraLayers) AddLayer(dxf, name, aci);
            Pair(dxf, 0, "ENDTAB"); Pair(dxf, 0, "ENDSEC");
        }

        private static void AddLayer(StringBuilder dxf, string name, string color)
        {
            Pair(dxf, 0, "LAYER");
            Pair(dxf, 100, "AcDbSymbolTableRecord");
            Pair(dxf, 100, "AcDbLayerTableRecord");
            Pair(dxf, 2, name); Pair(dxf, 70, "0"); Pair(dxf, 62, color); Pair(dxf, 6, "CONTINUOUS");
        }

        private static void AddPolyline(StringBuilder dxf, IEnumerable<(double X, double Y)> source, string layer)
        {
            var points = source.ToArray();
            Pair(dxf, 0, "LWPOLYLINE"); Pair(dxf, 100, "AcDbEntity"); Pair(dxf, 8, layer);
            Pair(dxf, 100, "AcDbPolyline"); Pair(dxf, 90, points.Length.ToString(CultureInfo.InvariantCulture));
            Pair(dxf, 70, "1");
            foreach (var point in points) { Pair(dxf, 10, N(point.X)); Pair(dxf, 20, N(point.Y)); }
        }

        private static void AddText(StringBuilder dxf, string text, double x, double y, double height, string layer)
        {
            Pair(dxf, 0, "TEXT"); Pair(dxf, 100, "AcDbEntity"); Pair(dxf, 8, layer);
            Pair(dxf, 100, "AcDbText"); Pair(dxf, 10, N(x)); Pair(dxf, 20, N(y)); Pair(dxf, 30, "0");
            Pair(dxf, 40, N(height)); Pair(dxf, 1, SafeText(text)); Pair(dxf, 50, "0");
            Pair(dxf, 100, "AcDbText");
        }

        private static void Pair(StringBuilder dxf, int code, string value) =>
            dxf.Append(code.ToString(CultureInfo.InvariantCulture)).Append('\n').Append(value).Append('\n');

        private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        private static string SafeText(string text) => new string(text
            .Select(c => char.IsControl(c) || c == '\\' ? ' ' : c).ToArray()).Trim();
    }
}
