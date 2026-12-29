using System.Text.Json;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.FoundationDemandEngine;

namespace OptiStruct.AutoVerify.Tests;

[Trait("Gate", "G3")]
public sealed class FoundationUnitAndRegressionTests
{
    private static FootingScreeningInput DefaultIsFooting() => new(
        "J1", FoundationCode.IS456_2000_IS1904,
        LengthXM: 2.5, WidthYM: 2.5, ThicknessM: 0.55, DepthOfFoundationM: 1.5,
        ColumnXM: 0.45, ColumnYM: 0.45, ClearCoverM: 0.05,
        ConcreteStrengthMpa: 25, SteelYieldMpa: 500,
        GrossAllowableBearingKpa: 220, GrossBearingConfirmed: true,
        ConcreteDensityKnM3: 25, SoilDensityKnM3: 18, FrictionMu: 0.45, SubgradeModulusKnM3: 25000);

    private static SignedReaction Rx(string id, string name, LimitState ls,
        double fx, double fy, double fz, double mx, double my, double mz = 0, bool globalAxes = true) =>
        new(id, name, ls, fx, fy, fz, mx, my, mz, "Single Value", 0, id, globalAxes, true);

    [Fact]
    public void ConcentricFooting_ComputesExactBearingAndGaussClosure()
    {
        var f = DefaultIsFooting();
        var r = Rx("J1", "SLS_1", LimitState.Service, 0, 0, 950, 0, 0);
        var bp = ComputeRigidBasePressure(r, f);

        double expected = (950.0 + 2.5 * 2.5 * 1.5 * 21.5) / 6.25;
        Assert.InRange(Math.Abs(bp.DirectKpa - expected), 0, 1e-9);
        Assert.InRange(Math.Abs(bp.MaxKpa - expected), 0, 1e-9);
        Assert.InRange(Math.Abs(bp.MinKpa - expected), 0, 1e-9);
        Assert.InRange(Math.Abs(bp.VerticalResidualKn), 0, 1e-9);
        Assert.InRange(Math.Abs(bp.MomentXResidualKnM), 0, 1e-9);
        Assert.InRange(Math.Abs(bp.MomentYResidualKnM), 0, 1e-9);
        Assert.False(bp.HasTension);
        Assert.False(bp.HasUplift);
    }

    [Fact]
    public void BiaxialWithBaseShear_TransfersMomentsWithRightHandRule()
    {
        var f = DefaultIsFooting();
        var r = Rx("J1", "SLS_EQ", LimitState.Service, 40, -30, 900, 60, 80);
        var bp = ComputeRigidBasePressure(r, f);

        Assert.Equal(105.0, bp.MxBaseKnM, 9);
        Assert.Equal(140.0, bp.MyBaseKnM, 9);
        Assert.Equal(270.33, bp.MaxKpa, 6);
        Assert.Equal(82.17, bp.MinKpa, 6);
        Assert.InRange(Math.Abs(bp.VerticalResidualKn), 0, 1e-9);
        Assert.InRange(Math.Abs(bp.MomentXResidualKnM), 0, 1e-9);
        Assert.InRange(Math.Abs(bp.MomentYResidualKnM), 0, 1e-9);
    }

    [Fact]
    public void EdgeTension_ForcesFailAndNeverPasses()
    {
        var f = DefaultIsFooting();
        var sls = Rx("J1", "SLS_HIGH_M", LimitState.Service, 0, 0, 600, 0, 420);
        var uls = Rx("J1", "ULS_1", LimitState.Ultimate, 0, 0, 900, 0, 50);

        var res = EvaluateIsolatedFooting(f, [sls, uls]);
        Assert.Equal(CheckStatus.Fail, res.OverallStatus);
        Assert.Contains(res.Checks, c => c.Name.Contains("Bearing") && c.Status == CheckStatus.Fail);
    }

