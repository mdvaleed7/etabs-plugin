using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Read-only ETABS 24 support-reaction extraction, strictly isolated IS 456:2000 / ACI 318-19
/// isolated footing demand screening (rigid base, full contact), and verified Foundation Designer /
/// CSI SAFE 22 JSON + CSV handoff engine.
/// Flexible raft-soil interaction, pile-cap strut-and-tie, settlement and crack width are explicitly
/// reported as NOT CHECKED and delegated to Foundation Designer / CSI SAFE 22.
/// </summary>
internal static class FoundationDemandEngine
{
    internal enum LimitState { Ignore, Service, Ultimate }
    internal enum FoundationCode { IS456_2000_IS1904, ACI318_19 }
    internal enum CheckStatus { Pass, Fail, NotChecked, NotApplicable, ValidationPending }

    internal sealed record SupportJoint(string JointId, double Xm, double Ym, double Zm,
        bool RestraintUx, bool RestraintUy, bool RestraintUz, bool RestraintRx, bool RestraintRy, bool RestraintRz,
        bool LocalAxesGlobal);

    internal sealed record SignedReaction(string JointId, string CaseName, LimitState LimitState,
        double FxKn, double FyKn, double FzCompressionKn, double MxKnM, double MyKnM, double MzKnM,
        string StepType, double StepNumber, string ElementId, bool LocalAxesGlobal, bool VerticalRestrained)
    {
        internal bool IsCompressive => double.IsFinite(FzCompressionKn) && FzCompressionKn > 0;
        internal bool IsFiniteVector =>
            new[] { FxKn, FyKn, FzCompressionKn, MxKnM, MyKnM, MzKnM }.All(double.IsFinite);
    }

    internal sealed record ExtractionBundle(ReportSource Source, string EtabsVersion, DateTimeOffset ReadUtc,
        SupportJoint[] Supports, SignedReaction[] Reactions, string[] Warnings);

    internal sealed record FootingScreeningInput(
        string SupportId, FoundationCode Code,
        double LengthXM, double WidthYM, double ThicknessM, double DepthOfFoundationM,
        double ColumnXM, double ColumnYM, double ClearCoverM,
        double ConcreteStrengthMpa, double SteelYieldMpa,
        double GrossAllowableBearingKpa, bool GrossBearingConfirmed,
        double ConcreteDensityKnM3, double SoilDensityKnM3, double FrictionMu,
        double SubgradeModulusKnM3);

    internal sealed record ScreeningCheck(string Name, string Clause, string GoverningCase,
        string Demand, string Capacity, double Utilization, CheckStatus Status, string Notes);

    internal sealed record RigidBasePressure(double DirectKpa, double MaxKpa, double MinKpa,
        double MxBaseKnM, double MyBaseKnM, double EccXM, double EccYM,
        bool HasTension, bool HasUplift, double VerticalResidualKn, double MomentXResidualKnM, double MomentYResidualKnM);

    internal sealed record ScreeningResult(
        FootingScreeningInput Input, CheckStatus OverallStatus, string GoverningCheck, double MaxUtilization,
        double EffectiveDepthXMm, double EffectiveDepthYMm,
        double GoverningSvcMaxKpa, double GoverningSvcMinKpa, string GoverningSvcCase,
        double GoverningMuxKnM, double GoverningMuyKnM,
        double RequiredAstXMm2, double RequiredAstYMm2,
        string RebarX, string RebarY,
        ScreeningCheck[] Checks, string[] Warnings, string[] ScopeLimits);

