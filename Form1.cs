using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using ETABSv1;
using EtabsWindAutomation;

namespace CSiNET8PluginExample1
{
    public partial class Form1 : Form
    {
        private cSapModel _sapModel;
        private cPluginCallback _pluginCallback;

        // ── Creators / helpers (lazily instantiated after _sapModel is set) ───
        private LoadPatternCreator    _patCreator;
        private LoadCaseCreator       _caseCreator;
        private LoadAssigner          _assigner;
        private LoadCombinationCreator _comboCreator;

        private TabPage _tabWind;
        private RichTextBox _rtbWindLog;

        private TabPage _tabMemberReleases;
        private TabPage _tabTallBuilding;
        private TabPage _tabReports;
        private Label _headerStatusPill;
        private ModelTablesTab _modelTables;
        private readonly TextBox _reportTitle = new() { Text = "ETABS Session Report", MaxLength = 150, Width = 380 };

        private TabPage _tabSlabs;
        private DataGridView _dgvSlabs;
        private ComboBox _cmbSlabFy;
        private NumericUpDown _numSlabCover;
        private ComboBox _cmbSlabBarMain;
        private ComboBox _cmbSlabBarDist;
        private Button _btnPushSelectedSlab;
        private Button _btnPushAllSlabs;
        private Label _lblSlabName;
        private Label _lblSlabThickness;
        private Label _lblSlabStatus;
        private Label _lblSlabMaterials;
        private Label _lblSlabTopSteel;
        private Label _lblSlabBottomSteel;
        private Label _lblSlabNotes;
        private readonly List<SlabData> _currentSlabs = new List<SlabData>();

        public Form1()
        {
            InitializeComponent();
            NormalizeExistingUiText();
            SetupIntegratedTabs();
            UiTheme.Apply(this);
            this.Size = new Size(1240, 790);
            this.FormClosing += Form1_FormClosing;
        }

        public void SetSapModel(ref cSapModel sapModel, ref cPluginCallback callback)
        {
            _sapModel      = sapModel;
            _pluginCallback = callback;

            _patCreator   = new LoadPatternCreator(_sapModel);
            _caseCreator  = new LoadCaseCreator(_sapModel);
            _assigner     = new LoadAssigner(_sapModel);
            _comboCreator = new LoadCombinationCreator(_sapModel);

            if (_headerStatusPill != null && _sapModel != null)
            {
                try
                {
                    string file = Path.GetFileName(_sapModel.GetModelFilename(true));
                    string units = _sapModel.GetPresentUnits().ToString();
                    _headerStatusPill.Text = $"Connected: {(string.IsNullOrWhiteSpace(file) ? "(Unsaved Model)" : file)}  •  {units}";
                    _headerStatusPill.BackColor = UiTheme.TealAction;
                    _headerStatusPill.ForeColor = Color.White;
                }
                catch { }
            }

            Log("Plugin connected to ETABS model.");
            Log($"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        }

        public void SelectTabByTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title) || mainTabs == null) return;
            foreach (TabPage page in mainTabs.TabPages)
            {
                if (page.Text.Contains(title, StringComparison.OrdinalIgnoreCase))
                {
                    mainTabs.SelectedTab = page;
                    break;
                }
            }
        }

        // ── Config tab: zone changed → update R hint ─────────────────────────
        private void OnZoneChanged()
        {
            // Log seismic summary preview in the log tab
            try
            {
                var cfg = BuildConfig();
                Log($"Zone updated → {SeismicHelper.GetSummary(cfg)}");
            }
            catch { }
        }

        private void OnSysChanged()
        {
            // Auto-fill the R text box when system changes
            double r = cbSys.SelectedIndex switch
            {
                0 => 3.0,   // RC OMRF
                1 => 5.0,   // RC SMRF
                2 => 4.0,   // RC SW + OMRF
                3 => 5.0,   // RC SW + SMRF
                4 => 3.0,   // Steel OMRF
                5 => 5.0,   // Steel SMRF
                6 => 4.0,   // Steel CBF
                7 => 1.5,   // URM
                _ => 3.0
            };
            txtR.Text = r.ToString("F1");
        }

        private void OnOccChanged()
        {
            double[] llLookup = { 2.0, 4.0, 4.0, 4.0, 5.0, 7.5, 12.0, 4.0, 4.0 };
            if (cbOcc.SelectedIndex >= 0 && cbOcc.SelectedIndex < llLookup.Length)
                txtLL.Text = llLookup[cbOcc.SelectedIndex].ToString("F1");
        }

        // ── Build BuildingConfig from form values ─────────────────────────────
        private BuildingConfig BuildConfig()
        {
            if (_sapModel.GetModelIsLocked())
                throw new InvalidOperationException("Review results and unlock the model manually.");
            static double Read(TextBox field, string label)
            {
                if (!double.TryParse(field.Text, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.CurrentCulture, out double value) ||
                    !double.IsFinite(value) || value < 0)
                    throw new ArgumentException($"Invalid {label}. Enter a finite nonnegative number.");
                return value;
            }
            double rVal = Read(txtR, "R");
            double dampPct = Read(txtDamp, "damping");
            if (rVal <= 0 || dampPct <= 0 || dampPct > 30 ||
                !int.TryParse(txtModes.Text, out int nModes) || nModes < 1)
                throw new ArgumentException("Check R, damping and mode count.");
            double ll = Read(txtLL, "floor live load");
            double sdl = Read(txtSDL, "SDL");
            double roofLL = Read(txtRoofLL, "roof live load");
            double clad = Read(txtCladding, "cladding load");
            double par = Read(txtParapet, "parapet load");

            SeismicZone zone = cbZone.SelectedIndex switch
            {
                0 => SeismicZone.II, 1 => SeismicZone.III,
                2 => SeismicZone.IV, 3 => SeismicZone.V,
                _ => SeismicZone.III
            };
            SiteClass soil = cbSoil.SelectedIndex switch
            {
                0 => SiteClass.Type_I_Hard, 1 => SiteClass.Type_II_Medium,
                2 => SiteClass.Type_III_Soft, _ => SiteClass.Type_II_Medium
            };
            ImportanceFactor imp = cbImp.SelectedIndex switch
            {
                0 => ImportanceFactor.Cat_III_Normal, 1 => ImportanceFactor.Cat_II_Important,
                2 => ImportanceFactor.Cat_I_Critical, _ => ImportanceFactor.Cat_III_Normal
            };
            StructuralSystem sys = cbSys.SelectedIndex switch
            {
                0 => StructuralSystem.RC_OMRF,           1 => StructuralSystem.RC_SMRF,
                2 => StructuralSystem.RC_ShearWall_OMRF, 3 => StructuralSystem.RC_ShearWall_SMRF,
                4 => StructuralSystem.Steel_OMRF,        5 => StructuralSystem.Steel_SMRF,
                6 => StructuralSystem.Steel_CBF,         7 => StructuralSystem.UnreinforcedMasonry,
                _ => StructuralSystem.RC_SMRF
            };

            return new BuildingConfig
            {
                Zone           = zone,
                SoilType       = soil,
                Importance     = imp,
                StructSystem   = sys,
                R              = rVal,
                DampingRatio   = dampPct / 100.0,
                NumberOfModes  = Math.Max(6, nModes),
                LiveLoad       = ll,
                SDL            = sdl,
                RoofLiveLoad   = roofLL,
                CladdingLoad_kNm = clad,
                ParapetLoad_kNm  = par,
                // Pattern names from the bottom row of the Config tab
                PatternDead    = string.IsNullOrWhiteSpace(txtPDead.Text) ? "DEAD" : txtPDead.Text.Trim(),
                PatternSDL     = string.IsNullOrWhiteSpace(txtPSDL.Text)  ? "SDL"  : txtPSDL.Text.Trim(),
                PatternLive    = string.IsNullOrWhiteSpace(txtPLive.Text) ? "LIVE" : txtPLive.Text.Trim(),
                PatternEQX     = string.IsNullOrWhiteSpace(txtPEQX.Text)  ? "EQX"  : txtPEQX.Text.Trim(),
                PatternEQY     = string.IsNullOrWhiteSpace(txtPEQY.Text)  ? "EQY"  : txtPEQY.Text.Trim(),
                CaseEQX        = string.IsNullOrWhiteSpace(txtPEQX.Text)  ? "EQX"  : txtPEQX.Text.Trim(),
                CaseEQY        = string.IsNullOrWhiteSpace(txtPEQY.Text)  ? "EQY"  : txtPEQY.Text.Trim(),
            };
        }

