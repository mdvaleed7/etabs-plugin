using System.Globalization;
using System.Text.Json;
namespace CSiNET8PluginExample1;

internal static class SlabNativeStripReview
{
    internal const string Limits="RAW GOVERNING DESIGN OUTPUTS ONLY — NOT CHECKED for engineering, native design freshness, code/axis semantics or units of individual fields. Top, bottom and shear may govern different combinations. Never use as a concurrent force vector, area-per-metre demand or approved reinforcement.";
    internal sealed record Row(string Story,string Strip,double StationRaw,double ConcWidthRaw,string FTopCombo,double FTopMomentRaw,double FTopAreaRaw,double FTopAMinRaw,string FBotCombo,double FBotMomentRaw,double FBotAreaRaw,double FBotAMinRaw,double AxialForceRaw,string VCombo,double VForceRaw,double VAreaRaw,string NativeStatus,double GlobalXRaw,double GlobalYRaw,string Layer);
    internal sealed record OutputState(string Kind,string Name,int? CaseStatus,bool Selected);
    internal sealed record StripPoint(string Point,double GlobalXRaw,double GlobalYRaw,double GlobalZRaw,double WBLeftRaw,double WBRightRaw,double WALeftRaw,double WARightRaw,bool AutoWiden);
    internal sealed record StripGeometry(string Name,int NativeDesignType,string Guid,StripPoint[] Points);
    internal sealed record Capture(string SourceJson,string AcquiredUtc,string[] StripNames,StripGeometry[] Geometry,OutputState[] OutputSelection,Row[] Rows,string Scope);
    internal static void ValidateGeometry(string[] names,StripGeometry[] geometry)
    {
        if(geometry.Length!=names.Length||geometry.Select(g=>g.Name).Distinct(StringComparer.Ordinal).Count()!=names.Length||!names.ToHashSet(StringComparer.Ordinal).SetEquals(geometry.Select(g=>g.Name)))
            throw new InvalidDataException("Geometry not exactly mapped to strip roster.");
        foreach(var g in geometry)
        {
            if(string.IsNullOrWhiteSpace(g.Guid)||g.Points.Length<2||g.Points.Length>10000||g.Points.Any(p=>string.IsNullOrWhiteSpace(p.Point)||!new[]{p.GlobalXRaw,p.GlobalYRaw,p.GlobalZRaw,p.WBLeftRaw,p.WBRightRaw,p.WALeftRaw,p.WARightRaw}.All(double.IsFinite)))
                throw new InvalidDataException("Incomplete or nonfinite strip geometry.");
        }
        if(geometry.Select(g=>g.Guid).Distinct(StringComparer.Ordinal).Count()!=geometry.Length)throw new InvalidDataException("Duplicate strip GUID.");
    }
    internal static Row[] Validate(string[] stripNames,OutputState[] output,Row[] rows)
    {
        if(stripNames.Length<1||stripNames.Length>100000||stripNames.Any(string.IsNullOrWhiteSpace)||stripNames.Distinct(StringComparer.Ordinal).Count()!=stripNames.Length)
            throw new InvalidDataException("Strip names missing or ambiguous.");
        if(rows.Length<1||rows.Length>200000)throw new InvalidDataException("No usable design output rows, or oversized report.");
        if(output.Any(o=>string.IsNullOrWhiteSpace(o.Name))||output.Select(o=>o.Name).Distinct(StringComparer.Ordinal).Count()!=output.Length)
            throw new InvalidDataException("Output case/combination roster missing or ambiguous.");
        var names=stripNames.ToHashSet(StringComparer.Ordinal);
        foreach(var r in rows)
        {
            if(string.IsNullOrWhiteSpace(r.Story)||string.IsNullOrWhiteSpace(r.Layer)||string.IsNullOrWhiteSpace(r.NativeStatus)||!names.Contains(r.Strip))
                throw new InvalidDataException("Unattributed strip/station/status.");
            if(!new[]{r.StationRaw,r.ConcWidthRaw,r.FTopMomentRaw,r.FTopAreaRaw,r.FTopAMinRaw,r.FBotMomentRaw,r.FBotAreaRaw,r.FBotAMinRaw,r.AxialForceRaw,r.VForceRaw,r.VAreaRaw,r.GlobalXRaw,r.GlobalYRaw}.All(double.IsFinite)||r.ConcWidthRaw<=0)
                throw new InvalidDataException("Nonfinite field or unusable station width.");
            // Keep native status and absent/unknown governing combination labels as raw evidence.
            // A known load combination is not proof of design applicability or concurrency.
        }
        if(rows.Select(r=>(r.Story,r.Strip,r.Layer,r.StationRaw,r.GlobalXRaw,r.GlobalYRaw)).Distinct().Count()!=rows.Length)
            throw new InvalidDataException("Ambiguous duplicate station identities. No favorable reduction performed.");
        return rows;
    }
    internal static string WriteJson(Capture data)=>JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true});
}
