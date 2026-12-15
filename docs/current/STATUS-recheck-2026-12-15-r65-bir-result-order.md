# R65 · typed BIR result ordering and return-commit refusal · 2026-12-15

## Revision and toolchain

Core `.git/HEAD` resolves through `refs/heads/master` to raw commit `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git rev-parse HEAD` and `git status --short` fail with `-1073741801`; dirty inventory is `EvidenceUnavailable` and this receipt does not claim a clean tree. `global.json` pins SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`. Golden was not inspected or modified; `CircuitWeave.Studio.WinUI` was excluded.

## Regression and fix

The common `BehavioralStateTransitionEventProjector` reported that result ordinals must be contiguous and ordered but only checked set continuity. The R64 selected-return adapter indexes typed descriptors by ordinal, so a reordered `Results` list could violate that contract and return an ordinary refusal only incidentally through type mismatch. The projector now requires list position `i` to carry ordinal `i` and a canonical scalar type. This makes its stated ordered-result invariant explicit and protects the BIR-to-snapshot adapter.

R64's two-result, two-target non-8080 CFG fixture now also mutates result descriptor order and duplicates a CFG block ID; both must refuse before commit. Existing R64 coverage still checks selected non-return blocks, incomplete results, wrong result types, stale read/write snapshots, and 64 positive commits checked against compiled C# plus an independent formula. The duplicate-block probe confirms the projector refuses before the adapter's selected-block lookup. The change is internal diagnostic validation only; no public contract, hardware admission, clock/timing semantics, canonical HWIR reader, or RTL path changed.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
# exit 0; full diagnostic runner passed; snapshotCommits=64 and malformed-result/block refusals passed
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; 1,020 existing warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore
# exit 0; public memory, clocked transition, CFG and scheduling entrypoints passed
```

## Source pins at verification

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotCommitter.cs` | 7747 | `300653cfe5417ddae7611902851a7011e48701cffb14e406f294b73ec7bcf94f` |
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs` | 13853 | `0c5ed77a5edcac4e1ecdca887dff87e129af6d26a02e74ac0d5d06130d73177f` |
| `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralTypedPackedStateTargetChecks.cs` | 40449 | `bf033768f3d6b330054dd2896337f8ab561bc716785747a7a3a87e64946de1b3` |