        // ── Load Setup steps ──────────────────────────────────────────────────
        private void RunStep1()
        {
            if (_sapModel == null) { LogError("Not connected to ETABS"); return; }
            mainTabs.SelectedTab = tabLoads;
            try
            {
                var cfg = BuildConfig();
                Log("\n" + _patCreator.CreateAllPatterns(cfg));
            }
            catch (Exception ex) { LogError($"Step 1 failed: {ex.Message}"); }
        }

        private void RunStep2()
        {
            if (_sapModel == null) { LogError("Not connected to ETABS"); return; }
            mainTabs.SelectedTab = tabLoads;
            try
            {
                var cfg = BuildConfig();
                Log("\n" + _caseCreator.CreateAllCases(cfg));
            }
            catch (Exception ex) { LogError($"Step 2 failed: {ex.Message}"); }
        }

        private void RunStep3()
        {
            if (_sapModel == null) { LogError("Not connected to ETABS"); return; }
            if (!ConfirmGravity()) return;
            mainTabs.SelectedTab = tabLoads;
            try
            {
                var cfg = BuildConfig();
                Log("\n" + _assigner.AssignAllLoads(cfg));
            }
            catch (Exception ex) { LogError($"Step 3 failed: {ex.Message}"); }
        }

        private void RunStep4()
        {
            if (_sapModel == null) { LogError("Not connected to ETABS"); return; }
            mainTabs.SelectedTab = tabLoads;
            try
            {
                var cfg = BuildConfig();
                Log("\n" + _comboCreator.CreateAllCombinations(cfg));
            }
            catch (Exception ex) { LogError($"Step 4 failed: {ex.Message}"); }
        }

