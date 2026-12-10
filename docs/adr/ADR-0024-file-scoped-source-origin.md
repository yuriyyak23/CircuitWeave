# ADR-0024: File-scoped source origin and project revision

**Status:** Proposed for Core Contracts, producer, HardwareBridge, Studio Integration, and trust-owner review. No schema, writer, host, or admission behavior is approved by this proposal. **Date:** 2026-12-10.

## Context

Captured C# compilation can contain authored source files whose exact bytes are present in an upstream Git commit while the evaluated project is a local overlay. A file-to-commit match is useful provenance for one declaration; it does not establish that the whole project, its imports, generated inputs, or dependency closure came from that commit.

Fresh 8080 run `20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd` provides a concrete review case. Seven authored Csc source rows match the raw Git blobs at `fee1c8b05cc67a148871bb7a6b705ea18ee53c39`; the captured `emu8080.Core.csproj` is a distinct 258-byte local overlay, and two generated Compile rows are bound to this run only. The typed Prototype binding deliberately requires `Commit=NotEstablished`; its source revision and canonical-HWIR status are non-promotable. The current strict canonical route refuses with `HWI0301`. Whole-project `sourceRevision` therefore remains `NotEstablished`; the 8080 result remains `CandidateOnly`, and Source→RTL remains `Unmapped`. See the [raw-blob/newline supplement](../../artifacts/csharp-hls/source-origin-rechecks/20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd/source-origin-history-and-newline-supplement.json) and the [run-bound candidate evidence](../../artifacts/csharp-hls/candidate-outputs/20261210-8080-getlow-toolbridge-v2/20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd-prototype-r1/candidateonly-run-evidence.json).

The current typed Prototype candidate extraction requires the source-origin `Commit=NotEstablished`; [PrototypeCandidateBindingV2](../../src/CircuitWeave.HWIR/PrototypeCandidateBindingV2.cs) also fixes `SourceRevision` to `NotEstablished`. The [partial source-origin v1 reader](../../src/CircuitWeave.HWIR/PartialSourceOriginBindingV1.cs) is explicitly scoped to `SourceTextOnly` and returns `DoNotPromoteSourceRevisionOrCandidateOnly`. Rebinding those v1 origins to a 40-hex commit would bypass those typed boundaries. This ADR proposes a versioned distinction; it does not authorize that rebind or change the current refusal.

## Decision proposed

Define an additive source-origin v2 contract that carries separate, explicit claims for:

1. **File-scoped origin:** one exact source path and declaration, the repository locator and commit, the Git blob object identity and algorithm, the raw source byte length and SHA-256, and the exact run/node/Csc/request/Roslyn symbol pins that bind those bytes to the compiled declaration. Any newline or text normalization is recorded as a transformation with separate input/output hashes; normalized equality is not represented as raw-byte equality. Generated Compile inputs use a separate run-bound role and are never assigned an authored-file Git identity by inference.
2. **Whole-project revision:** a separate optional claim that identifies a repository commit/tree and project revision only when the project file, tracked and relevant untracked inputs, imports, evaluated graph, generated inputs, and required build closure are all covered by the accepted contract. If any part is overlaid, unobserved, or incomplete, this field remains `NotEstablished`, even when individual file-scoped origins are verified.

The file-scoped claim may be recorded without asserting whole-project identity. It does not by itself authorize `CandidateOnly` promotion, canonical HWIR admission, RTL lineage, publication, or qualification. Current v0.1 and strict legacy readers keep their existing behavior. Do not reinterpret `PrototypeCandidateBindingV2.SourceRevision`, `PartialSourceOriginBindingV1`, `HwSourceOrigin.Commit`, or existing v0.1 bytes under the new scope rules. The current v0.1 strict validator requires a 40-hex commit in every `HwSourceOrigin`; it does not check a separate whole-project revision. Mapping a future file-scoped v2 origin into that v0.1 field requires its own separately approved, versioned HWIR decision. This proposal does not relax the existing validator or authorize any current rebind.

## Ownership and review

