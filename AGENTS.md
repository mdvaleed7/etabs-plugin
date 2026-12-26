# `etabs-plugin` (`EtabsHelper`) — Permanent Engineering & Development Standards

Read [`ARCHITECTURE.md`](docs/architecture/ARCHITECTURE.md), [`BRANCH_CONSOLIDATION.md`](docs/development/BRANCH_CONSOLIDATION.md), [`STRUCTDESK_PARITY.md`](docs/engineering/STRUCTDESK_PARITY.md), [`FOUNDATION_PARITY.md`](docs/engineering/FOUNDATION_PARITY.md), [`CODE_VERIFICATION.md`](docs/engineering/CODE_VERIFICATION.md), [`CSI_API_VERIFICATION.md`](docs/api/CSI_API_VERIFICATION.md), [`BENCHMARK_RESULTS.md`](docs/testing/BENCHMARK_RESULTS.md), and [`KNOWN_ISSUES.md`](docs/development/KNOWN_ISSUES.md) before making engineering or API changes.

## 1. Repository Role & Consolidated Architecture
- **Product Identity:** **OptiStruct ETABS Helper** (`EtabsHelper.Plugin.dll`) is the sole primary production C# / .NET 8 (`net8.0-windows`) CSI ETABS 24 plugin. Reference repositories (`StructDeskETABS`, `foundationplugin`) are audited references only — never replace ETABS Helper or redistribute proprietary reference binaries.
- **UI Shell:** Windows 11 Fluent WPF hub (`FluentHubWindow.xaml`, `lepoco/wpfui` 4.3.0) with 8 navigation categories (`Home`, `Seismic`, `Loads`, `Model Tools`, `Detailing`, `Foundations`, `Advanced`, `Reports`) exposing **45 unique workflow routes** (plus Classic Workspace `Form1` and standalone `Launcher.csproj`).
- **Primary Projects (all build cleanly on `.NET 8` SDK with 0 warnings, 0 errors):**
  - `csietabsplugin.csproj` → `bin/Release/net8.0-windows/EtabsHelper.Plugin.dll` (entry point `EtabsHelper.Plugin.cPlugin : cPluginContract`)
  - `src/Launcher/Launcher.csproj` → standalone desktop launcher (`EtabsHelper.dll` / `.exe`)
  - `src/EtabsWindAutomation/EtabsWindAutomation.csproj` → IS 875:2015 wind engine & ETABS applier (with post-write `PointObj.GetLoadForce` readback)
  - `src/EtabsWindAutomation.SmokeTests/EtabsWindAutomation.SmokeTests.csproj` → COM-independent analytical & regression suite
  - `src/Etabs24Checks/Etabs24Checks.csproj` → offline & read-only live ETABS 24 verification harness (`--typed-offline`, `--structdesk-offline`, `--hub-offline`, `--detail-report-offline`, `--mesh-offline`, `--foundation-offline`, `--apply-ui-offline`, `<PID> [--results]`)
  - `src/ReconstructedBeamChecks`, `src/ReconstructedFloorChecks`, `src/ReconstructedReportChecks`, `src/ReconstructedReportGuiBuild` → consolidated beam/column/wall/slab/staged/report verification suites
  - `src/Installer/EtabsHelperSetup.csproj` & `src/PluginFileInstaller/Installer.csproj` → Windows `.NET 8` installers
- **Foundation Boundary:** `FoundationDemandEngine.cs` + `FoundationHandoffForm.cs` provide read-only ETABS 24 support reaction extraction, strictly isolated IS 456:2000 / ACI 318-19 rigid isolated footing screening, and verified JSON/CSV handoff to **Foundation Designer** (`foundationplugin`) and **CSI SAFE 22**. Flexible 2D raft-soil solvers, pile caps, settlement, and crack width remain explicitly `NOT CHECKED` and delegated to Foundation Designer / CSI SAFE 22.

