# Phase 00 — Architecture contract and decision boundary

Status: **Proposed**. Owner: Core architecture, Contracts, Frontend, HWIR, Verification; Studio and HardwareBridge review consumer boundaries. Depends on existing capture and admission. Exit: reviewed decisions and compatibility plan, not implementation completion.

The 2026-12-11 external architecture review is advisory, not an accepted decision or new authority. Its sections are cross-referenced to existing phases and slices in the [Core review mapping](../unified-refactoring/08_SEMANTIC_SLICES.md#advisory-architecture-review-mapping--2026-12-11); it does not amend A0–A2 or approve a contract change.

## Decision A0: preserve authority; introduce semantic levels

Retain Roslyn-first exact capture (CIL/PE/PDB-aware for provenance); immutable Golden source; external hardware intent; one public portable HWIR; independent verification; pinned CIRCT backend. Golden is authoritative for functional observations, not automatically cycle accurate. Hardware intent is authoritative only within approved contracts and cannot contradict observable Golden behavior. In the CPU case, ISA bundling/SMT software scheduling is not circuit scheduling.

| Layer | Owns | Must not own |
|---|---|---|
| Capture/admission | Compilation inputs, exact symbols, closure, supported source/profile | Physical architecture or equivalence verdict |
| Behavioral IR | Values, control, state and memory effects, faults, call semantics | Physical registers, ports or cycles unless explicitly constrained |
| Temporal contract | Observations, clocks, transactions, ordering, reset, latency constraints | Algorithmic substitution |
| Scheduled representation | Time assignments, dependencies, storage lifetimes, allocations and binding decisions | Unproved reordering or platform-specific C# semantics |
| Structural HWIR | Modules, connections, explicit state, memory, channels and resolved timing | Reinterpreting Golden or scheduling implicitly |
| CIRCT/target provider | Qualified lowering, mapping, tool receipts | C# admission or independent proof authority |
| Studio/HB | Authoring/consumption/provenance respectively | Alternate compiler, canonical format or qualification authority |

Candidate artifact paths may remain bounded and incomplete. New layers must not change the meaning of existing validated HWIR or imply that a representable concept is admitted. In particular preserve the current canonical domain CircuitWeave/HWIR/canonical/v1 and hwir/v0.1 contract until explicit versioned migration. See [Modules.cs](../../../src/CircuitWeave.HWIR/Modules.cs), [CanonicalHwirCodec.cs](../../../src/CircuitWeave.HWIR/CanonicalHwirCodec.cs), [Whitebook 05](../../whitebook/05_HWIR_Specification.md).

## Decision A1: contract taxonomy and authoring

Resolve intent against captured assembly/project identity, exact symbol and source span/digest; distinguish inherited profile defaults from explicit user choices. Store source, inferred value, rationale, domain and status of every effective parameter. Reject conflicts rather than choosing last writer. Golden must not acquire mandatory annotations, base classes or pause calls. Existing external companions/Bindings/attributes remain authoring channels; do not add an incompatible manifest.

| Class | Meaning | Example |
|---|---|---|
| Semantic requirement | Observable behavior; cannot relax | modulo overflow, memory ordering, fault observation |
| Hard constraint | Required feasible hardware choice | availability latency <= 8, single memory write port |
| Objective | Optimization metric with priority/weights | minimize area under latency bound |
| Preference | Optional choice, report deviation | prefer DSP |
| Inference | Derived result with evidence and scope | max index, safe width, alias set |
| Override | Explicit choice subject to requirements | one multiplier |

Resolution: verify identities and schema → check consistency of semantics → combine hard constraints by intersection → apply approved inference → rank feasible alternatives by objectives and preferences. An override cannot weaken semantic requirements; changing a semantic assumption changes the verification domain and requires explicit acceptance, not an optimizer toggle. Unsatisfiable hard constraints give a typed refusal. Unknown facts stay unknown; inferred defaults that affect semantics need explicit owner confirmation. Safe implementation-only choices can be automatic under an approved policy.

Expose combinational, sequential, pipeline, memory, channel, imported/Golden-derived and external-IP capabilities; do not require a new base class hierarchy. Explicit DSL elaboration remains finite, deterministic and isolated when execution is required. Hybrid behavioral and structural modules share typed ports, effects, clock domains and verification contracts.

## Decision A2: implementation seams

Start with internal immutable C# DTOs in the existing frontend/orchestration owners; publish only projections required for verification and Studio, versioned separately from canonical structural HWIR. Avoid dependency cycles: Contracts defines cross-boundary vocabulary, frontend produces semantic IR without backend dependencies, orchestration chooses schedule, HWIR validates final structure, backend consumes validated structure. A pure independent verifier may inspect outputs but cannot call the same lowering to establish independent behavior. Existing pass planner/executor addresses compiler-pass concurrency, not hardware operation scheduling ([Pass_Planning_LiveHD](../../architecture/Pass_Planning_LiveHD.md)).

Alternatives:
- Direct IOperation→structural graph: retain for exact old profiles as compatibility path; reject as the only architecture because early resource decisions obstruct HLS.
- CIRCT/MLIR as sole public semantic IR: reject initially; couples capture/provenance, versioned consumer and Golden authority to tool versions.
- Three independently public IR formats: defer; introduces compatibility burden. Internal IR and explicit projections first.
- Multiple compilers by profile: reject; shared type/effect system and profile checks, distinct legal transformations only.

## Gate A0

Review A0/A1/A2 and the [existing decision authority](../../whitebook/13_Architecture_Decisions.md). Record accepted/rejected alternatives, owner, scope, compatibility and rollback plan; approve a phase-specific ADR before code. Maintain current scalar canonical bytes, diagnostics and candidate statuses under frozen fixtures. No unsupported schema or implicit tooling. Unknown version or invalid provenance fails closed. Keep existing producer/consumer and P02/P06 authority. Decisions should be promoted to normative Whitebook only after review, not by this roadmap itself.
