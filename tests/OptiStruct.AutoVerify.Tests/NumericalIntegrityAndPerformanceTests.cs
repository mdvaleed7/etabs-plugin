using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.FoundationDemandEngine;

namespace OptiStruct.AutoVerify.Tests;

/// <summary>
/// Control 4 (Numerical &amp; Structural Engineering Integrity) and Control 6 (Performance &amp; Resource Regression)
/// automated test coverage for the FoundationDemandEngine vertical slice.
/// </summary>
[Trait("Gate", "G3")]
public sealed class NumericalIntegrityAndPerformanceTests
{
    private static FootingScreeningInput StandardFooting(FoundationCode code = FoundationCode.IS456_2000_IS1904) => new(
        "N1", code,
        LengthXM: 2.5, WidthYM: 2.5, ThicknessM: 0.55, DepthOfFoundationM: 1.5,
        ColumnXM: 0.45, ColumnYM: 0.45, ClearCoverM: 0.05,
        ConcreteStrengthMpa: code == FoundationCode.ACI318_19 ? 28 : 25,
        SteelYieldMpa: code == FoundationCode.ACI318_19 ? 420 : 500,
        GrossAllowableBearingKpa: 250, GrossBearingConfirmed: true,
        ConcreteDensityKnM3: 25, SoilDensityKnM3: 18, FrictionMu: 0.45, SubgradeModulusKnM3: 25000);

    private static SignedReaction MakeRx(LimitState ls, double fx, double fy, double fz, double mx, double my) =>
        new("N1", ls.ToString(), ls, fx, fy, fz, mx, my, 0, "Single Value", 0, "N1", true, true);

