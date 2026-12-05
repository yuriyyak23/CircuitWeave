# 08. Семантические срезы — обязательства исходной HLS Semantic Architecture

[Исходная карта 00–07](../hls-semantic-architecture/README.md) остаётся подробным источником проектных требований. Ниже — проверяемое разбиение для исполнения U4–U8; не новый IR contract и не утверждение поддержки. Режим P не снимает проверки корректности, необходимые для конкретного семантического профиля. При разработке каждого среза обязательны независимый эталон, positive/negative/mutation и old profile regression; на пользовательском запуске независимый verifier может не запускаться, если профиль/цель этого не требует. Нельзя принять новый lowering только по успешному запуску в P.

## S0 / U0–U1: архитектура A0–A2, B1, T1/T2, M1/M2, S1/H1/V1

- [ ] Владелец Core Architecture: сохранить exact symbol/assembly/body/closure, Golden read-only, external hardware intent, один публичный canonical HWIR, независимую Verification, CIRCT через backend. Атрибуты — intent; Manifest/lock — identity, HwComponent — конечная структурная композиция; HB — provenance, Studio — потребитель. Golden functional observations не автоматически cycle exact; VLIW/SMT ISA bundling не hardware scheduling.
- [ ] A1 Contracts: semantic requirements (не ослаблять), hard constraints (пересечение допустимых), objectives с единицами/приоритетом, preferences с отклонением, inference с причиной/областью, override только внутри допустимого. Конфликт → typed refusal, не last-writer-wins. Семантическое допущение требует явного согласования независимо от P/E/Q.
- [ ] A2: immutable внутренние DTO, frontend не зависит от backend, orchestration owns schedule, HWIR owns structural legality. Persist только versioned projections; reject альтернативы трёх независимых компиляторов, public IR for every stage, CIRCT as sole authority. Старый direct scalar path сохранить как compatibility; explicit structural DSL не проходит фиктивное behavioral scheduling.
- Выход A0/S0: ADR per boundary, альтернативы, owners, old canonical bytes/diagnostics/refusal, no-write and rollback. Не ждать S0 всех будущих семантических расширений для ремонта существующей скалярной цепочки.

## S1 / U4: B1 typed CFG/SSA (pure control flow)

[Phase 01](../hls-semantic-architecture/01_Behavioral_IR.md). Владелец Frontend.Roslyn + Contracts.
- [ ] Roslyn IOperation/ControlFlowGraph, resolved conversions/symbols, flow captures, blocks/terminators, typed operands/results, dominance + phi/block arguments, edge arity, effect ordering, normal/fault paths, source origins. Stable IDs, bounded graph, finite exact call/specialization closure, no unresolved op. Не считать CFG готовым SSA.
- [ ] C# arithmetic: promotions, signedness, checked/unchecked, overflow/faults, shift masks 5/6 bits, division min/-1 and zero, short circuit and guarded effects. Width reduction только доказанная или явно ограниченная область. Не speculate potentially faulting/side-effecting branch.
- [ ] Test B: alternate names/source shape, overload/body ownership, branch merge, sign/zero extension, wrap/trap, short-circuit, unreachable proof, malformed SSA, limits/cancel. Mutate branch/shift/extension/effect edge, independent plain C# oracle catches. B0 legacy exact scalar bytes unchanged.
- Выход: S1 pure CFG + independent reference agreement, refusal outside profile, canonical structural output when representable. M1/M2, CW-INT-06.

## S2 / U4: finite loops and value aggregates

- [ ] Proven finite bound and recurrence, natural loops header/latch/exits, zero iteration, data-dependent bound only with approved termination/time model, unroll limits or bounded FSM per S3; explicit field/layout and value-copy vs ref alias. No heap/GC/object identity, unrestricted recursion, dynamic dispatch, reflection, arbitrary async/threads.
- [ ] Fixtures CRC32, popcount, finite arithmetic loop, aggregate copy and guarded fault; reject unbounded/irreducible unsupported loop, unresolved callee, unknown effects. Independent comparisons, mutation wrong recurrence/fault order. S2 depends on S1 + applicable temporal contract; S2 static combinational unroll may avoid physical FSM, iterative implementation requires S3.
- Выход B2: bounded expansion, exact semantic result; no implicit clocks from C# loop. Preserve many-to-many lineage and mark synthetic nodes.

## S3 / U5: T1/T2/T3, time and state

