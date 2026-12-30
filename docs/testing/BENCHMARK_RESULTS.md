# ETABS Helper — Engineering Benchmark, Offline & Live ETABS 24 Verification Results

**Verification Timestamp:** 2026-12-26 UTC  
**Environment:** Windows x64, `.NET SDK 8.0.422`, CSI **ETABS Ultimate 24.0.0** (`ETABSv1.dll` FileVersion `2.17.0.0`), CSI **SAFE 22** (`SAFE.exe` installed, disconnected), local `etabs` & `csi-safe` MCP servers.

## 1. Complete Build Matrix (Release Configuration)

| # | Project | Target | Warnings | Errors | Output Artifact |
|---:|---|---|---:|---:|---|
| 1 | `csietabsplugin.csproj` | `net8.0-windows` | 0 | 0 | `bin/Release/net8.0-windows/EtabsHelper.Plugin.dll` |
| 2 | `src/Launcher/Launcher.csproj` | `net8.0-windows` | 0 | 0 | `src/Launcher/bin/Release/net8.0-windows/EtabsHelper.dll` |
| 3 | `src/Etabs24Checks/Etabs24Checks.csproj` | `net8.0-windows` | 0 | 0 | `src/Etabs24Checks/bin/Release/net8.0-windows/Etabs24Checks.exe` |
| 4 | `src/EtabsWindAutomation.SmokeTests` | `net8.0-windows` | 0 | 0 | `EtabsWindAutomation.SmokeTests.exe` |
| 5 | `src/ReconstructedBeamChecks` | `net8.0` | 0 | 0 | `ReconstructedBeamChecks.exe` |
| 6 | `src/ReconstructedFloorChecks` | `net8.0` | 0 | 0 | `ReconstructedFloorChecks.exe` |
| 7 | `src/ReconstructedReportChecks` | `net8.0` | 0 | 0 | `ReconstructedReportChecks.exe` |
| 8 | `src/ReconstructedReportGuiBuild` | `net8.0-windows` | 0 | 0 | `ReconstructedReportGuiBuild.dll` |
| 9 | `src/Installer/EtabsHelperSetup.csproj` | `net8.0-windows` | 0 | 0 | `src/Installer/bin/Release/net8.0-windows/EtabsHelperSetup.dll` |
| 10 | `src/PluginFileInstaller/Installer.csproj` | `net8.0` (aligned from `net10.0`) | 0 | 0 | `src/PluginFileInstaller/bin/Release/net8.0/EtabsHelper-PluginSetup.dll` |

## 2. Automated Offline Verification Suites (11 / 11 PASS)

| # | Suite / Command | Assertions Executed | Result | Key Quantitative Benchmarks |
|---:|---|---|---:|---|
| 1 | `EtabsWindAutomation.SmokeTests.exe` | IS 875:2015 wind, IS/US/EC tall checks (`IS=48, US=40, EC=40`), IS 13920 confinement & wall BE, `fib MC2010` shortening, 9 diaphragm groups, 20 secondary-end guards, beam numbering, loading diagrams, slab & DPI fit | **PASS** | 50-yr `V_along = 3710.0 kN`, `V_across = 4124.6 kN`, `Mc` err `0.01%–0.11%`, 10-yr accel `0.199 m/s²`; 800 mm col `T12@100`, Wall BE `Lb = 1450 mm`, Col short `32.3 mm`, ResDiff `4.2 mm` |
| 2 | `Etabs24Checks --typed-offline` | Full/Quarter/Not Run/mixed/step-envelope/zero-drift & restore guards | **PASS** | Exact fail-closed rejection on malformed/truncated/stale records |
| 3 | `Etabs24Checks --structdesk-offline` | 86 seismic, stage, overwrite & BBS checks | **PASS** | 86 / 86 checks passed |
| 4 | `Etabs24Checks --hub-offline` | 44 Hub navigation, 8 categories, 48 unique routes, Dark/Light offscreen PNG renders (`1040×660`, `1360×860`), `StiffnessUiChecks` | **PASS** | 44 / 44 checks passed; `stiffness-dark-offscreen.png`, `home-Dark`, `seismic-Dark`, `seismic-Light` visually inspected |
| 5 | `Etabs24Checks --detail-report-offline` | Report provenance, HTML/DOCX/PDF shared-input integrity, beam numbering, per-end release preview, DXF guards | **PASS** | Zero XSS / provenance drift |
| 6 | `Etabs24Checks --mesh-offline` | 10 mesh checks (floor & wall openings, local U/V, no-Apply read-only GUI guard, archived 17-element witness) | **PASS** | 10 / 10 checks passed |
| 7 | `Etabs24Checks --foundation-offline` | 35 independent foundation benchmarks (`BM-F1..BM-F10`, see Section 3) | **PASS** | 35 / 35 checks passed |
| 8 | `Etabs24Checks --apply-ui-offline` | 40 GUI Apply-button visibility & anti-clipping assertions across **15 forms** at `MinimumSize` (`820×540`..`1024×680`) | **PASS** | 40 / 40 checks passed; **0 clipped Apply buttons** |
| 9 | `ReconstructedBeamChecks.exe` | 23 benchmark groups (>650 assertions: multilayer beams, mixed perimeter, full walls, grouped cages, ACI SCWB/col/dev, IS P-M ledger, BBS, grouped action import) | **PASS** | Bounded multilayer search `0.017 s` |
| 10 | `ReconstructedFloorChecks.exe` | 21 benchmark groups (>370 assertions: footprints, CAD underlays, signed drift/shear, mass source, spectrum iterations, staged authoring, IS 16700 stability/backstay/stiffness, 5 slab modules) | **PASS** | All 21 groups passed |
| 11 | `ReconstructedReportChecks.exe` | 6 benchmark groups (report capture provenance + slab/cantilever/flat-slab/opening export packages) | **PASS** | All 6 groups passed |
| Ref | `FoundationDesigner.Tests` (read-only ref repo `bd63074`) | 189 xUnit tests (`FoundationDesigner.Core`, `Drawing`, `Reporting`, `ETABS`) | **PASS** | 189 / 189 passed (`0 failed, 0 skipped`) |

## 3. Independent Foundation Engineering Benchmarks (`--foundation-offline`, 35/35 PASS)

