# Fresh Processor inventory publication

`BuildFreshProcessorStudioInventory.py` creates a new Studio package by combining the 2026-11-16 v2 replay source inventory with the bounded SMT-rank candidate package. It verifies the report/capture/project-graph/matrix/generator identities, re-reads all 1,136 captured source files and checks generated-text hashes before writing an immutable snapshot. `studio.project.json` is written last as the stable pointer.

Run from the producer root, always selecting a new output directory:

```powershell
python tools/processor-traceability/BuildFreshProcessorStudioInventory.py `
  --replay-dir artifacts/processor-20261114/csc-fresh-20261116-v2/replay-inputs `
  --base-project artifacts/processor-20261114/smt-rank-collected-composition-v8/studio.project.json `
  --output artifacts/processor-20261114/<new-publication-dir>
```

The result remains `incomplete-unqualified` and `StructuralOnly`. It exposes all captured symbols and their blockers, but preserves only the base candidate's partial source map and HWIR graph. It does not qualify dependency-project references, prove target-time semantic completeness, or claim full Processor elaboration. Run the consumer harness against the exact output manifest to check artifact identity, source inventory search, partial declarations, graph navigation/pagination, captured source excerpts and malformed/stale-artifact refusal.
