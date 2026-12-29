using System.Data;
using System.Globalization;

namespace CSiNET8PluginExample1;

// Positive display-table evidence only; never infer load direction, transfer or an empty-model inventory.
internal sealed class DiagramLoadSets
{
    internal const string AssignmentTable = "Area Load Assignments - Uniform Load Sets";
    internal const string DefinitionTable = "Shell Uniform Load Sets";
    internal const string Scope = "Named load sets: returned display-table rows only; native signed value/unit, direction and completeness NOT CHECKED. Direct sums exclude named sets.";
    private readonly Dictionary<string, string[]> labels;
    private readonly bool unavailable;
    private readonly Dictionary<string, Dictionary<string, double>> namedKPa = new(StringComparer.Ordinal);

    // Conditional comparison only. Never merge named assignments into the direct load list.
    internal string? CompareDownward(string area, FloorLoadDiagramExporter.Assignment[] direct)
    {
        if (!namedKPa.TryGetValue(area, out var named) || direct.Any(x => !double.IsFinite(x.DownKPa))) return null;
        var values = new Dictionary<string, double>(named, StringComparer.Ordinal);
        foreach (var load in direct)
            values[load.Pattern] = values.GetValueOrDefault(load.Pattern) + load.DownKPa;
        double sum = values.Values.Sum();
        if (!double.IsFinite(sum)) return null;
        static string Format(double x) => x.ToString("G10", CultureInfo.InvariantCulture) + " kPa";
        return "IF SET POSITIVE DOWN  /  NOT CHECKED   " +
            string.Join("   /   ", values.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + " " + Format(p.Value))) +
            "   /   Direct + set " + Format(sum);
    }
    private DiagramLoadSets(Dictionary<string, string[]> labels, bool unavailable = false) =>
        (this.labels, this.unavailable) = (labels, unavailable);
    internal static DiagramLoadSets Unavailable() => new(new(StringComparer.OrdinalIgnoreCase), true);
    internal const string MissingSets = "Named load sets NOT CHECKED (tables unavailable or ambiguous).";
    internal string[] For(string area) => unavailable
        ? [MissingSets]
        : labels.GetValueOrDefault(area) ?? [];
    internal static DiagramLoadSets Project(DataTable assignments, DataTable definitions, IEnumerable<string> roster,
        IReadOnlySet<string>? patterns)
    {
        if (assignments.TableName != AssignmentTable || definitions.TableName != DefinitionTable)
            throw new InvalidDataException("Unexpected named load-set table.");
        static DataColumn Field(DataTable t, string key)
        {
            var matches = t.Columns.Cast<DataColumn>().Where(c => Equals(c.ExtendedProperties["key"], key)).ToArray();
            if (matches.Length != 1) throw new InvalidDataException($"Expected unique {key} in {t.TableName}.");
            return matches[0];
        }
        static string Read(DataRow row, DataColumn column) => Convert.ToString(row[column], CultureInfo.InvariantCulture)?.Trim() ?? "";
        var area = Field(assignments, "UniqueName");
        var assignedSet = Field(assignments, "LoadSet");
        var name = Field(definitions, "Name");
        var pattern = Field(definitions, "LoadPattern");
        var value = Field(definitions, "LoadValue");
        string unit = Convert.ToString(value.ExtendedProperties["unit"], CultureInfo.InvariantCulture)?.Trim() ?? "";
        var areas = roster.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (areas.Any(string.IsNullOrWhiteSpace)) throw new InvalidDataException("Invalid area roster.");
        var defs = definitions.Rows.Cast<DataRow>().GroupBy(row => Read(row, name), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var projected = new DiagramLoadSets(result);
        double toKPa = unit.Replace("²", "2") switch
        {
            "kN/m2" or "kPa" => 1, "N/mm2" => 1000, "N/m2" => 0.001, _ => double.NaN
        };
        foreach (var assignment in assignments.Rows.Cast<DataRow>().GroupBy(row => Read(row, area), StringComparer.OrdinalIgnoreCase))
        {
            if (!areas.Contains(assignment.Key) || assignment.Count() != 1)
                throw new InvalidDataException("Unknown or duplicate load-set area assignment.");
            string set = Read(assignment.Single(), assignedSet);
            if (set.Length == 0) throw new InvalidDataException("Blank named load-set assignment.");
            if (!defs.TryGetValue(set, out var rows) || rows.Length == 0)
            {
                result[assignment.Key] = [$"Load set {set} | NOT CHECKED (definition not returned)."];
                continue;
            }
            var setLabels = new List<string>();
            var numeric = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            bool complete = double.IsFinite(toKPa);
            foreach (var row in rows)
            {
                string pat = Read(row, pattern);
                if (pat.Length == 0 || string.IsNullOrWhiteSpace(unit) ||
                    !double.TryParse(Read(row, value), NumberStyles.Float, CultureInfo.InvariantCulture, out double raw) || !double.IsFinite(raw))
                {
                    complete = false;
                    setLabels.Add($"Load set {set} | NOT CHECKED (invalid pattern, value or native unit).");
                    continue;
                }
                if (patterns != null && !patterns.Contains(pat)) continue;
                complete &= numeric.TryAdd(pat, raw * toKPa);
                setLabels.Add($"Load set {set} | {pat}: {raw.ToString("R", CultureInfo.InvariantCulture)} {unit} (native signed; direction NOT CHECKED)");
            }
            // Duplicate pattern rows are ambiguity, not implicit additive assignments.
            if (rows.GroupBy(row => Read(row, pattern), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() != 1))
                setLabels = [$"Load set {set} | NOT CHECKED (duplicate definition patterns)."];
            else if (complete && numeric.Count > 0)
                projected.namedKPa.Add(assignment.Key, numeric);
            if (setLabels.Count == 0)
                setLabels.Add($"Load set {set} | No selected definition rows returned; completeness NOT CHECKED.");
            result.Add(assignment.Key, setLabels.ToArray());
        }
        return projected;
    }
}