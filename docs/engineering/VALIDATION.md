# Recovery workflow comparison on December 25

Helper baseline 4be86d0. The [22-workflow comparison](STRUCTDESK_CURRENT_GAPS.md) records feature limits. The [matrix](VERIFICATION_MATRIX.md) gives independent arithmetic and rejection examples.

## Offline verification on Windows

| Command or project, Release configuration | Result |
|---|---|
| dotnet build csietabsplugin.csproj | Succeeded with zero warnings and errors against the installed ETABS 24 reference. |
| dotnet build src/Launcher and src/ReconstructedReportGuiBuild | Both succeeded with zero warnings and errors. |
| dotnet run --project src/EtabsWindAutomation.SmokeTests | Passed, including the two-path wind split and area, duplicate and invalid-share guards. |
| dotnet run --project src/ReconstructedBeamChecks | Passed, including 29 wall checks, 24 group checks, 23 mixed BBS checks, the shared-row fixture and continuous reversed-span workbook. |
| dotnet run --project src/ReconstructedFloorChecks | Passed. Includes floor geometry, drift, shear, scaling, staged evidence, readback guards and source checks. |
| dotnet run --project src/ReconstructedReportChecks | 22 checks passed. Includes company escaping, logo embedding, unmodified basis, IDs, original values and nonzero preservation. |
| src/Etabs24Checks with --structdesk-offline | 86 checks passed. Includes table transformations, hoop options, static end matching, CSV protection and form construction. |
| Same executable with --mesh-offline and --hub-offline | 10 mesh checks and 41 navigation/setup checks passed. |
| Same executable with --typed-offline and --detail-report-offline | Typed output and capture, drawings and report checks passed. |

The ETABS MCP WPF UI catalog and snippets informed the settings and selection controls. The in-process implementation uses native WPF because the catalog flags a metadata collision on isolated reload of WPF UI 4.3.0. The ETABS MCP inspected installed assembly metadata. The offline checks used no live model. No native write, solver, both-end release test, Word or CAD application, installation or engineering acceptance is claimed. No new design coefficients were adopted. Changes to calculation inputs and model writes require separate qualified review.

# Recovery increment 6, 2026-12-25

Release build and COM-independent smoke tests passed. Named-source fixtures flag element and load self-weight overlap and reject duplicate patterns. Native table schema and case assignment remain unverified.

# Recovery increment 5, 2026-12-25

Release build and COM-independent smoke tests passed. Signed shear fixtures check cancellation, bottom-face projection, duplicate rejection and mismatched steps. Native ETABS signs, roster coverage and equilibrium remain unverified.

# Recovery increment 4, 2026-12-25

Release build and COM-independent smoke tests passed. Floor-union, opening and centered wall overlap fixtures passed. Triple intersections are held. ETABS geometry readback and engineering applicability remain unverified.

# Recovery increment 3, 2026-12-25

Release build and COM-independent smoke tests passed. Drift fixtures check signed governing joints, missing and coincident matches, and held nonconcurrent results. Native ETABS result selection remains untested.

# Recovery increment 2, 2026-12-25

Release build and COM-independent smoke tests passed. DXF fixtures check omitted entities, explicit units, rotation, rejection of a scale mismatch and DXF/HTML overlay output. Actual CAD import and interactive alignment remain untested.

# Recovery increment 1, 2026-12-25

Release build passed with zero warnings and errors. `--detail-report-offline` and the COM-independent smoke suite passed. New checks reject conflicting result/input model provenance, verify drawing inclusion and bundle digests, and check local image materialization for Word. No Word or ETABS runtime was used. See [recovery checklist](RECOVERY_CHECKLIST.md).

# StructDesk parity follow-up, 2026-12-25

The Release plugin build passed against ETABS 24 with zero warnings and errors.
The StructDesk offline suite passed 60 checks, and the COM-independent smoke
suite passed. New fixtures cover split and batched pours, finish and occupancy
events, material-table preservation, staged combination factors, two-point
underlay rotation, typical-floor grouping and named mass source edits. Existing DXF geometry and load
regressions also passed.

No ETABS session was attached or modified. Native table imports, staged case
creation, geometry modification, result readback, PDF conversion and actual
printed output remain unverified on a live model. Full end-to-end parity and
engineering approval remain unestablished.

# StructDesk reference review validation

The ETABS Helper Release build completed with 0 warnings and 0 errors against the local ETABS 24 API. The COM-independent smoke suite passed, including signed 7.8.2 eccentricity candidates and overflow rejection. The WPF hub offline suite passed 41 checks, including multi-word search. No ETABS session was attached or modified. The mass-source and diaphragm reads remain compile-checked only in this change.

