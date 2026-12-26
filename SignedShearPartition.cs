namespace CSiNET8PluginExample1;

internal static class SignedShearPartition
{
    internal sealed record Contribution(string Id,bool Pier,string Case,string Step,double Value);
    internal static (double Frames,double Piers,double Total,double Residual) Sum(
        string selected,string step,double story,IEnumerable<Contribution> contributions)
    {
        var rows=contributions.ToArray();
        if(string.IsNullOrWhiteSpace(selected)||!double.IsFinite(story)||rows.Length==0||
            rows.Any(r=>r.Case!=selected||r.Step!=step||string.IsNullOrWhiteSpace(r.Id)||!double.IsFinite(r.Value))||
            rows.GroupBy(r=>(r.Pier,r.Id.ToUpperInvariant())).Any(g=>g.Count()!=1))
            throw new InvalidDataException("Require unique, finite contributions from the same case and step.");
        double frames=rows.Where(r=>!r.Pier).Sum(r=>r.Value),piers=rows.Where(r=>r.Pier).Sum(r=>r.Value);
        double total=frames+piers,residual=story-total;
        if(!double.IsFinite(total)||!double.IsFinite(residual))throw new InvalidDataException("Shear sum overflow.");
        return(frames,piers,total,residual);
    }

    internal static double BottomFrame(double v2,double v3,double local2,double local3,double local1Z)
    {
        if(!new[]{v2,v3,local2,local3,local1Z}.All(double.IsFinite)||Math.Abs(local1Z)<.99999)
            throw new InvalidDataException("Require a vertical frame with verified local axes.");
        // The bottom face of the upper free body is the negative local-1 face when +1 points up.
        return -Math.Sign(local1Z)*(v2*local2+v3*local3);
    }
}
