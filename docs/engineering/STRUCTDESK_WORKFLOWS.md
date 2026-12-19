# StructDesk 2.0.0 documented workflows

This ledger follows the 20 entries on the supplied Connect screen, in order.
It describes advertised behavior. See the [implementation map](STRUCTDESK_PARITY.md)
for what this repository supports. The original ledger below records the public
material and screenshots. A subsequent static review used a user-supplied
source archive and managed assembly metadata to resolve parts of steps 5 and
18 in this numbering. The archive, source files and private evidence stay out of
the repository. No reference application was executed for this comparison.

## Evidence

- **S** — User-supplied Connect screenshot. All row names come from this screen. A name alone establishes neither specific inputs nor model writes.
- **R** — Installed Ilustraca `README-FIRST.txt` for 2.0.0, including release notes for 1.4.0–1.4.4. The file is not redistributed here.
- **P** — [Ilustraca product page](https://ilustraca.in/structdesk/). Its interactive RC example is simplified. The sample combinations and reinforcement are examples, not defaults.
- **A** — [Ilustraca Academy announcements](https://www.linkedin.com/company/ilustraca/?originalSubdomain=in), especially the 1.0 launch and 1.1 comparison-level change.
- **V** — [Sandip Deb's public activity](https://in.linkedin.com/in/sandip-deb-014842142), shared v2 release announcement. Indexed text only. The feed may change.
- **M** — [Ilustraca modifier tutorial](https://www.youtube.com/watch?v=vEDaKnshWmA), via its [indexed description](https://zolotube.com/watch?v=vEDaKnshWmA). Describes 1.4.2. The [academy catalogue](https://ilustraca.in/resources/) also lists modal and floor loading demonstrations. Video frames were not reviewed.

## REA evidence for the public example

REA Agents 7.0.0 ran locally under Node 24.22.1 using
`analyze-javascript-application` on a snapshot of **P** and its largest inline
script, saved separately as `demo.js`. The analysis covered the browser demo.
The desktop assembly and external scripts were outside the input set.

| Item | Identifier |
|---|---|
| REA evidence | `ev_a1f9c76da3b7f1ef8d9ff68db8e10d3f7757e75296e07f82df5d235d401fec30` |
| Page SHA-256 | `35fe687d6da5c91ccacd14d6408162ea6016ae2a6b5a47c54c03884f328801d7` |
| Script SHA-256 | `c601d1048f5da5bfe451f777f04ac2d4195c1aa79e6472a5526a7d51142c6882` |
| Evidence bundle SHA-256 | `638b7ab4d432d7edffc03de4d9c37a2e6fe9954a22c9cdb5413cfff1e8734e73` |

The static graph locates the `seis` function on line 185 and its references
on line 186. Matching these locations to the form and event bindings shows
an initial update and recalculation on changes to zone, height or R. The page
starts with zone III, 30 m and R = 5. Its simplified medium-soil RC frame
illustration displays period, spectral acceleration ratio and horizontal
coefficient. The visible equation includes importance but the example has
no importance input and effectively uses unity. Blank height falls back to
30 m and the calculation enforces a 3 m minimum. The input declares 150 m
as its maximum, but the update function does not clamp heights to that value.
This derived evidence has partial graph coverage. It cannot establish desktop
defaults, standard compliance, ETABS writes or the desktop calculation path.

The page's catalogue links to the [introduction](https://www.youtube.com/watch?v=HmH78XRxB9c)
and [modal analysis demonstration](https://www.youtube.com/watch?v=NeUdi1dCJcw).
Catalogue entries identify topics only.

## Additional user screenshots

The later home screens separate Modal Case and Modal Check and show 11 seismic steps, three numbered load steps and Equivalent Loads & Thickness. The [current coverage table](STRUCTDESK_PARITY.md) follows that numbering. The earlier Connect list combines the modal tools and lists diaphragm eccentricity separately.

The beam screen shows storey scanning, X then Y numbering, ETABS design retrieval, cover and spacing inputs, through and extra bar ranges, end and middle stirrups, side reinforcement options and drawing exports. Its empty result area supplies no expected bar-selection outputs. The confinement screen shows a rectangular 400 × 500 mm example, ten 20 mm bars, 8 mm hoop, three ties and end lengths of 500 mm. One example does not establish the decision rules for other sections or verify its capacity. No settings or sample results are adopted as design recommendations.

## Connection and session

The operator chooses a running model. The screen lists the model, ETABS version
and process ID, offers refresh and allows browsing for `ETABSv1.dll`. The default
library follows the selected instance and loads once per session. The operator
can reconnect after closing the toolkit. Edits affect the connected model.
The v2 home window opens tools independently and indicates results and the next
seismic step. **S, R, V** list ETABS 22–24, while **P** says 23+. Cross-version
reconnection and invalidation of cached results after edits remain unverified.

## Module evidence and open questions

The final column identifies evidence still needed before claiming matching
behavior. An unknown means the sources above did not settle it.

| # | Tool | Documented input, action and output | Unresolved |
|---|---|---|---|
| 1 | Mass source and seismic loads | **S, A** identify the mass source and definition of static seismic loads. **P** illustrates zone, height and response reduction factor in a separate web example. | Pattern factors, roof live load, self-mass treatment and replacement rules. |
| 2 | Stiffness modifiers | **M** previews beam, column, wall and slab modifiers by code and limit state, applies them, saves separate ULS and SLS models and supports resetting to unity. **V** reports a 0.1 minimum in v2. | Exact terms, treatment of existing modifiers and file collisions. |
| 3 | Modal case and checks | **A, M** describe modal case definition, mass participation and a modal check. | Mode selection, directional thresholds, analysis reruns and missing results. |
| 4 | Fundamental period | **S, A** identify a period check. **P** illustrates a height-based period for an RC frame. | Desktop structural systems, height reference and analytical mode pairing. |
| 5 | Principal axes | **S** and subsequent source review identify signed participation, modal mass, an anticlockwise sweep from global X and an orthogonal comparison. | Reconcile model outputs, report formatting and case controls. |
| 6 | Spectrum and base shear | **A** compares static and dynamic shear at base reactions or a named ETABS level for scaling. **V** describes signed response selection on ETABS 24 only. | Case pairing, sign conventions, scale updates, zero shear and reanalysis. |
| 7 | Torsional irregularity | A [public demonstration description](https://in.linkedin.com/in/iarmashmomin) reports maximum/minimum displacement ratios by storey in X and Y, plots against a limit, and identifies the governing storey and direction. | Edge point selection, modal classification and coincident load steps. |
| 8 | CM, CR and eccentricity | **S** identifies centres of mass and rigidity and design eccentricity. | Diaphragm grouping, missing rigidity data, signs and accidental offsets. |
| 9 | Storey drift and displacement | **S, A** identify these result checks. | Case filters, limit states, envelope selection and reported locations. |
| 10 | Base shear share | **S, A** identify wall and column contributions. | Element grouping, cut level, other resisting systems and denominator. |
| 11 | Wall plan density | **S** names IS 1893 and IS 13920. | Directional area rules, openings, floor area basis and applicable editions. |
| 12 | Wind loads | **P** describes gust factor and force coefficient methods and ETABS load assignment. **S** names IS 875 Part 3 and IS 16700. | Geometry source, pattern ownership, eccentricity and load distribution. |
| 13 | Combinations | **A, P** describe directional sets, scaled sets and envelopes sent to ETABS. **R** allows service-only generation and replacing matching numbers. | Full case matrix, numbering conflicts and preservation of manual definitions. |
| 14 | Floor and wall diagrams | **R, P** describe storey sheets in PDF and DXF, grouping similar floors and an architectural plan underlay. | Which shell and frame loads are shown, grouping tolerance and underlay alignment. |
| 15 | RC beam detailing | **R, A, P** start from ETABS design results. Through bars use a common size along a line. Zone checks compare steel demand and provision. Outputs include sections, 3D views, DXF, bar schedules and Excel summaries. | Span continuity, anchorage, curtailment, congestion and units at import. |
| 16 | Ductile column shear and boundary elements | **S, P** identify IS 13920 column and wall shear design and boundary confinement. | Force combinations, capacity checks, boundary extents and detailing outputs. |
| 17 | Construction sequence and shortening | **R, V** mark this as a preview. It prepares storey groups, time-dependent materials and staged creep and shrinkage cases in ETABS. Outputs include differential column and wall shortening, compensation by floor, stage images and a report. | Stage timing, material laws, datum, compensation sign and overwrite rules. |
| 18 | Equivalent storey loads and thickness | **V** and subsequent source review identify bottom-cut magnitudes, maximum reported floor area per storey, editable overrides, 25 kN/m³ default and averages over positive-area levels. | Check project area definitions, coincident cases, staging and support reactions. |
| 19 | Selection and releases | **R** filters by type and storey, including the top storey. Secondary beam releases can be assigned, replaced or cleared. The brace option releases M2 and M3 at both ends. | Secondary beam classification, partial fixity and interaction with existing selections. |
| 20 | Reports | **R, S** describe one combined report and Word, PDF and HTML output. The installed guide lists Word as a dependency for PDF reports. | Section ordering, stale results, blank modules and pagination. |

For an independent comparison, retain the model version, display units, selected
cases, step, level and object IDs alongside each permitted sample output. For
edits, compare before and after assignments on an approved disposable model.
Public feature descriptions alone cannot validate code compliance, numerical
results or behavior on a live ETABS instance.
