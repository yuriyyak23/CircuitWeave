# PQ-13–16 · v1.8 independent closure review

**ID:** `PQ-13-16-V1_8-CLOSURE-REVIEW`. **Owner:** Publishing + independent verifier + Architecture/IP/EDA. **Reviewed form:** `PQ-13-16-VERSION-APPROVAL-FORM-v1`, revision v1.8. **Status:** `Proposed` / `Blocked`; `EvidenceUnavailable`; predicate enforcement `NotRun`; G5 `NotRun`. No owner decision, signer, evidence, approval or verdict is created.

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- Read: [current queue](README.md), [physical phase](05-physical.md), [verdict phase](06-verdict.md), [v1.8 approval form](PQ-13-16-version-approval-form.md), [v1.7 closure review](PQ-13-16-v1_7-closure-review.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs.
- Checked target-scoped Core status and HEADs in Core, HB and Studio. Existing local changes were preserved. The v1.8 form and v1.7 review are pre-existing untracked paths; this review is the only file created for this pool. HB has an existing unrelated modified source file; it was not opened or changed.

Commands/outcome: read-only `git rev-parse HEAD`, scoped `git status --short`, targeted `Get-Content`, and `rg`/`Select-String` on the listed documents. No tests, build, restore, runtime, EDA, or measurement commands were run. `CircuitWeave.Studio.WinUI` and its project/reference graph were not read, modified, built, tested, or launched.

## Closure matrix

| Check | Result | State |
|---|---|---|
| Detached approval-signature members ↔ source fields | v1.8 supplies a source row for slot ID, payload SHA, signer identity, key, trust-root reference, algorithm, signing time, expiry, revocation lookup, artifact ID/link/media type/raw length/SHA and exact signature bytes. Each is mapped to the matching attachment leaf; the path-prefix shorthand is defined as a literal common prefix, not a wildcard. | Field coverage present as a Proposed document crosswalk. |
| Predicate-evaluation members ↔ source fields | v1.8 supplies source fields for payload SHA, predicate ID/version/result/reason list, evaluator identity/key, signing time/expiry/revocation, evaluation-record ID/media/raw length/SHA, evaluation-signature ID/link/raw length/bytes/SHA. `decision_complete` and `form_status` are explicitly reader-derived mirrors. | Field coverage present as a Proposed document crosswalk. |
| Signature/evaluation raw bytes | Both attachment shapes carry exact raw bytes and matching declared length/SHA fields. The forms say those values bind the corresponding detached bytes. | Internal consistency can be checked when populated; canonical outer binary representation/serializer grammar and actual bytes are not supplied. |
| Evidence-reference join for limits | `limits_manifest_evidence_id` is typed as `evidence_reference_id`, used only as the escaped key under `evidence_references_by_reference_id`, and must equal the row's key and `evidence_reference_id`. The row must support the limits field path and provide immutable artifact ID, length, SHA and link; kind comes from the future owner-supplied versioned limits contract. No immutable-ID fallback is allowed. | Join is unambiguous as a proposed evidence-reference-key rule. No limits row/artifact or accepted kind contract exists. |
| Repeated-row duplicate/collision/missing refusal | Field-path, custody artifact, migration writer/reader, approver-slot and evidence-reference collections require stable identity keys, pre-insertion duplicate detection, row/key equality and all-or-nothing refusal. Missing required members/rows and collisions fail closed. RFC 6901 escaping and map member ordering are stated. | Rules present as Proposed; no reader or conformance evidence. |
| Signed payload closure | The complete decision root alone is `unsignedBytes`; every evidence-reference row is included without evidence-kind/status/option/owner filtering. Signature and predicate-evaluation attachments are separate envelope members and bind the root payload digest. | Intended document boundary is explicit; no canonical payload or signature exists. |
| Custody linkage | Predicate and custody text requires exact evidence pins and per-artifact custody. Attachment source rows carry artifact IDs, links and raw length/SHA. | **Residual gap:** attachment artifact IDs/revocation IDs are not uniformly typed as exact `evidence_reference_id` keys, and attachment-to-custody row byte equality is not stated as a single explicit join rule. Details below. |

## Residual evidence-reference and custody join gap

The limits join now has a specific reference-key type and no fallback. Detached artifacts do not have the same direct typed join:

- Signature source has `signature_artifact_id` (an immutable artifact ID), `signature_link`, raw length and SHA, but no `signature_evidence_reference_id` identifying the exact evidence row key. The crosswalk says the artifact ID is the same as “its evidence reference”, but does not state whether the join searches by `evidence_reference_id`, by `immutable_evidence_id`, or requires a unique immutable-ID match. Multiple evidence-reference records may refer to one immutable artifact with different field/role scopes.
- Evaluation record and evaluation signature use `evaluation_evidence_id` and `evaluation_signature_artifact_id`; neither has a dedicated evidence-reference-key field. The crosswalk's “same immutable artifact ID as its evidence reference” leaves the same join ambiguity.
- `revocation_lookup_evidence_id` is named as an evidence ID and described as resolving to an exact row/key, but its type is not declared as `evidence_reference_id` or `immutable_evidence_id`. The signer trust-root field is the exception: it is explicitly typed as `evidence_reference_id`.
- The custody rows are keyed by `artifact_evidence_id`, but the form does not explicitly require each detached attachment's raw length/SHA and immutable artifact ID to equal exactly one corresponding custody row's artifact ID/raw length/raw SHA, or define how that row links to its evidence-reference ID.

Required next contract decision: for each detached signature, evaluation record, evaluation signature and revocation lookup, either add an exact typed `evidence_reference_id` source field or state a versioned unique join rule. Refuse zero or multiple matches. For each artifact, require the attachment's raw length/SHA/immutable ID to equal the evidence-reference row and the single keyed custody row; bind the same scope/attempt, recipient and custody result. Do not infer identity from link, filename or artifact label.

## Canonical byte and external evidence limits

The one-to-one attachment source fields are structurally present, but no v1.8 outer-envelope encoding grammar or conformance vectors define the canonical representation of raw byte fields. The source placeholders do not supply signature bytes, evaluation bytes, approved digest evidence, trusted keys, revocation observations, custody receipts, owner-approved limits contract or same-attempt physical/supplier evidence. Therefore source/schema correspondence is not an implemented byte-identity check.

The queue and physical/verdict phases retain PQ-13–16 as blocked on external signed physical evidence and receipts. No local handoff or historical build statement is promoted to PQ evidence or a verdict.

**Final status:** `Proposed` / `Blocked`; `EvidenceUnavailable`. Detached signature and evaluation member-to-source coverage is document-complete, limits reference-key join and duplicate/collision/missing-row refusal are explicit proposals, and signed payload membership is stated. Exact artifact evidence/custody joins and canonical byte serialization remain unverified. Predicate enforcement `NotRun`; G1–G5 not asserted; G5 `NotRun`; verdict not issued.

**Blockers / next external inputs:** approved canonical serializer grammar/vectors and an independent reader; real signed approval/evaluation bytes; trusted signer/evaluator keys and current revocation evidence; exact evidence-reference IDs for signatures/evaluation/revocation; per-artifact custody rows with matching byte pins; owner-approved limits contract and limits evidence row; supplier/physical collateral and same-attempt receipts. No values are inferred.

**Next pool:** close the detached-artifact evidence-reference/custody join and provide authentic conformance inputs, then independently verify raw-byte equality, duplicate/missing-row refusal and canonical serialization. Keep predicate enforcement and G5 `NotRun` until independent evidence exists.