See [reference review](STRUCTDESK_REFERENCE_REVIEW.md) for sources, assumptions and unqualified workflows.

# Current source-development preview validation (2026-12-24)

This snapshot supersedes earlier broad feature and compliance wording. It is NOT FOR CONSTRUCTION and is not a production release. Twenty reference workflows are represented; no complete end-to-end reference parity row is qualified.

| Area | Verified evidence for selected previous private candidates or offline fixtures | Remains NOT CHECKED for this source preview |
|---|---|---|
| ETABS integration | Prior licensed ETABS 24 disposable-model GUI read/preview and native numerical benchmark; synthetic 20-storey 60-mode and five signed static reaction witnesses, aggregate mass | Current exact package/native GUI, independent full code/edition compliance, named element-mass row association |
| Stiffness and tall checks | Offline jurisdiction/evidence guards, separate reviewed upper/lower-bound setup, native qualified read-only preview in earlier candidate | Native assignments, paired upper/lower-bound solves and code applicability |
| Secondary beams | Earlier native primary-only model correctly had zero candidates; independent per-end topology and preservation tests; separate test-only I-end positive witness | Production write, positive two-end assignment and full structural qualification |
| Automatic mesh | Native sample setting/element identity readback, archive replay and offline geometry/quality guards | Automatic native assignment, broader model/mesh coverage |
| Loads and report | Offline signed equivalent loads, named shell set evidence and separate input/result report provenance, loading-diagram content and filtering | Native named-set table completeness, current exact native load assignment, rendering/pagination, DWG/CAD and OneNote |
| Detailing | Offline beam numbering with configurable anchored bands/two vertical orders, stale-state control invalidation and drafting/calculation fixtures | Real ETABS scan, BBS/anchorage/congestion/constructibility, native CAD/Word/PDF rendering |

## Executed on this exact staged source

Windows .NET 8 Release plugin and ETABS24Checks build completed with zero warnings and errors. COM-independent engineering smoke passed, including report input provenance, named load sets, beam numbering, secondary per-end topology and signed equivalent loads. Typed, detail/report, mesh (9) and hub (40) offline checks passed. No ETABS attachment, native writes or package release occurred in this staging verification.

## Evidence boundaries

Offline build and regression can verify only the tested source path and analytical or mocked fixture. Read-only native evidence does not qualify an assignment, and separate test-only writes do not enable the shipping writer. No private model archive, commercial binary, licensed standard text or installer is published. No full product, design standard, or engineering result is certified.

The current source includes synthetic test inputs only, including a generated tall-podium model plan and synthetic native mesh readback summaries; these do not represent customer models. Historical recorded checks below are not current production approval.

---

# Validation | 2026-12-21

## Master QA Report Traceability & GitHub Actions CI (`audit/optistruct-master-qa`)

- Added UTC generation timestamps and explicit Engineer-of-Record scope disclaimers to `AxialShorteningEngine.BuildHtmlReport` and `ConfinementWallEngine.BuildHtmlReport` (matching `TallBuildingAutomationEngine.BuildHtmlReport`; all 6 HTML emitters verified using `WebUtility.HtmlEncode`).
- Added `.github/workflows/ci.yml` running the COM-independent `EtabsWindAutomation.SmokeTests` suite on `windows-latest` (.NET 8) on every push and pull request.
- Verified `dotnet build csietabsplugin.csproj -c Release` (`0 warnings, 0 errors`) and `dotnet run --project src/EtabsWindAutomation.SmokeTests/EtabsWindAutomation.SmokeTests.csproj -c Release` (`ExitCode = 0`).

# Validation | 2026-12-20

## EtabsHelper integration on the Antigravity baseline

The revised launcher, plugin, standalone wind project, installer and live checker built for Windows x64. The offline smoke suite covers the following interface checks alongside the existing calculations.

* For a signed pier row with P = −1200 kN and M3 = −30 kN·m, expect +1200 kN compression and −30 kN·m. An axial force of +100 kN is tension. Reject a maximum envelope, a spectrum row and inconsistent units.
* Static X plus gust Y gives six signed patterns and two Y combinations. A reversed 17.25 kN Y-across force acts as −17.25 kN in X. Two static axes give four patterns and no across-wind combinations. The new Wind Studio writer has not been tested on a live model.
* The launcher resolver loaded the ETABS 24 API. A simulated different selection required a restart and retained the original loaded path. The packaged application excluded the CSI libraries. The file regression in `scripts/Test-InstallerFiles.ps1` exercised a temporary directory, changed settings, an unrelated model, an occupied destination and a non-flat archive. No installer registration, upgrade or installed uninstall was performed.

