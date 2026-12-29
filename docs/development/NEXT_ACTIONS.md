# Next Actions — Post-Consolidation Verification & Release Checklist

## 1. Immediate GitHub Cleanup (Requires Explicit User Approval)
All 6 branches are consolidated locally and backed up in `backups/etabs-plugin-all-branches-20261226.bundle` (`git bundle verify` PASSED). Once approved by the repository owner:
1. Push consolidated `main` to `origin/main` (non-force-push fast-forward/merge preserving original `da35236` history).
2. Close or mark resolved open PR #1 (`codex/structdesk-feature-review -> main`) and PR #3 (`codex/helper-parity-workflows -> codex/recovery-checklist`).
3. Delete the 5 obsolete remote branches (`codex/confinement-design-preview`, `codex/helper-parity-workflows`, `codex/recovery-checklist`, `codex/recovery-validation-fix`, `codex/structdesk-feature-review`) and local temporary branch `integration/consolidate-all-branches`.
4. Verify `git ls-remote --heads origin` reports **`refs/heads/main`** as the sole permanent remote branch.

## 2. Live Disposable-Model Qualification Pass (Next Engineering Sprint)
Create a dedicated disposable unlocked copy of a 3-storey + 10-storey benchmark `.EDB` model in ETABS 24 and execute:
1. **Native Tools-Menu Registration Test:** Register `bin/Release/net8.0-windows/EtabsHelper.Plugin.dll` via ETABS 24 **Tools → Add/Show Plugins**, launch `FluentHubWindow`, verify dark/light theme, telemetry, and clean shutdown (`cPluginCallback.Finish(0)`).
2. **Live Model-Writing Apply & Readback Pass:** Click **Apply** inside ETABS 24 on the disposable copy for:
   - `MemberSelectionReleasesForm` and `SetupReviewModifiers`: done with `Etabs24Checks.exe --assign-live <new folder>`; reviewed exact IS factors and the secondary beam finder remain
   - `WindStudioForm`: writer done with `Etabs24Checks.exe --wind-live <new folder> [PID]`; semi-rigid diaphragms and setbacks remain
   - `LoadStudiesForm` load combinations and both mass source editors: done with `Etabs24Checks.exe --loads-live <new folder> [PID]`; spectrum cases and scaled copies remain
   - `SeismicWriteForm`, `NativeSeismicForm`, `EccentricityWriteForm` and static storey wind: done with `Etabs24Checks.exe --seismic-live <new folder> [PID]`; semi-rigid diaphragms and spectrum torsion remain
   - Staged construction windows: done with `Etabs24Checks.exe --staged-live <new folder> [PID]`; creep size, walls and slabs remain
3. **Live CSI SAFE 22 Handoff Pass:** Open CSI SAFE 22 (`SAFE.exe`), import the JSON/CSV exported from `FoundationHandoffForm` via Foundation Designer / `csi-safe` MCP, and verify support coordinates, reactions, and bearing/punching outputs.
4. **Installer Verification on PowerShell 7.4+:** Run `scripts/Build-Installer.ps1`, `scripts/Build-PluginFileInstaller.ps1`, and `scripts/Test-InstallerFiles.ps1` on a clean `main` commit and archive SHA-256 checksums.
