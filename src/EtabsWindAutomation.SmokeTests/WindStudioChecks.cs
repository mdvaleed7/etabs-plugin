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
               Math.Abs(Is875CodeTables.ForceCoefficientFig4(10.0, 1.0) - 1.79) < 1e-12 &&
               Math.Abs(Is875CodeTables.HourlyMeanK2i(5.0, 4, true) - Is875CodeTables.HourlyMeanK2i(30.0, 4, true)) < 1e-12,
               "IS 875 Tables 2/3/4, Annex C k3, Fig. 4 Cf & Table 33 Cat-4 clamp");

        // 3. Figs. 10 & 11 Cfs log-log interpolation at exact tabulated grid points
        Verify(Math.Abs(Is875CodeTables.CrossWindSpectrumCfs(9.0, 0.12, 6.0, 1.0) - 0.0992) < 1e-9 &&
               Math.Abs(Is875CodeTables.CrossWindSpectrumCfs(9.0, 0.20, 6.0, 2.0) - 0.01458) < 1e-9,
               "IS 875 Figs. 10 & 11 Cfs exact grid points");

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

        Console.WriteLine($"IS 875:2015 Wind Studio checks OK (50yr V_along={r50.X.BaseShearAlongKN:F1} kN, V_across={r50.X.BaseShearAcrossKN:F1} kN, Mc err={relErrMc:P2}, 10yr Accel={r10.X.AccelCombinedMps2:F3} m/s²).");
    }
}
