# LiveHD-informed pass scheduling without replacing CircuitWeave

Current qualification note (2026-11-26): [planner](../../src/CircuitWeave.Orchestration/HardwarePassPlanning.cs) produces logical ordering; [DeterministicHardwarePassExecutor.RunAsync](../../src/CircuitWeave.Orchestration/PassExecution/DeterministicHardwarePassExecutor.cs) is a separate bounded implementation with declared effects and execution journal. The original design below is retained; future-contract wording is historical where implementation now exists. Declared effects are not equivalence; arbitrary host Describe(), external tools and unrestricted concurrency are not guaranteed deterministic. Execution tests and cache/ordering parity NOT RUN in this review.

Reference: Wang et al., **A Multi-threaded Fast Hardware Compiler for HDLs**, ACM CC 2023, DOI [10.1145/3578360.3580254](https://doi.org/10.1145/3578360.3580254), especially §§3.2, 4.1–4.2, Figure 2 and Table 1. The authors distinguish **HIR** (source-friendly, preserving structured control flow) from **LIR** (lower-level hardware graph), and **fully parallel** from **bottom-up dependency-aware** module passes. They also group locality-sensitive transformations. Their reported performance was measured on their own benchmarks/hardware in 2023 and must not be assigned to CircuitWeave.

## Scope of adoption

1. **Keep one public portable HWIR**, not a LiveHD LGraph fork. Introduce an internal **Frontend Behavioral IR** for Roslyn typed CFG/SSA/effects when needed, then lower explicitly into existing HWIR. CIRCT remains the backend.
2. Module hierarchy forms a compile-time **dependency graph**. A module **definition** is compiled once even if instantiated multiple times, while instance-specific parameter specializations require distinct canonical keys. Source/HWIR/backend hashes must include those specializations.
3. **FullyParallel:** only module-local transforms that do not read child results and do not mutate shared state. Their waves list all modules in stable sorted order.
4. **BottomUp:** module interface/port resolution, child-dependent bitwidth/parameter contracts, IP wrappers, and any pass requiring child results. Run leaf modules first, parents after all children finish.
5. **Serial:** passes with shared mutation, global catalogs or other proven serial requirements. In the long term, minimize such passes using immutable outputs and deterministic reducers.
6. Fail closed on unknown internal module references, cycles and unsafe pass declarations. An external IP reference may be *planned* if explicitly identified, but must later pass the independent IP compatibility/evidence gate.
7. Do **not** copy LiveHD's dynamic inferred uInp/uOut solution wholesale: CircuitWeave's v0.2 model requires explicit/verified port interfaces; dynamic inference is an optional frontend feature with its own admission proof, never a way around an unknown hardware contract.

## Current concrete implementation

`DeterministicHardwarePassPlanner` in `CircuitWeave.Orchestration` builds immutable, lexically ordered **waves** from the HWIR module graph. It compiles **nothing**, runs no Task.Run or process, mutates no HWIR and proves no semantic effects. All passes remain serially ordered by the caller's descriptor sequence; inside a wave an executor may later run independent modules concurrently.

Graph input: module definition IDs, `HwModule.Instances` and/or `HwInstanceNode` in `Nodes`. Duplicates with inconsistent module reference/IP identity refuse; one module definition is scheduled once. A cycle or unbound non-IP child refuses.

## Future contract (not implemented)

- Introduce immutable `FrontendBehavioralModule` carrying typed CFG/SSA, effects and source spans; do not couple portable HWIR to Roslyn.
- Specialization identity: module ID + value parameters + target-dependent contract digest + version, not raw object identity.
- Pass execution service with bounded concurrency, cancellation, waves barrier, deterministic reducer, read-only inputs and per-module cache digest.
- Pure pass grouped fusion **only** after profiling and independent equivalence tests, not on speculative performance claims.
- Dependency-sensitive invalidation: changing a leaf only invalidates the leaf and affected parents, with source/contract/target/toolchain/evidence digests.
- Repeatability test: same graph/pass definitions under varying task completion order yields byte-identical canonical HWIR/MLIR/SV and evidence scope.
- Benchmark before enabling parallel execution; avoid assuming CIRCT/LLVM and LiveHD pass properties are identical.

## Example

```
    top
   /   \
 left  right
   \
    leaf

FullyParallel: [leaf, left, right, top]
BottomUp:      [leaf, right] → [left] → [top]
Serial:        [leaf] → [left] → [right] → [top]
```

Port knowledge and memory/clock semantics remain independently validated; the plan is not an acceptance certificate.
