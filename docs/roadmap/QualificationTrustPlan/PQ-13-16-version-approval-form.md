# PQ-13–16 · versioned closure decision form

## Proposed v1.10 non-circular boundary (supersedes conflicting v1.9 rules)

ID `PQ-13-16-NONCIRCULAR-v1.10`; owner Publishing + independent verifier + Architecture/IP/EDA. Core `f47ed43f64ec43381e4cf6beac0461b063e7b7e2`; HB `062ca5af99a0e4066327c6e66370528f0c92365f`; Studio `f9aac636720271c0ec3529c71672b3b457b7c49d`. Inputs: [queue](README.md), [physical phase](05-physical.md), [v1.9 review](../archive/QualificationTrustPlan/PQ-13-16-v1_9-closure-review.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md), current form. Read-only Git status/HEAD and document inspection; no tests, build, restore or runtime. Status `Proposed` / `Blocked`, `EvidenceUnavailable`; G5 and enforcement `NotRun`.

The signed root contains the decision and pre-existing independent evidence only. It MUST NOT contain evidence rows, custody rows, raw pins, or references whose values depend on signatures over that same root or the subsequent predicate evaluation. Existing v1.9 instructions requiring those rows inside the signed root are superseded. No existing root evidence row may be silently filtered: a circular row causes refusal before signing. Root bytes are frozen once; approval signatures cover those exact bytes. Independent evaluation follows signatures and binds the root digest and required signature verification results. Neither evaluation nor its signature authenticates itself.

After signing, an external immutable transfer inventory, distinct from the root and envelope it describes, lists each approval signature, evaluation record/signature and revocation observation with evidence-reference ID, immutable artifact ID, raw length/SHA, scope/attempt and custody reference. A separate authorized verifier authenticates that inventory under a future owner-approved contract; inventory bytes, signer, trust, time and revocation must be independently verified. Each attachment's reference joins exactly one inventory row and exactly one custody row with matching immutable ID, raw bytes/length/SHA, scope/attempt and recipient. Zero/multiple matches, duplicate IDs, missing bytes, changed pins, unavailable authentication, stale/revoked trust or tuple mismatch yields Incomplete/Blocked. No digest or signature of the transfer inventory is embedded in the bytes it identifies. This proposal establishes no trust or approval.

Authoritative attachment shape is the v1.8 attachment shape plus the five v1.9 `*_evidence_reference_id` fields defined below: approval signature `signature_evidence_reference_id` and `revocation_evidence_reference_id`; evaluation `evaluation_evidence_reference_id`, `evaluation_signature_evidence_reference_id`, `revocation_evidence_reference_id`. Each maps from the same-named source field to the same-named leaf under its attachment. These IDs resolve exclusively against the external transfer inventory, not root `evidence_references_by_reference_id`. Inventory and custody schemas, authentication, exact evaluation bytes, grammar and independent vectors require Publishing/verifier owner decision. Previous contradictory v1.9 in-root detached joins and v1.8 blanket metadata prohibition are superseded by this boundary. Pre-existing unrelated root rows remain fully signed.

Blockers: no approved inventory/reader contract, authenticated custody, signer or revocation inputs, conformance evidence, physical collateral or same-attempt receipt. Next: independent contract review and coordinated shared-schema decision; test request is [PQ-13-16-test-request.md](PQ-13-16-test-request.md). No authority, G5 outcome or verdict is created.

**ID:** `PQ-13-16-VERSION-APPROVAL-FORM-v1`. **Form revision:** `v1.9`. **Status:** `Proposed` / `Blocked`; decision `Pending`; evidence `EvidenceUnavailable`; G5 `NotRun`. Blank form only. No option is preselected and no schema is approved.

## v1.9 Proposed detached artifact joins and envelope conformance