| ID | Benchmark Case | Expected Value | Calculated Value | Diff / Residual | Tolerance | Status |
|---|---|---:|---:|---:|---:|---|
| `BM-F1` | Concentric 2.5×2.5 m footing (`Fz=950 kN`, `Df=1.5 m`, `γavg=21.5`) | `184.2500 kPa` | `184.2500 kPa` | `0.0000 kPa` (Gauss `< 1e-9`) | `1e-6 kPa` | **PASS** |
| `BM-F2` | Biaxial + base shear transfer (`Fx=40, Fy=-30, Mx=60, My=80`) | `Mx_base=105.0, My_base=140.0 kNm`; `q_max=270.33, q_min=82.17 kPa` | `105.0000, 140.0000`; `270.3300, 82.1700` | `0.0000` (Gauss `< 1e-9`) | `1e-6` | **PASS** |
| `BM-F3` | Partial soil contact / edge tension (`q_min < 0`) | `FAIL` (linear contact invalid) | `FAIL` | Exact | Exact | **PASS** |
| `BM-F4` | Net uplift reaction (`Fz = -120 kN`) | `FAIL` + Uplift warning | `FAIL` + Warning | Exact | Exact | **PASS** |
| `BM-F5` | Official IS 456:2000 Table 19 `τc` (`M20/0.15%`, `M25/0.25%`, `M30/0.50%`) | `0.2800`, `0.3600`, `0.5000 MPa` | `0.2800`, `0.3600`, `0.5000 MPa` | `0.0000 MPa` | `0.006 MPa` | **PASS** |
| `BM-F6` | IS 456:2000 flexure, 1-way & 2-way punching + `ks` symmetry (`0.3×0.9` vs `0.9×0.3`) | `PASS`; `Util(A) == Util(B)` (`0.5632`); Raft=`NOT CHECKED` | `PASS`; `0.5632 vs 0.5632`; Raft=`NOT CHECKED` | `< 1e-9` | `1e-9` | **PASS** |
| `BM-F7` | ACI 318-19 flexure + Table 22.5.5.1(c) `λs` 1-way + Table 22.6.5.2 `λs` punching | `PASS`; zero IS clauses mixed | `PASS`; `lam_s` applied; zero IS clauses | Exact | Exact | **PASS** |
| `BM-F8` | Sliding & overturning stability (`H=0 -> NOT APPLICABLE`; `FOS<1.5 -> FAIL`) | `NOT APPLICABLE` / `FAIL` | `NOT APPLICABLE` / `FAIL` | Exact | Exact | **PASS** |
| `BM-F9` | Missing SLS, missing ULS, or unconfirmed Gross SBC | `NOT CHECKED` (never `PASS`) | `NOT CHECKED` | Exact | Exact | **PASS** |
| `BM-F10` | SAFE 22 / Foundation Designer JSON (`SchemaVersion=1`) + CSV handoff | `FlexibleRaftSoilSolver=NOT_CHECKED`, `UpliftFlag=true` | Exact schema & flags | Exact | Exact | **PASS** |

## 4. Live Read-Only ETABS 24 Validation vs Independent ETABS MCP (`PID 32120`)

**Target Model (strictly read-only, zero mutations verified):** `building-02.mcp-copy.EDB` (`ETABS Ultimate 24.0.0`, `Units = kN_m_C`, `Locked = true`). Model identity, units, and lock state verified identically before and after execution.

| Verification Check | ETABS Helper Native C# (`Etabs24Checks 32120 --results`) | Independent ETABS MCP Server (`etabs`) | Comparison / Tolerance | Status |
|---|---|---|---|---|
| **Storey Geometry** | `3 levels, 60 m² reported`; `top 9 m` | `3 stories: Story1=3m, Story2=6m, Story3=9m, base=0m` | Exact match | **PASS** |
| **Load Patterns & Cases** | `4 linear cases`; `5 / 5 finished` | `4 patterns (Dead, Live, HX, ~LLRF)`; `5 Finished cases` | Exact match | **PASS** |
| **Mass Source** | `1 records, 11 fields` | Present in locked model | Exact read | **PASS** |
| **Gravity Balance (`Dead`)** | `sum signed weight 691.5 kN, upward FZ 691.5 kN, difference 0 kN` | `Story1 Bot P = 691.5 kN`, `Base Reactions FZ = 691.500 kN` | **0.000 kN (0.000%)** (after fixing `AnalysisTables.VerticalForces` sign!) | **PASS** |
| **Foundation Support Reactions (`Dead`)** | `4 supports, 4 vectors; sum Fz(Dead) = 691.50 kN vs BaseReact = 691.50 kN` | `etabs_get_base_reactions`: `FZ = 691.4999999999992 kN` | **0.000 kN (0.000%)** | **PASS** |
| **Joint Displacements & Story Drifts** | `Displacements: 190 rows, 13 cols`; `Drifts: 42 rows, 12 cols` | `etabs_get_story_drifts`: verified (`Dead` drifts `< 1e-18`) | Exact readback | **PASS** |
| **Frame Inventory & Releases Read** | `24 frames` | `inventories.frames.count = 24` | Exact match | **PASS** |
| **Loading Diagram DXF Export** | `9,544 DXF characters, 0 omitted areas` | `inventories.areas.count = 3 (F1, F2, F3)` | Complete valid DXF (`EOF`) | **PASS** |
| **Modal Output Selection Guard** | `FAIL: Modal case must be exact, Finished and selected: Modal` (deliberate read-only guard: `Modal` is Finished but unselected in `Results.Setup`!) | `etabs_get_modal_results(modal_case="Modal")`: `9 modes, T1=0.2981 s, T2=0.2858 s, T3=0.2309 s, cum_UX=100%, cum_UY=100%` | **Fail-Closed Guard Verified** (plugin refuses to mutate output setup in read-only mode) | **GUARD VERIFIED** |
| **Live Model-Write Round Trips (Apply buttons)** | Wind, member releases, stiffness modifiers, load combinations and mass source written and solved on scratch models (sections 5 to 7) | — | Seismic, eccentricity, static storey wind and staged windows not yet written live | **PARTIAL — rest VALIDATION PENDING** |
| **Native ETABS Tools-Menu Interactive Launch** | `cPlugin.Main` & `Info` compiled + STA/callback tested | — | Requires interactive ETABS 24 Tools-menu registration test | **VALIDATION PENDING** |
| **Live CSI SAFE 22 Handoff Import** | `SAFEv1.dll` reflection verified; SAFE 22 installed (`SAFE.exe`), currently disconnected | `safe_get_status`: `connected=false` | Requires live SAFE 22 session with disposable `.FDB` | **VALIDATION PENDING** |

## 5. Live wind write and solve, ETABS 24.0.0 (29 Dec 2026)

`Etabs24Checks.exe --wind-live` built scratch models (six 4 m storeys, 6 m bays), read them through `WindStudioForm`, wrote eight patterns and eight Cl. 10.4 combinations with `EtabsLoadApplier.ApplyStudio`, solved, and compared base shear, overturning, torsion about the origin, combinations and every storey shear. Tolerance 0.1%.

