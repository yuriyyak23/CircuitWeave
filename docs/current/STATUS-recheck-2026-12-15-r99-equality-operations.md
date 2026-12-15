# R99 — Signed and unsigned `Equal` / `NotEqual` through typed snapshot CFG

**Date:** 2026-12-15  
**Scope:** non-8080 diagnostic equality and inequality value/commit semantics  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

Extended the source-derived snapshot-interpreter fixture with distinct signed and unsigned `Equal` and `NotEqual` CFGs. Each CFG selects numeric `1`/`0` on the comparison branch and neutralizes its trailing state formal, so the tested comparison opcode remains the CFG predicate while the selected result is bound to a typed state target. Evaluation is compared with compiled C# and an independent equality-of-bit-patterns formula, and snapshot bits/version must remain unchanged.

For `Equal`, a type-compatible `Equal`→`NotEqual` mutation is detected on `(0,0)`; for `NotEqual`, `NotEqual`→`Equal` is detected on `(0,1)`. A true result from each row is then atomically committed and advances the typed target version. Each opcode covers all 65,536 signed 8-bit pairs and a 64-pair unsigned 32-bit boundary grid (65,600 cases per opcode).

## Verification

- SDK: `11.0.101`; repository `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` — exit `0`; full runner passed. Both new rows report `comparisons=65600`, exhaustive signed domain, unsigned boundary grid, mutation detection and atomic commit.
- Logs/exits: `TempEnv/r99-equality-20261215/` (`build.log`, `build.exit`, `full-runner.log`, `full-runner.exit`); both exit files contain `0`.
- SHA-256: `build.log` `07f887ccb7018b035ced767b2a20e9db61c2275a91b21e333ffedfb3d3ec8b8c`; `full-runner.log` `f2a95b3dd4c9cb4f4750273894fc95ea5c9eaa77dd7a0094054484defb723fdf`.

## Boundaries and status

Together with R95–R98, signed and unsigned diagnostic rows now cover `<`, `<=`, `>`, `>=`, `==` and `!=` through source-derived CFGs. This does not establish a general typed-operation catalog or production admission. No change to strict reader refusals, timing/fault policy, memory, canonical HWIR, RTL, publisher or UIv2. Capture remains fixture-only: production universal capture `NotAdmitted`, Csc consumption `NotEstablished`. Qualification remains M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`; RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`. Core HEAD and dirty inventory remain `EvidenceUnavailable` (`git` probes exit `-1073741801`).
