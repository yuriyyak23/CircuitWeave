# CW-INT-06 hosted semantic recheck

Core HEAD `820f5cba7324725b97ed233616324e2275d9dec0`, dirty working tree, SDK `11.0.101`.

The multi-result prototype links selected production source files. Its isolated test build now excludes the three new packed-state binding files whose dependencies belong to the production binding graph. The production frontend remains separately built and tested.

- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release -m:1` exited 0 with 0 warnings and 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build` exited 0. The full hosted suite passed, including non-8080 compiled C# and independent formula comparisons, ordered state effects, CFG predicates and joins, helper/fault boundaries and alias checks.
- Run log 24,210 B, SHA-256 `7d7fa16ea2c2afadf127796adabea1aa3f41a29b9d5b71ba6351f73348e99107`. Local temporary log, not a custody artifact.
- Generated compatibility matrix 10,197 B, SHA-256 `a3b79179451b0b15556499177a18396d723550c614f51b53a475b6cd2e1fddcc`. Single-profile partial, U0 Open.

The suite is diagnostic and synthetic where identified. RTL remains NotRun, SourceToRTL Unmapped, production admission NotAdmitted. This run began with concurrent working-tree changes and requires replay after those changes settle.

The separate BoundedRoslyn Release build exited 0 with 72 existing CS1591 warnings and 0 errors. Its runner exited 2 before assertions because the AddWordImmediate golden package is absent. The source, PE, vectors and oracle.json require trusted exact bytes. Owner is the evidence custodian. See [recovery backlog](REGRESSION_RECOVERY_2026-12-14.md).