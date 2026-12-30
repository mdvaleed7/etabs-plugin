using System.Drawing;
using System.Windows.Forms;
using CSiNET8PluginExample1;

internal static class ApplyUiChecks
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

        static Rectangle ClientBoundsRelativeToForm(Form form, Control c)
        {
            var pt = Point.Empty;
            for (Control? cur = c; cur != null && !ReferenceEquals(cur, form); cur = cur.Parent)
                pt.Offset(cur.Location);
            return new Rectangle(pt, c.Size);
        }

        void VerifyDialog(string name, Func<Form> create, Size testSize, params string[] requiredButtonSnippets)
        {
            using var form = create();
            form.Size = testSize;
            _ = form.Handle;
            foreach (var c in Tree(form)) _ = c.Handle;
            form.PerformLayout();
            foreach (var c in Tree(form)) c.PerformLayout();
            form.PerformLayout();

            var buttons = Tree(form).OfType<Button>().ToArray();
            foreach (var snippet in requiredButtonSnippets)
            {
                var match = buttons.FirstOrDefault(b => b.Text.Contains(snippet, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException($"FAIL {name}: missing button containing '{snippet}'. Found: {string.Join(" | ", buttons.Select(b => b.Text))}");
                var rect = ClientBoundsRelativeToForm(form, match);
                bool insideX = rect.Left >= 0 && rect.Right <= form.ClientSize.Width + 2;
                bool insideY = rect.Top >= 0 && rect.Bottom <= form.ClientSize.Height + 2;
                Must(match.Width > 20 && match.Height >= 22 && insideX && insideY,
                    $"{name} [{testSize.Width}x{testSize.Height}] button '{match.Text}' unclipped ({rect.Left},{rect.Top} {rect.Width}x{rect.Height} in {form.ClientSize.Width}x{form.ClientSize.Height})");
            }
        }

        // 1. MemberSelectionReleasesForm at MinimumSize(900, 580) — previously clipped at x=888+112=1000!
        VerifyDialog("MemberSelectionReleasesForm", () => new MemberSelectionReleasesForm(null!), new Size(900, 580),
            "Preview & Apply Releases", "Preview & Clear");

        // 2. SetupReviewForm (Stiffness Modifiers) at MinimumSize(960, 580) & standard(1080, 660)
        VerifyDialog("SetupReviewForm(Modifiers)", () => new SetupReviewForm(null!, 2), new Size(960, 580),
            "Apply preview to ETABS", "Clear preview", "Close");

        // 3. LoadStudiesForm (Combinations & Wind) at MinimumSize(960, 620)
        VerifyDialog("LoadStudiesForm(Combos)", () => new LoadStudiesForm(null!, 13), new Size(960, 620),
            "Apply combinations to ETABS", "Close");
        VerifyDialog("LoadStudiesForm(Wind)", () => new LoadStudiesForm(null!, 12), new Size(960, 620),
            "Read storey joints from ETABS", "Apply X & Y Wind Patterns to ETABS", "Close");

        // 4. WindStudioForm at standard(1100, 720) — verify header quick-jump & calculate buttons unclipped!
        VerifyDialog("WindStudioForm", () => new WindStudioForm(null), new Size(1100, 720),
            "Preview & Apply to ETABS", "Calculate Wind Loads");

        // 5. Dedicated ETABS write forms at MinimumSize
        VerifyDialog("NamedMassSourceForm", () => new NamedMassSourceForm(null!), new Size(820, 540),
            "Apply Reviewed Mass Source to ETABS", "Close");
        VerifyDialog("SeismicWriteForm", () => new SeismicWriteForm(null!), new Size(900, 580),
            "Apply Seismic Patterns & Cases to ETABS", "Close");
        VerifyDialog("NativeSeismicForm", () => new NativeSeismicForm(null!), new Size(900, 580),
            "Apply Native Seismic Patterns to ETABS", "Apply Existing Period Edits to ETABS", "Close");
        VerifyDialog("EccentricityWriteForm", () => new EccentricityWriteForm(null!), new Size(900, 580),
            "Apply Reviewed Overwrites to ETABS", "Close");
        VerifyDialog("StagedConstructionForm", () => new StagedConstructionForm(null!), new Size(900, 580),
            "Apply Elastic & Timed Cases to ETABS", "Close");
        VerifyDialog("StagedConstructionPlanForm", () => new StagedConstructionPlanForm(null!), new Size(980, 640),
            "Apply Reviewed Elastic Case to ETABS", "Close");
        VerifyDialog("StagedGeometryForm", () => new StagedGeometryForm(null!), new Size(820, 540),
            "Apply Geometry Modification to ETABS", "Restore Original Geometry in ETABS");
        VerifyDialog("StagedCombinationForm", () => new StagedCombinationForm(null!), new Size(820, 540),
            "Apply Reviewed -SEQ Copies to ETABS", "Close");
        VerifyDialog("TimeMaterialForm", () => new TimeMaterialForm(null!), new Size(820, 540),
            "Apply Material Settings to ETABS", "Close");

        VerifyDialog("ProjectSetupForm", () => new ProjectSetupForm(null), new Size(900, 560),
            "Read floors from ETABS", "Save", "Save as", "Open", "Close");
        AssignmentLiveChecks.SetupOffline(Must);
        VerifyDialog("InputChecklistForm", () => new InputChecklistForm(null!), new Size(900, 560),
            "Check model", "Choose setup file", "Export", "Close");
        AssignmentLiveChecks.ChecklistOffline(Must);
        VerifyDialog("OutputChecklistForm", () => new OutputChecklistForm(null!), new Size(900, 560),
            "Check model", "Choose setup file", "Export", "Close");
        AssignmentLiveChecks.OutputOffline(Must);
        VerifyDialog("TallComplianceForm", () => new TallComplianceForm(null!), new Size(900, 560),
            "Check model", "Choose setup file", "Export", "Close");
        VerifyDialog("DuctileChecklistForm", () => new DuctileChecklistForm(null!), new Size(900, 560),
            "Check model", "Choose setup file", "Export", "Close");
        AssignmentLiveChecks.ComplianceOffline(Must);
        VerifyDialog("UsTallForm", () => new UsTallForm(null!), new Size(900, 560),
            "Check model", "Export", "Close");
        AssignmentLiveChecks.AmericanOffline(Must);
        VerifyDialog("EuroTallForm", () => new EuroTallForm(null!), new Size(900, 560),
            "Check model", "Export", "Close");
        AssignmentLiveChecks.EurocodeOffline(Must);
        CodeActionChecks.Combinations(Must);
        VerifyDialog("CodeWindForm", () => new CodeWindForm(null!), new Size(960, 620),
            "Read storeys from ETABS", "Calculate", "Apply wind patterns to ETABS", "Export", "Close");
        CodeActionChecks.Wind(Must);
        CodeTallChecks.Wind(Must);
        CodeTallChecks.Site(Must);
        CodeTallChecks.Tunnel(Must);
        VerifyDialog("CodeDetailingForm", () => new CodeDetailingForm(null), new Size(900, 560), "Read from ETABS", "Check bars", "Export", "Close");
        CodeActionChecks.Detailing(Must);
        CodeTallChecks.Strength(Must);
        CodeTallChecks.Bending(Must);
        CodeTallChecks.Slender(Must);
        VerifyDialog("SteelMemberForm", () => new SteelMemberForm(null!), new Size(960, 600), "Read selected members", "Copy first row down", "Check strength", "Check deflection", "Export", "Close");
        // Shared theme: "&" stays, a disabled coloured button is readable, a note grows until it fits.
        using (var form = new Form { Width = 420, Height = 300 })
        {
            var blue = new Button { Text = "Save & close", Enabled = false }; var note = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 20, Text = string.Join(" ", Enumerable.Repeat("a long note & more", 12)) };
            form.Controls.AddRange([blue, note]); UiTheme.Apply(form); UiTheme.StylePrimaryButton(blue); form.CreateControl(); form.PerformLayout();
            Must(!blue.UseMnemonic && !note.UseMnemonic, "theme keeps the & sign in buttons and labels"); Must(blue.BackColor.GetBrightness() > .8f, "theme: a disabled blue button turns light even when it is coloured later");
            blue.Enabled = true; Must(blue.BackColor == UiTheme.PrimaryBlue, "theme: the button gets its colour back"); Must(note.Height > 40 && note.Height <= 150, $"theme: the note grew to {note.Height} px"); note.Text = "short"; Must(note.Height == 20, "theme: and shrinks again");
        }
        SteelChecks.Members(Must);

        // 6. Form1 Slab Screening tab at narrow 1024x680 — verify Push buttons are unclipped!
        using (var main = new Form1())
        {
            main.Size = new Size(1024, 680);
            main.SelectTabByTitle("Slab Screening");
            _ = main.Handle;
            foreach (var c in Tree(main)) _ = c.Handle;
            main.PerformLayout();
            foreach (var c in Tree(main)) c.PerformLayout();
            main.PerformLayout();
            var pushButtons = Tree(main).OfType<Button>().Where(b =>
                b.Text.Contains("Apply Selected Thickness to ETABS", StringComparison.OrdinalIgnoreCase) ||
                b.Text.Contains("Apply All Eligible Increases to ETABS", StringComparison.OrdinalIgnoreCase)).ToArray();
            Must(pushButtons.Length == 2, "Form1 Slab tab exposes both Apply Selected Thickness and Apply All Eligible Increases buttons");
            foreach (var b in pushButtons)
            {
                var r = ClientBoundsRelativeToForm(main, b);
                Must(b.Width > 60 && b.Height >= 24 && r.Right <= main.ClientSize.Width + 2 && r.Bottom <= main.ClientSize.Height + 2,
                    $"Form1 Slab button '{b.Text}' unclipped at 1024x680 ({r.Left},{r.Top} {r.Width}x{r.Height} in {main.ClientSize.Width}x{main.ClientSize.Height})");
            }
        }

        // 7. FoundationHandoffForm end-to-end offline benchmark & layout check
        using (var fnd = new FoundationHandoffForm(null))
        {
            fnd.Size = new Size(980, 640);
            _ = fnd.Handle;
            foreach (var c in Tree(fnd)) _ = c.Handle;
            fnd.PerformLayout();
            foreach (var c in Tree(fnd)) c.PerformLayout();
            var loadBtn = Tree(fnd).OfType<Button>().Single(b => b.Text.Contains("Load Biaxial Footing Benchmark", StringComparison.OrdinalIgnoreCase));
            var runBtn = Tree(fnd).OfType<Button>().Single(b => b.Text.Contains("Run Isolated Footing Screening", StringComparison.OrdinalIgnoreCase));
            var jsonBtn = Tree(fnd).OfType<Button>().Single(b => b.Text.Contains("Export SAFE / Foundation Designer JSON", StringComparison.OrdinalIgnoreCase));
            var csvBtn = Tree(fnd).OfType<Button>().Single(b => b.Text.Contains("Export Support Reactions CSV", StringComparison.OrdinalIgnoreCase));
            foreach (var b in new[] { jsonBtn, csvBtn })
            {
                var r = ClientBoundsRelativeToForm(fnd, b);
                Must(b.Width > 60 && b.Height >= 24 && r.Right <= fnd.ClientSize.Width + 2 && r.Bottom <= fnd.ClientSize.Height + 2,
                    $"FoundationHandoffForm bottom bar button '{b.Text}' unclipped at 980x640");
            }
            var tabs = Tree(fnd).OfType<TabControl>().Single();
            tabs.SelectedIndex = 1;
            fnd.PerformLayout();
            var rRun = ClientBoundsRelativeToForm(fnd, runBtn);
            Must(runBtn.Width > 60 && runBtn.Height >= 24 && rRun.Right <= fnd.ClientSize.Width + 2 && rRun.Bottom <= fnd.ClientSize.Height + 2,
                $"FoundationHandoffForm tab 2 button '{runBtn.Text}' unclipped at 980x640");
            var grid = Tree(fnd).OfType<DataGridView>().Last();
            var dt = grid.DataSource as System.Data.DataTable
                ?? throw new InvalidOperationException("FoundationHandoffForm screening DataSource is not populated.");
            Must(dt.Rows.Count >= 8, $"FoundationHandoffForm offline screening populated {dt.Rows.Count} check rows (including explicit NOT CHECKED items)");
            Must(dt.Rows.Cast<System.Data.DataRow>().Any(row => (row[0]?.ToString() ?? "").Contains("Flexible Raft") && (row[6]?.ToString() ?? "") == "NOT CHECKED"),
                "FoundationHandoffForm explicitly shows Flexible Raft as NOT CHECKED in screening grid");
            Must(loadBtn.Width > 60 && jsonBtn.Enabled && csvBtn.Enabled, "FoundationHandoffForm benchmark & export buttons enabled");
        }

        // Floors with two towers keep both diaphragms, unless the user names one; edited widths must not be ignored.
        var towers = new Dictionary<string, (string, double, double, EtabsWindAutomation.WindDiaphragmPart[])>
        {
            ["L9"] = ("A + B", 18, 26, [new("A", 0, 18, 0, 12, 9, 6), new("B", 0, 18, 20, 26, 9, 23)])
        };
        Must(WindStudioForm.SeparateDiaphragms(towers, "L9", "A + B", 18, 26)?.Length == 2, "Wind keeps two separate diaphragms");
        Must(WindStudioForm.SeparateDiaphragms(towers, "L9", "A", 18, 26) == null &&
             WindStudioForm.SeparateDiaphragms(towers, "L1", "A + B", 18, 26) == null, "Wind uses one diaphragm when one is named");
        bool refused = false;
        try { WindStudioForm.SeparateDiaphragms(towers, "L9", "A + B", 20, 26); } catch (InvalidDataException) { refused = true; }
        Must(refused, "Wind refuses edited widths on a two-diaphragm floor");

        Console.WriteLine($"Passed {checks} GUI Apply-button visibility & anti-clipping checks.");
        return 0;
    }
}
