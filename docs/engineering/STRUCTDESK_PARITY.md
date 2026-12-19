# StructDesk 2.0.0 feature coverage

These are independent functions in the ETABS 24 plugin. This table follows the supplied Seismic analysis and Loads screens. The [source ledger](STRUCTDESK_WORKFLOWS.md) follows the older **Connect** checklist, whose numbering differs. A workflow is partial whenever its calculations, inputs, writes or outputs differ or have not been compared. No row has verified end-to-end parity.

| Step | Tool | Available now | Still missing or unverified |
|---|---|---|---|
| 1 | Mass Source & Loads | Read named source definitions where available, inspect pattern factors and configure load patterns. The fallback exposes one unnamed source only. | Source editor, vertical earthquake and full static seismic and eccentricity workflow. |
| 2 | Stiffness Modifiers | Inspect separate object and property values on frames and shells. | Apply, reset and save ULS/SLS sets, including code-dependent choices. |
| 3 | Modal Case | Configure eigen mode count during existing spectrum setup. | Standalone Eigen/Ritz editing, running analysis and checking it. |
| 4 | Modal Check | Mass fractions, peak mode and period per UX, UY and RZ and last displayed cumulative fraction. | Mode shapes and IS 1893 / IS 16700 verdicts. |
| 5 | Time Period | Analytical periods from available modal results. | Approximate code periods and structural-system choices. |
| 6 | Principal Axes | Read signed modal factors for selected outputs. Compare CQC or SRSS with three soil curves or a unit spectrum. Plot the sweep and refined axis with an optional beam backdrop. Export modal and sweep data. | No case editing, run command, complete model plan or equivalent report layout. Compare against a reviewed model. |
| 7 | Response Spectrum | Existing spectrum validation and X/Y cases. Compare entered shear magnitudes. | Function authoring, pairing and automatic scaling or reanalysis. |
| 8 | Torsional Irregularity | Max/mean and max/min from entered edge displacements. Separate peak summaries of ETABS max/average tables. | Edge identification, mode comparison and Amendment 2 classification. |
| 9 | Drift & Displacement | Signed peak storey drift and diaphragm translations with case and step. Manual relative movement and drift ratio. | Limit checks and complete displacement envelopes. |
| 10 | Base Shear Share | Signed wall and column shares and residual from simultaneous inputs. | Force extraction, grouping and independent 25% frame capacity check. |
| 11 | Wall Density | Directional percentages from supplied net wall areas and plan area. | Plinth geometry, intersections, openings and code checks. |
| 12 | Wind Loads | Existing gust factor and wind assignment workflow with settings file. | Separate static method and complete direction, terrain, standards and combination coverage unverified. |
| 13 | Load Combinations | Existing ULS/SLS definitions and envelopes. | Service-only selection, replace by number and full case matrix. |
| 14 | Loading Diagram | DXF and printable HTML/SVG with browser Save as PDF, direct uniform shell loads, identical plan grouping in print. | Underlay, line and other load sources, collision handling, CAD and pagination review. |
| New | Equivalent Loads & Thickness | Read linear gravity cases and bottom forces. Review reported floor areas, enter overrides and compare dead, live and combined values, area-weighted averages and base FZ. Export the result table. | No staged loads, original chart or multi-sheet workbook. Verify floor areas, load paths and table filters on the project model. |
| 15 | RC Beam Detailing | Storey scan, X then Y then angled numbering, interactive plan, PNG and DXF. Selected existing concrete design result by station, including errors and warnings, with table export. | Bar selection, required/provided checks, stirrup design, longitudinal sections, curtailment, schedules of provided steel and 3D. |
| 16 | Ductile column shear and boundary elements | Manual rectangular column schedule, optional ETABS rectangular concrete dimensions, schematic section and end zones, JSON, Excel, HTML and DXF table. | Hoop design, ties and hooks, member forces, capacity shear, wall and boundary element design. No design verdict. |
| Other | CM and CR | Signed static offsets and magnitude by diaphragm with available rigidity coordinates. | Accidental and design eccentricities. |
| Other | Construction sequence | Manual signed shortening difference between two vertical lines. | Time-dependent model, staging, compensation and diagrams. |
| Other | Selection and releases | Filter and select exact frames. Add, replace or clear local releases. Brace preset and readback. | Automatic secondary classification and live solver validation. |
| Other | Reports | Custom title, logs, slab rows and checked model/review tables. HTML, Word and PDF via desktop Word for conversion. | Complete per-module drawings, charts, pagination and title blocks. |
| Session | Connect and search | Standalone ETABS 24 picker by process and model, search across tools and offline column schedule. | ETABS 22/23, library browser and independent windows for every module. |

The two new forms are read-only. They use the existing ETABS output selection and require analysed results. Missing cuts block a result. Default gravity selection prioritizes cases with fewer terms and skips overlaps. Repeated patterns can still be selected manually and trigger a warning. The manual review sheets remain available.

See [validation](VALIDATION.md) for sampled checks. Unresolved design decisions require reviewed project inputs, governing editions and amendments, qualified review and representative expected outputs before a compliance claim.
