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
        private sealed record Assignment(string Pattern, string System, int Direction, double Value, string Label);
        private sealed record Panel(string Name, (double X, double Y)[] Points, Assignment[] Loads)
        {
            public IEnumerable<string> Labels => Loads.Select(l => l.Label).DefaultIfEmpty("No uniform area loads");
        }
        private sealed record Sheet(string Title, Panel[] Panels, double? LevelMm = null);

        private static List<Sheet> ReadSheets(cSapModel model, out int omitted)
        {
            omitted = 0;
            var units = GravityUnits.From(model.GetPresentUnits());
            var geometry = new GeometricTopologyAnalyzer(model, units);
            int count = 0;
            string[] names = [];
            int ret = model.AreaObj.GetNameList(ref count, ref names);
            if (ret != 0 || names is null || names.Length != count)
                throw new InvalidOperationException($"Cannot verify ETABS area list (code {ret}).");

            var sheets = new List<Sheet>();
            var floors = new List<(double LevelMm, Panel Panel)>();
            foreach (string name in names)
            {
                bool opening = false;
                if (model.AreaObj.GetOpening(name, ref opening) != 0)
                    throw new InvalidOperationException($"Cannot read opening status for '{name}'.");
                if (opening) { omitted++; continue; }

                int n = 0;
                string[] ids = [];
                if (model.AreaObj.GetPoints(name, ref n, ref ids) != 0 || n < 3 || ids?.Length != n)
                    throw new InvalidOperationException($"Cannot read corners for '{name}'.");
                var points = Array.ConvertAll(ids, geometry.ReadPoint);
                if (points.Max(p => p.Z) - points.Min(p => p.Z) < 0.0001)
                {
                    var level = Math.Round(points.Average(p => p.Z) * 1000, MidpointRounding.AwayFromZero);
                    floors.Add((level, new Panel(name, points.Select(p => (p.X * 1000, p.Y * 1000)).ToArray(),
                        ReadLoads(model, name, units))));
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
                    ReadLoads(model, name, units));
                sheets.Add(new Sheet($"WALL {name} | left to right XY (m) ({N(left.X)}, {N(left.Y)}) to ({N(b.X)}, {N(b.Y)}) | base {N(baseZ)} m", [wall]));
            }
            if (omitted == count)
                throw new InvalidOperationException("No horizontal or vertical area objects were found.");

            foreach (var floor in floors.GroupBy(p => p.LevelMm).OrderByDescending(g => g.Key))
                sheets.Add(new Sheet($"PLAN | LEVEL {N(floor.Key / 1000)} m",
                    floor.Select(f => f.Panel).OrderBy(p => p.Points[0]).ToArray(), floor.Key));
            return sheets;
        }

        public static string BuildDxf(cSapModel model, out int omitted)
        {
            var sheets = ReadSheets(model, out omitted);
            var dxf = new StringBuilder();
            AddHeader(dxf);
            AddLayers(dxf);
            Pair(dxf, 0, "SECTION"); Pair(dxf, 2, "ENTITIES");
            double rowY = 0;
            foreach (var sheet in sheets)
            {
                bool wall = sheet.LevelMm is null;
                var points = sheet.Panels.SelectMany(p => p.Points).ToArray();
                double shiftX = -points.Min(p => p.X);
                double shiftY = rowY - points.Min(p => p.Y);
                double scheduleX = points.Max(p => p.X) + shiftX + 500;
                double lineY = rowY;
                foreach (var panel in sheet.Panels)
                {
                    AddPolyline(dxf, panel.Points.Select(p => (p.X + shiftX, p.Y + shiftY)), wall ? "WALL" : "FLOOR");
                    if (!wall)
                        AddText(dxf, panel.Name, panel.Points.Average(p => p.X) + shiftX,
                            panel.Points.Average(p => p.Y) + shiftY, 180, "LOADTEXT");
                    foreach (var load in panel.Labels)
                    {
                        AddText(dxf, wall ? load : $"{panel.Name} | {load}", scheduleX, lineY, 150, "LOADTEXT");
                        lineY += 250;
                    }
                }
                rowY = Math.Max(points.Max(p => p.Y) + shiftY, lineY) + 700;
                AddText(dxf, sheet.Title, 0, rowY, 300, "TITLE");
                rowY += 1100;
            }

            AddText(dxf, $"DIRECT UNIFORM AREA LOADS ONLY | drawing in mm | openings and unsupported areas omitted: {omitted}",
                0, rowY, 250, "TITLE");
            Pair(dxf, 0, "ENDSEC");
            Pair(dxf, 0, "EOF");
            return dxf.ToString();
        }

        public static string BuildPrintSheets(cSapModel model, out int omitted)
        {
            var sheets = ReadSheets(model, out omitted);
            var groups = new List<List<Sheet>>();
            foreach (var sheet in sheets.Where(s => s.LevelMm.HasValue))
            {
                // Only compare identical panel and vertex order. Local axes can differ even with matching XY.
                var match = groups.FirstOrDefault(g => g[0].Panels.Length == sheet.Panels.Length &&
                    g[0].Panels.Zip(sheet.Panels).All(pair =>
                        pair.First.Points.SequenceEqual(pair.Second.Points) &&
                        pair.First.Loads.SequenceEqual(pair.Second.Loads) &&
                        pair.First.Loads.All(l => l.Direction == 10 || l.Direction == 6 && l.System == "Global")));
                if (match == null) groups.Add([sheet]);
                else match.Add(sheet);
            }
            foreach (var wall in sheets.Where(s => !s.LevelMm.HasValue)) groups.Add([wall]);

            var html = new StringBuilder("""
                <!doctype html><html lang="en"><meta charset="utf-8"><title>ETABS area loads</title>
                <style>
                body{margin:auto;max-width:1050px;background:#e7edf2;color:#18324a;font:14px/1.4 Arial,sans-serif}
                button{margin:1rem 0;padding:.75rem 1rem;background:#145179;color:white;border:0;cursor:pointer}
                section{background:white;padding:2rem;margin-bottom:1rem;overflow-wrap:anywhere}
                h1{margin:0;font-size:1.4em}small{color:#436276}svg{width:100%;height:360px;margin:1rem 0}
                polygon{stroke:#17527a;fill:#f1f7fc;stroke-width:1.3}text{fill:#123952;font:bold 13px Arial}
                table{width:100%;border-collapse:collapse}th,td{padding:.4em;text-align:left;border-bottom:1px solid #b2c3d0}
                th{border-top:2px solid #17527a}tr{break-inside:avoid}thead{display:table-header-group}
                @page{size:A4 landscape;margin:12mm}
                @media print{body{background:white;font-size:10pt}button{display:none}section{margin:0;padding:0}
                section+section{break-before:page}svg{height:90mm;break-inside:avoid}}
                </style><body><button onclick="window.print()">Print / Save as PDF</button>
                """);
            static string H(string text) => WebUtility.HtmlEncode(text);
            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                var sheet = group[0];
                var title = group.Count == 1 ? sheet.Title : "TYPICAL PLAN | Levels (m) " +
                    string.Join(", ", group.Select(s => N(s.LevelMm!.Value / 1000)));
                html.Append($"<section><small>ETABS / DIRECT UNIFORM AREA LOADS &nbsp; {i + 1} of {groups.Count}</small>")
                    .Append($"<h1>{H(title)}</h1><p>Openings and unsupported areas omitted across model: {omitted}. ")
                    .Append("Other load types and self-weight are excluded. Diagram not to scale.</p>");
                AddSvg(html, sheet);
                html.Append("<table><thead><tr><th>Mark</th><th>ETABS area")
                    .Append(group.Count > 1 ? " by level (m)" : "")
                    .Append("</th><th>Uniform assignments · kPa</th></tr></thead><tbody>");
                for (int j = 0; j < sheet.Panels.Length; j++)
                {
                    var names = group.Select(s => (group.Count == 1 ? "" : N(s.LevelMm!.Value / 1000) + " m → ") +
                        H(s.Panels[j].Name));
                    html.Append($"<tr><td>{j + 1}</td><td>{string.Join("<br>", names)}</td>")
                        .Append($"<td>{string.Join("<br>", sheet.Panels[j].Labels.Select(H))}</td></tr>");
                }
                html.Append("</tbody></table></section>");
            }
            return html.Append("</body></html>").ToString();
        }

        private static void AddSvg(StringBuilder html, Sheet sheet)
        {
            var points = sheet.Panels.SelectMany(p => p.Points).ToArray();
            double left = points.Min(p => p.X), top = points.Max(p => p.Y);
            double width = points.Max(p => p.X) - left, height = top - points.Min(p => p.Y);
            if (width <= 0 || height <= 0) throw new InvalidOperationException($"Empty diagram for {sheet.Title}.");
            double scale = Math.Min(930 / width, 335 / height);
            double X(double x) => 480 + (x - left - width / 2) * scale;
            double Y(double y) => 180 + (top - y - height / 2) * scale;
            html.Append("<svg role='img' viewBox='0 0 960 360'><title>")
                .Append(WebUtility.HtmlEncode(sheet.Title)).Append("</title>");
            foreach (var panel in sheet.Panels)
            {
                html.Append("<polygon points='");
                foreach (var p in panel.Points) html.Append($"{N(X(p.X))},{N(Y(p.Y))} ");
                html.Append("'/>");
            }
            for (int i = 0; i < sheet.Panels.Length; i++)
            {
                var corners = sheet.Panels[i].Points;
                html.Append($"<text text-anchor='middle' x='{N(X(corners.Average(p => p.X)))}' ")
                    .Append($"y='{N(Y(corners.Average(p => p.Y)) + 4)}'>{i + 1}</text>");
            }
            html.Append("</svg>");
        }

        private static Assignment[] ReadLoads(cSapModel model, string name, GravityUnits units)
        {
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
                    $"{load} | dir {directions[i]} {systems[i]}");
            }
            return loads;
        }

        private static void AddHeader(StringBuilder dxf)
        {
            Pair(dxf, 0, "SECTION"); Pair(dxf, 2, "HEADER");
            Pair(dxf, 9, "$ACADVER"); Pair(dxf, 1, "AC1021");
            Pair(dxf, 9, "$INSUNITS"); Pair(dxf, 70, "4");
            Pair(dxf, 0, "ENDSEC");
        }

        private static void AddLayers(StringBuilder dxf)
        {
            Pair(dxf, 0, "SECTION"); Pair(dxf, 2, "TABLES");
            Pair(dxf, 0, "TABLE"); Pair(dxf, 2, "LAYER"); Pair(dxf, 100, "AcDbSymbolTable"); Pair(dxf, 70, "5");
            AddLayer(dxf, "0", "7");
            AddLayer(dxf, "FLOOR", "8");
            AddLayer(dxf, "WALL", "4");
            AddLayer(dxf, "TITLE", "2");
            AddLayer(dxf, "LOADTEXT", "3");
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
