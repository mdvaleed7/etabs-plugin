using CSiNET8PluginExample1;

internal static class TallBuildingChecks
{
    internal static void Run()
    {
        static void Verify(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException($"Tall building check failed • {name}");
        }

        static TallCheckItem Find(TallBuildingAuditReport r, string id) =>
            r.Checks.Single(c => c.CheckId == id);

        var inProfile = TallCodeProfile.IndianStandards("III", TallStructuralSystem.RcStructuralWallOrDual);
        var usProfile = TallCodeProfile.UsAciAsceStandards(cd: 5.5, importanceIe: 1.0, driftLimit: 0.020);
        var ecProfile = TallCodeProfile.EurocodeStandards(behaviourFactorQ: 3.9, driftReductionNu: 0.50, damageDriftLimit: 0.005);

        // 1. Strict jurisdiction isolation guard (NEVER mix Indian, US, Eurocode)
        TallCodeProfile.EnsureSingleJurisdiction(inProfile);
        TallCodeProfile.EnsureSingleJurisdiction(usProfile);
        TallCodeProfile.EnsureSingleJurisdiction(ecProfile);
        foreach (var pair in new[] { (inProfile, usProfile), (inProfile, ecProfile), (usProfile, ecProfile) })
        {
            bool rejected = false;
            try { TallCodeProfile.EnsureSingleJurisdiction(pair.Item1, pair.Item2); }
            catch (InvalidOperationException) { rejected = true; }
            Verify(rejected, $"Mixed jurisdiction {pair.Item1.Jurisdiction} + {pair.Item2.Jurisdiction} must be rejected");
        }

        // 2. IS 16700:2023 Zone/System slenderness caps
        Verify(TallCodeProfile.IndianStandards("III", TallStructuralSystem.RcStructuralWallOrDual).MaxSlendernessHOverB == 9.0 &&
               TallCodeProfile.IndianStandards("IV", TallStructuralSystem.RcStructuralWallOrDual).MaxSlendernessHOverB == 8.0 &&
               TallCodeProfile.IndianStandards("V", TallStructuralSystem.RcStructuralWallOrDual).MaxSlendernessHOverB == 6.0 &&
               TallCodeProfile.IndianStandards("III", TallStructuralSystem.RcMomentFrame).MaxSlendernessHOverB == 5.0 &&
               TallCodeProfile.IndianStandards("IV", TallStructuralSystem.RcMomentFrame).MaxSlendernessHOverB == 4.0 &&
               TallCodeProfile.IndianStandards("II").MinWallDensityPercent is null &&
               TallCodeProfile.IndianStandards("III").MinWallDensityPercent == 2.0,
               "IS 16700:2023 Table 2 slenderness & wall density caps");

        // 3. Shared tall-building benchmark dataset evaluated under all 3 isolated jurisdictions
        //    Elastic drift = 0.0028:
        //      - Indian (amp=1.0, lim=0.004): 0.0028 <= 0.004 -> PASS (ratio 0.700)
        //      - US     (amp=5.5, lim=0.020): 0.0154 <= 0.020 -> PASS (ratio 0.770)
        //      - EC8    (amp=1.95,lim=0.005): 0.00546 > 0.005 -> FAIL (ratio 1.092)
        //    Plan Lx=45, Ly=10 -> L/B = 4.5: PASS in IS/US (<=5.0), REVIEW_IRREGULAR in EC8 (<=4.0)
        //    Vstat=4000, Vdyn=3600 (90%): Scale=1.111 in IS/US (100%), Scale=1.000 in EC8 (85%)
        var global = new TallGlobalInput(
            BuildingTitle: "Tower <A & B>",
            TotalHeightM: 64.0,
            PlanDimX_M: 45.0,
            PlanDimY_M: 10.0,
            FloorAreaM2: 450.0,
            WallAreaX_M2: 11.25, // 2.5%
            WallAreaY_M2: 10.80, // 2.4%
            FundamentalTx_Sec: 2.00,
            FundamentalTy_Sec: 1.70,
            FundamentalTorsion_Sec: 1.40,
            FirstTwoModesContainTorsion: false,
            TotalModalMassUX: 0.94,
            TotalModalMassUY: 0.92,
            FirstThreeModesUX: 0.70,
            FirstThreeModesUY: 0.68,
            SeismicWeightW_KN: 180000.0,
            StaticBaseShearX_KN: 4000.0,
            DynamicBaseShearX_KN: 3600.0,
            StaticBaseShearY_KN: 4200.0,
            DynamicBaseShearY_KN: 4300.0,
            WindBaseShearX_KN: 2500.0,
            WindBaseShearY_KN: 2800.0,
            WindRoofDispX_M: 0.110, // 0.11/64 = 1/581.8 <= 1/500 PASS
            WindRoofDispY_M: 0.100,
            OverturningMomentSeismic_KNm: 160000.0,
            OverturningMomentWind_KNm: 110000.0,
            StabilizingMomentGravity_KNm: 900000.0, // FOS EQ = 5.625 >= 1.50
            IndianZone: "III",
            StructuralSystem: TallStructuralSystem.RcStructuralWallOrDual);

        TallStoryData[] stories =
        [
            new("L01", 4.0, 4.0, 0.0020, 0.0018, 0.0015, 0.0014, 0.065, 0.045, 0.060, 0.050, 4000, 4200, 180000),
            new("L10", 36.0, 3.2, 0.0028, 0.0024, 0.0018, 0.0016, 0.098, 0.082, 0.090, 0.078, 3000, 3150,  90000)
        ];

        var members = new TallMemberChecksInput(
            FckOrFc_MPa: 40.0, Fy_MPa: 500.0, FyTie_MPa: 500.0,
            BeamId: "B1", BeamWidthMm: 350, BeamDepthMm: 650, BeamEffDepthMm: 600,
            BeamMuKNm: 320, BeamVuKN: 220, BeamAsProvMm2: 1885, BeamAsvOverSv_Mm2PerMm: 1.57,
            ColId: "C1", ColBMm: 800, ColHMm: 800, ColClearCoverMm: 40,
            ColPuKN: 9500, // Pu/(fck*Ag) = 9500e3 / (40 * 640000) = 0.3711 -> PASS IS (<=0.40), FAIL ACI (<=0.35), EC vd = 9500e3/(22.667*640000)=0.6549 -> FAIL EC (<=0.65)
            ColMuxKNm: 450, ColMuyKNm: 320,
            ColAsProvMm2: 12800, ColTieAshOverS_Mm2PerMm: 6.50, ColTiePitchMm: 100, ColMainBarDiaMm: 25,
            JointSumBeamMomentCapKNm: 1500,
            WallId: "W1", WallLwMm: 6000, WallTwMm: 350, WallHwMm: 64000,
            WallPuKN: 18000, WallVuKN: 2600, WallMuKNm: 30000, // sigmaMax = 8.57 + 14.29 = 22.86 > 0.2*40 = 8.0 -> BOUNDARY_ELEMENT_REQUIRED
            WallRhoV: 0.008, WallRhoH: 0.005,
            ShorteningStack1Mm: 24.0, ShorteningStack2Mm: 12.0, ShorteningBaySpanM: 6.0); // diff=12mm / 6000mm = 0.002 = 1/500 PASS

        var rIn = TallBuildingAutomationEngine.Evaluate(inProfile, global, stories, members);
        var rUs = TallBuildingAutomationEngine.Evaluate(usProfile, global, stories, members);
        var rEc = TallBuildingAutomationEngine.Evaluate(ecProfile, global, stories, members);

        // Drift differentiation across the 3 codes
        var drIn = Find(rIn, "DRIFT_EQ_L10");
        var drUs = Find(rUs, "DRIFT_EQ_L10");
        var drEc = Find(rEc, "DRIFT_EQ_L10");
        Verify(Math.Abs(drIn.Demand - 0.0028) < 1e-9 && drIn.Passed &&
               Math.Abs(drUs.Demand - 0.0154) < 1e-9 && drUs.Passed &&
               Math.Abs(drEc.Demand - 0.00546) < 1e-9 && !drEc.Passed,
               $"Multi-code drift amplification mismatch: IN={drIn.Demand}, US={drUs.Demand}, EC={drEc.Demand}");

        // Plan aspect ratio L/B = 4.5: PASS in IS/US, REVIEW_IRREGULAR in EC8
        Verify(Find(rIn, "GEOM_PLAN_ASPECT").Passed &&
               Find(rUs, "GEOM_PLAN_ASPECT").Passed &&
               !Find(rEc, "GEOM_PLAN_ASPECT").Passed &&
               Find(rEc, "GEOM_PLAN_ASPECT").Status == "REVIEW_IRREGULAR",
               "Plan aspect ratio L/B = 4.5 code differentiation");

        // Base shear scaling: 100% IS/US -> 1.1111, 85% EC8 -> 1.000
        Verify(Math.Abs(rIn.BaseShearScaleX - (4000.0 / 3600.0)) < 1e-9 &&
               Math.Abs(rUs.BaseShearScaleX - (4000.0 / 3600.0)) < 1e-9 &&
               Math.Abs(rEc.BaseShearScaleX - 1.0) < 1e-9 &&
               Math.Abs(rIn.BaseShearScaleY - 1.0) < 1e-9,
               $"Base shear scaling mismatch: IN={rIn.BaseShearScaleX}, US={rUs.BaseShearScaleX}, EC={rEc.BaseShearScaleX}");

        // Torsion definition: L01 EdgeMax=0.065, EdgeMin=0.045 -> IS max/min = 1.4444 (<=1.50), US/EC max/avg = 1.1818 (<=1.20)
        var tIn = Find(rIn, "TORSION_L01");
        var tUs = Find(rUs, "TORSION_L01");
        Verify(Math.Abs(tIn.Demand - (0.065 / 0.045)) < 1e-9 && tIn.Passed &&
               Math.Abs(tUs.Demand - (0.065 / 0.055)) < 1e-9 && tUs.Passed,
               $"Torsion definition mismatch: IS={tIn.Demand:F4}, US={tUs.Demand:F4}");

        // IS 1893 Table 5 torsional-period OR-condition: T_theta > max(Tx, Ty) flags irregularity even when edge ratio = 1.0
        var torsionPeriodFail = TallBuildingAutomationEngine.Evaluate(
            inProfile, global with { FundamentalTorsion_Sec = 2.15 }, [stories[0] with { EdgeDispMaxX_M = 0.05, EdgeDispMinX_M = 0.05, EdgeDispMaxY_M = 0.05, EdgeDispMinY_M = 0.05 }]);
        Verify(!Find(torsionPeriodFail, "TORSION_L01").Passed &&
               Find(torsionPeriodFail, "TORSION_L01").Status == "IRREGULAR_TORSION_PERIOD" &&
               !Find(torsionPeriodFail, "MODAL_TORSION_PERIOD").Passed,
               "IS 1893 Table 5 torsional period irregularity trigger");

        // Column axial stress cap differentiation: Pu=9500, fck=40, 800x800 -> 0.3711 (PASS IS <=0.40, FAIL ACI <=0.35, FAIL EC vd=0.6549 > 0.65)
        Verify(Find(rIn, "COL_AXIAL_CAP_C1").Passed &&
               !Find(rUs, "COL_AXIAL_CAP_C1").Passed &&
               !Find(rEc, "COL_AXIAL_CAP_C1").Passed,
               $"Column axial stress cap code differentiation failed: IN={Find(rIn, "COL_AXIAL_CAP_C1").Demand:F4}, US={Find(rUs, "COL_AXIAL_CAP_C1").Demand:F4}, EC={Find(rEc, "COL_AXIAL_CAP_C1").Demand:F4}");

        // IS 16700:2023 Tall Period Cap: 0.0672 * 64^0.75 = 1.5206 s (< Tx = 2.00 -> REVIEW_CAP)
        var capIn = Find(rIn, "PERIOD_IS16700_CAP");
        Verify(Math.Abs(capIn.LimitOrCapacity - 0.0672 * Math.Pow(64.0, 0.75)) < 1e-9 && !capIn.Passed && capIn.Status == "REVIEW_CAP",
               "IS 16700 Cl. 5.5.2 tall building upper period cap");

        // IS 1893 Table 7 Min VB/W (Zone III = 1.1%), Wall Density (>= 2.0%), Overturning FOS (>= 1.50)
        Verify(Find(rIn, "BASE_SHEAR_MIN_IS1893").Passed &&
               Find(rIn, "WALL_DENSITY_X").Passed &&
               Find(rIn, "WALL_DENSITY_Y").Passed &&
               Find(rIn, "OT_FOS_SEISMIC").Passed &&
               Find(rIn, "OT_FOS_WIND").Passed,
               "IS 1893 Table 7 min VB/W, wall density and overturning FOS");

        // P-Delta verification:
        //   L01: P=180000, V=4000, d_el=0.0020:
        //     - IS 16700: theta = 180000 * 0.0020 / 4000 = 0.090 <= 0.10 (PASS_NO_AMP)
        //     - ASCE 7-22: theta = P*(Cd*d_el/Ie)/(V*Cd/Ie) = 0.090 <= theta_max = 0.5/5.5 = 0.0909 (PASS_NO_AMP)
        //     - EC8 Eq. 4.28 (dr = q*d_re WITHOUT SLS nu): theta = 180000 * (3.9*0.0020) / 4000 = 0.351 > 0.20 (FAIL_UNSTABLE)
        //   And at d_el=0.0010, EC8 gives theta = 180000 * 0.0039 / 4000 = 0.1755 -> PASS_AMPLIFY_1.21x!
        var pdIn = Find(rIn, "PDELTA_L01");
        var pdUs = Find(rUs, "PDELTA_L01");
        var pdEc = Find(rEc, "PDELTA_L01");
        var rEcAmp = TallBuildingAutomationEngine.Evaluate(ecProfile, global, [stories[0] with { SeismicElasticDriftX = 0.0010, SeismicElasticDriftY = 0.0009 }]);
        var pdEcAmp = Find(rEcAmp, "PDELTA_L01");
        var rUsUnstable = TallBuildingAutomationEngine.Evaluate(usProfile, global, [stories[0] with { SeismicElasticDriftX = 0.00215 }]); // theta = 0.09675 > 0.0909 (< 0.10!)
        var pdUsUnstable = Find(rUsUnstable, "PDELTA_L01");
        Verify(Math.Abs(pdIn.Demand - 0.090) < 1e-9 && pdIn.Status == "PASS_NO_AMP" &&
               Math.Abs(pdUs.Demand - 0.090) < 1e-9 && pdUs.Passed &&
               !pdUsUnstable.Passed && pdUsUnstable.Status == "FAIL_UNSTABLE" &&
               Math.Abs(pdEc.Demand - 0.351) < 1e-9 && !pdEc.Passed && pdEc.Status == "FAIL_UNSTABLE" &&
               Math.Abs(pdEcAmp.Demand - 0.1755) < 1e-9 && pdEcAmp.Passed && pdEcAmp.Status.StartsWith("PASS_AMPLIFY_"),
               $"P-Delta calculation mismatch: IN={pdIn.Demand:F4}, US={pdUs.Demand:F4}, USUnstable={pdUsUnstable.Status}, EC={pdEc.Demand:F4} ({pdEc.Status}), ECAmp={pdEcAmp.Demand:F4} ({pdEcAmp.Status})");

        // SCWB verification: Verify exact thresholds 1.40 (IS), 1.20 (ACI), 1.30 (EC8)
        Verify(Find(rIn, "SCWB_C1").LimitOrCapacity == 1.40 &&
               Find(rUs, "SCWB_C1").LimitOrCapacity == 1.20 &&
               Find(rEc, "SCWB_C1").LimitOrCapacity == 1.30,
               "SCWB minimum ratio limits across IS/ACI/EC8");

        // Shear Wall Boundary Element Trigger (sigmaMax = 22.86 > 8.0 MPa) & Differential Shortening Tilt (12/6000 = 0.002 PASS; 15/6000 = 0.0025 FAIL)
        Verify(Find(rIn, "WALL_BE_W1").Status == "BOUNDARY_ELEMENT_REQUIRED" &&
               Find(rUs, "WALL_BE_W1").Status == "BOUNDARY_ELEMENT_REQUIRED" &&
               Find(rIn, "DIFF_SHORTENING").Passed,
               "Wall boundary trigger and differential shortening boundary check");
        var badShortening = TallBuildingAutomationEngine.Evaluate(inProfile, global, stories, members with { ShorteningStack1Mm = 28.0 });
        Verify(!Find(badShortening, "DIFF_SHORTENING").Passed, "Excessive differential shortening must FAIL");

        // 4. DataTable & HTML Audit Report export verification (HTML escaping + strict zero cross-jurisdiction leakage)
        var dtUs = TallBuildingAutomationEngine.ToDataTable(rUs);
        Verify(dtUs.Rows.Count == rUs.Checks.Count && dtUs.Columns.Count == 11, "ToDataTable structure");

        string htmlIn = TallBuildingAutomationEngine.BuildHtmlReport(rIn);
        string htmlUs = TallBuildingAutomationEngine.BuildHtmlReport(rUs);
        string htmlEc = TallBuildingAutomationEngine.BuildHtmlReport(rEc);
        Verify(htmlUs.Contains("Tower &lt;A &amp; B&gt;") &&
               htmlUs.Contains("ACI 318-19") && !htmlUs.Contains("IS 16700") && !htmlUs.Contains("EN 1998") &&
               htmlIn.Contains("IS 16700:2023") && !htmlIn.Contains("ACI 318") && !htmlIn.Contains("EN 1998") &&
               htmlEc.Contains("EN 1998-1") && !htmlEc.Contains("IS 16700") && !htmlEc.Contains("ACI 318"),
               "HTML report escaping and strict jurisdiction isolation");

        Console.WriteLine($"Tall building multi-jurisdiction checks OK (IS={rIn.Checks.Count}, US={rUs.Checks.Count}, EC={rEc.Checks.Count} checks verified).");
    }
}
