using System.Data;
using System.Text.Json;
namespace CSiNET8PluginExample1;

/// <summary>IS16700:2023 base Table 6 target scope, not a model writer or solved comparison.</summary>
internal static class IsBackstayBoundPlan
{
    internal sealed record Story(string Name,double ElevationM);
    internal sealed record Member(string Id,string Category,string Role,string LowerStory,string UpperStory,string ElementType,double[] Section,double[] Object,
        string[] AreaDofs,string[] InertiaDofs,string Evidence);
    internal sealed record Input(string ModelHash,string PodiumTop,string BackstayTop,string SourceEvidence,string AdoptedEvidence,string MechanismEvidence,
        Story[] Stories,Member[] Members,bool Reviewed);
    internal sealed record MemberPlan(Member Source,double[] Baseline,double[] Upper,double[] Lower,bool Target);
    internal sealed record Result(Input Input,MemberPlan[] Members,DataTable Register,DataTable Basis);
    private static InvalidDataException Bad(string m)=>new("IS backstay plan NOT CHECKED: "+m);
    private static bool V(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    private static bool H(string s)=>s.Length==64&&s.All(Uri.IsHexDigit);
    internal static Result Build(Input input)
    {
        if(!input.Reviewed||!H(input.ModelHash)||!new[]{input.SourceEvidence,input.AdoptedEvidence,input.MechanismEvidence,input.PodiumTop,input.BackstayTop}.All(V)||
            input.Stories.Length<2||input.Stories.Length>500||input.Stories.Select(s=>s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=input.Stories.Length||
            input.Stories.Any(s=>!V(s.Name)||!double.IsFinite(s.ElevationM))||input.Stories.Select(s=>s.ElevationM).Distinct().Count()!=input.Stories.Length)
            throw Bad("review exact full source story roster, issued adoption and direct/backstay mechanism before planning.");
        var stories=input.Stories.ToDictionary(x=>x.Name,x=>x.ElevationM,StringComparer.Ordinal);
        if(!stories.TryGetValue(input.PodiumTop,out double podium)||!stories.TryGetValue(input.BackstayTop,out double backstay)||backstay>podium)
            throw Bad("exact backstay top must be at/below the reviewed podium top.");
        if(input.Members.Length is <2 or >50000||input.Members.Select(x=>x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=input.Members.Length)throw Bad("complete reviewed unique physical object roster required.");
        var table=new DataTable("IS16700 base Table 6 reviewed region-specific paired effective design plan");
        foreach(string h in new[]{"ID","Category","Role","Lower story","Upper story","Upper elevation m","Scope","Effective baseline","Upper variant effective target","Lower variant effective target","Area DOFs","Inertia DOFs","Evidence","Qualification"})table.Columns.Add(h,typeof(object));
        var basis=new DataTable("IS16700 base paired backstay planning basis");basis.Columns.Add("Item");basis.Columns.Add("Evidence");
        basis.Rows.Add("Scope","IS16700:2023 base §8.1.3.2.1 Table 6 collapse-prevention backstay sensitivity, podium and below active backstay level. No generic tower reset or soil multiplier.");
        basis.Rows.Add("Source",JsonSerializer.Serialize(new{input.ModelHash,input.PodiumTop,input.BackstayTop,input.SourceEvidence,input.AdoptedEvidence,input.MechanismEvidence,input.Stories}));
        var plans=new List<MemberPlan>();
        foreach(var m in input.Members)
        {
            if(!V(m.Id)||!V(m.Evidence)||!V(m.ElementType)||m.Role is not("BackstayDiaphragm" or "BackstayPerimeterWall" or "TowerDirect" or "PodiumOther" or "Other")||
                !stories.TryGetValue(m.LowerStory,out double lo)||!stories.TryGetValue(m.UpperStory,out double hi)||lo>hi)throw Bad("exact role, physical start/end stories and evidence required: "+m.Id);
            string[] labels=IsStiffnessReview.Labels(m.Category);
            int n=labels.Length+2;
            if(m.Section.Length!=n||m.Object.Length!=n||m.Section.Any(x=>!double.IsFinite(x)||x<0)||m.Object.Any(x=>!double.IsFinite(x)||x<0))throw Bad("complete native section/object factors: "+m.Id);
            var baseline=SetupReviewMath.EffectiveProduct(m.Section,m.Object);
            if(baseline.Any(x=>!double.IsFinite(x)))throw Bad("nonfinite effective factor.");
            bool target=m.Role is "BackstayDiaphragm" or "BackstayPerimeterWall";
            if(m.Role=="PodiumOther"&&hi>podium)throw Bad("podium role exceeds reviewed podium top: "+m.Id);
            if(target)
            {
                if(m.ElementType is not("ShellThin" or "ShellThick")||hi>backstay||SetupReviewMath.HasDoubleReduction(m.Section,m.Object,n==8)||
                    (m.Role=="BackstayDiaphragm"&&(m.Category!="Slab"||lo!=hi))||
                    (m.Role=="BackstayPerimeterWall"&&(m.Category!="Wall"||lo>=hi)))
                    throw Bad("target extends above reviewed active backstay, wrong element category/elevation span or double cracking: "+m.Id);
                if(m.AreaDofs.Length==0||m.InertiaDofs.Length==0||m.AreaDofs.Distinct().Count()!=m.AreaDofs.Length||m.InertiaDofs.Distinct().Count()!=m.InertiaDofs.Length||
                    m.AreaDofs.Any(x=>x is not("F11" or "F22"))||m.InertiaDofs.Any(x=>x is not("F11" or "F22" or "M11" or "M22"))||
                    m.Role=="BackstayDiaphragm"&&m.InertiaDofs.Any(x=>x is not("M11" or "M22"))||
                    m.AreaDofs.Concat(m.InertiaDofs).Any(x=>!labels.Contains(x)))
                    throw Bad("review explicit physical shell normal area and inertia slots; no shear/twist/mass, generic frames or unsupported mapping: "+m.Id);
            }
            else if(m.AreaDofs.Length!=0||m.InertiaDofs.Length!=0)throw Bad("non-target role must preserve all factors: "+m.Id);
            var upper=baseline.ToArray();var lower=baseline.ToArray();
            foreach(string dof in m.AreaDofs.Concat(m.InertiaDofs).Distinct())
            {
                int k=Array.IndexOf(labels,dof);upper[k]=.5;lower[k]=.15;
            }
            plans.Add(new(m,baseline,upper,lower,target));
            static string F(double[] a)=>string.Join(" / ",a.Select(x=>x.ToString("G17",System.Globalization.CultureInfo.InvariantCulture)));
            table.Rows.Add(m.Id,m.Category,m.Role,m.LowerStory,m.UpperStory,hi,target?"Active diaphragm/perimeter wall at/below backstay":"Preserved non-target",F(baseline),F(upper),F(lower),string.Join("/",m.AreaDofs),string.Join("/",m.InertiaDofs),m.Evidence,"NOT CHECKED — base target plan only; current amendment/model mapping/solved evidence pending.");
        }
        if(!plans.Any(x=>x.Source.Role=="BackstayDiaphragm"&&x.Source.UpperStory==input.BackstayTop)||!plans.Any(x=>x.Source.Role=="BackstayPerimeterWall"))
            throw Bad("reviewed active top-level diaphragm plus perimeter-wall load path required.");
        basis.Rows.Add("Exact reviewed membership and factors",JsonSerializer.Serialize(plans));
        basis.Rows.Add("Limits","Separate copies: preserve all non-target baseline reviewed stiffness, shear/torsion/twist/transverse shear, mass and weight. Review all active load paths, openings, collectors, soil/foundation support reactions and flexibility separately. The user-entered story/object roster and local shell mapping must be independently verified, not claimed from native extraction; 2025 Amendment 1 unavailable. No automatic assignment, no solver pass, no global Table 6 blanket.");
        return new(input,plans.ToArray(),table,basis);
    }
}
