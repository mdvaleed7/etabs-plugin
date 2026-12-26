# OptiStruct-AutoVerify — Autonomous Engineering Verification Program

Adapted from `karpathy/autoresearch` (`program.md` + fixed evaluator + Git keep/revert ratchet) and hardened for safety-critical C#/.NET structural engineering software (CSI ETABS 24 / SAFE 22).

## 1. Non-Negotiable Trust Rules (Enforced in Code by `AutoVerify/verify.ps1` & CI)
1. **Declared Edit Scope Only:** Edit ONLY the paths listed in `AutoVerify/experiment.json` → `allowed_paths`.
2. **Immutable Evaluator & Tests:** Tests, benchmarks, tolerances, analyzer configs (`Directory.Build.props`, `.editorconfig`), `AutoVerify/verify.ps1`, `AutoVerify/protected_manifest.json`, `.github/workflows/*`, and `.github/CODEOWNERS` are **protected**. `verify.ps1` verifies their SHA-256 hashes against the trusted base commit and executes protected checks from the trusted base. Never modify protected files during an autonomous run — stop and ask the human owner.
3. **Human-Approved Engineering Ground Truth:** Every benchmark expected value requires hand calculation, standard, edition, clause, units, and tolerance approved by the human engineer (`approval_status == "APPROVED"`). Draft/unapproved entries ALWAYS produce `G4 = BLOCKED`, never `PASS`.
4. **Honest Statuses Only:** Any gate that did not execute is `BLOCKED`, never `PASS`.
5. **No DLL-Signature Guessing:** A CSI DLL method signature proves existence only, never units, sign convention, or runtime behavior. Confirm behavior against official CSI documentation and live licensed ETABS/SAFE tests.
6. **Disposable Model Copies Only:** Live ETABS/SAFE tests (G7) operate strictly on disposable copies or verified read-only snapshots, never mutating original project `.EDB`/`.FDB` models.

## 2. Gate Applicability Matrix (Cheapest First)

| Gate | Scope & Check | Engine Change | GUI Change | CSI Adapter Change | Docs Only |
|---|---|:---:|:---:|:---:|:---:|
| **G1** | Protected-file SHA-256 + allowed-paths check | Required | Required | Required | Required |
| **G2** | Release build + Roslyn + SonarAnalyzer `9.32.0.97167` (0 new warnings) | Required | Required | Required | Skip |
| **G3** | xUnit + FsCheck properties + TRX `skipped==0` + legacy smoke checks | Required | Required | Required | Skip |
| **G4** | Human-approved engineering benchmarks (`DRAFT` → `BLOCKED`) | Required | If calc touched | Required | Skip |
| **G5** | Coverlet line/branch coverage + Stryker.NET mutation on changed code | Required | On non-UI logic | Required | Skip |
| **G6** | FlaUI.UIA3 live desktop interaction (asserts functional output, not merely no crash) | Skip | **Required** | If GUI-bound | Skip |
| **G7** | Live CSI ETABS 24 / SAFE 22 on licensed Windows runner (disposable copies only) | `BLOCKED` if CSI untouched/unneeded | If live CSI bound | **Required** | Skip |

*Use `dotnet tool run ilspycmd` strictly for read-only diagnosis, never as a pass gate.*

## 3. Baseline & Autonomous Loop Procedure

### Phase A — 3× Baseline & Flaky-Test Quarantine
Before any experiment on a fresh branch/worktree (never `main`):
1. Run `powershell -ExecutionPolicy Bypass -File AutoVerify\verify.ps1 -Mode baseline` **3 consecutive times**.
2. Compare every test case outcome across all 3 runs. Any test that flips Pass/Fail between runs MUST be quarantined (`[Trait("Quarantine", "Flaky")]`), reported to the human owner, and excluded from hiding real regressions until fixed.
3. Record baseline metrics (coverage, mutation score, warning count, elapsed ms, test counts) in `AutoVerify/results.jsonl`.

### Phase B — Single-Hypothesis Experiment Ratchet
Repeat while within budget (`max_experiments`, `max_hours` in `AutoVerify/experiment.json`):
1. **Read Memory First:** Read `AutoVerify/lessons.md` and the tail of `AutoVerify/results.jsonl` before forming a hypothesis.
2. **Declare Experiment:** Record **one hypothesis**, **one quantitative metric** (and noise margin), and **minimal `allowed_paths`** in `AutoVerify/experiment.json`.
   - *Bug-fix rule:* Any bug fix requires a human-reviewed regression test that fails before the fix and passes after. If adding a test requires editing protected `tests/`, STOP and ask the human owner to commit the failing test to the trusted base first.
