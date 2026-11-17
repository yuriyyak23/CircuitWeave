# Active source inventory replay

This read-only replay validates captured project/source/reference identities before reconstructing Roslyn compilations. It does not build or alter the model repository. Its output is created exclusively; use a new absolute output path.

Run the focused inventory regression from the producer root:

```powershell
dotnet run --project tools/ProjectReferenceAudit -- --self-test-inventory
```

The fixture covers active/inactive defines, nested classes and structs, records, enums, delegates, a generated partial declaration, merging three partial parts, and refusals for missing symbols and missing partial parts.

The existing positional replay interface accepts absolute capture, graph and output paths, optionally followed by root ReferencePath probe, semantic inventory (including generated text), per-project ReferencePath probes, root analyzer discovery, per-project analyzer probes and root global-options manifest. Input digests must match; filenames and version suffixes do not establish identity.

`rootObservation.completeness` independently walks each compilation's assembly namespaces and nested type symbols. It compares that set and every declaring syntax reference against the syntax-derived class/struct/interface/record/enum/delegate inventory, failing closed on a missing symbol, unexpected symbol or missing partial declaration. Its `complete` field means completeness within the replayed source compilations, not compiler-equivalent MSBuild/generator execution or hardware elaboration.

Each inventory type has an assembly-qualified documentation ID and optional containing-type ID. Each declaration records its owning project, origin and UTF-8 text digest. For captured files, `sourceSha256` identifies the original captured file bytes, preserving the distinction from decoded/re-encoded source text and generated text. Generated text has no original file-byte digest. Existing report fields are retained. `ExportReplayInventory.py` projects exact declaration spans/member IDs and generated-source provenance from a complete replay output.

The replay remains explicitly `independent-replay-unqualified`. The current raw-task closure maps selected Csc settings (output kind, defines/language/nullable, optimization, overflow, unsafe, warning level and warning policies) into Roslyn options, but is not a final MSBuild Csc invocation: remaining compiler arguments, per-file analyzer config and every target-time build property remain outside scope. Hardware elaboration is separate from source inventory. The 2026-11-14 replay v10 traverses 3,202 named types and 3,617 declarations across class/struct/interface/record/enum/delegate (including 739 enums, 12 delegates and 98 interfaces). It replays ten root generators with 17 global options, attributes all 50 generated texts to the pinned `System.Text.Json.SourceGeneration.dll`, matches the prior output hash set, and reports no root/project compiler errors. Per-file analyzer config and the full Csc command line remain outside the replay. Use `ExportReplayInventory.py` to project exact declarations, per-part member IDs, dependencies and generated-source provenance into the semantic inventory schema. The resulting projection has passed `PrepareInventoryPublication.py`, the HardwareBridge inventory checker, the actual producer CLI publication path and the current Studio consumer harness. No RTL, cycle equivalence or CPU verification is established here.

## Fresh evaluated Csc and source-generator closure

Run `pwsh -NoProfile -ExecutionPolicy Bypass -File tools/ProjectReferenceAudit/RunFreshCscGeneratorClosure.ps1 -Configuration Debug` or `-Configuration Release` from the Producer root. The script pins the read-only ISE HEAD, creates a fresh `%TEMP%` root, redirects each ProjectReference's output/intermediate/assets files there, routes generated-source output there, then exports per-Csc source/reference/analyzer path hashes and a generated-source manifest. Debug enables the model's test-support hooks; Release intentionally omits them because the ISE project rejects test hooks in Release. It keeps the original ISE and Compiler source trees read-only.

The six-project Debug TESTING closure is in `artifacts/processor-20261114/csc-project-closure-v7/`. The six-project Release closure and captured generated files are in `artifacts/processor-20261114/csc-project-closure-release-v1/`; the Debug/Release source-set and generated-byte comparison is `artifacts/processor-20261114/csc-project-closure-release-crosscheck-v1.json`. To capture a fresh build's selected logs, per-input path/hash checks and generated sources into an immutable Producer artifact, run `tools/ProjectReferenceAudit/CaptureCscClosureEvidence.py` with the fresh root and a new output directory. These are evaluated Csc closures for two configurations, not a whole-solution closure or hardware evidence. Generator output identity does not establish Processor behavioral equivalence.

