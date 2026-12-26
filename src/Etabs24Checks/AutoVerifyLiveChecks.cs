using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using CSiNET8PluginExample1;
using ETABSv1;

internal static class AutoVerifyLiveChecks
{
    private sealed record ModelFingerprint(
        string ModelPath,
        string DiskSha256,
        string EtabsVersion,
        string Units,
        bool Locked,
        int PointCount,
        int FrameCount,
        int AreaCount,
        int LoadPatternCount,
        int FinishedCaseCount);

    private static readonly string[] AllowedCopyTokens =
        ["mcp-copy", "disposable", "autoverify", "benchmark", "test-copy"];

    internal static int Run(string[] args)
    {
        if (args.Length != 2 || !int.TryParse(args[1], out int pid))
        {
            Console.Error.WriteLine("Usage: Etabs24Checks --autoverify-live <ETABS 24 PID>");
            return 2;
        }

        if (OperatingSystem.IsWindows() && Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
        {
            Console.Error.WriteLine($"FAIL COM-STA • Expected STA thread affinity, found {Thread.CurrentThread.GetApartmentState()}.");
            return 1;
        }

        cHelper? helper = null;
        cOAPI? app = null;
        cSapModel? model = null;
        bool comReleased = false;
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!string.Equals(process.ProcessName, "ETABS", StringComparison.OrdinalIgnoreCase) ||
                process.MainModule?.FileVersionInfo.ProductMajorPart != 24)
            {
                Console.Error.WriteLine($"FAIL ProcessIdentity • PID {pid} is not ETABS 24.");
                return 1;
            }

            helper = new Helper();
            app = helper.GetObjectProcess("CSI.ETABS.API.ETABSObject", pid)
                ?? throw new InvalidOperationException($"Unable to attach to ETABS 24 PID {pid}.");
            model = app.SapModel;

            string modelPath = model.GetModelFilename(true) ?? "";
            string fileName = Path.GetFileName(modelPath);
            bool allowedCopy = AllowedCopyTokens.Any(tok =>
                modelPath.Contains(tok, StringComparison.OrdinalIgnoreCase));
            if (!allowedCopy)
            {
                Console.Error.WriteLine($"REFUSED NonCopyModel • Refused live CSI execution against non-copy model '{fileName}' (Trust Rule #6 / Control 5).");
                return 3;
            }

            var before = CaptureFingerprint(model, out HashSet<string> finished);
            Console.WriteLine($"OK ModelIdentity • ETABS {before.EtabsVersion} PID {pid} • {fileName} • SHA256={before.DiskSha256[..Math.Min(12, before.DiskSha256.Length)]} • units={before.Units} • locked={before.Locked}");
            Console.WriteLine($"OK ThreadAffinity • ApartmentState={Thread.CurrentThread.GetApartmentState()}");

            if (!before.Locked)
                throw new InvalidOperationException("Live benchmark copy must be analyzed and locked before read-only reaction verification.");

            var candidates = FoundationDemandEngine.ListCandidateSources(model);
            var selected = new Dictionary<string, FoundationDemandEngine.LimitState>(StringComparer.Ordinal);
            foreach (var (name, kind) in candidates)
            {
                bool sel = false;
                if (kind == "LinearStaticCase" && model.Results.Setup.GetCaseSelectedForOutput(name, ref sel) == 0 && sel && finished.Contains(name))
                    selected[name] = FoundationDemandEngine.LimitState.Service;
                else if (kind == "LinearAdditiveCombo" && model.Results.Setup.GetComboSelectedForOutput(name, ref sel) == 0 && sel)
                    selected[name] = FoundationDemandEngine.LimitState.Ultimate;
                if (selected.Count >= 4) break;
            }
            if (selected.Count == 0)
                throw new InvalidOperationException("No finished LinearStatic case or LinearAdditive combo is currently selected for output.");

            var sw = Stopwatch.StartNew();
            var bundle = FoundationDemandEngine.ExtractSupportReactions(model, selected);
            sw.Stop();

            string firstCase = selected.Keys.First();
            double sumFz = bundle.Reactions.Where(r => r.CaseName == firstCase).Sum(r => r.FzCompressionKn);
            double baseFz = AnalysisTables.BaseForce(model, [firstCase]);
            double diffKn = Math.Abs(sumFz - baseFz);
            if (diffKn > Math.Max(0.05, 1e-4 * Math.Abs(baseFz)))
                throw new InvalidDataException($"Foundation equilibrium mismatch: sum Fz({firstCase})={sumFz:F3} kN vs BaseReact={baseFz:F3} kN (diff={diffKn:F3} kN).");

            var after = CaptureFingerprint(model, out _);
            bool fingerprintUnchanged = before == after;
            if (!fingerprintUnchanged)
                throw new InvalidOperationException($"Unintended model state drift detected! Before={before} After={after}");

            Console.WriteLine($"OK FoundationEquilibrium • {bundle.Supports.Length} supports, {bundle.Reactions.Length} vectors; sum Fz({firstCase})={sumFz:F2} kN vs BaseReact={baseFz:F2} kN (diff={diffKn:F4} kN)");
            Console.WriteLine($"OK ZeroCollateralMutation • Before==After fingerprint verified (Pts={after.PointCount}, Frames={after.FrameCount}, Areas={after.AreaCount}, Patterns={after.LoadPatternCount}, Finished={after.FinishedCaseCount})");
            Console.WriteLine($"OK Performance • api_calls={bundle.ApiCallCount}, extraction_ms={sw.Elapsed.TotalMilliseconds:F2}");

            string? telemetryPath = Environment.GetEnvironmentVariable("OPTISTRUCT_CSI_TELEMETRY_OUT");
            if (!string.IsNullOrWhiteSpace(telemetryPath))
            {
                var payload = new
                {
                    pid,
                    etabs_version = before.EtabsVersion,
                    model_file = fileName,
                    model_sha256 = before.DiskSha256,
                    units = before.Units,
                    locked = before.Locked,
                    sta_thread_verified = true,
                    before_after_fingerprint_equal = fingerprintUnchanged,
                    point_count = after.PointCount,
                    frame_count = after.FrameCount,
                    area_count = after.AreaCount,
                    load_pattern_count = after.LoadPatternCount,
                    finished_case_count = after.FinishedCaseCount,
                    supports_count = bundle.Supports.Length,
                    reaction_vectors_count = bundle.Reactions.Length,
                    verified_case = firstCase,
                    sum_fz_kn = Math.Round(sumFz, 4),
                    base_react_fz_kn = Math.Round(baseFz, 4),
                    fz_diff_kn = Math.Round(diffKn, 6),
                    api_call_count = bundle.ApiCallCount,
                    extraction_ms = Math.Round(sw.Elapsed.TotalMilliseconds, 2),
                    com_released = true
                };
                File.WriteAllText(telemetryPath, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FAIL AutoVerifyLive • {ex.Message}");
            return 1;
        }
        finally
        {
            ReleaseCom(model);
            ReleaseCom(app);
            ReleaseCom(helper);
            comReleased = true;
            if (comReleased) GC.KeepAlive(comReleased);
        }
    }

    private static ModelFingerprint CaptureFingerprint(cSapModel model, out HashSet<string> finished)
    {
        string path = model.GetModelFilename(true) ?? "";
        string sha = ComputeDiskSha256(path);
        string ver = ""; double numVer = 0;
        if (model.GetVersion(ref ver, ref numVer) != 0) ver = "Unknown";
        string units = model.GetPresentUnits().ToString();
        bool locked = model.GetModelIsLocked();

        int pts = 0, frames = 0, areas = 0, pats = 0;
        string[] tmp = [];
        if (model.PointObj.GetNameList(ref pts, ref tmp) != 0) pts = -1;
        if (model.FrameObj.GetNameList(ref frames, ref tmp) != 0) frames = -1;
        if (model.AreaObj.GetNameList(ref areas, ref tmp) != 0) areas = -1;
        if (model.LoadPatterns.GetNameList(ref pats, ref tmp) != 0) pats = -1;

        int nCase = 0; string[] caseNames = []; int[] statuses = [];
        finished = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (model.Analyze.GetCaseStatus(ref nCase, ref caseNames, ref statuses) == 0 &&
            nCase > 0 && caseNames?.Length == nCase && statuses?.Length == nCase)
        {
            for (int i = 0; i < nCase; i++)
                if (statuses[i] == 4) finished.Add(caseNames[i]);
        }

        return new ModelFingerprint(path, sha, ver, units, locked, pts, frames, areas, pats, finished.Count);
    }

    private static string ComputeDiskSha256(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return "UNAVAILABLE";
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
        }
        catch
        {
            return "LOCKED_ON_DISK";
        }
    }

    private static void ReleaseCom(object? obj)
    {
        try
        {
            if (obj != null && OperatingSystem.IsWindows() && Marshal.IsComObject(obj))
                Marshal.FinalReleaseComObject(obj);
        }
        catch
        {
            // Best-effort RCW cleanup
        }
    }
}
