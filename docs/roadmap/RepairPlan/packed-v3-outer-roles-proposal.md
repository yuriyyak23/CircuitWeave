# Packed applied-run/v3 · outer roles proposal

Status: Proposed. This document refines the Core/HB proposal `local-packed-host-admission-material-20261225-01` v1 and the Studio reader proposal `docs/contracts/packed-publication-reader-proposal.md`. It does not record agreement, ReaderReady, WriterReady, authority, or runtime acceptance. SourceLink candidate v3 is a separate contract and is not changed here.

## Proposed outer manifest

Use one UTF-8 JSON document without BOM, with exact fields in this order: `schema`, `invocationId`, `attemptId`, `claimId`, `files`. Schema is `circuitweave.packed-publication-bundle/v1`. Each `files` row has `role`, `path`, `bytes`, and `sha256`. Roles are unique and occur in this exact order:

| Role | Relative path proposal | Bytes and digest |
|---|---|---|
| policy | `documents/policy.json` | raw UTF-8 document bytes and lowercase SHA-256 |
| session | `documents/session.json` | raw UTF-8 document bytes and lowercase SHA-256 |
| execution | `documents/execution.json` | raw UTF-8 document bytes and lowercase SHA-256 |
| result | `documents/result.json` | raw UTF-8 document bytes and lowercase SHA-256 |
| manifest | `documents/manifest.json` | raw UTF-8 document bytes and lowercase SHA-256 |
| commit | `documents/commit.json` | raw UTF-8 document bytes and lowercase SHA-256 |
| stageReceipt | `packed/stage-receipt.json` | raw bytes and lowercase SHA-256 |
| context | `packed/context.json` | raw bytes and lowercase SHA-256 |
| companion | `packed/companion.json` | raw bytes and lowercase SHA-256 |
| hwir | `packed/design.hwir.json` | raw bytes and lowercase SHA-256 |
| rtl | `packed/design.sv` | raw bytes and lowercase SHA-256 |

These paths are bundle-relative names, not producer-selected filesystem paths. The Host materializes them beneath its admitted workspace using create-new semantics, checks containment, and records the actual normalized relative path in the manifest. The reader rejects rooted paths, dot segments, alternate separators or streams, duplicate/case-aliased paths, duplicate roles, and any unrecognized role. The exact filenames remain Proposed because the existing stage may require a different immutable representation.

The manifest excludes itself from `files` to avoid recursive hashing. Its raw SHA-256 and length are supplied separately in the independent Host ExpectedContext and by the committed workspace receipt. The `commit` document is built after the one CAS and binds attempt, claim, predecessor, applied-run manifest SHA, ledger SHA, and generation. The outer manifest is then sealed over the six final documents including commit. Host provides outer-manifest SHA and the successful CAS receipt as separate authority facts. This ordering and the receipt join require Host approval.

## Proposed caps

Each six document row is at most 65,536 bytes. JSON depth is 16. Execution checks are limited to 128 rows and strings to 256 UTF-8 bytes unless an existing stricter limit applies. Stage receipt is at most 65,536 bytes, context 12 MiB, companion 65,536 bytes, HWIR 8 MiB, and RTL 16 MiB. Aggregate packed bytes are at most 36 MiB using checked arithmetic. Outer manifest is proposed at 1 MiB maximum. Existing downstream caps win when smaller. The 1 MiB outer cap is new and requires agreement before implementation.

## ExpectedContext join

Host supplies an immutable ExpectedContext out of band from the bundle. It independently pins contract/schema, invocation, attempt, original claim, request and capture lineage, producer image and source, runtime inventory, all eleven role/path/length/raw-SHA rows, outer manifest length/SHA, workspace root identity, original predecessor, deadline, admitted lease ID, admission receipt SHA, exact admitted ledger revision, and post-CAS commit ledger SHA/generation. It also supplies the published design candidate as a separate expected artifact identity `cw-int09-hwir`, selected root identity, output snapshot SHA, publication manifest SHA and revision, plus the input snapshot SHA and explicit input-to-output binding. These values must come from Host-owned issuance and the same successful commit. Reader code must never derive expected values from the payload being checked.

The applied-run session `snapshotSha256` retains its existing meaning. Do not silently repurpose it as Studio output snapshot identity. The six document rows above do not include `cw-int09-hwir` because it is indexed by the Studio publication manifest rather than stored in this packed bundle. It remains a separately pinned join required by Host and Studio. Studio must specify the authoritative selected-root-to-candidate mapping and its uniqueness rule. Similar names or producer self-report are insufficient.

## Open agreement items and H1 boundary

Studio and Host must explicitly agree on schema and field names, all eleven roles and paths, path normalization, the 1 MiB outer cap, raw-byte canonicalization, when the final commit document enters the bundle, the source of the outer SHA and CAS receipt, ExpectedContext transport and lifetime, and exact refusal outcomes. Confirm that the Host can reopen and hash all packed files while holding the same live authority scope. Confirm how a missing or expired lease cleans up only the exact admitted attempt.

H1 separately proposes delivery of a raw generated-output receipt up to 8 MiB, bound to the same Host scope, with optional execution observation. It is not one of the eleven roles above. Studio, HB, and Host must decide whether that receipt belongs in a future versioned amendment or a separately pinned ExpectedContext input, and define its cap, identity, and lifetime. Do not silently enlarge `stageReceipt` or count generated-output evidence as packed publication authority.

The existing Studio reader proposal and this document do not identify a live Host caller, approved producer/actor/SDK inventory, staged workspace, original claim/ticket/lease/predecessor, or independent ExpectedContext. No reader or writer is activated. Existing v2, LegacyStrict, and CandidateOnly behavior remain unchanged pending affirmative agreement and a new same-attempt live input set.
