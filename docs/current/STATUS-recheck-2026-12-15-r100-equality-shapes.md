# R100 — Static `Equal` / `NotEqual` result-shape compatibility

**Date:** 2026-12-15  
**Scope:** diagnostic scalar BIR, multi-result and one-block CFG static shape rows  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

Extended the static typed-operation compatibility harness for `Equal` and `NotEqual`. Each opcode is positively validated through scalar BIR, multi-result and CFG validators for `int`, `uint` and `bool` operand pairs, with a bool result of width 1. The declared operation properties are also checked for two operands, one result, no effects/faults, combinational profile and implemented HWIR materialization.

Refusals cover mixed signed/unsigned operands in all three validators and non-Boolean result shapes in scalar BIR and CFG. This static slice complements R99's source-derived execution/value oracle; it does not add a production admission route or claim generic type/overflow/timing behavior.

## Verification

- SDK: `11.0.101`; repository `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` — exit `0`; full runner passed. New output: `operations=2; operandTypes=3; scalarRows=6; multiResultRows=6; cfgRows=6; boolResultWidth=1; mixedOperands/nonBooleanResults=refused`.
- Logs/exits: `TempEnv/r100-equality-shapes-retry-20261215/` (`build.log`, `build.exit`, `full-runner.log`, `full-runner.exit`); both exit files contain `0`. The initial failed assertion run is retained under `TempEnv/r100-equality-shapes-20261215/`.
- SHA-256: final `build.log` `072a1f680786a1fd6dea8c99ed2cf2c06f01eb63d5772b146cbf14fc63063b8f`; final `full-runner.log` `506e0329f31f1c1e9352d343904bf58037fcb84c919423b60fdf7c6fffc4dd17`.

The first run revealed that the refusal fixture accidentally used a Boolean result for Boolean operands while expecting a non-Boolean-result refusal. The negative case now always supplies an explicit Int32 result shape; the rebuilt full runner passed.

## Boundaries and status

Diagnostic compatibility evidence only. No operation admission, change to strict reader refusals, effects/fault policy, scheduling/timing, memory, canonical HWIR, RTL, publisher or UIv2 change. `Equal` and `NotEqual` still lack a general operation family proof beyond these rows and R99's diagnostic value checks. Capture remains fixture-only: production universal capture `NotAdmitted`, Csc consumption `NotEstablished`. Qualification remains M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`; RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`. Core HEAD and dirty inventory remain `EvidenceUnavailable` (`git` probes exit `-1073741801`).
