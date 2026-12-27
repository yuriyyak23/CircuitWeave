# PQ-02 · role-binding owner response

**Response ID:** [owner-assigned; leave blank until assigned]
**Status:** Proposed / Blocked
**Decision package revision:** [exact bytes/revision, length, digest; blank until frozen]
**Effective schema/version:** [owner decision; blank]
**Owner(s):** [organization/role and accountable person; blank]
**Signer/quorum reference:** [governance authority, required signer roles and threshold; blank]
**Decision time and validity:** [trusted time source, effectiveAt, expiresAt; blank]

This is an unselected response form. Blank, conflicting, stale, unsigned or unverifiable answers mean **Blocked / EvidenceUnavailable** and the reader refuses the affected grant, receipt or join. Filling the form does not itself approve authority or change a wire schema. Attach exact source bytes and custody records; do not substitute prose-only claims or producer logs for independently verifiable evidence.

## 1. Grant issuer authority

**Decision owner:** Deployment authority / registry owner (name and role: ____________________)

| Required answer | Owner response (leave blank until supplied) | Source evidence required | Reader check | Missing/conflicting refusal |
|---|---|---|---|---|
| Issuer role and key reference | `issuer.roleId`: ______; `issuer.keyRef`: ______ | Exact approved registry/delegation bytes, registry revision, evidence ID, length/digest, issuer and custodian, validity/revocation reference | Independently resolve role/key at trusted evaluation time; verify exact signed grant bytes and authorization for the declared audience, policy and scope | Unknown, unauthorized, stale/revoked key or no registry bytes: refuse grant; `EvidenceUnavailable/Blocked`. Invalid signature: existing signature refusal. |
| Authorization scope | audience: ______; policy: ______; scope: ______; deployment revision: ______ | Signed grant bytes plus authority record binding issuer to these exact values and deployment revision | Compare canonical values byte-for-byte/according to the owner-approved canonicalization rule; reject broader or ambiguous scope | Missing rule/value or mismatch: refuse scope/use; no inferred authorization. |
| Issuer role separation | Relation to PQ-02 verifier role/key: ______ | Approved role registry and exact key references for both roles | Verify the documented distinct `issuer.roleId` / `verifier.roleId` and independent keys for this PQ attempt | Collision or absent independence evidence: refuse under PQ-02 role-separation rule. |
| Issuer authorization lifetime | issuedAt source: ______; expiresAt: ______; revocation source/reference: ______ | Signed grant bytes, trusted-time evidence, registry/revocation bytes with freshness and custody | Validate time window and current revocation against the approved freshness policy | Untrusted/stale time, expired grant or unavailable revocation state: refuse; `EvidenceUnavailable/Blocked`. |

## 2. Execution receipt signing path

**Decision owner:** PQ-17/20 schema and verifier owners (name and role: ____________________)

Select exactly one path only after owner decision; leave both unchecked until then:

- [ ] Existing v1 receipt contract is sufficient. Exact v1 clause/path and immutable schema revision: ____________________
- [ ] A versioned receipt-signing extension is required. Proposed schema ID/version and exact new fields: ____________________
- [ ] Unresolved. No receipt signer coverage is accepted.

