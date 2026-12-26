# OptiStruct ETABS Helper — Agent Operating Rules

Follow [`AutoVerify/program.md`](AutoVerify/program.md) for all autonomous improvement runs and [`docs/architecture/ARCHITECTURE.md`](docs/architecture/ARCHITECTURE.md) for architectural conventions.

## Hard Rules (Enforced by `AutoVerify/verify.ps1` & CI)
1. **Scope:** Edit ONLY paths declared in `AutoVerify/experiment.json` (`allowed_paths`). Never commit or merge directly to `main`.
2. **Protected Files:** Never edit tests, benchmarks, tolerances, analyzers (`Directory.Build.props`, `.editorconfig`), `AutoVerify/verify.ps1`, `AutoVerify/protected_manifest.json`, `.github/*`, or agent rules during an experiment — **G1 rejects immediately**.
3. **Human-Approved Benchmarks:** Never self-approve engineering expected values. Any `DRAFT` benchmark returns `G4 = BLOCKED`, never `PASS`.
4. **Honest Statuses:** A gate or check that did not run is `BLOCKED`, never `PASS`. Never mix Indian (`IS`), US (`ACI/ASCE`), and Eurocode (`EN`) provisions.
5. **CSI Safety:** Never guess API behavior from DLL signatures alone; verify units, return codes, and sign conventions against docs and live tests on **disposable model copies only**. Never unlock, edit, save, or close user ETABS/SAFE models.
6. **Verify Before Reporting:** Run `powershell -ExecutionPolicy Bypass -File AutoVerify\verify.ps1 -Mode verify` and show actual command output for every `PASS`.
7. **Stop Conditions:** Stop and ask the user when budget ends (`10 experiments / 2 hours`), after 5 consecutive rejections, or when progress requires a protected-file edit or engineering decision.
