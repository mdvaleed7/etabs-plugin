# CSI OAPI Verification Matrix (`ETABSv1.dll` & `SAFEv1.dll`)

**Inspection Method:** Direct .NET metadata reflection against locally installed CSI assemblies plus compilation (`0 warnings, 0 errors`), offline tests, and read-only live ETABS 24.0.0 execution (`PID 32120`, `building-02.mcp-copy.EDB`).

- **Installed ETABS 24 Assembly:** `C:\Program Files\Computers and Structures\ETABS 24\ETABSv1.dll` — `ETABSv1, Version=1.0.0.0, PublicKeyToken=453d728ef24c6f5e`, **FileVersion `2.17.0.0`**
- **Installed SAFE 22 Assembly:** `C:\Program Files\Computers and Structures\SAFE 22\SAFEv1.dll` — CSI SAFE 22 (`SAFE.exe` installed; currently disconnected, live SAFE execution `VALIDATION PENDING`)

## 1. DLL-Signature-Verified CSI API Methods

| Interface & Method | Exact Reflected Signature (`ETABSv1.dll` 2.17.0.0) | SAFE 22 Parity | Used By | Evidence Level |
|---|---|---|---|---|
| `cPluginContract` (`cPlugin`) | `Main(ref cSapModel, ref cPluginCallback)`, `Info(ref String)` | Same contract | `cplugin.cs` (`EtabsHelper.Plugin.cPlugin`) | DLL-Verified + Compiled + Callback Unit-Tested; Live Tools-menu launch `VALIDATION PENDING` |
| `cHelper.GetObjectProcess` | `(String typeName, Int32 pid) -> cOAPI` | Yes | `Launcher`, `Etabs24Checks` | **Live Runtime Verified (ETABS 24 PID 32120)** |
| `cSapModel.GetModelFilename` | `(Boolean IncludePath) -> String` | Yes | `FluentHubWindow`, `ReportSource`, all studios | **Live Runtime Verified** |
| `cSapModel.GetPresentUnits` / `SetPresentUnits` | `() -> eUnits` / `(eUnits Units) -> Int32` | Yes | `GravityUnits`, all adapters | **Live Runtime Verified (Read)** |
| `cSapModel.GetModelIsLocked` / `SetModelIsLocked` | `() -> Boolean` / `(Boolean Lockit) -> Int32` | Yes | `ModelWriteGuard`, `ReportSource` | **Live Runtime Verified (Read; never auto-unlocked)** |
| `cSapModel.GetVersion` | `(String& Version, Double& MyVersionNumber) -> Int32` | Yes | `FoundationDemandEngine`, `MaterialOverrideEvidence` | **Live Runtime Verified (`24.0.0`)** |
| `cStory.GetNameList` / `GetStories_2` | `(Int32&, String[]&) -> Int32` / `(Double&, Int32&, String[]&, Double[]&, Double[]&, Boolean[]&, String[]&, Boolean[]&, Double[]&, Int32[]&) -> Int32` | Yes | `FluentHubWindow`, `EtabsModelExtractor`, `GravityInventory` | **Live Runtime Verified (`3 stories, top 9 m`)** |
| `cPointObj.GetNameList` / `GetRestraint` / `GetCoordCartesian` / `GetLocalAxes` | Exact `ref` arrays/scalars `-> Int32` | Yes | `FoundationDemandEngine.ReadRestrainedSupports`, `SeismicReviewForm` | **Live Runtime Verified (`4 UZ supports`)** |
| `cPointObj.SetLoadForce` / `GetLoadForce` / `DeleteLoadForce` | `(String, String, Double[]&, Boolean, String, eItemType) -> Int32`; `GetLoadForce(..., Double[]& F1..M3, eItemType) -> Int32` | Yes | `EtabsLoadApplier.ApplyStudio` (with post-write `GetLoadForce` readback), `StaticWindAssignment` | DLL-Verified + Compiled; Live Write `VALIDATION PENDING` |
| `cPointElm.GetTransformationMatrix` | `(String Name, Double[]& Value) -> Int32` | Yes | `FoundationDemandEngine.ExtractSupportReactions` | **Live Runtime Verified (identity global axes check)** |
| `cFrameObj.Count` / `GetNameList` / `GetReleases` / `SetReleases` | `Count(String) -> Int32`; `Get/SetReleases(String, Boolean[]& II, Boolean[]& JJ, Double[]&, Double[]&, [eItemType]) -> Int32` | Yes | `FrameReleaseService` (`MemberSelectionReleasesForm`) | **Live Runtime Verified (Read `24 frames`)**; Write `VALIDATION PENDING` |
| `cFrameObj.GetModifiers` / `SetModifiers` / `GetMaterialOverwrite` / `GetSection` | Exact `Double[]&` / `String&` signatures `-> Int32` | Yes | `SetupReviewModifiers`, `ModelAssignmentReview` | DLL-Verified + Compiled + `StiffnessUiChecks`; Live Write `VALIDATION PENDING` |
| `cPropFrame.GetModifiers` / `SetModifiers` & `cPropArea.GetModifiers` / `SetModifiers` | `(String Name, Double[]& Value) -> Int32` | Yes | `SetupReviewModifiers` | DLL-Verified + Compiled; Live Section Write `VALIDATION PENDING` |
| `cAreaObj.Count` / `GetNameList` / `GetLoadUniform` / `SetLoadUniform` | Exact signatures `-> Int32` | Yes | `FloorLoadDiagramExporter`, `SlabDesignEngine` | **Live Runtime Verified (Read `3 areas`, `9544 DXF chars`)** |
| `cLoadPatterns.GetNameList` / `Add` / `GetLoadType` / `GetSelfWTMultiplier` | Exact `eLoadPatternType` signatures `-> Int32` | Yes | `GravityInventory`, `LoadPatternCreator`, `SeismicWriteForm` | **Live Runtime Verified (Read `4 patterns`)** |
| `cLoadCases.GetNameList` / `GetTypeOAPI` | `(Int32&, String[]&, eLoadCaseType) -> Int32`; `(String, eLoadCaseType&, Int32&) -> Int32` | Yes | `FoundationDemandEngine`, `GravityInventory` | **Live Runtime Verified (`5 cases`)** |
| `cCaseModalEigen` / `cCaseModalRitz` / `cCaseResponseSpectrum` | `SetCase`, `Get/SetNumberModes`, `Get/SetLoads` (`GetCase` does NOT exist in OAPI — verified!) | Yes | `SetupReviewForm(3/7)` | DLL-Verified + Compiled |
| `cCaseStaticNonlinearStaged` | `SetCase`, `Get/SetStageDefinitions_2`, `Get/SetStageData_2` | Yes | `StagedConstructionForm`, `StagedConstructionPlanForm` | DLL-Verified + Compiled; Live Write `NOT CHECKED` |
| `cCombo.GetNameList` / `GetTypeCombo` / `GetCaseList` / `Add` / `SetCaseList` | Exact `eCNameType` signatures `-> Int32` | Yes | `LoadStudiesForm(13)`, `FoundationDemandEngine` | **Live Runtime Verified (Read)**; Write `VALIDATION PENDING` |
| `cAnalyze.GetCaseStatus` / `RunAnalysis` | `(Int32&, String[]&, Int32[]&) -> Int32` (`status == 4` = Finished) | Yes | `FluentHubWindow`, `Etabs24Checks`, `FoundationDemandEngine` | **Live Runtime Verified (`5/5 Finished`)** |
| `cAnalysisResults.JointReact` | `(String, eItemTypeElm, Int32&, String[]& Obj/Elm/LoadCase/StepType, Double[]& StepNum/F1..M3) -> Int32` | Yes | `FoundationDemandEngine.ExtractSupportReactions` | **Live Runtime Verified (`691.50 kN == BaseReact`)** |
| `cAnalysisResults.JointDispl` / `StoryDrifts` / `BaseReact` / `ModalParticipatingMassRatios` / `FrameForce` / `PierForce` / `SpandrelForce` | Exact signatures verified via reflection | Yes | `SeismicReviewForm`, `DirectionSweep`, `TallBuildingAutomationEngine` | **Live Runtime Verified (Read via tables & OAPI)** |
| `cAnalysisResultsSetup.GetCaseSelectedForOutput` / `GetComboSelectedForOutput` | `(String Name, Boolean& Selected) -> Int32` | Yes | `FoundationDemandEngine`, `DirectionSweepNative`, `TallLiveEvidence` | **Live Runtime Verified (Read-only guard)** |
| `cDatabaseTables.GetAllTables` / `GetAvailableTables` / `GetTableForDisplayArray` / `SetTableForEditingArray` / `ApplyEditedTables` | Exact signatures verified via reflection | Yes | `ModelTablesTab`, `AnalysisTables`, `MaterialOverrideEvidence`, `EccentricityWriteForm`, `NativeSeismicForm` | **Live Runtime Verified (Read `190` displ / `42` drift / `Story Forces` / `Base Reactions`)**; Table Edit Write `VALIDATION PENDING` |
| `cDesignConcrete.GetSummaryResultsBeam` / `GetSummaryResultsColumn` / `GetCode` / `GetResultsAvailable` | Exact signatures verified via reflection | Yes | `BeamPlanForm`, `ColumnScheduleForm` | DLL-Verified + Compiled |

