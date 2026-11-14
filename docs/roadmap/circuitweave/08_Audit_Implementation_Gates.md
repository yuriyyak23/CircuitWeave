# P0–P10 audit remediation gates (2026-11-10)

This supplement refines, **does not replace**, v0.2 [P0–P10 milestones](01_Milestones.md).

| Gate | Owner | Deliverables | Acceptance |
|---|---|---|---|
| G0 | Spec | Reconcile attached detailed Whitebook with reduced repo pages; matrix by feature and exact source | Zero contradictory normative requirements; version precedence recorded |
| G1 | Contracts/Bindings | Manifest v0.2 strict JSON + DTO, proposed v0.3 hardware fields, migration, canonical lock | Reject duplicate, ambiguous, missing body, wrong signature/SDK/status/evidence |
| G2 | HWIR/Components | Stable typed graph IDs, ports, FF, memory, signedness/X/overflow, graph normalization | Mutation and negative width/clock/driver/memory tests |
| G3 | Roslyn | Exact owned body/IOperation/CFG import, behavioral phase, Golden scalar subset | AddWord and helper transitive closure; unsupported C# refuses |
| G4 | Backend | Pinned MLIR hw/comb/seq + real CIRCT tools and safe ToolBridge | Real deterministic syntactically valid SV; no guessed hardware |
| G5 | Verification | Golden oracle separate from importer, Verilator vectors and formal where feasible | Detect injected sign-extension bug; link all digests and commands |
| G6 | Stateful/IP | Counter→scheduler→SRF, exact ports/clock/retire and IP matching | Independent sequential/memory/retire traces; no fabricated RAM |
| G7 | Optimization | Optional deterministic module waves and incremental content cache | Output identical across serial/parallel schedules and failure injection |
| G8 | Qualification | CPU slice, FPGA synthesis/timing and coverage matrix | Publish per-subsystem evidence; never claim entire CPU for subset success |

Schedule implementation in small, reviewable PRs. A PR claiming functional completion must replace the relevant NotImplementedException with tested behavior or explicitly return a typed unsupported/refusal result. An exception-free placeholder that claims success is forbidden.

## Current implementation status (P15 review)

The table above defines remediation **requirements**, not evidence that every gate passed. Later P00–P14 work added bounded implementations. See [source-anchored P15 coverage](P15_Traceability.md) for actual methods, tests, limits, and explicit No-Go. Full original normative ZIP parity and CPU/FPGA end-to-end proof remain unqualified.
