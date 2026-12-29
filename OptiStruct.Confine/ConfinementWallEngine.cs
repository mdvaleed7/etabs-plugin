using System.Data;
using System.Globalization;
using System.Net;
using System.Text;

namespace CSiNET8PluginExample1;

public enum ConfinementMemberKind
{
    RectangularColumn,
    CircularColumn,
    ShearWallWithBoundaryElement
}

public enum CrossTieArrangement
{
    EveryBar,
    CornersAndAlternate
}

public sealed record ConfinementInput
{
    public string MemberMark { get; init; } = "C1";
    public ConfinementMemberKind Kind { get; init; } = ConfinementMemberKind.RectangularColumn;
    public double WidthBMm { get; init; } = 600;       // Column B or Wall thickness tw
    public double DepthDMm { get; init; } = 600;       // Column D (or Diameter) or Wall length Lw
    public double ClearHeightMm { get; init; } = 3200; // Clear height for columns; storey height for walls
    public double StoreyHeightMm { get; init; } = 3600;
    public double CoverToHoopMm { get; init; } = 40;
    public double FckMPa { get; init; } = 35;
    public double FyMainMPa { get; init; } = 500;
    public double FyHoopMPa { get; init; } = 500;

    // Longitudinal bars
    public int BarsAlongB { get; init; } = 4;          // Column Nb (or circular bar count if CircularColumn)
    public int BarsAlongD { get; init; } = 4;          // Column Nd
    public int MainBarDiaMm { get; init; } = 20;
    public int MinMainBarDiaMm { get; init; } = 20;

    // Confinement & shear options
    public CrossTieArrangement TieArrangement { get; init; } = CrossTieArrangement.CornersAndAlternate;
    public int[] CandidateHoopDiasMm { get; init; } = [8, 10, 12, 16];
    public int? FixedHoopDiaMm { get; init; }
    public bool UsePreAmd1Caps { get; init; } = false; // Pre-Amd 1: min(b/4, 6*db, 100); Amd 1: 6*db_min
    public bool FullHeightConfinement { get; init; } = false;
    public bool CircularSpiral { get; init; } = false;
    public double MinPracticalSpacingMm { get; init; } = 75;
    public double SpacingStepMm { get; init; } = 5;

    // Column forces (factored)
    public double PuMaxKN { get; init; } = 3200;
    public double PuMinKN { get; init; } = 1200;
    public double VuAnalysisX_KN { get; init; } = 240;
    public double VuAnalysisY_KN { get; init; } = 180;
    public double SumBeamMomentCapX_KNm { get; init; } = 420; // Mu,b,L + Mu,b,R along B
    public double SumBeamMomentCapY_KNm { get; init; } = 360; // Mu,b,L + Mu,b,R along D

    // Shear wall forces & boundary element options (IS 13920 Cl. 10.4)
    public double WallMuKNm { get; init; } = 16500;
    public double WallWebMomentCapMuvKNm { get; init; } = 4200;
    public bool BoundaryElementRequiredBelow { get; init; } = false; // triggers 0.15*fck continuation rule
    public double? UserBoundaryLengthLbMm { get; init; }             // null = auto-size smallest Lb (50 mm step)
}

public sealed record ConfinementStep(string Check, string FormulaOrBasis, string Value, string Clause, string Status);

public sealed record ConfinementResult(
    ConfinementInput Input,
    bool Passed,
    double GrossAreaMm2,
    double CoreAreaMm2,
    double LongitudinalSteelPct,
    double AxialStressMPa,
    double AxialLimitMPa,
    int HoopDiaMm,
    int LegsAlongD,
    int LegsAlongB,
    bool[] RestrainedAlongB,
    bool[] RestrainedAlongD,
    double MaxPanelWidthHMm,
    double ConfiningZoneLengthLoMm,
    double SpacingInLoMm,
    double SpacingOutsideLoMm,
    double AshRequiredMm2,
    double AshProvidedMm2,
    double VolumetricRatioPct,
    double DesignShearX_KN,
    double DesignShearY_KN,
    double ShearRequiredSpacingMm,
    double SteelWeightKgPerStorey,
    // Wall Boundary Element outputs
    bool IsWall,
    double WallExtremeStressMPa,
    double WallTriggerStressMPa,
    bool BoundaryElementRequired,
    double BoundaryLengthLbMm,
    int BoundaryBarsAlongWall,
    int BoundaryBarsAcrossWall,
    double BoundaryDemandPbeKN,
    double BoundaryCapacityPbeKN,
    IReadOnlyList<ConfinementStep> Steps,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Failures);

/// <summary>
/// Clean-room IS 13920:2016 (with Amendments 1 &amp; 2) &amp; IS 456:2000 Special Confining Reinforcement
/// and Shear Wall Boundary Element Design Engine.
/// </summary>
public static class ConfinementWallEngine
{
    private static double BarArea(int d) => Math.PI * d * d / 4.0;
    private static double FloorStep(double v, double step) => Math.Floor(v / step + 1e-9) * step;
    private static double CeilStep(double v, double step) => Math.Ceiling(v / step - 1e-9) * step;

    internal static DataTable HoopOptions(ConfinementInput input)
    {
        var rows=new DataTable("Hoop alternatives - preliminary trials only");
        foreach(string key in new[]{"Member","Trial mm","Reported mm","Zone mm","End pitch mm","Middle pitch mm","Ash req mm²","Ash provided mm²","kg per storey","Screen","Notes"})
            rows.Columns.Add(key,typeof(object));
        foreach(int d in input.CandidateHoopDiasMm.Distinct().Order())
        {
            try
            {
                var option=Design(input with{FixedHoopDiaMm=d});
                if(option.HoopDiaMm!=d)
                {
                    rows.Rows.Add(input.MemberMark,d,option.HoopDiaMm,null,null,null,null,null,null,"NOT CHECKED","No matching hoop trial for this section.");
                    continue;
                }
                rows.Rows.Add(input.MemberMark,d,option.HoopDiaMm,option.ConfiningZoneLengthLoMm,option.SpacingInLoMm,
                    option.SpacingOutsideLoMm,option.AshRequiredMm2,option.AshProvidedMm2,option.SteelWeightKgPerStorey,
                    option.Passed?"SCREEN ONLY":"REVISE",string.Join(" | ",option.Failures.Concat(option.Warnings)));
            }
            catch(Exception ex) when(ex is InvalidDataException or ArgumentException or InvalidOperationException)
            {
                rows.Rows.Add(input.MemberMark,d,null,null,null,null,null,null,null,"NOT CHECKED",ex.Message);
            }
        }
        return rows;
    }

    public static ConfinementResult Design(ConfinementInput inp)
    {
        Validate(inp);
        return inp.Kind switch
        {
            ConfinementMemberKind.CircularColumn => DesignCircularColumn(inp),
            ConfinementMemberKind.ShearWallWithBoundaryElement => DesignShearWall(inp),
            _ => DesignRectangularColumn(inp)
        };
    }

