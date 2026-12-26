using System.Security.Cryptography;
using System.Text.Json;
using static CSiNET8PluginExample1.MultiLayerBeamReview;
namespace CSiNET8PluginExample1;
internal static class MixedLayerProfile
{
    internal sealed record Profile(string Name,int MaxLayers,bool AllowShared,int[] ThroughDiam,int[] ExtraDiam,WidthLimit[] Widths,DepthLimit[] Depths,string Evidence);
    private sealed record Envelope(int Version,Profile Profile,string Sha256);
    private static bool Valid(string s)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=1000&&!s.Any(char.IsControl);
    private static InvalidDataException Bad(string why)=>new("Mixed layer profile NOT CHECKED: "+why);
    internal static void Validate(Profile p)
    {
        bool Diam(int[] d)=>d is {Length:>=1 and <=6}&&d.Distinct().Count()==d.Length&&d.All(v=>v is >=6 and <=60);
        if(p==null||!Valid(p.Name)||!Valid(p.Evidence)||p.MaxLayers is <1 or >6||!Diam(p.ThroughDiam)||!Diam(p.ExtraDiam)||
            p.Widths is not {Length:>=1 and <=20}||p.Widths.Any(w=>w==null||!double.IsFinite(w.Width)||w.Width<0||w.Count is <1 or >40)||p.Widths[0].Width!=0||
            p.Widths.Zip(p.Widths.Skip(1)).Any(x=>x.First.Width>=x.Second.Width)||p.Depths==null||p.Depths.Length>20||
            p.Depths.Any(d=>d==null||!double.IsFinite(d.Depth)||d.Depth<0||d.Layers is <1 or >6)||
            p.Depths.Length>0&&(p.Depths[0].Depth!=0||p.Depths.Zip(p.Depths.Skip(1)).Any(x=>x.First.Depth>=x.Second.Depth)))
            throw Bad("invalid reviewed width/depth thresholds, allowed diameters, maximum layers or provenance.");
    }
    private static string Hash(Profile p)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(p)));
    internal static string Write(Profile p)
    {
        Validate(p);return JsonSerializer.Serialize(new Envelope(1,p,Hash(p)),new JsonSerializerOptions{WriteIndented=true});
    }
    internal static Profile Read(string text)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>128000)throw Bad("invalid profile length.");
        Envelope? e;
        try{e=JsonSerializer.Deserialize<Envelope>(text,new JsonSerializerOptions{MaxDepth=12});}
        catch(JsonException){throw Bad("invalid profile format.");}
        if(e==null||e.Version!=1||e.Profile==null||e.Sha256==null||e.Sha256.Length!=64)throw Bad("unsupported version or missing checksum.");
        Validate(e.Profile);
        if(e.Sha256!=Hash(e.Profile))throw Bad("profile checksum does not match actual reviewed settings; recreate profile after editing.");
        return e.Profile;
    }
}
