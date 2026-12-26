using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Net;
using System.Text;

namespace CSiNET8PluginExample1
{
    internal sealed record ReportHeader(string Project, string Reference, string Revision, string Author,
        string Company="", ReportDrawing? Logo=null, int? Decimals=null, bool TrimZeros=true,
        string Client="", string CheckedBy="", string ApprovedBy="",
        string PaperSize="A4", bool Landscape=true, bool ShowLogoInHeader=true, double LogoWidthCm=4.0);

    internal static class ReportPageLayout
    {
        internal static string NormalizePaper(string? paper) =>
            paper?.Trim().ToUpperInvariant() switch
            {
                "A3" => "A3",
                "A2" => "A2",
                "A1" => "A1",
                _ => "A4"
            };

        internal static (double WidthMm, double HeightMm) PaperDimensionsMm(string? paper, bool landscape)
        {
            (double w, double h) = NormalizePaper(paper) switch
            {
                "A3" => (297.0, 420.0),
                "A2" => (420.0, 594.0),
                "A1" => (594.0, 841.0),
                _ => (210.0, 297.0)
            };
            return landscape ? (h, w) : (w, h);
        }

        internal static string CssPageRule(string? paper, bool landscape, double marginMm = 12.0)
        {
            var (w, h) = PaperDimensionsMm(paper, landscape);
            string orient = landscape ? "landscape" : "portrait";
            return string.Format(CultureInfo.InvariantCulture,
                "@page{{size:{0:0.#}mm {1:0.#}mm;mso-page-orientation:{2};margin:{3:0.#}mm}}",
                w, h, orient, marginMm);
        }
    }

    internal static class ReportSummaryFilter
    {
        internal const int MaxSummaryRows = 12;

        private static readonly string[] CriticalMarkers =
        [
            "FAIL", "WARNING", "WARN", "NOT CHECKED", "UNSUPPORTED",
            "ERROR", "O/S", "EXCEED", "GOVERN", "TOTAL", "AVERAGE", "MAX", "MIN", "SUMMARY"
        ];

