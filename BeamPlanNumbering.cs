using System.Globalization;
namespace CSiNET8PluginExample1;

// Draft marks only: no ETABS label, section or other assignment is modified.
internal static class BeamPlanNumbering
{
    internal readonly record struct Item(string Id, int DirectionGroup, double CenterXMetres, double CenterYMetres);
    internal readonly record struct Options(double LineToleranceMm, bool VerticalRows)
    {
        internal string Description => $"Line tolerance {LineToleranceMm.ToString("0.##", CultureInfo.InvariantCulture)} mm; Y beams {(VerticalRows ? "rows bottom-to-top" : "columns left-to-right")}; angled separate";
    }

    internal static string[] Order(IEnumerable<Item> items, Options options)
    {
        if (!double.IsFinite(options.LineToleranceMm) || options.LineToleranceMm < 0 || options.LineToleranceMm > 5000)
            throw new ArgumentOutOfRangeException(nameof(options), "Line tolerance must be between 0 and 5000 mm.");
        var entries = items.ToArray();
        if (entries.Any(x => string.IsNullOrWhiteSpace(x.Id) || x.DirectionGroup is < 0 or > 2 ||
            !double.IsFinite(x.CenterXMetres) || !double.IsFinite(x.CenterYMetres)) ||
            entries.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != entries.Length)
            throw new InvalidDataException("Invalid beam-numbering roster.");
        double toleranceMetres = options.LineToleranceMm / 1000;
        var result = new List<string>(entries.Length);

        // Anchor each band at its lowest transverse ordinate; do not chain neighbouring lines.
        void AppendBands(IEnumerable<Item> group, bool byRows)
        {
            double Across(Item x) => byRows ? x.CenterYMetres : x.CenterXMetres;
            double Along(Item x) => byRows ? x.CenterXMetres : x.CenterYMetres;
            var sorted = group.OrderBy(Across).ThenBy(Along).ThenBy(x => x.Id, StringComparer.Ordinal).ToArray();
            for (int start = 0; start < sorted.Length;)
            {
                int end = start + 1;
                while (end < sorted.Length && Across(sorted[end]) - Across(sorted[start]) <= toleranceMetres + 1e-10) end++;
                result.AddRange(sorted[start..end].OrderBy(Along).ThenBy(Across).ThenBy(x => x.Id, StringComparer.Ordinal).Select(x => x.Id));
                start = end;
            }
        }
        AppendBands(entries.Where(x => x.DirectionGroup == 0), true);
        AppendBands(entries.Where(x => x.DirectionGroup == 1), options.VerticalRows);
        // Angled beams retain their own group. Draft ordering cannot identify the structural support system.
        result.AddRange(entries.Where(x => x.DirectionGroup == 2).OrderBy(x => x.CenterYMetres)
            .ThenBy(x => x.CenterXMetres).ThenBy(x => x.Id, StringComparer.Ordinal).Select(x => x.Id));
        return result.ToArray();
    }
}