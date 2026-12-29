# OptiStruct ETABS Helper

**Local development source only.** All existing approval and release holds remain in force. See the [22-tool comparison and local checks](docs/engineering/STRUCTDESK_MENU_COMPARISON.md) for the evidence and outstanding live checks.

## Where to find the changes

- **Seismic → 01 Mass source & loads** and **Named mass sources** share pattern and self-weight checks. **03 Modal case** also checks the selected definition before assignment and compares its evidence on readback.
- **Loads → 14 Loading diagrams → Export Print / PDF Sheets…** writes a single PDF directly for selected sheets. Select printable HTML for browser printing. The separate combined report composer still needs desktop Word for PDF conversion.
- **Seismic → 02 Stiffness modifiers** offers a separate working-copy operation and a reset preview. **03 Modal case** has a separate vector editor. **Native seismic patterns** can preview a change from supported automatic periods to user-defined values.
- **Home** shows the first numbered seismic step without a captured result for the selected model. Captures follow the model when switching. They carry no engineering approval.

## Local feature folders

Open [csietabsplugin.csproj](csietabsplugin.csproj) in Visual Studio. This local source copy follows StructDesk's module layout using OptiStruct names. It retains the existing .NET 8 assembly, namespaces and workflows. The source ZIP contains the development projects and carries no installer or installed plugin.

| Folder | Contents |
| --- | --- |
| [OptiStruct.Etabs](OptiStruct.Etabs/) | Plugin entry, WPF hub, classic workspace, model switching, seismic and loads |
| [OptiStruct.Etabs.Stiffness](OptiStruct.Etabs.Stiffness/) | Working copies, modifier preview, application and stiffness review |
| [OptiStruct.Etabs.Wind](OptiStruct.Etabs.Wind/) | Wind studio, assignment and standalone wind engine |
| [OptiStruct.Etabs.LoadDiagram](OptiStruct.Etabs.LoadDiagram/) | Loading sheets, drawing underlays, direct PDF, HTML and DXF |
| [OptiStruct.Etabs.Members](OptiStruct.Etabs.Members/) | Member selection, topology and end releases |
| [OptiStruct.Etabs.BeamDetailing](OptiStruct.Etabs.BeamDetailing/) | Beam plans, bars, joints, drawings and bending schedules |
| [OptiStruct.Confine](OptiStruct.Confine/) | Columns, confinement, common cages and connected joints |
| [OptiStruct.Wall](OptiStruct.Wall/) | Wall assemblies and web detailing |
| [OptiStruct.Etabs.Shortening](OptiStruct.Etabs.Shortening/) | Construction stages, materials and axial shortening |
| [OptiStruct.Etabs.DesignReport](OptiStruct.Etabs.DesignReport/) | Report composer, native DOCX, calculation snapshots, workbooks and schedules |
| [OptiStruct.Etabs.Mesh](OptiStruct.Etabs.Mesh/) | Native mesh evidence and preview |
| [OptiStruct.Etabs.Slabs](OptiStruct.Etabs.Slabs/) | Slab calculations, screening, openings and strips |
| [OptiStruct.Etabs.TallBuildings](OptiStruct.Etabs.TallBuildings/) | Tall-building checks, stability, backstay and audits |
| [OptiStruct.Etabs.Foundations](OptiStruct.Etabs.Foundations/) | Support reactions, footing screening and export |
| [installer](installer/) | Desktop and plugin installer projects |
| [src](src/) | Standalone launcher and existing offline check projects at their original command paths |

All 12 direct offline suites passed. The pinned AutoVerify runner stopped for review of the relocated installer payload path. Its other protected files also need owner review before publishing. Existing engineering and release holds remain in place. Earlier validation records refer to the layout in their tested revision.

**Independent structural engineering automation plugin for CSI ETABS 24 (.NET 8 / Windows WPF + WinForms).**

> **Engineering Notice:** This consolidated repository preserves explicit verification evidence across offline analytical benchmarks, DLL signature reflection, GUI anti-clipping checks, and read-only live ETABS 24 validation. Features whose live model-write round trips or interactive desktop qualifications are still pending are marked explicitly as `VALIDATION PENDING` or `NOT CHECKED` — never treat an unqualified preview as a construction design pass.