### ETABS 24.0.0

Before integration, a disposable three-storey steel deck at 3.2 m per storey finished seven of seven cases. Three −10 kN vertical loads gave +30 kN base FZ. The separate static wind tool assigned six joint loads and refused reuse of the names. At 50 m/s with unit factors and a 12 m user width, the top level received 28.8 kN and the lower two 57.6 kN each. The X and Y cases each returned −144 kN along their loaded direction. With all output cases selected, nine modal results were available and the total of dead-load increments matched base FZ at 1827.9775 kN. The mode preview and shear plan rendered after the axes fixes. This test did not exercise every design tool.

After integration, a different locked three-storey model in N_mm_C had seven of nine cases finished. The checker read storeys, linear cases, mass definitions, wind geometry, statuses, 63 frame records and DXF output. ETABS returned code 1 for modal factors, Story Forces, Joint Displacements and Story Drifts. The display selection query also returned code 1. The specific cause remains unresolved. No selection, units or analysis settings were changed on that model. A separate test session reached a license notice, so the earlier solver run is not evidence of a complete rerun on this revision.

These checks cover selected calculations and integrations. Differences from the source workflows are tracked in the [coverage table](STRUCTDESK_PARITY.md). No comparison against a running reference application, independent code compliance audit or deployment approval is implied.

## IS 13920 Confinement, Wall Boundary Elements, Axial Shortening & Beam Detailing Corrections

All five `.csproj` targets compiled in `Release | x64` with **0 warnings and 0 errors**, and `ConfinementShorteningChecks.Run()` + updated `DetailChecks.Run()` passed (`ExitCode = 0`):
- **800×800 Column (`fck=40, fy=500, 4×4 T25`):** Verified `0.18*(Ag/Ak - 1) = 0.0422 < 0.05` triggers exact `0.05*fck/fy` lower floor, automatic intermediate cross-tie insertion keeps `h <= 300 mm`, `l0 = 800 mm`, capacity shear `1.4*500/3.6 = 194.44 kN`, selected `T12 @ 100 mm`.
- **Circular Spiral Column (`D=600, fck=35`):** Verified `max(0.09*(Ag/Ak-1), 0.024)` confinement and spiral pitch `<= 75 mm`.
- **Shear Wall BE (`5000×300, M35, Pu=14500 kN, Mu=18500 kNm`):** Verified `sigma_max = 24.47 MPa >= 7.0 MPa`, auto-sized `Lb = 1450 mm` carrying `Pu,BE`, and verified Cl. 10.4.1 continuation at `6.0 MPa` (`< 0.20*35 = 7.0` NO vs `>= 0.15*35 = 5.25` YES).
- **Beam Detailing (`DetailChecks`):** Verified IS 456 Cl. 26.2.1 `Ld = 970.98 mm` (T20, M25, Fe500) and corrected single-leg IS 13920 Cl. 7.6.1(c) confinement check.
- **Axial Shortening (`fib MC2010` & `IS 456:2000`):** Verified `Ec(28) = 5000*sqrt(fck)`, IS 456 asymptotic creep `1.6` (28d) & shrinkage `0.0003`, and 20-storey column-vs-wall stack (`ColPost = 32.3 mm > WallPost`, grouped presetting reducing differential to `ResDiff = 4.2 mm`).

## IS 875 (Part 3):2015 & IS 16700:2023 Wind Engineering Studio

All five `.csproj` targets compiled in `Release | x64` with **0 warnings and 0 errors**, and `WindStudioChecks.Run()` passed inside `EtabsWindAutomation.SmokeTests`:
- **Code tables:** Verified exact Table 1 `k1` (`50 yr = 1.00`, `5 yr @ 50 = 0.70`, `100 yr @ 44 = 1.07`) and Cl. 6.3.1 equation (`20 yr @ 44 = 0.888600`), Table 2 `k2` (`50 m TC3 = 1.12`, `100 m TC2 = 1.24`, `20 m TC4 = 0.80`), Table 3 `hx(2 km, TC3) = 110 m`, Table 4 `Ka`, Annex C `k3 = 1.096`, Fig. 4 `Cf` (`5, 1 -> 1.40`; `10, 1 -> 1.79`), Table 33 Cat-4 `30 m` lower clamp, and Figs. 10–11 `Cfs` exact points (`0.0992`, `0.01458`).
- **30-storey tall tower benchmark (`Mumbai`, `H = 97.0 m`, `IF = 1.15`, Annex B `TC3 -> TC2` at `fetch = 1 km -> hx = 80 m`):** Verified monotonic base shears across 50/20/10/5 yr (`50 yr V_along = 3,710.0 kN`, `V_across = 4,124.6 kN`), Annex B transition above `80 m` (`TC2` at roof vs `TC3` at base), exact analytical across-wind moment equilibrium `sum(z*Fc)` vs `Mc*IF` (`0.01%` relative error), and 10-year combined peak acceleration `0.199 m/s²` (`hypot(a_along, a_across)`).
- **Cl. 9.1 static switch & Cl. 7.4.1 frictional drag:** Low-rise deep building (`12 m` high, `80×15 m`, `T = 0.40 s`) switched to `Static Cl. 7.4.2` (`V_across = 0`) and added positive frictional drag (`d = 80 > 4*min(12,15) = 48 m`).

