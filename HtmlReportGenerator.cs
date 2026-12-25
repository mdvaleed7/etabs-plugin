using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Net;
using System.Text;

namespace CSiNET8PluginExample1
{
    internal sealed record ReportHeader(string Project, string Reference, string Revision, string Author,
        string Company="", ReportDrawing? Logo=null, int? Decimals=null, bool TrimZeros=true);

    internal sealed record ReportSection(string Title, DateTimeOffset At, string Context, string[][] Rows)
    {
        private int[] NumericColumns {get;init;}=[];
        internal string[][] Display(int? decimals,bool trim)
        {
            if(decimals==null)return Rows;
            if(decimals is <0 or >12)throw new ArgumentOutOfRangeException(nameof(decimals));
            string format=trim?"0"+(decimals==0?"":"."+new string('#',decimals.Value)):"F"+decimals.Value;
            var rows=Rows.Select(r=>r.ToArray()).ToArray();
            foreach(var row in rows.Skip(1))
                foreach(int i in NumericColumns)
                    if(double.TryParse(row[i],NumberStyles.Float,CultureInfo.InvariantCulture,out double x)&&double.IsFinite(x))
                    {
                        string formatted=x.ToString(format,CultureInfo.InvariantCulture);
                        // Never present a small nonzero result as zero.
                        if(x==0||formatted.Any(c=>c>='1'&&c<='9'))row[i]=formatted;
                    }
            return rows;
        }
        internal ReportSection? Inputs { get; init; }
        internal IReadOnlyList<ReportDrawing> Drawings { get; init; } = [];

        internal static ReportSection CaptureBundle(DataTable table, DataTable? inputs, DateTimeOffset at)
        {
            // Compatibility for existing section-based report callers; one capture implementation.
            var capture=ReportCapture.Take(table,inputs,at);
            return capture.Result with { Inputs=capture.Basis };
        }

        internal static ReportSection Capture(DataTable table, DateTimeOffset at, string context)
        {
            var rows = ScheduleExport.Rows(table);
            if (rows.Length < 2 || rows[0].Length == 0)
                throw new InvalidOperationException("Run the tool and populate the table before adding it to Reports.");
            string title = string.IsNullOrWhiteSpace(table.TableName) ? "Schedule" : table.TableName;
            return new ReportSection(title, at, context, rows){
                NumericColumns=table.Columns.Cast<DataColumn>().Where(c=>c.DataType==typeof(double)||c.DataType==typeof(float)).Select(c=>c.Ordinal).ToArray()
            };
        }

        internal string Digest => ReportEvidence.Digest(Title, Context, Rows);
        internal string BundleDigest => ReportEvidence.Digest(Title, "Report bundle", [
            [Digest, Inputs?.Digest ?? "", .. Drawings.Select(d => ReportEvidence.Digest(d.Caption,d.Source,[[d.OriginalDigest,d.PngDigest]]))] ]);
        internal string Size => Rows.Length == 2 ? "1 row" : $"{Rows.Length - 1} rows";
        public override string ToString() => $"{At:HH:mm:ss}   {Title}   •   {Size}   •   {Context}";
    }

