# Phase 06 — Unified execution contract and independent verification

Status: **Proposed**. Owner: Verification, Core contracts and external tool providers. M6/M7/M12; CW-INT-10/11/12. Begin reference fixtures with Phase 00; each later phase defines an independent acceptance boundary. Existing [Whitebook verification ladder](../../whitebook/09_Verification.md) and P02/P06 authority remain in force.

## Decision V1: one scenario contract, multiple scoped providers

A pure invocation is one execution mode, not a universal SoC API. Define versioned test scenario with design/variant/source/contract identity, legal domain and assumptions, initial state/reset, clock edges, input transactions and IDs, interrupts/faults/memory stimuli where applicable, output observation selectors, termination/budget, deterministic seed and comparison relation. Capabilities declare invoke, step/tick, stream send/receive, memory operations, reset, trace, internal state visibility, clock domains and supported proof scope. A provider can refuse an unsupported operation; no fake values or silent CPU fallback labeled FPGA.

| Provider | Reference semantics or artifact | What to compare |
|---|---|---|
| Golden C# | exact captured executable/source + independent oracle | results, ordered observable effects/faults |
| Behavioral IR | independently implemented CFG/effect interpreter | functional trace, not cycles |
| Scheduled representation | independent schedule/transition interpreter | functional relation + declared timing/order |
| Structural HWIR | independent netlist/transition simulator | state, ports, cycle/transaction trace |
| SystemVerilog | pinned native simulator (Icarus smoke, Verilator research/fast path) | actual emitted RTL, waveform and observations |
| Synthesized netlist | qualified synthesis/formal or simulation | RTL/netlist scope, constraints |
| FPGA/device | optional provider and observed device receipts | supported transactions and measured physical observations |

Reference implementation must not reuse the transform under test or its derived expected vectors as the only oracle. Golden runs require separately approved isolation and exact capture/PE/PDB/closure; no implicit arbitrary C# execution in Studio. Software fallback only in an explicit accelerator profile; tag real execution provider. Optional AXI/CSR/DMA wrappers and CIL frontend remain research, not required for autonomous CPU/SoC.

## Decision V2: compare explicit relations

Define functional equivalence over admitted inputs and observable output/effect sequence; cycle equivalence only with matching defined clock and sampling convention; transaction equivalence permits stuttering and legal reordering only as specified, with ID/commit/fault correlation. Initial-state relation, reset and input/environment assumptions must be common to both executions. Compare at retirement for CPU where appropriate, not equal cycle numbers in Golden and RTL; include contexts, lane identity, memory ordering, replay/flush, and instruction-side effects as defined by Processor owner.

For elastic execution verify safety (no spontaneous output, loss, duplication, wrong order, payload instability, illegal commits) separately from liveness (progress under explicit fairness/reset/environment assumptions). Test with stalls, burst traffic and bounded observation windows; a finite trace does not prove unbounded liveness. Compare defined bits only under explicit mask/domain; do not hide unknown X/Z or unsupported state by treating as zero. A counterexample retains input seed, observed first difference, artifact hashes, assumptions and mapping.

## V0–V7 evidence ladder (logical categories, not replacement statuses)

| Level | Scope | Typical independent witness |
|---|---|---|
| V0 | Exact capture, root, intent, dependencies and tool identity | provenance/admission receipt; hash verification |
| V1 | IR invariants and profile legality | structural and semantic validators |
| V2 | Golden ↔ behavioral / scheduled / structural behavior | independently sourced reference and differential traces |
| V3 | Structural HWIR ↔ emitted RTL | native simulation and/or independently translated proof model |
| V4 | Temporal/cycle/transaction relation | transition/trace checks, reset/stall/retire |
| V5 | Formal proof under specified domain | bit-vector/sequential solver or SBY/EQY where applicable |
| V6 | RTL ↔ synthesized netlist | scoped equivalence or target-specific validation |
| V7 | Target physical constraints/signoff | measured flow, STA and required technology checks |

These are categories, not a mandatory claim that all proofs are linear or available for each profile. A given gate can require a combination. EQY compares RTL implementations, not arbitrary C# automatically. Independent translation and proof model require their own trust boundary. Bounded model checks record depth and assumptions; a solver timeout, unsupported op, missing evidence or vacuous assumptions cannot become PASS. Include mutation tests (wrong sign extension, stale capture, wrong schedule, wrong reset, omitted store, wrong bank, dropped token) and non-vacuity checks. Compare on alternate independent source implementations and property/metamorphic domains.

## Decision V3: evidence publication

Every receipt ties exact subject and relation to source, intent, IR, schedule, RTL, target/toolchain digests, command/env, version, scope, assumptions, method, result, seed, counterexample/log location and size. Distinguish raw byte identity, declared provenance, semantic validation, equivalence, temporal and physical qualification. Record unavailable evidence explicitly; logs outside Git are acceptable if immutable retrieval and digest are documented. No trust transfer across mismatched profile/variant/target or from local dirty run to clean HEAD. Cancellation/failed/timeout are explicit terminal outcomes; prior publication remains immutable. Studio may display status and initiate authorized verification, never infer qualification.

## Gate V

For each phase define a positive fixture and negative/mutation cases before implementation. A C# reference and an IR interpreter must disagree on deliberately broken arithmetic/effects; structural/RTL comparison must catch reset, pipeline valid and memory bugs; formal proof must fail when assumptions no longer hold. Verify receipt tampering, wrong subject hash, stale provenance, out-of-domain, insufficient solver depth, missing logs and provider capability mismatch. No independent claims without retrievable scoped evidence. Keep existing producer, P02 and P06 trust gates until separately qualified.
