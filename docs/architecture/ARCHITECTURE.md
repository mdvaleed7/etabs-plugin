# ETABS Helper — Consolidated Software Architecture

## 1. System Overview & Architectural Boundaries

**OptiStruct ETABS Helper** (`csietabsplugin.csproj` → `EtabsHelper.Plugin.dll`) is a Windows x64 `.NET 8` (`net8.0-windows`) native CSI ETABS 24 plugin implementing `ETABSv1.cPluginContract` (`EtabsHelper.Plugin.cPlugin`).

The production plugin uses **native CSI COM OAPI (`ETABSv1.dll`) directly** with zero AI or MCP runtime dependencies. Locally installed `etabs` and `csi-safe` MCP servers are used strictly as out-of-band development and independent cross-verification tools.

```mermaid
flowchart TB
  HOST["CSI ETABS 24 Host (STA UI Thread)"] --> ENTRY["cplugin.cs (EtabsHelper.Plugin.cPlugin)"]
  ENTRY --> HUB["FluentHubWindow (WPF-UI 4.3.0, 8 Categories, 45 Routes)"]
  LAUNCHER["src/Launcher (Standalone Desktop Attach)"] --> HUB
  HUB --> WINFORMS["Specialized Engineering Studios (WinForms + LegacyDialogPresentation)"]
  HUB --> CLASSIC["Form1 (Classic Workspace & Reports Host)"]

  WINFORMS --> ENGINES["COM-Independent Engineering Engines (SI Units)"]
  WINFORMS --> ADAPTERS["Guarded CSI API Adapters (ModelWriteGuard + GravityUnits)"]
  ENGINES --> REPORTS["Report & Export Layer (HTML/DOCX/PDF/DXF/SVG/XLSX/JSON/CSV)"]
  ADAPTERS --> OAPI["ETABSv1.dll COM Boundary"]
  WINFORMS --> HANDOFF["Foundation Handoff (JSON/CSV -> Foundation Designer / CSI SAFE 22)"]
```

## 2. Layered Component Separation

