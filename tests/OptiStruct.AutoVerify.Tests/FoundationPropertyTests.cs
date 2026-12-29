using CSiNET8PluginExample1;
using FsCheck;
using FsCheck.Xunit;
using static CSiNET8PluginExample1.FoundationDemandEngine;

namespace OptiStruct.AutoVerify.Tests;

/// <summary>
/// FsCheck property-based structural mechanics invariants (G3):
/// equilibrium, dimensional scaling, X/Y symmetry, limiting cases, and monotone laws.
/// These defeat hardcoded benchmark answers and kN/N unit-scaling defects.
/// </summary>
[Trait("Gate", "G3")]
public sealed class FoundationPropertyTests
{
    private static double Map(int raw, double min, double max)
    {
        double u = (Math.Abs((long)raw) % 10000) / 10000.0;
        return min + u * (max - min);
    }

    private static FootingScreeningInput MakeFooting(double lx, double by, double thick, double df,
        double cx, double cy, double fck = 25, double fy = 500, FoundationCode code = FoundationCode.IS456_2000_IS1904) =>
        new("P1", code, lx, by, thick, df, cx, cy, 0.05, fck, fy, 400, true, 25, 18, 0.45, 25000);

    private static SignedReaction MakeRx(double fx, double fy, double fz, double mx, double my, LimitState ls = LimitState.Service) =>
        new("P1", "CASE", ls, fx, fy, fz, mx, my, 0, "Single Value", 0, "P1", true, true);

    [Property(MaxTest = 100)]
    public Property RigidBasePressure_SatisfiesExactGaussEquilibriumForAllFiniteInputs(
        int rLx, int rBy, int rDf, int rFz, int rFx, int rFy, int rMx, int rMy)
    {
        double lx = Map(rLx, 1.0, 8.0);
        double by = Map(rBy, 1.0, 8.0);
        double df = Map(rDf, 0.0, 4.0);
        double fz = Map(rFz, 50.0, 6000.0);
        double fx = Map(rFx, -400.0, 400.0);
        double fy = Map(rFy, -400.0, 400.0);
        double mx = Map(rMx, -500.0, 500.0);
        double my = Map(rMy, -500.0, 500.0);

        var f = MakeFooting(lx, by, 0.6, df, 0.4, 0.4);
        var bp = ComputeRigidBasePressure(MakeRx(fx, fy, fz, mx, my), f);

        bool eq = Math.Abs(bp.VerticalResidualKn) < 1e-7
            && Math.Abs(bp.MomentXResidualKnM) < 1e-7
            && Math.Abs(bp.MomentYResidualKnM) < 1e-7
            && bp.MaxKpa >= bp.DirectKpa - 1e-9
            && bp.DirectKpa >= bp.MinKpa - 1e-9;
        Assert.True(eq);
        return eq.ToProperty();
    }

    [Property(MaxTest = 100)]
    public Property RigidBasePressure_IsLinearUnderUniformForceScaling(
        int rLx, int rBy, int rDf, int rFz, int rFx, int rFy, int rMx, int rMy, int rScale)
    {
        double lx = Map(rLx, 1.2, 6.0);
        double by = Map(rBy, 1.2, 6.0);
        double df = Map(rDf, 0.0, 3.0);
        double fz = Map(rFz, 100.0, 3000.0);
        double fx = Map(rFx, -200.0, 200.0);
        double fy = Map(rFy, -200.0, 200.0);
        double mx = Map(rMx, -250.0, 250.0);
        double my = Map(rMy, -250.0, 250.0);
        double k = Map(rScale, 0.25, 4.0);

        var f1 = MakeFooting(lx, by, 0.6, df, 0.4, 0.4);
        var fK = f1 with { ConcreteDensityKnM3 = f1.ConcreteDensityKnM3 * k, SoilDensityKnM3 = f1.SoilDensityKnM3 * k };
        var r1 = MakeRx(fx, fy, fz, mx, my);
        var rK = MakeRx(fx * k, fy * k, fz * k, mx * k, my * k);

        var bp1 = ComputeRigidBasePressure(r1, f1);
        var bpK = ComputeRigidBasePressure(rK, fK);

        double tol = 1e-7 * Math.Max(1.0, Math.Abs(bpK.MaxKpa));
        bool linear = Math.Abs(bpK.DirectKpa - k * bp1.DirectKpa) <= tol
            && Math.Abs(bpK.MaxKpa - k * bp1.MaxKpa) <= tol
            && Math.Abs(bpK.MinKpa - k * bp1.MinKpa) <= tol
            && Math.Abs(bpK.EccXM - bp1.EccXM) <= 1e-9
            && Math.Abs(bpK.EccYM - bp1.EccYM) <= 1e-9;
        Assert.True(linear);
        return linear.ToProperty();
    }

