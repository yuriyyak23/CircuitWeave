# Phase 07 — Delivery slices, benchmarks, DSE and Studio integration

Status: **Proposed**. Owners: Core architecture/frontend/orchestration/HWIR/backend/verification; Studio and HardwareBridge for consumer/provenance; target providers for measured implementation. M7–M14. This document sequences work, not delivery dates.

## Incremental implementation and rollback

| Slice | Work and explicit exit gate | Dependencies |
|---|---|---|
| S0 | ADRs A0–A2, T1/T2, B1, M1/M2, S1/H1/V1; exact baseline fixtures and old scalar compatibility; no implicit runtime changes | existing capture/admission |
| S1 | Pure CFG/SSA with merges, typed conversions and independent Golden oracle; same bounded scalar HWIR output where representable | S0 |
| S2 | Finite loops and value aggregates; static unroll or bounded iterative schedule; test branch/fault and recurrence behavior | S1, temporal contract |
| S3 | Explicit single-clock state and FSM, snapshot/commit, fixed availability latency, reset/enable; qualified CIRCT seq slice and independent RTL comparison | S1, S2 as needed |
| S4 | Finite region/alias analysis; one logical RAM/register-file profile, defined collisions and port scheduling; verified memory trace | S2/S3 |
| S5 | Resource sharing and fixed-latency pipeline; modulo schedule with bounded overlap; independent feasibility checker and throughput/II verification | S3/S4 for memory ops |
| S6 | Hierarchical mixed behavioral/DSL components, exact Design Set, selected-top flow; reproducible isolated native UI workflow | relevant S1–S5 profiles |
| S7 | Elastic channels, dynamic control, memory arbitration; conditional liveness and separate provider qualification | S3–S6 as needed |
| S8 | Measured DSE, incremental cache, wider IP, optional accelerator/CIL research; no blanket full-CPU claim | profile-specific prior gates |

Each slice: versioned accepted/refused profile; semantic contract and exact owners; source and negative fixtures; independent reference; deterministic/typed failure; publication lineage; no regression in old profile; review exact toolchain, trust and native execution gates. Do not merge specialized name-based lowerings as default solutions; any exceptional contracted IP or legacy fixture has owner, scope, independent parity, sunset criterion. Do not require all S0–S8 before repairing existing capture, runtime provisioning, isolation or bounded publication. Parallelize phase 01–03 design, independent oracle/benchmark suite and tooling compatibility probe; schedule implementation depends on agreed semantics.

## Independent benchmark corpus

Freeze exact source and intent for each benchmark. Record admitted and refused cases, boundary and seeded inputs, metamorphic relations, fault and mutation vectors, and the expected observations. For each admitted semantic capability, pair the 8080 slice with an independent problem using the same operations. Run equivalent source shapes and a held-out composition through the same production entry point with the frontend revision frozen. Compare C# oracle behavior and the available Behavioral IR, HWIR and emitted RTL layers. Report each layer independently, including typed refusal and unavailable evidence. The [semantic slice matrix](../unified-refactoring/08_SEMANTIC_SLICES.md) defines the scoped pairs and checks.

| Benchmark | Main semantic axis | Earliest relevant slice (not coverage claim) |
|---|---|---|
| ALU flags | wrap, carry, signedness, flag effects | S1 |
| CRC32 | bounded loops, shifts | S2 |
| Barrel shifter | shift masking and width | S1 |
| Integer divider | fault domain, iterative FSM | S3 |
| FIR filter | finite memory, fixed-point, pipeline and DSP | S4/S5 |
| Matrix multiply | nested loops, memory, sharing | S4/S5 |
| Popcount | width, unroll and recurrence | S2 |
| Synchronous FIFO | pointers, full/empty, collisions | S4 |
| Register file | port conflicts, bypass | S4 |
| Round-robin arbiter | stateful arbitration, fairness assumptions | S3/S7 |
| UART | timed FSM | S3 |
| AXI-stream component | ready/valid, stall | S7 |
| Direct-mapped cache | tags, RAM, hit/miss and effects | S4/S7 |
| Small RISC core | decode, state, retirement | S6 |
| Intel 8080 | existing Golden and generic route migration | S6+ scoped |
| HybridCPU subsystem | VLIW, SMT, typed lanes, retire | S6+ scoped |

