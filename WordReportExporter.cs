using System.Runtime.InteropServices;
using System.Text;

namespace CSiNET8PluginExample1
{
    internal static class WordReportExporter
    {
        public static void Save(string destination, string html)
        {
            var wordType = Type.GetTypeFromProgID("Word.Application")
                ?? throw new InvalidOperationException("Word and PDF export require desktop Microsoft Word. Choose HTML to export without Word.");
            var extension = Path.GetExtension(destination).ToLowerInvariant();
            // Microsoft Word WdSaveFormat values.
            int format = extension switch
            {
                ".docx" => 12,
                ".pdf" => 17,
                _ => throw new ArgumentException("Choose a DOCX or PDF file.")
            };
            string input = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.html");
            string output = Path.Combine(Path.GetDirectoryName(destination)!, $"{Guid.NewGuid():N}{extension}");
            try
            {
                File.WriteAllText(input, html, Encoding.UTF8);
                ConvertReport(wordType, input, output, format);
                if (new FileInfo(output).Length == 0)
                    throw new IOException("Word created an empty report.");
                File.Move(output, destination, overwrite: true);
            }
            finally
            {
                File.Delete(input);
                File.Delete(output);
            }
        }

        private static void ConvertReport(Type wordType, string input, string output, int format)
        {
            dynamic word = Activator.CreateInstance(wordType)!;
            dynamic? documents = null, document = null;
            try
            {
                word.Visible = false;
                word.DisplayAlerts = 0;
                documents = word.Documents;
                document = documents.Open(input, ConfirmConversions: false, ReadOnly: true,
                    AddToRecentFiles: false, Visible: false);
                document.SaveAs2(output, FileFormat: format, AddToRecentFiles: false);
            }
            finally
            {
                try { document?.Close(SaveChanges: 0); }
                finally
                {
                    try { word.Quit(SaveChanges: 0); }
                    finally
                    {
                        if (document != null) Marshal.FinalReleaseComObject(document);
                        if (documents != null) Marshal.FinalReleaseComObject(documents);
                        Marshal.FinalReleaseComObject(word);
                    }
                }
            }
        }
    }
}
