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

The replay remains explicitly `independent-replay-unqualified`. The replay is not a final MSBuild Csc invocation: per-file analyzer config, complete compiler arguments and every target-time build property remain outside scope. Hardware elaboration is separate from source inventory. The 2026-11-14 replay v10 traverses 3,202 named types and 3,617 declarations across class/struct/interface/record/enum/delegate (including 739 enums, 12 delegates and 98 interfaces). It replays ten root generators with 17 global options, attributes all 50 generated texts to the pinned `System.Text.Json.SourceGeneration.dll`, matches the prior output hash set, and reports no root/project compiler errors. Per-file analyzer config and the full Csc command line remain outside the replay. Use `ExportReplayInventory.py` to project exact declarations, per-part member IDs, dependencies and generated-source provenance into the semantic inventory schema. The resulting projection has passed `PrepareInventoryPublication.py`, the HardwareBridge inventory checker, the actual producer CLI publication path and the current Studio consumer harness. No RTL, cycle equivalence or CPU verification is established here.
