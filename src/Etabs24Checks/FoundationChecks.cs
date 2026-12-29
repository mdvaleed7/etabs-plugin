using System.Text.Json;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.FoundationDemandEngine;

internal static class FoundationChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Must(bool cond, string label)
        {
            if (!cond) throw new InvalidOperationException("FAIL: " + label);
            checks++;
            Console.WriteLine("OK " + label);
        }
        void Near(double actual, double expected, double tol, string label)
        {
            if (!double.IsFinite(actual) || Math.Abs(actual - expected) > tol)
                throw new InvalidOperationException($"FAIL {label}: actual={actual:G9}, expected={expected:G9}, tol={tol:G4}");
            checks++;
            Console.WriteLine($"OK {label} ({actual:F4} vs {expected:F4})");
        }

        // BM-F1: Concentric isolated footing — exact bearing & 2x2 Gauss closure
        var fIs = new FootingScreeningInput("J1", FoundationCode.IS456_2000_IS1904,
            LengthXM: 2.5, WidthYM: 2.5, ThicknessM: 0.55, DepthOfFoundationM: 1.5,
            ColumnXM: 0.45, ColumnYM: 0.45, ClearCoverM: 0.05,
            ConcreteStrengthMpa: 25, SteelYieldMpa: 500,
            GrossAllowableBearingKpa: 220, GrossBearingConfirmed: true,
            ConcreteDensityKnM3: 25, SoilDensityKnM3: 18, FrictionMu: 0.45, SubgradeModulusKnM3: 25000);
        // Area = 6.25 m^2, Overburden = 6.25 * 1.5 * 0.5 * (25+18) = 201.5625 kN
        var rConc = new SignedReaction("J1", "SLS_DL_LL", LimitState.Service, 0, 0, 950, 0, 0, 0, "Single Value", 0, "J1", true, true);
        var bpConc = ComputeRigidBasePressure(rConc, fIs);
        double expectedQConc = (950.0 + 201.5625) / 6.25; // 184.25 kPa
        Near(bpConc.DirectKpa, expectedQConc, 1e-6, "BM-F1 concentric direct bearing pressure");
        Near(bpConc.MaxKpa, expectedQConc, 1e-6, "BM-F1 concentric q_max == q_direct");
        Near(bpConc.MinKpa, expectedQConc, 1e-6, "BM-F1 concentric q_min == q_direct");
        Must(Math.Abs(bpConc.VerticalResidualKn) < 1e-9 && Math.Abs(bpConc.MomentXResidualKnM) < 1e-9 && Math.Abs(bpConc.MomentYResidualKnM) < 1e-9,
            "BM-F1 2x2 Gauss quadrature equilibrium residual < 1e-9");

        // BM-F2: Biaxial eccentricity + base shear moment transfer (Mx_base = Mx - Fy*Df, My_base = My + Fx*Df)
        var rBiax = new SignedReaction("J1", "SLS_EQX", LimitState.Service, 40, -30, 900, 60, 80, 0, "Single Value", 0, "J1", true, true);
        var bpBiax = ComputeRigidBasePressure(rBiax, fIs);
        // Mx_base = 60 - (-30)*1.5 = 105 kNm; My_base = 80 + 40*1.5 = 140 kNm
        // Z = 2.5^3 / 6 = 2.60416667 m^3; totalN = 900 + 201.5625 = 1101.5625 kN; q0 = 176.25 kPa
        double z = Math.Pow(2.5, 3) / 6.0;
        double expMax = 1101.5625 / 6.25 + 140.0 / z + 105.0 / z; // 176.25 + 53.76 + 40.32 = 270.33 kPa
        double expMin = 1101.5625 / 6.25 - 140.0 / z - 105.0 / z; // 82.17 kPa
        Near(bpBiax.MxBaseKnM, 105.0, 1e-9, "BM-F2 base moment Mx transfer");
        Near(bpBiax.MyBaseKnM, 140.0, 1e-9, "BM-F2 base moment My transfer");
        Near(bpBiax.MaxKpa, expMax, 1e-6, "BM-F2 biaxial q_max");
        Near(bpBiax.MinKpa, expMin, 1e-6, "BM-F2 biaxial q_min");
        Must(!bpBiax.HasTension && !bpBiax.HasUplift, "BM-F2 full compression contact");
        Must(Math.Abs(bpBiax.VerticalResidualKn) < 1e-9 && Math.Abs(bpBiax.MomentXResidualKnM) < 1e-9 && Math.Abs(bpBiax.MomentYResidualKnM) < 1e-9,
            "BM-F2 biaxial Gauss equilibrium closure < 1e-9");

        // BM-F3: Partial contact / edge tension (q_min < 0 -> MUST FAIL, never PASS)
        var rTension = new SignedReaction("J1", "SLS_HIGH_M", LimitState.Service, 0, 0, 600, 0, 420, 0, "Single Value", 0, "J1", true, true);
        var bpTen = ComputeRigidBasePressure(rTension, fIs);
        Must(bpTen.MinKpa < 0 && bpTen.HasTension, "BM-F3 edge tension detected (q_min < 0)");
        var ulsOk = new SignedReaction("J1", "ULS_1", LimitState.Ultimate, 20, 10, 1350, 45, 55, 0, "Single Value", 0, "J1", true, true);
        var resTen = EvaluateIsolatedFooting(fIs, [rTension, ulsOk]);
        Must(resTen.OverallStatus == CheckStatus.Fail && resTen.Checks.Any(c => c.Name.Contains("Bearing") && c.Status == CheckStatus.Fail),
            "BM-F3 partial contact forces FAIL (never PASS)");

        // BM-F4: Uplift reaction (Fz <= 0 -> MUST FAIL, never masked by Math.Abs)
        var rUplift = new SignedReaction("J1", "SLS_UPLIFT", LimitState.Service, 10, 0, -120, 20, 10, 0, "Single Value", 0, "J1", true, true);
        var resUp = EvaluateIsolatedFooting(fIs, [rUplift, ulsOk]);
        Must(resUp.OverallStatus == CheckStatus.Fail && resUp.Warnings.Any(w => w.Contains("uplift", StringComparison.OrdinalIgnoreCase)),
            "BM-F4 uplift reaction forces FAIL and warning");

        // BM-F5: IS 456:2000 Table 19 tau_c exact SP 16 benchmarks
        Near(Is456TauC(0.15, 20), 0.28, 0.006, "BM-F5 IS 456 Table 19 M20 pt=0.15%");
        Near(Is456TauC(0.25, 25), 0.36, 0.006, "BM-F5 IS 456 Table 19 M25 pt=0.25%");
        Near(Is456TauC(0.50, 30), 0.50, 0.008, "BM-F5 IS 456 Table 19 M30 pt=0.50%");

        // BM-F6: IS 456:2000 complete concentric + mild biaxial footing PASS & ks punching symmetry (0.3x0.9 == 0.9x0.3)
        var slsPass = new SignedReaction("J1", "SLS_G", LimitState.Service, 18, 12, 850, 28, 34, 0, "Single Value", 0, "J1", true, true);
        var ulsPass = new SignedReaction("J1", "ULS_G", LimitState.Ultimate, 27, 18, 1275, 42, 51, 0, "Single Value", 0, "J1", true, true);
        var resIsPass = EvaluateIsolatedFooting(fIs, [slsPass, ulsPass]);
        Must(resIsPass.OverallStatus == CheckStatus.Pass, "BM-F6 IS 456:2000 isolated footing PASS");
        Must(resIsPass.Checks.Any(c => c.Name.Contains("Flexible Raft") && c.Status == CheckStatus.NotChecked),
            "BM-F6 flexible raft explicitly NOT CHECKED even when isolated checks pass");
        Must(resIsPass.Checks.Any(c => c.Name.Contains("Settlement") && c.Status == CheckStatus.NotChecked),
            "BM-F6 settlement & crack width explicitly NOT CHECKED");

        var rectA = fIs with { LengthXM = 3.0, WidthYM = 3.0, ColumnXM = 0.30, ColumnYM = 0.90 };
        var rectB = fIs with { LengthXM = 3.0, WidthYM = 3.0, ColumnXM = 0.90, ColumnYM = 0.30 };
        var pA = EvaluateIsolatedFooting(rectA, [rConc, new SignedReaction("J1", "ULS", LimitState.Ultimate, 0, 0, 1400, 0, 0, 0, "Single Value", 0, "J1", true, true)])
            .Checks.Single(c => c.Name.Contains("Punching"));
        var pB = EvaluateIsolatedFooting(rectB, [rConc, new SignedReaction("J1", "ULS", LimitState.Ultimate, 0, 0, 1400, 0, 0, 0, "Single Value", 0, "J1", true, true)])
            .Checks.Single(c => c.Name.Contains("Punching"));
        Near(pA.Utilization, pB.Utilization, 1e-9, "BM-F6 IS 456 punching ks symmetry for 0.3x0.9 vs 0.9x0.3");

        // BM-F7: Strictly isolated ACI 318-19 footing check (including Table 22.5.5.1(c) & 22.6.5.2 size effect lambda_s)
        var fAci = fIs with { Code = FoundationCode.ACI318_19, ConcreteStrengthMpa = 28, SteelYieldMpa = 420 };
        var resAci = EvaluateIsolatedFooting(fAci, [slsPass, ulsPass]);
        Must(resAci.OverallStatus == CheckStatus.Pass, "BM-F7 ACI 318-19 isolated footing PASS");
        var aciOw = resAci.Checks.Single(c => c.Name.Contains("One-Way Shear X"));
        var aciPunch = resAci.Checks.Single(c => c.Name.Contains("Punching"));
        Must(aciOw.Clause.Contains("ACI 318-19 Table 22.5.5.1(c)") && aciOw.Capacity.Contains("lam_s="),
            "BM-F7 ACI 318-19 one-way shear applies Table 22.5.5.1(c) size effect");
        Must(aciPunch.Clause.Contains("ACI 318-19 Table 22.6.5.2") && aciPunch.Notes.Contains("lam_s="),
            "BM-F7 ACI 318-19 punching shear applies Table 22.6.5.2 size effect");
        Must(!resAci.Checks.Any(c => c.Clause.Contains("IS 456")),
            "BM-F7 zero cross-code IS/ACI mixing");

        // BM-F8: Sliding & overturning stability (FAIL when FOS < 1.5, NOT APPLICABLE when H=0 / M=0)
        var resNoH = EvaluateIsolatedFooting(fIs, [rConc, ulsPass]);
        Must(resNoH.Checks.Single(c => c.Name.Contains("Sliding")).Status == CheckStatus.NotApplicable,
            "BM-F8 sliding NOT APPLICABLE when H = 0");
        Must(resNoH.Checks.Single(c => c.Name.Contains("Overturning")).Status == CheckStatus.NotApplicable,
            "BM-F8 overturning NOT APPLICABLE when M_base = 0");
        var rHighSlide = new SignedReaction("J1", "SLS_SLIDE", LimitState.Service, 400, 0, 700, 0, 0, 0, "Single Value", 0, "J1", true, true);
        var resSlideFail = EvaluateIsolatedFooting(fIs, [rHighSlide, ulsPass]);
        Must(resSlideFail.Checks.Single(c => c.Name.Contains("Sliding")).Status == CheckStatus.Fail,
            "BM-F8 sliding fails when FOS < 1.50");
        // IS 1904:2021 17.1. V = 798.4375 + 201.5625 = 1000 kN: friction 450 kN, and 1000 x 1.25 = 1250 kNm against overturning about each edge.
        foreach (var (h, m, slide, turn) in new[] { (450 / 1.75, 0d, CheckStatus.Pass, CheckStatus.Pass), (450 / 1.74, 0d, CheckStatus.NotChecked, CheckStatus.Pass), (450 / 1.49, 0d, CheckStatus.Fail, CheckStatus.Pass),
            (0d, 1250 / 2.0, CheckStatus.NotApplicable, CheckStatus.Pass), (0d, 1250 / 1.99, CheckStatus.NotApplicable, CheckStatus.NotChecked), (0d, 1250 / 1.49, CheckStatus.NotApplicable, CheckStatus.Fail) })
        {
            // A hair on the safe side, so rounding does not decide; the base shear also turns the footing by h x 1.5 m.
            var got = EvaluateIsolatedFooting(fIs, [new SignedReaction("J1", "SLS", LimitState.Service, h * (1 - 1e-9), 0, 798.4375, 0, m * (1 - 1e-9), 0, "Single Value", 0, "J1", true, true), ulsPass]);
            Must(got.Checks.Single(c => c.Name.Contains("Sliding")).Status == slide && got.Checks.Single(c => c.Name.Contains("Overturning")).Status == turn && (slide != CheckStatus.NotChecked && turn != CheckStatus.NotChecked || got.OverallStatus != CheckStatus.Pass),
                $"BM-F8 IS 1904 17.1: H {h:F1} kN and M {m:F1} kNm give sliding {slide}, overturning {turn}");
        }

        // BM-F9: Unconfirmed gross bearing or missing SLS/ULS MUST return NOT CHECKED (never PASS)
        var resUnconfirmed = EvaluateIsolatedFooting(fIs with { GrossBearingConfirmed = false }, [slsPass, ulsPass]);
        Must(resUnconfirmed.OverallStatus == CheckStatus.NotChecked, "BM-F9 unconfirmed SBC -> NOT CHECKED");
        var resNoSls = EvaluateIsolatedFooting(fIs, [ulsPass]);
        Must(resNoSls.OverallStatus == CheckStatus.NotChecked, "BM-F9 missing SLS -> NOT CHECKED");
        var resNoUls = EvaluateIsolatedFooting(fIs, [slsPass]);
        Must(resNoUls.OverallStatus == CheckStatus.NotChecked, "BM-F9 missing ULS -> NOT CHECKED");

        // BM-F10: SAFE 22 / Foundation Designer handoff JSON + CSV schema & qualification integrity
        string json = BuildHandoffJson(null, fIs, [slsPass, ulsPass, rUplift], "Benchmark-Project");
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Must(root.GetProperty("SchemaVersion").GetInt32() == 1, "BM-F10 JSON SchemaVersion=1");
        Must(root.GetProperty("QualificationStatus").GetProperty("FlexibleRaftSoilSolver").GetString()!.Contains("NOT_CHECKED"),
            "BM-F10 JSON explicitly marks flexible raft NOT_CHECKED");
        Must(root.GetProperty("Supports")[0].GetProperty("Reactions").GetArrayLength() == 3,
            "BM-F10 JSON preserves all 3 support reaction rows");
        Must(root.GetProperty("Supports")[0].GetProperty("Reactions")[2].GetProperty("UpliftFlag").GetBoolean(),
            "BM-F10 JSON preserves UpliftFlag=true on uplift reaction");
        string csv = BuildReactionsCsv([slsPass, ulsPass, rUplift], null);
        Must(csv.Contains("JointId,CaseName,LimitState,Fx_kN") && csv.Contains("SLS_UPLIFT") && csv.Contains("True"),
            "BM-F10 CSV header and uplift flag intact");

        Console.WriteLine($"Passed {checks} foundation demand & handoff checks.");
        return 0;
    }
}
