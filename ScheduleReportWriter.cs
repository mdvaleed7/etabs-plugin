using System.Data;
using System.Globalization;
using System.Net;
namespace CSiNET8PluginExample1;

// Pure HTML writer shared by standalone and combined reports.
internal static partial class ScheduleExport
{
    private const string Notice = "Preliminary drafting only - no code checks.";

    internal static string[][] Rows(DataTable table) =>
        table.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted)
            .Select(r => r.ItemArray.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "").ToArray())
            .Prepend(table.Columns.Cast<DataColumn>().Select(c => c.Caption).ToArray()).ToArray();

    internal static void WriteStandaloneReport(TextWriter writer, DataTable table, DataTable? inputs, bool browser)
    {
        var at = DateTimeOffset.UtcNow;
        var capture=ReportCapture.Take(table,inputs,at);
        var result=capture.Result;var basis=capture.Basis;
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
        writer.WriteLine($"<p>Bound result/basis SHA256={capture.Digest}. {(basis==null?"Calculation basis NOT SUPPLIED.":"Result and supplied basis kept together.")}</p>");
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

}