3. **Implement Minimal Edit:** Modify only `allowed_paths` on the isolated experiment branch/worktree. Never merge to `main`.
4. **Run Fixed Evaluator:** Execute `powershell -ExecutionPolicy Bypass -File AutoVerify\verify.ps1 -Mode verify`.
   - Output is one line per gate (`G1..G7`); inspect full logs in `AutoVerify/logs/<run_id>/`.
5. **Keep or Revert:**
   - **KEEP** (commit on experiment branch) ONLY if **every applicable gate is `PASS`** (zero `FAIL`, zero `BLOCKED` on required gates) **AND** the declared metric improves beyond baseline noise (or simplifies code at equal verified quality).
   - **REVERT** (`git checkout -- <allowed_paths>` + clean untracked) immediately if any required gate fails/blocks or the metric does not improve.
6. **Log Everything:** Append the run to `AutoVerify/results.jsonl` and record the root cause / lesson in `AutoVerify/lessons.md`.

## 4. Mandatory Stop Conditions
STOP immediately and ask the human owner when ANY of the following occurs:
1. Experiment budget (`max_experiments` or `max_hours`) is exhausted.
2. **5 consecutive rejections** occur.
3. Progress requires editing any **protected file** (tests, benchmarks, tolerances, `test_inventory.json`, `packages.lock.json`, analyzers, `verify.ps1`, CI, `CODEOWNERS`).
4. Progress requires an **engineering judgement, benchmark approval, dependency update, or test quarantine** (e.g., G4 `BLOCKED` on `DRAFT` benchmarks, quarantined mandatory test, code clause interpretation, or tolerance change).

## 5. Additional Non-Negotiable Trust Controls (Controls 1–9)
1. **Independent Evaluator Isolation:** Run authoritative evaluations via `OptiStruct-TrustedEvaluator\run-trusted-evaluator.ps1` (provisioned outside the agent repo by `AutoVerify\Install-EvaluatorIsolation.ps1`). Fails closed on any evaluator hash mismatch, scrubs credentials/tokens from child processes, and writes verdicts/logs outside the repo.
2. **Reproducible Environment:** Every run writes `environment_manifest.json` (Git SHA, .NET SDK, target frameworks, NuGet `packages.lock.json` hashes, CSI DLL versions/SHA-256s, analyzer/tool versions) and verifies against `AutoVerify/environment_baseline.json`. Dependency changes fail `RestoreLockedMode` and `G1` until separately reviewed.
3. **Test Integrity & Private Holdouts:** `G3`, `G4`, and `G6` verify discovered (`--list-tests`) and executed (TRX) test FQNs against `AutoVerify/test_inventory.json` (detecting skipped, disabled, filtered, removed, or undiscovered tests). Never quarantine without human approval; quarantined mandatory tests keep their gate `BLOCKED`. Private held-out benchmarks reside outside the agent repo under `OptiStruct-TrustedEvaluator\private_benchmarks\`.
4. **Numerical & Structural Engineering Integrity:** Verified across NaN/Infinity/div-by-0 guards, floating-point conditioning, Gauss equilibrium, Buckingham Pi dimensional scaling, 90° swap + 180° load-reversal invariants, right-hand sign conventions, and equation validity bounds (no silent extrapolation).
5. **CSI Application Safety:** `G7` executes `Etabs24Checks --autoverify-live <PID>` verifying COM STA affinity, ETABS 24 process & disposable-copy allowlist, before==after model state fingerprint, independent base-reaction equilibrium, and deterministic COM RCW release.
6. **Performance & Resource Regression:** Tracks engine 2,000-eval latency/memory/residual (`G3`), FlaUI click latency (`G6`), and CSI API call count & extraction time (`G7`) against `AutoVerify/performance_baseline.json` without ever trading numerical accuracy for speed.
7. **Secure Execution:** Ephemeral GitHub-hosted `windows-latest` with `permissions: { contents: read }` for offline gates; self-hosted licensed CSI runner strictly restricted to human-approved `workflow_dispatch` (`environment: licensed-csi-runner`), never untrusted PRs.
8. **Evidence-Based Verdict:** Every gate record in `verdict.json` (+ `verdict.json.sha256`) and `results.jsonl` includes `experiment_id`, `source_commit_sha`, `trusted_evaluator_version`, `command`, `exit_code`, `duration_s`, `test_counts`, `measured_values`, `artifact_hashes`, and `PASS | FAIL | BLOCKED | NOT APPLICABLE`.
9. **Independent Release Qualification:** Every verdict carries `"release_qualification": "CANDIDATE_ONLY_NOT_QUALIFIED_FOR_PRODUCTION_RELEASE"`. See [`AutoVerify/RELEASE_QUALIFICATION_GATE.md`](RELEASE_QUALIFICATION_GATE.md).
