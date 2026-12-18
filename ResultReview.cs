using System.Data;
using System.Globalization;

namespace CSiNET8PluginExample1;

internal static class ResultReview
{
    internal static readonly Dictionary<string, string> Sources = new()
    {
        ["Review • Modal participation and periods"] = "Modal Participating Mass Ratios",
        ["Review • Static CM minus CR offsets"] = "Centers Of Mass And Rigidity",
        ["Review • Peak storey drift"] = "Story Drifts",
        ["Review • Peak diaphragm displacement"] = "Diaphragm Center Of Mass Displacements",
        ["Review • Peak max/average drift"] = "Diaphragm Max Over Avg Drifts",
        ["Review • Peak max/average displacement"] = "Story Max Over Avg Displacements",
        ["Review • Peak horizontal base reactions"] = "Base Reactions",
        ["Review • Peak storey shear"] = "Story Forces"
    };

    internal static DataTable Build(string title, DataTable source)
    {
        if (source.TableName != Sources[title] || source.Rows.Count == 0)
            throw new InvalidOperationException("No matching rows. Review ETABS analysis and display filters.");
        var output = new DataTable(title);
        output.ExtendedProperties["units"] = source.ExtendedProperties["units"];
        output.ExtendedProperties["model"] = source.ExtendedProperties["model"];
        var columns = source.Columns.Cast<DataColumn>().ToDictionary(
            c => (string?)c.ExtendedProperties["key"] ?? c.ColumnName, StringComparer.OrdinalIgnoreCase);
        string Get(DataRow r, string key) => columns.TryGetValue(key, out var c)
            ? r[c].ToString()!.Trim() : throw new InvalidOperationException($"ETABS did not return {key}.");
        string Optional(DataRow r, string key) => columns.ContainsKey(key) ? Get(r, key) : "";
        string Required(DataRow r, string key) => Get(r, key) is { Length: > 0 } value ? value
            : throw new InvalidOperationException($"Missing {key} in {source.TableName}.");
        string Unit(string key) => (string?)columns[key].ExtendedProperties["unit"] ?? "";
        double Number(DataRow r, string key)
        {
            string text = Required(r, key);
            if ((double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ||
                 double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out n)) && double.IsFinite(n))
                return n;
            throw new InvalidOperationException($"Invalid {key} in {source.TableName}: {text}");
        }
        static string Format(double value) => value.ToString("G12", CultureInfo.InvariantCulture);
        void Headers(params string[] names)
        {
            foreach (string name in names) output.Columns.Add(name);
        }

        var rows = source.AsEnumerable();
        if (source.TableName == "Modal Participating Mass Ratios")
        {
            Headers("Case", "Axis", "First mode shown", "First period (s)", "Peak mass mode",
                "Peak period (s)", "Peak fraction", "Last mode shown", "Cumulative fraction");
            foreach (var group in rows.GroupBy(r => Required(r, "Case")))
            {
                var modes = group.OrderBy(r => Number(r, "Mode")).ToArray();
                if (modes.GroupBy(r => Number(r, "Mode")).Any(g => g.Count() != 1))
                    throw new InvalidOperationException($"Repeated mode in {group.Key}. Check the modal case.");
                foreach (string axis in new[] { "UX", "UY", "RZ" })
                {
                    var peak = modes.MaxBy(r => Number(r, axis))!;
                    double mass = Number(peak, axis);
                    double sum = Number(modes[^1], "Sum" + axis);
                    if (mass < 0 || sum < 0 || mass > 1.0001 || sum > 1.0001)
                        throw new InvalidOperationException("Expected ETABS modal fractions in the range zero to one.");
                    output.Rows.Add(group.Key, axis, Get(modes[0], "Mode"), Format(Number(modes[0], "Period")),
                        mass > 0 ? Get(peak, "Mode") : "—", mass > 0 ? Format(Number(peak, "Period")) : "—",
                        Format(mass), Get(modes[^1], "Mode"), Format(sum));
                }
            }
            return output;
        }
        if (source.TableName == "Centers Of Mass And Rigidity")
        {
            string unit = Unit("XCM");
            if (unit.Length == 0 || new[] { "YCM", "XCR", "YCR" }.Any(k => Unit(k) != unit))
                throw new InvalidOperationException("Missing or inconsistent coordinate units.");
            Headers("Story", "Diaphragm", "Unit", "XCM", "YCM", "XCR", "YCR", "ΔX", "ΔY", "Offset magnitude");
            foreach (var row in rows)
            {
                string x = Get(row, "XCR"), y = Get(row, "YCR");
                string dx = "CR unavailable", dy = dx, length = dx;
                if (x.Length > 0 && y.Length > 0)
                {
                    double a = Number(row, "XCM") - Number(row, "XCR");
                    double b = Number(row, "YCM") - Number(row, "YCR");
                    dx = Format(a);
                    dy = Format(b);
                    length = Format(double.Hypot(a, b));
                }
                output.Rows.Add(Required(row, "Story"), Required(row, "Diaphragm"), unit,
                    Get(row, "XCM"), Get(row, "YCM"), x, y, dx, dy, length);
            }
            return output;
        }

        string[] components = source.TableName switch
        {
            "Story Drifts" => ["Drift"],
            "Diaphragm Center Of Mass Displacements" => ["UX", "UY"],
            "Base Reactions" => ["FX", "FY"],
            "Story Forces" => ["VX", "VY"],
            _ => ["Ratio"]
        };
        Headers("Case", "Case type", "Direction / item", "Component", "Signed peak", "Unit",
            "Story", "Diaphragm", "Location", "Point", "Step type", "Step", "Step label");
        foreach (var group in rows.GroupBy(r => (Case: Required(r, "OutputCase"),
            Type: Optional(r, "CaseType"), Direction: Optional(r, "Direction"), Item: Optional(r, "Item"),
            Diaphragm: Optional(r, "Diaphragm"), Location: Optional(r, "Location"))))
        foreach (string field in components)
        {
            // Keep one actual row per component. Different component peaks need not be simultaneous.
            var peak = group.MaxBy(r => Math.Abs(Number(r, field)))!;
            output.Rows.Add(group.Key.Case, group.Key.Type, group.Key.Direction + group.Key.Item, field,
                Get(peak, field), Unit(field), Optional(peak, "Story"), group.Key.Diaphragm, group.Key.Location,
                Optional(peak, "Label") + Optional(peak, "Point"), Optional(peak, "StepType"),
                Optional(peak, "StepNumber"), Optional(peak, "StepLabel"));
        }
        return output;
    }
}
