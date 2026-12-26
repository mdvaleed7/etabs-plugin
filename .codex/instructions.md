# Codex Adapter — OptiStruct-AutoVerify

Follow [`AGENTS.md`](../AGENTS.md) and [`AutoVerify/program.md`](../AutoVerify/program.md).
- Read `AutoVerify/lessons.md` and `AutoVerify/results.jsonl` before each hypothesis.
- Edit only `allowed_paths` declared in `AutoVerify/experiment.json`; never merge to `main`.
- Validate via `powershell -ExecutionPolicy Bypass -File AutoVerify\verify.ps1 -Mode verify`; report one line per gate with real command output and disk log paths.
