# A–Z feature recovery

ETABS Helper is the production plugin. StructDesk is a private reference. This ledger covers the recovery branch at 4be86d0 and the proposed Helper changes in this branch. See [current workflow comparison](STRUCTDESK_CURRENT_GAPS.md) for scope. The original 17 unpublished patches were not found in this repository's history. Existing routes do not establish recovered behavior or design approval.

| Item | Status | Evidence or remaining work |
|---|---|---|
| 1. Atomic combined report capture | Implemented for paired report tables | `ReportSection.CaptureBundle` freezes result and inputs together and rejects conflicting known model provenance. Equivalent loads stamps both at calculation time. Other producers still need acquisition-time coverage. |
| 2. Combined report drawings | Implemented for imported images | ReportDrawingForm validates PNG/JPEG images and associations. The project header accepts a logo, company and optional display precision. Actual Word/PDF rendering remains untested. |
| 3. CAD underlay | Supported subset | DXF layer selection, explicit units, alignment and overlays plus PDF page underlay. Verify curves, omitted entities and print registration. |
| 4. Drift review | Implemented for reviewed linear-static results | `SeismicReviewEngine.Drifts` matches unique vertical XY joints within 1 µm, preserves the signed governing pair and reports coverage. Spectrum, envelope and unverified cases hold joint differences. Native table behavior remains untested. |
| 5. Wall density | Partial | `WallDensityGeometry` unions floor polygons, subtracts openings and splits two-wall footprint intersections equally. Triple intersections and wall openings are held. Skew projection and ownership assumptions require engineering review. |
| 6. Signed story shear partition | Partial | `SeismicSignedShear` separates unassigned columns from labelled piers, checks case/step and reports a signed residual. Pier and story sign mappings require independent review. Native readback and other lateral systems remain unverified. |
| 7. Named mass sources | Guarded source workflow | Named mass source review, copy, editing and default selection. Eigen and Ritz assignment uses the editable MassSource field and checks every row. Native import remains unqualified. |
| 8. Spectrum scaling iteration | Guarded source workflow | SetupReviewSpectrumIteration and SpectrumApplyWorkflow record reviewed evidence, require fresh results and bound the proposed scaling. Verify run and table handling with the installed host separately. |
| 9. Principal-axis report | Offline checked | PrincipalDirectionReport carries frozen modal evidence and graphical direction plots. Applicability remains project-specific. |
| 10. Staged construction | Guarded source workflow | Per-storey groups, age, stage loads, reviewed paired case planning, native stage and material paths and results comparison. Native writes and material assignments remain unqualified. |
| 11. Beam longitudinal details | Offline checked | BeamLongitudinalReview and DetailBeamForm include support faces, clear spans, reinforcement and station quantities. Review development lengths separately. |
| 12. Beam viewers | Offline checked | Clipped station and cut sections, front/end/isometric views and reversed span geometry. |
| 13. Beam BBS | Offline checked | BeamBendingReview and MixedBeamBbsReview measure reviewed shape geometry, hooks and weights. A straight continuous alternative requires confirmed alignment. No automatic splices. |
| 14. Mixed column bars | Offline checked | MixedPerimeterForm allows individual and multiple selections. MixedPerimeterReview checks clearances and produces dimensions and quantities. |
| 15. Joint connections | Reviewed inputs | ConnectedJointReview keeps the exact member/end roster, independent capacities and signed action evidence. Verify physical axes and moment capacities independently. |
| 16. Rectangular shear walls | Offline checked | WallWebForm combines two cages and two curtains. Separate cuts, section, elevations and quantities are available for compatible wall groups. |
| 17. Grouped schedules | Offline checked | GroupedConfinementReview groups exact sections and retains each signed concurrent vector. Optionally acquire selected linear static end rows from the host. No envelope substitution. |
| 18. Mixed beam reinforcement | Offline checked | Automatic mixed multilayer selection and manual layer editor. Optional shared row and saved width limits and depth preferences. The search is bounded. |
| 19. Shared confinement | Offline checked | Split, regroup, propagate, edit, reopen, export individual DXF/SVG and group workbooks. Confinement Studio lists candidate hoop trials separately from geometry-only groups. |
| 20. Combined beam drawing | Offline checked | BeamDrawingPackage and MixedBeamBbsReview export plan, longitudinal views, sections and BBS with a manifest. The continuous mixed workbook replaces independent quantities. |
| 21. Connected beam capacity | Preliminary only | ConnectedConfinementReview and ConnectedJointReview carry supplied capacities, signed action evidence and trial results. Full adopted-code SCWB, joint shear and capacity validation remain open. |
| 22. Evidence and mesh comparison | Compared offline | Model evidence supports a review filter and filtered export. Rectangular mesh supports manual holes, selected U/V dimensions and solid-cell schedules. Neither workflow changes the model. |
| 23. Stiffness and case variants | Guarded source workflow | Upper/lower stiffness previews, mass assignment, nonlinear initial stiffness, modal run selection, spectrum option transfer and separate confirmed analysis. Native qualification remains open. |
| 24. Seismic reviews | Partial | `SeismicReviewForm`, `GlobalModalReview` and diaphragm evidence exist. Code and input coverage remain open. |
| 25. Wind and loads | Partial | Wind Studio checks distribution of existing storey forces to reviewed zones and paths. Concrete strength combinations have a separate selection preview. Local cladding pressure design and complete native transfer remain open. |
| 26. Mesh, releases, shortening | Partial | Mesh preview is read-only. Member releases have guarded preview/write paths. Shortening includes stage studies, compensation, geometry restore and input-backed export. Do not rerun the cancelled both-end test. |
| 27. Outputs | Partial | HTML, XLSX, CSV results, DXF and Word/PDF export paths exist. Desktop rendering and dedicated OneNote integration remain open. |
| 28. Qualification | Open | Native writes, design-code compliance and fabrication require separate qualified verification. |

Each increment requires source evidence, executed checks and its own Git commit and durable backup. Private reference source and models must stay outside the production repository.