| Required answer | Owner response (leave blank until supplied) | Source evidence required | Reader check | Missing/conflicting refusal |
|---|---|---|---|---|
| Receipt signer identity/path | Exact path: ______; signer role: ______; key reference: ______ | Frozen schema/contract bytes and registry authorization bytes, each with evidence ID, length/digest, owner and custody | Resolve the receipt signer independently; do not infer it from PQ-02 `signature.*` (grant signature) or verdict `signer.*` fields | No exact path or authorization: refuse receipt; `Blocked/EvidenceUnavailable`. |
| Signed object and coverage | Canonical receipt bytes rule: ______; covered fields/object: ______; signature algorithm field: ______ | Exact receipt bytes, canonicalization/version specification, signature bytes and signer registry/revocation evidence | Verify signature over the exact canonical receipt bytes and all required binding fields; preserve raw bytes | No exact byte/canonicalization rule, uncovered required field or signature mismatch: refuse receipt. |
| Receipt binding | Required attempt/invocation/claim/challenge/subject/policy/scope/pins/outcome/publication paths: ______ | Receipt bytes and referenced evidence bytes/digests with transfer/custody records | Check every required identity and digest against the same attempt and approved scope | Missing or mismatched tuple member: refuse the join; no cross-attempt repair. |
| Signer validity | trusted time source: ______; validity/revocation fields or references: ______; freshness window: ______ | Signed registry/revocation snapshot or independently authenticated lookup receipt and trusted-time evidence | Verify signer authorization at signing and verification times under the owner-approved policy | Missing/stale time or revocation input: `EvidenceUnavailable/Blocked`; revoked/expired signer: refuse. |

## 3. Role overlap and quorum

**Decision owner:** Governance / authority owners (name and role: ____________________)

For each pair, record an explicit allow/deny decision, approved role/key identities, rationale and effective version. Until all rows are signed and verifiable, overlap is unresolved and refused.

| Role pair | Decision (blank) | Exact role/key references and authority evidence | Separation/independence check | Missing/conflicting refusal |
|---|---|---|---|---|
| Grant issuer ↔ receipt signer | ______ | ______ | ______ | Keep blocked; do not infer that the grant signature signs the receipt. |
| Grant issuer ↔ observation source | ______ | ______ | ______ | Keep blocked; do not count producer-owned evidence as independent. |
| Receipt signer ↔ observation source | ______ | ______ | ______ | Keep blocked unless an explicit approved capture/signing rule and custody evidence establish the permitted arrangement. |
| Any role ↔ PQ-02 verifier / expected-pin custodian | ______ | ______ | ______ | Refuse if required independence or independent expected-pin custody is not established. |

**Required signer roles:** ______
**Quorum threshold and counting rule:** ______
**Conflict/recusal rule:** ______
**Canonical decision bytes and signature coverage:** ______
**Registry, key and revocation evidence IDs/revisions:** ______
**Effective version / expiry:** ______

Source evidence must include the approved governance decision bytes, signer authority and quorum rule, signatures, key/role registry, trusted-time basis, expiry/revocation state, and custody/transfer records. The list of owners in this template is not itself a quorum.

**Refusal:** absent signer, threshold, conflict rule, valid signatures, canonical bytes, role authorization or fresh revocation evidence means the decision is not effective. Conflicting decisions or unapproved role reuse mean refusal and `Blocked`; no default separation or overlap is silently promoted to authority.

## 4. Grant-to-receipt binding

**Decision owners:** PQ-02 schema owner + PQ-17/20 receipt schema/verifier owners + Deployment/Host/Studio evidence producers (names and roles: ____________________)

Select exactly one disposition for each row, and leave all choices blank until the named owners return signed exact-byte evidence:

- [ ] Existing v1 semantics are sufficient. Cite the exact field/clause and explain the complete binding.
- [ ] Versioned extension required. State schema ID/version, fields and compatibility/refusal behavior.
- [ ] Unresolved; refuse the join.