For the current dirty ISE worktree bytes at HEAD `1bfe41a49cf11c80fa6c6aee87accb54b78b331f`, fresh captures are `artifacts/processor-20261114/csc-project-closure-current-debug-v1/` and `artifacts/processor-20261114/csc-project-closure-current-release-v3/`; their compact Debug/Release comparison is `artifacts/processor-20261114/csc-current-debug-release-crosscheck-v1.json`. Both builds completed six Csc tasks, emitted the same 50 generator files (583,942 bytes, file-set SHA `34e47d5722f0d285b62a6774c7e02ed11b535e2c1251b57d1d8ec8382ec06b1d`), and preserve hashes for each captured file. Debug had 1,436 unique Csc inputs/108 warnings; Release had 1,438/103; both had zero errors. Release uses `TRACE;RELEASE` framework defines, whereas Debug includes `TESTING;DEBUG` and the test-support hooks. The comparison records exact per-project source/reference/analyzer set deltas. `CaptureCscClosureEvidence.py` also normalizes Windows long paths when indexing the captured tree. These captures hash current filesystem bytes and do not freeze bytes at compiler invocation time.

For the 2026-11-16 v2 capture, `SummarizeCscDiagnostics.py --log <captured-build.diag.log> --build-manifest <fresh-build-manifest.json> --output <new-summary.json>` deduplicates diagnostics by source location and verifies the 0-error/108-warning counts recorded by the build manifest. `AuditFourthRankContract.py --golden-git-dir <TEMP bare repo> --model-root "C:\Users\Yuriy\Desktop\HybridCPU ISE" --output <new-audit.json>` captures source anchors from the pinned Golden commit and the selected dirty working bytes without modifying the model tree. Both tools write new evidence only.

The current Release capture also has a location-deduplicated diagnostic summary at `artifacts/processor-20261114/csc-project-closure-current-release-v3/diagnostic-summary.json`; it independently matches 0 errors and 103 warnings reported by the build manifest.

### Per-project Csc-driven Roslyn inventory replay

`BuildReplayInputsFromCscClosure.py --closure <closure.json> --output <new-directory>` creates an isolated replay capture from a complete six-project closure. It hash-checks each Csc source and metadata reference, records evaluated per-project defines/language/nullable plus selected normalized Csc compilation options, maps project-reference assemblies to source-compilation dependencies, and imports the separately captured emitted generator sources from the closure artifact. The auditor validates the captured reference bytes and compiles each dependency with its own Csc reference set; the target compilation uses its own Csc references plus the source-built project dependencies. This avoids silently applying root `ReferencePath` to dependency projects.

Example for the current Release capture:

```powershell
python tools/ProjectReferenceAudit/BuildReplayInputsFromCscClosure.py --closure artifacts/processor-20261114/csc-project-closure-current-release-v3/closure.json --output artifacts/processor-20261114/csc-current-release-replay-inputs-v7
dotnet run --project tools/ProjectReferenceAudit -- <absolute-source-capture.json> <absolute-project-graph.json> <new-absolute-output-file>
python tools/ProjectReferenceAudit/VerifyCapturedCscReplay.py --closure <closure.json> --capture <source-capture.json> --graph <project-graph.json> --replay <replay.json> --generator-manifest <generator-output-manifest.json> --build-manifest <fresh-build-manifest.json> --output <new-independent-receipt.json>
```

The independent verifier compares per-project Csc source/reference path-hash sets and rehashes captured bytes before accepting semantic completeness. The current Release replay covers 1,138 root Csc source files plus 50 emitted generator sources, 3,183 types and 3,592 declarations with zero diagnostics. It is still a Roslyn reconstruction: compiler switches, analyzer config and generator execution are not replayed as the original MSBuild Csc task. `debug-release-symbol-reconciliation-v1.json` records the 19 types present only in Debug because they are behind `TESTING`; inventory counts must remain configuration-specific. None of these source symbols is thereby HWIR-elaborated.

For a fresh Release semantic inventory export and generated-byte provenance overlay (run from Producer root; outputs go to a unique `%TEMP%` directory):

```powershell
$out = Join-Path $env:TEMP ('cw-release-inventory-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $out | Out-Null
$replay = 'artifacts/processor-20261114/csc-current-release-semantic-replay-v7'
$capture = 'artifacts/processor-20261114/csc-current-release-replay-inputs-v7/source-capture.json'
$closure = 'artifacts/processor-20261114/csc-project-closure-current-release-v3'
$inventory = Join-Path $out 'semantic-inventory.json'
python tools/ProjectReferenceAudit/ExportReplayInventory.py $replay $capture $inventory
python tools/ProjectReferenceAudit/EnrichReleaseInventoryGeneratedProvenance.py --inventory $inventory --capture $capture --generator-manifest "$closure/generator-output-manifest.json" --output (Join-Path $out 'semantic-inventory-enriched.json') --receipt (Join-Path $out 'generated-provenance-check.json')
python tools/ProjectReferenceAudit/VerifyCapturedCscReplay.py --closure "$closure/closure.json" --capture $capture --graph artifacts/processor-20261114/csc-current-release-replay-inputs-v7/project-graph.json --replay $replay --generator-manifest "$closure/generator-output-manifest.json" --build-manifest "$closure/fresh-build-manifest.json" --output (Join-Path $out 'independent-replay-check.json')
python tools/ProjectReferenceAudit/VerifyStudioReleaseInventoryProjection.py --release-inventory (Join-Path $out 'semantic-inventory-enriched.json') --studio-inventory artifacts/processor-20261114/memory-conflict-classifier-studio-v4/snapshots/22f8010bc7aa1118197dc4211efcdb7a746a48858f11788e6014af484419a258/source-inventory.json --output (Join-Path $out 'studio-inventory-projection-check.json')
```

