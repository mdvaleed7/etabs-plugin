# OptiStruct-AutoVerify — Experiment Lessons Log

Read this log before proposing any new hypothesis. Record every kept improvement, reverted attempt, flaky test, and root cause concisely.

## Environment & Harness Baseline Findings (2026-12-26)
- **SDK & Tool Pinning:** Host runs `.NET SDK 8.0.422` and Windows PowerShell `5.1` (no `pwsh` 7). `dotnet-stryker` is pinned to `4.8.1` and `ilspycmd` to `9.0.0.7889` in `.config/dotnet-tools.json` because v5+/v10+ packages use the .NET 10 tool manifest format.
- **SonarAnalyzer Licence Pin:** `SonarAnalyzer.CSharp` is pinned to `9.32.0.97167` (**LGPL-3.0**, build-time `PrivateAssets="all"` only) rather than v10+ (`SSALv1`).
- **COM Decoupling:** Splitting `FoundationDemandEngine` into pure COM-free `FoundationDemandEngine.cs` (`OptiStruct.AutoVerify.Core`, `net8.0`) and COM-only `FoundationDemandEngine.Etabs24.cs` enables Coverlet, FsCheck, and Stryker.NET without requiring `ETABSv1.dll` in standard CI.
- **WinForms FlaUI UIA3 Detail:** WinForms `DropDownList` ComboBoxes fail `FlaUI ComboBox.get_Items()` until expanded/focused; driving `Focus()` + `Keyboard.Press(VirtualKeyShort.DOWN)` + `btnRun.Invoke()` deterministically exercises real Win32 event handling and catches disconnected buttons.
- **ACI 318-19 Size Effect Verified in Live GUI:** Switching the 600 mm offline benchmark footing from IS 456:2000 to ACI 318-19 Table 22.5.5.1(c) transitions `One-Way Shear X` to `Util=1.091 (FAIL)` due to $\lambda_s = \sqrt{2/(1+0.004 d)} = 0.794$.
- **Live ETABS 24 Sign Convention:** ETABS 24 `Story Forces` column `P` reports downward gravity as positive (same sign as `Base Reactions FZ`); `AnalysisTables.VerticalForces` negates `P` at the adapter boundary. `Results.JointReact` upward `F3 > 0` matches downward compressive footing load (`691.50 kN == 691.50 kN` verified vs ETABS MCP).
- **Stryker.NET Linked-File Diff Mutation (ILSpy-verified):** `Stryker.Abstractions.FilePattern` `{start..end}` takes **0-based UTF-16 character offsets (`TextSpan.FromBounds`)**, not line numbers, and `--since` fails on linked `<Compile Include="..\..\FoundationDemandEngine.cs">`. Mapping `git diff --ignore-cr-at-eol -U0` hunks to UTF-16 character spans inside `stryker-run-config.json` caught adversarial point-hardcode `F5B` (`35.00% < 65%`, 13/20 mutants survived) in ~53s.
- **Seeded-Fault Acceptance Proof (2026-12-26):** All 8 required seeded faults (`F1`–`F8`), plus adversarial point-hardcode `F5B` and production-model guard `B6`, were rejected on throwaway branch `autoverify/seeded-fault-proof` (deleted). See `AutoVerify/SEEDED_FAULT_REPORT.md`.

## Experiment Entries
*(Appended chronologically during autonomous runs; never delete reverted entries.)*
