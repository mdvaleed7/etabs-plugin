using System.Globalization;
using System.Text.Json;

namespace CSiNET8PluginExample1;

/// <summary>
/// What the wind window wrote and from which basic wind speed, kept beside the model. ETABS storey loads hold no speed,
/// so the input checklist uses this record, and only while the loads in the model still match it.
/// </summary>
internal sealed record WindRecord(double SpeedMps, WindRecord.Load[] Loads)
{
    internal sealed record Load(string Pattern, string Storey, double Fx, double Fy);
    internal const string Key = "Load Pattern Definitions - Auto Wind - User Loads";

    internal static string PathFor(string modelFile) => Path.ChangeExtension(modelFile, null) + ".wind.json";
    internal void Save(string modelFile) => File.WriteAllText(PathFor(modelFile), JsonSerializer.Serialize(this));

    /// <summary>Ok is null when the loads no longer match. Table values are in the units shown; kilonewtons converts them.</summary>
    internal static (string Text, double Speed, bool? Ok) Compare(string modelFile, Dictionary<string, string>[] table, double kilonewtons)
    {
        string path = PathFor(modelFile);
        ModelWriteGuard.Require(File.Exists(path), "There is no record of wind loads written by this plugin.");
        WindRecord record;
        try { record = JsonSerializer.Deserialize<WindRecord>(File.ReadAllText(path)) is { Loads.Length: > 0 } r ? r : throw new JsonException("empty"); }
        catch (JsonException ex) { throw new InvalidDataException("The wind record beside the model is not readable: " + ex.Message, ex); }
        double Sum(Load l, string field) => table.Where(r => r.GetValueOrDefault("Name") == l.Pattern && r.GetValueOrDefault("Story") == l.Storey)
            .Sum(r => double.TryParse(r.GetValueOrDefault(field), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v * kilonewtons : 0);
        bool Same(double a, double b) => Math.Abs(a - b) <= Math.Max(.05, 1e-3 * Math.Abs(b));
        var changed = record.Loads.Where(l => !Same(Sum(l, "Fx"), l.Fx) || !Same(Sum(l, "Fy"), l.Fy)).Select(l => l.Pattern).Distinct().ToArray();
        return changed.Length > 0 ? ($"loads changed since the wind window wrote them: {string.Join(", ", changed.Take(6))}", record.SpeedMps, null) : ("wind window, loads unchanged", record.SpeedMps, true);
    }
}
