using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using ETABSv1;
namespace CSiNET8PluginExample1;

/// <summary>Read-time provenance, never a claim that the saved file equals the in-memory model.</summary>
internal sealed record ReportSource(string Path,string Version,string Units,bool Locked,string DiskSha256)
{
    /// <summary>Full path of the open model. After saving over itself ETABS 24 names the .$et text copy it writes beside the .EDB.</summary>
    internal static string ModelFile(cSapModel model)
    {
        string path = model.GetModelFilename(true) ?? "";
        string edb = path.EndsWith(".$et",StringComparison.OrdinalIgnoreCase) ? path[..^4]+".EDB" : path;
        return File.Exists(edb) ? edb : path;
    }
    internal static ReportSource Read(cSapModel model)
    {
        string path = ModelFile(model);
        string version = ""; double number = 0;
        if(model.GetVersion(ref version,ref number)!=0 || string.IsNullOrWhiteSpace(version))
            throw new InvalidOperationException("Cannot verify ETABS version.");
        string hash = "UNKNOWN";
        if(System.IO.Path.IsPathFullyQualified(path) && File.Exists(path))
        {
            using var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
            hash=Convert.ToHexString(SHA256.HashData(stream));
        }
        return new(path,version,model.GetPresentUnits().ToString(),model.GetModelIsLocked(),hash);
    }
    internal static void Stamp(DataTable data,ReportSource before,ReportSource after,DateTimeOffset at,string scope)
    {
        if(before!=after) throw new InvalidOperationException("Model identity, units, lock or saved-file checksum changed during capture.");
        data.ExtendedProperties["report.source"]=JsonSerializer.Serialize(before);
        data.ExtendedProperties["report.acquired"]=at.ToString("O");
        data.ExtendedProperties["report.scope"]=scope;
    }
    internal static string Describe(DataTable table)
    {
        if(table.ExtendedProperties["report.source"] is not string raw ||
           table.ExtendedProperties["report.acquired"] is not string time ||
           !DateTimeOffset.TryParse(time,out _) ||
           table.ExtendedProperties["report.scope"] is not string scope)
            return "SOURCE NOT VERIFIED: acquisition model, time, case/step and units unknown; historical/offline table only.";
        var source=JsonSerializer.Deserialize<ReportSource>(raw) ?? throw new InvalidDataException("Invalid report source.");
        return $"Acquired {time}; path={source.Path}; ETABS={source.Version}; units={source.Units}; locked={source.Locked}; saved-file SHA256={source.DiskSha256}; scope={scope}. Disk hash does not certify unsaved in-memory edits; analysis/case applicability NOT CHECKED.";
    }
}
internal static class ReportEvidence
{
    internal static string Digest(string title, string context, string[][] rows)
        => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {title,context,rows})));
}
