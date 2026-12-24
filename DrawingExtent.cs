namespace CSiNET8PluginExample1;
internal static class DrawingExtent
{
    internal static (double Span,double Height) Measure(IEnumerable<(double L,double B,double D)> members,double oblique)
    {
        var a=members.ToArray();
        if(a.Length==0||!double.IsFinite(oblique)||oblique<0||oblique>1||
           a.Any(m=>!double.IsFinite(m.L)||!double.IsFinite(m.B)||!double.IsFinite(m.D)||m.L<=0||m.B<=0||m.D<=0))
            throw new ArgumentException("Incomplete drawing extents.");
        return (a.Sum(m=>m.L)+oblique*a.Max(m=>m.B),a.Max(m=>m.D+oblique*m.B));
    }
}
