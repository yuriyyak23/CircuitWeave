# R64 · typed BIR return-to-snapshot commit · 2026-12-15

## Revision and toolchain

Core `.git/HEAD` resolves through `refs/heads/master` to raw commit `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git rev-parse HEAD` and `git status --short` both terminate with `-1073741801` in the current Git executable; dirty inventory is `EvidenceUnavailable`, so this receipt does not claim a clean tree. Core `global.json` pins SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`. Golden was not read or modified. `CircuitWeave.Studio.WinUI` was excluded from all operations.

## Diagnostic typed BIR/SSA slice

`BehavioralStateSnapshotCommitter.TryCommitReturn` connects the common typed state-transition boundary to the existing immutable snapshot committer. It accepts a typed BIR boundary, an immutable state snapshot, one selected return block, and typed result values indexed by result ordinal. Before committing, it runs the shared state event projector, requires a real return block and the full result set, validates each result's ordinal/type/bit width, checks all bound `ReadState` values and versions against the pre-transition snapshot, and resolves each selected result selector to the matching state target and next version. The writes then pass through the existing atomic `TryCommit`, preserving multi-target all-or-nothing behavior.

The independent non-8080 `CfgFixture.Pair(bool, ushort, byte)` example has two typed results merged through CFG block arguments and two state targets (`count@20`, `mix@40`). Sixty-four sampled compiled-C#/independent-formula results were committed atomically as `count@20→21`, `mix@40→41`. The input snapshot remained unchanged. Refusal checks cover non-return block, incomplete results, wrong result type, stale write-target version, and stale read-only state version. The adapter is internal and diagnostic-only; it establishes no clock, timing, scheduler, helper/fault, HWIR, RTL, or production admission semantics. Existing readers and `hwir/v0.1` were not changed.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
# exit 0; full diagnostic prototype passed; R64 row reports snapshotCommits=64
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; 1,020 existing warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore
# exit 0; public memory, clocked-transition, CFG and scheduling entrypoints passed
```

Additional HardwareBridge capture-observer regression checks, run from the Core root:

```powershell
dotnet run --project tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release --no-restore
# exit 0; 70 synthetic reducer/mapping checks; no ETW session
dotnet run --project tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release --no-build --no-restore -- --hosted-host-check
# exit 0; isolated host callback identity, lifecycle and cleanup checks
dotnet run --project tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release --no-build --no-restore -- --hosted-etw-file-read-check
# exit 1; Refused / KernelSessionAccessDenied; no Csc was run
```

The ETW refusal leaves fresh-run Csc input-read evidence `NotEstablished`; production admission remains `NotAdmitted`, M0-Q remains `Blocked`, and qualification remains `NotEstablished`. The unisolated direct-child observer was not invoked. No HB producer or evidence contract was modified.

## Source pins at verification

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotCommitter.cs` | 7747 | `300653cfe5417ddae7611902851a7011e48701cffb14e406f294b73ec7bcf94f` |
| `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralTypedPackedStateTargetChecks.cs` | 39350 | `f91bd892e3c238b8313f796e07655adcd5591eca0751e59d22cda05b1ddf2ca4` |
| `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` | 2823 | `367a01f65880fea77cb2d0605b5f2229f2d4ab5b7c417b2f21beb1089112ea47` |