| Model | Loads written as | Wind X along: calculated / ETABS (kN) | Overturning (kNm) |
|---|---|---|---|
| One 18 x 12 m block, rigid diaphragm | Diaphragm User Loads | 385.43 / 385.43 | 5468.90 / 5468.88 |
| Same block | Equal joint loads | 385.43 / 385.43 | 5468.90 / 5468.90 |
| Two blocks, 8 m gap, separate diaphragms | Diaphragm User Loads, split by block | 547.59 / 547.60 | 7758.25 / 7758.26 |

Three faults were found and corrected. The writer looked for an Auto Load column that ETABS 24 does not have, so native diaphragm loads always fell back to one joint per storey. Two separate diaphragms on a storey were treated as one. A storey with no diaphragm put its whole force on one joint 3 m off centre, 21% low in torsion; the writer now refuses that before writing anything. The solver had to run inside the ETABS process: with the separate process, `RunAnalysis` returned 0 on this PC without solving.

This checks that ETABS receives the calculated loads. It does not verify the IS 875 calculation itself; see the offline wind checks.

## 6. Live member releases and stiffness modifiers, ETABS 24.0.0 (29 Dec 2026)

`Etabs24Checks.exe --assign-live` presses the real buttons of both windows, including their confirmation boxes, on scratch models. It reads the assignments back, solves, and compares with beam theory at 0.1%. The expected factors are typed in the check from ACI 318-19 Table 6.6.3.1.1(a) and EN 1998-1 4.3.1(7), not read from the plugin.

| Check | Calculated | ETABS |
|---|---|---|
| 6 m beam, 10 kN/m, M2 and M3 released both ends: midspan moment | 45.00 kNm | 45.00 kNm |
| Same beam, I end M3 released: J end moment (with shear flexibility) | -44.78 kNm | -44.78 kNm |
| Same beam after Clear: end moment | -30.00 kNm | -30.00 kNm |
| 6 m cantilever beam, 0.35 I (ACI, object level): tip deflection under 1,000 kN | 2,198.13 mm | 2,198.13 mm |
| 4 m column, 0.70 I (ACI, object level): sway under 1,000 kN | 95.13 mm | 95.13 mm |
| Wall 0.35 and slab 0.25 (ACI, object level): bending movement against the unreduced model | x 1/0.35, x 1/0.25 | the same |
| Eurocode 8 at section level: beam, column, wall and slab bending | x 2 | x 2 |

Refusals confirmed: an unstable release pattern, a locked model, and object factors on top of reduced section factors. Mass and weight factors were kept, and unselected members were not changed.

One fault was found and corrected. ETABS 24 clears the selection on every `GetTableForDisplayArray` call. The stiffness window makes such a call during its preview, so in its default *Selected objects only* mode it found 1 of 4 selected objects and Apply then stopped with "changed after preview". Nothing wrong was written. `KeepSelection` now puts the selection back after each of the plugin's table reads.

Not covered: reviewed exact IS factors, the storey filter, the secondary beam finder, and brace or advanced local axes. Wall in-plane movement was compared only for Eurocode 8, where all in-plane factors are equal.

## 7. Live load combinations and mass source, ETABS 24.0.0 (29 Dec 2026)

`Etabs24Checks.exe --loads-live` presses the real buttons of `LoadStudiesForm` (step 13), the mass source page of `SetupReviewForm`, and `NamedMassSourceForm`. The model is one 4 m column with a different load in every pattern, so every combination has its own base reaction and every mass source its own period. Expected factors are typed in the check from IS 456 Table 18 and the 100/30 rule, not read from the plugin. 50 of 50 checks passed, in a new ETABS and again in one already open.

| Check | Calculated | ETABS |
|---|---|---|
| Design combinations with the expected base reaction | 37 | 37 |
| Service combinations with the expected base reaction | 25 | 25 |
| Design envelope, vertical, largest and smallest | 339.00 and 158.40 kN | 339.00 and 158.40 kN |
| Service envelope, vertical, largest and smallest | 226.00 and 176.00 kN | 226.00 and 176.00 kN |
| Older fixed list (`LoadCombinationCreator`), both envelopes also checked | 32 | 32 |
| Mass source editor, Dead + SDL + 0.25 Live: mass at top, period | 17.39 t, 214.30 ms | 17.39 t, 214.30 ms |
| New named source as default, 0.50 Live: mass at top, period | 18.66 t, 222.02 ms | 18.66 t, 222.02 ms |
| First source edited to 0.30 Live: mass at top, period | 17.64 t, 215.87 ms | 17.64 t, 215.87 ms |

Refusals confirmed: a locked model in all three windows, combination names already in use, element mass together with a pattern that has self-weight, and the simple editor on a model with two mass sources. No plugin fault was found.

ETABS reports zero joint mass for a source that no load case uses, so an edited source must be put in use before its mass can be checked.

Not covered: response spectrum cases and scaled design copies in combinations, the 0.8 service option, Edit factors, Concrete strength selection, added mass, element mass, lateral offsets of the mass, and the older list's own button (the check called the code behind it).

## 8. Live seismic, eccentricity and static storey wind, ETABS 24.0.0 (29 Dec 2026)

`Etabs24Checks.exe --seismic-live` presses the real buttons of `SeismicWriteForm`, `NativeSeismicForm`, `EccentricityWriteForm` and `LoadStudiesForm` (step 12) on a symmetric two-storey 6 m bay with rigid floors. Zone, spectrum, minimum shear and eccentricity values are typed in the check from IS 1893 (Part 1):2016, and wind pressure from IS 875 (Part 3):2015. 76 of 76 checks passed. Each case below was also checked for cross shear and overturning.

| Check | Calculated | ETABS |
|---|---|---|
| Typed floor forces, zone III, hard soil, T 0.5 s: base shear | 19.20 kN | 19.20 kN |
| Same, 1.5e + 0.05b and e - 0.05b: torsion about the origin | 34.56 and 51.84 kNm | 34.56 and 51.84 kNm |
| Same, T 2.5 s, held at the 1.1% minimum | 5.50 kN | 5.50 kN |
| New native pattern copied from a template: base shear, torsion | 15.86 kN, 52.35 kNm | 15.86 kN, 52.35 kNm |
| New native pattern with Z, I, T and eccentricity changed | 22.31 kN, 53.54 kNm | 22.31 kN, 53.54 kNm |
| Automatic period changed to 1.36 s | 9.33 kN | 9.33 kN |
| Floor eccentricities of 0.5 and 0.9 m on one pattern: torsion | 60.27 kNm | 60.27 kNm |
| Storey wind X and Y: base shear | 34.15 and 49.32 kN | 34.15 and 49.32 kN |

Refusals confirmed: one joint for two floors, semi-rigid diaphragms, names already in use, a period on an automatic template, changing an automatic period without the tick box, and a negative eccentricity.

