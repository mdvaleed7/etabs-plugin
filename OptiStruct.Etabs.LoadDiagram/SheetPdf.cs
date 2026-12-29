using System.Globalization;
using System.IO.Compression;
using System.Text;
using Media = System.Windows.Media;
using Imaging = System.Windows.Media.Imaging;

namespace CSiNET8PluginExample1;

// All geometry is in points from the upper left. Only the generated drawing operators enter the PDF.
internal sealed class SheetPdf
{
    internal const double PointsPerMm = 72.0 / 25.4;
    internal readonly double Width, Height;
    private readonly List<byte[]> objects = [];
    private readonly List<int> pages = [];
    private readonly StringBuilder commands = new();
    private readonly Dictionary<string, int> images = [];
    private readonly HashSet<int> used = [];
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Encoding Latin = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
    private static readonly Media.Typeface Normal = new("Arial");
    private static readonly Media.Typeface Bold = new(new Media.FontFamily("Arial"), System.Windows.FontStyles.Normal,
        System.Windows.FontWeights.Bold, System.Windows.FontStretches.Normal);

    internal int Number => pages.Count + 1;

    internal SheetPdf(string paper, bool landscape)
    {
        var (w, h) = ReportPageLayout.PaperDimensionsMm(paper, landscape);
        Width = w * PointsPerMm;
        Height = h * PointsPerMm;
        Add("<< /Type /Catalog /Pages 2 0 R >>");
        objects.Add([]); // Filled when the total page count is known.
        foreach (var family in new[] { "Helvetica", "Helvetica-Bold" })
            Add($"<< /Type /Font /Subtype /Type1 /BaseFont /{family} /Encoding /WinAnsiEncoding >>");
        BeginPage();
    }

    private int Add(string text)
    {
        objects.Add(Encoding.ASCII.GetBytes(text));
        return objects.Count;
    }

    private int StreamObject(byte[] data, string attributes = "")
    {
        using var zipped = new MemoryStream();
        using (var compressor = new ZLibStream(zipped, CompressionLevel.Fastest, true)) compressor.Write(data);
        using var body = new MemoryStream();
        body.Write(Encoding.ASCII.GetBytes($"<< {attributes} /Length {zipped.Length} /Filter /FlateDecode >>\nstream\n"));
        zipped.WriteTo(body);
        body.Write("\nendstream"u8);
        objects.Add(body.ToArray());
        return objects.Count;
    }

