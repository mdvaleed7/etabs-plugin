using System.Data;
using System.Globalization;
using System.Net;
using System.Text;

namespace CSiNET8PluginExample1;

public enum ConcreteCreepModel
{
    FibModelCode2010,
    Is456_2000
}

public enum CementStrengthClass
{
    ClassN, // Normal hardening (s = 0.25, alpha = 0)
    ClassR, // Rapid hardening (s = 0.20, alpha = +1)
    ClassS  // Slow hardening (s = 0.38, alpha = -1)
}

public sealed record ShorteningSegmentInput(
    string StoryName,
    double StoryHeightM,
    double FckCubeMPa,
    double AreaM2,
    double NotionalThicknessH0Mm, // 2 * Ac / u
    double SteelRatioRho,
    double CumulativeDeadKN,
    double CumulativeSdlKN,
    double CumulativeLiveKN,
    double? CastDay = null, double? SlabDay = null, double? SdlDay = null, double? LiveDay = null);

public sealed record ShorteningSettings
{
    public string ProjectTitle { get; init; } = "Tall Building Axial Shortening Study";
    public string InputProvenance { get; init; } = "UNVERIFIED SYNTHETIC OR MANUAL STUDY";
    public ConcreteCreepModel CreepModel { get; init; } = ConcreteCreepModel.FibModelCode2010;
    public CementStrengthClass CementClass { get; init; } = CementStrengthClass.ClassN;
    public double RelativeHumidityPct { get; init; } = 65.0;
    public double AgingCoefficientChi { get; init; } = 0.80;
    public double SteelModulusEsMPa { get; init; } = 200000.0;
    public double SustainedLiveFraction { get; init; } = 0.25;
    public double FloorCycleDays { get; init; } = 7.0;
    public double SlabCastLagDays { get; init; } = 3.0;
    public double SdlLagDaysAfterSlab { get; init; } = 45.0;
    public double OccupancyLagDaysAfterTop { get; init; } = 90.0;
    public double TargetTimeDays { get; init; } = 3650.0; // 10 years
    public double BaySpanBetweenStacksM { get; init; } = 7.5;
    public double MaxAllowedTilt { get; init; } = 1.0 / 500.0;
    public int CamberGroupSizeStoreys { get; init; } = 3;
    public double CamberRoundingMm { get; init; } = 5.0;
}

public sealed record ShorteningStoryRow(
    string StoryName,
    double ElevationM,
    double SlabCastDay,
    double ColTotalMm,
    double ColPostElasticMm,
    double ColPostCreepMm,
    double ColPostShrinkMm,
    double ColPostTotalMm,
    double WallPostTotalMm,
    double DifferentialMm,
    double FloorTilt,
    bool TiltPassed,
    double PresetCamberColMm,
    double PresetCamberWallMm,
    double ResidualDiffMm);

public sealed record ShorteningStageRow(string Story, string Stack, double CastDay, double SlabDay, double SdlDay, double LiveDay, double DeadIncrementKN, double SdlIncrementKN, double SustainedLiveIncrementKN);

public sealed record ShorteningAuditReport(
    ShorteningSettings Settings,
    DateTimeOffset GeneratedAtUtc,
    double MaxColPostShorteningMm,
    double MaxWallPostShorteningMm,
    double MaxDifferentialMm,
    double MaxTilt,
    bool AllTiltPassed,
    double MaxResidualDiffMm,
    IReadOnlyList<ShorteningStoryRow> Rows,
    IReadOnlyList<ShorteningStageRow> StageLedger, string ScopeStatus);

/// <summary>
/// Clean-room time-dependent axial shortening, differential column-wall tilt, and presetting camber engine.
/// Implements both IS 456:2000 (Cl. 6.2.4/6.2.5) and fib Model Code 2010 creep, shrinkage, and age-dependent Ec(t)
/// with Age-Adjusted Effective Modulus (AAEM) reinforcement restraint.
/// </summary>
public static class AxialShorteningEngine
{
    public static double Ec28MPa(double fckCubeMPa) => 5000.0 * Math.Sqrt(Math.Max(15.0, fckCubeMPa));

