# R97 — Signed and unsigned `GreaterThan` through typed snapshot CFG

**Date:** 2026-12-15  
**Scope:** non-8080 diagnostic `GreaterThan` value semantics  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

Extended the source-derived snapshot-interpreter fixture with signed and unsigned strict-greater-than CFGs. Each CFG returns a typed integer result through its conditional branches and includes the fixture's neutralized trailing state formal. The check binds a typed state target, compares snapshot evaluation with compiled C# and an independent formula, and verifies evaluation leaves snapshot bits and version unchanged. The type-compatible `GreaterThan`→`LessThan` mutation is detected for both signed and unsigned inputs.

Coverage includes all 65,536 pairs in the signed 8-bit domain and 64 unsigned 32-bit boundary pairs, 65,600 total. This proves one relation opcode row only; it does not establish a general comparison family, Boolean conversion, timing or fault semantics.

## Verification

- SDK: `11.0.101`; repository `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` — exit `0`; full runner passed. New output reports `comparisons=65600`, exhaustive signed domain, unsigned boundary grid and mutation detection.
- Logs/exits: `TempEnv/r97-greater-than-retry-20261215/` (`build.log`, `build.exit`, `full-runner.log`, `full-runner.exit`); both exit files contain `0`.
- SHA-256: `build.log` `cf2a1b43867eea338b71f48f6df12ddc5b07cafbf102dad08bf6aadf62f365fb`; `full-runner.log` `b62796abf9deb4a23097fbc9e47018d5377302290d284669cc9c4c1f14fa360f`.

The first runner attempt exposed an inverted assertion in the new mutation check: for input `1 > 0`, the mutated less-than operation must return zero. The assertion was corrected, then the rebuilt full runner passed. The failed attempt is retained separately under `TempEnv/r97-greater-than-20261215/` and is not the final passing evidence.

## Boundaries and status

No production admission, change to strict reader refusals, timing/fault policy, memory, canonical HWIR, RTL, publisher or UIv2 change. `LessThan`, `LessThanOrEqual` and `GreaterThan` now each have separate diagnostic value rows; `GreaterThanOrEqual` remains uncovered. Capture evidence remains fixture-only: production universal capture `NotAdmitted`, Csc consumption `NotEstablished`. Qualification remains M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`; RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`. Core HEAD and dirty inventory remain `EvidenceUnavailable` (`git` probes exit `-1073741801`).
