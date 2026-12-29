using System.Data;
using System.Globalization;
using System.Net;
using System.Text;

namespace EtabsWindAutomation;

public enum WindPeriodMode
{
    ModalOrUser,
    CodeApproximate,
    EnvelopeModalAndApprox
}

public enum WindApproxPeriodFormula
{
    WallOrGeneralBaseDim,  // 0.09 H / sqrt(d) using base dimension
    WallOrGeneralTopDim,   // 0.09 H / sqrt(d) using top dimension
    MomentFrameStoreyCount // 0.1 n (IS 875 Cl. 9.1 Note 1a)
}

public enum GustForceDistributionMode
{
    EnvelopeBaseAndIncremental, // max(G0 * Fm, dVs) — conservative tall-building standard
    BaseGustFactorG0,           // G0 * Fm (IS 875 Cl. 10.2 s=0)
    IncrementalStoreyShearVs,   // Vs(i) - Vs(i+1) where Vs(i) = G(s_i) * sum_{k>=i} Fm_k
    DirectPerStoryGz,           // G(s_i) * Fm_i
    ZonedBaseGz                 // G(s_zone) * Fm_i per podium/tower setback zone (equals G0 if no setbacks)
}

public enum WindDepthMode
{
    BoundingBox,        // Overall bounding box depth d
    EquivalentSlabArea  // min(d, SlabArea / b) for curved / recessed footprints
}

public enum WindAcrossSectionMode
{
    TopStorey,          // Top exposed storey b, d
    TopZoneAverage,     // Height-weighted average b, d of top setback zone
    FullHeightAverage   // Height-weighted average b, d over full exposed height (b0h)
}

public enum WindMultiDiaphragmMode
{
    SumPartBreadths,      // Sum independent tower breadths across separate diaphragms
    UnionProjectedBreadth // Union projected width normal to wind
}

public enum WindCombinationRuleMode
{
    Companion80Percent,     // 1.0 AL + 0.8 AC and 0.8 AL + 1.0 AC
    Is875Clause10_4Full100  // Literal IS 875:2015 Cl. 10.4 simultaneous 1.0 AL ± 1.0 AC (all 4 quadrants)
}

public enum WindLoadApplicationMode
{
    DiaphragmUserLoads, // Native ETABS Auto Wind User Loads via DatabaseTables (+ centroidal fallback & readback)
    EqualJointLoads     // Equal share across every joint on the storey (+ per-joint readback)
}

public sealed record WindSetbackZone(
    int FromStorey1Based,
    int ToStorey1Based,
    int BaseStorey1Based);

public sealed record WindDiaphragmPart(
    string DiaphragmName,
    double XMinM,
    double XMaxM,
    double YMinM,
    double YMaxM,
    double CentroidXM,
    double CentroidYM,
    double SlabAreaM2 = 0.0)
{
    public double LxM => Math.Max(0.0, XMaxM - XMinM);
    public double LyM => Math.Max(0.0, YMaxM - YMinM);
}

public sealed record WindDiaphragmLoadShare(
    string DiaphragmName,
    double AlongShare,
    double AcrossShare,
    double CentroidXM,
    double CentroidYM);

public enum KaCalculationMode
{
    Unity,
    PerStoryTributaryArea,
    AreaWeightedAverage
}

public sealed record WindReturnPeriodSpec(
    int Years,
    string Purpose,
    bool Enabled = true,
    double DampingBeta = 0.02,
    bool UseServicePeriods = false,
    double? K1Override = null);

public sealed record WindStudioStoryInput(
    string Name,
    double ElevationM,
    double StoryHeightM,
    double WidthXM,
    double WidthYM,
    double MassTonnes = 0.0,
    bool ApplyLoad = true,
    double? CfXOverride = null,
    double? CfYOverride = null,
    int? TerrainXOverride = null,
    int? TerrainYOverride = null,
    double SlabAreaM2 = 0.0,
    string? DiaphragmName = null,
    IReadOnlyList<WindDiaphragmPart>? DiaphragmParts = null);

public sealed record WindStudioInput
{
    public string ProjectTitle { get; init; } = "Tall Building Wind Audit";
    public string City { get; init; } = "Mumbai";
    public double? VbOverrideMps { get; init; }
    public double BaseElevationM { get; init; } = 0.0;

    // Terrain & Annex B fetch
    public int TerrainNearX { get; init; } = 3;
    public int TerrainFarX { get; init; } = 3;
    public double FetchKmX { get; init; } = 0.0;
    public int TerrainNearY { get; init; } = 3;
    public int TerrainFarY { get; init; } = 3;
    public double FetchKmY { get; init; } = 0.0;
    public bool StrictCat4HeightClamp { get; init; } = true;

    // Site modifiers
    public double TopoFeatureHeightM { get; init; } = 0.0;
    public double TopoSlopeLengthM { get; init; } = 300.0;
    public double TopoLocationFactorS0 { get; init; } = 0.0;
    public double? K3Override { get; init; }
    public double CyclonicK4 { get; init; } = 1.0;
    public double InterferenceIF { get; init; } = 1.0;

    // Static factors
    public double DirectionalityKd { get; init; } = 0.90;
    public double CombinationKc { get; init; } = 1.00;
    public KaCalculationMode KaMode { get; init; } = KaCalculationMode.Unity;
    public double FrictionalDragCfPrime { get; init; } = 0.01;

    // Dynamics & periods
    public WindPeriodMode PeriodMode { get; init; } = WindPeriodMode.ModalOrUser;
    public WindApproxPeriodFormula ApproxFormula { get; init; } = WindApproxPeriodFormula.WallOrGeneralBaseDim;
    public double DesignTxSec { get; init; } = 2.40;
    public double DesignTySec { get; init; } = 2.00;
    public double ServiceTxSec { get; init; } = 2.05;
    public double ServiceTySec { get; init; } = 1.75;
    public double ModeShapeExponentK { get; init; } = 1.0;
    public double? CfsOverrideX { get; init; }
    public double? CfsOverrideY { get; init; }
    public GustForceDistributionMode GustMode { get; init; } = GustForceDistributionMode.EnvelopeBaseAndIncremental;
    public bool AlwaysUseGustFactor { get; init; } = true;
    public WindDepthMode DepthMode { get; init; } = WindDepthMode.BoundingBox;
    public WindAcrossSectionMode AcrossSectionMode { get; init; } = WindAcrossSectionMode.TopStorey;
    public WindMultiDiaphragmMode MultiDiaphragmMode { get; init; } = WindMultiDiaphragmMode.SumPartBreadths;
    public bool AutoDetectSetbackZones { get; init; } = false;
    public IReadOnlyList<WindSetbackZone> Zones { get; init; } = Array.Empty<WindSetbackZone>();
    public bool UseTopZoneMassForAcceleration { get; init; } = true;

    // Acceleration comfort (IS 875 Cl. 10.2.1 / 10.3.1 & IS 16700 Table 3)
    public double AccelDampingBeta { get; init; } = 0.011;
    public double AccelLimitMps2 { get; init; } = 0.18; // 0.18 Residential, 0.25 Mercantile
    public double? EtabsMeanTopDispXM { get; init; }
    public double? EtabsMeanTopDispYM { get; init; }

    public IReadOnlyList<WindReturnPeriodSpec> ReturnPeriods { get; init; } = DefaultReturnPeriods();
    public IReadOnlyList<WindStudioStoryInput> Stories { get; init; } = Array.Empty<WindStudioStoryInput>();

    public double ResolvedVbMps => VbOverrideMps is > 0
        ? VbOverrideMps.Value
        : Is875CodeTables.IndianCities.FirstOrDefault(c => c.City.Equals(City, StringComparison.OrdinalIgnoreCase)).VbMps is > 0 and var v
            ? v : 44.0;

    public static IReadOnlyList<WindReturnPeriodSpec> DefaultReturnPeriods() =>
    [
        new(50, "Strength design (ULS) — IS 875 Cl. 6.3.1", true, 0.02, false),
        new(20, "Service lateral drift (H/500) — IS 16700 Cl. 5.4.1", true, 0.02, true),
        new(10, "Combined peak acceleration — IS 16700 Cl. 6.2.3 & Table 3", true, 0.02, true),
        new(5,  "Along-wind peak acceleration — IS 875 Cl. 10.2.1", true, 0.02, true)
    ];
}