| Value to bind | PQ-02 source path | Existing PQ-17/20 candidate path/clause | Owner-selected disposition (blank) | Required source bytes/evidence and custody | Reader equality/refusal rule |
|---|---|---|---|---|---|
| Grant issuer and signed grant identity | `issuer.roleId`, `issuer.keyRef`, `signature.alg`, `signature.value` | No issuer binding path named by receipt binding prose; candidate references `evidenceId`, `digest`, `receiptId`, `receiptDigest` | ______ | Exact grant bytes + registry/delegation bytes + evidence IDs, lengths/digests, issuer and custodian | Verify exact grant reference and authorized issuer; missing mapping or byte mismatch refuses. |
| `audience` and deployment revision | `audience` (deployment revision relation not yet specified) | No explicit audience/deployment revision field named in reviewed receipt prose | ______ | Grant bytes + approved deployment manifest/revision bytes and independent custody | Exact approved mapping required; no derivation from policy/scope without a rule. Missing/mismatch refuses. |
| `invocation` / `attempt` | `invocation`, `attempt` | `invocationId`, `attemptId` | ______ | Same-attempt grant and receipt/evidence bytes with custody | Exact owner-defined canonical mapping and equality; mismatch refuses. |
| `correlation` | `correlation` | No explicit correlation path in reviewed receipt binding prose | ______ | Grant bytes and independently captured invocation/receipt context | Bind under an approved exact rule; never substitute invocationId/attemptId implicitly. Missing mapping refuses. |
| `nonce` / challenge | `nonce` | `challenge` | ______ | Grant bytes, challenge bytes and replay/consume evidence with custody | Owner must define relationship and one-consume semantics; nonce is not challenge by assumption. Missing relation or replay refuses. |
| `issuedAt` / `expiresAt` | `issuedAt`, `expiresAt` | No explicit grant time paths named in reviewed receipt binding prose; signer validity fields are not grant expiry | ______ | Signed grant, trusted-time observation, fresh revocation evidence and custody | Check grant validity at approved admission/consume time; missing/stale time/revocation or expiry refuses. |
| `policy` | `policy` | `policyDigest` | ______ | Exact grant policy bytes and canonical digest rule | Compare according to approved canonicalization and verify digest; mismatch refuses. |
| `scope` | `scope` | `scopeDigest` and canonical scope clause | ______ | Exact scope bytes + canonicalization/version and custody | Verify same declared scope; no widening or undocumented normalization. |
| `expectedPins` | `expectedPins` | Applied-pins receipt clause / referenced pin evidence | ______ | Independently sourced expected-pin bytes, custody and applied-pin observation bytes | Verify independent custody and exact subject/pin match; producer-supplied expected pins alone are insufficient. |
| `claimId` | No `claimId` field in reviewed PQ-02 role-pin v1 | `claimId` | ______ | Claim issuance/identity bytes and same-attempt binding evidence | Claim source and grant relation require owner rule; no synthetic claimId. Missing relation refuses join. |
| Observation and durable outcome | No observation-source or durable ACK field in reviewed PQ-02 v1 | `independentSource`, `evidenceId`, `digest`, `receiptId`, `receiptDigest`; Consume/ACK semantics remain owner decisions | ______ | Independently captured raw event/receipt bytes, capture role, transfer/custody, order/time and durable ACK evidence | A source reference or producer log alone is not independent proof. Missing capture/ACK semantics means `EvidenceUnavailable/Blocked`; no success claim. |

## 5. Evidence package and response completion

For every answer above, attach or reference (without inventing IDs):

1. Exact immutable source bytes, byte length, digest algorithm/value and canonicalization/version where applicable.
2. Evidence ID assigned by its actual producer/registry; owner and role; capture point and trusted time; validity/expiry/revocation data.
3. Independent custody/transfer chain identifying sender, receiver, byte identity and time/order. Producer logs alone do not establish independent observation.
4. Exact schema/contract revision and field path; compatibility behavior and explicit refusal for unknown or unsupported versions.
5. Decision authority bytes, signer identity/key reference, signature coverage, signer authorization and quorum evidence.

**Unresolved items:** [list; blank is not closure]
**Explicit refusals for unresolved items:** [list]
**Owner signatures and signed decision-package byte references:** [leave blank until supplied]
**Independent verifier/evidence IDs:** [leave blank until supplied]

A response is eligible for reader review only when every required field is filled from source evidence, choices are mutually exclusive, package bytes are frozen and independently identified, and all required signatures/quorum and freshness checks are verifiable. This template does not mark any decision accepted or PQ-02 ReaderReady.

## Provenance and execution limits

