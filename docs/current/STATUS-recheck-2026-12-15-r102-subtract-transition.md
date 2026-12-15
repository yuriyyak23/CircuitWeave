# R102 — Typed Subtract in a versioned ref-state transition

**Date:** 2026-12-15  
**Scope:** non-8080 source-pinned signed unchecked Subtract transition  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

Added a reusable same-type `Subtract` signature helper to Core's scalar operation rules. The bounded diagnostic effect model now binds `SubtractI32Unchecked` to the shared `BehavioralOpcode.Subtract` row, checks its wrapping/no-fault/combinational/materialization properties, and evaluates unchecked Int32 subtraction.

Added the source-pinned fixture `SubtractFixture.Step(ref int state, int delta, bool enable)`: `ReadState@v0 → Subtract → WriteState@v0→v1 → ReadState@v1` on the enabled path, with a hold path retaining version 0. The ordered effect model is explicit fixture data matched against compiled source; this is not a general Roslyn source-to-effect projector.

The compiled method, independent modular formula `unchecked((int)((uint)initial - (uint)delta))`, and model agree across a 9×9 signed boundary grid on both paths plus 4,096 deterministic random vectors (4,258 comparisons). Checks cover snapshot input preservation, exact operation trace, path selection, typed state version progression, a type-compatible Add substitution and swapped-operand mutations, plus refusals for malformed types, arity, stale/missing state/SSA bindings, unknown target, skipped version, reordered write and source-shape mutations.

## Verification

- SDK: `11.0.101`; repository `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` — exit `0`; full runner passed. It also reports relational shape rows `8/8/8` for scalar/multi-result/CFG and `Add/Subtract/Convert/Shift` rows `9/9/81/8`.
- Final source-pinned logs/exits: `TempEnv/r102-subtract-sourcepin-20261215/` (`build.log`, `build.exit`, `full-runner.log`, `full-runner.exit`); both exit files contain `0`.
- SHA-256: `build.log` `4a932c04c495e4fc69730cc1ad048f74e9bd492ccaaba2e335acd6678076dfa9`; `full-runner.log` `25efdb5b9855c485bf5589477351038ffc6e10ef31cb494fef5ddfce33ff7011`.
- Source semantic SHA-256: `46f8c60547a00408f8ad8ed048da72c0f9010f8eb26be3c409725d7958f391c7`.

The first two build attempts exposed nullable-flow issues in the source-shape refusal helper; both failed logs are retained under `TempEnv/r102-subtract-transition-20261215/` and `TempEnv/r102-subtract-transition-retry-20261215/`. The corrected build and full runner passed. A final rebuild/run after turning the printed semantic hash into an enforced source pin also passed. No earlier receipts or custody packages were modified.

## Boundaries and status

This adds a diagnostic compute/effect row, not production admission. The transition model remains experimental and explicit; it defines no clock/timing behavior, checked-overflow policy, divide/remainder faults, memory aliasing, schedule, canonical HWIR, RTL, publisher or UIv2 route. Production effect admission remains gated by ADR-0020; capture remains fixture-only (`NotAdmitted`, Csc consumption `NotEstablished`). Qualification remains M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`; RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`. Core HEAD and dirty inventory remain `EvidenceUnavailable` (`git` probes exit `-1073741801`).
