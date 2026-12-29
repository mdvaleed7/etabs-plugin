using System.Data;
using System.Globalization;
using System.Net;
using System.Text;

namespace CSiNET8PluginExample1;

public sealed record TallCheckItem(
    string CheckId,
    string Category,
    string Subject,
    TallCodeJurisdiction Jurisdiction,
    string GoverningClause,
    double Demand,
    double LimitOrCapacity,
    string Unit,
    double UtilizationRatio,
    bool Passed,
    string Status,
    string Notes = "");

public sealed record TallStoryData(
    string StoryName,
    double ElevationM,
    double HeightM,
    double SeismicElasticDriftX,
    double SeismicElasticDriftY,
    double WindElasticDriftX,
    double WindElasticDriftY,
    double EdgeDispMaxX_M,
    double EdgeDispMinX_M,
    double EdgeDispMaxY_M,
    double EdgeDispMinY_M,
    double StoryShearSeismicX_KN,
    double StoryShearSeismicY_KN,
    double CumulativeGravityP_KN, string? ReviewedConcurrentStateEvidence = null, string? ReviewedRelativeEdgeDriftEvidence = null);

public sealed record TallGlobalInput(
    string BuildingTitle,
    double TotalHeightM,
    double PlanDimX_M,
    double PlanDimY_M,
    double FloorAreaM2,
    double WallAreaX_M2,
    double WallAreaY_M2,
    // Modal
    double FundamentalTx_Sec,
    double FundamentalTy_Sec,
    double? FundamentalTorsion_Sec,
    bool FirstTwoModesContainTorsion,
    double TotalModalMassUX,
    double TotalModalMassUY,
    double FirstThreeModesUX,
    double FirstThreeModesUY,
    // Base Shears & Overturning & Gravity
    double SeismicWeightW_KN,
    double StaticBaseShearX_KN,
    double DynamicBaseShearX_KN,
    double StaticBaseShearY_KN,
    double DynamicBaseShearY_KN,
    double WindBaseShearX_KN,
    double WindBaseShearY_KN,
    double WindRoofDispX_M,
    double WindRoofDispY_M,
    double OverturningMomentSeismic_KNm,
    double OverturningMomentWind_KNm,
    double StabilizingMomentGravity_KNm,
    // Optional Zone for IS 1893 Table 7 min VB/W
    string IndianZone = "III",
    TallStructuralSystem StructuralSystem = TallStructuralSystem.RcStructuralWallOrDual, double? ReviewedIndianResponseReductionR = null, string? ReviewedPrincipalAxesEvidence = null);

public sealed record TallMemberChecksInput(
    // Concrete & Steel
    double FckOrFc_MPa,
    double Fy_MPa,
    double FyTie_MPa,
    // Controlling Beam
    string BeamId, double BeamWidthMm, double BeamDepthMm, double BeamEffDepthMm,
    double BeamMuKNm, double BeamVuKN, double BeamAsProvMm2, double BeamAsvOverSv_Mm2PerMm,
    // Controlling Column
    string ColId, double ColBMm, double ColHMm, double ColClearCoverMm,
    double ColPuKN, double ColMuxKNm, double ColMuyKNm,
    double ColAsProvMm2, double ColTieAshOverS_Mm2PerMm, double ColTiePitchMm, int ColMainBarDiaMm,
    // Strong-Column / Weak-Beam Joint
    double JointSumBeamMomentCapKNm,
    // Controlling Shear Wall
    string WallId, double WallLwMm, double WallTwMm, double WallHwMm,
    double WallPuKN, double WallVuKN, double WallMuKNm,
    double WallRhoV, double WallRhoH,
    // Column Differential Axial Shortening
    double ShorteningStack1Mm, double ShorteningStack2Mm, double ShorteningBaySpanM);

public sealed record TallBuildingAuditReport(
    TallCodeProfile Profile,
    string BuildingTitle,
    DateTimeOffset GeneratedAtUtc,
    IReadOnlyList<TallCheckItem> Checks,
    double BaseShearScaleX,
    double BaseShearScaleY,
    bool AllPassed)
{
    public int PassedCount => Checks.Count(c => c.Passed);
    public int FailedCount => Checks.Count(c => !c.Passed);
}

