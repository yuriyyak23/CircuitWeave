# R79 · typed shift state transition · 2026-12-15

## Scope

Added a bounded non-8080 `ushort` transition fixture: `ShiftState(ushort current, int count) => unchecked((ushort)(current << count))`. The existing Roslyn CFG builder feeds the typed state binder and shared ordered event projector. The projected stream retains the state read at version 17, the signed Int32 shift compute after the widening conversion, and the selected write at version 18 after truncation. No shared production semantics or admission were changed.

The test evaluates the source-derived BIR for this exact fixture and compares it with both compiled C# and an independent masked-shift formula over all 65,536 `ushort` states and 14 shift counts (`-65` through `65` at signed and width boundaries): 917,504 cases. A malformed shift-count SSA type and stale state-read version are refused. This remains diagnostic-only; the test does not qualify C# shift semantics generally, timing, scheduling, HWIR or RTL.

## Verification

SDK `11.0.101` (`global.json` pin):

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q
dotnet run --no-build --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -- --state-transition-events-only
dotnet run --no-build --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
```

All three commands exited `0`. The Release build had 0 warnings and 0 errors. The focused run reported `stateVersion=17→18`, `comparisons=917504`, `refusalCases=2`; the complete existing prototype runner exited `0`, including its memory, CFG, helper/fault, typed-state, and synthetic HWIR checks. No WinUI project was read or built.

## Source pin

| File | Bytes | SHA-256 |
|---|---:|---|
| `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralShiftStateTransitionChecks.cs` | 10043 | `3542f3c12612095bacc0ad031025f66af494ddd97e7fc3051a4e64df64b430ea` |

Disposition: `DiagnosticOnly/NotAdmitted`; RTL `NotRun`; Source→RTL `Unmapped`; qualification `NotEstablished`.