    private static string F(double n) => double.IsFinite(n)
        ? n.ToString("0.####", Inv) : throw new InvalidDataException("Nonfinite drawing coordinate.");
    private static string Colour(string hex)
    {
        if (hex.Length != 7 || hex[0] != '#' || !int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, Inv, out var rgb))
            throw new InvalidDataException("Invalid sheet colour.");
        return $"{F((rgb >> 16) / 255d)} {F(((rgb >> 8) & 255) / 255d)} {F((rgb & 255) / 255d)}";
    }

    private void Op(string text) => commands.Append(text).Append('\n');
    private void BeginPage() => Op($"1 0 0 -1 0 {F(Height)} cm 1 J 1 j");
    private void FinishPage()
    {
        int stream = StreamObject(Encoding.ASCII.GetBytes(commands.ToString()));
        var graphics = string.Join(" ", used.Select(i => $"/I{i} {i} 0 R"));
        pages.Add(Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {F(Width)} {F(Height)}] " +
            $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> /XObject << {graphics} >> >> /Contents {stream} 0 R >>"));
        commands.Clear();
        used.Clear();
    }

    internal void NewPage() { FinishPage(); BeginPage(); }

    internal void Save(string destination)
    {
        if (!Path.GetExtension(destination).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a .pdf file.");
        FinishPage();
        objects[1] = Encoding.ASCII.GetBytes($"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(" ", pages.Select(i => $"{i} 0 R"))}] >>");
        string path = Path.GetFullPath(destination);
        string staging = Path.Combine(Path.GetDirectoryName(path)!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                void Put(string text) => file.Write(Encoding.ASCII.GetBytes(text));
                Put("%PDF-1.4\n");
                var offsets = new List<long>();
                foreach (byte[] obj in objects)
                {
                    offsets.Add(file.Position);
                    Put($"{offsets.Count} 0 obj\n");
                    file.Write(obj);
                    Put("\nendobj\n");
                }
                long xref = file.Position;
                Put($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
                foreach (long offset in offsets) Put($"{offset:D10} 00000 n \n");
                Put($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            }
            File.Move(staging, path, true);
        }
        finally { if (File.Exists(staging)) File.Delete(staging); }
    }

    internal void Rect(double x, double y, double w, double h, string fill) =>
        Op($"{Colour(fill)} rg {F(x)} {F(y)} {F(w)} {F(h)} re f");

    internal void Clip(double x, double y, double w, double h) =>
        Op($"q {F(x)} {F(y)} {F(w)} {F(h)} re W n");
    internal void Restore() => Op("Q");

    internal void Line(double x, double y, double u, double v, string colour, double weight = 0.65, bool dashed = false)
    {
        Op($"{Colour(colour)} RG {F(weight)} w {(dashed ? "[3 2]" : "[]")} 0 d {F(x)} {F(y)} m {F(u)} {F(v)} l S");
    }

    internal void Dot(double x, double y, string colour, double diameter = 4) =>
        Op($"{Colour(colour)} RG {F(diameter)} w [] 0 d {F(x)} {F(y)} m {F(x)} {F(y)} l S");

    internal void Polygon(IReadOnlyList<(double X, double Y)> vertices, string? fill, string stroke, bool dashed, bool clip)
    {
        if (vertices.Count < 3) throw new InvalidDataException("Incomplete panel outline.");
        Op($"q {Colour(stroke)} RG 0.8 w {(dashed ? "[4 2]" : "[]")} 0 d");
        if (fill != null) Op($"{Colour(fill)} rg");
        for (int i = 0; i < vertices.Count; i++) Op($"{F(vertices[i].X)} {F(vertices[i].Y)} {(i == 0 ? "m" : "l")}");
        Op("h " + (clip ? "W " : "") + (fill != null ? "B" : "S"));
        if (!clip) Restore();
    }

    internal void Png(byte[] bytes, int width, int height, double a, double b, double c, double d, double x, double y, bool fade)
    {
        string key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)) + fade;
        if (!images.TryGetValue(key, out int id))
        {
            using var raw = new MemoryStream(bytes, false);
            var frame = new Imaging.PngBitmapDecoder(raw, Imaging.BitmapCreateOptions.PreservePixelFormat,
                Imaging.BitmapCacheOption.OnDemand).Frames[0];
            if (width != frame.PixelWidth || height != frame.PixelHeight || width <= 0 || height <= 0 || (long)width * height > 32_000_000)
                throw new InvalidDataException("Invalid or excessive embedded image dimensions.");
            var bitmap = new Imaging.FormatConvertedBitmap(frame, Media.PixelFormats.Bgra32, null, 0);
            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            var rgb = new byte[width * height * 3];
            for (int i = 0, j = 0; i < pixels.Length; i += 4)
            {
                double alpha = pixels[i + 3] / 255.0 * (fade ? .45 : 1);
                for (int k = 2; k >= 0; --k) rgb[j++] = (byte)Math.Round(255 - alpha * (255 - pixels[i + k]));
            }
            id = StreamObject(rgb, $"/Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8");
            images.Add(key, id);
        }
        used.Add(id);
        // PDF images begin at the bottom left while calibrated images use top-left pixel coordinates.
        Op($"q {F(a)} {F(b)} {F(-c)} {F(-d)} {F(x + c)} {F(y + d)} cm /I{id} Do Q");
    }

    private static Media.FormattedText Label(string text, double size, bool bold) =>
        new(text, Inv, System.Windows.FlowDirection.LeftToRight, bold ? Bold : Normal,
            size, Media.Brushes.Black, 1.0);

    internal static double Measure(string text, double size, bool bold = false) =>
        string.IsNullOrEmpty(text) ? 0 : Label(text, size, bold).WidthIncludingTrailingWhitespace;

    internal static IEnumerable<string> Wrap(string value, double width, double size, bool bold = false)
    {
        if (width <= size) throw new InvalidDataException("No space for a drawing label.");
        foreach (var paragraph in value.ReplaceLineEndings("\n").Split('\n'))
        {
            string rest = paragraph.Trim();
            if (rest.Length == 0) { yield return ""; continue; }
            while (rest.Length > 0)
            {
                int end = Math.Min(rest.Length, Math.Max(2, (int)(width * 5 / size)));
                if (Measure(rest[..end], size, bold) > width * .985)
                {
                    int lo = 1, hi = end;
                    while (lo < hi)
                    {
                        int middle = (lo + hi + 1) / 2;
                        if (Measure(rest[..middle], size, bold) <= width * .985) lo = middle;
                        else hi = middle - 1;
                    }
                    end = lo;
                }
                if (end < rest.Length)
                {
                    int cut = rest.LastIndexOf(' ', end);
                    if (cut > 0) end = cut;
                    if (char.IsHighSurrogate(rest[end - 1])) end += end == 1 ? 1 : -1;
                }
                yield return rest[..end].TrimEnd();
                rest = rest[end..].TrimStart();
            }
        }
    }

    internal void Text(string? text, double x, double y, double size, string colour,
        bool bold = false, double maxWidth = double.PositiveInfinity, bool centred = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        text = text.ReplaceLineEndings(" ").Replace('\t', ' ');
        var label = Label(text, size, bold);
        double scale = Math.Min(1, maxWidth / Math.Max(.01, label.WidthIncludingTrailingWhitespace));
        if (centred) x -= label.WidthIncludingTrailingWhitespace * scale / 2;
        Op($"q {Colour(colour)} rg {F(scale)} 0 0 1 {F(x)} {F(y)} cm");
        byte[] encoded = Latin.GetBytes(text);
        if (Latin.GetString(encoded) == text)
        {
            // Hex strings keep punctuation and untrusted ETABS names out of the operator stream.
            Op($"BT /F{(bold ? 2 : 1)} {F(size)} Tf 1 0 0 -1 0 {F(label.Baseline)} Tm <{Convert.ToHexString(encoded)}> Tj ET");
        }
        else
        {
            // Use Windows font fallback for non-Latin titles and retain the original text for extraction.
            Op($"/Span << /ActualText <FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text))}> >> BDC");
            Op("BT /F1 1 Tf 3 Tr 1 0 0 -1 0 1 Tm ( ) Tj ET");
            var outline = label.BuildGeometry(new System.Windows.Point(0, 0))
                .GetFlattenedPathGeometry(.04, Media.ToleranceType.Absolute);
            foreach (var figure in outline.Figures)
            {
                Op($"{F(figure.StartPoint.X)} {F(figure.StartPoint.Y)} m");
                foreach (var segment in figure.Segments)
                {
                    if (segment is Media.PolyLineSegment line)
                        foreach (var point in line.Points) Op($"{F(point.X)} {F(point.Y)} l");
                    else if (segment is Media.LineSegment single)
                        Op($"{F(single.Point.X)} {F(single.Point.Y)} l");
                }
                Op("h");
            }
            Op("f* EMC");
        }
        Restore();
    }
}