## 2. Verified COM Interop & Safety Rules

1. **Return Codes:** `0` indicates success on all CSI OAPI calls; every adapter checks `rc == 0` AND verifies output array non-nullness and exact `Length == count`.
2. **Thread & Callback Lifecycle:** `cPlugin.Main` asserts `ApartmentState.STA` and wraps `cPluginCallback.Finish` in `PluginCompletion` (guaranteed exactly-once completion on `FluentHubWindow.Closed` or startup error).
3. **Model Identity Snapshot (`ReportSource`):** Captures `(FullPath, DiskSha256, PresentUnits, IsLocked)` before and after every read/write operation and aborts if the host state drifted mid-operation.
4. **ETABS 24.0.0 Specific Behavior Verified:**
   - `Frame Assignments - Material Property Overwrites` returns `rc = 1` / empty table when no frame has an explicit material override; `MaterialOverrideEvidence.EmptyFrameTable` verifies exact `24.0.0` roster corroboration, and `SetupReviewModifiers` requires explicit engineer confirmation before allowing write preview.
   - `Story Forces` table column `P` reports **positive values for downward gravity/compression** (matching `Base Reactions FZ > 0`), negated at the `AnalysisTables.VerticalForces` boundary.
   - `Results.ModalParticipationFactors` may return modal rows even when `Results.Setup.GetCaseSelectedForOutput("Modal")` is `false`; `DirectionSweepNative` deliberately rejects unselected cases rather than mutating output setup in read-only mode.
