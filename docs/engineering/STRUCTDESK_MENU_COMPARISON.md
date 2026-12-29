# StructDeskETABS and ETABS Helper

**Local development source.** All 22 visible StructDesk tools have a corresponding Helper route. Both previously observed differences in mass-source handling and direct loading-sheet PDF export are addressed. The checks below establish the listed software behaviour only. Full live and engineering parity remains unverified.

This local revision builds on the folder reorganisation at `9aecf6e`. It combines Helper `7cca8dc` with the two later feature commits ending at `77cc5c1` in the Downloads checkout. It keeps the .NET 8 project and the existing approval and release holds. The comparison uses [StructDesk’s ordered tool list](https://github.com/mdvaleed7/StructDeskETABS/blob/32adb15d7e0737fb8cf9bc5bf57869e4d43d8e6d/StructDesk.Etabs/ToolkitForm.cs#L40-L44) at `32adb15` and [Helper’s 45 hub routes](../../OptiStruct.Etabs/FluentHubWindow.xaml.cs). A separate internal StructDesk handler for centres of mass and rigidity falls outside the visible list. Helper calls it **Diaphragm CM / CR**.

## Using the changes

| Area | StructDeskETABS | ETABS Helper |
| --- | --- | --- |
| Mass input | [EvidenceChecks](https://github.com/mdvaleed7/StructDeskETABS/blob/32adb15d7e0737fb8cf9bc5bf57869e4d43d8e6d/StructDesk.Etabs/EvidenceChecks.cs) returns `NOT CHECKED` for a negative self-weight multiplier. | [Mass checks](../../OptiStruct.Etabs/Seismic/SetupReviewMath.cs) now give the same decision. Possible self-mass overlap remains a separate review item. |
| Loading diagram PDF | [Save PDF (all sheets)](https://github.com/mdvaleed7/StructDeskETABS/blob/32adb15d7e0737fb8cf9bc5bf57869e4d43d8e6d/StructDesk.Etabs.LoadDiagram/LdForm.cs#L2567-L2592) writes the PDF directly. | Open **Loads → 14 Loading diagrams → Export Print / PDF Sheets…** and choose PDF. The [sheet writer](../../OptiStruct.Etabs.LoadDiagram/LoadingDiagramPdf.cs) creates one file for the selected floors and walls without a browser, printer or Word. Printable HTML remains an option. |
| Switching models | [ChangeModel](https://github.com/mdvaleed7/StructDeskETABS/blob/32adb15d7e0737fb8cf9bc5bf57869e4d43d8e6d/StructDesk.Etabs/ToolkitForm.cs#L1048) reopens tools on another model. | **Switch hub model and reopen…** asks before closing the current studio. [Report captures](../../OptiStruct.Etabs.DesignReport/SessionReportStore.cs) follow the model. The dashboard offers the first numbered seismic step without a capture. A capture does not confer approval. |

## Export and review boundaries

Use the wheel to zoom, drag to pan, and double-click or select **Fit** to reset. Click a loaded slab or beam to locate its legend row. Room tagging has a separate mode. Apply a changed load pattern filter before exporting. Storey-specific room tags and overlays split grouped plans. Manual groups with different assignments retain a warning when drawn together and use the lowest included floor as their representative.

## Side-by-side offline checks

**11,083 of 11,083 paired checks matched** across the five comparison areas. This total consists of 18 focused examples and 11,065 additional combinations. It measures selected outputs and rejections, independent of route availability. It is not a percentage of overall feature parity.

| Compared outcomes | Focused | Additional | Scope |
| --- | ---: | ---: | --- |
| Mass source | 5 | 5,816 | Validity and overlap under flag, factor, name and self-weight changes. The previously differing negative self-weight case now returns `NOT CHECKED`. |
| Effective modifiers | 3 | 2,178 | Frame and shell products, rejection of invalid arrays and identification of double reduction. |
| Scale-up | 3 | 1,331 | Numerical factor or rejection for static shear, dynamic shear and target inputs. |
| Rectangular mesh | 4 | 450 | Area, voids, grid coordinates, cell corners and rejection cases on the same supplied tiles. |
| Modal records | 3 | 1,290 | Consecutive modes and cumulative-ratio consistency on ordered rows with matching signed records supplied to Helper. |

## All 22 visible tools

The links open a representative Helper implementation in this local folder. The notes distinguish observed differences from items still needing tests.

| # | StructDesk tool | Helper route | Evidence or remaining comparison |
| ---: | --- | --- | --- |
| 1 | Mass Source and Loads | [Seismic · Mass source & loads](../../OptiStruct.Etabs/Seismic/SetupReviewLoads.cs) | Named and unnamed checks reject negative or nonfinite self-weight, invalid factors, duplicates and inconsistent flags. The modal assignment preview checks the selected source and rechecks its evidence before import and on readback. Active model and mass reconciliation need live checks. |
| 2 | Stiffness Modifiers | [Seismic · Stiffness modifiers](../../OptiStruct.Etabs.Stiffness/SetupReviewModifiers.cs) | [Save working copy](../../OptiStruct.Etabs.Stiffness/StiffnessWorkingCopy.cs) requests a fresh ULS or SLS file. Reset selects a separate preview. Tested with synthetic files and simulated API responses. |
| 3 | Modal Case | [Seismic · Modal case](../../OptiStruct.Etabs/Seismic/SetupReviewCases.cs) | Count edits preserve the current vectors. A separate [editor](../../OptiStruct.Etabs/Seismic/SetupReviewModalEditor.cs) previews changes to acceleration, load and link vectors, corrections, cycles and Eigen parameters. Live persistence is untested. |
| 4 | Modal Analysis Check | [Seismic · Modal check](../../OptiStruct.Etabs/Seismic/SeismicReviewEngine.cs) | The sequence and cumulative-ratio decisions matched for paired inputs. Helper requires signed records too. Live participation, classification and report output are unverified. |
| 5 | Time Period | [Seismic · Native seismic patterns](../../OptiStruct.Etabs/Seismic/NativeSeismicForm.cs) | The native table editor supports existing user periods and optional conversion of recognised automatic modes. Tested on synthetic multirow tables. The live ETABS import remains unverified. |
| 6 | Principal Axes | [Seismic · Principal axes](../../OptiStruct.Etabs/Seismic/PrincipalAxesForm.cs) | Both provide a directional sweep. Mode selection, rotation settings and plotted results need paired checks. |
| 7 | Response Spectrum | [Seismic · Response spectrum](../../OptiStruct.Etabs/Seismic/SetupReviewSpectrumIteration.cs) | Scale examples matched. Functions, case generation and write-back need a common model. |
| 8 | Irregularity Check | [Seismic · Torsional irregularity](../../OptiStruct.Etabs/Seismic/SeismicDiaphragmEvidence.cs) | Helper checks matched diaphragm evidence. Irregular layouts and torsional mode decisions were not compared. |
| 9 | Drift and Displacement | [Seismic · Drift & displacement](../../OptiStruct.Etabs/Seismic/SeismicDriftReview.cs) | Check the same storeys, points, load cases and steps before comparing results. |
| 10 | Base Shear Share | [Seismic · Base shear share](../../OptiStruct.Etabs/Seismic/SeismicSignedShearReview.cs) | Helper reports signed pier shares and residuals. A dual-system capacity check cannot be inferred from that output. |
| 11 | Wall Density | [Seismic · Wall density](../../OptiStruct.Etabs/Seismic/SeismicWallDensityReview.cs) | Area calculations exist. Complex intersections and openings remain review cases. |
| 12 | Wind Loads | [Loads · Wind loads](../../OptiStruct.Etabs.Wind/WindStudioForm.cs) | Wind acceleration stays NOT CHECKED for incomplete or ambiguous mass. Scalar imports require consistent X and Y where both are supplied. Wind forces remain available. Live assignments and wind studies still need comparison. |
| 13 | Load Combinations | [Loads · Load combinations](../../OptiStruct.Etabs/Loads/LoadStudiesForm.cs) | Editable combinations exist. No comparison of every factor, envelope or saved ETABS definition was run. |
| 14 | Loading Diagram | [Loads · Loading diagrams](../../OptiStruct.Etabs.LoadDiagram/LoadingDiagramStudioForm.cs) | Direct multi-sheet PDF, HTML and DXF exports support grouping, legends and overlays. Preview controls include pan, zoom, fit and load lookup. The tests used synthetic assignments and calibrated images. |
| 15 | Equivalent Loads | [Loads · Equivalent loads & thickness](../../OptiStruct.Etabs/Loads/EquivalentLoadsForm.cs) | The route exists. Compare selected gravity cases, floor area, totals and reported thickness. |
| 16 | Beam Detailing | [Detailing · RC beam detailing](../../OptiStruct.Etabs.BeamDetailing/BeamPlanForm.cs) | Plans, numbering, reinforcement and schedules exist. Bar choices, cut-offs and exported drawings have no full matched comparison. |
| 17 | Ductile Design | [Detailing · Columns, walls, confinement and joints](../../OptiStruct.Confine/ConfinementWallStudioForm.cs) | Several Helper tools cover this module. Compare ties, grouping, joint actions, numerical checks and schedules. |
| 18 | Column Shortening | [Advanced · Construction sequence and shortening](../../OptiStruct.Etabs.Shortening/StagedConstructionPlanForm.cs) | Planning and review are separate. Timed CEB-FIP 2010 material writes and readback, staged runs and compensation remain unverified. |
| 19 | Member Tools | [Model Tools · Member selection & releases](../../OptiStruct.Etabs.Members/MemberSelectionReleasesForm.cs) | Selection and guarded release actions exist. Validate end selection, replacement and readback on a disposable model. |
| 20 | Model Evidence Review | [Model Tools · Model evidence review](../../OptiStruct.Etabs/Model/ModelEvidenceReviewForm.cs) | Mass-source status, overlap, modifier, scale and selected modal evidence checks matched with shared synthetic inputs. No total-mass reconciliation is claimed. |
| 21 | Mesh Preview | [Model Tools · Mesh Designer / QA](../../OptiStruct.Etabs.Mesh/MeshDesignerStudioForm.cs) | Opening geometry and three rejection cases matched. The preview is read-only. |
| 22 | Reports | [Reports · Reports](../../OptiStruct.Etabs.DesignReport/ReportComposerForm.cs) | Native DOCX and model-specific session captures are available. Combined report PDF conversion uses desktop Word. Live Word pagination and complete paired reports remain unverified. |

## Local build and verification limits

- Windows x64, .NET SDK 8.0.422. All 11 projects built with zero warnings and zero errors. All 12 offline suites and the installer-file checks passed. Local build staging contained the plugin DLL, two runtime metadata files and wind settings.
- The supplemental test harness ran 253 checks, including simulated model changes, Save As failures, named sources, period conversion, modal edits, wind mass availability and preview controls. Two PDF parsers read 14 synthetic files. All 26 pages rendered, including A1 through A4 in both orientations, a five-page point schedule, calibrated underlays and warnings.
- **AutoVerify is blocked.** The installed skill verified its pin and stopped at the relocated installer payload setting in `.gitignore`. Protected path review is still required. The workflow, test entry point, baselines, approval records and release holds are unchanged from the previous folder layout.
- No live ETABS or SAFE session, Word run, model change or installation was performed. The live comparisons in the matrix remain open. This source is for local review only.
