# CW-INT-06 hosted semantic recheck

Core HEAD `f67478d44491bcbbc650ab4ba320587339a09750`, dirty working tree, SDK `11.0.101`.

The multi-result prototype links selected production source files. Its isolated test build now excludes the three new packed-state binding files whose dependencies belong to the production binding graph. The production frontend remains separately built and tested.

- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release -m:1` exited 0 with 0 warnings and 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build` exited 0. The full hosted suite passed, including non-8080 compiled C# and independent formula comparisons, ordered state effects, CFG predicates and joins, helper/fault boundaries and alias checks.
- Run log 24,210 B, SHA-256 `4b60dc4298bf3a4b51081983c1b884a22111b423fe27c3873a0dd18603f0bfb4`. Local temporary log, not a custody artifact.
- Generated compatibility matrix 10,197 B, SHA-256 `ee7e5cc8ad75122587e95ee395452fec4ae9e3462fc06e54a9f140ab405b791d`. Single-profile partial, U0 Open.

The suite is diagnostic and synthetic where identified. RTL remains NotRun, SourceToRTL Unmapped, production admission NotAdmitted. The final replay rebuilt after the storage-location and const-field guard changes. Other working-tree documentation edits were present.

The separate BoundedRoslyn Release build exited 0 with 72 existing CS1591 warnings and 0 errors. Its runner exited 2 before assertions because the AddWordImmediate golden package is absent. The source, PE, vectors and oracle.json require trusted exact bytes. Owner is the evidence custodian. See [recovery backlog](REGRESSION_RECOVERY_2026-12-14.md).