## Consolidated Capabilities (8 Categories, 45 Hub Routes)

| Category | Routes | Key Capabilities |
|---|---:|---|
| **Home** | — | Live model identity, units, lock status, analysis case roster, dark/light theme toggle, Classic Workspace launcher |
| **Seismic** | 16 | Mass source & named mass source editor, multi-code stiffness modifiers (IS/ACI/EC + reviewed custom DOF), Eigen/Ritz modal setup, modal participation & period checks, principal axes CQC/SRSS sweep, response spectrum & base shear scaling, torsional irregularity, drift & displacement, base shear share, wall density, diaphragm CM/CR, automatic seismic loads, native IS 1893 patterns, floor-wise eccentricity overwrites |
| **Loads** | 4 | IS 875 Part 3:2015 Wind Design Studio (static, gust factor, across-wind Figs. 10–11, IS 16700 accelerations, charts & readback-verified ETABS apply) + static storey wind + JSON batch runner; ASCE 7-22 and EN 1991-1-4 wind loads; numbered load combinations (IS, ASCE 7-22, EN 1990); floor/wall loading diagrams (manual and automatic grouping, direct multi-sheet PDF, DXF, printable HTML, and calibrated underlays); equivalent gravity loads & thickness review |
| **Model Tools** | 5 | IS 800:2026 checks of steel I-section columns and rafters, prismatic or tapered; Read-only Mesh Designer / QA studio (floor & wall openings, local U/V, schedule export); Member Selection & End Releases (secondary-beam detector + guarded preview & apply); Model Evidence Review (mass overlap, effective modifiers, modal & scaling audit); native Model Tables explorer |
| **Detailing** | 9 | RC beam plans, numbering, continuous multilayer reinforcement & DXF/SVG; column & wall boundary schedules; IS 13920 confinement & wall boundary studio; ACI 318 / Eurocode 8 detailing of beams, columns and wall boundaries; plan & joint detailing (3D joint cage DXF); grouped column & wall cages (Share/Split/Regroup + JSON save/open + action import); grouped full wall assemblies; slab detailing & strips (mat/openings, cantilever, flat-slab punching, native strips); Bar Bending Schedule (BBS) |
| **Foundations** | 1 | **Foundation Demands & SAFE Handoff**: read-only ETABS 24 `Results.JointReact` extraction (uplift-safe, global-axis verified), strictly isolated IS 456:2000 / ACI 318-19 rigid isolated footing screening (exact IS 456 Table 19 & ACI 318-19 Table 22.5.5.1(c)/22.6.5.2 size effect), and JSON/CSV handoff to **Foundation Designer** & **CSI SAFE 22** (flexible raft/pile cap explicitly `NOT CHECKED`) |
| **Advanced** | 10 | Multi-jurisdiction Tall Building Code Review (IS 16700:2023, ACI 318-19/ASCE 7-22, Eurocode 2/8); IS 16700 stability & backstay upper/lower-bound plans; construction sequence planner; staged setup writes & staged case/material plan; differential shortening; time-dependent axial shortening (`fib MC2010` / IS 456 AAEM); slab screening; legacy building config & load definition |
| **Reports** | 2 | Report composer with native DOCX output and optional PDF conversion through desktop Word, HTML reports with captured calculation provenance, company logo, precision controls, and independent comparison worksheets |

## Requirements & Build

- **OS / Runtime:** Windows x64, .NET 8 SDK / .NET 8 Windows Desktop Runtime.
- **ETABS API:** Vendor-installed `C:\Program Files\Computers and Structures\ETABS 24\ETABSv1.dll` (never committed to this repository).

```powershell
# Build main plugin assembly (EtabsHelper.Plugin.dll)
dotnet build .\csietabsplugin.csproj -c Release "-p:EtabsApiPath=C:\Program Files\Computers and Structures\ETABS 24\ETABSv1.dll"

# Build launcher & installers
dotnet build .\src\Launcher\Launcher.csproj -c Release
dotnet build .\installer\Desktop\EtabsHelperSetup.csproj -c Release
dotnet build .\installer\Plugin\Installer.csproj -c Release
```

