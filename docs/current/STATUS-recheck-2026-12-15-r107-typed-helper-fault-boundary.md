# R107 · typed helper fault boundary · 2026-12-15

**Scope:** diagnostic-only typed state effect evaluator and the pinned non-8080 R105/R106 helper fixtures. **Disposition:** `DiagnosticOnly/NotAdmitted`.

## Change

The ordered experimental evaluator previously represented a fault raised while evaluating `BehavioralHelperCall` as an arithmetic `Compute` fault. The terminal result now carries the exact helper symbol and SSA result ID on `BehavioralEffectFault`, emits a `HelperFault` trace event, then terminates that operation stream. Arithmetic faults retain their `Compute` identity. The earlier helper invocation event remains visible before either success or fault.

The R106 source-pinned `ref ushort` fixture verifies the partial state write at version `0→1` remains in the terminal snapshot, the input image remains unchanged, and the later version-2 write/read do not run. R105 verifies the same helper classification when no earlier state write occurred. Both helper traces and returned fault records require the exact pinned symbol; fault-class, direct-opcode bypass, order and stale-source refusals remain covered. This does not add a reusable exception CFG edge, catch/finally semantics, production admission, clock/timing, memory, canonical HWIR or RTL behavior.

## Verification

SDK `11.0.101`; root `global.json` pins that SDK with `rollForward=disable`.

- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet exec tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/bin/Release/net11.0/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll --partial-helper-fault-only` — exit `0`, 131,072 comparisons, one partial-effect fault.
- `dotnet exec tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/bin/Release/net11.0/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll --faulting-helper-only` — exit `0`, 131,072 comparisons, R105 compatibility regression.
- `dotnet exec tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/bin/Release/net11.0/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll` — exit `0`, complete prototype runner.
- Exact logs, exit files and SDK/Git probes: `TempEnv/r107-helper-fault-boundary-20261215/`.

Code pins:

- `BehavioralEffectTransitionPrototype.cs`: 84,498 bytes, SHA-256 `2297a935bf3b1ef35776c2284b49b6e6c5afb46d2d812ef62b1b50203c4a2867`.
- `BehavioralEffectPartialHelperFaultTransitionChecks.cs`: 13,035 bytes, SHA-256 `3a1705c613612c018f5eb923f5dc3fec726db13879a8ee8f5a62248160bcf3e0`.
- `BehavioralEffectFaultingHelperStateTransitionChecks.cs`: 12,756 bytes, SHA-256 `38e263fd998dca7213babae694900bdf744a9272d471903d787c44a61bbc29be`.

The hashes above are recorded in the append-only [R76 custody package](../../artifacts/csharp-hls/qualification-preflight/20261215-post-r75-recheck-r76/README.md) with the final logs and current route records. Git HEAD and dirty inventory remain `EvidenceUnavailable`: both Git probes exit `-1073741801` with empty stdout/stderr. WinUI and Golden were excluded.

## Parallel HardwareBridge recheck

On SDK `11.0.101`, `CoreHlsRequestV2.ContractTests.csproj` locked restore, Release build and complete runner passed (`0/0/0`, 0 warnings/errors). The runner reports evaluated capture graph refusals, response-byte/replay/cancellation/transition handling, snapshot-store lifecycle, and two pinned real Csc runs. Snapshot reuse remained stable across distinct fresh-run bindings with response bytes rechecked; request identity remained distinct. `CscInputConsumption=NotEstablished`; production capture `NotAdmitted`; M0-Q `Blocked`; M6-Q/M8-Q `NotRun`. Exact recheck logs are in the HardwareBridge `TempEnv/r107-hb-r43-recheck-20261215/`.