    [Property(MaxTest = 100)]
    public Property FootingPressureAndPunching_AreInvariantUnder90DegreeXYSwap(
        int rLx, int rBy, int rCx, int rCy, int rFz, int rMx, int rMy)
    {
        double lx = Map(rLx, 1.8, 5.5);
        double by = Map(rBy, 1.8, 5.5);
        double cx = Map(rCx, 0.30, 0.90);
        double cy = Map(rCy, 0.30, 0.90);
        double fz = Map(rFz, 500.0, 2500.0);
        double mx = Map(rMx, -120.0, 120.0);
        double my = Map(rMy, -120.0, 120.0);

        var fA = MakeFooting(lx, by, 0.60, 1.2, cx, cy);
        double swappedLx = by, swappedBy = lx, swappedCx = cy, swappedCy = cx;
        double swappedMx = my, swappedMy = mx;
        var fB = MakeFooting(swappedLx, swappedBy, 0.60, 1.2, swappedCx, swappedCy);
        var slsA = MakeRx(0, 0, fz, mx, my, LimitState.Service);
        var slsB = MakeRx(0, 0, fz, swappedMx, swappedMy, LimitState.Service);
        var ulsA = MakeRx(0, 0, fz * 1.5, mx * 1.5, my * 1.5, LimitState.Ultimate);
        var ulsB = MakeRx(0, 0, fz * 1.5, swappedMx * 1.5, swappedMy * 1.5, LimitState.Ultimate);

        var bpA = ComputeRigidBasePressure(slsA, fA);
        var bpB = ComputeRigidBasePressure(slsB, fB);
        var punchA = EvaluateIsolatedFooting(fA, [slsA, ulsA]).Checks.Single(c => c.Name.Contains("Punching"));
        var punchB = EvaluateIsolatedFooting(fB, [slsB, ulsB]).Checks.Single(c => c.Name.Contains("Punching"));

        bool sym = Math.Abs(bpA.MaxKpa - bpB.MaxKpa) < 1e-8
            && Math.Abs(bpA.MinKpa - bpB.MinKpa) < 1e-8
            && Math.Abs(punchA.Utilization - punchB.Utilization) < 1e-8;
        Assert.True(sym);
        return sym.ToProperty();
    }

    [Property(MaxTest = 100)]
    public Property ConcentricLimit_ConvergesToUniformPressureAndZeroOverburden(
        int rLx, int rBy, int rFz)
    {
        double lx = Map(rLx, 1.0, 8.0);
        double by = Map(rBy, 1.0, 8.0);
        double fz = Map(rFz, 50.0, 5000.0);
        var f = MakeFooting(lx, by, 0.5, 0.0, 0.4, 0.4);
        var bp = ComputeRigidBasePressure(MakeRx(0, 0, fz, 0, 0), f);
        double expected = fz / (lx * by);

        bool exact = Math.Abs(bp.DirectKpa - expected) < 1e-9
            && Math.Abs(bp.MaxKpa - expected) < 1e-9
            && Math.Abs(bp.MinKpa - expected) < 1e-9;
        Assert.True(exact);
        return exact.ToProperty();
    }

    [Property(MaxTest = 100)]
    public Property BearingPressure_IsStrictlyMonotoneInCompressiveAxialLoad(
        int rLx, int rBy, int rFz, int rDelta)
    {
        double lx = Map(rLx, 1.5, 6.0);
        double by = Map(rBy, 1.5, 6.0);
        double fz = Map(rFz, 100.0, 3000.0);
        double delta = Map(rDelta, 1.0, 1000.0);

        var f = MakeFooting(lx, by, 0.6, 1.5, 0.45, 0.45);
        var bp1 = ComputeRigidBasePressure(MakeRx(15, -10, fz, 25, 35), f);
        var bp2 = ComputeRigidBasePressure(MakeRx(15, -10, fz + delta, 25, 35), f);

        bool mono = bp2.DirectKpa > bp1.DirectKpa && bp2.MaxKpa > bp1.MaxKpa && bp2.MinKpa > bp1.MinKpa;
        Assert.True(mono);
        return mono.ToProperty();
    }