Faults found and corrected:
- **`NativeSeismicForm` could never create a pattern in ETABS 24.** It set `AutoLoad` in *Load Pattern Definitions*, which ETABS marks as not importable. It now adds a row to the IS 1893 table, which ETABS accepts.
- Two floors with the same or a blank joint gave "An item with the same key has already been added". The window now says what to correct.
- After saving a model over itself, ETABS reports the `.$et` copy as the open file. `ReportSource.ModelFile` now returns the `.EDB` beside it.

Not covered: the size of the eccentricity effect in a response spectrum case (its table was only read back), semi-rigid diaphragms, more than one diaphragm on a floor, and spectrum scaling.

## 9. Live staged construction, ETABS 24.0.0 (29 Dec 2026)

`Etabs24Checks.exe --staged-live` uses one column of two 4 m storeys. A storey added later starts level, so its joint misses the earlier shortening. All checks passed.

| Check | Calculated | ETABS |
|---|---|---|
| Staged, elastic: first and second floor at the end | 638.89 and 481.48 um | 638.89 and 481.48 um |
| Same load in one step (dead only): second floor | 814.81 um | 814.81 um |
| Timed case before any time-dependent material is set | same as elastic | same as elastic |
| `-SEQ` combination: base reaction, finished building and first stage | 3150 and 2175 kN | 3150 and 2175 kN |
| Reviewed plan writer, own weight: first and second floor | 20.00 and 20.00 um | 20.00 and 20.00 um |

Faults found and corrected:
- **The reviewed plan writer rejected every valid case.** It expected two minimum-step counts that do not apply when results are saved at the end of each stage; ETABS returns 0. All other fields are still compared.
- **ETABS 24.0.0 moves joints by the wrong case in `ModifyUndeformedGeometry`.** Whatever case and stage were given, it used the self-weight case with its sign reversed. `StagedGeometryForm` reported success. It now compares the movement with the selected case, puts the original geometry back if they differ, and says so. The tool is therefore not usable in this ETABS version.
- `-SEQ` combinations report the maximum and minimum over every stage, including the unfinished building. The window now says this.

Not covered: the size of creep and shrinkage (only that shortening increases and the reaction does not change), walls and slabs in stages, P-Delta, sequence generation, and the two file dialogs of the plan window (the writer behind the button was called directly).

## 10. Project setup page, ETABS 24.0.0 (29 Dec 2026)

*Model Tools > Project setup* records project data, design basis, modelling rules, load decisions, floor grades and special loads in `<model>.setup.json` beside the model. It reads storeys on request and never writes to ETABS. An item closes only with a valid value; starting values stay Open until someone confirms them; undecided items are left blank.

`--apply-ui-offline` checks the rules, file handling and page. `--setup-live` presses the real buttons: storeys of 4.5, 3.3 and 3.3 m read as metres from a model shown in millimetres (11.1 m in total), the model file, units and lock did not change, a second model in the folder opened the same file, and only a storey whose height changed needed checking again.

Not covered: the Open and Save as dialogs, models with several towers.

## 11. Input checklist, ETABS 24.0.0 (29 Dec 2026)

*Model Tools > Input checklist* compares the open model with its project setup file and marks each item PASS, FAIL or NOT CHECKED. It only reads. PASS means the model matches the agreed value, not that the value meets a code. An item that is open, not needed, undecided, unreadable or not stored by ETABS is NOT CHECKED, with the reason.

`--apply-ui-offline` checks every rule on a matching model, then with one fault at a time, then with missing evidence. `--checklist-live` builds a small model: every readable item passes with the model shown in kN-m, N-mm and kip-ft, 11 faults made in ETABS are all found, five untouched items still pass, and the selection, units, lock and model file do not change.

ETABS behaviour found on the way: `FrameObj.GetMaterialOverwrite` returns 1 for every frame when no frame has an overwrite, so overwrites are read from the tables; `Diaphragm.SetDiaphragm` returns 1 on an existing diaphragm although it changes it.

Section 13 adds the items that were always NOT CHECKED here. Limits: bar strengths and covers from beams and columns only; wall in-plane compares F11 and F22, not F12; a wall that matches the retaining wall factor instead is left NOT CHECKED.

Not covered live: models with several towers, large models, the file dialogs and the export.

## 12. Output checklist, ETABS 24.0.0 (29 Dec 2026)

*Model Tools > Output checklist* reads the results of a solved ULS or SLS model and marks each item PASS, FAIL or NOT CHECKED. It never runs the analysis or changes the model. The engineer picks the cases; only usual names (101, Modal, SPECX, EQX, WX and so on) are filled in.

| Item | Limit | Model |
|---|---|---|
| Largest vertical deflection, gravity combination | agreed in the project setup | SLS |
| First three translational modes, each direction | at least 65 %, IS 1893 (Part 1):2016 Table 6 (vii), Amendment 2 | ULS |
| Mass in all modes | at least 90 %, 7.7.5.2 | ULS |
| Difference between the two sideways periods | at least 10 %, zones IV and V, Table 6 (vii) | ULS |
| Terrace movement at four corners | height / agreed number | ULS earthquake, SLS wind |
| Twist at terrace, largest / smallest | 1.5, Table 5 (i); Amendment 2 writes the steps as 1.2 and 1.4 times the average, which are 1.5 and 2.33 | ULS |
| Base shear, spectrum against static | at least equal, 7.7.3; the matching scale factor is given | ULS |
| Soft storey | not softer than the storey above, Table 6 (i) | ULS |
| Storey drift | 0.004, 7.11.1.1; 0.002 in and below a soft storey, Table 6 (i) | ULS |
| Gravity combination | all gravity loads, factor 1, adds up | both |

Limits the code leaves open are new items G1 to G3 of the project setup. Setup files saved earlier open with these items Open. Loads per square metre and the first three modes are shown for review only.

`--apply-ui-offline` checks each rule at its limit, beyond it and with missing evidence. `--output-live` solves a two-storey model: cantilever deflection, floor area, loads, static base shears and storey stiffness agree with hand sums within 0.1 %; edge loads twist the floor by 2.16 and 4.67 against 2 and 5 for rigid beams. The results are the same in kN-m, N-mm and kip-ft. The scale factors the checklist gives bring the spectrum to the static base shear after a new analysis. A wrong load factor, a load left out and a soft first storey are found.

Limits: twist uses the largest spectrum movement at each corner (section 13 adds every floor); the corners are the joints nearest the corners of the storey's outline box; the gravity combination must be made of linear static cases; IS 1893:2025 is not covered. Section 13 adds two towers and the export.

## 13. Semi-rigid floors and code-based checks, ETABS 24.0.0 (29 Dec 2026)

