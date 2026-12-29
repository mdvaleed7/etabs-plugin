using System.Diagnostics;
using System.Reflection;
using System.Text;
using CSiNET8PluginExample1;
using EtabsWindAutomation;
using ETABSv1;

/// <summary>
/// Live wind round trip: --wind-live &lt;new folder&gt; [PID]. Builds scratch models in its own ETABS 24 process, or in
/// the named one if it has no model open, writes wind through the plugin's real writer, solves, and compares
/// ETABS results with the engine. Closes only a process it started.
/// </summary>
internal static class WindLiveChecks
{
    private const string Exe = @"C:\Program Files\Computers and Structures\ETABS 24\ETABS.exe";
    internal const double X0 = 5, Y0 = 3, Bay = 6, H = 4;   // plan offset from the origin so torsion is not hidden
    internal const int Floors = 6;
    private static int _failed;
    internal static void Expect(bool ok, string what) { if (!ok) _failed++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {what}"); }

    internal static void Ok(int code, string what) { if (code != 0) throw new InvalidOperationException($"{what} returned {code}"); }

    private delegate int NameList(ref int n, ref string[] names);
    private static int Count(NameList read)
    {
        int n = 0; string[] names = [];
        try { return read(ref n, ref names) == 0 ? n : 0; } catch (NullReferenceException) { return 0; } // no model initialised
    }

    internal static void Compare(string what, double actual, double expected, double scale)
    {
        // 0.1% of the reference force or moment: ETABS prints and solves in double, writer rounds to 1 N.
        double tolerance = Math.Max(0.01, 1e-3 * Math.Abs(scale));
        bool ok = double.IsFinite(actual) && Math.Abs(actual - expected) <= tolerance;
        if (!ok) _failed++;
        Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {what,-46} calculated {expected,12:F2}  ETABS {actual,12:F2}");
    }

    internal static int Run(string folder, int? pid = null) => Session(folder, pid,
    [
        ("single-user", (m, dir, name) => Scenario(m, dir, name, 1, WindLoadApplicationMode.DiaphragmUserLoads)),
        ("single-joint", (m, dir, name) => Scenario(m, dir, name, 1, WindLoadApplicationMode.EqualJointLoads)),
        ("twin-user", (m, dir, name) => Scenario(m, dir, name, 2, WindLoadApplicationMode.DiaphragmUserLoads)),
        ("none-user", (m, dir, name) => Scenario(m, dir, name, 0, WindLoadApplicationMode.DiaphragmUserLoads)),
        ("twin-joint", (m, dir, name) => Scenario(m, dir, name, 2, WindLoadApplicationMode.EqualJointLoads))
    ]);

    /// <summary>Runs scenarios in an ETABS this test started, or in the named one if no model is open there.</summary>
    internal static int Session(string folder, int? pid, (string Name, Action<cSapModel, string, string> Run)[] scenarios)
    {
        folder = Path.GetFullPath(folder);
        if (Environment.GetEnvironmentVariable("ETABS_ONLY") is { Length: > 0 } only) { scenarios = scenarios.Where(s => s.Name == only).ToArray(); Console.WriteLine($"Part run: only {only}, {scenarios.Length} scenario"); }
        if (Directory.Exists(folder)) { Console.Error.WriteLine("Give a folder that does not exist yet."); return 2; }
        Directory.CreateDirectory(folder);
        using var process = pid is int id ? Process.GetProcessById(id)
            : Process.Start(new ProcessStartInfo(Exe) { WorkingDirectory = folder })!;
        Console.WriteLine($"{(pid == null ? "Started" : "Using")} ETABS PID {process.Id}");
        try
        {
            cHelper helper = new Helper();
            cOAPI? app = null;
            for (int i = 0; i < 90 && app?.SapModel == null; i++)
            {
                if (i > 0 || pid == null) Thread.Sleep(2000);
                try { app = helper.GetObjectProcess("CSI.ETABS.API.ETABSObject", process.Id); } catch { }
            }
            var m = app?.SapModel ?? throw new InvalidOperationException("The new ETABS process did not answer.");
            string open = pid == null ? "" : m.GetModelFilename(true) ?? "";
            bool mine = open.StartsWith(Path.GetDirectoryName(folder)! + "\\", StringComparison.OrdinalIgnoreCase); // an earlier run beside this folder
            if (pid != null && !mine && (open.Trim() is not ("" or "(Untitled)") || Count(m.PointObj.GetNameList) + Count(m.FrameObj.GetNameList) + Count(m.AreaObj.GetNameList) > 0))
                throw new InvalidOperationException("That ETABS has a model open. Nothing was changed.");
            bool ready = false;   // the API answers before the licence and main window do
            for (int i = 0; i < 60 && !ready && !process.HasExited; i++)
            {
                try { ready = m.InitializeNewModel(eUnits.kN_m_C) == 0 && m.File.NewBlank() == 0; } catch { }
                if (ready) break;
                Thread.Sleep(2000);
                process.Refresh();
                if (process.MainWindowTitle.Contains("License Message")) throw new InvalidOperationException("ETABS was refused a licence. Start again, or check the CSI sign-in.");
            }
            if (!ready) throw new InvalidOperationException("ETABS never became ready. Check the CSI licence sign-in.");
            if (pid == null) app!.Hide(); // only once it is up: hiding while its window is being created raises an ETABS error box
            foreach (var (name, scenario) in scenarios)
            {
                if (process.HasExited) throw new InvalidOperationException("ETABS closed itself. Check the CSI licence sign-in.");
                Console.WriteLine($"\n=== {name} ===");
                try { scenario(m, folder, name); }
                catch (Exception ex) { _failed++; Console.WriteLine($"FAIL {name}: {ex.GetBaseException().Message}"); }
            }
            if (pid == null) app!.ApplicationExit(false);
        }
        catch (Exception ex) { _failed++; Console.WriteLine($"FAIL live run stopped: {ex.GetBaseException().Message}"); }
        finally { if (pid == null && !process.WaitForExit(20000)) process.Kill(true); }
        Console.WriteLine($"\n{(_failed == 0 ? "PASS" : $"FAIL: {_failed} mismatch(es)")}");
        return _failed == 0 ? 0 : 1;
    }

    internal static void Build(cSapModel m, string file, int diaphragms)
    {
        Ok(m.InitializeNewModel(eUnits.kN_m_C), "InitializeNewModel");
        Ok(m.File.NewGridOnly(Floors, H, H, 2, 2, Bay, Bay), "NewGridOnly");
        Ok(m.PropMaterial.SetMaterial("QA_C", eMatType.Concrete), "Material");
        Ok(m.PropMaterial.SetMPIsotropic("QA_C", 3e7, .2, 1e-5), "Material stiffness");
        Ok(m.PropFrame.SetRectangle("QA_COL", "QA_C", .6, .6), "Column");
        Ok(m.PropFrame.SetRectangle("QA_BM", "QA_C", .5, .3), "Beam");
        Ok(m.PropArea.SetSlab("QA_SL", eSlabType.Slab, eShellType.ShellThin, "QA_C", .15), "Slab");
        string[] names = diaphragms == 2 ? ["QA_S", "QA_N"] : diaphragms == 1 ? ["QA_D"] : [];
        foreach (string d in names) Ok(m.Diaphragm.SetDiaphragm(d, false), "Diaphragm");

        // One 18 x 12 block, or two blocks of unequal width separated by an 8 m gap in Y.
        var blocks = diaphragms == 2 ? new[] { (Y: Y0, Rows: 2), (Y: Y0 + 2 * Bay + 8, Rows: 1) } : [(Y: Y0, Rows: 2)];
        const int cols = 3;
        for (int b = 0; b < blocks.Length; b++)
            for (int f = 1; f <= Floors; f++)
            {
                double z = f * H;
                string n = "";
                for (int i = 0; i <= cols; i++)
                    for (int j = 0; j <= blocks[b].Rows; j++)
                    {
                        double x = X0 + i * Bay, y = blocks[b].Y + j * Bay;
                        Ok(m.FrameObj.AddByCoord(x, y, z - H, x, y, z, ref n, "QA_COL"), "Column object");
                        if (f == 1)
                        {
                            string p = "", q = "";
                            Ok(m.FrameObj.GetPoints(n, ref p, ref q), "Column points");
                            bool[] fixedBase = [true, true, true, true, true, true];
                            Ok(m.PointObj.SetRestraint(p, ref fixedBase), "Support");
                        }
                        if (i < cols) Ok(m.FrameObj.AddByCoord(x, y, z, x + Bay, y, z, ref n, "QA_BM"), "Beam X");
                        if (j < blocks[b].Rows) Ok(m.FrameObj.AddByCoord(x, y, z, x, y + Bay, z, ref n, "QA_BM"), "Beam Y");
                        if (i == cols || j == blocks[b].Rows) continue;
                        double[] ax = [x, x + Bay, x + Bay, x], ay = [y, y, y + Bay, y + Bay], az = [z, z, z, z];
                        Ok(m.AreaObj.AddByCoord(4, ref ax, ref ay, ref az, ref n, "QA_SL"), "Slab object");
                        if (names.Length > 0) Ok(m.AreaObj.SetDiaphragm(n, names[b]), "Slab diaphragm");
                    }
            }
        SaveNew(m, file);
    }

    internal static void Solve(cSapModel m, string file)
    {
        Ok(m.Analyze.SetSolverOption_3(1, 1, 1, 0, 0, ""), "Solve inside ETABS"); // the separate solver process returns 0 without running here
        Ok(m.File.Save(file), "Save before analysis");
        Ok(m.Analyze.RunAnalysis(), "Run analysis");
        if (!m.GetModelIsLocked()) throw new InvalidOperationException("ETABS returned success but did not run the analysis.");
    }

    internal static void SaveNew(cSapModel m, string file)
    {
        Ok(m.File.Save(file), "Save scratch model");
        if (!string.Equals(m.GetModelFilename(true), file, StringComparison.OrdinalIgnoreCase)) Ok(m.File.OpenFile(file), "Reopen scratch model");
        if (!string.Equals(m.GetModelFilename(true), file, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Unexpected model {m.GetModelFilename(true)}");
    }

    private static void Scenario(cSapModel m, string folder, string name, int diaphragms, WindLoadApplicationMode mode)
    {
        string dir = Path.Combine(folder, name);
        Directory.CreateDirectory(dir);
        Build(m, Path.Combine(dir, $"NOT_FOR_CONSTRUCTION_{name}.EDB"), diaphragms);
        string file = m.GetModelFilename(true);

        // Same path as the user: the form reads the model and calculates; only the confirmation box is skipped.
        using var form = new WindStudioForm(m);
        const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(WindStudioForm).GetMethod("ReadFromEtabs", any)!.Invoke(form, null);
        var report = (WindStudioReport?)typeof(WindStudioForm).GetField("_lastReport", any)!.GetValue(form)
            ?? throw new InvalidOperationException("The form did not calculate wind from the model.");
        var rp = report.ReturnPeriodResults[0];
        var plan = rp.Plan("QA", true, WindCombinationRuleMode.Is875Clause10_4Full100);
        double b = rp.X.Stories[0].NormalBreadthB_M;
        Compare("breadth facing X wind (m)", b, diaphragms == 2 ? 18 : 12, 1);

        var log = new StringBuilder();
        if (diaphragms == 0)
        {
            string refusal = "";
            try { new EtabsLoadApplier(m, log).ApplyStudio(file, report.Input.BaseElevationM, plan.Patterns, plan.Combinations, mode); }
            catch (InvalidOperationException ex) { refusal = ex.Message; }
            int count = 0; string[] patterns = [];
            Ok(m.LoadPatterns.GetNameList(ref count, ref patterns), "Read patterns");
            bool clean = refusal.Contains("Nothing was written") && !patterns.Any(p => p.StartsWith("QA_"));
            if (!clean) _failed++;
            Console.WriteLine($"{(clean ? "OK  " : "FAIL")} refused without writing: {refusal}");
            return;
        }
        new EtabsLoadApplier(m, log).ApplyStudio(file, report.Input.BaseElevationM, plan.Patterns, plan.Combinations, mode);
        foreach (string line in log.ToString().Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0 && !s.StartsWith("Created QA") && !s.StartsWith("Verified QA")).Take(4))
            Console.WriteLine("     writer: " + line);
        if (mode == WindLoadApplicationMode.DiaphragmUserLoads && diaphragms > 0 && !log.ToString().Contains("Verified native ETABS Diaphragm User Loads"))
        { _failed++; Console.WriteLine("FAIL native diaphragm User Loads were not accepted by ETABS"); }
        if (mode == WindLoadApplicationMode.DiaphragmUserLoads)
        {
            // The record kept beside the model, read by the input checklist from ETABS's own table.
            double speed = report.Input.ResolvedVbMps; WindStudioForm.RecordOf(speed, plan.Patterns).Save(file);
            var same = InputChecklist.Read(m).WindRecord.Value;
            var full = WindStudioForm.RecordOf(speed, plan.Patterns); (full with { Loads = [full.Loads[0] with { Fx = full.Loads[0].Fx + 5 }, .. full.Loads[1..]] }).Save(file);
            var other = InputChecklist.Read(m).WindRecord.Value; full.Save(file);
            bool good = same.Ok == true && same.Speed == speed && other.Ok == null && other.Text.Contains(full.Loads[0].Pattern);
            if (!good) _failed++;
            Console.WriteLine($"{(good ? "OK  " : "FAIL")} wind record: {full.Loads.Length} storey loads at {same.Speed} m/s, {same.Text}; after a 5 kN difference: {other.Text}");
        }

        Solve(m, file);
        var setup = m.Results.Setup;
        Ok(setup.DeselectAllCasesAndCombosForOutput(), "Deselect cases");
        foreach (var p in plan.Patterns) Ok(setup.SetCaseSelectedForOutput(p.Name), "Select case");
        foreach (var c in plan.Combinations) Ok(setup.SetComboSelectedForOutput(c.Name), "Select combination");

        int n = 0; string[] cases = [], types = []; double[] steps = [], fx = [], fy = [], fz = [], mx = [], my = [], mz = [];
        double gx = 0, gy = 0, gz = 0;
        Ok(m.Results.BaseReact(ref n, ref cases, ref types, ref steps, ref fx, ref fy, ref fz, ref mx, ref my, ref mz, ref gx, ref gy, ref gz), "Base reactions");
        var react = Enumerable.Range(0, n).ToDictionary(i => cases[i], i => (Fx: fx[i], Fy: fy[i], Mx: mx[i], My: my[i], Mz: mz[i]));

        // Moment about the origin from block centres this test built, not from the coordinates the plugin read.
        double Torsion(WindReturnPeriodResult.Pattern p) => p.Source.Stories.Sum(s =>
        {
            double cx = X0 + 1.5 * Bay, south = Y0 + Bay, north = Y0 + 2.5 * Bay + 8, share = 1;
            if (diaphragms == 2 && mode == WindLoadApplicationMode.EqualJointLoads) share = 12.0 / 20; // joints on each block
            else if (diaphragms == 2)
            {
                var part = s.DiaphragmShares?.SingleOrDefault(q => q.DiaphragmName == "QA_S") ?? throw new InvalidOperationException("The two towers were not read as separate diaphragms.");
                share = p.Across ? part.AcrossShare : part.AlongShare;
            }
            double cy = share * south + (1 - share) * north;
            return p.Force(s) * (p.GlobalX ? -cy : cx);
        });
        foreach (var p in plan.Patterns)
        {
            var r = react[p.Name];
            double total = p.Source.Stories.Sum(p.Force), moment = p.Source.Stories.Sum(s => p.Force(s) * s.ElevationAboveBaseM);
            Compare($"{p.Name} base shear {(p.GlobalX ? "X" : "Y")} (kN)", -(p.GlobalX ? r.Fx : r.Fy), total, total);
            Compare($"{p.Name} other direction (kN)", -(p.GlobalX ? r.Fy : r.Fx), 0, total);
            Compare($"{p.Name} overturning (kNm)", p.GlobalX ? -r.My : r.Mx, moment, moment);
            Compare($"{p.Name} torsion about origin (kNm)", -r.Mz, Torsion(p), total * 10);
        }
        foreach (var combo in plan.Combinations)
        {
            double ex = 0, ey = 0;
            foreach (var t in combo.Terms)
            {
                var p = plan.Patterns.Single(q => q.Name == t.CaseName);
                double v = t.ScaleFactor * p.Source.Stories.Sum(p.Force);
                if (p.GlobalX) ex += v; else ey += v;
            }
            Compare($"{combo.Name} combination Fx (kN)", -react[combo.Name].Fx, ex, Math.Abs(ex) + Math.Abs(ey));
            Compare($"{combo.Name} combination Fy (kN)", -react[combo.Name].Fy, ey, Math.Abs(ex) + Math.Abs(ey));
        }

        // Storey by storey: the shear just above each floor's bottom equals all calculated forces from that floor up.
        string[] shown = plan.Patterns.Select(p => p.Name).ToArray();
        Ok(m.DatabaseTables.SetLoadCasesSelectedForDisplay(ref shown), "Show cases in tables");
        var forces = AnalysisTables.Read(m, "Story Forces").Rows.Cast<System.Data.DataRow>().ToArray();
        foreach (var p in plan.Patterns.Where(q => q.Sign > 0))
        {
            double worst = 0, top = Math.Abs(p.Source.Stories.Sum(p.Force)); int rows = 0;
            foreach (var s in p.Source.Stories)
            {
                double want = p.Source.Stories.Where(q => q.ElevationAboveBaseM >= s.ElevationAboveBaseM - 1e-6).Sum(p.Force);
                var row = forces.Single(k => $"{k["Story"]}" == s.StoryName && $"{k["OutputCase"]}" == p.Name && $"{k["Location"]}" == "Bottom");
                double got = Math.Abs(AnalysisTables.Value(row, p.GlobalX ? "VX" : "VY"));
                worst = Math.Max(worst, Math.Abs(got - Math.Abs(want))); rows++;
            }
            Compare($"{p.Name} worst storey shear error, {rows} storeys", worst, 0, top);
        }
    }
}
