using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace CSiNET8PluginExample1;

/// <summary>
/// Pure-C# OpenXML (.docx) report generator with ZERO Microsoft Word dependency.
/// Supports A4/A3 Portrait/Landscape layouts, cover Title Block with company logo PNG,
/// optional running header logo/text, page-numbered footers, Table of Contents,
/// Summary/Detailed mode per capture, SHA-256 evidence provenance and embedded drawings.
/// </summary>
internal static class NativeDocxReportWriter
{
    private const int MarginDxa = 1080; // ~19 mm
    private const string Navy = "173B70";
    private const string AccentLight = "E9EFF7";
    private const string BorderColor = "AEBBD0";
    private const string Zebra = "F4F7FB";
    private const string WarnFill = "FFF8E7";
    private const string WarnBorder = "D39822";

    internal static byte[] Build(
        DateTimeOffset createdAt,
        string title,
        ReportHeader? header,
        IEnumerable<object>? items = null,
        IEnumerable<DataTable>? modelTables = null,
        IReadOnlyList<SlabData>? slabs = null,
        string? loadLog = null,
        string? windLog = null,
        IReadOnlyDictionary<string, bool>? summaryModes = null,
        string? activeModelName = null)
    {
        string paper = ReportBranding.NormalizePaper(header?.PaperSize);
        bool landscape = header?.Landscape ?? false;
        (int wDxa, int hDxa) = PageDxa(paper, landscape);
        int contentWidthDxa = wDxa - 2 * MarginDxa;
        double contentWidthCm = contentWidthDxa / 567.0;

        var body = new StringBuilder();
        var media = new List<(string RelId, string Target, byte[] Bytes)>();
        var toc = new List<string>();
        int nextDrawingId = 1;
        int nextRelNum = 10;
        int sectionNo = 0;

        string AddImageMedia(byte[] pngBytes)
        {
            string relId = $"rId{nextRelNum++}";
            string target = $"media/image{media.Count + 1}.png";
            media.Add((relId, target, pngBytes));
            return relId;
        }

        string safeTitle = string.IsNullOrWhiteSpace(title) ? "ETABS Engineering Report" : title.Trim();
        string? headerLogoRel = null;
        int headerLogoW = 0, headerLogoH = 0;

        // 1. Cover / Title Block
        if (header?.Logo is { } logo)
        {
            string relId = AddImageMedia(logo.Bytes());
            double logoWcm = Math.Clamp(header.LogoWidthCm, 1.0, Math.Min(10.0, contentWidthCm));
            double aspect = logo.Height > 0 ? (double)logo.Width / logo.Height : 2.0;
            double logoHcm = Math.Max(0.5, logoWcm / Math.Max(0.1, aspect));
            body.Append(ImageParagraph(relId, nextDrawingId++, logoWcm, logoHcm, logo.Caption));

            if (header.ShowLogoInHeader)
            {
                headerLogoRel = relId;
                double hdrH = 0.85;
                double hdrW = Math.Min(3.2, hdrH * aspect);
                headerLogoW = CmToEmu(hdrW);
                headerLogoH = CmToEmu(hdrH);
            }
        }

        if (!string.IsNullOrWhiteSpace(header?.Company))
        {
            foreach (string line in header.Company.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries))
                body.Append(Paragraph(line.Trim(), bold: true, color: Navy, halfPts: 24));
        }

        body.Append(Paragraph(safeTitle, bold: true, color: Navy, halfPts: 36, spaceBefore: 160, spaceAfter: 80));
        body.Append(Paragraph($"Generated: {createdAt.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)}   |   Paper: {paper} {(landscape ? "Landscape" : "Portrait")}" +
            (string.IsNullOrWhiteSpace(activeModelName) ? "" : $"   |   Model: {activeModelName}"),
            italic: true, color: "59687A", halfPts: 18, spaceAfter: 120));

