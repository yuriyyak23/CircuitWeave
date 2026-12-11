# Phase 04 — Hardware scheduling, allocation and resource binding

Status: **Proposed**. Owner: Core orchestration, frontend dependence analysis, Contracts/IP. Dependencies: validated behavior and explicit temporal/memory contracts (01–03). M3/M10, CW-INT-07/13. This is hardware scheduling, not the existing deterministic compiler-pass planner or HybridCPU ISA instruction bundling.

## Decision S1: problem definition, solver, certificate

Do not implement an entire solver ecosystem in C#. Core owns construction and validation of a target-independent scheduling problem; use pinned CIRCT scheduling infrastructure when the problem class matches. Keep a small deterministic reference ASAP scheduler for acyclic unconstrained tests and an independent feasibility checker. No custom general optimizer until the upstream feasibility spike is reviewed.

Inputs: immutable operations with result latency and combinational delay, operand/effect edges, control predicates, loop dependence distances, resource alternatives with capacity/occupancy/issue interval, memory port conflicts, clock domain and period, external timing constraints, objectives and identity digests. Resource allocation selects number/type of units; scheduling assigns operations to time; binding assigns units/ports and storage. They are distinct responsibilities even when solved iteratively or jointly. A schedule alone cannot establish feasible routing, clock closure or functional equivalence.

For edge u→v with dependence distance d, operation latency L(u) and loop initiation interval II, require:

    start(v) - start(u) >= L(u) - d * II

For acyclic schedules d=0. Represent ordering-only/effect edges with explicit required separation rather than assuming all equal value-result latency. Distinguish physical occupancy from result latency: a latency-3 pipelined multiplier may accept a new operation every cycle, whereas a nonpipelined unit may remain occupied for all three. Require resource demand at every cycle <= allocated capacity, including modulo-overlapped iterations, guarded mutual exclusion only when proved, ports and masks. Check resource-type/instance binding, not only aggregate counts; asymmetric ports and shared mux delays matter. For zero-cycle chains check path delay against clock budget using pinned conservative models; actual STA remains separate.

For recurrence cycles with positive total distance, a necessary lower bound is ceil(sum(edge separations)/sum(distances)). For simple interchangeable fully pipelined resources the resource-count lower bound is ceil(operations per iteration / capacity); nonpipelined or multi-cycle reservations require occupancy accounting. Neither is a sufficient proof of feasible II. Unknown latency, resource models or loop bounds cannot become zero.

## Static algorithm and implementation sequence

1. Normalize control/effect/dependence graph. Compute SCCs/loop-carried dependencies; reject unexpected cycles, distinguish true loop recurrences from combinational cycles.
2. For acyclic pure work, ASAP/ALAP and critical path; for constrained operations use stable priority list scheduling (criticality, mobility, ordinal ID) as a feasible baseline where applicable. Add hard barriers/anchors from external intent, not Pause calls in Golden.
3. Evaluate CIRCT Problem (acyclic), SharedOperatorsProblem (bounded resource), CyclicProblem and ModuloProblem (cyclic/resource constrained) and chaining support. Compare a bounded ToolBridge CLI path with a small native adapter to CIRCT scheduling APIs. In the CLI experiment, use SSP as an exchange format for problem instances and solutions. CIRCT describes SSP primarily for testing, benchmarking and prototyping and recommends its C++ scheduling APIs to HLS clients. Probe the exact pinned distribution, including the applicable firtool/circt-opt binaries, available passes, problem/solver coverage and options. Return the same independently verifiable certificate from each viable experiment. A release change or native adapter requires separate review. [CIRCT SSP rationale](https://circt.llvm.org/docs/Dialects/SSP/RationaleSSP/) · [CIRCT scheduling infrastructure](https://circt.llvm.org/docs/Scheduling/)
4. Loop scheduling: start at a lower bound for II; bounded search over supported II/resource choices; verify recurrence edges and modulo reservations; unroll only proven finite loops with bounded growth; implement iterative FSM for non-overlapped loops before modulo pipelines. A finite but input-dependent loop needs explicit iteration/termination and timing contract.
5. Assign units and physical storage by lifetime, guard exclusivity and overlap; introduce mux/control/registers with defined reset/valid semantics. Recompute delays and port demand after binding; bounded deterministic iteration, no infinite scheduling/mapping loop.
6. Emit schedule solution and independently verify it against the original problem. Include feasibility result, objective metrics, assumptions, solver/version/seed/budget and stable operation assignments. A timeout may leave a feasible but nonoptimal candidate; only accept after independent feasibility checking, label optimality Unknown. No feasible certificate means typed refusal, not a default schedule.

Hard constraints are never relaxed. Objective tie-breaking is deterministic under a documented policy (e.g. lexicographic latency, area estimate, stable ID); objective weights are normalized with units. Solver nondeterminism requires canonical tie-break or explicit reproducibility scope; do not invent reproducible SHA guarantees.

## Worked example

    uint Compute(uint a,uint b,uint c,uint d)
      => unchecked(a*b+c*d);

Assume inputs accepted at edge 0; u32 modulo arithmetic; multiplication latency 2, add latency 1; operations start at the listed boundary. Ignore routing delays for this illustration; all results are estimates, not synthesis outputs.

| Architecture | mul A start | mul B start | add start | result available after edge | multipliers |
|---|---:|---:|---:|---:|---:|
| Parallel | 0 | 0 | 2 | 3 | 2 |
| Shared pipelined (issue interval 1) | 0 | 1 | 3 | 4 | 1 |
| Shared nonpipelined (occupancy 2) | 0 | 2 | 4 | 5 | 1 |

The example has one transaction; its table does not assert pipeline II. With continuous requests, resource and storage interference across transactions must be checked. A request hard-constrained to availability within 3 cycles and one multiplier is infeasible under these assumptions; the compiler must reject, not change latency or arithmetic. Output transfer may be later under backpressure, as specified in Phase 02.

## Dynamic/elastic execution

Do not force Handshake into a static start-time certificate. Use explicit token/control dependence, finite buffers, arbitration, resource availability and progress assumptions; dynamically scheduled operators must still preserve data/effect order and scope. Calyx is a candidate for FSM/control + datapath with static/dynamic timing annotations; Handshake is a candidate for elastic dataflow. Start with single-clock static control; qualify one small dynamic slice only after channel contract and independent trace verification. No mandatory dialect adoption.

## Scheduled representation output

Proposed internal artifact fields: sourceBehaviorDigest, temporal/memory/intent digests, profile, operation IDs, dependency edges and separation/distance, assigned cycle or dynamic control region, unit binding/port/bank, storage lifetime, explicit FSM/pipeline validity/flush rules, timing guarantee, estimates with units, solver receipt and validation result. All references trace to behavioral origins; generated control has explicit synthetic lineage. Use separate schema/version if persisted; never rebrand it as hwir/v0.1.

## Gate S

Test chain/diamond, independent multipliers, resource conflict, infeasible deadline, recurrence and II, conditional mutually exclusive effects, alias and bank conflicts, insufficient period, multicycle IP, overlapping transactions, timeout/cancel, stale solver input and altered assignment. Independent checker must catch a broken precedence edge, illegal port binding, overwritten live value, resource overbooking and infeasible modulo schedule. Compare behavior after schedule using Phase 06, then structural simulation. No schedule certificate alone proves equivalence.
