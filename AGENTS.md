# OptiStruct ETABS Helper — Agent Operating Rules

Follow [`AutoVerify/program.md`](AutoVerify/program.md) for all autonomous improvement runs, [`AutoVerify/RELEASE_QUALIFICATION_GATE.md`](AutoVerify/RELEASE_QUALIFICATION_GATE.md) for release governance, and [`docs/architecture/ARCHITECTURE.md`](docs/architecture/ARCHITECTURE.md) for architectural conventions.

## Hard Rules (Enforced by Independent Trusted Evaluator & CI)
1. **Untrusted Producer / Scope:** Edit ONLY paths declared in `AutoVerify/experiment.json` (`allowed_paths`). Never commit or merge directly to `main`.
2. **Evaluator Isolation & Protected Files:** Never edit tests, benchmarks, tolerances, `test_inventory.json`, `packages.lock.json`, `environment_baseline.json`, `performance_baseline.json`, `Directory.Build.*`, `.editorconfig`, `AutoVerify/verify.ps1`, `.github/*`, or agent rules — **G1 rejects immediately**. Authoritative verdicts are generated ONLY by the out-of-workspace Trusted Evaluator (`OptiStruct-TrustedEvaluator\run-trusted-evaluator.ps1`).
3. **Human-Approved Benchmarks & Quarantine:** Never self-approve engineering expected values (public or private holdouts) or test quarantines. Any `DRAFT` benchmark or quarantined mandatory test returns **`BLOCKED`**, never `PASS`.
4. **Honest Statuses & Numerical Integrity:** Never fake or override verdicts; every gate emits `PASS`, `FAIL`, `BLOCKED`, or `NOT APPLICABLE` with command, exit code, test counts, measured values, and artifact SHA-256 hashes. Never mix IS, ACI/ASCE, and Eurocode provisions or extrapolate outside verified equation bounds.
5. **CSI Safety:** Verify model identity, STA thread affinity, before==after fingerprints, and independent readback on **disposable model copies only**. Never unlock, edit, save, or close user ETABS/SAFE models.
6. **Candidate Only:** A passing AutoVerify run is a **candidate improvement only**, never automatic authorization for professional engineering release.
7. **Stop Conditions:** Stop and ask the user when budget ends (`10 experiments / 2 hours`), after 5 consecutive rejections, or when progress requires a protected-file edit, dependency change, quarantine, or engineering decision.
