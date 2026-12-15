# R103 — Typed Multiply in a versioned ref-state transition

**Date:** 2026-12-15  
**Scope:** non-8080 source-pinned signed unchecked Multiply transition  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

Added a reusable same-type `Multiply` signature helper to Core's scalar operation rules. The bounded diagnostic effect model now binds `MultiplyI32Unchecked` to the shared `BehavioralOpcode.Multiply` row, checks its wrapping/no-fault/combinational/materialization properties, and evaluates unchecked Int32 multiplication.

Added the source-pinned fixture `MultiplyFixture.Step(ref int state, int factor, bool enable)`: `ReadState@v0 → Multiply → WriteState@v0→v1 → ReadState@v1` on the enabled path, with a hold path retaining version 0. Compiled C#, the explicit effect model, and independent modular oracle agree over a 9×9 signed boundary grid on both paths plus 4,096 deterministic vectors (4,258 comparisons). Checks cover snapshot input preservation, exact operation trace, path selection, typed state version progression, a type-compatible Add substitution and operand mutation, plus refusals for malformed types, arity, stale/missing state/SSA bindings, unknown target, skipped version, reordered write and source-shape mutations.

The effect model remains an explicit diagnostic fixture mapping; it is not a general Roslyn source-to-effect projector. A fallback type switch intentionally returns false for arithmetic opcodes already handled by `BehavioralEffectComputeBinding.TryCreate`; the positive Multiply route is accepted through that shared binding, and the full runner exercises it.

## Verification

- SDK: `11.0.101`; `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` — exit `0`; full runner passed. The scalar matrix reports 9 Add, 9 Subtract, 9 Multiply, 81 Convert and 8 Shift rows; the Multiply state fixture reports 4,258 comparisons and passed mutation/refusal checks.
- Final build/runner logs and exit files: `TempEnv/r103-multiply-final-20261215/`; both exits are `0`.
- SHA-256: `build.log` `00b67b7ba9dde1b41847b0d4c30f1aa83ca4f0bc5b00a7acbf7162a676b5c328`; `full-runner.log` `d04110899231a702a7f9e2e5e17ad97e4593c0b90b49c8587a032282bfa7e5b4`.
- Source semantic SHA-256: `1b21b2609b706bb5c92771ef9dfa80ec7ae391c2d6ce4b5037e665d00584fe63`.
- An initial unpinned runner attempt stopped at the intended semantic-pin assertion; its log is retained at `TempEnv/r103-multiply-transition-20261215/unpinned-runner.log`. The final pinned build and full runner then passed.
- Git HEAD and dirty inventory remain `EvidenceUnavailable` (`git` probes exit `-1073741801`).

## Boundaries and status

This adds a diagnostic compute/effect row, not production admission. It defines no clock/timing behavior, checked-overflow policy, divide/remainder faults, memory aliasing, schedule, canonical HWIR, RTL, publisher or UIv2 route. Production effect admission remains gated by ADR-0020; universal capture remains fixture-only (`NotAdmitted`, Csc consumption `NotEstablished`). Qualification remains M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`; RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`.