        internal static (string[][] Rows, int OmittedRows) Apply(string[][] rows, bool summaryMode)
        {
            if (!summaryMode || rows.Length <= MaxSummaryRows + 1)
                return (rows, 0);

            int dataCount = rows.Length - 1;
            var keepIndices = new SortedSet<int>();
            for (int i = 1; i <= Math.Min(5, dataCount); i++) keepIndices.Add(i);
            for (int i = Math.Max(1, dataCount - 2); i <= dataCount; i++) keepIndices.Add(i);

            for (int i = 1; i <= dataCount; i++)
            {
                if (rows[i].Any(cell => CriticalMarkers.Any(m => cell.Contains(m, StringComparison.OrdinalIgnoreCase))))
                    keepIndices.Add(i);
            }

            if (keepIndices.Count >= dataCount)
                return (rows, 0);

            var filtered = new List<string[]>(keepIndices.Count + 1) { rows[0] };
            foreach (int idx in keepIndices)
                filtered.Add(rows[idx]);

            return (filtered.ToArray(), dataCount - keepIndices.Count);
        }
    }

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
            ReportHeader? header = null, IEnumerable<ReportSection>? sections = null, IEnumerable<ReportCapture>? captures = null, IEnumerable<object>? items=null,bool wordCompatible=false,
            IReadOnlyDictionary<string, bool>? summaryModes = null)
        {
            var html = new StringBuilder();
            using var writer = new StringWriter(html, CultureInfo.InvariantCulture);
            string pageCss = ReportPageLayout.CssPageRule(header?.PaperSize ?? "A4", header?.Landscape ?? true, 12.0);
            html.AppendLine("<!doctype html>");
            html.AppendLine("<html lang=\"en\"><head><meta charset=\"utf-8\">");
            html.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
            var heading = E(string.IsNullOrWhiteSpace(title) ? "ETABS Session Report" : title.Trim());
            html.AppendLine($"<title>{heading}</title>");
            html.AppendLine($$$"""
                <style>
                body{font:14px Segoe UI,Arial,sans-serif;color:#172033;max-width:1100px;margin:32px auto;padding:0 20px}
                h1,h2{color:#173b70;break-after:avoid}pre{white-space:pre-wrap;overflow-wrap:anywhere;background:#f3f6fa;padding:14px;border:1px solid #d5deea}
                table{border-collapse:collapse;width:100%;table-layout:fixed}
                th,td{border:1px solid #aebbd0;padding:6px;text-align:left;vertical-align:top;white-space:pre-wrap;overflow-wrap:anywhere;word-wrap:break-word}
                th{background:#e9eff7}section{margin:24px 0}.note{border-left:4px solid #d39822;padding:10px 14px;background:#fff8e7}
                .summary-note{border-left:4px solid #173b70;padding:8px 12px;background:#e9eff7;margin:8px 0;font-size:13px}
                {{{pageCss}}}
                @media print{body{max-width:none;margin:0;padding:0}section{break-before:page}tr{break-inside:avoid}table{font-size:9pt}thead{display:table-header-group}}
                </style>
                """);
            html.AppendLine("</head><body>");
            if(header?.Logo is {} logo)
                html.AppendLine($"<img width=\"{Math.Max(1,Math.Min(260,(int)(80.0*logo.Width/logo.Height)))}\" style=\"max-width:{Math.Clamp(header.LogoWidthCm, 1.0, 10.0).ToString("0.#", CultureInfo.InvariantCulture)}cm;height:auto\" alt=\"{E(logo.Caption)}\" src=\"{logo.DataUri}\">");
            if(!string.IsNullOrWhiteSpace(header?.Company))html.AppendLine($"<p><strong>{E(header.Company).Replace("\n", "<br>")}</strong></p>");
            html.AppendLine($"<h1>{heading}</h1>");
            if(header?.Decimals is int places)
                html.AppendLine($"<p>Captured floating-point results displayed to {places} decimal places. Small nonzero values retain precision. Inputs and snapshot digests use original values.</p>");
            html.AppendLine($"<p>Generated {E(createdAt.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture))}</p>");
            if (header != null)
            {
                html.AppendLine("<table><tr><th>Project</th><th>Document</th><th>Revision</th><th>Prepared by</th></tr>");
                html.AppendLine($"<tr><td>{E(header.Project)}</td><td>{E(header.Reference)}</td><td>{E(header.Revision)}</td><td>{E(header.Author)}</td></tr>");
                if (!string.IsNullOrWhiteSpace(header.Client) || !string.IsNullOrWhiteSpace(header.CheckedBy) || !string.IsNullOrWhiteSpace(header.ApprovedBy))
                {
                    html.AppendLine("<tr><th>Client</th><th>Checked by</th><th>Approved by</th><th>Layout</th></tr>");
                    html.AppendLine($"<tr><td>{E(header.Client)}</td><td>{E(header.CheckedBy)}</td><td>{E(header.ApprovedBy)}</td><td>{E(ReportPageLayout.NormalizePaper(header.PaperSize))} {(header.Landscape ? "Landscape" : "Portrait")}</td></tr>");
                }
                html.AppendLine("</table>");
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
                bool isSummary = summaryModes != null && summaryModes.TryGetValue(capture.Digest, out bool sm) && sm;
                BeginSection(capture.Title);
                html.AppendLine($"<p>Bound result/basis SHA256={capture.Digest}. {(basis==null?"Calculation basis NOT SUPPLIED.":"Result and supplied basis kept as one capture.")}</p>");
                void Sub(ReportSection item,string label, bool allowSummary)
                {
                    html.AppendLine($"<h3>{E(label+" • "+item.Title)}</h3>");
                    string[][] raw = ReferenceEquals(item,result)?item.Display(header?.Decimals,header?.TrimZeros??true):item.Rows;
                    var (displayRows, omitted) = ReportSummaryFilter.Apply(raw, allowSummary && isSummary);
                    if (omitted > 0)
                        html.AppendLine($"<p class=\"summary-note\">SUMMARY VIEW: showing {displayRows.Length - 1} key/governing rows of {raw.Length - 1} ({omitted} intermediate rows omitted; all FAIL / WARNING / NOT CHECKED rows retained). Select Detailed mode for full table.</p>");
                    ScheduleExport.WriteReportTable(writer,item.Title,displayRows,
                        FormattableString.Invariant($"Snapshot {item.At:yyyy-MM-dd HH:mm:ss zzz} · {item.Context} at capture. Snapshot SHA256={item.Digest}."));
                }
                Sub(result,"Result", true);
                if(basis!=null)Sub(basis,"Calculation inputs / basis", false);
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
