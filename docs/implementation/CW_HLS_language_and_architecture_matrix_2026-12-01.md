# C# HLS language and architecture decision matrix

**Current source boundary · 2026-12-04:** This page describes implemented frontend shapes and refusal boundaries; it is not evidence that a complete 8080 project is captured or qualified. The current source revision and runtime/candidate pins are in [Core STATUS](../current/STATUS.md) and the [runtime handoff](../csharp-hls-runtime-bundle.md). Detailed per-run hashes belong in their receipts rather than this language reference.

## Bounded frontend admission

The frontend walks Roslyn `IOperation` for an exact, pinned compilation. Source declaration inventory and successful project capture do not imply that a method is admitted or lowered.

| Area | Admitted shape | Refusal boundary |
|---|---|---|
| Scalar types | `bool`, signed/unsigned 8-, 16-, 32- and 64-bit integers, and `char`, where the selected operation supports that type. | No general aggregate, array, pointer, nullable, reference, object-state or runtime-layout lowering. |
| Methods and calls | Owned scalar methods and source-owned static, nonvirtual, nongeneric calls. Bounded call graph: at most 16 active methods; recursion refused. | External/unresolved, instance, virtual, generic, extern, ambiguous or non-scalar calls. Source and graph ownership must be pinned. |
| Bodies and locals | Straight-line blocks, initialized scalar locals without reassignment, scalar return; supported expression-bodied returns. | Loops, general assignment, exceptions, side effects, uninitialized locals, post-return statements and unsupported control flow. |
| Branches | Scalar conditional expressions and direct `if/else` return trees up to depth five; switch expressions with 1–4 distinct integral constant arms plus discard, no guards. | Deeper or non-returning branches, missing `else`, guarded/nonconstant/duplicate patterns, or mismatched result types. Conditional depth and switch shape have bounded diagnostics. |
| Arithmetic and conversion | Built-in unchecked same-type add/subtract/multiply and bitwise `and/or/xor`; same-type comparisons; width-preserving unary operations; primitive conversions with explicit width/sign rules. | Checked arithmetic/conversion, user operators, implicit width-changing arithmetic and unmodeled faults/overflow. |
| Shifts | Built-in exact-width 32/64-bit shifts with an `int` count and C# low-five/low-six count masking. Signed arithmetic and unsigned logical shifts use explicit HWIR operations. Signed `int`/`long` `>>>` preserves result type and lowers to logical shift. | Other widths/counts, unsigned `>>>`, user-defined shifts, or shapes without a matching HWIR contract. |
| Expressions and size | Scalar parameters, locals, literals, parentheses, admitted conversions, comparisons, muxes, bounded calls and compile-time scalar constants; 64-node lowering budget. | Runtime fields/properties, delegates, allocation, I/O, reflection, locks, exceptions, async, iterators and unknown operations; node/depth limits refuse. |

Primitive type recognition is broader than operation admission. The concrete predicates in `RoslynScalarEffectPreflight` and lowering rules in `BoundedRoslynHardwareFrontend` are authoritative.

## Canonical HWIR and decisions

Keep canonical `hwir/v0.1` and its byte digest domain unchanged. Existing support covers bounded two-state scalar combinational operations, muxes, acyclic hierarchy and a narrow synchronous register profile with explicit rising clock, reset/initial-state contract, latency 1 and II 1. Combinational modules reject clocks, resets and registers. Memory nodes fail closed because address, ports, latency, collision and alias rules are not admitted. Canonical encoding proves byte identity, not semantic admission or equivalence.

