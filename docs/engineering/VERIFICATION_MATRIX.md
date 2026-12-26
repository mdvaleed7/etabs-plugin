# Helper workflow comparison against the December 25 source

These are drafting and data-integrity benchmarks. Existing IS 456 and IS 13920 design assumptions remain subject to the checks below. The following geometric checks use no new code coefficients.

| Item | Independent example | Hold |
|---|---|---|
| Shared reinforcement row | 300 mm width, 30 mm cover and 10 mm link leave 220 mm. Two 20 mm through bars at 50 and 250 mm and one 16 mm extra at 150 mm give 82 mm clear on each side. Total area is 264π mm². | Do not move the through bars between demand zones. Enforce combined counts, pair clearances and depth. |
| Shared cage | Two otherwise compatible members keep separate identity, signed case records and source. Changing a diameter invalidates previous cuts. | No propagation across sizes, grades or local axes. |
| Grouped wall | Two identical assemblies require twice the single-member count per zone. Opposite unequal boundary arrangements are distinct. | Missing cuts must remain partial. |
| Wind transfer | 40 m² divided into 10 and 30 m². At 3 m, 80 kN along at 25/75 percent gives 20 and 60 kN. Across −20 kN at 60/40 gives −12 and −8 kN and moments −36 and −24 kNm. | Check independent shares, total areas and duplicate paths. No pressure coefficients are derived. |
| Continuous mixed BBS | Two collinear spans 5000 mm long with reversed second native direction make a single 10000 mm straight tangent per matched through bar when end extensions are zero. | Reject turns in plan, interior bends, unmatched cross-sections, duplicate or ambiguous joints. |
| End vectors | A 3 m member has a unique J row at 3 m from I. Reject two rows, an offset station or a Max result. | Native import restricted to selected finished linear static cases with no step envelope. |
| Mesh roster | A 4 m × 3 m rectangle less a 1 m × 1 m hole has 11 m² of solid cells. | Manual U/V size transfer does not copy openings or native connectivity. |
| Modal selection | Given D/M1/M2/L with flags 1/1/0/0, activating only M2 among modes yields 1/0/1/0. | Check dependencies in ETABS. Never run automatically. |
| Table changes | Changing a user period on two override rows must keep both storey IDs. Copy spectrum options between cases with the same modal case while retaining distinct acceleration factors. | No conversion of automatic periods. No inference of design criteria from another case. |

# Recovery increment 6, 2026-12-25