| Layer | Representative Modules | Responsibility & Constraints |
|---|---|---|
| **Host Entry & Lifecycle** | `cplugin.cs`, `PluginCompletion`, `NativeWindowFit.cs`, `LegacyDialogPresentation.cs` | Single-invocation `cPluginCallback.Finish(code)` guard, STA enforcement, negative-coordinate / high-DPI work-area clamping, dark/light styling. |
| **WPF Hub & Classic Shell** | `FluentHubWindow.xaml(.cs)`, `FluentThemeHelper.cs`, `Form1.cs` | Category navigation (`Home`, `Seismic`, `Loads`, `Model Tools`, `Detailing`, `Foundations`, `Advanced`, `Reports`), search filtering, offline availability gating, live model telemetry. |
| **Specialized Interactive Studios** | `SetupReviewForm.cs`, `LoadStudiesForm.cs`, `WindStudioForm.cs`, `MemberSelectionReleasesForm.cs`, `SeismicReviewForm.cs`, `BeamPlanForm.cs`, `ColumnScheduleForm.cs`, `GroupedConfinementForm.cs`, `WallAssemblyGroupForm.cs`, `ConfinementWallStudioForm.cs`, `MeshDesignerStudioForm.cs`, `ModelEvidenceReviewForm.cs`, `TallBuildingStudioForm.cs`, `AxialShorteningStudioForm.cs`, `FoundationHandoffForm.cs`, `Slab*Form.cs`, `NamedMassSourceForm.cs`, `SeismicWriteForm.cs`, `NativeSeismicForm.cs`, `EccentricityWriteForm.cs`, `Staged*Form.cs`, `TimeMaterialForm.cs` | Dedicated non-scrolling bottom Apply/action bars (`_bottomBar`/`actions`), non-scrolling `_commandBar` in `SetupReviewForm`, strict `Read → Input → Validate → Preview → Confirm & Apply → Readback` sequence. |
| **Engineering Calculation Engines (COM-Independent)** | `StoreyLoads.cs`, `SeismicReviewEngine.cs`, `DirectionSweep.cs`, `LoadStudies.cs`, `TallBuildingAutomationEngine.cs`, `TallCodeProfile.cs`, `IsStiffnessReview.cs`, `IsTallStabilityReview.cs`, `IsBackstayBoundPlan.cs`, `ConfinementWallEngine.cs`, `AxialShorteningEngine.cs`, `MultiLayerBeamReview.cs`, `MixedPerimeterReview.cs`, `GroupedConfinementReview.cs`, `WallAssemblyGroupReview.cs`, `SlabDesignEngine.cs`, `SlabMatReview.cs`, `SlabCantileverReview.cs`, `SlabFlatStripReview.cs`, `SlabOpeningTrimReview.cs`, `FoundationDemandEngine.cs`, `OptiStruct.Etabs.Wind/EtabsWindAutomation/*` | Pure SI-unit engineering computations testable completely offline without `ETABSv1.dll` runtime attachment. Strict single-code isolation (`IS`, `ACI/ASCE`, `Eurocode`). |
| **Guarded CSI API Adapters** | `AnalysisTables.cs`, `ModelTablesTab.cs`, `ModelWriteGuard.cs`, `GravityUnits.cs`, `MaterialOverrideEvidence.cs`, `TallLiveEvidence.cs`, `FrameReleaseService` (in `MemberSelectionReleasesForm.cs`), `StaticWindAssignment.cs`, `EtabsLoadApplier.cs`, `FoundationDemandEngine.ExtractSupportReactions` | Explicit unit conversion (`GravityUnits.From(model.GetPresentUnits())`), exact sign-convention adaptation (e.g., `Story Forces.P` negation at adapter boundary), model identity & SHA-256 snapshot verification (`ReportSource`), fail-closed readback verification after writes. |
| **Reporting & CAD/BIM Export** | `HtmlReportGenerator.cs`, `WordReportExporter.cs`, `ScheduleExport.cs`, `FloorLoadDiagramExporter.cs`, `DetailPlanForm.cs`, `EvidencePreviewExport.cs`, `FoundationDemandEngine.BuildHandoffJson/BuildReactionsCsv` | XSS-safe HTML encoding (`WebUtility.HtmlEncode`), OpenXML `.xlsx` export with formula-injection neutralization, DXF/SVG floor/beam/column/3D-joint exports, Foundation Designer / SAFE 22 JSON/CSV handoff. |
| **Verification & Packaging** | `src/EtabsWindAutomation.SmokeTests`, `src/Etabs24Checks`, `src/ReconstructedBeamChecks`, `src/ReconstructedFloorChecks`, `src/ReconstructedReportChecks`, `src/ReconstructedReportGuiBuild`, `installer/Desktop`, `installer/Plugin` | 11 offline test suites (engineering benchmarks, UI offscreen layout & anti-clipping, mesh, foundation, report provenance) + read-only live ETABS 24 harness + `.NET 8` self-contained/file installers. |

## 3. UI & High-DPI Layout Standards (Post-Consolidation)

All model-writing dialogs enforce the following layout invariants verified automatically by `Etabs24Checks --apply-ui-offline`:
- **Minimum Window Sizes:** Explicit `MinimumSize` set on every dialog (`820×540` to `980×640`).
- **No Fixed-Pixel Bottom Clipping:** Replaced legacy fixed coordinates (`x=888`, `y=365/406`) with responsive `TableLayoutPanel` / docked `FlowLayoutPanel` bottom action bars and scrollable detail regions.
- **Persistent Command & Apply Bars:** `SetupReviewForm` separates scrollable `_inputs` (`MaximumSize.Height = 215`) from a dedicated non-scrolling `_commandBar` (Read/Preview) and bottom `actions` bar (`Apply preview to ETABS…`, `Clear preview`, `Export table…`, `Close`).
- **Explicit Apply Gating:** Apply buttons remain disabled until a verified preview exists (and required engineer confirmations are checked), with explicit status guidance explaining the next step.

## 4. External Application Boundary

- **Foundation Designer (`mdvaleed7/foundationplugin`)** remains an independent specialized application for full foundation sizing, DXF/QuestPDF drawing packages, and SAFE 22 integration. ETABS Helper extracts verified support reactions, performs preliminary rigid isolated footing screening, and exports versioned JSON (`SchemaVersion = 1`) and CSV handoff bundles.
- **CSI SAFE 22** receives complex flexible raft/mat, nonlinear uplift, settlement, and pile-cap models via the exported handoff bundle.
