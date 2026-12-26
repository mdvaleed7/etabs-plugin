using System.Data;
using System.Drawing;
using System.IO.Compression;
using System.Text;
using System.Windows.Forms;
using CSiNET8PluginExample1;

internal static class ParityGapsChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Must(bool cond, string label)
        {
            if (!cond) throw new InvalidOperationException("FAIL: " + label);
            checks++;
            Console.WriteLine("OK " + label);
        }

        static IEnumerable<Control> Tree(Control root) =>
            root.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Tree(c)));

        static Rectangle BoundsInForm(Form form, Control c)
        {
            var pt = Point.Empty;
            for (Control? cur = c; cur != null && !ReferenceEquals(cur, form); cur = cur.Parent)
                pt.Offset(cur.Location);
            return new Rectangle(pt, c.Size);
        }

        void VerifyDialogButtons(string name, Func<Form> factory, Size size, params string[] expectedButtons)
        {
            using var form = factory();
            form.Size = size;
            _ = form.Handle;
            foreach (var c in Tree(form)) _ = c.Handle;
            form.PerformLayout();
            foreach (var c in Tree(form)) c.PerformLayout();
            form.PerformLayout();

            var btns = Tree(form).OfType<Button>().ToArray();
            foreach (string text in expectedButtons)
            {
                var btn = btns.FirstOrDefault(b => b.Text.Contains(text, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException($"FAIL {name}: missing button '{text}'.");
                var r = BoundsInForm(form, btn);
                Must(btn.Width > 20 && btn.Height >= 22 && r.Left >= 0 && r.Top >= 0 &&
                     r.Right <= form.ClientSize.Width + 2 && r.Bottom <= form.ClientSize.Height + 2,
                    $"{name} [{size.Width}x{size.Height}] button '{btn.Text}' unclipped");
            }
        }

        try
        {
            // ============================================================
            // 1. FLOOR GROUPING PARITY CHECKS
            // ============================================================
            var pBase = new FloorLoadDiagramExporter.Panel("F1", [(0, 0), (5000, 0), (5000, 4000), (0, 4000)],
                [new("DL", "Global", 10, 5.0, "DL: 5 kPa (down +) | dir 10 Global")], false, []);
            // 0.3 mm floating-point coordinate jitter across stories must still match
            var pJitter = pBase with { Name = "F2", Points = [(0.3, -0.2), (5000.2, 0.1), (4999.8, 4000.2), (-0.1, 3999.9)] };
            var pDiffLoad = pBase with { Name = "F4", Loads = [new("DL", "Global", 10, 7.5, "DL: 7.5 kPa (down +) | dir 10 Global")] };
            var pLocalAxis = pBase with { Name = "F6", Loads = [new("DL", "Local", 3, 5.0, "DL: 5 kPa | dir 3 Local")] };

            var s1 = new FloorLoadDiagramExporter.Sheet("L1", [pBase], 3000);
            var s2 = new FloorLoadDiagramExporter.Sheet("L2", [pJitter], 6000);
            var s3 = new FloorLoadDiagramExporter.Sheet("L3", [pBase with { Name = "F3" }], 9000);
            var s4 = new FloorLoadDiagramExporter.Sheet("L4", [pDiffLoad], 12000);
            var s5 = new FloorLoadDiagramExporter.Sheet("L5", [pBase with { Name = "F5" }], 15000);
            var s6 = new FloorLoadDiagramExporter.Sheet("L6", [pLocalAxis], 18000);

            var storyMap = new Dictionary<double, string>
            {
                [3000] = "Story1", [6000] = "Story2", [9000] = "Story3",
                [12000] = "Story4", [15000] = "Story5", [18000] = "Story6"
            };
            var rows = FloorLoadDiagramExporter.BuildFloorRows([s1, s2, s3, s4, s5, s6], storyMap);
            Must(rows.Count == 6 && rows[0].StoryName == "Story6" && rows[^1].StoryName == "Story1",
                "floor rows resolved ETABS storey names top-to-bottom");
            Must(!rows[0].SupportsAutoGrouping && rows[^1].SupportsAutoGrouping,
                "local-axis floor flagged SupportsAutoGrouping=false");

            var typical = FloorLoadDiagramExporter.ApplyFindTypicalFloors(rows, out int grpCount);
            Must(grpCount == 1, "Find typical floors detected exactly 1 consecutive typical band (Story1..Story3)");
            var groups = FloorLoadDiagramExporter.BuildFloorGroups(typical);
            Must(groups.Count == 4, "4 total sheets after typical grouping: Story6, Story5, Story4, TYPICAL FLOOR (Story1 TO Story3)");
            var typGroup = groups.Single(g => g.SheetName == "TYPICAL FLOOR (Story1 TO Story3)");
            Must(typGroup.Floors.Count == 3 && typGroup.LoadsMatch && typGroup.Warning == null,
                "consecutive Story1..Story3 typical group matches (including 0.3 mm jitter) with no warning");
            Must(groups.Any(g => g.SheetName == "Story5" && g.Floors.Count == 1),
                "non-consecutive Story5 kept separate from Story1..Story3");

            // Manual grouping across floors with DIFFERENT loads and DIFFERENT panel counts
            var sDiffCount = new FloorLoadDiagramExporter.Sheet("L4", [pDiffLoad, pBase with { Name = "Extra" }], 12000);
            var rowsDiff = FloorLoadDiagramExporter.BuildFloorRows([s1, sDiffCount], new Dictionary<double, string> { [3000] = "Story1", [12000] = "Story4" });
            var manual = FloorLoadDiagramExporter.ApplyGroupSelected(rowsDiff, new HashSet<double> { 3000, 12000 }, "CUSTOM COMBINED", out bool differs, out string baseStory);
            Must(differs && baseStory == "Story1", "manual group across differing floors flags loadsDiffer=true and lowest baseStory");
            var manualGroups = FloorLoadDiagramExporter.BuildFloorGroups(manual);
            Must(manualGroups.Count == 1 && !manualGroups[0].LoadsMatch && manualGroups[0].Warning!.Contains("MANUAL GROUP"),
                "manual group carries explicit engineering mismatch warning");

            var fakeCapture = new ReportSource("test.EDB", "24.0.0", "kN_m_C", true, "ABCDEF123456");
            var bundle = new FloorLoadDiagramExporter.DiagramBundle(fakeCapture, 0, manual, [], null);
            string dxf = FloorLoadDiagramExporter.BuildDxfFromBundle(bundle, manual, includeWalls: false);
            Must(dxf.Contains("CUSTOM COMBINED") && dxf.Contains("MANUAL GROUP") && dxf.EndsWith("EOF\n"),
                "DXF renders manual group safely with mismatch warning and no IndexOutOfRangeException");

            var tbHeader = new ReportHeader("Tower A", "DOC-01", "R1", "Lead Eng", "Acme Struct", null, 3, true, "City Client", "Checker", "Approver", "A3", false);
            string htmlSheets = FloorLoadDiagramExporter.BuildPrintSheetsFromBundle(bundle, manual, includeWalls: false,
                new FloorLoadDiagramExporter.PageLayout("A3", false), tbHeader);
            Must(htmlSheets.Contains("size:297mm 420mm;mso-page-orientation:portrait") &&
                 htmlSheets.Contains("Acme Struct") && htmlSheets.Contains("City Client") && htmlSheets.Contains("MANUAL GROUP"),
                "print sheets emit A3 Portrait @page, saved Title Block, and mismatch warning");

            var ungrouped = FloorLoadDiagramExporter.ApplyUngroupAll(typical);
            Must(FloorLoadDiagramExporter.BuildFloorGroups(ungrouped).Count == 6,
                "One sheet per floor restores 6 individual sheets");

            VerifyDialogButtons("LoadingDiagramStudioForm", () => new LoadingDiagramStudioForm(null), new Size(960, 620),
                "Find typical floors", "Group selected rows", "One sheet per floor", "Export DXF", "Export Print / PDF Sheets", "Close");

            // ============================================================
            // 2. MODEL SWITCHING PARITY CHECKS
            // ============================================================
            Must(EtabsInstanceDiscovery.ParseMajorVersion("24.0.0") == 24 &&
                 EtabsInstanceDiscovery.ParseMajorVersion(@"C:\Program Files\Computers and Structures\ETABS 23\ETABSv1.dll") == 23 &&
                 EtabsInstanceDiscovery.ParseMajorVersion("ETABS Ultimate 22.5.0") == 22,
                "major version parser handles versions, paths, and titles");
            Must(EtabsInstanceDiscovery.ParseModelNameFromWindowTitle("ETABS 24.0.0 - TowerA_ULS.EDB") == "TowerA_ULS.EDB" &&
                 EtabsInstanceDiscovery.ParseModelNameFromWindowTitle(@"ETABS Ultimate 24.0.0 - C:\Models\COMBINED TOWER A-R3-LOWER BOUND.EDB") == "COMBINED TOWER A-R3-LOWER BOUND.EDB",
                "window title parser extracts .EDB filename (including spaces and full paths)");
            Must(EtabsInstanceDiscovery.CheckVersionClash(24, @"C:\ETABS 24\ETABSv1.dll", 23, 1234) != null &&
                 EtabsInstanceDiscovery.CheckVersionClash(24, @"C:\ETABS 24\ETABSv1.dll", 24, 1234) == null,
                "version clash detector flags 24 vs 23 and allows 24 vs 24");

            VerifyDialogButtons("ModelSwitcherDialog", () =>
            {
                var d = new ModelSwitcherDialog(2002, hostedInEtabs: false, skipInitialScan: true);
                d.LoadTargetsForTest([
                    new(1001, 24, "24.0.0", @"C:\ETABS 24", DateTime.UtcNow, @"C:\Models\A.EDB", "A.EDB", null),
                    new(2002, 24, "24.0.0", @"C:\ETABS 24", DateTime.UtcNow, @"C:\Models\B.EDB", "B.EDB", null),
                    new(3003, 23, "23.3.2", @"C:\ETABS 23", DateTime.UtcNow, "", "C.EDB", "Version clash")
                ]);
                return d;
            }, new Size(560, 340), "Refresh", "Switch to Offline Mode", "Connect", "Cancel");

            // ============================================================
            // 3. REPORT GENERATION, BRANDING & ZERO-WORD NATIVE DOCX CHECKS
            // ============================================================
            string tempDir = Path.Combine(Path.GetTempPath(), $"EtabsHelper_ParityCheck_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            try
            {
                byte[] tinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4z8AAAAMBAQDJ/pLvAAAAAElFTkSuQmCC");
                string logoFile = Path.Combine(tempDir, "logo.png");
                File.WriteAllBytes(logoFile, tinyPng);
                string brandFile = Path.Combine(tempDir, "branding.json");

                var b = new ReportBranding
                {
                    Company = "OptiStruct Consultancy\nStructural Division",
                    ProjectName = "Tower B Seismic Review",
                    ProjectRef = "STR-2026-09",
                    Revision = "R2",
                    Client = "Metro Infra Ltd",
                    DesignedBy = "A. Engineer",
                    DesignedByOrg = "OptiStruct",
                    CheckedBy = "B. Reviewer",
                    ApprovedBy = "C. Principal",
                    LogoWidthCm = 4.5,
                    ShowLogoInHeader = true,
                    RoundResults = true,
                    DecimalPlaces = 2,
                    TrimTrailingZeros = true,
                    PaperSize = "A3",
                    Landscape = false
                };
                b.SetLogoFromFile(logoFile);
                b.Save(brandFile);
                var reloaded = ReportBranding.Load(brandFile);
                Must(reloaded.Company.Contains("OptiStruct") && reloaded.Client == "Metro Infra Ltd" &&
                     reloaded.CheckedBy == "B. Reviewer" && reloaded.ApprovedBy == "C. Principal" &&
                     reloaded.PaperSize == "A3" && !reloaded.Landscape && reloaded.DecimalPlaces == 2 &&
                     reloaded.HasLogo && reloaded.TryGetLogoBytes() != null,
                    "ReportBranding round-trip persists company, logo PNG, client, engineers, paper and decimals");

                // SessionReportStore + Summary Filter (must NEVER drop FAIL / NOT CHECKED rows!)
                SessionReportStore.Clear();
                var dt = new DataTable("Story Drift Review");
                dt.Columns.Add("Story");
                dt.Columns.Add("Ratio", typeof(double));
                dt.Columns.Add("Status");
                for (int r = 1; r <= 24; r++)
                {
                    string st = r == 13 ? "FAIL" : r == 16 ? "NOT CHECKED" : "PASS";
                    dt.Rows.Add($"Story{r}", 0.001 * r, st);
                }
                var basisDt = new DataTable("Drift Basis");
                basisDt.Columns.Add("Parameter"); basisDt.Columns.Add("Value");
                basisDt.Rows.Add("Code", "IS 1893:2016 cl. 7.11.1.1");

                var cap = SessionReportStore.AddCapture(dt, basisDt, DateTimeOffset.UnixEpoch);
                SessionReportStore.SetSummary(cap.Digest, true);
                var drawing = ReportDrawing.Take(tinyPng, tinyPng, "Drift Profile", "Verified Plot", "drift.png", cap, true, DateTimeOffset.UnixEpoch);
                SessionReportStore.AddDrawing(drawing);
                Must(SessionReportStore.Count == 2 && !SessionReportStore.RemoveAt(0, out _),
                    "SessionReportStore stores capture + drawing and blocks removing parent before linked drawing");

                var (summaryRows, omittedRows) = ReportSummaryFilter.Apply(cap.Result.Rows, summaryMode: true);
                Must(omittedRows > 0 &&
                     summaryRows.Any(r => r[0] == "Story13" && r[2] == "FAIL") &&
                     summaryRows.Any(r => r[0] == "Story16" && r[2] == "NOT CHECKED"),
                    "Summary filter condenses intermediate PASS rows while retaining 100% of FAIL and NOT CHECKED rows");

                var header = reloaded.ToReportHeader();
                var modes = SessionReportStore.SnapshotSummaryModes();
                string htmlReport = HtmlReportGenerator.Build(DateTimeOffset.UnixEpoch, null, null, null, [],
                    "Seismic Checks", header, items: SessionReportStore.Snapshot(), summaryModes: modes);
                Must(htmlReport.Contains("size:297mm 420mm;mso-page-orientation:portrait") &&
                     htmlReport.Contains("Metro Infra Ltd") && htmlReport.Contains("B. Reviewer") &&
                     htmlReport.Contains("SUMMARY VIEW") && htmlReport.Contains("Story13") && htmlReport.Contains("Story16"),
                    "HtmlReportGenerator honors A3 Portrait, Client/Checked/Approved and Summary disclosure");

                // Native Word-free OOXML .docx verification
                byte[] docx = NativeDocxReportWriter.Build(DateTimeOffset.UnixEpoch, "Seismic Checks", header,
                    items: SessionReportStore.Snapshot(), summaryModes: modes, activeModelName: "TowerB.EDB");
                Must(docx.Length > 1500 && docx[0] == (byte)'P' && docx[1] == (byte)'K',
                    "NativeDocxReportWriter builds valid ZIP/OOXML .docx without Microsoft Word");

                using (var ms = new MemoryStream(docx))
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
                {
                    Must(zip.GetEntry("[Content_Types].xml") != null &&
                         zip.GetEntry("_rels/.rels") != null &&
                         zip.GetEntry("word/document.xml") != null &&
                         zip.GetEntry("word/header1.xml") != null &&
                         zip.GetEntry("word/footer1.xml") != null &&
                         zip.GetEntry("word/media/image1.png") != null &&
                         zip.GetEntry("word/media/image2.png") != null,
                        "OOXML .docx archive contains all required parts, header, footer, logo and drawing PNGs");

                    using var sr = new StreamReader(zip.GetEntry("word/document.xml")!.Open(), Encoding.UTF8);
                    string docXml = sr.ReadToEnd();
                    Must(docXml.Contains("w:pgSz w:w=\"16838\" w:h=\"23811\"") &&
                         docXml.Contains("Metro Infra Ltd") &&
                         docXml.Contains("B. Reviewer") &&
                         docXml.Contains("SUMMARY VIEW") &&
                         docXml.Contains("Story13") &&
                         docXml.Contains("Story16") &&
                         docXml.Contains(cap.Digest) &&
                         docXml.Contains("NOT FOR CONSTRUCTION"),
                        "OOXML word/document.xml has A3 Portrait pgSz, Title Block, Summary disclosure, FAIL/NOT CHECKED rows and SHA-256 provenance");
                }

                VerifyDialogButtons("TitleBlockSettingsForm", () => new TitleBlockSettingsForm(reloaded, brandFile), new Size(680, 580),
                    "Choose logo", "Save Title Block", "Cancel");
                VerifyDialogButtons("ReportComposerForm", () => new ReportComposerForm(null, "TowerB.EDB"), new Size(920, 600),
                    "Title Block", "Preview Report", "Export Word (.docx)", "Export PDF (.pdf)", "Export HTML", "Close");

                SessionReportStore.Clear();
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }

            Console.WriteLine($"PASS {checks} StructDesk parity gap checks (floor grouping, model switching, report composer & native DOCX).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
