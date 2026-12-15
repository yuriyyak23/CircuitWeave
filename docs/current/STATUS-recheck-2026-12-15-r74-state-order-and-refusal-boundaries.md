# R74 · typed state order and effect refusal boundaries · 2026-12-15

## Revision and toolchain

Last recorded Core HEAD ref is `c5b4faca7bf61bd81673c177213b1a4691cd0695`. At this recheck `git rev-parse --verify HEAD` and `git status --short` both exited `1` without output; exact current revision/dirty inventory is `EvidenceUnavailable`, and no clean-tree claim is made. `global.json` pins .NET SDK `11.0.101` with roll-forward disabled. `CircuitWeave.Studio.WinUI` was excluded.

## Typed state boundary

The common projector validates the exact function-level result-selector set against typed results at every CFG return, and now also requires result names to be nonempty and unique, matching the existing materializer contract. Production mutations for missing/wrong/duplicate selectors and blank/duplicate result names refuse.

The existing optional per-block effect order is exercised from the production assembly: the event stream preserves explicit state-read → compute → state-write order, duplicate compute orders refuse, and a consumed state read ordered after its compute refuses. The independent non-8080 `SnapshotCommitFixture.Pair(bool, ushort, byte)` still passes 10 compiled-C#/independent-formula snapshot commits. The same fixture now also confirms that unmodeled helper invocation and a possible throw are refused by the pure CFG builder. Memory targets/operations continue to refuse under R72.

These are diagnostic checks. They do not execute helper/fault effects, add temporal/clock semantics, admit memory, or authorize ADC lowering, HWIR, RTL, or publication. ADR-0020 remains the admission boundary; ADR-0030 remains Proposed/Pending.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; 1,020 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; production-assembly order, selector/name, helper/throw refusal, snapshot, and existing frontend checks pass
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q
# exit 0; 0 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; typed state/effect, helper/fault diagnostic, memory and synthetic compatibility checks pass
```

Admission is `NotAdmitted`, RTL is `NotRun`, Source→RTL is `Unmapped`, and qualification is `NotEstablished`.

## Source pins

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs` | 31885 | `c580d0989e0c4ede62eddc3271984a80e8117fdaeb5b81eca25dadeeb393bd97` |
| `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/TypedStateSnapshotCommitEntryChecks.cs` | 24838 | `c0f6aaecfc84b3e8e5cb9b083a1deac8a637f22097b07ec9f95692d73a9a4014` |
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionBoundary.cs` | 10800 | `2f2bed4eb083e002aae122c54cd2975492a356330cddc8f828407678afcfdd51` |
