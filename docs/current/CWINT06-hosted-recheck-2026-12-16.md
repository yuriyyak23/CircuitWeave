# CW-INT-06 hosted semantic recheck

Core HEAD `f67478d44491bcbbc650ab4ba320587339a09750`, dirty working tree, SDK `11.0.101`.

The multi-result prototype links selected production source files. Its isolated test build now excludes the three new packed-state binding files whose dependencies belong to the production binding graph. The production frontend remains separately built and tested.

- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release -m:1` exited 0 with 0 warnings and 0 errors.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build` exited 0. The full hosted suite passed, including non-8080 compiled C# and independent formula comparisons, ordered state effects, CFG predicates and joins, helper/fault boundaries and alias checks.
- Run log 24,210 B, SHA-256 `4b60dc4298bf3a4b51081983c1b884a22111b423fe27c3873a0dd18603f0bfb4`. Local temporary log, not a custody artifact.
- Generated compatibility matrix 10,197 B, SHA-256 `ee7e5cc8ad75122587e95ee395452fec4ae9e3462fc06e54a9f140ab405b791d`. Single-profile partial, U0 Open.

The suite is diagnostic and synthetic where identified. RTL remains NotRun, SourceToRTL Unmapped, production admission NotAdmitted. The final replay rebuilt after the storage-location and const-field guard changes. Other working-tree documentation edits were present.

The separate BoundedRoslyn Release build exited 0 with 72 existing CS1591 warnings and 0 errors. Its runner exited 2 before assertions because the AddWordImmediate golden package is absent. The source, PE, vectors and oracle.json require trusted exact bytes. Owner is the evidence custodian. See [recovery backlog](REGRESSION_RECOVERY_2026-12-14.md).
## Current HEAD replay · 2026-12-16

Core reference `e19a92c582bb3f406f323e920b53cbeb375134b0`, SDK `11.0.101`; working tree was dirty before this replay and contains unrelated in-progress edits. `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release -m:1 --no-restore -p:RunAnalyzers=false` exited 0 (0 warnings/errors). `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build --no-restore` exited 0. The completed output includes independent compiled non-8080 C# and formula/array oracles, typed BIR/SSA, ordered state effects, versions and CFG joins/path predicates, helper/fault boundaries, and memory phi/alias cases. Classifications remain DiagnosticOnly/SyntheticOnly; the suite does not establish production admission, OpsADC, source capture, or RTL (all explicitly NotRun/NotEstablished where stated). The regenerated single-profile compatibility matrix is 10,197 bytes, SHA-256 `deb2b96b33e851d4ebc0d4085cac7537f5d96d9cd3aff213f3e1b932a98c632f`, scope `single_profile_partial`, U0 Open.

This replay does not restore the separate BoundedRoslyn AddWordImmediate golden package. Its original PE, vectors and oracle remain EvidenceUnavailable; the hosted suite above is independent of that package.
