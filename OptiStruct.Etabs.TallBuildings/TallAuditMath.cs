namespace CSiNET8PluginExample1;
internal static class TallAuditMath
{
    internal record MassTerm(string Pattern,double Factor,double SelfWeightMultiplier);
    internal record MassReview(bool Valid,bool PossibleDoubleCount,string Message);
    internal static MassReview ReviewMass(bool elements,bool added,bool loads,IReadOnlyList<MassTerm> terms)
    {
        var (valid, overlap) = SetupReviewMath.InspectMass(elements, added, loads,
            terms?.Select(t => t is null ? default : (t.Pattern, t.Factor, t.SelfWeightMultiplier)));
        if (!valid) return new(false, false,
            "Invalid mass-source flags or pattern terms. Use unique patterns and finite nonnegative factors and self-weight multipliers.");
        return new(true,overlap,overlap?"Possible duplicated self-mass: element mass and a positive mass-source load pattern with positive self-weight. Review CSI definition and adopted basis."
            :"Supplied flags/terms structurally readable; active named source and independent total/story mass are still required.");
    }

    internal record ModRow(string Scope,string Name,string Section,string AutoSelect,string Notes,double[] Values);
    internal record ModReview(string Name,string Scope,string Status,double[]? Effective,bool DoubleReduction,string Note);
    internal static IReadOnlyList<ModReview> Effective(IEnumerable<ModRow> all)
    {
        var rows=all.ToArray();
        var sections=rows.Where(r=>r.Scope is "Frame section" or "Shell section")
            .GroupBy(r=>(r.Scope,r.Name.ToUpperInvariant())).ToDictionary(g=>g.Key,g=>g.ToArray());
        var objs=rows.Where(r=>r.Scope is "Frame object" or "Shell object").ToArray();
        var unique=objs.GroupBy(r=>(r.Scope,r.Name.ToUpperInvariant())).ToDictionary(g=>g.Key,g=>g.Count());
        var result=new List<ModReview>();
        foreach(var o in objs)
        {
            bool frame=o.Scope=="Frame object";int len=frame?8:10;
            bool Val(ModRow r)=>string.IsNullOrWhiteSpace(r.Notes)&&r.Values?.Length==len&&r.Values.All(x=>double.IsFinite(x)&&x>=0);
            if(string.IsNullOrWhiteSpace(o.Name)||string.IsNullOrWhiteSpace(o.Section)||unique[(o.Scope,o.Name.ToUpperInvariant())]!=1||
                (!string.IsNullOrWhiteSpace(o.AutoSelect)&&!o.AutoSelect.Equals("None",StringComparison.OrdinalIgnoreCase))||!Val(o)||
                !sections.TryGetValue((frame?"Frame section":"Shell section",o.Section.ToUpperInvariant()),out var group)||group.Length!=1||!Val(group[0]))
            {result.Add(new(o.Name,o.Scope,"NOT_CHECKED",null,false,"Missing, duplicate, auto-select or invalid section/object assignment; no effective factors accepted."));continue;}
            var s=group[0].Values;var effective=s.Zip(o.Values,(a,b)=>a*b).ToArray();
            if(effective.Any(x=>!double.IsFinite(x)))
            {result.Add(new(o.Name,o.Scope,"NOT_CHECKED",null,false,"Nonfinite effective factor."));continue;}
            bool dbl=Enumerable.Range(0,frame?6:8).Any(i=>s[i]<.999999&&o.Values[i]<.999999);
            result.Add(new(o.Name,o.Scope,dbl?"REVIEW_DOUBLE_REDUCTION":"REVIEW_ONLY",effective,dbl,
                "Section x object numerical factors only; local-axis mapping, target role, source/strength/limit-state applicability and mass/weight invariant review needed."));
        }
        return result;
    }

