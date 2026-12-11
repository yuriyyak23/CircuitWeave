# Phase 01 — Behavioral IR and Roslyn semantic lowering

Status: **Proposed**. Owner: Frontend.Roslyn + Contracts. Dependencies: Phase 00 and exact captured project admission. Maps to M1/M2 and CW-INT-06. Existing [BoundedRoslynHardwareFrontend.cs](../../../src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs) admits hwp-scalar-v1 with a narrow IOperation lowering; do not delete it to establish a broader claim.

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

A separate nonserialized `BehavioralScalarControlFlowFunction` model and validator now have a diagnostic Roslyn CFG adapter for exactly one conditional, two assignment arms, and one join. The straight-line builder and this CFG builder delegate their supported pure scalar expression lowering to the shared internal `BehavioralScalarExpressionLowerer`, reducing semantic opcode drift between these diagnostic paths without broadening either supported profile. The CFG function retains `ExactSymbol`, a semantic-text SHA-256 digest and parameter types; validation checks the digest's lowercase SHA-256 shape and requires every argument ordinal to be in range and unique, match its declared parameter slot type, and appear only in the entry block. Negative mutations cover malformed digest, negative/out-of-range/duplicate ordinals, type mismatch and non-entry placement. The CFG adapter lowers two independently pinned raw-source shapes (`27eb70e83dc516b53931110ad50767b149cdb4541ab7adaf960641f43f331dbc` and `3fddae3fe7fafba1ca66ca70cc9d4c0b190fe3ee9e52973f31bee730fd38e961`) with equivalent assignment-join behavior into a typed block argument with explicit predecessor values. Each was compared against an independently compiled C# oracle for all 131,072 `bool × byte × byte` inputs. The validator requires exact null/non-null terminator payloads, unique merge identity, valid argument ordinals, and consistent constant/conversion metadata. The fixture checks edge/predecessor/type/identity/metadata/signature mutations, effect/fault/short-circuit refusals (corpus SHA-256 `d915c876ddfd1f4d5dad700ae0da0079b3387fde8a4d923ec3aae46282eda3e9`), budget and cancellation. The frozen Release run on SDK `11.0.101` exited 0; [run log](../../../TempEnv/bir-ifjoin-r2-final/run.log) is 1,468 B / SHA-256 `799EE6B29441FA4589E95FA028B945E2494150079F69CA94F1081DFA673679BB`. `SemanticTextSha256` is only a digest of decoded/re-encoded Roslyn text, not raw-byte provenance. This remains a tightly bounded diagnostic-only implementation: no general CFG/SSA, production admission or S1 closure. The existing straight-line builder still returns `BIR0005` for statement-level `if`; the new dedicated control-flow builder does not change public or production routes. See the [fixture README](../../../tests/CircuitWeave.CWINT06.BehavioralPrototype/README.md) for scope and exact pins.

The Behavioral IR work remains `DiagnosticOnly/NotAdmitted`, with no production admission/call site. The control-flow builder accepts only the pinned single-condition assignment-join shapes and refuses calls, effect/fault-sensitive or short-circuit cases, excess graph/instruction budgets, cancellation, and unsupported CFG/expression shapes. The straight-line builder still rejects statement-level CFG, loops, state/memory effects, checked operations, overloaded operators, and unsupported conversions; eager `Select` does not provide short-circuit semantics. These experiments do not establish general CFG/SSA, general conversion semantics, hardware legality, canonical HWIR, RTL or source provenance. In particular, `SemanticTextSha256` hashes Roslyn decoded text re-encoded as UTF-8, not captured raw source bytes. This evidence does not close Phase 01 or S1; the phase remains **Proposed**, with no public IR or wire contract introduced. See the [fixture scope and checks](../../../tests/CircuitWeave.CWINT06.BehavioralPrototype/README.md).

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