        if (header != null)
        {
            var metaRows = new List<string[]>();
            void AddMeta(string k, string v) { if (!string.IsNullOrWhiteSpace(v)) metaRows.Add([k, v]); }
            AddMeta("Project", header.Project);
            AddMeta("Client", header.Client);
            AddMeta("Document / Ref", header.Reference);
            AddMeta("Revision", header.Revision);
            AddMeta("Prepared / Designed by", header.Author);
            AddMeta("Checked by", header.CheckedBy);
            AddMeta("Approved by", header.ApprovedBy);
            if (header.Decimals is int dp)
                AddMeta("Number format", $"Typed numeric columns use {dp} decimal place(s){(header.TrimZeros ? " (trailing zeros dropped)" : "")}. Captured text, mixed columns, values that would round to zero and digests retain their original precision.");
            if (metaRows.Count > 0)
                body.Append(BuildTable(["Field", "Details"], metaRows, contentWidthDxa, [32, 68]));
        }

        body.Append(Callout(
            "DRAFT FOR ENGINEERING REVIEW — NOT FOR CONSTRUCTION. Captured tables, logs and slab results reflect their stated capture timestamps and source models. Verify revision, units, display filters and analysis status before relying on results. Export adds no design checks.",
            WarnFill, WarnBorder, "723B13"));

        int tocPlaceholderIndex = body.Length;

        void BeginSection(string name)
        {
            sectionNo++;
            string heading = $"{sectionNo}. {name}";
            toc.Add(heading);
            if (sectionNo > 1)
                body.Append("<w:p><w:r><w:br w:type=\"page\"/></w:r></w:p>");
            body.Append(Paragraph(heading, bold: true, color: Navy, halfPts: 28, spaceBefore: 180, spaceAfter: 80, keepNext: true));
        }

        void WriteRowsTable(string caption, string[][] rawRows, string note, bool summaryMode = false)
        {
            if (rawRows.Length == 0 || rawRows[0].Length == 0) return;
            var (rows, omitted) = ReportSummaryFilter.Apply(rawRows, summaryMode);
            body.Append(Paragraph(caption, bold: true, color: "243B53", halfPts: 21, spaceBefore: 100, spaceAfter: 40, keepNext: true));
            if (omitted > 0)
                body.Append(Callout($"SUMMARY VIEW: showing {rows.Length - 1} key/governing row(s) out of {rawRows.Length - 1} ({omitted} intermediate row(s) omitted; all FAIL / WARNING / NOT CHECKED rows retained). Switch to Detailed mode for full table.", AccentLight, Navy, Navy));
            if (!string.IsNullOrWhiteSpace(note))
                body.Append(Paragraph(note, italic: true, color: "59687A", halfPts: 17, spaceAfter: 60));

            string[] headers = rows[0];
            var dataRows = rows.Skip(1).ToList();
            bool[] rightAlign = DetectNumericColumns(headers.Length, dataRows);
            // Size to the actual text at 8.5 pt, allowing long prose to wrap.
            // Split wide schedules horizontally without rounding or dropping data.
            int[] widths = headers.Select((header, i) =>
            {
                int word = header.Split(' ').Max(s => s.Length);
                int value = dataRows.Select(r => i < r.Length ? r[i].Length : 0).DefaultIfEmpty().Max();
                return Math.Clamp(220 + Math.Max(110 * word, (rightAlign[i] ? 100 : 118) * value), 650, 2700);
            }).ToArray();
            if (widths.Sum() <= contentWidthDxa)
            {
                body.Append(BuildTable(headers, dataRows, contentWidthDxa, widths, rightAlign));
                return;
            }

            // Repeat an identifier and the original row number on every continuation.
            const int rowWidth = 650;
            int keys = headers is ["Scope", "Name", ..] or ["Case", "Mode", ..] ? 2 : 1;
            int[] rowNumbers = dataRows.Select((row, i) => omitted == 0 ? i + 1 : Array.IndexOf(rawRows, row)).ToArray();
            int part = 0;
            for (int start = keys; start < headers.Length;)
            {
                var columns = Enumerable.Range(0, keys).ToList();
                int remaining = contentWidthDxa - rowWidth - widths.Take(keys).Sum();
                do
                {
                    remaining -= widths[start];
                    columns.Add(start++);
                } while (start < headers.Length && widths[start] <= remaining);

                string[] Project(string[] row, string label) =>
                    [label, .. columns.Select(c => c < row.Length ? row[c] : "")];
                body.Append(Paragraph($"{caption} • Part {++part}", bold: true, color: Navy, keepNext: true));
                body.Append(BuildTable(Project(headers, "Row"),
                    dataRows.Select((r, i) => Project(r, rowNumbers[i].ToString(CultureInfo.InvariantCulture))).ToList(),
                    contentWidthDxa, [rowWidth, .. columns.Select(c => widths[c])],
                    [true, .. columns.Select(c => rightAlign[c])]));
            }
        }