    private static void Validate(ConfinementInput i)
    {
        if(i is null||string.IsNullOrWhiteSpace(i.MemberMark)||!Enum.IsDefined(i.Kind)||!Enum.IsDefined(i.TieArrangement)||
            !new[]{i.WidthBMm,i.DepthDMm,i.ClearHeightMm,i.StoreyHeightMm,i.CoverToHoopMm,i.FckMPa,i.FyMainMPa,i.FyHoopMPa,
                i.MinPracticalSpacingMm,i.SpacingStepMm,i.PuMaxKN,i.PuMinKN,i.VuAnalysisX_KN,i.VuAnalysisY_KN,i.SumBeamMomentCapX_KNm,
                i.SumBeamMomentCapY_KNm,i.WallMuKNm,i.WallWebMomentCapMuvKNm}.All(double.IsFinite)||
            i.WidthBMm<=0||i.DepthDMm<=0||i.ClearHeightMm<=0||i.StoreyHeightMm<=0||i.CoverToHoopMm<=0||i.FckMPa<20||
            i.FyMainMPa<=0||i.FyHoopMPa<=0||i.MinPracticalSpacingMm<=0||i.SpacingStepMm<=0||i.PuMaxKN<0||i.PuMinKN>i.PuMaxKN||
            i.SumBeamMomentCapX_KNm<0||i.SumBeamMomentCapY_KNm<0||i.WallWebMomentCapMuvKNm<0||
            i.MainBarDiaMm<=0||i.MinMainBarDiaMm<=0||i.CandidateHoopDiasMm is not {Length:>0}||i.CandidateHoopDiasMm.Any(d=>d<=0)||
            (i.FixedHoopDiaMm.HasValue&&i.FixedHoopDiaMm.Value<=0)||
            (i.UserBoundaryLengthLbMm.HasValue&&(!double.IsFinite(i.UserBoundaryLengthLbMm.Value)||i.UserBoundaryLengthLbMm.Value<=0||i.UserBoundaryLengthLbMm.Value>i.DepthDMm/2)))
            throw new ArgumentException("Invalid geometry, material, hoop candidate, compression envelope or moment capacity input; no default substitution.");
        int hoop=i.FixedHoopDiaMm??i.CandidateHoopDiasMm.Min();
        double inset=i.CoverToHoopMm+hoop+i.MainBarDiaMm/2.0;
        if(Math.Min(i.WidthBMm,i.DepthDMm)<=2*inset)throw new ArgumentException("Hoops/main bars do not fit inside the concrete section.");
        double gap=Math.Max(25,i.MainBarDiaMm);
        if(i.Kind==ConfinementMemberKind.RectangularColumn&&(i.BarsAlongB<2||i.BarsAlongD<2||
            (i.WidthBMm-2*inset)/(i.BarsAlongB-1)-i.MainBarDiaMm<gap||
            (i.DepthDMm-2*inset)/(i.BarsAlongD-1)-i.MainBarDiaMm<gap))
            throw new ArgumentException("Rectangular bar count or physical pitch/clear gap cannot fit reviewed section.");
        if(i.Kind==ConfinementMemberKind.CircularColumn&&(i.BarsAlongB<6||Math.Abs(i.WidthBMm-i.DepthDMm)>1e-6||
            (i.WidthBMm-2*inset)*Math.Sin(Math.PI/i.BarsAlongB)-i.MainBarDiaMm<gap))
            throw new ArgumentException("Circular section needs equal diameters, at least six bars and physically usable clear gap.");
    }

