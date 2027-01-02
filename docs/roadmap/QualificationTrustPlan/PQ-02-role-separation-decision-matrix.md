# PQ-02 · role separation decision matrix

**ID:** PQ-02-role-separation-decision-matrix-20261227-01
**Owner:** Deployment + Core + Studio; PQ-02 authority/schema, PQ-17/20 schema/verifier and governance decide role authorization.
**Status:** Proposed / Blocked · all owner choices and authority references intentionally blank
**Purpose:** Reader-first owner decision matrix for three distinct duties: grant issuer, signed receipt signer and observation source. This document approves no role, key, exception or authority.

## Separation rule for owner decision

Treat the three duties as distinct role slots with separate provenance and authorization references. Do not infer that a key authorized for one slot is authorized for another. Do not treat a receipt signer as an observation source unless an authorized capture rule proves that source observed the event. Do not treat an observation source as signer merely because it emitted a log.

PQ-02 role model says issuer and verifier use distinct role IDs and independent key references for a PQ attempt, and issuer, producer, verifier and decision publisher must be distinguishable. PQ-17/20 requires an independent signer for a receipt but does not name a concrete nested receipt-signer JSON path in the reviewed v1 schema. This matrix keeps receipt signer and observation source as separate duties and asks owners to define any governed role overlap explicitly. No overlap is accepted by default.

## Blank decision matrix

For each role row, select exactly one value in the single-valued Choice field: V1_REFERENCE_SUFFICIENT, VERSIONED_EXTENSION_REQUIRED or UNRESOLVED_BLOCKED. Leave it blank until an authorized owner responds. Blank, conflict, missing contract clause, missing quorum or missing evidence means UNRESOLVED_BLOCKED; there is no default to v1 coverage.

| Distinct role | Candidate existing field paths / receipt clause | Choice token | Required authority evidence and source role | Capture/signature bytes and custody | Required binding | Reader check and refusal | Owner / signer / quorum reference |
|---|---|---|---|---|---|---|---|
| Grant issuer | PQ-02 role-pin signed payload issuer.roleId, issuer.keyRef, signature.alg, signature.value; signed payload includes audience, policy, invocation, attempt, correlation, issuedAt, expiresAt, nonce, scope and expectedPins. PQ-17/20 receipt binds attemptId, invocationId, claimId, challenge, subject tuple, policyDigest, scopeDigest, applied pins, outcome and publication; no explicit issuer field is listed in receipt bindings. |  | Approved issuer-role authorization and registry/delegation; trusted key reference, approved algorithm and current signer/key generation; exact package/schema decision reference. | Exact canonical grant/package bytes, signedPayload bytes and signature; byte length/digest reference from approved source; capture/transfer custody from issuer to Host. | Bind exact signed grant to deploymentRevision, audience, policy/scope, invocation, attempt, correlation, nonce reference, issuedAt/expiresAt, ordered expected pins and original Host session. Define approved claimId source separately. | Verify registry/version, exact signed bytes, role/key authorization, signature coverage, scope, validity and same-attempt binding. Unknown or invalid issuer, stale/revoked key, absent bytes or tuple mismatch → schema/signature/scope refusal or EvidenceUnavailable. Refuse issuer/verifier role or key collision under PQ separation. | Decision owner roles: ; authorized grant issuer role/key ref: ; independent verifier: ; required decision signers/quorum: ; signed decision reference: |
| Receipt signer | PQ-17/20 verdict has verifier.verifierId/role/organization/keyId and verdict signer.signerId/keyId/algorithm/signature/signedAt/expiresAt/revocationRef. The receipt contract prose requires an independent signer, but does not specify the receipt’s nested signer field path/schema. |  | Approved receipt-signing role and key authorization, independent verifier/delegation record, algorithm/version policy, trust/revocation reference and authorized scope. Distinguish receipt signer from final verdict signer unless an owner-approved binding states otherwise. | Exact canonical signed receipt bytes and signature coverage over receipt/evidence identity, digest and full required tuple; retain resolver reference, length/digest and key-generation evidence. | Bind receiptId, evidence kind/digest, attemptId, invocationId, claimId, challenge, full subject tuple, policyDigest, scopeDigest, applied pins, outcome and publication to the original evidence bytes. | Verify exact receipt bytes, signer authorization, signature, revocation/expiry, no replay and exact tuple/digest. Missing concrete signer path/contract, independent role authorization or bytes → Refused/EvidenceUnavailable. Do not use grant signature as receipt signature by default. | Decision owner roles: ; receipt-signer role/key ref: ; verifier authorization ref: ; required decision signers/quorum: ; signed decision reference: |
| Observation source | PQ-17/20 evidence row independentSource is a source reference; receipt must be independently signed and evidence must resolve to immutable bytes. Neither path names a concrete source-role authorization or capture-point field. |  | Approved observer/provider/source role, scope, authorization and independently resolvable key/channel reference; governance decision whether source is external service, Host/Studio observer or trusted store. | Raw observation bytes captured at the event boundary; exact byte boundary/length/digest; authenticated observer receipt identifying capture point/event and source. Preserve custody and transfer/readback. Producer log alone is not independent capture. | Bind observation to source role, capture point/event, deploymentRevision, invocation, attempt, correlation and relevant grant/ExpectedContext/session/challenge; preserve subject/policy/scope joins where the observation is used by PQ-17/20. | Resolve independentSource to authorized observer and prove capture/custody; recompute bytes/digest and event tuple. Unknown source, self-reported log, missing capture point, transfer gap or cross-attempt event → Refused/EvidenceUnavailable. Do not infer observer authority from a receipt signature. | Decision owner roles: ; observation-source role/key/channel ref: ; independent verifier: ; required decision signers/quorum: ; signed decision reference: |