[Phase 02](../hls-semantic-architecture/02_Execution_and_Temporal_Semantics.md). Owner Contracts/HWIR/Verification. Requires S1, S2 where used.
| Intent | Contract before admission |
|---|---|
| Combinational | Pure total/scoped mapping, no clock/state, delay separate |
| CycleExact | Explicit sample/commit, state, stalls/reset, per-cycle observations |
| FixedLatency | Acceptance vs availability, transfer latency under backpressure |
| AutoScheduled | Legal latency interval, constraints, chosen feasible schedule |
| Pipelined | II vs latency, overlap, hazards, capacity, drain/flush |
| Elastic | ready/valid or request-response, capacity/order/progress assumptions |

- [ ] Orthogonal dimensions, not six compilers; initial single rising-edge synchronous reset profile, state owner, S[t] before edge, atomic commit S[t+1], explicit competing write/reset/enable/stall/flush/replay priority. Sequential C# assignment differs from snapshot/commit; no implicit registers. Fire=valid && ready at sampled edge; result availability t+s+L, transfer may be later. No hidden interface registers. Unknown reset/clock, CDC/async/four-state profile not silently admitted.
- [ ] Independent snapshot/commit interpreter, compare functional/cycle/transaction relation explicitly. Counter wrap, swap vs sequential assignment, reset/enable/stall, fault with partial effects, held payload, transaction IDs. Mutate enable/priority/latency/commit; reject zero-delay cycles, competing writers, inconsistent timing. Explicit fault event or proven precondition, not silent throw omission.
- [ ] Keep ADR-0020 authoritative: hwp-scalar-v1 pure comb latency0 II1; existing hwp-clocked-* only exact bounded one-clock cases latency1 II1. HWI0301/0304/0306 and frontend refusals unchanged. New FSM/timing needs accepted ADR/versioned profile. Structural preflight is not execution.
- Выход T/S3: explicit transition model and independent multicycle observations plus scoped CIRCT seq route; no general CPU.

## S4 / U5: M1–M3 memory and alias

[Phase 03](../hls-semantic-architecture/03_Memory_and_Alias_Model.md). Requires S2/S3. Owner Frontend/HWIR/IP.
- [ ] Finite logical regions (type/layout/extent/units, lifetime, ownership, initialization, address and alias domain, ordering) before ports/banks. Access tuple region set/index/range/mask/guard/order/fault. Interprocedural may/must/no/unknown alias, escape and returned references, sound fixed-point. RAW/WAR/WAW edges incl iteration distance; RAR reorder only unobservable. Unknown finite alias serialize if legal else refuse, no assumed disjoint variable names.
- [ ] Define masks, bounds/null/overflow, initialization vs reset, read-before-write, read result wiring, latency, port count/direction, outstanding/response order, RDW old/new/held/undefined, writer priority/exclusion, arbitration, visibility. Unknown data not zero. No implicit CLR heap→RAM, no silent modulo addressing.
- [ ] Physical mapping after legality: resource/port conflicts including overlapping iterations, banking injectivity and conflicts, forwarding, replication coherence, compatible macro contract, feedback to schedule with explicit added latency. ROM/RAM/MMIO separate. OpenRAM research only.
- [ ] Tests alias overlapping refs, zero/last/out-of-range, partial writes, read-before-write, same-address RDW, bank collision, FIFO/regfile, incompatible macro/escape/unbounded allocation. Mutate WAR edge/bank function/bypass/latency; independent memory trace and RTL comparison. ADR-0020 requires explicit executable read-result/wiring before memory support.

### Separate bounded ROM task — not a shortcut for M0

[ADR-0021](../../adr/ADR-0021-immutable-combinational-rom-lookup.md) has accepted direction **only**, not approved implementation. GetParity reads mutable byte[]; HWR0407 remains. For this future isolated hwir/v0.2 profile, semantic closure is a required input even in P: approved explicit typed immutable intent, exact root/field/source/table binding, complete admitted graph including approved imported effects and required generator evidence; preserve ADR's signed zero-output condition unless a separate reviewed ADR changes that specific requirement. No exemption by generic P warning. Capture initializer exactly 256 ordered octets each 0/1, u8→u1, one read/no writes/no clock, explicit address/read-result wiring, domain-separated ROM payload digest (ASCII CircuitWeave/HWIR/rom-lookup-payload/v1 + NUL + octets), distinct canonical v0.2 domain. Reject writes, escapes, reflection, dynamic init, unresolved closure, wrong entries/shape. Exhaustive 256 inputs with independent table oracle and mutation; old v0.1 readers explicitly reject v0.2, paired backend/Studio readers before rollout. Arithmetic parity substitution needs separate proof. Prototype M0-P for GetLow does not admit GetParity or satisfy this gate.

## S5 / U5: S1 scheduling and allocation

