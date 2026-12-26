using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace CSiNET8PluginExample1
{
    internal static class WordReportExporter
    {
        public static void Save(string destination, string html,IReadOnlyList<ReportDrawing>? drawings=null)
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
            var images = new List<string>();
            try
            {
                File.WriteAllText(input, LocalImages(html,input,images), Encoding.UTF8);
                ConvertReport(wordType,input,output,format,drawings??[]);
                if (new FileInfo(output).Length == 0)
                    throw new IOException("Word created an empty report.");
                File.Move(output, destination, overwrite: true);
            }
            finally
            {
                File.Delete(input);
                File.Delete(output);
                foreach (string image in images) File.Delete(image);
            }
        }

        // Word's HTML importer handles local image files more reliably than data URLs.
        internal static string LocalImages(string html, string prefix, List<string> files) =>
            Regex.Replace(html, @"(?<=src="")data:image/(png|jpeg);base64,([A-Za-z0-9+/=]+)(?="")", match =>
            {
                string path = prefix + "." + files.Count + (match.Groups[1].Value == "png" ? ".png" : ".jpg");
                files.Add(path);
                File.WriteAllBytes(path, Convert.FromBase64String(match.Groups[2].Value));
                return new Uri(path).AbsoluteUri;
            });

        private static void InsertDrawing(dynamic document,ReportDrawing drawing)
        {
            string temporary=Path.Combine(Path.GetTempPath(),$"helper-report-{Guid.NewGuid():N}.png");
            dynamic? range=null,find=null,shapes=null,picture=null,page=null;
            try
            {
                File.WriteAllBytes(temporary,drawing.Bytes());
                range=document.Content;find=range.Find;
                find.ClearFormatting();
                bool found=find.Execute(FindText:drawing.Marker,MatchCase:true,MatchWildcards:false,Forward:true,Wrap:0);
                if(!found)throw new InvalidOperationException("Word drawing marker missing; export aborted before saving.");
                range.Text="";range.Collapse(1);
                shapes=document.InlineShapes;
                picture=shapes.AddPicture(temporary,LinkToFile:false,SaveWithDocument:true,Range:range);
                page=document.PageSetup;double max=(double)page.PageWidth-(double)page.LeftMargin-(double)page.RightMargin;
                if(max>0&&(double)picture.Width>max){picture.LockAspectRatio=-1;picture.Width=(float)max;}
            }
            finally
            {
                foreach(object? value in new object?[]{page,picture,shapes,find,range})
                    if(value!=null&&Marshal.IsComObject(value))Marshal.FinalReleaseComObject(value);
                File.Delete(temporary);
            }
        }

        /// <summary>
        /// Converts a pre-built native OOXML .docx file to PDF using desktop Microsoft Word when available.
        /// Returns false with a clear message instead of throwing if Microsoft Word is not installed.
        /// </summary>
        internal static bool TryConvertDocxToPdf(string docxPath, string pdfPath, out string? error)
        {
            error = null;
            var wordType = Type.GetTypeFromProgID("Word.Application");
            if (wordType == null)
            {
                error = "Microsoft Word is not installed";
                return false;
            }
            string tempPdf = Path.Combine(Path.GetDirectoryName(pdfPath)!, $"{Guid.NewGuid():N}.pdf");
            dynamic? word = null, documents = null, document = null;
            try
            {
                word = Activator.CreateInstance(wordType)!;
                word.Visible = false;
                word.DisplayAlerts = 0;
                documents = word.Documents;
                document = documents.Open(docxPath, ConfirmConversions: false, ReadOnly: true,
                    AddToRecentFiles: false, Visible: false);
                document.ExportAsFixedFormat(tempPdf, 17);
                if (!File.Exists(tempPdf) || new FileInfo(tempPdf).Length == 0)
                {
                    error = "Word produced an empty PDF file.";
                    return false;
                }
                File.Move(tempPdf, pdfPath, overwrite: true);
                return true;
            }
            catch (Exception ex)
            {
                error = (ex.InnerException ?? ex).Message;
                return false;
            }
            finally
            {
                try { document?.Close(SaveChanges: 0); } catch { }
                try { word?.Quit(SaveChanges: 0); } catch { }
                try { if (document != null && Marshal.IsComObject(document)) Marshal.FinalReleaseComObject(document); } catch { }
                try { if (documents != null && Marshal.IsComObject(documents)) Marshal.FinalReleaseComObject(documents); } catch { }
                try { if (word != null && Marshal.IsComObject(word)) Marshal.FinalReleaseComObject(word); } catch { }
                try { if (File.Exists(tempPdf)) File.Delete(tempPdf); } catch { }
            }
        }

        private static void ConvertReport(Type wordType, string input, string output, int format,IReadOnlyList<ReportDrawing> drawings)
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
                foreach(var drawing in drawings)InsertDrawing(document,drawing);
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
