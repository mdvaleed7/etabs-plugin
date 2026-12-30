using System.Data;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSiNET8PluginExample1;
using EtabsWindAutomation;
using ETABSv1;
using static WindLiveChecks;

internal static partial class AssignmentLiveChecks
{
    /// <summary>Every tool that reads the whole model in one call must give the answer of the object-by-object reading.</summary>
    private static void BulkReads(cSapModel m, string folder, string name)
    {
        string file = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_bulk.EDB"), id = ""; Build(m, file, 1); Ok(m.LoadPatterns.Add("SDL", eLoadPatternType.SuperDead, 0, true), "Pattern"); Ok(m.PropArea.SetWall("QA_WL", eWallPropType.Specified, eShellType.ShellThin, "QA_C", .3), "Wall section");
        double[] x = [40, 46, 46, 40], y = [0, 0, 0, 0], z = [0, 0, H, H]; Ok(m.AreaObj.AddByCoord(4, ref x, ref y, ref z, ref id, "QA_WL"), "Wall"); x = [X0 + 1, X0 + 2, X0 + 2, X0 + 1]; y = [Y0 + 1, Y0 + 1, Y0 + 2, Y0 + 2]; z = [H, H, H, H]; Ok(m.AreaObj.AddByCoord(4, ref x, ref y, ref z, ref id, "QA_SL"), "Opening"); Ok(m.AreaObj.SetOpening(id, true), "Opening");
        int n = 0; string[] ids = []; Ok(m.FrameObj.GetNameList(ref n, ref ids), "Frames"); for (int i = 0; i < n; i += 3) Ok(m.FrameObj.SetLoadDistributed(ids[i], "SDL", 1, 10, 0, 1, 5 + i % 7, 5), "Line load"); for (int i = 1; i < n; i += 11) Ok(m.FrameObj.SetLoadPoint(ids[i], "SDL", 1, 10, .25, i % 5 + 1), "Point load");
        bool[] none = new bool[6], pinned = [false, false, false, false, false, true]; double[] zero = new double[6], also = new double[6]; Ok(m.FrameObj.SetReleases(ids[n - 1], ref none, ref pinned, ref zero, ref also, eItemType.Objects), "Release");
        Ok(m.AreaObj.GetNameList(ref n, ref ids), "Areas"); for (int i = 0; i < n; i += 2) Ok(m.AreaObj.SetLoadUniform(ids[i], "SDL", 1.5, 10), "Area load"); Ok(m.PointObj.GetNameList(ref n, ref ids), "Joints"); for (int i = 0; i < n; i += 9) { double[] v = [1, 2, -3, 0, 0, 0]; Ok(m.PointObj.SetLoadForce(ids[i], "SDL", ref v), "Joint load"); }
        var all = new JsonSerializerOptions { IncludeFields = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals }; string Dump(object o) => JsonSerializer.Serialize(o, all);
        Expect(BulkRead.Frames(m)?.Count == m.FrameObj.Count() && BulkRead.Areas(m)?.Count == m.AreaObj.Count() && BulkRead.Points(m)?.Count == n, "ETABS answers the calls for the whole model");
        void Same(string what, Func<string> read)
        {
            string now, before; try { now = read(); BulkRead.Enabled = false; before = read(); } finally { BulkRead.Enabled = true; }
            Expect(now.Length > 50 && now == before, $"{what}: same answer in one call and object by object, {now.Length} characters");
        }
        Same("storeys", () => Dump(EtabsModelExtractor.ReadStories(m, new WindSettings(), new StringBuilder()))); Same("modifiers", () => string.Join("\n", ModelAssignmentReview.Modifiers(m).Rows.Cast<DataRow>().Select(r => string.Join("|", r.ItemArray))));
        Same("loading diagrams", () => { var b = CSiNET8PluginExample1.FloorLoadDiagramExporter.ReadBundle(m); return Dump(b.Floors) + Dump(b.Walls); }); Same("input checklist", () => Dump(InputChecklist.Read(m).Members.Value));
        const System.Reflection.BindingFlags any = Any | System.Reflection.BindingFlags.Public; var service = typeof(MemberSelectionReleasesForm).Assembly.GetTypes().First(t => t.GetMethod("ReadMembers", any) != null); object made = Activator.CreateInstance(service, any, null, [m], null)!;
        var members = (List<FrameReleaseMember>)service.GetMethod("ReadMembers", any)!.Invoke(made, null)!; Expect(members.Count(f => f.JEnd[5]) == 1, "the released frame is read"); Same("members and releases", () => Dump(service.GetMethod("ReadMembers", any)!.Invoke(made, null)!));

        // The older load pattern tool leaves an existing pattern alone, but says when it is wrong.
        Ok(m.LoadPatterns.SetSelfWTMultiplier("Dead", 0), "Self-weight"); string log = new LoadPatternCreator(m).CreateAllPatterns(new BuildingConfig()); Expect(log.Contains("SW=0; expected Type=Dead, SW=1") && log.Contains("SKIP  SDL"), "a dead load without self-weight is reported: " + log.Split('\n').FirstOrDefault(l => l.Contains("WARN"))?.Trim()); Ok(m.LoadPatterns.SetSelfWTMultiplier("Dead", 1), "Self-weight");

        // The analysis command needs other solver options. ETABS does not let them be changed back while results exist, so it names the old ones.
        Ok(m.Analyze.SetSolverOption_3(0, 0, 0, 0, 0, ""), "Solver options"); Ok(m.File.Save(m.GetModelFilename(true)), "Save");
        using (var form = new SetupReviewForm(m, 3)) { DialogAnswers.Problems.Clear(); Press(form, "Analysis"); Press(form, "Preview analysis"); string before = ((System.Windows.Forms.Label)typeof(SetupReviewForm).GetField("_status", Any)!.GetValue(form)!).Text; Expect(before.Contains("from solver 0, process 0"), "the preview names the change of solver options: " + before); Press(form, "Apply preview"); Expect(DialogAnswers.Problems.Any(p => p.Contains("Yours were solver 0, process 0")), "the old solver options are named after the run"); Console.WriteLine("     window: " + string.Join(" | ", DialogAnswers.Problems)); }
        int a = -1, b = -1, c = 0, d = 0, e = 0; string stiff = ""; Ok(m.Analyze.GetSolverOption_3(ref a, ref b, ref c, ref d, ref e, ref stiff), "Solver options"); Expect(m.GetModelIsLocked() && Reactions(m, ["Dead"], false)["Dead"].Fz > 100, "the analysis ran and its results are kept"); Console.WriteLine($"     solver options now: solver {a}, process {b}");
    }
}
