namespace CSiNET8PluginExample1;

public enum TallSensitivityKind { PodiumBackstay, FoundationFlexibility }
public sealed record TallEvidenceItem(string Id,string Subject,string Basis,string Requirement);
public sealed record TallBoundObject(string ObjectId,string Role,double ExpectedEffectiveAxialOrSpringFactor,
    double ActualEffectiveAxialOrSpringFactor,double? ExpectedEffectiveFlexuralFactor,double? ActualEffectiveFlexuralFactor);
public sealed record TallBoundObservation(string Location,string CaseId,string Quantity,string Axis,string Unit,double SignedValue);
public sealed record TallBoundVariant(string Label,string ModelSha256,string GeometryHash,string LoadAndCaseHash,string MassSourceHash,string NonTargetStateHash,string AnalysisSetupHash,
    bool CasesFinished,string SolverEvidence,TallBoundObject[] Objects,TallBoundObservation[] Observations);
public sealed record TallBoundStudyInput(TallSensitivityKind Kind,string AdoptedEditionEvidence,string TargetScopeEvidence,
    TallBoundVariant Upper,TallBoundVariant Lower);
public sealed record TallBoundEnvelope(string Location,string CaseId,string Quantity,string Axis,string Unit,
    double UpperValue,double LowerValue,double SignedMin,double SignedMax,string GoverningAbsoluteVariant);
public sealed record TallBoundStudyResult(string Status,string Reason,IReadOnlyList<TallBoundEnvelope> Envelopes);

/// <summary>Offline review of supplied variant manifests, never a code-compliance result or ETABS writer.</summary>
public static class TallBoundStudy
{
    public static readonly IReadOnlyList<TallEvidenceItem> ModelEvidenceChecklist = new[] {
        new TallEvidenceItem("MODEL_MASS_SOURCE","Mass source and seismic weight reconciliation","Adopted earthquake standard and ETABS mass source","Confirm unique source, material self mass, additional load factors, no double counting, units, story masses and seismic weight separately from arbitrary gravity reactions."),
        new TallEvidenceItem("MODEL_MODIFIERS","Effective cracked stiffness / diaphragm idealization","Adopted code and reviewed section/object mapping","Check section × object factors, local axes, openings, shell behavior, end offsets, mass/weight invariance and separate SLS/ULS copies."),
        new TallEvidenceItem("MODEL_SPECTRUM","Spectrum, modal case and analysis provenance","Adopted hazard/site/system data","Verify source function, acceleration units, R/I/damping, modal case identity, exact direction pairing, case completeness and actual rescaled reanalysis."),
        new TallEvidenceItem("MODEL_BOUNDS","Bound sensitivity applicability and variant records","Adopted jurisdiction-specific backstay and foundation clauses","Podium/backstay and foundation flexibility are distinct studies; determine relevance and validate exact target assignments and solved model parity."),
        new TallEvidenceItem("MODEL_LOAD_PATH","Connectivity, diaphragms and lateral load path","Engineer-reviewed modelling plan","Check disconnected joints, mesh continuity, transfer zones, restraint, rigid diaphragm assumptions and wall/frame participation."),
        new TallEvidenceItem("MODEL_STRENGTH_IRREGULARITY","Storey strength and irregularity roster","Adopted code edition","Stiffness ratio alone cannot establish strength regularity. Check capacity, mass, torsion, transfer and vertical discontinuities separately."),
        new TallEvidenceItem("MODEL_WIND_BASIS","Wind serviceability case and demand provenance","Adopted wind code, stiffness and service loads","Verify design return period, SLS effective stiffness and orthogonal cases; acceleration and overall roof/edge displacements require verified data.")
    };
    public static bool IsGenericBoundBasis(string? basis) => basis is not null &&
        (basis.Contains("Upper Bound",StringComparison.OrdinalIgnoreCase) || basis.Contains("Lower Bound",StringComparison.OrdinalIgnoreCase) ||
         basis.Contains("Backstay Upper",StringComparison.OrdinalIgnoreCase) || basis.Contains("Backstay Lower",StringComparison.OrdinalIgnoreCase));

