using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Live ETABS 24 COM adapter portion of FoundationDemandEngine.
/// Pure SI calculation logic resides in FoundationDemandEngine.cs (zero ETABSv1 dependency).
/// </summary>
internal static partial class FoundationDemandEngine
{
    internal sealed record ExtractionBundle(ReportSource Source, string EtabsVersion, DateTimeOffset ReadUtc,
        SupportJoint[] Supports, SignedReaction[] Reactions, string[] Warnings, int ApiCallCount = 0);

    private static void RequireStaForCom()
    {
        if (OperatingSystem.IsWindows() && Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException(
                $"COM thread affinity violation: ETABS API must run on an STA thread (current: {Thread.CurrentThread.GetApartmentState()}).");
    }

    internal static (string Name, string Kind)[] ListCandidateSources(cSapModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        RequireStaForCom();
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

    internal static SupportJoint[] ReadRestrainedSupports(cSapModel model) =>
        ReadRestrainedSupports(model, out _);

    internal static SupportJoint[] ReadRestrainedSupports(cSapModel model, out int apiCalls)
    {
        ArgumentNullException.ThrowIfNull(model);
        RequireStaForCom();
        apiCalls = 0;
        var u = GravityUnits.From(model.GetPresentUnits()); apiCalls++;
        int n = 0; string[] names = [];
        apiCalls++;
        if (model.PointObj.GetNameList(ref n, ref names) != 0 || n < 0 || (n > 0 && names?.Length != n))
            throw new InvalidOperationException("ETABS could not return the point object list.");
        var supports = new List<SupportJoint>();
        for (int i = 0; i < n; i++)
        {
            string pt = names[i];
            bool[] r = [];
            apiCalls++;
            if (model.PointObj.GetRestraint(pt, ref r) != 0 || r?.Length != 6) continue;
            if (!r[2]) continue; // Require vertical UZ support restraint
            double x = 0, y = 0, z = 0;
            apiCalls++;
            if (model.PointObj.GetCoordCartesian(pt, ref x, ref y, ref z, "Global") != 0 ||
                !double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
                throw new InvalidOperationException($"Could not read coordinates of support joint '{pt}'.");
            double a = 0, b = 0, c = 0; bool adv = false;
            apiCalls++;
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
        RequireStaForCom();
        int apiCalls = 0;
        var requested = sourceClassifications.Where(kv => kv.Value != LimitState.Ignore).ToArray();
        if (requested.Length == 0)
            throw new InvalidDataException("Assign at least one load case or combination as Service (SLS) or Ultimate (ULS).");

        var before = ReportSource.Read(model); apiCalls += 4;
        if (!before.Locked)
            throw new InvalidOperationException("ETABS model is unlocked. Analyse and lock the model before extracting support reactions.");

        string version = ""; double numVer = 0;
        apiCalls++;
        if (model.GetVersion(ref version, ref numVer) != 0) version = "Unknown";

        var units = GravityUnits.From(model.GetPresentUnits()); apiCalls++;
        double kN = units.Kilonewtons;
        double kNm = units.Kilonewtons * units.Metres;

        int nStatus = 0; string[] statusNames = []; int[] statuses = [];
        apiCalls++;
        if (model.Analyze.GetCaseStatus(ref nStatus, ref statusNames, ref statuses) != 0 ||
            nStatus <= 0 || statusNames?.Length != nStatus || statuses?.Length != nStatus)
            throw new InvalidOperationException("Cannot verify ETABS analysis case statuses.");
        var finished = new HashSet<string>(
            Enumerable.Range(0, nStatus).Where(i => statuses[i] == 4).Select(i => statusNames[i]),
            StringComparer.OrdinalIgnoreCase);

        var warnings = new List<string>();
        var supports = ReadRestrainedSupports(model, out int supportCalls);
        apiCalls += supportCalls;
        if (supports.Length == 0)
            throw new InvalidOperationException("No vertically restrained (UZ) base support joints found in ETABS.");

        var activeNames = new Dictionary<string, LimitState>(StringComparer.Ordinal);
        foreach (var (name, ls) in requested)
        {
            bool selected = false;
            apiCalls++;
            if (model.Results.Setup.GetCaseSelectedForOutput(name, ref selected) == 0 && selected)
            {
                eLoadCaseType type = default; int sub = 0;
                apiCalls++;
                if (model.LoadCases.GetTypeOAPI(name, ref type, ref sub) != 0 || type != eLoadCaseType.LinearStatic || !finished.Contains(name))
                    throw new InvalidOperationException($"Case '{name}' must be a finished LinearStatic case.");
                activeNames[name] = ls;
            }
            else if ((apiCalls++ >= 0) && model.Results.Setup.GetComboSelectedForOutput(name, ref selected) == 0 && selected)
            {
                int comboType = -1;
                apiCalls++;
                if (model.RespCombo.GetTypeCombo(name, ref comboType) != 0 || comboType != 0)
                    throw new InvalidOperationException($"Combination '{name}' must be a Linear Additive combination (envelopes cannot supply concurrent vectors).");
                int cnt = 0; eCNameType[] types = []; string[] items = []; double[] factors = [];
                apiCalls++;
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
            apiCalls++;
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
                if (!string.IsNullOrWhiteSpace(elms[i]))
                {
                    apiCalls++;
                    if (model.PointElm.GetTransformationMatrix(elms[i], ref tmat) == 0 && tmat?.Length == 9)
                        elmGlobal = Enumerable.Range(0, 9).All(k => double.IsFinite(tmat[k]) && Math.Abs(tmat[k] - (k % 4 == 0 ? 1.0 : 0.0)) <= 1e-9);
                }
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

        apiCalls += 4;
        if (before != ReportSource.Read(model))
            throw new InvalidOperationException("ETABS model state, units, or lock changed during support reaction extraction.");

        return new(before, version, DateTimeOffset.UtcNow, supports, reactions.ToArray(), warnings.Distinct().ToArray(), apiCalls);
    }

    internal static string BuildHandoffJson(ExtractionBundle? bundle, FootingScreeningInput? screening,
        IReadOnlyList<SignedReaction> reactions, string projectName) =>
        BuildHandoffJsonCore(
            bundle == null ? null : new HandoffSourceInfo(bundle.EtabsVersion, bundle.Source.Path, bundle.Source.DiskSha256,
                bundle.Source.Units, bundle.Source.Locked, bundle.ReadUtc),
            bundle?.Supports, screening, reactions, projectName);

    internal static string BuildReactionsCsv(IReadOnlyList<SignedReaction> reactions, ReportSource? source) =>
        BuildReactionsCsvCore(reactions,
            source == null ? null : new HandoffSourceInfo(source.Version, source.Path, source.DiskSha256,
                source.Units, source.Locked, DateTimeOffset.UtcNow));
}
