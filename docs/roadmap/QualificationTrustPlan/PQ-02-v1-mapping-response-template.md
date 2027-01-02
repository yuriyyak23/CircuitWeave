# PQ-02 · v1 mapping response template

**Template ID:** PQ-02-v1-mapping-response-template-20261227-01
**Status:** Proposed / Blocked · all owner responses and choices intentionally blank
**Owners asked to respond:** Deployment + Core + Studio, with PQ-17/20 schema/verifier, authority/registry, CA/trust and governance/store owners where named below.

## Response rules

For each of the eight items, fill exactly one choice token in its single-valued Choice field:

- V1_REFERENCE_SUFFICIENT — only when the exact existing v1 field(s) and normative referenced-evidence semantics are cited and shown to bind the item.
- VERSIONED_EXTENSION_REQUIRED — when v1 does not express or verify the required semantics; specify a proposed contract/schema version and exact fields, leaving approval/version assignment to owners.
- UNRESOLVED_BLOCKED — no sufficient mapping or owner input.

Leave Choice blank until owners decide. Blank, conflicting, partially completed, or unsupported values are UNRESOLVED_BLOCKED. There is no default to v1 sufficiency. A schema field name or populated reference alone is not proof of actual bytes, source authority, or live observation.

Do not assign evidence IDs, calculate/fill digest values, supply keys or credentials, sign a response, or mark approval. Identify expected external evidence by descriptive object/source only until PQ-02 register owners assign any mapping after an approved decision.

## PQ-17/20 v1 field reference guide

Existing verdict v1 names evidence-row fields: evidenceId, kind, digest, status, attemptId, invocationId, claimId, subjectDigest, policyDigest, scopeDigest, receiptId, receiptDigest, independentSource and limitsDigest. Its signed receipt must bind evidence identity/kind/digest, attempt/invocation/claim, challenge, complete subject tuple, policy, canonical scope, applied pins, outcome and publication. Referenced bytes must be immutable and signed.

These paths can form a high-level reference/join. They do not automatically define a referenced observation's source role, capture point, transfer custody, time/revocation event, nonce transition or durable ACK semantics. For each v1 response, cite the exact contract clause and exact referenced object fields that supply those semantics.

## Eight item response records

### 1. Capture source and role

**Existing schema paths to assess:** PQ-02 role-pin signed payload issuer.roleId, issuer.keyRef, verifier.roleId, verifier.keyRef; signature.alg and signature.value. PQ-17/20 evidence row independentSource; receipt signer/independent signer requirements.

- Choice token (blank until owner decision):
- Exact v1 field(s) and normative receipt/resolver clause, if selecting V1_REFERENCE_SUFFICIENT:
- Or proposed extension contract/schema version and exact source-role, authorization, capture-point/event, attestor and signature-coverage fields:
- Source/observer role, scope and capture point:
- Independent registry/delegation/key-authorization reference:
- Raw signed observation/attestation bytes and byte boundary:
- Length/digest rule and where the expected reference comes from independently:
- Custody/transfer/resolver/readback link:
- Verifier role/key authorization and checks:
- Refusal for unknown/unauthorized role, producer-only log or unavailable source:
- Effective version and old-reader behavior:
- Required approving owner roles, signer/quorum reference and decision-signature format:
- Exact external evidence still needed (leave references unassigned):
- Unresolved blocker/state:

### 2. Raw observation bytes and digest

**Existing schema paths to assess:** PQ-17/20 evidence row digest and limitsDigest; receiptId/receiptDigest; contract rule that references resolve to immutable bytes and a signed receipt. Verdict unsignedBytes/unsignedSha256 apply to verdict bytes.

- Choice token (blank until owner decision):
- Exact v1 field(s) and normative byte/resolver clause, if selecting V1_REFERENCE_SUFFICIENT:
- Or proposed extension contract/schema version and exact object-reference, length, digest-domain, canonicalization, retention/readback fields:
- Authoritative raw object and capture boundary:
- Exact byte boundary/media/schema version:
- Length and digest method/domain:
- Independent expected digest/reference source:
- Signature coverage over object reference and identity:
- Custody hops, transformation rule and immutable readback:
- Verifier recomputation and mismatch refusal:
- Effective version and old-reader behavior:
- Required approving owner roles, signer/quorum reference and decision-signature format:
- Exact external evidence still needed (leave references unassigned):
- Unresolved blocker/state:

### 3. Host ExpectedContext construction

**Existing schema paths to assess:** PQ-02 signed payload schema, issuer/verifier, audience, policy, invocation, attempt, correlation, issuedAt, expiresAt, nonce, scope, ordered expectedPins and signature; PQ-17/20 row attemptId/invocationId/claimId/subjectDigest/policyDigest/scopeDigest and receipt challenge.

