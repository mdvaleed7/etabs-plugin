# Optistruct ETABS Automation Plugin

This folder now builds one ETABS plugin assembly:

```text
bin/Release/net8.0-windows/AdvatechEtabsPlugin.dll
```

The single plugin host exposes seven tabs:

- Building Configuration: IS 1893 seismic inputs and IS 875 gravity-load inputs.
- Load Definition: creates load patterns, load cases, gravity assignments, and IS 456 / IS 875 combinations.
- Wind Automation: applies IS 875 Part 3 wind story forces using `wind-settings.json`.
- Slab Designer: extracts slab panels from ETABS, designs/optimizes them per IS 456:2000, and can push optimized thicknesses back into ETABS.
- Member Selection & Releases: filters frame members by story/type, selects exact rows, and adds, replaces, or clears end releases. The brace preset releases R2/M2 and R3/M3 at both ends; assignments are read back from ETABS.
- Model Tables: refresh the available ETABS tables, filter by topic or name and preview a selected table. Check tables to include in the report. Checks persist across filters until you refresh the list or clear the checks.
- Reports: choose a title and export logs, cached slab results and checked tables to HTML, DOCX or PDF. DOCX and PDF require desktop Microsoft Word. Tables are read again at export using current ETABS display filters. No analysis runs. Review wide tables in HTML.

**Floor and wall DXF** is a separate action under Reports. It draws horizontal plans by elevation and individual vertical panel elevations in mm. The schedules show only direct uniform area assignments in kPa. Openings and unsupported geometry are counted and omitted. Frame, point and nonuniform loads are outside this drawing.

See the [20 documented workflows](docs/engineering/STRUCTDESK_WORKFLOWS.md) and the [implementation map](docs/engineering/STRUCTDESK_PARITY.md).

## Build

Build the consolidated plugin from the root project, pointing at the installed ETABS API:

```powershell
dotnet build .\csietabsplugin.csproj -c Release "-p:EtabsApiPath=C:\Program Files\Computers and Structures\ETABS 24\ETABSv1.dll"
```

The project references `ETABSv1.dll` from:

```text
C:\Program Files\Computers and Structures\ETABS 22\ETABSv1.dll
```

If the DLL is not there, place a copy at:

```text
References\ETABSv1.dll
```

The project targets `net8.0-windows`, WinForms, and x64.

## ETABS Loading

Register/load this DLL in ETABS using the normal plugin manager workflow:

```text
bin/Release/net8.0-windows/AdvatechEtabsPlugin.dll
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