    public static double EcAtAgeMPa(double fckCubeMPa, double ageDays, CementStrengthClass cement)
    {
        double t = Math.Max(1.0, ageDays);
        double s = cement switch { CementStrengthClass.ClassR => 0.20, CementStrengthClass.ClassS => 0.38, _ => 0.25 };
        return Ec28MPa(fckCubeMPa) * Math.Sqrt(Math.Exp(s * (1.0 - Math.Sqrt(28.0 / t))));
    }

    public static double CreepCoefficient(double tDays, double t0Days, double fckCubeMPa, double h0Mm, ShorteningSettings set)
    {
        double dt = tDays - t0Days;
        if (dt <= 0) return 0.0;
        double t0 = Math.Max(1.0, t0Days);

        if (set.CreepModel == ConcreteCreepModel.Is456_2000)
        {
            // IS 456:2000 Cl. 6.2.5.1 ultimate creep theta (7d=2.2, 28d=1.6, 365d=1.1) + time development
            double thetaUlt = t0 >= 365.0 ? 1.1
                : t0 <= 7.0 ? 2.2
                : t0 <= 28.0 ? 2.2 - 0.6 * Math.Log(t0 / 7.0) / Math.Log(4.0)
                : 1.6 - 0.5 * Math.Log(t0 / 28.0) / Math.Log(365.0 / 28.0);
            double f = Math.Pow(dt, 0.6);
            return thetaUlt * f / (10.0 + f);
        }

        // fib Model Code 2010 basic + drying creep
        double fcm = 0.8 * fckCubeMPa + 8.0;
        double h0 = Math.Max(50.0, h0Mm);
        double alpha = set.CementClass switch { CementStrengthClass.ClassR => 1.0, CementStrengthClass.ClassS => -1.0, _ => 0.0 };
        double t0Adj = Math.Max(0.5, t0 * Math.Pow(9.0 / (2.0 + Math.Pow(t0, 1.2)) + 1.0, alpha));

        double phiBc = (1.8 / Math.Pow(fcm, 0.7)) * Math.Log(Math.Pow(30.0 / t0Adj + 0.035, 2.0) * dt + 1.0);
        double alphaFcm = Math.Sqrt(35.0 / fcm);
        double betaH = Math.Min(1.5 * h0 + 250.0 * alphaFcm, 1500.0 * alphaFcm);
        double gamma = 1.0 / (2.3 + 3.5 / Math.Sqrt(t0Adj));
        double phiDc = (412.0 / Math.Pow(fcm, 1.4))
                     * ((1.0 - set.RelativeHumidityPct / 100.0) / Math.Pow(0.1 * h0, 1.0 / 3.0))
                     * (1.0 / (0.1 + Math.Pow(t0Adj, 0.2)))
                     * Math.Pow(dt / (betaH + dt), gamma);
        return phiBc + phiDc;
    }

    public static double ShrinkageStrain(double tDays, double fckCubeMPa, double h0Mm, ShorteningSettings set, double dryingStartDays = 3.0)
    {
        if (tDays <= 0) return 0.0;
        if (set.CreepModel == ConcreteCreepModel.Is456_2000)
            return 0.0003 * tDays / (35.0 + tDays);

        // fib Model Code 2010 autogenous + drying shrinkage
        double fcm = 0.8 * fckCubeMPa + 8.0;
        double h0 = Math.Max(50.0, h0Mm);
        double aBs = set.CementClass switch { CementStrengthClass.ClassR => 600, CementStrengthClass.ClassS => 800, _ => 700 };
        double aDs1 = set.CementClass switch { CementStrengthClass.ClassR => 6, CementStrengthClass.ClassS => 3, _ => 4 };
        double aDs2 = set.CementClass switch { CementStrengthClass.ClassR => 0.012, CementStrengthClass.ClassS => 0.013, _ => 0.012 };

        double epsCbs = aBs * Math.Pow(0.1 * fcm / (6.0 + 0.1 * fcm), 2.5) * 1e-6 * (1.0 - Math.Exp(-0.2 * Math.Sqrt(tDays)));
        double rhCap = Math.Min(set.RelativeHumidityPct, 99.0 * Math.Min(1.0, Math.Pow(35.0 / fcm, 0.1)));
        double betaRh = 1.55 * (1.0 - Math.Pow(rhCap / 100.0, 3.0));
        double epsCds0 = (220.0 + 110.0 * aDs1) * Math.Exp(-aDs2 * fcm) * 1e-6;
        double dtDry = Math.Max(0.0, tDays - dryingStartDays);
        double betaDs = Math.Sqrt(dtDry / (0.035 * h0 * h0 + dtDry));
        return epsCbs + epsCds0 * betaRh * betaDs;
    }

