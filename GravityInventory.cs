using ETABSv1;

namespace CSiNET8PluginExample1;

internal static partial class GravityInventory
{
    internal static Floor[] Floors(cSapModel model)
    {
        var display = model.GetPresentUnits();
        var units = GravityUnits.From(display);
        int count = 0;
        double baseZ = 0;
        string[] names = [], similar = [];
        double[] z = [], heights = [], spliceHeight = [];
        bool[] master = [], splice = [];
        int[] colours = [];
        // GetStories_2 returns the base separately. A basement storey can be below global zero.
        if (model.Story.GetStories_2(ref baseZ, ref count, ref names, ref z, ref heights, ref master,
            ref similar, ref splice, ref spliceHeight, ref colours) != 0 || count < 1 ||
            !ValidNames(count, names) || z?.Length != count || !double.IsFinite(baseZ) ||
            z.Any(v => !double.IsFinite(v) || v <= baseZ) || z.Distinct().Count() != count)
            throw new InvalidOperationException("Cannot verify active tower storey names and elevations.");

        Dictionary<string, double> areas = new(StringComparer.OrdinalIgnoreCase);
        string issue = "No floor area. Enter an override.";
        try
        {
            var table = AnalysisTables.Read(model, "Material List by Story");
            areas = ReadAreas(table);
        }
        catch (Exception ex)
        {
            issue = $"Enter area manually. {ex.Message}";
        }
        if (model.GetPresentUnits() != display)
            throw new InvalidOperationException("ETABS units changed while reading floor areas. Refresh the inventory.");
        return Enumerable.Range(0, count).OrderByDescending(i => z[i]).Select(i =>
        {
            double area = areas.GetValueOrDefault(names[i]);
            return new Floor(names[i], z[i] * units.Metres, area, area > 0 ? "Material List maximum — not verified plan-area union" : issue);
        }).ToArray();
    }

    internal static Case[] Cases(cSapModel model)
    {
        var cases = model.LoadCases;
        var patterns = model.LoadPatterns;
        int count = 0;
        string[] names = [];
        if (cases.GetNameList(ref count, ref names, eLoadCaseType.LinearStatic) != 0 || !ValidNames(count, names))
            throw new InvalidOperationException("Cannot list linear static cases.");
        var result = new List<Case>(count);
        foreach (string name in names ?? [])
        {
            int n = 0;
            string[] types = [], loads = [];
            double[] factors = [];
            if (cases.StaticLinear.GetLoads(name, ref n, ref types, ref loads, ref factors) != 0 || n < 0 ||
                (types?.Length ?? 0) != n || (loads?.Length ?? 0) != n || (factors?.Length ?? 0) != n)
                throw new InvalidOperationException($"Incomplete load terms for case {name}.");

            bool dead = false, live = false, other = false;
            var terms = new string[n];
            var reviewed=new List<PatternTerm>();
            for (int i = 0; i < n; i++)
            {
                if (!double.IsFinite(factors[i]) || string.IsNullOrWhiteSpace(types[i]) || string.IsNullOrWhiteSpace(loads[i]))
                    throw new InvalidOperationException($"Invalid load term {i + 1} in case {name}.");
                string label = types[i];
                var pattern = eLoadPatternType.Other;
                if (string.Equals(types[i], "Load", StringComparison.OrdinalIgnoreCase))
                {
                    if (patterns.GetLoadType(loads[i], ref pattern) != 0)
                        throw new InvalidOperationException($"Cannot verify pattern {loads[i]} in case {name}.");
                    label = pattern.ToString();
                    double sw=0;
                    if(patterns.GetSelfWTMultiplier(loads[i],ref sw)!=0||!double.IsFinite(sw))
                        throw new InvalidOperationException($"Cannot verify native self-weight multiplier for {loads[i]}.");
                    reviewed.Add(new(loads[i],label,factors[i],sw));
                }
                terms[i] = FormattableString.Invariant($"{factors[i]:R} × {loads[i]} ({label})");
                if (pattern is eLoadPatternType.Dead or eLoadPatternType.SuperDead) dead = true;
                else if (pattern is eLoadPatternType.Live or eLoadPatternType.ReduceLive or eLoadPatternType.Rooflive or eLoadPatternType.PatternLive) live = true;
                else other = true;
            }
            string kind = other || (!dead && !live) ? "Other" : dead && live ? "Mixed" : dead ? "Dead" : "Live";
            result.Add(new Case(name, kind, n == 0 ? "No applied terms" : string.Join("; ", terms), loads){ReviewedTerms=reviewed.ToArray()});
        }
        return result.ToArray();
    }

    private static bool ValidNames(int count, string[] names) =>
        count >= 0 && (names?.Length ?? 0) == count && (count == 0 ||
            (!names.Any(string.IsNullOrWhiteSpace) && names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == count));
}
