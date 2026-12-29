using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using static CSiNET8PluginExample1.StagedConstructionPlanning;
namespace CSiNET8PluginExample1;
internal static class StagedAssignmentEvidence
{
    internal sealed record NativeOperation(int Code,string ObjectType,string ObjectName,double Age,string LoadType,string LoadName,double Factor);
    internal sealed record NativeStage(int Number,double Duration,bool Output,string OutputName,string Comment,NativeOperation[] Operations);
    internal sealed record Controls(string InitialCase,string MassSource,int Geom,int Hinge,int SaveOption,int MinSteps,int MinTimeSteps,
        int MaxSteps,int MaxFailed,int MaxCS,int MaxNR,double Conv,bool Event,double EventTol,int Lines,double LineTol,double LineFactor,double TargetTol,int TargetIter,double TargetFactor,bool NoStop);
    internal sealed record CaseSnapshot(string Name,bool Timed,Controls Options,NativeStage[] Stages);
    private static InvalidDataException Bad(string s)=>new("Staged setup NOT CHECKED: "+s);
    private static bool Fin(double d)=>double.IsFinite(d);
    private static string Hash(object x)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(x)));
    internal static NativeOperation Canonical(NativeOperation o)
    {
        if(o.Code is not(1 or 2 or 3 or 4)||o.ObjectType!="Group"||string.IsNullOrWhiteSpace(o.ObjectName))throw Bad("Unsupported native operation/object target; only group add/remove/load operations have documented mapping in this bounded route.");
        if(o.Code==1){if(!Fin(o.Age)||o.Age<0)throw Bad("Invalid native adding age.");return o with{LoadType="",LoadName="",Factor=0};}
        if(o.Code==2)return o with{Age=0,LoadType="",LoadName="",Factor=0};
        if(o.LoadType!="Load"||string.IsNullOrWhiteSpace(o.LoadName)||!Fin(o.Factor)||o.Factor==0)throw Bad("Only explicitly scaled native load pattern operations supported; acceleration/zero/unknown held.");
        return o with{Age=0};
    }
    internal static NativeStage[] MapPlan(Plan p)=>p.Stages.Select(s=>new NativeStage(s.Number,s.DurationDays,s.Output,s.Output?s.Label:"",s.Label,
        p.Operations.Where(o=>o.Stage==s.Number&&o.Kind!="Wait").Select(o=>Canonical(o.Kind switch{
            "Add"=>new(1,"Group",o.Group,o.AgeDay??throw Bad("Missing age"),"","",0),
            "Remove"=>new(2,"Group",o.Group,0,"","",0),
            "Load"=>new(4,"Group",o.Group,0,"Load",o.Pattern,o.Factor??throw Bad("Missing factor")),
            _=>throw Bad("Unknown operation")
        })).ToArray())).ToArray();
    public static DataTable PlanMapping(Plan p)
    {
        var t=Table("CSI staged API candidate mapping — NO WRITES");
        foreach(var s in MapPlan(p))
        {
            t.Rows.Add("Plan only",s.Number,s.Duration,s.Output,s.OutputName,s.Comment,null,null,null,null,null,null,null,"SetStageDefinitions_2 candidate fields; current DLL and native material setter/readback not verified.");
            if(s.Operations.Length==0)t.Rows.Add("Plan only",s.Number,null,null,null,null,null,null,null,null,null,null,null,"Positive duration wait; no documented Wait operation code; zero operations must be verified in current native runtime.");
            foreach(var o in s.Operations)t.Rows.Add("Plan only",s.Number,null,null,null,null,o.Code,o.ObjectType,o.ObjectName,o.Age,o.LoadType,o.LoadName,o.Factor,"GetStageData_2 documented relevant fields; SetStageData_2 signature available; no assignment performed.");
        }
        return t;
    }
    internal static DataTable Table(string title)
    {
        var t=new DataTable(title);foreach(string c in new[]{"Case","Stage","Duration days","Output","Output name","Comment","Operation code","Object type","Object name","Age days","Load type","Load name","Factor","Evidence"})t.Columns.Add(c,typeof(object));return t;
    }
    private static object CanonicalSnapshot(CaseSnapshot snap)
    {
        if(string.IsNullOrWhiteSpace(snap.Name)||snap.Stages.Length is <1 or >2000||snap.Stages.Where((s,i)=>s.Number!=i+1||!Fin(s.Duration)||s.Duration<0||s.Operations.Length==0&&s.Duration<=0).Any()||
           !snap.Stages[^1].Output||!new[]{snap.Options.Conv,snap.Options.EventTol,snap.Options.LineTol,snap.Options.LineFactor,snap.Options.TargetTol,snap.Options.TargetFactor}.All(Fin))
            throw Bad("Incomplete native stage / solver option readback.");
        if(!string.IsNullOrWhiteSpace(snap.Options.InitialCase)&&!snap.Options.InitialCase.Equals("None",StringComparison.OrdinalIgnoreCase))throw Bad("Continuation from prior analysis held; initial case may differ in material history.");
        var active=new HashSet<string>(StringComparer.Ordinal);var added=new HashSet<string>(StringComparer.Ordinal);var loaded=new HashSet<string>(StringComparer.Ordinal);var factors=new Dictionary<(string,string),double>();
        foreach(var stage in snap.Stages)
        {
            var newlyAdded=new HashSet<string>(StringComparer.Ordinal);
            foreach(var op in stage.Operations.Select(Canonical))
            {
                if(op.Code==1){if(!added.Add(op.ObjectName)||!active.Add(op.ObjectName))throw Bad("Repeated group activation held.");newlyAdded.Add(op.ObjectName);}
                else if(op.Code==2){if(!active.Remove(op.ObjectName))throw Bad("Removal of nonactive group held.");}
                else
                {
                    if(!active.Contains(op.ObjectName)||op.Code==3&&!newlyAdded.Contains(op.ObjectName))throw Bad("Load on inactive or not-new group held.");
                    var key=(op.ObjectName,op.LoadName);double cum=factors.GetValueOrDefault(key)+op.Factor;
                    if(!Fin(cum)||cum< -1e-10)throw Bad("Unloading not backed by an earlier explicit load.");
                    factors[key]=Math.Max(0,cum);if(op.Factor>0)loaded.Add(op.ObjectName);
                }
            }
        }
        if(active.Count==0||!loaded.SetEquals(added))throw Bad("Final active groups and explicit positive load per added group required.");
        return new{snap.Options,Stages=snap.Stages.Select(s=>new{s.Number,s.Duration,s.Output,s.OutputName,Operations=s.Operations.Select(Canonical)})};
    }
    internal static void MatchElastic(CaseSnapshot actual,NativeStage[] expected,string name,int geom)
    {
        _=CanonicalSnapshot(actual);
        if(actual.Name!=name||actual.Timed||actual.Options.Geom!=geom||actual.Options.SaveOption!=1|| // save at the end of each stage; the minimum-step counts do not apply and ETABS 24 returns 0
            actual.Stages.Length!=expected.Length||!actual.Stages.Zip(expected).All(p=>p.First.Number==p.Second.Number&&p.First.Duration==p.Second.Duration&&
                p.First.Output==p.Second.Output&&p.First.OutputName==p.Second.OutputName&&p.First.Comment==p.Second.Comment&&
                p.First.Operations.Select(Canonical).SequenceEqual(p.Second.Operations.Select(Canonical))))
            throw Bad("Created elastic case readback differs from exact reviewed stage/control plan.");
    }
    internal static string Compare(CaseSnapshot a,CaseSnapshot b)
    {
        if(a.Name.Equals(b.Name,StringComparison.OrdinalIgnoreCase)||a.Timed||!b.Timed)throw Bad("Distinct elastic/timed case names and actual off/on material effect flags required.");
        string first=Hash(CanonicalSnapshot(a)),second=Hash(CanonicalSnapshot(b));
        if(first!=second)throw Bad("Native stage durations, output names/flags, ordered group operations, relevant ages/load factors or initial/mass/solver/result options differ.");
        return first;
    }
}
