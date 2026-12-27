# PQ-02 · v1 mapping response template review

**Review ID:** PQ-02-v1-mapping-template-review-20261227-01
**Owner:** Deployment/Core independent document review; schema/verifier and governance owners resolve open mappings.
**Status:** Proposed / Blocked
**Conclusion:** The template contains all eight requested rows, a blank single-valued choice token, unresolved default, owner/signer/quorum fields, evidence/custody fields and refusal/version slots. No row implies v1 sufficiency. Its field pointers are useful but remain candidate paths: PQ-17/20 receipt prose names some semantics without a concrete nested receipt JSON path, and the actual v1-versus-extension decision fields are blank as intended. No choice or evidence is selected.

## Eight mapping audit

| Item | Existing path/semantic cited in template | Completeness result | Exact remaining input |
|---|---|---|---|
| Capture source/role | PQ-02 payload issuer.roleId/keyRef, verifier.roleId/keyRef, signature.alg/value; PQ-17/20 independentSource and independent-signer rule. | Correctly gives possible field paths and asks for a normative clause. Does not conflate a populated source string with authorization. | Owner must distinguish grant issuer signature, verdict signer, receipt signer, verifier identity and observation source/observer. Cite exact authorization registry and capture clause, or state exact extension fields. The receipt signer’s concrete nested JSON path/contract is not supplied in current v1 docs. |
| Raw observation bytes/digest | PQ-17/20 evidence.digest, receiptDigest, receiptId and prose requiring immutable bytes plus signed receipt; verdict unsignedBytes/unsignedSha256 called out separately. | Correctly distinguishes verdict bytes from sidecar observation bytes and requests exact boundary, length, digest domain and custody. | Identify the approved resolver/receipt clause for the observation object, not just outer verdict digest properties. Provide exact raw bytes and independent expected reference only when externally supplied. |
| Host ExpectedContext construction | PQ-02 signed payload field set; PQ-17/20 attemptId/invocationId/claimId/subjectDigest/policyDigest/scopeDigest and receipt challenge. | Correctly lists the field families and exposes that claimId is absent from PQ-02 role-pin v1. | Exact context object/reference, mapping version, Host/session identity and independent capture semantics are not fields normatively defined in current receipt v1. Owner must provide referenced contract clause or proposed fields; no actual bytes exist. |
| Studio admission equality | PQ-07/08 ExpectedContext comparison; PQ-17/20 evidence kind/digest/status and receipt-bound applied pins/outcome/publication/common joins. | Distinguishes documented comparison from proof of live equality; requires reader identity, actual bytes and capture. | Current PQ-17/20 prose has binding semantics but no named nested reader-input/comparison-result/event-order paths. Need exact referenced-receipt contract clause or proposed field names and current reader-source identity. |
| Trusted time/revocation | PQ-02 issuedAt/expiresAt; PQ-17/20 verdict scope validFrom/expiresAt and verdict signer signedAt/expiresAt/revocationRef, explicitly scoped in template to verdict lifecycle. | Correctly prevents using verdict signer lifecycle as proof of upstream grant/endpoint freshness. Requires separate acceptance/admission observations. | No current v1 receipt paths for trusted clock source, checkedAt/max-age/rollback, grant/endpoint generation or two gate observations. Owner must cite existing external contract or propose typed fields; source responses/policy are absent. |
| Nonce replay transition | PQ-02 nonce + one-shot rule; PQ-17/20 receipt challenge/common joins; template says challenge is not presumed nonce. | Correctly avoids conflation and names authoritative transition, state version and ordering. | No v1 receipt fields for replay-store identity/version or atomic result. Owner must cite an approved referenced replay receipt contract or propose extension fields; no state owner/receipt supplied. |
| Consume/ACK durability | PQ-17/20 receipt high-level outcome/publication; PQ-02 register’s PQ02-EV-LIVE-CONTEXT identified as context only. | Correctly separates local/peer/store events and asks for commit/readback. It does not assign an ID or imply that the current context row covers outcome. | No v1 semantics for event vocabulary/order, peer receipt or durable commit/readback. Owner must identify existing durable receipt contract or propose extension; store owner/bytes are absent. |
| Custody/transfer | PQ-17/20 evidenceId/digest, receiptId/receiptDigest, independentSource and immutable-byte/signed-receipt requirements. | Correctly requests sender/recipient, per-hop byte identity, transformations, retention and resolver. | Existing v1 references do not themselves define a transfer chain. Owner must cite normative custody/resolver contract or propose versioned custody fields; no source-chain evidence supplied. |

