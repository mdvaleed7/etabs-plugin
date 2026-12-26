using System.Data;

namespace CSiNET8PluginExample1;

/// <summary>
/// Shared session-scoped report capture roster accessible from FluentHubWindow, Form1,
/// and all launched engineering studios so "Add to report" works everywhere.
/// Also provides transparent Summary vs Detailed row filtering (never hiding FAIL/WARNING/NOT CHECKED rows).
/// </summary>
internal static class SessionReportStore
{
    private static readonly object Gate = new();
    private static readonly List<object> Items = [];
    private static readonly Dictionary<string, bool> SummaryModes = new(StringComparer.Ordinal);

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

    internal static object[] Snapshot()
    {
        lock (Gate) return Items.ToArray();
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
            var candidate = Items.Append(drawing).ToArray();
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

    internal static void Clear()
    {
        lock (Gate)
        {
            Items.Clear();
            SummaryModes.Clear();
        }
        Changed?.Invoke();
    }

    internal static string SummaryText()
    {
        int caps = CaptureCount;
        int draws = DrawingCount;
        if (caps == 0 && draws == 0)
            return "No results captured yet in this session. Export a table from any tool and choose 'Add to session report', or add model tables inside Reports.";
        return $"{caps} captured result{(caps == 1 ? "" : "s")} and {draws} drawing{(draws == 1 ? "" : "s")} ready for combined report (opening a tool alone does not count as a result).";
    }
}
