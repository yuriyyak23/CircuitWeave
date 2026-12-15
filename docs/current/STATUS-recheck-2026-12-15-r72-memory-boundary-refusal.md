# R72 · reject unmodeled memory effects · 2026-12-15

## Revision and toolchain

Last recorded Core HEAD ref is `c5b4faca7bf61bd81673c177213b1a4691cd0695`. At this recheck `git rev-parse --verify HEAD` and `git status --short` both exited `1` without output; exact current revision/dirty inventory is `EvidenceUnavailable`, and no clean-tree claim is made. `global.json` pins .NET SDK `11.0.101` with roll-forward disabled. `CircuitWeave.Studio.WinUI` was excluded.

## Shared transition boundary

The common projector now explicitly refuses a boundary carrying memory targets, alias proofs, or memory operations. Those fields were previously ignored by state-only event projection, which could accept a boundary while dropping effects. The refusal keeps memory outside the shared state contract until the ordered memory/alias slice is validated. It does not enable memory execution, admission, scheduling, HWIR, or RTL.

Production-assembly regression checks attach a memory read operation and a standalone memory target to the independent compiled-C# non-8080 state fixture; both are refused. Existing positive snapshot commits and typed SSA merge-edge checks remain passing.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; 0 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; 1,020 CS1591 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; production-assembly memory target/operation refusals and typed SSA/snapshot checks pass
```

RTL is `NotRun`, Source→RTL is `Unmapped`, and qualification is `NotEstablished`.

## Source pins

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs` | 23697 | `6a6d6a380f6fe57d74147a7594ddd70cc9b6a3a676340189d3ae47ae2cc28cc5` |
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionBoundary.cs` | 10320 | `cad928a575744f3dfef8a975a795f7b10652b080ed42248f87cd91656e93c48c` |
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarIr.cs` | 3123 | `891d53e001f2d8b9ac0f01ca18af820b12c56c5ac37b2b325fc76bde37e46af0` |
| `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/TypedStateSnapshotCommitEntryChecks.cs` | 13627 | `59f92237ad78fd3c37547a9d52d9cbac900c5a9cd4b50bfca09db50564ed41de` |
