using EtabsWindAutomation;

internal static class WindStudioChecks
{
    internal static void Run()
    {
        static void Verify(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException($"Wind studio check failed • {name}");
        }

        // 1. IS 875 Table 1 & Cl. 6.3.1 equation for k1
        Verify(Math.Abs(Is875CodeTables.RiskCoefficientK1(50, 44, out _) - 1.00) < 1e-12 &&
               Math.Abs(Is875CodeTables.RiskCoefficientK1(5, 50, out _) - 0.70) < 1e-12 &&
               Math.Abs(Is875CodeTables.RiskCoefficientK1(100, 44, out _) - 1.07) < 1e-12,
               "Table 1 exact k1 values");
        // N=20 yr, Vb=44 (A=24.4, B=5.0): (24.4 - 5*ln(-ln(0.37)/20)) / 44.4 = 0.888600...
        double k1_20 = Is875CodeTables.RiskCoefficientK1(20, 44, out _);
        double k1_20_ref = (24.4 - 5.0 * Math.Log(-Math.Log(0.37) / 20.0)) / (24.4 + 20.0);
        Verify(Math.Abs(k1_20 - k1_20_ref) < 1e-12, $"Cl. 6.3.1 20-yr k1 equation: got {k1_20}");

        // 2. Table 2 static k2, Table 3 hx, Table 4 Ka, Annex C k3, Fig. 4 Cf, Cat-4 30m clamp
        Verify(Math.Abs(Is875CodeTables.StaticK2(50, 3) - 1.12) < 1e-12 &&
               Math.Abs(Is875CodeTables.StaticK2(100, 2) - 1.24) < 1e-12 &&
               Math.Abs(Is875CodeTables.StaticK2(20, 4) - 0.80) < 1e-12 &&
               Math.Abs(Is875CodeTables.DevelopedHeightHx(2.0, 3) - 110.0) < 1e-12 &&
               Math.Abs(Is875CodeTables.AreaAveragingKa(10.0) - 1.00) < 1e-12 &&
               Math.Abs(Is875CodeTables.AreaAveragingKa(25.0) - 0.90) < 1e-12 &&
               Math.Abs(Is875CodeTables.AreaAveragingKa(62.5) - 0.85) < 1e-12 &&
               Math.Abs(Is875CodeTables.AreaAveragingKa(150.0) - 0.80) < 1e-12 &&
               Math.Abs(Is875CodeTables.TopographyK3(30, 300, 0.8, out _) - 1.096) < 1e-12 &&
               Math.Abs(Is875CodeTables.ForceCoefficientFig4(5.0, 1.0) - 1.40) < 1e-12 &&
               Math.Abs(Is875CodeTables.ForceCoefficientFig4(10.0, 1.0) - 1.75) < 1e-12 &&
               Math.Abs(Is875CodeTables.ForceCoefficientFig4(20.0, 0.67) - 2.50) < 1e-12 &&
               Math.Abs(Is875CodeTables.ForceCoefficientFig4(double.PositiveInfinity, 0.67) - 2.77) < 1e-12 &&
               Math.Abs(Is875CodeTables.ForceCoefficientFig4(20.0, 0.80) - 2.33) < 1e-12 &&
               Math.Abs(Is875CodeTables.ForceCoefficientFig4(double.PositiveInfinity, 0.80) - 2.52) < 1e-12 &&
               Math.Abs(Is875CodeTables.ForceCoefficientFig4(20.0, 1.0) - 2.02) < 1e-12 &&
               Math.Abs(Is875CodeTables.ForceCoefficientFig4(double.PositiveInfinity, 1.0) - 2.17) < 1e-12 &&
               Math.Abs(Is875CodeTables.ForceCoefficientFig4(1.0, 3.0) - 0.95) < 1e-12 &&
               Math.Abs(Is875CodeTables.ForceCoefficientFig4(double.PositiveInfinity, 3.0) - 1.28) < 1e-12 &&
               Is875CodeTables.ForceCoefficientFig4(1.0, 3.0) > Is875CodeTables.ForceCoefficientFig4(0.5, 3.0) &&
               Math.Abs(Is875CodeTables.HourlyMeanK2i(5.0, 4, true) - Is875CodeTables.HourlyMeanK2i(30.0, 4, true)) < 1e-12,
               "IS 875 Tables 2/3/4, Annex C k3, pixel-verified Fig. 4A/4B Cf & Cat-4 clamp");

        // 2b. Verify reciprocal b/h = 1/(h/b) interpolation for h/b > 20 approaching h/b = +infinity
        double cf20Pk = Is875CodeTables.ForceCoefficientFig4(20.0, 0.67);
        double cfInfPk = Is875CodeTables.ForceCoefficientFig4(double.PositiveInfinity, 0.67);
        double cf30Pk = Is875CodeTables.ForceCoefficientFig4(30.0, 0.67);
        double cf40Pk = Is875CodeTables.ForceCoefficientFig4(40.0, 0.67);
        Verify(Math.Abs(cf30Pk - (cf20Pk + (1.0 / 3.0) * (cfInfPk - cf20Pk))) < 1e-12 &&
               Math.Abs(cf40Pk - (cf20Pk + 0.5 * (cfInfPk - cf20Pk))) < 1e-12,
               $"Fig. 4A reciprocal b/h interpolation failed: Cf(30)={cf30Pk:F4}, Cf(40)={cf40Pk:F4}");

        // 2c. Verify exact IS 875 Cl. 10.2 s = 0 mode (GustFactorLevelMode.BaseLevelZero) on Is875WindCalculator
        var s0Stories = Enumerable.Range(1, 20)
            .Select(i => new StoryGeometry { Name = $"F{i}", StoryHeightM = 4.0, HeightAboveGroundM = i * 4.0, WidthXM = 20.0, WidthYM = 30.0, TerrainCategory = 3 })
            .ToArray();
        var sZRes = Is875WindCalculator.Calculate(new WindSettings { GustFactorLevel = GustFactorLevelMode.StoryHeightZ }, s0Stories);
        var s0Res = Is875WindCalculator.Calculate(new WindSettings { GustFactorLevel = GustFactorLevelMode.BaseLevelZero }, s0Stories);
        double g0Val = s0Res.X.Stories[0].GustFactor;
        // Independent closed-form Cl. 10.2 s = 0 check at h = 80 m, b0h = 30 m, TC3, Vb = 50, fa = 0.21, beta = 0.02
        double h80 = 80.0, z0Tc3 = 0.2;
        double vh80 = 50.0 * 0.1423 * Math.Log(h80 / z0Tc3) * Math.Pow(z0Tc3, 0.0706);
        double ih1 = 0.3507 - 0.0535 * Math.Log10(h80 / 0.002);
        double ih4 = 0.466 - 0.1358 * Math.Log10(h80 / 2.0);
        double ih80 = ih1 + 3.0 / 7.0 * (ih4 - ih1);
        double lh80 = 85.0 * Math.Pow(h80 / 10.0, 0.25);
        double bs0 = 1.0 / (1.0 + Math.Sqrt(0.26 * h80 * h80 + 0.46 * 30.0 * 30.0) / lh80);
        double phi0 = 4.0 * ih80 * Math.Sqrt(bs0) / 2.0;
        double sSize0 = 1.0 / ((1.0 + 3.5 * 0.21 * h80 / vh80) * (1.0 + 4.0 * 0.21 * 30.0 / vh80));
        double nRed0 = 0.21 * lh80 / vh80;
        double eSpec0 = Math.PI * nRed0 / Math.Pow(1.0 + 70.8 * nRed0 * nRed0, 5.0 / 6.0);
        double gR0 = Math.Sqrt(2.0 * Math.Log(3600.0 * 0.21));
        double g0Hand = 1.0 + 2.0 * ih80 * Math.Sqrt(16.0 * bs0 * Math.Pow(1.0 + phi0, 2.0) + (1.0 * gR0 * gR0 * sSize0 * eSpec0) / 0.02);
        Verify(s0Res.X.Stories.All(st => Math.Abs(st.GustFactor - g0Val) < 1e-12) &&
               Math.Abs(g0Val - g0Hand) < 1e-10 &&
               s0Res.X.Stories.Sum(st => st.AlongStoryForceKn) < sZRes.X.Stories.Sum(st => st.AlongStoryForceKn),
               $"Cl. 10.2 s=0 Gust Factor check failed: got G0={g0Val:F6}, hand={g0Hand:F6}");

        // 3. Figs. 10 & 11 unified 65-station (0.25-step) BIS Cfs + AS/NZS 1170.2 Cl. 6.3 log10(Cfs) interpolation on (Vr, I, h:b, b:d)
        Verify(Math.Abs(Is875CodeTables.CrossWindSpectrumCfs(2.0, 0.12, 6.0, 1.0) - 0.00050) < 1e-9 &&
               Math.Abs(Is875CodeTables.CrossWindSpectrumCfs(2.0, 0.20, 3.0, 1.0) - 0.00203) < 1e-9 &&
               Math.Abs(Is875CodeTables.CrossWindSpectrumCfs(8.75, 0.12, 6.0, 0.5) - 0.06090) < 1e-9 &&
               Math.Abs(Is875CodeTables.CrossWindSpectrumCfs(9.0, 0.12, 6.0, 1.0) - 0.09906) < 1e-9 &&
               Math.Abs(Is875CodeTables.CrossWindSpectrumCfs(9.0, 0.20, 6.0, 2.0) - 0.01384) < 1e-9 &&
               Math.Abs(Is875CodeTables.CrossWindSpectrumCfs(18.0, 0.20, 6.0, 2.0) - 0.03900) < 1e-9,
               "IS 875 Figs. 10 & 11 unified 65-station BIS Cfs exact grid points");
        // Independent closed-form AS/NZS 1170.2 Cl. 6.3 log10(Cfs) check at Vr=9.0, I=0.16 (wI=0.5), h/b=6.0, d/b=1.6 (b/d=0.625 -> w=(1-0.625)/0.5=0.75)
        double sqMidHand = Math.Pow(10.0, 0.5 * (Math.Log10(0.09906) + Math.Log10(0.06946)));
        double r12MidHand = Math.Pow(10.0, 0.5 * (Math.Log10(0.00855) + Math.Log10(0.01384)));
        double cfsBdHand = Math.Pow(10.0, Math.Log10(sqMidHand) + 0.75 * (Math.Log10(r12MidHand) - Math.Log10(sqMidHand)));
        double cfsBdGot = Is875CodeTables.CrossWindSpectrumCfs(9.0, 0.16, 6.0, 1.6);
        Verify(Math.Abs(cfsBdGot - cfsBdHand) < 1e-12,
               $"AS/NZS 1170.2 Cl. 6.3 log10(Cfs) b:d interpolation mismatch: got {cfsBdGot:G6}, hand {cfsBdHand:G6}");

        // 4. Full 30-storey tall building evaluation across 50/20/10/5 yr return periods
        var tallStories = new List<WindStudioStoryInput>();
        double z = 0;
        for (int i = 1; i <= 30; i++)
        {
            double h = i == 1 ? 4.2 : 3.2;
            z += h;
            tallStories.Add(new($"L{i:00}", Math.Round(z, 2), h, 28.0, 22.0, 720.0));
        }
        var tallInput = new WindStudioInput
        {
            ProjectTitle = "Tower <W & C>",
            City = "Mumbai", // Vb = 44
            TerrainNearX = 3, TerrainFarX = 2, FetchKmX = 1.0, // hx = 80 m -> upper levels shift to TC2!
            TerrainNearY = 3, TerrainFarY = 3,
            DesignTxSec = 2.65, DesignTySec = 2.25,
            ServiceTxSec = 2.25, ServiceTySec = 1.90,
            InterferenceIF = 1.15,
            GustMode = GustForceDistributionMode.EnvelopeBaseAndIncremental,
            Stories = tallStories
        };

        var report = Is875WindStudioEngine.Evaluate(tallInput);
        Verify(report.ReturnPeriodResults.Count == 4, "All 4 default return periods evaluated");
        var r50 = report.ReturnPeriodResults[0];
        var r20 = report.ReturnPeriodResults[1];
        var r10 = report.ReturnPeriodResults[2];
        var r5 = report.ReturnPeriodResults[3];

        var oneFloor=r50.X with {Stories=[r50.X.Stories[0] with{StoryName="L1",TributaryAreaAz_M2=40,ElevationAboveBaseM=3,FinalAlongForceKN=80,FinalAcrossForceKN=-20}]};
        Is875WindStudioEngine.WindPath[] paths=[new("L1","A","D1",10,.25,.6),new("L1","B","D2",30,.75,.4)];
        var splitRows=Is875WindStudioEngine.AllocatePaths(oneFloor,paths);
        Verify((double)splitRows.Rows[0]["Along kN"]==20&&(double)splitRows.Rows[1]["Across kN"]==-8&&
            (double)splitRows.Rows[0]["Across moment kNm"]==-36,"Two paths preserve signs and separate wind shares");
        foreach(var bad in new[]{paths[1] with{AreaM2=29},paths[1] with{AlongShare=.8},paths[1] with{AcrossShare=double.NaN},paths[1] with{Zone="A",Path="D1"}})
        {
            bool blocked=false;
            try{Is875WindStudioEngine.AllocatePaths(oneFloor,[paths[0],bad]);}catch(System.IO.InvalidDataException){blocked=true;}
            Verify(blocked,"Reject inconsistent wind area, shares or identity");
        }

        var mixed = r50 with { X = r50.X with { UsedStaticMethod = true } };
        var preview = mixed.Plan("W50", true);
        Verify(preview.Patterns.Length == 6 && preview.Combinations.Length == 2 &&
            preview.Patterns.All(p => !p.Name.Contains("X_AC")) &&
            preview.Combinations.SelectMany(c => c.Terms).All(t => preview.Patterns.Any(p => p.Name == t.CaseName)),
            "Static X only has along forces, dynamic Y also has across forces and combinations");
        var reverse = preview.Patterns.Single(p => p.Name == "W50_Y_AC-");
        Verify(reverse.GlobalX && reverse.Force(r50.Y.Stories[0] with { FinalAcrossForceKN = 17.25 }) == -17.25,
            "Y across reverse sign in global X");
        var bothStatic = (mixed with { Y = r50.Y with { UsedStaticMethod = true } }).Plan("S", true);
        Verify(bothStatic.Patterns.Length == 4 && bothStatic.Combinations.Length == 0 &&
            r50.Plan("D", false).Combinations.Length == 0, "No combinations for static directions or unchecked option");
        try { r50.Plan("W 1", false); Verify(false, "Invalid prefix accepted"); }
        catch (ArgumentException) { }

        Verify(r50.X.BaseShearAlongKN > r20.X.BaseShearAlongKN &&
               r20.X.BaseShearAlongKN > r10.X.BaseShearAlongKN &&
               r10.X.BaseShearAlongKN > r5.X.BaseShearAlongKN,
               "Monotonic return-period base shear ordering (50 > 20 > 10 > 5 yr)");

        // Verify Annex B terrain transition happened above hx=80m in X (top story is at 97m > 80m -> TC2!)
        Verify(r50.X.Stories[0].TerrainNote.Contains("TC2") && r50.X.Stories[^1].TerrainNote.Contains("TC3"),
               $"Annex B terrain change did not transition across hx=80m: top='{r50.X.Stories[0].TerrainNote}', bot='{r50.X.Stories[^1].TerrainNote}'");

        // Verify exact analytical across-wind base overturning moment equilibrium: Sum(z*Fc) ≈ Mc * IF
        double expectedMcX = r50.X.CrossBaseMomentMcKNm * tallInput.InterferenceIF;
        double relErrMc = Math.Abs(r50.X.OverturningAcrossCheckKNm - expectedMcX) / expectedMcX;
        Verify(relErrMc < 0.01, $"Across-wind overturning moment mismatch: Sum(z*Fc)={r50.X.OverturningAcrossCheckKNm:F1} vs Mc*IF={expectedMcX:F1} ({relErrMc:P2})");

        // Verify peak acceleration computation & vector combination
        Verify(r10.X.HasMassData && r10.X.AccelAlongMps2 > 0 && r10.X.AccelAcrossMps2 > 0 &&
               Math.Abs(r10.X.AccelCombinedMps2 - double.Hypot(r10.X.AccelAlongMps2, r10.X.AccelAcrossMps2)) < 1e-12,
               "Peak acceleration vector combination");

        // 5. Cl. 9.1 Static switch + Cl. 7.4.1 Frictional drag verification on deep low-rise building
        var lowDeep = new WindStudioInput
        {
            City = "Bengaluru",
            DesignTxSec = 0.40, DesignTySec = 0.40, // fa = 2.5 Hz >= 1.0 Hz
            AlwaysUseGustFactor = false,
            FrictionalDragCfPrime = 0.02,
            ReturnPeriods = [new(50, "ULS")],
            Stories =
            [
                new("L1", 4.0, 4.0, 80.0, 15.0),
                new("L2", 8.0, 4.0, 80.0, 15.0),
                new("L3", 12.0, 4.0, 80.0, 15.0) // H=12, minDim=15 -> H/bmin=0.8 <= 5; d=80 > 4*min(12,15)=48 -> friction applies!
            ]
        };
        var lowRep = Is875WindStudioEngine.Evaluate(lowDeep).ReturnPeriodResults[0];
        Verify(lowRep.X.UsedStaticMethod && lowRep.X.BaseShearAcrossKN == 0 && lowRep.X.FrictionTotalKN > 0,
               $"Static switch & Cl. 7.4.1 frictional drag failed: static={lowRep.X.UsedStaticMethod}, fric={lowRep.X.FrictionTotalKN:F2}");

        // 6. Export table & escaped HTML verification
        var dt = Is875WindStudioEngine.ToStoreyDataTable(r50.X);
        string html = Is875WindStudioEngine.BuildHtmlReport(report);
        Verify(dt.Rows.Count == 30 && dt.Columns.Count == 21 && html.Contains("Tower &lt;W &amp; C&gt;") && html.Contains("IS 875 (Part 3):2015"),
               "Wind Studio DataTable and HTML escaping");

        // 7. Podium + Tower Setback Zoning, Top-Zone m0 Acceleration, Equivalent Slab Depth, Multi-Diaphragm, & IS 875 Cl. 10.4 Combos
        var podiumTowerStories = new List<WindStudioStoryInput>();
        double zp = 0;
        for (int i = 1; i <= 25; i++)
        {
            double hi = 4.0;
            zp += hi;
            bool isPodium = i <= 5;
            double wx = isPodium ? 60.0 : 30.0; // 50% area drop (<75%) triggers setback zone at storey 6!
            double wy = isPodium ? 40.0 : 20.0;
            double mass = isPodium ? 2400.0 : 600.0;
            podiumTowerStories.Add(new($"S{i:00}", zp, hi, wx, wy, mass, true, null, null, null, null, wx * wy * 0.75, "D1"));
        }
        var detectedZones = Is875WindStudioEngine.SuggestZones(podiumTowerStories, 0.0);
        Verify(detectedZones.Count == 2 &&
               detectedZones[0] == new WindSetbackZone(1, 5, 0) &&
               detectedZones[1] == new WindSetbackZone(6, 25, 5),
               $"SuggestZones failed on podium+tower setback: got {detectedZones.Count} zone(s)");

        var basePodiumIn = new WindStudioInput
        {
            City = "Delhi", DesignTxSec = 3.2, DesignTySec = 2.8, ServiceTxSec = 2.8, ServiceTySec = 2.4,
            GustMode = GustForceDistributionMode.ZonedBaseGz,
            AutoDetectSetbackZones = true,
            UseTopZoneMassForAcceleration = true,
            ReturnPeriods = [new(50, "ULS"), new(10, "Comfort", true, 0.02, true)],
            Stories = podiumTowerStories
        };
        var zonedRep = Is875WindStudioEngine.Evaluate(basePodiumIn);
        var noZoneRep = Is875WindStudioEngine.Evaluate(basePodiumIn with { AutoDetectSetbackZones = false, UseTopZoneMassForAcceleration = false });
        // ZonedBaseGz applies G(s_podium) > G0 on tower stories -> higher base shear than unzoned G0
        Verify(zonedRep.ReturnPeriodResults[0].X.BaseShearAlongKN > noZoneRep.ReturnPeriodResults[0].X.BaseShearAlongKN &&
               zonedRep.ReturnPeriodResults[0].X.AppliedZones?.Count == 2,
               "ZonedBaseGz must exceed unzoned G0 when podium setback exists");
        // Top-zone m0 (600t/4m = 150 t/m) excludes heavy podium (2400t/4m = 600 t/m -> full avg 240 t/m), raising across-wind accel by 240/150 = 1.6x!
        double ratioM0 = noZoneRep.ReturnPeriodResults[1].X.LinearMassM0KgPerM / zonedRep.ReturnPeriodResults[1].X.LinearMassM0KgPerM;
        double ratioAcc = zonedRep.ReturnPeriodResults[1].X.AccelAcrossMps2 / noZoneRep.ReturnPeriodResults[1].X.AccelAcrossMps2;
        Verify(Math.Abs(ratioM0 - 1.6) < 1e-9 && Math.Abs(ratioAcc - 1.6) < 1e-9,
               $"Top-zone m0 acceleration ratio mismatch: m0 ratio={ratioM0:F4}, acc ratio={ratioAcc:F4}");

        // Equivalent slab depth mode (0.75 * bbox area -> shorter along-wind depth -> different Cf on non-rectangular plan)
        var eqDepthRep = Is875WindStudioEngine.Evaluate(basePodiumIn with { DepthMode = WindDepthMode.EquivalentSlabArea });
        Verify(Math.Abs(eqDepthRep.ReturnPeriodResults[0].X.Stories[0].ParallelDepthD_M - 30.0 * 0.75) < 1e-9 &&
               eqDepthRep.ReturnPeriodResults[0].X.BaseShearAlongKN != zonedRep.ReturnPeriodResults[0].X.BaseShearAlongKN,
               "EquivalentSlabArea depth mode did not adjust parallel depth and Cf");

        // Multi-diaphragm twin-tower storey: 2 separate diaphragms (D_N and D_S) with exact share conservation
        var twinParts = new[]
        {
            new WindDiaphragmPart("D_N", 0, 20, 0, 15, 10, 7.5, 300),
            new WindDiaphragmPart("D_S", 0, 20, 25, 45, 10, 35.0, 400) // Ly=15 and Ly=20 -> sum b_X = 35m
        };
        var twinStories = Enumerable.Range(1, 15)
            .Select(i => new WindStudioStoryInput($"T{i:00}", i * 4.0, 4.0, 20.0, 45.0, 700.0, true, null, null, null, null, 700.0, null, twinParts))
            .ToArray();
        var twinRep = Is875WindStudioEngine.Evaluate(new WindStudioInput { City = "Mumbai", DesignTxSec = 2.0, DesignTySec = 2.0, ReturnPeriods = [new(50, "ULS")], Stories = twinStories });
        var topTwin = twinRep.ReturnPeriodResults[0].X.Stories[0];
        Verify(topTwin.DiaphragmShares is { Count: 2 } &&
               Math.Abs(topTwin.NormalBreadthB_M - 35.0) < 1e-9 &&
               Math.Abs(topTwin.DiaphragmShares.Sum(s => s.AlongShare) - 1.0) < 1e-12 &&
               Math.Abs(topTwin.DiaphragmShares.Sum(s => s.AcrossShare) - 1.0) < 1e-12,
               $"Multi-diaphragm twin-tower shares/breadth check failed: b={topTwin.NormalBreadthB_M}");

        // One storey without a mass, or two storeys with one name: acceleration must be NOT CHECKED, never a pass.
        var noMass = podiumTowerStories.ToArray();
        noMass[12] = noMass[12] with { MassTonnes = 0 };
        var sameName = podiumTowerStories.ToArray();
        sameName[12] = sameName[12] with { Name = sameName[11].Name };
        foreach (var bad in new[] { noMass, sameName })
        {
            var rep = Is875WindStudioEngine.Evaluate(basePodiumIn with { Stories = bad });
            Verify(rep.ReturnPeriodResults.All(r => !r.X.HasMassData && !r.X.AccelPassed && !r.Y.HasMassData && !r.Y.AccelPassed) &&
                   Is875WindStudioEngine.BuildHtmlReport(rep).Contains("NOT CHECKED"), "Incomplete storey mass must report acceleration NOT CHECKED");
        }

        // IS 875 Cl. 10.4 Full 100% (4 quadrants per dir = 8 wind combos) + IS 456 ULS gravity combos (3 per quadrant = 24 gravity combos -> 32 total)
        var cl104Plan = zonedRep.ReturnPeriodResults[0].Plan("DW50", true, WindCombinationRuleMode.Is875Clause10_4Full100, includeIs456GravityCombos: true, ["DEAD"], ["LIVE"]);
        Verify(cl104Plan.Patterns.Length == 8 && cl104Plan.Combinations.Length == 32 &&
               cl104Plan.Combinations.Count(c => c.Name.Contains("_Q")) == 32 &&
               cl104Plan.Combinations.Any(c => c.Name == "DW50_X_Q4" && c.Terms.All(t => Math.Abs(t.ScaleFactor - 1.0) < 1e-12)) &&
               cl104Plan.Combinations.Any(c => c.Name == "ULS_0.9DL_1.5_DW50_X_Q1" && c.Terms.Count == 3),
               $"IS 875 Cl. 10.4 + IS 456 combo plan count mismatch: pats={cl104Plan.Patterns.Length}, combos={cl104Plan.Combinations.Length}");

        Console.WriteLine($"IS 875:2015 Wind Studio checks OK (50yr V_along={r50.X.BaseShearAlongKN:F1} kN, V_across={r50.X.BaseShearAcrossKN:F1} kN, Mc err={relErrMc:P2}, 10yr Accel={r10.X.AccelCombinedMps2:F3} m/s², Zoned/EqDepth/MultiDia/Cl10.4 OK).");
    }
}