    private static (double[] Cast,double[] Slab,double[] Sdl,double[] Live) Stages(IReadOnlyList<ShorteningSegmentInput> segs,ShorteningSettings set)
    {
        bool explicitStages=segs.All(x=>x.CastDay.HasValue&&x.SlabDay.HasValue&&x.SdlDay.HasValue&&x.LiveDay.HasValue);
        if(explicitStages)return(segs.Select(x=>x.CastDay!.Value).ToArray(),segs.Select(x=>x.SlabDay!.Value).ToArray(),
            segs.Select(x=>x.SdlDay!.Value).ToArray(),segs.Select(x=>x.LiveDay!.Value).ToArray());
        if(segs.Any(x=>x.CastDay.HasValue||x.SlabDay.HasValue||x.SdlDay.HasValue||x.LiveDay.HasValue))
            throw new ArgumentException("Supply all four construction days per story, or leave all blank for explicitly assumed uniform sequence.");
        var cast=Enumerable.Range(0,segs.Count).Select(i=>i*set.FloorCycleDays).ToArray();
        var slab=cast.Select(x=>x+set.SlabCastLagDays).ToArray();
        return(cast,slab,slab.Select(x=>x+set.SdlLagDaysAfterSlab).ToArray(),Enumerable.Repeat(slab[^1]+set.OccupancyLagDaysAfterTop,segs.Count).ToArray());
    }
    private static ShorteningStageRow[] Ledger(IReadOnlyList<ShorteningSegmentInput> segs,ShorteningSettings set,string stack)
    {
        var a=Stages(segs,set);var result=new List<ShorteningStageRow>();
        for(int i=0;i<segs.Count;i++){
            var x=segs[i];var next=i+1<segs.Count?segs[i+1]:null;
            result.Add(new(x.StoryName,stack,a.Cast[i],a.Slab[i],a.Sdl[i],a.Live[i],x.CumulativeDeadKN-(next?.CumulativeDeadKN??0),
                x.CumulativeSdlKN-(next?.CumulativeSdlKN??0),(x.CumulativeLiveKN-(next?.CumulativeLiveKN??0))*set.SustainedLiveFraction));
        }
        return result.ToArray();
    }
    private static void Validate(ShorteningSettings set,IReadOnlyList<ShorteningSegmentInput> col,IReadOnlyList<ShorteningSegmentInput> wall)
    {
        static bool F(params double[] v)=>v.All(double.IsFinite);
        if(set is null||col is null||wall is null||col.Count==0||col.Count!=wall.Count||string.IsNullOrWhiteSpace(set.InputProvenance)||
            !Enum.IsDefined(set.CreepModel)||!Enum.IsDefined(set.CementClass)||
            !F(set.RelativeHumidityPct,set.AgingCoefficientChi,set.SteelModulusEsMPa,set.SustainedLiveFraction,set.FloorCycleDays,set.SlabCastLagDays,
               set.SdlLagDaysAfterSlab,set.OccupancyLagDaysAfterTop,set.TargetTimeDays,set.BaySpanBetweenStacksM,set.MaxAllowedTilt,set.CamberRoundingMm)||
            set.RelativeHumidityPct<20||set.RelativeHumidityPct>99||set.AgingCoefficientChi<0||set.AgingCoefficientChi>1||set.SteelModulusEsMPa<=0||
            set.SustainedLiveFraction<0||set.SustainedLiveFraction>1||set.FloorCycleDays<=0||set.SlabCastLagDays<1||set.SdlLagDaysAfterSlab<0||
            set.OccupancyLagDaysAfterTop<0||set.TargetTimeDays<=0||set.BaySpanBetweenStacksM<=0||set.MaxAllowedTilt<=0||
            set.CamberGroupSizeStoreys<1||set.CamberRoundingMm<=0)
            throw new ArgumentException("Supply finite reviewed settings and matching nonempty continuous column/wall stacks.");
        void Stack(IReadOnlyList<ShorteningSegmentInput> a){
            if(a.Any(x=>x is null||string.IsNullOrWhiteSpace(x.StoryName)||!F(x.StoryHeightM,x.FckCubeMPa,x.AreaM2,x.NotionalThicknessH0Mm,
                x.SteelRatioRho,x.CumulativeDeadKN,x.CumulativeSdlKN,x.CumulativeLiveKN)||x.StoryHeightM<=0||x.FckCubeMPa<15||x.FckCubeMPa>80||
                x.AreaM2<=0||x.NotionalThicknessH0Mm<50||x.SteelRatioRho<0||x.SteelRatioRho>.08||x.CumulativeDeadKN<0||x.CumulativeSdlKN<0||x.CumulativeLiveKN<0)||
                a.Select(x=>x.StoryName.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=a.Count)
                throw new ArgumentException("Incomplete, duplicate or invalid stack geometry/material/cumulative compression input.");
            for(int i=1;i<a.Count;i++)if(a[i].CumulativeDeadKN>a[i-1].CumulativeDeadKN||a[i].CumulativeSdlKN>a[i-1].CumulativeSdlKN||
                a[i].CumulativeLiveKN>a[i-1].CumulativeLiveKN)throw new ArgumentException("Cumulative compression must decrease bottom to top in this continuous untransferred free-stack model; redistribution or negative increment unsupported.");
            var q=Stages(a,set);
            for(int i=0;i<a.Count;i++)if(!F(q.Cast[i],q.Slab[i],q.Sdl[i],q.Live[i])||q.Cast[i]<0||q.Slab[i]<q.Cast[i]+1||
                q.Sdl[i]<q.Slab[i]||q.Live[i]<q.Slab[i]||set.TargetTimeDays<Math.Max(q.Sdl[i],q.Live[i])||
                (i>0&&(q.Cast[i]<=q.Cast[i-1]||q.Slab[i]<=q.Slab[i-1])))
                throw new ArgumentException("Invalid stage day order or target before a specified load activation; no automatic extension of target date.");
        }
        Stack(col);Stack(wall);
        var cs=Stages(col,set);var ws=Stages(wall,set);
        for(int i=0;i<col.Count;i++)if(col[i].StoryName.Trim()!=wall[i].StoryName.Trim()||
            Math.Abs(col[i].StoryHeightM-wall[i].StoryHeightM)>1e-6||Math.Abs(cs.Slab[i]-ws.Slab[i])>1e-6)
            throw new ArgumentException("Column/wall floors must share story identity, elevation and slab-level reference day.");
    }

    private sealed record StackShortening(double[] TotalMm, double[] PostElMm, double[] PostCrMm, double[] PostShMm, double[] PostTotalMm, double[] SlabDays);

    private static StackShortening EvaluateStack(IReadOnlyList<ShorteningSegmentInput> segs, ShorteningSettings set)
    {
        int n = segs.Count;
        var stages = Stages(segs,set);
        double[] castDay=stages.Cast, slabDay=stages.Slab, sdlDay=stages.Sdl, liveDay=stages.Live;
        double targetT = set.TargetTimeDays;

        // Incremental storey loads added at each level
        double[] incDead = new double[n], incSdl = new double[n], incLive = new double[n];
        for (int i = 0; i < n; i++)
        {
            incDead[i] = segs[i].CumulativeDeadKN - (i + 1 < n ? segs[i + 1].CumulativeDeadKN : 0);
            incSdl[i] = segs[i].CumulativeSdlKN - (i + 1 < n ? segs[i + 1].CumulativeSdlKN : 0);
            incLive[i] = segs[i].CumulativeLiveKN - (i + 1 < n ? segs[i + 1].CumulativeLiveKN : 0);
        }

        (double El, double Cr, double Sh)[] CumulativeAtTime(double evalTime)
        {
            var cum = new (double El, double Cr, double Sh)[n];
            double sumEl = 0, sumCr = 0, sumSh = 0;
            for (int i = 0; i < n; i++)
            {
                var seg = segs[i];
                double el = 0, cr = 0, sh = 0;
                if (evalTime >= castDay[i] && seg.AreaM2 > 1e-6)
                {
                    double agMm2 = seg.AreaM2 * 1e6;
                    double rho = seg.SteelRatioRho;
                    double asMm2 = rho * agMm2;
                    double acMm2 = (1.0 - rho) * agMm2;
                    double ec28 = Ec28MPa(seg.FckCubeMPa);

                    void AddIncrement(double pKN, double loadDay)
                    {
                        if (pKN <= 0 || evalTime < loadDay) return;
                        double ageAtLoad = Math.Max(1.0, loadDay - castDay[i]);
                        double ageAtEval = evalTime - castDay[i];
                        double ecLoad = EcAtAgeMPa(seg.FckCubeMPa, ageAtLoad, set.CementClass);
                        double epsEl = (pKN * 1000.0) / (acMm2 * ecLoad + asMm2 * set.SteelModulusEsMPa);
                        double phi = CreepCoefficient(ageAtEval, ageAtLoad, seg.FckCubeMPa, seg.NotionalThicknessH0Mm, set);
                        double ecEff = 1.0 / (1.0 / ecLoad + set.AgingCoefficientChi * phi / ec28);
                        double epsTot = (pKN * 1000.0) / (acMm2 * ecEff + asMm2 * set.SteelModulusEsMPa);
                        el += epsEl;
                        cr += Math.Max(0, epsTot - epsEl);
                    }

                    for (int k = i; k < n; k++)
                    {
                        AddIncrement(incDead[k], slabDay[k]);
                        AddIncrement(incSdl[k], sdlDay[k]);
                        AddIncrement(incLive[k] * set.SustainedLiveFraction, liveDay[k]);
                    }

                    double ageEval = evalTime - castDay[i];
                    double phiSh = CreepCoefficient(ageEval, Math.Min(7.0, ageEval), seg.FckCubeMPa, seg.NotionalThicknessH0Mm, set);
                    double ecEffSh = 1.0 / (1.0 / ec28 + set.AgingCoefficientChi * phiSh / ec28);
                    double freeSh = ShrinkageStrain(ageEval, seg.FckCubeMPa, seg.NotionalThicknessH0Mm, set);
                    sh = freeSh * (acMm2 * ecEffSh) / (acMm2 * ecEffSh + asMm2 * set.SteelModulusEsMPa);
                }

                sumEl += el * seg.StoryHeightM * 1000.0;
                sumCr += cr * seg.StoryHeightM * 1000.0;
                sumSh += sh * seg.StoryHeightM * 1000.0;
                cum[i] = (sumEl, sumCr, sumSh);
            }
            return cum;
        }

        // Baseline shortening already occurred at the exact moment each floor slab is cast level
        var atCast = new (double El, double Cr, double Sh)[n];
        for (int m = 0; m < n; m++)
            atCast[m] = CumulativeAtTime(slabDay[m])[m];

        var atTarget = CumulativeAtTime(targetT);
        double[] tot = new double[n], pEl = new double[n], pCr = new double[n], pSh = new double[n], pTot = new double[n];
        for (int m = 0; m < n; m++)
        {
            tot[m] = atTarget[m].El + atTarget[m].Cr + atTarget[m].Sh;
            pEl[m] = atTarget[m].El - atCast[m].El;
            pCr[m] = atTarget[m].Cr - atCast[m].Cr;
            pSh[m] = atTarget[m].Sh - atCast[m].Sh;
            pTot[m] = pEl[m] + pCr[m] + pSh[m];
        }
        return new(tot, pEl, pCr, pSh, pTot, slabDay);
    }

    public static ShorteningAuditReport Evaluate(
        ShorteningSettings settings,
        IReadOnlyList<ShorteningSegmentInput> columnStack,
        IReadOnlyList<ShorteningSegmentInput> wallStack)
    {
        Validate(settings,columnStack,wallStack);

        var col = EvaluateStack(columnStack, settings);
        var wall = EvaluateStack(wallStack, settings);
        int n = columnStack.Count;

        // Grouped camber presetting (block averages rounded to CamberRoundingMm)
        int block = settings.CamberGroupSizeStoreys;
        double inc = settings.CamberRoundingMm;
        double[] camCol = new double[n], camWall = new double[n];
        for (int start = 0; start < n; start += block)
        {
            int end = Math.Min(n, start + block);
            double avgC = Enumerable.Range(start, end - start).Average(i => col.PostTotalMm[i]);
            double avgW = Enumerable.Range(start, end - start).Average(i => wall.PostTotalMm[i]);
            double rc = inc * Math.Round(avgC / inc, MidpointRounding.AwayFromZero);
            double rw = inc * Math.Round(avgW / inc, MidpointRounding.AwayFromZero);
            for (int i = start; i < end; i++) { camCol[i] = rc; camWall[i] = rw; }
        }

        var rows = new List<ShorteningStoryRow>(n);
        double elev = 0;
        double spanMm = settings.BaySpanBetweenStacksM * 1000.0;
        for (int i = 0; i < n; i++)
        {
            elev += columnStack[i].StoryHeightM;
            double diff = col.PostTotalMm[i] - wall.PostTotalMm[i];
            double tilt = Math.Abs(diff) / spanMm;
            double resDiff = (col.PostTotalMm[i] - camCol[i]) - (wall.PostTotalMm[i] - camWall[i]);
            rows.Add(new ShorteningStoryRow(
                columnStack[i].StoryName, Math.Round(elev, 2), col.SlabDays[i],
                col.TotalMm[i], col.PostElMm[i], col.PostCrMm[i], col.PostShMm[i], col.PostTotalMm[i],
                wall.PostTotalMm[i], diff, tilt, tilt <= settings.MaxAllowedTilt + 1e-9,
                camCol[i], camWall[i], resDiff));
        }

        var stageLedger=Ledger(columnStack,settings,"Column").Concat(Ledger(wallStack,settings,"Wall")).ToArray();
        bool creepApplicabilityHold=columnStack.Concat(wallStack).Any(s=>(s.CumulativeDeadKN+s.CumulativeSdlKN+s.CumulativeLiveKN*settings.SustainedLiveFraction)*1000/(s.AreaM2*1e6)>s.FckCubeMPa/3);
        double freeShrinkMax=new[]{columnStack,wallStack}.SelectMany(stack=>{var dates=Stages(stack,settings);return stack.Select((s,i)=>ShrinkageStrain(settings.TargetTimeDays-dates.Cast[i],s.FckCubeMPa,s.NotionalThicknessH0Mm,settings));}).Max();
        var scope="PRELIMINARY FREE-STACK SCREEN ONLY — NOT VERIFIED CONSTRUCTION-SEQUENCE FE OR CODE APPROVAL";
        if(creepApplicabilityHold)scope+="; HIGH GROSS SUSTAINED STRESS: LINEAR CREEP APPLICABILITY NOT VERIFIED";
        if(freeShrinkMax>.0004)scope+="; FREE SHRINKAGE EXCEEDS 400 microstrain base IS 16700 screen — REVIEW PROJECT APPLICABILITY";
        return new ShorteningAuditReport(
            settings, DateTimeOffset.UtcNow,
            rows.Max(r => r.ColPostTotalMm),
            rows.Max(r => r.WallPostTotalMm),
            rows.Max(r => Math.Abs(r.DifferentialMm)),
            rows.Max(r => r.FloorTilt),
            rows.All(r => r.TiltPassed),
            rows.Max(r => Math.Abs(r.ResidualDiffMm)),
            rows,stageLedger,scope);
    }

    public static DataTable ToDataTable(ShorteningAuditReport report)
    {
        var t = new DataTable($"PRELIMINARY {report.Settings.InputProvenance} Axial Shortening • {report.Settings.CreepModel} • T={report.Settings.TargetTimeDays:F0}d");
        foreach (string col in new[]
        {
            "Story", "Elev (m)", "Slab Day", "Col Total (mm)", "Col Post-El (mm)", "Col Post-Cr (mm)",
            "Col Post-Sh (mm)", "Col Post (mm)", "Wall Post (mm)", "Diff (mm)", "Tilt", "Status",
            "Preset Col (mm)", "Preset Wall (mm)", "Residual Diff (mm)", "Scope", "Input source"
        })
            t.Columns.Add(col);
        foreach (var r in report.Rows.Reverse())
        {
            t.Rows.Add(r.StoryName, r.ElevationM.ToString("F2", CultureInfo.InvariantCulture), r.SlabCastDay.ToString("F0", CultureInfo.InvariantCulture),
                r.ColTotalMm.ToString("F2", CultureInfo.InvariantCulture), r.ColPostElasticMm.ToString("F2", CultureInfo.InvariantCulture),
                r.ColPostCreepMm.ToString("F2", CultureInfo.InvariantCulture), r.ColPostShrinkMm.ToString("F2", CultureInfo.InvariantCulture),
                r.ColPostTotalMm.ToString("F2", CultureInfo.InvariantCulture), r.WallPostTotalMm.ToString("F2", CultureInfo.InvariantCulture),
                r.DifferentialMm.ToString("F2", CultureInfo.InvariantCulture), r.FloorTilt.ToString("F5", CultureInfo.InvariantCulture),
                r.TiltPassed ? "WITHIN_ASSUMED_TILT_SCREEN" : "REVIEW_PRESET_SCREEN",
                r.PresetCamberColMm.ToString("F0", CultureInfo.InvariantCulture), r.PresetCamberWallMm.ToString("F0", CultureInfo.InvariantCulture),
                r.ResidualDiffMm.ToString("F2", CultureInfo.InvariantCulture), report.ScopeStatus, report.Settings.InputProvenance);
        }
        return t;
    }

    public static string BuildHtmlReport(ShorteningAuditReport report)
    {
        static string E(string s) => WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'><title>Axial Shortening &amp; Camber Report</title><style>");
        sb.AppendLine("body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#1b2838;font-size:12px;}");
        sb.AppendLine("h1{color:#0f3c6e;border-bottom:2px solid #0f3c6e;padding-bottom:6px;} .box{background:#f3f6fa;padding:12px;border-left:4px solid #0f3c6e;margin-bottom:14px;}");
        sb.AppendLine("table{border-collapse:collapse;width:100%;font-size:11px;} th{background:#0f3c6e;color:#fff;padding:5px;text-align:left;} td{border-bottom:1px solid #d9e2ec;padding:4px;}");
        sb.AppendLine("</style></head><body>");
        sb.AppendLine($"<h1>Time-Dependent Axial Shortening &amp; Camber Report — {E(report.Settings.ProjectTitle)}</h1>");
        sb.AppendLine($"<div class='box'><b>Model:</b> {report.Settings.CreepModel} | <b>RH:</b> {report.Settings.RelativeHumidityPct:F0}% | <b>Target Day:</b> {report.Settings.TargetTimeDays:F0} d | <b>Max Col Post:</b> {report.MaxColPostShorteningMm:F1} mm | <b>Max Wall Post:</b> {report.MaxWallPostShorteningMm:F1} mm | <b>Max Uncompensated Diff:</b> {report.MaxDifferentialMm:F1} mm (Residual after preset: {report.MaxResidualDiffMm:F1} mm) | <b>Generated UTC:</b> {DateTime.UtcNow:O}</div>");
        var dt = ToDataTable(report);
        sb.AppendLine($"<p><b>{E(report.ScopeStatus)}</b><br/>Input provenance: {E(report.Settings.InputProvenance)}</p>");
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
        sb.AppendLine("<h2>Construction-stage load ledger (increments, not cumulative)</h2><table><thead><tr><th>Story</th><th>Stack</th><th>Cast</th><th>Slab</th><th>SDL</th><th>Live</th><th>Dead (kN)</th><th>SDL (kN)</th><th>Sustained live (kN)</th></tr></thead><tbody>");
        foreach(var k in report.StageLedger)
            sb.AppendLine($"<tr><td>{E(k.Story)}</td><td>{E(k.Stack)}</td><td>{k.CastDay:F1}</td><td>{k.SlabDay:F1}</td><td>{k.SdlDay:F1}</td><td>{k.LiveDay:F1}</td><td>{k.DeadIncrementKN:F2}</td><td>{k.SdlIncrementKN:F2}</td><td>{k.SustainedLiveIncrementKN:F2}</td></tr>");
        sb.AppendLine("</tbody></table>");
        sb.AppendLine("<p><i>Preliminary unrestrained two-stack calculation; assumed sequential compression, approximate creep/shrinkage models (not certified code time functions), no frame interaction, differential settlement, temperature, outrigger/transfer redistribution or construction compensation verification. Verify actual mix, sustained combinations, stage and datum, and long-term movement criteria independently with the Engineer of Record. IS 16700:2023 7.3.13/7.4 applicability and issued amendment must be reviewed.</i></p>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }
}
