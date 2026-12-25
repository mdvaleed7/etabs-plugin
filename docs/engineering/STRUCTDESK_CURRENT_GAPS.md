# ETABS Helper workflow comparison

The comparison uses Helper recovery commit 4be86d0 and the private reference main tree checked on December 25. The entries below describe the proposed Helper branch. No reference implementation, models or proprietary API binaries are part of this change.

Each of the 22 main workflow areas has a Helper entry point. The table records observable behavior and boundaries. It does not establish end-to-end parity. The [recovery checklist](RECOVERY_CHECKLIST.md) also includes requirements beyond the reference.

| Reference workflow | Helper implementation and comparison | Limit or verification still needed |
|---|---|---|
| Mass source and loads | NamedMassSourceForm, SetupReviewLoads and NativeSeismicForm support source flags, factors, overlap review, copying, automatic pattern templates and native overrides. | A supported reviewed template is required. Verify direction and scope. |
| Stiffness modifiers | SetupReviewModifiers combines section and object evidence and supports scoped variants and saved profiles. | Confirm axes, section reuse and bound assumptions. |
| Modal case | SetupReviewCases supports Eigen/Ritz creation, mode counts, loads, named source, nonlinear initial stiffness, modal run selection and analysis. | Only the requested modal flags change. Existing case updates preserve load vectors. Clearing arbitrary existing vectors is outside this path. |
| Modal analysis check | GlobalModalReview and the model evidence tool review participating masses and modal output. | Review classification assumptions and output selection. |
| Time period | Compare estimated periods with results. Edit existing periods in the native seismic dialog using the exact pattern, blank new-name field and positive seconds. | Existing user-period mode only. No automatic mode conversion. |
| Principal axes | PrincipalDirectionReport preserves modal evidence, polar and Cartesian views. | Confirm direction and mode interpretation. |
| Response spectrum | SetupReviewSpectrum compares functions, creates paired/rotated cases and copies combination and sign settings between existing cases. SpectrumApplyWorkflow supports reviewed iterations. | Same modal basis and complete editable options required. Vertical response and arbitrary multi-set automation are not equivalent. |
| Irregularity | SeismicDiaphragmEvidence, rigidity centres and EccentricityWriteForm provide diaphragm review and explicit overwrite paths. | Check tower scope, rigidity evidence and adopted provisions. |
| Drift and displacement | DriftEvidence and SeismicDriftReview preserve matched upper/lower IDs and signed actions. | Peak-only responses cannot supply concurrent action evidence. |
| Base shear share | SeismicSignedShear preserves the selected case and step, frame/pier distinction and residual. | Review incomplete or unclassified systems and sign mapping. |
| Wall density | WallDensityGeometry handles skew footprints, floor unions and opening exclusions. | Multiple-overlap and wall-opening limits remain. |
| Wind loads | Wind Studio exposes storey geometry, directions, periods, actions, ETABS preview and reviewed force allocation by storey, zone and receiving path. | The allocation uses existing global results. It does not calculate local cladding pressures or assign loads to individual receiving elements. |
| Load combinations | LoadStudiesForm supports editable roles, factors, envelopes, and explicit concrete strength selection with readback. | Unknown or automatic strength definitions block the selector. Review the adopted combinations independently. |
| Loading diagram | FloorLoadDiagramExporter supports grouping matching sheets, filters, load sets, openings, DXF alignment and PDF underlays. | Arbitrary manual grouping and label layout do not match every reference editing interaction. |
| Equivalent loads | EquivalentLoadsForm includes gravity cases, incremental loads, thickness screening and force checks. | Review selected gravity cases and mass assumptions. |
| Beam detailing | Plan numbering, mixed row editor, per-width profiles, support-aware longitudinal drawings, section and isometric views, shape schedules and ZIP packages. | Continuous mixed workbook covers straight aligned through bars. Per-member drawings retain independent geometry. No inferred splices or anchorage. |
| Ductile design | ConfinementWallStudioForm compares hoop alternatives. GroupedConfinementForm edits cages and full walls, accepts signed action rows, shares cages and saves projects. Joint evidence and connected confinement are separate screens. | Native end import is for one assembly type and selected finished linear static cases. No inferred beam capacities, all-case design or fabrication approval. |
| Column shortening | Staged case and material editors, sequence review, displacement comparison and geometry adjustment/restore. AxialShorteningStudioForm captures the two-stack study settings with results. | Geometry adjustment can affect the whole model in all directions. Verify stage selection, material assumptions and displacement scope. |
| Member tools | MemberSelectionReleasesForm provides selection, grouping, candidate ends, preview and explicit release writes. | Partial fixity and stability require separate review. No both-end native test. |
| Model evidence review | Four review choices with an attention filter. Export uses visible rows and preserves snapshot metadata. | Informational modifier rows are excluded by the filter. Modal applicability remains a review item. |
| Mesh preview | Manual rectangle and opening or verified shell geometry. Copy dimensions to manual input, then export solid cell coordinates and basis. | Copy excludes openings. No native changes. |
| Reports | Combined ordered snapshots, associated PNG/JPEGs, logo, company, optional decimal formatting and original digests. HTML, Word/PDF and schedule exports. | Precision applies only to captured floating-point result columns. CSV exports results only. Actual pagination and external application integration remain untested. |

## Review procedure

- Use the modal or spectrum preview and inspect the full change table. Helper checks the model and affected data again before committing. Shared CSI table imports can apply pending edits. Use an isolated working copy with no pending table edits. A failed readback can follow a partial write.
- In grouped confinement, check target members first and highlight the source last. Review the confirmation list. Changes rebuild target geometry, invalidate cuts and require a new review. Opened projects rebuild geometry from inputs. The user must recheck the action roster and source.
- In beam detailing, enable continuous mixed BBS only after confirming elevation, local axes and grades. The group workbook replaces the separate member takeoffs. Adding both would duplicate quantities.
- For a wind allocation, enter one row per zone and receiving path. Area partitions the storey tributary area. Each directional fraction column must sum to one independently. Review the load path and signs before using any results.

## Sources and limits

The installed ETABS 24 assembly metadata and Table and Field Keys.xml supplied the API methods, field keys and supported data paths. See CSI's [response spectrum case help](https://docs.csiamerica.com/help-files/etabs/Menus/Define/Load_Cases/Response_Spectrum.htm) and [seismic load pattern help](https://docs.csiamerica.com/help-files/etabs/Menus/Define/Load_Patterns/Seismic_Load_Pattern_Form.htm). These describe program behavior. Neither a copied setting nor a passing fixture verifies project applicability. See [validation](VALIDATION.md) for the checks actually executed.
