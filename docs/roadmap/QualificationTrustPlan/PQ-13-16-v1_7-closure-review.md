# PQ-13–16 · v1.7 independent closure review

**ID:** `PQ-13-16-V1_7-CLOSURE-REVIEW`. **Owner:** Publishing + independent verifier + Architecture/IP/EDA. **Reviewed input:** [version approval form v1.7](PQ-13-16-version-approval-form.md). **Status:** `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; predicate enforcement `NotRun`; G5 `NotRun`. No A/B selection, owner value, signature, evidence, approval or verdict is created.

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- Read: [current queue](README.md), [physical phase](05-physical.md), [verdict phase](06-verdict.md), [v1.7 form](PQ-13-16-version-approval-form.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs.
- Checked scoped Core status for those documents and target review path; checked HB and Studio HEAD/status. Pre-existing local changes were preserved. The v1.7 form is an existing untracked path; this review is the only file created for this pool.

Read-only commands: `git rev-parse HEAD`, scoped `git status --short`, targeted `Get-Content`, and `rg`/`Select-String` on the listed inputs. No tests, build, restore, runtime, EDA, or measurement commands were run. `CircuitWeave.Studio.WinUI` and its project/reference graph were not read, modified, built, tested, or launched.

## Audit matrix

| Area | Audit result | State |
|---|---|---|
| Predicate P1–P3 | Response fields, catalog/revision fields, selected-option applicability rows and evidence-kind N/A controls have keyed canonical leaf destinations. Repeated `field_path` keys are required to equal row identity. | Document mapping present; reader and catalog evidence absent. |
| Predicate P4 | Decision identity/scope/policy digest, encoding version, quorum and required signer-slot fields map into the root. | Root mapping present; detached signature source-to-member mapping has a gap below. |
| Predicate P5 | Evidence-reference row members and per-artifact custody row members have keyed paths. Every evidence row is declared retained without kind/status filtering. | Mapping and exclusion rule present. One external limits-reference join remains ambiguous below. |
| Predicate P6 | Receipt fields are enumerated as same-name leaves under the receipt root; receipt row identity is not silently inferred from order. | Proposed mapping present; no receipt/contract evidence. |
| Predicate P7 | Migration policy fields and each writer/reader row have canonical destinations; writer and reader keys are nested separately and must match row values. | Mapping and pair identity present; no compatibility evidence. |
| Predicate P8 | Scope/attempt fields, canonical binding, digest inputs, vectors and limits reference are mapped. | Partial: `limits_manifest_evidence_id` does not say which evidence-reference identity it must equal. |
| Predicate P9 | Evaluation metadata has detached envelope paths; form fields for predicate ID/version/result/reason/evaluator/evidence/payload digest are named as sources. | Partial: source-to-attachment member mapping and additional detached evaluation fields are not closed. |
| Row normalization | Six root row collections and signature attachments declare identity key, key/value equality and pre-insertion duplicate/collision rejection. RFC 6901 escaping and stable member sort rule are explicit. | Rule is stated as Proposed. No executable/conformance evidence verifies it. |
| Signed payload closure | The complete approval-decision root is the unsigned payload; all evidence-reference rows remain included; no free-form kind/status/option/owner filter may omit a row. Detached signatures/evaluation and envelope registry metadata are outside root bytes. | Boundary is explicit at document level. No canonical bytes or signature exist. |

## Concrete remaining gaps

### Detached approval signature source mapping

The row-to-map table says only that each `src.approver_signatures[*]` becomes an attachment keyed by `approval_slot_id`. It does not map every source field to a precise attachment leaf. The source row currently declares `accountable_role`, `accountable_identity_ref`, `key_id_and_trust_root_ref`, `signature_artifact_id`, `signature_link`, `signature_raw_length`, `signature_sha256`, `signed_at_utc`, `revocation_lookup_evidence_id`, and `approval_scope`. The detached attachment shape separately declares `signer_identity_ref`, `key_id`, `algorithm`, `signed_payload_sha256`, `expires_at_utc`, `signature_media_type_version`, and `signature_bytes` in addition to overlapping metadata.

Unresolved mapping controls: whether `accountable_identity_ref` is the exact source for `signer_identity_ref`; how the combined key/trust-root source is split or linked to `key_id` and the trusted-root evidence; where `accountable_role` and `approval_scope` are bound; and the source of algorithm, payload digest, expiry, media type/version and raw signature bytes. Missing source fields must be added as blank Proposed intake fields or explicitly resolved by a versioned external artifact contract. Every supplied source field must map once; no derived signer or signature metadata may be invented. Until this member-by-member map is defined, “detached attachment member paths are complete” does not establish source-to-attachment closure.

### Detached predicate evaluation source mapping

The P9 row points generally to “corresponding” detached leaves. The form source fields `completion_predicate_id`, version, result, evaluator identity, evaluation evidence ID, payload SHA and reason codes can be paired by intent, but the table does not give a one-to-one source → attachment pointer for each. The attachment additionally requires evaluator key ID, signed time, expiry, revocation lookup, evidence media type/raw length/SHA, evaluation signature artifact ID/link/raw length/bytes/SHA, and derived `decision_complete` / `form_status`; those have no corresponding source-field mapping in the P9 source row.

Required next correction: list each P9 source field and exact attachment path. List separately sourced external evaluation-signature/evidence fields, with exact attachment path and reference-closure rule. Mark derived outputs as reader-produced only, not owner-authored input. Keep all values Missing/NotRun until actual verifier evidence exists.

### Limits evidence-reference identity join

P8 maps `limits_manifest_evidence_id` to a requirement to resolve “exactly one `evidence_references_by_reference_id` row whose immutable ID and raw SHA bind the limits bytes.” The form does not state whether the source value must equal the map key / row `evidence_reference_id`, or row `immutable_evidence_id`, nor whether both identities are required. These are distinct fields in the evidence row. Define one exact join rule and reject zero/multiple matches or any ID/digest mismatch. Do not select or fabricate a limits artifact.

### Normalization and canonical ordering boundary

For applicability, field responses, custody rows, migration pairs, approver slots and evidence rows, the pre-insertion duplicate/collision refusal and identity equality are explicit. Migration pair keys are independently nested, which avoids delimiter ambiguity. RFC 6901 escape order and one-time decode are stated. The proposed bytewise ordering rule still depends on an accepted encoding grammar and conformance vectors; no owner-approved grammar or reader implementation is available. Therefore the rule is reviewable text only, not demonstrated canonical output.

## Signed payload and refusal boundary

The document closes the intended root membership rule: every decision-bearing root member is signed, all evidence-reference rows are retained, and no evidence-kind/status/option/owner assertion can filter rows. P5/P6 references, custody, policy/scope/attempt, signer/quorum requirements and migration are described as root data; approval signatures and predicate evaluation are detached envelope members. Final disposition/evaluation outputs are outside the root. G5 remains explicitly outside the predicate and `NotRun`.

The form has no populated root, canonical serializer implementation, raw-byte inventory, actual signatures, independent predicate receipt, current signer/revocation evidence, or same-attempt physical/supplier evidence. The queue and physical/verdict phases preserve PQ-13–16 as blocked on external signed physical evidence and receipts; they do not supply a verdict. Handoff/build statements are not promoted to PQ evidence.

**Final status:** `Proposed` / `Blocked`; `EvidenceUnavailable`. P1–P8 source/root coverage is substantially represented as document mappings; P4 detached signature and P9 evaluation attachment source closure remain incomplete, and P8 limits reference join is unresolved. Stable-key normalization and evidence-row inclusion are Proposed only. Predicate enforcement `NotRun`; G1–G5 not asserted; G5 `NotRun`; verdict not issued.

**Blockers / next inputs:** Publishing + independent verifier must publish exact source-to-attachment member maps and a limits reference join rule, then provide reader/conformance evidence for identity, collision, omission and canonical-order refusal. Owner-supplied signer/evaluator artifacts, trust/revocation lookups, field catalog, receipt, custody, supplier/physical collateral and same-attempt tuple remain absent. No identity, approval, fixture, signature or verdict is inferred.

**Next pool:** close the three source/attachment/join gaps in the form, then independently verify the complete root and detached-envelope crosswalk against owner-supplied authentic conformance fixtures. Keep A/B unanswered and enforcement/G5 `NotRun`.
