namespace CSiNET8PluginExample1;

internal static class SeismicConstructionPlans
{
    internal sealed record Floor(string Story,double Height,double Weight,double Cmx,double Cmy,
        double Crx,double Cry,double WidthX,double WidthY,string Joint);
    internal sealed record Action(string Pattern,string Story,string Joint,double Fx,double Fy,double Mz);

    // IS 1893 (Part 1):2016, 7.6.3(a). Heights are measured from the reviewed seismic base.
    internal static Action[] StaticForces(Floor[] floors,double vx,double vy,string prefix,
        Func<string,(double X,double Y)> joint)
    {
        if(floors.Length==0||floors.Select(f=>f.Story).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=floors.Length||
           floors.Select(f=>f.Joint).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=floors.Length||
           !double.IsFinite(vx)||!double.IsFinite(vy)||vx<=0||vy<=0||
           string.IsNullOrWhiteSpace(prefix)||prefix.Length>25||prefix.Any(c=>!char.IsLetterOrDigit(c)&&c!='_'&&c!='-'))
            throw new InvalidDataException("Use unique floors and joints, positive base shears and a short valid prefix.");
        double denominator=0,previous=0;
        foreach(var f in floors)
        {
            if(string.IsNullOrWhiteSpace(f.Story)||string.IsNullOrWhiteSpace(f.Joint)||
               !new[]{f.Height,f.Weight,f.Cmx,f.Cmy,f.Crx,f.Cry,f.WidthX,f.WidthY}.All(double.IsFinite)||
               f.Height<=previous||f.Weight<=0||f.WidthX<=0||f.WidthY<=0)
                throw new InvalidDataException("Enter finite, ascending floor heights, weights, centres and widths.");
            denominator+=f.Weight*f.Height*f.Height;previous=f.Height;
        }
        if(!double.IsFinite(denominator)||denominator<=0)throw new InvalidDataException("Invalid distribution denominator.");
        var result=new List<Action>();
        foreach(var f in floors)
        {
            var p=joint(f.Joint);
            if(!double.IsFinite(p.X)||!double.IsFinite(p.Y))throw new InvalidDataException("Invalid receiving joint.");
            var ex=SeismicReviewEngine.Eccentricity(f.Cmy-f.Cry,f.WidthY);
            var ey=SeismicReviewEngine.Eccentricity(f.Cmx-f.Crx,f.WidthX);
            double share=f.Weight*f.Height*f.Height/denominator,fx=vx*share,fy=vy*share;
            // Place each resultant at CR + the signed design eccentricity, using a force and a free moment.
            result.Add(new(prefix+"X1",f.Story,f.Joint,fx,0,-(f.Cry+ex.First-p.Y)*fx));
            result.Add(new(prefix+"X2",f.Story,f.Joint,fx,0,-(f.Cry+ex.Second-p.Y)*fx));
            result.Add(new(prefix+"Y1",f.Story,f.Joint,0,fy,(f.Crx+ey.First-p.X)*fy));
            result.Add(new(prefix+"Y2",f.Story,f.Joint,0,fy,(f.Crx+ey.Second-p.X)*fy));
        }
        if(result.Any(a=>!double.IsFinite(a.Fx+a.Fy+a.Mz)))throw new InvalidDataException("Force or moment overflow.");
        return result.ToArray();
    }

    internal sealed record StageLoad(string Group,string Pattern,double Factor);
    internal sealed record Stage(string Group,double Duration,double Age,string[] Patterns,double[] Factors,StageLoad[]? LaterLoads=null);
    internal static void ValidateStages(Stage[] stages)
    {
        if(stages.Length==0||stages.Length>500||stages.Where(s=>s.Group.Length>0).Select(s=>s.Group).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=stages.Count(s=>s.Group.Length>0))
            throw new InvalidDataException("Use one unique group per stage, in construction order.");
        var earlier=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var s in stages)
        {
            if((string.IsNullOrWhiteSpace(s.Group)&&s.Patterns.Length>0)||!double.IsFinite(s.Duration)||s.Duration<=0||s.Duration!=Math.Truncate(s.Duration)||
               !double.IsFinite(s.Age)||s.Age<=0||s.Patterns.Length!=s.Factors.Length||
               s.Patterns.Any(string.IsNullOrWhiteSpace)||s.Patterns.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=s.Patterns.Length||
               s.Factors.Any(x=>!double.IsFinite(x)||x==0))
                throw new InvalidDataException("Check whole-day stage durations, ages and load pattern factors.");
            var later=s.LaterLoads??[];
            if(later.Any(l=>!earlier.Contains(l.Group)||string.IsNullOrWhiteSpace(l.Pattern)||!double.IsFinite(l.Factor)||l.Factor==0)||
                later.Select(l=>(l.Group.ToUpperInvariant(),l.Pattern.ToUpperInvariant())).Distinct().Count()!=later.Length)
                throw new InvalidDataException("Later loads must name an earlier group and a unique pattern with a finite nonzero factor.");
            if(s.Group.Length>0)earlier.Add(s.Group);
        }
    }
}
