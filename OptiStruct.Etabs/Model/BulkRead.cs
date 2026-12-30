using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Reads all joints, frames, areas or loads of a model in one ETABS call. A call for each object costs close to a millisecond, which is a
/// minute on a large tower. Every method returns null when ETABS does not give a complete answer; the caller then reads object by object.
/// </summary>
internal static class BulkRead
{
    /// <summary>Tests switch this off to compare with the object-by-object answers.</summary>
    internal static bool Enabled = true;
    /// <summary>Section is null for a frame with an automatic selection list: ask ETABS for that one.</summary>
    internal sealed record Frame(string Label, string Story, string? Section, string I, string J);
    internal sealed record Area(string Label, string Story, eAreaDesignOrientation Kind, string[] Joints);

    private static T? Try<T>(Func<T?> read) where T : class
    {
        if (!Enabled) return null;
        try { return read(); } catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }
    private static bool Full(int count, params Array?[] all) => count >= 0 && all.All(a => a?.Length >= count);

    internal static Dictionary<string, (double X, double Y, double Z)>? Points(cSapModel model) => Try(() =>
    {
        int n = 0; string[] names = []; double[] x = [], y = [], z = [];
        if (model.PointObj.GetAllPoints(ref n, ref names, ref x, ref y, ref z, "Global") != 0 || !Full(n, names, x, y, z)) return null;
        return Enumerable.Range(0, n).ToDictionary(i => names[i], i => (x[i], y[i], z[i]), StringComparer.Ordinal);
    });

    private static Dictionary<string, (string Label, string Story)>? Labels(int n, string[] names, string[] labels, string[] stories) =>
        Full(n, names, labels, stories) ? Enumerable.Range(0, n).ToDictionary(i => names[i], i => (labels[i], stories[i]), StringComparer.Ordinal) : null;

    internal static Dictionary<string, Frame>? Frames(cSapModel model) => Try(() =>
    {
        int n = 0, k = 0; string[] names = [], sections = [], stories = [], i = [], j = [], named = [], labels = [], floors = []; int[] cardinal = [];
        double[] ax = [], ay = [], az = [], bx = [], by = [], bz = [], angle = [], ox = [], px = [], oy = [], py = [], oz = [], pz = [];
        if (model.FrameObj.GetAllFrames(ref n, ref names, ref sections, ref stories, ref i, ref j, ref ax, ref ay, ref az, ref bx, ref by, ref bz, ref angle,
                ref ox, ref px, ref oy, ref py, ref oz, ref pz, ref cardinal, "Global") != 0 || !Full(n, names, sections, i, j)) return null;
        if (model.FrameObj.GetLabelNameList(ref k, ref named, ref labels, ref floors) != 0 || k != n || Labels(k, named, labels, floors) is not { } label) return null;
        var plain = sections.Take(n).Distinct().ToDictionary(s => s ?? "", s => { eFramePropType kind = eFramePropType.Auto; return !string.IsNullOrEmpty(s) && s != "None" && model.PropFrame.GetTypeOAPI(s, ref kind) == 0 && kind != eFramePropType.Auto; });
        return Enumerable.Range(0, n).ToDictionary(f => names[f], f => new Frame(label[names[f]].Label, label[names[f]].Story, plain[sections[f] ?? ""] ? sections[f] : null, i[f], j[f]), StringComparer.Ordinal);
    });

    internal static Dictionary<string, Area>? Areas(cSapModel model) => Try(() =>
    {
        int n = 0, corners = 0, k = 0; string[] names = [], joints = [], named = [], labels = [], floors = []; eAreaDesignOrientation[] kinds = []; int[] last = []; double[] x = [], y = [], z = [];
        if (model.AreaObj.GetAllAreas(ref n, ref names, ref kinds, ref corners, ref last, ref joints, ref x, ref y, ref z) != 0 || !Full(n, names, kinds, last) || !Full(corners, joints)) return null;
        if (model.AreaObj.GetLabelNameList(ref k, ref named, ref labels, ref floors) != 0 || k != n || Labels(k, named, labels, floors) is not { } label) return null;
        if (n > 0 && last[n - 1] != corners - 1) return null; // the list gives the last corner of each area
        return Enumerable.Range(0, n).ToDictionary(a => names[a], a => new Area(label[names[a]].Label, label[names[a]].Story, kinds[a], joints[(a == 0 ? 0 : last[a - 1] + 1)..(last[a] + 1)]), StringComparer.Ordinal);
    });

    /// <summary>Row numbers of each owner in a list that ETABS returned for the whole model.</summary>
    internal static Dictionary<string, int[]>? ByOwner(int code, int count, string[]? owners, params Array?[] rest) =>
        !Enabled || code != 0 || count < 0 || count > 0 && !Full(count, [owners, .. rest]) ? null
        : Enumerable.Range(0, count).GroupBy(r => owners![r], StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
    internal static T[] Pick<T>(this T[] all, int[] rows) => Array.ConvertAll(rows, r => all[r]);
}
