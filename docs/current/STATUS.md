# Current CircuitWeave status — global review 2026-11-26; focused HLS refresh 2026-11-29

The global review below remains based on tracked GitHub objects at the revisions shown; it was not repeated for every subsystem. A focused C# HLS producer review was added for the local Core checkout at `8c7fcdb76acafcf8d3c7b32e808ae565cd80f45a` and Studio ToolProviders at `49b0e3c26ee3b98860368f22a969fc24d8f2f529`. This register supersedes unqualified status summaries, not approved contracts. Original full Whitebook parity remains UNVERIFIED_MISSING_SOURCE.

| Repository | Reviewed master SHA |
|---|---|
| CircuitWeave — global review baseline | `66ffa4af96c3a8dbb1fb65f8cb8b31b1c3acae2c` (2026-11-26; focused HLS refresh at `8c7fcdb76acafcf8d3c7b32e808ae565cd80f45a`) |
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
| CIRCT | [scalar MLIR lowering](../../src/CircuitWeave.Backend.Circt/CirctBackend.cs); production native `EmitAsync` remains blocked (`HWC0709`), experimental native adapters throw | BLOCKED for qualified production execution |
| ToolBridge | [trusted local process adapter](../../src/CircuitWeave.ToolBridge/PinnedProcessToolBridge.cs), not sandbox | approved isolation BLOCKED |
| P02/P06/P08 | independent evidence and signed receipt boundaries; artifact-set and payload digest domains distinct | current mismatch requires recheck; accepted RTL BLOCKED |
| Studio | [publisher](../../src/CircuitWeave.Visualization.Publishing/StudioSnapshotPublisher.cs), candidate integrity | General pairing NOT RUN; selected local C# HLS candidate route through ToolProviders and `StudioWorkspaceLoader` PASS (see focused record) |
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

## Focused C# HLS producer status — 2026-11-29

This is an integration slice, not a refresh of every row above. Core HEAD is `8c7fcdb76acafcf8d3c7b32e808ae565cd80f45a` (tracked, clean at review); Studio ToolProviders was inspected at `49b0e3c26ee3b98860368f22a969fc24d8f2f529` with local changes. The Core CLI now exposes frozen generator request/observe/attach, typed semantic request creation (`request-from-capture`) and `produce`. Request v10 preserves capture v2 graph identity and per-ProjectReference generator observations/attestations. Analyzer inputs without generated output or an explicit signed zero-output observation fail closed with `CWHLS1017`; evidence remains `StructuralOnly / NotEstablished`.

| Scenario | Result and boundary |
|---|---|
| HardwareBridge SDK capture `907d65062ba8d27802c89f4c8359aaef89dfc35c03f3787debcfeb0da9008502` | Pinned generator route → Core request v10 → producer → normal Studio loader passed. Request SHA `baf8356fb9bf22cef7c0cc73369f254d78559ab82bf6e03e0c1f1fe878e49d13`; manifest `5f3a3e89d92fd9b3aa61fd914f30b8bf3209d6198fd8185d96461eb25177c589`; Studio snapshot `88b5e5031ee83dbe7186544fdf15fbe59d2b9abebb07e75776f65fb9ee931b8f`. Candidate RTL only; no independent verification. |
| SDK ProjectReference graph (child then root) | Live ToolProviders route → per-node observation/attach → request v10 → producer → loader passed. Capture `f6620c2ebfef59a68154ec15d98d081191c8e1743e46830dc3d48803cbf9b944`; request `020a1f01dfcc64636a27da437e2364e255406b008313c54f995d749d60f76dec`; manifest `8b2cb97e44f416bb38837b3798bc9d698a59ca2ad3a812ad98fa640bfdfea679`; snapshot `f71ba13b92235818438a5d05847a53abc06861c9a251d458a6217ecaece7a1bd`. Isolated observer cgroup reported no memory high/max/OOM events. |
| Generator receipt refusal | Studio smoke directly accepts valid child-first lineage and rejects reordered steps, broken capture SHA chain, missing zero-output observation, missing graph node and mismatched final request SHA. Core separately refuses missing generator observation with `CWHLS1017`. |
| Runtime and UI boundary | Full local Linux route closure is composed and per-file hash-locked (8,315 files; route lock `7226b6d4a37a85f8c622b734ff0c3584f76e2b68bc17d0b1eee98be4c13bbc05`). A local-closure installer validates the externally pinned v1 lock and installs without replacing an existing destination; four installer tests passed, one skipped. Core now also generates the Studio route-profile v1 fragment from that verified install plus explicit host inputs (three tests pass, including refusal of a missing Studio-required helper and non-executable markers). Trusted release acquisition, full producer host-profile composition, update/rollback, sourceHead in the Studio-consumed route lock, and host provisioning remain open. Native UIv2 project-button acceptance is not run. See [runtime install contract](../csharp-hls-generator-route-runtime-install.md). |

A scoped follow-up on the current Core worktree adds bounded evidence without changing the historical integration runs above. `tests/CircuitWeave.CWINT05.Cli` passed the real DI/cancellation/refusal flow. `tests/CircuitWeave.CWINT06.BoundedRoslyn` passed 1,709 differential vectors for unchecked narrowing and checked-cast refusal. A separate independent Icarus run also passed 263 vectors for the retained manifest-bound `hls-smoke-add` candidate; a coherently rehashed XOR mutant failed simulation. The exact pair and limits are in the [HLS gap report](../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md) and [machine-readable receipt](../evidence/csharp-hls-add-rtl-iverilog-2026-11-29.json). This is not fresh emission at current HEAD, source-to-RTL mapping or general RTL qualification; fresh emission and other roots remain `NotRun`. It does not expand division support: current HWIR divide-by-zero behavior differs from C# exceptions. HardwareBridge `Docs/current/STATUS.md` documents adapter support only through request v9; interoperability with Core request v10 is `NotEstablished`.

These results prove a bounded candidate route for the exercised roots and toolchain, not general C# language support, full CPU behavior, trusted verification, RTL equivalence, or hardware admission. Keep unsupported roots fail-closed; preserve `Unmapped`, `StructuralOnly / NotEstablished`, `CandidateOnly` and `NotRun` where evidence is absent. See [HLS progress and gap report](../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md), [Core HLS CLI contract](../csharp-hls-producer.md), and [Studio integration handoff](../roadmap/circuitweave/10_Studio_Integration.md).

## Review record

- GitHub tree e1dbae13cb2b7b718d0a0942a353b836559bbc4f: 1109 entries, 907 blobs, not truncated; no AGENTS.md in tracked tree. Local/untracked instructions and dirty worktree unavailable.
- [CW run 45617281985](https://github.com/yuriyyak23/CircuitWeave/actions/runs/45617281985): strict and paired job metadata failure; step exit codes/cause not established. HB #38/#40 open at review. Historical build errors are not a new build of HB HEAD.
- For the global 2026-11-26 review: local clean checkout/build/test, CLI help, native EDA, full link/anchor and P15 audit were NOT RUN/BLOCKED. Focused HLS commands and live integration results are recorded separately above. No complete C#→RTL CPU, Processor or independent native qualification is claimed.

See [inventory](INVENTORY.md), [compatibility](COMPATIBILITY.md), [toolchain](../architecture/toolchain.md).