        private void RunAllSteps()
        {
            if (_sapModel == null) { LogError("Not connected to ETABS"); return; }
            if (!ConfirmGravity()) return;
            mainTabs.SelectedTab = tabLoads;
            Log("\n══════════════════════════════════════════");
            Log($"  IS 875 + IS 1893:2016 Load Automation");
            Log($"  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            Log("══════════════════════════════════════════");
            try
            {
                var cfg = BuildConfig();
                _caseCreator.VerifySpectrum(cfg);
                Log("\n" + _patCreator.CreateAllPatterns(cfg));
                Log("\n" + _caseCreator.CreateAllCases(cfg));
                Log("\n" + _assigner.AssignAllLoads(cfg));
                Log("\n" + _comboCreator.CreateAllCombinations(cfg));
                Log("\n✔  All steps complete. Refresh ETABS view and verify.");
                Log("   IMPORTANT: Set Mass Source (Define > Mass Source) for seismic weight.");
                Log("   Apply IS 875 Part 3 wind pressures to WLX/WLY cases manually.");
            }
            catch (Exception ex)
            {
                LogError($"Run failed: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void NormalizeExistingUiText()
        {
            Text = "EtabsHelper";
            tabConfig.Text = "Building Configuration";
            tabLoads.Text = "Load Definition";

            cbSoil.Items.Clear();
            cbSoil.Items.AddRange(new[] { "I - Hard / Rock", "II - Medium", "III - Soft" });
            cbSoil.SelectedIndex = 1;

            cbImp.Items.Clear();
            cbImp.Items.AddRange(new[] { "1.0 - Normal", "1.2 - Important", "1.5 - Critical" });
            cbImp.SelectedIndex = 0;

            cbSys.Items.Clear();
            cbSys.Items.AddRange(new[]
            {
                "RC OMRF (R=3.0)", "RC SMRF IS 13920 (R=5.0)",
                "RC Shear Wall + OMRF (R=4.0)", "RC Shear Wall + SMRF (R=5.0)",
                "Steel OMRF (R=3.0)", "Steel SMRF (R=5.0)",
                "Steel CBF (R=4.0)", "Unreinforced Masonry (R=1.5)"
            });
            cbSys.SelectedIndex = 1;

            cbOcc.Items.Clear();
            cbOcc.Items.AddRange(new[]
            {
                "Residential (2.0 kN/sq.m)", "Office General (4.0 kN/sq.m)",
                "Office Lobby (4.0 kN/sq.m)", "Commercial/Retail (4.0 kN/sq.m)",
                "Assembly Hall (5.0 kN/sq.m)", "Storage Light (7.5 kN/sq.m)",
                "Storage Heavy (12.0 kN/sq.m)", "Corridor (4.0 kN/sq.m)",
                "Custom"
            });
            cbOcc.SelectedIndex = 1;

            btnStep1Patterns.Text = "1. Create Load Patterns";
            btnStep2Cases.Text = "2. Create Load Cases";
            btnStep3Assign.Text = "3. Assign Gravity Loads";
            btnStep4Combos.Text = "4. Create Load Combinations";
            btnRunAll.Text = "Run All Load Steps";
            rtbLog.Text = "Ready. Configure parameters, then run the required workflow.\r\n";
        }

        private void SetupIntegratedTabs()
        {
            SetupTallBuildingTab();
            SetupWindTab();
            SetupSlabTab();
            SetupMemberReleasesTab();
            SetupReportsTab();
            mainTabs.TabPages.Add(_tabTallBuilding);
            mainTabs.TabPages.Add(_tabWind);
            mainTabs.TabPages.Add(_tabSlabs);
            mainTabs.TabPages.Add(_tabMemberReleases);
            _modelTables = new ModelTablesTab(() => _sapModel ??
                throw new InvalidOperationException("Connect to ETABS first."));
            mainTabs.TabPages.Add(_modelTables);
            var reviews = new ReviewTab(() => _sapModel);
            mainTabs.TabPages.Add(reviews);
            mainTabs.TabPages.Add(_tabReports);
            var directory = new TabPage("Tools") { BackColor = UiTheme.Surface };
            mainTabs.TabPages.Insert(0, directory);

            // Top sleek dark-navy application header bar with quick-launch buttons
            Button Quick(string label, Action act)
            {
                var b = new Button { Text = label, UseMnemonic = false };
                b.Click += (_, _) => { try { act(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, label, MessageBoxButtons.OK, MessageBoxIcon.Warning); } };
                return b;
            }
            var appBanner = UiTheme.CreateHeaderBanner(
                "OptiStruct EtabsHelper",
                "Engineering Review Workspace  •  IS 16700:2023  |  IS 875:2015  |  IS 13920:2016  |  ACI 318-19  |  Eurocode 2 & 8",
                out _headerStatusPill,
                Quick("Shortening", () => { using var f = new AxialShorteningStudioForm(); f.ShowDialog(this); }),
                Quick("Confinement / Wall", () => { using var f = new ConfinementWallStudioForm(_sapModel); f.ShowDialog(this); }),
                Quick("IS 875 Wind", () => { using var f = new WindStudioForm(_sapModel); f.ShowDialog(this); }),
                Quick("Tall Building", () => { using var f = new TallBuildingStudioForm(_sapModel); f.ShowDialog(this); }));
            Controls.Add(appBanner);
            mainTabs.BringToFront();

            // Filter & category toolbar inside Tools dashboard
            var filterBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, BackColor = Color.White,
                Padding = new Padding(12, 8, 12, 8)
            };
            var search = new TextBox { PlaceholderText = "Search tools by name, code clause or function…", Width = 310, Margin = new Padding(0, 3, 12, 0) };
            string activeCat = "All";
            var catButtons = new List<Button>();
            var cards = new FlowLayoutPanel { AutoScroll = true, Dock = DockStyle.Fill, Padding = new Padding(10), BackColor = UiTheme.Surface };
            void ApplyCardFilter()
            {
                string q = search.Text.Trim();
                cards.SuspendLayout();
                foreach (Control card in cards.Controls)
                {
                    string meta = Convert.ToString(card.Tag) ?? "";
                    bool catMatch = activeCat == "All" || meta.StartsWith(activeCat, StringComparison.OrdinalIgnoreCase);
                    bool qMatch = q.Length == 0 || meta.Contains(q, StringComparison.OrdinalIgnoreCase);
                    card.Visible = catMatch && qMatch;
                }
                cards.ResumeLayout();
            }
            filterBar.Controls.Add(search);
            foreach (string cat in new[] { "All", "Seismic", "Loads", "Model Tools", "Detailing", "Advanced", "Reports" })
            {
                var cb = new Button
                {
                    Text = cat, AutoSize = true, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                    BackColor = cat == "All" ? UiTheme.PrimaryBlue : Color.White,
                    ForeColor = cat == "All" ? Color.White : UiTheme.Ink,
                    Padding = new Padding(8, 2, 8, 2), Margin = new Padding(3, 1, 3, 1)
                };
                cb.FlatAppearance.BorderColor = UiTheme.Border;
                cb.Click += (_, _) =>
                {
                    activeCat = cat;
                    foreach (var b in catButtons)
                    {
                        bool sel = b.Text == activeCat;
                        b.BackColor = sel ? UiTheme.PrimaryBlue : Color.White;
                        b.ForeColor = sel ? Color.White : UiTheme.Ink;
                    }
                    ApplyCardFilter();
                };
                catButtons.Add(cb);
                filterBar.Controls.Add(cb);
            }
            directory.Controls.AddRange([cards, filterBar]);
            void Go(TabPage tab) => mainTabs.SelectedTab = tab;
            void Open(Form form)
            {
                using (form) form.ShowDialog(this);
            }
            void Tool(string name, string scope, Action open)
            {
                string cat = name.StartsWith("00") || name.Contains("shortening", StringComparison.OrdinalIgnoreCase) || name.Contains("Construction")
                    ? "Advanced"
                    : name.StartsWith("01") || name.StartsWith("02") || name.StartsWith("03") || name.StartsWith("04") || name.StartsWith("05") || name.StartsWith("06") || name.StartsWith("07") || name.StartsWith("08") || name.StartsWith("09") || name.StartsWith("10") || name.StartsWith("11") || name.Contains("Diaphragm")
                        ? "Seismic"
                        : name.StartsWith("15") || name.StartsWith("16") ? "Detailing"
                        : name.Contains("Member") || name.Contains("Mesh") ? "Model Tools"
                        : name.Contains("Report") ? "Reports" : "Loads";
                Color accent = cat switch
                {
                    "Seismic" => UiTheme.TealAction,
                    "Detailing" => UiTheme.AmberAccent,
                    "Reports" or "Advanced" => UiTheme.PurpleAccent,
                    _ => UiTheme.PrimaryBlue
                };                var card = UiTheme.MakeToolCard(name, cat, scope, accent, () =>
                {
                    try { open(); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, name, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                });
                cards.Controls.Add(card);
            }
            Tool("00   Tall Building Design Suite", "IS 16700:2023, ACI 318-19 / ASCE 7-22 & Eurocode 2/8 checks: drift, torsion, P-Delta, modal, SCWB, RC members & shortening.", () => Open(new TallBuildingStudioForm(_sapModel)));
            Tool("01   Mass sources and loads", "Review source definitions, seismic inputs and static load setup.", () => Open(new SetupReviewForm(_sapModel, 1)));
            Tool("02   Stiffness modifiers", "IS 16700:2023, ACI 318-19 & Eurocode 2/8 frame/shell modifiers (ULS, SLS, Upper/Lower Bound) with double-cracking guard.", () => Open(new SetupReviewForm(_sapModel, 2)));
            Tool("03   Modal case", "Inspect Eigen and Ritz settings and mode counts.", () => Open(new SetupReviewForm(_sapModel, 3)));
            Tool("04   Modal participation", "Review modes and participation by direction and case.", () => Open(new SeismicReviewForm(_sapModel, 4)));
            Tool("05   Time period", "Compare analytical periods and empirical estimates.", () => Open(new SeismicReviewForm(_sapModel, 5)));
            Tool("06   Principal axes", "Sweep signed modal factors using CQC or SRSS and compare directions.", () =>
            {
                using var dialog = new PrincipalAxesForm(_sapModel);
                dialog.ShowDialog(this);
            });
            Tool("07   Response spectrum", "Review spectrum settings, cases and base shear ratios.", () => Open(new SetupReviewForm(_sapModel, 7)));
            Tool("08   Torsional response", "Review storey edge response by case, direction and step.", () => Open(new SeismicReviewForm(_sapModel, 8)));
            Tool("09   Drift and displacement", "Compare storey movements and drift ratios.", () => Open(new SeismicReviewForm(_sapModel, 9)));
            Tool("10   Base shear share", "Compare wall and column contributions.", () => Open(new SeismicReviewForm(_sapModel, 10)));
            Tool("11   Wall plan density", "Review wall geometry and directional density.", () => Open(new SeismicReviewForm(_sapModel, 11)));
            Tool("12   Static wind", "Enter design speeds by storey and calculate horizontal forces.", () => Open(new LoadStudiesForm(_sapModel, 12)));
            Tool("13   Load combinations", "Review directional sets, numbered factors, envelopes and scaled copies.", () => Open(new LoadStudiesForm(_sapModel, 13)));
            Tool("Wind • IS 875:2015 Design Studio", "Static Cl. 7.4.2, dynamic gust Cl. 10.2, auto Figs. 10-11 across-wind, IS 16700 accelerations, charts & ETABS push.", () => Open(new WindStudioForm(_sapModel)));
            Tool("Wind • JSON batch runner", "Legacy wind-settings.json batch automation and log.", () => Go(_tabWind));
            Tool("14   Loading diagrams", "Export wall and slab loads, openings, level frame loads and joint forces and moments to DXF or printable sheets.", ExportAreaLoadDiagrams);
            Tool("Equivalent loads and thickness", "Read gravity cases, review floor areas and compare storey loads.", () =>
            {
                using var dialog = new EquivalentLoadsForm(_sapModel);
                dialog.ShowDialog(this);
            });
            Tool("15   RC beam detailing", "Read design results, draft reinforcement, inspect sections and export plans.", () =>
            {
                using var form = new BeamPlanForm(_sapModel);
                form.ShowDialog(this);
            });
            Tool("16   Columns and wall boundaries", "Draft rectangular cages, review member forces and prepare schedules.", () =>
            {
                using var form = new ColumnScheduleForm(_sapModel);
                form.ShowDialog(this);
            });
            Tool("16B  IS 13920 Confinement & Wall BE", "Rect/circular column hoops, auto <=300 mm cross-ties, Cl. 7.5 capacity shear, Cl. 10.4 wall BE sizing & GDI+ cage.", () => Open(new ConfinementWallStudioForm(_sapModel)));
            Tool("16C  Grouped column & wall cages", "Share, split or regroup common column and wall confinement cages with JSON save/open.", () => Open(new GroupedConfinementForm(_sapModel)));
            Tool("16D  Grouped full wall assemblies", "Inspect multi-pier full wall assemblies, boundary zones and web reinforcement.", () => Open(new WallAssemblyGroupForm(_sapModel)));
            Tool("Foundation demands & SAFE handoff", "Extract live ETABS support reactions, screen isolated footings (IS 456 / ACI 318), and export SAFE 22 / Foundation Designer handoff packages.", () => Open(new FoundationHandoffForm(_sapModel)));
            Tool("Named mass sources", "Inspect, preview and write named ETABS mass sources with self-weight and pattern multipliers.", () => Open(new NamedMassSourceForm(_sapModel)));
            Tool("IS 16700 overall stability", "Review IS 16700 overturning, sliding and slenderness stability checks.", () => Open(new IsTallStabilityForm()));
            Tool("IS 16700 backstay transfer plan", "Review backstay upper/lower-bound stiffness transfer plans.", () => Open(new IsBackstayBoundPlanForm()));
            Tool("Construction sequence", "Build a calendar of pours, finishes and occupancy from storey levels.", () => Open(new LoadStudiesForm(_sapModel, 18)));
            Tool("Staged case and material plan", "Review exact groups, concrete ageing, creep/shrinkage, stage loads and paired cases; export only.", () => Open(new StagedConstructionPlanForm(_sapModel)));
            Tool("Differential shortening", "Compare post-cast joint movements across analysed construction stages.", () => Open(new LoadStudiesForm(_sapModel, 17)));
            Tool("Time-dependent axial shortening", "fib MC2010 & IS 456 AAEM elastic/creep/shrinkage shortening, column-wall tilt & camber presetting charts.", () => Open(new AxialShorteningStudioForm()));
            Tool("Diaphragm eccentricity", "Compare centres and eccentricities at each diaphragm.", () => Open(new SeismicReviewForm(_sapModel, 0)));
            Tool("Member selection and releases", "Filter frames, identify candidate secondary ends and create groups.", () => Go(_tabMemberReleases));
            Tool("Reports", "Arrange saved tables, model data and session results in HTML, Word or PDF.", () => Go(_tabReports));
            search.TextChanged += (_, _) => ApplyCardFilter();
            Go(directory);
        }

        private void SetupTallBuildingTab()
        {
            _tabTallBuilding = new TabPage("Tall Building Design") { Padding = new Padding(16), AutoScroll = true };

            var header = new Label
            {
                Text = "Multi-Jurisdiction Tall Concrete Building Design Automation Suite",
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 60, 110),
                Dock = DockStyle.Top,
                Height = 32
            };
            var sub = new Label
            {
                Text = "Strictly isolated design profiles — Indian (IS 16700:2023 / IS 1893:2016 / IS 13920:2016 / IS 456:2000), " +
                       "US (ACI 318-19 / ASCE 7-22 / TBI), and Eurocode (EN 1992-1-1 / EN 1998-1 DCM). Provisions are never mixed. " +
                       "Works read-only against live ETABS 24 models or offline with parametric inputs.",
                Dock = DockStyle.Top,
                Height = 46,
                ForeColor = Color.FromArgb(40, 62, 85)
            };

            Button MakeCard(string title, string desc, Color accent, Action onClick)
            {
                var btn = new Button
                {
                    Text = title + Environment.NewLine + desc,
                    UseMnemonic = false,
                    Size = new Size(340, 96),
                    Padding = new Padding(10),
                    Margin = new Padding(0, 8, 12, 8),
                    TextAlign = ContentAlignment.MiddleLeft,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.White,
                    ForeColor = accent
                };
                btn.FlatAppearance.BorderColor = accent;
                btn.Click += (_, _) =>
                {
                    try { onClick(); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                };
                return btn;
            }

            void OpenModifiers(string basis)
            {
                if (_sapModel == null)
                    throw new InvalidOperationException("Connect the plugin to an ETABS 24 model first to inspect or apply stiffness modifiers.");
                using var form = new SetupReviewForm(_sapModel, 2, basis);
                form.ShowDialog(this);
            }

            var studioRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 8, 0, 8) };
            studioRow.Controls.Add(MakeCard(
                "Indian Standards — IS 16700:2023 Suite",
                "IS 16700:2023 | IS 1893:2016 | IS 13920:2016 | IS 456:2000\nSlenderness H/B, T<=8s, 65% first-3 modes, Δmax/Δmin<=1.5, SCWB>=1.4, wall density >=2%, P-Delta.",
                Color.FromArgb(15, 76, 129),
                () => { using var f = new TallBuildingStudioForm(_sapModel, TallCodeJurisdiction.Indian_IS16700); f.ShowDialog(this); }));
            studioRow.Controls.Add(MakeCard(
                "US Standards — ACI 318-19 / ASCE 7-22 Suite",
                "ACI 318-19 Ch. 18 | ASCE 7-22 Ch. 12 | TBI\nCd*δxe/Ie drift, Δmax/Δavg Type 1a/1b torsion, θmax P-Delta, SCWB>=1.2, SMF confinement & SBE.",
                Color.FromArgb(24, 98, 62),
                () => { using var f = new TallBuildingStudioForm(_sapModel, TallCodeJurisdiction.US_ACI318_ASCE7); f.ShowDialog(this); }));
            studioRow.Controls.Add(MakeCard(
                "Eurocode — EN 1992-1-1 / EN 1998-1 DCM",
                "Eurocode 2 & Eurocode 8 (DCM)\nq*ν*dre damage drift, L/B<=4.0 regularity, θ<=0.10/0.20 P-Delta, SCWB>=1.3, νd<=0.65/0.40.",
                Color.FromArgb(106, 56, 134),
                () => { using var f = new TallBuildingStudioForm(_sapModel, TallCodeJurisdiction.Eurocode_EC2_EC8); f.ShowDialog(this); }));

            var modHeader = new Label
            {
                Text = "Direct Stiffness Modifier Assignment (Object or Section Property Mode + Double-Cracking Guard)",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 28,
                Padding = new Padding(0, 6, 0, 0)
            };
            var modRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 4, 0, 12) };
            modRow.Controls.Add(MakeCard("IS 16700:2023 Table 5 — Tall ULS", "Beam 0.35 | Col 0.70 | Wall 0.70 | Slab 0.25 (plus SLS & Table 6 0.50/0.15 bounds).", Color.FromArgb(15, 76, 129), () => OpenModifiers("Tall ULS")));
            modRow.Controls.Add(MakeCard("ACI 318-19 Table 6.6.3.1.1 — ULS", "Beam 0.35 | Col 0.70 | Cracked Wall 0.35 | Slab 0.25 (plus Uncracked, SLS & TBI bounds).", Color.FromArgb(24, 98, 62), () => OpenModifiers("ACI 318 ULS (Cracked Wall)")));
            modRow.Controls.Add(MakeCard("Eurocode 8 Cl. 4.3.1(7) — ULS", "0.50 flexural & shear stiffness for beams, columns, walls & slabs (plus EC2 SLS & bounds).", Color.FromArgb(106, 56, 134), () => OpenModifiers("Eurocode 8 ULS")));
            modRow.Controls.Add(MakeCard("IS 13920 Confinement & Wall BE", "Column hoops, <=300 mm cross-ties, Cl. 7.5 shear, Cl. 10.4 wall BE sizing & section drawing.", Color.FromArgb(148, 62, 24), () => { using var f = new ConfinementWallStudioForm(_sapModel); f.ShowDialog(this); }));
            modRow.Controls.Add(MakeCard("Axial Shortening & Camber Studio", "fib MC2010 / IS 456 elastic + creep + shrinkage shortening, tilt check & presetting schedule.", Color.FromArgb(28, 102, 118), () => { using var f = new AxialShorteningStudioForm(); f.ShowDialog(this); }));

            var scopeBox = new TextBox
            {
                Dock = DockStyle.Top,
                Height = 148,
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.FromArgb(248, 250, 252),
                Font = new Font("Segoe UI", 9f),
                Text = "Automated Verification Scope (14 Check Groups):\r\n" +
                       " 1. Building Slenderness (H/B) & Plan Aspect Ratio (L/B)          8. P-Delta Stability Coefficient (θ) & Amplification Factor\r\n" +
                       " 2. Modal Mass Participation (≥90% total, ≥65% first 3 IS)        9. Soft-Storey Lateral Stiffness Regularity (Ki / K_{i+1})\r\n" +
                       " 3. Fundamental Period Caps, Orthogonal Separation & Tθ Ratio    10. RC Beam Flexure, Shear & Steel Limits\r\n" +
                       " 4. Dynamic-to-Static Base Shear Scaling & Min VB/W              11. RC Column Axial Stress Cap, Biaxial P-M-M & Confinement\r\n" +
                       " 5. Overturning Stability FOS (Seismic & Wind) & Wall Density    12. Strong-Column / Weak-Beam Capacity Ratio (1.4 / 1.2 / 1.3)\r\n" +
                       " 6. Seismic Story Drift & Wind Story / Roof Deflection           13. RC Shear Wall Axial, In-Plane Shear & Boundary Element Trigger\r\n" +
                       " 7. Torsional Regularity (IS Δmax/Δmin vs ASCE/EC Δmax/Δavg)     14. Column Differential Axial Shortening Floor Tilt (≤ 1/500)"
            };

            _tabTallBuilding.Controls.Add(scopeBox);
            _tabTallBuilding.Controls.Add(modRow);
            _tabTallBuilding.Controls.Add(modHeader);
            _tabTallBuilding.Controls.Add(studioRow);
            _tabTallBuilding.Controls.Add(sub);
            _tabTallBuilding.Controls.Add(header);
        }