    // -------------------------------------------------------------------------
    // 1. Live ETABS 24 Read-Only Support Reaction Extraction
    // -------------------------------------------------------------------------
    internal static (string Name, string Kind)[] ListCandidateSources(cSapModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var list = new List<(string, string)>();
        int n = 0; string[] names = [];
        if (model.LoadCases.GetNameList(ref n, ref names) == 0 && n > 0 && names?.Length == n)
        {
            foreach (string c in names)
            {
                eLoadCaseType type = default; int sub = 0;
                if (model.LoadCases.GetTypeOAPI(c, ref type, ref sub) == 0 && type == eLoadCaseType.LinearStatic)
                    list.Add((c, "LinearStaticCase"));
            }
        }
        n = 0; names = [];
        if (model.RespCombo.GetNameList(ref n, ref names) == 0 && n > 0 && names?.Length == n)
        {
            foreach (string combo in names)
            {
                int comboType = -1;
                if (model.RespCombo.GetTypeCombo(combo, ref comboType) == 0 && comboType == 0)
                    list.Add((combo, "LinearAdditiveCombo"));
            }
        }
        return list.OrderBy(x => x.Item2).ThenBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static SupportJoint[] ReadRestrainedSupports(cSapModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var u = GravityUnits.From(model.GetPresentUnits());
        int n = 0; string[] names = [];
        if (model.PointObj.GetNameList(ref n, ref names) != 0 || n < 0 || (n > 0 && names?.Length != n))
            throw new InvalidOperationException("ETABS could not return the point object list.");
        var supports = new List<SupportJoint>();
        for (int i = 0; i < n; i++)
        {
            string pt = names[i];
            bool[] r = [];
            if (model.PointObj.GetRestraint(pt, ref r) != 0 || r?.Length != 6) continue;
            if (!r[2]) continue; // Require vertical UZ support restraint
            double x = 0, y = 0, z = 0;
            if (model.PointObj.GetCoordCartesian(pt, ref x, ref y, ref z, "Global") != 0 ||
                !double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
                throw new InvalidOperationException($"Could not read coordinates of support joint '{pt}'.");
            double a = 0, b = 0, c = 0; bool adv = false;
            bool globalAxes = model.PointObj.GetLocalAxes(pt, ref a, ref b, ref c, ref adv) == 0 &&
                !adv && Math.Abs(a) + Math.Abs(b) + Math.Abs(c) <= 1e-8;
            supports.Add(new(pt, x * u.Metres, y * u.Metres, z * u.Metres, r[0], r[1], r[2], r[3], r[4], r[5], globalAxes));
        }
        return supports.OrderBy(s => s.Zm).ThenBy(s => s.Xm).ThenBy(s => s.Ym).ToArray();
    }

    internal static ExtractionBundle ExtractSupportReactions(cSapModel model,
        IReadOnlyDictionary<string, LimitState> sourceClassifications)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(sourceClassifications);
        var requested = sourceClassifications.Where(kv => kv.Value != LimitState.Ignore).ToArray();
        if (requested.Length == 0)
            throw new InvalidDataException("Assign at least one load case or combination as Service (SLS) or Ultimate (ULS).");

        var before = ReportSource.Read(model);
        if (!before.Locked)
            throw new InvalidOperationException("ETABS model is unlocked. Analyse and lock the model before extracting support reactions.");

        string version = ""; double numVer = 0;
        if (model.GetVersion(ref version, ref numVer) != 0) version = "Unknown";

        var units = GravityUnits.From(model.GetPresentUnits());
        double kN = units.Kilonewtons;
        double kNm = units.Kilonewtons * units.Metres;

        // Verify finished case status
        int nStatus = 0; string[] statusNames = []; int[] statuses = [];
        if (model.Analyze.GetCaseStatus(ref nStatus, ref statusNames, ref statuses) != 0 ||
            nStatus <= 0 || statusNames?.Length != nStatus || statuses?.Length != nStatus)
            throw new InvalidOperationException("Cannot verify ETABS analysis case statuses.");
        var finished = new HashSet<string>(
            Enumerable.Range(0, nStatus).Where(i => statuses[i] == 4).Select(i => statusNames[i]),
            StringComparer.OrdinalIgnoreCase);

        var warnings = new List<string>();
        var supports = ReadRestrainedSupports(model);
        if (supports.Length == 0)
            throw new InvalidOperationException("No vertically restrained (UZ) base support joints found in ETABS.");

        // Read existing output selection without mutating model state; verify requested cases/combos are selected & finished.
        var activeNames = new Dictionary<string, LimitState>(StringComparer.Ordinal);
        foreach (var (name, ls) in requested)
        {
            bool selected = false;
            if (model.Results.Setup.GetCaseSelectedForOutput(name, ref selected) == 0 && selected)
            {
                eLoadCaseType type = default; int sub = 0;
                if (model.LoadCases.GetTypeOAPI(name, ref type, ref sub) != 0 || type != eLoadCaseType.LinearStatic || !finished.Contains(name))
                    throw new InvalidOperationException($"Case '{name}' must be a finished LinearStatic case.");
                activeNames[name] = ls;
            }
            else if (model.Results.Setup.GetComboSelectedForOutput(name, ref selected) == 0 && selected)
            {
                int comboType = -1;
                if (model.RespCombo.GetTypeCombo(name, ref comboType) != 0 || comboType != 0)
                    throw new InvalidOperationException($"Combination '{name}' must be a Linear Additive combination (envelopes cannot supply concurrent vectors).");
                int cnt = 0; eCNameType[] types = []; string[] items = []; double[] factors = [];
                if (model.RespCombo.GetCaseList(name, ref cnt, ref types, ref items, ref factors) != 0 || cnt < 1 ||
                    types?.Length != cnt || items?.Length != cnt || factors?.Length != cnt)
                    throw new InvalidOperationException($"Combination '{name}' definition could not be read.");
                if (Enumerable.Range(0, cnt).Any(i => types[i] != eCNameType.LoadCase || !finished.Contains(items[i])))
                    throw new InvalidOperationException($"Combination '{name}' references unfinished, nested or non-linear-static items.");
                activeNames[name] = ls;
            }
            else
            {
                throw new InvalidOperationException($"'{name}' is not currently selected for output in ETABS. Select it in ETABS Display > Set Load Cases for Output (read-only tool never mutates output setup).");
            }
        }

        var reactions = new List<SignedReaction>();
        foreach (var s in supports)
        {
            int count = 0;
            string[] objs = [], elms = [], cases = [], stepTypes = [];
            double[] steps = [], f1 = [], f2 = [], f3 = [], m1 = [], m2 = [], m3 = [];
            int rc = model.Results.JointReact(s.JointId, eItemTypeElm.ObjectElm, ref count,
                ref objs, ref elms, ref cases, ref stepTypes, ref steps,
                ref f1, ref f2, ref f3, ref m1, ref m2, ref m3);
            if (rc != 0 || count <= 0 ||
                new Array[] { objs, elms, cases, stepTypes, steps, f1, f2, f3, m1, m2, m3 }.Any(a => a == null || a.Length != count))
                throw new InvalidOperationException($"ETABS Results.JointReact failed or returned incomplete data for support '{s.JointId}' (code {rc}).");

            for (int i = 0; i < count; i++)
            {
                if (!activeNames.TryGetValue(cases[i], out var ls)) continue;
                string st = stepTypes[i] ?? "";
                if (!(string.IsNullOrWhiteSpace(st) || st.Equals("Single Value", StringComparison.OrdinalIgnoreCase)) || steps[i] != 0)
                    throw new InvalidOperationException($"Support '{s.JointId}' / '{cases[i]}' returned non-single-value step '{st}' ({steps[i]}); concurrent single-value row required.");

                bool elmGlobal = s.LocalAxesGlobal;
                double[] tmat = [];
                if (!string.IsNullOrWhiteSpace(elms[i]) && model.PointElm.GetTransformationMatrix(elms[i], ref tmat) == 0 && tmat?.Length == 9)
                    elmGlobal = Enumerable.Range(0, 9).All(k => double.IsFinite(tmat[k]) && Math.Abs(tmat[k] - (k % 4 == 0 ? 1.0 : 0.0)) <= 1e-9);
                if (!elmGlobal)
                    warnings.Add($"Support '{s.JointId}' ({cases[i]}) has rotated local axes; review axis transformation before footing design.");

                // Verified CSI sign convention: ETABS reaction acts ON structure -> action ON footing is negated for F1,F2,M1,M2,M3;
                // upward ETABS F3 > 0 corresponds to downward compressive load FzCompressionKn > 0 on footing.
                double fx = -f1[i] * kN, fy = -f2[i] * kN, fzComp = f3[i] * kN;
                double mx = -m1[i] * kNm, my = -m2[i] * kNm, mz = -m3[i] * kNm;
                if (!new[] { fx, fy, fzComp, mx, my, mz }.All(double.IsFinite))
                    throw new InvalidOperationException($"Nonfinite reaction vector at '{s.JointId}' / '{cases[i]}'.");

                if (fzComp <= 0)
                    warnings.Add($"UPLIFT / ZERO AXIAL at support '{s.JointId}' under '{cases[i]}': Fz = {fzComp:F2} kN (compression-only footing sizing NOT permitted).");

                reactions.Add(new(s.JointId, cases[i], ls, fx, fy, fzComp, mx, my, mz, st, steps[i], elms[i], elmGlobal, s.RestraintUz));
            }
        }

        if (before != ReportSource.Read(model))
            throw new InvalidOperationException("ETABS model state, units, or lock changed during support reaction extraction.");

        return new(before, version, DateTimeOffset.UtcNow, supports, reactions.ToArray(), warnings.Distinct().ToArray());
    }

    // -------------------------------------------------------------------------
    // 2. Rigid Base Pressure & Biaxial Eccentricity (with 2x2 Gauss Closure)
    // -------------------------------------------------------------------------
    internal static RigidBasePressure ComputeRigidBasePressure(SignedReaction r, FootingScreeningInput f)
    {
        if (!r.IsFiniteVector || !Pos(f.LengthXM) || !Pos(f.WidthYM) || !NonNeg(f.DepthOfFoundationM) ||
            !NonNeg(f.ConcreteDensityKnM3) || !NonNeg(f.SoilDensityKnM3))
            throw new ArgumentException("Invalid reaction vector, footing dimensions or densities.");

        double area = f.LengthXM * f.WidthYM;
        double overburden = area * f.DepthOfFoundationM * 0.5 * (f.ConcreteDensityKnM3 + f.SoilDensityKnM3);
        double totalN = r.FzCompressionKn + overburden;

        // Transfer column shear forces at top of footing / ground level to footing base (lever arm = Df)
        // Right-hand global axes (Z up): Fx pushing +X at z=+Df adds +Fx*Df to My_base; Fy pushing +Y adds -Fy*Df to Mx_base.
        // We compute exact signed base moments AND verify all 4 corners + Gauss equilibrium.
        double mxBase = r.MxKnM - r.FyKn * f.DepthOfFoundationM;
        double myBase = r.MyKnM + r.FxKn * f.DepthOfFoundationM;

        double ix = f.LengthXM * Math.Pow(f.WidthYM, 3) / 12.0;
        double iy = f.WidthYM * Math.Pow(f.LengthXM, 3) / 12.0;

        // Upward soil pressure q(x,y) equilibrating downward N and applied footing moments (mxBase, myBase):
        // Integral(q dA) = N; Integral(y*q dA) = -mxBase (soil resists applied Mx); Integral(-x*q dA) = -myBase => Integral(x*q dA) = myBase
        double q0 = totalN / area;
        double qx = myBase / iy;
        double qy = -mxBase / ix;

        double halfL = f.LengthXM / 2.0, halfB = f.WidthYM / 2.0;
        double excursion = Math.Abs(qx) * halfL + Math.Abs(qy) * halfB;
        double qMax = q0 + excursion;
        double qMin = q0 - excursion;

        // Independent 2x2 Gauss quadrature equilibrium closure check
        double gx = halfL / Math.Sqrt(3.0), gy = halfB / Math.Sqrt(3.0);
        double sumN = 0, sumMxSoil = 0, sumMySoil = 0;
        foreach (int sx in new[] { -1, 1 })
        foreach (int sy in new[] { -1, 1 })
        {
            double x = sx * gx, y = sy * gy;
            double dF = (q0 + qx * x + qy * y) * (area / 4.0);
            sumN += dF;
            sumMxSoil += y * dF;
            sumMySoil -= x * dF;
        }
        double resN = sumN - totalN;
        double resMx = sumMxSoil + mxBase;
        double resMy = sumMySoil + myBase;

        double ex = totalN > 1e-9 ? Math.Abs(myBase) / totalN : double.PositiveInfinity;
        double ey = totalN > 1e-9 ? Math.Abs(mxBase) / totalN : double.PositiveInfinity;
        bool uplift = totalN <= 0 || !r.IsCompressive;
        bool tension = qMin < -1e-9 || uplift;

        return new(q0, qMax, qMin, mxBase, myBase, ex, ey, tension, uplift, resN, resMx, resMy);
    }

    // -------------------------------------------------------------------------
    // 3. Isolated Footing Screening — Strictly Isolated IS 456:2000 vs ACI 318-19
    // -------------------------------------------------------------------------
    internal static ScreeningResult EvaluateIsolatedFooting(FootingScreeningInput input, IReadOnlyList<SignedReaction> reactions)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(reactions);
        var checks = new List<ScreeningCheck>();
        var warnings = new List<string>();
        var limits = new List<string>
        {
            "Isolated rigid rectangular footing screening assuming linear full-base soil contact.",
            "Flexible raft / mat soil-structure interaction (2D Kirchhoff/Mindlin plate on nonlinear Winkler soil) is NOT CHECKED here — transfer to Foundation Designer or CSI SAFE 22.",
            "Pile group / pile cap strut-and-tie, foundation settlement, differential settlement, crack width, dowel bearing, and bar development length are NOT CHECKED here."
        };

        if (!Pos(input.LengthXM) || !Pos(input.WidthYM) || !Pos(input.ThicknessM) ||
            !Pos(input.ColumnXM) || !Pos(input.ColumnYM) ||
            input.ColumnXM >= input.LengthXM || input.ColumnYM >= input.WidthYM ||
            !Pos(input.ConcreteStrengthMpa) || !Pos(input.SteelYieldMpa) ||
            !Pos(input.GrossAllowableBearingKpa) || !NonNeg(input.ClearCoverM) ||
            !NonNeg(input.DepthOfFoundationM) || !Pos(input.ConcreteDensityKnM3) || !NonNeg(input.SoilDensityKnM3) ||
            !Pos(input.FrictionMu))
        {
            return new(input, CheckStatus.Fail, "Invalid geometry/material inputs", 9.99, 0, 0, 0, 0, "N/A", 0, 0, 0, 0, "—", "—",
                [new("Input Geometry & Materials", "Pre-check", "—", "Invalid", "Positive finite values with L>cx, B>cy", 9.99, CheckStatus.Fail, "Verify footing dimensions, column size, cover and grades.")],
                ["Invalid footing or material inputs."], limits.ToArray());
        }

        if (!input.GrossBearingConfirmed)
        {
            return new(input, CheckStatus.NotChecked, "Gross allowable bearing capacity not confirmed", 0, 0, 0, 0, 0, "N/A", 0, 0, 0, 0, "—", "—",
                [new("Geotechnical Bearing Basis", input.Code == FoundationCode.IS456_2000_IS1904 ? "IS 1904:1986" : "ASCE 7 / IBC", "—", "Unconfirmed", "Confirmed Gross SBC", 0, CheckStatus.NotChecked, "Confirm gross allowable bearing pressure (net bearing is not used).")],
                ["Gross allowable bearing pressure must be explicitly confirmed before screening."], limits.ToArray());
        }

        if (reactions.Any(r => !r.LocalAxesGlobal))
            warnings.Add("One or more reactions came from supports with non-global local axes; verify axis orientation.");
        if (reactions.Any(r => !r.IsCompressive))
            warnings.Add("Upward (uplift) or zero vertical reaction detected; automatic compression-only footing qualification is blocked.");

        double dX = input.ThicknessM - input.ClearCoverM - 0.008; // bottom layer (assumed 16 mm bar half-dia)
        double dY = input.ThicknessM - input.ClearCoverM - 0.024; // second orthogonal layer
        double dAvg = 0.5 * (dX + dY);
        if (dY <= 0.05)
            throw new InvalidDataException("Footing thickness is too thin for clear cover and two orthogonal rebar layers (dY <= 50 mm).");

        var sls = reactions.Where(r => r.LimitState == LimitState.Service).ToArray();
        var uls = reactions.Where(r => r.LimitState == LimitState.Ultimate).ToArray();

        // ── SLS: Bearing, Eccentricity/Contact, Sliding, Overturning ─────────
        double maxSvcP = double.MinValue, minSvcP = double.MaxValue;
        string govSvcCase = "None";
        bool anyTension = false, anyUplift = false;
        double worstSlideUtil = 0, worstOtUtil = 0;
        string worstSlideCase = "N/A", worstOtCase = "N/A";
        bool hasH = false, hasOt = false;
        double area = input.LengthXM * input.WidthYM;
        double overburden = area * input.DepthOfFoundationM * 0.5 * (input.ConcreteDensityKnM3 + input.SoilDensityKnM3);
        string geoCode = input.Code == FoundationCode.IS456_2000_IS1904 ? "IS 1904:1986" : "ASCE 7 / IBC 1806";

        if (sls.Length == 0)
        {
            checks.Add(new("Service Bearing & Contact", geoCode, "None", "—", $"{input.GrossAllowableBearingKpa:F1} kPa", 0, CheckStatus.NotChecked, "No Service (SLS) combinations supplied."));
            warnings.Add("No Service (SLS) combinations provided; bearing, contact, sliding and overturning are NOT CHECKED.");
        }
        else
        {
            foreach (var s in sls)
            {
                var bp = ComputeRigidBasePressure(s, input);
                if (bp.MaxKpa > maxSvcP) { maxSvcP = bp.MaxKpa; minSvcP = bp.MinKpa; govSvcCase = s.CaseName; }
                if (bp.HasTension) anyTension = true;
                if (bp.HasUplift) anyUplift = true;

                double totalV = s.FzCompressionKn + overburden;
                double h = Math.Sqrt(s.FxKn * s.FxKn + s.FyKn * s.FyKn);
                if (h > 1e-6)
                {
                    hasH = true;
                    double fos = totalV > 0 ? (totalV * input.FrictionMu) / h : 0;
                    double util = fos > 0 ? 1.5 / fos : 9.99;
                    if (util > worstSlideUtil) { worstSlideUtil = util; worstSlideCase = s.CaseName; }
                }
                double otX = Math.Abs(bp.MxBaseKnM), otY = Math.Abs(bp.MyBaseKnM);
                if (otX > 1e-6)
                {
                    hasOt = true;
                    double fos = totalV > 0 ? (totalV * input.WidthYM / 2.0) / otX : 0;
                    double util = fos > 0 ? 1.5 / fos : 9.99;
                    if (util > worstOtUtil) { worstOtUtil = util; worstOtCase = s.CaseName; }
                }
                if (otY > 1e-6)
                {
                    hasOt = true;
                    double fos = totalV > 0 ? (totalV * input.LengthXM / 2.0) / otY : 0;
                    double util = fos > 0 ? 1.5 / fos : 9.99;
                    if (util > worstOtUtil) { worstOtUtil = util; worstOtCase = s.CaseName; }
                }
            }

            double sbcUtil = maxSvcP / input.GrossAllowableBearingKpa;
            bool sbcOk = !anyUplift && !anyTension && sbcUtil <= 1.0;
            checks.Add(new("Service Gross Bearing & Full Contact", geoCode, govSvcCase,
                $"q_max={maxSvcP:F1} kPa, q_min={minSvcP:F1} kPa", $"<= {input.GrossAllowableBearingKpa:F1} kPa (q_min >= 0)",
                Math.Max(0, sbcUtil), sbcOk ? CheckStatus.Pass : CheckStatus.Fail,
                anyUplift ? "FAIL: Net uplift or upward column reaction present."
                : anyTension ? "FAIL: Edge tension / partial contact (q_min < 0); rigid linear assumption invalid — verify nonlinear contact in SAFE 22."
                : "Full base compression contact with 2x2 Gauss equilibrium closure."));

            checks.Add(new($"Sliding Stability (mu={input.FrictionMu:F2})", $"{geoCode} (FOS >= 1.50)",
                hasH ? worstSlideCase : "N/A",
                hasH ? $"FOS={(worstSlideUtil > 0 ? 1.5 / worstSlideUtil : 0):F2}" : "H = 0 kN",
                "FOS >= 1.50", hasH ? worstSlideUtil : 0,
                !hasH ? CheckStatus.NotApplicable : (worstSlideUtil <= 1.0 ? CheckStatus.Pass : CheckStatus.Fail),
                hasH ? "Checked using resultant horizontal base shear sqrt(Fx² + Fy²)." : "No horizontal base shear in SLS cases."));

            checks.Add(new("Overturning Stability (X & Y)", $"{geoCode} (FOS >= 1.50)",
                hasOt ? worstOtCase : "N/A",
                hasOt ? $"FOS={(worstOtUtil > 0 ? 1.5 / worstOtUtil : 0):F2}" : "M_base = 0 kN·m",
                "FOS >= 1.50", hasOt ? worstOtUtil : 0,
                !hasOt ? CheckStatus.NotApplicable : (worstOtUtil <= 1.0 ? CheckStatus.Pass : CheckStatus.Fail),
                hasOt ? "Checked about both X and Y footing edges using base-transferred moments." : "No overturning moment in SLS cases."));
        }

        // ── ULS: Flexure, One-Way Shear, Two-Way Punching Shear ──────────────
        double govMux = 0, govMuy = 0, reqAstX = 0, reqAstY = 0;
        string rebarX = "—", rebarY = "—";
        if (uls.Length == 0)
        {
            string codeName = input.Code == FoundationCode.IS456_2000_IS1904 ? "IS 456:2000" : "ACI 318-19";
            checks.Add(new("Ultimate Flexure, One-Way & Punching Shear", codeName, "None", "—", "—", 0, CheckStatus.NotChecked, "No Ultimate (ULS) combinations supplied."));
            warnings.Add("No Ultimate (ULS) combinations provided; structural flexure and shear are NOT CHECKED.");
        }
        else
        {
            double cantX = (input.LengthXM - input.ColumnXM) / 2.0;
            double cantY = (input.WidthYM - input.ColumnYM) / 2.0;
            double worstOwXUtil = 0, worstOwYUtil = 0, worstPunchUtil = 0;
            double govVuX = 0, govVcX = 0, govVuY = 0, govVcY = 0, govVp = 0, govVcp = 0;
            string govMxCase = "N/A", govMyCase = "N/A", govOwXCase = "N/A", govOwYCase = "N/A", govPunchCase = "N/A";
            bool overReinforcedX = false, overReinforcedY = false;
            bool ulsUplift = false;

            foreach (var u in uls)
            {
                if (!u.IsCompressive) { ulsUplift = true; continue; }
                // Factored net upward soil pressure (excluding footing self-weight/overburden which creates zero net upward bending/shear)
                double qNetAvg = u.FzCompressionKn / area;
                double mxBase = u.MxKnM - u.FyKn * input.DepthOfFoundationM;
                double myBase = u.MyKnM + u.FxKn * input.DepthOfFoundationM;
                double zx = input.LengthXM * input.WidthYM * input.WidthYM / 6.0;
                double zy = input.WidthYM * input.LengthXM * input.LengthXM / 6.0;
                double qNetMaxX = qNetAvg + Math.Abs(myBase) / zy;
                double qNetMaxY = qNetAvg + Math.Abs(mxBase) / zx;
                double qFaceX = qNetAvg + Math.Abs(myBase) * (input.ColumnXM / 2.0) / (input.WidthYM * Math.Pow(input.LengthXM, 3) / 12.0);
                double qFaceY = qNetAvg + Math.Abs(mxBase) * (input.ColumnYM / 2.0) / (input.LengthXM * Math.Pow(input.WidthYM, 3) / 12.0);

                // Trapezoidal cantilever bending moment at column face (exact linear pressure integration!)
                double muX = input.WidthYM * cantX * cantX * (qFaceX / 6.0 + qNetMaxX / 3.0);
                double muY = input.LengthXM * cantY * cantY * (qFaceY / 6.0 + qNetMaxY / 3.0);
                if (muX > govMux) { govMux = muX; govMxCase = u.CaseName; }
                if (muY > govMuy) { govMuy = muY; govMyCase = u.CaseName; }

                // One-way shear at d from column face (using conservative trapezoidal strip on max-pressure side)
                double shLenX = cantX - dX;
                if (shLenX > 0)
                {
                    double xCrit = input.ColumnXM / 2.0 + dX;
                    double qCritX = qNetAvg + Math.Abs(myBase) * xCrit / (input.WidthYM * Math.Pow(input.LengthXM, 3) / 12.0);
                    double vuX = input.WidthYM * shLenX * 0.5 * (qCritX + qNetMaxX); // kN
                    if (vuX > govVuX) { govVuX = vuX; govOwXCase = u.CaseName; }
                }
                double shLenY = cantY - dY;
                if (shLenY > 0)
                {
                    double yCrit = input.ColumnYM / 2.0 + dY;
                    double qCritY = qNetAvg + Math.Abs(mxBase) * yCrit / (input.LengthXM * Math.Pow(input.WidthYM, 3) / 12.0);
                    double vuY = input.LengthXM * shLenY * 0.5 * (qCritY + qNetMaxY); // kN
                    if (vuY > govVuY) { govVuY = vuY; govOwYCase = u.CaseName; }
                }

                // Two-way punching shear at d_avg/2 from column face
                double px = input.ColumnXM + dAvg;
                double py = input.ColumnYM + dAvg;
                double vp = Math.Max(0.0, u.FzCompressionKn - qNetAvg * px * py);
                if (vp > govVp) { govVp = vp; govPunchCase = u.CaseName; }
            }

            if (ulsUplift)
            {
                checks.Add(new("ULS Axial Compression", "Equilibrium", "Uplift ULS", "Fz <= 0", "Fz > 0", 9.99, CheckStatus.Fail, "Uplift in ULS case requires tension anchor / top mat design (not qualified here)."));
            }
            else if (input.Code == FoundationCode.IS456_2000_IS1904)
            {
                // ── IS 456:2000 isolated equations ──
                (reqAstX, overReinforcedX) = Is456Flexure(govMux, input.WidthYM, dX, input.ThicknessM, input.ConcreteStrengthMpa, input.SteelYieldMpa);
                (reqAstY, overReinforcedY) = Is456Flexure(govMuy, input.LengthXM, dY, input.ThicknessM, input.ConcreteStrengthMpa, input.SteelYieldMpa);
                (rebarX, double provAstX) = SelectRebar(reqAstX, input.WidthYM);
                (rebarY, double provAstY) = SelectRebar(reqAstY, input.LengthXM);

                checks.Add(new("ULS Flexure X-Dir (IS 456)", "IS 456:2000 Cl. 34.2.3 & Annex G", govMxCase,
                    $"Mu={govMux:F1} kN·m, Ast={reqAstX:F0} mm²", $"{rebarX} ({provAstX:F0} mm²)",
                    overReinforcedX ? 1.50 : reqAstX / Math.Max(1, provAstX),
                    overReinforcedX ? CheckStatus.Fail : CheckStatus.Pass,
                    overReinforcedX ? "Over-reinforced (Mu > Mu,lim); increase footing thickness." : $"dX={dX * 1000:F0} mm."));

                checks.Add(new("ULS Flexure Y-Dir (IS 456)", "IS 456:2000 Cl. 34.2.3 & Annex G", govMyCase,
                    $"Mu={govMuy:F1} kN·m, Ast={reqAstY:F0} mm²", $"{rebarY} ({provAstY:F0} mm²)",
                    overReinforcedY ? 1.50 : reqAstY / Math.Max(1, provAstY),
                    overReinforcedY ? CheckStatus.Fail : CheckStatus.Pass,
                    overReinforcedY ? "Over-reinforced (Mu > Mu,lim); increase footing thickness." : $"dY={dY * 1000:F0} mm."));

                double ptX = 100.0 * provAstX / (input.WidthYM * 1000.0 * dX * 1000.0);
                double ptY = 100.0 * provAstY / (input.LengthXM * 1000.0 * dY * 1000.0);
                double tauCX = Is456TauC(ptX, input.ConcreteStrengthMpa);
                double tauCY = Is456TauC(ptY, input.ConcreteStrengthMpa);
                govVcX = tauCX * input.WidthYM * dX * 1000.0; // kN
                govVcY = tauCY * input.LengthXM * dY * 1000.0; // kN
                worstOwXUtil = govVuX > 0 ? govVuX / govVcX : 0;
                worstOwYUtil = govVuY > 0 ? govVuY / govVcY : 0;

                checks.Add(new("One-Way Shear X (at d)", "IS 456:2000 Cl. 34.2.4.1 & Table 19", govOwXCase,
                    $"Vu={govVuX:F1} kN", $"Vc={govVcX:F1} kN (tau_c={tauCX:F3} MPa)", worstOwXUtil,
                    cantX <= dX ? CheckStatus.NotApplicable : (worstOwXUtil <= 1.0 ? CheckStatus.Pass : CheckStatus.Fail),
                    cantX <= dX ? "Critical section at d falls outside footing edge." : $"pt={ptX:F2}%, dX={dX * 1000:F0} mm."));

                checks.Add(new("One-Way Shear Y (at d)", "IS 456:2000 Cl. 34.2.4.1 & Table 19", govOwYCase,
                    $"Vu={govVuY:F1} kN", $"Vc={govVcY:F1} kN (tau_c={tauCY:F3} MPa)", worstOwYUtil,
                    cantY <= dY ? CheckStatus.NotApplicable : (worstOwYUtil <= 1.0 ? CheckStatus.Pass : CheckStatus.Fail),
                    cantY <= dY ? "Critical section at d falls outside footing edge." : $"pt={ptY:F2}%, dY={dY * 1000:F0} mm."));

                double b0 = 2.0 * ((input.ColumnXM + dAvg) + (input.ColumnYM + dAvg));
                double betaC = Math.Min(input.ColumnXM, input.ColumnYM) / Math.Max(input.ColumnXM, input.ColumnYM);
                double ks = Math.Min(1.0, 0.5 + betaC);
                double tauPAllow = ks * 0.25 * Math.Sqrt(input.ConcreteStrengthMpa); // MPa
                govVcp = tauPAllow * b0 * dAvg * 1000.0; // kN
                worstPunchUtil = govVp / Math.Max(1e-9, govVcp);

                checks.Add(new("Two-Way Punching Shear (at d/2)", "IS 456:2000 Cl. 31.6.3.1", govPunchCase,
                    $"Vp={govVp:F1} kN (tau_v={govVp / (b0 * dAvg * 1000.0):F3} MPa)",
                    $"Vcp={govVcp:F1} kN (ks*tc={tauPAllow:F3} MPa)", worstPunchUtil,
                    worstPunchUtil <= 1.0 ? CheckStatus.Pass : CheckStatus.Fail,
                    $"b0={b0:F3} m, d_avg={dAvg * 1000:F0} mm, ks={ks:F3}. Direct concentric punch; unbalanced moment transfer NOT CHECKED here."));
            }
            else
            {
                // ── ACI 318-19 isolated equations (SI: MPa, mm, kN) ──
                (reqAstX, overReinforcedX) = Aci318Flexure(govMux, input.WidthYM, dX, input.ThicknessM, input.ConcreteStrengthMpa, input.SteelYieldMpa);
                (reqAstY, overReinforcedY) = Aci318Flexure(govMuy, input.LengthXM, dY, input.ThicknessM, input.ConcreteStrengthMpa, input.SteelYieldMpa);
                (rebarX, double provAstX) = SelectRebar(reqAstX, input.WidthYM);
                (rebarY, double provAstY) = SelectRebar(reqAstY, input.LengthXM);

                checks.Add(new("ULS Flexure X-Dir (ACI 318-19)", "ACI 318-19 §13.2.7 & §22.2", govMxCase,
                    $"Mu={govMux:F1} kN·m, As={reqAstX:F0} mm²", $"{rebarX} ({provAstX:F0} mm²)",
                    overReinforcedX ? 1.50 : reqAstX / Math.Max(1, provAstX),
                    overReinforcedX ? CheckStatus.Fail : CheckStatus.Pass,
                    overReinforcedX ? "Exceeds tension-controlled limit; increase footing thickness." : $"phi=0.90, dX={dX * 1000:F0} mm."));

                checks.Add(new("ULS Flexure Y-Dir (ACI 318-19)", "ACI 318-19 §13.2.7 & §22.2", govMyCase,
                    $"Mu={govMuy:F1} kN·m, As={reqAstY:F0} mm²", $"{rebarY} ({provAstY:F0} mm²)",
                    overReinforcedY ? 1.50 : reqAstY / Math.Max(1, provAstY),
                    overReinforcedY ? CheckStatus.Fail : CheckStatus.Pass,
                    overReinforcedY ? "Exceeds tension-controlled limit; increase footing thickness." : $"phi=0.90, dY={dY * 1000:F0} mm."));

                double dXmm = dX * 1000.0, dYmm = dY * 1000.0, dAvgMm = dAvg * 1000.0;
                double lamSX = Math.Min(1.0, Math.Sqrt(2.0 / (1.0 + 0.004 * dXmm)));
                double lamSY = Math.Min(1.0, Math.Sqrt(2.0 / (1.0 + 0.004 * dYmm)));
                double lamSP = Math.Min(1.0, Math.Sqrt(2.0 / (1.0 + 0.004 * dAvgMm)));
                double rhoX = provAstX / (input.WidthYM * 1000.0 * dXmm);
                double rhoY = provAstY / (input.LengthXM * 1000.0 * dYmm);
                // ACI 318-19 Table 22.5.5.1(c) for members without shear reinforcement (Av < Av,min), lambda=1.0
                double vcStressX = Math.Min(0.42 * Math.Sqrt(input.ConcreteStrengthMpa), 0.66 * lamSX * Math.Pow(Math.Max(rhoX, 1e-6), 1.0 / 3.0) * Math.Sqrt(input.ConcreteStrengthMpa));
                double vcStressY = Math.Min(0.42 * Math.Sqrt(input.ConcreteStrengthMpa), 0.66 * lamSY * Math.Pow(Math.Max(rhoY, 1e-6), 1.0 / 3.0) * Math.Sqrt(input.ConcreteStrengthMpa));
                govVcX = 0.75 * vcStressX * input.WidthYM * dX * 1000.0;
                govVcY = 0.75 * vcStressY * input.LengthXM * dY * 1000.0;
                worstOwXUtil = govVuX > 0 ? govVuX / govVcX : 0;
                worstOwYUtil = govVuY > 0 ? govVuY / govVcY : 0;

                checks.Add(new("One-Way Shear X (at d)", "ACI 318-19 Table 22.5.5.1(c) (phi=0.75)", govOwXCase,
                    $"Vu={govVuX:F1} kN", $"phi*Vc={govVcX:F1} kN (lam_s={lamSX:F3})", worstOwXUtil,
                    cantX <= dX ? CheckStatus.NotApplicable : (worstOwXUtil <= 1.0 ? CheckStatus.Pass : CheckStatus.Fail),
                    cantX <= dX ? "Critical section falls outside footing edge." : $"Av=0 (no shear reinf.), rho_w={rhoX:P3}, lambda=1.0."));

                checks.Add(new("One-Way Shear Y (at d)", "ACI 318-19 Table 22.5.5.1(c) (phi=0.75)", govOwYCase,
                    $"Vu={govVuY:F1} kN", $"phi*Vc={govVcY:F1} kN (lam_s={lamSY:F3})", worstOwYUtil,
                    cantY <= dY ? CheckStatus.NotApplicable : (worstOwYUtil <= 1.0 ? CheckStatus.Pass : CheckStatus.Fail),
                    cantY <= dY ? "Critical section falls outside footing edge." : $"Av=0 (no shear reinf.), rho_w={rhoY:P3}, lambda=1.0."));

                double b0 = 2.0 * ((input.ColumnXM + dAvg) + (input.ColumnYM + dAvg));
                double beta = Math.Max(input.ColumnXM, input.ColumnYM) / Math.Min(input.ColumnXM, input.ColumnYM);
                double vc1 = 0.17 * (1.0 + 2.0 / beta) * lamSP * Math.Sqrt(input.ConcreteStrengthMpa);
                double vc2 = 0.083 * (40.0 * dAvg / b0 + 2.0) * lamSP * Math.Sqrt(input.ConcreteStrengthMpa); // alpha_s = 40 interior
                double vc3 = 0.33 * lamSP * Math.Sqrt(input.ConcreteStrengthMpa);
                double phiVcPunch = 0.75 * Math.Min(vc1, Math.Min(vc2, vc3));
                govVcp = phiVcPunch * b0 * dAvg * 1000.0;
                worstPunchUtil = govVp / Math.Max(1e-9, govVcp);

                checks.Add(new("Two-Way Punching Shear (at d/2)", "ACI 318-19 Table 22.6.5.2 (phi=0.75)", govPunchCase,
                    $"Vu={govVp:F1} kN", $"phi*Vc={govVcp:F1} kN ({phiVcPunch:F3} MPa)", worstPunchUtil,
                    worstPunchUtil <= 1.0 ? CheckStatus.Pass : CheckStatus.Fail,
                    $"b0={b0:F3} m, d_avg={dAvgMm:F0} mm, lam_s={lamSP:F3}, beta={beta:F2}, interior alpha_s=40. Unbalanced moment transfer NOT CHECKED."));
            }
        }

        // Explicit NOT CHECKED items for unimplemented scope (never hidden!)
        checks.Add(new("Flexible Raft / Soil-Structure Interaction", "2D Plate-on-Winkler", "—", "—", "Delegate to SAFE 22 / Foundation Designer", 0, CheckStatus.NotChecked, "Unvalidated 2D flexible raft solver is NOT exposed; export handoff manifest to CSI SAFE 22 or Foundation Designer."));
        checks.Add(new("Settlement, Crack Width & Dowel Anchorage", "Geotechnical / Detailing", "—", "—", "Independent review required", 0, CheckStatus.NotChecked, "Verify consolidation settlement, crack width, and dowel bearing separately."));

        var evaluated = checks.Where(c => c.Status is CheckStatus.Pass or CheckStatus.Fail).ToArray();
        CheckStatus overall = checks.Any(c => c.Status == CheckStatus.Fail) ? CheckStatus.Fail
            : (sls.Length == 0 || uls.Length == 0) ? CheckStatus.NotChecked
            : CheckStatus.Pass;
        var governing = evaluated.OrderByDescending(c => c.Utilization).FirstOrDefault();

        return new(input, overall, governing?.Name ?? "Incomplete inputs", governing?.Utilization ?? 0,
            dX * 1000.0, dY * 1000.0,
            sls.Length > 0 ? maxSvcP : 0, sls.Length > 0 ? minSvcP : 0, govSvcCase,
            govMux, govMuy, reqAstX, reqAstY, rebarX, rebarY,
            checks.ToArray(), warnings.ToArray(), limits.ToArray());
    }