    public static string Plan(TallSensitivityKind kind) => kind==TallSensitivityKind.PodiumBackstay
        ? "Podium/backstay sensitivity: use the adopted standard, identify active diaphragm and perimeter-wall regions at/below the backstay. Separate direct and backstay load paths, include support flexibility. Preserve all other elements' reviewed ULS/SLS sectional stiffness, mass, weight, geometry and loads. Never globally assign upper/lower modifiers to tower beams/columns. Keep separately solved upper/lower copies, verify effective axial/flexural mapping and reconcile signed force paths. Compare matching cases and locations."
        : "Foundation flexibility sensitivity: independently identify foundation-soil supports and reviewed equivalent linear stiffness. Preserve superstructure properties, geometry, mass, loads and case definitions. Review applicable stiffness variations with geotechnical engineer; keep separate solved copies. Compare matching signed reactions, movements, shears and overturning; use the governing response by component without forming a fictitious concurrent force vector. Issued IS 1893 Part 1:2025 soil-flexibility reference permits 0.5k to 1.5k where k is independently field-test estimated and that clause applies. This is a separate foundation study, not a uniform global backstay modifier or a presumed project input.";

    public static TallBoundStudyResult Compare(TallBoundStudyInput? input)
    {
        TallBoundStudyResult Hold(string reason)=>new("NOT_CHECKED",reason,Array.Empty<TallBoundEnvelope>());
        static bool Hash(string? h)=>h is { Length:64 }&&h.All(Uri.IsHexDigit);
        static bool EqualHash(string a,string b)=>StringComparer.OrdinalIgnoreCase.Equals(a,b);
        static bool Positive(double d)=>double.IsFinite(d)&&d>0;
        static bool Close(double a,double b)=>Positive(a)&&Positive(b)&&Math.Abs(a-b)<=1e-8*Math.Max(Math.Abs(a),Math.Abs(b));
        static bool SameNullable(double? a,double? b)=> a is double av&&b is double bv?Close(av,bv):a is null&&b is null;
        if(input is null||!Enum.IsDefined(input.Kind)||string.IsNullOrWhiteSpace(input.AdoptedEditionEvidence)||string.IsNullOrWhiteSpace(input.TargetScopeEvidence))
            return Hold("Select study type, adopted code evidence and reviewed target roster before comparing variant records.");
        var u=input.Upper;var l=input.Lower;
        bool Valid(TallBoundVariant? v) => v is not null && Hash(v.ModelSha256)&&Hash(v.GeometryHash)&&Hash(v.LoadAndCaseHash)&&Hash(v.MassSourceHash)&&Hash(v.NonTargetStateHash)&&Hash(v.AnalysisSetupHash)&&
            v.CasesFinished&&!string.IsNullOrWhiteSpace(v.SolverEvidence)&&v.Objects is {Length:>0}&&v.Observations is {Length:>0};
        if(!Valid(u)||!Valid(l)||u.Label!="Upper"||l.Label!="Lower"||EqualHash(u.ModelSha256,l.ModelSha256))
            return Hold("Distinct Upper and Lower solved model checksums and complete result/target rosters required.");
        if(!EqualHash(u.GeometryHash,l.GeometryHash)||!EqualHash(u.LoadAndCaseHash,l.LoadAndCaseHash)||!EqualHash(u.MassSourceHash,l.MassSourceHash)||
           !EqualHash(u.NonTargetStateHash,l.NonTargetStateHash)||!EqualHash(u.AnalysisSetupHash,l.AnalysisSetupHash))
            return Hold("Geometry, mass source, loads/cases, analysis setup or non-target state differs; compare separately reviewed equivalent models only.");
        bool RoleOk(string role)=>input.Kind==TallSensitivityKind.PodiumBackstay
            ? role is "BackstayDiaphragm" or "BackstayPerimeterWall" : role=="FoundationSpring";
        bool ObjectOk(TallBoundObject? o) => o is not null&&!string.IsNullOrWhiteSpace(o.ObjectId)&&RoleOk(o.Role)&&
            Close(o.ExpectedEffectiveAxialOrSpringFactor,o.ActualEffectiveAxialOrSpringFactor)&&
            (input.Kind==TallSensitivityKind.PodiumBackstay?o.ExpectedEffectiveFlexuralFactor.HasValue&&SameNullable(o.ExpectedEffectiveFlexuralFactor,o.ActualEffectiveFlexuralFactor):
             o.ExpectedEffectiveFlexuralFactor is null&&o.ActualEffectiveFlexuralFactor is null);
        if(!u.Objects.All(ObjectOk)||!l.Objects.All(ObjectOk))return Hold("Unsupported target role, nonfinite factor or mismatch with reviewed effective stiffness.");
        if(u.Objects.Select(x=>x.ObjectId).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=u.Objects.Length||
           l.Objects.Select(x=>x.ObjectId).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=l.Objects.Length)return Hold("Duplicate target IDs.");
        var lo=l.Objects.ToDictionary(x=>x.ObjectId,StringComparer.OrdinalIgnoreCase);
        if(u.Objects.Length!=lo.Count)return Hold("Different assigned target counts in the two variants.");
        foreach(var o in u.Objects) {
            if(!lo.TryGetValue(o.ObjectId,out var low)||o.Role!=low.Role||
                !(o.ExpectedEffectiveAxialOrSpringFactor>low.ExpectedEffectiveAxialOrSpringFactor)||
                (input.Kind==TallSensitivityKind.PodiumBackstay && !(o.ExpectedEffectiveFlexuralFactor>low.ExpectedEffectiveFlexuralFactor)))
                return Hold("Target IDs/roles differ or upper factor is not larger than lower factor.");
        }
        if(u.Observations.Length>100000||l.Observations.Length>100000)return Hold("Observation cap exceeded.");
        static bool ValidObs(TallBoundObservation? o)=>o is not null&&double.IsFinite(o.SignedValue)&&
            new[]{o.Location,o.CaseId,o.Quantity,o.Axis,o.Unit}.All(x=>!string.IsNullOrWhiteSpace(x));
        if(!u.Observations.All(ValidObs)||!l.Observations.All(ValidObs))return Hold("Missing/nonfinite or ambiguous observation identity.");
        static (string,string,string,string,string) Key(TallBoundObservation o)=>(o.Location,o.CaseId,o.Quantity,o.Axis,o.Unit);
        if(u.Observations.Select(Key).Distinct().Count()!=u.Observations.Length||l.Observations.Select(Key).Distinct().Count()!=l.Observations.Length)
            return Hold("Ambiguous duplicate location/case/quantity/axis/unit; identify individual result steps first.");
        var lower=l.Observations.ToDictionary(Key);
        if(u.Observations.Length!=lower.Count)return Hold("Result coverage differs.");
        var values=new List<TallBoundEnvelope>(u.Observations.Length);
        foreach(var o in u.Observations) {
            if(!lower.TryGetValue(Key(o),out var q))return Hold("Cannot compare mismatched locations, load cases, axes, quantities or units.");
            double a=o.SignedValue,b=q.SignedValue;
            values.Add(new(o.Location,o.CaseId,o.Quantity,o.Axis,o.Unit,a,b,Math.Min(a,b),Math.Max(a,b),
                Math.Abs(a)==Math.Abs(b)?"Tie":Math.Abs(a)>Math.Abs(b)?"Upper":"Lower"));
        }
        return new("REVIEW_ONLY","Manifest consistency and component arithmetic only. Native extraction, completeness, unmodified non-target properties, adopted code/target scope, solver evidence and concurrent demands require independent verification. Never combine governing components into a concurrent vector.", values);
    }
}
