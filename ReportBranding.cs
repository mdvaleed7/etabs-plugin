using System.Drawing;
using System.Globalization;
using System.Text.Json;

namespace CSiNET8PluginExample1;

/// <summary>
/// Persistent company title-block branding, page layout and number-format preferences
/// shared across Reports, Loading Diagrams and the Fluent Hub.
/// Stored under %AppData%\EtabsHelper\branding.json.
/// </summary>
internal sealed class ReportBranding
{
    public string Company { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string ProjectRef { get; set; } = "";
    public string Revision { get; set; } = "R0";
    public string Client { get; set; } = "";
    public string DesignedBy { get; set; } = "";
    public string DesignedByOrg { get; set; } = "";
    public string CheckedBy { get; set; } = "";
    public string ApprovedBy { get; set; } = "";

    public string LogoPngBase64 { get; set; } = "";
    public string LogoFilename { get; set; } = "";
    public double LogoWidthCm { get; set; } = 4.0;
    public bool ShowLogoInHeader { get; set; } = true;

    public bool RoundResults { get; set; } = true;
    public int DecimalPlaces { get; set; } = 3;
    public bool TrimTrailingZeros { get; set; } = true;

    public string PaperSize { get; set; } = "A4";
    public bool Landscape { get; set; } = false;

    internal static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EtabsHelper");

    internal static string DefaultFilePath => Path.Combine(DefaultFolder, "branding.json");

    internal bool HasLogo => !string.IsNullOrWhiteSpace(LogoPngBase64);

    internal bool HasAny =>
        HasLogo ||
        !string.IsNullOrWhiteSpace(Company) ||
        !string.IsNullOrWhiteSpace(ProjectName) ||
        !string.IsNullOrWhiteSpace(ProjectRef) ||
        !string.IsNullOrWhiteSpace(Client) ||
        !string.IsNullOrWhiteSpace(DesignedBy) ||
        !string.IsNullOrWhiteSpace(DesignedByOrg) ||
        !string.IsNullOrWhiteSpace(CheckedBy) ||
        !string.IsNullOrWhiteSpace(ApprovedBy);

    internal byte[]? TryGetLogoBytes()
    {
        if (!HasLogo) return null;
        try
        {
            byte[] raw = Convert.FromBase64String(LogoPngBase64);
            // Validate PNG header before trusting persisted bytes.
            _ = ReportDrawing.ProbeOriginal(raw);
            return raw;
        }
        catch
        {
            return null;
        }
    }

    internal ReportDrawing? TryCreateLogoDrawing()
    {
        byte[]? raw = TryGetLogoBytes();
        if (raw == null) return null;
        try
        {
            string file = string.IsNullOrWhiteSpace(LogoFilename) ? "company-logo.png" : LogoFilename;
            return ReportDrawing.Take(raw, raw, "Company logo", "Saved Title Block branding", file, null, true, DateTimeOffset.UtcNow);
        }
        catch
        {
            return null;
        }
    }

    internal void SetLogoFromFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            throw new FileNotFoundException("Selected logo file does not exist.", filePath);

        byte[] raw = File.ReadAllBytes(filePath);
        if (raw.Length == 0 || raw.Length > 10_000_000)
            throw new InvalidDataException("Logo image must be non-empty and at most 10 MB.");

        using var ms = new MemoryStream(raw);
        using var img = Image.FromStream(ms);
        if (img.Width < 1 || img.Height < 1 || img.Width > 8000 || img.Height > 8000)
            throw new InvalidDataException("Logo image dimensions are out of range (1..8000 px).");

        using var normalized = new MemoryStream();
        using var bmp = new Bitmap(img.Width, img.Height);
        using (var g = Graphics.FromImage(bmp))
            g.DrawImage(img, 0, 0, img.Width, img.Height);
        bmp.Save(normalized, System.Drawing.Imaging.ImageFormat.Png);
        byte[] png = normalized.ToArray();
        _ = ReportDrawing.ProbeOriginal(png);

        LogoPngBase64 = Convert.ToBase64String(png);
        LogoFilename = Path.GetFileName(filePath);
    }

    internal void ClearLogo()
    {
        LogoPngBase64 = "";
        LogoFilename = "";
    }

