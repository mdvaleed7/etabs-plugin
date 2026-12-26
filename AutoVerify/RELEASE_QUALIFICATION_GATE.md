# Independent Release Qualification Gate (Control 9)

**Core Principle:** Implementation, evaluation, and release approval are strictly separated roles.

| Role | Actor | Authority & Hard Boundaries |
|---|---|---|
| **1. Implementation** | Coding agent (untrusted code producer) | Edits ONLY `allowed_paths` on an isolated experiment branch/worktree. Cannot edit protected files, cannot approve benchmarks or quarantines, cannot generate authoritative verdicts, cannot merge to `main`. |
| **2. Evaluation** | Independent Trusted Evaluator (`OptiStruct-TrustedEvaluator` outside repo + GitHub Actions trusted-base runner) | Executes G1–G7 from immutable trusted-base scripts with scrubbed environment variables, compares against approved public + private held-out benchmarks, and writes hash-chained evidence (`verdict.json` + artifact SHA-256s) outside the agent's writable workspace. Fails closed on any integrity gap. |
| **3. Release Approval** | Licensed structural engineer / repository owner (`@mdvaleed7` via `.github/CODEOWNERS` + `main` branch protection) | Independently reviews candidate diff, code clause basis, benchmark evidence, live CSI verification, and known limitations before promoting any candidate to `main` or building a production installer. |

## Mandatory Qualification Status
Every verdict emitted by `verify.ps1` / `run-trusted-evaluator.ps1` carries:
```json
"release_qualification": "CANDIDATE_ONLY_NOT_QUALIFIED_FOR_PRODUCTION_RELEASE"
```
A passing AutoVerify experiment (`overall_verdict = "PASS"`) proves only that a candidate cleared the currently configured automated gates (`G1`–`G7`). It is **never** automatic authorization for professional structural engineering design or production release.

## Pre-Release Human Sign-Off Checklist
Before merging any consolidated candidate branch into `main` or releasing a plugin installer:
- [ ] All protected-file changes (`tests/`, `benchmarks/`, `packages.lock.json`, `test_inventory.json`, `AutoVerify/`, `.github/`) were reviewed and approved by `@mdvaleed7`.
- [ ] Every engineering benchmark expected value (both public and private held-out suites) has independent hand-calculation sign-off (`approval_status == "APPROVED"`).
- [ ] Zero mandatory tests are quarantined (`quarantined_tests == []`).
- [ ] Reproducible environment manifest (`environment_manifest.json`) matches pinned .NET SDK, NuGet lock files, analyzer versions, and CSI DLL hashes.
- [ ] Performance & resource telemetry shows zero regressions in numerical accuracy, API call count, latency, or memory.
- [ ] Live ETABS 24 / SAFE 22 verification passed on disposable benchmark copies with `before_after_fingerprint_equal == true` (or explicit scoped write readback verification).
- [ ] Native plugin loading, unloading, and reloading inside ETABS 24 has been confirmed manually by the responsible engineer.
