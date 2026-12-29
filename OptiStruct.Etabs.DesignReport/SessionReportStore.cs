using System.Data;

namespace CSiNET8PluginExample1;

/// <summary>
/// Shared session-scoped report registry accessible from FluentHubWindow, Form1, and all studios.
/// Combines StructDesk-style automatic collection of run modules (strictly only when verified
/// non-empty results are actually computed — opening a tool never counts as a run!) with
/// explicit manual captures, reviewed drawings, and SHA-256 provenance.
/// </summary>
internal static class SessionReportStore
{
    internal static readonly string[] CanonicalModules =
    [
        "01  Mass source & loads",
        "02  Stiffness modifiers",
        "03  Modal case",
        "04  Modal check",
        "05  Fundamental period",
        "06  Principal axes",
        "07  Response spectrum",
        "08  Torsional irregularity",
        "09  Drift & displacement",
        "10  Base shear share",
        "11  Wall density",
        "Diaphragm CM / CR",
        "12  Wind loads",
        "13  Load combinations",
        "Equivalent loads & thickness",
        "15  RC beam detailing",
        "16  Columns & wall boundaries",
        "Tall-building code review",
        "Foundation demands & SAFE handoff",
        "Construction sequence & shortening"
    ];

    internal sealed record ModuleRunEntry(string ModuleKey, ReportCapture Capture, DateTimeOffset RecordedAt);

    private static readonly object Gate = new();
    private sealed class Workspace
    {
        internal readonly List<object> Items = [];
        internal readonly Dictionary<string, ModuleRunEntry> Modules = new(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, bool> Modes = new(StringComparer.Ordinal);
    }

    // A switched model must never inherit another model's captures, drawings or summary selection.
    private static readonly Dictionary<string, Workspace> Sessions = new(StringComparer.OrdinalIgnoreCase);
    private static string activeKey = "";
    private static Workspace current = new();
    private static List<object> Items => current.Items;
    private static Dictionary<string, ModuleRunEntry> ModuleRuns => current.Modules;
    private static Dictionary<string, bool> SummaryModes => current.Modes;
    internal static string ActiveKey { get { lock (Gate) return activeKey; } }

    internal static string ModelKey(int pid, string path, object? model) => model == null ? "" :
        $"{pid}|{(string.IsNullOrWhiteSpace(path) ? "unidentified-" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(model) : path)}";

