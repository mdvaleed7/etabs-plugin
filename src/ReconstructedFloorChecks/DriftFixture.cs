using System.Data;
namespace CSiNET8PluginExample1;
internal static class AnalysisTables
{
    internal static string Required(DataRow r,string key)=>r[key].ToString()!;
    internal static double Value(DataRow r,string key)=>Convert.ToDouble(r[key],System.Globalization.CultureInfo.InvariantCulture);
}