## Form-control audit

- **Eight rows:** present, with one blank enum Choice token per item.
- **No default v1 path:** explicit rule says blank/conflicting/partial means UNRESOLVED_BLOCKED; no row has a selected value.
- **Exact mapping:** each item lists relevant PQ-02 or PQ-17/20 field/semantic paths. Exact contract-clause fields remain blank for owner response. For prose-only receipt semantics, no invented nested JSON path is asserted.
- **Signer/quorum:** each item asks for approving owner roles and signer/quorum reference; the global section asks for decision authorities, role sets, threshold, canonical decision bytes/signature coverage and signer authorization/revocation. All remain blank. No current quorum or signer authorization is supplied.
- **Evidence/custody/refusal:** each item asks for raw evidence, byte/digest/custody details, verifier/refusal and external inputs. Evidence IDs remain intentionally unassigned.
- **Effective version:** each item asks for effective version and old-reader behavior. No extension version or approval is filled.

## Algorithm and role linkage boundary

PQ-02 role-pin schema has a signature algorithm placeholder at signature.alg, issuer role/key at issuer.roleId/keyRef, verifier role/key at verifier.roleId/keyRef, audience, issuedAt/expiresAt, nonce and correlation. Those names are structurally traceable in the base proposal. The template does not—and must not—turn placeholders into approved values or role authority.

PQ-17/20 v1 includes a verdict signer object and requires an independent signer for each receipt, but the reviewed document does not provide a complete nested receipt schema mapping the grant’s issuer/verifier/audience/expiry/nonce/correlation into those receipt fields. Some are joined by common attempt/subject/policy/scope/challenge semantics; the others need an approved referenced-evidence contract or an owner-proposed versioned extension. A new authority is neither needed nor authorized by this review: the existing named owner roles must supply their approved inputs, and any role/key authorization must be resolved from an approved source.

## Missing or ambiguous owner inputs

1. Exact normative v1 referenced-object/receipt contract ID/version and clause for each row, or exact proposed extension field names and signature coverage.
2. Distinct authorization mappings for grant issuer, PQ verifier, verdict signer, execution receipt signer and independent observation source.
3. Governance quorum, required decision roles, signature scheme/coverage, conflict/abstention rule and signer authorization/revocation reference.
4. Actual raw source bytes, expected byte references, capture records and custody chain; none is supplied.
5. Current Host/Studio reader identity and live input/result capture, trusted time/revocation responses, nonce transition receipt, durable ACK store/readback.
6. Exact v1/extension effective version, negotiation and unsupported-reader refusal; all choices remain blank.

These are unresolved owner inputs, not template defects requiring selection by the reviewer. No evidence ID, schema change, value or approval is created.

## Revisions, inputs, limits and result

- **Core HEAD:** 64eca38a541f6b1f2e9ea0c30eacc3da583309a4; local and other untracked work was preserved.
- **HybridCPU Compilers HEAD:** 9b71dd854d34f220998249558c5d5509a8cdf93c.
- **Studio HEAD only:** 76ffca4459ac417b072cc06288601538a0dad062; fresh handoff read. No WinUI project or graph inspected.
- **Exact inputs:** QualificationTrustPlan/README.md; PQ-02-v1-mapping-response-template.md; PQ-02-reference-contract-owner-form.md; PQ-02-next-v1-mapping-review.md; PQ-17-20-scoped-verdict-schema.md; current RepairPlan/handoff-core-hb.md; current RepairPlan/handoff-studio.md.
- **Evidence links:** [mapping response template](PQ-02-v1-mapping-response-template.md), [owner form](PQ-02-reference-contract-owner-form.md), [prior mapping review](PQ-02-next-v1-mapping-review.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).
- **Commands/outcomes:** read-only git rev-parse HEAD, git status --short and Get-Content completed; scoped diff check is run after this review file is created. No tests, build, restore, runtime, external evidence check or WinUI/graph operation was run.
- **Limits:** independent document review only; template and shared schemas were not modified. No owner choice, authority, role/key, evidence ID, bytes, digest, receipt, approval or verdict created or claimed.
- **Status/blocker:** Proposed / Blocked. Template controls are complete enough to solicit responses, but exact v1 clauses/extension fields, quorum and external evidence remain owner inputs.
- **Next pool:** schema/verifier and governance owners return the exact per-row contract mapping and signer/quorum decision; upstream owners provide exact captures/custody. Keep all blank rows UNRESOLVED_BLOCKED until those inputs are independently verifiable.