    internal static void SelectWorkspace(string key)
    {
        lock (Gate)
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(key, activeKey)) return;
            if (Items.Count + ModuleRuns.Count + SummaryModes.Count > 0) Sessions[activeKey] = current;
            activeKey = key;
            current = Sessions.Remove(key, out var saved) ? saved : new Workspace();
        }
        Changed?.Invoke();
    }

    internal static bool SessionActive { get; set; }

    internal static event Action? Changed;

    internal static int Count
    {
        get { lock (Gate) return Items.Count; }
    }

    internal static int CaptureCount
    {
        get { lock (Gate) return Items.OfType<ReportCapture>().Count(); }
    }

    internal static int DrawingCount
    {
        get { lock (Gate) return Items.OfType<ReportDrawing>().Count(); }
    }

    internal static int ReadyModuleCount
    {
        get { lock (Gate) return ModuleRuns.Count; }
    }

    internal static object[] Snapshot()
    {
        lock (Gate) return Items.ToArray();
    }

    internal static Dictionary<string, ModuleRunEntry> SnapshotModuleRuns()
    {
        lock (Gate) return new Dictionary<string, ModuleRunEntry>(ModuleRuns, StringComparer.OrdinalIgnoreCase);
    }

    internal static ModuleRunEntry? TryGetModuleRun(string moduleKey)
    {
        lock (Gate) return ModuleRuns.TryGetValue(moduleKey, out var entry) ? entry : null;
    }

    /// <summary>
    /// Automatically registers the latest verified non-empty result table produced by a workflow module.
    /// Does nothing (and never throws) if the table is empty or malformed, ensuring unrun/failed tools
    /// remain honestly marked "not run yet".
    /// </summary>
    internal static ReportCapture? RecordModuleRun(string moduleKey, DataTable? table, DataTable? basis = null, DateTimeOffset? at = null)
    {
        if (string.IsNullOrWhiteSpace(moduleKey) || table == null || table.Columns.Count == 0 || table.Rows.Count == 0)
            return null;
        try
        {
            var timestamp = at ?? DateTimeOffset.UtcNow;
            var capture = ReportCapture.Take(table, basis, timestamp);
            lock (Gate)
            {
                bool priorSummary = ModuleRuns.TryGetValue(moduleKey, out var old) &&
                                    SummaryModes.TryGetValue(old.Capture.Digest, out bool s) && s;
                ModuleRuns[moduleKey] = new ModuleRunEntry(moduleKey, capture, timestamp);
                SummaryModes[capture.Digest] = priorSummary;
            }
            Changed?.Invoke();
            return capture;
        }
        catch
        {
            return null;
        }
    }

    internal static Dictionary<string, bool> SnapshotSummaryModes()
    {
        lock (Gate) return new Dictionary<string, bool>(SummaryModes, StringComparer.Ordinal);
    }

    internal static bool IsSummary(string captureDigest)
    {
        lock (Gate) return SummaryModes.TryGetValue(captureDigest, out bool s) && s;
    }

    internal static void SetSummary(string captureDigest, bool summary)
    {
        if (string.IsNullOrWhiteSpace(captureDigest)) return;
        lock (Gate) SummaryModes[captureDigest] = summary;
        Changed?.Invoke();
    }

    internal static ReportCapture AddCapture(DataTable table, DataTable? inputs, DateTimeOffset? at = null)
    {
        var capture = ReportCapture.Take(table, inputs, at ?? DateTimeOffset.UtcNow);
        lock (Gate)
        {
            Items.Add(capture);
            SummaryModes.TryAdd(capture.Digest, false);
        }
        Changed?.Invoke();
        return capture;
    }

    internal static void AddDrawing(ReportDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        lock (Gate)
        {
            var candidate = ModuleRuns.Values.Select(m => (object)m.Capture).Concat(Items).Append(drawing).ToArray();
            ReportDrawing.ValidateRoster(candidate);
            Items.Add(drawing);
        }
        Changed?.Invoke();
    }

    internal static bool Move(int index, int delta)
    {
        lock (Gate)
        {
            int target = index + delta;
            if (index < 0 || index >= Items.Count || target < 0 || target >= Items.Count || delta == 0)
                return false;
            var item = Items[index];
            Items.RemoveAt(index);
            Items.Insert(target, item);
        }
        Changed?.Invoke();
        return true;
    }

    internal static bool RemoveAt(int index, out string? reason)
    {
        reason = null;
        lock (Gate)
        {
            if (index < 0 || index >= Items.Count)
            {
                reason = "Select an item to remove.";
                return false;
            }
            var item = Items[index];
            if (!ReportDrawing.MayRemove(Items, item))
            {
                reason = "Remove associated drawing(s) before removing this captured result.";
                return false;
            }
            Items.RemoveAt(index);
            if (item is ReportCapture c) SummaryModes.Remove(c.Digest);
        }
        Changed?.Invoke();
        return true;
    }

    internal static void ClearModuleRuns()
    {
        lock (Gate) ModuleRuns.Clear();
        Changed?.Invoke();
    }

    internal static void Clear()
    {
        lock (Gate)
        {
            Items.Clear();
            ModuleRuns.Clear();
            SummaryModes.Clear();
        }
        Changed?.Invoke();
    }

    internal static string SummaryText()
    {
        int mods = ReadyModuleCount;
        int caps = CaptureCount;
        int draws = DrawingCount;
        if (mods == 0 && caps == 0 && draws == 0)
            return "0 of " + CanonicalModules.Length + " modules run yet. Run any studio check to auto-collect it for Reports (opening a tool alone does not count as a result).";
        return $"{mods} of {CanonicalModules.Length} module{(mods == 1 ? "" : "s")} auto-collected  ·  {caps} manual capture{(caps == 1 ? "" : "s")}  ·  {draws} drawing{(draws == 1 ? "" : "s")} ready for combined report.";
    }
}