Full CPU admission requires coverage of all reachable required semantics and contract-owned architecture, not merely many isolated candidates. Acceptance uses [Phase 06](06_Execution_Providers_and_Verification.md), existing CW-INT gates and [integration packages](../circuitweave/12_CW_INT_Execution_Packages.md).

## Optimization and DSE

Separate semantic (constant propagation, specialization, guarded dead-code), hardware (width/mux simplification, memory realization), temporal (schedule, pipeline, retiming subject to contract) and technology (DSP/BRAM/SRAM/cell choices) passes. Every pass declares pre/post invariants, allowed observations, dependencies, assumptions, lineage, result identity and independent checks. Existing deterministic pass waves and execution journal are reused; they do not substitute for hardware scheduling. Retiming cannot alter reset/visible latency or fault/effect order unless an approved equivalence relation permits it.

DSE: freeze Golden + semantic contract, enumerate bounded feasible alternatives varying resources/latency/II/target preferences, reject infeasible candidates with reasons, record cost-model version and uncertainty. Metrics: latency/II/throughput, critical-path estimate, registers, ALU/DSP, port/bank pressure, muxes/contention and area. Separate units/target and estimates from measured synthesis/P&R/STA values. Pareto dominance only on comparable metrics under the same contract and scope; missing measurement is unknown, not zero. Never claim Fmax from operation delay estimate. Actual Yosys/nextpnr/OpenROAD/OpenSTA results calibrate versioned target models; keep source/tool/constraint/PDK digests. No auto signoff.

Cache: immutable content-addressed objects keyed by capture graph (including generated sources), exact symbol/specialization, intent/profile, transitive dependency digests, pass/solver/toolchain/version, target/cost model and output schema. Separate pure transformation cache from evidence cache with independent validity scope. Never reuse failed/cancelled/unvalidated outputs as accepted; atomic publish, corruption/refusal and race checks; invalidation propagates through affected parent/module dependency graph. Cold/warm parity and deterministic tie-break tests required. No timestamp-only keys.

## Studio projections (not new compiler)

| Existing stage | Producer-owned addition |
|---|---|
| 01 Sources | CFG/call graph, exact source origins, inferred intent and refusal explanations |
| 02 Bindings/IP | execution mode dimensions, timing/II, memory/alias assumptions, hard constraints/objectives |
| 03 HWIR | behavioral and scheduled read-only projections alongside canonical structural HWIR |
| 04 Optimization | schedule explorer, dependencies, resource conflicts, pass lineage and diffs |
| 05 SystemVerilog | exact RTL Design Set, variant and top with closure |
| 06 Simulation | capability-aware Golden/HWIR/RTL/device scenarios and trace relation |
| 07 Verification | independent evidence scope, first divergence/counterexample |
| 08 Physical | explicit top handoff, progress/cancel/cleanup, estimated vs measured DSE and target reports |

Studio authoring can request intent changes and a new Core build, never mutate publication or derive proof. UI shows unknown/unmapped/stale/unsupported distinctly, uses immutable revision guards, real progress telemetry or indeterminate, retains operation gate through cleanup. Optional projections must support version negotiation, native accessibility and bounded large graphs. Preserve Windows-native UI and isolated Linux provider policy; WSL itself is not a sandbox.

## Review checklist and traceability

| Invariants from external audit A | Gate |
|---|---|
| INV-01–05 Golden, external intent, fail-closed Roslyn semantics, no name-specific compiler | 00/01; S0–S2 |
| INV-06–08 behavior/time/resources, memory contract, pass preservation | 02–05; S3–S5 |
| INV-09–11 HDL/synthesis/P&R not equivalence or signoff | 05/06 |
| INV-12–14 Studio authority, exact provenance, explicit tool execution | 00/05/06 |
| INV-15–18 portable Golden, versioned profiles, independent tests, justified specialization | 00/01/05/07 |
| INV-19–20 separate evidence, exact release versions | 06/07 |

Before approving ADR: compare alternatives; document semantic invariant and refusal surface; pick smallest demonstrable fixture; define proof owner and compatibility/rollback; update source-to-requirement mapping and existing roadmap IDs; do not mark current status complete without exact receipts. Keep study of other tools behind separate reviewed adoption decisions.
