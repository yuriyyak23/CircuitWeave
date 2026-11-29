# Phase 02 — Hardware execution models and temporal semantics

Status: **Proposed**. Owner: Contracts + HWIR + Verification. M3/M5/M12; CW-INT-13. Requires Phase 00 and compatible value/effect interface with Phase 01. Existing [module contract](../../whitebook/12_Module_Contracts.md) and [Golden boundary](../../whitebook/17_Golden_ISA_Boundary.md) remain authoritative within their approved scope.

## Decision T1: separate execution semantics from architecture policy

Behavior describes legal observations; time and protocol describe when they occur; schedule chooses implementation. The six user-facing modes are useful intent profiles, not six unrelated semantics. Model orthogonal dimensions (interface, timing guarantee, overlap, control, state, clock/reset, effects) and admit explicitly compatible combinations. For example a pipeline can have fixed availability when unstalled or an elastic interface with variable completion; it must not promise incompatible timing under arbitrary backpressure.

| Intent mode | Required contract | Forbidden inference |
|---|---|---|
| Combinational | Total or explicitly scoped pure mapping, no internal state or clock, combinational delay separately | function latency implies physical timing |
| CycleExact | Explicit sample/commit edges, state and observations, stall/reset policy | one C# method call equals a tick without contract |
| FixedLatency | Input acceptance, output availability offset, effects/ordering, conditions for exactness | unconditional delivery under output stalls |
| AutoScheduled | Legal latency interval and cost constraints, compiler chooses schedule | silent violation of required timing |
| Pipelined | Initiation interval (II), latency, overlap and in-flight hazards, capacity | II=latency or one result per cycle by default |
| Elastic | ready/valid or explicit request-response, finite buffering, order and progress assumptions | fixed delivery or unconditional liveness |

Clock domain: stable ID, edge, period constraint where relevant, reset polarity/synchrony, assertion/release, initial-state policy, state owner. Initially admit one rising-edge clock with synchronous reset and explicitly defined priority. CDC, derived clocks, async reset and four-state behaviors require separate contracts and proofs; never treat a synchronizer as functional equivalence by itself.

## Decision T2: transition and time convention

For a single domain, let S[t] be state immediately before edge t and I[t] sampled inputs. Evaluate guards and enables on that snapshot; choose next state and ordered observation E[t]; commit atomically at edge t:

    (S[t+1], E[t]) = Step(S[t], I[t], accepted events)
    S[t+1] = reset ? ResetState : chosen_next_state

State after the edge is the next snapshot; this indexing is distinct from schedule start time below. For each state element specify priority, reset value or explicit uninitialized/refused policy, hold/enable and competing writes. Reset, flush, stall, replay and commit conflicts have a total priority or explicit arbitration. Never impose one CPU-wide priority on all hardware; e.g. stall may hold architectural writes but not prevent a response buffer from draining if contract says so. A combinational fixed point is not implied: reject zero-delay cycles initially. Explicit DSL next-state uses snapshot reads; sequential Golden effects must be lowered with matching intermediate values or a proved observation relation.

Define transaction acceptance by actual input fire, not request assertion. For schedule time s=0 relative to a fire at edge t, an operation of integer latency L has result available immediately after edge t+s+L (L=0 combinational within the following cycle under delay constraints). A registered output valid made available just after an edge can be accepted at the next edge if ready. Contract distinguishes availability latency, transfer latency, minimum/maximum latency under stated environment, II (minimum separation of accepted initiations at nominal conditions), throughput and drain. Combinational output has no such mandatory clock convention. Do not silently insert or remove interface registers.

Cycle-exact evidence compares observations per defined sampling edge; transaction-exact evidence compares ordered accepted requests, responses, committed effects and faults, allowing explicitly legal stuttering. A Golden instruction step may correspond to multiple cycles or retirement events. Use CPU context/lane/transaction IDs only where owned contracts define them. Preserve lane6 HardPinned and SMT boundaries; software VLIW bundle allocation is not hardware resource allocation.

## Decision T3: concurrency/channels and fault policy

No automatic CLR threads, lock or task→hardware processes. A concurrent design consists of finite explicit processes/modules with owned state, declared shared memory, message channels and arbiters. Define channel payload width, valid/ready stability, capacity, initial tokens, ordering, delivery policy, arbitration and permitted combinational paths. At each sampled edge fire = valid && ready; if stalled, valid and payload remain stable until fire or a defined reset/abort. Join/fork must preserve token identity; no loss, duplicate, spontaneous output or implicit overwrite. A FIFO at full/empty requires an explicit simultaneous read/write policy.

Use separate graph checks for combinational cycles and token/resource wait cycles. Break ready/valid cycles with approved buffers only if timing and capacity contracts allow; dynamic liveness is conditional on fairness, input and sink assumptions. Verify safety without fairness where possible. Arbitration defines deterministic tie-break or explicitly allowed nondeterminism and starvation policy. Runtime scheduling and static compile-time pass scheduling are distinct.

Faults: each admitted fault has a representable event/response and observable effects policy (including earlier committed writes where C# requires them); if impossible, establish a proven precondition or refuse. Reset/flush of in-flight transactions defines whether abandoned, drained or replayed and how IDs/effects survive. Speculation must not leak uncommitted effects.

## Acceptance T

Reference interpreter for snapshot/commit and trace relation, separate from RTL emission. Fixtures: two-register sequential vs snapshot swap; reset/enable priority; counter wrap; stall and held payload; simultaneous FIFO events; flush/replay; two competing writers; unknown reset; unsupported CDC; transaction acceptance during output backpressure; duplicate/drop mutation and stalled-state mutation. Check fixed latency only under exact declared conditions, measure II from acceptance events, compare Golden at retire or transaction boundaries. No timeouts counted as successful liveness proofs. Reject inconsistent modes or missing priority/clock/fault contracts.
