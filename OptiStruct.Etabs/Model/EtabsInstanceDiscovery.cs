using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Multi-instance running ETABS discovery, Win32 window-title fallback, version-clash detection,
/// PID-specific COM attachment and liveness probing shared by FluentHubWindow and Launcher.
/// </summary>
internal static class EtabsInstanceDiscovery
{
    private const string EtabsProgId = "CSI.ETABS.API.ETABSObject";

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    internal sealed record RunningEtabsTarget(
        int Pid,
        int MajorVersion,
        string VersionText,
        string ExeFolder,
        DateTime? Started,
        string ModelPath,
        string WindowTitle,
        string? Error)
    {
        public bool IsAvailable => string.IsNullOrWhiteSpace(Error);

        public string DisplayModel
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(ModelPath)) return Path.GetFileName(ModelPath);
                if (!string.IsNullOrWhiteSpace(WindowTitle)) return WindowTitle;
                return "(Untitled / New Model)";
            }
        }

        public string DisplayFolder
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(ModelPath))
                    return Path.GetDirectoryName(ModelPath) ?? "";
                return ExeFolder;
            }
        }

        public override string ToString()
        {
            string ver = !string.IsNullOrWhiteSpace(VersionText)
                ? $"ETABS {VersionText}"
                : MajorVersion > 0 ? $"ETABS {MajorVersion}" : "ETABS";
            if (!IsAvailable)
                return $"PID {Pid}  |  {ver}  |  Unavailable — {Error}";
            string folder = DisplayFolder;
            string suffix = string.IsNullOrWhiteSpace(folder) ? "" : $"  —  {folder}";
            return $"PID {Pid}  |  {ver}  |  {DisplayModel}{suffix}";
        }
    }

    internal sealed record AttachedEtabsConnection(
        cOAPI? App,
        cSapModel Model,
        int Pid,
        string VersionText,
        string ModelPath);

    internal static int ParseMajorVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        var m = Regex.Match(text, @"(?:ETABS\s*v?|v)?(\d{2})(?:\.\d+)*", RegexOptions.IgnoreCase);
        if (m.Success && int.TryParse(m.Groups[1].Value, out int major) && major >= 15 && major <= 40)
            return major;
        return 0;
    }

    internal static string ParseModelNameFromWindowTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "";
        // Common CSI ETABS titles:
        //   "ETABS 24.0.0 - TowerA_ULS.EDB"
        //   "ETABS Ultimate 24.0.0 - C:\Work\COMBINED TOWER A-R3-LOWER BOUND.EDB"
        //   "TowerA.EDB - ETABS 24.0.0"
        string trimmed = title.Trim();
        // Strip leading "ETABS <edition/version> - " prefix if present
        string cleaned = Regex.Replace(trimmed, @"^ETABS(?:\s+[A-Za-z]+)*\s*\d{0,2}(?:\.\d+)*\s*[-–—]\s*", "", RegexOptions.IgnoreCase);
        // Strip trailing " - ETABS ..." suffix if present
        cleaned = Regex.Replace(cleaned, @"\s*[-–—]\s*ETABS.*$", "", RegexOptions.IgnoreCase).Trim();
        var edbMatch = Regex.Match(cleaned, @"([^\r\n]+\.(?:edb|\$et))", RegexOptions.IgnoreCase);
        if (!edbMatch.Success) return "";
        string candidate = edbMatch.Groups[1].Value.Trim();
        int slash = candidate.LastIndexOfAny(['\\', '/']);
        return slash >= 0 ? candidate[(slash + 1)..].Trim() : candidate;
    }

    internal static string? LoadedApiLocation()
    {
        try { return typeof(cSapModel).Assembly.Location; }
        catch { return null; }
    }

    internal static int LoadedApiMajorVersion()
    {
        string? loc = LoadedApiLocation();
        int fromPath = ParseMajorVersion(loc);
        if (fromPath > 0) return fromPath;
        try
        {
            if (!string.IsNullOrWhiteSpace(loc) && File.Exists(loc))
            {
                var info = FileVersionInfo.GetVersionInfo(loc);
                int fromVer = ParseMajorVersion(info.ProductVersion) is > 0 and var v ? v : ParseMajorVersion(info.FileVersion);
                if (fromVer > 0) return fromVer;
            }
        }
        catch { }
        return 0;
    }

    /// <summary>
    /// Detects major-version clash between the already-loaded ETABSv1.dll and a target running ETABS process.
    /// Returns null when compatible or when versions cannot be distinguished.
    /// </summary>
    internal static string? CheckVersionClash(RunningEtabsTarget target) =>
        CheckVersionClash(LoadedApiMajorVersion(), LoadedApiLocation(), target.MajorVersion, target.Pid);

    internal static string? CheckVersionClash(int loadedMajor, string? loadedPath, int targetMajor, int targetPid)
    {
        if (loadedMajor <= 0 || targetMajor <= 0 || loadedMajor == targetMajor) return null;
        string pathNote = string.IsNullOrWhiteSpace(loadedPath) ? "" : $" ({loadedPath})";
        return $"Version clash: this session loaded ETABS {loadedMajor} API{pathNote}, whereas PID {targetPid} is ETABS {targetMajor}. " +
               "Close and restart EtabsHelper (or pick the matching ETABSv1.dll in the Launcher) to switch ETABS major versions.";
    }

    private static Dictionary<int, List<string>> CollectWindowTitlesByPid(HashSet<int> pids)
    {
        var map = pids.ToDictionary(p => p, _ => new List<string>());
        if (pids.Count == 0) return map;
        try
        {
            EnumWindows((hWnd, _) =>
            {
                GetWindowThreadProcessId(hWnd, out uint pid);
                if (!pids.Contains((int)pid)) return true;
                int len = GetWindowTextLength(hWnd);
                if (len <= 0) return true;
                var sb = new StringBuilder(len + 1);
                if (GetWindowText(hWnd, sb, sb.Capacity) > 0)
                {
                    string text = sb.ToString().Trim();
                    if (text.Length > 0 && (IsWindowVisible(hWnd) || text.Contains("ETABS", StringComparison.OrdinalIgnoreCase) || text.Contains(".edb", StringComparison.OrdinalIgnoreCase)))
                        map[(int)pid].Add(text);
                }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return map;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static List<RunningEtabsTarget> DiscoverRunning(bool probeComModelNames = true, int probeTimeoutMs = 2200)
    {
        var procs = Process.GetProcessesByName("ETABS").OrderBy(p => p.Id).ToArray();
        var pids = procs.Select(p => p.Id).ToHashSet();
        var windowTitles = CollectWindowTitlesByPid(pids);

        var targets = new List<RunningEtabsTarget>(procs.Length);
        foreach (var proc in procs)
        {
            using (proc)
            {
                int pid = proc.Id;
                DateTime? started = null;
                string exeFolder = "";
                string versionText = "";
                try { started = proc.StartTime; } catch { }
                try
                {
                    string? exe = proc.MainModule?.FileName;
                    exeFolder = string.IsNullOrWhiteSpace(exe) ? "" : Path.GetDirectoryName(exe) ?? "";
                    versionText = proc.MainModule?.FileVersionInfo.ProductVersion ?? "";
                }
                catch { }

                var titles = windowTitles.GetValueOrDefault(pid) ?? [];
                string mainTitle = "";
                try { mainTitle = proc.MainWindowTitle ?? ""; } catch { }
                if (!string.IsNullOrWhiteSpace(mainTitle) && !titles.Contains(mainTitle, StringComparer.Ordinal))
                    titles.Insert(0, mainTitle);

                int major = ParseMajorVersion(versionText);
                if (major == 0) major = ParseMajorVersion(exeFolder);
                if (major == 0) major = titles.Select(ParseMajorVersion).FirstOrDefault(v => v > 0);
                if (string.IsNullOrWhiteSpace(versionText) && major > 0) versionText = major.ToString();

                string titleModel = titles.Select(ParseModelNameFromWindowTitle).FirstOrDefault(s => s.Length > 0) ?? "";
                string bestTitle = !string.IsNullOrWhiteSpace(titleModel) ? titleModel : (titles.FirstOrDefault() ?? "");

                string modelPath = "";
                string? error = null;

                if (probeComModelNames)
                {
                    string? clash = CheckVersionClash(LoadedApiMajorVersion(), LoadedApiLocation(), major, pid);
                    if (clash != null)
                    {
                        error = $"ETABS {major} (loaded API is ETABS {LoadedApiMajorVersion()})";
                    }
                    else
                    {
                        ProbeComOnMta(pid, probeTimeoutMs, out modelPath, out string comVersion, out error);
                        if (!string.IsNullOrWhiteSpace(comVersion))
                        {
                            versionText = comVersion;
                            int cm = ParseMajorVersion(comVersion);
                            if (cm > 0) major = cm;
                        }
                    }
                }

                targets.Add(new RunningEtabsTarget(pid, major, versionText, exeFolder, started, modelPath, bestTitle, error));
            }
        }
        return targets;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ProbeComOnMta(int pid, int timeoutMs, out string modelPath, out string version, out string? error)
    {
        string pathOut = "";
        string verOut = "";
        string? errOut = null;

        var thread = new Thread(() =>
        {
            cOAPI? app = null;
            try
            {
                cHelper helper = new Helper();
                app = helper.GetObjectProcess(EtabsProgId, pid);
                if (app == null)
                {
                    errOut = "Cannot attach (check elevation/rights or open dialog in ETABS)";
                    return;
                }
                var sap = app.SapModel;
                if (sap == null)
                {
                    errOut = "ETABS answered but no model is open";
                    return;
                }
                if (!ProbeAlive(sap, out pathOut, out verOut))
                    errOut = "ETABS did not confirm its model and version.";
            }
            catch (Exception ex)
            {
                errOut = (ex.InnerException ?? ex).Message;
            }
            finally
            {
                if (app != null && Marshal.IsComObject(app))
                {
                    try { Marshal.ReleaseComObject(app); } catch { }
                }
            }
        });
        thread.SetApartmentState(ApartmentState.MTA);
        thread.IsBackground = true;
        thread.Start();

        if (!thread.Join(Math.Max(500, timeoutMs)))
        {
            modelPath = "";
            version = "";
            error = "ETABS is busy or displaying a modal dialog (timed out)";
            return;
        }

        modelPath = pathOut;
        version = verOut;
        error = errOut;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void VerifySelection(RunningEtabsTarget target, int processId, string modelPath)
    {
        if (!target.IsAvailable || target.Pid != processId ||
            !string.Equals(target.ModelPath, modelPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The selected ETABS instance or model changed. Refresh the list and select it again.");
    }

    internal static AttachedEtabsConnection AttachToSelection(RunningEtabsTarget target)
    {
        if (!target.IsAvailable) throw new InvalidOperationException("Choose an available ETABS instance.");
        var connection = AttachToPid(target.Pid, target.Started);
        try
        {
            VerifySelection(target, connection.Pid, connection.ModelPath);
            return connection;
        }
        catch
        {
            if (connection.App != null && Marshal.IsComObject(connection.App)) Marshal.ReleaseComObject(connection.App);
            throw;
        }
    }

    internal static AttachedEtabsConnection AttachToPid(int pid, DateTime? expectedStartTime = null)
    {
        if (pid <= 0)
            throw new ArgumentOutOfRangeException(nameof(pid), "Select a valid running ETABS process ID.");

        using var process = Process.GetProcessById(pid);
        if (process.HasExited)
            throw new InvalidOperationException($"ETABS process PID {pid} has exited.");
        if (expectedStartTime.HasValue)
        {
            try
            {
                if (process.StartTime != expectedStartTime.Value)
                    throw new InvalidOperationException($"ETABS process PID {pid} was restarted. Refresh and pick again.");
            }
            catch (InvalidOperationException) { throw; }
            catch (Exception e) { throw new InvalidOperationException("Cannot verify ETABS process start time. Refresh the instance list.", e); }
        }
        if (!process.ProcessName.Equals("ETABS", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The selected process is no longer ETABS.");

        cHelper helper = new Helper();
        cOAPI? app = null;
        string? attachErr = null;
        try
        {
            app = helper.GetObjectProcess(EtabsProgId, pid);
        }
        catch (Exception ex)
        {
            attachErr = (ex.InnerException ?? ex).Message;
        }

        // Only fall back to GetObject when this is the sole running ETABS process (never attach to a different model!).
        if (app == null)
        {
            var running = Process.GetProcessesByName("ETABS");
            try
            {
                if (running.Length == 1 && running[0].Id == pid && !process.HasExited)
                    app = helper.GetObject(EtabsProgId);
            }
            catch (Exception ex) { attachErr ??= (ex.InnerException ?? ex).Message; }
            finally { foreach (var entry in running) entry.Dispose(); }
        }

        if (app == null)
            throw new InvalidOperationException(
                $"Could not attach to ETABS PID {pid}." +
                (string.IsNullOrWhiteSpace(attachErr) ? "" : $"\r\n{attachErr}") +
                "\r\n\r\n• Ensure ETABS has a model open with no modal dialog blocking it.\r\n" +
                "• Run EtabsHelper and ETABS with the same elevation (both normal or both Administrator).");

        try
        {
            var model = app.SapModel
                ?? throw new InvalidOperationException($"ETABS PID {pid} answered, but no model is currently open.");
            if (!ProbeAlive(model, out string modelPath, out string version))
                throw new InvalidOperationException($"ETABS PID {pid} did not confirm its model and version. Refresh the list and retry.");
            return new AttachedEtabsConnection(app, model, pid, version, modelPath);
        }
        catch
        {
            if (Marshal.IsComObject(app)) Marshal.ReleaseComObject(app);
            throw;
        }
    }

    internal static bool ProbeAlive(cSapModel? model, out string modelPath, out string version)
    {
        modelPath = "";
        version = "";
        if (model == null) return false;
        try
        {
            string path = model.GetModelFilename(true) ?? "";
            string reported = "";
            double vNum = 0;
            if (model.GetVersion(ref reported, ref vNum) != 0 || string.IsNullOrWhiteSpace(reported))
                return false;
            modelPath = path;
            version = reported;
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static bool IsHostedInsideEtabsProcess()
    {
        try
        {
            using var current = Process.GetCurrentProcess();
            return current.ProcessName.Equals("ETABS", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    internal static int GuessCurrentPid(cSapModel? model)
    {
        if (model == null) return 0;
        if (IsHostedInsideEtabsProcess()) return Environment.ProcessId;
        try
        {
            string currentPath = model.GetModelFilename(true) ?? "";
            var running = DiscoverRunning(probeComModelNames: true, probeTimeoutMs: 1200);
            var exact = running.FirstOrDefault(r => r.IsAvailable && !string.IsNullOrWhiteSpace(currentPath) &&
                string.Equals(r.ModelPath, currentPath, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact.Pid;
            if (running.Count == 1 && running[0].IsAvailable) return running[0].Pid;
        }
        catch { }
        return 0;
    }
}
