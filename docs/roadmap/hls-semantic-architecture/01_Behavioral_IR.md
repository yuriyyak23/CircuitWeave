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