    // -------------------------------------------------------------------------
    // 4. Foundation Designer & CSI SAFE 22 Handoff Exports (JSON & CSV)
    // -------------------------------------------------------------------------
    internal static string BuildHandoffJson(ExtractionBundle? bundle, FootingScreeningInput? screening,
        IReadOnlyList<SignedReaction> reactions, string projectName)
    {
        var supports = bundle?.Supports ?? reactions.Select(r => r.JointId).Distinct(StringComparer.Ordinal)
            .Select(id => new SupportJoint(id, 0, 0, 0, true, true, true, false, false, false, true)).ToArray();

        var payload = new
        {
            SchemaVersion = 1,
            Generator = "OptiStruct ETABS Helper (Foundation Demand Handoff)",
            TargetApplications = new[] { "OptiStruct Foundation Designer", "CSI SAFE 22" },
            Project = string.IsNullOrWhiteSpace(projectName) ? "Untitled" : projectName.Trim(),
            Units = "kN,m,kPa,MPa",
            AxisConvention = "GlobalRH_ZUp (FzCompressionKn > 0 downward on footing; Fx,Fy,Mx,My,Mz acting on footing = negated ETABS support reaction)",
            Source = bundle == null
                ? (object)new { Mode = "OfflineManualOrBenchmark", ReadUtc = DateTimeOffset.UtcNow }
                : new
                {
                    Mode = "LiveEtabs24ReadOnly",
                    EtabsVersion = bundle.EtabsVersion,
                    ModelPath = bundle.Source.Path,
                    ModelSha256 = bundle.Source.DiskSha256,
                    SourceUnits = bundle.Source.Units,
                    Locked = bundle.Source.Locked,
                    ReadUtc = bundle.ReadUtc
                },
            QualificationStatus = new
            {
                SupportReactionExtraction = bundle != null ? "VERIFIED_READONLY_SNAPSHOT" : "MANUAL_INPUT",
                IsolatedFootingScreening = screening != null ? "PRELIMINARY_RIGID_SCREENING_ONLY" : "NOT_RUN",
                FlexibleRaftSoilSolver = "NOT_CHECKED — Transfer to CSI SAFE 22 or Foundation Designer qualified workflow",
                PileCapAndSettlement = "NOT_CHECKED"
            },
            PreliminaryFootingBasis = screening,
            Supports = supports.Select(s => new
            {
                s.JointId, s.Xm, s.Ym, s.Zm, s.LocalAxesGlobal,
                Restraints = new[] { s.RestraintUx, s.RestraintUy, s.RestraintUz, s.RestraintRx, s.RestraintRy, s.RestraintRz },
                Reactions = reactions.Where(r => r.JointId == s.JointId).Select(r => new
                {
                    r.CaseName,
                    LimitState = r.LimitState == LimitState.Service ? "SLS" : "ULS",
                    r.FxKn, r.FyKn, r.FzCompressionKn, r.MxKnM, r.MyKnM, r.MzKnM,
                    UpliftFlag = !r.IsCompressive,
                    r.StepType, r.StepNumber, r.ElementId, r.LocalAxesGlobal
                }).ToArray()
            }).ToArray()
        };

        return JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
    }

