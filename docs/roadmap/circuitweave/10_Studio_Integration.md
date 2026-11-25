# Studio interoperability roadmap (producer, independent of CPU compile)

Current status: [STATUS](../../current/STATUS.md) and [COMPATIBILITY](../../current/COMPATIBILITY.md). This document retains its dated baseline, target dependencies and historical receipts; it does not establish current qualification or supersede approved contracts.

| Gate | Increment | Acceptance / failure mode |
|---|---|---|
| VIS-0 | Data-only DTOs + exporter + Writer + demo CLI | Studio v1 project, HWIR preview and graph parse; stable SHA; fail on bad IDs, schema, paths; **structural only** |
| VIS-1 | Real compiler artifact publication after successful validated HWIR admission | Emit actual HWIR with semantic identity and immutable candidate status; no hypothetical signals |
| VIS-2 | Source mapping v1 and per-instance specialization keys | Studio selection highlights exact Golden source/HWIR nodes, refuses missing/stale digests |
| VIS-3 | CIRCT RTL/SystemVerilog + optional Yosys netlist artifacts | Artifacts have precise tool/path/hash; no implicit native executions |
| VIS-4 | Independent verification ladder/trace/evidence packaging | Provenance links source, lock, IR, RTL, target, toolchain; Studio may show status only after separate proof |
| VIS-5 | Large HybridCPU graph/trace paging, incremental deterministic export | Bounded RAM/CPU, repeatable output across pass orders and source changes |

This is **additive** to existing P0–P10 architecture gates; compiler correctness takes precedence over Studio features. UI file-picker, trace viewer and WebView2 providers belong to the Studio repository and should not be reimplemented in CircuitWeave.

## Implementation checkpoint (2026-11-10)

[Producer-side implementation matrix](../../architecture/STUDIO_COMPILER_TODO_IMPLEMENTATION.md) tracks all CW-STUDIO-01–10 stages: transactional publication and candidate/status/trace transport are implemented, while genuine Golden Roslyn lowering, canonical HWIR acceptance, CIRCT RTL, and independent equivalence are explicitly blocked.
