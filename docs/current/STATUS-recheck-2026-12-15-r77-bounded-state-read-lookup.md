# R77 · bounded state-read definition lookup · 2026-12-15

## Revision and toolchain

Last recorded Core HEAD ref: `c5b4faca7bf61bd81673c177213b1a4691cd0695`. At this recheck `git rev-parse --verify HEAD` and `git status --short` exited `1` without output; exact revision and complete dirty inventory are `EvidenceUnavailable`. `global.json` pins .NET SDK `11.0.101` with roll-forward disabled. `CircuitWeave.Studio.WinUI` was excluded.

## Change

The typed state transition projector no longer uses unchecked `Single()` while mapping a state-read SSA value to its CFG block for explicit event ordering. It now resolves matches explicitly and returns a bounded refusal when no defining block exists or more than one block defines the value. Earlier SSA validation already rejects duplicate definitions; this makes the final lookup exception-safe as well. This is diagnostic hardening only: no admission, schema, effect semantics, memory, timing, HWIR or RTL capability is added.

## Verification

- `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q` — exit `0`; 1,020 existing warnings, 0 errors.
- `dotnet run --no-build --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release` — exit `0`; production ordered read/compute/write, selectors, duplicate selector, helper/throw and memory refusal checks passed.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q` — exit `0`; 0 warnings, 0 errors.
- `dotnet run --no-build --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release` — exit `0`; full diagnostic typed-state, CFG, helper/fault prototype and compatibility suite passed.

## Source pin

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs` | 33558 | `8ecb1964178e16da6ae24a65d7fb663f803539351c4330f33b8012438178f019` |

Disposition remains `DiagnosticOnly/NotAdmitted`; RTL `NotRun`, Source→RTL `Unmapped`, qualification `NotEstablished`.