public sealed record WindStudioStoryResult(
    string StoryName,
    double ElevationAboveBaseM,
    double ExposedHeightM,
    double CutLevelS_M,
    double NormalBreadthB_M,
    double ParallelDepthD_M,
    double TributaryAreaAz_M2,
    double CfUsed,
    string TerrainNote,
    double StaticK2,
    double StaticVzMps,
    double StaticPzPa,
    double KaFactor,
    double StaticPdPa,
    double StaticForceKN,
    double HourlyK2i,
    double HourlyVzdMps,
    double HourlyPmPa,
    double MeanForceFmKN,
    double GustFactorGs,
    double BaseGustForceFaKN,
    double IncrementalForceFbKN,
    double FrictionDragKN,
    double FinalAlongForceKN,
    double FinalAcrossForceKN,
    double CumulativeAlongShearKN,
    double CumulativeAcrossShearKN,
    double ZoneGustFactorGz = 0.0,
    string? DiaphragmName = null,
    IReadOnlyList<WindDiaphragmLoadShare>? DiaphragmShares = null);

public sealed record WindStudioDirectionResult(
    WindDirection Direction,
    WindReturnPeriodSpec ReturnPeriod,
    bool UsedStaticMethod,
    bool IsWindSensitive,
    double TotalExposedHeightM,
    double HOverMinDim,
    double PeriodAlongSec,
    double PeriodAcrossSec,
    double FreqAlongHz,
    double FreqAcrossHz,
    double VbMps,
    double K1,
    string K1Source,
    double K3,
    double K4,
    double InterferenceIF,
    double TopHourlyVhMps,
    double TopHourlyPhPa,
    double TopTurbulenceIh,
    double RoughnessFactorR,
    double LengthScaleLhM,
    double AvgBreadthB0hM,
    double GustBaseG0,
    double GustTopG,
    double ReducedVelocityVr,
    double Turbulence2hOver3,
    double CfsAuto,
    double CfsUsed,
    IReadOnlyList<string> CfsTrace,
    double CrossBaseMomentMcKNm,
    double BaseShearStaticKN,
    double BaseShearAlongKN,
    double OverturningAlongKNm,
    double BaseShearAcrossKN,
    double OverturningAcrossCheckKNm,
    double FrictionTotalKN,
    bool HasMassData,
    double LinearMassM0KgPerM,
    double ModalMassMStarKg,
    double MeanTopDispM,
    double AccelAlongMps2,
    double AccelAcrossMps2,
    double AccelCombinedMps2,
    double AccelLimitMps2,
    bool AccelPassed,
    IReadOnlyList<WindStudioStoryResult> Stories,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<WindSetbackZone>? AppliedZones = null,
    string AcrossSectionNote = "",
    string LinearMassM0Note = "");

