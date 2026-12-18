using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Net;
using System.Text;

namespace CSiNET8PluginExample1
{
    internal static class HtmlReportGenerator
    {
        public static string Build(DateTimeOffset createdAt, string loadLog, string windLog,
            IReadOnlyList<SlabData> slabs, IEnumerable<DataTable> tables, string title)
        {
            var html = new StringBuilder();
            html.AppendLine("<!doctype html>");
            html.AppendLine("<html lang=\"en\"><head><meta charset=\"utf-8\">");
            html.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
            var heading = E(string.IsNullOrWhiteSpace(title) ? "ETABS Session Report" : title.Trim());
            html.AppendLine($"<title>{heading}</title>");
            html.AppendLine("<style>body{font:14px Segoe UI,Arial,sans-serif;color:#172033;max-width:1100px;margin:32px auto;padding:0 20px}h1,h2{color:#173b70}pre{white-space:pre-wrap;overflow-wrap:anywhere;background:#f3f6fa;padding:14px;border:1px solid #d5deea}table{border-collapse:collapse;width:100%}th,td{border:1px solid #aebbd0;padding:7px;text-align:left;vertical-align:top}th{background:#e9eff7}section{margin:24px 0}.note{border-left:4px solid #d39822;padding:10px 14px;background:#fff8e7}@media print{body{max-width:none;margin:0;padding:0}section{break-inside:avoid}table{font-size:10pt}}</style>");
            html.AppendLine("</head><body>");
            html.AppendLine($"<h1>{heading}</h1>");
            html.AppendLine($"<p>Generated {E(createdAt.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture))}</p>");
            AppendLogSection(html, "Load and seismic setup log", loadLog);
            AppendLogSection(html, "Wind automation log", windLog);
            AppendSlabs(html, slabs);
            foreach (var table in tables)
            {
                html.AppendLine($"<section><h2>{E(table.TableName)}</h2>");
                html.AppendLine($"<p>{E(table.ExtendedProperties["model"] as string)} · {E(table.ExtendedProperties["units"] as string)} · {table.Rows.Count} rows. Read at export using current ETABS display filters.</p>");
                html.Append("<table><thead><tr>");
                foreach (DataColumn column in table.Columns)
                    html.Append($"<th>{E(column.ColumnName)}</th>");
                html.AppendLine("</tr></thead><tbody>");
                foreach (DataRow row in table.Rows)
                {
                    html.Append("<tr>");
                    foreach (var cell in row.ItemArray) html.Append($"<td>{E(Convert.ToString(cell, CultureInfo.InvariantCulture))}</td>");
                    html.AppendLine("</tr>");
                }
                html.AppendLine("</tbody></table></section>");
            }
            html.AppendLine("<section class=\"note\">Session logs and cached slab results may predate the selected ETABS tables. Check the model revision, display filters and analysis status before comparing results. Export adds no design checks.</section>");
            html.AppendLine("</body></html>");
            return html.ToString();
        }

        private static void AppendLogSection(StringBuilder html, string title, string text)
        {
            html.AppendLine($"<section><h2>{E(title)}</h2><pre>{E(text)}</pre></section>");
        }

        private static void AppendSlabs(StringBuilder html, IReadOnlyList<SlabData> slabs)
        {
            html.AppendLine("<section><h2>Slab screening</h2>");
            if (slabs.Count == 0)
            {
                html.AppendLine("<p>No slab screening results are present in this session.</p></section>");
                return;
            }

            html.AppendLine("<table><thead><tr><th>Object</th><th>Story</th><th>Type</th><th>Panel (mm)</th><th>Model / trial thickness (mm)</th><th>Status</th><th>Top steel X / Y</th><th>Bottom steel X / Y</th><th>Notes</th></tr></thead><tbody>");
            foreach (var slab in slabs)
            {
                html.AppendLine("<tr>" +
                    $"<td>{E(slab.Name)}</td><td>{E(slab.StoryName)}</td><td>{E(slab.Type.ToString())}</td>" +
                    $"<td>{N(slab.Lx)} × {N(slab.Ly)}</td><td>{N(slab.ModelThickness)} / {N(slab.Thickness)}</td>" +
                    $"<td>{E(slab.DesignStatus)}</td><td>{E(slab.Bars_x_top)} / {E(slab.Bars_y_top)}</td>" +
                    $"<td>{E(slab.Bars_x_bot)} / {E(slab.Bars_y_bot)}</td><td>{E(slab.Notes)}</td></tr>");
            }
            html.AppendLine("</tbody></table></section>");
        }

        private static string E(string? value) => WebUtility.HtmlEncode(value ?? "");

        private static string N(double value) => double.IsFinite(value)
            ? value.ToString("0.##", CultureInfo.InvariantCulture)
            : "—";
    }
}
