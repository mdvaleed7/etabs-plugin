using System.Data;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace CSiNET8PluginExample1;
internal static class StagedConstructionPlanning
{
    internal sealed record Material(string Name,double StrengthMpa,double ModulusMpa,string StrengthBasis,string TimeModel,string Cement,
        double HumidityPercent,double H0Mm,double CreepFactor,double ShrinkFactor,double DryingStartDay,double MinLoadAgeDay,
        bool StrengthGain,string Evidence);
    internal sealed record Member(string Type,string Id,string Material);
    internal sealed record Group(string Name,Member[] Members);
    internal sealed record Stage(int Number,string Label,double DurationDays,bool Output);
    internal sealed record Operation(int Stage,int Sequence,string Kind,string Group,string Pattern,double? Factor,double? CastDay,string Basis);
    internal sealed record Ledger(int Stage,int Sequence,string Kind,string Group,string Pattern,double? Factor,double StartDay,double DurationDays,
        double? CastDay,double? AgeDay,bool Output,int ActiveMembers,double? CumulativeFactor,string Basis);
    internal sealed record Basis(string Model,string Units,string SavedHash,string ElasticCase,string TimedCase,string AdoptedBasis,string CapturedUtc);
    internal sealed record Plan(Basis Basis,Material[] Materials,Group[] Groups,Stage[] Stages,Ledger[] Operations,string OperationDigest);
    private static InvalidDataException Bad(string s)=>new("Staged plan NOT CHECKED: "+s);
    private static bool Fin(double x)=>double.IsFinite(x);
    public static Plan Build(Basis basis,Material[] materials,Group[] groups,Stage[] stages,Operation[] operations,IReadOnlySet<string> existingCases,IReadOnlySet<string> existingPatterns)
    {
        if(new[]{basis.Model,basis.Units,basis.ElasticCase,basis.TimedCase,basis.AdoptedBasis,basis.CapturedUtc}.Any(string.IsNullOrWhiteSpace)||
            basis.SavedHash.Length!=64||!basis.SavedHash.All(Uri.IsHexDigit)||basis.ElasticCase.Equals(basis.TimedCase,StringComparison.OrdinalIgnoreCase)||
            existingCases.Contains(basis.ElasticCase)||existingCases.Contains(basis.TimedCase))throw Bad("saved source, distinct unused case names and reviewed setup basis required.");
        if(materials.Length==0||materials.Select(m=>m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=materials.Length||
            materials.Any(m=>new[]{m.Name,m.StrengthBasis,m.TimeModel,m.Cement,m.Evidence}.Any(string.IsNullOrWhiteSpace)||
                !new[]{m.StrengthMpa,m.ModulusMpa,m.HumidityPercent,m.H0Mm,m.CreepFactor,m.ShrinkFactor,m.DryingStartDay,m.MinLoadAgeDay}.All(Fin)||
                m.StrengthMpa<=0||m.ModulusMpa<=0||m.HumidityPercent<=0||m.HumidityPercent>100||m.H0Mm<=0||m.CreepFactor<0||m.ShrinkFactor<0||
                m.DryingStartDay<0||m.MinLoadAgeDay<0||m.TimeModel!="CEB-FIP 2010"||m.Cement is not("Slow" or "Normal" or "Rapid")))
            throw Bad("complete reviewed concrete strength/modulus, model, cement, humidity, h0, factors and age settings required.");
        if(!materials.Any(m=>m.CreepFactor>0||m.ShrinkFactor>0||m.StrengthGain))throw Bad("time-dependent case must contain explicitly enabled material effect.");
        var byMaterial=materials.ToDictionary(m=>m.Name,StringComparer.Ordinal);
        if(groups.Length==0||groups.Any(g=>string.IsNullOrWhiteSpace(g.Name)||g.Members.Length==0||g.Members.Any(m=>m.Type is not("Frame" or "Area")||string.IsNullOrWhiteSpace(m.Id)||!byMaterial.ContainsKey(m.Material)))||
            groups.Select(g=>g.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=groups.Length||
            groups.SelectMany(g=>g.Members).Select(m=>m.Type+":"+m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=groups.Sum(g=>g.Members.Length))
            throw Bad("exact non-overlapping group membership and complete effective material roster required.");
        if(!groups.SelectMany(g=>g.Members).Select(m=>m.Material).ToHashSet(StringComparer.Ordinal).SetEquals(byMaterial.Keys))
            throw Bad("material roster includes unresolved/unused material definitions.");
        var byGroup=groups.ToDictionary(g=>g.Name,StringComparer.Ordinal);
        if(stages.Length==0||stages.Length>2000||stages.Where((s,i)=>s.Number!=i+1||string.IsNullOrWhiteSpace(s.Label)||!Fin(s.DurationDays)||s.DurationDays<0).Any()||
            stages.Select(s=>s.Label).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=stages.Length||!stages[^1].Output||
            operations.Length==0||operations.Any(o=>o.Stage<1||o.Stage>stages.Length||o.Sequence<1||string.IsNullOrWhiteSpace(o.Basis)))
            throw Bad("ordered unique numbered stages, durations, final output and explicit operation basis required.");
        var active=new Dictionary<string,double>(StringComparer.Ordinal);var ever=new HashSet<string>(StringComparer.Ordinal);
        var loaded=new HashSet<string>(StringComparer.Ordinal);var factors=new Dictionary<(string Group,string Pattern),double>();
        var ledger=new List<Ledger>();double time=0;
        foreach(var s in stages)
        {
            var ops=operations.Where(o=>o.Stage==s.Number).OrderBy(o=>o.Sequence).ToArray();
            if(ops.Length==0||ops.Where((o,i)=>o.Sequence!=i+1).Any()||
                ops.Any(o=>o.Kind=="Wait")&&(ops.Length!=1||s.DurationDays<=0)||
                ops.Where(o=>o.Kind=="Load").Select(o=>(o.Group,o.Pattern)).Distinct().Count()!=ops.Count(o=>o.Kind=="Load"))
                throw Bad("explicit consecutive operations per stage; wait must stand alone with positive duration; duplicate load operation held.");
            foreach(var o in ops)
            {
                double? cast=null,age=null,cumulative=null;
                if(o.Kind=="Wait")
                {
                    if(o.Group!=""||o.Pattern!=""||o.Factor.HasValue||o.CastDay.HasValue)throw Bad("wait cannot carry group, pattern, cast or factor.");
                }
                else
                {
                    if(!byGroup.TryGetValue(o.Group,out var g))throw Bad("unknown exact group "+o.Group);
                    switch(o.Kind)
                    {
                        case "Add":
                            if(o.Pattern!=""||o.Factor.HasValue||!o.CastDay.HasValue||!Fin(o.CastDay.Value)||o.CastDay.Value>time||
                                !ever.Add(o.Group))throw Bad("invalid/duplicate group activation "+o.Group);
                            active.Add(o.Group,o.CastDay.Value);cast=o.CastDay;
                            break;
                        case "Load":
                            if(!active.TryGetValue(o.Group,out double c)||o.CastDay.HasValue||!existingPatterns.Contains(o.Pattern)||!o.Factor.HasValue||!Fin(o.Factor.Value)||o.Factor.Value==0)
                                throw Bad("load requires active exact group, existing pattern and explicit nonzero increment.");
                            cast=c;age=time-c;
                            if(g.Members.Any(m=>age.Value<byMaterial[m.Material].MinLoadAgeDay))throw Bad("load before reviewed age at "+o.Group);
                            var key=(o.Group,o.Pattern);double f=factors.GetValueOrDefault(key)+o.Factor.Value;
                            if(!Fin(f)||f< -1e-10)throw Bad("negative cumulative factor without prior load.");
                            factors[key]=Math.Max(0,f);cumulative=factors[key];if(o.Factor.Value>0)loaded.Add(o.Group);
                            break;
                        case "Remove":
                            if(o.Pattern!=""||o.Factor.HasValue||o.CastDay.HasValue||!active.Remove(o.Group,out double removed))
                                throw Bad("remove requires currently active group and no new load/age.");
                            cast=removed;break;
                        default:throw Bad("unsupported operation "+o.Kind);
                    }
                }
                if(cast.HasValue)age=time-cast.Value;
                int count=active.Keys.Sum(k=>byGroup[k].Members.Length);
                ledger.Add(new(s.Number,o.Sequence,o.Kind,o.Group,o.Pattern,o.Factor,time,s.DurationDays,cast,age,s.Output,count,cumulative,o.Basis));
            }
            time+=s.DurationDays;if(!Fin(time)||time>365000)throw Bad("invalid cumulative duration.");
        }
        if(!ever.SetEquals(byGroup.Keys)||!loaded.SetEquals(byGroup.Keys))throw Bad("each reviewed group needs one activation and an explicit positive load operation; self-weight is never inferred.");
        if(active.Count==0)throw Bad("no active structure at final output.");
        var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{stages,ledger,Groups=groups.OrderBy(g=>g.Name).Select(g=>new{g.Name,Members=g.Members.OrderBy(m=>m.Type).ThenBy(m=>m.Id)})})));
        return new(basis,materials.ToArray(),groups.Select(g=>g with{Members=g.Members.ToArray()}).ToArray(),stages.ToArray(),ledger.ToArray(),hash);
    }
    public static DataTable Register(Plan p)
    {
        var t=new DataTable("Paired staged case authoring — PLAN ONLY");
        foreach(var key in new[]{"Section","Case / Material / Group","Stage","Operation","Start day","Duration days","Cast day","Age day","Pattern","Increment factor","Cumulative factor","Active members","Output","Evidence"})t.Columns.Add(key,typeof(object));
        t.Rows.Add("Source",p.Basis.Model,null,null,null,null,null,null,null,null,null,null,null,$"{p.Basis.Units} | saved hash {p.Basis.SavedHash} | {p.Basis.AdoptedBasis} | captured {p.Basis.CapturedUtc}");
        foreach(var m in p.Materials)t.Rows.Add("Material",m.Name,null,null,null,null,null,m.MinLoadAgeDay,null,null,null,null,null,
            FormattableString.Invariant($"Strength {m.StrengthMpa} MPa ({m.StrengthBasis}); E28 {m.ModulusMpa} MPa; {m.TimeModel}; {m.Cement}; RH {m.HumidityPercent}%; h0 {m.H0Mm} mm; creep ×{m.CreepFactor}; shrink ×{m.ShrinkFactor}; drying starts age {m.DryingStartDay}d; strength gain {m.StrengthGain}; {m.Evidence}"));
        foreach(var g in p.Groups)foreach(var m in g.Members)t.Rows.Add("Group member",g.Name,null,m.Type,null,null,null,null,null,null,null,null,null,$"{m.Id} | effective concrete material {m.Material}");
        foreach(var (name,timed) in new[]{(p.Basis.ElasticCase,false),(p.Basis.TimedCase,true)})
        {
            t.Rows.Add("Case",name,null,"Material time effects",null,null,null,null,null,null,null,null,null,$"{timed}; same operation digest {p.OperationDigest}; manual native setup/assignment/solver NOT CHECKED.");
            double start=0;
            foreach(var stage in p.Stages)
            {
                t.Rows.Add("Stage",name,stage.Number,stage.Label,start,stage.DurationDays,null,null,null,null,null,null,stage.Output,"Stage definition; duration applied once.");
                foreach(var l in p.Operations.Where(v=>v.Stage==stage.Number))
                    t.Rows.Add("Operation",name,l.Stage,$"{l.Sequence}: {l.Kind} {l.Group}",l.StartDay,null,l.CastDay,l.AgeDay,l.Pattern,l.Factor,l.CumulativeFactor,l.ActiveMembers,l.Output,l.Basis);
                start+=stage.DurationDays;
            }
        }
        return t;
    }
    public static string Html(Plan p)
    {
        var table=Register(p);var sb=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Staged construction plan</title><style>body{font:13px Arial;color:#18324a}table{border-collapse:collapse;width:100%}td,th{border:1px solid #ccd6de;padding:4px;overflow-wrap:anywhere}thead{display:table-header-group}tr{break-inside:avoid}@media print{@page{size:A3 landscape}}</style><h1>Staged construction paired-case plan</h1><p><b>PLAN ONLY — not native setup or design approval.</b> Both cases have identical stage operations, except explicitly enabled time-dependent material effects in timed case. No implicit self-weight, restraint, removal load behavior or code compliance certified. Review native ETABS material fields, stage operation types and solver results independently.</p><table><thead><tr>");
        foreach(DataColumn c in table.Columns)sb.Append("<th>").Append(WebUtility.HtmlEncode(c.ColumnName)).Append("</th>");
        sb.Append("</tr></thead><tbody>");
        foreach(DataRow r in table.Rows){sb.Append("<tr>");foreach(DataColumn c in table.Columns)sb.Append("<td>").Append(WebUtility.HtmlEncode(Convert.ToString(r[c],CultureInfo.InvariantCulture))).Append("</td>");sb.Append("</tr>");}
        return sb.Append("</tbody></table></html>").ToString();
    }
}
