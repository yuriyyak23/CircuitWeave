# ADR-0023 addendum — generated-output capture V2 review draft

**Status:** Proposed for cross-owner review; not approved. **Date:** 2026-12-10.

This draft defines a read-only diagnostic receipt for generated-source bytes observed after one Csc child exits. It is an additive reader contract and does not authorize or implement a producer, signer, host integration, request binding, or admission path.

## Proposed contract

Schema `circuitweave.csharp-hls-csc-generated-output-capture/v2` uses a closed JSON object. The receipt binds `runId`, `nodeKey`, project-capture, Csc-input, same-invocation target-input receipt and analyzer-crosswalk digests; probe/Csc PIDs, Csc child creation FILETIME and exit code; compiler path/image digest, argv digest and exact response digest; and portable relative output/capture paths. Each file row pins its generated relative path, byte length, SHA-256 and run-bundle-relative captured path. The path rows preserve the generated relative path under the declared capture directory.

The reader takes an independent expected-pins object and a physical run-bundle directory from its caller. It rechecks the raw receipt digest and length, exact expected run/node/invocation values, path containment, byte/file budgets, duplicate paths, and every receipt-listed captured file's exact length and SHA-256. It rejects traversal, reparse points, unknown versions/fields, duplicate properties, failed Csc exits, malformed pins and mutated bytes. It does not enumerate the whole retained capture directory to detect unlisted files; `capturedFileSetCompleteness=NotEstablished` remains explicit.

Both nonempty and empty inventories return only `DiagnosticOnly/NotAdmitted`. A nonempty inventory is `CapturedGeneratedBytesDiagnosticOnly`; an empty inventory is `EmptyDiagnosticInventory`, with `acceptedZeroOutput=NotEstablished`. The schema does not claim that every generator callback ran or that the crosswalk/runtime dependency closure is complete. It does not contain a pre-observation request or owned-symbol binding; a future request join must supply those independently, and cannot infer them from the receipt.

## Proposed phase-boundary decision note · 2026-12-10 · Pending owner review

The latest same-invocation evidence for run `20261210T104320612Z-11974b5b76ed4eefb81b54796458deaa` exposes a phase-count difference that must remain explicit. Project evaluation's `GeneratorInputs` contains 2 rows. Later same-invocation target views contain 3 rows at `ResolveLockFileAnalyzers`, 11 at `ResolveTargetingPackAssets`, and 10 at `BeforeCoreCompile`. All 10 `BeforeCoreCompile` analyzer rows exact-match the 10 actual final Csc analyzer roots by the recorded identities/bytes. These counts describe different evaluation/target phases and must not be merged as if they were one inventory. In particular, implementations and readers MUST NOT relabel the 2 early `ProjectEvaluated/GeneratorInputs` rows as a 10/10 crosswalk, infer that they cover final Csc roots, or silently replace early provenance with later rows.

Core Contracts and project-capture owners are asked to decide between these alternatives:

1. **Phase-aware versioned schema:** introduce a reviewed vNext record that preserves each observed view and its phase identity (`ProjectEvaluated/GeneratorInputs`, `ResolveLockFileAnalyzers`, `ResolveTargetingPackAssets`, `BeforeCoreCompile`, and final Csc) with exact invocation/node and row digests. Crosswalks remain phase-to-phase joins; no row acquires a later phase label by count or filename.
2. **Separate early and authoritative final-target views:** retain the existing early project-evaluation view as a 2-row provenance snapshot and separately carry the same-invocation final-target view joined to Csc (the current 10/10 `BeforeCoreCompile`↔Csc match). Do not merge the intermediate 3- and 11-row views into either set. This is the preferred lower-change option only if Core Contracts and project-capture owners determine that the final-target/Csc join is sufficient for the intended capture and request purpose. If intermediate-phase provenance is required for that purpose, use alternative 1.

Review roles and requested decisions:

- **Core Contracts and project-capture:** choose the schema/view semantics, versioning, shared fixtures, and which phase joins are required before a future request may use the inventory.
- **Universal HardwareBridge capture:** confirm the exact same-invocation target hooks, phase ordering, and byte identities; preserve and expose phase labels rather than promoting rows across phases.
- **Core producer/request:** confirm which final inventory join is required for Csc request construction and keep pre-observation request/mode binding independent from post-Csc capture.
- **Trust and host-isolation:** state whether any phase-complete or zero-output evidence can be signed/accepted, and define signer custody/observer trust separately; this note grants no such authority.
- **Studio Integration review:** confirm how early evaluated inputs versus final Csc-bound inputs must be presented without implying equivalence or admission.

