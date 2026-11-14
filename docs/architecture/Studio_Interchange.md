# CircuitWeave → CircuitWeave Studio

Studio consumes published files read-only. The producer owns compilation, HWIR validation and publication; opening a project does not establish equivalence. Sources: [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave), [Studio](https://github.com/yuriyyak23/CircuitWeave-Studio), [HybridCPU-v2](https://github.com/yuriyyak23/HybridCPU-v2).

`StudioCompilationPublicationService` coordinates compilation and `StudioSnapshotPublisher` writes a stable `studio.project.json` referencing immutable content-addressed snapshots. HWIR, DOT and partial source maps are structural artifacts; MLIR, captured sources, inventory, RTL and evidence are included only when supplied by the publication. Byte lengths and SHA-256 establish integrity, not hardware correctness.

Studio's `StudioWorkspaceLoader` validates paths, schemas and artifact identities; `HwirGraphImport` and `GraphNavigationIndex` support navigation. The workbench shows source origins, captured excerpts when available, artifacts and qualification status. Project Explorer pages its nodes instead of silently discarding the remainder. Source inventory is separate from elaborated hardware; a source association is not implementation proof.

The CLI exposes synthetic `studio export-demo` and `studio publish-demo`, and source-specific candidate commands including `studio publish-addword` and `studio publish-working-addword`. Check current CLI help for syntax. Pinned Golden and captured working-tree revisions are distinct provenance inputs; do not substitute one for the other. Independent evidence is required for verification.

For current scheduler slices see the [coverage record](../implementation/hybridcpu-repeat-admission-coverage.json) and [porting matrix](../roadmap/circuitweave/07_HybridCPU_Porting_Matrix.md). Paths under `%TEMP%` describe past runs, not durable dependencies. Full Processor, stateful scheduler and independent cycle/retire verification remain open.

Retire trace transport remains `cwstudio.retire-trace/v1` for the current strict Studio reader. Producer events with architectural lane, destination, or ordered memory effects project those fields into the existing `registerWrite` and `memoryEffects` display strings using the `cwstudio.retire-extended/v1` and `cwstudio.ordered-memory-effects/v1` markers. This keeps the manifest consumable while retaining the extra information as display text; it does not add typed columns to Studio v1 or claim retire equivalence. The producer's architectural comparator consumes typed fields before this presentation projection.

The producer enforces the current reader limits for retire traces: 100,000 events, 16 MiB total bytes and 32,768 UTF-8 bytes per physical line. Cycle traces retain a separate bound and remain unindexed until Studio has a distinct cycle-trace artifact kind and reader.