        private readonly TextBox _company=new(){AccessibleName="Company",Width=210};
        private readonly Label _logoName=new(){AutoSize=true,MaximumSize=new(210,40)};
        private ReportDrawing? _reportLogo;
        private readonly CheckBox _roundResults=new(){Text="Result decimals",AutoSize=true},_trimResults=new(){Text="Trim trailing zeros",Checked=true,AutoSize=true};
        private readonly NumericUpDown _reportPlaces=new(){AccessibleName="Decimal places",Minimum=0,Maximum=12,Value=3,Width=55};

        private void SetupReportsTab()
        {
            _tabReports = new TabPage("Reports") { Padding = new Padding(16), AutoScroll = true };
            static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(3, 6, 10, 6) };
            static Button ActionButton(string text, Action run)
            {
                var b = new Button { Text = text, AutoSize = true, UseMnemonic = false, Padding = new Padding(6, 2, 6, 2) };
                b.Click += (_, _) => run();
                return b;
            }
            static FlowLayoutPanel Row(params Control[] controls)
            {
                var panel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
                panel.Controls.AddRange(controls);
                return panel;
            }
            _tabReports.Controls.Add(_sections);
            _tabReports.Controls.Add(Row(Caption("Captured result + basis and drawings in report order"), ActionButton("Add reviewed drawing…",AddDrawing), ActionButton("Move up", () => MoveSection(-1)),
                ActionButton("Move down", () => MoveSection(1)), ActionButton("Remove", () => MoveSection(0))));
            _tabReports.Controls.Add(Row(Caption("Append"), _includeTables, _includeSlabs, _includeLogs));
            var logoButton=ActionButton("Choose logo…",()=>{
                using var dialog=new ReportDrawingForm(null){Text="Review company logo and source"};
                if(dialog.ShowDialog(this)==DialogResult.OK&&dialog.Drawing is {} logo){_reportLogo=logo;_logoName.Text=logo.Filename;}
            });
            _tabReports.Controls.Add(Row(Caption("Company"),_company,logoButton,_logoName,ActionButton("Remove logo",()=>{_reportLogo=null;_logoName.Text="";})));
            _tabReports.Controls.Add(Row(_roundResults,_reportPlaces,_trimResults,Caption("Applies to captured floating-point results only")));
            _tabReports.Controls.Add(Row(Caption("Document"), _reference, Caption("Revision"), _revision, Caption("Prepared by"), _author));
            _tabReports.Controls.Add(Row(Caption("Report title"), _reportTitle, Caption("Project"), _project));
            _tabReports.Controls.Add(Row(Caption("Choose Export → Add to report in a tool. Captured results and supplied basis stay together and unchanged until this session closes.")));
            _tabReports.Controls.Add(Row(Caption("Word and PDF require desktop Word. DXF includes uniform shell loads plus joint and level frame forces and moments.")));
            _tabReports.Controls.Add(Row(ActionButton("Export project report…", ExportSessionReport),
                ActionButton("Floor & wall loads (DXF / Print PDF)…", ExportAreaLoadDiagrams)));
        }

        private void ExportSessionReport()
        {
            using var dialog = new SaveFileDialog
            {
                Title = "Export ETABS session report",
                Filter = "HTML report (*.html)|*.html|Word document (*.docx)|*.docx|PDF report (*.pdf)|*.pdf",
                AddExtension = true,
                FileName = $"ETABS-Report-{DateTime.Now:yyyyMMdd-HHmm}"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                string extension = dialog.FilterIndex switch { 2 => ".docx", 3 => ".pdf", _ => ".html" };
                if (!Path.GetExtension(dialog.FileName).Equals(extension, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Use the {extension} extension for the selected file type.");

                var html = HtmlReportGenerator.Build(DateTimeOffset.Now,
                    _includeLogs.Checked ? rtbLog.Text : null, _includeLogs.Checked ? _rtbWindLog.Text : null,
                    _includeSlabs.Checked ? _currentSlabs : null, _includeTables.Checked ? _modelTables.ReadChecked() : [],
                    _reportTitle.Text, new ReportHeader(_project.Text, _reference.Text, _revision.Text, _author.Text,
                        _company.Text,_reportLogo,_roundResults.Checked?(int)_reportPlaces.Value:null,_trimResults.Checked),
                    items: _sections.Items.Cast<object>(), wordCompatible: extension!=".html");
                if (extension == ".html")
                    File.WriteAllText(dialog.FileName, html);
                else
                    WordReportExporter.Save(dialog.FileName, html, _sections.Items.OfType<ReportDrawing>().ToArray());
                MessageBox.Show(this, "Report saved.", "Reports", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not save the report.\r\n{ex.Message}",
                    "Reports", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        internal void ExportAreaLoadDiagrams()
        {
            if (_sapModel is null)
            {
                MessageBox.Show(this, "Connect the plugin to an ETABS model first.",
                    "Area Load Diagrams", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dialog = new SaveFileDialog
            {
                Title = "Export floor plans and wall elevations",
                Filter = "DXF drawing (*.dxf)|*.dxf|Printable sheets for Save as PDF (*.html)|*.html",
                AddExtension = true,
                FileName = "ETABS-Floor-Wall-Loads"
            };
            try
            {
                int n = 0;
                string[] patterns = [];
                if (_sapModel.LoadPatterns.GetNameList(ref n, ref patterns) != 0 || n < 0 || n > 0 && patterns?.Length != n)
                    throw new InvalidOperationException("Cannot verify load patterns.");
                HashSet<string>? selected = null;
                if (n > 1)
                {
                    using var picker = new Form
                    {
                        Text = "Loading diagrams • include patterns", StartPosition = FormStartPosition.CenterParent,
                        ClientSize = new Size(410, 380), MinimizeBox = false, MaximizeBox = false
                    };
                    var list = new CheckedListBox { CheckOnClick = true, Dock = DockStyle.Fill, HorizontalScrollbar = true };
                    foreach (string name in patterns.Order()) list.Items.Add(name, true);
                    var all = new Button { Text = "All" };
                    var none = new Button { Text = "None" };
                    var next = new Button { Text = "Continue", AutoSize = true, DialogResult = DialogResult.OK };
                    var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
                    void Toggle(bool value)
                    {
                        for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, value);
                    }
                    all.Click += (_, _) => Toggle(true);
                    none.Click += (_, _) => Toggle(false);
                    list.ItemCheck += (_, e) => next.Enabled = e.NewValue == CheckState.Checked || list.CheckedItems.Count > 1;
                    var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
                    buttons.Controls.AddRange([all, none, next, cancel]);
                    picker.Controls.Add(list);
                    picker.Controls.Add(buttons);
                    picker.CancelButton = cancel;
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    if (list.CheckedItems.Count < n)
                        selected = list.CheckedItems.Cast<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
                }
                var includeCad=MessageBox.Show(this,"Include a reviewed DXF architectural underlay for one exact floor plan?","Loading diagrams",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
                if(includeCad==DialogResult.Cancel)return;
                Func<IReadOnlyDictionary<double,IReadOnlyCollection<CadUnderlay.Point>>,CadUnderlay.Registration>? review=
                    includeCad==DialogResult.Yes?plans=>CadUnderlayForm.Review(this,plans):null;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                bool print = Path.GetExtension(dialog.FileName).Equals(".html", StringComparison.OrdinalIgnoreCase);
                if (!print && !Path.GetExtension(dialog.FileName).Equals(".dxf", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Select a .dxf drawing or .html print sheets.");
                var underlays=new Dictionary<double,PlanUnderlay>();
                var cad=new Dictionary<double,CadPreviewUnderlay>();
                var cadChoice=review!=null?DialogResult.No:MessageBox.Show(this,"Include a visual-only two-point DXF underlay preview (alignment NOT CHECKED)?", "CAD preview",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
                if(cadChoice==DialogResult.Cancel)return;
                if(cadChoice==DialogResult.Yes)
                {
                    var floors=GravityInventory.Floors(_sapModel).Select(f=>(f.Name,f.ElevationM)).ToArray();
                    do
                    {
                        using var picker=new CadPreviewUnderlayForm(floors);
                        if(picker.ShowDialog(this)!=DialogResult.OK)return;
                        var overlay=picker.Result??throw new InvalidOperationException("No CAD alignment selected.");
                        if(cad.ContainsKey(overlay.LevelMm))throw new InvalidOperationException("Choose a different storey for each CAD underlay.");
                        cad.Add(overlay.LevelMm,overlay);
                    }while(MessageBox.Show(this,"Add a DXF underlay for another storey?","CAD underlay",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes);
                }
                if(print && review==null)
                {
                    var choice=MessageBox.Show(this,"Include a calibrated architectural plan underlay in the print sheets?",
                        "Plan underlay",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
                    if(choice==DialogResult.Cancel)return;
                    if(choice==DialogResult.Yes)
                    {
                        var floors=GravityInventory.Floors(_sapModel).Select(f=>(f.Name,f.ElevationM)).ToArray();
                        do
                        {
                            using var picker=new PlanUnderlayForm(floors);
                            if(picker.ShowDialog(this)!=DialogResult.OK)return;
                            var overlay=picker.Result??throw new InvalidOperationException("No calibrated underlay selected.");
                            foreach(double level in picker.CopyLevels.Append(overlay.LevelMm))
                            {
                                if(underlays.ContainsKey(level)&&MessageBox.Show(this,"Replace the existing alignment for this level?",
                                    "Plan underlay",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.No)continue;
                                underlays[level]=overlay with{LevelMm=level};
                            }
                        }while(MessageBox.Show(this,"Add another plan underlay or PDF page?","Plan underlay",
                            MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes);
                    }
                }
                int omitted;
                string drawing = print ? FloorLoadDiagramExporter.BuildPrintSheets(_sapModel, out omitted, selected, underlays.Values.ToArray(), cad.Values.ToArray(), review)
                    : FloorLoadDiagramExporter.BuildDxf(_sapModel, out omitted, selected, cad.Values.ToArray(), review);
                File.WriteAllText(dialog.FileName, drawing, new System.Text.UTF8Encoding(false));
                string saved = print ? "Open the saved HTML in a browser and choose Print / Save as PDF." : "DXF saved.";
                MessageBox.Show(this,
                    $"{saved}\r\nUniform area loads, level frame loads and joint forces and moments. Omitted {omitted} unsupported areas. Review other loads in ETABS.",
                    "Area Load Diagrams", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not export the diagrams.\r\n{ex.Message}",
                    "Area Load Diagrams", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SetupMemberReleasesTab()
        {
            _tabMemberReleases = new TabPage("Member Selection & Releases");
            _tabMemberReleases.Padding = new Padding(16);
            var description = new Label
            {
                Text = "Filter frame objects by story and design type, select exact members, then preview and edit local-axis end releases.",
                Dock = DockStyle.Top,
                Height = 48,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var open = new Button
            {
                Text = "Open Member Selection & Releases",
                Size = new Size(280, 44),
                Location = new Point(16, 64)
            };
            open.Click += (s, e) =>
            {
                if (_sapModel is null)
                {
                    MessageBox.Show(this, "Connect the plugin to an ETABS model first.",
                        "Member Selection & Releases", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                using var tool = new MemberSelectionReleasesForm(_sapModel);
                tool.ShowDialog(this);
            };
            _tabMemberReleases.Controls.Add(open);
            _tabMemberReleases.Controls.Add(description);
        }

        private void SetupWindTab()
        {
            _tabWind = new TabPage("Wind Automation");
            _tabWind.Padding = new Padding(10);

            var topPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 104
            };

            var btnOpenWindStudio = new Button
            {
                Text = "Open IS 875 (Part 3):2015 Wind Design Studio (Interactive + Charts)",
                Location = new Point(10, 12),
                Size = new Size(430, 42),
                BackColor = Color.FromArgb(15, 76, 129),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.2f, FontStyle.Bold)
            };
            btnOpenWindStudio.Click += (s, e) =>
            {
                using var studio = new WindStudioForm(_sapModel);
                studio.ShowDialog(this);
            };

            var btnRunWind = new Button
            {
                Text = "Run JSON Batch Wind (wind-settings.json)",
                Location = new Point(454, 12),
                Size = new Size(275, 42)
            };
            btnRunWind.Click += (s, e) => RunWindAutomation();

            var lblSettings = new Label
            {
                Text = "Use Wind Design Studio for full IS 875:2015 / IS 16700 static, gust-factor, Figs. 10-11 across-wind, acceleration & chart workflows (live ETABS or offline).",
                Location = new Point(10, 64),
                AutoSize = true
            };

            topPanel.Controls.Add(btnOpenWindStudio);
            topPanel.Controls.Add(btnRunWind);
            topPanel.Controls.Add(lblSettings);

            _rtbWindLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 9f),
                ReadOnly = true,
                BackColor = Color.FromArgb(22, 27, 34),
                ForeColor = Color.FromArgb(201, 209, 217),
                Text = "Ready to run wind automation.\r\n"
            };

            _tabWind.Controls.Add(_rtbWindLog);
            _tabWind.Controls.Add(topPanel);
        }

        private void SetupSlabTab()
        {
            _tabSlabs = new TabPage("Slab Screening");
            _tabSlabs.Padding = new Padding(10);

            var rightPanel = new Panel
            {
                Dock = DockStyle.Right,
                Width = 370,
                Padding = new Padding(8)
            };

            var leftPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0, 0, 10, 0)
            };

            _dgvSlabs = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            _dgvSlabs.Columns.Add("Name", "Slab");
            _dgvSlabs.Columns.Add("Type", "Type");
            _dgvSlabs.Columns.Add("Dim", "Lx x Ly (mm)");
            _dgvSlabs.Columns.Add("Thickness", "D (mm)");
            _dgvSlabs.Columns.Add("Ast", "X Ast (mm2/m)");
            _dgvSlabs.Columns.Add("Bars", "X bars");
            _dgvSlabs.Columns.Add("Status", "Status");
            _dgvSlabs.SelectionChanged += (s, e) => SlabSelectionChanged();

            var slabActions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 6, 0, 2), WrapContents = true };
            var btnExtractSlabs = new Button
            {
                AutoSize = true,
                MinimumSize = new Size(160, 34),
                Text = "Extract & Screen Slabs",
                BackColor = UiTheme.PrimaryBlue,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            btnExtractSlabs.Click += (s, e) => ExtractAndDesignSlabs();
            var btnSlabReview = new Button { AutoSize = true, MinimumSize = new Size(150, 34), Text = "Slab Mat / Openings Review…" };
            btnSlabReview.Click += (s, e) =>
            {
                var selected = _dgvSlabs.SelectedRows.Count > 0 ? _dgvSlabs.SelectedRows[0].Tag as SlabData : null;
                using var review = new SlabMatReviewForm(selected);
                review.ShowDialog(this);
            };
            var btnCantileverSlab = new Button { AutoSize = true, MinimumSize = new Size(140, 34), Text = "Cantilever Slab…" };
            btnCantileverSlab.Click += (s, e) =>
            {
                var selected = _dgvSlabs.SelectedRows.Count > 0 ? _dgvSlabs.SelectedRows[0].Tag as SlabData : null;
                using var review = new SlabCantileverForm(selected);
                review.ShowDialog(this);
            };
            var btnFlatSlab = new Button { AutoSize = true, MinimumSize = new Size(150, 34), Text = "Flat Slab / Punching…" };
            btnFlatSlab.Click += (s, e) =>
            {
                var selected = _dgvSlabs.SelectedRows.Count > 0 ? _dgvSlabs.SelectedRows[0].Tag as SlabData : null;
                using var review = new SlabFlatStripForm(selected);
                review.ShowDialog(this);
            };
            var btnNativeStrips = new Button { AutoSize = true, MinimumSize = new Size(145, 34), Text = "Native Slab Strips…" };
            btnNativeStrips.Click += (s, e) =>
            {
                using var review = new SlabNativeStripForm(_sapModel);
                review.ShowDialog(this);
            };
            slabActions.Controls.AddRange([btnExtractSlabs, btnSlabReview, btnCantileverSlab, btnFlatSlab, btnNativeStrips]);
            leftPanel.Controls.Add(_dgvSlabs);
            leftPanel.Controls.Add(slabActions);





            BuildSlabSidePanel(rightPanel);

            _tabSlabs.Controls.Add(leftPanel);
            _tabSlabs.Controls.Add(rightPanel);
        }

        private void BuildSlabSidePanel(Panel panel)
        {
            var inputGroup = new GroupBox
            {
                Text = "Design Inputs",
                Dock = DockStyle.Top,
                Height = 155
            };

            _cmbSlabFy = MakeSideCombo(inputGroup, "Assumed steel fy:", 24,
                new[] { "Fe250 (250)", "Fe415 (415)", "Fe500 (500)", "Fe550 (550)" }, 2);
            _numSlabCover = MakeSideNumber(inputGroup, "Clear cover (mm):", 54, 20, 75, 20);
            _cmbSlabBarMain = MakeSideCombo(inputGroup, "Main bar dia:", 84,
                new[] { "8", "10", "12", "16", "20", "25" }, 1);
            _cmbSlabBarDist = MakeSideCombo(inputGroup, "Dist. bar dia:", 114,
                new[] { "8", "10", "12", "16", "20", "25" }, 0);

            void InvalidateScreening(object? sender, EventArgs args)
            {
                _currentSlabs.Clear();
                _dgvSlabs.Rows.Clear();
                ClearSlabDetails();
                _btnPushAllSlabs.Enabled = false;
            }
            _cmbSlabFy.SelectedIndexChanged += InvalidateScreening;
            _numSlabCover.ValueChanged += InvalidateScreening;
            _cmbSlabBarMain.SelectedIndexChanged += InvalidateScreening;
            _cmbSlabBarDist.SelectedIndexChanged += InvalidateScreening;

            var detailGroup = new GroupBox
            {
                Text = "Selected Slab",
                Dock = DockStyle.Fill,
                Padding = new Padding(8)
            };
            var detailScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };

            _lblSlabName = MakeDetailLabel("Select a slab", 6, true);
            _lblSlabThickness = MakeDetailLabel("Thickness: -", 40);
            _lblSlabStatus = MakeDetailLabel("Status: -", 68);
            _lblSlabMaterials = MakeDetailLabel("Materials: -", 96);
            _lblSlabTopSteel = MakeDetailLabel("Top steel: -", 138);
            _lblSlabBottomSteel = MakeDetailLabel("Bottom steel: -", 186);
            _lblSlabNotes = MakeDetailLabel("Notes: -", 234);
            _lblSlabNotes.Size = new Size(320, 100);

            var pushBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(0, 6, 0, 0)
            };

            _btnPushSelectedSlab = new Button
            {
                Text = "Apply Selected Thickness to ETABS…",
                Size = new Size(340, 34),
                Enabled = false,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, 6)
            };
            _btnPushSelectedSlab.Click += (s, e) => PushSelectedSlab();

            _btnPushAllSlabs = new Button
            {
                Text = "Apply All Eligible Increases to ETABS…",
                Size = new Size(340, 34),
                Enabled = false,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Margin = new Padding(0)
            };
            _btnPushAllSlabs.Click += (s, e) => PushAllSlabs();
            pushBar.Controls.AddRange([_btnPushSelectedSlab, _btnPushAllSlabs]);

            detailScroll.Controls.AddRange(new Control[]
            {
                _lblSlabName, _lblSlabThickness, _lblSlabStatus, _lblSlabMaterials,
                _lblSlabTopSteel, _lblSlabBottomSteel, _lblSlabNotes
            });
            detailGroup.Controls.Add(detailScroll);

            panel.Controls.Add(detailGroup);
            panel.Controls.Add(inputGroup);
            panel.Controls.Add(pushBar);
        }

        private ComboBox MakeSideCombo(GroupBox group, string text, int y, string[] items, int selectedIndex)
        {
            var label = new Label { Text = text, Location = new Point(12, y + 3), Size = new Size(135, 22) };
            var combo = new ComboBox
            {
                Location = new Point(155, y),
                Size = new Size(175, 24),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            combo.Items.AddRange(items);
            combo.SelectedIndex = selectedIndex;
            group.Controls.Add(label);
            group.Controls.Add(combo);
            return combo;
        }

        private NumericUpDown MakeSideNumber(GroupBox group, string text, int y, decimal min, decimal max, decimal value)
        {
            var label = new Label { Text = text, Location = new Point(12, y + 3), Size = new Size(135, 22) };
            var number = new NumericUpDown
            {
                Location = new Point(155, y),
                Size = new Size(175, 24),
                Minimum = min,
                Maximum = max,
                Value = value,
                DecimalPlaces = 0
            };
            group.Controls.Add(label);
            group.Controls.Add(number);
            return number;
        }

        private Label MakeDetailLabel(string text, int y, bool bold = false)
        {
            return new Label
            {
                Text = text,
                Location = new Point(14, y),
                Size = new Size(330, 42),
                Font = bold ? new Font("Segoe UI", 10f, FontStyle.Bold) : new Font("Segoe UI", 9f),
                AutoEllipsis = true
            };
        }

        private void RunWindAutomation()
        {
            if (_sapModel == null)
            {
                AppendWindLog("Not connected to ETABS.");
                return;
            }

            mainTabs.SelectedTab = _tabWind;
            try
            {
                if (MessageBox.Show("Apply configured wind forces, patterns, loads, modifiers and combinations? " +
                    "Verify settings and backup first. Reanalyse after changes.", "Wind automation",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
                    != DialogResult.Yes) return;
                AppendWindLog($"Running wind automation at {DateTime.Now:yyyy-MM-dd HH:mm:ss}...");
                WindPluginRunner.Run(_sapModel);

                var logPath = Path.Combine(AppContext.BaseDirectory, "wind-automation-log.txt");
                var logText = File.Exists(logPath)
                    ? File.ReadAllText(logPath)
                    : "Wind automation completed, but no log file was found.";

                _rtbWindLog.Text = logText;
                _rtbWindLog.ScrollToCaret();
                Log("\n" + logText);
            }
            catch (Exception ex)
            {
                WindPluginRunner.TryWriteFailureLog(ex);
                AppendWindLog("Wind automation failed: " + ex.Message);
                LogError("Wind automation failed: " + ex.Message);
            }
        }

        private void AppendWindLog(string message)
        {
            _rtbWindLog.AppendText(message + "\r\n");
            _rtbWindLog.ScrollToCaret();
        }

        private bool ConfirmGravity() => MessageBox.Show(
            "Replace SDL and live uniform loads on eligible floor slabs and SDL distributed loads on perimeter beams? " +
            "Confirm story levels, perimeter, patterns and backup first. Reanalyse after changes.",
            "Apply gravity loads", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        private bool ConfirmSlabs(int count) => MessageBox.Show(
            $"Apply {count} preliminary thickness increase(s)? Confirm independent engineering checks " +
            "and a backup. New thin-shell sections do not copy modifiers. Recheck properties and reanalyse.",
            "Apply slab sections", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        private void ExtractAndDesignSlabs()
        {
            if (_sapModel == null)
            {
                MessageBox.Show("ETABS model is not attached.", "Slab Designer");
                return;
            }

            double cover = (double)_numSlabCover.Value;
            if (!SlabScreeningInputs.TryParse(_cmbSlabFy.SelectedItem?.ToString(),
                _cmbSlabBarMain.SelectedItem?.ToString(), _cmbSlabBarDist.SelectedItem?.ToString(),
                cover, out double fy, out int main, out int distribution))
            {
                MessageBox.Show("Choose steel grade and both bar diameters; enter clear cover between 20 mm and 75 mm.", "Slab Screening");
                return;
            }

            mainTabs.SelectedTab = _tabSlabs;
            try
            {
                _btnPushAllSlabs.Enabled = false;
                _dgvSlabs.Rows.Clear();
                _currentSlabs.Clear();
                ClearSlabDetails();

                var extractor = new EtabsDataExtractor(_sapModel)
                {
                    UserFy = fy,
                    UserCover = cover,
                    UserBarDiaMain = main,
                    UserBarDiaDist = distribution,
                };

                _currentSlabs.AddRange(extractor.ExtractSlabs());

                foreach (var slab in _currentSlabs)
                {
                    SlabDesignEngine.DesignSlab(slab);

                    bool topGoverns = slab.Type == SlabType.Cantilever || slab.Ast_x_top > slab.Ast_x_bot;
                    double astDisplay = topGoverns ? slab.Ast_x_top : slab.Ast_x_bot;
                    string barsDisplay = topGoverns ? slab.Bars_x_top : slab.Bars_x_bot;

                    int rowIndex = _dgvSlabs.Rows.Add(
                        slab.Name,
                        slab.Type.ToString(),
                        $"{slab.Lx:F0} x {slab.Ly:F0}",
                        slab.Thickness > 0 ? slab.Thickness.ToString("F1") : "-",
                        slab.DesignStatus == "CANDIDATE" ? astDisplay.ToString("F0") : "-",
                        barsDisplay,
                        slab.DesignStatus);
                    _dgvSlabs.Rows[rowIndex].Tag = slab;
                }

                SlabSelectionChanged();
                _btnPushAllSlabs.Enabled = _currentSlabs.Exists(s => s.CanPush);

                if (_currentSlabs.Count == 0)
                {
                    MessageBox.Show("No slabs found in the ETABS model.", "Slab Designer");
                }
                else
                {
                    Log($"Preliminary slab screening: {_currentSlabs.Count} panel(s); review results before use.");
                }
            }
            catch (Exception ex)
            {
                LogError("Slab design failed: " + ex.Message);
                MessageBox.Show("Slab design failed:" + Environment.NewLine + ex.Message, "Slab Designer");
            }
        }

        private void SlabSelectionChanged()
        {
            if (_dgvSlabs.SelectedRows.Count == 0 ||
                _dgvSlabs.SelectedRows[0].Tag is not SlabData slab)
            {
                ClearSlabDetails();
                return;
            }

            _lblSlabName.Text = "Slab: " + slab.Name;
            _lblSlabThickness.Text = $"Model: {slab.ModelThickness:F1} mm; trial: {slab.Thickness:F1} mm";
            _lblSlabStatus.Text = "Status: " + slab.DesignStatus;
            _lblSlabMaterials.Text =
                $"fck={slab.Fck:F0} MPa, fy={slab.Fy:F0} MPa, cover={slab.Cover:F0} mm";
            _lblSlabTopSteel.Text = $"Top steel: X {slab.Bars_x_top}; Y {slab.Bars_y_top}";
            _lblSlabBottomSteel.Text = $"Bottom steel: X {slab.Bars_x_bot}; Y {slab.Bars_y_bot}";
            _lblSlabNotes.Text = "Notes: " + slab.Notes;
            _btnPushSelectedSlab.Enabled = slab.CanPush;
        }

        private void ClearSlabDetails()
        {
            _lblSlabName.Text = "Select a slab";
            _lblSlabThickness.Text = "Thickness: -";
            _lblSlabStatus.Text = "Status: -";
            _lblSlabMaterials.Text = "Materials: -";
            _lblSlabTopSteel.Text = "Top steel: -";
            _lblSlabBottomSteel.Text = "Bottom steel: -";
            _lblSlabNotes.Text = "Notes: -";
            _btnPushSelectedSlab.Enabled = false;
        }

        private void PushSelectedSlab()
        {
            if (_sapModel == null)
            {
                MessageBox.Show("ETABS model is not attached.", "Slab Designer");
                return;
            }

            if (_dgvSlabs.SelectedRows.Count == 0 ||
                _dgvSlabs.SelectedRows[0].Tag is not SlabData slab)
            {
                MessageBox.Show("Select a slab first.", "Slab Designer");
                return;
            }

            if (!slab.CanPush || !ConfirmSlabs(1)) return;
            new EtabsModelUpdater(_sapModel).PushOptimizedThickness(slab);
            RefreshSlabAssignments();
        }

        private void RefreshSlabAssignments()
        {
            foreach (DataGridViewRow row in _dgvSlabs.Rows)
                if (row.Tag is SlabData slab) row.Cells["Status"].Value = slab.DesignStatus;
            SlabSelectionChanged();
            _btnPushAllSlabs.Enabled = _currentSlabs.Exists(s => s.CanPush);
        }

        private void PushAllSlabs()
        {
            if (_sapModel == null)
            {
                MessageBox.Show("ETABS model is not attached.", "Slab Designer");
                return;
            }

            var eligible = _currentSlabs.FindAll(s => s.CanPush);
            if (eligible.Count == 0 || !ConfirmSlabs(eligible.Count)) return;
            var updater = new EtabsModelUpdater(_sapModel);
            int ok = 0;
            int fail = 0;
            var failures = new System.Text.StringBuilder();

            foreach (var slab in eligible)
            {
                var (success, message) = updater.PushOptimizedThicknessSilent(slab);
                if (success)
                {
                    ok++;
                }
                else
                {
                    fail++;
                    failures.AppendLine(message);
                }
            }

            updater.TryRefreshView();
            RefreshSlabAssignments();

            string summary = $"Applied {ok} increase(s); {_currentSlabs.Count - eligible.Count} ineligible panel(s) skipped.";
            if (fail > 0)
            {
                summary += Environment.NewLine + $"{fail} slab(s) failed:" +
                           Environment.NewLine + failures;
            }

            MessageBox.Show(summary,
                fail == 0 ? "Push Complete" : "Push Completed with Errors",
                MessageBoxButtons.OK,
                fail == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }



        // ── Logging helpers ───────────────────────────────────────────────────
        private void Log(string msg)
        {
            if (rtbLog.InvokeRequired)
                rtbLog.Invoke(new Action(() => Log(msg)));
            else
            {
                rtbLog.AppendText(msg + "\r\n");
                rtbLog.ScrollToCaret();
            }
        }

        private void LogError(string msg)
        {
            if (rtbLog.InvokeRequired)
                rtbLog.Invoke(new Action(() => LogError(msg)));
            else
            {
                int start = rtbLog.TextLength;
                rtbLog.AppendText("  ✘  " + msg + "\r\n");
                rtbLog.Select(start, msg.Length + 6);
                rtbLog.SelectionColor = Color.FromArgb(255, 100, 100);
                rtbLog.SelectionLength = 0;
                rtbLog.ScrollToCaret();
            }
        }

        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            try { _pluginCallback?.Finish(0); }
            catch { }
        }
    }
}
