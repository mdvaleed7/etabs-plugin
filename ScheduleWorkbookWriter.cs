using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
namespace CSiNET8PluginExample1;
internal static partial class ScheduleExport
{
    internal static void WriteExcel(Stream output, DataTable table, DataTable? inputs,string? resultName=null)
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
                new XAttribute("name", i == 2 ? "Inputs" : resultName ?? (inputs == null ? "Schedule" : "Storeys")),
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

}
