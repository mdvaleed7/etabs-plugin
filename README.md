# EtabsHelper for ETABS

This folder builds the **WPF-UI 4.3.0** (`lepoco/wpfui` Windows 11 Fluent Design) CSI ETABS plugin assembly (`FluentHubWindow` + 16 specialized engineering studios) and standalone `FluentLauncherWindow` desktop launcher:

```text
bin/Release/net8.0-windows/EtabsHelper.Plugin.dll
```

Both the ETABS plugin hub (`FluentHubWindow`) and standalone desktop launcher (`EtabsHelper.exe`) use native Windows 11 Mica backdrops, Dark/Light theme switching, live ETABS model telemetry KPI cards, category filtering, and window-scoped `ThemesDictionary` + `ControlsDictionary` (no `App.xaml` required inside `ETABS.exe`). The full tabbed workspace (`Form1`) remains one click away and exposes ten tabs:

- Tools: search by name or function and open a workflow (including `00 Tall Building Design Suite` and multi-code `02 Stiffness modifiers`). [See coverage and limitations for each tile](docs/engineering/STRUCTDESK_PARITY.md).
- Tall Building Design: strictly isolated multi-jurisdiction tall concrete building verification studio supporting **Indian Standards (IS 16700:2023 / IS 1893:2016 / IS 13920:2016 / IS 456:2000)**, **US Standards (ACI 318-19 / ASCE 7-22 / TBI)**, and **Eurocode (EN 1992-1-1 / EN 1998-1 DCM)** with read-only ETABS 24 data extraction, offline parametric mode, one-click multi-code stiffness modifier launch (ULS, SLS, Upper/Lower Bound), and HTML / DOCX / PDF / XLSX export.
- Building Configuration: IS 1893 seismic inputs and IS 875 gravity-load inputs.
- Load Definition: creates load patterns, load cases, gravity assignments, and IS 456 / IS 875 combinations.
- Wind Automation: applies IS 875 Part 3 wind story forces using `wind-settings.json`.
- Slab Designer: extracts slab panels from ETABS, designs/optimizes them per IS 456:2000, and can push optimized thicknesses back into ETABS.
- Member Selection & Releases: filters frame members by story/type, selects exact rows, and adds, replaces, or clears end releases. The brace preset releases R2/M2 and R3/M3 at both ends; assignments are read back from ETABS.
- Model Tables: refresh the available ETABS tables, filter by topic or name and preview a selected table. Check tables to include in the report. Checks persist across filters until you refresh the list or clear the checks.
- Review and drafting: beam plans and design demand tables, rectangular and round column schedules and eight manual comparison worksheets. Enter SI values with a decimal point or paste tab-separated rows including an identifier. Export worksheets separately. They do not write to ETABS.
- Reports: choose a title and export logs, cached slab results and checked tables to HTML, DOCX or PDF. DOCX and PDF require desktop Microsoft Word. Tables are read again at export using current ETABS display filters. No analysis runs. Review wide tables in HTML.

**Workflow tools** open from Tools. Review the [per-module coverage](docs/engineering/STRUCTDESK_PARITY.md) before using a result. The independent plugin includes seismic setup and review, modal direction sweeps, gravity and wind summaries, numbered combinations, beam and cage drafting, member grouping and a comparison of analysed construction stages. Read-only screens use the current ETABS result selection. Reopen them after changing the model. Confirmed writes can leave partial changes. Use a reviewed working copy.

**Loading diagrams** export DXF or printable HTML. Use Print / Save as PDF for paper output. Sheets include uniform area loads, opening outlines, concentrated and distributed loads on horizontal frames and joint forces and moments. Choose the patterns to show. The legend records direction, coordinate system, signed intensity and start/end fractions. Verify openings, unsupported geometry and other loads separately.

**Standalone ETABS 24 launcher**. Run `dotnet build src/Launcher/Launcher.csproj -c Release` and start `src/Launcher/bin/Release/net8.0-windows/EtabsHelper.exe` from its build folder. Select a running model or use the offline column schedule. Connecting opens a live plugin session. The launcher checks the selected process and model path. Recheck the model if switching between unsaved files.

See the [20 documented workflows](docs/engineering/STRUCTDESK_WORKFLOWS.md) and the [implementation map](docs/engineering/STRUCTDESK_PARITY.md).

## Build

Build the consolidated plugin from the root project, pointing at the installed ETABS API:

```powershell
dotnet build .\csietabsplugin.csproj -c Release "-p:EtabsApiPath=C:\Program Files\Computers and Structures\ETABS 24\ETABSv1.dll"
```

The build uses the explicit API path first, followed by a local `References` directory and ETABS 24, 23 or 22 in Program Files. Use Windows x64 and the .NET 8 Desktop Runtime. The standalone launcher uses the installed ETABS API. Restart the launcher after switching the API library.

## Setup and live checks

Run `scripts/Build-Installer.ps1` to package `dist/EtabsHelperSetup.exe`. Choose a dedicated empty directory. The uninstaller under Windows Installed Apps removes files that still match this package. It leaves modified settings, unrelated files, the folder and the running uninstaller in place. Older installers do not have these safeguards.

Use `Get-Process ETABS` to identify the intended instance. Run the following from the repository root with its numeric process ID.

```powershell
dotnet run --project src/Etabs24Checks -c Release -- <process-id>
dotnet run --project src/Etabs24Checks -c Release -- <process-id> --results
```

The optional results checks require an analysed model with modal and linear dead-load output available. The checker uses the current output selection and makes no assignments. Results depend on filters and available tables. See the [validation record](docs/engineering/VALIDATION.md) before relying on a report.

## ETABS Loading

Register/load this DLL in ETABS using the normal plugin manager workflow:

```text
bin/Release/net8.0-windows/EtabsHelper.Plugin.dll
```

Keep `wind-settings.json` beside the DLL. The build copies the default settings file automatically.

## Wind Regression Test

The wind calculator still has a smoke test against cached workbook values:

```powershell
dotnet run --project .\src\EtabsWindAutomation.SmokeTests\EtabsWindAutomation.SmokeTests.csproj
```

## Engineering Note

The release tool does not unlock, save, or analyze the model. It requires an explicit confirmation before writing and verifies the resulting release flags by readback. ETABS may reject unstable assignments. Test release changes on a disposable model, analyze the result, and obtain qualified engineering review before production use.

This plugin automates model operations and design checks, but final load paths, force distribution assumptions, ETABS units, load combinations, and slab design results must be reviewed by the responsible structural engineer before production use.
