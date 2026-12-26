# StructDeskETABS and ETABS Helper

**Does Helper have full parity? No.** All 22 visible StructDesk tools have a corresponding Helper route. A mass-source check returns a different result, and the loading diagram tools produce PDF files in different ways. The live effects of model writes and the complete reports have not been compared.

This local copy combines Helper `7cca8dc` with the two later feature commits ending at `77cc5c1` in the Downloads checkout. It keeps the .NET 8 project and the existing approval and release holds. The comparison uses [StructDesk’s ordered tool list](https://github.com/mdvaleed7/StructDeskETABS/blob/32adb15d7e0737fb8cf9bc5bf57869e4d43d8e6d/StructDesk.Etabs/ToolkitForm.cs#L40-L44) at `32adb15` and [Helper’s 45 hub routes](../../OptiStruct.Etabs/FluentHubWindow.xaml.cs). A separate internal StructDesk handler for centres of mass and rigidity falls outside the visible list. Helper calls it **Diaphragm CM / CR**.

## What differs

| Area | StructDeskETABS | ETABS Helper |
| --- | --- | --- |
| Mass input | [EvidenceChecks](https://github.com/mdvaleed7/StructDeskETABS/blob/32adb15d7e0737fb8cf9bc5bf57869e4d43d8e6d/StructDesk.Etabs/EvidenceChecks.cs) returns `NOT CHECKED` for a negative self-weight multiplier. | [TallAuditMath](../../OptiStruct.Etabs.TallBuildings/TallAuditMath.cs) reports a possible overlap when element self-mass and a positive pattern factor are enabled. |
| Loading diagram PDF | [Save PDF (all sheets)](https://github.com/mdvaleed7/StructDeskETABS/blob/32adb15d7e0737fb8cf9bc5bf57869e4d43d8e6d/StructDesk.Etabs.LoadDiagram/LdForm.cs#L2567-L2592) writes the PDF directly. | [Export Print / PDF Sheets](../../OptiStruct.Etabs.LoadDiagram/LoadingDiagramStudioForm.cs) writes printable HTML. The operator opens it in a browser and selects Print / Save as PDF. |
| Switching models | [ChangeModel](https://github.com/mdvaleed7/StructDeskETABS/blob/32adb15d7e0737fb8cf9bc5bf57869e4d43d8e6d/StructDesk.Etabs/ToolkitForm.cs#L1048) reopens tools on another model. | [Change model](../../OptiStruct.Etabs/FluentHubWindow.xaml.cs) reconnects the hub, and [individual studios](../../OptiStruct.Etabs/ToolModelPickerBar.cs) have a picker. The offline checks use mock targets. Reopening all tools on another live model remains unverified. |

## Newer Helper features

The newer checkout includes [manual grouping and ungrouping](../../OptiStruct.Etabs.LoadDiagram/LoadingDiagramStudioForm.cs), a [model picker](../../OptiStruct.Etabs/ModelSwitcherDialog.cs) and a [report composer](../../OptiStruct.Etabs.DesignReport/ReportComposerForm.cs) with [native DOCX export](../../OptiStruct.Etabs.DesignReport/NativeDocxReportWriter.cs). The composer creates DOCX without Word. Converting that report to PDF uses desktop Word. The [60 offline checks](../../src/Etabs24Checks/ParityGapsChecks.cs) exercise grouping, dialog controls, target parsing, branding, report content and document structure. They all passed.

## Side-by-side offline checks

The same synthetic inputs were supplied to selected routines from both projects. **17 of 18 outcomes matched.** This sample does not estimate a percentage of overall feature parity. It measures software behavior only.

| Checks | Samples | Matches | Observation |
| --- | ---: | ---: | --- |
| Mass-source flags | 5 | 4 | With element mass on, one DL pattern, factor 1 and self-weight multiplier −1, the review statuses differed as shown above. The positive, zero, duplicate-name and nonfinite cases agreed. |
| Effective modifiers | 3 | 3 | Frame and shell examples both returned 0.245 and flagged double reduction. Both rejected a short array. |
| Scale-up | 3 | 3 | At a 100% target, the two valid shear pairs returned 1.25 and 1. Both rejected a zero denominator. |
| Rectangular mesh | 4 | 4 | A 6 × 4 m panel with a 2 × 2 m opening produced eight cells, 20 m² solid, 4 m² void and matching corners. Both rejected the cell limit, aspect limit and near-coincident line cases. |
| Modal records | 3 | 3 | Both identified a consistent sequence, a mismatched total and a missing mode. Compared the consistency decisions only. Helper also requires matching signed-mode records. |

## All 22 visible tools

The links open a representative Helper implementation in this local folder. The notes distinguish observed differences from items still needing tests.

| # | StructDesk tool | Helper route | Evidence or remaining comparison |
| ---: | --- | --- | --- |
| 1 | Mass Source and Loads | [Seismic · Mass source & loads](../../OptiStruct.Etabs/Seismic/SetupReviewLoads.cs) | Named sources and pattern setup exist. A negative self-weight multiplier produced a different review status in the evidence check. |
| 2 | Stiffness Modifiers | [Seismic · Stiffness modifiers](../../OptiStruct.Etabs.Stiffness/SetupReviewModifiers.cs) | Frame and shell products matched the samples. StructDesk offers a save-copy option for ULS and SLS. The same end-to-end copy and reset sequence is unverified. |
| 3 | Modal Case | [Seismic · Modal case](../../OptiStruct.Etabs/Seismic/SetupReviewCases.cs) | Eigen and Ritz setup exists. Helper preserves existing load vectors during updates. Compare editing and run settings in ETABS. |
| 4 | Modal Analysis Check | [Seismic · Modal check](../../OptiStruct.Etabs/Seismic/SeismicReviewEngine.cs) | Sequence and cumulative-ratio checks were sampled separately. Participation, mode classifications and complete reports still need comparison. |
| 5 | Time Period | [Seismic · Fundamental period](../../OptiStruct.Etabs/Seismic/NativeSeismicForm.cs) | Review and period editing are available. The write path requires an existing user-period mode. |
| 6 | Principal Axes | [Seismic · Principal axes](../../OptiStruct.Etabs/Seismic/PrincipalAxesForm.cs) | Both provide a directional sweep. Mode selection, rotation settings and plotted results need paired checks. |
| 7 | Response Spectrum | [Seismic · Response spectrum](../../OptiStruct.Etabs/Seismic/SetupReviewSpectrumIteration.cs) | Scale examples matched. Functions, case generation and write-back need a common model. |
| 8 | Irregularity Check | [Seismic · Torsional irregularity](../../OptiStruct.Etabs/Seismic/SeismicDiaphragmEvidence.cs) | Helper checks matched diaphragm evidence. Irregular layouts and torsional mode decisions were not compared. |
| 9 | Drift and Displacement | [Seismic · Drift & displacement](../../OptiStruct.Etabs/Seismic/SeismicDriftReview.cs) | Check the same storeys, points, load cases and steps before comparing results. |
| 10 | Base Shear Share | [Seismic · Base shear share](../../OptiStruct.Etabs/Seismic/SeismicSignedShearReview.cs) | Helper reports signed pier shares and residuals. A dual-system capacity check cannot be inferred from that output. |
| 11 | Wall Density | [Seismic · Wall density](../../OptiStruct.Etabs/Seismic/SeismicWallDensityReview.cs) | Area calculations exist. Complex intersections and openings remain review cases. |
| 12 | Wind Loads | [Loads · Wind loads](../../OptiStruct.Etabs.Wind/WindStudioForm.cs) | Both cover static and gust workflows. Compare return periods, diagrams and ETABS assignments on a common model. |
| 13 | Load Combinations | [Loads · Load combinations](../../OptiStruct.Etabs/Loads/LoadStudiesForm.cs) | Editable combinations exist. No comparison of every factor, envelope or saved ETABS definition was run. |
| 14 | Loading Diagram | [Loads · Loading diagrams](../../OptiStruct.Etabs.LoadDiagram/LoadingDiagramStudioForm.cs) | Automatic and manual grouping are present. Helper uses the browser print dialog for PDF sheets. |
| 15 | Equivalent Loads | [Loads · Equivalent loads & thickness](../../OptiStruct.Etabs/Loads/EquivalentLoadsForm.cs) | The route exists. Compare selected gravity cases, floor area, totals and reported thickness. |
| 16 | Beam Detailing | [Detailing · RC beam detailing](../../OptiStruct.Etabs.BeamDetailing/BeamPlanForm.cs) | Plans, numbering, reinforcement and schedules exist. Bar choices, cut-offs and exported drawings have no full matched comparison. |
| 17 | Ductile Design | [Detailing · Columns, walls, confinement and joints](../../OptiStruct.Confine/ConfinementWallStudioForm.cs) | Several Helper tools cover this module. Compare ties, grouping, joint actions, numerical checks and schedules. |
| 18 | Column Shortening | [Advanced · Construction sequence and shortening](../../OptiStruct.Etabs.Shortening/StagedConstructionPlanForm.cs) | Helper separates planning and review. A complete timed-material, staged-run and compensation workflow remains unverified. |
| 19 | Member Tools | [Model Tools · Member selection & releases](../../OptiStruct.Etabs.Members/MemberSelectionReleasesForm.cs) | Selection and guarded release actions exist. Validate end selection, replacement and readback on a disposable model. |
| 20 | Model Evidence Review | [Model Tools · Model evidence review](../../OptiStruct.Etabs/Model/ModelEvidenceReviewForm.cs) | Modifier and scale samples agreed. The negative self-weight case differed. |
| 21 | Mesh Preview | [Model Tools · Mesh Designer / QA](../../OptiStruct.Etabs.Mesh/MeshDesignerStudioForm.cs) | Opening geometry and three rejection cases matched. The preview is read-only. |
| 22 | Reports | [Reports · Reports](../../OptiStruct.Etabs.DesignReport/ReportComposerForm.cs) | The composer creates DOCX directly. Compare page layouts, drawings and PDF conversions with the same model and report selection. |

## Local build and verification limits

- Checked on Windows with .NET SDK 8.0.422. All 11 Helper projects built with zero warnings and errors. All 12 offline suites and the installer file check passed. StructDesk’s independent integration checks also passed.
- Matched SHA-256 hashes for all 308 C# and XAML files against the combined source before the move and compared MSBuild’s actual source inputs for all projects. A local publish produced the expected four plugin files. The launcher resolved the installed ETABS 24 API without opening a model. The synthetic beam package passed manifest and SVG checks. All three DXF files opened with zero errors and zero repairs.
- **AutoVerify is blocked.** The installed skill verified its pin and then stopped at the changed `.gitignore` path for the installer payload. The pinned plugin project paths and the newer test entry point also require review. Workflow files, approved baselines and release holds remain unchanged. The 12 offline suites ran independently.
- No live ETABS or SAFE session was used and no installer was run. This local comparison gives no engineering approval or release clearance.
