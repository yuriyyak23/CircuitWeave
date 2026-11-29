# Phase 03 — Memory, aliasing and effect semantics

Status: **Proposed**. Owner: Frontend semantic analysis + Contracts/HWIR; IP and target providers own implementation choices. M4/M5, CW-INT-06/13. Requires Phase 01 typed effects and Phase 02 temporal semantics.

## Decision M1: finite regions before physical banks

Hardware memory is a finite semantic resource, not a CLR object heap. Use logical regions with explicit element type/layout, extent, addressing units, lifetime, ownership, mutability, initialization, address domain, alias/projection map and observable ordering. Separate logical storage from physical ports, banking and target implementation. A managed array does not imply RAM; a CLR field does not imply a register; object identity, ref semantics, null and bounds behavior cannot disappear. No implicit pointer-to-address mapping or assumed zeroed SRAM.

| Region category | Proposed first support | Admission requirements |
|---|---|---|
| Local value aggregate | finite static fields, nonescaping | exact copy/value semantics |
| Static local scratch / ROM | fixed extent, bounded index, deterministic initialization | bounded lifetime and alias set |
| Persistent state | explicit single-clock ownership | reset/hold/update contract |
| Explicit shared RAM | later single domain, fixed port policy | effects, collisions, arbitration, visibility |
| FIFO/channel buffer | explicit capacity and protocol | Phase 02 token and simultaneous event rules |
| External memory/MMIO | later transaction provider | address map, effects, ordering, response/fault, bounds and protocol |

An allocation is admissible only if finite instances, lifetime and storage are proven; initial slice refuses dynamic allocation, escaping unknown references and recursive heap structures. No general GC, CLR object headers, virtual dispatch or unrestricted memory model.

## Decision M2: conservative alias analysis

Model each access as (region set, index/range, width/mask, guard, read/write kind, order, origin, fault). Determine region provenance through arguments, field paths and bounded refs, propagate may-alias sets via CFG/calls/merges to fixed point. Use no-alias/must-alias/may-alias/unknown; only prove no-alias from sound disjoint region/index facts, not variable names or distinct parameters. Interprocedural summaries include returned aliases, read/write footprints, escapes and fault potential. Affine range analysis, constant propagation and bounded SMT can refine overlap; an inconclusive solver is unknown, not disjoint.

Construct RAW, WAR, WAW edges on possibly overlapping accesses with source order and loop iteration distance. RAR may reorder only if neither access is volatile, MMIO, faulting or otherwise observable. Unknown alias with finite conservative bound serializes if representable and permitted; otherwise refuse. Do not move a read past a potentially trapping index check or store across a guarded branch without proof. Speculative prefetch is not generally legal for MMIO.

Example: given two ref uint parameters x and y, write x then read y. When both point to the same location, the read must observe the write. The physical implementation must support forwarding/serialization or reject a contract excluding alias unless that precondition is established for the admitted domain. Similar tests are required for overlapping slices, copied aggregates and in/out/ref distinctions.

## Decision M3: logical memory contract

Each memory declares:
- width, depth and address range; index units, alignment, masks/partial write, signedness and layout;
- initial image/hash or explicitly uninitialized region (two-state profiles refuse reads before defined value); reset policy independent of power-up and provider capability;
- read/write acceptance, availability/commit timing, outstanding requests and response ordering;
- number and direction of logical ports; whether same-address read/write returns old/new/held/undefined data; write/write priority or exclusion, read/read policy;
- ownership, access ordering and visibility across processes, arbitration/fairness and clock domain;
- out-of-bounds/null/overflow policy: prove unreachable or exact supported fault, never modulo address truncation silently.

Old-data/new-data/no-change are distinct collision behaviors. Undefined output cannot be silently coerced to zero or used as arbitrary deterministic Golden result. For simultaneous writers, prove mutual exclusion, define priority in contract or refuse; do not select priority by lexical name. Read/write collision under C# sequential semantics may need explicit bypass regardless of RAM primitive default.

## Physical mapping (after legality)

1. Compute live regions, bounded extents and access conflict graph.
2. Derive port demand from candidate schedule, including overlapping iterations and read/write occupancy; feed infeasibility back into scheduling.
3. Evaluate register array, ROM, FPGA BRAM/DSP-adjacent memory, ASIC SRAM macro or external wrapper via pinned capability and timing models. Split logical ports and physical port binding.
4. For banking, prove mapping injectivity over live logical addresses or correct alias-preserving encoding; e.g. bank=i mod B, row=floor(i/B), then prove access conflicts over all admitted iterations. Distinct indices need not select distinct banks. Partitioning/replication must preserve writes, ordering and coherence.
5. Add forwarding, arbitration or stalls only if the memory/temporal contract permits; record added latency and reverify schedule. For replicated read-only ROM use identical initialization; replication of mutable arrays requires an explicit coherence contract.
6. Materialize explicit memory contract in structural HWIR or refuse when not representable by accepted schema/profile. A provider may map to a macro only with matched port, reset, collision, latency and independent evidence.

A target-independent logical memory contract survives FPGA→ASIC migration; target macro choice and PPA are separate. OpenRAM is a research candidate, not a semantic authority. Target memory delay/clock period are not inferred from source.

## Acceptance M

Start with tiny finite arrays and exhaustive address/value domains; compare independent C# and logical memory trace. Fixtures: zero/last/out-of-range indices, read-before-write, same/different address, overlapping refs, masked writes, reset policy, two-port collision old/new/hold, bank conflict, FIFO full/empty, register-file bypass. Negative tests: unbounded allocation, unknown escaping alias, unsupported collision, incompatible macro timing, uninitialized read. Mutation: remove WAR edge, change bank function, drop forwarding, alter read latency/reset; detect through checker/reference/RTL verification. For a future physical provider additionally verify exact macro behavioral model, constraints and synthesized implementation within stated scope. A successful mapping is not proof of memory semantics.
