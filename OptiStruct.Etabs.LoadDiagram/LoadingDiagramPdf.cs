using System.Globalization;
using static CSiNET8PluginExample1.FloorLoadDiagramExporter;

namespace CSiNET8PluginExample1;

internal static class LoadingDiagramPdf
{
    private const string Navy = "#16324C", Teal = "#006C71", Muted = "#405D71", Line = "#B9CCD5",
        Rust = "#913C14", Light = "#ECF4F6", White = "#FFFFFF";

    internal static int Save(string destination, DiagramBundle bundle, IReadOnlyList<FloorPlanRow> rows,
        bool includeWalls, PageLayout page, ReportHeader? header = null, IReadOnlyList<PlanUnderlay>? images = null,
        IReadOnlyList<CadPreviewUnderlay>? cad = null,
        Func<IReadOnlyDictionary<double, IReadOnlyCollection<CadUnderlay.Point>>, CadUnderlay.Registration>? review = null,
        LoadLegendConfig? legend = null, bool includeSchedule = false, bool compareNamedSets = false)
    {
        var sheets = PrepareSheets(bundle, rows, includeWalls, images, cad, review, legend);
        var pdf = new SheetPdf(page.Paper, page.Landscape);
        var source = bundle.Capture;
        double margin = 25, width = pdf.Width - margin * 2, bottom = pdf.Height - 58;
        double size = Math.Clamp(Math.Min(pdf.Width, pdf.Height) / 81, 8.3, 13), lead = size * 1.27;
        string patterns = bundle.SelectedPatterns == null ? "All load patterns" :
            "Selected patterns: " + string.Join(", ", bundle.SelectedPatterns.Order(StringComparer.Ordinal));
        var timestamp = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

        for (int index = 0; index < sheets.Groups.Count; index++)
        {
            var (title, group, match, warning) = sheets.Groups[index];
            var sheet = group[0];
            var underlay = sheet.LevelMm is double level ? sheets.Images.GetValueOrDefault(level) : null;
            var tracing = sheet.LevelMm is double z ? sheets.Cad.GetValueOrDefault(z) : null;
            var registration = sheet.LevelMm.HasValue && sheets.Reviewed?.LevelMm == sheet.LevelMm ? sheets.Reviewed : null;
            double y = 0, tableX = margin, tableWidth = width;
            string section = "";
            bool alternate = false;
            bool summary = index == 0 && includeSchedule && rows.Count(f => f.Include) > 1;

            void Page(bool continuation)
            {
                if (index != 0 || continuation) pdf.NewPage();
                if (continuation) { tableX = margin; tableWidth = width; }
                pdf.Rect(margin, margin - 5, width, 2.5, Teal);
                string tag = summary ? "SCHEDULE" : (sheet.LevelMm.HasValue ? "FLOOR PLAN" : "WALL ELEVATION") + $"     /     LD-{index + 1:00}";
                pdf.Text($"ETABS   /   LOADING DIAGRAMS     ·     {tag}" +
                    (continuation ? "    /    CONTINUED" : ""), margin, margin + 3, size, Teal, true, width * .72);
                string sheetCount = summary ? "OVERVIEW" : $"SHEET {index + 1} OF {sheets.Groups.Count}";
                pdf.Text($"{sheetCount}    /    PAGE {pdf.Number}", margin + width * .74, margin + 3, size, Muted, true, width * .26);
                y = margin + 6 + lead;
                double reserve = 0;
                if (header is { ShowLogoInHeader: true, Logo: { } logo })
                {
                    double k = Math.Min(29d / logo.Height, Math.Min(width * .22, header.LogoWidthCm * 10 * SheetPdf.PointsPerMm) / logo.Width);
                    reserve = logo.Width * k + 8;
                    pdf.Png(logo.Bytes(), logo.Width, logo.Height, logo.Width * k, 0, 0, logo.Height * k,
                        margin + width - reserve + 8, y, false);
                }
                pdf.Text(summary ? "Load schedule for selected floors" : title, margin, y, size * 1.75, Navy, true, width - reserve);
                y += lead * 1.6;
                if (header != null)
                {
                    string Project(string key, string value) => string.IsNullOrWhiteSpace(value) ? "" : key + value;
                    var items = new[] { header.Company, header.Project, Project("Client ", header.Client),
                        Project("Ref ", header.Reference), Project("Rev ", header.Revision), Project("By ", header.Author),
                        Project("Checked ", header.CheckedBy), Project("Approval field ", header.ApprovedBy) };
                    pdf.Text(string.Join("   /   ", items.Where(t => !string.IsNullOrWhiteSpace(t))), margin, y, size, Muted, true, width - reserve);
                    y += lead + 1;
                }
                if (reserve > 0) y = Math.Max(y, margin + lead + 38);
                pdf.Text(patterns, margin, y, size, Teal, true, width);
                y += lead + 4;
                if (!summary && warning != null)
                {
                    foreach (string row in SheetPdf.Wrap(warning, width - 12, size, true))
                    {
                        pdf.Rect(margin, y, width, lead + 3, "#FFF0DC");
                        pdf.Text(row, margin + 6, y + 1, size, Rust, true);
                        y += lead + 3;
                    }
                    y += 4;
                }
                if (bottom - y < lead * 7) throw new InvalidDataException("The group description is too long for the page. Split the group or select larger paper.");
                pdf.Line(margin, bottom + 6, margin + width, bottom + 6, Line);
                pdf.Text("NOT FOR CONSTRUCTION    /    ASSIGNMENTS ONLY", margin, bottom + 11, 8, Rust, true, width * .51);
                pdf.Text($"{ReportPageLayout.NormalizePaper(page.Paper)}   ·   {(page.Landscape ? "Landscape" : "Portrait")}   /   ETABS {source.Version}   /   {source.Units}   /   {timestamp}",
                    margin + width * .52, bottom + 11, 7.7, Muted, false, width * .48);
                pdf.Text($"Model: {source.Path}    /    Locked: {source.Locked}    /    Saved SHA256: {source.DiskSha256}",
                    margin, bottom + 23, 7.3, Muted, false, width);
                pdf.Text($"Unsaved state not certified. Unsupported areas omitted across model: {bundle.Omitted}. Self-weight, sloping frames and other assignments excluded.",
                    margin, bottom + 34, 7.3, Muted, false, width);
            }

            void Heading(string label)
            {
                section = label;
                if (y + (lead + 5) * 2 > bottom) Page(true);
                pdf.Rect(tableX, y, tableWidth, lead + 6, Navy);
                pdf.Text(section, tableX + 6, y + 3, size, White, true, tableWidth - 12);
                y += lead + 6;
                alternate = false;
            }

            void Row(string key, string description, string? swatch = null, HatchStyle? style = null, string? fill = null)
            {
                double keyWidth = tableWidth * .28;
                double pad = swatch == null ? 6 : 34;
                var keys = SheetPdf.Wrap(key, keyWidth - pad - 6, size, true).ToArray();
                var detail = SheetPdf.Wrap(description, tableWidth - keyWidth - 12, size).ToArray();
                for (int i = 0; i < Math.Max(keys.Length, detail.Length); i++)
                {
                    if (y + lead + 5 > bottom) { Page(true); Heading(section); }
                    if (alternate) pdf.Rect(tableX, y, tableWidth, lead + 5, Light);
                    if (i == 0 && swatch != null)
                    {
                        double x = tableX + 6;
                        if (style == null) pdf.Line(x, y + lead / 2 + 2, x + 21, y + lead / 2 + 2, swatch, 2.5);
                        else PaintPanel(pdf, [(x,y+2), (x+21,y+2), (x+21,y+lead+2), (x,y+lead+2)], fill, swatch, style, false);
                    }
                    if (i < keys.Length) pdf.Text(keys[i], tableX + pad, y + 2, size, Navy, true);
                    if (i < detail.Length) pdf.Text(detail[i], tableX + keyWidth + 6, y + 2, size, Navy);
                    y += lead + 5;
                }
                pdf.Line(tableX, y, tableX + tableWidth, y, Line, .35);
                alternate = !alternate;
            }

            if (summary)
            {
                Page(false);
                var floors = rows.Where(f => f.Include).OrderByDescending(f => f.LevelMm).ToArray();
                var areas = from f in floors from p in f.Sheet.Panels where !p.Opening
                            let style = ResolvePanelStyle(legend, f.LevelMm, p)
                            let labels = string.Join("\n", p.Labels(bundle.SelectedPatterns != null).Order(StringComparer.Ordinal))
                            group f.StoryName by (style?.Key, style?.Label, labels, p.DirectDownKPa, comparison: compareNamedSets ? p.DownwardComparison : null);
                Heading("FLOORS    /    UNIFORM AREA ASSIGNMENTS");
                foreach (var area in areas)
                {
                    var (key, label, labels, down, comparison) = area.Key;
                    string total = double.IsFinite(down)
                        ? "\nDirect sum (down +)   " + down.ToString("G10", CultureInfo.InvariantCulture) + " kPa" : "";
                    Row(string.Join(", ", area.Distinct()), (key == null ? "" : key + (key == label ? "" : "   /   " + label) + "\n") + labels + total +
                        (comparison == null ? "" : "\n" + comparison));
                }
                if (!areas.Any()) Row("Selected floors", "No solid floor areas returned.");
                var lines = from f in floors from l in f.Sheet.Lines where l.Label.Length > 0
                            let style = ResolveBeamStyle(legend, l)
                            group f.StoryName by (style?.Key, style?.Description, l.Label);
                if (lines.Any()) Heading("FLOORS    /    DISTRIBUTED FRAME ASSIGNMENTS");
                foreach (var line in lines)
                {
                    var (key, description, label) = line.Key;
                    Row(string.Join(", ", line.Distinct()), (key == null ? "" : key + "   " + description + "\n") + label);
                }
                Heading("SCOPE");
                Row("Direct sums", "Unfactored downward assignments per panel where the vertical direction is known. Excludes named sets and self-weight. Use the individual sheets for object IDs and point loads.");
                Row("Named sets", DiagramLoadSets.Scope);
                summary = false;
                pdf.NewPage();
            }
            Page(false);
            double planWidth = page.Landscape ? width * .55 : width;
            double planHeight = page.Landscape ? bottom - y - lead * 3 - 6 :
                Math.Min(bottom - y - 3 * lead, pdf.Height * .38);
            double scale = DrawPlan(pdf, sheet, margin, y, planWidth, planHeight, legend, underlay, tracing, registration);
            string ratio = scale > 0 ? "Scale 1:" + scale.ToString("0.##", CultureInfo.InvariantCulture) + " at actual size" : "Isolated point";
            pdf.Text($"{ratio}    /    Dashed red outlines show openings", margin, y + planHeight + 5, size, Muted, false, planWidth);
            pdf.Text("Heavy lines show distributed loads. Red dots show concentrated loads.", margin, y + planHeight + lead + 5, size, Muted, false, planWidth);
            if (page.Landscape)
            {
                tableX = margin + planWidth + 14;
                tableWidth = width - planWidth - 14;
            }
            else y += planHeight + 3 * lead + 4;

            if (legend != null && sheet.LevelMm.HasValue)
            {
                var areas = sheet.Panels.Select(x => (Panel: x, Style: ResolvePanelStyle(legend, sheet.LevelMm, x)))
                    .Where(x => x.Style.HasValue).GroupBy(x => x.Style!.Value.Key).ToArray();
                var beams = sheet.Lines.Select(x => ResolveBeamStyle(legend, x)).OfType<BeamLoadType>().GroupBy(x => x.Key).ToArray();
                if (areas.Length + beams.Length > 0) Heading("LOAD LEGEND    /    KEY, COUNT AND ASSIGNMENTS");
                foreach (var type in areas)
                {
                    var entry = type.First();
                    var style = entry.Style!.Value;
                    string desc = style.Label == style.Key ? "Floor slab" : style.Label;
                    Row($"{style.Key}  ({type.Count()})", $"{desc}   /   {PanelLoadsSummary(entry.Panel)}",
                        legend.ColorAndHatch ? style.StrokeHex : null, style.Hatch, style.FillHex);
                }
                foreach (var type in beams)
                {
                    var b = type.First();
                    Row($"{b.Key}  ({type.Count()})", $"{(string.IsNullOrWhiteSpace(b.Description) ? "Line load" : b.Description)}   /   {b.LoadsText}",
                        legend.ColorAndHatch ? b.StrokeHex : null);
                }
            }
            if (sheet.Panels.Length > 0)
            {
                Heading("AREA SCHEDULE    /    ETABS AREA AND ASSIGNMENTS");
                var solid = sheet.Panels.Where(p => !p.Opening).ToArray();
                bool commonWarning = solid.Length > 1 && solid.All(p => p.SetLabels is [DiagramLoadSets.MissingSets]);
                var entries = sheet.Panels.Select((panel, j) =>
                {
                    var style = sheet.LevelMm.HasValue ? ResolvePanelStyle(legend, sheet.LevelMm, panel) : null;
                    string key = style != null && legend!.ShowPanelKey ? style.Value.Key : (j + 1).ToString(CultureInfo.InvariantCulture);
                    string ids = $"{key}   /   {ObjectNames(group, s => s.Panels[j].Name, match)}";
                    string labels = string.Join("\n", panel.Labels(bundle.SelectedPatterns != null)
                        .Where(s => !commonWarning || s != DiagramLoadSets.MissingSets));
                    string? comparison = compareNamedSets && match ? panel.DownwardComparison : null;
                    return (ids, labels, comparison, separate: panel.SetLabels.Length == 0 || commonWarning || group.Count > 1 ? j : -1);
                });
                foreach (var same in entries.GroupBy(e => (e.labels, e.comparison, e.separate)))
                {
                    Row(string.Join("\n", same.Select(e => e.ids)), same.Key.labels);
                    if (same.Key.comparison != null) Row("Comparison only", same.Key.comparison);
                }
                if (commonWarning) Row("All solid areas", DiagramLoadSets.MissingSets);
            }
            if (sheet.Lines.Any(l => l.Label.Length > 0))
            {
                Heading("FRAMES    /    DISTRIBUTED ACTIONS, START TO END");
                var loaded = sheet.Lines.Where(l => l.Label.Length > 0).ToArray();
                if (group.Count == 1 && loaded.All(l => !l.Name.Contains(',')) &&
                    loaded.Select(l => l.Name).Distinct().Count() == loaded.Length)
                {
                    foreach (var same in loaded.GroupBy(l => l.Label))
                        Row(string.Join(", ", same.Select(l => l.Name)), same.Key);
                }
                else
                {
                    for (int j = 0; j < sheet.Lines.Count; j++)
                        if (sheet.Lines[j].Label.Length > 0)
                            Row(ObjectNames(group, s => s.Lines[j].Name, match), sheet.Lines[j].Label);
                }
            }
            if (sheet.Marks.Count > 0)
            {
                Heading("OBJECTS    /    CONCENTRATED ACTIONS");
                for (int j = 0; j < sheet.Marks.Count; j++)
                    Row(ObjectNames(group, s => s.Marks[j].Name, match), sheet.Marks[j].Label);
            }
            Heading("READING THE SHEET");
            Row("Scope", DiagramLoadSets.Scope);
            Row("Review", "Frame and joint signs follow the listed ETABS axes. Wall openings may be separate sheets. Net wall area and load totals NOT CHECKED.");
            if (underlay != null) Row("Architectural underlay", $"{underlay.Name}   /   Two-point calibration. Verify alignment.");
            if (tracing != null) Row("CAD preview", $"VISUAL PREVIEW NOT CHECKED   /   {tracing.Name}   /   {tracing.Units}   /   Layers {string.Join(", ", tracing.Paths.Select(q => q.Layer).Distinct())}. Verify alignment.");
            if (registration != null) Row("Reviewed CAD", registration.Basis);
        }
        int count = pdf.Number;
        pdf.Save(destination);
        return count;
    }

