using System.Data;
using System.Text.Json;
namespace CSiNET8PluginExample1;

/// <summary>IS16700:2023 base selected reviewed story and foundation stability arithmetic, no adopted-current design approval.</summary>
internal static class IsTallStabilityReview
{
    internal sealed record Story(string Name,double ElevationM);
    internal sealed record DemandCase(string Hazard,string Axis,string Sense,string Case,string Evidence);
    internal sealed record StoryAction(string Upper,string Lower,string Axis,string Sense,string Case,double P,double UpperDispM,double LowerDispM,double ShearKN,double R,string ModelHash,string Evidence);
    internal sealed record BaseAction(string Hazard,string Axis,string Sense,string Case,string InputBasis,double SignedLateralMomentKNm,double SignedLateralShearKN,double StabilizingMomentKNm,double SlidingResistanceKN,string ModelHash,string Evidence);
    internal sealed record Strength(string Story,string Axis,double LateralStiffnessKNm,double LateralStrengthKN,string Evidence);
    internal sealed record Input(string ModelHash,string AdoptedEvidence,string SourceEvidence,Story[] Stories,DemandCase[] Cases,StoryAction[] StoryActions,BaseAction[] BaseActions,
        Strength[]? ReviewedStoryStrength,bool Reviewed);
    internal sealed record Result(DataTable StoryChecks,DataTable BaseChecks,DataTable Governing,DataTable Adjacency,DataTable Basis);
    private static InvalidDataException Bad(string m)=>new("IS16700 base stability NOT CHECKED: "+m);
    private static bool V(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    private static bool P(double x)=>double.IsFinite(x)&&x>0;
    private static bool H(string s)=>s.Length==64&&s.All(Uri.IsHexDigit);
    internal static Result Build(Input input)
    {
        if(!input.Reviewed||!H(input.ModelHash)||!V(input.AdoptedEvidence)||!V(input.SourceEvidence)||input.Stories.Length<2||input.Stories.Length>500||
           input.Stories.Any(x=>!V(x.Name)||!double.IsFinite(x.ElevationM))||input.Stories.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=input.Stories.Length||
           input.Stories.Select(x=>x.ElevationM).Distinct().Count()!=input.Stories.Length)throw Bad("explicit reviewed adopted/source basis and complete unique actual elevations required.");
        var ordered=input.Stories.OrderBy(x=>x.ElevationM).ToArray();var pairs=ordered.Skip(1).Zip(ordered, (u,l)=>(Upper:u,Lower:l)).ToDictionary(x=>x.Upper.Name,StringComparer.Ordinal);
        var cases=input.Cases;
        if(cases.Length<8||cases.Length>200||cases.Any(x=>x.Hazard is not("Wind" or "Earthquake")||x.Axis is not("X" or "Y")||x.Sense is not("+" or "-")||!V(x.Case)||!V(x.Evidence))||
           cases.Select(x=>(x.Hazard,x.Axis,x.Sense,x.Case)).Distinct().Count()!=cases.Length||
           !cases.Select(x=>(x.Hazard,x.Axis,x.Sense)).ToHashSet().SetEquals(new[]{"Wind","Earthquake"}.SelectMany(h=>new[]{"X","Y"}.SelectMany(a=>new[]{"+","-"}.Select(s=>(h,a,s))))))
            throw Bad("complete reviewed exact design wind and earthquake case roster, both axes and signs.");
        var expectedStory=cases.Where(x=>x.Hazard=="Earthquake").SelectMany(x=>pairs.Keys.Select(y=>(y,x.Axis,x.Sense,x.Case))).ToHashSet();
        if(input.StoryActions.Length!=expectedStory.Count||input.StoryActions.Select(x=>(x.Upper,x.Axis,x.Sense,x.Case)).Distinct().Count()!=input.StoryActions.Length||
           !input.StoryActions.Select(x=>(x.Upper,x.Axis,x.Sense,x.Case)).ToHashSet().SetEquals(expectedStory))
            throw Bad("exact one signed same-case action row at every adjacent storey and declared earthquake case.");
        var expectedBase=cases.Select(x=>(x.Hazard,x.Axis,x.Sense,x.Case)).ToHashSet();
        if(input.BaseActions.Length!=expectedBase.Count||input.BaseActions.Select(x=>(x.Hazard,x.Axis,x.Sense,x.Case)).Distinct().Count()!=input.BaseActions.Length||
            !input.BaseActions.Select(x=>(x.Hazard,x.Axis,x.Sense,x.Case)).ToHashSet().SetEquals(expectedBase))throw Bad("every prescribed same-case wind/earthquake base action row required.");
        static DataTable T(string title,string[] columns){var t=new DataTable(title);foreach(string x in columns)t.Columns.Add(x,typeof(object));return t;}
        var story=T("IS16700 base §§7.3.9–10 concurrent design earthquake story stability",["Upper","Lower","Height m","Axis","Sense","Case","Total design vertical P kN","Upper signed disp m","Lower signed disp m","Signed drift m","Signed shear kN","Reviewed R","Theta","Base theta limit","Base inequality","Design earthquake drift ratio","Base drift inequality","Qualification"]);
        var bas=T("IS16700 base §9.2 foundation overturning and sliding",["Hazard","Axis","Sense","Case","Unscaled signed moment kNm","Unscaled signed shear kN","Lateral multiplier","Factored overturning demand kNm","Factored sliding demand kN","Reviewed resisting moment kNm","Reviewed sliding resistance kN","Overturning FOS","Sliding FOS","Base minimum FOS","OT inequality","Sliding inequality","Qualification"]);
        var gov=T("Governing exact same-case source",["Check","Location","Axis","Sense","Case","Value","Reference","Qualification"]);
        var adj=T("IS16700 base §5.3 reviewed adjacent story stiffness and strength",["Lower storey","Upper storey","Axis","Lower stiffness kN/m","Upper stiffness kN/m","Stiffness ratio","Lower strength kN","Upper strength kN","Strength ratio","Base stiffness inequality","Base strength inequality","Qualification"]);
        var basis=new DataTable("IS16700 base exact source and review");basis.Columns.Add("Item");basis.Columns.Add("Evidence");
        basis.Rows.Add("Source",JsonSerializer.Serialize(new{input.ModelHash,input.AdoptedEvidence,input.SourceEvidence,input.Stories,input.Cases}));
        double Sign(string sense)=>sense=="+"?1:-1;
        foreach(var r in input.StoryActions)
        {
            var pair=pairs[r.Upper];double h=pair.Upper.ElevationM-pair.Lower.ElevationM,drift=r.UpperDispM-r.LowerDispM,sign=Sign(r.Sense);
            if(r.Lower!=pair.Lower.Name||r.ModelHash!=input.ModelHash||!V(r.Evidence)||!P(r.P)||!P(r.R)||
                !double.IsFinite(r.UpperDispM)||!double.IsFinite(r.LowerDispM)||!double.IsFinite(drift)||!P(Math.Abs(r.ShearKN))||
                Math.Sign(r.ShearKN)!=sign||drift!=0&&Math.Sign(drift)!=sign)
                throw Bad("same signed physical earthquake action, adjacent elevations, reviewed R and concurrent design P/drift/shear required.");
            double theta=r.P*Math.Abs(drift)/(Math.Abs(r.ShearKN)*h*r.R);
            if(!double.IsFinite(theta)||theta<0)throw Bad("nonfinite stability coefficient.");
            story.Rows.Add(r.Upper,r.Lower,h,r.Axis,r.Sense,r.Case,r.P,r.UpperDispM,r.LowerDispM,drift,r.ShearKN,r.R,theta,.2,theta<=.2?"Within base coefficient limit":"Exceeds base coefficient limit",Math.Abs(drift)/h,Math.Abs(drift)/h<=.004?"Within base design drift limit":"Exceeds base design drift limit",
                "NOT CHECKED for complete code; second-order effects required irrespective of theta. Reviewed same-case design input only.");
            basis.Rows.Add("Story "+r.Upper+" "+r.Axis+r.Sense+" "+r.Case,JsonSerializer.Serialize(r));
        }
        foreach(var r in input.BaseActions)
        {
            if(r.ModelHash!=input.ModelHash||!V(r.Evidence)||r.InputBasis!=(r.Hazard=="Wind"?"UnfactoredWind":"UnscaledDesignEarthquake")||
                !P(Math.Abs(r.SignedLateralMomentKNm))||!P(Math.Abs(r.SignedLateralShearKN))||!P(r.StabilizingMomentKNm)||!P(r.SlidingResistanceKN)||
                Math.Sign(r.SignedLateralMomentKNm)!=Sign(r.Sense)||Math.Sign(r.SignedLateralShearKN)!=Sign(r.Sense))
                throw Bad("exact signed unscaled lateral source, reviewed prescribed load-state resistance and same direction required; no already-amplified demand.");
            double sf=r.Hazard=="Wind"?1:2.5,md=sf*Math.Abs(r.SignedLateralMomentKNm),vd=sf*Math.Abs(r.SignedLateralShearKN),
                mf=r.StabilizingMomentKNm/md,vf=r.SlidingResistanceKN/vd;
            if(!P(md)||!P(vd)||!P(mf)||!P(vf))throw Bad("nonfinite base stability demand or FOS.");
            bas.Rows.Add(r.Hazard,r.Axis,r.Sense,r.Case,r.SignedLateralMomentKNm,r.SignedLateralShearKN,sf,md,vd,r.StabilizingMomentKNm,r.SlidingResistanceKN,mf,vf,1.5,
                mf>=1.5?"Within base FOS":"Below base FOS",vf>=1.5?"Within base FOS":"Below base FOS",
                "NOT CHECKED for complete code; prescribed resisting state, foundation lever arm, resistance and soil review independently supplied.");
            basis.Rows.Add("Base "+r.Hazard+" "+r.Axis+r.Sense+" "+r.Case,JsonSerializer.Serialize(r));
        }
        foreach(var g in story.AsEnumerable().GroupBy(r=>(Upper:r["Upper"],Axis:r["Axis"],Sense:r["Sense"])))
        {
            double max=g.Max(r=>(double)r["Theta"]);foreach(var r in g.Where(r=>Math.Abs((double)r["Theta"]-max)<=1e-12))gov.Rows.Add("Story coefficient",g.Key.Upper,g.Key.Axis,g.Key.Sense,r["Case"],r["Theta"],.2,"Exact source row; second order required");
        }
        foreach(var g in bas.AsEnumerable().GroupBy(r=>(Hazard:r["Hazard"],Axis:r["Axis"],Sense:r["Sense"])))
        foreach(string h in new[]{"Overturning FOS","Sliding FOS"})
        {
            double min=g.Min(r=>(double)r[h]);foreach(var r in g.Where(r=>Math.Abs((double)r[h]-min)<=1e-12))gov.Rows.Add(h,g.Key.Hazard,g.Key.Axis,g.Key.Sense,r["Case"],r[h],1.5,"Each governing physical source preserved; no concurrent extrema mixing");
        }
        if(input.ReviewedStoryStrength is {Length:>0} strength)
        {
            var expected=pairs.Keys.SelectMany(z=>new[]{(z,"X"),(z,"Y")}).ToHashSet();
            if(strength.Length!=expected.Count||strength.Select(x=>(x.Story,x.Axis)).Distinct().Count()!=strength.Length||!strength.Select(x=>(x.Story,x.Axis)).ToHashSet().SetEquals(expected)||
                strength.Any(x=>!P(x.LateralStiffnessKNm)||!P(x.LateralStrengthKN)||!V(x.Evidence)))throw Bad("optional complete reviewed story stiffness and strength on compatible independent basis; no inference from demand.");
            for(int k=1;k<ordered.Length-1;k++)foreach(string axis in new[]{"X","Y"})
            {
                var lo=strength.Single(x=>x.Story==ordered[k].Name&&x.Axis==axis);var hi=strength.Single(x=>x.Story==ordered[k+1].Name&&x.Axis==axis);
                double kr=lo.LateralStiffnessKNm/hi.LateralStiffnessKNm,sr=lo.LateralStrengthKN/hi.LateralStrengthKN;
                if(!P(kr)||!P(sr))throw Bad("nonfinite adjacent ratios.");
                adj.Rows.Add(lo.Story,hi.Story,axis,lo.LateralStiffnessKNm,hi.LateralStiffnessKNm,kr,lo.LateralStrengthKN,hi.LateralStrengthKN,sr,
                    kr>=.7?"Within base stiffness ratio":"Below base stiffness ratio",sr>=.9?"Within base strength ratio":"Below base strength ratio","NOT CHECKED for full code; independent comparable stiffness/capacity input.");
            }
            basis.Rows.Add("Reviewed directional stiffness/strength roster",JsonSerializer.Serialize(strength));
        }
        else basis.Rows.Add("Storey stiffness / strength","NOT CHECKED — no complete reviewed comparable stiffness and strength roster; demand is not strength.");
        basis.Rows.Add("Limits","IS 16700:2023 base §7.3.10, §9.2 and optional §5.3; 2025 Amendment 1 unavailable. Story drift from signed upper/lower same-case reviewed source, total design vertical load and response reduction R independently reviewed; no modal/envelope pseudo-concurrency. Wind R not inferred. For foundation, design earthquake source scaled once by 2.5, unfactored wind by 1; gravity/permanent loads and resisting moment/soil capacity independently determined in prescribed state. Second-order analysis, actual solver, soil capacity/uplift, service wind drift and all other design requirements NOT CHECKED.");
        return new(story,bas,gov,adj,basis);
    }
}