        // 2. Roster items (captures + drawings)
        var roster = (items ?? []).ToArray();
        if (roster.Length > 0)
        {
            ReportDrawing.ValidateRoster(roster);
            foreach (var entry in roster)
            {
                if (entry is ReportCapture capture)
                {
                    bool isSummary = summaryModes != null && summaryModes.TryGetValue(capture.Digest, out bool s) && s;
                    var result = capture.Result;
                    var basis = capture.Basis;
                    BeginSection(capture.Title);
                    body.Append(Paragraph(
                        $"Bound result/basis SHA256={capture.Digest}. {(basis == null ? "Calculation basis NOT SUPPLIED." : "Result and supplied basis preserved as one immutable capture.")}",
                        italic: true, color: "59687A", halfPts: 17, spaceAfter: 60));

                    var displayRows = result.Display(header?.Decimals, header?.TrimZeros ?? true);
                    WriteRowsTable(
                        $"Result • {result.Title}",
                        displayRows,
                        FormattableString.Invariant($"Snapshot {result.At:yyyy-MM-dd HH:mm:ss zzz} · {result.Context} at capture. Snapshot SHA256={result.Digest}."),
                        summaryMode: isSummary);

                    if (basis != null)
                    {
                        WriteRowsTable(
                            $"Calculation inputs / basis • {basis.Title}",
                            basis.Rows,
                            FormattableString.Invariant($"Snapshot {basis.At:yyyy-MM-dd HH:mm:ss zzz} · {basis.Context} at capture. Snapshot SHA256={basis.Digest}."),
                            summaryMode: false);
                    }
                }
                else if (entry is ReportDrawing drawing)
                {
                    BeginSection($"Drawing • {drawing.Caption}");
                    body.Append(Paragraph(
                        $"{drawing.Source} · {drawing.Filename} · {drawing.Width}×{drawing.Height} px · Captured {drawing.At:O}.",
                        halfPts: 18, spaceAfter: 40));
                    body.Append(Paragraph(
                        $"Original SHA256={drawing.OriginalDigest}; normalized PNG SHA256={drawing.PngDigest}; " +
                        $"{(drawing.Association == null ? "No result association." : "Associated result SHA256=" + drawing.Association)}. " +
                        "Drawing/model identity and engineering approval NOT CHECKED.",
                        italic: true, color: "59687A", halfPts: 17, spaceAfter: 80));

                    string relId = AddImageMedia(drawing.Bytes());
                    double wCm = Math.Min(contentWidthCm, Math.Max(4.0, drawing.Width / 37.8));
                    double aspect = drawing.Height > 0 ? (double)drawing.Width / drawing.Height : 1.5;
                    double hCm = wCm / Math.Max(0.1, aspect);
                    double maxHcm = (hDxa - 2 * MarginDxa) / 567.0 - 4.0;
                    if (hCm > maxHcm && maxHcm > 3.0)
                    {
                        hCm = maxHcm;
                        wCm = Math.Min(contentWidthCm, hCm * aspect);
                    }
                    body.Append(ImageParagraph(relId, nextDrawingId++, wCm, hCm, drawing.Caption));
                }
            }
        }

