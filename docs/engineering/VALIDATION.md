# Validation | 2026-12-13

## Principal axes and equivalent storey loads

The Release launcher and plugin compile against ETABS 24. The COM-independent smoke executable checks a signed 135° modal peak between samples, equal-period CQC and SRSS, an ambiguous orthogonal pair and spectrum breakpoints. It also checks duplicate floor areas in mm², overlapping gravity cases, the base-reaction review threshold, a missing cut, mixed loads and the 140 mm weighted example in [engineering decisions](ENGINEERING_DECISIONS.md).

Offline checks rendered both forms, bound the results grid and inspected a sample workbook from the shared export writer. The worksheet contained the expected four rows and no formulas for a formula-like text value.

Live validation remains open. Compare the chosen modal case, mass, signs and output selection with the ETABS results. Verify the tower, force units, floor areas, overrides, bottom P at every level, base reaction and repeated load patterns on an analysed benchmark. Confirm the model and output selection are unchanged. These checks establish no engineering approval.

`dotnet run --project src/EtabsWindAutomation.SmokeTests` passed five existing workbook comparisons after removing the test dependency on ETABS 23. Non-finite outputs now fail. X terrace along, X story 4 along, X terrace cross, Y terrace along and cross: 1098.884, 779.119, 654.307, 254.922, 103.599 kN; tolerance 0.75 kN. Root build passed with `dotnet build csietabsplugin.csproj "-p:EtabsApiPath=C:/Program Files/Computers and Structures/ETABS 24/ETABSv1.dll"`.

## Gravity regression checks

The smoke executable links the actual gravity writer, reader, geometry, slab and wind story routines to in-memory CSI fixtures. No CSI binary is required. Run the commands above in each repository.

- Simply supported 1 m strip: E = 25,000 N/mm2, D = 200 mm, I = 666,666,667 mm4, L = 4,000 mm, M = 8 kNm. Subtract the zero-load shrinkage baseline: 5ML^2/(48EI) = 0.800 mm, previously 0.160 mm. Tolerance 1e-8 mm.
- 3 x 7 m roof with 200 mm supports, 150 mm M25 slab, Fe500, cover 20 mm and 10 mm X bars: d = 125 mm, effective span 2.925 m. 1.5(0.150 x 25 + 1.5 + 3) = 12.375 kPa. Simply supported M = wL^2/8 = 13.23448 kNm/m. Annex G expression gives 253.8226 mm2/m (tolerance 0.01). No thickness change.
- In N-mm, 1.5 and 3 kPa give 0.0015 and 0.003 N/mm2. Four perimeter beams receive 8 N/mm. No wall, opening, diagonal or column assignment. Repeat, simulate a failed write, reverse global Z, remove loads and check kip-ft conversions. In kN-m the wind reader includes the 6 m roof above the 3 m floor.
- Fe550, M25, b = 1000 mm, d = 100 mm: limiting strain ratio 0.0035/(0.0055 + 0.87 x 550/200000) gives 32.48 kNm/m. Reject 33. At 13 m, the live-only uncracked strip with M = 20 kNm exceeds the 20 mm post-finish limit but not the 52 mm total limit. The equal-support square regression checks 180 mm2/m gross minimum steel on each axis, not the full Table 26 dataset.
- Invalid Table 26 case, unavailable bar arrangement, rejected thickness trials, locked model and changed source section cannot justify a write. The failed 150 mm trial series ends at 340 mm and retains 150 mm, not an untested 350 mm.
- End-to-end increase: use the same roof with a selected 20 mm X bar. Existing 150 mm is below 8 x 20; next trial 160 mm gives d = 130, Leff = 2.930 m, wu = 12.75 kPa, M = 13.68218 kNm/m, Ast = 251.826 mm2/m. Verify the assigned section and its material/thickness by readback. A simulated successful API return with no change must not count as applied. No live write or engineering acceptance implied.

## Seismic checks (India, IS 1893 Part 1:2016)