    internal static class HtmlReportGenerator
    {
        public static string Build(DateTimeOffset createdAt, string? loadLog, string? windLog,
            IReadOnlyList<SlabData>? slabs, IEnumerable<DataTable> tables, string title,
            ReportHeader? header = null, IEnumerable<ReportSection>? sections = null, IEnumerable<ReportCapture>? captures = null, IEnumerable<object>? items=null,bool wordCompatible=false)
        {
            var html = new StringBuilder();
            using var writer = new StringWriter(html, CultureInfo.InvariantCulture);
            html.AppendLine("<!doctype html>");
            html.AppendLine("<html lang=\"en\"><head><meta charset=\"utf-8\">");
            html.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
            var heading = E(string.IsNullOrWhiteSpace(title) ? "ETABS Session Report" : title.Trim());
            html.AppendLine($"<title>{heading}</title>");
            html.AppendLine("""
                <style>
                body{font:14px Segoe UI,Arial,sans-serif;color:#172033;max-width:1100px;margin:32px auto;padding:0 20px}
                h1,h2{color:#173b70;break-after:avoid}pre{white-space:pre-wrap;overflow-wrap:anywhere;background:#f3f6fa;padding:14px;border:1px solid #d5deea}
                table{border-collapse:collapse;width:100%;table-layout:fixed}
                th,td{border:1px solid #aebbd0;padding:6px;text-align:left;vertical-align:top;white-space:pre-wrap;overflow-wrap:anywhere;word-wrap:break-word}
                th{background:#e9eff7}section{margin:24px 0}.note{border-left:4px solid #d39822;padding:10px 14px;background:#fff8e7}
                @page{size:297mm 210mm;mso-page-orientation:landscape;margin:12mm}
                @media print{body{max-width:none;margin:0;padding:0}section{break-before:page}tr{break-inside:avoid}table{font-size:9pt}thead{display:table-header-group}}
                </style>
                """);
            html.AppendLine("</head><body>");
            if(header?.Logo is {} logo)
                html.AppendLine($"<img width=\"{Math.Max(1,Math.Min(180,(int)(80.0*logo.Width/logo.Height)))}\" alt=\"{E(logo.Caption)}\" src=\"{logo.DataUri}\">");
            if(!string.IsNullOrWhiteSpace(header?.Company))html.AppendLine($"<p><strong>{E(header.Company)}</strong></p>");
            html.AppendLine($"<h1>{heading}</h1>");
            if(header?.Decimals is int places)
                html.AppendLine($"<p>Captured floating-point results displayed to {places} decimal places. Small nonzero values retain precision. Inputs and snapshot digests use original values.</p>");
            html.AppendLine($"<p>Generated {E(createdAt.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture))}</p>");
            if (header != null)
            {
                html.AppendLine("<table><tr><th>Project</th><th>Document</th><th>Revision</th><th>Prepared by</th></tr>");
                html.AppendLine($"<tr><td>{E(header.Project)}</td><td>{E(header.Reference)}</td><td>{E(header.Revision)}</td><td>{E(header.Author)}</td></tr></table>");
            }
            html.AppendLine("<p class=\"note\">Draft for review, NOT FOR CONSTRUCTION. Captured tables, logs and slab results can predate the current model. Check the revision, units, display filters and analysis status before comparing results. Export adds no design checks.</p>");
            int contentsAt = html.Length;
            var contents = new StringBuilder("<h2>Contents</h2><ol>");
            int number = 0;
            string BeginSection(string name)
            {
                string caption = $"{++number}. {name}";
                contents.AppendLine($"<li><a href=\"#item{number}\">{E(name)}</a></li>");
                html.AppendLine($"<section id=\"item{number}\"><h2>{E(caption)}</h2>");
                return caption;
            }
            void AddTable(string name, string[][] rows, string note)
            {
                ScheduleExport.WriteReportTable(writer, BeginSection(name), rows, note);
                html.AppendLine("</section>");
            }
            void AddCapture(ReportCapture capture)
            {
                var result=capture.Result;var basis=capture.Basis;
                BeginSection(capture.Title);
                html.AppendLine($"<p>Bound result/basis SHA256={capture.Digest}. {(basis==null?"Calculation basis NOT SUPPLIED.":"Result and supplied basis kept as one capture.")}</p>");
                void Sub(ReportSection item,string label)
                {
                    html.AppendLine($"<h3>{E(label+" • "+item.Title)}</h3>");
                    ScheduleExport.WriteReportTable(writer,item.Title,ReferenceEquals(item,result)?item.Display(header?.Decimals,header?.TrimZeros??true):item.Rows,
                        FormattableString.Invariant($"Snapshot {item.At:yyyy-MM-dd HH:mm:ss zzz} · {item.Context} at capture. Snapshot SHA256={item.Digest}."));
                }
                Sub(result,"Result");
                if(basis!=null)Sub(basis,"Calculation inputs / basis");
                html.AppendLine("</section>");
            }
            void AddDrawing(ReportDrawing drawing)
            {
                BeginSection("Drawing • "+drawing.Caption);
                html.AppendLine($"<p>{E(drawing.Source)} · {E(drawing.Filename)} · {drawing.Width}×{drawing.Height} px · Captured {drawing.At:O}.</p>");
                html.AppendLine($"<p>Original SHA256={drawing.OriginalDigest}; normalized PNG SHA256={drawing.PngDigest}; {(drawing.Association==null?"No result association.":"Associated result SHA256="+drawing.Association)}. Drawing/model identity and engineering approval NOT CHECKED.</p>");
                if(wordCompatible)html.AppendLine($"<p>{E(drawing.Marker)}</p>");
                else html.AppendLine($"<img style=\"max-width:100%;height:auto\" alt=\"{E(drawing.Caption)}\" src=\"{drawing.DataUri}\" />");
                html.AppendLine("</section>");
            }
            if(items!=null)
            {
                if(captures!=null)throw new InvalidOperationException("Use one report item roster.");
                var roster=items.ToArray();ReportDrawing.ValidateRoster(roster);
                foreach(var entry in roster)
                    if(entry is ReportCapture capture)AddCapture(capture);else AddDrawing((ReportDrawing)entry);
            }
            else foreach(var capture in captures??[])AddCapture(capture);
            foreach (var saved in sections ?? [])
            {
                AddTable(saved.Title, saved.Rows, FormattableString.Invariant($"Snapshot {saved.At:yyyy-MM-dd HH:mm:ss zzz} · {saved.Context} at capture · {saved.Size}. Values were not refreshed. Snapshot SHA256={saved.Digest}; bundle SHA256={saved.BundleDigest}."));
                if (saved.Inputs is { } inputs)
                    AddTable(inputs.Title, inputs.Rows, $"{inputs.Context}; input snapshot SHA256={inputs.Digest}.");
                foreach (var drawing in saved.Drawings) AddDrawing(drawing);
            }
            foreach (var table in tables)
            {
                if (table.Columns.Count == 0) throw new InvalidDataException($"No columns returned for {table.TableName}.");
                AddTable(table.TableName, ScheduleExport.Rows(table),
                    $"{ReportSource.Describe(table)}; {table.Rows.Count} rows; table snapshot SHA256={ReportEvidence.Digest(table.TableName, ReportSource.Describe(table), ScheduleExport.Rows(table))}.");
            }
            if (slabs != null)
            {
                BeginSection("Slab screening - source-time provenance NOT VERIFIED");
                AppendSlabs(html, slabs);
            }
            void AppendLogSection(string name, string? log)
            {
                if (log == null) return;
                BeginSection(name + " - historical session log; source-time provenance NOT VERIFIED");
                html.AppendLine($"<pre>{E(log)}</pre></section>");
            }
            AppendLogSection("Load and seismic setup log", loadLog);
            AppendLogSection("Wind automation log", windLog);
            if (number == 0)
                throw new InvalidOperationException("Add a report section, check a model table or include a session result first.");
            html.Insert(contentsAt, contents.AppendLine("</ol>").ToString());
            html.AppendLine("</body></html>");
            return html.ToString();
        }

        private static void AppendSlabs(StringBuilder html, IReadOnlyList<SlabData> slabs)
        {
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