Codes read for this section: IS 456:2000, IS 875 (Parts 2 and 5), IS 1893 (Part 1):2016 and IS 16700:2023. The 2016 edition of IS 1893 is used because the 2025 edition was withdrawn by a gazette notification of 3 March 2026.

**Semi-rigid diaphragms.** *Eccentricity overwrites* accepts them. *Equivalent static seismic* writes their forces as ETABS seismic User Loads, which ETABS spreads over the floor, and reads them back. `--seismic-live` compares storey shear and torsion on semi-rigid floors with the same hand sums as rigid ones: 98 of 98 pass, for example 34.56 and 51.84 kNm of torsion for the two eccentricities along X.

A fault was found and corrected before release: in *Auto Seismic - User Loads*, ETABS accepts the pattern settings only on the first row of a pattern. Repeating them starts the pattern again and drops the storeys above. The read-back refused the result; rows are now grouped by pattern.

**Input checklist.** Now checked:

| Item | Rule | Basis |
|---|---|---|
| Period | six formulas, chosen on the setup page | IS 1893 7.6.2, IS 16700 6.3.4 |
| I and R | from spectrum functions as well as static patterns | |
| Temperature change, wall cover, retaining wall factors | as agreed; retaining walls are found by a named group | |
| Earth pressure in strength combinations | factored with the other loads: 1.5, 1.2 or 0.9 | IS 456 Table 18, IS 875-5 8.1 |
| Fire tender in strength combinations | 1.5 | IS 456 Table 18 |
| P-Delta loads | 1.2 all dead including self-weight + 0.5 live | IS 16700 7.2 (d), gravity part |
| Beam torsion factor | all beams at 1 fails; some at 1 is left for the engineer | IS 456 41.1 |
| Geotechnical report | soil type against N, depth, settlement, distortion, liquefaction, foundation type | IS 1893 Table 4, 6.3.5.3 and 7.12.1, IS 16700 9.4 and 9.8.1 |
| Wind speed | when wind is written as user loads, from a `<model>.wind.json` record that must still match the loads. `--wind-live` checks the record against the ETABS table | |

**Output checklist.** Twist is checked at every floor of every tower. Above 50 m these are added: torsion period ratio 0.9 (IS 16700 5.5.1), longest period 8 s (5.5.2), least base shear (Table 4) and wind storey drift 1/400 (5.4.1). Starting limits for G1 to G3 are 20 mm, height / 250 and height / 500; they stay Open until someone closes them.

`--output-live` also solves two 20-storey towers, one with walls along one edge only. All 40 floors are measured, the twisting tower fails, the symmetric direction passes, and the weight above the base is 78 084 kN by hand and in ETABS. The exported workbook holds every row and the basis, and cancelling the save window writes nothing. 107 of 107 pass. `--checklist-live`: 52 of 52. `--apply-ui-offline`: 396 of 396.

ETABS behaviour found on the way: a wall design code imported through *Program Control* is ignored without an error, so the test model gets IS 456 through its text file. A wall pier keeps a clear cover only as *Uniform Reinforcing Section*; ETABS shows 0 where none was set, and the checklist reports that as not in the overwrites.

Not covered: storeys with several diaphragms in the equivalent static window, models larger than 640 columns, and choosing a file in the save window.

## 14. IS 16700 compliance and IS 13920 members, ETABS 24.0.0 (29 Dec 2026)

Codes read: IS 16700:2023, IS 13920:2016 with Amendments 1 and 2, IS 456:2000, IS 1893 (Part 1):2016. Amendment 1 (2025) to IS 16700 was not available and is not covered; the window says so.

**IS 16700 compliance** lists the clauses for buildings above 50 m. What the model can show is calculated: height and slenderness limits (Tables 1 and 2), stiffness factors, wall thickness, storey stiffness and the drift stability coefficient. The rest are questions on the setup page, NOT CHECKED until someone answers them. Clauses that do not apply show NOT NEEDED.

**IS 13920 members** checks grades, sizes, axial stress, joints, walls and coupling beams in the strength model. Bars, laps, links and boundary elements are not read and stay NOT CHECKED.

| Check on a scratch model | By hand | ETABS / window |
|---|---|---|
| Round column axial force | 3025.63 kN | 3025.63 kN |
| Pier shear | 600 kN | 600.00 kN |
| Coupling beam shear, 1.5 dead + 1.5 earthquake | 131.25 kN | 131.25 kN |
| Column / beam strength at a roof corner, strain compatibility | 0.94 | 0.940 |
| Load at the foot of two 20-storey towers | 78 840 kN | 78 840 kN |

Spectrum shear at the foot equals the ETABS base reaction in both directions, in kN-m and kip-ft. Output choice, results and model file are unchanged after both windows.

Faults found and corrected before release:

- The strong-column rule read the ETABS value upside down. The design API gives column / beam strength, while the ETABS table shows 1.4 x beam / column. The limit is now at least 1.4, on the weaker direction. Roof joints are left out only above four storeys (7.2.1.3).
- M40 reads as 39.9999 in kip-ft units and took the M35 shear limit.
- The IS 16700 window stopped with an error when no combination was chosen for tables: ETABS returns 1 for an empty list.

Two rows can fail but never pass on ETABS values alone. For strong columns, ETABS uses the largest column strength of all combinations where the code asks for the least. For joint shear, ETABS allows 1.2 √fck with beams on two opposite faces where the code gives 1.0, so ratios between 1/1.2 and 1 are NOT CHECKED. ETABS gives joint ratios only for ductile frames whose beams have beam bars.

| Command | Passed |
|---|---|
| `--apply-ui-offline` | 621 of 621 |
| `--compliance-live` | 39 of 39 |
| `--output-live`, with the IS 16700 window | 125 of 125 |
| `--checklist-live` | 52 of 52 |
| `--setup-live` | 6 of 6 |
| `--assign-live` | 106 of 106 |
| `--loads-live` | 50 of 50 |
| `--staged-live` | 30 of 30 |
| `--seismic-live` | 98 of 98 |
| `--wind-live` | 216 of 216 |

All 20 offline suite runs pass.

## 15. Foundation codes (29 Dec 2026)

Read for this section: IS 1892:2021, IS 1904:2021, IS 6403:1981 and IS 12070:1987 with Amendment 1. Tables 1 of IS 1904 and Amendment 1 of IS 12070 were checked by eye.

Corrected:

- **Settlement.** IS 16700 9.8.1 asks for IS 1904 and IS 12070 as well as its own 125 mm (50 mm on rock). A raft on sand or hard clay passed up to 125 mm; IS 1904 Table 1 gives 75 mm. On rock IS 12070 3.3 gives 12 mm. Values between the two limits are now NOT CHECKED, because the table is a guide and the designer decides.
- **Footing screening, safety factors.** 1.5 was used in every service case. IS 1904 17.1 needs 1.75 for sliding and 2.0 for overturning without wind or earthquake. The reaction list does not say which cases include them, so a factor between the values is NOT CHECKED, and the footing can no longer pass overall.
- The footing screening named the 1986 edition of IS 1904; it now names 2021.

