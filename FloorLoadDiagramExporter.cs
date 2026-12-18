using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using ETABSv1;
using Joint = CSiNET8PluginExample1.GeometricTopologyAnalyzer.Point;

namespace CSiNET8PluginExample1
{
    internal static class FloorLoadDiagramExporter
    {
        private sealed record Panel(string Name, Joint[] Points,
            double ElevationM, IReadOnlyList<string> Loads);

        public static string BuildDxf(cSapModel model, out int omitted)
        {
            omitted = 0;
            var units = GravityUnits.From(model.GetPresentUnits());
            var geometry = new GeometricTopologyAnalyzer(model, units);
            int count = 0;
            string[] names = [];
            int ret = model.AreaObj.GetNameList(ref count, ref names);
            if (ret != 0 || names is null || names.Length != count)
                throw new InvalidOperationException($"Cannot verify ETABS area list (code {ret}).");

            var dxf = new StringBuilder();
            AddHeader(dxf);
            AddLayers(dxf);
            Pair(dxf, 0, "SECTION"); Pair(dxf, 2, "ENTITIES");

            double rowY = 0;
            var panels = new List<Panel>();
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
                    panels.Add(new Panel(name, points, points.Average(p => p.Z), ReadLoads(model, name, units)));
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
                double height = (points.Max(p => p.Z) - baseZ) * 1000;
                double start = Along(left);
                AddPolyline(dxf, points.Select(p => ((Along(p) - start) * 1000, (p.Z - baseZ) * 1000 + rowY)), "WALL");
                var loads = ReadLoads(model, name, units);
                double x = (span - start) * 1000 + 500;
                for (int i = 0; i < loads.Count; i++)
                    AddText(dxf, loads[i], x, rowY + i * 250, 150, "LOADTEXT");
                rowY += Math.Max(height, loads.Count * 250) + 500;
                AddText(dxf, $"WALL {name} | left to right XY (m) ({N(left.X)}, {N(left.Y)}) to ({N(b.X)}, {N(b.Y)}) | base {N(baseZ)} m",
                    0, rowY, 220, "TITLE");
                rowY += 1100;
            }
            if (omitted == count)
                throw new InvalidOperationException("No horizontal or vertical area objects were found.");

            foreach (var level in panels.GroupBy(p => Math.Round(p.ElevationM * 1000,
                         MidpointRounding.AwayFromZero)).OrderByDescending(g => g.Key))
            {
                var items = level.ToArray();
                double minX = items.SelectMany(p => p.Points).Min(p => p.X) * 1000;
                double minY = items.SelectMany(p => p.Points).Min(p => p.Y) * 1000;
                double maxY = items.SelectMany(p => p.Points).Max(p => p.Y) * 1000;
                double shiftX = -minX;
                double shiftY = rowY - minY;

                double scheduleX = items.SelectMany(p => p.Points).Max(p => p.X) * 1000 + shiftX + 500;
                double lineY = rowY;
                foreach (var panel in items)
                {
                    AddPolyline(dxf, panel.Points.Select(p => (p.X * 1000 + shiftX, p.Y * 1000 + shiftY)), "FLOOR");
                    double labelX = panel.Points.Average(p => p.X) * 1000 + shiftX;
                    double labelY = panel.Points.Average(p => p.Y) * 1000 + shiftY;
                    AddText(dxf, panel.Name, labelX, labelY, 180, "LOADTEXT");
                    foreach (var load in panel.Loads)
                    {
                        AddText(dxf, $"{panel.Name} | {load}", scheduleX, lineY, 150, "LOADTEXT");
                        lineY += 250;
                    }
                }
                rowY = Math.Max(rowY + maxY - minY, lineY) + 700;
                AddText(dxf, $"PLAN | LEVEL {N(level.Key / 1000.0)} m", 0, rowY, 300, "TITLE");
                rowY += 1100;
            }

            AddText(dxf, $"DIRECT UNIFORM AREA LOADS ONLY | drawing in mm | openings and unsupported areas omitted: {omitted}",
                0, rowY, 250, "TITLE");
            Pair(dxf, 0, "ENDSEC");
            Pair(dxf, 0, "EOF");
            return dxf.ToString();
        }

        private static IReadOnlyList<string> ReadLoads(cSapModel model, string name, GravityUnits units)
        {
            int count = 0;
            string[] areas = [], patterns = [], systems = [];
            int[] directions = [];
            double[] values = [];
            int ret = model.AreaObj.GetLoadUniform(name, ref count, ref areas, ref patterns,
                ref systems, ref directions, ref values);
            if (ret == 0 && count == 0) return ["No uniform area loads"];
            if (ret != 0 || count < 0 || areas?.Length != count || patterns?.Length != count ||
                systems?.Length != count || directions?.Length != count || values?.Length != count)
                throw new InvalidOperationException($"Cannot read uniform area loads for '{name}' (code {ret}).");

            var labels = new List<string>(count);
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
                labels.Add($"{load} | dir {directions[i]} {systems[i]}");
            }
            return labels;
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
