using System.Text.RegularExpressions;

namespace CSiNET8PluginExample1;

/// <summary>
/// Which wind cases act together. The wind window names its patterns prefix + C1X, C2XP, X, XTP and so on for the walls, RXP to RYN for the roof
/// with wind towards that side, and AX, VX, NX, KX, TX for across-wind, vortex, inner corner and twisting forces of wind along X. Wall and side forces take both signs; a roof pattern keeps its own.
/// </summary>
internal static partial class CodeCombinations
{
    internal const string RoofWind = "Roof wind, one way", SideWind = "Across or twisting wind";
    private static readonly Regex Roof = new("^(.*)R([XY])([PN])$"), Side = new("^(.*)([AVNKT])([XY])$");
    internal static bool IsRoof(string name) => Roof.IsMatch(name);

    // Wall pattern: where its positive sign blows, its share of the full force, and whether the side forces go with it.
    private static readonly Dictionary<string, (char Axis, int Way)[]> Ways = new() { ["X"] = [('X', 1)], ["Y"] = [('Y', 1)], ["A"] = [('X', 1), ('Y', 1)], ["B"] = [('X', 1), ('Y', -1)] };
    private static readonly (string End, string Way, double Share, bool Full)[] Walls =
        [("C1X", "X", 1, true), ("C1Y", "Y", 1, true), ("C2XP", "X", .75, false), ("C2XN", "X", .75, false), ("C2YP", "Y", .75, false), ("C2YN", "Y", .75, false), ("C3A", "A", .75, false), ("C3B", "B", .75, false),
            ("C4AP", "A", .563, false), ("C4AN", "A", .563, false), ("C4BP", "B", .563, false), ("C4BN", "B", .563, false), ("XTP", "X", 1, false), ("XTN", "X", 1, false), ("YTP", "Y", 1, false), ("YTN", "Y", 1, false), ("X", "X", 1, true), ("Y", "Y", 1, true)];

    internal static (string Case, double Factor, int Axis)[][] WindSets(Dictionary<string, string> roles)
    {
        string[] For(string role) => [.. roles.Where(p => p.Value == role).Select(p => p.Key)]; var roofs = For(RoofWind); var sides = For(SideWind); var walls = For("Wind"); var used = new HashSet<string>(); var sets = new List<(string, double, int)[]>();
        foreach (string n in roofs) if (!Roof.IsMatch(n)) throw new ArgumentException($"{n}: a roof wind case ends with RXP, RXN, RYP or RYN, as the wind window names it.");
        foreach (string n in sides) if (!Side.IsMatch(n)) throw new ArgumentException($"{n}: an across or twisting wind case ends with AX, VX, NX, KX, TX, AY, VY, NY, KY or TY, as the wind window names it.");
        foreach (string wall in walls) foreach (int sign in new[] { 1, -1 })
            {
                (string, double, int) push = (wall, sign, -1); sets.Add([push]);
                foreach (var (end, way, share, full) in Walls.Where(w => wall.EndsWith(w.End, StringComparison.Ordinal)).Take(1))
                {
                    string stem = wall[..^end.Length]; var lifts = new List<(string, double, int)?> { null };
                    foreach (var (axis, to) in Ways[way]) { string roof = $"{stem}R{axis}{(to * sign > 0 ? 'P' : 'N')}"; if (roofs.Contains(roof)) { used.Add(roof); lifts.Add((roof, share, -1)); } }
                    string[] Of(string letters) => full ? [.. letters.Select(c => $"{stem}{c}{way}").Where(sides.Contains)] : []; var across = Of("AVNK"); var twist = Of("T"); used.UnionWith(across); used.UnionWith(twist);
                    // Every sign of the side forces with the full force along the wind: the sets without them lie in between.
                    var around = new List<(string, double, int)[]> { Array.Empty<(string, double, int)>() };
                    foreach (string? a in across.Length > 0 ? across : [null]) foreach (string? t in twist.Length > 0 ? twist : [null])
                            foreach (int i in a == null ? new[] { 0 } : [1, -1]) foreach (int j in t == null ? new[] { 0 } : [1, -1])
                                    if (a != null || t != null) around.Add([.. a == null ? Array.Empty<(string, double, int)>() : [(a, i, -1)], .. t == null ? Array.Empty<(string, double, int)>() : [(t, j, -1)]]);
                    foreach (var lift in lifts) foreach (var more in around) if (lift != null || more.Length > 0) sets.Add([push, .. lift is { } l ? new[] { l } : [], .. more]);
                }
            }
        if (roofs.Concat(sides).FirstOrDefault(n => !used.Contains(n)) is { } alone) throw new ArgumentException($"{alone} has no wall wind case with the same prefix and direction. Give that case the role Wind.");
        return [.. sets];
    }
}
