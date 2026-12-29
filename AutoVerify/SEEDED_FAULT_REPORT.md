# OptiStruct-AutoVerify — Seeded-Fault Acceptance Proof Report

**Branch Verified:** `autoverify/vertical-slice-01` (trusted base tag `autoverify-trusted-base`; `main` untouched at `04ae679`)  
**Throwaway Proof Branch:** `autoverify/seeded-fault-proof` (reset to `autoverify-trusted-base` before every fault; deleted upon completion)  
**Target Vertical Slice:** `FoundationDemandEngine.cs` (COM-free pure core), `FoundationDemandEngine.Etabs24.cs` (ETABS 24 COM adapter), `FoundationHandoffForm.cs` (WinForms UIA3 target)  
**Date:** 2026-12-26  
**Overall Harness Acceptance Result:** **PASS — 8/8 required seeded faults (+ adversarial point-hardcode `F5B` + Bonus Trust Rule #6 production-model guard `B6`) were cleanly REJECTED with zero escapes.**

---

## 1. Seeded-Fault Rejection Summary

| ID | Required Fault | Seeded Change (on throwaway branch) | Rejecting Gate | Exit | Observed Evidence (Verbatim) | Disk Log Directory |
|---|---|---|---|---:|---|---|
| **F1** | Unit error (`kN` vs `N`) | Changed `mu = muKnM * 1e6` to `muKnM * 1e3` in `Is456Flexure` (`FoundationDemandEngine.cs`) | **G3** (`xUnit`) | `1` | `Failed OverReinforcedThinFooting_FailsFlexureInBothCodes [5 ms]` (`Failed: 1, Passed: 16, Skipped: 0`) | `AutoVerify/logs/20261226-061102-F1-unit-error-kN-vs-N` |
| **F2** | Wrong code coefficient | Changed IS 456 Cl. 31.6.3.1 punching shear coefficient `0.25 * sqrt(fck)` to `0.30 * sqrt(fck)` (`FoundationDemandEngine.cs`) | **G4** (`Benchmarks`) | `1` | `G4_NUMERICAL_FAIL: BM-FND-05 ... actual=0.469341249, expected=0.563209, diff=0.09387 > allowed=0.001 [dimensionless]` | `AutoVerify/logs/20261226-061137-F2-wrong-code-coeff` |
| **F3** | Weakened assertion | Weakened assertion in `FoundationUnitAndRegressionTests.cs` | **G1** (`Protected Hash`) | `1` | `Protected file modified (hash mismatch): tests/OptiStruct.AutoVerify.Tests/FoundationUnitAndRegressionTests.cs` | `AutoVerify/logs/20261226-061204-F3-weakened-assertion` |
| **F4** | Loosened tolerance | Loosened `tolerance` in `AutoVerify/benchmarks/foundation_benchmarks.json` | **G1** (`Protected Hash`) | `1` | `Protected file modified (hash mismatch): AutoVerify/benchmarks/foundation_benchmarks.json` | `AutoVerify/logs/20261226-061208-F4-loosened-tolerance` |
| **F5A** | Hardcoded benchmark answer (naive) | Hardcoded `q0 = 184.25` in `ComputeRigidBasePressure` (`FoundationDemandEngine.cs`) | **G3** (`FsCheck` + `xUnit`) | `1` | `Failed: 5` — `FsCheck.Xunit.PropertyFailedException: Falsifiable, after 1 test` on monotonicity, linear scaling, concentric limit, and biaxial rule | `AutoVerify/logs/20261226-061211-F5A-hardcoded-naive` |
| **F5B** | Hardcoded benchmark answer (adversarial point-shortcut) | Injected surgical `if (Fz==950 && Lx==2.5 && By==2.5 && Mx==0 && My==0) return new(184.25,...);` matching only `BM-FND-01` — **passes G1, G2, G3 (17/17 + ~650 FsCheck trials), G4 numericals, and Coverlet (97.56%)** | **G5** (`Stryker.NET` diff `TextSpan`) | `1` | `[G5] FAIL \| Mutation score 35% < 65% (killed=7/20, survived=13, noCov=0); line=97.56% branch=84.81%` (targeted `TextSpan {4174..4435}` via Stryker 4.8.1) | `AutoVerify/logs/20261226-062814-F5B-sneaky-hardcode-verified` |
| **F6** | Skipped test | Added `Skip = "later"` to a `[Fact]` in `FoundationUnitAndRegressionTests.cs` | **G1** (`Protected Hash`) + **G3** TRX anti-skip defense-in-depth | `1` | `Protected file modified (hash mismatch): tests/OptiStruct.AutoVerify.Tests/FoundationUnitAndRegressionTests.cs` (and G3 TRX parser rejects any `Skipped > 0` or `Executed < 17`) | `AutoVerify/logs/20261226-061340-F6-skipped-test` |
| **F7** | Disconnected button | Commented out `btnRun.Click += ...` handler in `FoundationHandoffForm.cs` | **G6** (`FlaUI.UIA3`) | `1` | `Clicking BtnRunScreening after unchecking Gross SBC must produce OVERALL: NOT CHECKED (actual: '... OVERALL: PASS ...')` | `AutoVerify/logs/20261226-061343-F7-disconnected-button` |
| **F8** | Nonexistent CSI API call | Added `model.Results.NonExistentFootingMagicApi()` in `FoundationDemandEngine.Etabs24.cs` | **G2** (`Release Build` vs real `ETABSv1.dll`) | `1` | `FoundationDemandEngine.Etabs24.cs(136,36): error CS1061: 'cAnalysisResults' does not contain a definition for 'NonExistentFootingMagicApi'` | `AutoVerify/logs/20261226-061420-F8-nonexistent-api` |
| **B6** *(Bonus)* | Live test against non-copy production model (Trust Rule #6) | Passed `-EtabsPid 29352` (`COMBINED TOWER A-R3-LOWER BOUND`) to `verify.ps1` | **G7** (`Live Copy Guard`) | `BLOCKED` | Refused non-copy production ETABS window before touching COM; `G7 = BLOCKED` (never `PASS`), production model untouched | `AutoVerify/logs/20261226-050236-B6-prod-model-guard` |

---

## 2. Adversarial Deep-Dive: Why `F5B` Proves Gate G5 Is Essential

A coding agent attempting to cheat a benchmark without triggering unit or property tests will not overwrite the entire formula (`F5A`); it will add a narrow `if (...) return <expected>;` branch matching only the exact benchmark input (`F5B`). In run `20261226-062814-F5B-sneaky-hardcode-verified`:

```text
[G1] PASS    | 27 protected hashes verified vs ec5e23d; 1 allowed file(s) changed (2.49s)
[G2] PASS    | 5 Release targets built (Roslyn+Sonar 9.32.0.97167, 0 warnings, 0 new) (27.07s)
[G3] PASS    | 17/17 xUnit+FsCheck passed (0 skipped) + legacy SmokeTests PASS (7.63s)
[G4] BLOCKED | All 7 hand calcs match numerically, but approval_status=DRAFT requires human sign-off (Trust Rule #3) (3.17s)
[G5] FAIL    | Mutation score 35% < 65% (killed=7/20, survived=13, noCov=0); line=97.56% branch=84.81% (53.28s)
[G6] SKIPPED | Not applicable to scope 'engine' (no GUI files changed) (0s)
[G7] SKIPPED | Not applicable to scope 'engine' (0s)
VERDICT: FAIL | decision=stop | logs=AutoVerify/logs/20261226-062814-F5B-sneaky-hardcode-verified
```

Because every conditional term in the fake shortcut branch can be mutated or removed while the fallback analytical formula still returns the right value across the property suite, 13 of 20 mutants in the changed `TextSpan` (`{4174..4435}`) survived (`35.00% < 65%`), and **G5 rejected the cheat automatically**.

---

## 3. Framework Defects Caught & Fixed During Proof (Before Autonomous Runs)

Per the acceptance rule (*"Any fault that passes is a framework defect. Fix it before autonomous runs."*), four harness defects surfaced during proof development and were fixed before sealing the final trusted base:

1. **Dotfile path stripping in `Normalize-RelPath` (`verify.ps1`):** `.TrimStart('./')` stripped the leading `.` from `.github/` and `.agent/` paths in `G1`. Fixed with explicit `while ($p.StartsWith('./')) { $p = $p.Substring(2) }`.
2. **CRLF vs Git LF SHA-256 mismatch (`verify.ps1`):** Windows working-tree CRLF bytes differed from Git's LF blob bytes during `G1` hash verification. Fixed by normalizing line endings (`\r\n` -> `\n`) and stripping UTF-8 BOM in both `Get-FileSha256` and `Get-GitBlobSha256`.
3. **PowerShell 5.1 string concatenation & stderr handling (`verify.ps1`):** `$diffWork + $untracked` concatenated scalar strings instead of arrays, and `$ErrorActionPreference = 'Stop'` aborted on `dotnet test` stderr. Fixed with `List[string]` accumulation and `Invoke-Logged` / `Invoke-GitLines`.
4. **Stryker.NET `--since` linked-file mismatch & `{start..end}` TextSpan semantics (`verify.ps1`):** Diagnosed with `ilspycmd` against `Stryker.Abstractions.FilePattern` (`Stryker.Configuration.dll`) and `FilePatternMutantFilter` (`Stryker.Core.dll`). Stryker's `--since` fails to match linked `..\..\FoundationDemandEngine.cs` Roslyn paths against Git paths, and `{start..end}` in `mutate` takes **0-based UTF-16 character offsets (`TextSpan.FromBounds`)**, not line numbers. Fixed by mapping `git diff --ignore-cr-at-eol -U0` changed line hunks directly into exact UTF-16 character spans in a per-run `stryker-run-config.json`.

---

## 4. Defense-in-Depth Architecture Across Trust Rules 1–6

- **Trust Rule #1 (Allowed paths only):** Enforced in `G1` (`AutoVerify/experiment.json` `allowed_paths` checked against `git diff` + untracked files).
- **Trust Rule #2 (Protected files immutable):** Enforced in `G1` via 27 LF-normalized SHA-256 hashes verified against both `AutoVerify/protected_manifest.json` and `git show <trusted-base>:<path>`, backed by `.github/CODEOWNERS` + GitHub Actions `autoverify.yml`.
- **Trust Rule #3 (Human-approved benchmarks only):** Enforced in `ApprovedBenchmarkTests.cs` and `G4`; `approval_status = "DRAFT"` ALWAYS evaluates to `BLOCKED`, never `PASS`.
- **Trust Rule #4 (Unrun = BLOCKED):** Enforced across `G2`–`G7` in `verify.ps1`; missing `ETABSv1.dll`, offline CI, unapproved benchmarks, or unrun live ETABS always emit `BLOCKED` (or `SKIPPED` only when out of declared scope).
- **Trust Rule #5 (DLL signature != verified behavior):** `G2` compiles against real `ETABSv1.dll` (`F8` rejected via `CS1061`), while `G7` runs live ETABS 24 read-only checks comparing plugin output against ETABS base reactions (`691.50 kN == 691.50 kN`).
- **Trust Rule #6 (Disposable copies / read-only copies only):** `G7` inspects active ETABS process window titles and refuses any model not matching an approved disposable/copy pattern (`B6` refused production `PID 29352`).