- **Review ID:** PQ-02-role-binding-owner-response-20261227-01 (document ID only; not an evidence ID).
- **Owner:** Deployment + Core + Studio; authority, receipt schema/verifier and governance owners must supply their respective decisions.
- **Revisions:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD recorded by the fresh handoff as `76ffca4459ac417b072cc06288601538a0dad062`.
- **Exact inputs:** `docs/roadmap/QualificationTrustPlan/README.md`; `PQ-02-role-separation-cross-review.md`; `PQ-02-role-binding-response-review.md`; `PQ-02-role-binding-response-v2-review.md`; `PQ-02-role-separation-decision-matrix.md`; `PQ-02-v1-mapping-response-template.md`; `PQ-02-role-pin-schema.md`; `PQ-17-20-scoped-verdict-schema.md`; `docs/roadmap/RepairPlan/handoff-core-hb.md`; `docs/roadmap/RepairPlan/handoff-studio.md`.
- **Limits:** Document-only form. No schema, README, handoff or other file changed. No owner choice, authority, identity, quorum, evidence ID, pin, credential, receipt, approval or verdict created or claimed. WinUI and its graph were not inspected or touched.
- **Commands/outcome:** Read-only `git rev-parse HEAD`, `git status --short`, and targeted `Get-Content`/`Select-String` completed. No tests, build, restore or runtime commands run. Scoped `git diff --no-index --check -- NUL docs/roadmap/QualificationTrustPlan/PQ-02-role-binding-owner-response.md` completed with no whitespace errors.
- **Status/blocker:** Proposed / Blocked; all decisions and choices are blank pending exact external authority, schema, governance and capture evidence.
- **Next pool:** Authority/registry owner supplies issuer authorization; PQ-17/20 owners supply the receipt signer contract; governance supplies overlap/quorum rules; Deployment/Host/Studio supply the exact same-attempt grant/receipt/capture bytes and custody. Then perform reader-only completeness review against the returned frozen package.

## Revision 3 · typed response slots (Proposed)

This section is the required response format for this form and supersedes the free-form answer cells and checkbox instructions above. Those earlier prompts are context only and must not be answered separately. Return each slot exactly once using the shape shown; do not add an untyped narrative as a substitute. Keep evidence, path and owner placeholders empty until supplied by the responsible owner. For every unknown or unanswered decision slot, the explicit state is `UNRESOLVED`; this is the fail-closed default, not an authority/quorum choice. The only possible resolved decision tokens are `V1` or `EXTENSION`. `V1` requires an exact existing schema path or receipt clause and verifiable bytes proving the complete semantics; `EXTENSION` requires a proposed versioned schema ID and exact new paths; `UNRESOLVED` accepts no evidence coverage. Any omitted, duplicate, contradictory, unknown or unsupported value makes that slot `UNRESOLVED` and refuses its affected use. No positive answer is selected; `UNRESOLVED` is the current fail-closed state.

### Slot A · receipt signer path and signer authority

Return one object with exactly these keys:

```yaml
slot: receipt_signer_path
decision: UNRESOLVED
schema_id: ""
schema_version: ""
exact_receipt_signer_path_or_clause: ""
canonical_receipt_bytes_rule: ""
signed_fields_or_object: ""
signer_role_id_path_or_clause: ""
signer_key_ref_path_or_clause: ""
authorization_registry:
  evidence_ref: ""
  signed_bytes:
    evidence_id: ""
    length_bytes: ""
    digest_algorithm: ""
    digest: ""
  signature_coverage:
    signed_object_path_or_clause: ""
    algorithm: ""
    signature_bytes:
      evidence_id: ""
      length_bytes: ""
      digest_algorithm: ""
      digest: ""
    signer_role_id: ""
    signer_key_ref: ""
  custody:
    source_role: ""
    current_custodian: ""
    transfer_chain_evidence_id: ""
    transfer_chain_length_digest: ""
  validity_and_revocation_evidence:
    trusted_time_observation_ref: ""
    valid_at_bytes:
      evidence_id: ""
      length_bytes: ""
      digest_algorithm: ""
      digest: ""
      signature_coverage_and_signer_ref: ""
      custody_transfer_evidence_id_length_digest: ""
    revocation_bytes:
      evidence_id: ""
      length_bytes: ""
      digest_algorithm: ""
      digest: ""
      signature_coverage_and_signer_ref: ""
      custody_transfer_evidence_id_length_digest: ""
    freshness_rule: ""
signature_algorithm_path_or_clause: ""
signature_value_path_or_clause: ""
trusted_time_source_ref: ""
expiry_path_or_clause: ""
revocation_path_or_clause: ""
freshness_rule: ""
evidence_owner_role: ""
receipt_signed_bytes:
  evidence_id: ""
  length_bytes: ""
  digest_algorithm: ""
  digest: ""
  signature_bytes:
    evidence_id: ""
    length_bytes: ""
    digest_algorithm: ""
    digest: ""
  signer_role_id: ""
  signer_key_ref: ""
  custody_transfer_evidence_id_length_digest: ""
grant_receipt_tuple_reference: ""
refusal_rule: ""
```

Top-level YAML keys have no indentation; nested objects use the indentation shown. For `V1`, `schema_id`, `schema_version`, exact path/clause, canonical bytes and all signer-authority evidence are mandatory. `signature.alg/value` from PQ-02 may only identify the grant signature; PQ-17/20 verdict `signer.*` fields may only be reused if the frozen receipt contract explicitly defines that exact receipt path and coverage. Missing path, signer authorization, signed bytes, trusted time or fresh revocation evidence refuses the receipt (`EvidenceUnavailable/Blocked`; invalid/revoked signature refuses).

### Slot B · observation-source authorization

Return one object with exactly these keys:

```yaml
slot: observation_source_authorization
decision: UNRESOLVED
schema_id: ""
schema_version: ""
independent_source_path_or_clause: ""
authorized_source_role_id_path_or_clause: ""
source_key_or_channel_path_or_clause: ""
approved_scope_and_capture_point_path_or_clause: ""
observed_event_and_order_path_or_clause: ""
capture_receipt_path_or_clause: ""
registry_authorization:
  evidence_ref: ""
  signed_bytes:
    evidence_id: ""
    length_bytes: ""
    digest_algorithm: ""
    digest: ""
  signature_coverage:
    signed_object_path_or_clause: ""
    algorithm: ""
    signature_bytes:
      evidence_id: ""
      length_bytes: ""
      digest_algorithm: ""
      digest: ""
    signer_role_id: ""
    signer_key_ref: ""
  custody:
    source_role: ""
    current_custodian: ""
    transfer_chain_evidence_id: ""
    transfer_chain_length_digest: ""
raw_observation_bytes:
  evidence_id: ""
  length_bytes: ""
  digest_algorithm: ""
  digest: ""
capture_receipt:
  schema_id_and_version: ""
  exact_path_or_clause: ""
  signed_bytes:
    evidence_id: ""
    length_bytes: ""
    digest_algorithm: ""
    digest: ""
  signature_coverage:
    signed_object_path_or_clause: ""
    algorithm: ""
    signature_bytes:
      evidence_id: ""
      length_bytes: ""
      digest_algorithm: ""
      digest: ""
    signer_role_id: ""
    signer_key_ref: ""
  custody:
    source_role: ""
    current_custodian: ""
    transfer_chain_evidence_id: ""
    transfer_chain_length_digest: ""
trusted_capture_time_ref: ""
custody_transfer_ref: ""
overlap_policy_slot_ref: ""
grant_receipt_tuple_reference: ""
evidence_owner_role: ""
refusal_rule: ""
```

`independentSource` alone is not source authorization or capture proof. For `V1`, cite exact existing paths/clauses for every required observation, role, capture and custody property. For `EXTENSION`, name the versioned fields that carry them. If a producer log is the only source, role/authority or capture point is missing, or custody cannot be verified, refuse the independence claim and affected evidence (`EvidenceUnavailable/Blocked`).

