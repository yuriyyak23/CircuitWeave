# Same-run Csc target-input capture v1 (proposed producer contract)

Core reader and schema: [CSharpHlsSameRunTargetInputsV1Reader](../src/CircuitWeave.Cli/CSharpHlsSameRunTargetInputsV1Reader.cs) and [JSON Schema](../schemas/csharp-hls-csc-target-input-capture.v1.schema.json).

This sidecar is a closed, additive **diagnostic-only** contract. Its presence does not admit a request, establish complete SDK/runtime closure, prove generator callbacks, accept zero generated output, or authenticate the producer. Results remain `DiagnosticOnly/NotAdmitted`; it cannot replace signed generator evidence or a future exact producer/session contract.

## Final run-manifest binding

The finalized manifest uses `circuitweave.8080-captured-run/v6` and adds exactly this artifact reference:

```json
"cscTargetInputCapture": {
  "path": "csc-target-input-capture.json",
  "bytes": 1234,
  "sha256": "<lowercase-sha256>"
}
```

The sidecar does not embed either its own manifest SHA or the Csc-input-capture SHA. The Csc input capture includes the completed build-log SHA, so asking the Csc-time producer to know that final capture SHA creates a hash cycle. The final manifest independently pins both `cscInputs` and `cscTargetInputCapture`; the Core reader externally pins those final manifest bytes and requires run ID, project, project-assets, SDK project-capture, Csc-input, response and process-observation references to join exactly. Existing v5 readers and strict behavior remain unchanged; this reader refuses v5.

## Sidecar shape and checks

The producer emits the schema’s closed properties:

- Identity: `schema`, fixed `qualification=DiagnosticOnly`, fixed `admission=NotAdmitted`, `runId`, stable `nodeKey`, `captureBoundary=same-build-invocation`, `targetFramework`, `configuration`, and `sdkVersion`.
- `project` and `projectAssets`: original absolute path, safe bundle-relative `capturedPath`, exact `byteLength`, and SHA-256. The copied bytes must match the finalized run pins.
- `producerIdentity`: pinned HardwareBridge CscLaunchProbe identity and exact captured executable bytes.
- `targets`: exactly two rows, one each for `ResolveTargetingPackAssets` and `ResolveLockFileAnalyzers`, ordered by observed `startSequence`. Each carries monotonic `startSequence` and `completionSequence` (`start < completion < next start`), `result=Success`, `exitCode=0`, `outputsComplete=true`, and an `items` array. Every item has `itemKind` (`Analyzer` or `AnalyzerDependency`), `itemIdentity`, original `fullPath`, safe bundle-relative `capturedPath`, length, and SHA-256. Each target output record must be present; empty dependency output is allowed, but aggregate analyzer output cannot be empty.
- `cscInvocation`: same `nodeKey`, start sequence after both target completions, PID, `childExitCode=0`, response SHA, analyzer-root count, and ordered analyzer roots. Every root pins the original path and exact captured bytes. The reader separately checks each root against the final-manifest-pinned Csc input capture and target Analyzer images by length, SHA-256, and byte equality. The child exit code is producer-reported diagnostic evidence; the current run manifest does not independently bind the Csc child exit field.

All `capturedPath` values are relative to the immutable run bundle, cannot contain `.`/`..`, rooted paths, drive prefixes, controls or empty path segments, and resolve to bytes supplied to the reader. The reader rehashes each required file, enforces per-file and aggregate limits, joins Csc roots to target Analyzer images by length and SHA-256, and matches PID to the finalized run’s managed-load observation. Target and dependency images stay separate by `itemKind`; a dependency item does not establish that CLR loaded or bound it. Target invocation order is learned from observed sequence numbers; duplicate/missing targets, incomplete output records, nonzero exits, target/Csc node disagreement, Csc-before-target ordering, missing Csc roots, bad bytes or mismatched run pins refuse.

The final manifest reference is required for same-run ownership: a post-run MSBuild query linked only by a caller-supplied run ID is not equivalent. HardwareBridge has now emitted this sidecar in the fresh manifest-v6 run `20261209T023054043Z-67ec44d672404f529b1bc6d17a716125`; the Core v2 inventory and runtime readers consumed it and verified 27 captured image bytes plus 10/10 Csc root joins. It remains `DiagnosticOnly/NotAdmitted`; this observation does not establish analyzer dependency closure, callbacks, accepted zero-output, signing, or production admission. See [the dated U2 same-run report](roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md#u2-v6-same-run-analyzer-and-runtime-graph--2026-12-09).