## Multi-jurisdiction Tall Building Design Automation Suite

All five `.csproj` targets compiled in `Release | x64` against local ETABS 24 (`ETABSv1.dll`) with **0 warnings and 0 errors**. The COM-independent smoke suite (`dotnet run --project src/EtabsWindAutomation.SmokeTests/EtabsWindAutomation.SmokeTests.csproj -c Release --no-restore`) exited with code `0`, executing `TallBuildingChecks.Run()` (**IS = 39 checks, US = 31 checks, Eurocode = 31 checks verified**) and expanded `SetupReviewChecks.Run()`:

- **Jurisdiction isolation (`TallCodeProfile.EnsureSingleJurisdiction`):** Confirmed mixing Indian + US, Indian + Eurocode, or US + Eurocode throws `InvalidOperationException`. Verified generated HTML audit reports escape special characters (`Tower &lt;A &amp; B&gt;`) and contain zero cross-jurisdiction leakage.
- **Drift amplification & limits (shared `0.0028` elastic drift):** Indian IS 16700 (`amp = 1.0`, `0.0028 <= 0.0040`, PASS); US ASCE 7-22 (`Cd = 5.5, Ie = 1.0`, `0.0154 <= 0.0200`, PASS); Eurocode 8 (`q = 3.9, nu = 0.50 -> amp = 1.95`, `0.00546 > 0.0050`, FAIL).
- **P-Delta stability (`L01`, `P = 180,000 kN`, `V = 4,000 kN`):** At `d_el = 0.0020`, Indian gives `theta = 0.090` (`PASS_NO_AMP`), ASCE 7-22 gives `0.090 <= 0.10` (`PASS_NO_AMP`), still passes at `d_el = 0.00215` (`theta = 0.09675`; `0.5/5.5 = 0.0909`, but 12.8.7 does not ask for less than `0.10`) and fails at `d_el = 0.00225` (`theta = 0.10125 -> FAIL_UNSTABLE`), and Eurocode 8 Eq. 4.28 (`q = 3.9` without SLS `nu`) gives `0.351` (`FAIL_UNSTABLE`) while `d_el = 0.0010` gives `0.1755` (`PASS_AMPLIFY_1.21x`).
- **Torsion, plan aspect, base shear scaling & RC detailing:** Verified IS `Delta_max/Delta_min = 1.4444` vs US/EC `Delta_max/Delta_avg = 1.1818`, IS Table 5 torsional-period OR-condition (`T_theta = 2.15 s > 2.00 s -> IRREGULAR_TORSION_PERIOD`), plan aspect `L/B = 4.5` passing IS/US (`<= 5.0`) and flagging `REVIEW_IRREGULAR` in EC8 (`<= 4.0`), `Vdyn/Vstat = 0.90` scaling `1.1111` in IS/US vs `1.000` in EC8 (`85%`), column axial cap differentiation (`Pu = 9,500 kN` on `800×800` M40: PASS IS `0.371 <= 0.40`, FAIL ACI `0.371 > 0.35`, FAIL EC8 `vd = 0.655 > 0.65`), SCWB caps (`1.40 / 1.20 / 1.30`), wall boundary element trigger (`22.86 > 8.0 MPa`), and differential shortening tilt (`12/6000 = 0.002` PASS vs `16/6000 = 0.00267` FAIL).
- **Multi-code concrete stiffness modifiers (`SetupReviewChecks`):** Verified all IS 16700:2023 Table 5/6, ACI 318-19 Table 6.6.3.1.1(a)/(b) + TBI Backstay, and EN 1998-1 Cl. 4.3.1(7) / EN 1992-1-1 presets plus `ModifierProfile.Validate()` round-trips.

