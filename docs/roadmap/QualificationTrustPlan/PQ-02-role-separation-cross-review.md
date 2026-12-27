# PQ-02 · role separation cross-review

**Review ID:** PQ-02-role-separation-cross-review-20261227-01
**Owner:** Deployment/Core reader-first review; PQ-02 schema/authority, PQ-17/20 schema/verifier and governance owners resolve open role bindings.
**Status:** Proposed / Blocked
**Conclusion:** The decision matrix separates grant issuer, receipt signer and observation source as proposed role slots and leaves owner choices/references blank. It does not itself grant authority, establish quorum, or define a wire mapping. Exact unresolved paths and refusal conditions are listed below. No role, signer, evidence, approval or verdict is selected.

## Field-path crosswalk

| Duty | Existing PQ-02 path | Existing PQ-17/20 path or receipt clause | Exact unresolved mapping |
|---|---|---|---|
| Grant issuer | Signed payload issuer.roleId, issuer.keyRef; signature.alg and signature.value. Signed payload also includes audience, policy, invocation, attempt, correlation, issuedAt, expiresAt, nonce, scope and expectedPins. | Receipt prose binds attemptId, invocationId, claimId, challenge, full subject tuple, policyDigest, scopeDigest, applied pins, outcome and publication. No issuer path is listed in the receipt binding requirements. | Which approved registry/delegation authorizes issuer.roleId/keyRef for the exact policy/audience/scope; how grant issuer identity and exact signed grant bytes are referenced by the execution receipt; mapping to deploymentRevision and claimId source. |
| Receipt signer | PQ-02 schema has top-level grant signature fields; these describe the grant signature, not necessarily execution receipt signature. | Verdict signer path is signer.signerId/keyId/algorithm/signature/signedAt/expiresAt/revocationRef. The receipt contract says a receipt without an independent signer is refused, but does not define a concrete nested receipt signer JSON path/schema in the reviewed v1. | Whether the receipt uses the verdict signer object or a separate receipt-signer identity and key; exact receipt signed bytes/signature coverage; role/key authorization and revocation path; independence from grant issuer and producer. Do not copy verdict signer fields into receipt semantics without owner contract. |
| Observation source | PQ-02 role model names issuer/verifier and pin-issuer roles; there is no dedicated observation-source field in the role-pin v1 payload. | Evidence-row independentSource is a source reference. It is not a role authorization or capture receipt. V1 prose requires independent signer and immutable bytes but gives no capture-point field. | How independentSource resolves to a registered observer/source role, scope/key and capture point/event; whether observation source may also be receipt signer; exact authenticated capture/transfer receipt and its schema. |
| Shared evidence/receipt identity | PQ-02 invocation/attempt/correlation, audience and nonce are in the signed grant. | Evidence row uses evidenceId/kind/digest/status/attemptId/invocationId/claimId/subjectDigest/policyDigest/scopeDigest/receiptId/receiptDigest/independentSource/limitsDigest. Receipt binds challenge and full subject/policy/scope/pins/outcome/publication. | PQ-02 role-pin v1 does not name claimId. Correlation, audience, nonce and grant issuedAt/expiresAt are not named receipt fields in the v1 binding prose. Exact referenced-object mapping must be approved; challenge cannot silently stand for nonce. |

## Non-implication check

- Separate role slots do not identify or authorize any real actor/key. The matrix has blank role/key/registry and decision references.
- PQ-02's distinct issuer/verifier role IDs and independent keys are a documented schema rule for PQ attempts. They do not determine the identity of a receipt signer or prove an observation source captured an event.
- PQ-17/20 verdict signer fields do not automatically specify the execution receipt signer. The receipt’s independent-signer rule is a prose requirement; nested receipt signer wire path remains unresolved.
- independentSource is only an evidence-row reference until an approved registry resolves its role, scope, key/channel, capture boundary and custody.
- The matrix’s proposed “no overlap by default” is a fail-closed planning position, not an approved authority/quorum or existing wire rule for receipt-signer/observer overlap. Any overlap remains blocked pending owner decision.
- No quorum or signer set is implied by listing owner roles. Governance must define required roles, threshold, conflict handling and canonical signed decision bytes separately.
- No concrete wire field for issuer/receipt-signer/observation-source binding is added. Existing receipt reference fields can point to evidence; they do not supply the missing mapping semantics.