    [Fact]
    public void NetUplift_ForcesFailAndWarningInBothSlsAndUls()
    {
        var f = DefaultIsFooting();
        var slsUplift = Rx("J1", "SLS_UP", LimitState.Service, 10, 0, -120, 20, 10);
        var ulsOk = Rx("J1", "ULS_OK", LimitState.Ultimate, 10, 0, 1200, 20, 10);

        var resSls = EvaluateIsolatedFooting(f, [slsUplift, ulsOk]);
        Assert.Equal(CheckStatus.Fail, resSls.OverallStatus);
        Assert.Contains(resSls.Warnings, w => w.Contains("uplift", StringComparison.OrdinalIgnoreCase));

        var slsOk = Rx("J1", "SLS_OK", LimitState.Service, 10, 0, 800, 20, 10);
        var ulsUplift = Rx("J1", "ULS_UP", LimitState.Ultimate, 10, 0, -50, 10, 10);
        var resUls = EvaluateIsolatedFooting(f, [slsOk, ulsUplift]);
        Assert.Equal(CheckStatus.Fail, resUls.OverallStatus);
    }

    [Fact]
    public void UnconfirmedBearingOrMissingLimitState_ReturnsNotCheckedNeverPass()
    {
        var f = DefaultIsFooting();
        var sls = Rx("J1", "SLS", LimitState.Service, 10, 5, 800, 20, 25);
        var uls = Rx("J1", "ULS", LimitState.Ultimate, 15, 8, 1200, 30, 38);

        Assert.Equal(CheckStatus.NotChecked, EvaluateIsolatedFooting(f with { GrossBearingConfirmed = false }, [sls, uls]).OverallStatus);
        Assert.Equal(CheckStatus.NotChecked, EvaluateIsolatedFooting(f, [uls]).OverallStatus);
        Assert.Equal(CheckStatus.NotChecked, EvaluateIsolatedFooting(f, [sls]).OverallStatus);
    }

    [Fact]
    public void InvalidGeometryOrMaterials_ReturnsFailAndThrowsOnTooThinSlab()
    {
        var f = DefaultIsFooting();
        var sls = Rx("J1", "SLS", LimitState.Service, 0, 0, 800, 0, 0);
        var uls = Rx("J1", "ULS", LimitState.Ultimate, 0, 0, 1200, 0, 0);

        Assert.Equal(CheckStatus.Fail, EvaluateIsolatedFooting(f with { ColumnXM = 2.6 }, [sls, uls]).OverallStatus);
        Assert.Equal(CheckStatus.Fail, EvaluateIsolatedFooting(f with { ConcreteStrengthMpa = 0 }, [sls, uls]).OverallStatus);
        Assert.Throws<InvalidDataException>(() => EvaluateIsolatedFooting(f with { ThicknessM = 0.10, ClearCoverM = 0.05 }, [sls, uls]));
        Assert.Throws<ArgumentException>(() => ComputeRigidBasePressure(sls with { FzCompressionKn = double.NaN }, f));
    }

    [Fact]
    public void SlidingAndOverturning_HandleZeroAndFailureProperly()
    {
        var f = DefaultIsFooting();
        var slsZero = Rx("J1", "SLS_0", LimitState.Service, 0, 0, 850, 0, 0);
        var uls = Rx("J1", "ULS", LimitState.Ultimate, 0, 0, 1275, 0, 0);
        var resZero = EvaluateIsolatedFooting(f, [slsZero, uls]);
        Assert.Equal(CheckStatus.NotApplicable, resZero.Checks.Single(c => c.Name.Contains("Sliding")).Status);
        Assert.Equal(CheckStatus.NotApplicable, resZero.Checks.Single(c => c.Name.Contains("Overturning")).Status);

        var slsHighH = Rx("J1", "SLS_H", LimitState.Service, 400, 0, 700, 0, 0);
        var resFail = EvaluateIsolatedFooting(f, [slsHighH, uls]);
        Assert.Equal(CheckStatus.Fail, resFail.Checks.Single(c => c.Name.Contains("Sliding")).Status);
        Assert.Equal(CheckStatus.Fail, resFail.OverallStatus);
    }

