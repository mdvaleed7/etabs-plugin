# `etabs-plugin` (`EtabsHelper`) — Permanent Engineering & Development Standards

Read [`PROJECT_CONTEXT.md`](docs/engineering/PROJECT_CONTEXT.md), [`ENGINEERING_DECISIONS.md`](docs/engineering/ENGINEERING_DECISIONS.md), [`VALIDATION.md`](docs/engineering/VALIDATION.md), [`VERIFICATION_MATRIX.md`](docs/engineering/VERIFICATION_MATRIX.md), and [`ROADMAP.md`](docs/engineering/ROADMAP.md) before editing.

## 1. Repository Role & Architecture
- **Role:** Primary production C# / .NET 8 (`net8.0-windows`) **WPF-UI 4.3.0** (`lepoco/wpfui` Windows 11 Fluent Design) CSI ETABS plugin (`FluentHubWindow.xaml` + window-scoped `FluentThemeHelper` + `FluentLauncherWindow.xaml` desktop launcher hosting all 16 specialized engineering studios) for structural modeling automation, IS 875 Part 3:2015 Wind Engineering Studio, IS 456:2000 slab/flat-slab design, IS 1893:2016 seismic checks, IS 13920:2016 confinement & wall boundary elements, `fib MC2010` / IS 456 axial shortening, and multi-jurisdiction tall-building audits (IS 16700:2023, ACI 318-19 / ASCE 7-22, Eurocode 2/8).
- **Primary Targets:**
  - `csietabsplugin.csproj` — Main plugin assembly (`EtabsHelper.Plugin.dll`; requires local `ETABSv1.dll`).
  - `src/Launcher/Launcher.csproj` — Standalone launcher attaching to running ETABS instances.
  - `src/EtabsWindAutomation/EtabsWindAutomation.csproj` — IS 875:2015 wind calculation & applier library.
  - `src/EtabsWindAutomation.SmokeTests/EtabsWindAutomation.SmokeTests.csproj` — COM-independent engineering regression suite (runs in GitHub Actions without `ETABSv1.dll`).
- **Cross-Repo Boundary:** Do NOT copy new features back into `etabsloadssisgner` unless explicitly requested; see the portfolio consolidation plan in `docs/engineering/ROADMAP.md`.

## 2. Governing Design Codes, Jurisdictions & Units
- **Strict Single-Jurisdiction Isolation:** Never mix Indian (IS 456/875/1893/13920/16700), US (ACI 318-19 / ASCE 7-22), and Eurocode (EN 1992/1998) provisions inside one calculation. Preserve `TallCodeProfile.EnsureSingleJurisdiction` guards.
- **Units:** Internal engineering engines operate in explicit SI units (`m`, `mm`, `kN`, `kN·m`, `MPa`, `kPa`, `m/s`, `s`, `days`). Every ETABS COM boundary must read `GetPresentUnits()` and convert via `GravityUnits` (never assume `kN_m_C` without verifying).
- **No Unverified Clauses:** Record standard edition, clause number, units, load case, and independent hand-calculated reference in `docs/engineering/VERIFICATION_MATRIX.md` before changing any engineering formula.

## 3. Mandatory Build & Test Verification
- **CI / Offline Verification (no `ETABSv1.dll` required):**
  ```powershell
  dotnet run --project src/EtabsWindAutomation.SmokeTests/EtabsWindAutomation.SmokeTests.csproj -c Release
  ```
- **Local Windows + ETABS 24 Build (0 warnings, 0 errors required):**
  ```powershell
  dotnet build csietabsplugin.csproj -c Release
  ```
- **Honest Verification Reporting:** Passing `SmokeTests` verifies analytical math, unit conversions, HTML escaping, and mocked CSI property tables ONLY. Never report mocked smoke tests as live ETABS 24 runtime verification.

## 4. ETABS OAPI & Model Safety Rules
- Never invent ETABS OAPI methods; verify every COM method signature and enum against `ETABSv1.dll` metadata before use.
- **Never auto-deploy** under the legacy shared `AdvatechEtabsPlugin.dll` filename.
- **Never commit** CSI proprietary DLLs (`ETABSv1.dll`, `CSiAPIv1.dll`), user `.edb` models, or build/installer outputs.
- **Never silently unlock, save, analyze, or close** a user-owned ETABS model without explicit user action and confirmation.
- All HTML report emitters (`HtmlReportGenerator`, `TallBuildingAutomationEngine`, `AxialShorteningEngine`, `ConfinementWallEngine`, `FloorLoadDiagramExporter`, `ScheduleExport`) MUST HTML-encode every dynamic value via `WebUtility.HtmlEncode` and include UTC generation timestamps plus scope/Engineer-of-Record disclaimers.

## 5. Git & Change Management
- Default branch: `main`. Always develop on a dedicated feature branch and submit reviewable PRs; never force-push or merge safety-impacting changes without qualified engineering review.
- Update `docs/engineering/VALIDATION.md` and `docs/engineering/VERIFICATION_MATRIX.md` with actual executed test evidence on every engineering or API change.
