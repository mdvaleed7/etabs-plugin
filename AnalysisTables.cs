using System.Data;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal static partial class DirectionSweep
{
    internal static Dictionary<string, Mode[]> Load(cSapModel model)
    {
        if (!model.GetModelIsLocked())
            throw new InvalidOperationException("Run modal analysis in ETABS first.");
        int n = 0;
        string[] cases = [], steps = [];
        double[] numbers = [], periods = [], x = [], y = [], z = [], rx = [], ry = [], rz = [], mass = [], stiffness = [];
        int code = model.Results.ModalParticipationFactors(ref n, ref cases, ref steps, ref numbers, ref periods,
            ref x, ref y, ref z, ref rx, ref ry, ref rz, ref mass, ref stiffness);
        if (code != 0 || n < 1 || cases?.Length != n || numbers?.Length != n || periods?.Length != n ||
            x?.Length != n || y?.Length != n || mass?.Length != n)
            throw new InvalidOperationException($"No complete modal results (ETABS code {code}). Select analysed modal cases for output in ETABS.");
        // An excluded modal case can still return participation factors with zero step numbers.
        if (numbers.Any(step => step == 0))
            throw new InvalidDataException("ETABS returned zero mode numbers. Select the analysed modal cases for output in ETABS, then reload.");
        return Enumerable.Range(0, n).GroupBy(i => cases[i]).ToDictionary(g => g.Key, g => g.Select(i =>
        {
            double step = numbers[i];
            if (string.IsNullOrWhiteSpace(cases[i]) || step < 1 || step != Math.Truncate(step) ||
                !double.IsFinite(periods[i]) || periods[i] <= 0 || !double.IsFinite(mass[i]) || mass[i] <= 1e-12 ||
                !double.IsFinite(x[i]) || !double.IsFinite(y[i]))
                throw new InvalidDataException($"Invalid participation factors, period or mass at result {i + 1}.");
            return new Mode(checked((int)step), periods[i], x[i], y[i], mass[i],
                rz?.Length == n && double.IsFinite(rz[i]) ? rz[i] : null);
        }).OrderBy(m => m.Number).ToArray());
    }
}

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
            if ((table.Columns.Contains("StepType") && !string.IsNullOrWhiteSpace(row["StepType"].ToString())) ||
                !values.TryAdd((name, story), Value(row, "P") * scale))
                throw new InvalidDataException($"Ambiguous Story Forces at {story}, {name}. Use one linear static result per cut.");
        }
        return values;
    }
}
