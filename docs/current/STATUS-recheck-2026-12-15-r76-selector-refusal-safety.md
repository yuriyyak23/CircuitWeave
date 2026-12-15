# R76 · fail closed on ambiguous state-write selectors · 2026-12-15

## Revision and toolchain

Last recorded Core HEAD ref is `c5b4faca7bf61bd81673c177213b1a4691cd0695`. At this recheck `git rev-parse --verify HEAD` and `git status --short` both exited `1` without output; exact current revision/dirty inventory is `EvidenceUnavailable`, and no clean-tree claim is made. `global.json` pins .NET SDK `11.0.101` with roll-forward disabled. `CircuitWeave.Studio.WinUI` was excluded.

## Selector refusal safety

Return-site state-write selector lookup now uses a bounded unique-match helper and returns a typed refusal when a return has no unique selector, instead of relying on an unchecked `Single()` during ordered or legacy event projection. The production fixture duplicates a single-block state-write selector and confirms refusal. R75's one-block positive remains covered for both explicit return block ID and omitted ID, including the compiled-C# `0xffff→0` snapshot commit. Legacy event ordering remains unchanged when no explicit `EffectOrder` is present.

This is diagnostic validation hardening only. No schema, admission, timing, memory, helper/fault execution, HWIR or RTL capability is added.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; production single-block selector, duplicate-selector, order, helper/throw and memory refusals pass
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; full diagnostic typed-state/helper/fault and compatibility suite passes
```

Admission remains `NotAdmitted`; RTL is `NotRun`, Source→RTL `Unmapped`, and qualification `NotEstablished`.

## Source pins

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs` | 32850 | `2b4f881a1aa7887eda63061c8be040d33bc5d1c2af6b934d5af20b2b40fc91b8` |
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateEquation.cs` | 30064 | `0153052a0c2bd6cb6ccc5389de49b2c9755d22cc097b170c60a9b604de53896e` |
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotCommitter.cs` | 7744 | `ed6080d6c36a94c7fbcb686ca4ef5459c734b19154aef4cbbbee9eb947320e93` |
| `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/TypedStateSnapshotCommitEntryChecks.cs` | 29769 | `0431689278e693cf5037c1bc2551e955f365a444969cdd4c22d2ce79304c7509` |