| Scope | Benchmark | Status |
|---|---|---|
| Named mass review | A unit DEAD factor with unit self weight and element mass flags overlap. A 0.25 LIVE factor with zero self weight does not. | PASS offline. [CSI load case mass-source guidance](https://docs.csiamerica.com/help-files/etabs/Menus/Define/Load_Cases/Load_Case_Data_Form.htm). |

# Recovery increment 5, 2026-12-25

| Scope | Benchmark | Status |
|---|---|---|
| Signed shear | +40 −10 −15 = +15 kN, with zero residual against +15 kN. A vertical frame bottom face reverses +10 kN projected shear. | PASS offline. [CSI frame force conventions](https://docs.csiamerica.com/help-files/sap/Output/Frame_Element_Internal_Forces_Output_Conventions.htm) and [pier force API](https://docs.csiamerica.com/help-files/etabs-api-2016/html/6c5da264-984c-a884-32ca-2371d5120f0a.htm). Native sign mapping requires review. |

# Recovery increment 4, 2026-12-25

| Scope | Benchmark | Status |
|---|---|---|
| Wall density geometry | Two 4 m² squares overlapping by 2 m², less a 1 m² opening, give 5 m². A 0.02 m² centered intersection is shared equally. | PASS offline |

Floor geometry uses [CSI area-object boundaries](https://docs.csiamerica.com/help-files/etabs-api-2016/html/0344eb09-3c29-0704-7558-89b339033df6.htm) and opening flags. IS 1893 (Part 1):2016, 7.10.4 addresses wall plan density. The existing directional projection and equal ownership are review assumptions.

# Recovery increment 3, 2026-12-25

| Scope | Benchmark | Status |
|---|---|---|
| Signed drift | Upper −5 mm and lower +3 mm at the same XY gives −8 mm. Coincident or 10 mm offset joints and unverified concurrency are held. | PASS offline |

# Recovery increment 2, 2026-12-25

| Scope | Benchmark | Status |
|---|---|---|
| CAD underlay | Rotate a 1 m line by 90° and translate it to (1000, 2000) mm. Reject mismatched units and report unsupported text. | PASS offline. DXF/HTML output checked. |

# Recovery increment 1, 2026-12-25

| Scope | Benchmark | Status |
|---|---|---|
| Report bundle | Different known model paths must be rejected. Result and input snapshots remain associated. | PASS offline |
| Report drawings | A 2 × 2 PNG changes the bundle digest, appears in HTML and materializes as a local Word input image. | PASS offline. Word rendering untested. |

# StructDesk parity follow-up, 2026-12-25

| Scope | Independent benchmark | Status |
|---|---|---|
| Construction timing | Two storeys, 7-day cycle and 3-day vertical lead give starts at 0, 3, 7 and 10 days. Completion plus 5 days gives finishes at day 19; occupancy 2 days later is day 21. | PASS offline |
| Staged combinations | For dead and live factors 1.2 and sustained live fraction 0.25, the staged factor is 1.2 and residual live factor is 0.9. Unequal dead factors and uplift are held. | PASS offline |
| Plan underlay | A 10-pixel downward calibration mapped to 10 mm global X gives a=0, b=1 and zero translation. | PASS offline |
| Typical floor grouping | Equal global geometry and loads with different object names group together. Local-axis loads remain separate. | PASS offline |
| Named mass sources | Copy a source without changing the original default, and reject duplicate load rows or invalid options. | PASS offline |
| Native staged and material operations | CSI stage operations, end-of-stage settings and ETABS 24 signatures. | COMPILE ONLY, no live model |

See [parity scope](STRUCTDESK_PARITY.md) and [validation](VALIDATION.md).

# StructDesk reference review

| Scope | Reference and benchmark | Status |
|---|---|---|
| Directional eccentricity candidates | IS 1893 (Part 1):2016 7.8.2. At 2 m offset and 20 m transverse width, candidates are 4 m and 1 m. At zero offset they are ±1 m. | Offline arithmetic and overflow checks passed. Native centre and width applicability remain unverified. |
| Mass self-weight overlap | CSI mass-source options and GetMassSource_1 / GetSelfWTMultiplier. Element mass plus a contributing self-weight pattern prompts review. | Existing offline mass-rule fixtures passed. New native read view compiled; live source association not checked. |
| Hub search | Multi-word section search, 41 offline navigation/setup checks. | Passed offscreen. |

See [reference review](STRUCTDESK_REFERENCE_REVIEW.md) for scope and sources.

# Current preview verification summary

| ID | Test scope | Current status |
|---|---|---|
| PRE-01 | Full COM-independent engineering smoke suite; signed loads, mesh planning, design review arithmetic, secondary per-end classification | Offline only |
| PRE-02 | Typed result, report, hub and mesh guards against the local ETABS24 API build | Compile/offscreen only |
| PRE-03 | Report input/source digests, named shell set projection, anchored beam numbering and stale-state invalidation | Offline fixture; native rendering and reads remain NOT CHECKED |

No test row constitutes production qualification. Earlier matrix below is historical and may describe narrower or superseded checks.

---

# Engineering Verification Matrix — `etabs-plugin` (`EtabsHelper`)

**Last Verified:** 2026-12-21 (`audit/optistruct-master-qa`)  
**Verification Legend:** `PASS (Offline/CI)` = executed automatically without COM | `PASS (Compile Only)` = built against local ETABS 24 `ETABSv1.dll` | `NOT CHECKED (Live ETABS 24)` = requires live analyzed `.edb` session & user permission.

| ID | Calculation / Check | Authoritative Source | Implementation | Independent Benchmark & Expected | Tolerance | Status |
|---|---|---|---|---|---|---|
| EP-01 | Along-wind & cross-wind gust forces (`k1`, `k2`, `k3`, `Cf`, `Cfs`, `Mc`) | IS 875 (Part 3):2015 Cl. 6.3, 7.4, 9.1, 10.2–10.3, Tables 1–4 & 33, Figs. 4, 10–11 | `src/EtabsWindAutomation/Is875WindCalculator.cs`, `Is875WindStudioEngine.cs`, `Is875CodeTables.cs` | 22-storey workbook (`1098.884`, `779.119`, `654.307`, `254.922`, `103.599 kN`); `sum(z*Fc) = 748,344.6` vs `Mc = 747,506.0 kN·m` (`0.11%`); 30-storey Wind Studio `Mc` error `0.01%`, Cat-4 `z_min = 30 m` | `<= 0.75 kN` (workbook), `<= 1%` (`Mc`) | **PASS (Offline/CI)** (`SmokeTests`, `WindStudioChecks`) |
| EP-02 | Continuous & SS one-way/two-way slab deflection | IS 456:2000 Annex C & Cl. 23.2 | `Is456DeflectionEngine.cs` | `M = 8 kN·m/m`, `L = 4000 mm`, `D = 200 mm`, `M25`: SS `0.800 mm`, 1-end cont `0.640 mm`, 2-end cont `0.480 mm` | `1e-8 mm` | **PASS (Offline/CI)** (`DesignChecks`) |
| EP-03 | Two-way slab moments, effective span & flexure | IS 456:2000 Table 26, Cl. 22.2(b), Annex G | `Is456Table26.cs`, `EffectiveSpanCalculator.cs`, `SlabDesignEngine.cs`, `ReinforcementDesignEngine.cs` | `3×7 m` roof (`M25/Fe500`, `150 mm`): `M = 13.23448 kN·m/m`, `Ast = 253.8226 mm²/m`; Table 26 Case 5 (`1.4`) = `0.044`; Cl. 22.2(b) `600 mm` support cap | `0.01 mm²/m` | **PASS (Offline/CI)** (`DesignChecks`) |
| EP-04 | Flat slab DDM moments & two-perimeter punching shear | IS 456:2000 Cl. 31.4 & Cl. 31.6.3.1 | `FlatSlabEngine.cs` | `6000×8000 mm` drop-panel slab: longer `Ly` governs (`Ast_y > Ast_x`); checks column face + drop edge perimeters | Exact inequality | **PASS (Offline/CI)** (`DesignChecks`) |
| EP-05 | IS 1893 spectra (`Sa/g`), Table 7 min `Vb/W` & RS scale | IS 1893 (Part 1):2016 Cl. 6.4.2, Table 7 | `SeismicHelper.cs`, `SeismicReviewEngine.cs` | `0.05 s`: `2.5` static vs `1.75` RS; Zone II–V min `Vb` (`70/110/160/240 kN` @ `10,000 kN`); Zone III `I=1, R=5` RS scale `0.1569064 m/s²` | `1e-6` | **PASS (Offline/CI)** (`SeismicReviewChecks`) |
| EP-06 | Multi-jurisdiction tall building checks (drift, P-Delta, torsion, axial, SCWB) | IS 16700:2023, ACI 318-19 / ASCE 7-22, EN 1992-1-1 / EN 1998-1 | `TallBuildingCodeProfiles.cs`, `TallBuildingAutomationEngine.cs` | 101 verified checks (`IS=39, US=31, EC=31`); single-jurisdiction guard rejects cross-code mixing | `<= 1e-3` | **PASS (Offline/CI)** (`TallBuildingChecks`) |
| EP-07 | Concrete cracked stiffness modifiers (ULS/SLS, Upper/Lower bound) | IS 16700:2023 Tables 5–6, ACI 318-19 Table 6.6.3.1.1(a)/(b), EN 1998-1 Cl. 4.3.1(7) | `SetupReviewMath.cs`, `SetupReviewModifiers.cs` | Preset validation, double-reduction detector (`0.35×0.35 = 0.1225`), compatibility torsion floor `J >= 0.001` | Exact | **PASS (Offline/CI)** (`SetupReviewChecks`) |
| EP-08 | Ductile column confinement, shear wall BE & beam detailing | IS 13920:2016 Cl. 6.2.3, 6.3.5, 7.4, 7.6.1(c), 10.4.1; IS 456 Cl. 26.2.1 | `ConfinementWallEngine.cs`, `DetailEngine.cs` | `800×800` M40 col (`T12 @ 100 mm`, `V = 194.44 kN`); `5000×300` wall BE (`Lb = 1450 mm`); `Ld = 970.98 mm` (T20/M25/Fe500) | `<= 0.1 mm` | **PASS (Offline/CI)** (`ConfinementShorteningChecks`, `DetailChecks`) |
| EP-09 | Time-dependent axial shortening & presetting camber | fib Model Code 2010 & IS 456:2000 Cl. 6.2.3–6.2.5 | `AxialShorteningEngine.cs` | 20-storey column-vs-wall stack: `ColPost = 32.3 mm > WallPost`, grouped presetting residual `4.2 mm` | `<= 0.1 mm` | **PASS (Offline/CI)** (`ConfinementShorteningChecks`) |
| EP-10 | Slab property writeback, unit scaling & HTML/XLSX/DXF export | CSI ETABS OAPI (`ETABSv1.dll` v24) | `EtabsModelUpdater.cs`, `GravityUnits.cs`, `HtmlReportGenerator.cs`, `FloorLoadDiagramExporter.cs` | Mocked CSI property-table invariants, `304.8 mm = 1 ft` (`1e-10`), `WebUtility.HtmlEncode` escaping | `1e-10` | **PASS (Mocked CI)** / **NOT CHECKED (Live ETABS 24 Writeback)** |

## StructDesk integration checks, 2026-12-25

| Scope | Evidence | Status |
|---|---|---|
| Manual rectangular mesh with an interior opening | 4 × 3 m panel with 1 × 1 m opening, plus invalid geometry rejection | PASS (Offline mesh suite) |
| Release pattern exclusions | Reject both-end U1 and CSI-described R2/U3 and R3/U2 combinations | PASS (Offline detail/report suite) |
| Release assignment | ETABS 24 SetReleases signature and readback compiled; no model used | COMPILE ONLY |
| Evidence review and eccentricity proposals | Release build and existing analytical smoke fixtures | COMPILE / OFFLINE ONLY; native outputs not checked |
| Hub navigation | 32 unique routes and 41 navigation/setup checks | PASS (Offline hub suite) |

## Seismic generation, construction and detailing

| Scope | Basis and independent benchmark | Evidence |
|---|---|---|
| Equivalent static forces | [IS 1893 (Part 1):2016](https://www.cracindia.in/admin/uploads/IS-1893---part-1.pdf#page=23) 7.6.3(a), 7.8.2. Two 100 kN floors at 3 and 6 m give a 1:4 force split. For 100 kN X shear and 2 m signed offset across 20 m, the first floor receives 20 kN and −80 kN·m about a joint at the origin. | PASS (offline `--structdesk-offline`); single rigid diaphragm per floor, reviewed input weights and centres. Native results not checked. |
| Native seismic patterns | CSI ETABS 24 installed table keys, IS 1893 2016 auto-seismic and Load Pattern Definitions. New patterns copy reviewed native template settings. | COMPILE ONLY; no native writes or solver runs. |
| Eccentricity table edits | CSI ETABS 24 installed `OverStory`, `OverDiaph`, `OverEcc` / `OverEccen` fields. 0.05 m = 50 mm, with unrelated fields preserved. | PASS (offline merge and rejection checks); native import and readback untested. |
| Staged construction | [CSI staged operations](https://web.wiki.csiamerica.com/wiki/spaces/kb/pages/2011053/Staged-construction+operations), [CSI stage API](https://docs.csiamerica.com/help-files/etabs-api-2016/html/dcc551ef-5b5d-383c-b0d8-22460db48676.htm). Add structure, load objects if new, and load earlier groups in later stages. | COMPILE ONLY; duplicate groups, future-group loads and invalid stage inputs rejected offline. Native case behavior untested. |
| Bar bending schedule | Centreline arc length rθ and steel mass πd²Lρ/4 in SI. A 40 mm centreline radius and 90° bend add 20π mm; T16 × 1000 mm at 7850 kg/m³ weighs 1.57834 kg. | PASS (offline arithmetic and invalid bend rejection). Fabrication allowances and reinforcement design require review. |
| Plans and joints | ETABS frame/area geometry, connectivity, local axes and releases. Joint bar sets use reviewed local coordinates and repeat offsets. | COMPILE / OFFLINE UI AND COORDINATE CHECKS ONLY; schematic views and manual reinforcement layout require engineering review. |
