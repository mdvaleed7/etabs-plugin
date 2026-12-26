# ETABS24 typed Tall Building Studio result qualification

ETABS 24.0.0 can list StepType and StepNumber in the database metadata but omit them from actual linear-static result rows. The Studio uses native typed `BaseReact`, `StoryDrifts`, and `JointDispl` for these inputs. It checks complete row shape, exact selected finished case, explicit typed single-state step 0, units, and duplicate result identities. A numeric measured zero is not substituted for missing data. Modal table handling is unchanged. Floor/shear concurrency, torsion, and unqualified checks remain NOT_CHECKED. Roof displacement requires complete inventoried roof points whose local axes coincide with the global axes.

Only the selected case's result output flag may change temporarily, and only when originally disabled. Existing other case and combo flags remain untouched. Readback verifies the change and restoration even if the result read fails. If restoration fails, extraction is aborted with a selection warning; no static results are presented as verified.

Offline qualification without launching or connecting to ETABS:
`dotnet run -c Release --project src/Etabs24Checks/Etabs24Checks.csproj -- --typed-offline`

Live release gate on the dedicated synthetic 3-story fixture only: run QA_X_FULL and QA_X_QUARTER, leave QA_X_NOT_RUN disabled. For this approved lab, ETABS Advanced solver + GUI Process must be temporary and restored to the verified prior settings after the test. In the actual Tools menu open the exact packaged DLL, select Full then Quarter then Not Run; assert matching x-drift and refusal without stale values. Full base shear magnitude 60 kN; full drift bottom to top .0040104/.00945311/.01167187; full roof UX .075406133 m. Quarter is exactly one-fourth. The v24 solver benchmark verified these limits independently, but the revised DLL needs its own native GUI pass. No other versions or engineering design are certified here.