### Slot C · separate quorum domains

Return exactly two domain objects in one list: one `governance_decision` domain and one `execution_receipt_signature` domain. Do not combine thresholds or signatures across domains.

```yaml
slot: quorum_domains
domains:
  - domain: governance_decision
    status: UNRESOLVED
    authorizes_exact_bytes_or_object: ""
    schema_id_and_version: ""
    required_signer_role_ids: ""
    threshold_and_counting_rule: ""
    unique_principal_rule: ""
    duplicate_role_or_key_rule: ""
    conflict_and_recusal_rule: ""
    signer_authority_evidence_ref: ""
    trusted_time_and_revocation_ref: ""
    effective_at_and_expires_at: ""
    exact_signed_target_bytes:
      evidence_id: ""
      length_bytes: ""
      digest_algorithm: ""
      digest: ""
      signature_coverage_and_signer_ref: ""
      custody_transfer_evidence_id_length_digest: ""
    domain_authority_bytes:
      evidence_id: ""
      length_bytes: ""
      digest_algorithm: ""
      digest: ""
      signer_role_and_key_ref: ""
      signature_coverage_evidence_ref: ""
      custody_transfer_evidence_id_length_digest: ""
  - domain: execution_receipt_signature
    status: UNRESOLVED
    authorizes_exact_bytes_or_object: ""
    schema_id_and_version: ""
    required_signer_role_ids: ""
    threshold_and_counting_rule: ""
    unique_principal_rule: ""
    duplicate_role_or_key_rule: ""
    conflict_and_recusal_rule: ""
    signer_authority_evidence_ref: ""
    trusted_time_and_revocation_ref: ""
    effective_at_and_expires_at: ""
    exact_signed_target_bytes:
      evidence_id: ""
      length_bytes: ""
      digest_algorithm: ""
      digest: ""
      signature_coverage_and_signer_ref: ""
      custody_transfer_evidence_id_length_digest: ""
    domain_authority_bytes:
      evidence_id: ""
      length_bytes: ""
      digest_algorithm: ""
      digest: ""
      signer_role_and_key_ref: ""
      signature_coverage_evidence_ref: ""
      custody_transfer_evidence_id_length_digest: ""
refusal_rule: ""
```

Each domain requires its own owner-authorized exact signed bytes and verifier rule. The receipt domain describes authorization to sign execution receipts; it cannot approve the governance decision. The governance domain cannot stand in for the receipt signature. Missing/invalid quorum, signer authority, distinct domain bytes or freshness refuses that domain; no threshold is inferred from listed owners.

### Slot D · role-overlap policy

Return exactly one row for every unordered pair below; do not omit a pair. `decision` must be exactly `PERMIT`, `DENY`, or `UNRESOLVED`. A `PERMIT` requires explicit authority evidence and a verifier rule. `DENY` means the same principal/key combination is disallowed for that pair. `UNRESOLVED` refuses all use that depends on the pair.

| Pair key (fixed) | decision | Same principal permitted? | Same key permitted? | Governance signed bytes (ID/length/digest) | Signer/quorum authority evidence | Custody transfer evidence | Effective version/time | Verifier check / refusal |
|---|---|---|---|---|---|
| `grant_issuer__pq_verifier` | `UNRESOLVED` |  |  |  |  |  |  |  |
| `grant_issuer__receipt_signer` | `UNRESOLVED` |  |  |  |  |  |  |  |
| `grant_issuer__observation_source` | `UNRESOLVED` |  |  |  |  |  |  |  |
| `grant_issuer__expected_pin_custodian` | `UNRESOLVED` |  |  |  |  |  |  |  |
| `pq_verifier__receipt_signer` | `UNRESOLVED` |  |  |  |  |  |  |  |
| `pq_verifier__observation_source` | `UNRESOLVED` |  |  |  |  |  |  |  |
| `pq_verifier__expected_pin_custodian` | `UNRESOLVED` |  |  |  |  |  |  |  |
| `receipt_signer__observation_source` | `UNRESOLVED` |  |  |  |  |  |  |  |
| `receipt_signer__expected_pin_custodian` | `UNRESOLVED` |  |  |  |  |  |  |  |
| `observation_source__expected_pin_custodian` | `UNRESOLVED` |  |  |  |  |  |  |  |