/// <summary>
/// Clean-room, COM-independent Tall Concrete Building Design Verification Engine.
/// Evaluates global stability, slenderness, modal/period limits, seismic &amp; wind drifts,
/// torsional &amp; soft-storey regularity, P-Delta, base-shear scaling, overturning FOS,
/// wall plan density, SCWB joint capacity, RC beam/column/wall strength &amp; confinement,
/// and differential axial shortening under strictly isolated IS 16700:2023, ACI 318-19/ASCE 7-22,
/// or Eurocode 2/8 profiles.
/// </summary>
public static class TallBuildingAutomationEngine
{
    public static double Is16700MinimumBaseShear(string zone,double heightM)
    {
        if(!double.IsFinite(heightM)||heightM<=50||heightM>250)return double.NaN;
        var pair=zone?.Trim().ToUpperInvariant() switch {
            "II"=>(.007,.005),"III"=>(.011,.0075),"IV"=>(.016,.0125),"V"=>(.024,.0175),_=>(double.NaN,double.NaN)};
        double t=Math.Clamp((heightM-120)/80,0,1);return pair.Item1+(pair.Item2-pair.Item1)*t;
    }
    public static TallBuildingAuditReport Evaluate(
        TallCodeProfile profile,
        TallGlobalInput global,
        IReadOnlyList<TallStoryData> stories,
        TallMemberChecksInput? members = null)
    {
        TallCodeProfile.EnsureSingleJurisdiction(profile);
        var checks = new List<TallCheckItem>();
        var j = profile.Jurisdiction;
        bool indianTall=j==TallCodeJurisdiction.Indian_IS16700;
        bool legacyIndian = indianTall && profile.IndianEditionBasis==IndianTallEditionBasis.Legacy2016Reference;
        bool currentIndianPending = indianTall && !legacyIndian;
        bool principalAxesReviewed = !string.IsNullOrWhiteSpace(global.ReviewedPrincipalAxesEvidence);
        bool tallScope=double.IsFinite(global.TotalHeightM)&&global.TotalHeightM>50&&global.TotalHeightM<=250;
        checks.Add(new("DESIGN_QUALIFICATION","Qualification","Project code, amendments, mass source, stiffness, analysis and completeness",j,"Independent review required",double.NaN,double.NaN,"",double.NaN,false,"NOT_CHECKED","Numerical screening only; code jurisdiction/edition and project applicability must be independently reviewed. No overall compliance."));

        if(indianTall) checks.Add(new("CODE_EDITION","Qualification","Adopted IS 16700 and seismic editions/amendments",j,"Official BIS publication and Gazette status",double.NaN,double.NaN,"",double.NaN,false,"NOT_CHECKED",legacyIndian?"Legacy 2016 reference selected; project applicability and amendments require engineer review.":"IS 16700 Amendment 1 (2025) and full adopted project requirements pending. Issued IS 1893 Parts 1 & 5:2025 limited modal/drift clauses reviewed separately; no current-code PASS from legacy arithmetic."));
        foreach(var item in TallBoundStudy.ModelEvidenceChecklist)
            checks.Add(new(item.Id,"Qualification",item.Subject,j,item.Basis,double.NaN,double.NaN,"",double.NaN,false,"NOT_CHECKED",item.Requirement));

        static bool Positive(double v) => double.IsFinite(v) && v > 0;
        static bool Nonnegative(double v) => double.IsFinite(v) && v >= 0;
        static bool Fraction(double v) => Nonnegative(v) && v <= 1;
        void Upper(string id,string category,string subject,string clause,double demand,double limit,string unit,bool verified,string notes="",string failure="FAIL")
        {
            bool valid=verified&&double.IsFinite(demand)&&Positive(limit);
            bool ok=valid&&demand<=limit+1e-9;
            checks.Add(new(id,category,subject,j,clause,valid?demand:double.NaN,limit,unit,
                valid?demand/limit:double.NaN,ok,!valid?"NOT_CHECKED":ok?"PASS":failure,notes));
        }
        void Modal(string id,string subject,double material,double threshold,bool valid,string notes="")
        {
            valid &= Fraction(material)&&Fraction(threshold);
            bool ok=valid&&material>=threshold-1e-9;
            checks.Add(new(id,"Modal Participation",subject,j,profile.ModalClause,valid?100*material:double.NaN,
                100*threshold,"%",valid?threshold/Math.Max(material,1e-9):double.NaN,
                ok,!valid?"NOT_CHECKED":ok?"PASS":"FAIL",notes));
        }
        bool plan=Positive(global.PlanDimX_M)&&Positive(global.PlanDimY_M);
        double bMin=plan?Math.Min(global.PlanDimX_M,global.PlanDimY_M):double.NaN;
        double bMax=plan?Math.Max(global.PlanDimX_M,global.PlanDimY_M):double.NaN;
        Upper("GEOM_SLENDERNESS","Geometry & Slenderness","Height / Min Width (H/B)",profile.GeometryClause,
            global.TotalHeightM/bMin,profile.MaxSlendernessHOverB,"H/B",plan&&Positive(global.TotalHeightM)&&(!indianTall||tallScope));
        Upper("GEOM_PLAN_ASPECT","Geometry & Slenderness","Plan Aspect Ratio (L/B)",profile.GeometryClause,
            bMax/bMin,profile.MaxPlanAspectRatio,"L/B",plan,failure:"REVIEW_IRREGULAR");

        Modal("MODAL_UX","Total Mass UX",global.TotalModalMassUX,profile.MinTotalModalMassRatio,Fraction(global.TotalModalMassUX));
        Modal("MODAL_UY","Total Mass UY",global.TotalModalMassUY,profile.MinTotalModalMassRatio,Fraction(global.TotalModalMassUY));
        if(profile.MinFirstThreeModesRatio is double req3)
        {
            var x=global.FirstThreeModesUX; var y=global.FirstThreeModesUY;
            bool data=Fraction(x)&&Fraction(y)&&Fraction(global.TotalModalMassUX)&&Fraction(global.TotalModalMassUY)&&x<=global.TotalModalMassUX+1e-9&&y<=global.TotalModalMassUY+1e-9;
            double v=data?Math.Min(x,y):double.NaN;
            bool ok=data&&v>=req3-1e-9;
            string status=!data?"NOT_CHECKED":!principalAxesReviewed?"REVIEW_PRINCIPAL_AXES":currentIndianPending?"REVIEW_EDITION":ok?"PASS":"FAIL";
            checks.Add(new("MODAL_FIRST3","Modal Participation","First 3 overall modes, min directional participation",j,profile.ModalClause,v*100,req3*100,"%",data?req3/Math.Max(v,1e-9):double.NaN,ok&&principalAxesReviewed&&!currentIndianPending,status,$"Global UX={x:P1}; UY={y:P1}; review axes; 65% is a legacy/user reference, not a verified 2025 requirement."));
        }

        bool periods=Positive(global.FundamentalTx_Sec)&&Positive(global.FundamentalTy_Sec);
        double tMax=periods?Math.Max(global.FundamentalTx_Sec,global.FundamentalTy_Sec):double.NaN;
        if(profile.MaxFundamentalPeriodSec is double limT)
            Upper("PERIOD_MAX_CAP","Fundamental Period","Max Fundamental Period T1",profile.ModalClause,tMax,limT,"s",periods);
        if(j==TallCodeJurisdiction.Indian_IS16700&&tallScope)
        {
            double lim=global.StructuralSystem==TallStructuralSystem.RcMomentFrame
                ? .0644*Math.Pow(global.TotalHeightM,.90) : .0672*Math.Pow(global.TotalHeightM,.75);
            Upper("PERIOD_IS16700_CAP","Fundamental Period","IS 16700 Tall Upper Period",
                "IS 16700:2023 Cl. 6.3.4",tMax,lim,"s",periods,failure:"REVIEW_CAP");
        }

        if (profile.MinPeriodSeparationRatio.HasValue)
        {
            double sep = Math.Abs(global.FundamentalTx_Sec - global.FundamentalTy_Sec) / Math.Max(global.FundamentalTx_Sec, global.FundamentalTy_Sec);
            double minSep = profile.MinPeriodSeparationRatio.Value;
            checks.Add(new("PERIOD_SEPARATION", "Fundamental Period", "Orthogonal Separation |Tx-Ty|/Tmax", j, profile.ModalClause,
                sep * 100.0, minSep * 100.0, "%", minSep / Math.Max(sep, 1e-9),
                periods&&principalAxesReviewed&&!currentIndianPending&&double.IsFinite(sep)&&sep >= minSep - 1e-9, !periods||!double.IsFinite(sep)?"NOT_CHECKED":!principalAxesReviewed?"REVIEW_PRINCIPAL_AXES":currentIndianPending?"REVIEW_EDITION":sep >= minSep - 1e-9 ? "PASS" : "REVIEW_CLOSE_MODES"));
        }

        if (profile.MaxTorsionToTransPeriodRatio.HasValue)
        {
            double tMinTrans = Math.Max(1e-6, Math.Min(global.FundamentalTx_Sec, global.FundamentalTy_Sec));
            bool valid=periods&&global.FundamentalTorsion_Sec is double tp&&Positive(tp);double ratioT=valid?global.FundamentalTorsion_Sec!.Value/tMinTrans:double.NaN;
            double lim = profile.MaxTorsionToTransPeriodRatio.Value;
            bool ok = valid&&!global.FirstTwoModesContainTorsion && ratioT <= lim + 1e-9;
            checks.Add(new("MODAL_TORSION_PERIOD", "Torsional Mode Check", "T_theta / min(Tx, Ty)", j, profile.ModalClause,
                ratioT, lim, "ratio", ratioT / lim, ok, !valid?"NOT_CHECKED":ok ? "PASS" : "FAIL",
                $"T_theta={global.FundamentalTorsion_Sec:F3}s, First2Torsional={global.FirstTwoModesContainTorsion}"));
        }

        // ---------------------------------------------------------------------
        // 3. Base Shear Scaling & Minimum Base Shear Ratio
        // ---------------------------------------------------------------------
        static bool HasPositiveValue(double value) => double.IsFinite(value) && value > 1e-6;

        double CheckScale(string axis, double staticShear, double dynamicShear)
        {
            bool valid = HasPositiveValue(staticShear) && HasPositiveValue(dynamicShear) &&
                         HasPositiveValue(profile.DynamicToStaticBaseShearTarget);
            double numericalTarget=profile.DynamicToStaticBaseShearTarget*staticShear;
            if(indianTall){double min=Is16700MinimumBaseShear(global.IndianZone,global.TotalHeightM);valid&=Positive(min)&&Positive(global.SeismicWeightW_KN);numericalTarget=Math.Max(numericalTarget,min*global.SeismicWeightW_KN);}
            double scale = valid ? Math.Max(1.0, numericalTarget / dynamicShear) : double.NaN;
            valid &= double.IsFinite(scale);
            checks.Add(new($"BASE_SHEAR_SCALE_{axis}", "Base Shear Scaling", $"Direction {axis} Scale Factor", j,
                profile.BaseShearClause, scale, 1.0, "factor", scale, valid && scale<=1.0001, !valid ? "NOT_CHECKED" :
                scale > 1.0001 ? $"REVIEW_SCALE_REQUIRED_{scale:F3}" : "NO_SCALING_NEEDED",
                $"Vstat={staticShear:F1} kN, Vdyn={dynamicShear:F1} kN; reference multiplier only; target={numericalTarget:F1} kN incl. applicable minimum. Provide reviewed positive case-specific magnitudes."));
            return scale;
        }

        double scaleX = CheckScale("X", global.StaticBaseShearX_KN, global.DynamicBaseShearX_KN);
        double scaleY = CheckScale("Y", global.StaticBaseShearY_KN, global.DynamicBaseShearY_KN);
        if (j == TallCodeJurisdiction.Indian_IS16700)
        {
            double minVbRatio = Is16700MinimumBaseShear(global.IndianZone,global.TotalHeightM);
            double actualVbRatio = Math.Min(global.DynamicBaseShearX_KN, global.DynamicBaseShearY_KN) / global.SeismicWeightW_KN;
            bool validMinimum=Positive(global.SeismicWeightW_KN)&&Positive(global.DynamicBaseShearX_KN)&&Positive(global.DynamicBaseShearY_KN)&&
                Positive(minVbRatio)&&double.IsFinite(actualVbRatio);
            checks.Add(new("BASE_SHEAR_MIN_IS1893", "Base Shear Minimum", $"Min VB/W (Zone {global.IndianZone})", j,
                "IS 16700:2023 Table 4 (height-dependent minimum)",
                actualVbRatio * 100.0, minVbRatio * 100.0, "%W", minVbRatio / Math.Max(actualVbRatio, 1e-9),
                validMinimum && actualVbRatio >= minVbRatio - 1e-9, !validMinimum ? "NOT_CHECKED" : actualVbRatio >= minVbRatio - 1e-9 ? "PASS" : "FAIL"));
        }

        // ---------------------------------------------------------------------
        // 4. Overturning Stability & RC Wall Plan Density & Roof Wind Deflection
        // ---------------------------------------------------------------------
        void Lower(string id,string cat,string subject,string clause,double demand,double threshold,string unit,bool verified,string failure="FAIL")
        {
            bool ok=verified&&double.IsFinite(demand)&&Positive(threshold)&&demand>=threshold-1e-9;
            checks.Add(new(id,cat,subject,j,clause,verified?demand:double.NaN,threshold,unit,
                verified?threshold/Math.Max(demand,1e-9):double.NaN,ok,!verified?"NOT_CHECKED":ok?"PASS":failure));
        }
        foreach(var x in new[]{("SEISMIC",global.OverturningMomentSeismic_KNm),("WIND",global.OverturningMomentWind_KNm)})
        {
            if(indianTall)
            {
                checks.Add(new($"OT_FOS_{x.Item1}","Overturning Stability",$"{x.Item1} overturning/sliding",j,"IS16700:2023 base §9.2",double.NaN,1.5,"FOS",double.NaN,false,"NOT_CHECKED","Use the dedicated reviewed IS stability ledger: unfactored wind or 2.5×design earthquake, reviewed prescribed gravity/permanent state, actual overturning and sliding resistance."));
                continue;
            }
            bool valid=Positive(global.StabilizingMomentGravity_KNm)&&Positive(x.Item2);
            Lower($"OT_FOS_{x.Item1}","Overturning Stability",$"{x.Item1} Overturning FOS",profile.GeometryClause,
                valid?global.StabilizingMomentGravity_KNm/x.Item2:double.NaN,profile.MinOverturningFos,"FOS",valid);
        }
        Upper("WIND_ROOF_DEFLECTION","Wind Serviceability","Roof Deflection Delta/H",profile.WindDriftClause,
            Math.Max(global.WindRoofDispX_M,global.WindRoofDispY_M)/global.TotalHeightM,profile.WindRoofDriftLimit,"rad",
            Positive(global.TotalHeightM)&&Nonnegative(global.WindRoofDispX_M)&&Nonnegative(global.WindRoofDispY_M),
            "Both wind directions require reviewed displacements in consistent units.");
        if(profile.MinWallDensityPercent is double wallReq)
            foreach(var x in new[]{("X",global.WallAreaX_M2),("Y",global.WallAreaY_M2)})
            {
                bool valid=Positive(global.FloorAreaM2)&&Nonnegative(x.Item2);
                Lower($"WALL_DENSITY_{x.Item1}","Wall Plan Density",$"RC Wall Area Ratio {x.Item1}",
                    "IS 16700:2023 Cl. 6.1",valid?100*x.Item2/global.FloorAreaM2:double.NaN,wallReq,"%",valid,"REVIEW_LOW_WALLS");
            }
        // ---------------------------------------------------------------------
        // 5. Per-Storey Drift (Seismic & Wind), Torsion, P-Delta & Soft-Storey
        // ---------------------------------------------------------------------
        var ordered = stories.OrderBy(s => s.ElevationM).ToList();
        bool storyRoster=ordered.Count>0&&ordered.All(x=>!string.IsNullOrWhiteSpace(x.StoryName)&&Positive(x.HeightM)&&double.IsFinite(x.ElevationM))&&ordered.Select(x=>x.StoryName).Distinct(StringComparer.OrdinalIgnoreCase).Count()==ordered.Count&&ordered.Select(x=>x.ElevationM).Distinct().Count()==ordered.Count;
        checks.Add(new("STORY_ROSTER","Qualification","Unique complete adjacent storey roster",j,"Model evidence",double.NaN,double.NaN,"",double.NaN,false,storyRoster?"REVIEW_COMPLETENESS":"NOT_CHECKED","A list of rows does not establish completeness, tower membership or analysed case identity."));
        var kxList = new List<double>();
        var kyList = new List<double>();

        foreach (var st in ordered)
        {
            double dSeisX=st.SeismicElasticDriftX*profile.SeismicDriftAmplification, dSeisY=st.SeismicElasticDriftY*profile.SeismicDriftAmplification;
            bool storyGeometry=storyRoster&&Positive(st.HeightM)&&double.IsFinite(st.ElevationM);
            bool seismic=storyGeometry&&Nonnegative(st.SeismicElasticDriftX)&&Nonnegative(st.SeismicElasticDriftY);
            Upper($"DRIFT_EQ_{st.StoryName}","Seismic Drift",$"{st.StoryName} Max(X,Y)",profile.SeismicDriftClause,
                Math.Max(dSeisX,dSeisY),profile.SeismicDriftLimit,"rad",seismic,
                "Requires both reviewed drift directions; blank, negative and non-finite values are not zero.");
            Upper($"DRIFT_WIND_{st.StoryName}","Wind Drift",$"{st.StoryName} Max(X,Y)",profile.WindDriftClause,
                Math.Max(st.WindElasticDriftX,st.WindElasticDriftY),profile.WindStoryDriftLimit,"rad",
                storyGeometry&&(!indianTall||tallScope)&&Nonnegative(st.WindElasticDriftX)&&Nonnegative(st.WindElasticDriftY));
            // Torsional irregularity using jurisdiction-exact definition
            double torX = ComputeTorsionRatio(st.EdgeDispMaxX_M, st.EdgeDispMinX_M, profile.TorsionUsesMaxOverMin);
            double torY = ComputeTorsionRatio(st.EdgeDispMaxY_M, st.EdgeDispMinY_M, profile.TorsionUsesMaxOverMin);
            double tor = Math.Max(torX, torY);
            bool indian = j == TallCodeJurisdiction.Indian_IS16700;
            bool validPeriod = !indian || (global.FundamentalTorsion_Sec is double tt &&
                HasPositiveValue(tt) && HasPositiveValue(global.FundamentalTx_Sec) &&
                HasPositiveValue(global.FundamentalTy_Sec));
            bool validTorsion = storyGeometry&&double.IsFinite(tor) && validPeriod&&!string.IsNullOrWhiteSpace(st.ReviewedRelativeEdgeDriftEvidence);
            bool periodIrreg = indian && validPeriod &&
                global.FundamentalTorsion_Sec.GetValueOrDefault() >
                Math.Min(global.FundamentalTx_Sec, global.FundamentalTy_Sec);
            bool torPass = validTorsion && tor <= profile.TorsionIrregularityLimit + 1e-9 && !periodIrreg;
            string torStatus = !validTorsion ? "NOT_CHECKED" : torPass ? "REGULAR"
                : periodIrreg ? "IRREGULAR_TORSION_PERIOD"
                : tor > profile.TorsionExtremeLimit ? "EXTREME_IRREGULAR" : "TORSIONAL_IRREGULAR";
            checks.Add(new($"TORSION_{st.StoryName}", "Torsional Regularity", $"{st.StoryName} Max(X,Y)", j, profile.TorsionClause,
                tor, profile.TorsionIrregularityLimit, "ratio", tor / profile.TorsionIrregularityLimit,
                torPass, torStatus, $"X={torX:F3}, Y={torY:F3}"));

            // P-Delta stability coefficient theta using jurisdiction-exact ULS drift factor
            bool validPDelta = storyGeometry&&!string.IsNullOrWhiteSpace(st.ReviewedConcurrentStateEvidence)&&(!indianTall||(tallScope&&global.ReviewedIndianResponseReductionR is double R&&Positive(R))) && HasPositiveValue(st.StoryShearSeismicX_KN) &&
                               HasPositiveValue(st.StoryShearSeismicY_KN) &&
                               HasPositiveValue(st.CumulativeGravityP_KN) &&
                               double.IsFinite(st.SeismicElasticDriftX) && st.SeismicElasticDriftX >= 0 &&
                               double.IsFinite(st.SeismicElasticDriftY) && st.SeismicElasticDriftY >= 0;
            double pdFactor=indianTall?(global.ReviewedIndianResponseReductionR is double rr&&Positive(rr)?1/rr:double.NaN):profile.PDeltaDriftFactor;
            double thetaX = validPDelta
                ? st.CumulativeGravityP_KN * st.SeismicElasticDriftX * pdFactor / st.StoryShearSeismicX_KN
                : double.NaN;
            double thetaY = validPDelta
                ? st.CumulativeGravityP_KN * st.SeismicElasticDriftY * pdFactor / st.StoryShearSeismicY_KN
                : double.NaN;
            double theta = Math.Max(thetaX, thetaY);
            validPDelta &= double.IsFinite(theta) && theta >= 0;
            bool pdPass = validPDelta && theta <= profile.PDeltaMaxLimit + 1e-9;
            bool sufficientWithoutAmplification=!indianTall&&pdPass&&theta<=profile.PDeltaNoAmpLimit+1e-9;
            string pdStatus = !validPDelta ? "NOT_CHECKED" : !pdPass ? "FAIL_UNSTABLE"
                : indianTall?"REVIEW_SECOND_ORDER_REQUIRED":theta <= profile.PDeltaNoAmpLimit + 1e-9 ? "PASS_NO_AMP"
                : $"REVIEW_AMPLIFY_REQUIRED_{1.0 / (1.0 - theta):F2}x";
            checks.Add(new($"PDELTA_{st.StoryName}", "P-Delta Stability", st.StoryName, j, profile.PDeltaClause,
                theta, profile.PDeltaMaxLimit, "theta", theta / profile.PDeltaMaxLimit, sufficientWithoutAmplification, pdStatus,
                $"thetaX={thetaX:F4}, thetaY={thetaY:F4}; both directions require positive shear magnitudes and valid gravity/drift."));
            double height = st.HeightM;
            double Stiffness(double shear, double drift) =>
                HasPositiveValue(shear) && HasPositiveValue(height) && double.IsFinite(drift) && drift > 1e-9
                ? shear / (drift * height) : double.NaN;
            kxList.Add(Stiffness(st.StoryShearSeismicX_KN, st.SeismicElasticDriftX));
            kyList.Add(Stiffness(st.StoryShearSeismicY_KN, st.SeismicElasticDriftY));
        }

        for (int i = 0; i < ordered.Count - 1; i++)
        {
            bool adjacent=storyRoster&&Math.Abs(ordered[i+1].ElevationM-ordered[i].ElevationM-ordered[i+1].HeightM)<=1e-6&& !string.IsNullOrWhiteSpace(ordered[i].ReviewedConcurrentStateEvidence)&&ordered[i].ReviewedConcurrentStateEvidence==ordered[i+1].ReviewedConcurrentStateEvidence;
            bool valid = adjacent&&HasPositiveValue(kxList[i]) && HasPositiveValue(kxList[i + 1]) &&
                         HasPositiveValue(kyList[i]) && HasPositiveValue(kyList[i + 1]);
            double rx = valid ? kxList[i] / kxList[i + 1] : double.NaN;
            double ry = valid ? kyList[i] / kyList[i + 1] : double.NaN;
            double rMin = Math.Min(rx, ry);
            valid &= double.IsFinite(rx) && double.IsFinite(ry);
            bool ok = valid && rMin >= profile.SoftStoreyRatioLimit - 1e-9;
            checks.Add(new($"SOFT_STOREY_{ordered[i].StoryName}", "Soft-Storey Stiffness", ordered[i].StoryName, j, profile.SoftStoreyClause,
                rMin, profile.SoftStoreyRatioLimit, "Ki/Kabove", profile.SoftStoreyRatioLimit / Math.Max(rMin, 1e-9),
                ok, !valid ? "NOT_CHECKED" : ok ? "REGULAR" : "SOFT_STOREY",
                $"Kx/Ka={rx:F3}, Ky/Ka={ry:F3}; both stories require valid inputs in both directions."));
        }

        // ---------------------------------------------------------------------
        // 6. RC Member Strength, Ductility, SCWB & Differential Shortening Checks
        // ---------------------------------------------------------------------
        if (members is not null)
            EvaluateMemberChecks(profile, members, checks);
        else checks.Add(new("MEMBER_COVERAGE","Qualification","Member strength/detailing coverage",j,"Reviewed member design needed",double.NaN,double.NaN,"",double.NaN,false,"NOT_CHECKED"));

        if(currentIndianPending)
            for(int i=0;i<checks.Count;i++)
            {
                if(checks[i].Passed) checks[i]=checks[i] with { Passed=false, Status="REVIEW_EDITION", Notes=checks[i].Notes+" Numerically within legacy reference ONLY; current clause applicability not verified." };
                else if(checks[i].Status.StartsWith("FAIL",StringComparison.Ordinal)) checks[i]=checks[i] with { Status="REVIEW_REFERENCE_EXCEEDED", Notes=checks[i].Notes+" Legacy numerical reference exceeded; current clause applicability not verified." };
            }

        return new TallBuildingAuditReport(
            profile,
            global.BuildingTitle,
            DateTimeOffset.UtcNow,
            checks,
            scaleX,
            scaleY,
            false);
    }