Added to the input checklist:

| Item | Rule | Clause |
|---|---|---|
| Boreholes at the building | 3 above 50 m; otherwise 2, not more than 50 m apart | IS 1892 Table 2 |
| Borehole depth, raft | 1 to 2 times the width, width not less than 6 m | IS 1892 5.6.3.2 b |
| Borehole depth, footings | 2 to 3 times the width | IS 1892 5.6.3.2 a |
| Borehole depth, piles | 5 m or 5 diameters below the tips | IS 1892 5.6.3.2 c |
| Borehole depth, rock | 5 m into rock | IS 1892 5.6.3.2 f |
| Settlement of footings | 60 mm on sand or hard clay, 75 mm on plastic clay | IS 1904 Table 1 |
| Angular distortion of footings | 1 / 500 | IS 1904 Table 1 |
| Least depth of footings | 0.5 m | IS 1904 7.2 |

Not calculated: bearing capacity (IS 6403) and safe pressure on rock (IS 12070). IS 6403 6.1 gives no number for the factor of safety, so the geotechnical report must state it.

`--apply-ui-offline`: 662 of 662. `--foundation-offline`: 41 of 41. All 20 offline suite runs pass. Live: `--setup-live` 6 of 6, `--checklist-live` 52 of 52, `--output-live` 125 of 125.

## 16. ASCE 7 and ACI 318 high-rise window (29 Dec 2026)

New read-only window "ASCE 7 / ACI 318 high-rise", from ASCE/SEI 7-22 and ACI 318M-25. The project values (system, risk category, SDS, SD1, S1, TL, height, ρ, wind drift limit) are typed in the window. A blank value gives NOT CHECKED.

The live test solves a five-storey special moment frame, 6 m square, with one deep beam line so that the floors twist. Compared with hand sums or joint results:

| Quantity | By hand | Plugin |
|---|---|---|
| Effective weight | 1725.00 kN | 1725.00 kN |
| Period used, X | 0.967 s | 0.967 s |
| Base shear X / Y | 133.79 / 215.63 kN | 133.75 / 215.63 kN |
| Torsional ratio Y, storeys 1, 3, 5 | 1.330, 1.438, 1.505 | 1.330, 1.438, 1.505 |
| Load at the foot | 2145.00 kN | 2145.00 kN |
| Joint ratios, 20 joints | ETABS table | Same |

The rows are the same in kN-m, N-mm and kip-ft units. The model file, results, output choice and table choice stay unchanged.

Found and corrected:

- **P-Delta limit of the older US profile.** 0.5 / Cd = 0.091 was used for Cd 5.5. ASCE 7-22 12.8.7 does not ask for less than 0.10. One `SmokeTests` expectation was wrong in the same way and now follows the clause: 0.09675 passes and 0.10125 fails.
- **Input checklist, P-Delta.** With P-Delta off, ETABS lists its option table as empty although the table says None. The checklist said "could not be read"; it now reads None. This also affected the IS checks.
- **Table choice.** Putting back the output choice changed the load cases chosen for tables. All checklist windows now put both back.
- **Seismic patterns with eccentricity.** ETABS solves them as NAME(1/3) and so on, and shows the period only there.

ETABS facts: the joint value of the API is column / beam strength (limit 1.2), while the table shows 1.2 × beam / column and leaves a failed ratio blank with an error message.

Not tested live with the American rules: walls, coupling beams, dual systems and wind drift. Their limits are tested offline, and the wall reader is the one tested live in section 14.

| Command | Passed |
|---|---|
| `--apply-ui-offline` | 836 of 836 |
| `--foundation-offline` | 41 of 41 |
| `--compliance-live` | 117 of 117 |
| `--output-live` | 125 of 125 |
| `--checklist-live` | 52 of 52 |

All 20 offline suite runs pass.

## 17. Eurocode 8 high-rise window (29 Dec 2026)

New read-only window "Eurocode 8 high-rise", from EN 1998-1:2004. The structural system, ductility class, regularity, spectrum values, q, ν, αcc and γC are typed in, because National Annexes change them. A blank value gives NOT CHECKED.

The live test solves the five-storey frame of section 16 as DCM with the Eurocode 8 pattern and spectrum of ETABS: ag 0.15 g, ground D, q 3.9. Compared with hand sums or the ETABS design table:

| Quantity | By hand | Plugin |
|---|---|---|
| Effective weight | 1725.00 kN | 1725.00 kN |
| Static base shear X / Y | 141.74 / 182.55 kN | 141.74 / 182.55 kN |
| Load at the foot, dead + 0.3 live | 1893.00 kN | 1893.00 kN |
| Joint shear and strength ratios, 20 joints | ETABS table | Same |

The spectrum shear agrees with the complete quadratic combination worked out from the listed modes within 2 %. The rows are the same in kN-m, N-mm and kip-ft units. The model file, results, output choice and table choice stay unchanged. A spectrum case with half the scale factor fails, and so does an S that differs from the model.

The axial force used for νd is the greatest of all design combinations with an earthquake. ETABS adds its own when it designs, so it can be higher than that of the project combinations (801.7 against 722.9 kN here).

Found and corrected:

- **Older Eurocode profile.** It named EN 1998-1 as the source of a 1.20 edge drift limit and a 70 % storey stiffness limit. The code gives neither number. Both are now labelled as screening values; the values themselves are unchanged.
- **A test that did not run.** The θ check of the live test of section 16 stood behind a comment mark. It now runs and passes.

ETABS facts: for Eurocode 2-2004 the joint value of the API is column / beam strength, while the table shows 1.3 × beam / column. At the roof the table gives joint shear but no strength ratio.

Not tested live with the Eurocode rules: walls, coupling beams, DCH and wind drift. Their limits are tested offline. The wall reader, its earthquake compression and the beam widths of EN 1998-1 (5.6) are compared with hand sums in the separate member test.

| Command | Passed |
|---|---|
| `--apply-ui-offline` | 1067 of 1067 |
| `--foundation-offline` | 41 of 41 |
| `--compliance-live` | 253 of 253 (Indian members, American and Eurocode) |

All 20 offline suite runs pass. `--output-live` and `--checklist-live` were not run again; their windows did not change.

## 18. American and Eurocode wind, combinations and detailing (29 Dec 2026)

Three additions:

