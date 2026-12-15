# R104 — Typed signed Divide with an explicit fault boundary

**Date:** 2026-12-15  
**Scope:** non-8080 source-pinned signed Int32 Divide in an ordered `ref int` transition  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

The shared scalar operation catalog now describes typed Divide shapes for `int`, `uint`, `long` and `ulong`, with the operation-family fault envelope `Overflow | DivideByZero`, no timing profile and no implemented HWIR materialization. Four static rows pass scalar BIR, multi-result and one-block CFG validators. Narrow integral promotion, mixed signedness, Boolean operands and wrong arity refuse. `TryGetBinaryOpcode(Divide)` intentionally remains unmapped, and a pure source Divide remains refused by `RoslynBehavioralScalarBuilder` with `BIR0005` until a fault-aware materializer is defined.

The experimental ordered effect binding/evaluator supports only signed `int32` (`DivideI32`). It distinguishes arithmetic domain faults from malformed-operation refusal and identifies a compute fault by its SSA result ID. The source-pinned `DivideFixture.Step(ref int state, int divisor, bool enable)` checks `ReadState@v0 → Divide → WriteState@v0→v1 → ReadState@v1` on success and a hold path. Divide-by-zero returns `System.DivideByZeroException`; `int.MinValue / -1` returns `System.OverflowException` even in the unchecked CLR profile. A fault completes no transition, emits no write, preserves version 0 and the caller's input snapshot, and returns a fault snapshot with `refusal=null`.

Compiled C# is compared with a separate `BigInteger` quotient/range oracle and the effect model across 4,236 edge/random cases, including 10 divide-by-zero faults and one signed overflow fault. Signed truncation toward zero, enabled/hold behavior, type-compatible Divide→Multiply/Add mutations and source/model refusal boundaries pass. This remains an explicit diagnostic fixture mapping, not a general Roslyn source-to-effect projector or shared exception-edge model.

## Verification

- SDK: `11.0.101`; `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — final sequential build exit `0`, 0 warnings, 0 errors.
- `dotnet exec tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/bin/Release/net11.0/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll --scalar-operation-compatibility-only` — exit `0`; four Divide rows passed scalar BIR, multi-result and CFG validators, with type/arity/promotion/materialization refusals.
- `dotnet exec tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/bin/Release/net11.0/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll --divide-fault-only` — exit `0`, 4,236 comparisons; exact `/0` and `int.MinValue/-1` faults, snapshot/no-write, source refusal and mutations passed.
- `dotnet exec tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/bin/Release/net11.0/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll` — final full runner exit `0`; exact final logs/exits are in `TempEnv/r104-divide-fault-final2-20261215/`.
- Semantic source pin for `DivideFixture.Step`: `0cbbb706a6fa6ff46a5b5ac15591a4dbf15c6508514b17d5a6f41ab7efd14cf2`.
- Earlier attempts included an incorrect overload, an initial unpinned semantic check, an apphost file-lock collision while another runner was active, and a duplicate-local test compile error. Those attempts were corrected; the current final2 build/focused/full-runner are sequential and passed.
- Git HEAD/dirty inventory remain `EvidenceUnavailable`; both `git.exe rev-parse HEAD` and `git.exe status --short` exit `-1073741801` with empty stdout/stderr. SDK `dotnet --version` is `11.0.101`; exact recheck is pinned in `TempEnv/r104-divide-fault-final2-20261215/git-recheck.txt`.

## Boundaries and status

This is diagnostic operation metadata and fixture behavior only. Divide is still unavailable from the general Roslyn source builder; no timing, HWIR materialization, canonical HWIR, RTL, publisher, or UIv2 route is claimed. Production effect admission remains gated by ADR-0020; actual ADC remains `NotEstablished/NotLowered`; RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`. HardwareBridge production capture remains `NotAdmitted`, Csc consumption `NotEstablished` under pending ADR-0028. Qualification remains M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`.
