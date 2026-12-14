# Phase 01 — Behavioral IR and Roslyn semantic lowering

Status: **Proposed**. Owner: Frontend.Roslyn + Contracts. Dependencies: Phase 00 and exact captured project admission. Maps to M1/M2 and CW-INT-06. Existing [BoundedRoslynHardwareFrontend.cs](../../../src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs) admits hwp-scalar-v1 with a narrow IOperation lowering; do not delete it to establish a broader claim.

The 2026-12-11 external architecture review is advisory input mapped to this existing proposal in the [Core section crosswalk](../unified-refactoring/08_SEMANTIC_SLICES.md#review-sections--existing-roadmap-locations). Its proposed operation catalog, generic control-flow coverage and acceptance gates do not change B1 status or approve production admission.

## Decision B1: explicit computation before hardware realization

Use an immutable, typed function/region CFG in SSA with explicit effects, not syntax patterns or a Verilog object model. Roslyn IOperation provides resolved operations, conversions and symbols; ControlFlowGraph provides executable blocks and branches, not a complete hardware SSA or proof. Build SSA using dominators, dominance frontiers or sealed blocks; include flow captures, edge predicates, merge/block arguments and effect threading. Preserve normal/exceptional paths and source origins.

Proposed logical vocabulary (not DTO names or schema):
- Module/function identity: exact captured symbol, specialization key, entry/exit, arguments/results, owned call graph, finite parameter values.
- Basic block: stable ID, typed block arguments, ordered operations, terminator (branch, conditional, return, explicit fault); no implicit fallthrough.
- Value: bit width, semantic signedness, CLR/source type, representation type and origin; aggregates have explicit fields/layout where admitted. No implicit host-size or endian inference.
- Operation: a typed operation family with operands/results, width, signedness, conversion and overflow rules, guard, source origins, effects, possible faults and profile. A proposed semantics registry defines the required fields, legal combinations, interpreter behavior and supported materialization for each family. Unsupported or incomplete combinations receive a typed refusal at the applicable boundary.
- Region/effect: read/write/allocate (bounded), state access, I/O/channel, external call/fault; region identity and ordering tokens/edges for potentially aliasing and observable effects. Pure operations have no hidden memory or fault effects.
- Loop: natural loop header/latch/exits, induction and recurrence facts, bound evidence; retain CFG semantics even when recognizing structured loops. Irreducible or unbounded loops initially refuse.
- Call: statically resolved owned target or approved IP/intrinsic contract, argument order and effect/fault summary; recursion/virtual dispatch initially refused unless a later bounded specialization is proven.

## Current implementation evidence · 2026-12-11

The internal `src/CircuitWeave.Frontend.Roslyn/Behavioral/` experiment is narrower than this phase proposal. Its `RoslynBehavioralScalarBuilder` currently constructs a single-block, in-memory scalar instruction sequence from one Roslyn method symbol. It handles selected pure scalar operations, argument ordinals, local aliases/reassignments, eager typed `Select` expressions and built-in unchecked integral conversions. A `Convert` node identifies source and target scalar types and records `SignExtend`, `ZeroExtend`, `Truncate` or same-width `Reinterpret`. The validator cross-checks CLR scalar names against canonical widths/signedness/Boolean shape and checks conversion metadata against the actual operand/result types. The fixture's BIR conversion evaluator agreed with direct C# runtime conversions on signed/unsigned boundary vectors; checked narrowing and forged type/conversion metadata were refused. A fixture-only three-shape corpus also found parity for selected pure int32 ternary/local-alias forms, using exact Roslyn symbols and independent compiled-C# oracles; this is evaluator/source-shape diagnostic evidence, not a production lowering route.

**Historical assignment-join CFG checkpoint r2 · 2026-12-11.** A separate nonserialized `BehavioralScalarControlFlowFunction` model and validator added a diagnostic Roslyn CFG adapter for one conditional, two assignment arms, and one join. The straight-line builder and CFG builder shared the internal `BehavioralScalarExpressionLowerer`. Two independently pinned source shapes (`27eb70e83dc516b53931110ad50767b149cdb4541ab7adaf960641f43f331dbc` and `3fddae3fe7fafba1ca66ca70cc9d4c0b190fe3ee9e52973f31bee730fd38e961`) were compared against compiled C# oracles over all 131,072 `bool × byte × byte` inputs. The r2 refusal corpus included effect/fault/short-circuit refusals. Its frozen SDK `11.0.101` Release log is 1,468 B / SHA-256 `799EE6B29441FA4589E95FA028B945E2494150079F69CA94F1081DFA673679BB` ([log](../../../TempEnv/bir-ifjoin-r2-final/run.log)). This was limited to the assignment-join profile and is retained as historical evidence; the r3 diagnostic extension below supersedes only that CFG capability description. `SemanticTextSha256` hashes decoded/re-encoded Roslyn text, not raw captured bytes.

**Diagnostic branch-return DAG and lazy short-circuit follow-up r3 · 2026-12-11.** The nonserialized CFG adapter now also accepts bounded pure direct-return DAGs, including short-circuit AND/OR expressed as separate Roslyn branch edges. Its Release fixture on SDK `11.0.101` exited 0; the [run-scoped Core STATUS entry](../../current/STATUS-archive-2026-12-14.md#behavioralprototype-branch-return-dag-and-lazy-short-circuit-r3--2026-12-11--diagnosticonlynotadmitted) records the exact log (2,190 B / SHA-256 `333b2dd414961f1670b2fd3b488a5f8cd759a8e21ac36fc05592f94d2e60ee54`), direct-return source pins (`235db3bcb350586a0de076b64a381568bd0a73c3025db984a9765179e706c063`, `e49cc31f34347d75d0b183016ca1e4a30375004888e44a19ee409aad25f7cb0a`), short-circuit fixture pin (`549a7b3437f50ec9303a1b99634be490d2631012c201f488d02769f3c5498a30`), and refusal-corpus pin (`ea058b340ed447e772ccefa252a8b7261ad5e70ecdaa024292e1320c5efb0dbc`). Independent compiled C# oracles matched AND and OR for all 131,072 `bool × byte × byte` inputs each. Call/effect/fault cases refuse, and edge, cycle, reachability, predecessor, type, metadata, and return-shape mutations are covered. This remains `DiagnosticOnly/NotAdmitted`: it is not general CFG/SSA or production admission, does not alter the flat builder's `BIR0005` statement-`if` refusal, and establishes no canonical HWIR, RTL, source provenance, or S1/U4 completion.

**Nested pure direct-return DAG composition · 2026-12-11 · DiagnosticOnly/NotAdmitted.** A follow-up fixture exercised two nested predicates and three terminal return leaves through the same bounded DAG builder. The exact embedded source shape in `Program.cs` is pinned at SHA-256 `a1a906a3ce18c7b758b4ee991d78c1282f911184bb235b4288cd162b4ca15cac`; an independently compiled C# oracle matched the entire 131,072-value `bool × byte × byte` domain. Predicate `>`→`>=` and selected-leaf XOR `0x55`→`0x54` mutations were detected, and the existing refusal, graph mutation, budget, and cancellation gates reran. The [run-scoped result](../../current/STATUS-archive-2026-12-14.md#behavioralprototype-nested-direct-return-dag-r1--2026-12-11--diagnosticonlynotadmitted) pins the results JSON (2,965 B / SHA-256 `a123e260a6436b60a16d0f4d5f0d8b60730b8b5ede82a2dfdd594739c41e3252`) and SDK `11.0.101` Release log (2,376 B / `7adbb67dd035186d6ac42628af478cc29612b8c7ec889081e81f98bb1e0974aa`, exit 0). This adds one composed diagnostic shape only: no general CFG/SSA, production admission, CandidateOnly qualification, public IR, canonical HWIR, RTL, raw-source provenance, or S1/U4 closure is established; `SemanticTextSha256` is still not a raw-byte digest.

**Latest bounded assignment/reassignment diagnostic · 2026-12-11.** The nonserialized CFG prototype accepts ordered assignments in each fixed-diamond arm with separate current-SSA maps, caps at 16 arm operations and 8 return-live merge values, and validates that merges reach the return. The final SDK `11.0.101` Release fixture accepted 8 and refused 9, detected an observable stale-SSA-input mutation, and matched four pinned two-local source forms against C# oracles over 131,072 `bool × sbyte × sbyte` vectors. See [run-scoped Core STATUS](../../current/STATUS-archive-2026-12-14.md#s1-assignmentreassignment-follow-up-verification--2026-12-11--diagnosticonlynotadmitted) and the [fixture record](../../../tests/CircuitWeave.CWINT06.BehavioralPrototype/README.md#follow-up-verification--2026-12-11). This remains `DiagnosticOnly/NotAdmitted`; it is not general CFG/SSA or production admission.

The Behavioral IR work remains `DiagnosticOnly/NotAdmitted`, with no production admission/call site. The diagnostic CFG experiments cover bounded direct-return DAGs, fixed assignment joins, and a bounded generic acyclic pure-scalar CFG builder that carries current local values between blocks and creates predecessor-keyed block arguments at joins. The latest generic run compared two equivalent assignment-branch forms over 262,144 inputs each and two branch-local early-return forms over 131,072 inputs each against independent compiled-C# oracles; it also exercised stale-SSA, predecessor identity/type/key, reachability, cycle, source-loop, effect, budget and cancellation refusals. Exact receipts, byte pins and run scope are in [Core STATUS](../../current/STATUS-archive-2026-12-14.md#bounded-generic-assignment-cfg-diagnostic--2026-12-11--diagnosticonlynotadmitted) and the [evidence archive](../unified-refactoring/08_SEMANTIC_SLICES_EVIDENCE_ARCHIVE_2026-12-11.md).

These are diagnostic-only, bounded profiles. They do not establish general CFG/SSA, production admission, public Behavioral IR, general conversion semantics, hardware legality, canonical HWIR, RTL or source provenance. Calls/effects/faulting operations, source loops and unsupported CFG/expression shapes still refuse. The straight-line builder still rejects statement-level CFG with `BIR0005`, loops, state/memory effects, checked operations, overloaded operators and unsupported conversions; eager `Select` itself does not provide short-circuit semantics. In particular, `SemanticTextSha256` hashes Roslyn decoded text re-encoded as UTF-8, not captured raw source bytes. This evidence does not close Phase 01 or S1; the phase remains **Proposed**, with no public IR or wire contract introduced. See the [fixture scope and checks](../../../tests/CircuitWeave.CWINT06.BehavioralPrototype/README.md).

Validation: unique IDs; typed operands; dominance and predecessor arity; all reachable paths terminate/meet the admitted bounded execution model; no unresolved symbol/effect/width; bounded graph and expansion; exact source mapping; effect dependencies cover ordered accesses and exceptions. Validate after every transformation. Unknown is not zero or pure.

## Lowering procedure

1. Reconstruct the exact Roslyn compilation from captured sources, metadata, defines, options and generator observations. Never compile arbitrary project code inside Studio.
2. Validate selected roots and closure; reject dynamic dispatch, reflection, unsupported library methods and unresolved body ownership. CIL provenance corroborates capture but does not substitute for source semantics.
3. Normalize IOperation including implicit conversions, evaluation order and short circuit; derive CFG, then form value SSA and memory/effect order separately. Resolve calls/specializations under explicit depth/size budgets.
4. Encode full source arithmetic semantics first (promotions, wrap/trap, signed comparisons, sign/zero extension, shifts). Width narrowing only with proof or accepted explicit domain; no loss of high bits merely because FPGA resources are scarce.
5. Construct loops and branch facts; derive alias and effects per [Phase 03](03_Memory_and_Alias_Model.md). Do not infer clocks from loop counts or statements.
6. Emit validated behavioral candidate and admission report; refusal has exact source span, unsupported operation, profile and reason. Pass pure value/control optimizations only when effects and faults preserved.

## Examples (illustrative IR, not executable syntax)

    uint F(uint a, uint b, bool choose)
      => choose ? unchecked(a + b) : unchecked(a - b);

    entry(a:u32,b:u32,choose:i1):
      branch choose, plus, minus
    plus:  p = add.wrap.u32 a,b; jump join(p)
    minus: m = sub.wrap.u32 a,b; jump join(m)
    join(r:u32): return r

For pure operations, later lowering may speculate both branches and use a mux. For a branch containing checked overflow, a memory store, or division by zero, evaluating both unconditionally can change observable behavior; preserve guard and fault order unless proved safe.

    a = b; b = a;

For sequential C# assignments to state, the second read observes the first write when aliasing; SSA/effects must retain this. Only a separately defined snapshot/commit contract can implement a simultaneous swap. An assignment is not automatically a physical register update.

## Language semantic profile ladder

| Proposed slice (not approved profile ID) | Admit after tests | Refuse until separate work |
|---|---|---|
| B0 compatibility | existing bounded scalar subset exactly | anything outside existing profile |
| B1 pure CFG | typed locals, if/else, bounded pure calls, merges | effects, unsupported faults |
| B2 finite loops/aggregates | statically proven bounded iteration, static value aggregates and specialization | heap, unbounded recursion, unresolved dynamic dispatch |
| B3 state/memory effects | explicit region and temporal contracts; bounded refs | unbounded alias sets, unsupported exception effects, runtime concurrency |
| B4 transaction/control | explicit channels, long operations and bounded dynamic control | arbitrary CLR thread/lock/async semantics |

For signed division/remainder, checked conversion, null, out-of-range indices and shift masking, specify precise C# version/compilation semantics and legal input domain; if a fault is possible and unmodelled, refuse. For uint/int shift counts C# masks to 5 bits; for ulong/long to 6 bits. Signed division min/-1 needs explicit handling, not an unchecked wrap assumption. No silently ignored throw. Unsupported operations inside genuinely unreachable branches may be removed only after a sound reachability proof and recorded scope; otherwise refuse.

## Independent acceptance B

Golden fixture uses ordinary C#, not the lowered evaluator. Compare independent execution of the behavioral IR against captured Golden for the agreed domain. Test alternate names and source shapes, overloaded symbols, branch merges/short circuit, signed and unsigned boundaries, width/checked changes, guarded fault and effect order, loop recurrence, zero iterations, unsupported calls, stale captures, malformed IR, cancellation and resource exhaustion. Mutate a branch, extension, shift mask or effect edge; the validator or independent reference comparison must reject or expose a counterexample.

Preserve source identities across merge/split/fold through many-to-many lineage; never fabricate spans for synthesized operations. A successful behavioral gate does not validate a schedule or RTL.
