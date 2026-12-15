# R94 — Numeric conversion value compatibility through typed state BIR

**Date:** 2026-12-15  
**Scope:** non-8080 diagnostic scalar Convert value semantics  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

The existing operation matrix already validated all 81 numeric source/destination type pairs across scalar BIR, multi-result, and one-block CFG shape. It lacked runtime value comparisons through the shared snapshot interpreter. The matrix now builds four source-derived C# methods for signed widening (`SignExtend`), unsigned widening (`ZeroExtend`), narrowing (`Truncate`), and same-width signedness reinterpretation (`Reinterpret`). Each boundary includes the trailing typed state formal required by the existing binder; the fixture neutralizes it with `current & 0`, so the checked semantics remain the conversion value.

The interpreter result and atomic commit are compared against compiled C# and an independent bit formula for 131,584 inputs: all 256 `sbyte` values, all 256 `byte` values, and all 65,536 `ushort` values for both truncation and reinterpretation. Evaluation preserves the input snapshot bits/version; commit writes the expected result bits and advances version `7→8`. Mutating conversion kinds is refused for all four conversion classes. Existing static refusal rows still cover wrong/missing metadata, wrong arity, Boolean conversion, and checked/user-defined conversion policy. This does not admit Boolean-to-integer, checked conversions, or general fault/effect semantics.

## Verification

- SDK: `11.0.101`; `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` — exit `0`; full runner passed. Matrix output: `addRows=9`, `convertRows=81`, `conversionValueOracle=131584`, `shiftRows=8`, `compiledShiftOracle=616`.
- Logs/exits: `TempEnv/r94-convert-value-compat-20261215/` (`build.log`, `build.exit`, `full-runner.log`, `full-runner.exit`; both exit files contain `0`).
- SHA-256: `build.log` `c1f2ecf3910dee43f7fd60e30b780ec4a1ce18423c886d109f0121a9c6bf5b85`; `full-runner.log` `37d4091929bc6947623586b2a263084d6a8be895e258a8cba4a44558e57d435c`.

The first runner attempts exposed two test-fixture assumptions: Roslyn omits an unused formal argument, and explicit cast methods can contain more than one Convert instruction. The fixture now binds its state argument through a value-neutral mask and applies the metadata mutation to every Convert instruction in the selected function. The final rebuilt full runner passed; no production implementation was changed to accommodate those fixture details.

## Boundaries and status

This adds value-level compatibility evidence to existing diagnostic Convert shape rows. It changes no operation descriptor, producer admission, schema, canonical HWIR, timing, memory, or fault policy. `GetParity` remains refused under ADR-0021; helper/fault execution remains gated by ADR-0030; production state/timing behavior remains bounded by ADR-0020. RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`; M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, readiness `NotEstablished`. Core HEAD and dirty inventory remain `EvidenceUnavailable` (`git` probes exit `-1073741801`).