    private static double DrawPlan(SheetPdf pdf, Sheet sheet, double x, double y, double w, double h, LoadLegendConfig? legend,
        PlanUnderlay? image, CadPreviewUnderlay? cad, CadUnderlay.Registration? reviewed)
    {
        var points = WithOverlay(sheet, reviewed).Concat(cad?.Paths.SelectMany(q => q.Points) ?? []).ToArray();
        if (points.Length == 0 || points.Any(q => !double.IsFinite(q.X) || !double.IsFinite(q.Y)))
            throw new InvalidDataException("No finite sheet extents for " + sheet.Title);
        double left = points.Min(q => q.X), top = points.Max(q => q.Y);
        double dx = points.Max(q => q.X) - left, dy = top - points.Min(q => q.Y);
        double minimum = SheetPdf.PointsPerMm * Math.Max(dx / (w - 62), dy / (h - 46));
        double ratio = minimum > 0 ? Math.Max(1, Math.Ceiling(minimum)) : 0;
        double k = SheetPdf.PointsPerMm / Math.Max(1, ratio);
        double X(double u) => x + w / 2 + (u - left - dx / 2) * k;
        double Y(double v) => y + h / 2 + (top - v - dy / 2) * k;
        pdf.Rect(x, y, w, h, "#F7FAFC");
        pdf.Clip(x, y, w, h);
        if (image != null)
        {
            var (a, b, tx, ty) = image.Transform();
            pdf.Png(image.Png, image.Width, image.Height, k * a * image.Width, -k * b * image.Width,
                k * b * image.Height, k * a * image.Height, X(tx), Y(ty), true);
        }
        if (cad != null)
        {
            foreach (var path in cad.Paths)
            {
                for (int i = 1; i < path.Points.Length + (path.Closed ? 1 : 0); i++)
                {
                    var from = path.Points[i - 1];
                    var to = path.Points[i % path.Points.Length];
                    pdf.Line(X(from.X), Y(from.Y), X(to.X), Y(to.Y), "#6A999C", .45);
                }
            }
        }
        foreach (var line in OverlayLines(sheet, reviewed))
            pdf.Line(X(line.A.X), Y(line.A.Y), X(line.B.X), Y(line.B.Y), "#758D99", .5, true);

        bool background = image != null || cad != null || reviewed != null;
        // A panel centroid can land inside a shaft. Keep slab markings out of opening rectangles.
        var holes = sheet.Panels.Where(v => v.Opening && v.Points.Length > 0).Select(v =>
            new System.Windows.Rect(new System.Windows.Point(X(v.Points.Min(q => q.X)), Y(v.Points.Max(q => q.Y))),
                                    new System.Windows.Point(X(v.Points.Max(q => q.X)), Y(v.Points.Min(q => q.Y))))).ToArray();
        var labels = new List<(double X, double Y, string Text, string? Value, double Max)>();
        foreach (int i in Enumerable.Range(0, sheet.Panels.Length).OrderBy(i => sheet.Panels[i].Opening))
        {
            var panel = sheet.Panels[i];
            var corners = panel.Points.Select(q => (X: X(q.X), Y: Y(q.Y))).ToArray();
            var style = sheet.LevelMm.HasValue ? ResolvePanelStyle(legend, sheet.LevelMm, panel) : null;
            bool colour = style != null && legend!.ColorAndHatch;
            string? fill = panel.Opening ? White : background ? null : colour ? style!.Value.FillHex : "#E3EFF6";
            string stroke = panel.Opening ? "#AB3242" : colour ? style!.Value.StrokeHex : "#236186";
            PaintPanel(pdf, corners, fill, stroke, colour ? style!.Value.Hatch : null, panel.Opening);
            double cx = corners.Average(q => q.X), cy = corners.Average(q => q.Y);
            string name = style != null && legend!.ShowPanelKey ? style.Value.Key : (i + 1).ToString(CultureInfo.InvariantCulture);
            string? value = style != null && legend!.ShowLoadValuesInPanel ? PanelLoadsSummary(panel) : null;
            double max = Math.Max(15, corners.Max(q => q.X) - corners.Min(q => q.X) - 6);
            if (!panel.Opening && holes.Length > 0)
            {
                double labelWidth = Math.Min(max, Math.Max(SheetPdf.Measure(name, 9, true), SheetPdf.Measure(value ?? "", 7.5)) + 6);
                bool Clear(double u, double v) => !holes.Any(r => r.IntersectsWith(
                    new System.Windows.Rect(u - labelWidth / 2, v - 7, labelWidth, value == null ? 14 : 24)));
                if (!Clear(cx, cy))
                {
                    double minY = corners.Min(q => q.Y), maxY = corners.Max(q => q.Y);
                    foreach (double candidate in new[] {minY + (maxY - minY) * .23, minY + (maxY - minY) * .77})
                        if (Clear(cx, candidate)) { cy = candidate; break; }
                }
            }
            labels.Add((cx, cy, name, value, max));
        }
        foreach (var line in sheet.Lines.OrderBy(l => l.Label.Length))
        {
            var style = ResolveBeamStyle(legend, line);
            bool loaded = line.Label.Length > 0;
            string ink = !loaded ? "#627E90" : style != null && legend!.ColorAndHatch ? style.StrokeHex : "#C4650E";
            pdf.Line(X(line.X1), Y(line.Y1), X(line.X2), Y(line.Y2), ink, loaded ? 2.2 : .85);
            if (loaded)
            {
                string key = style != null && legend!.ShowPanelKey ? style.Key : line.Name;
                double cx = X((line.X1 + line.X2) / 2), cy = Y((line.Y1 + line.Y2) / 2);
                bool vertical = Math.Abs(line.Y2 - line.Y1) > Math.Abs(line.X2 - line.X1);
                double labelWidth = Math.Min(140, SheetPdf.Measure(key, 8.5, true) + 5);
                if (vertical) cx += (cx < x + w / 2 ? 1 : -1) * (labelWidth / 2 + 3);
                cx = Math.Clamp(cx, x + labelWidth / 2, x + w - labelWidth / 2);
                double labelY = vertical ? cy - 5 : cy - 13;
                pdf.Rect(cx - labelWidth / 2, labelY - 1, labelWidth, 11, White);
                pdf.Text(key, cx, labelY, 8.5, ink, true, labelWidth - 2, true);
            }
        }
        foreach (var item in labels)
        {
            double max = Math.Min(item.Max, 2 * Math.Min(item.X - x, x + w - item.X));
            double lw = Math.Min(max, SheetPdf.Measure(item.Text, 9, true) + 6);
            pdf.Rect(item.X - lw / 2, item.Y - 6, lw, 12, White);
            pdf.Text(item.Text, item.X, item.Y - 5.5, 9, Navy, true, lw - 2, true);
            if (!string.IsNullOrEmpty(item.Value))
            {
                double span = Math.Min(max, SheetPdf.Measure(item.Value, 7.5) + 6);
                pdf.Rect(item.X - span / 2, item.Y + 5, span, 11, White);
                pdf.Text(item.Value, item.X, item.Y + 5, 7.5, Navy, false, span - 2, true);
            }
        }
        foreach (var marks in sheet.Marks.GroupBy(q => (q.X, q.Y)))
        {
            double cx = X(marks.Key.X), cy = Y(marks.Key.Y);
            var ids = marks.Select(m => m.Name).Distinct().ToArray();
            string label = ids.Length == 1 ? ids[0] : $"{ids.Length} objects";
            pdf.Dot(cx, cy, "#B42137", 5.5);
            pdf.Text(label, cx, cy + 4, 8, "#9F1E2E", true, 2 * Math.Min(cx - x, x + w - cx), true);
        }
        pdf.Restore();
        return ratio;
    }