    [Fact]
    public void Aci318_19_And_Is456_RemainStrictlyIsolated_AndMarkRaftNotChecked()
    {
        var sls = Rx("J1", "SLS", LimitState.Service, 18, 12, 850, 28, 34);
        var uls = Rx("J1", "ULS", LimitState.Ultimate, 27, 18, 1275, 42, 51);

        var resIs = EvaluateIsolatedFooting(DefaultIsFooting(), [sls, uls]);
        Assert.Equal(CheckStatus.Pass, resIs.OverallStatus);
        Assert.DoesNotContain(resIs.Checks, c => c.Clause.Contains("ACI 318"));
        Assert.Contains(resIs.Checks, c => c.Name.Contains("Flexible Raft") && c.Status == CheckStatus.NotChecked);
        Assert.Contains(resIs.Checks, c => c.Name.Contains("Settlement") && c.Status == CheckStatus.NotChecked);

        var fAci = DefaultIsFooting() with { Code = FoundationCode.ACI318_19, ConcreteStrengthMpa = 28, SteelYieldMpa = 420 };
        var resAci = EvaluateIsolatedFooting(fAci, [sls, uls]);
        Assert.Equal(CheckStatus.Pass, resAci.OverallStatus);
        Assert.DoesNotContain(resAci.Checks, c => c.Clause.Contains("IS 456"));
        Assert.Contains(resAci.Checks, c => c.Clause.Contains("ACI 318-19 Table 22.5.5.1(c)"));
        Assert.Contains(resAci.Checks, c => c.Clause.Contains("ACI 318-19 Table 22.6.5.2"));
    }

    [Fact]
    public void OverReinforcedThinFooting_FailsFlexureInBothCodes()
    {
        var sls = Rx("J1", "SLS", LimitState.Service, 0, 0, 900, 0, 0);
        var ulsHeavy = Rx("J1", "ULS", LimitState.Ultimate, 0, 0, 8500, 0, 0);

        var thinIs = DefaultIsFooting() with { LengthXM = 4.0, WidthYM = 4.0, ThicknessM = 0.25, GrossAllowableBearingKpa = 800 };
        var resIs = EvaluateIsolatedFooting(thinIs, [sls, ulsHeavy]);
        Assert.Equal(CheckStatus.Fail, resIs.OverallStatus);
        Assert.Contains(resIs.Checks, c => c.Name.Contains("Flexure X") && c.Status == CheckStatus.Fail);

        var thinAci = thinIs with { Code = FoundationCode.ACI318_19, ConcreteStrengthMpa = 28, SteelYieldMpa = 420 };
        var resAci = EvaluateIsolatedFooting(thinAci, [sls, ulsHeavy]);
        Assert.Equal(CheckStatus.Fail, resAci.OverallStatus);
        Assert.Contains(resAci.Checks, c => c.Name.Contains("Flexure X") && c.Status == CheckStatus.Fail);
    }

    [Fact]
    public void HandoffJsonCsvAndChecksTable_PreserveSchemaUpliftAndNotCheckedStatus()
    {
        var f = DefaultIsFooting();
        var sls = Rx("J1", "SLS", LimitState.Service, 10, 5, 850, 20, 30);
        var uls = Rx("J1", "ULS", LimitState.Ultimate, 15, 8, 1275, 30, 45);
        var up = Rx("J2", "SLS_UP", LimitState.Service, 0, 0, -40, 0, 0, globalAxes: false);

        var src = new HandoffSourceInfo("24.0.0", @"C:\temp\copy.edb", "ABC123", "kN_m_C", true, DateTimeOffset.UnixEpoch);
        var supports = new[]
        {
            new SupportJoint("J1", 0, 0, 0, true, true, true, false, false, false, true),
            new SupportJoint("J2", 5, 0, 0, true, true, true, false, false, false, false)
        };
        string json = BuildHandoffJsonCore(src, supports, f, [sls, uls, up], "AutoVerify-Pilot");
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(1, doc.RootElement.GetProperty("SchemaVersion").GetInt32());
        Assert.Contains("NOT_CHECKED", doc.RootElement.GetProperty("QualificationStatus").GetProperty("FlexibleRaftSoilSolver").GetString());
        Assert.True(doc.RootElement.GetProperty("Supports")[1].GetProperty("Reactions")[0].GetProperty("UpliftFlag").GetBoolean());

        string csv = BuildReactionsCsvCore([sls, uls, up], src);
        Assert.Contains("SHA256=ABC123", csv);
        Assert.Contains("\"J2\",\"SLS_UP\",SLS,", csv);
        Assert.Contains(",True,False,", csv);

        var res = EvaluateIsolatedFooting(f, [sls, uls]);
        using var dt = ToChecksTable(res);
        Assert.Equal(8, dt.Columns.Count);
        Assert.True(dt.Rows.Count >= 9);
        Assert.Equal("NOT CHECKED", StatusLabel(CheckStatus.NotChecked));
        Assert.Equal("NOT APPLICABLE", StatusLabel(CheckStatus.NotApplicable));
        Assert.Equal("VALIDATION PENDING", StatusLabel(CheckStatus.ValidationPending));
    }
}