    internal ReportBranding Clone() => new()
    {
        Company = Company,
        ProjectName = ProjectName,
        ProjectRef = ProjectRef,
        Revision = Revision,
        Client = Client,
        DesignedBy = DesignedBy,
        DesignedByOrg = DesignedByOrg,
        CheckedBy = CheckedBy,
        ApprovedBy = ApprovedBy,
        LogoPngBase64 = LogoPngBase64,
        LogoFilename = LogoFilename,
        LogoWidthCm = Math.Clamp(LogoWidthCm, 1.0, 10.0),
        ShowLogoInHeader = ShowLogoInHeader,
        RoundResults = RoundResults,
        DecimalPlaces = Math.Clamp(DecimalPlaces, 0, 6),
        TrimTrailingZeros = TrimTrailingZeros,
        PaperSize = NormalizePaper(PaperSize),
        Landscape = Landscape
    };

    internal static string NormalizePaper(string? paper) => ReportPageLayout.NormalizePaper(paper);

    internal static (double WidthMm, double HeightMm) PaperDimensionsMm(string? paper, bool landscape) =>
        ReportPageLayout.PaperDimensionsMm(paper, landscape);

    internal static string CssPageRule(string? paper, bool landscape, double marginMm = 12.0) =>
        ReportPageLayout.CssPageRule(paper, landscape, marginMm);

    internal ReportHeader ToReportHeader(string? paperOverride = null, bool? landscapeOverride = null, int? decimalsOverride = null, bool? trimOverride = null)
    {
        string author = string.IsNullOrWhiteSpace(DesignedByOrg)
            ? DesignedBy.Trim()
            : string.IsNullOrWhiteSpace(DesignedBy)
                ? DesignedByOrg.Trim()
                : $"{DesignedBy.Trim()} ({DesignedByOrg.Trim()})";

        return new ReportHeader(
            ProjectName.Trim(),
            ProjectRef.Trim(),
            Revision.Trim(),
            author,
            Company.Trim(),
            TryCreateLogoDrawing(),
            decimalsOverride ?? (RoundResults ? Math.Clamp(DecimalPlaces, 0, 6) : null),
            trimOverride ?? TrimTrailingZeros,
            Client.Trim(),
            CheckedBy.Trim(),
            ApprovedBy.Trim(),
            NormalizePaper(paperOverride ?? PaperSize),
            landscapeOverride ?? Landscape,
            ShowLogoInHeader,
            Math.Clamp(LogoWidthCm, 1.0, 10.0));
    }

    internal string SummaryLine()
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(Company))
            parts.Add(Company.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "");
        if (!string.IsNullOrWhiteSpace(ProjectName)) parts.Add(ProjectName.Trim());
        if (HasLogo) parts.Add($"Logo: {(string.IsNullOrWhiteSpace(LogoFilename) ? "PNG" : LogoFilename)}");
        parts.Add($"{NormalizePaper(PaperSize)} {(Landscape ? "Landscape" : "Portrait")}");
        parts.Add(RoundResults ? $"{Math.Clamp(DecimalPlaces, 0, 6)} dec{(TrimTrailingZeros ? " (trim)" : "")}" : "Raw precision");
        return string.Join("  ·  ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    internal void Save(string? path = null)
    {
        string target = string.IsNullOrWhiteSpace(path) ? DefaultFilePath : path;
        string? dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        var normalized = Clone();
        string json = JsonSerializer.Serialize(normalized, new JsonSerializerOptions { WriteIndented = true });
        string tmp = target + ".tmp";
        File.WriteAllText(tmp, json, new System.Text.UTF8Encoding(false));
        File.Move(tmp, target, overwrite: true);
    }

    internal static ReportBranding Load(string? path = null)
    {
        string target = string.IsNullOrWhiteSpace(path) ? DefaultFilePath : path;
        try
        {
            if (!File.Exists(target)) return new ReportBranding();
            var loaded = JsonSerializer.Deserialize<ReportBranding>(File.ReadAllText(target));
            return loaded?.Clone() ?? new ReportBranding();
        }
        catch
        {
            return new ReportBranding();
        }
    }
}