    [Property(MaxTest = 100)]
    public Property Is456Table19_IsMonotoneNonDecreasingInPtAndFck(
        int rPt1, int rPt2, int rFck1, int rFck2)
    {
        double ptA = Map(rPt1, 0.05, 3.5);
        double ptB = Map(rPt2, 0.05, 3.5);
        double ptLo = Math.Min(ptA, ptB), ptHi = Math.Max(ptA, ptB);

        double fcA = Map(rFck1, 15.0, 45.0);
        double fcB = Map(rFck2, 15.0, 45.0);
        double fcLo = Math.Min(fcA, fcB), fcHi = Math.Max(fcA, fcB);

        double t00 = Is456TauC(ptLo, fcLo);
        double t10 = Is456TauC(ptHi, fcLo);
        double t01 = Is456TauC(ptLo, fcHi);
        double t11 = Is456TauC(ptHi, fcHi);

        bool ok = t00 > 0 && t10 >= t00 - 1e-12 && t01 >= t00 - 1e-12 && t11 >= Math.Max(t10, t01) - 1e-12;
        Assert.True(ok);
        return ok.ToProperty();
    }

    [Property(MaxTest = 50)]
    public Property CantileverFlexureMoment_MatchesExactTrapezoidalStatics(
        int rLx, int rBy, int rCx, int rFz)
    {
        // Concentric ULS moment at column face MUST equal (Fz / Lx) * ((Lx - cx)/2)^2 / 2
        // (independent of WidthYM because q = Fz/(Lx*By) and M = By * q * c^2 / 2 = Fz * c^2 / (2 * Lx)).
        // Catches any kN vs N (1000x) unit bug in flexure calculation!
        double lx = Map(rLx, 2.0, 6.0);
        double by = Map(rBy, 2.0, 6.0);
        double cx = Map(rCx, 0.3, 0.8);
        double fz = Map(rFz, 500.0, 2500.0);

        var f = MakeFooting(lx, by, 0.65, 1.2, cx, cx);
        var sls = MakeRx(0, 0, fz / 1.5, 0, 0, LimitState.Service);
        var uls = MakeRx(0, 0, fz, 0, 0, LimitState.Ultimate);
        var res = EvaluateIsolatedFooting(f, [sls, uls]);

        double c = (lx - cx) / 2.0;
        double expectedMu = fz * c * c / (2.0 * lx);
        // Also verify steel area Ast is physically bounded in [0.0012*b*h, 0.04*b*d] mm^2 (catches kN->N unit scaling errors!)
        double minAst = 0.0012 * (by * 1000.0) * (f.ThicknessM * 1000.0);
        double maxAst = 0.04 * (by * 1000.0) * res.EffectiveDepthXMm;

        bool ok = Math.Abs(res.GoverningMuxKnM - expectedMu) < 1e-6
            && res.RequiredAstXMm2 >= minAst - 1e-6
            && res.RequiredAstXMm2 <= maxAst;
        Assert.True(ok);
        return ok.ToProperty();
    }

    [Property(MaxTest = 100)]
    public Property LoadReversal180Degrees_PreservesCornerPressuresAndEccentricities(
        int rLx, int rBy, int rDf, int rFz, int rFx, int rFy, int rMx, int rMy)
    {
        double lx = Map(rLx, 1.5, 6.0);
        double by = Map(rBy, 1.5, 6.0);
        double df = Map(rDf, 0.0, 3.0);
        double fz = Map(rFz, 200.0, 4000.0);
        double fx = Map(rFx, -250.0, 250.0);
        double fy = Map(rFy, -250.0, 250.0);
        double mx = Map(rMx, -300.0, 300.0);
        double my = Map(rMy, -300.0, 300.0);

        var f = MakeFooting(lx, by, 0.60, df, 0.45, 0.45);
        var bpPos = ComputeRigidBasePressure(MakeRx(fx, fy, fz, mx, my), f);
        var bpNeg = ComputeRigidBasePressure(MakeRx(-fx, -fy, fz, -mx, -my), f);

        bool inv = Math.Abs(bpPos.DirectKpa - bpNeg.DirectKpa) < 1e-9
            && Math.Abs(bpPos.MaxKpa - bpNeg.MaxKpa) < 1e-9
            && Math.Abs(bpPos.MinKpa - bpNeg.MinKpa) < 1e-9
            && Math.Abs(bpPos.EccXM - bpNeg.EccXM) < 1e-9
            && Math.Abs(bpPos.EccYM - bpNeg.EccYM) < 1e-9
            && Math.Abs(bpPos.MxBaseKnM + bpNeg.MxBaseKnM) < 1e-9
            && Math.Abs(bpPos.MyBaseKnM + bpNeg.MyBaseKnM) < 1e-9;
        Assert.True(inv);
        return inv.ToProperty();
    }
}
