# C# HLS current documentation index

This index points to the current producer contract and evidence. It is not a repository-wide documentation audit. Historical route diaries, dated blob inventories, and raw receipts remain in their evidence locations; they do not define current status.

| Topic | Current source |
|---|---|
| Acceptance state, M0/M6 blockers and verified route handoff | [Current status](STATUS.md) |
| Core ↔ HardwareBridge exact-capture compatibility | [Compatibility snapshot](COMPATIBILITY.md) |
| Request inputs, typed intent, producer boundary, schemas and atomic publication | [C# HLS producer contract](../csharp-hls-producer.md) |
| Producer image, runtime lock, host profile and installation boundaries | [Runtime handoff](../csharp-hls-runtime-bundle.md) |
| Captured .NET SDK/MSBuild runtime acquisition | [Capture runtime bundle](../csharp-hls-capture-runtime-bundle.md) |
| Language subset, exact 8080 applicability and next-slice decision | [Language and architecture matrix](../implementation/CW_HLS_language_and_architecture_matrix_2026-12-01.md) |
| Current M0/M6/M1 gaps and next gates | [Progress and gaps](../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md) |
| State, memory and transition semantics research | [M2 transition study](../implementation/CW_HLS_M2_transition_semantics_study_2026-12-03.md) |
| Deferred immutable-ROM lookup contract | [HWIR v0.2 ROM lookup specification](../implementation/CW_HLS_rom_lookup_v0.2_contract_spec_2026-12-04.md) |
| Source → canonical HWIR → candidate RTL evidence limits | [Lineage contract](../implementation/CW_HLS_source_to_rtl_lineage_contract_2026-12-03.md) |
| Milestones, architecture and Studio handoff planning | [Roadmap index](../roadmap/README.md) |
| Studio wizard/host/loader ownership | [Studio integration plan](../roadmap/circuitweave/10_Studio_Integration.md) |

## Historical baseline

The former inventory was a repository-wide blob table from Core `66ffa4af96c3a8dbb1fb65f8cb8b31b1c3acae2c` plus an HLS documentation delta from `8c7fcdb76acafcf8d3c7b32e808ae565cd80f45a`. Those snapshots remain available in Git history. Their review dates and blob IDs are not current compatibility or qualification evidence.
