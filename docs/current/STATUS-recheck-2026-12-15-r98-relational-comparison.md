# R98 — Signed and unsigned `GreaterThanOrEqual` through typed snapshot CFG

**Date:** 2026-12-15  
**Scope:** non-8080 diagnostic `GreaterThanOrEqual` value and commit semantics  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

Extended the source-derived snapshot-interpreter fixture with signed and unsigned `GreaterThanOrEqual` CFGs. Each CFG returns a typed integer result through its conditional branches and includes the fixture's neutralized trailing state formal. The check binds a typed state target, compares snapshot evaluation with compiled C# and an independent formula, and verifies evaluation leaves snapshot bits/version unchanged. A type-compatible `GreaterThanOrEqual`→`LessThan` mutation is detected for the discriminating equal-input pair. For both signed and unsigned variants, an equal-input result is then committed atomically to the typed target and advances its version.

Coverage includes all 65,536 pairs in the signed 8-bit domain and 64 unsigned 32-bit boundary pairs, 65,600 total. Together with R95–R97, each of `<`, `<=`, `>` and `>=` now has a distinct diagnostic value row. This is not a general relational catalog or production admission.

## Verification

- SDK: `11.0.101`; repository `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` — exit `0`; full runner passed. New output reports `comparisons=65600`, exhaustive signed domain, unsigned boundary grid, mutation detection and atomic commit.
- Logs/exits: `TempEnv/r98-greater-equal-20261215/` (`build.log`, `build.exit`, `full-runner.log`, `full-runner.exit`); both exit files contain `0`.
- SHA-256: `build.log` `1aeab5b69574d3d9a3cf181345fa3119511903115b034b773965274735b44cf2`; `full-runner.log` `6f16494d7277eba113c541d951d1557098fea44248c19fa6a347c24ea9f5e027`.

## Boundaries and status

No production admission, change to strict reader refusals, timing/fault policy, memory, canonical HWIR, RTL, publisher or UIv2 change. These four comparison opcodes now have separate diagnostic value rows; equality/inequality rows and the general typed operation catalog remain open. Capture remains fixture-only: production universal capture `NotAdmitted`, Csc consumption `NotEstablished`. Qualification remains M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`; RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`. Core HEAD and dirty inventory remain `EvidenceUnavailable` (`git` probes exit `-1073741801`).