Owner: Publishing + independent verifier + Architecture/IP/EDA. Inputs: [queue](README.md), [physical](05-physical.md), [verdict](06-verdict.md), [v1.8 review](../archive/QualificationTrustPlan/PQ-13-16-v1_8-closure-review.md), prior form, [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio `76ffca4459ac417b072cc06288601538a0dad062`. Read-only `git rev-parse`, scoped `git status`, `rg`, and `Get-Content` completed; existing changes preserved. No tests, build, restore, runtime, EDA, measurement, WinUI or graph inspection. `Proposed` / `Blocked`, `EvidenceUnavailable`; enforcement and G5 `NotRun`. Owner decisions, approved grammar, independent reader, artifacts, custody and trust evidence are missing.

The following Proposed source fields are blank, and extend the corresponding detached attachment objects with exactly the same named leaves; their source-to-envelope paths are the relevant `/pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/<field>` or `/pq_13_16_signed_envelope/predicate_evaluation_attachment/<field>`. They are detached, never part of `unsignedBytes`:

```yaml
approval_signature_attachment_additions:
  signature_evidence_reference_id: <evidence_reference_id or Missing>
  revocation_evidence_reference_id: <evidence_reference_id or Missing>
predicate_evaluation_attachment_additions:
  evaluation_evidence_reference_id: <evidence_reference_id or Missing>
  evaluation_signature_evidence_reference_id: <evidence_reference_id or Missing>
  revocation_evidence_reference_id: <evidence_reference_id or Missing>
```

For every detached approval signature, evaluation record, evaluation signature, and each signature/evaluator revocation observation, use its corresponding field above as an exact `evidence_reference_id` map key. Resolve exactly one `/pq_13_16_approval_decision/evidence_references_by_reference_id/{escaped-id}` and require the decoded key and row `evidence_reference_id` equal the source field. The row's `immutable_evidence_id` must equal the corresponding attachment artifact ID (`signature_artifact_id`, `evaluation_evidence_id`, `evaluation_signature_artifact_id`, or the relevant `revocation_lookup_evidence_id`). Resolve exactly one custody row keyed by that immutable ID at `/pq_13_16_approval_decision/custody_and_recipient/per_artifact_custody_by_artifact_id/{escaped-immutable-id}`; its `artifact_evidence_id` must equal the same ID. Compare original raw bytes, byte length and SHA-256 across attachment, evidence row and custody row; revocation observation bytes and pins come from its referenced evidence/custody records. Require matching scope/attempt, authenticated recipient, complete custody transitions, trust, and current revocation under the applicable owner-approved contract. Zero or multiple matches, absent or duplicate keys, unavailable original bytes, invalid custody, stale lookup or any ID/length/digest/tuple mismatch means `Incomplete` or `Blocked`; never fall back to filename, link, artifact-ID search, or an inferred identity. References to detached artifacts identify external immutable artifacts only and do not insert attachment bytes or self-referential envelope metadata into the signed root. The exact non-circular coverage and custody rules require owner decision; until resolved, acceptance is Blocked.

Envelope encoding remains Proposed: the owner-provided versioned grammar must specify exact UTF-8 bytes, object member ordering, escaping and Unicode treatment, numeric/null/absent forms, duplicate rejection, raw binary encoding and strict decode, limits and byte-length accounting, and how detached payload, signature and evaluation bytes are delimited without self-reference. It must bind the existing root `unsignedBytes` rule and specify exact signature and evaluation covered bytes. Owner-supplied conformance vectors must contain independently sourced exact input and output bytes, lengths and digests for a populated envelope and negative cases: duplicate/colliding/escaped keys, missing and multiple joins, altered bytes or length/SHA, invalid binary encoding, scope mismatch, stale/revoked lookup, and omission of a required artifact. Independent reader evidence must identify grammar/version and observed refusal for each case. No vector, signature, approved grammar, predicate enforcement or G5 result is supplied here. Next pool: independent review of the typed joins and non-circular custody/serialization decisions, then owner-supplied authentic evidence and conformance vectors.

**Revision note:** v1.8 adds one-to-one source-to-envelope mappings and blank source fields for every detached approval-signature and predicate-evaluation member. It types `limits_manifest_evidence_id` as an `evidence_reference_id` key with one exact-row join. Rules remain Proposed; A/B and owner/signer inputs remain blank.

## v1.8 revision record

Checked Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`. Inputs: [current queue](README.md), [physical phase](05-physical.md), [verdict phase](06-verdict.md), current form, [v1.7 closure review](../archive/QualificationTrustPlan/PQ-13-16-v1_7-closure-review.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) + [Studio](../RepairPlan/handoff-studio.md) handoffs. Read-only commands: `git rev-parse HEAD`, scoped `git status --short`, targeted `Get-Content`, and `rg`/`Select-String` on those inputs. No owner response or external artifact evidence was available. Limits: document-only; no tests, restore, build, runtime, EDA or measurement; WinUI and its graph were not read or inspected. Status remains `Proposed` / `Blocked`, `EvidenceUnavailable`; predicate enforcement and G5 `NotRun`. Blocker: no approved grammar, reader/conformance evidence, owner choices, signatures, custody, receipts or physical collateral. Next pool: independent reader/verifier review of the v1.8 attachment crosswalk and typed limits join; owners provide actual external decisions and evidence. No approval or verdict is created.

## v1.7 revision record

Checked Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`. Inputs: [current queue](README.md), [physical phase](05-physical.md), [verdict phase](06-verdict.md), current form, [v1.6 closure review](../archive/QualificationTrustPlan/PQ-13-16-v1_6-closure-review.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) + [Studio](../RepairPlan/handoff-studio.md) handoffs. Read-only commands: `git rev-parse HEAD`, scoped `git status --short`, targeted `Get-Content`, and `rg` on those inputs. No owner response or external artifact evidence was available. Limits: document-only; no tests, restore, build, runtime, EDA or measurement; WinUI and its graph were not read or inspected. Status remains `Proposed` / `Blocked`, `EvidenceUnavailable`; predicate enforcement and G5 `NotRun`. Blocker: no approved grammar, field catalog, reader/conformance evidence, owner choices, signatures, custody, receipts or physical collateral. Next pool: independent reader/verifier review of the exhaustive map and normalization contract; owners provide actual decisions and evidence. No approval or verdict is created.

## v1.6 revision record

Checked Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; parallel Core changes were preserved. Inputs: [current queue](README.md), [v1.5 closure review](../archive/QualificationTrustPlan/PQ-13-16-v1_5-closure-review.md), current form, [v1 compatibility](PQ-13-16-v1-compatibility.md), [receipt cardinality decisions](PQ-13-16-receipt-cardinality-decisions.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) + [Studio](../RepairPlan/handoff-studio.md) handoffs.

Read-only commands: `git rev-parse HEAD`, scoped `git status --short`, targeted `Get-Content`, and `rg` on the listed documents/handoffs. Inputs were readable; no owner responses or artifact evidence were available. Limits: document-only; no tests, restore, build or runtime; WinUI and its graph were not read or inspected. Status remains `Proposed` / `Blocked`, `EvidenceUnavailable`, G5 `NotRun`. Blocker: no selected option, approved identities, signed decision, custody, receipt or versioned reader evidence. Next pool: Publishing + independent verifier review the v1.6 envelope/path/key rules; owners provide quorum, trust, collateral and compatibility records. No selection, authority or verdict is made here.

## Decision identity

```yaml
decision_id: <assigned by accountable owner; do not invent>
decision_version: <owner-assigned version>
decision_status: Pending # Pending|Approved|Rejected|Blocked; Approved is effective only after verified Complete predicate and quorum
scope_profiles: [] # exact scope values
target_implementation: <exact or unavailable>
subject_digest_rule: <canonical rule reference>
effective_revision: <exact repository/schema revision or Pending>
effective_at_utc: <RFC3339 or Pending>
supersedes_decision_id: <external id or none>
decision_scope_digest: <canonical exact decision scope digest or Pending>
decision_policy_or_requirements_digest: <approved policy/requirements digest or Pending>
decision_payload_encoding_version: <exact version or Pending>
decision_payload_raw_length: <exact byte count or Missing>
decision_payload_sha256: <64 lowercase hex or Missing>
```

## Cardinality option (select one; leave both blank until decision)

```yaml
option_a_v1_single_aggregate_evidence_row: <Undecided|Select|Reject>
option_b_new_versioned_outer_schema: <Undecided|Select|Reject>
selected_option: <Pending>
decision_rationale: <owner-authored text>
```

Option A permits one v1 evidence row for one aggregate artifact only. It makes no verified constituent-closure claim. Option B requires a new negotiated outer schema that defines nested children and receipt/cardinality rules. Neither selection itself establishes G5.

If and only if an owner later selects Option A, the decision record must preserve this boundary: it can describe the one aggregate evidence object under the exact v1 evidence/receipt semantics; it must not claim verified child inventory, per-child raw-byte proof, child custody, constituent receipt coverage, or omission/mismatch closure. These are not filled claims or an assertion that the aggregate object has been verified. Option B applicability and evidence requirements remain separately undecided.

For every field below, owners must mark its state as `Applicable`, `NotApplicableBySelectedOption`, or `RequiredButMissing`, and provide a reason/reference for the latter two states. A selected Option A must explicitly mark constituent-closure-only fields `NotApplicableBySelectedOption` and preserve the no-constituent-closure claim boundary. Option B must mark all child-closure fields applicable. An unanswered field is not implicitly not applicable.

```yaml
field_applicability_record_id: <immutable evidence ID or Missing>
field_applicability_record_digest: <raw SHA-256 or Missing>
applicability_rows: [] # exact field path, state, reason, owner, evidence ID
option_a_allowed_claims_reference: <versioned rule reference or Missing>
option_a_refused_claims_reference: <versioned rule reference or Missing>
option_b_required_field_set_reference: <versioned rule reference or Missing>
```

## Decision-field response register

Create exactly one row for every decision-bearing field path in this form, including every row of the reader migration matrix and every repeated artifact, receipt, custody and signature record. The field catalog is the exact set of form paths at `form_revision`; it must be version-bound and complete before a response can be marked complete. Do not treat omission from the register as `NotApplicable`. Role slots below are unassigned until owners provide approved identities.

```yaml
response_register_form_revision: v1.9
response_register_field_catalog_reference: <versioned field-path catalog evidence ID or Missing>
response_register_field_catalog_digest: <raw SHA-256 or Missing>
decision_field_responses: [] # one typed response row per catalog field path
required_approver_set_or_quorum_decision: <Pending|exact owner decision reference>
required_approver_set_or_quorum_evidence_id: <signed decision evidence ID or Missing>
effective_form_version: <exact version or Pending>
effective_outer_schema_id_and_version: <exact version or NotApplicableBySelectedOption>
effective_receipt_contract_id_and_version: <exact version or Missing>
effective_reader_contract_version_set: []
```

```yaml
- field_path: <exact YAML/row path from the bound field catalog>
  response_state: <Answered|NotApplicableBySelectedOption|NotApplicableByEvidenceKind|Missing|Unavailable|Blocked|Pending>
  exact_value_or_versioned_rule_reference: <exact value/reference or blank>
  unresolved_reason_and_refusal_code: <reason/code or NotApplicable>
  accountable_owner_role: <approved role slot or Pending; do not infer>
  accountable_owner_identity_ref: <approved identity reference or Missing>
  required_signer_role: <approved signer role or Pending; do not infer>
  required_approver_or_quorum_rule_ref: <exact decision reference or Pending>
  evidence_reference_ids: []
  effective_version_scope: <form/schema/receipt/reader version reference or Pending>
  applicability_decision_evidence_id: <immutable evidence ID or Missing>
  not_applicable_evidence_kind: <exact kind or NotApplicable>
  not_applicable_rule_id_and_version: <exact approved rule or NotApplicable>
  not_applicable_rule_digest: <64 lowercase hex or NotApplicable>
  not_applicable_owner_rationale: <field-specific reason or NotApplicable>
  not_applicable_owner_identity_ref: <approved identity reference or NotApplicable>
  not_applicable_owner_approval_evidence_reference_id: <signed approval reference or NotApplicable>
```

`Answered` requires an exact value or versioned rule reference and all required evidence references resolve. `NotApplicableBySelectedOption` requires the selected option and its signed applicability record; it cannot mean unknown or missing. `NotApplicableByEvidenceKind` is allowed only when the exact field path, evidence kind, versioned rule ID/digest, rationale, accountable owner and signed owner approval reference above are all present and resolve under the approved quorum. Any absent field, rule, approval or evidence makes that response `Missing` or `Blocked`; evidence kind alone never grants an exemption. `Missing`, `Unavailable`, `Blocked`, and `Pending` keep `decision_complete: false` and must have a reason and refusal/state mapping before a decision can be accepted.

## Proposed fail-closed completion predicate

This predicate is normative for this proposed form revision. The Boolean `decision_complete` and `status: Approved` are derived outputs; an owner or writer must not set either directly to bypass a failed or unevaluated check. Until a versioned reader implements and records this predicate, completion is `Pending`/`Blocked` and approval cannot be accepted.

`decision_complete = true` is permitted only when **all** conditions below are verified against the same immutable decision payload, exact effective form/schema/receipt/reader versions, and selected option:

1. The field-path catalog is versioned and digest-bound to the exact form revision. Every catalog field and every repeated migration, artifact, receipt, custody, signature and evidence row has exactly one response; there are no duplicate or unknown paths, and no catalog omissions.
2. Every applicable response is `Answered` with an exact value or versioned rule reference. There are zero `Pending`, `Missing`, `Unavailable`, or `Blocked` response/evidence states. Every `NotApplicableBySelectedOption` is covered by the signed selected-option applicability record. Option A keeps all constituent-closure fields explicitly not applicable and does not claim child closure.
3. Every `NotApplicableByEvidenceKind` is backed by an exact versioned rule that names the field path and evidence kind, an owner-authored reason, immutable evidence references for the rule and kind, and the accountable owner's approval under the selected signer/quorum policy. If the evidence kind or rule is unresolved, the response remains `Missing`/`Blocked`; kind alone never grants an exemption.
4. The required approver-role set or quorum rule is fixed in a signed decision before evaluation. Each required signer is identified by approved identity/key reference, and all required signatures verify over the exact canonical decision payload and its field-catalog, selected-option, scope, policy/requirements and effective-version digests. Trust and revocation lookups are current under the approved rule. Missing, invalid, expired or revoked required signatures fail the predicate.
5. Every applicable evidence reference resolves through the approved controlled-link resolver to immutable original bytes; declared raw length and SHA-256 match a fresh read/rehash. Owner, custodian transitions, recipient, signer and trust/revocation references resolve as required by the artifact kind. Required custody rows and receipts are complete and bind the same scope/attempt tuple. An unresolved, omitted, mismatched or untrusted reference fails the predicate.
6. The receipt cardinality/coverage choice is explicit and versioned for the selected option. Every applicable receipt and signature has the required count and trusted role, binds the required bytes/tuple, and satisfies expiry, revocation, replay and omission rules. No aggregate digest or parent reference silently substitutes for child proof.
7. The reader/writer migration matrix covers every supported pair, and every unsupported pair has an explicit refusal code/state. The applicable reader contract and legacy refusal behavior are versioned, signed and accepted for the effective revision; a blank or partial matrix fails the predicate.
8. Approved limits and pre-allocation rules are referenced and digest-bound for each applicable layer. The effective version tuple is internally consistent, and all independent checks required by this decision record have an actual accepted evidence reference.
9. The predicate evaluation itself is recorded by the authorized independent decision reader against the exact payload digest, with a result and refusal list. The signed decision cannot self-attest this evaluation or make an unevaluated predicate true.

Any false, unresolved, unavailable or unevaluated condition forces `decision_complete = false` and decision `Pending` or `Blocked` with reason codes. `status: Approved` is allowed only when the predicate result is verified `Complete` and the required owner quorum signatures verify. `Rejected` still requires a signed owner decision and reason; it does not imply completion or G5 success. This form-level decision never sets G5 to `Passed`, issues a PQ verdict, or grants runtime/writer authority.

```yaml
completion_predicate_id: <versioned rule ID or Missing>
completion_predicate_version: <exact version or Pending>
completion_predicate_result: <Pending|Complete|Incomplete|Blocked|NotRun>
completion_predicate_evaluator_identity_ref: <approved independent reader identity or Missing>
completion_predicate_evaluation_evidence_id: <immutable evidence ID or Missing>
completion_predicate_payload_sha256: <64 lowercase hex or Missing>
completion_predicate_reason_codes: []
completion_predicate_evaluator_key_id: <approved independent evaluator key reference or Missing>
completion_predicate_signed_at_utc: <RFC3339 or Missing>
completion_predicate_expires_at_utc: <RFC3339 or Missing>
completion_predicate_revocation_lookup_evidence_id: <immutable evidence ID or Missing>
completion_predicate_evaluation_media_type_version: <exact media type/version or Missing>
completion_predicate_evaluation_raw_length: <exact byte count or Missing>
completion_predicate_evaluation_sha256: <64 lowercase hex or Missing>
completion_predicate_evaluation_signature_artifact_id: <immutable evidence ID or Missing>
completion_predicate_evaluation_signature_link: <controlled evidence link or Missing>
completion_predicate_evaluation_signature_raw_length: <exact byte count or Missing>
completion_predicate_evaluation_signature_bytes: <detached evaluation signature bytes or Missing>
completion_predicate_evaluation_signature_sha256: <64 lowercase hex or Missing>
completion_predicate_decision_complete: <reader-derived Boolean or NotRun>
completion_predicate_form_status: <reader-derived status or NotRun>
```

These are source fields for the one detached predicate evaluation record. The final-disposition copies of `completion_predicate_*`, `decision_complete`, and `form_status` are display mirrors only; they must equal the verified attachment or remain `NotRun`/`Blocked`, and are never alternative inputs or self-attestation.

The form is normalized into one canonical YAML root inside one canonical outer envelope before field coverage, signing or predicate evaluation. The envelope carries one root payload, detached approval-signature attachments, and one detached predicate-evaluation attachment. Those three members have distinct schemas and namespaces:

```yaml
pq_13_16_signed_envelope:
  envelope_schema: pq-13-16-signed-envelope/v1.9
  envelope_encoding_version: <exact canonical outer-envelope encoding or Missing>
  decision_payload:
    pq_13_16_approval_decision: <complete canonical decision-root object below>
  decision_payload_raw_length: <exact unsignedBytes length or Missing>
  decision_payload_sha256: <SHA-256 of exact unsignedBytes or Missing>
  approval_signature_attachments: {} # map keyed by approval_slot_id; detached from unsignedBytes
  predicate_evaluation_attachment: <detached evaluation record or NotRun>
```

The decision root is one complete mapping. Each key below is required; its members are the corresponding form-section fields, mapped by the field catalog. `{}` and `[]` in this template indicate an empty initial fillable value, not an approved empty set; empty is valid only where the bound catalog allows zero cardinality or a signed applicability row makes that exact field N/A.

The field catalog must assign every decision-bearing form field to exactly one root member or one keyed descendant, and must assign no field twice. Any unassigned, multiply assigned or unknown source field makes the root incomplete. A key listed as a root member cannot be omitted because its source section is empty; it must contain an explicit zero-cardinality/N/A record or remain unresolved.

```yaml
 pq_13_16_approval_decision:
  form_schema: pq-13-16-version-approval-form/v1.9
  decision_identity: {}
  cardinality_option: {}
  field_applicability:
    field_applicability_record_id: <exact source field>
    field_applicability_record_digest: <exact source field>
    applicability_rows_by_field_path: {}
    option_a_allowed_claims_reference: <exact source field>
    option_a_refused_claims_reference: <exact source field>
    option_b_required_field_set_reference: <exact source field>
  response_register:
    response_register_form_revision: <exact source field>
    response_register_field_catalog_reference: <exact source field>
    response_register_field_catalog_digest: <exact source field>
    decision_field_responses_by_field_path: {}
    effective_form_version: <exact source field>
    effective_outer_schema_id_and_version: <exact source field>
    effective_receipt_contract_id_and_version: <exact source field>
    effective_reader_contract_version_set: []
  scope_and_child_set: {}
  custody_and_recipient:
    custody_policy: {} # all custody rule fields in the Custody section
    per_artifact_custody_by_artifact_id: {}
  receipt_cardinality_and_binding: {}
  migration_and_reader_behavior:
    migration_policy: {} # all version/refusal/rollback fields in the Migration section
    migration_rows_by_writer_then_reader: {} # nested writer key then reader key
  accountable_owners_and_required_evidence: {}
  evidence_references_by_reference_id: {} # every row is included; no kind/status filtering
  signer_requirements:
    required_approver_set_or_quorum_decision: <exact source field>
    required_approver_set_or_quorum_evidence_id: <exact source field>
    approval_quorum_rule: <exact source field>
    signing_payload_encoding_and_covered_bytes: <exact source field>
    approval_expiry_and_revocation_rule: <exact source field>
    required_approver_slots_by_slot_id: {}
```

## Proposed source-to-root leaf map and normalization

This map is version-bound to `pq-13-16-version-approval-form/v1.9`. `src.<section>` names the corresponding titled input block in this form; `[*]` denotes one instance of that block's displayed row prototype, not an array index or identity. Curly-brace tokens are substituted only after validating and RFC 6901 escaping the exact row identity. Every source field below has exactly one canonical destination. Root leaf paths are relative to `/pq_13_16_signed_envelope/decision_payload/pq_13_16_approval_decision` unless a row explicitly says `envelope`. A row's field value is copied without coercion; derived IDs or defaults are forbidden.

| Predicate input/source field | Canonical root leaf |
|---|---|
| P1 `src.decision_field_responses[*].field_path` | `/response_register/decision_field_responses_by_field_path/{field_path}/field_path` |
| P1 `src.decision_field_responses[*].response_state` | `/response_register/decision_field_responses_by_field_path/{field_path}/response_state` |
| P1 `src.decision_field_responses[*].exact_value_or_versioned_rule_reference` | `/response_register/decision_field_responses_by_field_path/{field_path}/exact_value_or_versioned_rule_reference` |
| P1 `src.decision_field_responses[*].unresolved_reason_and_refusal_code` | `/response_register/decision_field_responses_by_field_path/{field_path}/unresolved_reason_and_refusal_code` |
| P1 `src.decision_field_responses[*].accountable_owner_role` | `/response_register/decision_field_responses_by_field_path/{field_path}/accountable_owner_role` |
| P1 `src.decision_field_responses[*].accountable_owner_identity_ref` | `/response_register/decision_field_responses_by_field_path/{field_path}/accountable_owner_identity_ref` |
| P1 `src.decision_field_responses[*].required_signer_role` | `/response_register/decision_field_responses_by_field_path/{field_path}/required_signer_role` |
| P1 `src.decision_field_responses[*].required_approver_or_quorum_rule_ref` | `/response_register/decision_field_responses_by_field_path/{field_path}/required_approver_or_quorum_rule_ref` |
| P1 `src.decision_field_responses[*].evidence_reference_ids` | `/response_register/decision_field_responses_by_field_path/{field_path}/evidence_reference_ids` |
| P1 `src.decision_field_responses[*].effective_version_scope` | `/response_register/decision_field_responses_by_field_path/{field_path}/effective_version_scope` |
| P1 `src.decision_field_responses[*].applicability_decision_evidence_id` | `/response_register/decision_field_responses_by_field_path/{field_path}/applicability_decision_evidence_id` |
| P1/P3 `src.decision_field_responses[*].not_applicable_evidence_kind` | `/response_register/decision_field_responses_by_field_path/{field_path}/not_applicable_evidence_kind` |
| P3 `src.decision_field_responses[*].not_applicable_rule_id_and_version` | `/response_register/decision_field_responses_by_field_path/{field_path}/not_applicable_rule_id_and_version` |
| P3 `src.decision_field_responses[*].not_applicable_rule_digest` | `/response_register/decision_field_responses_by_field_path/{field_path}/not_applicable_rule_digest` |
| P3 `src.decision_field_responses[*].not_applicable_owner_rationale` | `/response_register/decision_field_responses_by_field_path/{field_path}/not_applicable_owner_rationale` |
| P3 `src.decision_field_responses[*].not_applicable_owner_identity_ref` | `/response_register/decision_field_responses_by_field_path/{field_path}/not_applicable_owner_identity_ref` |
| P3 `src.decision_field_responses[*].not_applicable_owner_approval_evidence_reference_id` | `/response_register/decision_field_responses_by_field_path/{field_path}/not_applicable_owner_approval_evidence_reference_id` |
| P1 `src.response_register.response_register_form_revision` | `/response_register/response_register_form_revision` |
| P1 `src.response_register.response_register_field_catalog_reference` | `/response_register/response_register_field_catalog_reference` |
| P1 `src.response_register.response_register_field_catalog_digest` | `/response_register/response_register_field_catalog_digest` |
| P1 `src.response_register.required_approver_set_or_quorum_decision` | `/signer_requirements/required_approver_set_or_quorum_decision` |
| P1/P4 `src.response_register.required_approver_set_or_quorum_evidence_id` | `/signer_requirements/required_approver_set_or_quorum_evidence_id` |
| P1 `src.response_register.effective_form_version` | `/response_register/effective_form_version` |
| P1/P8 `src.response_register.effective_outer_schema_id_and_version` | `/response_register/effective_outer_schema_id_and_version` |
| P1/P6/P8 `src.response_register.effective_receipt_contract_id_and_version` | `/response_register/effective_receipt_contract_id_and_version` |
| P1/P7 `src.response_register.effective_reader_contract_version_set` | `/response_register/effective_reader_contract_version_set` |
| P2 `src.cardinality.option_a_v1_single_aggregate_evidence_row` | `/cardinality_option/option_a_v1_single_aggregate_evidence_row` |
| P2 `src.cardinality.option_b_new_versioned_outer_schema` | `/cardinality_option/option_b_new_versioned_outer_schema` |
| P2 `src.cardinality.selected_option` | `/cardinality_option/selected_option` |
| P2 `src.cardinality.decision_rationale` | `/cardinality_option/decision_rationale` |
| P2 `src.field_applicability.field_applicability_record_id` | `/field_applicability/field_applicability_record_id` |
| P2 `src.field_applicability.field_applicability_record_digest` | `/field_applicability/field_applicability_record_digest` |
| P2 `src.applicability_rows[*].field_path` | `/field_applicability/applicability_rows_by_field_path/{field_path}/field_path` |
| P2 `src.applicability_rows[*].state` | `/field_applicability/applicability_rows_by_field_path/{field_path}/state` |
| P2/P3 `src.applicability_rows[*].reason` | `/field_applicability/applicability_rows_by_field_path/{field_path}/reason` |
| P2/P3 `src.applicability_rows[*].owner` | `/field_applicability/applicability_rows_by_field_path/{field_path}/owner` |
| P2/P3 `src.applicability_rows[*].evidence_id` | `/field_applicability/applicability_rows_by_field_path/{field_path}/evidence_id` |
| P2 `src.field_applicability.option_a_allowed_claims_reference` | `/field_applicability/option_a_allowed_claims_reference` |
| P2 `src.field_applicability.option_a_refused_claims_reference` | `/field_applicability/option_a_refused_claims_reference` |
| P2 `src.field_applicability.option_b_required_field_set_reference` | `/field_applicability/option_b_required_field_set_reference` |
| P4 `src.decision_identity.decision_id`, `.decision_version`, `.decision_status`, `.scope_profiles`, `.target_implementation`, `.subject_digest_rule`, `.effective_revision`, `.effective_at_utc`, `.supersedes_decision_id` | Same-named leaves under `/decision_identity/` |
| P4 `src.decision_identity.decision_scope_digest` | `/decision_identity/decision_scope_digest` |
| P4 `src.decision_identity.decision_policy_or_requirements_digest` | `/decision_identity/decision_policy_or_requirements_digest` |
| P4 `src.decision_identity.decision_payload_encoding_version` | `/decision_identity/decision_payload_encoding_version` |
| P4 `src.decision_identity.decision_payload_raw_length`, `.decision_payload_sha256` | `/pq_13_16_signed_envelope/decision_payload_raw_length`; `/pq_13_16_signed_envelope/decision_payload_sha256` (envelope outputs, not root leaves) |
| P4 `src.signed_decision_record.signing_payload_encoding_and_covered_bytes` | `/signer_requirements/signing_payload_encoding_and_covered_bytes` |
| P4 `src.signed_decision_record.approval_quorum_rule` | `/signer_requirements/approval_quorum_rule` |
| P4 `src.signed_decision_record.approval_expiry_and_revocation_rule` | `/signer_requirements/approval_expiry_and_revocation_rule` |
| P4 `src.signed_decision_record.signed_decision_record_id`, `.signed_decision_record_link`, `.signed_decision_record_media_type_version`, `.signed_decision_raw_length`, `.signed_decision_sha256` | Out-of-band `/out_of_band_envelope_artifact_registry_entry/envelope_artifact_id`, `/controlled_envelope_link`, `/envelope_media_type_version`, `/envelope_raw_length`, `/envelope_sha256`, respectively; none is serialized inside the envelope artifact it identifies |
| P4 `src.required_approver_role_slots[*].approval_slot_id` | `/signer_requirements/required_approver_slots_by_slot_id/{approval_slot_id}/approval_slot_id` |
| P4 `src.required_approver_role_slots[*].required_role`, `.quorum_group_id`, `.slot_requirement`, `.effective_version_scope` | Same-named leaves under `/signer_requirements/required_approver_slots_by_slot_id/{approval_slot_id}/` |
| P5 `src.evidence_references[*].evidence_reference_id` | `/evidence_references_by_reference_id/{evidence_reference_id}/evidence_reference_id` |
| P5 `src.evidence_references[*].supports_form_field_paths`, `.controlled_evidence_link`, `.immutable_evidence_id`, `.evidence_kind`, `.media_type_and_version`, `.raw_byte_length`, `.raw_sha256`, `.custodian_identity_ref`, `.intended_recipient_identity_and_audience`, `.signer_identity_and_key_ref`, `.detached_signature_evidence_reference_id`, `.trust_and_revocation_lookup_reference_id`, `.evidence_state`, `.unresolved_reason_and_refusal_code`, `.effective_version_scope` | Same-named leaves under `/evidence_references_by_reference_id/{evidence_reference_id}/` |
| P5 each scalar/list member of `src.custody` (`source_owner_authority`, `custodian_chain_rule`, `recipient_identity_and_audience`, `transfer_id_and_timestamp_rule`, `custody_evidence_ids`, `trust_root_reference`, `revocation_source_and_freshness`, `raw_bytes_retention_and_access`, `custody_gap_refusal`, `custody_record_schema_version`, `custody_record_encoding_and_digest_rule`, `custody_authentication_rule`, `recipient_scope_and_audience_binding`, `custody_lookup_observation_and_freshness_rule`) | For each listed field `f`: `/custody_and_recipient/custody_policy/f` |
| P5 `src.per_artifact_custody_rows[*].artifact_evidence_id` | `/custody_and_recipient/per_artifact_custody_by_artifact_id/{artifact_evidence_id}/artifact_evidence_id` |
| P5 `src.per_artifact_custody_rows[*].artifact_raw_length`, `.artifact_raw_sha256`, `.source_owner_identity_ref`, `.custodian_transition_refs`, `.authenticated_recipient_ref`, `.transfer_id`, `.transfer_time_utc`, `.transition_signer_key_refs`, `.trust_and_revocation_lookup_evidence_ids`, `.applicable_scope_attempt_binding_ref`, `.custody_result` | Same-named leaves under `/custody_and_recipient/per_artifact_custody_by_artifact_id/{artifact_evidence_id}/` |
| P6 each field in `src.receipt_cardinality_and_binding` (`receipt_model`, `aggregate_receipt_cardinality`, `per_child_receipt_cardinality`, `closure_receipt_cardinality`, `receipt_signer_roles`, `independent_g5_signer_role`, `receipt_schema_id_and_version`, `receipt_signer_identity_and_key_refs`, `receipt_trust_and_revocation_evidence_ids`, `receipt_signed_fields`, `covered_child_set_rule`, `parent_manifest_receipt_coverage_rule`, `detached_signature_receipt_coverage_rule`, `receipt_artifact_self_reference_rule`, `receipt_child_mapping_rule`, `nonce_uniqueness_scope_and_consumption`, `receipt_and_signature_inventory_rule`, `replay_nonce_and_receipt_rule`, `expiry_and_revocation_rule`, `omission_invalidation_rule`, `digest_or_tuple_mismatch_invalidation_rule`, `partial_delivery_state`) | For each listed field `f`: `/receipt_cardinality_and_binding/f` |
| P7 each policy field in `src.migration` (`v1_bytes_and_meaning_preserved`, `v1_mapping_rule`, `new_outer_schema_id_and_version`, `new_to_v1_reference_rule`, `legacy_reader_behavior_on_new_version`, `legacy_reader_reason_code`, `new_reader_behavior_on_missing_closure`, `unknown_version_behavior`, `rollback_and_coexistence_window`) | For each listed field `f`: `/migration_and_reader_behavior/migration_policy/f` |
| P7 `src.reader_version_migration_matrix[*].writer_schema_id_and_version` | `/migration_and_reader_behavior/migration_rows_by_writer_then_reader/{writer_schema_id_and_version}/{reader_id_and_version}/writer_schema_id_and_version` |
| P7 `src.reader_version_migration_matrix[*].reader_id_and_version` | `/migration_and_reader_behavior/migration_rows_by_writer_then_reader/{writer_schema_id_and_version}/{reader_id_and_version}/reader_id_and_version` |
| P7 `src.reader_version_migration_matrix[*].artifact_form`, `.accepted`, `.parse_and_signature_bytes_rule`, `.closure_reference_and_digest_rule`, `.refusal_code_and_state`, `.activation_revision`, `.rollback_or_coexistence_end`, `.owner_and_evidence_ids` | Same-named leaves under `/migration_and_reader_behavior/migration_rows_by_writer_then_reader/{writer_schema_id_and_version}/{reader_id_and_version}/` |
| P8 `src.scope_and_child_set.canonical_binding_record_id`, `.canonical_binding_record_digest`, `.exact_profile_operation_target_runtime`, `.binding_equality_rule`, `.missing_invocation_or_claim_refusal`, `.canonical_encoding_version`, `.canonical_byte_grammar_reference`, `.field_order_and_types`, `.text_normalization_rule`, `.integer_and_length_encoding`, `.null_absent_empty_rule`, `.sort_key_and_tie_break_rule`, `.hash_domain_and_version_prefix`, `.empty_set_encoding`, `.digest_covered_fields`, `.parent_relation_encoding_rule`, `.digest_algorithm`, `.digest_output_encoding`, `.child_set_digest_algorithm_and_bytes`, `.canonical_test_vectors_evidence_id`, `.canonical_test_vectors_raw_length`, `.canonical_test_vectors_sha256` | Same-named leaves under `/scope_and_child_set/` |
| P8 `src.scope_and_child_set.limits_manifest_evidence_id` | `/scope_and_child_set/limits_manifest_evidence_id`, typed as an exact `evidence_reference_id` map key; joined row path `/evidence_references_by_reference_id/{escaped(limits_manifest_evidence_id)}` with exact equality to that row's `evidence_reference_id` member |
| P8 `src.scope_and_child_set.applies_to_profiles`, `.applies_to_pq_ids`, `.subject_binding_fields`, `.policy_scope_attempt_fields` | Same-named leaves under `/scope_and_child_set/`; these fields define the exact subject/policy/scope/attempt tuple inputs consumed by the equality rule |
| P9 all `src.completion_predicate_*` fields | One-to-one detached `predicate_evaluation_attachment` members are enumerated in the source-to-envelope crosswalk below; derived completion/status fields are reader outputs only, not owner-authored fields |

The named section mappings above are exhaustive for fields read by predicate clauses P1–P9. Unlisted form fields that are still decision-bearing remain mapped by the field catalog and the ordinary root-member table; this predicate table does not authorize dropping them. `decision_payload_raw_length/SHA`, detached signatures, evaluation record/signature and final envelope artifact metadata are not root fields; their envelope/registry paths are explicitly identified above and below. Final `g5_outcome` is outside this predicate and remains `NotRun`.

In a table cell that lists multiple source member names and says “for each listed field `f`”, each listed name is an individual source path and maps only to the same-name destination leaf under the stated parent. This expansion rule is literal and closed over the names printed in that cell; it does not permit additional inferred fields.

### Detached source-to-envelope member crosswalk

These are source fields in addition to the signed root; they are serialized only under the named detached envelope member. Every path below is exact and one-to-one. The approval attachment key must equal its `approval_slot_id`, and that slot must resolve to one root `required_approver_slots_by_slot_id` row. The registered root slot supplies the required role; the attachment's payload digest binds the complete decision scope, so a detached free-form `approval_scope` value is not accepted. `signer_identity_ref` and `key_id` must match owner-provided identity/key evidence; trust root is a separately referenced evidence row. No metadata is derived from a filename or artifact label.

| Exact source field | Exact detached envelope member | Check |
|---|---|---|
| `src.approver_signatures[*].approval_slot_id` | `/pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/approval_slot_id` and map key `{approval_slot_id}` | Key, value and exactly one registered root slot equal |
| `src.approver_signatures[*].signed_payload_sha256` | `.../{approval_slot_id}/signed_payload_sha256` | Equals envelope `decision_payload_sha256` |
| `src.approver_signatures[*].signer_identity_ref` | `.../{approval_slot_id}/signer_identity_ref` | Exact owner-provided identity reference |
| `src.approver_signatures[*].key_id` | `.../{approval_slot_id}/key_id` | Exact owner-provided key reference |
| `src.approver_signatures[*].signer_trust_root_evidence_reference_id` | `.../{approval_slot_id}/signer_trust_root_evidence_reference_id` | Resolves by evidence-reference key to one trusted-root evidence row |
| `src.approver_signatures[*].algorithm` | `.../{approval_slot_id}/algorithm` | Exact owner-approved algorithm/version |
| `src.approver_signatures[*].signed_at_utc` | `.../{approval_slot_id}/signed_at_utc` | Exact signed timestamp |
| `src.approver_signatures[*].expires_at_utc` | `.../{approval_slot_id}/expires_at_utc` | Exact expiry timestamp |
| `src.approver_signatures[*].revocation_lookup_evidence_id` | `.../{approval_slot_id}/revocation_lookup_evidence_id` | Resolves to the exact lookup evidence row and key |
| `src.approver_signatures[*].signature_artifact_id` | `.../{approval_slot_id}/signature_artifact_id` | Same immutable artifact ID as its evidence reference |
| `src.approver_signatures[*].signature_link` | `.../{approval_slot_id}/signature_link` | Same controlled link as its evidence reference |
| `src.approver_signatures[*].signature_media_type_version` | `.../{approval_slot_id}/signature_media_type_version` | Exact media type/version |
| `src.approver_signatures[*].signature_raw_length` | `.../{approval_slot_id}/signature_raw_length` | Equals raw detached byte length |
| `src.approver_signatures[*].signature_sha256` | `.../{approval_slot_id}/signature_sha256` | Equals SHA-256 of exact detached signature bytes |
| `src.approver_signatures[*].signature_bytes` | `.../{approval_slot_id}/signature_bytes` | Exact raw bytes; serialization representation is fixed by the accepted envelope grammar |
| `src.completion_predicate_payload_sha256` | `/pq_13_16_signed_envelope/predicate_evaluation_attachment/unsigned_payload_sha256` | Equals envelope `decision_payload_sha256` |
| `src.completion_predicate_id` | `.../predicate_id` | Exact versioned rule ID |
| `src.completion_predicate_version` | `.../predicate_version` | Exact rule version |
| `src.completion_predicate_result` | `.../result` | Exact reader result enum |
| `src.completion_predicate_reason_codes` | `.../reason_codes` | Exact complete refusal/result code list |
| `src.completion_predicate_evaluator_identity_ref` | `.../evaluator_identity_ref` | Exact independent reader identity |
| `src.completion_predicate_evaluator_key_id` | `.../evaluator_key_id` | Exact owner-approved evaluator key reference |
| `src.completion_predicate_signed_at_utc` | `.../signed_at_utc` | Exact evaluation signature time |
| `src.completion_predicate_expires_at_utc` | `.../expires_at_utc` | Exact evaluation expiry |
| `src.completion_predicate_revocation_lookup_evidence_id` | `.../revocation_lookup_evidence_id` | Resolves to exact lookup evidence row and key |
| `src.completion_predicate_evaluation_evidence_id` | `.../evaluation_evidence_id` | Same immutable evaluation-record ID as its evidence reference |
| `src.completion_predicate_evaluation_media_type_version` | `.../evaluation_media_type_version` | Exact media type/version |
| `src.completion_predicate_evaluation_raw_length` | `.../evaluation_raw_length` | Equals exact raw evaluation-record bytes length |
| `src.completion_predicate_evaluation_sha256` | `.../evaluation_sha256` | Equals SHA-256 of exact evaluation-record bytes |
| `src.completion_predicate_evaluation_signature_artifact_id` | `.../evaluation_signature_artifact_id` | Same immutable artifact ID as its evidence reference |
| `src.completion_predicate_evaluation_signature_link` | `.../evaluation_signature_link` | Same controlled link as its evidence reference |
| `src.completion_predicate_evaluation_signature_raw_length` | `.../evaluation_signature_raw_length` | Equals exact detached evaluation-signature byte length |
| `src.completion_predicate_evaluation_signature_bytes` | `.../evaluation_signature_bytes` | Exact raw detached bytes; encoding fixed by accepted envelope grammar |
| `src.completion_predicate_evaluation_signature_sha256` | `.../evaluation_signature_sha256` | Equals SHA-256 of exact detached evaluation-signature bytes |
| Reader-derived `completion_predicate_decision_complete` | `.../decision_complete` | Reader writes only after evaluating the signed root; source placeholder is not authority |
| Reader-derived `completion_predicate_form_status` | `.../form_status` | Reader writes only; no manual promotion |

The ellipsis in a path above means the literal common prefix `/pq_13_16_signed_envelope/approval_signature_attachments` or `/pq_13_16_signed_envelope/predicate_evaluation_attachment` as named in that row; it is not a wildcard or omitted member. The separate `detached_attachment_member_paths` inventory remains the complete destination-leaf list. These fields are Proposed and blank/Missing until actual artifacts arrive.

### Deterministic row-to-map projection

Before constructing a canonical root, the reader validates every source collection in full and builds a temporary list of `(validatedKey, originalRow)` pairs. It must not insert into a dictionary/map before validating all keys. For each row, the source key field named below is required, nonempty, valid under the versioned identifier grammar, and exactly equal (same Unicode scalar sequence; no case folding or Unicode normalization) to the row's corresponding identity field. Missing, invalid, repeated, decoded-duplicate or destination-colliding keys reject the whole payload; no overwrite, merge, first-row-wins, last-row-wins, or row dropping is allowed. Compare decoded identities before construction and confirm each emitted member key decodes to the row identity exactly once.

| Source collection | Canonical destination | Key field and required row/value equality |
|---|---|---|
| `src.applicability_rows[]` | `/field_applicability/applicability_rows_by_field_path/{escaped-key}` | `field_path` equals row `field_path` |
| `src.decision_field_responses[]` | `/response_register/decision_field_responses_by_field_path/{escaped-key}` | `field_path` equals row `field_path` |
| `src.per_artifact_custody_rows[]` | `/custody_and_recipient/per_artifact_custody_by_artifact_id/{escaped-key}` | `artifact_evidence_id` equals row `artifact_evidence_id` |
| `src.reader_version_migration_matrix[]` | `/migration_and_reader_behavior/migration_rows_by_writer_then_reader/{escaped-writer}/{escaped-reader}` | Both `writer_schema_id_and_version` and `reader_id_and_version` equal their row fields; each level is separately unique |
| `src.required_approver_role_slots[]` | `/signer_requirements/required_approver_slots_by_slot_id/{escaped-key}` | `approval_slot_id` equals row `approval_slot_id`; unique across all roles |
| `src.evidence_references[]` | `/evidence_references_by_reference_id/{escaped-key}` | `evidence_reference_id` equals row `evidence_reference_id`; all rows retained regardless of kind/status |
| `src.approver_signatures[]` | envelope `/approval_signature_attachments/{escaped-key}` | `approval_slot_id` equals attachment map key and exactly one registered required slot |
| `src.signed_decision_record.signed_decision_record_*` | Out-of-band `/out_of_band_envelope_artifact_registry_entry/*` | ID, link, media type/version, raw length and SHA map positionally as specified in the P4 table; registry is not self-embedded |

Each stable path token applies RFC 6901 escaping in this order: `~` → `~0`, then `/` → `~1`. Decode exactly once for identity comparison; reject malformed escapes, empty tokens, duplicate raw IDs and duplicate decoded IDs. Preserve the identifier's exact validated Unicode scalar sequence. For each constructed map, sort emitted member names by unsigned lexicographic UTF-8 bytes of the escaped member token; for the reader/writer map, sort each level independently. This order rule is Proposed and must be fixed by the accepted encoding grammar and conformance vectors before signing. Source array order is ignored only after full duplicate validation; it never chooses a winner or identity. Scalar/list fields that are not projected into a keyed map retain their declared type and use the accepted canonical serializer's ordering rule.

### Collision and coverage refusal

The field catalog must enumerate every source path and its single destination path at this form revision. If two source paths target the same destination, a source path has zero or multiple destinations, an unknown source field is present, a required source member is missing, two rows normalize to one key, a row identity differs from its proposed key, or any row is omitted, the reader refuses before canonical serialization/signature verification with `Incomplete` or `Blocked` and a versioned reason code. It never silently resolves collision by order. Map construction is all-or-nothing. The exact refusal code vocabulary and acceptance of this normalization rule remain owner/verifier decisions; this proposal supplies no authority or positive result.

The exact paths below cover every predicate input member and every detached attachment member. Repeated rows use stable keys, never positions or implicit wildcards:

```yaml
root_member_paths:
  decision_identity: /pq_13_16_approval_decision/decision_identity
  option_and_rationale: /pq_13_16_approval_decision/cardinality_option
  applicability_and_na_basis: /pq_13_16_approval_decision/field_applicability/applicability_rows_by_field_path/{field_path}
  field_catalog_and_effective_versions: /pq_13_16_approval_decision/response_register
  response_rows: /pq_13_16_approval_decision/response_register/decision_field_responses_by_field_path/{field_path}
  subject_policy_scope_attempt_and_child_set: /pq_13_16_approval_decision/scope_and_child_set
  canonical_encoding_and_test_vectors: /pq_13_16_approval_decision/scope_and_child_set
  custody_rules_and_rows: /pq_13_16_approval_decision/custody_and_recipient
  custody_artifact_row: /pq_13_16_approval_decision/custody_and_recipient/per_artifact_custody_by_artifact_id/{artifact_evidence_id}
  receipt_cardinality_and_coverage: /pq_13_16_approval_decision/receipt_cardinality_and_binding
  migration_and_legacy_refusal: /pq_13_16_approval_decision/migration_and_reader_behavior
  reader_writer_pair: /pq_13_16_approval_decision/migration_and_reader_behavior/migration_rows_by_writer_then_reader/{writer_schema_id_and_version}/{reader_id_and_version}
  accountable_owner_slots: /pq_13_16_approval_decision/accountable_owners_and_required_evidence
  every_evidence_reference: /pq_13_16_approval_decision/evidence_references_by_reference_id/{evidence_reference_id}
  signer_and_quorum_requirements: /pq_13_16_approval_decision/signer_requirements
  required_approver_slot: /pq_13_16_approval_decision/signer_requirements/required_approver_slots_by_slot_id/{approval_slot_id}
  # Each predicate clause resolves to this exact complete value or keyed collection.
  predicate_1_catalog_revision_and_exact_field_coverage: /pq_13_16_approval_decision/response_register
  predicate_2_response_states_and_selected_option_na: /pq_13_16_approval_decision/field_applicability
  predicate_3_evidence_kind_na_rule_reason_owner_approval: /pq_13_16_approval_decision/response_register/decision_field_responses_by_field_path/{field_path}
  predicate_4_quorum_signer_trust_revocation_and_payload_binding: /pq_13_16_approval_decision/signer_requirements
  predicate_5_evidence_bytes_custody_recipient_scope_attempt: /pq_13_16_approval_decision/evidence_references_by_reference_id/{evidence_reference_id}
  predicate_5_per_artifact_custody_transition: /pq_13_16_approval_decision/custody_and_recipient/per_artifact_custody_by_artifact_id/{artifact_evidence_id}
  predicate_6_receipt_cardinality_coverage_expiry_revocation_replay: /pq_13_16_approval_decision/receipt_cardinality_and_binding
  predicate_7_reader_writer_matrix_legacy_refusal: /pq_13_16_approval_decision/migration_and_reader_behavior
  predicate_8_limits_preallocation_and_effective_version_tuple: /pq_13_16_approval_decision/scope_and_child_set
  predicate_9_independent_evaluation_payload_and_result: /pq_13_16_signed_envelope/predicate_evaluation_attachment
predicate_and_envelope_paths:
  envelope_schema: /pq_13_16_signed_envelope/envelope_schema
  envelope_encoding_version: /pq_13_16_signed_envelope/envelope_encoding_version
  decision_payload_root: /pq_13_16_signed_envelope/decision_payload/pq_13_16_approval_decision
  decision_payload_raw_length: /pq_13_16_signed_envelope/decision_payload_raw_length
  decision_payload_sha256: /pq_13_16_signed_envelope/decision_payload_sha256
  approval_signature_attachment_map: /pq_13_16_signed_envelope/approval_signature_attachments
  approval_signature_attachment: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}
  approval_signature_payload_digest: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/signed_payload_sha256
  approval_signature_bytes_and_raw_pin: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}
  approval_signer_identity_key_algorithm: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}
  approval_signer_time_expiry_revocation: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}
  predicate_evaluation_attachment: /pq_13_16_signed_envelope/predicate_evaluation_attachment
  predicate_id_version_result: /pq_13_16_signed_envelope/predicate_evaluation_attachment
  predicate_payload_digest: /pq_13_16_signed_envelope/predicate_evaluation_attachment/unsigned_payload_sha256
  predicate_evaluator_identity_key: /pq_13_16_signed_envelope/predicate_evaluation_attachment
  predicate_evaluation_evidence_pin: /pq_13_16_signed_envelope/predicate_evaluation_attachment
  predicate_evaluation_signature: /pq_13_16_signed_envelope/predicate_evaluation_attachment
  decision_complete_and_form_status: /pq_13_16_signed_envelope/predicate_evaluation_attachment
  predicate_reason_codes: /pq_13_16_signed_envelope/predicate_evaluation_attachment/reason_codes
```

Every detached attachment member is addressed by this complete leaf-path map; no attachment field is implicit:

```yaml
detached_attachment_member_paths:
  signature_slot_id: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/approval_slot_id
  signature_payload_sha256: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/signed_payload_sha256
  signature_identity: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/signer_identity_ref
  signature_key_id: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/key_id
  signature_trust_root_evidence_reference_id: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/signer_trust_root_evidence_reference_id
  signature_algorithm: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/algorithm
  signature_signed_at: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/signed_at_utc
  signature_expiry: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/expires_at_utc
  signature_revocation_lookup: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/revocation_lookup_evidence_id
  signature_artifact_id: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/signature_artifact_id
  signature_link: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/signature_link
  signature_media_type_version: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/signature_media_type_version
  signature_raw_length: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/signature_raw_length
  signature_sha256: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/signature_sha256
  signature_bytes: /pq_13_16_signed_envelope/approval_signature_attachments/{approval_slot_id}/signature_bytes
  eval_payload_sha256: /pq_13_16_signed_envelope/predicate_evaluation_attachment/unsigned_payload_sha256
  eval_predicate_id: /pq_13_16_signed_envelope/predicate_evaluation_attachment/predicate_id
  eval_predicate_version: /pq_13_16_signed_envelope/predicate_evaluation_attachment/predicate_version
  eval_result: /pq_13_16_signed_envelope/predicate_evaluation_attachment/result
  eval_reason_codes: /pq_13_16_signed_envelope/predicate_evaluation_attachment/reason_codes
  eval_evaluator_identity: /pq_13_16_signed_envelope/predicate_evaluation_attachment/evaluator_identity_ref
  eval_evaluator_key_id: /pq_13_16_signed_envelope/predicate_evaluation_attachment/evaluator_key_id
  eval_signed_at: /pq_13_16_signed_envelope/predicate_evaluation_attachment/signed_at_utc
  eval_expires_at: /pq_13_16_signed_envelope/predicate_evaluation_attachment/expires_at_utc
  eval_revocation_lookup: /pq_13_16_signed_envelope/predicate_evaluation_attachment/revocation_lookup_evidence_id
  eval_signature_artifact_id: /pq_13_16_signed_envelope/predicate_evaluation_attachment/evaluation_signature_artifact_id
  eval_signature_link: /pq_13_16_signed_envelope/predicate_evaluation_attachment/evaluation_signature_link
  eval_signature_raw_length: /pq_13_16_signed_envelope/predicate_evaluation_attachment/evaluation_signature_raw_length
  eval_signature_bytes: /pq_13_16_signed_envelope/predicate_evaluation_attachment/evaluation_signature_bytes
  eval_signature_sha256: /pq_13_16_signed_envelope/predicate_evaluation_attachment/evaluation_signature_sha256
  eval_evidence_id: /pq_13_16_signed_envelope/predicate_evaluation_attachment/evaluation_evidence_id
  eval_media_type_version: /pq_13_16_signed_envelope/predicate_evaluation_attachment/evaluation_media_type_version
  eval_raw_length: /pq_13_16_signed_envelope/predicate_evaluation_attachment/evaluation_raw_length
  eval_raw_sha256: /pq_13_16_signed_envelope/predicate_evaluation_attachment/evaluation_sha256
```

```yaml
out_of_band_envelope_artifact_registry_paths:
  envelope_artifact_id: /out_of_band_envelope_artifact_registry_entry/envelope_artifact_id
  controlled_envelope_link: /out_of_band_envelope_artifact_registry_entry/controlled_envelope_link
  envelope_media_type_version: /out_of_band_envelope_artifact_registry_entry/envelope_media_type_version
  envelope_raw_length: /out_of_band_envelope_artifact_registry_entry/envelope_raw_length
  envelope_sha256: /out_of_band_envelope_artifact_registry_entry/envelope_sha256
```

YAML stable-key path components are encoded with RFC 6901 escaping: replace `~` with `~0`, then `/` with `~1`, preserving the validated identifier's exact Unicode scalar sequence. Decode each token once before equality checks. The reader rejects empty/missing keys, invalid escapes, duplicate decoded keys, duplicate `field_path`, `approval_slot_id`, `evidence_reference_id` or `artifact_evidence_id`, unknown keys, and duplicate reader/writer version pairs. The matrix pair is nested as separate writer and reader key components; do not concatenate with a delimiter. A signature attachment must match exactly one registered approval slot; duplicate, missing, unknown or excess attachments fail the approved quorum rule. Array order is never used as identity.

The predicate reads only mapped root members and detached envelope members, plus their declared descendants. Missing member, unresolved reference or duplicate stable key is `Incomplete` or `Blocked`; no implicit default is accepted. `decision_status` is the requested owner outcome field. `form_status`, `decision_complete` and predicate result are detached derived outputs. G5 is not a predicate output and remains `NotRun` here; only the separate independent G5 process may establish a G5 outcome. Any occurrence of these names outside the canonical paths above is ignored and cannot authorize approval.

The outer envelope uses `envelope_encoding_version` for canonical UTF-8 bytes and rejects duplicate/unknown fields. The final envelope artifact's ID/link/media type/raw length/SHA are recorded in an out-of-band artifact registry entry after the envelope bytes are assembled; those registry values are not serialized into the artifact they identify. The payload length/SHA inside the envelope identify only `unsignedBytes`.

The outer attachment members have these proposed shapes. Keep all values blank/Pending/Missing until owner and verifier inputs exist. Approval attachments are a mapping keyed by the registered slot ID; the mapping key and the row's `approval_slot_id` must be equal. The evaluation attachment is one object. These shapes are authoritative for the leaf paths above:

```yaml
approval_signature_attachments:
  <escaped approval_slot_id>:
    approval_slot_id: <registered slot ID or Missing>
    signed_payload_sha256: <exact decision payload SHA-256 or Missing>
    signer_identity_ref: <approved identity reference or Missing>
    key_id: <approved key reference or Missing>
    signer_trust_root_evidence_reference_id: <evidence_reference_id or Missing>
    algorithm: <owner-approved algorithm or Missing>
    signed_at_utc: <RFC3339 or Missing>
    expires_at_utc: <RFC3339 or Missing>
    revocation_lookup_evidence_id: <immutable evidence ID or Missing>
    signature_artifact_id: <immutable evidence ID or Missing>
    signature_link: <controlled evidence link or Missing>
    signature_media_type_version: <exact media type/version or Missing>
    signature_raw_length: <exact byte count or Missing>
    signature_sha256: <64 lowercase hex or Missing>
    signature_bytes: <detached signature bytes or Missing>
predicate_evaluation_attachment:
  unsigned_payload_sha256: <exact decision payload SHA-256 or Missing>
  predicate_id: <versioned rule ID or Missing>
  predicate_version: <exact version or Missing>
  result: <Pending|Complete|Incomplete|Blocked|NotRun>
  reason_codes: []
  evaluator_identity_ref: <approved independent reader identity or Missing>
  evaluator_key_id: <approved evaluator key reference or Missing>
  evaluation_evidence_id: <immutable evidence ID or Missing>
  evaluation_media_type_version: <exact media type/version or Missing>
  evaluation_raw_length: <exact byte count or Missing>
  evaluation_sha256: <64 lowercase hex or Missing>
  signed_at_utc: <RFC3339 or Missing>
  expires_at_utc: <RFC3339 or Missing>
  revocation_lookup_evidence_id: <immutable evidence ID or Missing>
  evaluation_signature_link: <controlled evidence link or Missing>
  evaluation_signature_raw_length: <exact byte count or Missing>
  evaluation_signature_artifact_id: <immutable evidence ID or Missing>
  evaluation_signature_bytes: <detached evaluation signature or Missing>
  evaluation_signature_sha256: <64 lowercase hex or Missing>
  decision_complete: false # derived by the predicate reader
  form_status: Blocked # derived; no manual promotion
```

```yaml
out_of_band_envelope_artifact_registry_entry:
  envelope_artifact_id: <immutable evidence ID or Missing>
  controlled_envelope_link: <controlled repository/library link or Missing>
  envelope_media_type_version: <exact value or Missing>
  envelope_raw_length: <exact byte count or Missing>
  envelope_sha256: <64 lowercase hex or Missing>
```

## Proposed unsigned-byte and detached-signature rule

`unsignedBytes` is exactly the byte sequence emitted once by the versioned canonical serializer named by `decision_payload_encoding_version` and its bound grammar/catalog evidence. Proposed serialization envelope: UTF-8 canonical JSON, no BOM and no trailing newline, duplicate/unknown properties refused, with property order and string/number forms fixed by that exact encoding version. The original form authoring YAML is not itself the signed byte sequence; parsing and reserializing an already issued payload is forbidden. If the encoding version or grammar/catalog reference is absent, `unsignedBytes` is unavailable and the completion predicate fails. The outer envelope is serialized under its separate `envelope_encoding_version`; approval signatures authenticate the unsigned root bytes, while each detached attachment is independently checked against the exact payload digest and slot/evaluator contract. An attachment mismatch fails the envelope even if the root signature is valid.

The entire `pq_13_16_approval_decision` root, and only that root, is the unsigned payload. It includes the requested `decision_status`, selected option, all decision-bearing fields and responses, every evidence-reference row, custody/receipt records, signer requirements/quorum and signing-byte rule, limits and complete migration matrix. There is no field-level or row-level exclusion list. No row may be removed from the root because of a free-form `evidence_kind`, status value, option label or owner assertion. If a row is applicable it is signed; if an option makes it inapplicable, that N/A response and its signed applicability basis are themselves in the root.

Only `decision_payload_raw_length` and `decision_payload_sha256` from the form's identity block are outside the root; they are digest/length outputs for `unsignedBytes`. Final disposition and all completion-predicate result/evaluator fields are also outside the root. Detached signatures and predicate evaluation are separate envelope namespaces; no `evidence_references` row may be typed as or used to smuggle those detached artifacts into or out of the signed payload. Their attachment IDs, slot IDs and signature bytes are verified against the root digest in their own envelope checks. These structural boundaries are part of this Proposed v1.8 envelope/root contract, not determined by filtering evidence rows.

`approver_signatures` are detached signature artifacts. Each required owner signature names one `approval_slot_id` and verifies over the exact `unsignedBytes` plus the signer key reference using the owner-approved signature algorithm; signature bytes and signature artifact metadata are not appended to or recursively included in `unsignedBytes`. The independent predicate evaluator emits a separate signed evaluation record binding `unsignedPayloadSha256`, predicate ID/version, result and refusal codes. That record is also detached and cannot certify itself. Decision record raw length/SHA are calculated over the final detached envelope only after signatures are assembled, never used as fields inside the bytes they hash. All serializer, signature-algorithm, signer-role and digest versions remain owner inputs; these Proposed boundaries approve none of them.

## Scope and canonical child-set decisions

```yaml
applies_to_profiles: [] # list exact approved profiles; no wildcard
applies_to_pq_ids: []
subject_binding_fields: [subjectDigest, candidateDigest, manifestDigest, snapshotDigest, inputDigest]
policy_scope_attempt_fields: [policyDigest, scopeDigest, attemptId, invocationId, claimId, challenge]
canonical_binding_record_id: <immutable evidence ID or Missing>
canonical_binding_record_digest: <raw SHA-256 or Missing>
exact_profile_operation_target_runtime: <one exact tuple reference or Missing>
binding_equality_rule: <exact parent/child/receipt/decision equality rule or Missing>
missing_invocation_or_claim_refusal: <exact reason code and state>
child_roles_required: []
child_roles_optional: []
child_roles_unavailable_policy: <explicit rule>
child_id_format_and_issuer: <external owner decision>
parent_child_relation_rule: <external owner decision>
parent_identity_and_role: <exact parent evidence ID/role rule or NotApplicableBySelectedOption>
parent_is_child_rule: <Yes|No|exact conditional rule>
parent_reference_field: <exact encoded field or NotApplicableBySelectedOption>
nesting_depth_rule: <exact maximum and applicability>
child_may_have_multiple_parents: <Yes|No|exact refusal rule>
cycle_refusal_rule: <exact code and state>
cross_parent_duplicate_rule: <exact rule>
receipt_and_signature_relation_rule: <exact relation or NotApplicableBySelectedOption>
child_ordering: <owner-defined order|canonical sort|other exact rule>
duplicate_id_rule: <explicit refusal>
role_multiplicity_rule: <exact cardinalities>
canonical_child_row_fields: []
canonical_encoding_version: <version>
canonical_byte_grammar_reference: <versioned specification evidence ID or Missing>
field_order_and_types: <exact grammar reference or Missing>
text_normalization_rule: <exact UTF-8/Unicode rule or Missing>
integer_and_length_encoding: <exact rule or Missing>
null_absent_empty_rule: <exact rule or Missing>
sort_key_and_tie_break_rule: <exact rule or Missing>
hash_domain_and_version_prefix: <exact bytes or Missing>
empty_set_encoding: <exact bytes or Missing>
digest_covered_fields: [] # exact fields, including parent/custody/receipt references as decided
parent_relation_encoding_rule: <exact rule or Missing>
digest_algorithm: <exact approved algorithm or Pending>
digest_output_encoding: <exact output bytes/text rule or Missing>
child_set_digest_algorithm_and_bytes: <exact rule>
canonical_test_vectors_evidence_id: <owner-provided vector artifact ID or Missing>
canonical_test_vectors_raw_length: <exact byte count or Missing>
canonical_test_vectors_sha256: <64 lowercase hex or Missing>
limits_manifest_evidence_id: <evidence_reference_id key in evidence_references_by_reference_id or Missing>
```

`limits_manifest_evidence_id` has exactly one type and join rule: it is the `evidence_reference_id` key, never the referenced artifact's `immutable_evidence_id`. Resolve only `/evidence_references_by_reference_id/{escaped(limits_manifest_evidence_id)}`; require the decoded map key and row `evidence_reference_id` to equal the source value exactly. Require that row to name `limits_manifest_evidence_id` in `supports_form_field_paths`, and require its `immutable_evidence_id`, `raw_byte_length`, `raw_sha256`, and controlled link to be present and internally consistent. Its `evidence_kind` must match the kind required by the owner-supplied versioned limits contract; no kind constant is inferred here. Missing key/row, malformed key, zero or non-unique match, unsupported kind, mismatched raw pin or tuple returns `Incomplete`/`Blocked`. There is no fallback search by immutable artifact ID.

## Custody and recipient decisions

```yaml
source_owner_authority: <external identity/reference>
custodian_chain_rule: <exact approved transfer steps>
recipient_identity_and_audience: <external approved reference>
transfer_id_and_timestamp_rule: <exact rule>
custody_evidence_ids: []
trust_root_reference: <external approved reference>
revocation_source_and_freshness: <external approved rule>
raw_bytes_retention_and_access: <exact policy>
custody_gap_refusal: <reason code and state>
custody_record_schema_version: <exact version or Missing>
custody_record_encoding_and_digest_rule: <versioned rule/evidence reference or Missing>
custody_authentication_rule: <approved signature/authentication rule or Missing>
recipient_scope_and_audience_binding: <exact binding rule or Missing>
custody_lookup_observation_and_freshness_rule: <exact time/freshness rule or Missing>
per_artifact_custody_rows: [] # fill one row per parent/child/receipt/signature artifact
```

Each `per_artifact_custody_rows` item must include fields below. One shared list of custody evidence IDs does not replace these artifact-to-transition references.

```yaml
- artifact_evidence_id: <immutable ID or Missing>
  artifact_raw_length: <exact byte count or Missing>
  artifact_raw_sha256: <64 lowercase hex or Missing>
  source_owner_identity_ref: <approved reference or Missing>
  custodian_transition_refs: [] # ordered immutable transition evidence IDs
  authenticated_recipient_ref: <approved identity/audience reference or Missing>
  transfer_id: <owner-assigned ID or Missing>
  transfer_time_utc: <RFC3339 or Missing>
  transition_signer_key_refs: []
  trust_and_revocation_lookup_evidence_ids: []
  applicable_scope_attempt_binding_ref: <canonical tuple record ID or Missing>
  custody_result: <Pending|Valid|Incomplete|Blocked>
```

Every parent, child, detached signature and receipt must have exact raw length/SHA and immutable evidence ID. A parent package digest never substitutes for child bytes. Paths, filenames and parsed/re-serialized objects are not raw-byte identity.

## Receipt cardinality and binding decisions

```yaml
receipt_model: <Undecided|one aggregate G5 receipt|per-child receipts plus closure receipt>
aggregate_receipt_cardinality: <exact count per closure>
per_child_receipt_cardinality: <exact count per required child, if applicable>
closure_receipt_cardinality: <exact count per closure, if applicable>
receipt_signer_roles: []
independent_g5_signer_role: <approved identity/role reference>
receipt_schema_id_and_version: <versioned contract reference or Missing>
receipt_signer_identity_and_key_refs: []
receipt_trust_and_revocation_evidence_ids: []
receipt_signed_fields: [] # list exact child and tuple fields
covered_child_set_rule: <complete-set rule>
parent_manifest_receipt_coverage_rule: <exact rule or NotApplicableBySelectedOption>
detached_signature_receipt_coverage_rule: <exact rule or NotApplicableBySelectedOption>
receipt_artifact_self_reference_rule: <exact non-circular rule or Missing>
receipt_child_mapping_rule: <exact mapping or NotApplicableBySelectedOption>
nonce_uniqueness_scope_and_consumption: <exact rule or Missing>
receipt_and_signature_inventory_rule: <exact rule; no self-asserted signature>
replay_nonce_and_receipt_rule: <explicit rule>
expiry_and_revocation_rule: <explicit rule>
omission_invalidation_rule: <explicit rule>
digest_or_tuple_mismatch_invalidation_rule: <explicit rule>
partial_delivery_state: <explicit Incomplete/Blocked behavior>
```

## Migration and reader behavior

```yaml
v1_bytes_and_meaning_preserved: <Yes|No; explanation required>
v1_mapping_rule: <exact mapping to one aggregate row or not applicable>
new_outer_schema_id_and_version: <external version or not applicable>
new_to_v1_reference_rule: <exact rule>
legacy_reader_behavior_on_new_version: <Refuse|other explicit rule>
legacy_reader_reason_code: <exact code>
new_reader_behavior_on_missing_closure: <exact refusal/state>
unknown_version_behavior: <exact refusal/state>
rollback_and_coexistence_window: <exact versioned rule>
reader_version_migration_matrix: [] # one row per reader/writer version pair below
```

Each migration matrix row must be completed for every supported reader/writer pair; unsupported pairs require explicit refusal. Do not infer a compatibility result from version ordering.

```yaml
- writer_schema_id_and_version: <exact or Missing>
  reader_id_and_version: <exact or Missing>
  artifact_form: <v1 aggregate|versioned outer|other exact form>
  accepted: <Yes|No|Pending>
  parse_and_signature_bytes_rule: <exact reference or Missing>
  closure_reference_and_digest_rule: <exact reference or NotApplicableBySelectedOption>
  refusal_code_and_state: <exact code/state or NotApplicable>
  activation_revision: <exact revision or Pending>
  rollback_or_coexistence_end: <exact condition or Pending>
  owner_and_evidence_ids: []
```

No nested fields may be silently added to immutable PQ-17 v1. A v1 `receiptId` may not be reinterpreted as a child set. A legacy reader must refuse any unnegotiated version or required closure semantics it cannot validate.

## Accountable owners and required evidence

The role names below are responsibility slots, not approvals or evidence of authority. Record immutable evidence references and links only when actual owner artifacts are supplied.

| Responsibility | Named accountable owner | Required evidence/decision artifact ID + raw length/SHA | Status |
|---|---|---|---|
| Cardinality and version decision | `<Publishing + independent verifier names>` | `<signed decision record>` | `Missing` |
| Trust roots, signer/recipient and revocation | `<Deployment names>` | `<approved trust/revocation records>` | `Missing` |
| Artifact roles, child inventory and custody | `<IP/Architecture, supplier/Release, EDA/Release, observer names>` | `<raw inventory and custody evidence>` | `Missing` |
| Reader mapping and legacy refusal | `<Publishing/verifier reader owner>` | `<versioned reader contract>` | `Missing` |
| Limits and pre-allocation checks | `<schema/transport/storage owners>` | `<approved limits manifest>` | `Missing` |

## Signed decision record and evidence register

The signed decision must bind the complete filled form (including every applicability state and migration row), selected option, effective revision, decision scope and policy/requirements digest. Keep all values blank/pending until the accountable owners provide them.

```yaml
signed_decision_record_id: <immutable evidence ID or Missing>
signed_decision_record_link: <repository or controlled evidence link or Missing>
signed_decision_record_media_type_version: <exact value or Missing>
signed_decision_raw_length: <exact byte count or Missing>
signed_decision_sha256: <64 lowercase hex or Missing>
signing_payload_encoding_and_covered_bytes: <versioned rule or Missing>
approval_quorum_rule: <unanimous|threshold|other exact rule or Pending>
required_approver_role_slots: [] # one owner-approved stable slot per required signature; leave unassigned
approval_expiry_and_revocation_rule: <exact rule or Missing>
approver_signatures: [] # one row per required approver below
evidence_references: [] # one typed evidence-ref row per cited artifact below
```

Each `required_approver_role_slots` entry has this shape. Slot IDs are assigned by the accountable owner only after quorum design; none are prefilled.

```yaml
- approval_slot_id: <owner-assigned stable unique ID or Pending>
  required_role: <owner-approved role or Pending>
  quorum_group_id: <owner-assigned group ID or Pending>
  slot_requirement: <Required|EligibleForThreshold|Pending>
  effective_version_scope: <exact form/schema/receipt/reader versions or Pending>
```

```yaml
- approval_slot_id: <owner-assigned stable unique slot ID or Pending>
  signed_payload_sha256: <exact decision payload SHA-256 or Missing>
  signer_identity_ref: <approved identity reference or Missing>
  key_id: <approved key reference or Missing>
  signer_trust_root_evidence_reference_id: <evidence_reference_id or Missing>
  algorithm: <owner-approved algorithm or Missing>
  signed_at_utc: <RFC3339 or Missing>
  expires_at_utc: <RFC3339 or Missing>
  revocation_lookup_evidence_id: <immutable evidence ID or Missing>
  signature_artifact_id: <immutable evidence ID or Missing>
  signature_link: <controlled evidence link or Missing>
  signature_media_type_version: <exact media type/version or Missing>
  signature_raw_length: <exact byte count or Missing>
  signature_sha256: <64 lowercase hex or Missing>
  signature_bytes: <detached signature bytes or Missing>
```

Each required approver slot must have a stable `approval_slot_id` unique across the complete decision, including multiple signers that share one role. The exact signer/quorum owner determines slot count and threshold; this form assigns neither. Each detached signature attachment must name exactly one slot ID, and every required slot must resolve to exactly one valid signature unless the signed quorum rule explicitly specifies a different count.

The `evidence_references` rows must identify the exact field(s) supported and include a controlled link, immutable ID, media type/version, raw length/SHA-256, custodian/recipient references, and evidence state. No link or value may be inferred from a filename or owner label.

```yaml
- evidence_reference_id: <reference record ID or Missing>
  supports_form_field_paths: [] # exact field paths from the bound catalog
  controlled_evidence_link: <controlled repository/library link or Missing>
  immutable_evidence_id: <owner-issued ID or Missing>
  evidence_kind: <exact kind or Missing>
  media_type_and_version: <exact value or Missing>
  raw_byte_length: <exact byte count or Missing>
  raw_sha256: <64 lowercase hex or Missing>
  custodian_identity_ref: <approved identity reference or Missing>
  intended_recipient_identity_and_audience: <approved reference or Missing>
  signer_identity_and_key_ref: <approved reference or NotApplicableByEvidenceKind>
  detached_signature_evidence_reference_id: <reference ID or NotApplicableByEvidenceKind>
  trust_and_revocation_lookup_reference_id: <reference ID or NotApplicableByEvidenceKind>
  evidence_state: <Available|Missing|Unavailable|Blocked|Pending>
  unresolved_reason_and_refusal_code: <reason/code or NotApplicable>
  effective_version_scope: <form/schema/receipt/reader version or Pending>
```

Every artifact row in the custody, receipt, signature, canonical-vector and migration sections must point to an `evidence_reference_id`; that record binds the field path, controlled link and exact raw bytes. A repeated artifact in two roles keeps one immutable artifact identity and has separate field/role references as needed. Empty references remain Missing, not implicitly trusted.

## Final disposition

```yaml
decision_complete: false
completion_predicate_id: <versioned rule ID or Missing>
completion_predicate_version: <exact version or Pending>
completion_predicate_result: NotRun
completion_predicate_evaluator_identity_ref: <approved independent reader identity or Missing>
completion_predicate_evaluation_evidence_id: <immutable evidence ID or Missing>
completion_predicate_payload_sha256: <64 lowercase hex or Missing>
completion_predicate_reason_codes: []
selected_option: Pending
all_required_owner_signatures: Missing
all_references_resolve: Pending
all_applicability_rows_resolved: Pending
canonical_encoding_vectors_verified: NotRun
per_artifact_custody_closed: Pending
approved_limits_present: Missing
reader_contract_versioned: Pending
reader_version_matrix_complete: Pending
writer_activation: NotRun
g5_outcome: NotRun
verdict_issued: false
form_status: Blocked
blocker: Owner decision and external trust/evidence inputs missing
```

Until completed and independently verified, retain `Proposed`/`Blocked`, `EvidenceUnavailable`, completion predicate `NotRun`, G5 `NotRun`. Missing external inputs include owner-selected option and field applicability, versioned field catalog and completion reader, accepted encoding specification/vectors, signed decision and trusted approver/quorum references, per-artifact custody records, approved limits, receipt contract and complete supported-reader matrix. Next pool: Publishing and the independent verifier review the v1.8 detached attachment crosswalk, exact limits evidence-reference join and reader behavior against authentic owner-supplied conformance fixtures; keep all fixtures and signatures external and authentic. Deployment supplies trust, signer/recipient and revocation inputs; artifact owners supply raw inventory and custody evidence; reader owners fill the version matrix. Then review a signed decision packet before any writer or G5 acceptance.

## Revision history

| Revision | Change | Evidence/state |
|---|---|---|
| v1 | Initial blank owner decision form | `Proposed` / `Blocked`; no selection or approval |
| v1.1 | Added applicability states for Option A/B; exact parent-child and canonical encoding/digest fields; per-artifact custody rows; receipt coverage and identity references; scope binding record; reader-version matrix; signed decision and approver evidence register | Added after [completeness review](../archive/QualificationTrustPlan/PQ-13-16-approval-form-review.md); all response values remain blank/Pending/Missing; no owner evidence supplied |
| v1.2 | Added field-path response register, owner/signer/quorum/effective-version slots, typed artifact evidence-reference record, and explicit Option A aggregate-only claims boundary | Added after [v1.1 verification](PQ-13-16-approval-form-verification.md); all choices and identities remain blank/Pending/Missing; no evidence or approval supplied |
| v1.3 | Added Proposed fail-closed derived completion predicate, a completion evidence record, and evidence-backed owner approval requirements for `NotApplicableByEvidenceKind` | Added after [v1.2 post-update audit](../archive/QualificationTrustPlan/PQ-13-16-approval-form-v1_2-review.md); predicate is `NotRun`; A/B remain unanswered; no owner evidence or G5 claim supplied |
| v1.4 | Added `NotApplicableByEvidenceKind` response state and signed rationale controls; exact predicate field paths; Proposed unsigned payload scope and detached signature/evaluation exclusions; distinct decision and form status paths | Added after [v1.3 closure review](../archive/QualificationTrustPlan/PQ-13-16-v1_3-closure-review.md); A/B remain unanswered; rule versions and all evidence remain missing; completion predicate and G5 `NotRun` |
| v1.5 | Defined one canonical YAML root and complete predicate path catalog; added stable unique `approval_slot_id`; made the full evidence-reference collection part of unsigned payload with no evidence-kind-based row exclusion; placed detached signatures/evaluation in separate envelope namespaces | Added after [v1.4 cross-review](../archive/QualificationTrustPlan/PQ-13-16-v1_4-cross-review.md); all rules remain Proposed, owner choices blank, predicate enforcement and G5 `NotRun` |
| v1.6 | Added a canonical outer envelope and explicit unsigned root, complete root/envelope input-path map and detached attachment member map, RFC 6901 stable-key escaping and duplicate refusal | Added after [v1.5 closure review](../archive/QualificationTrustPlan/PQ-13-16-v1_5-closure-review.md); all rules Proposed, A/B and signer/owner values blank, predicate enforcement and G5 `NotRun` |
| v1.7 | Added the version-bound predicate source-field to canonical-root-leaf map and deterministic row-to-map normalization, key/value equality, collision refusal and stable map-member ordering | Added after [v1.6 closure review](../archive/QualificationTrustPlan/PQ-13-16-v1_6-closure-review.md); rules remain Proposed, owner/signer values and A/B blank, predicate enforcement and G5 `NotRun` |
| v1.8 | Added exact source-to-envelope field mappings and blank source values for every detached signer/evaluation member; typed the limits manifest join as an exact evidence-reference key | Added after [v1.7 closure review](../archive/QualificationTrustPlan/PQ-13-16-v1_7-closure-review.md); all rules Proposed, no signer/owner values or approvals, enforcement/G5 `NotRun` |

