# Generic typed effect-transition model · owner-review matrix · 2026-12-14

**Status: ReviewOnly / Proposed.** This note describes acceptance questions for a shared internal semantic boundary. It is not an accepted ADR, wire format, implementation authorization, or producer/admission change. ADR-0020 remains the pure/stateless admission boundary; ADR-0028 and ADR-0030 remain Proposed/Pending; ADR-0021 defers immutable-ROM implementation. Existing pure scalar/CFG models, strict refusals including `CWHLS1017`, and `hwir/v0.1` remain unchanged.

## Architecture intent

Keep ordinary SSA values separate from versioned architectural state. A future transition model may refer to both, but it must describe source-level ordered effects without assigning physical registers, clocks, reset, latency, commit cycles, or combinational next-state semantics. Those choices require a separately accepted temporal profile under ADR-0020.

The model must be generic and algorithm-independent. Do not create ADC-specific BIR, HWIR materializer, ToolBridge, Studio workspace, or qualification infrastructure. The existing diagnostic `BehavioralScalarIr` and `BehavioralFunctionBoundary` are value/pure-oriented; the current HWIR materializer refuses effects unless `ProvenPure`. The Actual8080 ADC probe is diagnostic, string-described, and `NotLowered`; it is not evidence that a common typed effect model exists.

## Contract questions that owners must resolve

| Area | Required decision and acceptance evidence | Current status |
|---|---|---|
| Typed target identity | Bind exact captured declaration/field/property and operation identity, exact value type/width/signedness, and source span/body identity. Refuse name-only binding, unresolved roots, stale or cross-run pins. | Open; owner decision unrecorded |
| State versions | Every read names the state version it consumes; every write names its input version and produces the next version. Return binds to the exact final state version. Specify how values and versions are scoped across blocks. | Open for owner review. The [r10 diagnostic](../current/STATUS-recheck-2026-12-14-r10.md) checks version chains through one common tail |
| CFG joins and path predicates | Define join/phi semantics for state versions. Path-exclusive writes remain predicate-qualified; do not invent a total execution order between mutually exclusive branches. Prove swapped predecessor predicates and missing-join mutations refuse or diverge. | Open. Four predecessor paths tested with a single typed value argument and per-target state arguments. No general join contract |
| Alias and overlapping targets | Define exact alias/equivalence rules for identical, nested, and partially overlapping targets (for example packed flags byte vs individual flag bit). Unknown overlap and alias escapes fail closed. | R11 adds byte bit-slice RMW and refuses distinct targets sharing one region because there is no shared backing store. Region identity and ProvenDisjoint for different IDs are caller assertions, not source-derived evidence. Generic nested/partial alias proof remains open. |
| Evaluation order | Preserve language-defined evaluation order within nested expressions and call arguments, including read-before-call and conversion points. Reject partially observed nested effects rather than emitting an incomplete trace. | R11 field RMW is an explicitly atomic diagnostic operation; it does not yet model Roslyn evaluation order or exception edges. |
| Exceptions and partial writes | Represent throwing points and exceptional successors, or refuse unless the admitted helper closure is total/nonthrowing. Preserve earlier writes that occurred before an exception; do not assume transactional rollback. | Open; no generic exceptional-effect contract |
| Independent semantic oracle | Use a reference interpreter or independent algorithm separate from the builder and validator. Cover reordered/duplicated/missing effects, predicate swaps, aliases, residual packed-state bits, exceptions, and return-state associations. | Open. Model-only counter oracle and predicate/edge mutations passed. Packed state and exceptional edges remain unverified |
| Temporal mapping | Separately define state ownership, initialization/reset precedence, enable/stall, clock domain, exception/interrupt behavior, observation/retire boundary, and any latency/schedule. Never infer these from the effect sequence. | Open under ADR-0020; no mapping approved |

## ADC-specific binding obligations after generic acceptance

These are constraints on a possible future binding, not permission to implement it. ADR-0030 records the observed order: evaluate `a + b` with C# integral promotion and narrow to `ushort`; read Carry for the conditional path; execute the path-specific AuxCarry helper and packed `_flags` read-modify-write; then `CalcSZPC` writes Zero, Sign, Parity, Carry in that order; read/increment/write ProgramCounter; return the low byte. The later accumulator `A` write is a caller effect. The illustrative `Read Carry; Add(a,b,carry)` ordering does not match the observed method.

The candidate must bind exact ADC/helper symbols, conversions and overflow context, preserve every unrelated bit in packed `_flags`, and refuse a null `Cpu → Registers → Flags` path, aliasing, or nonexclusive invocation access. The first proposed scope excludes `ADC_M`, memory, dispatch/cycle accounting, and wrapper-level `A` writes. It must preserve exceptions and partial writes unless exact total/nonthrowing helper closure is established.

`GetParity` reads a mutable static byte array. ADR-0021 accepts only the direction of a future immutable combinational ROM profile; it does not authorize implementation or a GetParity candidate. Until its typed intent, full source/effect closure, versioned schema, exact 256-byte content digest and independent 256-entry/RTL proof are accepted, full ADC parity equivalence is blocked/refused.

## Capture and downstream gates

Stable `/analyzerconfig` operand paths and bytes through Csc exit are necessary but do not prove Csc consumed them. An actual ADC capture needs accepted ADR-0028 observation of the exact invocation/response, child identity and exit, independent input capture/crosswalk joins, source bytes, Compile/defines/references/assets/globals/options, analyzer roots and closure, generator bytes or applicable accepted zero-output evidence, exact-run typed request/companions, and complete SDK/Roslyn/runtime closure. Keep consumption `NotEstablished`, U2 `NotRun`, and `sdkClosureComplete=false` until those exact facts are established.

Only after accepted capture and semantic transition proof may later gates be considered: common effect→validated canonical HWIR lowering (no specialized ADC emitter), pinned safe ToolBridge and independent state-transition RTL oracle, ordinary Core atomic Design Set publication with failure/cancel last-good preservation, and ordinary non-WinUI UIv2 import. Source→RTL remains `Unmapped` absent applicable signed v3 binding for the exact declaration and endpoint. Qualification and native GUI gates remain separate.

## Owner decisions

| Owner | Decision | Evidence required before implementation |
|---|---|---|
| Core Behavioral IR | Unrecorded | Accept/reject the typed target/value/state-version model, CFG joins, alias model, expression ordering, exceptional effects, return-state binding, and independent reference semantics. |
| Core Contracts / producer | Unrecorded | Accept run/source/symbol and evidence joins; preserve `CWHLS1017`, strict legacy and all existing schemas/refusals; provide accepted ADR-0028 exact-run capture and full closure. |
| HardwareBridge | Unrecorded | Accept an effect input boundary without clock/register/timing inference; define exact refusal and later temporal profile separately. |
| Verification / Trust | Unrecorded | Approve independent transition oracle, state and effect mutations, partial-write/exception cases, exact inputs and evidence dispositions. |
| Studio consumer | Unrecorded | No current artifact acceptance is requested. Later use only the ordinary published Design Set/request-SHA/receipt loader path and its failure/cancel/last-good checks. |
| Qualification owner | Unrecorded | No new gate is requested. Preserve M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`; require separate pins/custody and target evidence before any Q claim. |

**Retry condition:** implementation review may reopen only after explicit owner decisions on the generic boundary and applicable ADRs, accepted ADR-0028 capture/closure, and accepted ADR-0021 parity-ROM contract/evidence for full ADC flags. Until then, this remains a design/review artifact; no production code, serialization, lowering, writer/host, or admission behavior changes are authorized.
