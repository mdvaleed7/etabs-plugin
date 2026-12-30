using System.Data;
using System.Diagnostics;
using System.Text;
using CSiNET8PluginExample1;
using EtabsWindAutomation;
using ETABSv1;

internal static class Program
{
    // Optional third argument: the process id of an open, empty ETABS to use instead of starting one.
    private static bool LivePid(string[] args, out int? pid)
    {
        pid = args.Length == 3 && int.TryParse(args[2], out int id) ? id : null;
        return args.Length == 2 || pid != null;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if(args.Length > 0 && args[0] == "--autoverify-live") return AutoVerifyLiveChecks.Run(args);
        if(args is ["--typed-offline"]) return TallTypedChecks.Run();
        if(args is ["--structdesk-offline"]) return StructDeskChecks.Run();
        if(args is ["--hub-offline"]) return HubNavigationChecks.Run();
        if(args is ["--hub-offline", var renderOutput]) return HubNavigationChecks.Run(renderOutput);
        if(args is ["--detail-report-offline"]) return DetailReportChecks.Run();
        if(args is ["--mesh-offline"]) return MeshDesignerChecks.Run();
        if(args is ["--foundation-offline"]) return FoundationChecks.Run();
        if(args is ["--apply-ui-offline"]) return ApplyUiChecks.Run();
        if(args is ["--steel-offline"]) { int done = 0; SteelChecks.Members((ok, what) => { if (!ok) throw new InvalidOperationException("FAIL: " + what); done++; Console.WriteLine("OK " + what); }); Console.WriteLine($"Passed {done} steel checks."); return 0; }
        if(args is ["--steel-live", var steelFolder, ..] && LivePid(args, out int? steelPid)) return AssignmentLiveChecks.RunSteel(steelFolder, steelPid);
        if(args is ["--parity-gaps-offline"]) return ParityGapsChecks.Run();
        if(args is ["--wind-live", var windFolder]) return WindLiveChecks.Run(windFolder);
        if(args is ["--wind-live", var windScratch, var windPid] && int.TryParse(windPid, out int etabsPid)) return WindLiveChecks.Run(windScratch, etabsPid);
        if(args is ["--assign-live", var assignFolder, ..] && LivePid(args, out int? assignPid)) return AssignmentLiveChecks.Run(assignFolder, assignPid);
        if(args is ["--loads-live", var loadsFolder, ..] && LivePid(args, out int? loadsPid)) return AssignmentLiveChecks.RunLoads(loadsFolder, loadsPid);
        if(args is ["--seismic-live", var seismicFolder, ..] && LivePid(args, out int? seismicPid)) return AssignmentLiveChecks.RunSeismic(seismicFolder, seismicPid);
        if(args is ["--staged-live", var stagedFolder, ..] && LivePid(args, out int? stagedPid)) return AssignmentLiveChecks.RunStaged(stagedFolder, stagedPid);
        if(args is ["--setup-live", var setupFolder, ..] && LivePid(args, out int? setupPid)) return AssignmentLiveChecks.RunSetup(setupFolder, setupPid);
        if(args is ["--checklist-live", var listFolder, ..] && LivePid(args, out int? listPid)) return AssignmentLiveChecks.RunChecklist(listFolder, listPid);
        if(args is ["--output-live", var outFolder, ..] && LivePid(args, out int? outPid)) return AssignmentLiveChecks.RunOutput(outFolder, outPid);
        if(args is ["--compliance-live", var ruleFolder, ..] && LivePid(args, out int? rulePid)) return AssignmentLiveChecks.RunCompliance(ruleFolder, rulePid);
        if(args.Length>0&&args[0]=="--tall-archive-replay") return TallArchiveChecks.Replay(args);
        if(args.Length>0&&args[0]=="--tall-fixture-generate") return TallFixtureNativeChecks.Generate(args);
        if(args.Length>0&&args[0]=="--tall-fixture-read") return TallFixtureNativeChecks.Read(args);
        if (args.Length is < 1 or > 2 || !int.TryParse(args[0], out var pid) ||
            args.Length == 2 && args[1] != "--results")
        {
            Console.Error.WriteLine("Usage: Etabs24Checks <ETABS 24 PID> [--results]");
            return 2;
        }
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.ProcessName != "ETABS" || process.MainModule?.FileVersionInfo.ProductMajorPart != 24)
                throw new InvalidOperationException("Specify the process ID of a running ETABS 24 instance.");
            cHelper helper = new Helper();
            var app = helper.GetObjectProcess("CSI.ETABS.API.ETABSObject", pid)
                ?? throw new InvalidOperationException("Unable to connect to the selected ETABS instance.");
            var model = app.SapModel;
            var file = model.GetModelFilename(true);
            var units = model.GetPresentUnits();
            bool locked = model.GetModelIsLocked();
            Console.WriteLine($"ETABS 24 PID {pid} • {Path.GetFileName(file)} • {units} • locked={locked}");
            int errors = 0;
            void Verify(string name, Func<string> run)
            {
                try { Console.WriteLine($"OK {name} • {run()}"); }
                catch (Exception ex) { Console.Error.WriteLine($"FAIL {name} • {ex.Message}"); errors++; }
            }
            static string Summary(DataTable table) => $"{table.Rows.Count} records, {table.Columns.Count} fields";
            Verify("Storeys", () =>
            {
                var rows = GravityInventory.Floors(model);
                if (rows.All(r => r.AreaM2 == 0)) throw new InvalidOperationException(rows[0].Note);
                return $"{rows.Length} levels, {rows.Sum(r => r.AreaM2):G9} m² reported";
            });
            Verify("Patterns", () => $"{GravityInventory.Cases(model).Length} linear cases");
            Verify("Mass source", () => Summary(ModelAssignmentReview.Mass(model)));
            Verify("Wind geometry", () =>
            {
                var stories = EtabsModelExtractor.ReadStories(model, new WindSettings(), new StringBuilder());
                double k = GravityUnits.From(units).Metres;
                return $"{stories.Count} storeys, top {stories[0].HeightAboveGroundM * k:G9} m";
            });
            var finished = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Verify("Analysis status", () =>
            {
                int n = 0;
                string[] names = [];
                int[] status = [];
                if (model.Analyze.GetCaseStatus(ref n, ref names, ref status) != 0 || n <= 0 ||
                    names.Length != n || status.Length != n)
                    throw new InvalidDataException("Incomplete analysis case statuses.");
                for (int i = 0; i < n; i++) if (status[i] == 4) finished.Add(names[i]);
                return $"{finished.Count} / {n} finished";
            });
            if (args.Length == 2)
            {
                Verify("Modal analysis", () =>
                {
                    var cases = DirectionSweep.Load(model);
                    var ratios = AnalysisTables.Read(model, "Modal Participating Mass Ratios");
                    var key = cases.Keys.First(finished.Contains);
                    var modes = SeismicReviewEngine.Modes(ratios, key);
                    var sweep = DirectionSweep.Calculate(cases[key], modes.Length, true, .05, 1, 0);
                    if (cases[key].Length != modes.Length) throw new InvalidDataException("Mode counts differ.");
                    return $"{key}, {modes.Length} modes, T1={cases[key][0].Period:G7} s, directional spread {sweep.Spread:P2}";
                });
                Verify("Gravity balance", () =>
                {
                    var floors = GravityInventory.Floors(model);
                    var candidates = GravityInventory.Cases(model).Where(c => finished.Contains(c.Name) && c.Kind == "Dead").ToArray();
                    var selected = GravityInventory.DefaultCases(candidates);
                    var gravity = candidates.Where(c => selected.Contains(c.Name)).ToArray();
                    if (gravity.Length == 0) throw new InvalidOperationException("Need a finished linear dead case.");
                    var names = selected.ToArray();
                    var forces = AnalysisTables.VerticalForces(model, names);
                    var result = GravityInventory.Calculate(floors, gravity, forces, 25, true);
                    double total = (double)result.ExtendedProperties["loadKN"]!;
                    double reaction = AnalysisTables.BaseForce(model, names);
                    string note = GravityInventory.CompareBase(total, reaction);
                    if (total <= 0 || Math.Abs(total - reaction) > Math.Max(1, .005 * reaction))
                        throw new InvalidDataException(note);
                    return note;
                });
                Verify("Displacements", () => Summary(AnalysisTables.Read(model, "Joint Displacements")));
                Verify("Drifts", () => Summary(AnalysisTables.Read(model, "Story Drifts")));
                Verify("Frame releases", () => $"{new FrameReleaseService(model).ReadMembers().Count} frames");
                Verify("Loading diagrams", () =>
                {
                    string drawing = FloorLoadDiagramExporter.BuildDxf(model, out var omitted);
                    if (!drawing.Contains("PLAN | LEVEL") || !drawing.EndsWith("EOF\n"))
                        throw new InvalidDataException("No complete DXF floor plan.");
                    var bundle = FloorLoadDiagramExporter.ReadBundle(model);
                    var typical = FloorLoadDiagramExporter.ApplyFindTypicalFloors(bundle.Floors, out int typGroups);
                    var floorGroups = FloorLoadDiagramExporter.BuildFloorGroups(typical);
                    string printHtml = FloorLoadDiagramExporter.BuildPrintSheetsFromBundle(bundle, typical, includeWalls: true,
                        new FloorLoadDiagramExporter.PageLayout("A4", true));
                    if (!printHtml.Contains("<svg") || floorGroups.Count == 0)
                        throw new InvalidDataException("Grouped floor print sheets invalid.");
                    return $"{drawing.Length} DXF chars, {omitted} omitted, {bundle.Floors.Count} storeys -> {floorGroups.Count} grouped sheet(s) ({typGroups} typical band(s))";
                });
                Verify("Multi-instance discovery (read-only)", () =>
                {
                    var found = EtabsInstanceDiscovery.DiscoverRunning(probeComModelNames: true);
                    var match = found.FirstOrDefault(t => t.Pid == pid)
                        ?? throw new InvalidDataException($"Target PID {pid} not discovered.");
                    if (!match.IsAvailable || !string.Equals(match.ModelPath, file, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"PID {pid} model path mismatch: {match.ModelPath}");
                    return $"{found.Count} running ETABS process(es); PID {pid} resolved {Path.GetFileName(match.ModelPath)} (ETABS {match.VersionText})";
                });
                Verify("Native Word-free DOCX export (read-only)", () =>
                {
                    var driftTable = AnalysisTables.Read(model, "Story Drifts");
                    var cap = ReportCapture.Take(driftTable, null, DateTimeOffset.Now);
                    var hdr = new ReportHeader("Live Benchmark", "QA-01", "R0", "Verifier", "OptiStruct", null, 3, true, "Benchmark Client", "Checker", "Approver", "A4", false);
                    byte[] docx = NativeDocxReportWriter.Build(DateTimeOffset.Now, "Live ETABS 24 Verification Report", hdr, items: [cap], activeModelName: Path.GetFileName(file));
                    if (docx.Length < 1500 || docx[0] != (byte)'P' || docx[1] != (byte)'K')
                        throw new InvalidDataException("Invalid DOCX archive.");
                    return $"{docx.Length:N0} bytes OOXML .docx generated directly from live ETABS Story Drifts ({driftTable.Rows.Count} rows)";
                });
                Verify("Foundation reactions (read-only)", () =>
                {
                    var supports = FoundationDemandEngine.ReadRestrainedSupports(model);
                    if (supports.Length == 0) throw new InvalidDataException("No restrained UZ supports found.");
                    var candidates = FoundationDemandEngine.ListCandidateSources(model);
                    var selected = new Dictionary<string, FoundationDemandEngine.LimitState>(StringComparer.Ordinal);
                    foreach (var (name, kind) in candidates)
                    {
                        bool sel = false;
                        if (kind == "LinearStaticCase" && model.Results.Setup.GetCaseSelectedForOutput(name, ref sel) == 0 && sel && finished.Contains(name))
                            selected[name] = FoundationDemandEngine.LimitState.Service;
                        else if (kind == "LinearAdditiveCombo" && model.Results.Setup.GetComboSelectedForOutput(name, ref sel) == 0 && sel)
                            selected[name] = FoundationDemandEngine.LimitState.Ultimate;
                        if (selected.Count >= 4) break;
                    }
                    if (selected.Count == 0) return $"{supports.Length} UZ supports found (no linear case/combo currently selected for output in read-only model)";
                    var bundle = FoundationDemandEngine.ExtractSupportReactions(model, selected);
                    var firstCase = selected.Keys.First();
                    double sumFz = bundle.Reactions.Where(r => r.CaseName == firstCase).Sum(r => r.FzCompressionKn);
                    double baseFz = AnalysisTables.BaseForce(model, [firstCase]);
                    return $"{bundle.Supports.Length} supports, {bundle.Reactions.Length} vectors; sum Fz({firstCase})={sumFz:F2} kN vs BaseReact={baseFz:F2} kN";
                });
            }
            else Console.WriteLine("Results not requested.");
            if (process.HasExited || units != model.GetPresentUnits() || locked != model.GetModelIsLocked() ||
                file != model.GetModelFilename(true)) throw new InvalidOperationException("Session changed while reading.");
            GC.KeepAlive(app);
            Console.WriteLine($"Read-only checks complete. Failures: {errors}.");
            return errors == 0 ? 0 : 1;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