        // 3. Checked ETABS model tables
        foreach (var table in modelTables ?? [])
        {
            if (table.Columns.Count == 0)
                throw new InvalidDataException($"No columns returned for {table.TableName}.");
            var rows = ScheduleExport.Rows(table);
            string desc = ReportSource.Describe(table);
            BeginSection(table.TableName);
            WriteRowsTable(
                table.TableName,
                rows,
                $"{desc}; {table.Rows.Count} rows; table snapshot SHA256={ReportEvidence.Digest(table.TableName, desc, rows)}.",
                summaryMode: false);
        }

        // 4. Optional slab screening
        if (slabs != null)
        {
            BeginSection("Slab screening — source-time provenance NOT VERIFIED");
            if (slabs.Count == 0)
            {
                body.Append(Paragraph("No slab screening results are present in this session.", italic: true, color: "59687A", halfPts: 18));
            }
            else
            {
                var slabRows = new List<string[]>
                {
                    new[] { "Object", "Story", "Type", "Panel (mm)", "Model / Trial t (mm)", "Status", "Top X/Y", "Bot X/Y", "Notes" }
                };
                foreach (var s in slabs)
                {
                    slabRows.Add([
                        s.Name, s.StoryName, s.Type.ToString(),
                        $"{Fmt(s.Lx)} × {Fmt(s.Ly)}",
                        $"{Fmt(s.ModelThickness)} / {Fmt(s.Thickness)}",
                        s.DesignStatus,
                        $"{s.Bars_x_top} / {s.Bars_y_top}",
                        $"{s.Bars_x_bot} / {s.Bars_y_bot}",
                        s.Notes
                    ]);
                }
                WriteRowsTable("Slab screening summary", slabRows.ToArray(), "Historical session screening snapshot; source-time provenance NOT VERIFIED.");
            }
        }

        // 5. Optional historical logs
        void AddLog(string heading, string? logText)
        {
            if (logText == null) return;
            BeginSection(heading + " — historical session log; source-time provenance NOT VERIFIED");
            foreach (string line in logText.Split(["\r\n", "\n"], StringSplitOptions.None))
                body.Append(Paragraph(line, font: "Consolas", halfPts: 17, spaceAfter: 10));
        }
        AddLog("Load and seismic setup log", loadLog);
        AddLog("Wind automation log", windLog);

        if (sectionNo == 0)
            throw new InvalidOperationException("Add or tick at least one report item, model table, or session result before exporting.");

        // Insert Contents list cleanly after title block
        var tocXml = new StringBuilder();
        tocXml.Append(Paragraph("Contents", bold: true, color: Navy, halfPts: 26, spaceBefore: 160, spaceAfter: 60, keepNext: true));
        foreach (string item in toc)
            tocXml.Append(Paragraph("  •  " + item, halfPts: 19, spaceAfter: 25));
        body.Insert(tocPlaceholderIndex, tocXml.ToString());

        // Package into OOXML ZIP archive
        string headerText = string.Join("  ·  ", new[]
        {
            header?.Company?.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim(),
            header?.Project?.Trim(),
            header?.Reference?.Trim()
        }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (string.IsNullOrWhiteSpace(headerText)) headerText = safeTitle;

        string footerLeft = "OptiStruct ETABS Helper  |  NOT FOR CONSTRUCTION";

        return BuildZipPackage(body.ToString(), media, wDxa, hDxa, landscape, headerText, footerLeft, headerLogoRel, headerLogoW, headerLogoH);
    }

    private static (int WidthDxa, int HeightDxa) PageDxa(string paper, bool landscape)
    {
        (int w, int h) = paper switch
        {
            "A3" => (16838, 23811),
            "A2" => (23811, 33676),
            "A1" => (33676, 47679),
            _ => (11906, 16838)
        };
        return landscape ? (h, w) : (w, h);
    }

    private static int CmToEmu(double cm) => (int)Math.Round(cm * 360000.0);

    private static string Fmt(double v) => double.IsFinite(v) ? v.ToString("0.##", CultureInfo.InvariantCulture) : "—";