- Choice token (blank until owner decision):
- Exact v1 field(s) and normative Host-context referenced-evidence clause, if selecting V1_REFERENCE_SUFFICIENT:
- Or proposed extension contract/schema version and exact grant-reference, context-bytes, mapping-version, deploymentRevision, Host/session/event fields:
- Authority grant source role and approved registry/package reference:
- Host owner/role, session/lease and construction capture point:
- Exact grant bytes and exact emitted ExpectedContext bytes/representation:
- Field-by-field mapping for audience, policy/scope, invocation, attempt, correlation, nonce, issuedAt/expiresAt, expected pins and Host-generated challenge:
- Byte length/digest source, independent expected reference and custody link:
- ClaimId source/binding (PQ-02 role-pin v1 has no named claimId field):
- Verifier comparison and mismatch refusal:
- Effective version and old-reader behavior:
- Required approving owner roles, signer/quorum reference and decision-signature format:
- Exact external evidence still needed (leave references unassigned):
- Unresolved blocker/state:

### 4. Studio admission equality

**Existing schema paths to assess:** PQ-07/08 documented caller-supplied ExpectedContext comparison; PQ-17/20 evidence row kind/digest/status and receipt-bound applied pins, outcome, publication, common attempt/subject/policy/scope joins.

- Choice token (blank until owner decision):
- Exact v1 field(s) and normative reader-capture receipt clause, if selecting V1_REFERENCE_SUFFICIENT:
- Or proposed extension contract/schema version and exact ExpectedContext ref, session/frame refs, reader identity, comparison-result/event-order fields:
- Studio reader role/build/schema identity and approved artifact reference:
- Capture point and independent observer source/role:
- Exact ExpectedContext bytes/reference used by reader:
- Exact CW-G3-SESSION/1 and applied frame bytes/references:
- Per-field comparison result/refusal and Consume boundary:
- Tuple join: grant/package, deploymentRevision, policy, audience, invocation, attempt, correlation, nonce reference, challenge, pins and event time/order:
- Length/digest and custody/readback:
- Verifier check and missing/mismatch refusal:
- Effective version and old-reader behavior:
- Required approving owner roles, signer/quorum reference and decision-signature format:
- Exact external evidence still needed (leave references unassigned):
- Unresolved blocker/state:

### 5. Trusted time and revocation

**Existing schema paths to assess:** PQ-02 issuedAt/expiresAt and schema trusted-clock rule; PQ-17/20 verdict scope validFrom/expiresAt and verdict signer signedAt/expiresAt/revocationRef apply to verdict lifecycle.

- Choice token (blank until owner decision):
- Exact v1 field(s) and normative upstream grant/endpoint time-revocation receipt clause, if selecting V1_REFERENCE_SUFFICIENT:
- Or proposed extension contract/schema version and exact trusted-time, revocation-response, generation, checkedAt, max-age, rollback and event-binding fields:
- Trusted-clock source/role and authorization:
- Grant acceptance observation bytes/reference and capture event:
- Studio admission observation bytes/reference and capture event:
- CA/authority response bytes/reference, signer/controller generation and status:
- Grant issuedAt/expiresAt mapping and deploymentRevision:
- Freshness window, future/rollback behavior and independent expected reference:
- Custody/transfer and verifier check:
- Refusal for stale/revoked/unknown/unavailable state:
- Effective version and old-reader behavior:
- Required approving owner roles, signer/quorum reference and decision-signature format:
- Exact external evidence still needed (leave references unassigned):
- Unresolved blocker/state:

### 6. Nonce replay transition

**Existing schema paths to assess:** PQ-02 nonce, issuer/audience/policy, invocation/attempt/correlation and one-shot nonce rule; PQ-17/20 receipt challenge and common attempt joins. Challenge is not assumed to be nonce.

- Choice token (blank until owner decision):
- Exact v1 field(s) and normative authoritative replay-receipt clause, if selecting V1_REFERENCE_SUFFICIENT:
- Or proposed extension contract/schema version and exact replay-store identity/version, operation, atomic result, order and session fields:
- Replay-state owner/source role and authorization:
- Exact nonce value or approved opaque reference:
- Issuer, audience, policy/version, deploymentRevision:
- Lookup vs atomic consume operation and raw result bytes:
- State version/sequence, event time/order, durability/readback:
- Binding to invocation, attempt, correlation and Host session:
- Explicit challenge relationship (or state that values remain separate):
- Custody transfer and verifier replay check:
- Duplicate/unknown/stale refusal:
- Effective version and old-reader behavior:
- Required approving owner roles, signer/quorum reference and decision-signature format:
- Exact external evidence still needed (leave references unassigned):
- Unresolved blocker/state:

### 7. Consume / ACK durability