| Decision | Current rule | Gate before expansion |
|---|---|---|
| [ADR-0020](../adr/ADR-0020-bounded-state-memory-timing-admission.md) — state/memory/timing | Keep implicit C# state/effects and memory accesses refused. Do not infer registers from fields or CPU state from method names. | Define state ownership, transition boundary, initialization/reset, event ordering, memory ports/aliasing and cycle/timing behavior; version the request/IR/compatibility contract and independent tests. |
| [ADR-0021](../adr/ADR-0021-immutable-combinational-rom-lookup.md) — immutable ROM | Accepts only an architectural direction for a distinct future inline-ROM profile on `hwir/v0.2`. No implementation or v0.1 change is authorized. | Meet the versioned intent, source-evidence, codec/backend/Studio compatibility and v0.1 golden-byte regression gates in the [ROM specification](CW_HLS_rom_lookup_v0.2_contract_spec_2026-12-04.md). |
| [ADR-0022](../adr/ADR-0022-imported-msbuild-edge-effects.md) — imported MSBuild effects | Import-edge behavior needs explicit, pinned effects and ordering. | Preserve source/SDK closure, conditions, selectors, metadata precedence and per-node globals through approved capture and request schemas. |

The M0 capture/import blocker precedes new 8080 lowering. See the [current progress/gates](CW_HLS_Progress_and_Gaps_2026-11-29.md) and the [M2 transition study](CW_HLS_M2_transition_semantics_study_2026-12-03.md). Those studies record research; they do not amend canonical HWIR.

## 8080 scalar applicability

| Method shape | C# operation semantics | Boundary |
|---|---|---|
| `GetLow(int)` | Signed `Int32`, bitwise mask `0xff`, unchecked in-range conversion to `byte`. | Scalar candidate; intent latency 0 / II 1 is not an approved timing contract. |
| `GetLow(ushort)` | `UInt16` promotes to signed `Int32` for masking; result lies in 0–255 before conversion to `byte`. | Same timing/qualification boundary. |
| `GetHigh(int)` | Signed arithmetic right shift by 8, mask `0xff`, in-range conversion to `byte`. | Finite-domain evidence is tied to exact source/HWIR/RTL bytes; `Source→RTL` stays `Unmapped` unless attached evidence covers that exact publication. |
| `GetHigh(ushort)` | Unsigned `UInt16` zero-extends to `Int32`, then shifts/masks and converts to `byte`. | Same exact-byte and intent boundary. |
| `GetValue(byte, byte)` | Each `byte` promotes to `Int32`; shift/OR yields 0–65,535 before conversion to `ushort`. | Same exact-byte and intent boundary. |
| `GetParity(byte)` | Reads `static byte[] ParityTable`. | Refused `HWR0407`: CLR array mutability does not establish immutable hardware ROM intent. ADR-0021 is a future direction only. |
| `Increment` / `Decrement`, `Ops`, `Cpu`, memory helpers | Mutate registers/flags, dispatch methods, read/write memory and control flow. | Outside current scalar profile; require approved state, memory, effects and timing semantics. |

These helpers have narrow historical candidate evidence. The latest host-refresh route replay remains a retained-capture `CandidateOnly` result; see [Core STATUS](../current/STATUS.md) for its exact request/capture/profile pins, validation and explicit `NotRun` / `NotEstablished` scopes. It does not establish complete project closure, CPU-wide support, target qualification or signoff. Golden source files remain read-only.

## Research-only expansion gates

The following are proposed research checks, not implementation authorization. Preserve `hwir/v0.1`, existing request/receipt compatibility and current refusal behavior until a separately reviewed decision approves any semantic or versioned contract change. The [M2 transition study](CW_HLS_M2_transition_semantics_study_2026-12-03.md) contains detailed captured behavior and evidence limits for stateful and memory examples.