## Refusal conditions

| Condition | Reader-first disposition |
|---|---|
| Issuer role/key absent, unknown, unauthorized for scope, signature invalid or key stale/revoked | Refuse grant use; use applicable PQ02_SIGNATURE_INVALID, PQ02_ROLE_COLLISION, scope refusal or EvidenceUnavailable/Blocked. |
| Issuer and PQ verifier share roleId/keyRef where PQ-02 requires distinct roles and independent keys | Refuse under PQ-02 role-separation rule; do not treat as a local override. |
| Receipt signer identity/path/authorization or exact signed-byte coverage cannot be resolved | Refuse receipt or mark EvidenceUnavailable/Blocked; a grant signature or verdict signer reference alone does not fill the receipt contract. |
| Receipt is signed but signer did not observe/capture the event under an authorized capture rule | Do not call it independent observation; required evidence remains Incomplete/Blocked. |
| independentSource is missing, unresolved or names only the producer without an approved independent capture contract | Refuse source-independence claim / EvidenceUnavailable. |
| Observation and receipt-signer duties overlap without explicit approved rule and custody proof | Keep UNRESOLVED_BLOCKED; no role/key reuse is accepted by default. |
| Any grant/evidence/receipt tuple differs in attempt, invocation, claim, subject, policy, scope, audience/deployment mapping, nonce/challenge or pins | Refuse cross-scope/cross-attempt join; preserve original bytes and reason. |
| Required role registry, external bytes, capture event, quorum or version mapping is absent | EvidenceUnavailable/Blocked; no implicit v1 coverage or positive verdict. |

Codes above are existing proposed planning vocabulary where named; no live reader result is claimed and no new code is registered.

## Owner inputs still required

1. Authority/registry owner provides approved issuer role/key and scope authorization references for exact grant bytes.
2. PQ-17/20 schema/verifier owners define a concrete receipt signer path/contract, independent role authorization and signed-byte coverage.
3. Governance names the observation-source authorization model, capture-point evidence, role-overlap policy and decision quorum/signature rules.
4. Host/Studio identify actual capture boundaries and same-attempt references; independentSource resolution must be verifiable.
5. Schema owners specify exact wire or referenced-evidence fields for grant-to-receipt issuer, audience, expiry, nonce, correlation and claimId joins; unsupported versions refuse.
6. Only after these inputs exist can any owner form choice be completed. All current choices remain blank and all role rows remain UNRESOLVED_BLOCKED.

## Revisions, inputs, limits and result

- **Core HEAD:** 64eca38a541f6b1f2e9ea0c30eacc3da583309a4; other tracked changes and untracked work were preserved.
- **HybridCPU Compilers HEAD:** 9b71dd854d34f220998249558c5d5509a8cdf93c.
- **Studio HEAD only:** 76ffca4459ac417b072cc06288601538a0dad062; fresh handoff read. No WinUI project or graph inspected.
- **Exact inputs:** QualificationTrustPlan/README.md; PQ-02-role-separation-decision-matrix.md; PQ-02-v1-mapping-response-template.md; PQ-02-v1-mapping-template-review.md; PQ-02-role-pin-schema.md; PQ-17-20-scoped-verdict-schema.md; current RepairPlan/handoff-core-hb.md; current RepairPlan/handoff-studio.md.
- **Evidence links:** [role-separation matrix](PQ-02-role-separation-decision-matrix.md), [mapping response template](PQ-02-v1-mapping-response-template.md), [template review](PQ-02-v1-mapping-template-review.md), [PQ-02 schema](PQ-02-role-pin-schema.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).
- **Commands/outcomes:** read-only git rev-parse HEAD, git status --short and Get-Content completed; this new review file receives a scoped diff check. No tests, build, restore, runtime, live receipt check or WinUI/graph operation was run.
- **Limits:** document-only cross-review. Matrix/template/shared schema not edited. No role/key/authority, quorum, wire field, evidence ID, receipt, approval or verdict created or claimed.
- **Status/blocker:** Proposed / Blocked; receipt signer field/authorization, observation-source capture/authorization, role overlap/quorum and exact grant-to-receipt mapping remain unresolved.
- **Next pool:** schema/authority + PQ-17/20 verifier + governance owners return exact role authorization and receipt field/contract clauses; Host/Studio provide capture points and same-attempt evidence. Keep all choices blank until then.