public sealed record WindReturnPeriodResult(
    WindReturnPeriodSpec ReturnPeriod,
    WindStudioDirectionResult X,
    WindStudioDirectionResult Y)
{
    internal sealed record Pattern(string Name, WindStudioDirectionResult Source, bool Across, int Sign)
    {
        internal bool GlobalX => (Source.Direction == WindDirection.X) != Across;
        internal double Force(WindStudioStoryResult row) => Sign * (Across ? row.FinalAcrossForceKN : row.FinalAlongForceKN);
    }

    // Use the exact same rows for preview and ETABS. Static directions have no across component.
    internal (Pattern[] Patterns, LoadCombinationRule[] Combinations) Plan(string prefix, bool combinations) =>
        Plan(prefix, combinations, WindCombinationRuleMode.Companion80Percent, includeIs456GravityCombos: false);

    internal (Pattern[] Patterns, LoadCombinationRule[] Combinations) Plan(
        string prefix,
        bool combinations,
        WindCombinationRuleMode comboMode,
        bool includeIs456GravityCombos = false,
        IReadOnlyList<string>? deadCases = null,
        IReadOnlyList<string>? liveCases = null)
    {
        if (prefix.Length is < 1 or > 25 || prefix.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-'))
            throw new ArgumentException("Use 1 to 25 letters, digits, underscores or hyphens for the pattern prefix.");
        var patterns = new List<Pattern>();
        var rules = new List<LoadCombinationRule>();
        var dlList = (deadCases ?? ["DEAD"]).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var llList = (liveCases ?? ["LIVE"]).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        bool isStrength = ReturnPeriod.Years >= 50;

        foreach (var d in new[] { X, Y })
        {
            string stem = $"{prefix}_{d.Direction}";
            patterns.Add(new($"{stem}_AL+", d, false, 1));
            patterns.Add(new($"{stem}_AL-", d, false, -1));
            if (d.UsedStaticMethod)
            {
                if (combinations && includeIs456GravityCombos)
                {
                    foreach (int sAl in new[] { 1, -1 })
                    {
                        string wCase = sAl > 0 ? $"{stem}_AL+" : $"{stem}_AL-";
                        string wTag = $"{stem}_{(sAl > 0 ? "P" : "M")}";
                        AppendGravityWindCombos(rules, wTag, [(wCase, 1.0)], isStrength, dlList, llList);
                    }
                }
                continue;
            }
            patterns.Add(new($"{stem}_AC+", d, true, 1));
            patterns.Add(new($"{stem}_AC-", d, true, -1));
            if (!combinations) continue;

            if (comboMode == WindCombinationRuleMode.Is875Clause10_4Full100)
            {
                // IS 875 (Part 3):2015 Cl. 10.4: along-wind and across-wind act simultaneously (100% ± 100%, 4 quadrants)
                int qIdx = 0;
                foreach (int sAl in new[] { 1, -1 })
                foreach (int sAc in new[] { 1, -1 })
                {
                    qIdx++;
                    string alName = sAl > 0 ? $"{stem}_AL+" : $"{stem}_AL-";
                    string acName = sAc > 0 ? $"{stem}_AC+" : $"{stem}_AC-";
                    string qName = $"{stem}_Q{qIdx}";
                    rules.Add(new LoadCombinationRule
                    {
                        Name = qName,
                        Terms =
                        [
                            new() { CaseName = alName, ScaleFactor = 1.0 },
                            new() { CaseName = acName, ScaleFactor = 1.0 }
                        ]
                    });
                    if (includeIs456GravityCombos)
                        AppendGravityWindCombos(rules, qName, [(alName, 1.0), (acName, 1.0)], isStrength, dlList, llList);
                }
            }
            else
            {
                foreach (int i in new[] { 1, 2 })
                    rules.Add(new LoadCombinationRule
                    {
                        Name = $"{prefix}_C{i}_{d.Direction}",
                        Terms = [new() { CaseName = $"{stem}_AL+", ScaleFactor = i == 1 ? 1 : .8 },
                                 new() { CaseName = $"{stem}_AC+", ScaleFactor = i == 1 ? .8 : 1 }]
                    });
                if (includeIs456GravityCombos)
                {
                    AppendGravityWindCombos(rules, $"{stem}_C1", [($"{stem}_AL+", 1.0), ($"{stem}_AC+", 0.8)], isStrength, dlList, llList);
                    AppendGravityWindCombos(rules, $"{stem}_C2", [($"{stem}_AL+", 0.8), ($"{stem}_AC+", 1.0)], isStrength, dlList, llList);
                }
            }
        }
        return (patterns.ToArray(), rules.ToArray());
    }

    private static void AppendGravityWindCombos(
        List<LoadCombinationRule> rules,
        string windTag,
        IReadOnlyList<(string CaseName, double Factor)> windTerms,
        bool isStrength,
        string[] deadCases,
        string[] liveCases)
    {
        void Add(string name, double fDl, double fLl, double fW)
        {
            var terms = new List<LoadCombinationTerm>();
            if (fDl != 0) foreach (string dl in deadCases) terms.Add(new() { CaseName = dl, ScaleFactor = fDl });
            if (fLl != 0) foreach (string ll in liveCases) terms.Add(new() { CaseName = ll, ScaleFactor = fLl });
            foreach (var (c, f) in windTerms) terms.Add(new() { CaseName = c, ScaleFactor = f * fW });
            rules.Add(new LoadCombinationRule { Name = name, Terms = terms });
        }

        if (isStrength)
        {
            // IS 456:2000 Table 18 ULS wind combinations
            Add($"ULS_1.5DL_1.5_{windTag}", 1.5, 0.0, 1.5);
            if (liveCases.Length > 0) Add($"ULS_1.2DL_1.2LL_1.2_{windTag}", 1.2, 1.2, 1.2);
            Add($"ULS_0.9DL_1.5_{windTag}", 0.9, 0.0, 1.5);
        }
        else
        {
            // IS 456:2000 Table 18 / IS 16700 SLS drift & comfort wind combination
            Add($"SLS_DL_LL_{windTag}", 1.0, liveCases.Length > 0 ? 1.0 : 0.0, 1.0);
        }
    }
}

public sealed record WindStudioReport(
    WindStudioInput Input,
    DateTimeOffset GeneratedAtUtc,
    double TotalExposedHeightM,
    double ApproxTxSec,
    double ApproxTySec,
    string ApproxNote,
    IReadOnlyList<WindReturnPeriodResult> ReturnPeriodResults,
    IReadOnlyList<string> GlobalWarnings);

/// <summary>
/// Clean-room full IS 875 (Part 3):2015 + IS 16700:2023 Wind Engineering Engine.
/// Evaluates static force coefficient (Cl. 7.2/7.4.2), Annex B terrain-change fetch,
/// Cl. 7.4.1 frictional drag, Cl. 9.1 sensitivity, Cl. 10.2 cut-level gust factor G(s)
/// (Base G0 / Incremental Vs / Envelope), Cl. 10.3 automatic Figs. 10-11 Cfs with exact
/// cross-wind integration, and Cl. 10.2.1/10.3.1 peak accelerations vs IS 16700 Table 3.
/// </summary>
public static class Is875WindStudioEngine
{
    public static IReadOnlyList<WindSetbackZone> SuggestZones(IReadOnlyList<WindStudioStoryInput> stories, double baseElevationM)
    {
        var exposed = stories
            .OrderBy(s => s.ElevationM)
            .Select(s => (Story: s, ZAbove: s.ElevationM - baseElevationM))
            .Where(t => t.ZAbove > 0.001 && t.Story.StoryHeightM > 0.001)
            .Select(t => t.Story)
            .ToArray();
        return SuggestZonesExposed(exposed);
    }

    private static IReadOnlyList<WindSetbackZone> SuggestZonesExposed(IReadOnlyList<WindStudioStoryInput> exposed)
    {
        var zones = new List<WindSetbackZone>();
        if (exposed.Count == 0) return zones;
        int start = 1;
        for (int i = 1; i < exposed.Count; i++)
        {
            double aPrev = exposed[i - 1].SlabAreaM2 > 0 ? exposed[i - 1].SlabAreaM2 : exposed[i - 1].WidthXM * exposed[i - 1].WidthYM;
            double aCurr = exposed[i].SlabAreaM2 > 0 ? exposed[i].SlabAreaM2 : exposed[i].WidthXM * exposed[i].WidthYM;
            if (aPrev > 0 && aCurr < 0.75 * aPrev)
            {
                zones.Add(new WindSetbackZone(start, i, start - 1));
                start = i + 1;
            }
        }
        zones.Add(new WindSetbackZone(start, exposed.Count, start - 1));
        return zones;
    }

    public static int ZoneBaseOf(IReadOnlyList<WindSetbackZone>? zones, int storey1Based)
    {
        if (zones == null || zones.Count == 0) return 0;
        int maxBase = 0;
        bool matched = false;
        foreach (var z in zones)
        {
            if (storey1Based >= z.FromStorey1Based && storey1Based <= z.ToStorey1Based)
            {
                maxBase = Math.Max(maxBase, z.BaseStorey1Based + 1);
                matched = true;
            }
        }
        return matched ? Math.Clamp(maxBase - 1, 0, Math.Max(0, storey1Based - 1)) : 0;
    }

    private sealed record MultiDiaEval(double B, double D, double Cf, IReadOnlyList<WindDiaphragmLoadShare> Shares);

    private static MultiDiaEval EvaluateMultiDiaphragm(
        IReadOnlyList<WindDiaphragmPart> parts,
        WindDirection dir,
        double h,
        WindMultiDiaphragmMode mode)
    {
        int count = parts.Count;
        double W0(WindDiaphragmPart p) => dir == WindDirection.X ? p.YMinM : p.XMinM;
        double W1(WindDiaphragmPart p) => dir == WindDirection.X ? p.YMaxM : p.XMaxM;
        double D0(WindDiaphragmPart p) => dir == WindDirection.X ? p.XMinM : p.YMinM;
        double D1(WindDiaphragmPart p) => dir == WindDirection.X ? p.XMaxM : p.YMaxM;

        int[] grp = Enumerable.Range(0, count).ToArray();
        int Root(int k) => grp[k] != k ? (grp[k] = Root(grp[k])) : k;
        for (int i = 0; i < count; i++)
        {
            for (int j = i + 1; j < count; j++)
            {
                if (parts[i].XMinM < parts[j].XMaxM - 0.01 && parts[j].XMinM < parts[i].XMaxM - 0.01 &&
                    parts[i].YMinM < parts[j].YMaxM - 0.01 && parts[j].YMinM < parts[i].YMaxM - 0.01)
                    grp[Root(i)] = Root(j);
            }
        }

        double UnionSpan(IEnumerable<WindDiaphragmPart> ps)
        {
            double span = 0.0, lo = double.NaN, hi = double.NaN;
            foreach (var p in ps.OrderBy(W0))
            {
                if (double.IsNaN(lo) || W0(p) > hi)
                {
                    if (!double.IsNaN(lo)) span += hi - lo;
                    lo = W0(p);
                    hi = W1(p);
                }
                else
                {
                    hi = Math.Max(hi, W1(p));
                }
            }
            return double.IsNaN(lo) ? 0.0 : span + (hi - lo);
        }

        double[] partB = new double[count];
        double[] partCf = new double[count];
        double sumB = 0.0, maxD = 0.0;

        foreach (var comp in Enumerable.Range(0, count).GroupBy(Root))
        {
            var members = comp.Select(k => parts[k]).ToList();
            double grpB = Math.Max(0.01, UnionSpan(members));
            double grpD = Math.Max(0.01, members.Max(D1) - members.Min(D0));
            double grpCf = Is875CodeTables.ForceCoefficientFig4(h / grpB, grpD / grpB);
            double sumRawW = comp.Sum(k => Math.Max(0.01, W1(parts[k]) - W0(parts[k])));
            foreach (int k in comp)
            {
                partB[k] = grpB * Math.Max(0.01, W1(parts[k]) - W0(parts[k])) / sumRawW;
                partCf[k] = grpCf;
            }
            sumB += grpB;
            maxD = Math.Max(maxD, grpD);
        }

        double totCfB = 0.0, totB = 0.0;
        for (int k = 0; k < count; k++)
        {
            totCfB += partCf[k] * partB[k];
            totB += partB[k];
        }
        var shares = new List<WindDiaphragmLoadShare>(count);
        for (int k = 0; k < count; k++)
        {
            shares.Add(new WindDiaphragmLoadShare(
                parts[k].DiaphragmName,
                totCfB > 0 ? partCf[k] * partB[k] / totCfB : 1.0 / count,
                totB > 0 ? partB[k] / totB : 1.0 / count,
                parts[k].CentroidXM,
                parts[k].CentroidYM));
        }

        double effB = mode == WindMultiDiaphragmMode.UnionProjectedBreadth ? Math.Max(0.01, UnionSpan(parts)) : Math.Max(0.01, sumB);
        double effCf = totB > 0 ? totCfB / totB : 1.2;
        return new MultiDiaEval(effB, maxD, effCf, shares);
    }

    public static WindStudioReport Evaluate(WindStudioInput input)
    {
        var exposed = input.Stories
            .OrderBy(s => s.ElevationM)
            .Select(s => (Story: s, ZAbove: s.ElevationM - input.BaseElevationM))
            .Where(t => t.ZAbove > 0.001 && t.Story.StoryHeightM > 0.001)
            .Select(t => (t.Story, Hi: Math.Min(t.Story.StoryHeightM, t.ZAbove), Z: t.ZAbove))
            .ToArray();

        if (exposed.Length == 0)
            throw new ArgumentException("At least one storey must lie above the wind base elevation.");

        double h = exposed[^1].Z;
        var globalWarnings = new List<string>();
        if (h > 150.0)
            globalWarnings.Add($"Exposed height H = {h:F1} m > 150 m: IS 16700:2023 Cl. 6.2.1 requires a site-specific wind tunnel study.");

        // Approximate periods per IS 875 Cl. 9.1 Note 1
        double approxTx, approxTy;
        string approxNote;
        if (input.ApproxFormula == WindApproxPeriodFormula.MomentFrameStoreyCount)
        {
            approxTx = approxTy = 0.1 * input.Stories.Count;
            approxNote = $"T = 0.1n = {approxTx:F3} s (n={input.Stories.Count} storeys, IS 875 Cl. 9.1 Note 1a)";
        }
        else
        {
            var refSt = input.ApproxFormula == WindApproxPeriodFormula.WallOrGeneralTopDim ? exposed[^1].Story : exposed[0].Story;
            double dx = Math.Max(0.1, refSt.WidthXM);
            double dy = Math.Max(0.1, refSt.WidthYM);
            approxTx = 0.09 * h / Math.Sqrt(dx);
            approxTy = 0.09 * h / Math.Sqrt(dy);
            approxNote = $"T = 0.09H/sqrt(d) at {refSt.Name} (H={h:F1} m, dx={dx:F1} m -> Tx={approxTx:F3} s, dy={dy:F1} m -> Ty={approxTy:F3} s)";
        }

        var results = new List<WindReturnPeriodResult>();
        foreach (var rp in input.ReturnPeriods.Where(r => r.Enabled))
        {
            double txUser = rp.UseServicePeriods ? input.ServiceTxSec : input.DesignTxSec;
            double tyUser = rp.UseServicePeriods ? input.ServiceTySec : input.DesignTySec;
            double txUse = input.PeriodMode == WindPeriodMode.CodeApproximate ? approxTx : txUser;
            double tyUse = input.PeriodMode == WindPeriodMode.CodeApproximate ? approxTy : tyUser;

            var dirX = EvaluateDirection(input, exposed, rp, WindDirection.X, txUse, tyUse);
            var dirY = EvaluateDirection(input, exposed, rp, WindDirection.Y, tyUse, txUse);

            if (input.PeriodMode == WindPeriodMode.EnvelopeModalAndApprox && txUser > 0 && tyUser > 0)
            {
                var altX = EvaluateDirection(input, exposed, rp, WindDirection.X, approxTx, approxTy);
                var altY = EvaluateDirection(input, exposed, rp, WindDirection.Y, approxTy, approxTx);
                dirX = EnvelopeDirection(dirX, altX);
                dirY = EnvelopeDirection(dirY, altY);
            }

            results.Add(new WindReturnPeriodResult(rp, dirX, dirY));
        }

        return new WindStudioReport(input, DateTimeOffset.UtcNow, h, approxTx, approxTy, approxNote, results, globalWarnings);
    }

    private static WindStudioDirectionResult EvaluateDirection(
        WindStudioInput input,
        (WindStudioStoryInput Story, double Hi, double Z)[] ex,
        WindReturnPeriodSpec rp,
        WindDirection dir,
        double periodAlong,
        double periodAcross)
    {
        int n = ex.Length;
        double h = ex[^1].Z;
        var warnings = new List<string>();
        double vb = input.ResolvedVbMps;
        string k1Source;
        double k1;
        if (rp.K1Override is > 0)
        {
            k1 = rp.K1Override.Value;
            k1Source = "User override";
        }
        else
        {
            k1 = Is875CodeTables.RiskCoefficientK1(rp.Years, vb, out k1Source);
        }
        double k3 = input.K3Override is > 0 ? input.K3Override.Value
            : Is875CodeTables.TopographyK3(input.TopoFeatureHeightM, input.TopoSlopeLengthM, input.TopoLocationFactorS0, out _);
        double k4 = input.CyclonicK4;
        double iF = input.InterferenceIF;
        double beta = Math.Max(0.001, rp.DampingBeta);
        double tA = periodAlong > 0 ? periodAlong : 1.0;
        double tC = periodAcross > 0 ? periodAcross : 1.0;
        double fa = 1.0 / tA;
        double fc = 1.0 / tC;

        int tcNear = Math.Clamp(dir == WindDirection.X ? input.TerrainNearX : input.TerrainNearY, 1, 4);
        int tcFar = Math.Clamp(dir == WindDirection.X ? input.TerrainFarX : input.TerrainFarY, 1, 4);
        double fetchKm = dir == WindDirection.X ? input.FetchKmX : input.FetchKmY;
        if (fetchKm <= 0 && tcNear != tcFar)
        {
            fetchKm = tcNear > tcFar ? 0.2 : 50.0;
            warnings.Add($"Wind {dir}: Terrain change TC{tcFar}->TC{tcNear} without fetch distance; used conservative {fetchKm:F1} km.");
        }
        double hx = Is875CodeTables.DevelopedHeightHx(fetchKm <= 0 ? 50.0 : fetchKm, tcNear);
        double k2Hx = Is875CodeTables.StaticK2(hx, tcFar);
        double k2iHx = Is875CodeTables.HourlyMeanK2i(hx, tcFar, input.StrictCat4HeightClamp);

        double[] b = ex.Select(e => dir == WindDirection.X ? e.Story.WidthYM : e.Story.WidthXM).ToArray();
        double[] d = ex.Select(e => dir == WindDirection.X ? e.Story.WidthXM : e.Story.WidthYM).ToArray();
        double[] hi = ex.Select(e => e.Hi).ToArray();
        double[] z = ex.Select(e => e.Z).ToArray();
        double[] sCut = Enumerable.Range(0, n).Select(i => z[i] - hi[i]).ToArray();

        // Equivalent depth mode for non-rectangular / curved slabs (d_eff = min(d, SlabArea / b))
        if (input.DepthMode == WindDepthMode.EquivalentSlabArea)
        {
            for (int i = 0; i < n; i++)
            {
                var st = ex[i].Story;
                if ((st.DiaphragmParts == null || st.DiaphragmParts.Count < 2) && st.SlabAreaM2 > 0 && b[i] > 0)
                    d[i] = Math.Min(d[i], st.SlabAreaM2 / b[i]);
            }
        }

        // Multi-diaphragm overlapping-union breadth, composite Cf & per-diaphragm load shares
        var multiEval = new MultiDiaEval?[n];
        for (int i = 0; i < n; i++)
        {
            var parts = ex[i].Story.DiaphragmParts;
            if (parts is { Count: >= 2 })
            {
                multiEval[i] = EvaluateMultiDiaphragm(parts, dir, h, input.MultiDiaphragmMode);
                b[i] = multiEval[i]!.B;
                d[i] = multiEval[i]!.D;
            }
        }

        // Resolve setback zones (explicit or auto-detected via 75% floor-area drop threshold)
        var activeZones = input.Zones is { Count: > 0 }
            ? input.Zones
            : input.AutoDetectSetbackZones
                ? SuggestZonesExposed(ex.Select(e => e.Story).ToArray())
                : Array.Empty<WindSetbackZone>();

        // Tributary area Az at each floor level (half story below + half story above)
        double[] az = new double[n];
        for (int i = 0; i < n; i++)
            az[i] = b[i] * hi[i] * 0.5 + (i + 1 < n ? b[i + 1] * hi[i + 1] * 0.5 : 0.0);
        double azSum = az.Sum();
        double kaWeighted = azSum > 0 ? az.Sum(a => Is875CodeTables.AreaAveragingKa(a) * a) / azSum : 1.0;

        int ResolveTerrain(int idx, out string note)
        {
            int? ovr = dir == WindDirection.X ? ex[idx].Story.TerrainXOverride : ex[idx].Story.TerrainYOverride;
            if (ovr is >= 1 and <= 4) { note = $"TC{ovr.Value} (override)"; return ovr.Value; }
            if (tcNear == tcFar) { note = $"TC{tcNear}"; return tcNear; }
            if (tcNear > tcFar)
            {
                bool inNear = z[idx] <= hx;
                note = inNear ? $"TC{tcNear} (<=hx)" : $"TC{tcFar} (>hx)";
                return inNear ? tcNear : tcFar;
            }
            bool above = z[idx] > hx;
            note = above ? $"TC{tcFar} (>hx)" : $"TC{tcNear}/TC{tcFar}@hx";
            return above ? tcFar : tcNear;
        }

        double ResolveK2(int idx, bool isStatic, out string note)
        {
            int? ovr = dir == WindDirection.X ? ex[idx].Story.TerrainXOverride : ex[idx].Story.TerrainYOverride;
            double Eval(double elev, int tc) => isStatic
                ? Is875CodeTables.StaticK2(elev, tc)
                : Is875CodeTables.HourlyMeanK2i(elev, tc, input.StrictCat4HeightClamp);

            if (ovr is >= 1 and <= 4) { note = $"TC{ovr.Value} (override)"; return Eval(z[idx], ovr.Value); }
            if (tcNear == tcFar) { note = $"TC{tcNear}"; return Eval(z[idx], tcNear); }
            if (tcNear > tcFar)
            {
                bool inNear = z[idx] <= hx;
                note = inNear ? $"TC{tcNear} (Annex B-1 <=hx)" : $"TC{tcFar} (Annex B-1 >hx)";
                return Eval(z[idx], inNear ? tcNear : tcFar);
            }
            if (z[idx] > hx) { note = $"TC{tcFar} (Annex B-2 >hx)"; return Eval(z[idx], tcFar); }
            double cap = isStatic ? k2Hx : k2iHx;
            double valNear = Eval(z[idx], tcNear);
            note = valNear <= cap ? $"TC{tcNear} (Annex B-2)" : $"TC{tcFar}@hx cap";
            return Math.Min(valNear, cap);
        }

        int tcTop = ResolveTerrain(n - 1, out _);

        // Per-storey static & mean-wind forces
        double[] cf = new double[n], k2Arr = new double[n], vzArr = new double[n], pzArr = new double[n];
        double[] kaArr = new double[n], pdArr = new double[n], fStaticArr = new double[n];
        double[] k2iArr = new double[n], vzdArr = new double[n], pmArr = new double[n], fmArr = new double[n];
        string[] tcLabels = new string[n];

        for (int i = 0; i < n; i++)
        {
            double? cfOvr = dir == WindDirection.X ? ex[i].Story.CfXOverride : ex[i].Story.CfYOverride;
            cf[i] = cfOvr is > 0 ? cfOvr.Value
                : multiEval[i] != null ? multiEval[i]!.Cf
                : Is875CodeTables.ForceCoefficientFig4(h / Math.Max(0.1, b[i]), d[i] / Math.Max(0.1, b[i]));
            k2Arr[i] = ResolveK2(i, true, out tcLabels[i]);
            vzArr[i] = vb * k1 * k2Arr[i] * k3 * k4;
            pzArr[i] = 0.6 * vzArr[i] * vzArr[i];
            kaArr[i] = input.KaMode switch
            {
                KaCalculationMode.PerStoryTributaryArea => Is875CodeTables.AreaAveragingKa(az[i]),
                KaCalculationMode.AreaWeightedAverage => kaWeighted,
                _ => 1.0
            };
            pdArr[i] = Math.Max(input.DirectionalityKd * kaArr[i] * input.CombinationKc * pzArr[i], 0.70 * pzArr[i]);
            fStaticArr[i] = cf[i] * az[i] * pdArr[i] * iF / 1000.0;

            k2iArr[i] = ResolveK2(i, false, out _);
            vzdArr[i] = vb * k1 * k2iArr[i] * k3 * k4;
            pmArr[i] = 0.6 * vzdArr[i] * vzdArr[i];
            fmArr[i] = cf[i] * az[i] * pmArr[i] * iF / 1000.0;
        }

        // Cl. 9.1 Wind Sensitivity Check
        double minTopDim = Math.Max(0.1, Math.Min(ex[^1].Story.WidthXM, ex[^1].Story.WidthYM));
        double hOverMinDim = h / minTopDim;
        bool sensitive = hOverMinDim > 5.0 || fa < 1.0;
        bool useStatic = !sensitive && !input.AlwaysUseGustFactor;
        if (!sensitive)
        {
            warnings.Add($"Wind {dir}: H/b_min = {hOverMinDim:F2} <= 5.0 and fa = {fa:F2} Hz >= 1.0 Hz (not wind-sensitive per IS 875 Cl. 9.1). " +
                         (useStatic ? "Using Force Coefficient Static Method (Cl. 7.4.2)." : "Gust Factor Method forced by user option."));
        }
        if (tA > 5.0)
            warnings.Add($"Wind {dir}: Period T = {tA:F2} s > 5.0 s — IS 16700 Cl. 6.2.1 requires a wind tunnel study.");

        // Cl. 10.2 Gust Factor at cut level s
        double vh = vzdArr[n - 1];
        double ph = pmArr[n - 1];
        double ih = Is875CodeTables.TurbulenceIntensityIz(h, tcTop, input.StrictCat4HeightClamp);
        double rRough = 2.0 * ih;
        double gv = tcTop <= 2 ? 3.0 : 4.0;
        double lh = (tcTop <= 3 ? 85.0 : 70.0) * Math.Pow(h / 10.0, 0.25);
        double b0h = Enumerable.Range(0, n).Sum(i => b[i] * hi[i]) / h;
        double gR = Math.Sqrt(2.0 * Math.Log(3600.0 * fa));
        double nRed = fa * lh / Math.Max(0.1, vh);
        double eSpec = Math.PI * nRed / Math.Pow(1.0 + 70.8 * nRed * nRed, 5.0 / 6.0);
        double sSize = 1.0 / ((1.0 + 3.5 * fa * h / Math.Max(0.1, vh)) * (1.0 + 4.0 * fa * b0h / Math.Max(0.1, vh)));
        double resTerm = gR * gR * sSize * eSpec / beta;

        double ComputeGustAtLevel(double sLev)
        {
            double bArea = 0.0;
            for (int k = 0; k < n; k++)
                if (z[k] > sLev + 1e-4) bArea += b[k] * hi[k];
            double bsh = bArea / Math.Max(0.1, h - sLev);
            double bs = 1.0 / (1.0 + Math.Sqrt(0.26 * Math.Pow(h - sLev, 2.0) + 0.46 * bsh * bsh) / lh);
            double phi = gv * ih * Math.Sqrt(bs) / 2.0;
            double hs = 1.0 + Math.Pow(sLev / h, 2.0);
            return 1.0 + rRough * Math.Sqrt(gv * gv * bs * Math.Pow(1.0 + phi, 2.0) + hs * resTerm);
        }

        double g0 = ComputeGustAtLevel(0.0);
        double[] gsArr = new double[n];
        double[] vsArr = new double[n];
        double cumFm = 0.0;
        for (int i = n - 1; i >= 0; i--)
        {
            gsArr[i] = ComputeGustAtLevel(sCut[i]);
            cumFm += fmArr[i];
            vsArr[i] = gsArr[i] * cumFm;
        }
        double gTop = gsArr[n - 1];

        // Zone-based cut-level gust factor G(s_zone) per podium/tower setback zone
        double[] gzArr = new double[n];
        for (int i = 0; i < n; i++)
        {
            int zb = ZoneBaseOf(activeZones, i + 1);
            double sZone = zb > 0 ? z[zb - 1] : 0.0;
            gzArr[i] = ComputeGustAtLevel(sZone);
        }

        // Cl. 10.3 Across-Wind Base Bending Moment Mc & Exact Story Integral
        int topZoneBase = ZoneBaseOf(activeZones, n);
        double bt, dt;
        string acrossSectionNote;
        if (input.AcrossSectionMode == WindAcrossSectionMode.TopZoneAverage)
        {
            double hPart = 0.0, bPart = 0.0, dPart = 0.0;
            for (int k = topZoneBase; k < n; k++)
            {
                hPart += hi[k];
                bPart += b[k] * hi[k];
                dPart += d[k] * hi[k];
            }
            bt = hPart > 0 ? bPart / hPart : b[n - 1];
            dt = hPart > 0 ? dPart / hPart : d[n - 1];
            acrossSectionNote = $"Height-weighted avg of top zone ({ex[topZoneBase].Story.Name}..{ex[n - 1].Story.Name}): b={bt:F2} m, d={dt:F2} m";
        }
        else if (input.AcrossSectionMode == WindAcrossSectionMode.FullHeightAverage)
        {
            bt = Enumerable.Range(0, n).Sum(k => b[k] * hi[k]) / h;
            dt = Enumerable.Range(0, n).Sum(k => d[k] * hi[k]) / h;
            acrossSectionNote = $"Full-height average (b0h, d0h): b={bt:F2} m, d={dt:F2} m";
        }
        else
        {
            bt = b[n - 1];
            dt = d[n - 1];
            acrossSectionNote = $"Top storey ({ex[n - 1].Story.Name}): b={bt:F2} m, d={dt:F2} m";
        }

        double i23 = Is875CodeTables.TurbulenceIntensityIz(2.0 * h / 3.0, tcTop, input.StrictCat4HeightClamp);
        double vr = vh / Math.Max(1e-6, fc * bt);
        var cfsTrace = new List<string>();
        double cfsAuto = Is875CodeTables.CrossWindSpectrumCfs(vr, i23, h / Math.Max(0.1, bt), dt / Math.Max(0.1, bt), cfsTrace);
        double? cfsOvr = dir == WindDirection.X ? input.CfsOverrideX : input.CfsOverrideY;
        double cfsUsed = cfsOvr is > 0 ? cfsOvr.Value : cfsAuto;
        if (vr < 2.0 || vr > 18.0)
            warnings.Add($"Wind {dir}: Reduced velocity Vr = {vr:F2} outside IS 875 Figs. 10-11 range [2..18] — Cfs clamped; verify via override or wind tunnel.");
        if (dt / Math.Max(0.1, bt) is < 0.5 or > 2.0)
            warnings.Add($"Wind {dir}: Top aspect d/b = {dt / Math.Max(0.1, bt):F2} outside Fig. 11 range [0.5..2.0].");
        foreach (var nonRect in ex.Select(e => e.Story).Where(s => s.SlabAreaM2 > 0 && s.WidthXM * s.WidthYM > 0 && s.SlabAreaM2 / (s.WidthXM * s.WidthYM) < 0.85).Take(1))
        {
            warnings.Add($"Wind {dir}: Non-rectangular floor plan ({nonRect.Name}: slab area {nonRect.SlabAreaM2 / (nonRect.WidthXM * nonRect.WidthYM):P0} of bbox); " +
                         $"depth mode = {input.DepthMode}. Verify Fig. 4 Cf against wind-tunnel data where applicable.");
        }

        double gh = Math.Sqrt(2.0 * Math.Log(3600.0 * fc));
        double mcKNm = 0.5 * gh * ph * bt * h * h * (1.06 - 0.06 * input.ModeShapeExponentK) * Math.Sqrt(Math.PI * cfsUsed / beta) / 1000.0;

        // Build per-storey final forces + Cl. 7.4.1 Frictional Drag
        double[] fAlong = new double[n], fAcross = new double[n], fFric = new double[n];
        double[] fA = new double[n], fB = new double[n];
        for (int i = 0; i < n; i++)
        {
            fA[i] = g0 * fmArr[i];
            fB[i] = vsArr[i] - (i + 1 < n ? vsArr[i + 1] : 0.0);

            // Cl. 7.4.1 Frictional drag when d > 4 * min(h, b)
            if (input.FrictionalDragCfPrime > 0)
            {
                double excessD = d[i] - 4.0 * Math.Min(h, b[i]);
                if (excessD > 0)
                {
                    double drag = input.FrictionalDragCfPrime * excessD * 2.0 * hi[i] * pdArr[i] / 1000.0;
                    if (i == n - 1) drag += input.FrictionalDragCfPrime * excessD * b[i] * pdArr[i] / 1000.0;
                    fFric[i] = drag;
                }
            }

            if (!ex[i].Story.ApplyLoad) continue;

            if (useStatic)
            {
                fAlong[i] = fStaticArr[i] + fFric[i];
                fAcross[i] = 0.0;
            }
            else
            {
                double dyn = input.GustMode switch
                {
                    GustForceDistributionMode.BaseGustFactorG0 => fA[i],
                    GustForceDistributionMode.IncrementalStoreyShearVs => fB[i],
                    GustForceDistributionMode.DirectPerStoryGz => gsArr[i] * fmArr[i],
                    GustForceDistributionMode.ZonedBaseGz => gzArr[i] * fmArr[i],
                    _ => Math.Max(fA[i], fB[i])
                };
                fAlong[i] = dyn + fFric[i];

                // Exact analytical integral of wz = 3*Mc*z/h^3 over tributary band [z1, z2]
                double z1 = z[i] - hi[i] * 0.5;
                double z2 = i + 1 < n ? z[i] + hi[i + 1] * 0.5 : z[i];
                fAcross[i] = (3.0 * mcKNm / (h * h * h)) * 0.5 * (z2 * z2 - z1 * z1) * iF;
            }
        }

        double[] shearAl = new double[n], shearAc = new double[n];
        double sAl = 0, sAc = 0;
        for (int i = n - 1; i >= 0; i--)
        {
            sAl += fAlong[i];
            sAc += fAcross[i];
            shearAl[i] = sAl;
            shearAc[i] = sAc;
        }

        double vAlong = fAlong.Sum();
        double mAlong = Enumerable.Range(0, n).Sum(i => fAlong[i] * z[i]);
        double vAcross = fAcross.Sum();
        double mAcrossCheck = Enumerable.Range(0, n).Sum(i => fAcross[i] * z[i]);
        double vStatic = fStaticArr.Sum();
        double fFricTotal = fFric.Sum();

        if (!useStatic && vAlong > 1e-6 && vAcross > 1.5 * vAlong)
            warnings.Add($"Wind {dir}: Across-wind base shear ({vAcross:F0} kN) > 1.5 × Along-wind ({vAlong:F0} kN) — wind tunnel testing advisable.");

        // Cl. 10.2.1 & 10.3.1 Peak Accelerations vs IS 16700 Table 3
        // Keep force calculations available, but never pass a partial or ambiguous mass roster.
        double totalMassKg = ex.Sum(e => e.Story.MassTonnes) * 1000.0;
        bool hasMass = double.IsFinite(totalMassKg) && totalMassKg > 1.0 &&
            ex.All(e => !string.IsNullOrWhiteSpace(e.Story.Name) && e.Story.MassTonnes > 0) &&
            ex.Select(e => e.Story.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == n;
        if (!hasMass)
            warnings.Add("Peak acceleration NOT CHECKED. Each exposed storey needs a unique name and a verified positive mass in tonnes.");
        double m0 = hasMass ? totalMassKg / h : 0.0;
        string m0Note = hasMass ? $"Full height M/H = {m0 / 1000.0:F1} t/m" : "";
        if (hasMass && input.UseTopZoneMassForAcceleration &&
            input.AcrossSectionMode != WindAcrossSectionMode.FullHeightAverage &&
            topZoneBase > 0 && topZoneBase < n)
        {
            double topMassKg = 0.0, topH = 0.0;
            for (int k = topZoneBase; k < n; k++)
            {
                topMassKg += Math.Max(0.0, ex[k].Story.MassTonnes) * 1000.0;
                topH += hi[k];
            }
            if (topMassKg > 1.0 && topH > 0.1)
            {
                m0 = topMassKg / topH;
                m0Note = $"Top setback zone ({ex[topZoneBase].Story.Name}..{ex[n - 1].Story.Name}): m0 = {m0 / 1000.0:F1} t/m (excludes podium mass)";
            }
        }
        double mStar = 0.0, genForce = 0.0;
        double xMean = 0.0, aAlong = 0.0, aAcross = 0.0, aComb = 0.0;
        if (hasMass)
        {
            for (int i = 0; i < n; i++)
            {
                double psi = Math.Pow(z[i] / h, input.ModeShapeExponentK);
                mStar += ex[i].Story.MassTonnes * 1000.0 * psi * psi;
                genForce += fmArr[i] * 1000.0 * psi;
            }
            double omegaA = 2.0 * Math.PI * fa;
            double? etabsMean = dir == WindDirection.X ? input.EtabsMeanTopDispXM : input.EtabsMeanTopDispYM;
            xMean = etabsMean is > 0 ? etabsMean.Value : (mStar > 0 ? genForce / (omegaA * omegaA * mStar) : 0.0);
            double betaAcc = Math.Max(0.001, input.AccelDampingBeta);
            aAlong = omegaA * omegaA * xMean * gR * rRough * Math.Sqrt(sSize * eSpec / betaAcc);
            aAcross = 1.5 * gh * ph * bt / m0 * (0.76 + 0.24 * input.ModeShapeExponentK) * Math.Sqrt(Math.PI * cfsUsed / betaAcc);
            aComb = Math.Sqrt(aAlong * aAlong + aAcross * aAcross);
        }
        if (hasMass && (!(m0 > 0 && mStar > 0) || !double.IsFinite(m0) || !double.IsFinite(mStar) ||
            !double.IsFinite(aComb) || !double.IsFinite(input.AccelLimitMps2) || input.AccelLimitMps2 <= 0 ||
            !double.IsFinite(input.AccelDampingBeta) || input.AccelDampingBeta <= 0))
            throw new ArgumentException("Cannot evaluate acceleration. Check mass, acceleration limit, damping and wind inputs.");
        bool accelOk = hasMass && aComb <= input.AccelLimitMps2 + 1e-9;

        var rows = new List<WindStudioStoryResult>(n);
        for (int i = n - 1; i >= 0; i--) // Top storey first for standard engineering presentation
        {
            rows.Add(new WindStudioStoryResult(
                ex[i].Story.Name, z[i], hi[i], sCut[i], b[i], d[i], az[i], cf[i], tcLabels[i],
                k2Arr[i], vzArr[i], pzArr[i], kaArr[i], pdArr[i], fStaticArr[i],
                k2iArr[i], vzdArr[i], pmArr[i], fmArr[i], gsArr[i], fA[i], fB[i],
                fFric[i], fAlong[i], fAcross[i], shearAl[i], shearAc[i],
                gzArr[i], ex[i].Story.DiaphragmName, multiEval[i]?.Shares));
        }

        return new WindStudioDirectionResult(
            dir, rp, useStatic, sensitive, h, hOverMinDim, tA, tC, fa, fc,
            vb, k1, k1Source, k3, k4, iF, vh, ph, ih, rRough, lh, b0h, g0, gTop,
            vr, i23, cfsAuto, cfsUsed, cfsTrace, mcKNm,
            vStatic, vAlong, mAlong, vAcross, mAcrossCheck, fFricTotal,
            hasMass, m0, mStar, xMean, aAlong, aAcross, aComb, input.AccelLimitMps2, accelOk,
            rows, warnings, activeZones, acrossSectionNote, m0Note);
    }

    private static WindStudioDirectionResult EnvelopeDirection(WindStudioDirectionResult modal, WindStudioDirectionResult approx)
    {
        var merged = new List<WindStudioStoryResult>(modal.Stories.Count);
        double cumAl = 0, cumAc = 0;
        for (int i = 0; i < modal.Stories.Count; i++) // top down
        {
            var a = modal.Stories[i];
            var b = approx.Stories[i];
            double fAl = Math.Max(a.FinalAlongForceKN, b.FinalAlongForceKN);
            double fAc = Math.Max(a.FinalAcrossForceKN, b.FinalAcrossForceKN);
            cumAl += fAl;
            cumAc += fAc;
            merged.Add(a with
            {
                FinalAlongForceKN = fAl,
                FinalAcrossForceKN = fAc,
                CumulativeAlongShearKN = cumAl,
                CumulativeAcrossShearKN = cumAc
            });
        }
        var warns = modal.Warnings.ToList();
        warns.Add($"Period envelope applied: max(Modal T={modal.PeriodAlongSec:F2}s, Approx T={approx.PeriodAlongSec:F2}s) per storey.");
        return modal with
        {
            BaseShearAlongKN = merged.Sum(r => r.FinalAlongForceKN),
            OverturningAlongKNm = merged.Sum(r => r.FinalAlongForceKN * r.ElevationAboveBaseM),
            BaseShearAcrossKN = merged.Sum(r => r.FinalAcrossForceKN),
            OverturningAcrossCheckKNm = merged.Sum(r => r.FinalAcrossForceKN * r.ElevationAboveBaseM),
            AccelAlongMps2 = Math.Max(modal.AccelAlongMps2, approx.AccelAlongMps2),
            AccelAcrossMps2 = Math.Max(modal.AccelAcrossMps2, approx.AccelAcrossMps2),
            AccelCombinedMps2 = Math.Max(modal.AccelCombinedMps2, approx.AccelCombinedMps2),
            HasMassData = modal.HasMassData && approx.HasMassData,
            AccelPassed = modal.HasMassData && approx.HasMassData && modal.AccelPassed && approx.AccelPassed,
            Stories = merged,
            Warnings = warns
        };
    }

    public sealed record WindPath(string Story,string Zone,string Path,double AreaM2,double AlongShare,double AcrossShare);

    public static DataTable AllocatePaths(WindStudioDirectionResult result,WindPath[] paths)
    {
        static bool Close(double a,double b)=>double.IsFinite(a)&&double.IsFinite(b)&&Math.Abs(a-b)<=1e-8*Math.Max(1,Math.Abs(b));
        static bool Share(double x)=>x>=0&&x<=1;
        var stories=result.Stories.Select(s=>s.StoryName).ToHashSet(StringComparer.Ordinal);
        if(stories.Count!=result.Stories.Count||paths.Length is 0 or >10000||
            paths.Any(p=>!stories.Contains(p.Story)||string.IsNullOrWhiteSpace(p.Zone)||string.IsNullOrWhiteSpace(p.Path)||
                !double.IsFinite(p.AreaM2)||p.AreaM2<=0||!Share(p.AlongShare)||!Share(p.AcrossShare))||
            paths.Select(p=>(p.Story,p.Zone,p.Path)).Distinct().Count()!=paths.Length)
            throw new InvalidDataException("Use unique storey/zone/path rows, positive areas and fractions between zero and one.");
        var data=new DataTable("Wind transfer review - "+result.Direction);
        foreach(string field in new[]{"Storey","Zone","Receiving path"})data.Columns.Add(field);
        foreach(string field in new[]{"Height above base m","Tributary area m²","Storey static Pd Pa","Along fraction","Across fraction",
            "Along kN","Across kN","Along moment kNm","Across moment kNm"})data.Columns.Add(field,typeof(double));
        var grouped=paths.ToLookup(p=>p.Story);
        foreach(var s in result.Stories)
        {
            var rows=grouped[s.StoryName];
            if(!Close(rows.Sum(p=>p.AreaM2),s.TributaryAreaAz_M2)||!Close(rows.Sum(p=>p.AlongShare),1)||!Close(rows.Sum(p=>p.AcrossShare),1))
                throw new InvalidDataException($"Check area and both sets of fractions at {s.StoryName}. Every storey requires complete coverage.");
            foreach(var p in rows)
            {
                double a=s.FinalAlongForceKN*p.AlongShare,b=s.FinalAcrossForceKN*p.AcrossShare,z=s.ElevationAboveBaseM;
                if(!double.IsFinite(a*z)||!double.IsFinite(b*z)||!double.IsFinite(s.StaticPdPa))throw new InvalidDataException("Nonfinite wind action.");
                data.Rows.Add(s.StoryName,p.Zone,p.Path,z,p.AreaM2,s.StaticPdPa,p.AlongShare,p.AcrossShare,a,b,a*z,b*z);
            }
        }
        return data;
    }

    public static DataTable ToStoreyDataTable(WindStudioDirectionResult r)
    {
        var t = new DataTable($"Wind {r.Direction} • {r.ReturnPeriod.Years} yr ({(r.UsedStaticMethod ? "Static Cl. 7.4.2" : "Gust Factor Cl. 10.2/10.3")})");
        foreach (string col in new[]
        {
            "Story", "z (m)", "hi (m)", "b (m)", "d (m)", "Az (m²)", "Cf", "Terrain",
            "k2", "Vz (m/s)", "pd (kPa)", "F_static (kN)",
            "k2,i", "Vzd (m/s)", "pm (kPa)", "G(s)",
            "F_fric (kN)", "F_along (kN)", "F_across (kN)", "V_along (kN)", "V_across (kN)"
        })
            t.Columns.Add(col);

        foreach (var s in r.Stories)
        {
            t.Rows.Add(
                s.StoryName,
                s.ElevationAboveBaseM.ToString("F2", CultureInfo.InvariantCulture),
                s.ExposedHeightM.ToString("F2", CultureInfo.InvariantCulture),
                s.NormalBreadthB_M.ToString("F2", CultureInfo.InvariantCulture),
                s.ParallelDepthD_M.ToString("F2", CultureInfo.InvariantCulture),
                s.TributaryAreaAz_M2.ToString("F1", CultureInfo.InvariantCulture),
                s.CfUsed.ToString("F3", CultureInfo.InvariantCulture),
                s.TerrainNote,
                s.StaticK2.ToString("F3", CultureInfo.InvariantCulture),
                s.StaticVzMps.ToString("F2", CultureInfo.InvariantCulture),
                (s.StaticPdPa / 1000.0).ToString("F3", CultureInfo.InvariantCulture),
                s.StaticForceKN.ToString("F1", CultureInfo.InvariantCulture),
                s.HourlyK2i.ToString("F3", CultureInfo.InvariantCulture),
                s.HourlyVzdMps.ToString("F2", CultureInfo.InvariantCulture),
                (s.HourlyPmPa / 1000.0).ToString("F3", CultureInfo.InvariantCulture),
                s.GustFactorGs.ToString("F3", CultureInfo.InvariantCulture),
                s.FrictionDragKN.ToString("F1", CultureInfo.InvariantCulture),
                s.FinalAlongForceKN.ToString("F1", CultureInfo.InvariantCulture),
                s.FinalAcrossForceKN.ToString("F1", CultureInfo.InvariantCulture),
                s.CumulativeAlongShearKN.ToString("F1", CultureInfo.InvariantCulture),
                s.CumulativeAcrossShearKN.ToString("F1", CultureInfo.InvariantCulture));
        }
        return t;
    }

    public static string BuildHtmlReport(WindStudioReport report)
    {
        static string E(string s) => WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'><title>IS 875 (Part 3):2015 Wind Engineering Report</title><style>");
        sb.AppendLine("body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#1b2838;font-size:12px;}");
        sb.AppendLine("h1{color:#0f3c6e;border-bottom:2px solid #0f3c6e;padding-bottom:6px;} h2{color:#154c79;margin-top:20px;}");
        sb.AppendLine(".box{background:#f3f6fa;padding:12px;border-left:4px solid #0f3c6e;margin-bottom:14px;}");
        sb.AppendLine(".warn{background:#fff8e6;padding:8px 12px;border-left:4px solid #c97a00;margin:8px 0;}");
        sb.AppendLine("table{border-collapse:collapse;width:100%;font-size:11px;margin-bottom:14px;} th{background:#0f3c6e;color:#fff;padding:5px;text-align:left;}");
        sb.AppendLine("td{border-bottom:1px solid #d9e2ec;padding:4px;} tr:nth-child(even){background:#f8fafc;}");
        sb.AppendLine(".pass{color:#157347;font-weight:bold;} .fail{color:#b02a37;font-weight:bold;}");
        sb.AppendLine("</style></head><body>");
        sb.AppendLine($"<h1>IS 875 (Part 3):2015 Wind Load &amp; Serviceability Report — {E(report.Input.ProjectTitle)}</h1>");
        sb.AppendLine("<div class='box'>");
        sb.AppendLine($"<b>City / Vb:</b> {E(report.Input.City)} ({report.Input.ResolvedVbMps:F1} m/s) | <b>Exposed Height H:</b> {report.TotalExposedHeightM:F2} m | <b>k4:</b> {report.Input.CyclonicK4:F2} | <b>IF:</b> {report.Input.InterferenceIF:F2}<br/>");
        sb.AppendLine($"<b>Approx Periods:</b> {E(report.ApproxNote)} | <b>Gust Mode:</b> {report.Input.GustMode} | <b>Generated UTC:</b> {report.GeneratedAtUtc:O}");
        sb.AppendLine("</div>");
        foreach (string w in report.GlobalWarnings) sb.AppendLine($"<div class='warn'>{E(w)}</div>");

        foreach (var rp in report.ReturnPeriodResults)
        {
            sb.AppendLine($"<h2>Return Period: {rp.ReturnPeriod.Years} Years — {E(rp.ReturnPeriod.Purpose)}</h2>");
            foreach (var d in new[] { rp.X, rp.Y })
            {
                string accStatus = !d.HasMassData ? "NOT CHECKED — incomplete or invalid storey mass data"
                    : d.AccelPassed ? $"<span class='pass'>PASS ({d.AccelCombinedMps2:F3} &lt;= {d.AccelLimitMps2:F2} m/s²)</span>"
                    : $"<span class='fail'>FAIL ({d.AccelCombinedMps2:F3} &gt; {d.AccelLimitMps2:F2} m/s²)</span>";
                if (d.HasMassData) accStatus = $"Along={d.AccelAlongMps2:F3}, Across={d.AccelAcrossMps2:F3}, Combined={accStatus}";
                sb.AppendLine($"<div class='box'><b>Wind {d.Direction}</b> ({(d.UsedStaticMethod ? "Static Cl. 7.4.2" : "Dynamic Gust Cl. 10.2/10.3")}) | " +
                    $"k1={d.K1:F3} ({E(d.K1Source)}), Ta={d.PeriodAlongSec:F3}s, Tc={d.PeriodAcrossSec:F3}s, Vh={d.TopHourlyVhMps:F2} m/s, G0={d.GustBaseG0:F3}, Gtop={d.GustTopG:F3}<br/>" +
                    $"<b>Base Shear Along:</b> {d.BaseShearAlongKN:F1} kN (M={d.OverturningAlongKNm:F0} kNm) | <b>Across:</b> {d.BaseShearAcrossKN:F1} kN (Mc={d.CrossBaseMomentMcKNm:F0} kNm, Check={d.OverturningAcrossCheckKNm:F0} kNm, Vr={d.ReducedVelocityVr:F2}, Cfs={d.CfsUsed:G4})<br/>" +
                    $"<b>Peak Acceleration:</b> {accStatus}</div>");
                foreach (string w in d.Warnings) sb.AppendLine($"<div class='warn'>{E(w)}</div>");

                var dt = ToStoreyDataTable(d);
                sb.AppendLine("<table><thead><tr>");
                foreach (DataColumn c in dt.Columns) sb.Append($"<th>{E(c.ColumnName)}</th>");
                sb.AppendLine("</tr></thead><tbody>");
                foreach (DataRow row in dt.Rows)
                {
                    sb.Append("<tr>");
                    foreach (object? val in row.ItemArray) sb.Append($"<td>{E(Convert.ToString(val, CultureInfo.InvariantCulture) ?? "")}</td>");
                    sb.AppendLine("</tr>");
                }
                sb.AppendLine("</tbody></table>");
            }
        }
        sb.AppendLine("<p><i>Disclaimer: Automated IS 875 (Part 3):2015 / IS 16700:2023 calculation aid (EtabsHelper, Author: Anonymous). Independent engineer-of-record review is required before construction use.</i></p>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }
}