    private static double ComputeTorsionRatio(double maxDisp, double minDisp, bool maxOverMin)
    {
        double hi = Math.Max(Math.Abs(maxDisp), Math.Abs(minDisp));
        double lo = Math.Min(Math.Abs(maxDisp), Math.Abs(minDisp));
        if (!double.IsFinite(hi) || !double.IsFinite(lo) || hi < 1e-9) return double.NaN;
        if (maxOverMin) return lo > 1e-9 ? hi / lo : double.NaN;
        double avg = 0.5 * (hi + lo);
        return avg > 1e-9 ? hi / avg : 1.0;
    }

    private static void EvaluateMemberChecks(TallCodeProfile profile, TallMemberChecksInput m, List<TallCheckItem> checks)
    {
        var j = profile.Jurisdiction;
        double fck = m.FckOrFc_MPa, fy = m.Fy_MPa, fyt = m.FyTie_MPa;

        // --- A. RC Beam Flexure & Shear ---
        double b = m.BeamWidthMm, d = m.BeamEffDepthMm, D = m.BeamDepthMm;
        double bmMuCap, bmVCap, bmAsMin, bmAsMax;
        string bmFlexClause, bmShearClause;
        switch (j)
        {
            case TallCodeJurisdiction.Indian_IS16700:
            {
                double xuMax = fy <= 415 ? 0.48 : 0.46;
                double xu = Math.Min(xuMax * d, (0.87 * fy * m.BeamAsProvMm2) / (0.36 * fck * b));
                bmMuCap = 0.36 * fck * b * xu * (d - 0.42 * xu) / 1e6;
                bmAsMin = Math.Max(0.85 * b * d / fy, 0.24 * Math.Sqrt(fck) / fy * b * d);
                bmAsMax = 0.025 * b * d;
                double pt = Math.Clamp(100.0 * m.BeamAsProvMm2 / (b * d), 0.15, 3.0);
                double beta = Math.Max(1.0, 0.80 * fck / (6.89 * pt));
                double tauC = 0.85 * Math.Sqrt(0.80 * fck) * (Math.Sqrt(1.0 + 5.0 * beta) - 1.0) / (6.0 * beta);
                double vc = tauC * b * d / 1000.0;
                double vs = 0.87 * fyt * m.BeamAsvOverSv_Mm2PerMm * d / 1000.0;
                double vmax = Math.Min(0.628 * Math.Sqrt(fck), 4.0) * b * d / 1000.0;
                bmVCap = Math.Min(vc + vs, vmax);
                bmFlexClause = "IS 456:2000 Cl. 38.1 & IS 13920:2016 Cl. 6.2";
                bmShearClause = "IS 456:2000 Cl. 40.4 Table 19/20 & IS 13920 Cl. 6.3";
                break;
            }
            case TallCodeJurisdiction.US_ACI318_ASCE7:
            {
                double a = (m.BeamAsProvMm2 * fy) / (0.85 * fck * b);
                bmMuCap = profile.PhiFlexure * m.BeamAsProvMm2 * fy * Math.Max(0.1 * d, d - 0.5 * a) / 1e6;
                bmAsMin = Math.Max(0.25 * Math.Sqrt(fck) / fy, 1.4 / fy) * b * d;
                bmAsMax = 0.025 * b * d;
                double vc = profile.PhiShear * 0.17 * Math.Sqrt(fck) * b * d / 1000.0;
                double vs = profile.PhiShear * m.BeamAsvOverSv_Mm2PerMm * fyt * d / 1000.0;
                double vmax = vc + profile.PhiShear * 0.66 * Math.Sqrt(fck) * b * d / 1000.0;
                bmVCap = Math.Min(vc + vs, vmax);
                bmFlexClause = "ACI 318-19 Cl. 22.2 & Cl. 18.6.3.1 (SMF Beam)";
                bmShearClause = "ACI 318-19 Cl. 22.5 & Cl. 18.6.5";
                break;
            }
            default: // Eurocode
            {
                double fcd = 0.85 * fck / profile.GammaConcrete;
                double fyd = fy / profile.GammaRebar;
                double fywd = fyt / profile.GammaRebar;
                double a = Math.Min(0.36 * d, (m.BeamAsProvMm2 * fyd) / (fcd * b));
                bmMuCap = m.BeamAsProvMm2 * fyd * (d - 0.5 * a) / 1e6;
                double fctm = 0.30 * Math.Pow(fck, 2.0 / 3.0);
                bmAsMin = Math.Max(0.26 * (fctm / fy) * b * d, 0.0013 * b * d);
                bmAsMax = 0.040 * b * D;
                double nu1 = 0.60 * (1.0 - fck / 250.0);
                double vrdMax = b * (0.9 * d) * nu1 * fcd / 2.5 / 1000.0; // cot(theta)=2.0 -> cot+tan=2.5
                double vrds = m.BeamAsvOverSv_Mm2PerMm * (0.9 * d) * fywd * 2.0 / 1000.0;
                bmVCap = Math.Min(vrds, vrdMax);
                bmFlexClause = "EN 1992-1-1 Cl. 6.1 & Cl. 9.2.1.1";
                bmShearClause = "EN 1992-1-1 Cl. 6.2.3 (cot theta = 2.0)";
                break;
            }
        }
        checks.Add(new($"BM_FLEX_{m.BeamId}", "RC Beam Design", $"{m.BeamId} Flexure", j, bmFlexClause,
            Math.Abs(m.BeamMuKNm), bmMuCap, "kN·m", Math.Abs(m.BeamMuKNm) / Math.Max(bmMuCap, 1e-6),
            Math.Abs(m.BeamMuKNm) <= bmMuCap + 1e-9, Math.Abs(m.BeamMuKNm) <= bmMuCap + 1e-9 ? "PASS" : "FAIL",
            $"As={m.BeamAsProvMm2:F0} mm² (min={bmAsMin:F0}, max={bmAsMax:F0})"));
        bool bmSteelOk = m.BeamAsProvMm2 >= bmAsMin - 1e-9 && m.BeamAsProvMm2 <= bmAsMax + 1e-9;
        checks.Add(new($"BM_STEEL_{m.BeamId}", "RC Beam Design", $"{m.BeamId} Steel Limits (As,min..As,max)", j, bmFlexClause,
            m.BeamAsProvMm2, m.BeamAsProvMm2 < bmAsMin ? bmAsMin : bmAsMax, "mm²",
            m.BeamAsProvMm2 < bmAsMin ? bmAsMin / Math.Max(m.BeamAsProvMm2, 1e-9) : m.BeamAsProvMm2 / Math.Max(bmAsMax, 1e-9),
            bmSteelOk, bmSteelOk ? "PASS" : "FAIL", $"Min={bmAsMin:F0}, Max={bmAsMax:F0} mm²"));
        checks.Add(new($"BM_SHEAR_{m.BeamId}", "RC Beam Design", $"{m.BeamId} Shear", j, bmShearClause,
            Math.Abs(m.BeamVuKN), bmVCap, "kN", Math.Abs(m.BeamVuKN) / Math.Max(bmVCap, 1e-6),
            Math.Abs(m.BeamVuKN) <= bmVCap + 1e-9, Math.Abs(m.BeamVuKN) <= bmVCap + 1e-9 ? "PASS" : "FAIL"));

        // --- B. RC Column Axial Stress Cap, P-M-M, Confinement & SCWB ---
        double agCol = m.ColBMm * m.ColHMm;
        double colRho = m.ColAsProvMm2 / agCol;
        double dPrime = m.ColClearCoverMm + 16.0;
        double p0KN, mxCap, myCap, reqAshOverS, maxTiePitch, colAxialIndex;
        string colPmmClause, colConfClause, colAxialCapClause;

        double coreB = Math.Max(100.0, m.ColBMm - 2.0 * m.ColClearCoverMm);
        double coreH = Math.Max(100.0, m.ColHMm - 2.0 * m.ColClearCoverMm);
        double coreArea = coreB * coreH;

        switch (j)
        {
            case TallCodeJurisdiction.Indian_IS16700:
            {
                p0KN = (0.40 * fck * (agCol - m.ColAsProvMm2) + 0.67 * fy * m.ColAsProvMm2) / 1000.0;
                mxCap = EstimateColumnMomentCapKNm(m.ColBMm, m.ColHMm, dPrime, 0.36 * fck, 0.87 * fy, m.ColAsProvMm2, m.ColPuKN);
                myCap = EstimateColumnMomentCapKNm(m.ColHMm, m.ColBMm, dPrime, 0.36 * fck, 0.87 * fy, m.ColAsProvMm2, m.ColPuKN);
                colAxialIndex = (Math.Abs(m.ColPuKN) * 1000.0) / (fck * agCol);
                double hHoop = Math.Min(300.0, Math.Min(coreB, coreH) * 0.5);
                reqAshOverS = Math.Max(0.18 * Math.Max(0.0, agCol / coreArea - 1.0), 0.05) * hHoop * (fck / fyt);
                maxTiePitch = Math.Min(Math.Min(m.ColBMm, m.ColHMm) / 4.0, Math.Min(6.0 * m.ColMainBarDiaMm, 100.0));
                colPmmClause = "IS 456:2000 Cl. 39.3 & 39.6 (Bresler P-M-M)";
                colConfClause = "IS 13920:2016 Cl. 7.6.1(c) (Special Confining Steel Ash/s >= max(0.18(Ag/Ak-1), 0.05)*h*fck/fy)";
                colAxialCapClause = "IS 16700:2023 Cl. 6.2.1 (Pu / (fck*Ag) <= 0.40)";
                break;
            }
            case TallCodeJurisdiction.US_ACI318_ASCE7:
            {
                p0KN = 0.80 * profile.PhiCompressionTied * (0.85 * fck * (agCol - m.ColAsProvMm2) + fy * m.ColAsProvMm2) / 1000.0;
                mxCap = profile.PhiCompressionTied * EstimateColumnMomentCapKNm(m.ColBMm, m.ColHMm, dPrime, 0.85 * fck, fy, m.ColAsProvMm2, m.ColPuKN / profile.PhiCompressionTied);
                myCap = profile.PhiCompressionTied * EstimateColumnMomentCapKNm(m.ColHMm, m.ColBMm, dPrime, 0.85 * fck, fy, m.ColAsProvMm2, m.ColPuKN / profile.PhiCompressionTied);
                colAxialIndex = (Math.Abs(m.ColPuKN) * 1000.0) / (fck * agCol);
                double bc = Math.Max(100.0, Math.Min(coreB, coreH) - 10.0);
                reqAshOverS = bc * Math.Max(0.30 * Math.Max(0.0, agCol / coreArea - 1.0) * (fck / fyt), 0.09 * (fck / fyt));
                maxTiePitch = Math.Min(Math.Min(m.ColBMm, m.ColHMm) / 4.0, Math.Min(6.0 * m.ColMainBarDiaMm, 150.0));
                colPmmClause = "ACI 318-19 Cl. 22.4.2.2 & Bresler P-M-M";
                colConfClause = "ACI 318-19 Table 18.7.5.4 & Cl. 18.7.5.3 (SMF Confinement)";
                colAxialCapClause = "ACI 318-19 Cl. 18.7.5.4 Tall Column Axial Screening (Pu / (f'c*Ag) <= 0.35)";
                break;
            }
            default: // Eurocode
            {
                double fcd = 0.85 * fck / profile.GammaConcrete;
                double fyd = fy / profile.GammaRebar;
                p0KN = (fcd * (agCol - m.ColAsProvMm2) + fyd * m.ColAsProvMm2) / 1000.0;
                mxCap = EstimateColumnMomentCapKNm(m.ColBMm, m.ColHMm, dPrime, fcd, fyd, m.ColAsProvMm2, m.ColPuKN);
                myCap = EstimateColumnMomentCapKNm(m.ColHMm, m.ColBMm, dPrime, fcd, fyd, m.ColAsProvMm2, m.ColPuKN);
                colAxialIndex = (Math.Abs(m.ColPuKN) * 1000.0) / (fcd * agCol); // vd = NEd / (Ac * fcd)
                double bc = Math.Min(coreB, coreH);
                reqAshOverS = 0.08 * bc * (fcd / (fyt / profile.GammaRebar)) / 2.0;
                maxTiePitch = Math.Min(Math.Min(coreB, coreH) / 2.0, Math.Min(8.0 * m.ColMainBarDiaMm, 175.0));
                colPmmClause = "EN 1992-1-1 Cl. 5.8.9 & 6.1 (Biaxial P-M-M)";
                colConfClause = "EN 1998-1 Cl. 5.4.3.2.2 (DCM Confinement omega_wd >= 0.08)";
                colAxialCapClause = "EN 1998-1 Cl. 5.4.3.2.1(3) (DCM normalized axial vd <= 0.65)";
                break;
            }
        }

        double pRatio = Math.Abs(m.ColPuKN) / Math.Max(p0KN, 1e-6);
        double alphaN = Math.Clamp(1.0 + pRatio, 1.0, 2.0);
        double pmm = Math.Max(pRatio, Math.Pow(Math.Abs(m.ColMuxKNm) / Math.Max(mxCap, 1e-6), alphaN)
                                    + Math.Pow(Math.Abs(m.ColMuyKNm) / Math.Max(myCap, 1e-6), alphaN));

        checks.Add(new($"COL_AXIAL_CAP_{m.ColId}", "RC Column Ductility", $"{m.ColId} Axial Stress Ratio", j, colAxialCapClause,
            colAxialIndex, profile.MaxColumnAxialRatio, "ratio", colAxialIndex / profile.MaxColumnAxialRatio,
            colAxialIndex <= profile.MaxColumnAxialRatio + 1e-9, colAxialIndex <= profile.MaxColumnAxialRatio + 1e-9 ? "PASS" : "FAIL"));
        checks.Add(new($"COL_PMM_{m.ColId}", "RC Column Design", $"{m.ColId} Biaxial P-M-M", j, colPmmClause,
            pmm, 1.0, "ratio", pmm, pmm <= 1.0 + 1e-9, pmm <= 1.0 + 1e-9 ? "PASS" : "FAIL",
            $"P0={p0KN:F0} kN, MxCap={mxCap:F0}, MyCap={myCap:F0} kNm, rho={colRho * 100:F2}%"));
        bool colRhoOk = colRho >= profile.MinColumnRho - 1e-9 && colRho <= profile.MaxColumnRho + 1e-9;
        checks.Add(new($"COL_RHO_{m.ColId}", "RC Column Design", $"{m.ColId} Longitudinal Steel Ratio", j, colPmmClause,
            colRho * 100.0, (colRho < profile.MinColumnRho ? profile.MinColumnRho : profile.MaxColumnRho) * 100.0, "%",
            colRho < profile.MinColumnRho ? profile.MinColumnRho / Math.Max(colRho, 1e-9) : colRho / profile.MaxColumnRho,
            colRhoOk, colRhoOk ? "PASS" : "FAIL",
            $"Allowed: {profile.MinColumnRho * 100:F2}% to {profile.MaxColumnRho * 100:F2}%"));
        checks.Add(new($"COL_CONF_{m.ColId}", "RC Column Confinement", $"{m.ColId} Ash/s & Pitch", j, colConfClause,
            reqAshOverS, m.ColTieAshOverS_Mm2PerMm, "mm²/mm", reqAshOverS / Math.Max(m.ColTieAshOverS_Mm2PerMm, 1e-9),
            m.ColTieAshOverS_Mm2PerMm >= reqAshOverS - 1e-9 && m.ColTiePitchMm <= maxTiePitch + 1e-9,
            (m.ColTieAshOverS_Mm2PerMm >= reqAshOverS - 1e-9 && m.ColTiePitchMm <= maxTiePitch + 1e-9) ? "PASS" : "FAIL",
            $"s={m.ColTiePitchMm:F0} vs smax={maxTiePitch:F0} mm"));

        // Strong-Column / Weak-Beam check (2 columns framing into joint = 2 * mxCap vs Sum Mb)
        if (m.JointSumBeamMomentCapKNm > 1e-6)
        {
            double scwbRatio = (2.0 * mxCap) / m.JointSumBeamMomentCapKNm;
            bool scwbOk = scwbRatio >= profile.StrongColumnWeakBeamMinRatio - 1e-9;
            checks.Add(new($"SCWB_{m.ColId}", "Strong-Col / Weak-Beam", $"{m.ColId} Joint Ratio", j, profile.ScwbClause,
                scwbRatio, profile.StrongColumnWeakBeamMinRatio, "Mc/Mb", profile.StrongColumnWeakBeamMinRatio / Math.Max(scwbRatio, 1e-9),
                scwbOk, scwbOk ? "PASS" : "FAIL", $"SumMc={2.0 * mxCap:F0}, SumMb={m.JointSumBeamMomentCapKNm:F0} kNm"));
        }

        // --- C. RC Shear Wall Axial Cap, In-Plane Shear & Boundary Element ---
        double agWall = m.WallLwMm * m.WallTwMm;
        double dWall = 0.80 * m.WallLwMm;
        double zWall = m.WallTwMm * m.WallLwMm * m.WallLwMm / 6.0;
        double sigmaMax = (Math.Abs(m.WallPuKN) * 1000.0) / agWall + (Math.Abs(m.WallMuKNm) * 1e6) / zWall;
        double wallAxialDenom = j == TallCodeJurisdiction.Eurocode_EC2_EC8 ? (0.85 * fck / profile.GammaConcrete) : fck;
        double wallAxialIndex = (Math.Abs(m.WallPuKN) * 1000.0) / (wallAxialDenom * agWall);
        double triggerMPa = 0.20 * fck;
        double wallVCap;
        string wallShearClause, wallBeClause;
        switch (j)
        {
            case TallCodeJurisdiction.Indian_IS16700:
            {
                double pt = Math.Clamp(m.WallRhoV * 100.0, 0.15, 3.0);
                double beta = Math.Max(1.0, 0.80 * fck / (6.89 * pt));
                double tauC = 0.85 * Math.Sqrt(0.80 * fck) * (Math.Sqrt(1.0 + 5.0 * beta) - 1.0) / (6.0 * beta);
                double vc = tauC * m.WallTwMm * dWall / 1000.0;
                double vs = 0.87 * fy * m.WallRhoH * m.WallTwMm * dWall / 1000.0;
                double vmax = Math.Min(0.628 * Math.Sqrt(fck), 4.0) * m.WallTwMm * dWall / 1000.0;
                wallVCap = Math.Min(vc + vs, vmax);
                wallShearClause = "IS 13920:2016 Cl. 10.2 & IS 456 Table 19/20";
                wallBeClause = "IS 13920:2016 Cl. 10.4.1 (Boundary Element if sigma_max > 0.20*fck)";
                break;
            }
            case TallCodeJurisdiction.US_ACI318_ASCE7:
            {
                double alphaC = m.WallHwMm / m.WallLwMm <= 1.5 ? 0.25 : (m.WallHwMm / m.WallLwMm >= 2.0 ? 0.17 : 0.21);
                double vc = profile.PhiShear * alphaC * Math.Sqrt(fck) * agWall / 1000.0;
                double vs = profile.PhiShear * m.WallRhoH * fy * agWall / 1000.0;
                double vmax = profile.PhiShear * 0.66 * Math.Sqrt(fck) * agWall / 1000.0;
                wallVCap = Math.Min(vc + vs, vmax);
                wallShearClause = "ACI 318-19 Cl. 18.10.4.1 & 18.10.4.4";
                wallBeClause = "ACI 318-19 Cl. 18.10.6.3 (Special Boundary Element if sigma_max >= 0.20*f'c)";
                break;
            }
            default:
            {
                double fcd = 0.85 * fck / profile.GammaConcrete;
                double fyd = fy / profile.GammaRebar;
                double vc = 0.12 * Math.Pow(100.0 * Math.Max(0.002, m.WallRhoV) * fck, 1.0 / 3.0) * m.WallTwMm * dWall / 1000.0;
                double vs = m.WallRhoH * m.WallTwMm * dWall * fyd / 1000.0;
                double vmax = 0.30 * (1.0 - fck / 250.0) * fcd * m.WallTwMm * dWall / 1000.0;
                wallVCap = Math.Min(vc + vs, vmax);
                wallShearClause = "EN 1992-1-1 Cl. 6.2.3 & EN 1998-1 Cl. 5.4.3.4";
                wallBeClause = "EN 1998-1 Cl. 5.4.3.4.2 (Boundary Element Confinement Screening)";
                break;
            }
        }
        checks.Add(new($"WALL_AXIAL_{m.WallId}", "RC Shear Wall", $"{m.WallId} Axial Stress Ratio", j, wallShearClause,
            wallAxialIndex, profile.MaxWallAxialRatio, "ratio", wallAxialIndex / profile.MaxWallAxialRatio,
            wallAxialIndex <= profile.MaxWallAxialRatio + 1e-9, wallAxialIndex <= profile.MaxWallAxialRatio + 1e-9 ? "PASS" : "FAIL"));
        checks.Add(new($"WALL_SHEAR_{m.WallId}", "RC Shear Wall", $"{m.WallId} In-Plane Shear", j, wallShearClause,
            Math.Abs(m.WallVuKN), wallVCap, "kN", Math.Abs(m.WallVuKN) / Math.Max(wallVCap, 1e-6),
            Math.Abs(m.WallVuKN) <= wallVCap + 1e-9, Math.Abs(m.WallVuKN) <= wallVCap + 1e-9 ? "PASS" : "FAIL"));
        double wallMinRho = Math.Min(m.WallRhoV, m.WallRhoH);
        bool wallRhoOk = wallMinRho >= profile.MinWallWebRho - 1e-9;
        checks.Add(new($"WALL_RHO_{m.WallId}", "RC Shear Wall", $"{m.WallId} Min Web Steel Ratio", j, wallShearClause,
            wallMinRho * 100.0, profile.MinWallWebRho * 100.0, "%", profile.MinWallWebRho / Math.Max(wallMinRho, 1e-9),
            wallRhoOk, wallRhoOk ? "PASS" : "FAIL", $"rhoV={m.WallRhoV * 100:F2}%, rhoH={m.WallRhoH * 100:F2}%"));
        checks.Add(new($"WALL_BE_{m.WallId}", "RC Shear Wall", $"{m.WallId} Boundary Element", j, wallBeClause,
            sigmaMax, triggerMPa, "MPa", sigmaMax / triggerMPa, true,
            sigmaMax > triggerMPa ? "BOUNDARY_ELEMENT_REQUIRED" : "NOT_REQUIRED"));

        // --- D. Differential Axial Shortening ---
        if (m.ShorteningBaySpanM > 0.1)
        {
            double diffMm = Math.Abs(m.ShorteningStack1Mm - m.ShorteningStack2Mm);
            double tilt = diffMm / (m.ShorteningBaySpanM * 1000.0);
            const double limitTilt = 1.0 / 500.0;
            checks.Add(new("DIFF_SHORTENING", "Axial Shortening", "Differential Floor Tilt", j,
                "Tall Building Serviceability (Differential shortening tilt <= 1/500)",
                tilt, limitTilt, "rad", tilt / limitTilt, tilt <= limitTilt + 1e-9,
                tilt <= limitTilt + 1e-9 ? "PASS" : "FAIL",
                $"Diff={diffMm:F2} mm over L={m.ShorteningBaySpanM:F2} m"));
        }
    }

