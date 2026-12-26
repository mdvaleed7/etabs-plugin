using CSiNET8PluginExample1;

internal static class DesignChecks
{
    internal static void Run()
    {
        SeismicReviewChecks.Run();
        SetupReviewChecks.Run();
        TallBuildingChecks.Run();
        TallBoundStudyChecks.Run();
        TallAuditMathChecks.Run();
        Issued2025ReviewChecks.Run();
        WindStudioChecks.Run();
        DiaphragmEvidenceChecks.Run();
        ConfinementShorteningChecks.Run();
        DetailChecks.Run();
        var errors = new List<string>();
        void Check(bool ok, string message)
        {
            if (!ok) errors.Add(message);
        }

        var pier = new System.Data.DataTable();
        foreach (string key in new[] { "Story", "Pier", "OutputCase", "CaseType", "Location", "P", "M3", "StepType" })
            pier.Columns.Add(key);
        pier.Columns["P"]!.ExtendedProperties["unit"] = "kN";
        pier.Columns["M3"]!.ExtendedProperties["unit"] = "kN-m";
        var actionRow = pier.Rows.Add("L1", "P1", "EQX", "LinStatic", "Bottom", "-1200", "-30", "");
        var forcePair = LoadStudies.PierAction(actionRow, ETABSv1.eUnits.kN_m_C);
        Check(forcePair.Compression == 1200 && forcePair.Moment == -30, "Signed pier pair");
        actionRow["P"] = "100";
        Check(LoadStudies.PierAction(actionRow, ETABSv1.eUnits.kN_m_C).Compression == -100, "Pier tension");
        foreach (var (kind, step, unit) in new[] { ("LinStatic", "Max", "kN-m"), ("LinRespSpec", "", "kN-m"), ("LinStatic", "", "N-mm") })
        {
            actionRow["StepType"] = step;
            actionRow["CaseType"] = kind;
            pier.Columns["M3"]!.ExtendedProperties["unit"] = unit;
            try
            {
                LoadStudies.PierAction(actionRow, ETABSv1.eUnits.kN_m_C);
                Check(false, "Ambiguous pier actions accepted");
            }
            catch (InvalidDataException) { }
        }

        SecondaryBeamChecks.Run();
        var staticWind = LoadStudies.StaticWind([new("Roof", 4, 4, 20, 10, 50)], .8, .8, 1, 1, 1);
        Check(Math.Abs((double)staticWind.Rows[0]["Fx kN"] - 21) < 1e-9 &&
            Math.Abs((double)staticWind.Rows[0]["Fy kN"] - 42) < 1e-9, "Static wind areas and pressure floor");
        LoadStudies.WindReceivers(staticWind, new() { ["Roof"] = "J1, J2" }, "W");
        Check(Math.Abs((double)staticWind.Rows[0]["WX kN per joint"] - 10.5) < 1e-9 &&
            Math.Abs((double)staticWind.Rows[0]["WY kN per joint"] - 21) < 1e-9, "Wind joint shares");
        foreach (string ids in new[] { "J1,j1", "", "J1," })
        {
            try
            {
                var wind = LoadStudies.StaticWind([new("Roof", 4, 4, 20, 10, 50)], 1, 1, 1, 1, 1);
                LoadStudies.WindReceivers(wind, new() { ["Roof"] = ids }, "W");
                Check(false, "Invalid receiving joints accepted");
            }
            catch (ArgumentException) { }
        }
        var matrix = LoadStudies.Generate(new() { ["D"] = "Dead", ["L"] = "Live", ["X"] = "Static X",
            ["Y"] = "Static Y", ["RS"] = "Spectrum X" }, true, true, true, .8, "T", 2001, 1001, 3001, [2,1,1]);
        Check(matrix.Any(r => r.Family == "ULS" && r.Terms.GetValueOrDefault("X") == -1.2 &&
            r.Terms.GetValueOrDefault("Y") == .36) &&
            matrix.Any(r => r.Family == "Scaled" && r.Terms.GetValueOrDefault("X") == 2.4) &&
            matrix.Where(r => r.Terms.ContainsKey("RS")).All(r => r.Terms["RS"] > 0 && !r.Terms.ContainsKey("X")),
            "Directional factors, static signs, scaled copies and positive spectrum cases");
        var caseRoles = new Dictionary<string, string> { ["D"] = "Dead", ["X"] = "Static X",
            ["RS"] = "Spectrum X", ["L"] = "Live", ["Ignore"] = "Ignore" };
        var edit = LoadStudies.FactorMatrix([new("Base", "ULS", new() { ["D"] = 1 })], caseRoles, true).Copy();
        edit.Rows.Add(true, "Manual", "Scaled", true, "1", "-0.35", "-0.65", "0");
        edit.Rows.Add(false, "Omitted", "Scaled", true, "1");
        edit.Rows.Add(true, "Other", "ULS", false, "1.2");
        var edited = LoadStudies.ReadCombinations(edit, "T", true);
        Check(edited.Count == 5 && edited[1].Terms.Count == 3 && edited[1].Terms["X"] == -.35 &&
            edited[1].Terms["RS"] == -.65 && edited[1].Terms["D"] == 1 &&
            edited.Single(r => r.Name == "TENV_ULS").Terms.Keys.SequenceEqual(["Base", "Manual"]) &&
            edited.Single(r => r.Name == "TENV_Scaled").Terms.Keys.SequenceEqual(["Manual"]),
            "Edited signs, omissions, zero factors and scaled envelope membership");
        LoadStudies.PositiveSpectra(edit, caseRoles);
        var normalized = LoadStudies.ReadCombinations(edit, "T", false);
        Check(normalized[1].Terms["RS"] == .65 && normalized[1].Terms["X"] == -.35 &&
            normalized.Single(r => r.Name == "TENV_ULS").Terms.Count == 1, "Explicit spectrum sign change");
        foreach (string bad in new[] { "NaN", "Infinity", "1e500", "=1+1", " " })
        {
            edit.Rows[0]["Factor • D"] = bad;
            try { LoadStudies.ReadCombinations(edit, "T", false); Check(false, "Invalid or empty combination accepted."); }
            catch (ArgumentException) { }
        }
        var calendar = LoadStudies.ConstructionSequence([new("First",0,3,31), new("Roof",7,10,38)], 38, 403);
        Check(calendar.Rows.Count == 7 && (int)calendar.Rows[3]["Days to next"] == 21 &&
            (string)calendar.Rows[5]["Work and milestones"] == "Roof • finishes | Occupancy",
            "Construction stages must merge simultaneous events.");
        var stages = LoadStudies.StageReview([new("A","E",1,-2), new("A","E",2,-5),
            new("B","E",1,-1), new("B","E",2,-3), new("A","T",1,-2), new("A","T",2,-8),
            new("B","T",1,-1), new("B","T",2,-5)], "E","T","A","B",1);
        Check((double)stages.Rows[1]["Timed A"] == 6 && (double)stages.Rows[1]["Timed A − B"] == 2 &&
            (double)stages.Rows[1]["Residual A"] == 3, "Matched casting baseline and differential movement");
        var plan = LoadStudies.PlanPours(["1", "2", "3"], 7, 0, 28, 2);
        Check(plan[0] == new LoadStudies.Pour("1", 0, 0, 35) && plan[1].Finish == 35 && plan[2].Finish == 42,
            "Whole-storey pours with finishes applied by batch, including a short final batch.");
        var extra = LoadStudies.ConstructionSequence(plan, 42, 407, 70, 70);
        Check(extra.Rows.Count == 7 && (int)extra.Rows[5]["Day"] == 70, "Merge repeated post-occupancy reviews.");
        using var csv = new StringReader("Storey,Verticals day,Slab day,Finishes day\nRoof,7,10,38\n\"F,1\",0,3,31");
        var pours = LoadStudies.ReadPours(csv, ["F,1", "Roof"]);
        Check(pours[0].Story == "F,1" && pours[1].Finish == 38, "Quoted CSV storey names and model ordering.");
        var samples = new List<LoadStudies.Movement>();
        foreach (var (id, amount) in new[] { ("a", 5), ("b", 7), ("c", 4), ("d", 9), ("e", 4) })
        foreach (var name in new[] { "E", "T" })
        {
            samples.Add(new(id, name, 1, -2));
            samples.Add(new(id, name, 2, -2 - (name == "T" ? amount : 3)));
        }
        LoadStudies.StackPair[] stackPairs = [new("1", ["a","b"], ["c"], 1), new("2", ["d"], ["e"], 1)];
        var offsets = LoadStudies.StageProfiles(samples, "E", "T", stackPairs, 2, 2, 5);
        Check((double)offsets.Rows[0]["Timed A"] == 6 && (double)offsets.Rows[0]["Up A mm"] == 10 &&
            (double)offsets.Rows[0]["Remaining A mm"] == -4 && (double)offsets.Rows[1]["Remaining A mm"] == -1 &&
            (double)offsets.Rows[1]["Remaining A − B mm"] == 0, "Mean of 6 and 9 mm rounds up to 10 at 5 mm increments.");
        try
        {
            LoadStudies.StageProfiles(samples.Skip(1), "E", "T", stackPairs);
            errors.Add("Partial stack result accepted");
        }
        catch (InvalidDataException) { }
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
        GravityInventory.Case[] gravityCases = [new("D", "Dead", "", "D"), new("DL", "Mixed", "", "D2", "L2")];
        Check(GravityInventory.DefaultCases([new("DL","Mixed","","D","L"), gravityCases[0], new("L", "Live", "", "L")])
            .SetEquals(["D", "L"]), "Default gravity selection must avoid overlapping patterns.");
        Check(!GravityInventory.CompareBase(995, 1000).StartsWith("Review") &&
            GravityInventory.CompareBase(994, 1000).StartsWith("Review") &&
            !GravityInventory.CompareBase(9, 10).StartsWith("Review"), "Base discrepancy tolerance.");
        var cuts = new Dictionary<(string, string), double>
        {
            [("D", "L1")] = -1400, [("D", "Roof")] = -900, [("DL", "L1")] = -150, [("DL", "Roof")] = -50
        };
        var gravityRows = GravityInventory.Calculate(levels, gravityCases, cuts, 25, false).Rows;
        using (var xlsx = new MemoryStream())
        {
            var inputs = new System.Data.DataTable("Inputs");
            inputs.Columns.Add("Pattern");
            inputs.Rows.Add("=Untrusted & text");
            ScheduleExport.WriteExcel(xlsx, gravityRows[0].Table, inputs);
            xlsx.Position = 0;
            using var zip = new System.IO.Compression.ZipArchive(xlsx);
            System.Xml.Linq.XDocument Part(string name)
            {
                using var stream = zip.GetEntry(name)!.Open();
                return System.Xml.Linq.XDocument.Load(stream);
            }
            System.Xml.Linq.XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var sheets = Part("xl/workbook.xml").Descendants(ns + "sheet");
            var input = Part("xl/worksheets/sheet2.xml");
            Check(sheets.Select(s => (string?)s.Attribute("name")).SequenceEqual(["Storeys", "Inputs"]) &&
                Part("xl/worksheets/sheet1.xml").Descendants(ns + "v").Any(v => v.Value == "140") &&
                !input.Descendants(ns + "f").Any() && input.Descendants(ns + "t").Any(v => v.Value == "=Untrusted & text"),
                "Numeric storey output, worksheet names and literal formula-like Excel text");
        }
        Check((double)gravityRows[1]["Dead (mm)"] == 200 && (double)gravityRows[1]["Total (mm)"] == 240 &&
            (double)gravityRows[2]["Dead (mm)"] == 140 && gravityRows[2].IsNull("Live (mm)"),
            "Cumulative bottom forces, mixed-case totals and area-weighted averages.");
        // Signed diagnostic, area-weighted arithmetic and strict native pattern/self-weight evidence.
        GravityInventory.Case[] reviewedCases=[
            new GravityInventory.Case("D","Dead","D","D"){ReviewedTerms=[new("D","Dead",1,1)]},
            new GravityInventory.Case("L","Live","L","L"){ReviewedTerms=[new("L","Live",1,0)]}];
        GravityInventory.ValidateReviewedSelection(reviewedCases);
        var signedCuts=new Dictionary<(string Case,string Story),double>{[("D","L1")]=-100,[("D","Roof")]=50};
        var signedTable=GravityInventory.Calculate(levels,[reviewedCases[0]],signedCuts,25,true);
        Check((double)signedTable.Rows[0]["Total (kN)"]==-50&&(double)signedTable.Rows[1]["Total (kN)"]==150&&
            (double)signedTable.ExtendedProperties["loadKN"]! == 100&&signedTable.Rows[0]["Status"].ToString()!.Contains("REVIEW"),
            "Signed reversal/negative increment preserved, not abs(P).");
        GravityInventory.RequireSignedBaseBalance(levels,[reviewedCases[0]],signedCuts,new Dictionary<string,double>{{"D",100}});
        static bool ReviewReject(Action a){try{a();return false;}catch(ArgumentException){return true;}catch(InvalidDataException){return true;}}
        Check(ReviewReject(()=>GravityInventory.RequireSignedBaseBalance(levels,[reviewedCases[0]],signedCuts,new Dictionary<string,double>{{"D",-100}})),
            "Contradictory base reaction sign not accepted.");
        Check(ReviewReject(()=>GravityInventory.ValidateReviewedSelection([reviewedCases[0],reviewedCases[1] with{ReviewedTerms=[new("L","Live",1,1)]}])),
            "Duplicate self-weight rejected.");
        Check(ReviewReject(()=>GravityInventory.ValidateReviewedSelection([reviewedCases[0],reviewedCases[1] with{ReviewedTerms=[new("L","Live",1.2,0)]}])),
            "Factored gravity not treated as an unscaled load.");
        Check(ReviewReject(()=>GravityInventory.Calculate(levels,[new("D","Dead","","D"),new("DL","Mixed","","D","L")],cuts,25,false)),
            "Overlapping patterns rejected rather than warned.");
        LoadStudies.ValidateDraftGravityRoles(new(){["D"]="Dead",["L"]="Live"},reviewedCases);
        Check(ReviewReject(()=>LoadStudies.ValidateDraftGravityRoles(new(){["D"]="Live",["L"]="Dead"},reviewedCases)),"Mismatch of manual role and native case held.");
        Check(ReviewReject(()=>LoadStudies.Generate(new(){["D"]="Dead",["X"]="Unknown"},true,true,true,1,"T",1,100,200,null)),"Unknown draft role held.");
        levels[0] = levels[0] with { AreaM2 = 0 };
        gravityRows = GravityInventory.Calculate(levels, gravityCases, cuts, 25, false).Rows;
        Check(gravityRows.Count == 3 && (double)gravityRows[1]["Dead (mm)"] == 120 &&
            (double)gravityRows[2]["Dead (kN)"] == 1400 && gravityRows[2].IsNull("Dead (mm)"),
            "Zero-area storeys contribute force but no average.");
        cuts.Remove(("D", "Roof"));
        Console.WriteLine("Seismic setup and review, beam and cage drafting, wind, combinations, staging and workbook checks ran.");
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
        var cad=CadDrawing.Parse("0\nSECTION\n2\nENTITIES\n0\nLINE\n8\nGrid\n10\n0\n20\n0\n11\n1\n21\n1\n0\nTEXT\n8\nNotes\n1\nignored\n0\nENDSEC\n0\nEOF".Split('\n'));
        Check(cad.Paths.Length==1&&cad.Omitted.Length==1,"DXF entity and omission evidence");
        var aligned=CadPreviewUnderlay.Align(6000,"QA.dxf","m",cad.Paths,(0,0),(1,0),(1000,2000),(1000,3000));
        var end=aligned.Paths[0].Points[1];
        Check(Math.Abs(end.X)<1e-9&&Math.Abs(end.Y-3000)<1e-9,"DXF units and rotation");
        try { CadPreviewUnderlay.Align(6000,"QA.dxf","m",cad.Paths,(0,0),(1,0),(0,0),(1,0)); Check(false,"DXF unit mismatch accepted"); }
        catch(InvalidDataException) { }
        var previewDxf=FloorLoadDiagramExporter.BuildDxf(fixture,out _,cad:new[]{aligned});
        var previewHtml=FloorLoadDiagramExporter.BuildPrintSheets(fixture,out _,cad:new[]{aligned});
        Check(previewDxf.Contains(CadPreviewUnderlay.LayerName("Grid"))&&previewHtml.Contains("CAD underlay")&&previewHtml.Contains("<polyline"),"DXF and HTML CAD overlay");
        Check(omitted == 0 && drawing.Contains("PLAN | LEVEL 6 m") &&
            drawing.Contains("8\nOPENING\n") && drawing.Contains("Void | Opening") &&
            drawing.Contains("WALL Wall") && drawing.Contains("No uniform area loads") &&
            drawing.Contains("Roof | Office: 3 kPa (down +) | dir 6 Global") &&
            drawing.Contains("90\n4\n70\n1\n10\n0\n20\n3000\n10\n3000\n20\n3000\n10\n3000\n20\n0\n10\n0\n20\n0\n") &&
            drawing.EndsWith("0\nEOF\n"), "Floor or wall DXF content incorrect");
        var table = new System.Data.DataTable("Modes & periods");
        var plans = FloorLoadDiagramExporter.BuildPrintSheets(fixture, out int skipped);
        Check(plans.Contains("Wall &amp; finish") && plans.Contains("4 to 8 kN/m") &&
            drawing.Contains("I fractions 0.1 to 0.85") && drawing.Contains("LINELOAD"),
            "Variable frame load, partial I-end extent and pattern escaping");
        Check(skipped == 0 && plans.Contains("<polygon class='opening'") && plans.Contains("Office: 3 kPa") &&
            plans.Contains("Wall"), "Printable drawing lost area or load");
        Check(drawing.Contains("PLAN | LEVEL 3 m") && drawing.Contains("8\nPOINTLOAD\n100\nAcDbCircle\n10\n750\n") &&
            drawing.Contains("Frame EF | Office | -2.5 kN | dir 6 Global | I fraction 0.25") &&
            drawing.Contains("Frame EF") && drawing.Contains("Crane <1> | -1 to 2 kN·m/m | dir 3 Local") &&
            plans.Contains("3 kN&#183;m | dir 3 Local | I fraction 0.75") && plans.Contains("<circle") &&
            plans.Contains("Crane &lt;1&gt; | step 4 Local | F1/2/3 (1, 0, -2.5) kN | M1/2/3 (0, 3, 0) kN&#183;m"),
            "Bare frame level or concentrated assignments lost coordinates, sign, system, units or step");
        CadUnderlay.Registration Register(IReadOnlyDictionary<double,IReadOnlyCollection<CadUnderlay.Point>> modelPlans)
        {
            var dxf = "0\nSECTION\n2\nENTITIES\n0\nLWPOLYLINE\n8\nCAD\n90\n3\n70\n1\n10\n0\n20\n0\n10\n3000\n20\n0\n10\n0\n20\n7000\n0\nENDSEC\n0\nEOF\n";
            var cad = CadUnderlay.Read(System.Text.Encoding.ASCII.GetBytes(dxf),"review.dxf",new HashSet<string>{"CAD"});
            CadUnderlay.Point a=new(0,0), b=new(3000,0), c=new(0,7000);
            return CadUnderlay.Align(cad,6000,1,1,new(a,a),new(b,b),new(c,c),modelPlans[6000]);
        }
        var cadDxf=FloorLoadDiagramExporter.BuildDxf(fixture,out _,review:Register);
        var cadHtml=FloorLoadDiagramExporter.BuildPrintSheets(fixture,out _,review:Register);
        Check(cadDxf.Split("8\nCAD_UNDERLAY_REVIEW\n").Length-1==3 && cadHtml.Split("class='cad-underlay'").Length-1==3 &&
            cadDxf.Contains("level 6000 mm")&&cadHtml.Contains("level 6000 mm")&&cadHtml.Contains("Office: 3 kPa"),
            "Reviewed CAD only on exact floor, same geometry in both outputs and native loads preserved");
        fixture.FrameObj.PointFraction = 1.01;
        bool rejected = false;
        try { FloorLoadDiagramExporter.BuildDxf(fixture, out _); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("point load on frame EF")) { rejected = true; }
        Check(rejected, "Outside-frame point load was drawn");
        fixture.FrameObj.PointFraction = .25;
        var onlyOffice = new HashSet<string> { "Office" };
        var filtered = FloorLoadDiagramExporter.BuildPrintSheets(fixture, out _, onlyOffice);
        var selectedDxf = FloorLoadDiagramExporter.BuildDxf(fixture, out _, onlyOffice);
        Check(filtered.Contains("Selected patterns · Office") && filtered.Contains("-2.5 kN") &&
            filtered.Contains("No selected uniform area loads") &&
            selectedDxf.Contains("Selected pattern | Office") && selectedDxf.Contains("Office: 3 kPa") &&
            !new[] { "Crane", "SELF_FINISH", "4 to 8 kN/m" }.Any(s => filtered.Contains(s) || selectedDxf.Contains(s)),
            "Load pattern filter did not cover all assignment types");
        fixture.LoadSetAssignments.Add(("Roof","Roof <set>"));
        fixture.LoadSetDefinitions.Add(("Roof <set>","Office","0.125"));
        fixture.LoadSetDefinitions.Add(("Roof <set>","Uplift & special","-0.25"));
        string setDxf=FloorLoadDiagramExporter.BuildDxf(fixture,out _);
        string setHtml=FloorLoadDiagramExporter.BuildPrintSheets(fixture,out _);
        Check(setDxf.Contains("Roof | Office: 3 kPa")&&setDxf.Contains("Roof | Load set Roof <set> | Office: 0.125 N/mm2")&&
            setDxf.Contains("Uplift & special: -0.25 N/mm2")&&setHtml.Contains("Roof &lt;set&gt;")&&
            setHtml.Contains("Uplift &amp; special: -0.25 N/mm2")&&setHtml.Contains("direction NOT CHECKED"),
            "Separate direct and named-set rows, signed native values, escaping and limits");
        string setFiltered=FloorLoadDiagramExporter.BuildPrintSheets(fixture,out _,onlyOffice);
        Check(setFiltered.Contains("Roof &lt;set&gt; | Office: 0.125 N/mm2")&&!setFiltered.Contains("Uplift"),"Named-set pattern filtering");
        fixture.LoadSetAssignments.Add(("Wall","Missing"));
        setDxf=FloorLoadDiagramExporter.BuildDxf(fixture,out _);
        Check(setDxf.Contains("Load set Missing | NOT CHECKED (definition not returned)"),"Unreturned set definition stays unresolved");
        fixture.LoadSetDefinitions.Add(("Roof <set>","Office","1"));
        setHtml=FloorLoadDiagramExporter.BuildPrintSheets(fixture,out _);
        Check(setHtml.Contains("duplicate definition patterns")&&!setHtml.Contains("Office: 0.125 N/mm2"),"Ambiguous duplicate set rows not summed");
        fixture.LoadSetDefinitions.RemoveAt(fixture.LoadSetDefinitions.Count-1);
        fixture.LoadSetUnit="";
        setDxf=FloorLoadDiagramExporter.BuildDxf(fixture,out _);
        Check(setDxf.Contains("invalid pattern, value or native unit")&&!setDxf.Contains("Office: 0.125"),"Missing native units cannot become a numeric load");
        fixture.LoadSetUnit="N/mm2";
        fixture.LoadSetAssignments.Add(("OtherArea","Roof <set>"));
        setDxf=FloorLoadDiagramExporter.BuildDxf(fixture,out _);
        Check(setDxf.Contains("Named load sets NOT CHECKED")&&setDxf.Contains("Office: 3 kPa")&&!setDxf.Contains("Office: 0.125"),"Unknown area roster held; known direct rows preserved");
        fixture.LoadSetAssignments.RemoveAt(fixture.LoadSetAssignments.Count-1);
        fixture.LoadSetTablesFail=true;
        setHtml=FloorLoadDiagramExporter.BuildPrintSheets(fixture,out _);
        Check(setHtml.Contains("Named load sets NOT CHECKED")&&setHtml.Contains("Office: 3 kPa"),"Failed native table adapter explicitly held");
        fixture.LoadSetTablesFail=false;
        fixture.LoadSetAssignments.Clear();
        fixture.LoadSetDefinitions.Clear();
        Console.WriteLine("PASS named-set loading diagrams: signed table rows, source separation, filter, missing set, duplicates, units, unknown area and table failure");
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
        var saved = ReportSection.Capture(table, DateTimeOffset.UnixEpoch, "X < Y");
        table.Rows[0][0] = "revised";
        for (int i = 1; i <= 7; i++) table.Columns.Add($"Period {i}");
        var later = ReportSection.Capture(table, DateTimeOffset.UnixEpoch.AddMinutes(2), "L2");
        string report = HtmlReportGenerator.Build(DateTimeOffset.UnixEpoch, null, null, null, [], "Draft",
            new ReportHeader("School & hall", "A<1", "P02", "Author"), [later, saved]);
        Check(report.Contains("School &amp; hall") && report.Contains("A&lt;1") && report.Contains("X &lt; Y") &&
            report.Contains("href=\"#item2\"") && report.Contains("id=\"item2\"") && !report.Contains("id=\"item3\"") &&
            report.Contains("Part 2 of 2") && report.Contains("Period 7") && report.Contains("Snapshot 1970-01-01 00:02:00") &&
            report.IndexOf("revised", StringComparison.Ordinal) >= 0 &&
            report.IndexOf("&lt;unsafe&gt;", StringComparison.Ordinal) > report.IndexOf("revised", StringComparison.Ordinal) &&
            !report.Contains("Slab screening") && !report.Contains("Read at export") && !report.Contains("Wind automation log"),
            "Project report lost frozen values, ordering, header escaping, continuation or optional section controls");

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
        // Independent equilibrium fixture, identical across both plugins.
        // 1 m wide simply-supported strip with kPa numerically equal to kN/m and N-mm solver.
        double factoredLineLoad = 1.5 * (0.150 * 25 + 1.5 + 3);
        double spanM = Math.Min(3.0, 3.0 - 0.20 + 0.125);
        double momentNmm = factoredLineLoad * Math.Pow(spanM, 2) / 8 * 1e6;
        double forcePerSteelArea = 0.87 * 500;
        double a = 0.42 * Math.Pow(forcePerSteelArea, 2) / (0.36 * 25 * 1000);
        double b = forcePerSteelArea * 125;
        double referenceSteel = 2 * momentNmm / (b + Math.Sqrt(b * b - 4 * a * momentNmm));
        // Full-precision stress-block equilibrium vs implementation's Annex G constants.
        Check(Math.Abs(momentNmm / 1e6 - 13.234482421875) < 1e-9 &&
            Math.Abs(roof.Ast_x_bot - referenceSteel) < 0.05,
            $"Shared independent strip equilibrium mismatch: expected close to {referenceSteel:F6} mm²/m");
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

        // Regression: square CONTINUOUS panel (Case 1, support < L/12) must not abort with Ly_eff < Lx_eff
        var sqCont = new SlabData { Lx = 4000, Ly = 4000, Thickness = 150, LiveLoad = 3, SuperimposedDeadLoad = 1.5,
            SupportWidthX1 = 230, SupportWidthX2 = 230, SupportWidthY1 = 230, SupportWidthY2 = 230,
            IsContinuousX1 = true, IsContinuousX2 = true, IsContinuousY1 = true, IsContinuousY2 = true,
            Type = SlabType.TwoWay, BoundaryCase = 1 };
        SlabDesignEngine.DesignSlab(sqCont);
        Check(sqCont.DesignStatus == "CANDIDATE", $"Square continuous panel falsely aborted: {sqCont.Notes}");

        // Regression: IS 456 Deflection alpha = 3/48 (1/16) for Case 1 & Case 5 (both X ends continuous), 4/48 for Case 3
        // Uncracked M = 8 kNm, L = 4000, D = 200, E = 25000, I = 666,666,667 -> 3/48 gives 0.480 mm (was 0.160 mm!)
        var contCase1 = new SlabData { Type = SlabType.TwoWay, Thickness = 200, BoundaryCase = 1 };
        var contCase5 = new SlabData { Type = SlabType.TwoWay, Thickness = 200, BoundaryCase = 5 };
        var contCase3 = new SlabData { Type = SlabType.TwoWay, Thickness = 200, BoundaryCase = 3 };
        double d1 = Is456DeflectionEngine.CheckThickness(contCase1, 8, 0, 400, 25, 500, 4000).CalculatedDeflection
                  - Is456DeflectionEngine.CheckThickness(contCase1, 0, 0, 400, 25, 500, 4000).CalculatedDeflection;
        double d5 = Is456DeflectionEngine.CheckThickness(contCase5, 8, 0, 400, 25, 500, 4000).CalculatedDeflection
                  - Is456DeflectionEngine.CheckThickness(contCase5, 0, 0, 400, 25, 500, 4000).CalculatedDeflection;
        double d3 = Is456DeflectionEngine.CheckThickness(contCase3, 8, 0, 400, 25, 500, 4000).CalculatedDeflection
                  - Is456DeflectionEngine.CheckThickness(contCase3, 0, 0, 400, 25, 500, 4000).CalculatedDeflection;
        Check(Math.Abs(d1 - 0.48) < 1e-8 && Math.Abs(d5 - 0.48) < 1e-8 && Math.Abs(d3 - 0.64) < 1e-8,
            $"Continuous slab alpha regression: d1={d1:F4}, d5={d5:F4}, d3={d3:F4}");

        // Regression: IS 456 Cl. 22.2(b) 600 mm support width cap (8000 c/c, 650 support -> clear span = 7350)
        double leffCap = EffectiveSpanCalculator.CalculateEffectiveSpan(8000, 650, 650, true, true, 175, SlabType.OneWay);
        Check(Math.Abs(leffCap - 7350) < 1e-9, $"IS 456 Cl. 22.2(b) 600mm cap failed: got {leffCap}");

        // Regression: IS 456 Table 26 Case 5 at ly/lx = 1.4 is 0.044
        Check(Math.Abs(Is456Table26.GetAlphaXPos(5, 1.4) - 0.044) < 1e-9, "Table 26 Case 5 (1.4) must be 0.044");

        // Regression: FlatSlabEngine must design BOTH orthogonal directions (longer span Ly governs) & check drop perimeter
        var flat = new SlabData { Type = SlabType.FlatSlab, Lx = 6000, Ly = 8000, Thickness = 220, c1 = 500, c2 = 500,
            HasDrop = true, DropDepth = 300, DropL1 = 2000, DropL2 = 2600,
            DeadLoad = 0, SuperimposedDeadLoad = 1.5, LiveLoad = 4.0, Fck = 30, Fy = 500, UnitWeight = 25, Cover = 25, BarDiaMain = 12, BarDiaDist = 12 };
        FlatSlabEngine.DesignFlatSlab(flat);
        Check(flat.Ast_y_top > flat.Ast_x_top && flat.Ast_y_bot > flat.Ast_x_bot && flat.PunchingShearStatus.Contains("tv_drop="),
            $"FlatSlab must govern on longer Ly span & check drop perimeter: {flat.Notes}");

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
