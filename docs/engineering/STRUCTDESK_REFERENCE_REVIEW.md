# StructDesk reference review

ETABS Helper remains the .NET 8 WPF production development baseline. The reference was StructDeskETABS main at `32adb15d7e0737fb8cf9bc5bf57869e4d43d8e6d`. No StructDesk source or runtime is included. The existing [workflow map](STRUCTDESK_PARITY.md) covers the reference routes and records their remaining differences.

## Changes in this review

| Reference workflow | Helper implementation and evidence |
|---|---|
| CM/CR and design eccentricity | Added directional IS 1893 (Part 1):2016 7.8.2 candidates to the existing diaphragm review. X loading uses the Y offset and Y span, and vice versa. Both candidates are retained for member-effect review. Semi-rigid or missing centres are held. |
| Mass source | Added a read-only self-weight overlap view to the existing mass-source studio. It uses the unnamed API result and reports possible overlap, with a warning to verify case/source association and total mass. |
| GUI | Added Ctrl+K and Escape to section search and matching of multiple words in any order. Existing WPF navigation and studios remain in place. |

The eccentricity arithmetic uses the signed global transverse CM minus CR offset. The sign of the static offset sets the transverse direction, with positive chosen at zero. For 2 m offset and 20 m width the candidates are 4 m and 1 m. For zero offset they are +1 m and −1 m. The magnitude alone does not determine the governing member force.

## Sources and limits

- [IS 1893 (Part 1):2016, 7.8.1–7.8.2](https://kwa.kerala.gov.in/wp-content/uploads/2023/07/Design-of-WTPs-OHSRs-GLSRs.pdf#page=54) and [IIT Kanpur worked torsion example](https://www.iitk.ac.in/nicee/IITGN-WB/EQ03.pdf#page=16). Confirm the project edition and amendments before use.
- [CSI mass-source behavior](https://docs.csiamerica.com/help-files/etabs/Menus/Define/Mass_Source.htm), [GetMassSource_1](https://docs.csiamerica.com/help-files/etabs-api-2016/html/1567e57d-e454-b444-617f-be7c66bfffd3.htm), and [GetSelfWTMultiplier](https://docs.csiamerica.com/help-files/etabs-api-2016/html/bd768e86-81f8-31dc-6a99-0ffe4a5f0538.htm). The older API documentation was checked alongside compilation against the installed ETABS 24 assembly.
- [CSI diaphragm centres of rigidity](https://docs.csiamerica.com/help-files/etabs/Menus/Analyze/Set_Load_Cases_to_Run.htm) explains how ETABS obtains CR. Native output provenance, physical width, code applicability and member effects require project review.
- [CSI modifier multiplication](https://docs.csiamerica.com/help-files/etabs/Menus/Define/Property_Stiffness_Modification_Factors_Form.htm) supports the existing product review. It does not establish the appropriate stiffness factors for a project.

## Additional implementation

| Workflow | Helper behavior |
|---|---|
| Evidence review | Consolidates mass overlap, effective modifier products, selected finished modal results and advisory base-shear scaling. Tables can be exported. |
| Mesh | Supports a manual rectangular panel and optional opening without a connected model, alongside the read-only ETABS geometry preview. |
| Member releases | Adds reviewed, explicitly confirmed add, replace and clear operations on an already unlocked model. Rejects partial fixity and CSI-documented unstable release patterns. Reads back each assignment and stops on failure. |
| Eccentricity | Exports proposed floor and diaphragm values for user-supplied directional target names. It does not write eccentricity overrides to ETABS. |

The [coverage table](STRUCTDESK_PARITY.md) records remaining differences. Static IS 1893 automatic load generation, floor-wise eccentricity overrides, and automatic staged construction/material and compensation writes remain incomplete. Reference report layouts, drawing outputs and numerical equivalence have not been established feature by feature. No live ETABS writes or engineering approval are implied by this review.

The release API contract and instability exclusions follow [CSI SetReleases](https://docs.csiamerica.com/help-files/etabs-api-2016/html/967eb7da-6e42-0708-a4e9-00a61d506575.htm), with the signature compiled against ETABS 24. This check does not establish global stability.