- **Core Contracts / HWIR owners** own the source-origin v2 schema, scope vocabulary, digest semantics, reader behavior, and any later HWIR/profile proposal.
- **Core producer / Roslyn owners** own the binding from the exact selected declaration and Roslyn symbol to its source row, request, and Csc evidence.
- **Universal HardwareBridge owners** own evaluated project-node identity and the exact source, generated-input, and project/import captures supplied to the reader.
- **Studio Integration owners** own version dispatch and display of file origin separately from project revision; an imported file origin must not be presented as whole-project identity.
- **Trust and independent-acceptance owners** own approved repository identity, signature/custody requirements where applicable, Source→RTL endpoints, and promotion authority.

These are proposed responsibilities, not owner assignments or recorded approvals. Each owner reviews the contract boundary they provide or consume before implementation.

## Compatibility, ordering, and rollback

Preserve `hwir/v0.1`, existing canonical bytes and digest domain, the current typed Prototype binding, and strict legacy refusal behavior. A v2 reader must reject unknown versions and malformed or ambiguous scope. Old readers must continue to reject v2 envelopes instead of silently treating them as v1. No automatic fallback, mode downgrade, source-revision promotion, or relabeling of a strict artifact is permitted.

Follow ADR-0023 ordering: Core and HardwareBridge versioned readers plus byte-identical shared fixtures come before any v2 capture writer or Studio host integration. Prove the old strict reader still refuses the current 8080 gap and the v1 partial-origin reader remains non-promotable. Only after owner review may writers/hosts be proposed against the accepted v2 readers. On failure or rollback, disable the v2 reader/writer/host path and return to existing refusals; retain prior immutable artifacts and the last-good Studio publication. Do not rewrite historical evidence or migrate v1 records.

## Fail-closed cases

Refuse file-scope binding on a missing or ambiguous repository/path/commit, unsupported Git object format, object-ID mismatch, raw byte/hash/length mismatch, unapproved normalization, case/path collision, symlink/reparse substitution, duplicate source row, selected-symbol/declaration mismatch, or run/node/Csc/request/Roslyn pin mismatch. Keep generated rows run-bound; refuse to classify a generated row as authored source without independently bound generator output evidence.

Refuse any whole-project revision claim when the project overlay, relevant dirty/untracked inputs, imported build files, graph nodes, generated Compile set, SDK/dependency closure, or required compiler observation is incomplete. Refuse unknown versions, cross-run joins, stale snapshots, untrusted repository/key material, and any attempt to use a file-scoped claim as whole-project provenance. On refusal retain `sourceRevision=NotEstablished`, preserve the existing CandidateOnly/strict status, and leave Source→RTL `Unmapped` unless its separate signed contract is satisfied.

## Required fixtures and acceptance gates

Before a writer or host is proposed, Core Contracts, universal HardwareBridge, and Studio Integration need shared versioned fixtures covering:

- exact raw file bytes and Git blob identity bound to a selected declaration, alongside a distinct project overlay;
- a matching file-scoped origin while whole-project `sourceRevision` remains `NotEstablished`;
- generated Compile rows that remain run-bound and separate from authored origins;
- explicit normalization metadata where bytes differ, without asserting raw identity;
- complete-project identity only with a fully pinned project/import/graph/generated-input closure;
- negative mutations for wrong blob/commit/path, case collisions, changed source bytes, stale run/Csc/request/symbol pins, missing generated output, omitted overlay, unknown version, and attempted status promotion.

Core and HardwareBridge readers must consume byte-identical fixtures and agree on exact pins and refusal codes. Studio must render the scope distinction and preserve the last-good publication on refusal/cancellation. Existing v1 fixtures and old-reader strict refusals remain in the acceptance matrix. Only after these checks and explicit owner approval can a separate implementation proposal define whether an accepted file-scoped origin can satisfy any canonical-HWIR profile; no current HWI0301 gate is relaxed here.

## Current disposition

This proposal does not change current evidence: 8080 remains `CandidateOnly`; whole-project `sourceRevision=NotEstablished`; strict canonical HWIR `Refused(HWI0301)/NotRun`; Source→RTL `Unmapped`; publication and ordinary Studio loading of the fresh run `NotRun`. The fresh CandidateOnly RTL and its independent simulation are bounded to their exact run and do not supply the missing source-origin contract or owner approval.