| Range | Invariant and compatibility constraint | Decisive refusal | Measurable verification gate |
|---|---|---|---|
| M2 state | Every state bit has explicit owner, width, initialization and step boundary. Existing scalar/clocked profiles and `hwir/v0.1` bytes retain their current meaning under [ADR-0020](../adr/ADR-0020-bounded-state-memory-timing-admission.md). | Refuse ambiguous ownership, reset precedence, ordered writes, exceptions or effects. | Pin exact source bytes and compiler profile, compare every bounded transition case with an independent model, and require a mutated transition to produce a counterexample before a separate ADR. |
| M3 scheduling | A schedule defines cycle-visible inputs/outputs and latency/II; existing scalar and one-cycle profile contracts remain unchanged. The P09 dependency-wave planner is not a hardware scheduler. See the [M3 schedule semantics study](CW_HLS_M3_schedule_semantics_study_2026-12-05.md). | Refuse an infeasible constraint set or any claimed cycle correspondence without an executable trace relation. | Repeat schedule construction and compare schedule digests, then compare exact-cycle traces over the declared domain and exercise one infeasible schedule. |
| M4 memory | Each memory access has explicit address, result, latency, ports, ownership and collision rules; current array and memory refusals remain in force. | Refuse unknown addresses, aliases, simultaneous accesses, initialization or read-during-write cases outside the declared model. | Sweep the bounded address/data domain, test alias and collision boundaries, and show that wrong-address and wrong-collision mutants fail against an independent oracle. |
| M10 optimization | Each pass binds exact profile, version, options and input/output identities. [ADR-0017](../adr/ADR-0017.md) accepts deterministic planning while pass execution and changed outputs remain separately gated. | Refuse changed canonical output without independent pass-equivalence authority, regardless of replay or cache hit. | Bind a pass journal to canonical input/output digests and require an independent equivalence receipt plus a mutation counterexample before any accepted-path promotion. See [CW-INT-07](CW_INT_07_Deterministic_Optimization_PreEmission.md). |
| M11 caching | Keep P09 module-pass and EXT16 candidate caches in separate identity domains; any future producer cache must bind every source, graph, generator, compiler, tool, target and intent input. Legacy digests and profile identities keep their existing domains. See the [M11 cache semantics study](CW_HLS_M11_cache_semantics_study_2026-12-05.md). | Refuse stale, corrupt, incomplete or cross-profile entries and any cache hit that bypasses a validation stage. | Show byte-identical cold/warm outputs, then mutate each key input, corrupt an entry and race concurrent requests. Every invalid entry must miss or refuse without publishing partial output. |
| M12 composition | Each component declares versioned capabilities and evidence scope; composition computes only the compatible intersection and does not strengthen a child qualification or redefine Core semantics in Studio. See the [M12 capability composition study](CW_HLS_M12_capability_composition_study_2026-12-05.md). | Refuse missing or incompatible capability/evidence, including any composition that would promote `CandidateOnly` or `Unmapped`. | Compose a bounded positive fixture, then remove a required capability and alter an evidence pin. The loader must accept only the exact compatible candidate and reject both mutations. |
| M13 ABI/CIL | Any proposed ABI layout and CIL mapping must state type, width, calling and memory semantics while preserving the existing Roslyn/HWIR path and canonical compatibility. | Refuse unsupported instructions, calling convention, layout or effects before emitting a candidate. | Pin compiler/source identity and compare an independent bounded prototype against the existing route across its declared opcode/ABI domain, with an unsupported-opcode refusal and evidence-backed justification for a separate ADR. |
| M14 providers | Each provider lane binds executable/version, license, OS, inputs/outputs, isolation, budgets, cancellation and evidence authority. [ADR-0016](../adr/ADR-0016.md) remains proposed and does not qualify every provider. | Refuse any identity or policy mismatch, resource breach, timeout, incomplete output or unsupported evidence claim. | Run a pinned positive and negative fixture, verify output hashes and resource limits, exercise cancellation/timeout cleanup, and repeat in the declared environment before approving that provider lane. |

M2–M4 and M10–M14 remain research tracks under the proposed [M0–M14 roadmap](../roadmap/circuitweave/EXTERNAL_REVIEW_MODERNIZATION_2026-11-29.md). This table creates no wire format, changes no ADR status and authorizes no implementation.

## Source references

- `src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs`
- `src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs`
- `src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs`
- [Source→HWIR→RTL lineage evidence contract](CW_HLS_source_to_rtl_lineage_contract_2026-12-03.md)