[Phase 04](../hls-semantic-architecture/04_Scheduling_and_Allocation.md). Requires S3 and S4 for memory. Owner Orchestration/Contracts/IP.
- [ ] Core owns immutable dependence/problem input; operation result latency, occupancy, issue interval, separation, loop distance, resource/port/bank constraints, lifetimes and clock period. Scheduling vs allocation vs binding vs compiler-pass parallel execution distinct. Independent checker verifies start(v)-start(u) >= separation-d*II, per-cycle/modulo reservations, resource instance/port, live storage, guards only if proven exclusive, critical chain delay. Unknown latency/model is not zero.
- [ ] Reference deterministic ASAP/ALAP and list scheduler, SCC/recurrence/ResMII lower bounds (not proof), bounded II search, iterative FSM before overlap, deterministic tie break, feasibility not optimality. Probe exact pinned CIRCT Scheduling Problem/SharedOperatorsProblem/CyclicProblem/ModuloProblem/SSP capabilities; no assume upstream latest matches installed. Small native adapter only after ADR, no competing general solver.
- [ ] Scheduled representation includes sourceBehaviorDigest and intent/time/memory identities, operation assignments, edges, units/ports/banks/storage lifetimes, valid/reset/flush, estimates with units and solver version/seed/budget. Timeout with independently checked feasible certificate can be candidate optimum Unknown; no feasible certificate → refusal in all modes.
- [ ] Chain/diamond, independent multiplies, one-unit sharing and impossible deadline, recurrence/II, overlap, bank/port conflict, wrong separation/storage overwrite/overbooking mutations; independent functional + temporal trace. Check hard constraints, not just cost. S3/S4/S5 go through actual HWIR validation.

## S6 / U6: H1/H2/H3 structural composition and publication

[Phase 05](../hls-semantic-architecture/05_Structural_HWIR_and_CIRCT.md). Owner HWIR/Backend.Circt/Orchestration.
- [ ] Materialize explicit modules/specializations/instances, typed ports, storage/enable/reset, mux/control/FSM priority, pipeline valid, memory read result, arbiters/channels. Every observation traceable; no multiple drivers, invalid width, zero-delay cycles, unbound IP. Preserve hwir/v0.1 canonical domain CircuitWeave/HWIR/canonical/v1 and existing limits (128 modules/8 MiB per cited phase; recheck source before change). New size/schema/profile needs ADR. Validate after each transform and canonical round trip.
- [ ] Preferred lane structural HWIR→CIRCT hw/comb/seq→sv/exporter; current scalar emitter reused. Production HWC0709 refusal stays until backend gate closes. Keep bounded direct clocked reference path, not new competing emitter. Calyx/Handshake research only with checked structural convergence; no lossy reverse engineering.
- [ ] Producer-owned exact Design Set: design/top IDs, units/includes/defines/order/deps, IP/constraints/variant, artifact kinds/digests, stable definition/instance/bit slice origins. Missing/stale top or mixed publication refuses. Raw SHA, canonical digest, validatorDigest and preview SHA distinct. Many-to-one/one-to-many lineage; optimized-away reason; synthesized nodes no fake source span.
- [ ] IP/SRF/CSR: function/ports/width, protocol, latency/II/reset, license, resource/timing compatibility and evidence. External tools adopt engines only (EXT-00–08 / EXT-C00–11); exact capability probe and reviewed isolation. No adoption by listing tool.
- [ ] Legacy HB specialized word/slice lowerings: keep existing scoped fixture, shadow generic Core result, compare independent Golden and native RTL, record coverage and divergence, opt-in, default migration only after independent parity and rollback. Same lowering on both sides not independent. No rewrite Golden, no name-specific default AddWord/GetParity.
- [ ] CPU: HybridCPU 4 SMT, 8 typed VLIW slots, HardPinned lane6, rank4 unwritten tail, CSR clear Active/Golden divergence, memory port/RDW, retire/trap/replay and per-context ordering, scheduler reset/enable/stall. Source-owned configuration and explicit state contracts, not infer physical scheduling from ISA nomination. 8080 flags/decode/state/interrupt/memory/I/O and partial effects need their own contracts; full CPU only with reachable closure, all supported ops and independent whole scope. [Porting matrix](../circuitweave/07_HybridCPU_Porting_Matrix.md) is historical observations, not current full proof.
- Выход H/S6: hierarchy with repeated specialization, exact top/Design Set, native UI route. Mutate wrong top, lost enable, stale schedule, missing IP/deps, wrong dialect. No scope promotion.

## S7 / U6: elastic/dynamic control

