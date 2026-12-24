using CSiNET8PluginExample1;

internal static class ConfinementShorteningChecks
{
    internal static void Run()
    {
        static void Verify(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException($"Confinement/Shortening check failed • {name}");
        }

        // 1. Large 800x800 column: Ag/Ak - 1 = 0.2346 -> 0.18*0.2346 = 0.0422 < 0.05 floor!
        //    Also verifies automatic cross-tie insertion keeps max link panel h <= 300 mm!
        var bigCol = ConfinementWallEngine.Design(new ConfinementInput
        {
            MemberMark = "C-BIG",
            Kind = ConfinementMemberKind.RectangularColumn,
            WidthBMm = 800, DepthDMm = 800, ClearHeightMm = 3200, StoreyHeightMm = 3600,
            CoverToHoopMm = 40, FckMPa = 40, FyMainMPa = 500, FyHoopMPa = 500,
            BarsAlongB = 4, BarsAlongD = 4, MainBarDiaMm = 25, MinMainBarDiaMm = 25,
            TieArrangement = CrossTieArrangement.CornersAndAlternate,
            PuMaxKN = 8000, PuMinKN = 2000, VuAnalysisX_KN = 120, SumBeamMomentCapX_KNm = 500
        });
        Verify(bigCol.Passed &&
               bigCol.MaxPanelWidthHMm <= 300.0001 &&
               bigCol.ConfiningZoneLengthLoMm == 800 &&
               Math.Abs(bigCol.DesignShearX_KN - (1.4 * 500.0 / 3.6)) < 1e-6 &&
               bigCol.AshProvidedMm2 >= bigCol.AshRequiredMm2 - 1e-6 &&
               Math.Abs(bigCol.AshRequiredMm2 - (0.05 * (40.0 / 500.0) * bigCol.MaxPanelWidthHMm * bigCol.SpacingInLoMm)) < 1e-6,
               $"800x800 IS 13920 Cl. 7.6.1(c) 0.05 floor / auto tie / capacity shear failed: h={bigCol.MaxPanelWidthHMm:F1}, Ash={bigCol.AshProvidedMm2:F1}/{bigCol.AshRequiredMm2:F1}");

        // 2. Circular spiral column (D=600, Dk=520 -> spiral pitch <= 75 mm)
        var spiral = ConfinementWallEngine.Design(new ConfinementInput
        {
            MemberMark = "C-CIRC",
            Kind = ConfinementMemberKind.CircularColumn,
            WidthBMm = 600, DepthDMm = 600, ClearHeightMm = 3200, CoverToHoopMm = 40,
            FckMPa = 35, FyMainMPa = 500, FyHoopMPa = 500, BarsAlongB = 10, MainBarDiaMm = 20, MinMainBarDiaMm = 20,
            CircularSpiral = true, PuMaxKN = 3200
        });
        Verify(spiral.Passed && spiral.SpacingInLoMm <= 75.0 && spiral.AshProvidedMm2 >= spiral.AshRequiredMm2 - 1e-6,
               $"Circular spiral column failed: s={spiral.SpacingInLoMm}");

        // 3. Shear Wall & Special Boundary Element (Cl. 10.4.1 0.20*fck trigger, 0.15*fck continuation, Cl. 10.4.2 auto Lb sizing)
        var wallBe = ConfinementWallEngine.Design(new ConfinementInput
        {
            MemberMark = "SW-1",
            Kind = ConfinementMemberKind.ShearWallWithBoundaryElement,
            WidthBMm = 300, DepthDMm = 5000, StoreyHeightMm = 3600, CoverToHoopMm = 40,
            FckMPa = 35, FyMainMPa = 500, FyHoopMPa = 500, MainBarDiaMm = 20, MinMainBarDiaMm = 20,
            PuMaxKN = 14500, WallMuKNm = 18500, WallWebMomentCapMuvKNm = 4500
        });
        Verify(wallBe.Passed && wallBe.BoundaryElementRequired &&
               Math.Abs(wallBe.WallExtremeStressMPa - (14500e3 / 1.5e6 + 18500e6 / (300.0 * 5000 * 5000 / 6.0))) < 1e-6 &&
               wallBe.BoundaryLengthLbMm >= 300 && wallBe.BoundaryCapacityPbeKN >= wallBe.BoundaryDemandPbeKN,
               $"Wall BE sizing failed: Lb={wallBe.BoundaryLengthLbMm}, Cap={wallBe.BoundaryCapacityPbeKN:F0}/{wallBe.BoundaryDemandPbeKN:F0}");

        // Wall 0.15*fck continuation rule test (sigma = 6.0 MPa on M35: 0.20*35=7.0 NO; 0.15*35=5.25 YES)
        var wallNoBe = ConfinementWallEngine.Design(new ConfinementInput
        {
            Kind = ConfinementMemberKind.ShearWallWithBoundaryElement,
            WidthBMm = 300, DepthDMm = 5000, FckMPa = 35, PuMaxKN = 6000, WallMuKNm = 2500, // sigma = 4.0 + 2.0 = 6.0 MPa
            BoundaryElementRequiredBelow = false
        });
        var wallContBe = ConfinementWallEngine.Design(new ConfinementInput
        {
            Kind = ConfinementMemberKind.ShearWallWithBoundaryElement,
            WidthBMm = 300, DepthDMm = 5000, FckMPa = 35, PuMaxKN = 6000, WallMuKNm = 2500,
            BoundaryElementRequiredBelow = true
        });
        Verify(!wallNoBe.BoundaryElementRequired && wallContBe.BoundaryElementRequired,
               "IS 13920 Cl. 10.4.1 0.15*fck upward continuation check");

        // 4. Time-Dependent Axial Shortening (fib MC2010 & IS 456:2000)
        Verify(Math.Abs(AxialShorteningEngine.EcAtAgeMPa(40, 28, CementStrengthClass.ClassN) - 5000.0 * Math.Sqrt(40.0)) < 1e-9,
               "Ec(28) must equal 5000*sqrt(fck)");
        var isSet = new ShorteningSettings { CreepModel = ConcreteCreepModel.Is456_2000 };
        Verify(Math.Abs(AxialShorteningEngine.CreepCoefficient(1e9, 28, 40, 300, isSet) - 1.6) < 0.01 &&
               Math.Abs(AxialShorteningEngine.ShrinkageStrain(1e9, 40, 300, isSet) - 0.0003) < 1e-6,
               "IS 456:2000 Cl. 6.2 asymptotic creep (1.6) & shrinkage (0.0003)");

        var cols = new List<ShorteningSegmentInput>();
        var walls = new List<ShorteningSegmentInput>();
        for (int i = 1; i <= 20; i++)
        {
            int rem = 21 - i;
            cols.Add(new($"L{i:00}", 3.2, 40, 0.49, 350, 0.02, rem * 420, rem * 120, rem * 150));
            walls.Add(new($"L{i:00}", 3.2, 40, 2.10, 350, 0.01, rem * 520, rem * 150, rem * 180));
        }
        var shFib = AxialShorteningEngine.Evaluate(new ShorteningSettings { CreepModel = ConcreteCreepModel.FibModelCode2010, TargetTimeDays = 3650 }, cols, walls);
        Verify(shFib.MaxColPostShorteningMm > shFib.MaxWallPostShorteningMm &&
               shFib.MaxWallPostShorteningMm > 1.0 &&
               shFib.Rows.All(r => r.ColPostCreepMm >= 0 && r.ColPostShrinkMm >= 0) &&
               shFib.MaxResidualDiffMm < shFib.MaxDifferentialMm &&
               AxialShorteningEngine.ToDataTable(shFib).Rows.Count == 20 &&
               AxialShorteningEngine.BuildHtmlReport(shFib).Contains("FibModelCode2010") &&
               ConfinementWallEngine.BuildHtmlReport(bigCol).Contains("IS 13920:2016"),
               $"Axial shortening fib MC2010 check failed: col={shFib.MaxColPostShorteningMm:F1}, wall={shFib.MaxWallPostShorteningMm:F1}, diff={shFib.MaxDifferentialMm:F1}, res={shFib.MaxResidualDiffMm:F1}");

        // New fail-closed input checks, staged ledger and provenance (manufactured, no native model).
        static bool Reject(Action a){try{a();return false;}catch(ArgumentException){return true;}}
        Verify(Reject(()=>AxialShorteningEngine.Evaluate(new(),cols.Select((x,i)=>i==0?x with{AreaM2=double.NaN}:x).ToArray(),walls)),
            "invalid area must fail rather than substitute");
        Verify(Reject(()=>AxialShorteningEngine.Evaluate(new(),cols,walls.Select((x,i)=>i==0?x with{StoryName="wrong"}:x).ToArray())),
            "unpaired stories rejected");
        Verify(Reject(()=>AxialShorteningEngine.Evaluate(new(),cols.Select((x,i)=>i==1?x with{CumulativeDeadKN=999999}:x).ToArray(),walls)),
            "nonmonotonic compression rejected rather than zero-clipped");
        Verify(Reject(()=>AxialShorteningEngine.Evaluate(new ShorteningSettings{TargetTimeDays=20},cols,walls)),
            "target date before specified stage rejected rather than extended");
        var ca=new ShorteningSegmentInput("L1",3,40,.5,300,.02,100,100,0,0,10,20,20);
        var wa=ca with{AreaM2=1.0};
        var st=new ShorteningSettings{CreepModel=ConcreteCreepModel.Is456_2000,TargetTimeDays=20,InputProvenance="SYNTHETIC MANUFACTURED"};
        var stage=AxialShorteningEngine.Evaluate(st,[ca],[wa]);
        var er=AxialShorteningEngine.EcAtAgeMPa(40,20,CementStrengthClass.ClassN);
        var expected=100000d/(.98*.5e6*er+.02*.5e6*200000)*3000;
        Verify(Math.Abs(stage.Rows[0].ColPostElasticMm-expected)<1e-9&&stage.StageLedger.Count==2&&
            stage.StageLedger[0].SdlIncrementKN==100&&stage.Rows[0].SlabCastDay==10&&stage.ScopeStatus.Contains("PRELIMINARY")&&
            AxialShorteningEngine.ToDataTable(stage).Rows[0]["Input source"].ToString()!.Contains("SYNTHETIC"),
            "explicit stage elastic increment and source ledger");
        Verify(Reject(()=>AxialShorteningEngine.Evaluate(st,[ca with{SdlDay=null}],[wa])),"partial stage days rejected");
        Verify(Reject(()=>ConfinementWallEngine.Design(new ConfinementInput{CandidateHoopDiasMm=[]})),"empty hoop candidates rejected");
        var signed=ConfinementWallEngine.Design(new ConfinementInput{VuAnalysisX_KN=-600});
        Verify(signed.DesignShearX_KN>=600,"negative signed analysis force cannot disappear");

        string hash=new('a',64);
        var basis=new ReviewedDuctileActions.Basis(hash,"IS 13920:2016 + Amendments 1-2","Synthetic explicit basis","Synthetic case roster");
        var stories=new[]{new ReviewedDuctileActions.WallStorey("L1",0,3,5000,300,35,true,true),
            new ReviewedDuctileActions.WallStorey("L2",3,6,5000,300,35,true,true),
            new ReviewedDuctileActions.WallStorey("L3",6,9,5000,300,35,true,true)};
        ReviewedDuctileActions.WallAction W(string story,string c,double m)=>new(story,c,hash,"Concurrent ULS",6000,m,0,true,"Synthetic concurrent");
        var acts=new[]{W("L1","P",4000),W("L1","N",-1000),W("L2","P",2500),W("L2","N",-1000),W("L3","P",1000),W("L3","N",-1000)};
        var br=ReviewedDuctileActions.WallBoundaryTriggers(basis,stories,["P","N"],acts);
        Verify(br.Status=="BOUNDARY_TRIGGER_SCREEN_ONLY"&&br.Edges.Single(x=>x.Story=="L1"&&x.End=="Left").RequiredScreen&&
            !br.Edges.Single(x=>x.Story=="L1"&&x.End=="Right").RequiredScreen&&br.Edges.Single(x=>x.Story=="L2"&&x.End=="Left").RequiredScreen&&
            !br.Edges.Single(x=>x.Story=="L3"&&x.End=="Left").RequiredScreen,"signed wall edges and independent continuation/stop");
        Verify(ReviewedDuctileActions.WallBoundaryTriggers(basis,stories,["P","N"],acts.Skip(1).ToArray()).Status=="NOT_CHECKED","missing concurrent wall case held");
        var cd=new ReviewedDuctileActions.ColumnDirection(basis,"C1","X",4,100,240,150,500,["P","N"],
            [new("P",hash,"Concurrent ULS",100,"Synthetic"),new("N",hash,"Concurrent ULS",-250,"Synthetic")],true,"Synthetic opposed beam capacities");
        var cr=ReviewedDuctileActions.ColumnShearDemand(cd);
        Verify(cr.Status=="CAPACITY_DESIGN_SHEAR_DEMAND_ONLY"&&Math.Abs(cr.RightSwayKN!.Value-210)<1e-9&&
            Math.Abs(cr.LeftSwayKN!.Value-136.5)<1e-9&&cr.GoverningKN==250,"explicit both-sway beam capacity and signed analysis envelope");
        Verify(ReviewedDuctileActions.ColumnShearDemand(cd with{BeamAHoggingKNm=0}).Status=="NOT_CHECKED","missing hogging capacity held");

        Console.WriteLine($"IS 13920 confinement, wall BE & fib MC2010 shortening checks OK (800col T{bigCol.HoopDiaMm}@{bigCol.SpacingInLoMm:F0}, WallBE Lb={wallBe.BoundaryLengthLbMm:F0}mm, ColShort={shFib.MaxColPostShorteningMm:F1}mm, ResDiff={shFib.MaxResidualDiffMm:F1}mm).");
    }
}
