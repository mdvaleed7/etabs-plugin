# Claude Code Adapter — OptiStruct-AutoVerify

Read and obey [`AGENTS.md`](AGENTS.md) and [`AutoVerify/program.md`](AutoVerify/program.md) before making any edit.
- Declare experiment scope in `AutoVerify/experiment.json` (`allowed_paths`) on a non-`main` branch/worktree.
- Run `powershell -ExecutionPolicy Bypass -File AutoVerify\verify.ps1 -Mode verify` after every change; keep only when all required gates PASS and the metric improves.
- Never modify protected files (enforced by G1 SHA-256 check and `.github/CODEOWNERS`); stop and ask the user instead.
