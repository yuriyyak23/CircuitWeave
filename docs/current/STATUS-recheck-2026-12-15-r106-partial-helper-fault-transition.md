# R106 · partial state write before helper fault · 2026-12-15

**Scope:** non-8080 `ref ushort` transition with a versioned state write before an exact pinned `MayThrow` helper, followed by another write/read on success. **Disposition:** `DiagnosticOnly/NotAdmitted`.

## Change and regression

The shared experimental state evaluator previously appended the helper trace only after the helper compute succeeded. A fault after an earlier state write therefore carried the right state/version snapshot but omitted the helper invocation boundary from its fault trace. The evaluator now records the pinned helper identity/fault class before executing the helper compute, on both success and fault paths. R105’s no-prior-write helper-fault fixture remains a focused regression.

R106 pins `PartialFaultFixture.Step(ref ushort state, bool enable)` to source SHA-256 `a813cb6f6b0e7487dcf99bbc05a32b26f43890af20719422daa971c2c31d5486`. Compiled C#, the ordered typed effect model and independent modulo-u16 oracle agree over 131,072 values/enable combinations. For `enable=true, state=65535`, unchecked increment writes zero at state version 1 before the helper throws. The fault snapshot keeps that prior write and version 1, the caller input dictionary remains unchanged, and the later version-2 write/read do not occur. Normal enabled values commit versions `0→1→2`; the hold path preserves version 0. Mutations/refusals cover non-contiguous order, direct fault-opcode bypass, wrong helper fault class and stale source hash.

This remains a fixture-bound helper rule, not generalized exceptional CFG projection, production admission, timing, memory, canonical HWIR, RTL or loader support.

## Verification

SDK `11.0.101`; `global.json` pins that SDK with `rollForward=disable`.

- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet exec tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/bin/Release/net11.0/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll --partial-helper-fault-only` — exit `0`, 131,072 comparisons, one partial-effect fault.
- `dotnet exec tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/bin/Release/net11.0/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll --faulting-helper-only` — exit `0`; prior R105 helper fault/no-write regression.
- `dotnet exec tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/bin/Release/net11.0/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll` — full runner exit `0`.
- Logs/exits and Git/SDK probes: `TempEnv/r106-partial-helper-fault-transition-20261215/`.

Code pins: `BehavioralEffectTransitionPrototype.cs`, 83,605 bytes, SHA-256 `141f1bf66207d13a412dc7af7f63e79af5c91c447dc8e22f233e8b4959d3d3c8`; new `BehavioralEffectPartialHelperFaultTransitionChecks.cs`, 13,010 bytes, SHA-256 `281978600aca25d8108891e9ca635d794c08d94330fa66b9f23ef849db2de44a`; R105 regression check, 12,731 bytes, SHA-256 `c945534c43df1140957233fe36c43fa63fbf0ad07eea9d149421a661aa7a94b2`; `Program.cs`, 240,510 bytes, SHA-256 `f54c3a0eddb00899de86332ea9236456f8540fb277f4b2b0d733cfe732245fdc`.

Git HEAD and dirty inventory remain `EvidenceUnavailable`: both Git probes exited `-1073741801` with empty stdout/stderr. Production state admission remains `NotAdmitted`; actual ADC remains separate and `NotEstablished`.