    private static void PaintPanel(SheetPdf pdf, (double X, double Y)[] points, string? fill, string stroke,
        HatchStyle? style, bool opening)
    {
        pdf.Polygon(points, fill, stroke, opening, style.HasValue);
        if (style == null) return;
        double x0 = points.Min(q => q.X), x1 = points.Max(q => q.X);
        double y0 = points.Min(q => q.Y), y1 = points.Max(q => q.Y);
        double height = y1 - y0;
        double step = height < 20 ? 4 : 10;
        if (style is HatchStyle.Horizontal or HatchStyle.Cross)
            for (double v = y0 + step / 2; v < y1; v += step) pdf.Line(x0, v, x1, v, stroke, .28);
        if (style is HatchStyle.Vertical or HatchStyle.Cross)
            for (double u = x0 + step / 2; u < x1; u += step) pdf.Line(u, y0, u, y1, stroke, .28);
        if (style is HatchStyle.ForwardDiag or HatchStyle.BackwardDiag)
            for (double u = x0 - height; u < x1; u += step)
                pdf.Line(u, style == HatchStyle.ForwardDiag ? y1 : y0, u + height, style == HatchStyle.ForwardDiag ? y0 : y1, stroke, .3);
        if (style == HatchStyle.Dots)
            for (double u = x0 + step / 2; u < x1; u += step)
                for (double v = y0 + step / 2; v < y1; v += step) pdf.Dot(u, v, stroke, .85);
        pdf.Restore();
    }
}
