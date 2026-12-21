using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;

namespace EtabsHelperApp;

internal sealed record HelperSettings(string? EtabsApiDllPath);

/// <summary>
/// Dynamically locates and loads CSI's local ETABSv1.dll from the user's ETABS installation
/// so the open-source EtabsHelper distribution never bundles or redistributes proprietary CSI binaries.
/// </summary>
internal static class EtabsApiResolver
{
    private static readonly object Gate = new();
    private static bool _installed;
    private static string? _resolvedDllPath;

    internal static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EtabsHelper");

    internal static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    // The default load context keeps one ETABSv1 assembly for the life of this process.
    private static string? LoadedPath => AssemblyLoadContext.Default.Assemblies
        .FirstOrDefault(a => a.GetName().Name == "ETABSv1")?.Location;

    internal static bool RestartRequired => LoadedPath is { } loaded && _resolvedDllPath is { } selected &&
        !string.Equals(loaded, selected, StringComparison.OrdinalIgnoreCase);

    internal static string? CurrentApiDllPath
    {
        get
        {
            lock (Gate)
            {
                if (LoadedPath is { } loaded) return loaded;
                if (!string.IsNullOrWhiteSpace(_resolvedDllPath) && File.Exists(_resolvedDllPath))
                    return _resolvedDllPath;
                _resolvedDllPath = DetectApiDllPath();
                return _resolvedDllPath;
            }
        }
    }

    internal static void Install()
    {
        lock (Gate)
        {
            if (_installed) return;
            _installed = true;
            _resolvedDllPath = DetectApiDllPath();
            AssemblyLoadContext.Default.Resolving += ResolveAssembly;
        }
    }

    internal static void SetCustomApiDllPath(string dllPath)
    {
        if (string.IsNullOrWhiteSpace(dllPath) || !File.Exists(dllPath))
            throw new FileNotFoundException("Selected ETABSv1.dll file does not exist.", dllPath);
        string full = Path.GetFullPath(dllPath);
        if (!IsApi(full))
            throw new InvalidDataException("Choose ETABSv1.dll from a compatible CSI ETABS installation.");
        lock (Gate)
        {
            SaveSettings(new HelperSettings(full));
            _resolvedDllPath = full;
        }
    }

    private static bool IsApi(string path)
    {
        if (!File.Exists(path) || !string.Equals(Path.GetFileName(path), "ETABSv1.dll", StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            var actual = AssemblyName.GetAssemblyName(path);
            var expected = typeof(EtabsApiResolver).Assembly.GetReferencedAssemblies().Single(a => a.Name == "ETABSv1");
            return actual.Name == expected.Name &&
                (actual.GetPublicKeyToken() ?? []).SequenceEqual(expected.GetPublicKeyToken() ?? []);
        }
        catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static string? DetectApiDllPath()
    {
        // 1. Saved user setting from installer or previous session
        var saved = LoadSettings()?.EtabsApiDllPath;
        if (!string.IsNullOrWhiteSpace(saved) && IsApi(saved))
            return Path.GetFullPath(saved);

        // 2. Running ETABS process installation folder
        try
        {
            foreach (var proc in Process.GetProcessesByName("ETABS"))
            {
                using (proc)
                {
                    try
                    {
                        string? exe = proc.MainModule?.FileName;
                        string? dir = string.IsNullOrWhiteSpace(exe) ? null : Path.GetDirectoryName(exe);
                        if (!string.IsNullOrWhiteSpace(dir))
                        {
                            string candidate = Path.Combine(dir, "ETABSv1.dll");
                            if (IsApi(candidate)) return candidate;
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }

        // 3. Standard CSI ETABS installation folders (newest first)
        string[] roots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            @"C:\Program Files"
        ];
        string[] versions = ["ETABS 24", "ETABS 23", "ETABS 22", "ETABS 21", "ETABS 20"];
        foreach (string root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            foreach (string ver in versions)
            {
                string candidate = Path.Combine(root, "Computers and Structures", ver, "ETABSv1.dll");
                if (IsApi(candidate)) return candidate;
            }
        }

        // 4. Local folder beside app executable (optional manual drop)
        string local = Path.Combine(AppContext.BaseDirectory, "ETABSv1.dll");
        return IsApi(local) ? local : null;
    }

    private static Assembly? ResolveAssembly(AssemblyLoadContext context, AssemblyName name)
    {
        string? simple = name.Name;
        if (string.IsNullOrWhiteSpace(simple)) return null;

        if (simple.Equals("ETABSv1", StringComparison.OrdinalIgnoreCase))
        {
            string? path = CurrentApiDllPath;
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path)
                ? context.LoadFromAssemblyPath(path)
                : null;
        }

        if (simple.Equals("CSiAPIv1", StringComparison.OrdinalIgnoreCase))
        {
            string? etabsPath = CurrentApiDllPath;
            string? dir = string.IsNullOrWhiteSpace(etabsPath) ? null : Path.GetDirectoryName(etabsPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                string csiPath = Path.Combine(dir, "CSiAPIv1.dll");
                if (File.Exists(csiPath))
                    return context.LoadFromAssemblyPath(csiPath);
            }
        }

        return null;
    }

    internal static HelperSettings? LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsFilePath)) return null;
            return JsonSerializer.Deserialize<HelperSettings>(File.ReadAllText(SettingsFilePath));
        }
        catch
        {
            return null;
        }
    }

    internal static void SaveSettings(HelperSettings settings)
    {
        Directory.CreateDirectory(SettingsDirectory);
        string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(SettingsFilePath, json);
    }
}