Live ETABS 24 end-to-end UI extraction (`TallBuildingStudioForm.ExtractFromEtabs`) against a running analyzed tall-building model remains open for interactive session verification on a working model copy.

## All-priority engineering and API bug remediation

All five `.csproj` targets (`csietabsplugin.csproj`, `src/EtabsWindAutomation/EtabsWindAutomation.csproj`, `src/Launcher/Launcher.csproj`, `src/Etabs24Checks/Etabs24Checks.csproj`, and `src/EtabsWindAutomation.SmokeTests/EtabsWindAutomation.SmokeTests.csproj`) compiled in `Release | x64` against local ETABS 24 (`ETABSv1.dll`) with **0 warnings and 0 errors** (no manual `-p:EtabsApiPath` override needed).

COM-independent smoke suite (`dotnet run --project src/EtabsWindAutomation.SmokeTests/EtabsWindAutomation.SmokeTests.csproj`) passed all existing and newly added independent hand-calculated checks:
- **Continuous slab deflection (`Is456DeflectionEngine`):** Uncracked `M = 8 kNm/m`, `L = 4000 mm`, `D = 200 mm`, `fck = 25 MPa`: Cases 1 & 5 (both X ends continuous, `alpha = 3/48`) gave `0.480000 mm` (previously `0.160 mm`); Case 3 (one end continuous, `alpha = 4/48`) gave `0.640000 mm`; SS Case (`alpha = 5/48`) retained `0.800000 mm` (tolerance `1e-8 mm`).
- **Square continuous slab, Cl. 22.2(b) cap, Table 26 & Flat Slab:** 4000×4000 mm Case 1 slab with 230 mm supports returned `CANDIDATE` (previously aborted); 8000 mm c/c span with 650 mm supports returned exact `7350 mm` clear span via `600 mm` cap; Table 26 Case 5 (`ly/lx = 1.4`) returned `0.044`; 6000×8000 mm drop-panel flat slab governed on longer `Ly` span (`Ast_y > Ast_x`) and evaluated second critical perimeter `tv_drop`.
- **IS 875 (Part 3):2015 wind (`Is875WindCalculator`):** Preserved all 5 terrace/Story-4 workbook checks (`1098.884`, `779.119`, `654.307`, `254.922`, `103.599 kN`) while restoring cross-wind base moment equilibrium across all 22 storeys: `sum(z_i * Fc_i) = 748,344.6 kNm` vs `Mc = 747,506.0 kNm` (`0.11%` trapezoidal error, previously ~75% short). Terrain Cat 4 low-elevation (`z = 2.0 m`) remained finite and positive via `z_min = 30 m`.
- **Detailing & seismic review (`DetailEngine`, `SeismicReviewEngine`):** Verified torsion steel addition (`top >= 700 mm²`, `bot >= 600 mm²`, `shear >= 1100 mm²/m`), IS 13920 Cl. 6.2.3 ductile beam minimums (`bot >= 600 mm²`, `through >= 300 mm²`), Cl. 10.4.1 wall boundary trigger (`6.4 > 6.0 MPa` required, `5.5 MPa` not required), Cl. 7.4.1/7.4.8 column confinement pass/fail discrimination, and IS 1893 Table 5 torsional-first-mode flagging when edge ratio `<= 1.5`.
- **IS 16700:2023 stiffness modifiers (`SetupReviewChecks`):** Verified Table 6 Upper-Bound (`0.50` `F11..M12` on walls & slabs) and Lower-Bound (`0.15` `F11..M12` preserving mass/weight), compatibility torsion `J = 0.01` accepted while `< 0.001` rejected, and `HasDoubleReduction` / `EffectiveProduct` catching `0.35 × 0.35 = 0.1225` double-cracking.

Live ETABS 24 writeback verification (`LoadCombinationCreator`, `LoadAssigner`, `SetupReviewCases` solver option) remains open for a disposable test model with engineer approval.

# Validation | 2026-12-13

## Workflow expansion

An export check reopened a sample XLSX using an independent reader. Storeys contained numeric 140.5 and Inputs retained a formula-like pattern name as text. A ten-column sample passed through desktop Word to DOCX and a two-page PDF. Both outputs retained the last column heading and the test row. This does not verify all print layouts.

The launcher Release build compiles the .NET 8 plugin against the ETABS 24 API. The smoke executable checks the numerical cases in [engineering decisions](ENGINEERING_DECISIONS.md), including malformed or missing input. It checks partial-span frame loads in DXF and printable HTML, a connected T junction and a disconnected coincident joint, as well as workbook structure, numeric values and literal text. A construction sequence with vertical pours on days 0 and 7, slabs on 3 and 10, finishes on 31 and 38 and occupancy on 38 gives seven distinct days including a final day of 403.