- **Wind loads to ASCE 7-22 or EN 1991-1-4**, in the wind picker. Reads the storeys, calculates, shows the pressures, and writes storey forces and torsion on the diaphragms after a preview.
- **American and Eurocode sets** in Numbered load combinations (ASCE 7-22; EN 1990 with EN 1998-1). The Indian set is unchanged.
- **ACI 318 / Eurocode 8 detailing**: beams, columns, walls and boundary elements to ACI 318M-25 chapter 18 and EN 1998-1 DCM and DCH. It reads sizes and pier forces and changes nothing in the model.

EN 1990, EN 1991-1-4 and EN 1992-1-1:2004 were not at hand. Their rules come from printed handbooks, with the recommended values.

Live results on scratch models, compared with factors typed from the codes or with sums of the calculated storey forces:

| Test | Result |
|---|---|
| ASCE 7-22 strength / service combinations | 38 of 38 / 38 of 38 base reactions |
| EN 1990 strength / service combinations | 34 of 34 / 20 of 20 base reactions |
| ASCE 7-22 wind, 12 patterns, 6 storeys | Base shear, overturning and torsion agree within 0.1 % |
| EN 1991-1-4 wind, 6 patterns, ground 4 m above the ETABS base | Base shear, overturning and torsion agree within 0.1 % |
| Pier 4000 x 300 mm: compression, shear, moment | 1800 kN, 300 kN, 1200 kNm, as loaded |
| Second use on a locked model | Apply stays disabled |

These live wind tests show that ETABS holds the calculated loads. The pressures themselves are checked offline against hand values, a separate worksheet and handbook examples. Every detailing limit is tried offline at the limit and just past it.

The Indian wind window shares the table writer that was changed, so its live test was repeated and passes. The writer now also compares the torsion it reads back.

The Kz formula of ASCE 7-22 gives up to 1 % more than its rounded table in exposure D. The formula is used.

Not tested live: two diaphragms with the new wind window, snow, rain, roof live and earth pressure in the new combinations, picking a column or pier in the detailing window by mouse, and wind above 200 m.

| Command | Passed |
|---|---|
| `--apply-ui-offline` | 1282 of 1282 |
| `--loads-live` | 159 of 159 |
| `--wind-live` | 216 of 216 |

All 20 offline suite runs pass. `--compliance-live`, `--output-live` and `--checklist-live` were not run again; only notes changed in those windows.

## 19. IS 800:2026 steel members (29 Dec 2026)

Scratch models in ETABS 24.0.0: a 20 m gable frame with tapered columns and rafters, a 6 m simple beam and a 3 m cantilever. The real buttons are pressed.

| Quantity | Expected | Window or ETABS |
|---|---|---|
| Self weight of the tapered frame | 16.78 kN | 16.78 kN |
| Rafter depth 4 m from the joint | 425.73 mm | 425.73 mm |
| Simple beam, bending, 67.5 kN·m | 0.1036 | 0.104 |
| Cantilever, lateral torsional buckling, 135 kN·m, 3 m unbraced | 0.2680 | 0.268 |
| Cantilever, shear, 45 kN | 0.1365 | 0.136 |
| Column at the knee, from the base reactions | 0.6649 | 0.665 |
| Column sway, H/150 | 0.9414 | 0.941 |
| Rafter deflection, L/180 | 0.4698 | 0.470 |

ETABS gave the knee automatic end offsets of 0.343 m and 0.686 m. It spreads a taper between those faces, not between the joints, weighs a beam only between them, and reports forces only up to them. The first live run failed because the test expected joint-to-joint values; the window was right and the expected values were corrected from statics.

Also proved live: a concrete beam is left out and named; no results, an empty selection and an envelope are refused; blank lengths give NOT CHECKED; a P-Delta setting of none is reported; a catalogue ISMB400 is taken as hot rolled; the model stays locked and unchanged.

Offline, the design compressive stresses agree with the printed Table 9 and one value of Table 8, and every section class limit is tested at and past the limit. Section properties, critical moments and three whole members were worked separately.

Not tested live: P-Delta switched on, a taper longer than its member, material overwrites, stiffened webs, units other than kN and m, and frames out of the global X direction.

| Command | Passed |
|---|---|
| `--steel-offline` | 69 of 69 |
| `--apply-ui-offline` (includes the 69) | 1357 of 1357 |
| `--steel-live` | 29 of 29 |

All 20 offline suite runs pass. The other live checks were not run again, because their windows did not change.

## 20. American and Eurocode wind motion, cladding, shear, laps and joints (30 Dec 2026)

This closes most of the limits listed in section 18. New in the wind window: an across-wind estimate, vortex shedding, accelerations and cladding pressures. New in the detailing window: shear, laps, development, beam-column joints, coupling beams and flanged walls.

Printed examples used offline:

| Check | Printed | Plugin |
|---|---|---|
| EN 1992-1-1 (6.2), 200 x 375 mm web | 57.35 kN | 57.35 kN |
| The same rule, 159 x 245 mm rib | 29.2 kN, stress rounded to 0.75 MPa | 29.39 kN |
| EN 1992-1-1 lap, 20 mm bar, all lapped | 1087 mm with bond 3.0 MPa | 1072 mm with 3.04 MPa |
| ACI 318M-25 development, Grade 420, 28 MPa | 47 and 72 bar diameters | 46.7 and 72.2 |

The other strength checks are held to hand sums, most of them just inside and just past the limit.

Live in ETABS 24.0.0 on scratch models, with the real buttons:

| Test | Result |
|---|---|
| ASCE 7-22 with roof live load, snow, rain and earth pressure | 58 of 58 strength and 48 of 48 service base reactions |
| EN 1990 with roof live load, snow and earth pressure | 26 of 26 and 19 of 19; rain is refused by name |
| Floor with two diaphragms, or with none | refused for both codes, no load pattern added |
| Squat building (h/b 1.3) | no across-wind estimate, and the reason is shown |
| The same frame typed as a 3.2 m square | across-wind patterns for both codes and vortex patterns for EN; shears, overturning and torsion match the base reactions |
| Joints and coupling beams | typed in; reading from ETABS is refused |

**The across-wind force is an estimate.** Against ASCE 7-22 Table C26.11-3 it gives about 2.15 times the printed moment and about 3 times the acceleration. Two printed results cannot be repeated from their own rounded inputs: the resonance factor and acceleration of Table C26.11-2, and an EN 1991-1-4 Annex B example. There the tests hold the formula and say so.

The first live run failed one row because the test expected across-wind loads on a squat building. The window was right; the test now covers both shapes.

Not tested live: cladding and acceleration results (they are calculated from typed values and write nothing), and joint and coupling beam checks.

| Command | Passed |
|---|---|
| `--apply-ui-offline` | 1541 of 1541 |
| `--steel-offline` | 69 of 69 |
| `--loads-live`, the 7 new or changed scenarios, one at a time | 250 of 250 |

