using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>The hand-made models here answer object by object only, so this suite covers the path taken when ETABS gives no answer for the whole model.</summary>
internal static class BulkRead
{
    internal static bool Enabled => false;
    internal sealed record Frame(string Label, string Story, string? Section, string I, string J);
    internal sealed record Area(string Label, string Story, string[] Joints);
    internal static Dictionary<string, (double X, double Y, double Z)>? Points(cSapModel _) => null;
    internal static Dictionary<string, Frame>? Frames(cSapModel _) => null;
    internal static Dictionary<string, Area>? Areas(cSapModel _) => null;
    internal static Dictionary<string, int[]>? ByOwner(int code, int count, string[]? owners, params Array?[] rest) => null;
    internal static T[] Pick<T>(this T[] all, int[] rows) => Array.ConvertAll(rows, r => all[r]);
}