A separate local Windows check used a simulated API and rendered 19 form configurations. It populated the static wind, combination and calendar preview tables. The mock rejected model writes and observed none. This exercise did not submit confirmed changes, create solver results or demonstrate equivalence to another product.

Open checks on a reviewed copy include output filters and table schema, SI and US-unit comparisons, multiple towers and diaphragms, round-trip modifier and mass-source changes, Ritz loads, spectrum scaling, group membership and release stability. Verify simultaneous actions, load signs, station positions, link layout, cover, bar fit and actual detail drawings before any project use. No automatic model unlock or plugin deployment.

## Principal axes and equivalent storey loads

The Release launcher and plugin compile against ETABS 24. The COM-independent smoke executable checks a signed 135° modal peak between samples, equal-period CQC and SRSS, an ambiguous orthogonal pair and spectrum breakpoints. It also checks duplicate floor areas in mm², overlapping gravity cases, the base-reaction review threshold, a missing cut, mixed loads and the 140 mm weighted example in [engineering decisions](ENGINEERING_DECISIONS.md).

Offline checks rendered both forms, bound the results grid and inspected a sample workbook from the shared export writer. The worksheet contained the expected four rows and no formulas for a formula-like text value.

Live validation remains open. Compare the chosen modal case, mass, signs and output selection with the ETABS results. Verify the tower, force units, floor areas, overrides, bottom P at every level, base reaction and repeated load patterns on an analysed benchmark. Confirm the model and output selection are unchanged. These checks establish no engineering approval.

`dotnet run --project src/EtabsWindAutomation.SmokeTests` passed five existing workbook comparisons after removing the test dependency on ETABS 23. Non-finite outputs now fail. X terrace along, X story 4 along, X terrace cross, Y terrace along and cross: 1098.884, 779.119, 654.307, 254.922, 103.599 kN; tolerance 0.75 kN. Root build passed with `dotnet build csietabsplugin.csproj "-p:EtabsApiPath=C:/Program Files/Computers and Structures/ETABS 24/ETABSv1.dll"`.

## Gravity regression checks

The smoke executable links the actual gravity writer, reader, geometry, slab and wind story routines to in-memory CSI fixtures. No CSI binary is required. Run the commands above in each repository.

- Simply supported 1 m strip: E = 25,000 N/mm2, D = 200 mm, I = 666,666,667 mm4, L = 4,000 mm, M = 8 kNm. Subtract the zero-load shrinkage baseline: 5ML^2/(48EI) = 0.800 mm, previously 0.160 mm. Tolerance 1e-8 mm.
- 3 x 7 m roof with 200 mm supports, 150 mm M25 slab, Fe500, cover 20 mm and 10 mm X bars: d = 125 mm, effective span 2.925 m. 1.5(0.150 x 25 + 1.5 + 3) = 12.375 kPa. Simply supported M = wL^2/8 = 13.23448 kNm/m. Annex G expression gives 253.8226 mm2/m (tolerance 0.01). No thickness change.
- In N-mm, 1.5 and 3 kPa give 0.0015 and 0.003 N/mm2. Four perimeter beams receive 8 N/mm. No wall, opening, diagonal or column assignment. Repeat, simulate a failed write, reverse global Z, remove loads and check kip-ft conversions. In kN-m the wind reader includes the 6 m roof above the 3 m floor.
- Fe550, M25, b = 1000 mm, d = 100 mm: limiting strain ratio 0.0035/(0.0055 + 0.87 x 550/200000) gives 32.48 kNm/m. Reject 33. At 13 m, the live-only uncracked strip with M = 20 kNm exceeds the 20 mm post-finish limit but not the 52 mm total limit. The equal-support square regression checks 180 mm2/m gross minimum steel on each axis, not the full Table 26 dataset.
- Invalid Table 26 case, unavailable bar arrangement, rejected thickness trials, locked model and changed source section cannot justify a write. The failed 150 mm trial series ends at 340 mm and retains 150 mm, not an untested 350 mm.
- End-to-end increase: use the same roof with a selected 20 mm X bar. Existing 150 mm is below 8 x 20; next trial 160 mm gives d = 130, Leff = 2.930 m, wu = 12.75 kPa, M = 13.68218 kNm/m, Ast = 251.826 mm2/m. Verify the assigned section and its material/thickness by readback. A simulated successful API return with no change must not count as applied. No live write or engineering acceptance implied.

