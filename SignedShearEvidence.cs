using System.Data;
namespace CSiNET8PluginExample1;
internal static class SignedShearEvidence
{
    internal sealed record Member(string Owner,string Kind,string[] PhysicalIds);
    internal sealed record Row(string Owner,string Kind,string Case,DriftEvidence.StepIdentity Step,double RawV2,double RawV3,double Axis2,double Axis3,int CutDirection);
    internal sealed record Convention(int Frame,int Pier,int Story,string Basis);
    internal sealed record Result(double Frames,double Piers,double Sum,double Story,double Residual,double Limit,double? FrameShare,double? PierShare,string Review);
    internal static double Project(Row row,Convention sign)
    {
        if(!new[]{row.RawV2,row.RawV3,row.Axis2,row.Axis3}.All(double.IsFinite)||row.CutDirection is not(1 or -1)||
            Math.Abs(double.Hypot(row.Axis2,row.Axis3)-1)>1e-5)
            throw new InvalidDataException("Nonfinite data or invalid shear axis mapping: "+row.Owner);
        return (row.RawV2*row.Axis2+row.RawV3*row.Axis3)*row.CutDirection*(row.Kind=="Frame"?sign.Frame:sign.Pier);
    }
    internal static Result Evaluate(string selected,Member[] expected,Row[] rows,double storyRaw,DriftEvidence.StepIdentity storyStep,Convention sign)
    {
        if(string.IsNullOrWhiteSpace(selected)||expected.Length==0||!double.IsFinite(storyRaw)||!storyStep.SingleStatic||
           sign.Frame is not(1 or -1)||sign.Pier is not(1 or -1)||sign.Story is not(1 or -1)||string.IsNullOrWhiteSpace(sign.Basis))
            throw new InvalidDataException("Exact concurrent story/shear rows and independently reviewed sign convention required.");
        var keys=expected.Select(x=>(x.Kind,x.Owner)).ToHashSet();
        if(keys.Count!=expected.Length||expected.Any(m=>string.IsNullOrWhiteSpace(m.Owner)||m.Kind is not("Frame" or "Pier")||m.PhysicalIds.Length==0||m.PhysicalIds.Any(string.IsNullOrWhiteSpace))||
           expected.SelectMany(x=>x.PhysicalIds).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=expected.Sum(x=>x.PhysicalIds.Length)||
           rows.Length!=expected.Length||!rows.Select(x=>(x.Kind,x.Owner)).ToHashSet().SetEquals(keys)||rows.Select(x=>(x.Kind,x.Owner)).Distinct().Count()!=rows.Length||
           rows.Any(x=>x.Case!=selected||x.Step!=storyStep||!x.Step.SingleStatic))
            throw new InvalidDataException("Incomplete, duplicate, overlapping or nonconcurrent exact frame/pier roster.");
        double f=rows.Where(r=>r.Kind=="Frame").Sum(r=>Project(r,sign)),p=rows.Where(r=>r.Kind=="Pier").Sum(r=>Project(r,sign));
        double story=storyRaw*sign.Story,sum=f+p,residual=sum-story,limit=Math.Max(.05,Math.Abs(story)*.005);
        if(!new[]{f,p,story,sum,residual,limit}.All(double.IsFinite))throw new InvalidDataException("Nonfinite signed partition.");
        bool closure=Math.Abs(residual)<=limit&&Math.Abs(story)>limit;
        return new(f,p,sum,story,residual,limit,closure?100*f/story:null,closure?100*p/story:null,
            closure?"OBSERVED signed equilibrium within review tolerance; percentages of native story shear, not code/capacity proof":"NOT CHECKED: signed closure failed or denominator negligible; shares suppressed");
    }
}
