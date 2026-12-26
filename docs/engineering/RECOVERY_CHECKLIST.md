# A–Z feature recovery

ETABS Helper is the production plugin. StructDesk is a private reference. This ledger records the checked source and tests on `codex/recovery-checklist`, based on `a4483b7` and `origin/main` at `da35236`. The original 17 unpublished patches were not found in this repository's history. Existing routes do not establish recovered behavior or design approval.

| Item | Status | Evidence or remaining work |
|---|---|---|
| 1. Atomic combined report capture | Implemented for paired report tables | `ReportSection.CaptureBundle` freezes result and inputs together and rejects conflicting known model provenance. Equivalent loads stamps both at calculation time. Other producers still need acquisition-time coverage. |
| 2. Combined report drawings | Implemented for imported PNG/JPEG | `ReportDrawingsForm` previews drawings attached to a captured section. HTML embeds image data, Word export materializes local images for import. Actual Word/PDF rendering remains untested. |
| 3. CAD underlay | Partial | `CadUnderlayForm` imports selected ASCII DXF layers, aligns two control points with explicit units and exports overlays in DXF/HTML. LINE, straight LWPOLYLINE, ARC and CIRCLE are supported. Arcs use 5° segments. Other entities, including blocks and bulges, are reported as omitted. CAD application import remains unverified. |
| 4. Drift review | Implemented for reviewed linear-static results | `SeismicReviewEngine.Drifts` matches unique vertical XY joints within 1 µm, preserves the signed governing pair and reports coverage. Spectrum, envelope and unverified cases hold joint differences. Native table behavior remains untested. |
| 5. Wall density | Partial | `WallDensityGeometry` unions floor polygons, subtracts openings and splits two-wall footprint intersections equally. Triple intersections and wall openings are held. Skew projection and ownership assumptions require engineering review. |
| 6. Signed story shear partition | Partial | `SeismicSignedShear` separates unassigned columns from labelled piers, checks case/step and reports a signed residual. Pier and story sign mappings require independent review. Native readback and other lateral systems remain unverified. |
| 7. Named mass sources | Partial | `NamedMassReview` reports each definition, flags, factors, weighted self weight and potential overlap. `NamedMassSourceForm` edits sources. Case inheritance, assignment and native round trips remain open. |
| 8. Spectrum scaling iteration | Partial | `SetupReviewSpectrum` has reviewed scaling. Fresh reanalysis evidence and iteration register remain open. |
| 9. Principal-axis report | Partial | `PrincipalAxesForm` plots and exports a review. Frozen modal evidence and complete graphical report remain open. |
| 10. Staged construction | Partial | `StagedConstructionForm` and `ConstructionSequence` provide reviewed sequences. Native writes remain unqualified. |
| 11. Beam longitudinal details | Partial | `DetailBeamForm` and `DetailEngine` provide drafting trials. Full support and quantity parity remains open. |
| 12. Beam viewers | Partial | `DetailBeamForm` provides drawings. Verify clipping, reversed spans and cut sections. |
| 13. Beam BBS | Partial | `BarScheduleForm` and `ScheduleExport` support reviewed lengths and schedules. Verify all bend and hook cases. |
| 14. Mixed column bars | Partial | `ColumnScheduleForm` supports mixed cages. Individual editing and clearances need verification. |
| 15. Joint connections | Partial | `JointDetailForm` shows connectivity and reviewed bars. Connected capacity evidence remains open. |
| 16. Rectangular shear walls | Partial | `ConfinementWallStudioForm` provides boundary checks. Full double-curtain drawings and quantities remain open. |
| 17. Grouped schedules | Open | Match compatible cages and retain signed governing member and case evidence. |
| 18. Mixed beam reinforcement | Open | Width limits, layer selection and editor need implementation and checks. |
| 19. Shared confinement | Open | Group editing, propagation and multi-member exports need implementation. |
| 20. Combined beam drawing | Open | Assemble plan, longitudinal, section and BBS package. |
| 21. Connected beam capacity | Open | Verify capacity shear, SCWB and confinement against adopted code. |
| 22. Evidence and mesh comparison | Partial | `ModelEvidenceReviewForm`, `MeshDesignerStudioForm` exist. Exact reference behavior remains open. |
| 23. Stiffness and case variants | Partial | `SetupReviewModifiers`, `SetupReviewCases` and `SetupReviewSpectrum` exist. Named-source assignment and reanalysis need qualification. |
| 24. Seismic reviews | Partial | `SeismicReviewForm`, `GlobalModalReview` and diaphragm evidence exist. Code and input coverage remain open. |
| 25. Wind and loads | Partial | `WindStudioForm`, `LoadCombinationCreator` and `DiagramLoadSets` exist. Verify transfer and full load-set coverage. |
| 26. Mesh, releases, shortening | Partial | `MeshDesignerStudioForm`, `MemberSelectionReleasesForm`, `AxialShorteningStudioForm` exist. Native assignment qualification remains open. |
| 27. Outputs | Partial | HTML/Word/PDF and CAD writers exist. Actual rendering and OneNote integration remain open. |
| 28. Qualification | Open | Native writes, design-code compliance and fabrication require separate qualified verification. |

Each increment requires source evidence, executed checks and its own Git commit and durable backup. Private reference source and models must stay outside the production repository.
