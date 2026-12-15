# R96 — Signed and unsigned `LessThan` through typed snapshot CFG

**Date:** 2026-12-15  
**Scope:** non-8080 diagnostic `LessThan` value semantics  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

Extended the shared source-derived snapshot-interpreter fixture with signed and unsigned strict-less-than CFGs. Each CFG returns a typed integer result through its conditional branches and includes the fixture's neutralized trailing state formal. The check binds a typed state target, compares snapshot evaluation against compiled C# and an independent formula, and verifies evaluation does not mutate snapshot bits or version. An atomic state commit remains exercised by the existing `LessThanOrEqual` row.

Coverage includes all 65,536 pairs in the signed 8-bit domain and 64 unsigned 32-bit boundary pairs, 65,600 total. Type-compatible `LessThan`→`GreaterThan` mutations remain evaluable and are detected on discriminating signed and unsigned pairs. R96 proves this opcode row only; it does not prove all relational operators or general Boolean-to-integer conversions.

## Verification

- SDK: `11.0.101`; repository `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` — exit `0`; full runner passed. New output reports `comparisons=65600`, exhaustive signed domain, unsigned boundary grid, and mutation detection.
- Logs/exits: `TempEnv/r96-less-than-20261215/` (`build.log`, `build.exit`, `full-runner.log`, `full-runner.exit`). Both exit files contain `0`.
- SHA-256: `build.log` `9a885eeaac98b7a66fb49faccf06ebe227095b3a2d36ad8d71792b2761f4c815`; `full-runner.log` `6a911c920390f475bb8ba4cfc10ee256ca2a29a062d87a57e9a5c39aeeb71394`.

## Boundaries and status

No production admission, change to strict reader refusals, timing/fault policy, memory, canonical HWIR, RTL, publisher, or UIv2 change. `LessThanOrEqual` remains separately evidenced by R95; `GreaterThan` and `GreaterThanOrEqual` still lack their own value rows. Capture evidence remains fixture-only: production universal capture `NotAdmitted`, Csc consumption `NotEstablished`. Qualification remains M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`; RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`. Core HEAD and dirty inventory remain `EvidenceUnavailable` (`git` probes exit `-1073741801`).