The existing PQ-02 issuer/verifier distinct-role and independent-key rule remains mandatory and cannot be waived here. This slot introduces no other default. Missing row, blank decision, conflict, unapproved `PERMIT`, or missing governance signature/custody keeps the pair `UNRESOLVED` and refuses the dependent claim. A role label alone does not establish a distinct principal, key or custody boundary.

### Slot E · grant-to-receipt tuple field mapping

Return exactly one mapping object for each fixed item below. Each object has this single answer shape:

```yaml
slot: tuple_field_mapping
item: ""
decision: UNRESOLVED
source_schema_id_and_version: ""
source_path_or_clause: ""
target_schema_id_and_version: ""
exact_target_path_or_clause: ""
source_signed_bytes:
  evidence_id: ""
  length_bytes: ""
  digest_algorithm: ""
  digest: ""
  signer_role_and_key_ref: ""
  signature_coverage_evidence_ref: ""
  custody_transfer_evidence_id_length_digest: ""
target_signed_bytes:
  evidence_id: ""
  length_bytes: ""
  digest_algorithm: ""
  digest: ""
  signer_role_and_key_ref: ""
  signature_coverage_evidence_ref: ""
  custody_transfer_evidence_id_length_digest: ""
canonicalization_and_comparison_rule: ""
same_attempt_join_rule: ""
tuple_members:
  attempt_id_source_path_target_path_and_exact_comparison: ""
  invocation_id_source_path_target_path_and_exact_comparison: ""
  claim_id_source_path_target_path_and_exact_comparison: ""
  subject_digest_source_path_target_path_and_exact_comparison: ""
  policy_digest_source_path_target_path_and_exact_comparison: ""
  scope_digest_source_path_target_path_and_exact_comparison: ""
  audience_deployment_revision_correlation_nonce_challenge_paths_and_rules: ""
  expiry_expected_applied_pins_observation_consume_ack_paths_and_rules: ""
trusted_time_or_freshness_rule: ""
custody_transfer_ref: ""
owner_role: ""
refusal_rule: ""
```

Fill `item` from the fixed set in the table. Candidate target paths are documentary references only, not pre-approved mappings. `V1` requires the exact existing target path/clause and evidence for complete equality/reference semantics; `EXTENSION` requires versioned new paths; `UNRESOLVED` permits no join.

| Fixed item | Existing PQ-02 source path | Existing PQ-17/20 candidate path/clause (not an approved mapping) |
|---|---|---|
| `grant_identity_and_issuer` | `issuer.roleId`, `issuer.keyRef`, grant `signature.alg`, `signature.value` | No receipt issuer path stated; evidence references `evidenceId`, `digest`, `receiptId`, `receiptDigest` |
| `audience_and_deployment_revision` | `audience`; deployment revision relation unspecified | No explicit audience/deployment revision receipt path stated |
| `invocation_and_attempt` | `invocation`, `attempt` | `invocationId`, `attemptId` |
| `correlation` | `correlation` | No explicit correlation binding path stated |
| `nonce_and_challenge` | `nonce` | `challenge`; equivalence/derivation unspecified |
| `grant_issued_and_expiry_time` | `issuedAt`, `expiresAt` | No explicit grant time binding path stated |
| `policy` | `policy` | `policyDigest` |
| `scope` | `scope` | `scopeDigest` and canonical-scope receipt clause |
| `expected_and_applied_pins` | `expectedPins` | Applied-pins receipt clause / referenced pin evidence |
| `claim_identity` | No `claimId` field in reviewed PQ-02 v1 | `claimId` |
| `subject_identity` | PQ-02 subject/expected-pin scope as defined by frozen source schema | Full subject tuple / `subjectDigest` |
| `observation_consume_ack_outcome` | No observation-source or durable ACK field in reviewed PQ-02 v1 | `independentSource`, evidence/receipt references; Consume/ACK semantics remain unresolved |

