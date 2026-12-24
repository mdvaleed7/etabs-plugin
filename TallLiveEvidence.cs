using System.Data;
using System.Globalization;

namespace CSiNET8PluginExample1;

// Missing results remain NaN for the calculation model; they must never become numeric zero.
internal static class TallLiveEvidence
{
    internal static double Parse(object? item)
    {
        if (item is double d) return double.IsFinite(d) ? d : double.NaN;
        return item is null or DBNull ||
            !double.TryParse(Convert.ToString(item,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out var v) ||
            !double.IsFinite(v) ? double.NaN : v;
    }
    internal static bool SingleValue(string? stepType, object? step)
    {
        string stamp=stepType?.Trim()??"";
        return (stamp.Length==0||stamp.Equals("Single Value",StringComparison.OrdinalIgnoreCase))
            && Parse(step)==0;
    }
    internal static HashSet<string> Finished(int count,string[] names,int[] states)
    {
        if(count<=0||names.Length!=count||states.Length!=count||
            names.Any(string.IsNullOrWhiteSpace)||names.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=count)
            throw new InvalidDataException("Incomplete or duplicated ETABS case status; no live results verified.");
        return names.Where((_,i)=>states[i]==4).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
    internal static DataRow[] VerifiedRows(DataTable table,string selected,ISet<string> finished)
    {
        if(string.IsNullOrWhiteSpace(selected)||!finished.Contains(selected)||!table.Columns.Contains("OutputCase")
            || !table.Columns.Contains("StepType")) return [];
        string? step = new[]{"StepNum","StepNumber","Step"}.FirstOrDefault(table.Columns.Contains);
        if(step is null)return [];
        var values=table.AsEnumerable().Where(row=>Text(row,"OutputCase").Equals(selected,StringComparison.OrdinalIgnoreCase)).ToArray();
        // A step envelope or ambiguous identity invalidates the whole selected slice.
        return values.All(row=>SingleValue(Text(row,"StepType"),row[step]))?values:[];
    }
    internal static string Text(DataRow row,string column) =>
        row.Table.Columns.Contains(column)?Convert.ToString(row[column],CultureInfo.InvariantCulture)?.Trim()??"":"";
    internal static double Number(DataRow row,string column) => row.Table.Columns.Contains(column)?Parse(row[column]):double.NaN;
    internal static bool Unit(DataTable table,string field,params string[] permitted)
    {
        var col=table.Columns[field];
        // No column or no metadata is unavailable; a vendor-declared empty string may be valid dimensionless.
        return col?.ExtendedProperties["unit"] is string u && permitted.Contains(u.Trim(),StringComparer.OrdinalIgnoreCase);
    }
    internal static double DirectionalDrift(IEnumerable<DataRow> rows,string story,string axis)
    {
        var exact=rows.Where(row=>Text(row,"Story").Equals(story,StringComparison.OrdinalIgnoreCase)&&
            Text(row,"Direction").Equals(axis,StringComparison.OrdinalIgnoreCase)).ToArray();
        var values=exact.Select(row=>Number(row,"Drift")).ToArray();
        return values.Length==1&&double.IsFinite(values[0])&&values[0]>=0?values[0]:double.NaN;
    }
    internal static double OneMagnitude(IEnumerable<DataRow> rows,string field,bool requirePositive=false)
    {
        var exact=rows.ToArray();if(exact.Length!=1)return double.NaN;
        double x=Number(exact[0],field);
        return double.IsFinite(x)&&(!requirePositive||x>0)?Math.Abs(x):double.NaN;
    }
}