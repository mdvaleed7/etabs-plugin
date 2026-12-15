# Optistruct ETABS Automation Plugin

This folder now builds one ETABS plugin assembly:

```text
bin/Release/net8.0-windows/AdvatechEtabsPlugin.dll
```

The single plugin host exposes six tabs:

- Building Configuration: IS 1893 seismic inputs and IS 875 gravity-load inputs.
- Load Definition: creates load patterns, load cases, gravity assignments, and IS 456 / IS 875 combinations.
- Wind Automation: applies IS 875 Part 3 wind story forces using `wind-settings.json`.
- Slab Designer: extracts slab panels from ETABS, designs/optimizes them per IS 456:2000, and can push optimized thicknesses back into ETABS.
- Member Selection & Releases: filters frame members by story/type, selects exact rows, and adds, replaces, or clears end releases. The brace preset releases R2/M2 and R3/M3 at both ends; assignments are read back from ETABS.
- Reports: exports the current load/seismic log, wind log and slab-screening results to escaped, print-styled HTML that can be opened in Word or printed to PDF. It reports existing outputs and performs no new checks.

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
