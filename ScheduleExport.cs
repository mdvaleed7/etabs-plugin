using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace CSiNET8PluginExample1;

internal static class ScheduleExport
{
    private const string Notice = "Preliminary drafting only - no code checks.";

    internal static void Save(IWin32Window owner, DataTable table)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Export schedule",
            Filter = "Excel workbook (*.xlsx)|*.xlsx|Printable HTML (*.html)|*.html|DXF text table (*.dxf)|*.dxf",
            FileName = $"Schedule-{DateTime.Now:yyyyMMdd-HHmm}"
        };
        if (dialog.ShowDialog(owner) != DialogResult.OK) return;
        try
        {
            string ext = dialog.FilterIndex switch { 2 => ".html", 3 => ".dxf", _ => ".xlsx" };
            if (!Path.GetExtension(dialog.FileName).Equals(ext, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Use the {ext} extension for the selected format.");
            string title = string.IsNullOrWhiteSpace(table.TableName) ? "Member schedule" : table.TableName;
            var rows = table.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted)
                .Select(r => r.ItemArray.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "").ToArray())
                .Prepend(table.Columns.Cast<DataColumn>().Select(c => c.Caption).ToArray()).ToArray();
            if (rows.Length < 2 || rows[0].Length == 0)
                throw new InvalidOperationException("Add schedule data before exporting.");

            string temp = Path.Combine(Path.GetDirectoryName(dialog.FileName)!, Path.GetRandomFileName());
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                {
                    if (ext == ".xlsx") WriteExcel(stream, title, rows);
                    else
                    {
                        using var writer = new StreamWriter(stream);
                        if (ext == ".html") WriteHtml(writer, title, rows);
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

    private static void WriteExcel(Stream output, string title, string[][] rows)
    {
        if (rows.Length + 2 > 1048576 || rows[0].Length > 16384)
            throw new InvalidOperationException("The schedule exceeds Excel's worksheet size limit.");
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        void Part(string name, string xml)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(xml);
        }
        Part("[Content_Types].xml", """
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
              <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
            </Types>
            """);
        const string rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        static string Link(string type, string path) => $"""
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="{rel}/{type}" Target="{path}"/>
            </Relationships>
            """;
        Part("_rels/.rels", Link("officeDocument", "xl/workbook.xml"));
        Part("xl/_rels/workbook.xml.rels", Link("worksheet", "worksheets/sheet1.xml"));
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        Part("xl/workbook.xml", $"""
            <workbook xmlns="{ns}" xmlns:r="{rel}">
              <sheets><sheet name="Schedule" sheetId="1" r:id="rId1"/></sheets>
            </workbook>
            """);
        XElement Cell(string text)
        {
            if (text.Length > 32767)
                throw new InvalidOperationException("A schedule cell exceeds Excel's 32,767 character limit.");
            return new XElement(ns + "c", new XAttribute("t", "inlineStr"),
                new XElement(ns + "is", new XElement(ns + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));
        }
        using var sheet = zip.CreateEntry("xl/worksheets/sheet1.xml").Open();
        new XStreamingElement(ns + "worksheet",
            new XElement(ns + "cols", Enumerable.Range(0, rows[0].Length).Select(i =>
                new XElement(ns + "col", new XAttribute("min", i + 1), new XAttribute("max", i + 1),
                    new XAttribute("width", Math.Clamp(rows.Max(r => r[i].Length) + 3, 12, 80)),
                    new XAttribute("customWidth", 1)))),
            new XStreamingElement(ns + "sheetData", rows.Prepend([title]).Prepend([Notice])
                .Select(r => new XElement(ns + "row", r.Select(Cell))))).Save(sheet, SaveOptions.DisableFormatting);
    }

    private static void WriteHtml(TextWriter writer, string title, string[][] rows)
    {
        string heading = WebUtility.HtmlEncode(title);
        writer.WriteLine($$"""
            <!doctype html><html lang="en"><meta charset="utf-8"><title>{{heading}}</title>
            <style>
            body{margin:2rem;font:14px Arial,sans-serif;color:#19344a}
            table{border-collapse:collapse;width:100%}td,th{border:1px solid #95a8ba;padding:.4em;text-align:left;
            white-space:pre-wrap;overflow-wrap:anywhere}th{background:#e7eff7}tr{break-inside:avoid}
            @page{size:A4 landscape;margin:12mm}
            @media print{body{margin:0;font-size:9pt}button{display:none}thead{display:table-header-group} }
            </style><body><button onclick="window.print()">Print / Save as PDF</button>
            <h1>{{heading}}</h1><table><thead><tr><th colspan="{{rows[0].Length}}">{{Notice}}</th></tr>
            """);
        for (int i = 0; i < rows.Length; i++)
        {
            string tag = i == 0 ? "th" : "td";
            writer.Write("<tr>");
            foreach (string text in rows[i]) writer.Write($"<{tag}>{WebUtility.HtmlEncode(text)}</{tag}>");
            writer.WriteLine("</tr>");
            if (i == 0) writer.WriteLine("</thead><tbody>");
        }
        writer.WriteLine("</tbody></table></body></html>");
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
