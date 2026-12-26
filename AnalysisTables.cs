using System.Data;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal static partial class AnalysisTables
{
    internal static DataTable Read(cSapModel model, string name)
    {
        DataTable data;
        try { data = ModelTablesTab.Read(model, name); }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Check analysis results and ETABS display filters. {ex.Message}", ex);
        }
        if (data.Rows.Count == 0)
            throw new InvalidOperationException($"No {name} rows. Check analysis results and ETABS display filters.");
        foreach (DataColumn column in data.Columns)
            column.ColumnName = (string)column.ExtendedProperties["key"]!;
        return data;
    }

    private static (DataTable Data, double ToKN) ForceTable(cSapModel model, string key, string field)
    {
        var display = model.GetPresentUnits();
        var table = Read(model, key);
        var units = GravityUnits.From(display);
        if (display != model.GetPresentUnits() ||
            !string.Equals((table.Columns[field]?.ExtendedProperties["unit"] as string)?.Trim(),
                display.ToString().Split('_')[0], StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Cannot confirm {key} units. Check the ETABS display units.");
        return (table, units.Kilonewtons);
    }

    internal static double BaseForce(cSapModel model,string[] selected)=>BaseForces(model,selected).Values.Sum();
    internal static Dictionary<string,double> BaseForces(cSapModel model,string[] selected)
    {
        var (table, scale) = ForceTable(model, "Base Reactions", "FZ");
        var signed=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in selected)
        {
            var rows = table.AsEnumerable().Where(r =>
                name.Equals(Required(r, "OutputCase"), StringComparison.OrdinalIgnoreCase)).ToArray();
            if (rows.Length != 1 || (table.Columns.Contains("StepType") &&
                !string.IsNullOrWhiteSpace(rows[0]["StepType"].ToString())))
                throw new InvalidDataException($"Expected one static FZ for {name}.");
            signed.Add(name,Value(rows[0], "FZ")*scale);
        }
        return signed;
    }

    internal static Dictionary<(string Case, string Story), double> VerticalForces(cSapModel model, string[] selected)
    {
        var (table, scale) = ForceTable(model, "Story Forces", "P");
        var cases = selected.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var values = new Dictionary<(string, string), double>();
        foreach (DataRow row in table.Rows)
        {
            if (!cases.TryGetValue(Required(row, "OutputCase"), out var name) ||
                !Required(row, "Location").StartsWith("Bot", StringComparison.OrdinalIgnoreCase)) continue;
            string story = Required(row, "Story");
            // Verified on live ETABS 24: Story Forces reports downward gravity/compression P > 0
            // (matching Base Reactions FZ > 0). GravityInventory uses internal tension-positive p
            // (compression = -p), so negate Story Forces P at the CSI API adapter boundary.
            if ((table.Columns.Contains("StepType") && !string.IsNullOrWhiteSpace(row["StepType"].ToString())) ||
                !values.TryAdd((name, story), -Value(row, "P") * scale))
                throw new InvalidDataException($"Ambiguous Story Forces at {story}, {name}. Use one linear static result per cut.");
        }
        return values;
    }
}
