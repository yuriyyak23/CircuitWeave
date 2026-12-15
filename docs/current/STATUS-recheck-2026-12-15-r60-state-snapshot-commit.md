# R60 · typed two-target snapshot/commit transition · 2026-12-15

## Revision and toolchain

Core branch ref remains `c5b4faca7bf61bd81673c177213b1a4691cd0695`. Bundled Git `status` exits `-1073741801`, so complete dirty inventory is `EvidenceUnavailable`. SDK pin is `11.0.101` with roll-forward disabled.

Known R60 files: `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotCommitter.cs`, `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralTypedPackedStateTargetChecks.cs`, this receipt, `docs/current/STATUS.md`, `docs/current/STATUS-recheck-2026-12-15-r59-typed-packed-cfg-state.md`, and `docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md`. No production admission or serialized contract changed.

## Slice and independent fixture

Added `BehavioralStateSnapshotCommitter` as an internal diagnostic Core primitive. It checks all writes against one immutable pre-edge snapshot and publishes an immutable next snapshot only after validation; a missing write holds that state, including an empty write set. It refuses null/malformed collections, duplicate writes, stale versions, type/width mismatch and version overflow without returning partial state. It does not infer a clock or reset/enable behavior.

Added a separate non-8080 `SwapFixture.Swap(ushort, ushort)` source compilation so the prior R59 CFG input and semantic pin remain unchanged. The typed packed binder maps the initial snapshot reads `state.left@7` and `state.right@12` to opposite return values, then projects ordered commits `left@7→8` and `right@12→13`. The source-compiled C# implementation, independent snapshot formula and committer agreed for 65,536 deterministic input pairs. Mutations that cross-wire result ordinals while retaining values or provide null/stale/duplicate/type/width/overflow writes refuse. Reordering selector records without changing their ordinals is intentionally not a mutation: selector collections are interpreted by their explicit ordinal.

The fixture's semantic SHA-256 is `0cbfb99486e116417738f3fcf920dd554b0e8ced35b32e76877c809251e48651`. This pins a diagnostic boundary and proves no runtime clock or production commit engine. Sequential imperative state assignment, reset/enable/stall priority and fault-atomicity remain open S3 requirements; this fixture does not close them.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build -- --typed-packed-state-only
# exit 0; R58 typed binding, R59 CFG/return joins, and R60 two-target snapshot swap/atomic committer passed
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release -v:q
# exit 0; 1,020 warnings, 0 errors on the initial full build; incremental confirmation exit 0
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build
# exit 0; full diagnostic runner and compatibility/materializer regression passed
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build
# exit 0; public memory, clocked-transition, CFG and scheduling entrypoint checks passed
```

Disposition: `DiagnosticOnly/NotAdmitted`; canonical HWIR and RTL `NotRun`. Actual ADC remains a separate route. Memory/alias, scheduling and composition are not advanced.

## U8 custody recheck

The retained R52/HardwareBridge R19–R20 prequalification evidence index was re-run read-only after R60:

```powershell
python tools/qualification/VerifyEvidenceIndex.py --index-path artifacts/csharp-hls/qualification-preflight/20261214-post-r52-hb-r20-r1/evidence-index.json --core-root . --allowed-root 'C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge'
# exit 0; PASS_PREQUALIFICATION_INDEX_PINS_AND_STATUS; 41 artifacts, 0 pin mismatches
```

This verifies the historical package's current byte availability only. It does not include R60 artifacts or establish trust, exact Csc consumption, clean-host acceptance, or U8 qualification. M0-Q remains `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`.