    private static bool[] DetectNumericColumns(int cols, List<string[]> rows)
    {
        var right = new bool[cols];
        for (int c = 0; c < cols; c++)
        {
            int nonEmpty = 0, numeric = 0;
            foreach (var r in rows)
            {
                if (c >= r.Length) continue;
                string val = r[c].Trim();
                if (val.Length == 0 || val == "—") continue;
                nonEmpty++;
                if (double.TryParse(val, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out _))
                    numeric++;
            }
            right[c] = nonEmpty > 0 && numeric * 10 >= nonEmpty * 8;
        }
        return right;
    }

    private static string X(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                default:
                    if (c >= ' ' || c == '\t') sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    private static string Run(string text, bool bold = false, bool italic = false, string? color = null, int halfPts = 19, string? font = null)
    {
        var rPr = new StringBuilder();
        string f = font ?? "Segoe UI";
        rPr.Append($"<w:rFonts w:ascii=\"{f}\" w:hAnsi=\"{f}\" w:cs=\"{f}\"/>");
        if (bold) rPr.Append("<w:b/><w:bCs/>");
        if (italic) rPr.Append("<w:i/><w:iCs/>");
        if (!string.IsNullOrEmpty(color)) rPr.Append($"<w:color w:val=\"{color}\"/>");
        if (halfPts > 0) rPr.Append($"<w:sz w:val=\"{halfPts}\"/><w:szCs w:val=\"{halfPts}\"/>");
        return $"<w:r><w:rPr>{rPr}</w:rPr><w:t xml:space=\"preserve\">{X(text)}</w:t></w:r>";
    }

    private static string Paragraph(string text, bool bold = false, bool italic = false, string? color = null, int halfPts = 19,
        string? font = null, int spaceBefore = 0, int spaceAfter = 60, bool keepNext = false, string? align = null)
    {
        var pPr = new StringBuilder();
        if (keepNext) pPr.Append("<w:keepNext/>");
        pPr.Append($"<w:spacing w:before=\"{spaceBefore}\" w:after=\"{spaceAfter}\"/>");
        if (!string.IsNullOrEmpty(align)) pPr.Append($"<w:jc w:val=\"{align}\"/>");
        return $"<w:p><w:pPr>{pPr}</w:pPr>{Run(text, bold, italic, color, halfPts, font)}</w:p>";
    }

    private static string Callout(string text, string fill, string borderColor, string textColor) =>
        $"<w:p><w:pPr><w:pBdr><w:left w:val=\"single\" w:sz=\"24\" w:space=\"6\" w:color=\"{borderColor}\"/></w:pBdr>" +
        $"<w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"{fill}\"/>" +
        "<w:spacing w:before=\"100\" w:after=\"100\"/><w:ind w:left=\"120\" w:right=\"120\"/></w:pPr>" +
        Run(text, bold: false, italic: false, color: textColor, halfPts: 18) + "</w:p>";

    private static string BuildTable(string[] headers, IList<string[]> rows, int contentWidthDxa, int[]? weights = null, bool[]? rightAlign = null)
    {
        int cols = headers.Length;
        int[] colWidths = new int[cols];
        int totalWeight = weights != null && weights.Length == cols ? weights.Sum() : cols;
        int used = 0;
        for (int i = 0; i < cols; i++)
        {
            int w = weights != null && weights.Length == cols ? weights[i] : 1;
            colWidths[i] = i == cols - 1 ? Math.Max(400, contentWidthDxa - used) : (int)Math.Round((double)w * contentWidthDxa / totalWeight);
            used += colWidths[i];
        }

        var sb = new StringBuilder();
        sb.Append($"<w:tbl><w:tblPr><w:tblW w:w=\"{contentWidthDxa}\" w:type=\"dxa\"/>");
        sb.Append("<w:tblBorders>");
        foreach (string side in new[] { "top", "left", "bottom", "right", "insideH", "insideV" })
            sb.Append($"<w:{side} w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"{BorderColor}\"/>");
        sb.Append("</w:tblBorders><w:tblLayout w:type=\"fixed\"/>");
        sb.Append("<w:tblCellMar><w:top w:w=\"40\" w:type=\"dxa\"/><w:left w:w=\"80\" w:type=\"dxa\"/><w:bottom w:w=\"40\" w:type=\"dxa\"/><w:right w:w=\"80\" w:type=\"dxa\"/></w:tblCellMar>");
        sb.Append("</w:tblPr><w:tblGrid>");
        foreach (int cw in colWidths) sb.Append($"<w:gridCol w:w=\"{cw}\"/>");
        sb.Append("</w:tblGrid>");

        // Header row
        sb.Append("<w:tr><w:trPr><w:cantSplit/><w:tblHeader/></w:trPr>");
        for (int c = 0; c < cols; c++)
            sb.Append(Cell(headers[c], colWidths[c], Navy, bold: true, color: "FFFFFF", right: rightAlign != null && rightAlign[c], halfPts: 17));
        sb.Append("</w:tr>");

        // Data rows
        for (int r = 0; r < rows.Count; r++)
        {
            string? fill = r % 2 == 1 ? Zebra : null;
            sb.Append("<w:tr><w:trPr><w:cantSplit/></w:trPr>");
            for (int c = 0; c < cols; c++)
            {
                string val = c < rows[r].Length ? rows[r][c] : "";
                sb.Append(Cell(val, colWidths[c], fill, bold: false, color: "172033", right: rightAlign != null && rightAlign[c], halfPts: 17));
            }
            sb.Append("</w:tr>");
        }
        sb.Append("</w:tbl><w:p><w:pPr><w:spacing w:before=\"0\" w:after=\"80\"/></w:pPr></w:p>");
        return sb.ToString();
    }

    private static string Cell(string text, int widthDxa, string? fill, bool bold, string color, bool right, int halfPts)
    {
        string shd = fill != null ? $"<w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"{fill}\"/>" : "";
        string jc = right ? "<w:jc w:val=\"right\"/>" : "";
        var content = new StringBuilder();
        string[] lines = (text ?? "").Split(["\r\n", "\n"], StringSplitOptions.None);
        foreach (string line in lines)
            content.Append($"<w:p><w:pPr><w:spacing w:before=\"15\" w:after=\"15\"/>{jc}</w:pPr>{Run(line, bold, false, color, halfPts)}</w:p>");
        return $"<w:tc><w:tcPr><w:tcW w:w=\"{widthDxa}\" w:type=\"dxa\"/>{shd}</w:tcPr>{content}</w:tc>";
    }

    private static string ImageParagraph(string relId, int drawingId, double widthCm, double heightCm, string alt)
    {
        int cx = CmToEmu(widthCm);
        int cy = CmToEmu(heightCm);
        return "<w:p><w:pPr><w:spacing w:before=\"80\" w:after=\"80\"/></w:pPr><w:r>" +
               InlineDrawingXml(relId, drawingId, cx, cy, alt) +
               "</w:r></w:p>";
    }

    private static string InlineDrawingXml(string relId, int id, int cx, int cy, string alt) =>
        $"<w:drawing><wp:inline distT=\"0\" distB=\"0\" distL=\"0\" distR=\"0\" xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\">" +
        $"<wp:extent cx=\"{cx}\" cy=\"{cy}\"/><wp:docPr id=\"{id}\" name=\"{X(alt)}\"/>" +
        "<a:graphic xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">" +
        "<a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/picture\">" +
        "<pic:pic xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\">" +
        $"<pic:nvPicPr><pic:cNvPr id=\"{id}\" name=\"{X(alt)}\"/><pic:cNvPicPr/></pic:nvPicPr>" +
        $"<pic:blipFill><a:blip r:embed=\"{relId}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill>" +
        $"<pic:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"{cx}\" cy=\"{cy}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></pic:spPr>" +
        "</pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing>";

    private static byte[] BuildZipPackage(
        string bodyXml,
        List<(string RelId, string Target, byte[] Bytes)> media,
        int pageWidthDxa,
        int pageHeightDxa,
        bool landscape,
        string headerText,
        string footerLeft,
        string? headerLogoRel,
        int headerLogoW,
        int headerLogoH)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void AddText(string entryName, string content)
            {
                var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
                using var sw = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                sw.Write(content);
            }

            AddText("[Content_Types].xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                "<Default Extension=\"png\" ContentType=\"image/png\"/>" +
                "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>" +
                "<Override PartName=\"/word/header1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.header+xml\"/>" +
                "<Override PartName=\"/word/footer1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.footer+xml\"/>" +
                "</Types>");

            AddText("_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>" +
                "</Relationships>");

            var docRels = new StringBuilder(
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/header\" Target=\"header1.xml\"/>" +
                "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/footer\" Target=\"footer1.xml\"/>");
            foreach (var (relId, target, _) in media)
                docRels.Append($"<Relationship Id=\"{relId}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"{target}\"/>");
            docRels.Append("</Relationships>");
            AddText("word/_rels/document.xml.rels", docRels.ToString());

            // Header (with optional logo)
            var hdrContent = new StringBuilder();
            hdrContent.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<w:hdr xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
            hdrContent.Append("<w:p><w:pPr><w:pBdr><w:bottom w:val=\"single\" w:sz=\"4\" w:space=\"4\" w:color=\"AEBBD0\"/></w:pBdr></w:pPr>");
            if (!string.IsNullOrEmpty(headerLogoRel) && headerLogoW > 0 && headerLogoH > 0)
            {
                hdrContent.Append("<w:r>" + InlineDrawingXml("rIdHdrLogo", 9901, headerLogoW, headerLogoH, "Header logo") + "</w:r>");
                hdrContent.Append(Run("   ", halfPts: 16));
                var logoMedia = media.First(m => m.RelId == headerLogoRel);
                AddText("word/_rels/header1.xml.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    $"<Relationship Id=\"rIdHdrLogo\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"{logoMedia.Target}\"/>" +
                    "</Relationships>");
            }
            hdrContent.Append(Run(headerText, color: "59687A", halfPts: 16));
            hdrContent.Append("</w:p></w:hdr>");
            AddText("word/header1.xml", hdrContent.ToString());

            // Footer with page X of Y
            AddText("word/footer1.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<w:ftr xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
                "<w:p><w:pPr><w:pBdr><w:top w:val=\"single\" w:sz=\"4\" w:space=\"4\" w:color=\"AEBBD0\"/></w:pBdr></w:pPr>" +
                Run(footerLeft + "    |    Page ", color: "59687A", halfPts: 16) +
                "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText xml:space=\"preserve\"> PAGE </w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>" +
                Run(" of ", color: "59687A", halfPts: 16) +
                "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText xml:space=\"preserve\"> NUMPAGES </w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>" +
                "</w:p></w:ftr>");

            string orientAttr = landscape ? " w:orient=\"landscape\"" : "";
            AddText("word/document.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                "<w:body>" + bodyXml +
                $"<w:sectPr><w:headerReference w:type=\"default\" r:id=\"rId1\"/><w:footerReference w:type=\"default\" r:id=\"rId2\"/>" +
                $"<w:pgSz w:w=\"{pageWidthDxa}\" w:h=\"{pageHeightDxa}\"{orientAttr}/>" +
                $"<w:pgMar w:top=\"{MarginDxa}\" w:right=\"{MarginDxa}\" w:bottom=\"{MarginDxa}\" w:left=\"{MarginDxa}\" w:header=\"600\" w:footer=\"600\" w:gutter=\"0\"/>" +
                "</w:sectPr></w:body></w:document>");

            foreach (var (_, target, bytes) in media)
            {
                var entry = zip.CreateEntry("word/" + target, CompressionLevel.NoCompression);
                using var stream = entry.Open();
                stream.Write(bytes, 0, bytes.Length);
            }
        }
        return ms.ToArray();
    }
}