All 20 offline suite runs pass. The other four `--loads-live` scenarios and the other live checks were not run again, because their windows did not change.

## 21. Bending strength, twisting, neighbours, plan shapes and roofs (30 Dec 2026)

This closes most of the limits left in section 20.

| Check | Printed | Plugin |
|---|---|---|
| ASCE 7-22 Table C26.11-3, across-wind base moment | 1.82 x 10^6 kip-ft | within 1 % |
| Same table, base torque | 0.086 x 10^6 kip-ft | within 1 % |
| Same table, across-wind acceleration | 2.64 milli-g | within 1 % |
| Same table, corner accelerations | 2.77 and 3.24 milli-g | within 1 % |
| EC2 handbook interaction chart, x/h 0.4 | N/bh 6.40, M/bh² 10.006 MPa | the same, less the concrete behind the bars (0.4 and 0.18) |

The table prints a twisting acceleration of 0.0001 rad/s². That does not give its own corner values; 0.001 does, and so does the plugin. The table gives no equations, so the formulas were worked back from its results.

Bending strengths of columns, round columns, beams and T walls agree within 0.4 % with a separate fibre calculation of 4000 layers. Interference zones, zn, shape coefficients, roof zones and cladding are tested at their borders and against hand sums.

Live in ETABS 24.0.0 on scratch models, with the real buttons:

| Test | Result |
|---|---|
| Roof uplift, wind from four sides, ASCE | 392.0 and 435.6 kN up; force and both moments match the base reactions |
| Roof uplift, wind from four sides, EN | 194.5 and 280.2 kN up; the same |
| Twisting patterns from coefficients and from a test torque | pure torque, matches the base reactions |
| Two blocks with a gap | seen as an open plan, 324 of 468 m² |

Not tested live: neighbours and plan shapes (they only change the size of forces whose writing is tested), and column, beam and wall bending (typed values).

| Command | Passed |
|---|---|
| `--apply-ui-offline` | 1664 of 1664 |
| `--steel-offline` | 69 of 69 |
| `--loads-live`, the 5 changed scenarios | 303 of 303 |

All 20 offline suite runs pass. The combination scenarios were not run again, because their window did not change.

## 22. Column slenderness, wind that acts together, inner corners and the wind tunnel brief (30 Dec 2026)

| Check | Printed | Plugin |
|---|---|---|
| Concrete Centre worked example 5.4, slender column: design moment | 159.5 kNm | within 0.15 |
| Same example: e2 and M2 | 15.6 mm and 28.4 kNm | within 0.25 and 0.5 |
| Same book, 5.2: λ limit and design moment | 40.4 and 98.5 kNm | within 0.2 and 0.1 |
| Second handbook, weak direction: Kr and Kφ | 0.86 and 1.09 | within 0.011 |
| Published office example, EN 1991-1-4: mean speed, turbulence, peak pressure | 20.9 m/s, 0.247, 0.746 kN/m² | the same as rounded |

The second handbook divides by π² for e2 where the first divides by 10; the test allows for it. ACI moment magnification is held to a hand calculation (Pc 4346.3 kN, δ 2.070).

The published example gives -1.6 and -2.2 for the roof corner with a low parapet. The handbook table used here gives up to 0.2 more suction, so it stays on the safe side.

Live in ETABS 24.0.0 on scratch models, with the real buttons:

| Test | Result |
|---|---|
| Wall, roof, inner corner and twisting wind joined by the combination window | 82 of 82 strength sets, all six base reactions |
| Roof pattern given the role of ordinary wind | refused |
| Older combination, wind, roof, earth and diaphragm scenarios again | all pass |

Not tested live: column slenderness (typed values), the wind tunnel triggers, across-wind patterns inside combinations (tested offline; they use the same path as the inner corner patterns), and the service sets of the joined winds.

| Command | Passed |
|---|---|
| `--apply-ui-offline` | 1715 of 1715 |
| `--steel-offline` | 69 of 69 |
| `--loads-live`, 11 of 12 scenarios | 350 of 350 |

All 20 offline suite runs pass. The mass source scenario was not run again, because its window did not change.

## 23. Review of the code and the windows (30 Dec 2026)

Faults found and corrected:

- The older combination tool reported an envelope as made although a member could not be added, and left incomplete combinations in the model. It now removes them and reports a failure.
- The older load pattern tool skipped an existing pattern without looking at it. It now warns when the kind or the self-weight is wrong.
- The analysis command changed the solver options without saying so. It now names the change before and after (KNOWN_ISSUES item 14).
- In the windows: disabled coloured buttons could not be read, a single "&" was lost, and notes of fixed height were cut off at small sizes. 57 windows were drawn at their smallest size; 11 had cut text or controls before, 4 windows still have minor cases.

Reading time for a scratch model of 20 storeys, 4500 frames and 1280 slabs, from a program outside ETABS. Times on one computer vary from run to run.

| Read | Before | After |
|---|---|---|
| Loading diagrams | 12.5 s | 1.8 s |
| Input checklist, members | 13.7 s | 3.7 s |
| Members and releases | 43.9 s | 19.3 s |
| Object modifiers | 13.6 s | 6.8 s |
| Storeys for wind | 1.0 s | 0.1 s |

Each pair was read from the same model in the same run and gave the same text, up to 1.5 million characters. The live scenario "bulk reads" repeats the comparison on a small model.

The offline suites were also run with a decimal comma (German settings). Drawings and reports keep the decimal point. One suite stops at a test that expects a point in a message.

| Command | Passed |
|---|---|
| `--loads-live` | 377 |
| `--checklist-live` | 52 |
| `--output-live` | 125 |
| `--compliance-live` | 253 |
| `--assign-live` | 106 |
| `--setup-live` | 6 |
| `--seismic-live` | 98 |
| `--staged-live` | 30 |
| `--steel-live` | 29 |
| `--wind-live` | 216 |
| `--apply-ui-offline` | 1720 |
| `--steel-offline` | 69 |

`--compliance-live` failed 12 checks in its first run and passed when repeated. The test compared with joint movements, and ETABS was set to show only the envelope of a load with several positions. Setting that option by hand gives the same 12 failures; the values of the plugin were right in both cases. The test now sets the option itself. What had changed the option in the first run is not known; the plugin does not touch it.

AutoVerify v6 takes this code as its base. Because a new base hides the changes before it, the changed foundation rule (IS 1904:2021 17.1, sliding 1.75 and overturning 2.0) was tested separately. Before a test was added, 39 of 67 deliberate faults in the changed lines were found; with it, 54 of 67 (80.6 %, limit 65 %). The new engine test works from a 1000 kN footing calculated by hand and also checks that each code prints its own clause.