## Seismic checks (India, IS 1893 Part 1:2016)

- [Clause 6.4.2](https://www.cracindia.in/admin/uploads/IS-1893---part-1.pdf#page=12): separate 5% static and response spectrum ordinates at 0.05 s (2.5 vs 1.75); medium at 2 s = 0.68; hard, medium, soft after 4 s = 0.25, 0.34, 0.42. [Table 7](https://nfrlyconstruction.org/uploads/File/Codes/17072023-30_147_IS_1893-part-1-2016-1.pdf_504314034.pdf#page=21): for W = 10,000 kN check 70, 110, 160, 240 kN by zone II to V. Audit only, no automatic base shear scaling.
- [CSI response spectrum case](https://docs.csiamerica.com/help-files/etabs/Menus/Define/Load_Cases/Response_Spectrum.htm): for a dimensionless Sa/g function, III, I = 1, R = 5, scale = 9.80665 x 0.16 / 10 = 0.1569064 m/s2 = 156.9064 mm/s2. Global U1 and U2 both at zero degrees. Do not apply g twice.
- ETABS 24 local interface inspection found GetValues but no cFunctionRS.SetUser. Verify the existing 5% dimensionless spectrum before configuring cases. No mass-source replacement: review mass source including roof live load, mode participation, damping, combinations, eccentricity and dynamic base shear against applicable edition and amendments. No live model test; qualified review required.

## Member Selection & Releases

The new form lists frame names, labels, stories, design orientations, sections, and current end releases. Users filter by story/type and check the exact frames to change. Assign adds the checked local DOFs, Replace sets the full I/J release pattern, and Clear removes all releases. The brace preset checks R2/M2 and R3/M3 at both ends; no member is checked automatically.

The local ETABS 24 ETABSv1 interface exposes GetLabelFromName, GetDesignOrientation, GetReleases, SetReleases, SetSelected, and GetModelIsLocked. CSI documents the six release indices as U1, U2, U3, R1, R2, R3 and identifies SetReleases as an end-release / partial-fixity assignment. [SetReleases API](https://docs.csiamerica.com/help-files/etabs-api-2016/html/967eb7da-6e42-0708-a4e9-00a61d506575.htm) · [GetLabelFromName API](https://docs.csiamerica.com/help-files/etabs-api-2016/html/d94c2245-0b92-e37d-51c8-32d008400ef2.htm)

Build check: `dotnet build csietabsplugin.csproj -p:EtabsApiPath='C:/Program Files/Computers and Structures/ETABS 24/ETABSv1.dll'` succeeded with 0 warnings and 0 errors.

Not verified: live ETABS selection, release assignments, solver stability, or behavior on other ETABS versions. The tool checks the model lock state, does not unlock/save/analyze, requires user confirmation before edits, and reads back each assignment. Qualified review and a disposable-model analysis are still required before use.

## Model Tables, session reports and DXF

Release build against the ETABS 24 API succeeded with zero warnings and errors. The COM-independent smoke program passed, including HTML escaping and a 3 × 7 m roof at 6 m with an opening and a vertical 3 × 3 m wall. The Office pattern's −0.003 N/mm² in global Z must display as +3 kPa down. The wall starts at the upper left in the elevation and has no uniform assignment. The opening is omitted.

On one running ETABS 24.0.0 model in kip-in, a local harness invoked the built assembly's read methods. The API offered 101 tables. The five sampled reads returned 15 story rows, 19 load pattern rows, 1 mass source row, 514 uniform area assignment rows and 36 frame release rows. A checked story table survived hiding and restoring it through search. The in-memory DXF contained 588 horizontal outlines, 199 vertical outlines, zero omissions and 514 load labels. Counts agree on this model. Individual coordinates and values were not independently verified. No model changes or analysis were performed.

The drawing uses [closed polylines](https://help.autodesk.com/cloudhelp/2024/ENU/AutoCAD-DXF/files/GUID-748FC305-F3F2-4F74-825A-61F04D757A50.htm) and [text](https://help.autodesk.com/cloudhelp/2023/ENU/AutoCAD-DXF/files/GUID-62E5383D-8A14-47B4-BFC4-35824CAE8363.htm). Elevations are grouped to the nearest mm. A corner average can put labels outside a concave floor. CAD import, overlaps and full submission drawings remain unverified.

Desktop Word converted a synthetic HTML sample using [Word format IDs](https://learn.microsoft.com/en-us/office/vba/api/word.wdsaveformat). The DOCX contained the sample heading and the PDF had a valid signature and end marker. Printing, page layout, wide tables, ETABS plugin registration and the complete interactive export workflow remain unverified. Model Tables reads the current ETABS display selection while logs and slab results come from session state. The export performs no new design checks.

## Search, launcher and drafting increment

Both Release targets built against ETABS 24 with zero warnings or errors. A read-only harness enumerated one running instance through the launcher, constructed the main form with nine tabs and 21 tool entries, and read 15 storeys and 86 level beams on the sampled storey. It returned one mass source row and 3,143 modifier rows (2,052 frames, 787 shells, 300 frame sections, 4 shell sections), with no reported read errors. No stiffness changes, analysis, design or model saves were performed. Printable output contained 210 sections, 625 polygons after grouping and no omitted areas. Browser pagination and CAD import remain unverified.

The supplied rectangular example has 3 and 4 bars per face. Counting corners once gives 2 × (3 + 4 − 2) = 10. Main-bar cover 40 mm less an 8 mm hoop gives 32 mm. Both matched the form. The drawing uses manually specified hoop zones and nominal pitch. It does not determine tie layouts, hook lengths or adequacy. The reported 65 mm pitch is an example input only. The Excel stream produced five parseable XML parts. Opening in Excel, drawing accuracy and detailed beam results on a designed model remain unchecked.

The offline smoke program covers all eight review sheets. Two floors with dead loads 500 and 900 kN over 100 and 300 m², at 25 kN/m³, give 200 mm on the first floor and 140 mm over both. Live loads of 200 and 300 kN give 1.25 kPa area-weighted. The entered loads must be incremental and already reconciled with the areas. The other fixtures include signed shears, zero edge displacement and a negative drift peak at step 2. These are arithmetic and data-handling checks only.

Peak summaries keep one original row for each component and case group. Do not combine independent peaks as a simultaneous vector. Peak modal mass does not identify a fundamental mode by itself. The source model had no analysis output available for a live check. [CSI modal participation](https://docs.csiamerica.com/manuals/etabs/Analysis%20Reference.pdf#page=399), [rigidity results](https://docs.csiamerica.com/help-files/etabs/Menus/Analyze/Set_Load_Cases_to_Run.htm), [beam summaries](https://docs.csiamerica.com/help-files/etabs-api-2016/html/c3556046-fd3f-4559-7659-966eb731ea4c.htm).

## Limits

**Slab identity.** Both plugins failed the same overwrite fixture before the change. Both now pass SlabChecks.cs and all five existing wind comparisons; both root builds passed against ETABS 24. The smoke project links the production updater to a simulated case-insensitive CSI property table, not a live model. Seed two existing M40 sections at 180 and 190 mm. Four panels (200/M25, 200/M30, 200.4/M25, 200/M25) must create exactly three new definitions, preserve both originals and reuse the first assignment. Check changed cached definitions, list/write failures, retry, absent material, invalid thickness and unknown units. Independently, 304.8 mm = 30.48 cm = 0.3048 m = 12 in = 1 ft (absolute tolerance 1e-10 in display units).

Interface invariant only; no load case, code edition or amendment involved. No live round trip, concurrency, rollback, analysis or design approval tested. Wind comparisons are not independent standard validation.

## StructDesk reference integration, 2026-12-25

- ETABS Helper Release build against the local ETABS 24 API passed with zero warnings and errors.
- The COM-independent engineering smoke program passed. The mesh suite passed 10 checks, hub/setup passed 41, and the typed-result and detail/report suites passed. These include manual opening geometry and CSI release-pattern rejection fixtures.
- Native release assignment is compiled against the installed API and requires an unlocked model, reviewed local axes, explicit confirmation and readback. It has not been exercised in ETABS. No ETABS session, analysis, save or model modification was performed in this pass.
- Eccentricity proposals and evidence tables are review outputs. Static auto-seismic, floor override and staged construction write parity remain incomplete. See the [coverage table](STRUCTDESK_PARITY.md).

# Seismic, staged construction and detailing update

Release build against ETABS 24 succeeded with zero warnings and errors. The 31 offline `--structdesk-offline` checks cover signed force distribution, stage input rejection, table preservation, multiple overwrite rows, bar quantities, joint bar coordinates and form initialization. The hub suite passed 41 navigation/setup checks across 38 routes. The detail/report and COM-independent wind and engineering smoke suites passed.

No ETABS instance was attached. Native seismic and eccentricity table imports, staged cases, geometry reads and output readback remain unverified in ETABS. Run these on a saved, disposable model before production use. The tools never automatically unlock, save or analyse the model.
