# PQ-07/08 · algorithm evidence-link v3 adversarial review

**ID:** `PQ-07-08-ALGORITHM-LINK-V3-REVIEW-20261227-01`  
**Owner:** Host + Deployment + Core review; PQ-02 register owner + Authority/schema decide; independent verifier accepts evidence mapping  
**Revision:** v1  
**Status:** `Proposed` / `Blocked`; candidate refs not accepted as allowlist evidence; D1–D6 remain blocked.

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4` (matches expected).
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- Current [PQ-07/08 owner form v3](PQ-07-08-owner-input-form.md), [algorithm link review](PQ-07-08-algorithm-link-review.md), current [PQ-02 referenced-evidence contract owner form](PQ-02-reference-contract-owner-form.md), [PQ-02 external-input register](PQ-02-external-input-register.md), and current [QualificationTrustPlan queue](README.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), and [Studio handoff](../RepairPlan/handoff-studio.md).

Targeted local status shows the form and prior algorithm-link review as untracked parallel work; no other changes were reverted. The queue keeps PQ-07/08 dependent on approved schema/pins. F18/ST07 and F16 handoffs still lack the approved transport tuple, producer receipt and actual Host-issued context/receipt inputs. Their revisions are context, not allowlist authority.

## Adversarial result

The v3 form **does not select** either candidate reference and explicitly labels the allowlist evidence slot `UNRESOLVED`. That prevents a reader of the form from treating `PQ02-EV-REGISTRY-REFS` or `PQ02-EV-SIGNER-REFERENCE` as accepted allowlist evidence by default. It records blank prompts for artifact/version, length/SHA, approval reference, membership result and checked revocation time. No algorithm or approval value is present.

The candidate refs are not interchangeable:

- `PQ02-EV-SIGNER-REFERENCE` covers the chosen signer role/key reference, approved algorithm and signature-chain reference. That can evidence the algorithm attached to a signer input if the exact bytes resolve; it does not, by itself, prove the complete normative allowlist, allowlist scope, approval authority, signature coverage or custody.
- `PQ02-EV-REGISTRY-REFS` covers the listed schema-registry records and registry revision. The reviewed register does not explicitly say that these records contain the exact approved TLS/signature algorithm set or its authorization/custody semantics.
- PQ-17/20 v1 outer `evidenceId/kind/digest/receiptId/receiptDigest/independentSource/limitsDigest` slots do not solve the unresolved inner contract. The PQ-02 referenced-evidence owner form requires an authorized decision on exact v1 semantics or a versioned extension; it is blank and unresolved.

Therefore a candidate ref alone, or the pair without an owner-approved mapping, cannot pass as allowlist evidence.

## Exact pass conditions

Accept allowlist evidence only after the PQ-02 register owner, Authority/schema owner and authorized independent verifier record an explicit mapping decision against exact artifacts. The completed decision must establish all of the following:

1. **Exact approved bytes:** an immutable allowlist artifact/reference with contract or registry version, exact byte boundary, byte length and SHA-256 verified from those exact bytes. A free-text algorithm name or signer `alg` is not the allowlist.
2. **Applicable scope:** the artifact says which protocol/use is covered (TLS and/or package-signature verification), accepted algorithms and parameters, schema/package version, endpoint or policy scope where applicable, and effective revision. The selected signer algorithm must be checked against the exact applicable list and rule. Do not infer this scope from adjacent package `scope`/`audience` fields.
3. **Authorized signer/approver:** identify the allowlist publisher and decision approver separately from the signer whose algorithm is being checked; provide exact role, key/authorization reference, algorithm, signature bytes/reference and signature coverage over the canonical allowlist and approval decision. Record quorum/approval basis where required by the owner contract.
4. **Custody and resolver:** identify source and custodian, authenticated delivery path, independently resolvable authorization, retention/readback and any transfer checks. The verifier must resolve the referenced exact bytes independently; a producer-supplied digest or two copies from one source do not establish custody.
5. **Revocation and freshness:** identify the trusted time and revocation source, the applicable approval/key/list generation, `checkedAt`, maximum-age/freshness rule, recheck event and unavailable/stale/revoked behavior. A timestamp with no approved freshness bound does not pass.
6. **Exact existing-slot decision:** state whether `PQ02-EV-REGISTRY-REFS`, `PQ02-EV-SIGNER-REFERENCE`, or both resolve the required bytes/approval/custody, cite their normative clauses and signature semantics, and show how the independent reader verifies membership. If none does, do not claim v1 sufficiency; the PQ-02 register owner must issue a separately versioned register decision before assigning any new ID.

Reviewer disposition must cite exact artifact revisions and source references, limits, performed checks and the authorized owner decision. Until then the `UNRESOLVED` slot remains unresolved.

## Exact fail-closed refusal conditions

Keep the slot `UNRESOLVED` and the dependent work `Blocked` / `EvidenceUnavailable` if any of these conditions holds:

- only a candidate PQ-02 ref, algorithm label, local digest or signer `alg` is supplied, with no exact allowlist bytes;
- bytes, length, digest domain/version or registry resolution are missing, ambiguous or mismatched;
- scope/purpose does not explicitly cover this TLS or signature use, schema/version, or relevant endpoint/policy;
- publisher/approver identity, role authorization, key reference, signature coverage, quorum basis or custody cannot be independently checked;
- algorithm membership is not evaluated against the exact applicable allowlist version;
- revocation source, generation, trusted time, `checkedAt`, freshness bound or recheck is absent, stale, revoked or indeterminate;
- owner mapping to existing refs is blank, conflicting, unsupported or inferred from PQ-17/20 generic outer evidence fields;
- a separately versioned PQ-02 mapping is needed but not approved and registered.

Use only a refusal/status already defined and approved by the applicable PQ-02/schema contract. This review does not mint a refusal code or claim that a draft `PQ02_SIGNATURE_INVALID`/`PQ02_SCHEMA_UNKNOWN` label is an implemented return. Unknown/absent proof is not a verified negative algorithm decision and cannot be converted to `Rejected`.

## Limits, status and next pool

This is a document-only adversarial review. Form v3 correctly blocks candidate-reference acceptance by leaving the mapping unresolved, but its prompts do not yet independently enforce all pass conditions above, especially allowlist scope/purpose, approver key authorization/signature coverage, custody/readback and a bounded freshness rule. No form or shared schema was changed in this pool. No algorithm, pins, authority, approval, provenance, receipt or verdict was fabricated.

**Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of the queue, form v3, prior algorithm-link review, PQ-02 register/owner form and current handoffs, plus scoped `rg`. Only this review file was created. No tests, build, restore, runtime or live evidence checks. WinUI and its transitive graph were not inspected.

**Blockers:** exact approved allowlist bytes and scope; independently authorized publisher/approver and signature coverage; custody/resolver/readback; current revocation/freshness rule and status; PQ-02 owner mapping to existing refs or separately versioned register decision. Pins/algorithms remain blank; D1–D6 remain `Proposed` / `Blocked`.

**Next pool:** PQ-02 register owner + Authority/schema owner fill the existing referenced-evidence decision form with the exact slot-to-allowlist mapping and approvals; independent verifier reviews those exact bytes and semantics. If an existing slot cannot cover all pass conditions, keep the form slot unresolved and wait for the register owner's versioned decision. Do not select either candidate ref on this review alone.
