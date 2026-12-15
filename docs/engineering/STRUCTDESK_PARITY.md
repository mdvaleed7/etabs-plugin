# StructDesk ETABS Toolkit — clean-room feature map

This map records documented behavior only. It draws from the installed StructDesk v2.0.0 README and the public Ilustraca product page and demos. It does not describe hidden implementation or claim to reproduce undocumented calculations.

| Screenshot checklist | Current repository coverage |
|---|---|
| Mass source and seismic loads | Seismic inputs exist; no complete mass-source review/write workflow. |
| Stiffness modifiers (IS 1893 / IS 16700) | Not implemented. |
| Modal case and modal analysis checks | Some modal/RSA case setup exists; mass-participation and clause checks are not a complete workflow. |
| Fundamental period, principal axes | Not implemented as checks/reports. |
| Response spectrum and base-shear scaling | Response-spectrum setup exists; automated dynamic base-shear scaling is not implemented. |
| Torsional irregularity; CM, CR, design eccentricity | Not implemented. |
| Storey drift and displacement | Not implemented as model-driven checks/reports. |
| Base shear for walls and columns; wall plan density | Not implemented. |
| Wind loads (IS 875 Part 3, IS 16700) | IS 875 Part 3 wind automation exists; IS 16700 coverage is not established. |
| Load combination generator | Existing configuration/load workflow creates ULS/SLS combinations. |
| Floor/wall loading diagrams (PDF/DXF) | Not implemented. |
| RC beam detailing, long sections, DXF, 3D | Not implemented. Existing reinforcement engines are slab focused. |
| Ductile column shear and boundary-element confinement | Not implemented. |
| Column shortening and construction sequence | Not implemented; the installed README marks this as a preview. |
| Equivalent storey loads and thickness | Not implemented. |
| Member selection and beam end releases | Added on this branch: filter frame objects by story/design orientation, explicitly check rows, add/replace/clear releases, and preset R2/M2 + R3/M3 at both ends for braces. The form verifies assignments by readback and does not unlock, save, or analyze. |
| Reports (Word/PDF/HTML) | Partial: exports current load/seismic logs, wind log and slab-screening rows as HTML with print styling. No native Word/PDF file writer and no report sections yet for future modules. |

The installed README lists ETABS 22, 23, and 24 support for v2.0.0. The user-supplied Connect screen shows the same version range, selects among running ETABS instances, and states that toolkit edits write directly to the connected live model. The public product page advertises the toolkit for ETABS 23+ and describes seismic checks, RC detailing, wind, and floor/wall diagrams. [Product page](https://ilustraca.in/structdesk/) · [cracked-section modifier demo](https://www.youtube.com/watch?v=vEDaKnshWmA)

Names and outputs are used as a requirements map. Calculation details, edge cases, and data-selection rules absent from public documentation remain unimplemented until they can be specified independently from the governing standards. The current branch adds the documented member-release workflow only; the broader toolkit remains incomplete.