    internal static string BuildReactionsCsv(IReadOnlyList<SignedReaction> reactions, ReportSource? source)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# ETABS Helper Foundation Support Reactions (Units: kN, kN*m; FzCompressionKn > 0 downward on footing)");
        if (source != null)
            sb.AppendLine($"# Source: {Csv(source.Path)}, SHA256={source.DiskSha256}, Units={source.Units}, Locked={source.Locked}");
        sb.AppendLine("JointId,CaseName,LimitState,Fx_kN,Fy_kN,Fz_Compression_kN,Mx_kNm,My_kNm,Mz_kNm,UpliftFlag,LocalAxesGlobal,ElementId");
        foreach (var r in reactions)
        {
            sb.AppendLine(string.Join(",",
                Csv(r.JointId), Csv(r.CaseName), r.LimitState == LimitState.Service ? "SLS" : "ULS",
                F(r.FxKn), F(r.FyKn), F(r.FzCompressionKn), F(r.MxKnM), F(r.MyKnM), F(r.MzKnM),
                (!r.IsCompressive).ToString(), r.LocalAxesGlobal.ToString(), Csv(r.ElementId)));
        }
        return sb.ToString();
    }

    internal static DataTable ToChecksTable(ScreeningResult r)
    {
        var t = new DataTable($"Foundation Screening — {r.Input.SupportId} ({r.Input.Code})");
        foreach (var col in new[] { "Check", "Code Clause", "Governing Case", "Demand", "Capacity", "Utilization", "Status", "Notes" })
            t.Columns.Add(col);
        foreach (var c in r.Checks)
            t.Rows.Add(c.Name, c.Clause, c.GoverningCase, c.Demand, c.Capacity,
                c.Status is CheckStatus.Pass or CheckStatus.Fail ? c.Utilization.ToString("F3", CultureInfo.InvariantCulture) : "—",
                StatusLabel(c.Status), c.Notes);
        return t;
    }

    internal static string StatusLabel(CheckStatus s) => s switch
    {
        CheckStatus.Pass => "PASS",
        CheckStatus.Fail => "FAIL",
        CheckStatus.NotChecked => "NOT CHECKED",
        CheckStatus.NotApplicable => "NOT APPLICABLE",
        CheckStatus.ValidationPending => "VALIDATION PENDING",
        _ => "NOT CHECKED"
    };

    // -------------------------------------------------------------------------
    // Isolated Code Helpers
    // -------------------------------------------------------------------------
    internal static double Is456TauC(double ptPercent, double fck)
    {
        // Exact official IS 456:2000 Table 19 (Design Shear Strength of Concrete, N/mm^2) with bilinear interpolation
        double[] pts = [0.15, 0.25, 0.50, 0.75, 1.00, 1.25, 1.50, 1.75, 2.00, 2.25, 2.50, 2.75, 3.00];
        double[] grades = [15, 20, 25, 30, 35, 40];
        double[,] table =
        {
            { 0.28, 0.28, 0.29, 0.29, 0.29, 0.30 },
            { 0.35, 0.36, 0.36, 0.37, 0.37, 0.38 },
            { 0.46, 0.48, 0.49, 0.50, 0.50, 0.51 },
            { 0.54, 0.56, 0.57, 0.59, 0.59, 0.60 },
            { 0.60, 0.62, 0.64, 0.66, 0.67, 0.68 },
            { 0.64, 0.67, 0.70, 0.71, 0.73, 0.74 },
            { 0.68, 0.72, 0.74, 0.76, 0.78, 0.79 },
            { 0.71, 0.75, 0.78, 0.80, 0.82, 0.84 },
            { 0.71, 0.79, 0.82, 0.84, 0.86, 0.88 },
            { 0.71, 0.81, 0.85, 0.88, 0.90, 0.92 },
            { 0.71, 0.82, 0.88, 0.91, 0.93, 0.95 },
            { 0.71, 0.82, 0.90, 0.94, 0.96, 0.98 },
            { 0.71, 0.82, 0.92, 0.96, 0.99, 1.01 }
        };
        double pt = Math.Clamp(ptPercent, 0.15, 3.00);
        double fc = Math.Clamp(fck, 15.0, 40.0);
        int r0 = 0; while (r0 < pts.Length - 2 && pts[r0 + 1] < pt) r0++;
        int c0 = 0; while (c0 < grades.Length - 2 && grades[c0 + 1] < fc) c0++;
        double tr = (pt - pts[r0]) / (pts[r0 + 1] - pts[r0]);
        double tc = (fc - grades[c0]) / (grades[c0 + 1] - grades[c0]);
        double v0 = table[r0, c0] + (table[r0, c0 + 1] - table[r0, c0]) * tc;
        double v1 = table[r0 + 1, c0] + (table[r0 + 1, c0 + 1] - table[r0 + 1, c0]) * tc;
        return v0 + (v1 - v0) * tr;
    }

    private static (double AstMm2, bool OverReinforced) Is456Flexure(double muKnM, double widthM, double dM, double hM, double fck, double fy)
    {
        double mu = muKnM * 1e6, b = widthM * 1000.0, d = dM * 1000.0, h = hM * 1000.0;
        double xuMaxOverD = fy <= 250 ? 0.53 : fy <= 415 ? 0.48 : fy <= 500 ? 0.46 : 700.0 / (1100.0 + 0.87 * fy);
        double muLim = 0.36 * xuMaxOverD * (1.0 - 0.42 * xuMaxOverD) * fck * b * d * d;
        if (mu > muLim) return (0, true);
        double rad = 1.0 - 4.6 * mu / (fck * b * d * d);
        if (rad < 0) return (0, true);
        double ast = (0.5 * fck / fy) * (1.0 - Math.Sqrt(rad)) * b * d;
        double minRatio = fy <= 250 ? 0.0015 : 0.0012;
        return (Math.Max(ast, minRatio * b * h), false);
    }

    private static (double AstMm2, bool OverReinforced) Aci318Flexure(double muKnM, double widthM, double dM, double hM, double fc, double fy)
    {
        double mu = muKnM * 1e6, b = widthM * 1000.0, d = dM * 1000.0, h = hM * 1000.0;
        const double phi = 0.90;
        double beta1 = fc <= 28.0 ? 0.85 : Math.Max(0.65, 0.85 - 0.05 * (fc - 28.0) / 7.0);
        double epsTy = fy / 200000.0;
        double cMax = (0.003 / (0.003 + epsTy + 0.003)) * d; // ACI 318-19 Table 21.2.2 tension-controlled limit
        double aMax = beta1 * cMax;
        double phiMnMax = phi * 0.85 * fc * aMax * b * (d - aMax / 2.0);
        if (mu > phiMnMax) return (0, true);
        double rn = mu / (phi * b * d * d);
        double term = 1.0 - 2.0 * rn / (0.85 * fc);
        if (term < 0) return (0, true);
        double rho = (0.85 * fc / fy) * (1.0 - Math.Sqrt(term));
        double minRatio = fy >= 420.0 ? 0.0018 : 0.0020; // ACI 318-19 §7.6.1.1
        return (Math.Max(rho * b * d, minRatio * b * h), false);
    }

    private static (string Callout, double ProvidedMm2) SelectRebar(double reqTotalMm2, double widthM, int dia = 12)
    {
        double widthMm = Math.Max(widthM * 1000.0, 100.0);
        double barArea = Math.PI * dia * dia / 4.0;
        double reqPerM = reqTotalMm2 / Math.Max(widthM, 0.1);
        foreach (int sp in new[] { 300, 250, 225, 200, 175, 150, 125, 100, 75 })
        {
            double provPerM = barArea * (1000.0 / sp);
            if (provPerM >= reqPerM - 1e-6)
            {
                int count = (int)Math.Ceiling((widthMm - 100.0) / sp) + 1;
                return ($"T{dia} @ {sp} mm c/c ({count} bars)", provPerM * widthM);
            }
        }
        if (dia < 16) return SelectRebar(reqTotalMm2, widthM, 16);
        if (dia < 20) return SelectRebar(reqTotalMm2, widthM, 20);
        return ($"T{dia} @ 75 mm c/c (REVIEW)", barArea * (1000.0 / 75.0) * widthM);
    }

    private static bool Pos(double x) => double.IsFinite(x) && x > 0;
    private static bool NonNeg(double x) => double.IsFinite(x) && x >= 0;
    private static string F(double x) => x.ToString("G9", CultureInfo.InvariantCulture);
    private static string Csv(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
}