    /// <summary>
    /// Computes restrained bar flags along one face ensuring adjacent restrained hoop/tie legs
    /// are at most 300 mm apart outer-to-outer per IS 13920:2016 Cl. 7.4.2(c) &amp; Fig. 10 (Amd. 1).
    /// </summary>
    public static bool[] ComputeRestrainedBars(int countOnFace, double firstBarFromOuterHoop, double pitch, double coreOuterDim, int mainDia, int hoopDia, CrossTieArrangement mode)
    {
        var restrained = new bool[Math.Max(0, countOnFace)];
        if (countOnFace <= 0) return restrained;
        restrained[0] = true;
        restrained[^1] = true;
        if (mode == CrossTieArrangement.EveryBar)
        {
            Array.Fill(restrained, true);
            return restrained;
        }
        for (int i = 2; i < countOnFace - 1; i += 2) restrained[i] = true;

        double OuterSpan(int a, int b)
        {
            double left = a == 0 ? 0.0 : firstBarFromOuterHoop + a * pitch - mainDia / 2.0 - hoopDia;
            double right = b == countOnFace - 1 ? coreOuterDim : firstBarFromOuterHoop + b * pitch + mainDia / 2.0 + hoopDia;
            return right - left;
        }

        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int k = 1; k < countOnFace - 1; k++)
            {
                if (restrained[k]) continue;
                int prev = k - 1; while (!restrained[prev]) prev--;
                int next = k + 1; while (!restrained[next]) next++;
                if (OuterSpan(prev, next) > 300.0001)
                {
                    restrained[k] = true;
                    changed = true;
                }
            }
        }
        return restrained;
    }

    public static double MaxLinkPanelWidth(bool[] restrained, double firstBarFromOuterHoop, double pitch, double coreOuterDim, int mainDia, int hoopDia)
    {
        var idx = new List<int> { 0 };
        for (int i = 1; i < restrained.Length - 1; i++)
            if (restrained[i]) idx.Add(i);
        if (restrained.Length > 1) idx.Add(restrained.Length - 1);

        double maxH = 0;
        for (int j = 1; j < idx.Count; j++)
        {
            int a = idx[j - 1], b = idx[j];
            double left = a == 0 ? 0.0 : firstBarFromOuterHoop + a * pitch - mainDia / 2.0 - hoopDia;
            double right = b == restrained.Length - 1 ? coreOuterDim : firstBarFromOuterHoop + b * pitch + mainDia / 2.0 + hoopDia;
            maxH = Math.Max(maxH, right - left);
        }
        return maxH;
    }

    private static ConfinementResult DesignRectangularColumn(ConfinementInput inp)
    {
        var steps = new List<ConfinementStep>();
        var warns = new List<string>();
        var fails = new List<string>();

        double b = inp.WidthBMm, d = inp.DepthDMm, c = inp.CoverToHoopMm;
        double bMin = Math.Min(b, d), bMax = Math.Max(b, d);
        int nb = Math.Max(2, inp.BarsAlongB), nd = Math.Max(2, inp.BarsAlongD);
        int nBars = 2 * nb + 2 * Math.Max(0, nd - 2);
        double ag = b * d;
        double coreB = b - 2 * c, coreD = d - 2 * c;
        double ak = coreB * coreD;
        double ast = nBars * BarArea(inp.MainBarDiaMm);
        double rho = ast / ag;

        // Geometry & steel ratio checks
        bool minDimOk = bMin >= 300.0;
        if (!minDimOk) warns.Add($"Least column dimension {bMin:F0} mm < 300 mm (IS 13920 Cl. 7.1.1).");
        steps.Add(new("Least Dimension", "min(B, D) >= 300 mm", $"{bMin:F0} mm", "IS 13920:2016 Cl. 7.1.1", minDimOk ? "PASS" : "WARN"));

        bool shapeOk = bMin / bMax >= 0.40 - 1e-9;
        if (!shapeOk) warns.Add($"Aspect ratio b/D = {bMin / bMax:F2} < 0.40 — verify as structural wall (Cl. 7.1.2).");
        steps.Add(new("Section Aspect b/D", "min(B,D) / max(B,D) >= 0.40", $"{bMin / bMax:F2}", "IS 13920:2016 Cl. 7.1.2", shapeOk ? "PASS" : "WARN"));

        bool rhoOk = rho is >= 0.008 - 1e-9 and <= 0.040 + 1e-9;
        if (!rhoOk) warns.Add($"Longitudinal steel {rho * 100:F2}% outside 0.8%–4.0% (IS 456 Cl. 26.5.3.1).");
        steps.Add(new("Longitudinal Steel", $"{nBars}-T{inp.MainBarDiaMm} ({ast:F0} mm²)", $"{rho * 100:F2}%", "IS 456 Cl. 26.5.3.1", rhoOk ? "PASS" : "WARN"));

        // Axial stress check (IS 13920 Amd. 2: <= 0.40 fck)
        double sigmaAxial = inp.PuMaxKN * 1000.0 / ag;
        double axialLim = 0.40 * inp.FckMPa;
        bool axialOk = sigmaAxial <= axialLim + 1e-9;
        if (!axialOk) fails.Add($"Axial stress {sigmaAxial:F2} MPa > 0.40*fck = {axialLim:F2} MPa (IS 13920 Amd. 2).");
        steps.Add(new("Axial Stress Cap", "Pu / Ag <= 0.40 * fck", $"{sigmaAxial:F2} / {axialLim:F2} MPa", "IS 13920:2016 Cl. 7 (Amd. 2)", axialOk ? "PASS" : "FAIL"));

        // Special confining reinforcement (IS 13920 Cl. 7.6.1(c))
        int dbMin = Math.Min(inp.MainBarDiaMm, inp.MinMainBarDiaMm);
        int minHoopDia = Math.Max(6, (int)Math.Ceiling(inp.MainBarDiaMm / 4.0));
        double s1Lim = inp.UsePreAmd1Caps
            ? Math.Min(Math.Min(bMin / 4.0, 6.0 * dbMin), 100.0)
            : 6.0 * dbMin;
        double lo = inp.FullHeightConfinement
            ? inp.ClearHeightMm
            : CeilStep(Math.Max(bMax, Math.Max(inp.ClearHeightMm / 6.0, 450.0)), 50.0);

        double ashCoeff = Math.Max(0.18 * Math.Max(0.0, ag / ak - 1.0), 0.05) * (inp.FckMPa / inp.FyHoopMPa);
        var cands = inp.FixedHoopDiaMm is > 0 ? [inp.FixedHoopDiaMm.Value] : inp.CandidateHoopDiasMm.Distinct().OrderBy(x => x).ToArray();

        int chosenDia = cands[^1];
        double chosenS1 = inp.SpacingStepMm, chosenH = 0, chosenSAsh = 0;
        bool[] restB = [], restD = [];
        bool foundOk = false;

        foreach (int dia in cands)
        {
            double first = dia + inp.MainBarDiaMm / 2.0;
            double pitchB = nb > 1 ? (b - 2 * (c + first)) / (nb - 1) : 0;
            double pitchD = nd > 1 ? (d - 2 * (c + first)) / (nd - 1) : 0;
            var rb = ComputeRestrainedBars(nb, first, pitchB, coreB, inp.MainBarDiaMm, dia, inp.TieArrangement);
            var rd = ComputeRestrainedBars(nd, first, pitchD, coreD, inp.MainBarDiaMm, dia, inp.TieArrangement);
            double hMax = Math.Max(
                MaxLinkPanelWidth(rb, first, pitchB, coreB, inp.MainBarDiaMm, dia),
                MaxLinkPanelWidth(rd, first, pitchD, coreD, inp.MainBarDiaMm, dia));
            double sAsh = BarArea(dia) / Math.Max(1e-9, ashCoeff * hMax);
            double sProv = FloorStep(Math.Min(sAsh, s1Lim), inp.SpacingStepMm);
            bool ok = dia >= minHoopDia && pitchB-inp.MainBarDiaMm>=Math.Max(25,inp.MainBarDiaMm) && pitchD-inp.MainBarDiaMm>=Math.Max(25,inp.MainBarDiaMm) && hMax <= 300.0001 && sProv >= Math.Min(inp.MinPracticalSpacingMm, FloorStep(s1Lim, inp.SpacingStepMm)) - 1e-6;
            if (ok || !foundOk)
            {
                chosenDia = dia; chosenS1 = Math.Max(inp.SpacingStepMm, sProv); chosenH = hMax; chosenSAsh = sAsh;
                restB = rb; restD = rd;
                if (ok) { foundOk = true; break; }
            }
        }

        if (!foundOk)
            fails.Add($"No candidate hoop ({string.Join("/", cands)} mm) satisfied min bar T{minHoopDia}, h <= 300 mm ({chosenH:F0}), and spacing >= {inp.MinPracticalSpacingMm:F0} mm.");

        int legsAlongD = restB.Count(x => x);
        int legsAlongB = restD.Count(x => x);
        double ashReq = ashCoeff * chosenH * chosenS1;
        double ashProv = BarArea(chosenDia);
        steps.Add(new("Core & Ag/Ak", $"Core {coreB:F0}×{coreD:F0} mm, Ag/Ak = {ag / ak:F3}", $"Ak={ak:F0} mm²", "IS 13920:2016 Cl. 7.6.1(c)", "INFO"));
        steps.Add(new("Max Link Panel h", $"Legs: {legsAlongD} across D, {legsAlongB} across B (<= 300 mm)", $"{chosenH:F0} mm", "IS 13920:2016 Cl. 7.4.2(c), Fig. 10", chosenH <= 300.0001 ? "PASS" : "FAIL"));
        steps.Add(new("Confining Steel Ash", $"max(0.18(Ag/Ak-1), 0.05)*s*h*fck/fy = {ashReq:F1} mm²", $"T{chosenDia} @ {chosenS1:F0} ({ashProv:F1} mm²)", "IS 13920:2016 Cl. 7.6.1(c)", ashProv >= ashReq - 1e-6 ? "PASS" : "FAIL"));
        steps.Add(new("Confined Zone l0", "max(B, D, H_clear/6, 450)", $"{lo:F0} mm", "IS 13920:2016 Cl. 7.6.1(a)", "PASS"));

        // Outside l0 spacing (Cl. 7.4.2(d) & IS 456 Cl. 26.5.3.2(c))
        double s2Lim = Math.Min(Math.Min(bMin / 2.0, 16.0 * dbMin), 300.0);
        double s2 = inp.FullHeightConfinement ? chosenS1 : Math.Max(chosenS1, FloorStep(s2Lim, Math.Max(inp.SpacingStepMm, 25.0)));
        steps.Add(new("Spacing Outside l0", "min(b_min/2, 16*db_min, 300)", $"{s2:F0} mm (lim {s2Lim:F0})", "IS 13920 Cl. 7.4.2(d)", "PASS"));

        // Capacity Shear Check (IS 13920 Cl. 7.5 + IS 456 Cl. 40.2.2)
        double hstM = Math.Max(0.5, inp.StoreyHeightMm / 1000.0);
        double vCapX = inp.SumBeamMomentCapX_KNm > 0 ? 1.4 * inp.SumBeamMomentCapX_KNm / hstM : 0;
        double vCapY = inp.SumBeamMomentCapY_KNm > 0 ? 1.4 * inp.SumBeamMomentCapY_KNm / hstM : 0;
        double vuX = Math.Max(Math.Abs(inp.VuAnalysisX_KN), vCapX);
        double vuY = Math.Max(Math.Abs(inp.VuAnalysisY_KN), vCapY);
        double delta = Math.Min(1.5, 1.0 + 3.0 * Math.Max(0.0, inp.PuMinKN) * 1000.0 / (ag * inp.FckMPa));
        double tauCMax = Is456TauCMax(inp.FckMPa);
        double sShearReq = double.PositiveInfinity;

        void CheckShearDir(string label, double vuKN, double width, double depth, int shearLegs)
        {
            if (vuKN <= 0) return;
            double dEff = Math.Max(50.0, depth - c - chosenDia - inp.MainBarDiaMm / 2.0);
            double tauV = vuKN * 1000.0 / (width * dEff);
            if (tauV > tauCMax) fails.Add($"Shear stress {label} {tauV:F2} > tau_c,max {tauCMax:F2} MPa — enlarge section.");
            double pt = Math.Clamp(100.0 * (ast / 2.0) / (width * dEff), 0.15, 3.0);
            double vcN = Is456TauC(pt, inp.FckMPa) * delta * width * dEff;
            double vusN = vuKN * 1000.0 - vcN;
            if (vusN > 0)
            {
                double asv = shearLegs * BarArea(chosenDia);
                double sReq = 0.87 * inp.FyHoopMPa * asv * dEff / vusN;
                sShearReq = Math.Min(sShearReq, sReq);
            }
            steps.Add(new($"Capacity Shear {label}", $"Vu={vuKN:F0} kN, delta={delta:F2}, Vc={vcN / 1000:F0} kN", $"tau_v={tauV:F2}/{tauCMax:F2} MPa", "IS 13920 Cl. 7.5 & IS 456 Cl. 40", tauV <= tauCMax ? "PASS" : "FAIL"));
        }

        CheckShearDir("X (along B)", vuX, d, b, legsAlongB);
        CheckShearDir("Y (along D)", vuY, b, d, legsAlongD);

        if (double.IsFinite(sShearReq))
        {
            double sFloor = FloorStep(sShearReq, inp.SpacingStepMm);
            bool shearInLoOk = chosenS1 <= sFloor + 1e-6;
            if (!shearInLoOk) fails.Add($"Capacity shear requires spacing <= {sFloor:F0} mm in l0 (confinement gave {chosenS1:F0} mm).");
            s2 = Math.Min(s2, Math.Max(chosenS1, FloorStep(sShearReq, Math.Max(inp.SpacingStepMm, 25.0))));
            steps.Add(new("Shear Spacing Check", $"Required s_shear = {sShearReq:F1} mm", $"l0={chosenS1:F0}, mid={s2:F0} mm", "IS 456 Cl. 40.4", shearInLoOk ? "PASS" : "FAIL"));
        }

        // Volumetric ratio & steel weight per storey
        double hook = Math.Max(8 * chosenDia, 75) + 3 * chosenDia;
        double lenHoop = 2.0 * ((coreB - chosenDia) + (coreD - chosenDia)) + 2.0 * hook;
        double lenTies = Math.Max(0, legsAlongD - 2) * (coreD - chosenDia + 2.0 * hook)
                       + Math.Max(0, legsAlongB - 2) * (coreB - chosenDia + 2.0 * hook);
        double rhoS = (lenHoop + lenTies) * BarArea(chosenDia) / (ak * chosenS1);
        double kgPerSet = (lenHoop + lenTies) * chosenDia * chosenDia / 162000.0;
        int sets1 = inp.FullHeightConfinement ? (int)Math.Floor(inp.ClearHeightMm / chosenS1) + 1 : 2 * ((int)Math.Floor(Math.Min(lo, inp.ClearHeightMm / 2.0) / chosenS1) + 1);
        double midSpan = inp.FullHeightConfinement ? 0 : Math.Max(0, inp.ClearHeightMm - 2 * lo);
        int sets2 = midSpan > 0 ? Math.Max(0, (int)Math.Ceiling(midSpan / s2) - 1) : 0;
        double weightKg = (sets1 + sets2) * kgPerSet;

        return new(inp, fails.Count == 0, ag, ak, rho * 100.0, sigmaAxial, axialLim,
            chosenDia, legsAlongD, legsAlongB, restB, restD, chosenH, lo, chosenS1, s2,
            ashReq, ashProv, rhoS * 100.0, vuX, vuY, double.IsFinite(sShearReq) ? sShearReq : 0, weightKg,
            false, 0, 0, false, 0, 0, 0, 0, 0, steps, warns, fails);
    }

    private static ConfinementResult DesignCircularColumn(ConfinementInput inp)
    {
        var steps = new List<ConfinementStep>();
        var warns = new List<string>();
        var fails = new List<string>();

        double diaCol = inp.DepthDMm, c = inp.CoverToHoopMm;
        double dk = diaCol - 2 * c;
        double ag = Math.PI * diaCol * diaCol / 4.0;
        double ak = Math.PI * dk * dk / 4.0;
        int nBars = Math.Max(6, inp.BarsAlongB);
        double ast = nBars * BarArea(inp.MainBarDiaMm);
        double rho = ast / ag;

        if (diaCol < 300) warns.Add($"Diameter {diaCol:F0} mm < 300 mm (IS 13920 Cl. 7.1.1).");
        double sigmaAxial = inp.PuMaxKN * 1000.0 / ag;
        double axialLim = 0.40 * inp.FckMPa;
        if (sigmaAxial > axialLim + 1e-9) fails.Add($"Axial stress {sigmaAxial:F2} > 0.40*fck = {axialLim:F2} MPa.");
        steps.Add(new("Circular Column", $"D={diaCol:F0} mm, {nBars}-T{inp.MainBarDiaMm} ({rho * 100:F2}%), Pu/Ag={sigmaAxial:F2}/{axialLim:F2} MPa", $"Dk={dk:F0} mm", "IS 13920 Cl. 7.1 & Amd. 2", sigmaAxial <= axialLim ? "PASS" : "FAIL"));

        int dbMin = Math.Min(inp.MainBarDiaMm, inp.MinMainBarDiaMm);
        int minHoopDia = Math.Max(6, (int)Math.Ceiling(inp.MainBarDiaMm / 4.0));
        double s1Lim = inp.UsePreAmd1Caps ? Math.Min(Math.Min(diaCol / 4.0, 6.0 * dbMin), 100.0) : 6.0 * dbMin;
        if (inp.CircularSpiral) s1Lim = Math.Min(s1Lim, Math.Min(75.0, dk / 6.0));
        double ashPerSReq = Math.Max(0.09 * dk * (inp.FckMPa / inp.FyHoopMPa) * Math.Max(0.0, ag / ak - 1.0),
                                     0.024 * dk * (inp.FckMPa / inp.FyHoopMPa));

        var cands = inp.FixedHoopDiaMm is > 0 ? [inp.FixedHoopDiaMm.Value] : inp.CandidateHoopDiasMm.Distinct().OrderBy(x => x).ToArray();
        int chosenDia = cands[^1];
        double chosenS1 = inp.SpacingStepMm;
        bool foundOk = false;
        foreach (int dia in cands)
        {
            double sAsh = BarArea(dia) / Math.Max(1e-9, ashPerSReq);
            double sProv = FloorStep(Math.Min(sAsh, s1Lim), inp.SpacingStepMm);
            double sMinFloor = inp.CircularSpiral ? Math.Max(25.0, 3.0 * dia) : inp.MinPracticalSpacingMm;
            bool ok = dia >= minHoopDia && (diaCol-2*(c+dia+inp.MainBarDiaMm/2.0))*Math.Sin(Math.PI/nBars)-inp.MainBarDiaMm>=Math.Max(25,inp.MainBarDiaMm) && sProv >= Math.Min(sMinFloor, FloorStep(s1Lim, inp.SpacingStepMm)) - 1e-6;
            if (ok || !foundOk)
            {
                chosenDia = dia; chosenS1 = Math.Max(inp.SpacingStepMm, sProv);
                if (ok) { foundOk = true; break; }
            }
        }
        if (!foundOk) fails.Add($"No circular hoop/spiral satisfies IS 13920 Cl. 7.6.1(c) spacing >= {inp.MinPracticalSpacingMm:F0} mm.");

        double ashReq = ashPerSReq * chosenS1;
        double ashProv = BarArea(chosenDia);
        double lo = inp.FullHeightConfinement ? inp.ClearHeightMm : CeilStep(Math.Max(diaCol, Math.Max(inp.ClearHeightMm / 6.0, 450.0)), 50.0);
        double s2Lim = Math.Min(Math.Min(diaCol / 2.0, 16.0 * dbMin), 300.0);
        double s2 = inp.FullHeightConfinement ? chosenS1 : Math.Max(chosenS1, FloorStep(s2Lim, 25.0));
        double lenHoop = Math.PI * (dk - chosenDia) + (inp.CircularSpiral ? 0 : 2.0 * (Math.Max(8 * chosenDia, 75) + 3 * chosenDia));
        double rhoS = lenHoop * ashProv / (ak * chosenS1);
        double weightKg = ((int)Math.Floor(inp.ClearHeightMm / chosenS1) + 1) * (lenHoop * chosenDia * chosenDia / 162000.0);

        steps.Add(new("Circular Confinement", $"max(0.09(Ag/Ak-1), 0.024)*Dk*fck/fy = {ashPerSReq:F3} mm²/mm", $"T{chosenDia} @ {chosenS1:F0} mm", "IS 13920:2016 Cl. 7.6.1(c)", ashProv >= ashReq - 1e-6 ? "PASS" : "FAIL"));
        steps.Add(new("Confined Zone l0", "max(D, H_clear/6, 450)", $"l0={lo:F0} mm, s2={s2:F0} mm", "IS 13920 Cl. 7.6.1(a)", "PASS"));

        return new(inp, fails.Count == 0, ag, ak, rho * 100.0, sigmaAxial, axialLim,
            chosenDia, 2, 2, [], [], dk, lo, chosenS1, s2, ashReq, ashProv, rhoS * 100.0,
            inp.VuAnalysisX_KN, 0, 0, weightKg, false, 0, 0, false, 0, 0, 0, 0, 0, steps, warns, fails);
    }

    private static ConfinementResult DesignShearWall(ConfinementInput inp)
    {
        var steps = new List<ConfinementStep>();
        var warns = new List<string>();
        var fails = new List<string>();

        double tw = inp.WidthBMm, lw = inp.DepthDMm, c = inp.CoverToHoopMm;
        if (tw < 150) fails.Add($"Wall thickness {tw:F0} mm < 150 mm (IS 13920 Cl. 10.1.2).");
        if (lw / Math.Max(1, tw) < 4.0) warns.Add($"Lw/t = {lw / tw:F2} < 4.0 — confine as a column (Cl. 10.1).");

        double agWall = lw * tw;
        double zWall = tw * lw * lw / 6.0;
        double sigmaMax = inp.PuMaxKN * 1000.0 / agWall + Math.Abs(inp.WallMuKNm) * 1e6 / zWall;
        double trigger = (inp.BoundaryElementRequiredBelow ? 0.15 : 0.20) * inp.FckMPa;
        bool beNeeded = sigmaMax >= trigger - 1e-9;

        steps.Add(new("Wall Extreme Fibre Stress", $"Pu/A + Mu/Z vs {(inp.BoundaryElementRequiredBelow ? "0.15" : "0.20")}*fck",
            $"{sigmaMax:F2} vs {trigger:F2} MPa", "IS 13920:2016 Cl. 10.4.1", beNeeded ? "BE_REQUIRED" : "PASS_NO_BE"));

        if (!beNeeded)
        {
            return new(inp, fails.Count == 0, agWall, agWall, 0, inp.PuMaxKN * 1000.0 / agWall, 0.4 * inp.FckMPa,
                0, 0, 0, [], [], 0, inp.StoreyHeightMm, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                true, sigmaMax, trigger, false, 0, 0, 0, 0, 0, steps, warns, fails);
        }

        // Size Boundary Element as short column per IS 13920 Cl. 10.4.2 / 10.4.3 & IS 456 Cl. 39.3
        int db = inp.MainBarDiaMm;
        double barInset = c + 10.0 + db / 2.0;
        int beRows = tw - 2 * barInset <= 250 ? 2 : (tw - 2 * barInset <= 500 ? 3 : 4);
        double lbChosen = 0, pbeDemand = 0, pbeCap = 0;
        int beNChosen = 2;
        bool beSized = false;

        double lbStart = inp.UserBoundaryLengthLbMm is > 0 ? inp.UserBoundaryLengthLbMm.Value : CeilStep(Math.Max(tw, 300.0), 50.0);
        double lbEnd = inp.UserBoundaryLengthLbMm is > 0 ? inp.UserBoundaryLengthLbMm.Value : lw * 0.5;

        for (double lb = lbStart; lb <= lbEnd + 1e-6 && !beSized; lb += 50.0)
        {
            double cwM = Math.Max(0.1, (lw - lb) / 1000.0);
            double demand = inp.PuMaxKN / 2.0 + Math.Max(0.0, Math.Abs(inp.WallMuKNm) - Math.Abs(inp.WallWebMomentCapMuvKNm)) / cwM;
            int minN = Math.Max(2, (int)Math.Ceiling((lb - 2 * barInset) / 200.0 - 1e-9) + 1);
            for (int nAlong = minN; nAlong <= 30; nAlong++)
            {
                double pitch = (lb - 2 * barInset) / Math.Max(1, nAlong - 1);
                if (pitch - db < Math.Max(25, db)) break;
                int nTot = 2 * nAlong + 2 * Math.Max(0, beRows - 2);
                double asc = nTot * BarArea(db);
                double rhoBe = asc / (lb * tw);
                if (rhoBe > 0.04 + 1e-9) break;
                if (rhoBe < 0.008 - 1e-9) continue;
                double cap = (0.40 * inp.FckMPa * (lb * tw - asc) + 0.67 * inp.FyMainMPa * asc) / 1000.0;
                lbChosen = lb; beNChosen = nAlong; pbeDemand = demand; pbeCap = cap;
                if (cap >= demand - 1e-6) { beSized = true; break; }
            }
        }
        if (!beSized)
            fails.Add($"No boundary element <= {lbEnd:F0} mm carries Pu,BE = {pbeDemand:F0} kN (best {lbChosen:F0}×{tw:F0} carries {pbeCap:F0} kN).");

        double agBe = Math.Max(1, lbChosen * tw);
        double coreLb = Math.Max(50, lbChosen - 2 * c), coreTw = Math.Max(50, tw - 2 * c);
        double akBe = coreLb * coreTw;
        int nTotBe = 2 * beNChosen + 2 * Math.Max(0, beRows - 2);
        double rhoBeFinal = nTotBe * BarArea(db) / agBe;

        steps.Add(new("Boundary Element Sizing", $"Lb×t = {lbChosen:F0}×{tw:F0} mm, {nTotBe}-T{db} ({rhoBeFinal * 100:F2}%)",
            $"Cap {pbeCap:F0} vs Pu,BE {pbeDemand:F0} kN", "IS 13920 Cl. 10.4.2 & IS 456 Cl. 39.3", pbeCap >= pbeDemand - 1e-6 ? "PASS" : "FAIL"));

        // Cl. 10.4.4 Boundary element special confining reinforcement (0.05 * fck / fyH)
        double ashCoeff = 0.05 * (inp.FckMPa / inp.FyHoopMPa);
        int dbMin = Math.Min(db, inp.MinMainBarDiaMm);
        var cands = inp.FixedHoopDiaMm is > 0 ? [inp.FixedHoopDiaMm.Value] : inp.CandidateHoopDiasMm.Distinct().OrderBy(x => x).ToArray();
        int chosenDia = cands[^1];
        double chosenS = inp.SpacingStepMm, chosenH = 0;
        bool[] restL = [], restT = [];
        bool confFound = false;

        foreach (int dia in cands)
        {
            double first = dia + db / 2.0;
            double pL = beNChosen > 1 ? (lbChosen - 2 * (c + first)) / (beNChosen - 1) : 0;
            double pT = beRows > 1 ? (tw - 2 * (c + first)) / (beRows - 1) : 0;
            var rl = ComputeRestrainedBars(beNChosen, first, pL, coreLb, db, dia, inp.TieArrangement);
            var rt = ComputeRestrainedBars(beRows, first, pT, coreTw, db, dia, inp.TieArrangement);
            double hMax = Math.Max(
                MaxLinkPanelWidth(rl, first, pL, coreLb, db, dia),
                MaxLinkPanelWidth(rt, first, pT, coreTw, db, dia));
            double sLimBe = Math.Max(100.0, Math.Min(Math.Min(Math.Min(lbChosen, tw) / 3.0, 6.0 * dbMin), hMax <= 200.0001 ? 150.0 : 100.0));
            double sAsh = BarArea(dia) / Math.Max(1e-9, ashCoeff * hMax);
            double sProv = FloorStep(Math.Min(sAsh, sLimBe), inp.SpacingStepMm);
            bool ok = dia>=Math.Max(6,(int)Math.Ceiling(db/4.0)) && pL-db>=Math.Max(25,db) && pT-db>=Math.Max(25,db) && hMax <= 300.0001 && sProv >= Math.Min(inp.MinPracticalSpacingMm, sLimBe) - 1e-6;
            if (ok || !confFound)
            {
                chosenDia = dia; chosenS = Math.Max(inp.SpacingStepMm, sProv); chosenH = hMax;
                restL = rl; restT = rt;
                if (ok) { confFound = true; break; }
            }
        }
        if (!confFound) fails.Add($"BE confinement spacing {chosenS:F0} mm or leg gap {chosenH:F0} mm failed Cl. 10.4.4.");

        int legsAcrossTw = restL.Count(x => x);
        int legsAcrossLb = restT.Count(x => x);
        double ashReq = ashCoeff * chosenH * chosenS;
        double ashProv = BarArea(chosenDia);
        double hook = Math.Max(8 * chosenDia, 75) + 3 * chosenDia;
        double lenSet = 2 * ((coreLb - chosenDia) + (coreTw - chosenDia)) + 2 * hook
                      + Math.Max(0, legsAcrossTw - 2) * (coreTw - chosenDia + 2 * hook)
                      + Math.Max(0, legsAcrossLb - 2) * (coreLb - chosenDia + 2 * hook);
        double rhoS = lenSet * ashProv / (akBe * chosenS);
        double kgBothEnds = 2.0 * ((int)Math.Floor(inp.StoreyHeightMm / chosenS) + 1) * (lenSet * chosenDia * chosenDia / 162000.0);

        steps.Add(new("BE Confining Hoops", $"0.05*s*h*fck/fy = {ashReq:F1} mm² (h={chosenH:F0} mm)",
            $"T{chosenDia} @ {chosenS:F0} mm (both ends)", "IS 13920:2016 Cl. 10.4.4", ashProv >= ashReq - 1e-6 && chosenH <= 300.0001 ? "PASS" : "FAIL"));

        return new(inp, fails.Count == 0, agBe, akBe, rhoBeFinal * 100.0, inp.PuMaxKN * 1000.0 / agWall, 0.4 * inp.FckMPa,
            chosenDia, legsAcrossTw, legsAcrossLb, restL, restT, chosenH, inp.StoreyHeightMm, chosenS, chosenS,
            ashReq, ashProv, rhoS * 100.0, 0, 0, 0, kgBothEnds,
            true, sigmaMax, trigger, true, lbChosen, beNChosen, beRows, pbeDemand, pbeCap, steps, warns, fails);
    }

    private static double Is456TauC(double pt, double fck)
    {
        double beta = Math.Max(1.0, 0.80 * fck / (6.89 * Math.Clamp(pt, 0.15, 3.0)));
        return 0.85 * Math.Sqrt(0.80 * fck) * (Math.Sqrt(1.0 + 5.0 * beta) - 1.0) / (6.0 * beta);
    }

    private static double Is456TauCMax(double fck)
    {
        double[] f = [15, 20, 25, 30, 35, 40];
        double[] t = [2.5, 2.8, 3.1, 3.5, 3.7, 4.0];
        if (fck <= 15) return 2.5;
        if (fck >= 40) return 4.0;
        for (int i = 1; i < f.Length; i++)
            if (fck <= f[i]) return t[i - 1] + (t[i] - t[i - 1]) * (fck - f[i - 1]) / (f[i] - f[i - 1]);
        return 4.0;
    }

    public static DataTable ToDataTable(ConfinementResult r)
    {
        var t = new DataTable($"PRELIMINARY IS 13920 Confinement • {r.Input.MemberMark} ({(r.Passed ? "SCREEN ONLY" : "REVISE SCREEN")})");
        foreach (string col in new[] { "Check", "Formula / Basis", "Value", "Governing Clause", "Status" })
            t.Columns.Add(col);
        t.Rows.Add("Engineering qualification","Legacy preliminary confinement/BE trial; no verified code basis, concurrent result roster, developed longitudinal steel, capacity shear or actual detailing.","NOT CHECKED","Independent EOR review required","NOT_CHECKED");
        foreach (var s in r.Steps)
            t.Rows.Add(s.Check, s.FormulaOrBasis, s.Value, s.Clause, s.Status.StartsWith("PASS",StringComparison.Ordinal)?"SCREEN_ONLY":s.Status);
        return t;
    }

    public static string BuildHtmlReport(ConfinementResult r)
    {
        static string E(string s) => WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'><title>IS 13920 Confinement & Boundary Report</title><style>");
        sb.AppendLine("body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#1b2838;font-size:12px;}");
        sb.AppendLine("h1{color:#0f3c6e;border-bottom:2px solid #0f3c6e;padding-bottom:6px;} .box{background:#f3f6fa;padding:12px;border-left:4px solid #0f3c6e;margin-bottom:14px;}");
        sb.AppendLine("table{border-collapse:collapse;width:100%;font-size:11.5px;} th{background:#0f3c6e;color:#fff;padding:6px;text-align:left;} td{border-bottom:1px solid #d9e2ec;padding:5px;}");
        sb.AppendLine(".pass{color:#157347;font-weight:bold;} .fail{color:#b02a37;font-weight:bold;} .warn{color:#996515;font-weight:bold;}");
        sb.AppendLine("</style></head><body>");
        sb.AppendLine($"<h1>IS 13920:2016 Confinement &amp; Wall Boundary Report — {E(r.Input.MemberMark)}</h1>");
        sb.AppendLine($"<div class='box'><b>Member:</b> {r.Input.Kind} | <b>Status:</b> {(r.Passed ? "SCREEN ONLY" : "REVISE SCREEN")} | <b>Hoop:</b> T{r.HoopDiaMm} @ {r.SpacingInLoMm:F0} mm (l0={r.ConfiningZoneLengthLoMm:F0} mm, outside={r.SpacingOutsideLoMm:F0} mm) | <b>Weight:</b> {r.SteelWeightKgPerStorey:F1} kg/storey | <b>Generated UTC:</b> {DateTime.UtcNow:O}</div>");
        sb.AppendLine("<p><b>NOT CHECKED FOR DESIGN:</b> legacy preliminary confinement/BE trial only; no verified actual concurrent action roster, capacity shear, boundary axial transfer, or reinforcement/detailing approval.</p>");
        sb.AppendLine("<table><thead><tr><th>Check</th><th>Formula / Basis</th><th>Value</th><th>Clause</th><th>Status</th></tr></thead><tbody>");
        foreach (var s in r.Steps)
        {
            string cls = s.Status == "FAIL" ? "fail" : (s.Status is "WARN" or "BE_REQUIRED" ? "warn" : "pass");
            sb.AppendLine($"<tr><td>{E(s.Check)}</td><td>{E(s.FormulaOrBasis)}</td><td>{E(s.Value)}</td><td>{E(s.Clause)}</td><td class='{cls}'>{E(s.Status.StartsWith("PASS",StringComparison.Ordinal)?"SCREEN_ONLY":s.Status)}</td></tr>");
        }
        sb.AppendLine("</tbody></table>");
        sb.AppendLine("<p><i>Disclaimer: Automated IS 13920:2016 detailing aid. Verify bar congestion, lap/splice zones, hook extensions, and full seismic demand combinations independently with the Engineer of Record.</i></p>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }
}

/// <summary>Independent bounded signed wall edge trigger and column capacity-demand checks; no wall sizing or detailing authority.</summary>
public static class ReviewedDuctileActions
{
    public sealed record Basis(string ModelSha256,string CodeEdition,string AdoptedAmendmentEvidence,string GeometryAndCaseReview)
    {
        public bool Valid=>ModelSha256 is {Length:64}&&ModelSha256.All(Uri.IsHexDigit)&&CodeEdition=="IS 13920:2016 + Amendments 1-2"&&
            !string.IsNullOrWhiteSpace(AdoptedAmendmentEvidence)&&!string.IsNullOrWhiteSpace(GeometryAndCaseReview);
    }
    public sealed record WallStorey(string Story,double BottomM,double TopM,double LengthMm,double ThicknessMm,double FckMpa,bool SolidRectangularGrossSectionVerified,bool ContinuousWallVerified);
    public sealed record WallAction(string Story,string Case,string ModelSha256,string State,double CompressionKN,double SignedMomentKNm,double OutOfPlaneMomentKNm,bool FactoredGravityAndEarthquakeVerified,string Evidence);
    public sealed record BoundaryEdge(string Story,string End,string GoverningCase,double MaxCompressionMpa,double ThresholdMpa,bool RequiredScreen);
    public sealed record BoundaryReport(string Status,BoundaryEdge[] Edges,string Reason);
    public static BoundaryReport WallBoundaryTriggers(Basis basis,WallStorey[] storeys,string[] expectedCases,WallAction[] actions)
    {
        BoundaryReport Hold(string why)=>new("NOT_CHECKED",[],why);
        bool F(params double[] x)=>x.All(double.IsFinite);
        if(basis is null||!basis.Valid||storeys is not {Length:>0}||expectedCases is not {Length:>0}||actions is null||
            expectedCases.Any(string.IsNullOrWhiteSpace)||expectedCases.Distinct().Count()!=expectedCases.Length||
            storeys.Select(s=>s.Story).Distinct().Count()!=storeys.Length)
            return Hold("Complete adopted code, exact model and concurrent case/storey roster required.");
        var states=new List<BoundaryEdge>();bool left=false,right=false;
        for(int i=0;i<storeys.Length;i++){
            var s=storeys[i];
            if(string.IsNullOrWhiteSpace(s.Story)||!F(s.BottomM,s.TopM,s.LengthMm,s.ThicknessMm,s.FckMpa)||s.TopM<=s.BottomM||
                s.ThicknessMm<=0||s.LengthMm/s.ThicknessMm<4||s.FckMpa<20||
                !s.SolidRectangularGrossSectionVerified||!s.ContinuousWallVerified||(i>0&&Math.Abs(s.BottomM-storeys[i-1].TopM)>1e-6))
                return Hold("Only independently reviewed continuous solid rectangular wall gross sections and contiguous elevations supported.");
            var cs=actions.Where(a=>a.Story==s.Story).ToArray();
            if(cs.Length!=expectedCases.Length||!cs.Select(x=>x.Case).ToHashSet().SetEquals(expectedCases)||
                cs.Any(x=>x.ModelSha256!=basis.ModelSha256||x.State!="Concurrent ULS"||!x.FactoredGravityAndEarthquakeVerified||
                string.IsNullOrWhiteSpace(x.Evidence)||!F(x.CompressionKN,x.SignedMomentKNm,x.OutOfPlaneMomentKNm)||Math.Abs(x.OutOfPlaneMomentKNm)>1e-8))
                return Hold("Missing or incompatible signed concurrent factored gravity + earthquake result; no envelope pairing or out-of-plane shortcut.");
            double A=s.LengthMm*s.ThicknessMm,Z=s.ThicknessMm*s.LengthMm*s.LengthMm/6;
            double Stress(WallAction a,int sign)=>a.CompressionKN*1000/A+sign*a.SignedMomentKNm*1e6/Z;
            var l=cs.MaxBy(a=>Stress(a,1))!;var r=cs.MaxBy(a=>Stress(a,-1))!;
            var sl=Stress(l,1);var sr=Stress(r,-1);var tl=(left ? .15 : .20)*s.FckMpa;var tr=(right ? .15 : .20)*s.FckMpa;
            left=sl>=tl;right=sr>=tr; // conservative exact threshold and independent continuation from below
            states.Add(new(s.Story,"Left",l.Case,sl,tl,left));states.Add(new(s.Story,"Right",r.Case,sr,tr,right));
        }
        if(actions.Length!=storeys.Length*expectedCases.Length)return Hold("Unexpected or duplicate storey/case result rows.");
        return new("BOUNDARY_TRIGGER_SCREEN_ONLY",states.ToArray(),"IS13920 10.4.1 gross elastic signed edge compression; each boundary continuation separate. Actual boundary axial capacity, tie/confinement, shear, openings, splices and design not checked.");
    }

    public sealed record ColumnDirection(Basis Basis,string Member,string Axis,double StoreyHeightM,double BeamASaggingKNm,double BeamAHoggingKNm,
        double BeamBSaggingKNm,double BeamBHoggingKNm,string[] ExpectedCases,ColumnAction[] Actions,
        bool OpposingFramingAndPlasticHingeEquilibriumVerified,string BeamCapacityEvidence);
    public sealed record ColumnAction(string Case,string ModelSha256,string State,double SignedAnalysisShearKN,string Evidence);
    public sealed record CapacityDemand(string Status,double? AnalysisEnvelopeKN,double? RightSwayKN,double? LeftSwayKN,double? GoverningKN,string Reason);
    public static CapacityDemand ColumnShearDemand(ColumnDirection q)
    {
        CapacityDemand Hold(string why)=>new("NOT_CHECKED",null,null,null,null,why);
        if(q.Basis is null||!q.Basis.Valid||string.IsNullOrWhiteSpace(q.Member)||q.Axis is not ("X" or "Y")||
            !new[]{q.StoreyHeightM,q.BeamASaggingKNm,q.BeamAHoggingKNm,q.BeamBSaggingKNm,q.BeamBHoggingKNm}.All(double.IsFinite)||
            q.StoreyHeightM<=0||Math.Min(Math.Min(q.BeamASaggingKNm,q.BeamAHoggingKNm),Math.Min(q.BeamBSaggingKNm,q.BeamBHoggingKNm))<=0||
            !q.OpposingFramingAndPlasticHingeEquilibriumVerified||string.IsNullOrWhiteSpace(q.BeamCapacityEvidence)||
            q.ExpectedCases is not {Length:>0}||q.Actions is null||q.ExpectedCases.Any(string.IsNullOrWhiteSpace)||
            q.ExpectedCases.Distinct().Count()!=q.ExpectedCases.Length||q.Actions.Length!=q.ExpectedCases.Length||
            !q.Actions.Select(a=>a.Case).ToHashSet().SetEquals(q.ExpectedCases)||
            q.Actions.Any(a=>a.ModelSha256!=q.Basis.ModelSha256||a.State!="Concurrent ULS"||!double.IsFinite(a.SignedAnalysisShearKN)||string.IsNullOrWhiteSpace(a.Evidence)))
            return Hold("Reviewed actual opposed beam sagging/hogging capacities, storey height, same-model signed ULS roster and 7.5 applicability required.");
        double anal=q.Actions.Max(a=>Math.Abs(a.SignedAnalysisShearKN));
        double right=1.4*(q.BeamASaggingKNm+q.BeamBHoggingKNm)/q.StoreyHeightM;
        double left=1.4*(q.BeamAHoggingKNm+q.BeamBSaggingKNm)/q.StoreyHeightM;
        return new("CAPACITY_DESIGN_SHEAR_DEMAND_ONLY",anal,right,left,Math.Max(anal,Math.Max(right,left)),
            "IS13920 7.5 opposing-sway moment equilibrium and signed analysis envelope; concrete/shear reinforcement capacity and detailing NOT CHECKED.");
    }
}
