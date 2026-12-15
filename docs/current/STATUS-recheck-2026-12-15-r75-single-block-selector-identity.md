# R75 · accept exact single-block selector identity forms · 2026-12-15

## Revision and toolchain

Last recorded Core HEAD ref is `c5b4faca7bf61bd81673c177213b1a4691cd0695`. At this recheck `git rev-parse --verify HEAD` and `git status --short` both exited `1` without output; exact current revision/dirty inventory is `EvidenceUnavailable`, and no clean-tree claim is made. `global.json` pins .NET SDK `11.0.101` with roll-forward disabled. `CircuitWeave.Studio.WinUI` was excluded.

## Typed selector and snapshot boundary

The scalar CFG adapter emits a return selector with the actual single block ID, while the binder and snapshot committer previously required `BlockId=null` whenever the body had one block. The internal reader paths now accept either the exact return block ID or the omitted ID permitted for a single-block body; both are still matched to the one actual return site and typed selector value.

The production-assembly non-8080 `OneBlock(ushort)` fixture binds a typed state target, lowers the increment through common BIR, and commits the compiled-C# result at a wrap boundary. Both selector encodings (`BlockId="entry"` and `BlockId=null`) commit the same expected `0xffff→0` value/version and leave the input snapshot unchanged. Existing multi-return selectors, per-block event ordering, exact function selector closure, malformed selector/name refusals, helper/throw refusals, and R72 memory refusal checks remain passing.

This changes only diagnostic reader consistency. No wire schema, admission, timing, helper/fault execution, memory, HWIR, RTL, or publication capability is added.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; production order/selector/helper/throw/memory refusals and single-block snapshot commits pass
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; full diagnostic compatibility and helper/fault prototype suite passes
```

Admission remains `NotAdmitted`; RTL is `NotRun`, Source→RTL `Unmapped`, and qualification `NotEstablished`.

## Source pins

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs` | 31885 | `c580d0989e0c4ede62eddc3271984a80e8117fdaeb5b81eca25dadeeb393bd97` |
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateEquation.cs` | 30064 | `0153052a0c2bd6cb6ccc5389de49b2c9755d22cc097b170c60a9b604de53896e` |
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotCommitter.cs` | 7744 | `ed6080d6c36a94c7fbcb686ca4ef5459c734b19154aef4cbbbee9eb947320e93` |
| `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/TypedStateSnapshotCommitEntryChecks.cs` | 29067 | `77496bc268fdd7b8f49c7c4aeb8ea69552532f387e7f2ed8eb9a0123f4613033` |
