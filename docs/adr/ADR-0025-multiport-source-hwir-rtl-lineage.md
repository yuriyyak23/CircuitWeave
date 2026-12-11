# ADR-0025 — Ordered multi-port scalar source-to-HWIR-to-RTL lineage

**Status:** Proposed; pending review by Core Contracts/producer, HardwareBridge, Verification/Trust, and Studio consumer owners. No owner approval is recorded. No schema, reader, writer, signer, attachment command, or admission behavior is authorized by this draft. **Date:** 2026-12-11.

## Context

The current signed evidence schema `circuitweave.csharp-hls-source-hwir-rtl-evidence/v3` describes one captured `System.UInt16` input named `value` and one `System.Byte` return named `result`. Its HWIR and RTL endpoint shapes are likewise fixed to one 16-bit unsigned input and one 8-bit unsigned output. This remains the current accepted v3 boundary; existing v3 readers, receipts, and attachments keep their existing meaning.

Fresh GetValue r3 demonstrates a different scalar root and RTL shape:

- Run `20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f`, manifest SHA-256 `1d1ca9b9c9bb03e40e9012c9c4bcbbdf1b6969b755a6a43a661137f0c3fb16ac`.
- Request SHA-256 `84fcf10fe1191b2bd8ae4ba39ef8a23710cbb48923b7a53f5b852c8b220a9e35`.
- Exact selected symbol `emu8080.Core.Utils.GetValue(System.Byte,System.Byte):System.UInt16`; captured source file `Utils.cs` SHA-256 `1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6`.
- The emitted CandidateOnly RTL is 349 bytes, SHA-256 `75ac12d3a76b244713041b62728c5061ad793b50848fecd0c32df43b325250de`, with ordered input ports `hi[7:0]`, `lo[7:0]` and output `result[15:0]` on module `candidate_8080_getvalue`.
- Its run receipt says `sourceToRtl=Unmapped`, `sourceRevision=NotEstablished`, strict canonical HWIR `Refused(HWI0301)`, and `canonicalHwir=NotRun`. Strict request/companion binding is also not established.

The existing v3 boundary cannot precisely express the two ordered `System.Byte` parameters or the `System.UInt16` return/endpoints. The r3 RTL check over 65,536 byte pairs is useful CandidateOnly functional evidence, but it does not create accepted lineage. The historical v3 attachment for `GetLow(System.UInt16):System.Byte` binds a different request, capture, source declaration, HWIR and RTL; its receipt also identifies the signing key as an ephemeral test key, not production trust. Neither historical nor similarly named evidence may be reused for GetValue r3.

## Decision proposed

Add an additive schema, `circuitweave.csharp-hls-source-hwir-rtl-evidence/v4`, for bounded scalar roots with an explicitly ordered list of one or more value parameters and one scalar return. Keep v4 limited to supported built-in scalar types with explicit CLR identity, width and signedness; impose a small documented maximum arity (proposed maximum: 16); exclude `ref`, `out`, `in`, optional/default substitution, params expansion, tuples, records, arrays, pointers, user-defined conversions, state/effects and multiple return endpoints. Any broader semantics require a separate proposal.

The exact v4 representation must bind:

1. **Captured source declaration:** exact source artifact/path, raw byte length/SHA-256, declaration byte range/SHA-256, exact Roslyn symbol identity and the ordered parameter signature, including each parameter's ordinal, source name, CLR type identity, scalar width and signedness, plus the CLR return type/width/signedness. Declaration offsets are zero-based byte offsets into the exact captured UTF-8 source bytes, using a half-open interval `[start,end)`; `length = end - start`, and the declaration digest hashes that raw byte slice. They are not UTF-16 code-unit offsets or normalized-text positions. If a UTF-8 BOM is present, accept it only as part of the exactly pinned raw source bytes; offsets still start at byte 0, so the BOM contributes to the prefix before a declaration. Do not silently add, remove or normalize a BOM. The whole-file raw byte length/SHA remains authoritative. Shared fixtures must place CRLF line endings and non-ASCII text before a declaration to detect newline normalization and byte-versus-character offset errors, and must cover both BOM-present and BOM-absent files.
2. **One-to-one ordered input mapping:** for every parameter ordinal, exactly one HWIR input and exactly one RTL input endpoint, with explicit port identifier/name, width, signedness and location where applicable. Ordinals must form the complete range `0..N-1`; endpoint order and association are explicit data. Readers must not infer association from matching names, source order in an RTL file, FIRRTL/firtool comments, or matching widths.
3. **Return/output mapping:** exactly one source return value bound to one HWIR output driver/value and one RTL output port, with explicit type, width, signedness and endpoint location. No ambiguous aliases, extra required outputs or inferred truncation/extension are accepted.
4. **Exact evidence envelope:** request, capture, producer image/source snapshot, run/publication snapshot, companion set, root, source artifact/declaration, canonical HWIR bytes and validator digest, source-mapping index, candidate RTL bytes, verifier identity, positive proof logs, negative/mutant logs, vector count and artifact pins. Canonical HWIR digest, validator digest, preview digest, RTL digest and evidence digest remain distinct domains.
5. **Independent signed verifier result:** retain the current ECDSA P-256 trust pattern with embedded bounded receipt plus out-of-band public-key bytes/SHA-256 and key ID. The v4 receipt binds the entire ordered signature/port map and proof inputs/results; expiry, signature verification, verifier identity and host provenance remain separate checks. Signing authenticates the issuer's bounded result envelope; it does not by itself prove host execution, source custody, full program coverage or target qualification.

For GetValue r3, the expected v4 shape would explicitly map parameter ordinal 0 (`System.Byte`) to HWIR/RTL port `hi`, ordinal 1 (`System.Byte`) to `lo`, and the `System.UInt16` return to output `result`, only if the exact declaration, request, canonical HWIR and RTL are independently verified and signed for the same accepted publication. Those labels are a proposed mapping example; this ADR does not assert that the current r3 source, request or output has an accepted lineage relation.

## Owners and review requested

- **Core Contracts / HWIR:** own the additive v4 schema, type/width/signedness vocabulary, exact ordered mapping rules, version dispatch, reader and refusal semantics.
- **Core producer / Roslyn:** own exact declaration and ordered Roslyn parameter/return binding, the source/capture/request/root joins, and the explicit requested/effective mode join. Existing strict legacy and `CWHLS1017` behavior remain unchanged.
- **Universal HardwareBridge endpoint producer:** own observation/emission of the actual ordered HWIR/RTL endpoint inventory and its exact join to the request, selected root and emitted RTL bytes. It must not synthesize source-to-port associations from names or comments.
- **Independent Verification:** own the source-to-HWIR and HWIR-to-RTL finite-domain proof, endpoint mutation detection, proof-log pins and exact artifact identity.
- **Trust / host-isolation:** own approved verifier trust policy, key ID/public-key bytes and SHA, private-key custody, host-budget/identity attestation and any signer acceptance. No test or ephemeral key is production trust.
- **Studio consumer / Integration:** own additive v4 read/display behavior, ordered parameter and endpoint presentation, version refusal behavior and preservation of the last accepted publication on refusal/cancellation. Studio consumption cannot promote the producer mode or qualification.

These are requested review roles, not implied assignments, commitments or approvals. Core Contracts, producer, HardwareBridge, Verification/Trust and Studio owners must record their own disposition before implementation work proceeds.

## Compatibility and ordering

- Preserve v3 schema, readers, signatures, attachments, existing v3 mapping records and the existing UInt16-to-UInt8 acceptance fixtures byte-for-byte in meaning. A v3 attachment remains scoped to its exact historical declaration and endpoints.
- v1/v2 remain read-only compatibility evidence and cannot create new mappings. No old evidence may be reinterpreted as v4, widened to another signature, or copied to a new run/publication.
- New readers must dispatch on the exact version, reject unknown fields/versions and refuse v4 through a v3-only reader. A v4 reader may read v3 only through the existing v3 reader path; it must not loosen v3 validation.
- Follow P/E/Q ordering: Core and HardwareBridge versioned readers and byte-identical positive/refusal fixtures precede any v4 writer, producer host, or Studio consumer integration. Independent verification and Trust review remain separate gates before signed attachment.
- Any accepted lineage attachment creates a new immutable publication copy bound to exact pins. It does not update the current r3 candidate project, change `CandidateOnly`, establish producer admission, or imply source/project revision, SDK closure, target qualification, timing/physical signoff or Studio disk transaction.

## Refusal and negative-vector requirements

The v4 readers and attachment path must fail closed, create no output and preserve the last accepted publication when any of these occur:

- missing, duplicate, reordered, noncontiguous or out-of-range parameter ordinals; parameter count mismatch; duplicate/unbound/extra HWIR or RTL input endpoints;
- swapped `hi`/`lo` association, source-name-only association, width/signedness/type mismatch, wrong return width, missing/duplicate output, endpoint alias, ambiguous driver or changed line/column binding;
- overloaded/wrong-owned Roslyn symbol, changed declaration bytes/range/hash, changed raw source, changed request/capture/root/companion/snapshot, stale or cross-run evidence, noncanonical HWIR, wrong validator digest, or any mismatching artifact length/SHA;
- a source-to-HWIR mismatch, HWIR-to-RTL mismatch, dropped/duplicated/swapped input mutant, output-width/port mutation, insufficient finite-domain vectors, missing positive or mutant logs, or verifier/tool identity mismatch;
- absent/untrusted key, public-key SHA/key-ID mismatch, invalid signature, expired/future attestation, missing host-budget/trust evidence, or invalid/ambiguous versioned fields;
- a strict capture/request/companion refusal, including current `CWHLS1017`, incomplete generated-output/analyzer/runtime closure, mode mismatch or missing accepted canonical HWIR. v4 cannot bypass any upstream gate.

On all such refusal, keep Source→RTL `Unmapped`, preserve the current `CandidateOnly`/`NotEstablished`/`NotRun` states as applicable, and leave the last accepted publication byte-for-byte intact. No automatic mode downgrade, strict-artifact substitution or evidence promotion is allowed.

## Acceptance gate

Before a v4 writer/host or a new mapping is considered:

1. Core and HardwareBridge owners approve the schema and readers and pass identical shared fixtures: current v3 positive/refusal compatibility; v4 one-, two- and multi-input ordered positive fixtures; CRLF and pre-declaration non-ASCII offset cases; BOM-present and BOM-absent exact-byte cases; all refusal vectors above; unknown-version and no-downgrade cases.
2. The producer binds the exact ordered Roslyn parameters/return and matching explicit mode pair to the same captured request/root. Legacy strict `CWHLS1017` remains covered and unchanged; missing accepted generator/dependency/SDK evidence still refuses.
3. A fresh exact-input candidate with admitted canonical HWIR is checked by an independent verifier from captured source to canonical HWIR and from HWIR to emitted RTL. For the proposed GetValue shape, exhaust all 256×256 inputs (65,536 vectors), compare each stage, detect swapped `hi`/`lo` and return/endpoint mutations, and pin every input/output/log.
4. Trust/host-isolation independently approves the verifier identity, host budget/observation, key custody and out-of-band key pin; verify valid, stale, forged, wrong-key and missing-attestation refusal cases. The signed receipt is attached only to a new immutable publication copy.
5. Studio's non-WinUI reader consumes exact v3/v4 fixtures and the new publication, refuses corrupt/unsupported copies, and demonstrates cancellation/refusal preservation of the last accepted publication. Native GUI, distribution, clean-host and target gates remain separate.

Passing synthetic fixtures alone does not establish a real GetValue mapping. Only a fresh, contract-complete, independently verified and trusted signed v4 receipt attached to the matching immutable publication could change that exact relation from `Unmapped` to `ExactLocationCandidate`; qualification remains `CandidateOnly`.

## Rollback

If review rejects or a v4 reader/verifier fails, disable only the additive v4 path and return to existing v3 behavior and strict refusals. Preserve all v3 readers, receipts, attachments and prior immutable publications. Do not migrate or rewrite historical evidence, change canonical HWIR v0.1, weaken `CWHLS1017`, downgrade a mode, or replace a strict artifact. A rejected or cancelled attachment must leave the prior publication and its bytes unchanged.

## Current disposition

This ADR is `Proposed` and `Pending` owner review. No owner has approved the shape, scope, key policy or implementation order. No schema/runtime/reader was changed. GetValue r3 remains `CandidateOnly`; strict request/companion binding is not established, canonical HWIR is `NotRun` after candidate-encoding `HWI0301`, source/project revision and closure are `NotEstablished`, Source→RTL is `Unmapped`, and Core atomic publication plus Studio durable pointer/native GUI remain `NotRun`. Reopen review after owner dispositions and shared fixture design are recorded; do not begin writer/host integration before the acceptance gate's reader/fixture ordering is satisfied.
