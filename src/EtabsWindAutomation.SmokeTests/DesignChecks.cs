using CSiNET8PluginExample1;

internal static class DesignChecks
{
    internal static void Run()
    {
        var errors = new List<string>();
        void Check(bool ok, string message)
        {
            if (!ok) errors.Add(message);
        }

        var diagonal = new DirectionSweep.Mode(1, 1, 1, -1, 1);
        var demand = DirectionSweep.Calculate([diagonal], 1, false, .05, 2, 3);
        Check(Math.Abs(demand.Peak.Angle - 135) < .001 && Math.Abs(demand.Peak.Reaction - 2) < 1e-10 &&
            demand.Perpendicular.Reaction < 1e-7 && demand.Samples[^1].Angle == 180 &&
            diagonal.Angle == 135 && Math.Abs(diagonal.Reaction(135, 3) - 2) < 1e-10,
            "Signed participation must refine a 135 degree peak between coarse samples.");
        DirectionSweep.Mode[] parallel = [new(1, 1, 1, 0, 1), new(2, 1, 1, 0, 1)];
        Check(Math.Abs(DirectionSweep.Calculate(parallel, 2, false, .05, 1, 3).Peak.Reaction - Math.Sqrt(2)) < 1e-10 &&
            Math.Abs(DirectionSweep.Calculate(parallel, 2, true, .05, 1, 3).Peak.Reaction - 2) < 1e-10,
            "SRSS and CQC for coincident periods.");
        Check(DirectionSweep.Calculate([parallel[0], new(2, 1, 0, 1, 1)], 2, true, .05, 1, 3).Spread < .005 &&
            (diagonal with { Period = .55 }).Ordinate(0) == 1.36 / .55 &&
            (diagonal with { Period = 4 }).Ordinate(2) == .4175,
            "Ambiguous direction and comparison spectrum breakpoints.");

        var material = new System.Data.DataTable();
        material.Columns.Add("Story");
        material.Columns.Add("ObjectType");
        material.Columns.Add("FloorArea").ExtendedProperties["unit"] = "mm²";
        material.Rows.Add("L1", "Floor", "100000000");
        material.Rows.Add("L1", "Floor", "80000000");
        material.Rows.Add("L1", "Wall", "400000000");
        Check(GravityInventory.ReadAreas(material)["L1"] == 100, "Use maximum reported floor area per storey in m².");
        GravityInventory.Floor[] levels = [new("L1", 3, 100, ""), new("Roof", 6, 300, "")];
        GravityInventory.Case[] gravityCases = [new("D", "Dead", "", "D"), new("DL", "Mixed", "", "D", "L")];
        Check(GravityInventory.DefaultCases([gravityCases[1], gravityCases[0], new("L", "Live", "", "L")])
            .SetEquals(["D", "L"]), "Default gravity selection must avoid overlapping patterns.");
        Check(!GravityInventory.CompareBase(995, 1000).StartsWith("Review") &&
            GravityInventory.CompareBase(994, 1000).StartsWith("Review") &&
            !GravityInventory.CompareBase(9, 10).StartsWith("Review"), "Base discrepancy tolerance.");
        var cuts = new Dictionary<(string, string), double>
        {
            [("D", "L1")] = -1400, [("D", "Roof")] = -900, [("DL", "L1")] = 150, [("DL", "Roof")] = 50
        };
        var gravityRows = GravityInventory.Calculate(levels, gravityCases, cuts, 25, false).Rows;
        Check((double)gravityRows[1]["Dead (mm)"] == 200 && (double)gravityRows[1]["Total (mm)"] == 240 &&
            (double)gravityRows[2]["Dead (mm)"] == 140 && gravityRows[2].IsNull("Live (mm)"),
            "Cumulative bottom forces, mixed-case totals and area-weighted averages.");
        levels[0] = levels[0] with { AreaM2 = 0 };
        gravityRows = GravityInventory.Calculate(levels, gravityCases, cuts, 25, false).Rows;
        Check(gravityRows.Count == 3 && (double)gravityRows[1]["Dead (mm)"] == 120 &&
            (double)gravityRows[2]["Dead (kN)"] == 1400 && gravityRows[2].IsNull("Dead (mm)"),
            "Zero-area storeys contribute force but no average.");
        cuts.Remove(("D", "Roof"));
        try
        {
            GravityInventory.Calculate(levels, gravityCases, cuts, 25, true);
            Check(false, "Missing roof cut silently treated as zero.");
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("Roof")) { }

        var invalid = new SlabData { Type = SlabType.TwoWay, Lx = 3000, Ly = 4000, Thickness = 150,
            BoundaryCase = 0, LiveLoad = 3 };
        SlabDesignEngine.DesignSlab(invalid);
        Check(invalid.DesignStatus == "REVIEW", "Missing Table 26 case must not produce a design");

        var failed = new SlabData { Type = SlabType.OneWay, Lx = 10000, Ly = 22000,
            Thickness = 150, LiveLoad = 1000, BoundaryCase = 9 };
        SlabDesignEngine.DesignSlab(failed);
        Check(failed.DesignStatus == "REVISE" && failed.Thickness == 150 &&
            failed.Notes.Contains("flexural capacity exceeded"),
            $"Failed search changed input to {failed.Thickness} mm");
        var model = new ETABSv1.cSapModel();
        failed.Name = "Rejected";
        failed.MaterialName = "M25";
        Check(!new EtabsModelUpdater(model).PushOptimizedThicknessSilent(failed).ok && model.Writes == 0,
            "Rejected trial reached ETABS");

        // Simply supported one-way strip, X ends discontinuous, both Y edges continuous.
        // Live-only elastic movement at 8 kNm/m: 5*M*L^2/(48*E*I) = 0.8 mm.
        var strip = new SlabData { Type = SlabType.OneWay, Thickness = 200, BoundaryCase = 3 };
        var def = Is456DeflectionEngine.CheckThickness(strip, 8, 0, 400, 25, 500, 4000);
        var zero = Is456DeflectionEngine.CheckThickness(strip, 0, 0, 400, 25, 500, 4000);
        Check(Math.Abs(def.CalculatedDeflection - zero.CalculatedDeflection - 0.8) < 1e-8,
            $"Wrong one-way movement: {def.CalculatedDeflection - zero.CalculatedDeflection}");

        var fixture = new ETABSv1.cSapModel { Fixture = true, Units = ETABSv1.eUnits.N_mm_C };
        fixture.Sections["Source_M25"] = ("M25", 150);
        var config = new BuildingConfig { PatternSDL = "SELF_FINISH", PatternLive = "Office",
            SDL = 1.5, RoofLiveLoad = 3, LiveLoad = 5, CladdingLoad_kNm = 12, ParapetLoad_kNm = 8 };
        var assign = new LoadAssigner(fixture);
        assign.AssignAllLoads(config);
        assign.AssignAllLoads(config);
        Check(fixture.Pressures.Count == 2 &&
            Math.Abs(fixture.Pressures[("Roof", "Office")] - .003) < 1e-12 &&
            Math.Abs(fixture.Pressures[("Roof", "SELF_FINISH")] - .0015) < 1e-12,
            "Expected only 3 and 1.5 kPa roof loads in N/mm2");
        Check(fixture.FrameObj.Lines.Count == 4 && fixture.FrameObj.Lines.Values.All(q => Math.Abs(q - 8) < 1e-10),
            "Expected 8 N/mm on four perimeter beams only");

        string drawing = FloorLoadDiagramExporter.BuildDxf(fixture, out int omitted);
        Check(omitted == 1 && drawing.Contains("PLAN | LEVEL 6 m") &&
            drawing.Contains("WALL Wall") && drawing.Contains("No uniform area loads") &&
            drawing.Contains("Roof | Office: 3 kPa (down +) | dir 6 Global") &&
            drawing.Contains("90\n4\n70\n1\n10\n0\n20\n3000\n10\n3000\n20\n3000\n10\n3000\n20\n0\n10\n0\n20\n0\n") &&
            drawing.EndsWith("0\nEOF\n"), "Floor or wall DXF content incorrect");
        var table = new System.Data.DataTable("Modes & periods");
        var plans = FloorLoadDiagramExporter.BuildPrintSheets(fixture, out int skipped);
        Check(skipped == 1 && plans.Contains("<polygon") && plans.Contains("Office: 3 kPa") &&
            plans.Contains("Wall"), "Printable drawing lost area or load");
        var equivalent = ReviewSheets.Calculate(0, [["L1", "100", "500", "200", "25"],
            ["L2", "300", "900", "300", "25"]]);
        Check((string)equivalent.Rows[0][7] == "200" && (string)equivalent.Rows[2][7] == "140" &&
            (string)equivalent.Rows[2][6] == "1.25", "Equivalent floor loads or weighted thickness");
        Check((string)ReviewSheets.Calculate(1, [["X", "-80", "-20", "-50"]]).Rows[0][6] == "-10" &&
            (string)ReviewSheets.Calculate(2, [["L1", "100", "1", "3"]]).Rows[0][5] == "3" &&
            (string)ReviewSheets.Calculate(3, [["X", "-100", "80"]]).Rows[0][3] == "1.25" &&
            (string)ReviewSheets.Calculate(4, [["X", "0", "8"]]).Rows[0][3] == "Undefined" &&
            (string)ReviewSheets.Calculate(5, [["Y", "4", "7", "3000"]]).Rows[0][5] == "-0.001" &&
            (string)ReviewSheets.Calculate(6, [["X", "0", "1"], ["Y", "90", "-2"]]).Rows[1][4] == "Peak" &&
            (string)ReviewSheets.Calculate(7, [["S", "-9", "-1", "-5", "0"]]).Rows[0][7] == "3",
            "Review sheet units or signs");
        var drifts = new System.Data.DataTable("Story Drifts");
        foreach (string field in new[] { "Story", "OutputCase", "StepNumber", "Direction", "Drift" }) drifts.Columns.Add(field);
        drifts.Rows.Add("Roof", "EQ", "1", "X", "0.001");
        drifts.Rows.Add("L1", "EQ", "2", "X", "-0.002");
        drifts.Rows.Add("Roof", "EQ", "2", "Y", "0.0007");
        var peaks = ResultReview.Build("Review • Peak storey drift", drifts);
        Check(peaks.Rows.Count == 2 && (string)peaks.Rows[0]["Story"] == "L1" &&
            (string)peaks.Rows[0]["Step"] == "2" && (string)peaks.Rows[0]["Signed peak"] == "-0.002",
            "Drift peak lost its sign, direction or step");
        table.Columns.Add("Case");
        table.Rows.Add("<unsafe>");
        string html = HtmlReportGenerator.Build(DateTimeOffset.UnixEpoch, "", "", [], [table], "A & B");
        Check(html.Contains("<h1>A &amp; B</h1>") && html.Contains("Modes &amp; periods") &&
            html.Contains("<td>&lt;unsafe&gt;</td>"), "Report dropped or failed to escape table data");

        var reader = new EtabsDataExtractor(fixture);
        var roof = reader.ExtractSlabs().Single();
        Check(roof.Type == SlabType.OneWay && roof.BoundaryCase == 9 && roof.Lx == 3000 &&
            roof.Ly == 7000 && Math.Abs(roof.Fck - 25) < 1e-9 && Math.Abs(roof.UnitWeight - 25) < 1e-9 &&
            Math.Abs(roof.SuperimposedDeadLoad - 1.5) < 1e-9 && Math.Abs(roof.LiveLoad - 3) < 1e-9,
            "Incorrect span, material or typed gravity load");
        SlabDesignEngine.DesignSlab(roof);
        // D = 150, d = 125, Leff = 2925, wu = 12.375. Mu = 13.234 kNm/m.
        Check(roof.DesignStatus == "CANDIDATE" && roof.Thickness == 150 && !roof.CanPush &&
            Math.Abs(roof.Ast_x_bot - 253.8226) < 0.01, $"Unexpected strip design: {roof.Notes}, {roof.Ast_x_bot}");
        reader.UserBarDiaMain = 20;
        var increase = reader.ExtractSlabs().Single();
        SlabDesignEngine.DesignSlab(increase);
        Check(increase.CanPush && increase.Thickness == 160 && Math.Abs(increase.Ast_x_bot - 251.826) < .01,
            $"Expected 160 mm trial: {increase.Notes}");
        var updater = new EtabsModelUpdater(fixture);
        var ignored = reader.ExtractSlabs().Single();
        SlabDesignEngine.DesignSlab(ignored);
        fixture.IgnoreAssignment = true;
        Check(!updater.PushOptimizedThicknessSilent(ignored).ok && !ignored.CanPush,
            "Unconfirmed assignment reported as success or still eligible");
        fixture.IgnoreAssignment = false;
        var applied = updater.PushOptimizedThicknessSilent(increase);
        Check(applied.ok && increase.DesignStatus == "APPLIED" && !increase.CanPush && increase.ModelThickness == 160 &&
            fixture.Sections[fixture.Panels["Roof"]] == ("M25", 160) &&
            fixture.Sections["Source_M25"] == ("M25", 150), $"Unverified slab increase: {applied.message}");
        Check(!updater.PushOptimizedThicknessSilent(increase).ok, "Reapplied completed candidate");
        fixture.Uplift = true;
        Check(reader.ExtractSlabs().Single().ReviewReason != "", "Uplift counted as gravity");
        fixture.MissingLive = true;
        Check(reader.ExtractSlabs().Single().ReviewReason != "", "Missing assignments replaced by defaults");
        fixture.FailWrite = true;
        try { assign.AssignAllLoads(config); errors.Add("Failed write not reported"); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Partial assignment")) { }

        var us = GravityUnits.From(ETABSv1.eUnits.kip_ft_F);
        Check(Math.Abs(us.Line(14.59390294) - 1) < 1e-7 &&
            Math.Abs(us.Area(47.88025898) - 1) < 1e-7, "kip-ft conversion");
        Check(double.IsNaN(us.Downward(5, 3, "Local")), "Local load accepted as gravity");
        Check(ReinforcementDesignEngine.Detail(1000, 100, 8, true).Area == 0, "Undersupplied bars accepted");
        // Fe550 strain limit: xu/d = 0.0035 / 0.0078925. At d=100 the limit is 32.48 kNm/m.
        ReinforcementDesignEngine.CalculateAst(33, 100, 125, 25, 550, out bool over550);
        Check(over550, "Fe550 incorrectly used Fe500 limiting neutral axis");
        var post = Is456DeflectionEngine.CheckThickness(strip, 20, 0, 400, 25, 500, 13000);
        Check(post.Status == "FAIL" && post.CalculatedDeflection < 52 && strip.DeflectionRatio > 1,
            "Post-finish live deflection must govern independently of total movement");
        var square = new SlabData { Lx = 3000, Ly = 3000, Thickness = 150, LiveLoad = 3,
            SupportWidthX1 = 200, SupportWidthX2 = 200, SupportWidthY1 = 200, SupportWidthY2 = 200,
            Type = SlabType.TwoWay, BoundaryCase = 9 };
        SlabDesignEngine.DesignSlab(square);
        Check(square.DesignStatus == "CANDIDATE" && square.Ast_x_bot == 180 && square.Ast_y_bot == 180,
            "Square panel: expected 0.12 percent of 150000 mm2 on both axes");

        fixture.Units = ETABSv1.eUnits.kN_m_C;
        var stories = EtabsWindAutomation.EtabsModelExtractor.ReadStories(fixture,
            new EtabsWindAutomation.WindSettings(), new System.Text.StringBuilder());
        Check(stories.Count == 2 && stories[0].Name == "Roof" && stories[0].HeightAboveGroundM == 6 &&
            stories[0].WidthXM == 3 && stories[0].WidthYM == 7, "Roof missing or plan dimensions incorrect");

        var seismic = new BuildingConfig { Zone = SeismicZone.III, R = 5 };
        Check(Math.Abs(SeismicHelper.GetRS_ScaleFactor(seismic, 1) - .1569064) < 1e-10 &&
            Math.Abs(SeismicHelper.GetRS_ScaleFactor(seismic, .001) - 156.9064) < 1e-9, "RS acceleration units");
        foreach (var (zone, minimum) in new[] { (SeismicZone.II, 70), (SeismicZone.III, 110),
            (SeismicZone.IV, 160), (SeismicZone.V, 240) })
            Check(Math.Abs(10000 * SeismicHelper.MinimumBaseShearRatio(zone) - minimum) < 1e-8, "Table 7");
        Check(SeismicHelper.GetSpectralAcceleration(SiteClass.Type_I_Hard, .05) == 2.5 &&
            SeismicHelper.ResponseOrdinate(SiteClass.Type_I_Hard, .05) == 1.75 &&
            SeismicHelper.ResponseOrdinate(SiteClass.Type_II_Medium, 2) == .68 &&
            SeismicHelper.GetSpectralAcceleration(SiteClass.Type_I_Hard, 6) == .25 &&
            SeismicHelper.GetSpectralAcceleration(SiteClass.Type_II_Medium, 6) == .34 &&
            SeismicHelper.GetSpectralAcceleration(SiteClass.Type_III_Soft, 6) == .42, "Spectrum branches");
        Check(!SeismicHelper.MatchesSpectrum(SiteClass.Type_II_Medium, [0, .1, 4], [1, 2.5, .34]),
            "Sparse spectrum accepted");
        var (t, ordinates) = SeismicHelper.GetIS1893_2016_Spectrum(SiteClass.Type_II_Medium);
        Check(SeismicHelper.MatchesSpectrum(SiteClass.Type_II_Medium, t, ordinates), "Reference spectrum rejected");
        Check(!SeismicHelper.MatchesSpectrum(SiteClass.Type_II_Medium, t, ordinates.Select(v => 9.81 * v).ToArray()),
            "Acceleration-valued spectrum accepted");
        var writer = new LoadCaseCreator(fixture);
        fixture.Units = ETABSv1.eUnits.N_mm_C;
        writer.CreateAllCases(seismic);
        var cases = fixture.LoadCases;
        Check(cases.Loads[seismic.CaseEQX] == "U1" && cases.Loads[seismic.CaseEQY] == "U2",
            "Incorrect seismic directions");
        try { writer.CreateAllCases(seismic); errors.Add("Existing seismic case overwritten"); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("already exists")) { }
        if (errors.Count > 0) throw new Exception(string.Join("; ", errors));
        Console.WriteLine("Slab, gravity, spectrum, case assignment and rejection checks OK");
    }
}
