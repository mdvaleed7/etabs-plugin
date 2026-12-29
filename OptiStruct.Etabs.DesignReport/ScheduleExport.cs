using System.Data;
using System.Globalization;
using System.Text;

namespace CSiNET8PluginExample1;

internal static partial class ScheduleExport
{
    private static void SaveFile(IWin32Window owner, DataTable table, DataTable? inputs, Func<byte[]> buildDocx)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Export schedule",
            Filter = "Excel workbook (*.xlsx)|*.xlsx|Printable HTML (*.html)|*.html|DXF text table (*.dxf)|*.dxf|" +
                "Word document (*.docx)|*.docx|PDF via desktop Word (*.pdf)|*.pdf|CSV result rows only (*.csv)|*.csv",
            FileName = $"Schedule-{DateTime.Now:yyyyMMdd-HHmm}"
        };
        if (dialog.ShowDialog(owner) != DialogResult.OK) return;
        try
        {
            string ext = dialog.FilterIndex switch { 2 => ".html", 3 => ".dxf", 4 => ".docx", 5 => ".pdf", 6 => ".csv", _ => ".xlsx" };
            if (!Path.GetExtension(dialog.FileName).Equals(ext, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Use the {ext} extension for the selected format.");
            if (ext is ".docx" or ".pdf")
            {
                // Word's HTML import can ignore landscape orientation and crop the last columns.
                string file = Path.Combine(Path.GetDirectoryName(dialog.FileName)!, $"{Guid.NewGuid():N}.docx");
                var bytes = buildDocx();
                var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
                try
                {
                    using (output) output.Write(bytes);
                    if (ext == ".docx") File.Move(file, dialog.FileName, overwrite: true);
                    else if (!WordReportExporter.TryConvertDocxToPdf(file, dialog.FileName, out var error))
                        throw new IOException($"PDF export failed. {error} Choose Word to save a DOCX without conversion.");
                }
                finally { File.Delete(file); }
                return;
            }

            string title = string.IsNullOrWhiteSpace(table.TableName) ? "Member schedule" : table.TableName;
            var rows = Rows(table);
            if (rows.Length < 2 || rows[0].Length == 0)
                throw new InvalidOperationException("Add schedule data before exporting.");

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
                        else if(ext==".csv")WriteCsv(writer,rows);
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

    internal static void WriteCsv(TextWriter writer,string[][] rows)
    {
        static string Field(string value)
        {
            string text=value.TrimStart();
            if(text.Length>0&&"=+-@".Contains(text[0])&&
                !(double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double number)&&double.IsFinite(number)))value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        foreach(var row in rows)writer.WriteLine(string.Join(",",row.Select(Field)));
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
