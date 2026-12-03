# ADR-0020: Bounded state, memory, and timing admission

**Status:** accepted admission boundary; does not approve a behavioral CPU model or new HWIR schema. **Date:** 2026-12-02.

## Context

The C# HLS route now produces exact-root candidates for pure scalar 8080 helpers. The next source shapes include table reads, state updates, and control flow. Existing ADR-0002, ADR-0006, ADR-0008, and ADR-0012 remain proposals; their presence does not define CPU state, memory, or cycle semantics. The current validator and frontend already implement narrower profiles, so broadening C# admission without a precise contract would guess at execution behavior.

## Decision

Keep `hwir/v0.1` and the existing profile contracts unchanged. Admit only these semantics where their current typed contracts and validators match:

1. `hwp-scalar-v1` describes a stateless, pure, two-state scalar combinational module. It has no clock, reset, register, memory, or side-effecting operation; latency is zero and II is one.
2. Existing `hwp-clocked-*` profiles describe only their explicit bounded structural register cases: one rising-edge clock domain, the profile's exact synchronous reset or explicit initialization rules, explicit next-value and optional enable semantics, latency one and II one. Do not infer a register from a C# field, local, assignment, or method name. Cross-module clocked composition remains unqualified.
3. Memory and array reads/writes are not admitted by the bounded semantic profile. `HwMemoryNode` remains refused with `HWI0306` until address, read result, ports, ordering, collisions and initialization have an executable contract. A static C# array is not implicitly a ROM or RAM.
4. C# reads/writes, mutable state, loops, stalls, and cycle scheduling have no inferred hardware meaning. Continue precise frontend refusals. `HwStateMachine`, protocol and memory DTOs or structural preflight results are not execution or RTL-acceptance evidence.
5. Timing admission is limited to the exact combinational and one-cycle sequential profiles above. Latency/II from a request is declared intent, not proof that source behavior has that timing. Do not infer schedules, resource bindings, elastic behavior, or feasibility from successful lowering.

This is a fail-closed admission decision, not a new behavioral representation. It keeps existing candidate routes available and prevents them from being described as CPU-wide lowering.

## Invariants

- Preserve canonical `hwir/v0.1` bytes, readers, and digest domain.
- A module's hardware kind, ports, reset, timing, and register rules must match one existing validated profile exactly.
- Source effects must be explicitly representable and admitted; names and incidental C# syntax do not establish hardware intent.
- Missing, ambiguous, or conflicting state, memory, effect, or timing semantics refuse. They never promote `CandidateOnly`, `Unmapped`, `NotRun`, or `NotEstablished` evidence.
- A structural preflight, producer receipt, or successful RTL emission does not establish temporal equivalence or target qualification.

## Compatibility and failure behavior

No schema version, codec, digest, or existing profile changes in this ADR. Current refusals remain authoritative, including `HWI0301` for memory in the bounded module contract, `HWI0304` for inexact clock/reset/state/timing, `HWI0306` for unmodeled memory wiring, and frontend diagnostics for unsupported effects/control flow. Existing clocked profiles retain their exact reset/enable behavior; this ADR does not unify those profiles or reinterpret old artifacts.

## Required investigation before expansion

- **State/cycles:** define the architectural transition boundary, current/next state ownership, reset/initial-state precedence, enable/stall ordering, interrupt/exception handling, clock domain and observable transaction/retire boundary.
- **Memory/effects:** define address validity, read latency, enabled and disabled accesses, read-during-write, simultaneous access, aliasing, ordering, initialization/reset, write ownership, and target mapping. Separate pure ROM lookup from mutable memory only if both receive explicit contracts.
- **Scheduling:** separate hard constraints from objectives/preferences; define latency/II, stalls, determinism, feasibility diagnostics and the evidence required to compare a schedule with source behavior.

Any future expansion needs a separate ADR and versioned contract where necessary, plus an independent reference model, positive boundary vectors, adversarial refusal cases, mutation checks, compatibility/digest checks, and scoped RTL/temporal verification. Memory support specifically requires an explicit read-result/wiring model before implementation. Golden source files remain unchanged.

## Current evidence basis

- `src/CircuitWeave.HWIR/BoundedHwirSemanticValidator.cs`: exact combinational/clocked profiles; `HWI0306` memory refusal; no qualified cross-module clocked composition.
- `src/CircuitWeave.HWIR/SequentialIntentPreflight.cs`: structural, fail-closed review only; it does not execute Golden, emit RTL, or certify temporal traces.
- `src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs` and `BoundedRoslynHardwareFrontend.cs`: operation/effect admission and lowering boundaries.
- `docs/implementation/CW_HLS_language_and_architecture_matrix_2026-12-01.md`: observed admitted/refused source shapes and M2–M4 acceptance questions.
- `docs/roadmap/circuitweave/EXTERNAL_REVIEW_MODERNIZATION_2026-11-29.md`: proposed M2–M4 research work; not an approved implementation model.
- The exact-capture `Cpu.Step`/reset runtime study ([study](../implementation/CW_HLS_M2_transition_semantics_study_2026-12-03.md#exact-captured-cpu-stepreset-boundary--2026-12-03), receipt SHA-256 `9d2fe003d2b4f132514a3ecb2a6bdb9cf7fd35d32a1d23ae236ba818d1d891fb`) confirms that reset preserves the queued byte, bus interrupt-enabled flag, and supplied memory; queued bytes dispatch even when bus interrupts are disabled; HLT has no persistent halt state; EI invokes synchronous callbacks before PC advance and leaves partial effects if a callback throws; CALL may leave partial memory writes after an exception; and captured OUT/IN_D8 have different PC advances despite TODO port bodies. The receipt pins the scratch harness and project as well as seven captured source files and runtime environment. These are source behavior observations, not architectural intent. They reinforce the refusal boundary and do not resolve event/tick, interrupt, exception, reset-domain, memory, or cycle semantics.

## Consequences

Pure exact-root helper slices may proceed when they fit the existing profile and have independent tests. `Utils.GetParity(byte)` remains refused while it reads a static table; stateful `Increment`/`Decrement` and CPU execution remain outside the admitted producer profile. This ADR closes only the admission boundary; it does not complete M2–M4 or approve a CPU-wide semantic model.
