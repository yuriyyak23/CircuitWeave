# Phase 05 — Structural HWIR, CIRCT integration and compatibility

Status: **Proposed**. Owner: HWIR, Core orchestration, Backend.Circt, publication owners; Studio/HB consume. M2/M8; CW-INT-08/09/14. Depends on approved Phase 02–04 contracts. Preserve existing public canonical HWIR.

## Decision H1: materialization is explicit and independently checkable

Lower a verified scheduled candidate into a structural graph: enumerate module definitions and specializations, explicit ports and typed signals, physical units/muxes, storage/enable/reset, FSM states and transition priority, pipeline stage-valid/control, memory port bindings, arbiters and channel buffers. Each implementation element must be justified by scheduled operations, effects and time contract; each required observation maps to structural outputs/state/effect events. Preserve declared bit semantics and source mapping. No automatic interpretation of CLR fields as physical registers.

Pure combinational behavior may go directly to structural HWIR after legality and delay assumptions are explicit; explicit structural DSL also enters at this boundary. No fictitious schedule needed. Materializer must refuse unsupported structural types, missing clock/reset/ownership, unbound modules/IP, multiple drivers without policy, combinational cycles, implicit width changes and incomplete memory/transaction contracts. Do not stretch scalar or clocked validators to accept unknown semantics. A new profile and schema revision are separate decisions.

Existing [HwDesign/HwModule/HwValidatedDesign](../../../src/CircuitWeave.HWIR/Modules.cs) and [codec](../../../src/CircuitWeave.HWIR/CanonicalHwirCodec.cs) define the current boundary. hwir/v0.1 has explicit version and domain, strict codec and bounded sizes (current encoder limits include 128 modules and 8 MiB payload). An accepted structural design must round-trip canonically and be independently revalidated; codec success is not semantic admission. For larger or richer graphs define explicit versioned limits and new reader/writer compatibility before changing the old contract; no silent expansion or field overloading.

## Decision H2: CIRCT reuse by semantic boundary

| Capability | Proposed role | Boundary |
|---|---|---|
| MLIR CFG/SSA and effect interfaces | design reference / optional verified internal representation | Roslyn/C# semantics and identity remain Core-owned |
| CIRCT Scheduling / SSP | static scheduling problem/solver | Core builds problem and checks solution |
| Calyx | research control/datapath and static/dynamic FSM lowering | proof of translation and explicit structural convergence required |
| Handshake | research elastic dataflow, buffers and memory dependencies | channel/effect/time contract; no fixed-latency assumption |
| hw / comb | structural hierarchy and combinational logic | existing bounded lowering; extend under exact op semantics |
| seq | sequential storage and supported memory primitives | qualify reset, enable, initialization and collision semantics per op |
| sv / exporter | backend dialect and SystemVerilog emission | pinned execution, no verification promotion |
| target providers | BRAM/DSP/SRAM/cells, timing constraints | compatible IP/technology contract and independent evidence |

Preferred near-term lane: Core-owned behavior + schedule, explicit structural HWIR → textual CIRCT hw/comb/seq → pinned exporter. Avoid full custom RTL backend. Existing direct clocked RTL paths remain bounded reference/compatibility lanes until equivalent CIRCT sequential route is qualified; no new sprawling independent production emitter. Existing [CirctBackend.cs](../../../src/CircuitWeave.Backend.Circt/CirctBackend.cs) HWC0709 refusal stays until production gate closes. [CirctScalarCandidateEmitter.cs](../../../src/CircuitWeave.Backend.Circt/CirctScalarCandidateEmitter.cs) pins firtool-1.160.0; candidate success is not accepted RTL. Existing native/MLIR.NET adapter stubs do not imply qualification.

Proposed consolidation starts with arithmetic, conversion, mux, shift and signal lowering in shared typed CIRCT primitives. Retain the scalar, hierarchical and Prototype validation wrappers and their respective authority and resource limits. Migrate one operation family at a time after old-profile byte parity where promised, semantic parity and refusal tests. An unsupported operation or profile returns a typed refusal at the relevant backend boundary.

For alternative Calyx/Handshake lowering that directly reaches CIRCT structural dialects, first design a checked projection to canonical structural HWIR with stable origin and timing, validate that projection against the emitted circuit, or obtain an ADR for a new compatible structural boundary. Avoid lossy reverse engineering from RTL and avoid maintaining two unverified independent structural meanings. If equivalence and coverage cannot be demonstrated, do not adopt that route. Study upstream docs as hypotheses; probe exact pinned release, dialect parser/validator, pass pipelines and output semantics.

## Decision H3: immutable artifacts, lineage, rollback

Track raw artifact SHA-256 separately from domain-separated canonical HWIR digest, and semantic equivalence separately from either. Each transformation records input/output identities, profile, rule/pass/version, tool pins, assumptions, source spans and operation correspondence. Split/fold/replication mappings may be one-to-many or many-to-one; optimized-away source has explicit reason; synthetic nodes have no fake exact source span. Preserve module definition vs instance paths and bit slices. Publish distinct behavioral/scheduled projections as optional, versioned producer-owned artifacts only after reader validation; older Studio must reject unsupported mandatory semantics or clearly mark optional projections unavailable.

RTL Design Set is a proposed producer contract (M8): exact design ID/top module ID, compilation units and their bytes/hashes, include files/defines/order, dependency closure, IP declarations, constraints, variant/lineage, toolchain and evidence scope. Lexical RTL module names are display hints, not structural identity. Stage 05→08 handoff selects only a current immutable set and exact top; refuse missing/changed deps, stale session or revision, incompatible profile or ambiguous top.

Specialized HardwareBridge lowerings and existing Intel 8080/HybridCPU fixtures remain until generic Core coverage and independently assessed parity are demonstrated. Keep one canonical HWIR; Bridge capture/sidecars are provenance, not alternative hardware semantics. Do not use a shared Core implementation on both sides as the only parity oracle. Migration per profile: shadow run/report-only → independent behavior + structural/RTL evidence → controlled opt-in → default change with rollback and archived baseline. Golden remains unchanged.

## Gate H

Round-trip old fixtures byte-for-byte within old profile; verify stable digests and strict unknown-version refusal; validate one pure module, hierarchy with repeated specialization, single clocked register/enable, iterative FSM, then pipeline and memory as profiles admit them. Compare reference structural HWIR and generated RTL on reset/enable, sign/width, arbitration, memory timing and source lineage. Mutation: lost enable, wrong extension, omitted dependency, changed top, missing IP, stale schedule and incompatible dialect tool. Native runs need pinned isolated ToolBridge, independent evidence and clean lifecycle; keep prior valid publication on failure/cancel. No build or lint exit promotes trust.