- [ ] T3 channels: payload width, capacity, initial tokens, order, valid/payload stable until fire or specified abort/reset, join/fork correlation, no loss/dup/spurious output, full/empty simultaneous events. Explicit arbitration/fairness, combinational vs token/resource wait cycles, buffers only if contract permits timing/capacity. No static start certificate for dynamic dataflow. Safety separately from conditional liveness; timeout not proof.
- [ ] AXI-stream, round-robin, FIFO, cache arbitration, stalls/flush/drop/duplicate mutations, trace relation with IDs; separately qualify provider. S3–S6 where relevant. Unknown fairness/clock/memory semantics refuse. Calyx/Handshake not required adoption.

## V0–V7 / U0 onward: verification contract (Phase 06)

| Level | Scope and minimum witness when claimed |
|---|---|
| V0 | Exact inputs/root/intent/tool identity; independent provenance approval only Q where required |
| V1 | IR legality, profile and structural validators, all modes |
| V2 | Independent Golden vs behavior/schedule/structure, observed values and ordered effects |
| V3 | Actual HWIR vs actual RTL, simulator or independent proof translation |
| V4 | Timing/transition/transaction relation, clocks/reset/stall/retire |
| V5 | Formal bounded or unbounded scope, assumptions/depth/non-vacuity and mutant |
| V6 | RTL vs actual synthesized netlist scoped equivalence |
| V7 | Actual target constraints and physical acceptance |

V levels categories, not a linear mandatory user-run sequence. V0 required actual identity in all modes, completeness/trust per profile; V1 cannot be disabled. V2–V7 may be NotRun in local P session, not a statement of correctness. Required semantic profile admission tests remain independent in development; Q applies existing P02/P06 and target policy, not all V levels blindly. Define versioned scenario: design/variant/source/contract, domain, assumptions, initial/reset, clock edges, accepted transactions/IDs, interrupts/memory/faults, observations, seed/budget/termination, explicit functional/cycle/transaction equivalence. Golden/behavioral/scheduled/HWIR/RTL/netlist/device provider capabilities invoke/step/stream/memory/reset/trace; no fake software fallback as FPGA. Independent model must not reuse lowering under test. Retain first divergence, seeds, logs/hashes, assumptions; timeout/out-of-domain/insufficient depth/unknown X/Z/vacuous proof never PASS. Separate signature/authenticity from actual execution and proof scope.

## S8 / U7: optimisation, DSE and cache

- [ ] Semantic, hardware, temporal, technology passes with pre/post invariant, effect/fault/latency preservation, journal, before/after identity and independent checks. Deterministic pass waves vs circuit scheduling distinct. Retiming only under approved relation.
- [ ] Bounded feasible alternatives under same Golden/intent; latency/II/throughput/critical path/registers/DSP/ports/bank/mux/area with units, cost model and uncertainty, estimated vs measured. Pareto only comparable scopes; unknown not zero, no Fmax from model alone. Real target runs calibrate estimates, no auto signoff.
- [ ] Cache keys source graph incl generators, symbol/specialization, intent/profile/mode, transitive deps, pass/solver/tool/version, target/model/schema. Independent evidence validity separate, byte budget + entry limit + single-flight/races/atomic outputs. Cold/warm and serial/parallel, corruption/changed input/expired evidence tests. No timestamp-only cache. M13 accelerator ABI/CIL research only.
- [ ] Corpus S1 ALU flags/shifter; S2 CRC/popcount; S3 divider/UART; S4 FIFO/regfile/cache; S4/S5 FIR/matrix; S3/S7 arbiter; S7 AXI-stream; S6+ small RISC/8080/HybridCPU. Each fixture exact domain, alternate source shape, independent reference, boundary/random/metamorphic and mutation, accepted/refused list. Scope closure per CPU required.
- [ ] Studio schedule/constraints/cost explorer, first divergence, immutable eight views, bounded paging and native accessibility. External action lifecycle and safe host shared across all modes, WSL alone not sandbox.

## Independent physical and release gates

Engineering/Prototype may explore FPGA/ASIC with real isolated tools, exact top/constraints and visible **unqualified** outputs, never use as strict target acceptance. Automation R4 FPGA requires accepted RTL, Yosys/nextpnr iCE40, netlist/PCF/P&R/STA exact identity and target receipts. Automation R6 ASIC separate PDK/library/corner/constraints, OpenROAD/OpenSTA, routed database, DRC/LVS and required signoff; reject wrong library/corner/negative timing or failed DRC under policy. No synthetic WNS or report-only result as qualified, no cross-target transfer. Preserve original v0.2 R0–R6 definitions separately; full CPU/ASIC not in original v0.2 release scope. See [05](05_TRACEABILITY.md).
