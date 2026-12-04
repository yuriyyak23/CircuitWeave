# C# HLS producer and Studio: historical checkpoint pointer

> This dated checkpoint is retained only as a navigation stub. Its v11/v13 route statuses and machine-local host pins are historical and must not be used as current state. Detailed historical receipts remain under `artifacts/csharp-hls/`.

## Current authority · 2026-12-04

- **Current Core/Studio evidence:** [Core status](../current/STATUS.md) and [runtime handoff](../csharp-hls-runtime-bundle.md). The latest final2 retained-capture replay uses a separately refreshed host profile; it passed the Studio non-WinUI route and ordinary loader, then Core validation returned `VerifiedBoundedReplay / CandidateOnly`. It is not a new HardwareBridge capture, selected-route activation, RTL verification, or target qualification.
- **M0 blocker:** universal HardwareBridge still does not match Core-approved `Directory.Build.props`/`targets` pins and has no owner-approved complete SDK/import/effects contract. `CWHLS3001` remains open; analyzer bytes or an accepted signed zero-output observation are required for analyzer-bearing nodes (`CWHLS1017`). Repeat capture after owner contract/pins approval only.
- **Language boundary:** existing pure scalar helpers have narrow evidence. `GetParity` remains refused because its table is a mutable C# array; stateful helpers and CPU-wide behavior await approved semantics and versioned contracts. See the [language matrix](CW_HLS_language_and_architecture_matrix_2026-12-01.md), [M2 transition study](CW_HLS_M2_transition_semantics_study_2026-12-03.md), [ADR-0020](../adr/ADR-0020-bounded-state-memory-timing-admission.md) and [ADR-0021](../adr/ADR-0021-immutable-combinational-rom-lookup.md).

## Historical evidence index

For earlier narrow captures, publications and candidate RTL, use the artifact receipts referenced from [Core current status](../current/STATUS.md) and [runtime handoff](../csharp-hls-runtime-bundle.md). Each remains scoped to its exact capture, request, producer image and host profile; do not combine pins from different route generations.
