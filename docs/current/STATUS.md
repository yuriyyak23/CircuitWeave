# Current CircuitWeave status — 2026-11-26

Static review of tracked GitHub objects, not an executed clean checkout. This register supersedes unqualified status summaries, not approved contracts. Original full Whitebook parity remains UNVERIFIED_MISSING_SOURCE.

| Repository | Reviewed master SHA |
|---|---|
| CircuitWeave | `66ffa4af96c3a8dbb1fb65f8cb8b31b1c3acae2c` |
| HardwareBridge | [8749de2c1c5cefbae82c22ab7d418f57d640bd71](https://github.com/yuriyyak23/HybridCPU-Compilers/commit/8749de2c1c5cefbae82c22ab7d418f57d640bd71) |
| Golden reference | [6946ccab9d888f7dae0a4d8e18480f436138acd9](https://github.com/yuriyyak23/HybridCPU-v2/commit/6946ccab9d888f7dae0a4d8e18480f436138acd9) |
| Studio | [6aaff761421b8c66e432d8618f5cfd5685e9fa1f](https://github.com/yuriyyak23/CircuitWeave.Studio/commit/6aaff761421b8c66e432d8618f5cfd5685e9fa1f) |

Golden HEAD is not a universal approved pin. HB status names an earlier reviewed SHA; TraceWeave-Studio not reviewed.

| Owner / scope | Static observation | Qualification |
|---|---|---|
| Bindings P02/CW-INT-04 | [resolver, lock writer, gate](../../src/CircuitWeave.Bindings/Resolvers.cs) | NOT RUN |
| Roslyn CW-INT-04/06 | [bounded re-emission](../../src/CircuitWeave.Frontend.Roslyn/RoslynIndependentBindingSourceVerifier.cs), [pinned inputs](../../src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs) | NOT RUN |
| Components P04 | [static builder/Seal](../../src/CircuitWeave.Components/HwComponent.cs); imported Describe refuses | NOT RUN; arbitrary host code not deterministic by contract |
| HWIR P03 | [canonical codec](../../src/CircuitWeave.HWIR/CanonicalHwirCodec.cs), [bounded validator](../../src/CircuitWeave.HWIR/BoundedHwirSemanticValidator.cs): 2-state combinational acyclic hierarchy and one rising-clock synchronous state; no inferred RAM, async reset, unknown state, shifts, FP, IP, scheduling or equivalence in validator scope | NOT RUN |
| P09/CW-INT-07 | [planner](../../src/CircuitWeave.Orchestration/HardwarePassPlanning.cs), [executor](../../src/CircuitWeave.Orchestration/PassExecution/DeterministicHardwarePassExecutor.cs) | NOT RUN; declared effects not equivalence |
| Bridge | v1/v2 transport; v3/v4 CLI refuses before CWR3 composition | paired gate BLOCKED; [compatibility](COMPATIBILITY.md) |
| CIRCT | [scalar MLIR lowering; production EmitAsync HWC0709](../../src/CircuitWeave.Backend.Circt/CirctBackend.cs), experimental native adapters throw | BLOCKED |
| ToolBridge | [trusted local process adapter](../../src/CircuitWeave.ToolBridge/PinnedProcessToolBridge.cs), not sandbox | approved isolation BLOCKED |
| P02/P06/P08 | independent evidence and signed receipt boundaries; artifact-set and payload digest domains distinct | current mismatch requires recheck; accepted RTL BLOCKED |
| Studio | [publisher](../../src/CircuitWeave.Visualization.Publishing/StudioSnapshotPublisher.cs), candidate integrity | pairing NOT RUN |
| Processor / physical | bounded slices and dated experiments, not full CPU or signoff | BLOCKED |

## Blockers and exit criteria

| ID | Priority / owner | Dependency / acceptance |
|---|---|---|
| DOC-01 | P2 Documentation | full content inventory, links/anchors/P15 audit on clean checkout |
| TC-01 | P1 Build, HB, Golden | resolved Roslyn graph, SDK identities, approved lane pins, tracked clean build |
| HB-01 | P1 HB Core | [#38](https://github.com/yuriyyak23/HybridCPU-Compilers/issues/38): authentic tracked contracts, clean Companion Debug/Release; no stubs |
| HB-02 | P1 HB/CW CI | positive protected exact-SHA paired receipt after HB-01 and independent pins |
| HB-03 | P1 HB-INT-03/CW-INT-03/04 | field-level parity, executed Csc identity, generated/analyzer inputs, independent replay and mutation refusals |
| SEM-01 | P1 Roslyn/HWIR/P02/P06 | exact admitted/refusal matrix for width/sign/overflow, clock/reset/enable, latency/II, hierarchy, memory/CSR/IP; independent tests |
| R3-01 | P1 CW-INT-06/13, HB | [#40](https://github.com/yuriyyak23/HybridCPU-Compilers/issues/40): independent generic AddWord HWIR/vectors and temporal evidence |
| EDA-01 | P1 ToolBridge/P06/P08/CW-INT-14 | approved OS isolation, native receipts, raw payload vs artifact-set linkage and negative tests |
| STUDIO-01 | P1 Publishing/Studio | exact schema pairing, artifact/lineage mapping, negative fixtures; missing endpoints Unmapped; absent physical evidence NotAssessed/NotRun |
| P15-01 | P2 Architecture | original full normative source parity or retain UNVERIFIED_MISSING_SOURCE |

## Review record

- GitHub tree e1dbae13cb2b7b718d0a0942a353b836559bbc4f: 1109 entries, 907 blobs, not truncated; no AGENTS.md in tracked tree. Local/untracked instructions and dirty worktree unavailable.
- [CW run 45617281985](https://github.com/yuriyyak23/CircuitWeave/actions/runs/45617281985): strict and paired job metadata failure; step exit codes/cause not established. HB #38/#40 open at review. Historical build errors are not a new build of HB HEAD.
- Local checkout, SDK restore/build/test, CLI help, native EDA, full link/anchor and P15 audit NOT RUN/BLOCKED. Historical PASS remains dated. No complete C#→RTL, Processor or independent native qualification claimed.

See [inventory](INVENTORY.md), [compatibility](COMPATIBILITY.md), [toolchain](../architecture/toolchain.md).