**Existing schema paths to assess:** PQ-17/20 receipt outcome/publication and common attempt joins; PQ-02 register PQ02-EV-LIVE-CONTEXT is context only, not a separately registered durable outcome.

- Choice token (blank until owner decision):
- Exact v1 field(s) and normative durable Consume/ACK referenced-evidence clause, if selecting V1_REFERENCE_SUFFICIENT:
- Or proposed extension contract/schema version and exact event vocabulary/order, store identity, commit/readback and peer/receiver fields:
- Studio local observer role/capture point:
- Host peer-observer role/capture point:
- Governance-named durable store owner/source:
- Separate Consume result, ACK write attempted/completed, receiver return and peer receipt:
- Exact immutable event bytes, byte boundary/length/digest and signature coverage:
- Session/deploymentRevision/invocation/attempt/correlation/challenge/nonce-reference join:
- Durable commit, independent readback/retention and custody:
- Verifier check and unknown post-ACK/ACK-scope refusal:
- Effective version and old-reader behavior:
- Required approving owner roles, signer/quorum reference and decision-signature format:
- Exact external evidence still needed (leave references unassigned):
- Unresolved blocker/state:

### 8. Custody and transfer

**Existing schema paths to assess:** PQ-17/20 evidenceId/digest, receiptId/receiptDigest, independentSource and immutable-byte/signed-receipt resolver requirement.

- Choice token (blank until owner decision):
- Exact v1 field(s) and normative custody resolver/transfer clause, if selecting V1_REFERENCE_SUFFICIENT:
- Or proposed extension contract/schema version and exact sender/recipient/handoff/transformation/retention fields:
- Source/recipient roles at each hop and their independent authorization references:
- Transfer event/order/time and capture point:
- Exact object bytes/reference and same length/digest across each hop:
- Transformation, if any, and approved versioned rule:
- Signature/attestation coverage and independent verifier:
- Retention/readback and expiry/revocation handling:
- Broken-chain/unknown-source/mismatch refusal:
- Effective version and old-reader behavior:
- Required approving owner roles, signer/quorum reference and decision-signature format:
- Exact external evidence still needed (leave references unassigned):
- Unresolved blocker/state:

## Global owner and signer/quorum response

- PQ-17/20 schema owner decision authority:
- PQ-02 schema/registry owner decision authority:
- Required Host, Studio, CA/trust, replay-state and governance/store roles:
- Independent verifier identity/role and authorization registry/reference:
- Required signer roles for v1 sufficiency decision:
- Required signer roles for extension decision:
- Quorum rule, threshold, abstention and conflict handling:
- Canonical decision bytes/schema/version and signature coverage:
- Signer key authorization, revocation and check event:
- Effective contract/schema version and unsupported-version refusal:
- Final disposition: (blank; owner response required)
- Exact signed decision bytes/reference: (blank until owner supplies)

No quorum or signer is presumed. If authority rules are not supplied, every item stays UNRESOLVED_BLOCKED.

## Status, inputs and limits

- **Core HEAD:** 64eca38a541f6b1f2e9ea0c30eacc3da583309a4; pre-existing local changes and other untracked files were preserved.
- **HybridCPU Compilers HEAD:** 9b71dd854d34f220998249558c5d5509a8cdf93c.
- **Studio HEAD only:** 76ffca4459ac417b072cc06288601538a0dad062; fresh handoff read. No WinUI project or graph inspected.
- **Exact inputs:** QualificationTrustPlan/README.md; PQ-02-next-v1-mapping-review.md; PQ-02-reference-contract-owner-form.md; PQ-02-reference-form-review.md; PQ-02-role-pin-schema.md; PQ-17-20-scoped-verdict-schema.md; current RepairPlan/handoff-core-hb.md; current RepairPlan/handoff-studio.md.
- **Evidence links:** [next v1 mapping review](../archive/QualificationTrustPlan/PQ-02-next-v1-mapping-review.md), [owner form](PQ-02-reference-contract-owner-form.md), [form review](../archive/QualificationTrustPlan/PQ-02-reference-form-review.md), [PQ-02 schema](PQ-02-role-pin-schema.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).
- **Commands/outcomes:** read-only git rev-parse HEAD, git status --short, Get-Content and scoped rg completed. No tests, build, restore, runtime, or WinUI/graph operation was run.
- **Limits:** blank response template only. No selection, contract ID, evidence ID, approval, role/key, bytes, digest, signature, receipt, pin or verdict created or claimed.
- **Status/blocker:** Proposed / Blocked; owners have supplied no signed response, quorum or external evidence.
- **Next pool:** Deployment + Core + Studio and PQ-17/20 schema/verifier owners fill each row with exact contract field/semantics or extension fields, authorized source and signer/quorum references. Unanswered rows remain UNRESOLVED_BLOCKED; then PQ-02 register owners map actual bytes without inventing IDs.