## 2. Governing Design Codes, Units & Engineering Honesty
- **Strict Single-Jurisdiction Isolation:** Never mix Indian (`IS 456:2000`, `IS 875 Part 3:2015`, `IS 1893:2016`, `IS 13920:2016`, `IS 16700:2023`, `IS 1904:1986`), US (`ACI 318-19`, `ASCE 7-22`), and Eurocode (`EN 1992-1-1`, `EN 1998-1`) provisions inside one calculation. Preserve `TallCodeProfile.EnsureSingleJurisdiction` and `FoundationDemandEngine.FoundationCode` isolation.
- **Units:** Internal calculation engines operate in explicit SI (`m`, `mm`, `kN`, `kN·m`, `MPa`, `kPa`, `m/s`, `s`, `days`). Every CSI COM adapter must call `GetPresentUnits()` and convert via `GravityUnits`.
- **Verified Live ETABS 24 Sign Conventions:**
  - `Story Forces` table column `P`: positive (`P > 0`) for downward gravity/compression (matches `Base Reactions` `FZ > 0`). `AnalysisTables.VerticalForces` negates `P` at the adapter boundary for `GravityInventory`'s internal tension-positive convention.
  - `Results.JointReact`: upward `F3 > 0` equals downward compressive load `FzCompressionKn > 0` on the footing; horizontal/moment actions on footing negate `F1, F2, M1, M2, M3`. Uplift (`Fz <= 0`) is never masked with `Math.Abs`.
- **Fail-Closed Statuses:** Always emit explicit `PASS`, `FAIL`, `NOT CHECKED`, `NOT APPLICABLE`, or `VALIDATION PENDING`. Never return green `PASS` when inputs, analysis results, or code clauses are missing or unverified.

## 3. Apply-Button & Model-Write Safety Contract
Every model-writing dialog MUST:
1. Keep Apply/action buttons docked in a dedicated non-scrolling bottom bar (never clipped at `MinimumSize` or >100% DPI — enforced by `Etabs24Checks --apply-ui-offline`).
2. Follow `Read Model → Define Inputs → Validate → Preview → Confirm & Apply → Post-Write Readback → Report`.
3. Never silently unlock, save, analyze, or close a user ETABS model.
4. Keep `ModelWriteGuard` snapshot checks (`path`, `SHA256`, `units`, `lock`) active before and after writes.
5. Keep HTML report outputs XSS-safe via `WebUtility.HtmlEncode`.

## 4. Mandatory Build & Verification Commands
Run after every engineering, API, or GUI change:
```powershell
# 1. Build main plugin & checks (0 warnings, 0 errors)
dotnet build csietabsplugin.csproj -c Release
dotnet build src\Etabs24Checks\Etabs24Checks.csproj -c Release

# 2. Run ALL 11 offline test suites
.\src\EtabsWindAutomation.SmokeTests\bin\Release\net8.0-windows\EtabsWindAutomation.SmokeTests.exe
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --typed-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --structdesk-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --hub-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --detail-report-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --mesh-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --foundation-offline
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe --apply-ui-offline
.\src\ReconstructedBeamChecks\bin\Release\net8.0\ReconstructedBeamChecks.exe
.\src\ReconstructedFloorChecks\bin\Release\net8.0\ReconstructedFloorChecks.exe
.\src\ReconstructedReportChecks\bin\Release\net8.0\ReconstructedReportChecks.exe

# 3. Optional read-only live ETABS 24 check (disposable/approved model only; zero mutations)
.\src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe <ETABS_24_PID> --results
```

## 5. Git & Qualification Discipline
- Single permanent branch: `main`. Never force-push or rewrite production history.
- Keep `docs/engineering/feature_parity_ledger.json`, `docs/testing/BENCHMARK_RESULTS.md`, and `docs/api/CSI_API_VERIFICATION.md` synchronized with actual executed evidence.
- Never commit CSI DLLs (`ETABSv1.dll`, `SAFEv1.dll`), user `.edb`/`.fdb` files, or build outputs.
