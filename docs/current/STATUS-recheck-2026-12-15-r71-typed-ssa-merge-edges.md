# R71 · typed SSA merge-edge validation · 2026-12-15

## Revision and toolchain

Core HEAD ref/reflog resolves to `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git rev-parse HEAD` and `git status --short` fail with `-1073741801`; full dirty inventory is `EvidenceUnavailable`, and this receipt does not claim a clean tree. `global.json` pins .NET SDK `11.0.101` with roll-forward disabled. `CircuitWeave.Studio.WinUI` was excluded.

## Typed SSA change

The common state-transition projector now validates block arguments against the CFG predecessor graph. Every merge input map must name exactly the target block's predecessors, each input must have the merge's canonical scalar type, and its definition must dominate the named incoming edge. The projector also checks instruction operand SSA availability/order, condition availability and complete ordered typed return tuples. Malformed null/empty SSA operands and incoming/return values refuse without throwing. Existing R69 typed path predicates and R70 reachable acyclic topology checks remain in force.

This remains internal `DiagnosticOnly/NotAdmitted`; it adds no general loop, helper/fault, memory, timing, production admission or HWIR capability.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; 0 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; full diagnostic compatibility, CFG/state, helper/fault prototype and synthetic HWIR/MLIR checks
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; 1020 CS1591 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; production-assembly typed snapshot commit checks and public frontend regressions
```

Production-assembly mutation checks refuse missing predecessor rows, wrong incoming scalar type, an incoming value unavailable on the named predecessor edge, and a null SSA operand. Existing compiled-C# multi-result CFG oracle and immutable snapshot commit checks pass. RTL remains `NotRun`, Source→RTL `Unmapped`, and qualification `NotEstablished`.

## Source pins at verification

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs` | 22968 | `c1201ab3e84b628a7c850d2070f8e03afc6cfd85e712bf349e225c0bf02dfc74` |
| `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/TypedStateSnapshotCommitEntryChecks.cs` | 12557 | `6bd6dfd9c8130d4297b99e535a31f764a147fee4c177c33ebedbc68be73aecf6` |
