using System.Data;
namespace CSiNET8PluginExample1;
internal static class SpectrumIterationPlanning
{
    internal sealed record Term(string Direction,string Function,double Factor,string System,double Angle);
    internal sealed record Observation(string Model,string Units,string SavedHash,string AnalysisWitness,string StaticCase,string StaticLoads,
        string ScaledCase,string UnscaledCase,string Modal,string SetupDigest,string MassName,string MassDigest,double MassTonnes,string AssociationBasis,
        string ReferenceBasis,string ReactionEvidence,string Axis,double TargetPercent,Term Scaled,Term Unscaled,double StaticKn,double ScaledKn,double UnscaledKn);
    internal sealed record Iteration(int Index,Observation Observed,double Multiplier,double ProposedFactor,double TargetKn,double ObservedRatio,string Status);
    private static InvalidDataException Bad(string message)=>new("Scale iteration NOT CHECKED: "+message);
    private static bool Hash(string h)=>h.Length==64&&h.All(Uri.IsHexDigit);
    private static bool Near(double a,double b,double tolerance=1e-8)=>Math.Abs(a-b)<=tolerance*Math.Max(1,Math.Max(Math.Abs(a),Math.Abs(b)));
    private static bool Positive(double x)=>double.IsFinite(x)&&x>0;
    private static bool SameTerm(Term a,Term b)=>a.Direction==b.Direction&&a.Function==b.Function&&a.System==b.System&&Near(a.Angle,b.Angle);
    internal static bool Aligned(Term t,string axis)
    {
        if(t.Direction is not("U1" or "U2")||!string.Equals(t.System,"Global",StringComparison.OrdinalIgnoreCase)||!double.IsFinite(t.Angle))return false;
        double a=(t.Angle+(t.Direction=="U2"?90:0))*Math.PI/180;
        return axis=="FX"?Math.Abs(Math.Sin(a))<1e-8:axis=="FY"&&Math.Abs(Math.Cos(a))<1e-8;
    }
    internal static double Reaction(IEnumerable<DataRow> rows,string selected,string field,double conversion,bool spectrum)
    {
        if(!Positive(conversion)||field is not("FX" or "FY"))throw Bad("invalid axis or units.");
        var data=rows.Where(r=>Convert.ToString(r["OutputCase"])==selected).ToArray();
        if(data.Length==0)throw Bad("missing exact base reaction for "+selected);
        var steps=data.Select(DriftEvidence.Step).ToArray();
        if(!spectrum&&!(steps.Length==1&&steps[0].SingleStatic))throw Bad("static result is not single-value: "+selected);
        if(spectrum)
        {
            bool one=steps.Length==1&&steps[0].SingleStatic;
            bool extrema=steps.Length<=2&&steps.Select(s=>s.Type.ToUpperInvariant()).Distinct().Count()==steps.Length&&steps.All(s=>
                (s.Type.Equals("Max",StringComparison.OrdinalIgnoreCase)||s.Type.Equals("Min",StringComparison.OrdinalIgnoreCase))&&
                (s.Number.Length==0||double.TryParse(s.Number,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var i)&&i==0)&&s.Label.Length==0);
            if(!one&&!extrema)throw Bad("ambiguous spectrum result steps: "+selected);
        }
        var values=data.Select(r=>AnalysisTables.Value(r,field)*conversion).ToArray();
        if(values.Any(x=>!double.IsFinite(x)))throw Bad("nonfinite reaction.");
        return values.Max(Math.Abs);
    }
    public static Iteration Plan(Observation o,Iteration? previous)
    {
        if(new[]{o.Model,o.Units,o.AnalysisWitness,o.StaticCase,o.StaticLoads,o.ScaledCase,o.UnscaledCase,o.Modal,o.MassName,o.AssociationBasis,o.ReferenceBasis,o.ReactionEvidence}.Any(string.IsNullOrWhiteSpace)||
            !Hash(o.SavedHash)||!Hash(o.MassDigest)||!Hash(o.SetupDigest)||new[]{o.StaticCase,o.ScaledCase,o.UnscaledCase,o.Modal}.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=4||
            !Positive(o.MassTonnes)||!Positive(o.TargetPercent)||o.TargetPercent>1000||!Positive(o.StaticKn)||!Positive(o.ScaledKn)||!Positive(o.UnscaledKn)||
            !Positive(o.Scaled.Factor)||!Positive(o.Unscaled.Factor)||string.IsNullOrWhiteSpace(o.Scaled.Function)||!SameTerm(o.Scaled,o.Unscaled)||
            !Aligned(o.Scaled,o.Axis)||!Aligned(o.Unscaled,o.Axis))
            throw Bad("incomplete reviewed mass/source/case basis, incompatible excitations, or invalid results.");
        // A distinct unscaled witness verifies linear proportionality, without treating this as code compliance.
        double expected=o.UnscaledKn*o.Scaled.Factor/o.Unscaled.Factor;
        if(!Positive(expected)||Math.Abs(o.ScaledKn-expected)>Math.Max(.05,expected*.01))throw Bad("scaled and unscaled measured forces are inconsistent with factor ratio; rerun/check independent cases.");
        if(previous!=null)
        {
            var p=previous.Observed;
            if(!string.Equals(o.Model,p.Model,StringComparison.Ordinal)||o.Units!=p.Units||o.SavedHash.Equals(p.SavedHash,StringComparison.OrdinalIgnoreCase)||
                o.AnalysisWitness==p.AnalysisWitness||o.StaticCase!=p.StaticCase||o.StaticLoads!=p.StaticLoads||o.ScaledCase!=p.ScaledCase||o.UnscaledCase!=p.UnscaledCase||
                o.Modal!=p.Modal||o.SetupDigest!=p.SetupDigest||o.MassName!=p.MassName||o.MassDigest!=p.MassDigest||!Near(o.MassTonnes,p.MassTonnes)||o.Axis!=p.Axis||
                !Near(o.TargetPercent,p.TargetPercent)||o.AssociationBasis!=p.AssociationBasis||o.ReferenceBasis!=p.ReferenceBasis||
                !SameTerm(o.Unscaled,p.Unscaled)||!Near(o.Unscaled.Factor,p.Unscaled.Factor)||!SameTerm(o.Scaled,p.Scaled)||
                !Near(o.Scaled.Factor,previous.ProposedFactor)||!Near(o.StaticKn,p.StaticKn,.001)||!Near(o.UnscaledKn,p.UnscaledKn,.001))
                throw Bad("iteration identity changed, previous proposal not read back, or new saved model/run evidence unavailable; start a separate review.");
        }
        double target=o.StaticKn*o.TargetPercent/100,ratio=target/o.ScaledKn;
        double factor=Math.Max(1,ratio);
        if(!Positive(target)||!Positive(factor)||factor>100)throw Bad("invalid or excessive multiplier; review mass and source cases.");
        // Upward rounding avoids falling just below the reviewed target.
        double proposed=Math.Ceiling(o.Scaled.Factor*factor*1e8)/1e8;
        if(!Positive(proposed)||proposed<o.Scaled.Factor)throw Bad("invalid proposed excitation.");
        if(factor==1)proposed=o.Scaled.Factor;
        return new((previous?.Index??0)+1,o,factor,proposed,target,o.ScaledKn/target,
            factor>1?"REVIEW — approve scaled case factor only on saved working copy, then separately approve one solver run; preserve unscaled case":"OBSERVED measured target met; no factor reduction or additional write proposed. Design compliance NOT CHECKED.");
    }
}