    internal record RawMode(string Case,string StepType,double Step,double Period,double UX,double UY,double RZ,double SumUX,double SumUY,double SumRZ);
    internal record SignedMode(string Case,string StepType,double Step,double Period,double X,double Y,double RZ,double ModalMass,double ModalStiffness);
    internal record ModalRecord(int Number,double Period,double UX,double UY,double RZ,double SumUX,double SumUY,double SumRZ,
        double SignedX,double SignedY,double SignedRZ,double ModalMass,double ModalStiffness);
    internal static ModalRecord[] ExactModal(string name,IEnumerable<RawMode> ratios,IEnumerable<SignedMode> factors)
    {
        if(string.IsNullOrWhiteSpace(name))throw new InvalidDataException("Exact modal name required.");
        bool Identity(string c)=>string.Equals(name,c,StringComparison.OrdinalIgnoreCase);
        bool Step(string type,double n)=>string.Equals(type,"Mode",StringComparison.OrdinalIgnoreCase)&&double.IsFinite(n)&&n>=1&&n<=int.MaxValue&&n==Math.Truncate(n);
        bool Frac(double x)=>double.IsFinite(x)&&x>=0&&x<=1.000001;
        if(ratios==null||factors==null)throw new InvalidDataException("Missing modal records.");
        var a=ratios.Where(r=>r==null ? throw new InvalidDataException("Missing modal ratio row.") : Identity(r.Case)).OrderBy(r=>r.Step).ToArray();
        var b=factors.Where(r=>r==null ? throw new InvalidDataException("Missing signed modal row.") : Identity(r.Case)).OrderBy(r=>r.Step).ToArray();
        if(a.Length==0||a.Length!=b.Length||a.Length>5000)throw new InvalidDataException("Missing or incomplete typed modal ratio/factor roster.");
        double sx=0,sy=0,sr=0;
        var result=new List<ModalRecord>();
        for(int i=0;i<a.Length;i++)
        {
            var r=a[i];var f=b[i];
            if(!Step(r.StepType,r.Step)||!Step(f.StepType,f.Step)||r.Step!=i+1||f.Step!=i+1||
               !double.IsFinite(r.Period)||r.Period<=0||!double.IsFinite(f.Period)||Math.Abs(r.Period-f.Period)>1e-8*Math.Max(r.Period,f.Period)||
               !new[]{r.UX,r.UY,r.RZ,r.SumUX,r.SumUY,r.SumRZ}.All(Frac)||
               !new[]{f.X,f.Y,f.RZ,f.ModalMass,f.ModalStiffness}.All(double.IsFinite)||f.ModalMass<=0||f.ModalStiffness<=0)
                throw new InvalidDataException("Nonconsecutive/ambiguous mode, inconsistent period or invalid data.");
            sx+=r.UX;sy+=r.UY;sr+=r.RZ;
            if(Math.Abs(sx-r.SumUX)>.001||Math.Abs(sy-r.SumUY)>.001||Math.Abs(sr-r.SumRZ)>.001)
                throw new InvalidDataException("Individual and cumulative modal ratios disagree.");
            result.Add(new(i+1,r.Period,r.UX,r.UY,r.RZ,r.SumUX,r.SumUY,r.SumRZ,f.X,f.Y,f.RZ,f.ModalMass,f.ModalStiffness));
        }
        return result.ToArray();
    }

    internal record SpectrumComponent(string Direction,string Function,double Scale,string CoordinateSystem,double RotationDeg);
    internal static bool ValidSpectrum(IReadOnlyList<SpectrumComponent> rows)
        => rows is {Count:>0}&&rows.All(r=>r.Direction is "U1" or "U2" or "U3" &&
            !string.IsNullOrWhiteSpace(r.Function)&&!string.IsNullOrWhiteSpace(r.CoordinateSystem)&&double.IsFinite(r.Scale)&&r.Scale!=0&&double.IsFinite(r.RotationDeg));
    internal static bool ValidCurve(IReadOnlyList<double> t,IReadOnlyList<double> a)
        => t.Count>=2&&t.Count==a.Count&&t.All(v=>double.IsFinite(v)&&v>=0)&&a.All(v=>double.IsFinite(v)&&v>=0)&&a.Any(v=>v>0)&&
           t.Zip(t.Skip(1),(x,y)=>y>x).All(x=>x);
}