Every fixed item must have exactly one response object. Duplicate, missing or mixed decisions refuse the complete tuple. A mismatch in attempt, invocation, claim, subject, policy, scope, pins, audience/deployment binding, nonce/challenge, time or outcome refuses the join. Do not infer nonce=challenge, synthesize claimId, treat a producer log as independent capture, or treat a receipt reference as durable ACK evidence.

## Revision note and current state

Revision 3 adds typed evidence subfields for signed-byte identity, signature coverage, custody and grant/receipt tuple joins. Unknown decision slots are explicitly `UNRESOLVED`; authority/quorum decisions are not selected. **Status:** Proposed / Blocked. **Blocker:** external frozen schema/authority/governance decisions and exact evidence bytes/custody are not supplied. **Next pool:** receive the owner-completed, signed and byte-frozen package; review each exact slot and refusal before considering any status change.

## Revision 4 · proposed custody and decision binding

The following adds response fields only; no wire schema, role or authority is selected. Unknown values remain `UNRESOLVED`; absent, inconsistent or unverifiable links refuse the affected use.

For each Slot A/B evidence object, provide an ordered `custody_edges` list: `ordinal`, `sender_role_ref`, `receiver_role_ref`, `object_evidence_id`, `object_length_bytes`, `digest_algorithm`, `digest`, `transfer_evidence_id`, `transfer_length_bytes`, `transfer_digest_algorithm`, `transfer_digest`, `authentication_and_signed_coverage_ref`, `observed_time_ref`, `resolver_and_immutable_readback_ref`. Each edge must bind identical referenced bytes and be independently authenticated; specify capture-to-receipt and receipt-to-reader edges when applicable. Owner supplies exact capture-receipt signature coverage of raw observation bytes. Missing edge, incorrect order, byte mismatch or producer-only proof refuses the independence claim.

For every Slot E mapping specify `source_slot_and_object_path`, `target_slot_and_object_path`, exact source/target evidence ID, length, digest algorithm/value, signed coverage and custody-edge list, plus exact attempt/invocation/claim/subject/policy/scope comparison. Resolve `grant_receipt_tuple_reference` to these exact objects and verifier rule. An applicable member without a path or verified byte identity refuses the join; applicability exceptions require an explicit signed schema-owner rule, never an inferred N/A.

For each Slot C domain supply owner-defined `allowed_states`, `transition_rule`, `signed_authority_bytes_ref`, `exact_target_bytes_ref`, threshold/counting/recusal, trusted time/revocation and custody evidence. The only currently documented state is `UNRESOLVED`; no resolved state is selected. Missing rule or invalid signature/quorum refuses that domain, independently of the other domain.

For each Slot D pair, principal and key permissions each use `YES`, `NO`, or `UNRESOLVED`; governance must explicitly define their relation to `PERMIT`/`DENY` and the existing issuer/verifier separation. Record signed policy ID, length, digest algorithm/value, signer/quorum authority, validity/revocation and authenticated custody edges. Unknown, contradictory or unauthorized entries refuse the dependent claim. These are proposed form conventions, not an approved policy.

PQ-07/08 allowlist mapping has its own single canonical selector; no response in these slots chooses it or establishes normative coverage. Current modernization HEADs are Core f47ed43f64ec43381e4cf6beac0461b063e7b7e2, HB 062ca5af99a0e4066327c6e66370528f0c92365f, Studio f9aac636720271c0ec3529c71672b3b457b7c49d. The document gaps remain unresolved owner decisions; this documentation-only update does not establish current reader implementation coverage. Status Proposed / Blocked / EvidenceUnavailable; runtime NotRun.