Compatibility remains additive: V1 retains its existing meaning and limitations; the existing V2 reader/fixtures retain their diagnostic-only contract. Neither V1 nor V2 receipts may be retrospectively reinterpreted as a phase-aware vNext record. Unknown versions fail closed. Until an owner-reviewed decision and compatible fixtures exist, the mismatch keeps analyzer coverage `Incomplete`, callback/accepted-zero-output evidence `NotEstablished`, and strict `CWHLS1017` unchanged; no requested or effective mode, admission, or status is inferred from the 10/10 final-target join. If either the early/final distinction or a required phase join is missing, ambiguous, or mismatched, the new reader/host path must refuse and produce no request/publication; it must not fall back to the 2-row view as complete. If review rejects vNext work, roll back only additive vNext code/fixtures and retain V1, V2 diagnostic readers, shared existing fixtures, and legacy strict behavior. No V1/V2 migration or evidence promotion is needed because no production vNext writer exists.

**Decision state:** `Proposed`; P-01 remains `Pending`. No Core Contracts, project-capture, HardwareBridge, producer/request, Trust/host, or Studio approval is established by this note or by the matching counts.

## Ownership and review requested

- **Core Contracts** owns schema/versioning, shared fixtures, the reader and the refusal semantics.
- **Universal HardwareBridge capture** owns the actual Csc observation, path/tree stability, source-byte staging and any future writer. `targetInputReceiptSha256` and `analyzerCrosswalkSha256` must point to the same run/node; separate receipts alone do not prove that join.
- **Core producer/request owner** owns any later binding from the observation to a pre-observation request and exact owned symbol.
- **Trust and host-isolation owners** own signer custody, accepted zero-output evidence, and any production trust profile. This draft grants none of those authorities.
- **Studio Integration** reviews how these distinct states would be displayed and consumed if a later approved route exposes the data.

Review should confirm whether these identities are sufficient, how run/node/target-input/crosswalk joins are established by the host, whether child creation FILETIME is captured from the suspended launch identity, and which isolation receipt is authoritative. No owner approval is inferred from implementation or fixture success.

## Compatibility, failures and rollback

The existing V1 reader and receipt remain unchanged. V1 empty receipts still leave zero-output `NotEstablished`; V1 cannot be reinterpreted as V2. Unknown versions fail closed. Legacy strict `CWHLS1017`, current request creation, and all status-promotion rules remain unchanged. Reader failures refuse the V2 receipt; they do not retry as V1 or fall back to an unsigned empty observation.

If review rejects or changes this proposal, remove the additive V2 reader/fixtures and keep V1 plus strict legacy behavior. No stored evidence needs migration because this draft has no writer and no production V2 receipts. Before any writer/host integration, Core and HardwareBridge owners must approve the versioned schema and shared positive/refusal fixtures; trust/isolation review and an exact new-run binding remain separate gates.

## Current implementation boundary

Core's V2 fixture is synthetic. It checks one exact captured `.g.cs` file and a separate empty diagnostic inventory, including pin/path/byte mutation refusals. The reader rehashes listed bytes but reports captured-file-set completeness `NotEstablished`. It does not establish a fresh 8080 generated output, Csc callback completeness, dependency closure, zero-output, producer admission, strict HWIR, RTL, publication, or Studio loading. See [`csc-generated-output-capture-v2` fixtures](../../schemas/fixtures/csc-generated-output-capture-v2/).

**Fresh 8080 boundary check · 2026-12-10:** run `20261210T104320612Z-11974b5b76ed4eefb81b54796458deaa` completed with pinned Csc exit 0 and produced an actual V1 diagnostic receipt, not a V2 receipt. The receipt is 1,339 B / SHA-256 `95e3d99cfdef093ec29ba179f31ebf6d23f315387ba351411013fc0379150499`; it records zero files and zero bytes, while generator callbacks and accepted zero-output remain `NotEstablished`. The matching observation is 1,222 B / `607bcdad749bf22c8283189f71503f549df4c39005493ed18bbbbcb597424862`. Its analyzer crosswalk is still incomplete, and neither the receipt nor the current launch JSONL carries all V2 run/node, project, Csc-input, final-target/crosswalk, and child-creation FILETIME pins. It cannot be projected into V2 or retrospectively joined to a pre-observation typed request. The fresh source-bound canonical-HWIR/RTL candidate and ordinary Studio loader result do not change this boundary: the remaining next step is Core Contracts + HardwareBridge owner review of this proposed schema/fixtures; only after approval may a same-invocation V2 writer/host join be implemented and the isolated 8080 build rerun. ADR-0023 remains Proposed and P-01 remains Pending.

The V2 shared-reader fixture was freshly rerun on SDK `11.0.101` with `dotnet run --project tests/CircuitWeave.WindowsAppContainerHost.Tests/CircuitWeave.WindowsAppContainerHost.Tests.csproj -c Release --no-restore -- generated-output-capture-v2-fixture`; exit 0, including 22 refusal cases. Its log is in `TempEnv/goal-continuation-20261210-r1/generated-output-v2-fixture.log`, 345,578 B / SHA-256 `e9f0fa07dd7e28131c903ba5117520aab58f3df329b798aa725cbc73dae57925`. This revalidates the diagnostic reader/fixtures only; it is not evidence that the v2 writer ran on the 8080 compiler invocation.