    private static double EstimateColumnMomentCapKNm(double bMm, double hMm, double dPrimeMm, double fCompMPa, double fSteelMPa, double astMm2, double puKN)
    {
        double asFace = 0.5 * astMm2;
        double lever = Math.Max(50.0, hMm - 2.0 * dPrimeMm);
        double mSteel = asFace * fSteelMPa * lever;
        double pBalN = 0.5 * fCompMPa * bMm * (0.5 * hMm);
        double pN = Math.Abs(puKN) * 1000.0;
        double mConc = pN <= pBalN
            ? pN * (0.5 * hMm - 0.5 * (pN / Math.Max(fCompMPa * bMm, 1.0)))
            : Math.Max(0.0, pBalN * 0.25 * hMm * (1.0 - (pN - pBalN) / Math.Max(pBalN * 2.5, 1.0)));
        return Math.Max(1.0, (mSteel + mConc) / 1e6);
    }

    public static DataTable ToDataTable(TallBuildingAuditReport report)
    {
        var t = new DataTable($"{report.BuildingTitle} • {report.Profile.DisplayName} ({report.PassedCount}/{report.Checks.Count} PASS)");
        foreach (string col in new[] { "Check ID", "Category", "Subject", "Jurisdiction", "Demand", "Limit / Capacity", "Unit", "Ratio", "Status", "Governing Clause", "Notes" })
            t.Columns.Add(col);
        foreach (var c in report.Checks)
        {
            t.Rows.Add(c.CheckId, c.Category, c.Subject, c.Jurisdiction.ToString(),
                c.Demand.ToString("G6", CultureInfo.InvariantCulture),
                c.LimitOrCapacity.ToString("G6", CultureInfo.InvariantCulture),
                c.Unit, c.UtilizationRatio.ToString("F3", CultureInfo.InvariantCulture),
                c.Status, c.GoverningClause, c.Notes);
        }
        return t;
    }

