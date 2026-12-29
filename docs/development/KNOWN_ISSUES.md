# Known Issues, Deliberate Scope Guards & Remaining Limitations

All items below are explicitly tracked with honest statuses (`VALIDATION PENDING` or `NOT CHECKED`) — none is presented as a qualified PASS.

## 1. Live Desktop / Write Verification Pending (`VALIDATION PENDING`)
1. **Live Model-Writing Round Trips on Disposable Unlocked `.EDB`:** The running ETABS 24 session (`building-02.mcp-copy.EDB`, `PID 32120`) is locked (`Locked = true`), and user safety rules forbid unlocking or mutating existing models. Live end-to-end Apply + readback verification of:
   - spectrum scaling and modal case editors
   remains `VALIDATION PENDING` on a dedicated unlocked disposable `.EDB` copy.
   - Tested live on 29 Dec 2026: load combinations and mass source (BENCHMARK_RESULTS section 7), seismic, eccentricity and static storey wind (section 8), staged construction (section 9). Each section lists what is not covered.
   - `StagedGeometryForm` cannot be used in ETABS 24.0.0: `ModifyUndeformedGeometry` ignores the case and stage it is given. The window detects this and restores the geometry.
   - The eccentricity and equivalent static seismic windows accept semi-rigid diaphragms since section 13. The equivalent static window still needs exactly one diaphragm on each storey.
   - Stiffness modifiers and member releases were tested live on 29 Dec 2026 (BENCHMARK_RESULTS section 6). Not covered: reviewed exact IS factors, the storey filter, and the secondary beam finder.
   - ETABS 24 clears the selection on every `GetTableForDisplayArray` call. Wrap any new call in `KeepSelection`.
2. **Native ETABS 24 Tools-Menu Plugin Load & Unload Test:** `EtabsHelper.Plugin.dll` compiles cleanly (`0 warnings, 0 errors`) with verified `EtabsHelper.Plugin.cPlugin : cPluginContract`, STA check, and single-fire `cPluginCallback.Finish`, but interactive loading via ETABS 24 **Tools → Add/Show Plugins** remains `VALIDATION PENDING`.
   - `WindStudioForm` writes were tested live on 29 Dec 2026 on scratch six-storey models (see BENCHMARK_RESULTS section 5). Not covered: semi-rigid diaphragms, ETABS tower names, setbacks, and the confirmation box itself.
3. **Live CSI SAFE 22 Import Verification:** `SAFE 22` (`C:\Program Files\Computers and Structures\SAFE 22\SAFE.exe`) is installed locally and `SAFEv1.dll` signatures are reflection-verified, but no SAFE 22 session was running during this audit (`safe_get_status` → disconnected). Live `.FDB` import of the exported Foundation Handoff JSON/CSV remains `VALIDATION PENDING`.
4. **`scripts/Test-InstallerFiles.ps1` PowerShell Version:** Requires PowerShell `7.4+` (`#requires -Version 7.4`), which is not installed on this machine (Windows PowerShell `5.1` only). Both `EtabsHelperSetup.csproj` and `PluginFileInstaller/Installer.csproj` compile with `0 warnings, 0 errors` on `.NET 8`.

## 2. Deliberate Engineering Scope Holds (`NOT CHECKED`)
1. **2D Flexible Raft / Mat Soil-Structure Interaction:** Intentionally **NOT** implemented in ETABS Helper (and explicitly throws `NotSupportedException` in `foundationplugin` `bd63074`, where SAFE handoff My convergence `7.36% > 2%` and torsion `-6.03 vs -12 kNm` remain held). Marked `NOT CHECKED` in UI, reports, and JSON handoff — delegate flexible rafts to CSI SAFE 22.
2. **Pile Caps, Foundation Settlements, Crack Width, Dowel Anchorage & Unbalanced Punching Moment Transfer:** Explicitly marked `NOT CHECKED` in `FoundationDemandEngine` / `FoundationHandoffForm`.
3. **Time-Dependent Concrete (`CEB-FIP 2010` / `fib MC2010`) Native ETABS 24 Setters & Staged Case Writes:** Preview and offline authoring contracts pass, and the assignments were read back and solved live (BENCHMARK_RESULTS section 9). The size of creep and shrinkage remains `NOT CHECKED`.
4. **IS 16700 Base Stiffness Profiles (`Tall ULS`, `Tall SLS`, `Frame ULS`):** Deliberately kept read-only reference profiles (`StiffnessUiChecks` enforces this); engineers must use the reviewed `IS project-reviewed effective factors` (`IsStiffnessReview.CustomBasis`) option with explicit edition/amendment evidence to unlock Apply.
5. **Modal Case Unselected Output Guard:** `DirectionSweepNative.Load` intentionally fails closed when `Modal` is Finished (`status=4`) but unselected in ETABS `Results.Setup` (`GetCaseSelectedForOutput == false`), rather than mutating output selection during read-only inspection.
6. **Desktop Word / PDF Report Pagination & `pdftoppm` Underlays:** DOCX/PDF export requires local Microsoft Word; PDF plan underlay rasterization requires `pdftoppm` on `PATH`.
7. **Mesh Automatic Assignment:** `MeshDesignerStudioForm` is intentionally read-only/preview-only (`MeshDesignerChecks` explicitly asserts no Apply button).
8. **IS 16700 and IS 13920 windows:** IS 16700 Amendment 1 (2025) is not covered. Reinforcement detailing is not read. L-shaped and other flanged piers are not judged for shear or length. Strong-column and joint shear rows use ETABS ratios and are limited as described in BENCHMARK_RESULTS section 14.
9. **ASCE 7 / ACI 318 high-rise window:** The clauses are those of ACI 318M-25, while ETABS 24 designs the joints by ACI 318-19. Base shear uses Method 2 of ASCE 7-22 12.8.1.1; a shear that only Method 1 allows is NOT CHECKED. Wind pressures, load combinations, vertical earthquake, weak storeys, the 25 % frame share, diaphragms, bars and boundary elements are not covered. Typed values are not stored; the export lists them.
10. **ETABS 24.0.0, analysis after a table edit:** After `ApplyEditedTables` and a save, `RunAnalysis` returns 1 until the model file is opened again. The edit is kept. Seen on scratch models through the API; the ETABS Run button was not tried. If analysis will not start after a table write, save the model and open it again.