`EnrichReleaseInventoryGeneratedProvenance.py` requires all 50 replayed generated declarations to match the captured MSBuild generated-output manifest by exact path, generator, hint name and byte SHA/length; it also checks each Roslyn text digest against UTF-8 text decoded from the captured bytes. The receipt deliberately states that generator execution was not repeated and that scope is limited to the captured Release Csc closure. The schema disposition remains `incomplete-unqualified`, and these source symbols remain unelaborated until linked to HWIR.

`VerifyStudioReleaseInventoryProjection.py` compares every Release type's semantic fields/attributes/dependencies, each member's identity/signature kind/accessibility/staticness/attributes/locations/dependency count, declaration coordinates/member ownership/modifiers/provenance, all 1,138 root Csc source byte identities and all 50 captured generated output identities against the stable Studio source inventory. The current check is `artifacts/processor-20261114/memory-conflict-classifier-studio-v4/release-inventory-equivalence-check-v4.json`. This check does not prove that all inventory roles are resolved or that every symbol is mapped/elaborated into HWIR.

To independently compare archived generated source outputs from the current Debug/Release captures, run from the Producer root:

```powershell
python tools/ProjectReferenceAudit/VerifyDebugReleaseGeneratedOutputs.py `
  --debug-bundle artifacts/processor-20261114/csc-fresh-20261116-v2 `
  --release-bundle artifacts/processor-20261114/csc-fresh-release-20261117-v1 `
  --crosscheck artifacts/processor-20261114/csc-fresh-debug-release-crosscheck-20261117-v1.json `
  --output artifacts/processor-20261114/csc-fresh-debug-release-crosscheck-20261117-v1/independent-generated-output-check.json
```

This validates the archived file bytes against both per-configuration generator manifests and checks exact path/hint/length/SHA identity between configurations. It does not rerun the generators or establish compiler-equivalent Roslyn replay.

To compare captured Debug and Release replay symbol inventories and confirm `TESTING` guards on Debug-only declarations, run:

```powershell
python tools/ProjectReferenceAudit/CompareDebugReleaseReplayInventories.py `
  --debug-replay artifacts/processor-20261114/csc-raw-task-parameters-debug-v1/replay-inputs-v1/replay.json `
  --release-replay artifacts/processor-20261114/csc-raw-task-parameters-release-v2/replay-inputs-v1/replay.json `
  --output artifacts/processor-20261114/csc-raw-task-parameters-debug-v1/replay-inputs-v1/debug-release-symbol-guard-check.json
```

The checker matches types by stable symbol IDs, rehashes source bytes for Debug-only declarations, and requires each declaration to be lexically enclosed by `#if TESTING`. It does not qualify the Roslyn replay as equivalent to MSBuild Csc.


### Selected captured Csc compilation options

Closures exported by `ExportCapturedCscClosure.py` now preserve ordered `rawTaskParameters`. `BuildReplayInputsFromCscClosure.py` requires and normalizes `TargetType`, `Optimize`, `CheckForOverflowUnderflow`, `AllowUnsafeBlocks`, `TreatWarningsAsErrors`, `WarningsAsErrors`, `DisabledWarnings`, `WarningLevel`, `Nullable`, `LangVersion`, and `DefineConstants`. `Program.cs` applies the supported fields to each dependency and root compilation; unsupported target types or mismatches against the legacy define/language/nullable fields fail closed. This improves reconstruction fidelity but does not replay `DebugType`, deterministic/signing settings, analyzer config, all compiler switches, or the actual generator pipeline.

Run the focused option mapper fixtures with `python tools/ProjectReferenceAudit/BuildReplayInputsFromCscClosure.py --self-test-csc-options` and `dotnet run --project tools/ProjectReferenceAudit -- --self-test-csc-options`. The fixture checks field mapping and rejects missing critical fields/unsupported output kinds.