- [Clause 6.4.2](https://www.cracindia.in/admin/uploads/IS-1893---part-1.pdf#page=12): separate 5% static and response spectrum ordinates at 0.05 s (2.5 vs 1.75); medium at 2 s = 0.68; hard, medium, soft after 4 s = 0.25, 0.34, 0.42. [Table 7](https://nfrlyconstruction.org/uploads/File/Codes/17072023-30_147_IS_1893-part-1-2016-1.pdf_504314034.pdf#page=21): for W = 10,000 kN check 70, 110, 160, 240 kN by zone II to V. Audit only, no automatic base shear scaling.
- [CSI response spectrum case](https://docs.csiamerica.com/help-files/etabs/Menus/Define/Load_Cases/Response_Spectrum.htm): for a dimensionless Sa/g function, III, I = 1, R = 5, scale = 9.80665 x 0.16 / 10 = 0.1569064 m/s2 = 156.9064 mm/s2. Global U1 and U2 both at zero degrees. Do not apply g twice.
- ETABS 24 local interface inspection found GetValues but no cFunctionRS.SetUser. Verify the existing 5% dimensionless spectrum before configuring cases. No mass-source replacement: review mass source including roof live load, mode participation, damping, combinations, eccentricity and dynamic base shear against applicable edition and amendments. No live model test; qualified review required.

## Member Selection & Releases

The new form lists frame names, labels, stories, design orientations, sections, and current end releases. Users filter by story/type and check the exact frames to change. Assign adds the checked local DOFs, Replace sets the full I/J release pattern, and Clear removes all releases. The brace preset checks R2/M2 and R3/M3 at both ends; no member is checked automatically.

The local ETABS 24 ETABSv1 interface exposes GetLabelFromName, GetDesignOrientation, GetReleases, SetReleases, SetSelected, and GetModelIsLocked. CSI documents the six release indices as U1, U2, U3, R1, R2, R3 and identifies SetReleases as an end-release / partial-fixity assignment. [SetReleases API](https://docs.csiamerica.com/help-files/etabs-api-2016/html/967eb7da-6e42-0708-a4e9-00a61d506575.htm) · [GetLabelFromName API](https://docs.csiamerica.com/help-files/etabs-api-2016/html/d94c2245-0b92-e37d-51c8-32d008400ef2.htm)

Build check: `dotnet build csietabsplugin.csproj -p:EtabsApiPath='C:/Program Files/Computers and Structures/ETABS 24/ETABSv1.dll'` succeeded with 0 warnings and 0 errors.

Not verified: live ETABS selection, release assignments, solver stability, or behavior on other ETABS versions. The tool checks the model lock state, does not unlock/save/analyze, requires user confirmation before edits, and reads back each assignment. Qualified review and a disposable-model analysis are still required before use.

## Model Tables, session reports and DXF

Release build against the ETABS 24 API succeeded with zero warnings and errors. The COM-independent smoke program passed, including HTML escaping and a 3 × 7 m roof at 6 m with an opening and a vertical 3 × 3 m wall. The Office pattern's −0.003 N/mm² in global Z must display as +3 kPa down. The wall starts at the upper left in the elevation and has no uniform assignment. The opening is omitted.

On one running ETABS 24.0.0 model in kip-in, a local harness invoked the built assembly's read methods. The API offered 101 tables. The five sampled reads returned 15 story rows, 19 load pattern rows, 1 mass source row, 514 uniform area assignment rows and 36 frame release rows. A checked story table survived hiding and restoring it through search. The in-memory DXF contained 588 horizontal outlines, 199 vertical outlines, zero omissions and 514 load labels. Counts agree on this model. Individual coordinates and values were not independently verified. No model changes or analysis were performed.

The drawing uses [closed polylines](https://help.autodesk.com/cloudhelp/2024/ENU/AutoCAD-DXF/files/GUID-748FC305-F3F2-4F74-825A-61F04D757A50.htm) and [text](https://help.autodesk.com/cloudhelp/2023/ENU/AutoCAD-DXF/files/GUID-62E5383D-8A14-47B4-BFC4-35824CAE8363.htm). Elevations are grouped to the nearest mm. A corner average can put labels outside a concave floor. CAD import, overlaps and full submission drawings remain unverified.

Desktop Word converted a synthetic HTML sample using [Word format IDs](https://learn.microsoft.com/en-us/office/vba/api/word.wdsaveformat). The DOCX contained the sample heading and the PDF had a valid signature and end marker. Printing, page layout, wide tables, ETABS plugin registration and the complete interactive export workflow remain unverified. Model Tables reads the current ETABS display selection while logs and slab results come from session state. The export performs no new design checks.

## Search, launcher and drafting increment

Both Release targets built against ETABS 24 with zero warnings or errors. A read-only harness enumerated one running instance through the launcher, constructed the main form with nine tabs and 21 tool entries, and read 15 storeys and 86 level beams on the sampled storey. It returned one mass source row and 3,143 modifier rows (2,052 frames, 787 shells, 300 frame sections, 4 shell sections), with no reported read errors. No stiffness changes, analysis, design or model saves were performed. Printable output contained 210 sections, 625 polygons after grouping and no omitted areas. Browser pagination and CAD import remain unverified.

The supplied rectangular example has 3 and 4 bars per face. Counting corners once gives 2 × (3 + 4 − 2) = 10. Main-bar cover 40 mm less an 8 mm hoop gives 32 mm. Both matched the form. The drawing uses manually specified hoop zones and nominal pitch. It does not determine tie layouts, hook lengths or adequacy. The reported 65 mm pitch is an example input only. The Excel stream produced five parseable XML parts. Opening in Excel, drawing accuracy and detailed beam results on a designed model remain unchecked.

The offline smoke program covers all eight review sheets. Two floors with dead loads 500 and 900 kN over 100 and 300 m², at 25 kN/m³, give 200 mm on the first floor and 140 mm over both. Live loads of 200 and 300 kN give 1.25 kPa area-weighted. The entered loads must be incremental and already reconciled with the areas. The other fixtures include signed shears, zero edge displacement and a negative drift peak at step 2. These are arithmetic and data-handling checks only.

Peak summaries keep one original row for each component and case group. Do not combine independent peaks as a simultaneous vector. Peak modal mass does not identify a fundamental mode by itself. The source model had no analysis output available for a live check. [CSI modal participation](https://docs.csiamerica.com/manuals/etabs/Analysis%20Reference.pdf#page=399), [rigidity results](https://docs.csiamerica.com/help-files/etabs/Menus/Analyze/Set_Load_Cases_to_Run.htm), [beam summaries](https://docs.csiamerica.com/help-files/etabs-api-2016/html/c3556046-fd3f-4559-7659-966eb731ea4c.htm).

## Limits

**Slab identity.** Both plugins failed the same overwrite fixture before the change. Both now pass SlabChecks.cs and all five existing wind comparisons; both root builds passed against ETABS 24. The smoke project links the production updater to a simulated case-insensitive CSI property table, not a live model. Seed two existing M40 sections at 180 and 190 mm. Four panels (200/M25, 200/M30, 200.4/M25, 200/M25) must create exactly three new definitions, preserve both originals and reuse the first assignment. Check changed cached definitions, list/write failures, retry, absent material, invalid thickness and unknown units. Independently, 304.8 mm = 30.48 cm = 0.3048 m = 12 in = 1 ft (absolute tolerance 1e-10 in display units).

Interface invariant only; no load case, code edition or amendment involved. No live round trip, concurrency, rollback, analysis or design approval tested. Wind comparisons are not independent standard validation.