## Mixed-role and separation outcomes

| Observed condition | Reader-first disposition |
|---|---|
| Same roleId/keyRef is used for grant issuer and PQ verifier | Refuse role separation under PQ-02; PQ-02 schema requires distinct issuer/verifier role IDs and independent key references for one PQ attempt. |
| Grant issuer key is offered as receipt signer without an explicit authorized receipt-signing role/contract | Refuse or mark EvidenceUnavailable; grant signature does not automatically authenticate a separate evidence receipt. |
| Receipt signer merely signs producer log bytes but did not capture/attest the event under an authorized source contract | Do not call the log independent observation. Evidence remains incomplete/blocked; a signature alone does not prove event observation. |
| Observation source reference is populated but cannot resolve to authorized role/scope/capture boundary | Refuse source custody claim; PQ-17/20 independentSource string is not self-authorizing. |
| Receipt signer and observation source are proposed as one actor/key | Keep UNRESOLVED_BLOCKED until governance/schema owners decide whether the duties may be combined and specify independent capture, signer authorization, exact receipt fields and quorum. No overlap default. |
| Any role collision, missing owner response, absent source bytes, stale/revoked trust or tuple mismatch | Keep the affected input EvidenceUnavailable/Blocked or refuse mismatch; do not infer v1 coverage or a verdict. |

This table is proposed refusal intent, not an observed reader result. The PQ-02 schema’s local Standard/ExtendedLocal role-co-location exception is not applied here as an implicit PQ exception. Any exception requires an explicit owner decision and remains blocked until its authority/evidence rules are specified.

## Required owner response per role

Each owner response must identify:

1. exact existing schema/receipt field path and normative clause, or proposed versioned extension field path/schema version;
2. authorized role, key/channel reference, scope and independent registry/delegation source;
3. exact raw bytes, byte boundary, length/digest rule, signature coverage and custody/transfer/readback;
4. binding to original invocation/attempt/claim, subject/policy/scope, audience/deployment revision and challenge/nonce where applicable;
5. verifier identity/authorization, freshness/revocation check and refusal mapping;
6. effective version and unsupported-version behavior;
7. governance-required signers, quorum/threshold, conflict/abstention rule and canonical signed decision reference.

Leave every response field above blank until owners supply it. Do not create or assign evidence IDs in this matrix.

## Revisions, inputs, limits and result

- **Core HEAD:** 64eca38a541f6b1f2e9ea0c30eacc3da583309a4; pre-existing local changes and other untracked files were preserved.
- **HybridCPU Compilers HEAD:** 9b71dd854d34f220998249558c5d5509a8cdf93c.
- **Studio HEAD only:** 76ffca4459ac417b072cc06288601538a0dad062; fresh handoff read. No WinUI project or graph inspected.
- **Exact inputs:** QualificationTrustPlan/README.md; PQ-02-v1-mapping-template-review.md; PQ-02-v1-mapping-response-template.md; PQ-02-role-pin-schema.md; PQ-17-20-scoped-verdict-schema.md; current RepairPlan/handoff-core-hb.md; current RepairPlan/handoff-studio.md.
- **Evidence links:** [v1 mapping template review](../archive/QualificationTrustPlan/PQ-02-v1-mapping-template-review.md), [mapping response template](PQ-02-v1-mapping-response-template.md), [PQ-02 role/pin schema](PQ-02-role-pin-schema.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).
- **Commands/outcomes:** read-only git rev-parse HEAD, git status --short and Get-Content completed. No tests, build, restore, runtime, live receipt check or WinUI/graph operation was run.
- **Limits:** blank decision matrix only. No roles, keys, authorities, overlap exceptions, evidence IDs, receipts, approvals or verdicts were selected or created.
- **Status/blocker:** Proposed / Blocked. Receipt signer nested field contract, observation-source authorization/capture contract, role separation references, owner quorum and external evidence remain unavailable.
- **Next pool:** Deployment + Core + Studio with PQ-02 schema/authority, PQ-17/20 verifier and governance owners resolve exact role/key authorization and per-role v1/extension mapping; supply source bytes and custody only under approved contracts. Until then retain blank choices and blocked state.
