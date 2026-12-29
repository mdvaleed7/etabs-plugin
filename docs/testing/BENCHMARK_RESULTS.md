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
| 4 | `Etabs24Checks --hub-offline` | 44 Hub navigation, 8 categories, 45 unique routes, Dark/Light offscreen PNG renders (`1040×660`, `1360×860`), `StiffnessUiChecks` | **PASS** | 44 / 44 checks passed; `stiffness-dark-offscreen.png`, `home-Dark`, `seismic-Dark`, `seismic-Light` visually inspected |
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
| **Live Model-Write Round Trips (Apply buttons)** | Not executed on user's locked read-only model (`building-02.mcp-copy.EDB`) | — | Requires dedicated unlocked disposable `.EDB` copy | **VALIDATION PENDING** |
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
