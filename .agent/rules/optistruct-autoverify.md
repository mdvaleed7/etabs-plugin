# Antigravity Adapter — OptiStruct-AutoVerify

Read and follow [`AGENTS.md`](../../AGENTS.md) and [`AutoVerify/program.md`](../../AutoVerify/program.md).
- Enforce Trust Rules 1–6 via `powershell -ExecutionPolicy Bypass -File AutoVerify\verify.ps1 -Mode verify`.
- Never edit protected files during autonomous loops; stop and ask the human owner on protected-file needs, unapproved benchmarks (`G4 = BLOCKED`), budget limits, or 5 consecutive rejections.
- Live ETABS 24 / SAFE 22 checks (G7) must use disposable model copies or verified read-only snapshots only.
