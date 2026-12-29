using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace CSiNET8PluginExample1;

internal static class StiffnessWorkingCopy
{
    internal static string SuggestedName(string path, string basis)
    {
        var stem = Regex.Replace(Path.GetFileNameWithoutExtension(path), "_(ULS|SLS|DESIGN|SERVICE)$", "",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        string suffix = basis.Contains("SLS", StringComparison.OrdinalIgnoreCase) ? "SLS" :
            basis.Contains("ULS", StringComparison.OrdinalIgnoreCase) ? "ULS" : "MODIFIERS";
        string name = $"{stem}_{suffix}.EDB";
        return name.Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase) ? $"{stem}_{suffix}_COPY.EDB" : name;
    }

    // Save As is a separate, explicitly confirmed operation. It never applies an existing preview.
    internal static void SaveAs(ReportSource before, string destination, Func<ReportSource> read, Func<string, int> save)
    {
        static bool ModelFile(string path) => Path.IsPathFullyQualified(path) &&
            Path.GetExtension(path).Equals(".edb", StringComparison.OrdinalIgnoreCase);
        if (!ModelFile(before.Path) || !File.Exists(before.Path) || before.Locked || before.DiskSha256 == "UNKNOWN")
            throw new InvalidOperationException("Select a saved and unlocked working model. No unlock is performed.");
        if (!ModelFile(destination) || !Directory.Exists(Path.GetDirectoryName(destination)) ||
            Path.GetFullPath(destination).Equals(Path.GetFullPath(before.Path), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Select a distinct, fully qualified .EDB name in an existing folder.");
        if (before != read()) throw new InvalidOperationException("Model, units, lock or saved file changed. Review the model again.");
        if (Path.Exists(destination)) throw new InvalidOperationException("A working copy cannot replace an existing file or directory.");
        ModelWriteGuard.Check(save(destination), "Save working copy");
        var after = read();
        if (!string.Equals(after.Path, destination, StringComparison.OrdinalIgnoreCase) || after.Locked ||
            after.Units != before.Units || after.Version != before.Version || after.DiskSha256 == "UNKNOWN" ||
            !File.Exists(destination) || new FileInfo(destination).Length == 0)
            throw new InvalidOperationException("Could not verify the active copy after Save As. Inspect ETABS before proceeding.");
        using var original = File.Open(before.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (Convert.ToHexString(SHA256.HashData(original)) != before.DiskSha256)
            throw new InvalidOperationException("The original file changed during Save As. Stop and inspect both files.");
    }
}
