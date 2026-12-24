using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace CSiNET8PluginExample1;

internal static partial class ScheduleExport
{
    private const string Notice = "Preliminary drafting only - no code checks.";

    internal static string[][] Rows(DataTable table) =>
        table.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted)
            .Select(r => r.ItemArray.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "").ToArray())
            .Prepend(table.Columns.Cast<DataColumn>().Select(c => c.Caption).ToArray()).ToArray();

    private static void SaveFile(IWin32Window owner, DataTable table, DataTable? inputs)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Export schedule",
            Filter = "Excel workbook (*.xlsx)|*.xlsx|Printable HTML (*.html)|*.html|DXF text table (*.dxf)|*.dxf|" +
                "Word document (*.docx)|*.docx|PDF via desktop Word (*.pdf)|*.pdf",
            FileName = $"Schedule-{DateTime.Now:yyyyMMdd-HHmm}"
        };
        if (dialog.ShowDialog(owner) != DialogResult.OK) return;
        try
        {
            string ext = dialog.FilterIndex switch { 2 => ".html", 3 => ".dxf", 4 => ".docx", 5 => ".pdf", _ => ".xlsx" };
            if (!Path.GetExtension(dialog.FileName).Equals(ext, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Use the {ext} extension for the selected format.");
            string title = string.IsNullOrWhiteSpace(table.TableName) ? "Member schedule" : table.TableName;
            var rows = Rows(table);
            if (rows.Length < 2 || rows[0].Length == 0)
                throw new InvalidOperationException("Add schedule data before exporting.");
            if (ext is ".docx" or ".pdf")
            {
                using var html = new StringWriter(CultureInfo.InvariantCulture);
                WriteStandaloneReport(html, table, inputs, false);
                WordReportExporter.Save(dialog.FileName, html.ToString());
                return;
            }

            string temp = Path.Combine(Path.GetDirectoryName(dialog.FileName)!, Path.GetRandomFileName());
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                {
                    if (ext == ".xlsx") WriteExcel(stream, table, inputs);
                    else
                    {
                        using var writer = new StreamWriter(stream);
                        if (ext == ".html") WriteStandaloneReport(writer, table, inputs, true);
                        else WriteDxf(writer, title, rows);
                    }
                }
                File.Move(temp, dialog.FileName, overwrite: true);
            }
            finally { File.Delete(temp); }
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, $"Could not export the schedule.\r\n{ex.Message}",
                "Schedule export", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal static void WriteExcel(Stream output, DataTable table, DataTable? inputs)
    {
        DataTable[] sheets = inputs is null ? [table] : [table, inputs];
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        XNamespace x = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace pkg = "http://schemas.openxmlformats.org/package/2006/relationships";
        XNamespace ct = "http://schemas.openxmlformats.org/package/2006/content-types";
        void Part(string name, XElement xml)
        {
            using var part = zip.CreateEntry(name).Open();
            xml.Save(part);
        }
        XElement Link(int index, string kind, string target) => new(pkg + "Relationship",
            new XAttribute("Id", $"rId{index}"), new XAttribute("Type", $"{rel}/{kind}"), new XAttribute("Target", target));
        XElement Override(string path, string kind) => new(ct + "Override", new XAttribute("PartName", path),
            new XAttribute("ContentType", $"application/vnd.openxmlformats-officedocument.spreadsheetml.{kind}+xml"));
        var ids = Enumerable.Range(1, sheets.Length);
        Part("[Content_Types].xml", new XElement(ct + "Types",
            new XElement(ct + "Default", new XAttribute("Extension", "rels"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(ct + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
            Override("/xl/workbook.xml", "sheet.main"), ids.Select(i => Override($"/xl/worksheets/sheet{i}.xml", "worksheet"))));
        Part("_rels/.rels", new XElement(pkg + "Relationships", Link(1, "officeDocument", "xl/workbook.xml")));
        Part("xl/_rels/workbook.xml.rels", new XElement(pkg + "Relationships",
            ids.Select(i => Link(i, "worksheet", $"worksheets/sheet{i}.xml"))));
        Part("xl/workbook.xml", new XElement(x + "workbook", new XAttribute(XNamespace.Xmlns + "r", rel),
            new XElement(x + "sheets", ids.Select(i => new XElement(x + "sheet",
                new XAttribute("name", i == 2 ? "Inputs" : inputs == null ? "Schedule" : "Storeys"),
                new XAttribute("sheetId", i), new XAttribute(rel + "id", $"rId{i}"))))));
        XElement Cell(object? value)
        {
            if (value is double n && !double.IsFinite(n)) throw new InvalidDataException("Non-finite workbook value.");
            if (value is double or decimal or int or long)
                return new XElement(x + "c", new XElement(x + "v", value));
            string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            if (text.Length > 32767) throw new InvalidOperationException("Excel cell length exceeded.");
            return new XElement(x + "c", new XAttribute("t", "inlineStr"), new XElement(x + "is",
                new XElement(x + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));
        }
        foreach (int id in ids)
        {
            var t = sheets[id - 1];
            if (t.Rows.Count + 3 > 1048576 || t.Columns.Count > 16384)
                throw new InvalidOperationException("The schedule exceeds Excel's worksheet size limit.");
            using var part = zip.CreateEntry($"xl/worksheets/sheet{id}.xml").Open();
            var columns = t.Columns.Cast<DataColumn>().ToArray();
            new XStreamingElement(x + "worksheet",
                new XElement(x + "cols", columns.Select((c, i) => new XElement(x + "col",
                    new XAttribute("min", i + 1), new XAttribute("max", i + 1),
                    new XAttribute("width", Math.Clamp(Math.Max(c.Caption.Length, t.AsEnumerable()
                        .Where(r => r.RowState != DataRowState.Deleted).Take(100)
                        .Select(r => r[c].ToString()!.Length).DefaultIfEmpty().Max()) + 3, 14, 80)),
                    new XAttribute("customWidth", 1)))),
                new XStreamingElement(x + "sheetData", new XElement(x + "row", Cell(Notice)),
                    new XElement(x + "row", Cell(t.TableName)), new XElement(x + "row", columns.Select(c => Cell(c.Caption))),
                    t.AsEnumerable().Where(r => r.RowState != DataRowState.Deleted)
                        .Select(r => new XElement(x + "row", r.ItemArray.Select(Cell))))).Save(part);
        }
    }

    internal static void WriteStandaloneReport(TextWriter writer, DataTable table, DataTable? inputs, bool browser)
    {
        var at = DateTimeOffset.UtcNow;
        var result = ReportSection.Capture(table, at, ReportSource.Describe(table));
        var basis = inputs == null ? null : ReportSection.Capture(inputs, at, ReportSource.Describe(inputs));
        string heading = WebUtility.HtmlEncode(result.Title);
        writer.WriteLine($$"""
            <!doctype html><html lang="en"><meta charset="utf-8"><title>{{heading}}</title>
            <style>
            body{margin:2rem;font:14px Arial,sans-serif;color:#19344a}
            table{border-collapse:collapse;width:100%;table-layout:fixed;font:9pt Arial,sans-serif}
            td,th{border:1px solid #95a8ba;padding:.4em;text-align:left;
            white-space:pre-wrap;overflow-wrap:anywhere;word-wrap:break-word}th{background:#e7eff7}tr{break-inside:avoid}
            @page{size:297mm 210mm;mso-page-orientation:landscape;margin:12mm}
            @media print{body{margin:0;font-size:9pt}button{display:none}thead{display:table-header-group} }
            </style><body>
            """);
        if (browser) writer.WriteLine("<button onclick=\"window.print()\">Print / Save as PDF</button>");
        writer.WriteLine($"<h1>{heading}</h1>");
        writer.WriteLine($"<p>Generated {at.ToString("O", CultureInfo.InvariantCulture)} (UTC). Draft for review, NOT FOR CONSTRUCTION. Engineer of Record must verify results and applicability. Export adds no design checks.</p>");
        void WriteSection(ReportSection section)
        {
            writer.WriteLine($"<h2>{WebUtility.HtmlEncode(section.Title)}</h2>");
            WriteReportTable(writer, section.Title, section.Rows,
                $"{Notice} Captured {section.At:O}; {section.Context} Snapshot SHA256={section.Digest}.");
        }
        WriteSection(result);
        if (basis != null) WriteSection(basis);
        writer.WriteLine("</body></html>");
    }

    internal static void WriteReportTable(TextWriter writer, string title, string[][] rows, string note)
    {
        string heading = WebUtility.HtmlEncode(title);
        // Keep the source row number and first column on every horizontal continuation.
        const int fields = 6;
        int parts = Math.Max(1, (rows[0].Length - 1 + fields - 1) / fields);
        for (int part = 0; part < parts; part++)
        {
            if (part > 0) writer.WriteLine($"<h2 style=\"page-break-before:always\">{heading}</h2>");
            var cols = Enumerable.Range(1, rows[0].Length - 1).Skip(part * fields).Take(fields).Prepend(0).ToArray();
            writer.WriteLine($"<p>{WebUtility.HtmlEncode(note)} &nbsp; Part {part + 1} of {parts}</p><table><thead>");
            for (int i = 0; i < rows.Length; i++)
            {
                string tag = i == 0 ? "th" : "td";
                writer.Write(i == 0 ? "<tr><th style=\"width:7%\">Row</th>" : $"<tr><td>{i}</td>");
                foreach (int j in cols) writer.Write($"<{tag}>{WebUtility.HtmlEncode(rows[i][j])}</{tag}>");
                writer.WriteLine("</tr>");
                if (i == 0) writer.WriteLine("</thead><tbody>");
            }
            writer.WriteLine("</tbody></table>");
        }
    }

    private static void WriteDxf(TextWriter writer, string title, string[][] rows)
    {
        writer.WriteLine("0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1021\n9\n$INSUNITS\n70\n4\n0\nENDSEC\n0\nSECTION\n2\nENTITIES");
        void Label(string text, long x, long y)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            string line = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
            if (Encoding.UTF8.GetByteCount(line) > 255)
                throw new InvalidOperationException("A DXF text label exceeds 255 bytes. Use Excel or HTML for long notes.");
            writer.WriteLine("0\nTEXT\n100\nAcDbEntity\n8\n0\n100\nAcDbText");
            writer.WriteLine(FormattableString.Invariant($"10\n{x}\n20\n{y}\n30\n0\n40\n100\n1\n{line}\n100\nAcDbText"));
        }
        Label(Notice, 0, 500);
        Label(title, 0, 250);
        long x = 0;
        for (int col = 0; col < rows[0].Length; col++)
        {
            for (int row = 0; row < rows.Length; row++) Label(rows[row][col], x, -200L * row);
            x += 150L * rows.Max(r => r[col].Length) + 400;
        }
        writer.WriteLine("0\nENDSEC\n0\nEOF");
    }
}
