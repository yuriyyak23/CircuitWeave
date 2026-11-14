# HybridCPU-v2 porting matrix

This is a plan and status map, not a claim that Processor is implemented. The source model is read-only. Distinguish the pinned Golden revision from the captured, modified working tree; determine active configuration, exact bytes and dependencies for each run.

| Area | Current boundary | Work needed |
| --- | --- | --- |
| Source inventory | HardwareBridge and Roslyn capture symbols, declarations, members and identities; reports are configuration-specific. | Reproduce with evaluated MSBuild references, generators and project graph; check completeness and staleness. |
| Scalar operations | Narrow source-anchored combinational candidates include AddWord. | Validate exact pinned Golden path independently; extend supported semantics. |
| SMT scheduling | Candidate HWIR composes ranking, collection, pressure, typed admission and fairness next-state; repeated VT suppression exists in an opt-in variant. | Connect refreshed per-attempt legality and outer gates, nomination and scoreboard state, reset/stall/replay contracts, and independent cycle traces. The source credit ranking leaves a fourth slot unwritten for a valid owner; its intended contract is unresolved. |
| Counter, pipeline and memory | Contract descriptors and partial candidates are not a full sequential implementation. | Establish clock/reset/enable, stall, arbitration, RAM ports, latency and conflicts against source behavior. |
| CPU top and architectural paths | Full elaboration and end-to-end verification remain blocked. | Cover frontend/decode, execution, LSU/cache/translation, DMA/MatrixTile, vector and system/interrupt paths through retire/trap and top hierarchy. |
| Studio | File-based structural publication, source map and paginated navigation exist. | Publish source-linked artifacts and explicit blocked inventory for the selected configuration; verify GUI navigation and status. |

The architecture contract describes 4 SMT contexts, 8 typed VLIW lanes and a HardPinned shared DMA/MatrixTile lane 6; verify these against the selected model revision. Software nomination is distinct from RTL scheduling. SHA and smoke results establish the corresponding step only; `Verified` requires independent evidence. Per-slice machine-readable observations are in [implementation](../../implementation/hybridcpu-repeat-admission-coverage.json); older records describe their own runs and do not imply full-model coverage.

See [Studio interchange](../../architecture/Studio_Interchange.md), [contract inventory](../../implementation/P12_HybridCpu_Contract_Inventory.md), and [source evidence](../../sources/README.md).
