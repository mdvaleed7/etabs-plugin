using System.Data;

namespace CSiNET8PluginExample1;

internal static class ModifierPreviewDetail
{
    // Presentation only: use the same immutable formatted values the guarded preview displays.
    // This does not reconstruct or modify any native factors.
    internal static DataTable? Create(DataRow row)
    {
        bool obj = row.Table.Columns.Contains("Object before") && row.Table.Columns.Contains("Object after");
        bool sec = row.Table.Columns.Contains("Section before") && row.Table.Columns.Contains("Section after");
        if (obj == sec) return null;
        string[] columns = obj ? ["Section factors","Object before","Object after"] : ["Section before","Section after","Sample Obj factors"];
        if(columns.Any(c=>!row.Table.Columns.Contains(c))) return null;
        string? effective = row.Table.Columns.Cast<DataColumn>().Select(c=>c.ColumnName).SingleOrDefault(c=>c.StartsWith("Effective (",StringComparison.Ordinal));
        if(effective == null) return null;
        var names = columns.Select(c=>Convert.ToString(row[c])?.Split(" / ",StringSplitOptions.None) ?? []).Append(Convert.ToString(row[effective])?.Split(" / ",StringSplitOptions.None) ?? []).ToArray();
        int n = names[0].Length;
        if(n is not (8 or 10) || names.Any(a=>a.Length!=n)) return null;
        string[] factors = n == 8 ? ["A","As2","As3","J","I22","I33","Mass","Weight"] : ["F11","F22","F12","M11","M22","M12","V13","V23","Mass","Weight"];
        var result = new DataTable("Read-only factor comparison");
        result.Columns.Add("Factor");
        foreach(string name in columns) result.Columns.Add(name);
        result.Columns.Add("Effective after");
        for(int i=0;i<n;i++) result.Rows.Add(factors[i],names[0][i],names[1][i],names[2][i],names[3][i]);
        return result;
    }
}