    [Fact]
    public void NonFiniteAndBoundaryInputs_NeverReturnNaNInfinityOrFalsePass()
    {
        var f = StandardFooting();
        var okSls = MakeRx(LimitState.Service, 10, -10, 850, 20, 25);
        var okUls = MakeRx(LimitState.Ultimate, 15, -15, 1275, 30, 38);

        double[] badScalars = [double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        foreach (double bad in badScalars)
        {
            Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(okSls with { FxKn = bad }, f));
            Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(okSls with { FyKn = bad }, f));
            Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(okSls with { FzCompressionKn = bad }, f));
            Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(okSls with { MxKnM = bad }, f));
            Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(okSls with { MyKnM = bad }, f));
            Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(okSls, f with { LengthXM = bad }));
            Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(okSls, f with { WidthYM = bad }));
            Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(okSls, f with { DepthOfFoundationM = bad }));

            Assert.Equal(CheckStatus.Fail, EvaluateIsolatedFooting(f with { LengthXM = bad }, [okSls, okUls]).OverallStatus);
            Assert.Equal(CheckStatus.Fail, EvaluateIsolatedFooting(f with { ConcreteStrengthMpa = bad }, [okSls, okUls]).OverallStatus);
            Assert.Equal(CheckStatus.Fail, EvaluateIsolatedFooting(f with { FrictionMu = bad }, [okSls, okUls]).OverallStatus);
        }

        // Zero and negative guards (division-by-zero prevention)
        Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(okSls, f with { LengthXM = 0 }));
        Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(okSls, f with { WidthYM = -2.0 }));
        Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(okSls, f with { DepthOfFoundationM = -0.1 }));
        Assert.Equal(CheckStatus.Fail, EvaluateIsolatedFooting(f with { SteelYieldMpa = 0 }, [okSls, okUls]).OverallStatus);
        Assert.Equal(CheckStatus.Fail, EvaluateIsolatedFooting(f with { GrossAllowableBearingKpa = 0 }, [okSls, okUls]).OverallStatus);
        Assert.Equal(CheckStatus.Fail, EvaluateIsolatedFooting(f with { FrictionMu = 0 }, [okSls, okUls]).OverallStatus);
        Assert.Equal(CheckStatus.Fail, EvaluateIsolatedFooting(f with { ColumnYM = f.WidthYM }, [okSls, okUls]).OverallStatus);
    }

    [Fact]
    public void FloatingPointConditioningAndSmallPerturbation_RemainsFiniteAndContinuous()
    {
        // High aspect ratios L/B = 5 and L/B = 0.2 plus near-zero perturbations
        (double L, double B)[] ratios = [(5.0, 1.0), (1.0, 5.0), (4.0, 4.0)];
        foreach (var (lx, by) in ratios)
        {
            var f = StandardFooting() with { LengthXM = lx, WidthYM = by, ColumnXM = 0.35, ColumnYM = 0.35 };
            var r0 = MakeRx(LimitState.Service, 1e-12, -1e-12, 1000.0, 1e-12, -1e-12);
            var rPert = MakeRx(LimitState.Service, 1e-12 + 1e-9, -1e-12, 1000.0 + 1e-9, 1e-12, -1e-12);

            var bp0 = ComputeRigidBasePressure(r0, f);
            var bp1 = ComputeRigidBasePressure(rPert, f);

            Assert.True(double.IsFinite(bp0.DirectKpa) && double.IsFinite(bp0.MaxKpa) && double.IsFinite(bp0.MinKpa));
            Assert.InRange(Math.Abs(bp0.VerticalResidualKn), 0, 1e-6);
            Assert.InRange(Math.Abs(bp0.MomentXResidualKnM), 0, 1e-6);
            Assert.InRange(Math.Abs(bp0.MomentYResidualKnM), 0, 1e-6);
            Assert.InRange(Math.Abs(bp1.MaxKpa - bp0.MaxKpa), 0, 1e-4);
            Assert.InRange(Math.Abs(bp1.MinKpa - bp0.MinKpa), 0, 1e-4);
        }
    }

    [Fact]
    public void EquationValidityLimits_EnforceCodeBoundsWithoutSilentExtrapolation()
    {
        // IS 456:2000 Table 19 exact boundary clamps (BIS Table 19: <=0.15% uses 0.15%, >=3.00% uses 3.00%, >=M40 uses M40)
        Assert.Equal(0.28, Is456TauC(0.05, 15.0), 6);
        Assert.Equal(0.28, Is456TauC(0.15, 15.0), 6);
        Assert.Equal(1.01, Is456TauC(3.00, 40.0), 6);
        Assert.Equal(1.01, Is456TauC(5.00, 60.0), 6);

        // Thick stub footing where critical one-way shear plane at d falls outside edge -> NOT APPLICABLE (never div-by-zero)
        var stub = StandardFooting() with { LengthXM = 1.4, WidthYM = 1.4, ColumnXM = 0.5, ColumnYM = 0.5, ThicknessM = 0.60 };
        var sls = MakeRx(LimitState.Service, 0, 0, 300, 0, 0);
        var uls = MakeRx(LimitState.Ultimate, 0, 0, 450, 0, 0);
        var resStub = EvaluateIsolatedFooting(stub, [sls, uls]);
        Assert.Equal(CheckStatus.NotApplicable, resStub.Checks.Single(c => c.Name.Contains("One-Way Shear X")).Status);
        Assert.Equal(CheckStatus.NotApplicable, resStub.Checks.Single(c => c.Name.Contains("One-Way Shear Y")).Status);

        // ACI 318-19 high-strength concrete fc'=60 MPa exercises beta1 lower clamp 0.65 and produces finite valid steel area
        var highFc = StandardFooting(FoundationCode.ACI318_19) with { ConcreteStrengthMpa = 60.0 };
        var resHighFc = EvaluateIsolatedFooting(highFc,
            [MakeRx(LimitState.Service, 0, 0, 900, 0, 0), MakeRx(LimitState.Ultimate, 0, 0, 1800, 0, 0)]);
        Assert.Equal(CheckStatus.Pass, resHighFc.OverallStatus);
        Assert.True(double.IsFinite(resHighFc.RequiredAstXMm2) && resHighFc.RequiredAstXMm2 > 0);
    }

    [Fact]
    public void DimensionalConsistency_BuckinghamPiScalingPreservesBearingStress()
    {
        // Scale lengths by s, forces by s^2, moments by s^3, densities by 1/s => bearing stress [kN/m^2] is invariant!
        const double s = 1.75;
        var f1 = StandardFooting();
        var r1 = MakeRx(LimitState.Service, 35.0, -25.0, 920.0, 55.0, -70.0);

        var f2 = f1 with
        {
            LengthXM = f1.LengthXM * s,
            WidthYM = f1.WidthYM * s,
            DepthOfFoundationM = f1.DepthOfFoundationM * s,
            ConcreteDensityKnM3 = f1.ConcreteDensityKnM3 / s,
            SoilDensityKnM3 = f1.SoilDensityKnM3 / s
        };
        var r2 = MakeRx(LimitState.Service,
            r1.FxKn * s * s, r1.FyKn * s * s, r1.FzCompressionKn * s * s,
            r1.MxKnM * s * s * s, r1.MyKnM * s * s * s);

        var bp1 = ComputeRigidBasePressure(r1, f1);
        var bp2 = ComputeRigidBasePressure(r2, f2);

        Assert.InRange(Math.Abs(bp2.DirectKpa - bp1.DirectKpa), 0, 1e-9);
        Assert.InRange(Math.Abs(bp2.MaxKpa - bp1.MaxKpa), 0, 1e-9);
        Assert.InRange(Math.Abs(bp2.MinKpa - bp1.MinKpa), 0, 1e-9);
        Assert.InRange(Math.Abs(bp2.EccXM - bp1.EccXM * s), 0, 1e-9);
        Assert.InRange(Math.Abs(bp2.EccYM - bp1.EccYM * s), 0, 1e-9);
    }

    [Fact]
    public void RightHandCoordinateSignConvention_VerifiedAcrossAllFourShearQuadrants()
    {
        var f = StandardFooting() with { DepthOfFoundationM = 2.0 };
        var bpPosX = ComputeRigidBasePressure(MakeRx(LimitState.Service, +50, 0, 1000, 0, 0), f);
        Assert.Equal(0.0, bpPosX.MxBaseKnM, 9);
        Assert.Equal(+100.0, bpPosX.MyBaseKnM, 9);

        var bpPosY = ComputeRigidBasePressure(MakeRx(LimitState.Service, 0, +50, 1000, 0, 0), f);
        Assert.Equal(-100.0, bpPosY.MxBaseKnM, 9);
        Assert.Equal(0.0, bpPosY.MyBaseKnM, 9);

        var bpNegXY = ComputeRigidBasePressure(MakeRx(LimitState.Service, -50, -50, 1000, 30, -40), f);
        Assert.Equal(30.0 + 100.0, bpNegXY.MxBaseKnM, 9);
        Assert.Equal(-40.0 - 100.0, bpNegXY.MyBaseKnM, 9);
    }

    [Fact]
    public void EngineThroughputAndMemoryMicrobenchmark_StaysWithinResourceEnvelope()
    {
        var fIs = StandardFooting(FoundationCode.IS456_2000_IS1904);
        var fAci = StandardFooting(FoundationCode.ACI318_19);
        var sls = MakeRx(LimitState.Service, 22, -18, 880, 35, 42);
        var uls = MakeRx(LimitState.Ultimate, 33, -27, 1320, 52, 63);

        // Warmup JIT
        _ = EvaluateIsolatedFooting(fIs, [sls, uls]);
        _ = EvaluateIsolatedFooting(fAci, [sls, uls]);

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        double maxResidual = 0.0;
        const int iterations = 2000;

        var sw = Stopwatch.StartNew();
        for (int i = 0; i < iterations; i++)
        {
            double delta = (i % 50) * 2.0;
            var rxSls = sls with { FzCompressionKn = 800.0 + delta };
            var rxUls = uls with { FzCompressionKn = 1200.0 + delta * 1.5 };
            var bp = ComputeRigidBasePressure(rxSls, fIs);
            maxResidual = Math.Max(maxResidual, Math.Max(Math.Abs(bp.VerticalResidualKn),
                Math.Max(Math.Abs(bp.MomentXResidualKnM), Math.Abs(bp.MomentYResidualKnM))));
            var r = EvaluateIsolatedFooting((i & 1) == 0 ? fIs : fAci, [rxSls, rxUls]);
            Assert.True(r.Checks.Length >= 9);
        }
        sw.Stop();
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        double elapsedMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
        double workingSetMb = Math.Round(Process.GetCurrentProcess().WorkingSet64 / (1024.0 * 1024.0), 2);
        double managedDeltaMb = Math.Round(Math.Max(0, allocAfter - allocBefore) / (1024.0 * 1024.0), 3);

        Assert.InRange(maxResidual, 0, 1e-8);
        Assert.True(elapsedMs < 5000.0, $"2000 footing evaluations took {elapsedMs} ms (exceeds 5000 ms safety ceiling).");

        string? outPath = Environment.GetEnvironmentVariable("OPTISTRUCT_PERF_OUT");
        if (!string.IsNullOrWhiteSpace(outPath))
        {
            string? dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var payload = new
            {
                iterations,
                engine_2000_evals_ms = elapsedMs,
                managed_delta_mb = managedDeltaMb,
                process_working_set_mb = workingSetMb,
                max_gauss_residual = double.Parse(maxResidual.ToString("G6", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
            };
            File.WriteAllText(outPath, JsonSerializer.Serialize(payload));
        }
    }
}