Primary plugin binary output: `bin/Release/net8.0-windows/EtabsHelper.Plugin.dll` (entry point `EtabsHelper.Plugin.cPlugin`). This source snapshot excludes Git history. The plugin installer packaging script requires a clean Git checkout with an identifiable commit.

## Automated verification

With the ETABS 24 API installed, the following 12 suites run offline from the project root.

```powershell
dotnet build .\src\Etabs24Checks\Etabs24Checks.csproj -c Release
dotnet run --project .\src\EtabsWindAutomation.SmokeTests\EtabsWindAutomation.SmokeTests.csproj -c Release
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --typed-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --structdesk-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --hub-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --detail-report-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --mesh-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --foundation-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --apply-ui-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --parity-gaps-offline
dotnet run --project .\src\ReconstructedBeamChecks\ReconstructedBeamChecks.csproj -c Release
dotnet run --project .\src\ReconstructedFloorChecks\ReconstructedFloorChecks.csproj -c Release
dotnet run --project .\src\ReconstructedReportChecks\ReconstructedReportChecks.csproj -c Release
```

GitHub runs all 12 suites. The eight `Etabs24Checks` suites build there against `src/EtabsApiStub`, which holds only the API names this plugin calls and cannot connect to ETABS. If a build there reports a missing `ETABSv1` member, add its declaration to that file.

Live wind check (needs an ETABS 24 licence; builds, solves and compares scratch models only). Give a folder that does not exist yet, and optionally the process ID of an ETABS with no model open:

```powershell
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --wind-live C:\Temp\wind-check
```

Live check of member releases and stiffness modifiers, on the same terms:

```powershell
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --assign-live C:\Temp\assign-check
```

Live check of load combinations and mass source, on the same terms:

```powershell
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --loads-live C:\Temp\loads-check
```

Live checks of the seismic, eccentricity and storey wind windows, and of staged construction, on the same terms:

```powershell
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --seismic-live C:\Temp\seismic-check
```

```powershell
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --staged-live C:\Temp\staged-check
```

Live check of the project setup page, on the same terms:

```powershell
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --setup-live C:\Temp\setup-check
```

Live check of the input checklist, on the same terms:

```powershell
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --checklist-live C:\Temp\checklist-check
```

Live check of the output checklist, on the same terms:

```powershell
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --output-live C:\Temp\output-check
```

Live check of the IS 13920 member checks and the ASCE 7 / ACI 318 and Eurocode 8 high-rise pages, on the same terms (`--output-live` also covers the IS 16700 page):

```powershell
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --compliance-live C:\Temp\compliance-check
```

Live check of the IS 800 steel member window, on the same terms:

```powershell
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --steel-live C:\Temp\steel-check
```

Live checks require a separately approved ETABS model and process ID. No live model is needed for the offline suites.

## Documentation Index

- [Architecture](docs/architecture/ARCHITECTURE.md)
- [Branch Consolidation Matrix](docs/development/BRANCH_CONSOLIDATION.md)
- [Current StructDesk comparison](docs/engineering/STRUCTDESK_MENU_COMPARISON.md)
- [Earlier StructDesk audit](docs/engineering/STRUCTDESK_PARITY.md) & [Machine-Readable Feature Ledger](docs/engineering/feature_parity_ledger.json)
- [Foundation Designer Parity & SAFE Handoff](docs/engineering/FOUNDATION_PARITY.md)
- [Engineering Code Verification](docs/engineering/CODE_VERIFICATION.md)
- [CSI API Verification (`ETABSv1.dll` / `SAFEv1.dll`)](docs/api/CSI_API_VERIFICATION.md)
- [Benchmark & Live ETABS 24 Results](docs/testing/BENCHMARK_RESULTS.md)
- [Known Issues & Limitations](docs/development/KNOWN_ISSUES.md) | [Next Actions](docs/development/NEXT_ACTIONS.md)
