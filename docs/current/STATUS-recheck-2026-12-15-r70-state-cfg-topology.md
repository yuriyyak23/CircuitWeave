# R70 · state CFG reachability and loop boundary · 2026-12-15

## Revision and toolchain

Core HEAD ref/reflog resolves to `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git rev-parse HEAD` and `git status --short` fail with `-1073741801`; full dirty inventory is `EvidenceUnavailable`, and this receipt does not claim a clean tree. `global.json` pins .NET SDK `11.0.101` with roll-forward disabled. `CircuitWeave.Studio.WinUI` was excluded.

## Typed transition change

The common `BehavioralStateTransitionEventProjector` now validates the CFG topology after checking terminators: every block must be reachable from the entry, and the graph must be acyclic. It refuses unreachable blocks and backedges with explicit diagnostics; bounded loops remain a separate contract. This closes an ambiguity where the state projector could retain a syntactically valid but unreachable return selector or pass a cycle without defining recurrence semantics. R69's explicit typed true/false path predicates remain in place. No loop lowering, helper/fault execution, timing, production admission or HWIR profile was added.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; 0 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; acyclic positive CFG joins and full diagnostic regression suite pass
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; 1020 CS1591 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; production-assembly typed snapshot commit checks pass
```

Mutation checks reject an unreachable block and a reachable cyclic CFG. Existing acyclic branch/phi/join/state fixtures pass. Results remain `DiagnosticOnly/NotAdmitted`; RTL is `NotRun`, Source→RTL `Unmapped`, and qualification `NotEstablished`.

## Source pins at verification

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs` | 16992 | `f21c947d13fd544877dd574abdb5338134e6848f02de248c272edc13ec6c842b` |
| `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralStateTransitionEventProjectionChecks.cs` | 12627 | `f72841de4130ab3da3852575a0cdccf89bf72e8888e8b86f8640a459457dbc7` |
