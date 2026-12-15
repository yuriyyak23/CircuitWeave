# R101 — Static relational predicate result-shape compatibility

**Date:** 2026-12-15  
**Scope:** diagnostic scalar BIR, multi-result and one-block CFG static shape rows for `<`, `<=`, `>` and `>=`  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

Added positive static rows for all four relational opcodes with same-type `int` and `uint` operands and `bool` result width 1. Each row is checked through scalar BIR, multi-result and CFG validators. The declared properties are also checked for two operands, one result, no effects/faults, combinational profile and implemented HWIR materialization.

Refusals cover mixed signed/unsigned operands, Boolean operands and non-Boolean result shapes. Mixed and Boolean operand refusals are checked through all three validators; non-Boolean result refusals are checked through scalar BIR and CFG. This static slice complements R95–R98 value execution without adding operation admission.

## Verification

- SDK: `11.0.101`; repository `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` — exit `0`; output: `operations=4; operandTypes=2; scalarRows=8; multiResultRows=8; cfgRows=8; boolResultWidth=1; mixed/BooleanOperands/nonBooleanResults=refused`.
- Logs/exits: `TempEnv/r101-relational-shapes-20261215/` (`build.log`, `build.exit`, `full-runner.log`, `full-runner.exit`); both exit files contain `0`.
- SHA-256: `build.log` `5caa3f46f92734ddcf924888ddb77371170eef3ddd775d1c0db13c018b99d995`; `full-runner.log` `7b40d98f5a299f214a50fa9275ab003a61bf0d7b7dccf1b5780364a9fe9ce0be`.

## Boundaries

Diagnostic compatibility evidence only. No operation admission, change to strict reader refusals, effects/fault policy, scheduling/timing, memory, canonical HWIR, RTL, publisher or UIv2 change. See [R101 receipt](STATUS-recheck-2026-12-15-r101-relational-shapes.md).
