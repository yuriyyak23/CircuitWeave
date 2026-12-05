# M3 schedule and timing semantics study

**Status:** `ResearchOnly`. No schedule wire format, scheduler, latency admission, or cycle-equivalence claim is added here. Existing canonical HWIR v0.1 and validated timing profiles remain unchanged.

## Current Core behavior

`HwTimingContract` carries latency, initiation interval and an optional clock-domain label. The bounded semantic validator admits only the existing exact profiles: scalar combinational with latency 0 and II 1, or a restricted clocked structure with latency 1 and II 1, rising-edge clock and synchronous active-high reset. Clocked cross-module temporal composition is refused (`HWI0300`); inexact state/clock/reset/timing is refused (`HWI0304`). These checks establish profile shape, not a schedule derived from C# or an exact-cycle trace relation.

`HardwarePassPlanner` computes deterministic dependency waves for compiler transformations. Its waves are not hardware cycles, latency, or an initiation interval. `SequentialIntentPreflight` is structural only; it does not execute a transition model, infer a schedule, estimate physical timing, or prove cycle correspondence. A requested latency/II value remains declared intent until a separate execution contract validates it.

Evidence sources: [timing validator](../../src/CircuitWeave.HWIR/BoundedHwirSemanticValidator.cs), [pass planner](../../src/CircuitWeave.Orchestration/HardwarePassPlanning.cs), [sequential intent preflight](../../src/CircuitWeave.HWIR/SequentialIntentPreflight.cs), [ADR-0020](../adr/ADR-0020-bounded-state-memory-timing-admission.md), and the [M2 transition study](CW_HLS_M2_transition_semantics_study_2026-12-03.md).

## Decisions required before scheduling implementation

- Define the event boundary and cycle-visible inputs/outputs: method call, transaction acceptance, state update, instruction retirement, or another explicit event. Bind source and target observations to the same boundary.
- Separate hard constraints from objectives/preferences. Specify the legal latency/II domain, clock domains, reset/initial-state behavior, and whether state updates are single-cycle or multi-cycle.
- Define stalls, backpressure, replay, enable, exception and cancellation ordering, and the behavior of partial progress. M2 state semantics and M4 memory latency/ports/collision rules are prerequisites where a scheduled operation touches them.
- Define a deterministic scheduling algorithm and its complete input identity: source/HWIR digest, operation/effect graph, resource and target profile, constraints, options, scheduler version, and tool versions where applicable.
- Define infeasibility and unsupported-feature diagnostics. A feasible schedule estimate, a declared latency, or an RTL emission is not proof of source-cycle correspondence.
- Define the executable relation between source observations and scheduled traces, plus evidence scope for any accepted claim. Keep estimation, schedule feasibility, cycle equivalence, and physical timing as separate results.

## Bounded research fixture and decisive tests

Before a new ADR or implementation, select one bounded, exact-input pure or explicitly stateful subgraph whose semantics and dependencies are already admitted. Use an independent timed oracle and a small finite input domain.

1. Reconstruct the same schedule repeatedly from byte-identical inputs; schedule bytes/digest and stable diagnostics must match across process runs and permitted concurrency settings.
2. Compare cycle-visible input/output traces for every bounded case against the independent oracle, including latency boundary, II boundary, reset/enable and stall cases that are in declared scope.
3. Give the scheduler an infeasible hard-constraint set and require a deterministic refusal with no schedule publication.
4. Mutate one scheduled operation or cycle boundary and require the trace comparison to produce a counterexample; a matching schedule digest alone must not pass.
5. Mutate a scheduling input or tool/profile pin and prove cache/replay cannot reuse the old schedule or equivalence receipt.

The study must keep any unsupported state, memory, exception, or clock-domain behavior explicitly refused. If the oracle is not cycle-accurate, limit the result to transaction/retire correspondence and leave cycle qualification `NotEstablished`.

## Compatibility and next gate

Do not broaden timing validation or change canonical HWIR v0.1 under this research note. Any future schedule artifact requires a versioned identity and explicit distinction among declared intent, deterministic schedule, feasibility, source-trace equivalence, RTL equivalence, and target timing. Implementation also depends on the M0 exact capture and the relevant M2/M4 contracts; until their gates pass, retain the current `HWI0300`/`HWI0304` refusals and keep scheduling, cycle equivalence and target qualification `NotEstablished`.