    public static string BuildHtmlReport(TallBuildingAuditReport report)
    {
        static string E(string s) => WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'><title>Tall Building Design Audit</title><style>");
        sb.AppendLine("body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#1b2838;font-size:12px;}");
        sb.AppendLine("h1{color:#0f3c6e;border-bottom:2px solid #0f3c6e;padding-bottom:6px;}");
        sb.AppendLine(".meta{background:#f3f6fa;padding:12px;border-left:4px solid #0f3c6e;margin-bottom:16px;}");
        sb.AppendLine("table{border-collapse:collapse;width:100%;font-size:11.5px;} th{background:#0f3c6e;color:#fff;padding:6px;text-align:left;}");
        sb.AppendLine("td{border-bottom:1px solid #d9e2ec;padding:5px;} tr:nth-child(even){background:#f8fafc;}");
        sb.AppendLine(".pass{color:#157347;font-weight:bold;} .fail{color:#b02a37;font-weight:bold;} .warn{color:#996515;font-weight:bold;}");
        sb.AppendLine("</style></head><body>");
        sb.AppendLine($"<h1>Tall Concrete Building Design Audit — {E(report.BuildingTitle)}</h1>");
        sb.AppendLine("<div class='meta'>");
        sb.AppendLine($"<b>Governing Profile:</b> {E(report.Profile.DisplayName)} (<code>{E(report.Profile.ProfileId)}</code>)<br/>");
        sb.AppendLine($"<b>Codes:</b> {E(report.Profile.GoverningStandards)}<br/>");
        sb.AppendLine($"<b>Notes:</b> {E(report.Profile.AmendmentsNote)}<br/>");
        sb.AppendLine($"<b>Summary:</b> <b>{report.PassedCount} / {report.Checks.Count} numerical screens within limits (NOT design approval)</b> | Base shear scales: X={report.BaseShearScaleX:F3}, Y={report.BaseShearScaleY:F3} | Generated UTC: {report.GeneratedAtUtc:O}");
        sb.AppendLine("</div>");
        sb.AppendLine("<table><thead><tr><th>Check ID</th><th>Category</th><th>Subject</th><th>Demand</th><th>Limit</th><th>Unit</th><th>Ratio</th><th>Status</th><th>Governing Clause</th><th>Notes</th></tr></thead><tbody>");
        foreach (var c in report.Checks)
        {
            string cls = !c.Passed ? "fail" : (c.Status.Contains("REQUIRED") || c.Status.Contains("SCALE") || c.Status.Contains("REVIEW") ? "warn" : "pass");
            sb.AppendLine($"<tr><td><code>{E(c.CheckId)}</code></td><td>{E(c.Category)}</td><td>{E(c.Subject)}</td>" +
                $"<td>{c.Demand.ToString("G5", CultureInfo.InvariantCulture)}</td><td>{c.LimitOrCapacity.ToString("G5", CultureInfo.InvariantCulture)}</td>" +
                $"<td>{E(c.Unit)}</td><td>{c.UtilizationRatio:F3}</td><td class='{cls}'>{E(c.Status)}</td>" +
                $"<td>{E(c.GoverningClause)}</td><td>{E(c.Notes)}</td></tr>");
        }
        sb.AppendLine("</tbody></table>");
        sb.AppendLine("<p><i>Disclaimer: Automated engineering calculation aid. Does not constitute engineer-of-record certification; verify all inputs, load combinations, and detailing independently before construction use.</i></p>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }
}
