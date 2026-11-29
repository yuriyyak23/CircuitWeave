# Studio interoperability roadmap (producer, independent of CPU compile)

Current status: [STATUS](../../current/STATUS.md) and [COMPATIBILITY](../../current/COMPATIBILITY.md). This document retains its dated baseline, target dependencies and historical receipts; it does not establish current qualification or supersede approved contracts.

| Gate | Current bounded status | Remaining acceptance / failure mode |
|---|---|---|
| VIS-0 | Implemented: bounded atomic Studio publication, manifest and integrity-checked loader | Keep malformed/cross-artifact SHA refusals; no status promotion from structure alone |
| VIS-1 | Implemented for the supported C# HLS scalar profile: captured sources → validated HWIR candidate | Broader language, stateful designs, hierarchy and CPU capture are not qualified |
| VIS-2 | Partial: design index v3 and manifest-bound RTL location map; exact proven spans may map | Missing/ambiguous source → HWIR → RTL links remain `Unmapped`; do not infer from names |
| VIS-3 | Implemented: pinned CIRCT emits candidate SystemVerilog into the same publication | Candidate RTL only; optional downstream Yosys/native tools are separate explicit actions |
| VIS-4 | Partial: bounded receipts bind capture/request/producer/publication identity | Independent RTL verification and evidence authority remain `NotRun` |
| VIS-5 | Open: current acceptance is a small root and two-node project graph | Large HybridCPU graph/trace paging and scale/repeatability acceptance remain |

This is **additive** to existing P0–P10 architecture gates; compiler correctness takes precedence over Studio features. UI file-picker, trace viewer and WebView2 providers belong to the Studio repository and should not be reimplemented in CircuitWeave.

## Current C# HLS producer checkpoint (2026-11-29)

Core now provides a versioned `csharp-hls request-from-capture` factory and a supported SDK-project capture path. Analyzer-bearing project graphs run through Core's generator-route v2: children are observed and attached before the root, and the final request v10 preserves each node's generator inputs, observations, signed attestations and capture-SHA chain. Studio ToolProviders validates the bounded route/producer receipts and admits the resulting atomic Sources/inventory + HWIR + candidate RTL publication through `StudioWorkspaceLoader`; Studio does not implement HLS semantics.

The exact HardwareBridge capture and a fresh two-node `ProjectReference` project completed this route. The route fails closed with `CWHLS1017` when analyzer inputs lack generated output or a zero-output observation. A full local route runtime closure is locked by per-file SHA. Core now has a no-replace installer for an already composed closure; trusted release acquisition and profile update/rollback remain open. Studio ToolProviders already reads a machine-local producer/route profile, but portable profile generation and update from installer output are not established. Studio host provisioning for WSL/cgroup and generator signing keys is separate. HardwareBridge's adapter now emits request v10 in local contract tests; on a real attached capture Core refused its request because the retained generator attestation was bound to a previous frozen request. Current adapter → producer → loader interoperability therefore remains unaccepted until a fresh observation is issued against the exact v10 route request on a provisioned host. Remaining handoff gates include native UIv2 project-button acceptance. See [current status](../../current/STATUS.md), [runtime installation contract](../../csharp-hls-generator-route-runtime-install.md), and the [HLS progress / gaps report](../../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md).

This acceptance is candidate production only: generator evidence remains `StructuralOnly / NotEstablished`, emitted RTL is `CandidateOnly`, and independent verification is `NotRun`. It covers the supported bounded scalar profile and tested project shapes; it does not qualify the full Golden/HybridCPU language, hierarchy, clock/reset/state, CPU behavior, or hardware implementation.

## Historical implementation checkpoint (2026-11-10)

[Producer-side implementation matrix](../../architecture/STUDIO_COMPILER_TODO_IMPLEMENTATION.md) records the earlier CW-STUDIO-01–10 design stages. Its statements that genuine Roslyn lowering, canonical HWIR, and CIRCT candidate RTL were blocked describe that dated checkpoint; use the current checkpoint above for HLS producer status. Independent equivalence and accepted RTL remain open.
