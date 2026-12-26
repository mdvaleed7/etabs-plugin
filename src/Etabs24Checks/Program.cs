using System.Data;
using System.Diagnostics;
using System.Text;
using CSiNET8PluginExample1;
using EtabsWindAutomation;
using ETABSv1;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if(args is ["--typed-offline"]) return TallTypedChecks.Run();
        if(args is ["--structdesk-offline"]) return StructDeskChecks.Run();
        if(args is ["--hub-offline"]) return HubNavigationChecks.Run();
        if(args is ["--hub-offline", var renderOutput]) return HubNavigationChecks.Run(renderOutput);
        if(args is ["--detail-report-offline"]) return DetailReportChecks.Run();
        if(args is ["--mesh-offline"]) return MeshDesignerChecks.Run();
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
                    return $"{drawing.Length} DXF characters, {omitted} omitted areas";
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
