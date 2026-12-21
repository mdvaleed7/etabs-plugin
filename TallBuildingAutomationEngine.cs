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
    double CumulativeGravityP_KN);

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
    TallStructuralSystem StructuralSystem = TallStructuralSystem.RcStructuralWallOrDual);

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
    public static TallBuildingAuditReport Evaluate(
        TallCodeProfile profile,
        TallGlobalInput global,
        IReadOnlyList<TallStoryData> stories,
        TallMemberChecksInput? members = null)
    {
        TallCodeProfile.EnsureSingleJurisdiction(profile);
        var checks = new List<TallCheckItem>();
        var j = profile.Jurisdiction;

        // ---------------------------------------------------------------------
        // 1. Global Geometry, Slenderness & Plan Aspect Ratio
        // ---------------------------------------------------------------------
        double bMin = Math.Max(0.1, Math.Min(global.PlanDimX_M, global.PlanDimY_M));
        double bMax = Math.Max(0.1, Math.Max(global.PlanDimX_M, global.PlanDimY_M));
        double slenderness = global.TotalHeightM / bMin;
        double planAspect = bMax / bMin;

        checks.Add(new("GEOM_SLENDERNESS", "Geometry & Slenderness", "Height / Min Width (H/B)", j, profile.GeometryClause,
            slenderness, profile.MaxSlendernessHOverB, "H/B", slenderness / profile.MaxSlendernessHOverB,
            slenderness <= profile.MaxSlendernessHOverB + 1e-9, slenderness <= profile.MaxSlendernessHOverB + 1e-9 ? "PASS" : "FAIL",
            $"H={global.TotalHeightM:F1} m, Bmin={bMin:F1} m"));

        checks.Add(new("GEOM_PLAN_ASPECT", "Geometry & Slenderness", "Plan Aspect Ratio (L/B)", j, profile.GeometryClause,
            planAspect, profile.MaxPlanAspectRatio, "L/B", planAspect / profile.MaxPlanAspectRatio,
            planAspect <= profile.MaxPlanAspectRatio + 1e-9, planAspect <= profile.MaxPlanAspectRatio + 1e-9 ? "PASS" : "REVIEW_IRREGULAR",
            $"Lx={global.PlanDimX_M:F1} m, Ly={global.PlanDimY_M:F1} m"));

        // ---------------------------------------------------------------------
        // 2. Modal Mass Participation, Period Caps & Torsional Mode Checks
        // ---------------------------------------------------------------------
        checks.Add(new("MODAL_UX", "Modal Participation", "Total Mass UX", j, profile.ModalClause,
            global.TotalModalMassUX * 100.0, profile.MinTotalModalMassRatio * 100.0, "%",
            profile.MinTotalModalMassRatio / Math.Max(global.TotalModalMassUX, 1e-9),
            global.TotalModalMassUX >= profile.MinTotalModalMassRatio - 1e-9,
            global.TotalModalMassUX >= profile.MinTotalModalMassRatio - 1e-9 ? "PASS" : "FAIL"));

        checks.Add(new("MODAL_UY", "Modal Participation", "Total Mass UY", j, profile.ModalClause,
            global.TotalModalMassUY * 100.0, profile.MinTotalModalMassRatio * 100.0, "%",
            profile.MinTotalModalMassRatio / Math.Max(global.TotalModalMassUY, 1e-9),
            global.TotalModalMassUY >= profile.MinTotalModalMassRatio - 1e-9,
            global.TotalModalMassUY >= profile.MinTotalModalMassRatio - 1e-9 ? "PASS" : "FAIL"));

        if (profile.MinFirstThreeModesRatio.HasValue)
        {
            double minFirst3 = Math.Min(global.FirstThreeModesUX, global.FirstThreeModesUY);
            double req3 = profile.MinFirstThreeModesRatio.Value;
            checks.Add(new("MODAL_FIRST3", "Modal Participation", "First 3 Modes Min(UX, UY)", j, profile.ModalClause,
                minFirst3 * 100.0, req3 * 100.0, "%", req3 / Math.Max(minFirst3, 1e-9),
                minFirst3 >= req3 - 1e-9, minFirst3 >= req3 - 1e-9 ? "PASS" : "FAIL",
                $"UX3={global.FirstThreeModesUX * 100:F1}%, UY3={global.FirstThreeModesUY * 100:F1}%"));
        }

        if (profile.MaxFundamentalPeriodSec.HasValue)
        {
            double tMax = Math.Max(global.FundamentalTx_Sec, global.FundamentalTy_Sec);
            double limT = profile.MaxFundamentalPeriodSec.Value;
            checks.Add(new("PERIOD_MAX_CAP", "Fundamental Period", "Max Fundamental Period T1", j, profile.ModalClause,
                tMax, limT, "s", tMax / limT, tMax <= limT + 1e-9, tMax <= limT + 1e-9 ? "PASS" : "FAIL",
                $"Tx={global.FundamentalTx_Sec:F3}s, Ty={global.FundamentalTy_Sec:F3}s"));

            if (j == TallCodeJurisdiction.Indian_IS16700 && global.TotalHeightM > 50.0)
            {
                double is16700Cap = global.StructuralSystem == TallStructuralSystem.RcMomentFrame
                    ? 0.0644 * Math.Pow(global.TotalHeightM, 0.90)
                    : 0.0672 * Math.Pow(global.TotalHeightM, 0.75);
                checks.Add(new("PERIOD_IS16700_CAP", "Fundamental Period", "IS 16700 Tall Upper Period", j,
                    "IS 16700:2023 Cl. 5.5.2 (0.0644*H^0.9 MRF / 0.0672*H^0.75 Wall/Dual)",
                    tMax, is16700Cap, "s", tMax / is16700Cap, tMax <= is16700Cap + 1e-9,
                    tMax <= is16700Cap + 1e-9 ? "PASS" : "REVIEW_CAP"));
            }
        }

        if (profile.MinPeriodSeparationRatio.HasValue && global.FundamentalTx_Sec > 0 && global.FundamentalTy_Sec > 0)
        {
            double sep = Math.Abs(global.FundamentalTx_Sec - global.FundamentalTy_Sec) / Math.Max(global.FundamentalTx_Sec, global.FundamentalTy_Sec);
            double minSep = profile.MinPeriodSeparationRatio.Value;
            checks.Add(new("PERIOD_SEPARATION", "Fundamental Period", "Orthogonal Separation |Tx-Ty|/Tmax", j, profile.ModalClause,
                sep * 100.0, minSep * 100.0, "%", minSep / Math.Max(sep, 1e-9),
                sep >= minSep - 1e-9, sep >= minSep - 1e-9 ? "PASS" : "REVIEW_CLOSE_MODES"));
        }

        if (profile.MaxTorsionToTransPeriodRatio.HasValue && global.FundamentalTorsion_Sec.HasValue)
        {
            double tMinTrans = Math.Max(1e-6, Math.Min(global.FundamentalTx_Sec, global.FundamentalTy_Sec));
            double ratioT = global.FundamentalTorsion_Sec.Value / tMinTrans;
            double lim = profile.MaxTorsionToTransPeriodRatio.Value;
            bool ok = !global.FirstTwoModesContainTorsion && ratioT <= lim + 1e-9;
            checks.Add(new("MODAL_TORSION_PERIOD", "Torsional Mode Check", "T_theta / min(Tx, Ty)", j, profile.ModalClause,
                ratioT, lim, "ratio", ratioT / lim, ok, ok ? "PASS" : "FAIL",
                $"T_theta={global.FundamentalTorsion_Sec:F3}s, First2Torsional={global.FirstTwoModesContainTorsion}"));
        }

        // ---------------------------------------------------------------------
        // 3. Base Shear Scaling & Minimum Base Shear Ratio
        // ---------------------------------------------------------------------
        double scaleX = global.DynamicBaseShearX_KN > 1e-6
            ? Math.Max(1.0, (profile.DynamicToStaticBaseShearTarget * global.StaticBaseShearX_KN) / global.DynamicBaseShearX_KN)
            : 1.0;
        double scaleY = global.DynamicBaseShearY_KN > 1e-6
            ? Math.Max(1.0, (profile.DynamicToStaticBaseShearTarget * global.StaticBaseShearY_KN) / global.DynamicBaseShearY_KN)
            : 1.0;

        checks.Add(new("BASE_SHEAR_SCALE_X", "Base Shear Scaling", "Direction X Scale Factor", j, profile.BaseShearClause,
            scaleX, 1.0, "factor", scaleX, true, scaleX > 1.0001 ? $"SCALE_BY_{scaleX:F3}" : "NO_SCALING_NEEDED",
            $"Vstat={global.StaticBaseShearX_KN:F1} kN, Vdyn={global.DynamicBaseShearX_KN:F1} kN"));
        checks.Add(new("BASE_SHEAR_SCALE_Y", "Base Shear Scaling", "Direction Y Scale Factor", j, profile.BaseShearClause,
            scaleY, 1.0, "factor", scaleY, true, scaleY > 1.0001 ? $"SCALE_BY_{scaleY:F3}" : "NO_SCALING_NEEDED",
            $"Vstat={global.StaticBaseShearY_KN:F1} kN, Vdyn={global.DynamicBaseShearY_KN:F1} kN"));

        if (j == TallCodeJurisdiction.Indian_IS16700 && global.SeismicWeightW_KN > 0)
        {
            double minVbRatio = global.IndianZone.Trim().ToUpperInvariant() switch
            {
                "II" => 0.007, "III" => 0.011, "IV" => 0.016, "V" => 0.024, _ => 0.011
            };
            double actualVbRatio = Math.Min(global.DynamicBaseShearX_KN * scaleX, global.DynamicBaseShearY_KN * scaleY) / global.SeismicWeightW_KN;
            checks.Add(new("BASE_SHEAR_MIN_IS1893", "Base Shear Minimum", $"Min VB/W (Zone {global.IndianZone})", j,
                "IS 1893 (Part 1):2016 Table 7 Minimum Design Base Shear",
                actualVbRatio * 100.0, minVbRatio * 100.0, "%W", minVbRatio / Math.Max(actualVbRatio, 1e-9),
                actualVbRatio >= minVbRatio - 1e-9, actualVbRatio >= minVbRatio - 1e-9 ? "PASS" : "FAIL"));
        }

        // ---------------------------------------------------------------------
        // 4. Overturning Stability & RC Wall Plan Density & Roof Wind Deflection
        // ---------------------------------------------------------------------
        if (global.StabilizingMomentGravity_KNm > 0 && global.OverturningMomentSeismic_KNm > 0)
        {
            double fosEq = global.StabilizingMomentGravity_KNm / global.OverturningMomentSeismic_KNm;
            checks.Add(new("OT_FOS_SEISMIC", "Overturning Stability", "Seismic Overturning FOS", j, profile.GeometryClause,
                fosEq, profile.MinOverturningFos, "FOS", profile.MinOverturningFos / Math.Max(fosEq, 1e-9),
                fosEq >= profile.MinOverturningFos - 1e-9, fosEq >= profile.MinOverturningFos - 1e-9 ? "PASS" : "FAIL",
                $"Mstab={global.StabilizingMomentGravity_KNm:F0}, Mot={global.OverturningMomentSeismic_KNm:F0} kNm"));
        }
        if (global.StabilizingMomentGravity_KNm > 0 && global.OverturningMomentWind_KNm > 0)
        {
            double fosW = global.StabilizingMomentGravity_KNm / global.OverturningMomentWind_KNm;
            checks.Add(new("OT_FOS_WIND", "Overturning Stability", "Wind Overturning FOS", j, profile.GeometryClause,
                fosW, profile.MinOverturningFos, "FOS", profile.MinOverturningFos / Math.Max(fosW, 1e-9),
                fosW >= profile.MinOverturningFos - 1e-9, fosW >= profile.MinOverturningFos - 1e-9 ? "PASS" : "FAIL",
                $"Mstab={global.StabilizingMomentGravity_KNm:F0}, Mot={global.OverturningMomentWind_KNm:F0} kNm"));
        }
        if (global.TotalHeightM > 0 && (global.WindRoofDispX_M > 0 || global.WindRoofDispY_M > 0))
        {
            double roofRatio = Math.Max(global.WindRoofDispX_M, global.WindRoofDispY_M) / global.TotalHeightM;
            checks.Add(new("WIND_ROOF_DEFLECTION", "Wind Serviceability", "Roof Deflection Delta/H", j, profile.WindDriftClause,
                roofRatio, profile.WindRoofDriftLimit, "rad", roofRatio / profile.WindRoofDriftLimit,
                roofRatio <= profile.WindRoofDriftLimit + 1e-9, roofRatio <= profile.WindRoofDriftLimit + 1e-9 ? "PASS" : "FAIL",
                $"ux={global.WindRoofDispX_M * 1000:F1} mm, uy={global.WindRoofDispY_M * 1000:F1} mm"));
        }
        if (profile.MinWallDensityPercent.HasValue && global.FloorAreaM2 > 0)
        {
            double wxPct = 100.0 * global.WallAreaX_M2 / global.FloorAreaM2;
            double wyPct = 100.0 * global.WallAreaY_M2 / global.FloorAreaM2;
            double req = profile.MinWallDensityPercent.Value;
            checks.Add(new("WALL_DENSITY_X", "Wall Plan Density", "RC Wall Area Ratio X", j,
                "IS 16700:2023 Cl. 6.1 (Minimum RC structural wall plan density >= 2.0%)",
                wxPct, req, "%", req / Math.Max(wxPct, 1e-9), wxPct >= req - 1e-9, wxPct >= req - 1e-9 ? "PASS" : "REVIEW_LOW_WALLS"));
            checks.Add(new("WALL_DENSITY_Y", "Wall Plan Density", "RC Wall Area Ratio Y", j,
                "IS 16700:2023 Cl. 6.1 (Minimum RC structural wall plan density >= 2.0%)",
                wyPct, req, "%", req / Math.Max(wyPct, 1e-9), wyPct >= req - 1e-9, wyPct >= req - 1e-9 ? "PASS" : "REVIEW_LOW_WALLS"));
        }

        // ---------------------------------------------------------------------
        // 5. Per-Storey Drift (Seismic & Wind), Torsion, P-Delta & Soft-Storey
        // ---------------------------------------------------------------------
        var ordered = stories.OrderBy(s => s.ElevationM).ToList();
        var kxList = new List<double>();
        var kyList = new List<double>();

        foreach (var st in ordered)
        {
            double dSeisX = st.SeismicElasticDriftX * profile.SeismicDriftAmplification;
            double dSeisY = st.SeismicElasticDriftY * profile.SeismicDriftAmplification;
            double dSeis = Math.Max(dSeisX, dSeisY);
            checks.Add(new($"DRIFT_EQ_{st.StoryName}", "Seismic Drift", $"{st.StoryName} Max(X,Y)", j, profile.SeismicDriftClause,
                dSeis, profile.SeismicDriftLimit, "rad", dSeis / profile.SeismicDriftLimit,
                dSeis <= profile.SeismicDriftLimit + 1e-9, dSeis <= profile.SeismicDriftLimit + 1e-9 ? "PASS" : "FAIL",
                $"X={dSeisX:F5}, Y={dSeisY:F5}, Amp={profile.SeismicDriftAmplification:F2}"));

            if (st.WindElasticDriftX > 0 || st.WindElasticDriftY > 0)
            {
                double dWind = Math.Max(st.WindElasticDriftX, st.WindElasticDriftY);
                checks.Add(new($"DRIFT_WIND_{st.StoryName}", "Wind Drift", $"{st.StoryName} Max(X,Y)", j, profile.WindDriftClause,
                    dWind, profile.WindStoryDriftLimit, "rad", dWind / profile.WindStoryDriftLimit,
                    dWind <= profile.WindStoryDriftLimit + 1e-9, dWind <= profile.WindStoryDriftLimit + 1e-9 ? "PASS" : "FAIL"));
            }

            // Torsional irregularity using jurisdiction-exact definition
            double torX = ComputeTorsionRatio(st.EdgeDispMaxX_M, st.EdgeDispMinX_M, profile.TorsionUsesMaxOverMin);
            double torY = ComputeTorsionRatio(st.EdgeDispMaxY_M, st.EdgeDispMinY_M, profile.TorsionUsesMaxOverMin);
            double tor = Math.Max(torX, torY);
            bool periodIrreg = j == TallCodeJurisdiction.Indian_IS16700 &&
                               global.FundamentalTorsion_Sec.HasValue &&
                               global.FundamentalTorsion_Sec.Value > Math.Max(global.FundamentalTx_Sec, global.FundamentalTy_Sec);
            bool torPass = tor <= profile.TorsionIrregularityLimit + 1e-9 && !periodIrreg;
            string torStatus = torPass ? "REGULAR"
                : periodIrreg ? "IRREGULAR_TORSION_PERIOD"
                : tor > profile.TorsionExtremeLimit ? "EXTREME_IRREGULAR" : "TORSIONAL_IRREGULAR";
            checks.Add(new($"TORSION_{st.StoryName}", "Torsional Regularity", $"{st.StoryName} Max(X,Y)", j, profile.TorsionClause,
                tor, profile.TorsionIrregularityLimit, "ratio", tor / profile.TorsionIrregularityLimit,
                torPass, torStatus, $"X={torX:F3}, Y={torY:F3}"));

            // P-Delta stability coefficient theta using jurisdiction-exact ULS drift factor
            double thetaX = st.StoryShearSeismicX_KN > 1e-6
                ? (st.CumulativeGravityP_KN * (st.SeismicElasticDriftX * profile.PDeltaDriftFactor)) / st.StoryShearSeismicX_KN
                : 0.0;
            double thetaY = st.StoryShearSeismicY_KN > 1e-6
                ? (st.CumulativeGravityP_KN * (st.SeismicElasticDriftY * profile.PDeltaDriftFactor)) / st.StoryShearSeismicY_KN
                : 0.0;
            double theta = Math.Max(thetaX, thetaY);
            bool pdPass = theta <= profile.PDeltaMaxLimit + 1e-9;
            string pdStatus = !pdPass ? "FAIL_UNSTABLE"
                : theta <= profile.PDeltaNoAmpLimit + 1e-9 ? "PASS_NO_AMP"
                : $"PASS_AMPLIFY_{1.0 / (1.0 - theta):F2}x";
            checks.Add(new($"PDELTA_{st.StoryName}", "P-Delta Stability", st.StoryName, j, profile.PDeltaClause,
                theta, profile.PDeltaMaxLimit, "theta", theta / profile.PDeltaMaxLimit, pdPass, pdStatus,
                $"thetaX={thetaX:F4}, thetaY={thetaY:F4}"));

            kxList.Add(st.SeismicElasticDriftX > 1e-9 ? st.StoryShearSeismicX_KN / (st.SeismicElasticDriftX * st.HeightM) : double.PositiveInfinity);
            kyList.Add(st.SeismicElasticDriftY > 1e-9 ? st.StoryShearSeismicY_KN / (st.SeismicElasticDriftY * st.HeightM) : double.PositiveInfinity);
        }

        // Soft-storey stiffness comparison against storey above
        for (int i = 0; i < ordered.Count - 1; i++)
        {
            double rx = (double.IsFinite(kxList[i]) && double.IsFinite(kxList[i + 1]) && kxList[i + 1] > 1e-9) ? kxList[i] / kxList[i + 1] : 1.0;
            double ry = (double.IsFinite(kyList[i]) && double.IsFinite(kyList[i + 1]) && kyList[i + 1] > 1e-9) ? kyList[i] / kyList[i + 1] : 1.0;
            double rMin = Math.Min(rx, ry);
            bool ok = rMin >= profile.SoftStoreyRatioLimit - 1e-9;
            checks.Add(new($"SOFT_STOREY_{ordered[i].StoryName}", "Soft-Storey Stiffness", ordered[i].StoryName, j, profile.SoftStoreyClause,
                rMin, profile.SoftStoreyRatioLimit, "Ki/Kabove", profile.SoftStoreyRatioLimit / Math.Max(rMin, 1e-9),
                ok, ok ? "REGULAR" : "SOFT_STOREY", $"Kx/Ka={rx:F3}, Ky/Ka={ry:F3}"));
        }

        // ---------------------------------------------------------------------
        // 6. RC Member Strength, Ductility, SCWB & Differential Shortening Checks
        // ---------------------------------------------------------------------
        if (members is not null)
            EvaluateMemberChecks(profile, members, checks);

        return new TallBuildingAuditReport(
            profile,
            global.BuildingTitle,
            DateTimeOffset.UtcNow,
            checks,
            scaleX,
            scaleY,
            checks.All(c => c.Passed));
    }

    private static double ComputeTorsionRatio(double maxDisp, double minDisp, bool maxOverMin)
    {
        double hi = Math.Max(Math.Abs(maxDisp), Math.Abs(minDisp));
        double lo = Math.Min(Math.Abs(maxDisp), Math.Abs(minDisp));
        if (hi < 1e-9) return 1.0;
        if (maxOverMin) return lo > 1e-9 ? hi / lo : 99.0;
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
        sb.AppendLine($"<b>Summary:</b> <b>{report.PassedCount} / {report.Checks.Count} checks passed</b> | Base shear scales: X={report.BaseShearScaleX:F3}, Y={report.BaseShearScaleY:F3} | Generated UTC: {report.GeneratedAtUtc:O}");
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
