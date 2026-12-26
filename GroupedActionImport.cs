using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using static CSiNET8PluginExample1.GroupedConfinementReview;
namespace CSiNET8PluginExample1;
internal static class GroupedActionImport
{
    internal sealed record Target(string Member,string Story,string Kind,double Width,double Depth,string GroupSignature);
    internal sealed record Mapping(string Member,string NativeId,string[] PhysicalIds,string Evidence);
    internal sealed record CaseState(string Name,bool LinearStatic,bool Finished,bool Selected);
    internal sealed record Entity(string Member,string NativeId,string Story,string Kind,string[] PhysicalIds,double Width,double Depth,double LengthMm,bool IAtBottom,double[] LocalAxes,string GeometryEvidence);
    internal sealed record Raw(string Member,string NativeId,string Case,string StepType,double Step,string Location,double? StationMm,string Element,double P,double V2,double V3,double T,double M2,double M3);
    internal sealed record Observation(string ModelStamp,string DiskHash,bool Locked,CaseState[] Cases,Entity[] Entities,Raw[] Rows);
    internal sealed record Capture(Key[] Keys,GroupedConfinementReview.Action[] Actions,string Digest,Observation Source);
    internal interface IReadPort{Observation Read(Target[] targets,Mapping[] map,string[] cases);}
    private static InvalidDataException Bad(string s)=>new("Grouped native actions NOT CHECKED: "+s);
    private static bool V(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    private static bool F(double x)=>double.IsFinite(x);
    private static string Hash<T>(T v)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(v)));
    public static Capture ReadVerified(IReadPort port,Target[] targets,Mapping[] map,Key[] keys,bool reviewed)
    {
        if(!reviewed||targets.Length is <1 or >50||targets.Select(t=>t.Member).Distinct(StringComparer.Ordinal).Count()!=targets.Length||
            targets.Any(t=>new[]{t.Member,t.Story,t.GroupSignature}.Any(s=>!V(s))||t.Kind is not("Column" or "WallPier")||
                !F(t.Width)||!F(t.Depth)||t.Width<=0||t.Depth<=0)||
            map.Length!=targets.Length||map.Select(m=>m.Member).Distinct(StringComparer.Ordinal).Count()!=map.Length||
            !map.Select(m=>m.Member).ToHashSet().SetEquals(targets.Select(t=>t.Member))||
            map.Any(m=>!V(m.NativeId)||!V(m.Evidence)||m.PhysicalIds.Length==0||m.PhysicalIds.Any(x=>!V(x))||m.PhysicalIds.Distinct(StringComparer.Ordinal).Count()!=m.PhysicalIds.Length)||
            keys.Length is <1 or >2000||keys.Distinct().Count()!=keys.Length||keys.Any(k=>!V(k.Case)||k.Step!="Single Value/0"||k.Station is not("Bottom" or "Top")))
            throw Bad("reviewed exact physical target and case roster required. Only rectangular independent columns or whole-pier walls, Finished linear static single-value results and physical Bottom/Top stations supported.");
        string[] cases=keys.Select(k=>k.Case).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var first=port.Read(targets,map,cases);var second=port.Read(targets,map,cases);
        if(Hash(first)!=Hash(second))throw Bad("exact model, output cases, member geometry or signed action rows changed during repeated read.");
        if(!first.Locked||!V(first.ModelStamp)||first.DiskHash.Length!=64||!first.DiskHash.All(Uri.IsHexDigit)||first.Cases.Length!=cases.Length||
            !first.Cases.Select(c=>c.Name).ToHashSet().SetEquals(cases)||first.Cases.Any(c=>!c.LinearStatic||!c.Finished||!c.Selected)||
            first.Entities.Length!=targets.Length||first.Entities.Select(e=>e.Member).Distinct().Count()!=targets.Length||
            !first.Entities.Select(e=>e.Member).ToHashSet().SetEquals(targets.Select(t=>t.Member)))
            throw Bad("saved locked model and every exact selected Finished linear-static case/target required; no output selection changes.");
        if(first.Entities.SelectMany(e=>e.PhysicalIds).Distinct(StringComparer.Ordinal).Count()!=first.Entities.Sum(e=>e.PhysicalIds.Length))
            throw Bad("physical source object appears in more than one reviewed group member.");
        foreach(var t in targets)
        {
            var e=first.Entities.Single(x=>x.Member==t.Member);var m=map.Single(x=>x.Member==t.Member);
            if(e.Story!=t.Story||e.NativeId!=m.NativeId||e.Kind!=t.Kind||!e.PhysicalIds.ToHashSet().SetEquals(m.PhysicalIds)||!V(e.GeometryEvidence)||
                e.LocalAxes.Any(x=>!F(x))||e.Kind=="Column"&&(e.LocalAxes.Length!=9||!F(e.LengthMm)||e.LengthMm<=0||Math.Abs(e.Width-t.Width)>.001||Math.Abs(e.Depth-t.Depth)>.001)||
                e.Kind=="WallPier"&&e.LocalAxes.Length!=1)
                throw Bad("actual member identity, story, roster or reviewed section/axis evidence conflicts: "+t.Member);
            if(e.Kind=="Column")
            {
                var a=e.LocalAxes;
                for(int u=0;u<3;u++)for(int v=u;v<3;v++)if(Math.Abs(a[u]*a[v]+a[u+3]*a[v+3]+a[u+6]*a[v+6]-(u==v?1:0))>1e-6)throw Bad("invalid frame axis matrix.");
                double det=a[0]*(a[4]*a[8]-a[5]*a[7])-a[1]*(a[3]*a[8]-a[5]*a[6])+a[2]*(a[3]*a[7]-a[4]*a[6]);
                if(Math.Abs(det-1)>1e-6||Math.Abs(a[6]-(e.IAtBottom?1:-1))>1e-6)throw Bad("frame local 1 axis not aligned with reviewed actual vertical I/J.");
            }
        }
        ValidateGroupAxes(targets,first.Entities);
        if(first.Rows.Length>200000||first.Rows.Any(r=>!targets.Any(t=>t.Member==r.Member)||!V(r.NativeId)||!V(r.Case)||
            !new[]{r.Step,r.P,r.V2,r.V3,r.T,r.M2,r.M3}.All(F)||r.StationMm.HasValue&&!F(r.StationMm.Value)))throw Bad("incomplete or nonfinite typed force rows.");
        var selected=new List<GroupedConfinementReview.Action>();string acquired=DateTimeOffset.UtcNow.ToString("O");string digest=Hash(first);
        foreach(var t in targets)foreach(var k in keys)
        {
            var e=first.Entities.Single(x=>x.Member==t.Member);var mp=map.Single(x=>x.Member==t.Member);
            bool bottom=k.Station=="Bottom",atI=bottom==e.IAtBottom;
            double expectedStation=atI?0:e.LengthMm;
            var found=first.Rows.Where(r=>r.Member==t.Member&&r.NativeId==e.NativeId&&r.Case==k.Case&&
                (e.Kind=="Column"?r.StationMm.HasValue&&Math.Abs(r.StationMm.Value-expectedStation)<=.001:r.Location.Equals(k.Station,StringComparison.OrdinalIgnoreCase)||bottom&&r.Location.Equals("Bot",StringComparison.OrdinalIgnoreCase))).ToArray();
            if(found.Length!=1)throw Bad("missing or ambiguous native result "+t.Member+" / "+k.Case+" / "+k.Station);
            var r=found[0];
            if(r.Step!=0||r.StepType is not("" or "Single Value")||e.Kind=="Column"&&!V(r.Element))
                throw Bad("unsupported result step / element provenance; no peak conversion.");
            string evidence=JsonSerializer.Serialize(new{AcquiredUtc=acquired,Digest=digest,first.ModelStamp,first.DiskHash,mp.Evidence,e.GeometryEvidence,e.PhysicalIds,e.LocalAxes,NativeLocation=e.Kind=="Column"?(atI?"I":"J"):r.Location,r.StationMm,r.Element,r.StepType,r.Step,Convention="Original local signed kN/kNm. Single-value linear static; no capacity inference."});
            selected.Add(new(t.Member,k,r.P,r.V2,r.V3,r.T,r.M2,r.M3,evidence));
        }
        return new(keys.ToArray(),selected.ToArray(),digest,first);
    }
    internal static void ValidateGroupAxes(Target[] targets,Entity[] entities)
    {
        if(targets.Length!=entities.Length||!targets.Select(t=>t.Member).ToHashSet().SetEquals(entities.Select(e=>e.Member)))
            throw Bad("captured member roster changed; import again.");
        foreach(var t in targets)
        {
            var e=entities.Single(x=>x.Member==t.Member);
            if(t.Story!=e.Story||t.Kind!=e.Kind||Math.Abs(t.Width-e.Width)>.001||Math.Abs(t.Depth-e.Depth)>.001)
                throw Bad("captured member identity or reviewed section changed; import again.");
        }
        foreach(var group in targets.GroupBy(t=>t.GroupSignature))
        {
            var axes=group.Select(t=>entities.Single(e=>e.Member==t.Member).LocalAxes).ToArray();
            if(axes.Any(a=>a.Length!=axes[0].Length||a.Zip(axes[0]).Any(v=>Math.Abs(v.First-v.Second)>1e-6)))
                throw Bad("same reviewed group has differing actual local axes; split axis groups, do not mix signed extrema.");
        }
    }
    private static string Clean(string s)=>s.Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
    internal static string KeysTsv(Capture c)=>string.Join(Environment.NewLine,c.Keys.Select(k=>string.Join("\t",k.Case,k.Step,k.Station)));
    internal static string ActionsTsv(Capture c)=>string.Join(Environment.NewLine,c.Actions.Select(a=>string.Join("\t",new[]{a.Member,a.Key.Case,a.Key.Step,a.Key.Station}.Concat(a.Vector.Select(v=>v.ToString("G17",CultureInfo.InvariantCulture))).Append(Clean(a.Basis)))));
}
