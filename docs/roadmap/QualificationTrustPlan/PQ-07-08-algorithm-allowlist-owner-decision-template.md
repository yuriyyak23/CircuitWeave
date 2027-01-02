# PQ-07/08 · algorithm allowlist owner decision template

**Template ID:** `PQ-07-08-ALGORITHM-ALLOWLIST-OWNER-DECISION-TEMPLATE-20261227-01`  
**Owners:** PQ-02 register owner + Authority/schema owner; independent verifier reviews  
**Revision:** v3  
**Status:** `Proposed` / `Blocked`; all choices and values blank; the PQ-07/08 allowlist evidence-reference slot remains `UNRESOLVED`.

## Revision basis and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- [QualificationTrustPlan queue](README.md), [PQ-07/08 algorithm link v3 review](../archive/QualificationTrustPlan/PQ-07-08-algorithm-link-v3-review.md), [PQ-07/08 owner form v3](PQ-07-08-owner-input-form.md), current [PQ-02 referenced-evidence contract owner form](PQ-02-reference-contract-owner-form.md), [PQ-02 external-input register](PQ-02-external-input-register.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs (F18/ST07 and F16).

The referenced forms and handoffs contain uncommitted content; HEADs do not freeze those document bytes. The PQ-02 owner form is blank and unresolved by design. F18/ST07 and F16 handoffs report missing approved transport tuple, producer receipt and actual Host-issued context/receipt inputs; they do not supply allowlist evidence.

**Revision note v2:** expands the separate PQ-02 mapping row into individually blank fields for either exactly one named item/clause or a formal registry-extension decision, plus bytes/digest, scope/purpose, publisher/approver signature, custody/readback and revocation/freshness coverage. No row, branch, schema field, value, approval or evidence ID is selected or assigned.

**Revision note v3:** the PQ-02 item-mapping choice below is the sole canonical decision selector. The earlier top-level choice is retained only as a deprecated, non-authoritative legacy field for traceability and must not be completed or used to resolve the decision. All evidence sections remain required as applicable to the canonical branch; no value, branch, approval or evidence ID is selected or assigned.

## Decision identity and choice

- PQ-02 provenance item label (not a PQ evidence ID): ______________________________
- Decision owner(s), role(s) and decision authority reference: ______________________________
- Decision revision/date: ______________________________
- Scope of this decision (PQ-07/08, endpoint/policy, protocol/use and schema/version): ______________________________
- **Deprecated legacy choice — non-authoritative; do not complete or use.** Retained only to identify the former field. The canonical decision is made solely in “Canonical PQ-02 item-mapping decision” below. Any pre-existing value in this legacy field is ignored and requires owner clarification if it conflicts with the canonical selector.
  - ☐ `EXISTING_REFERENCE_SUFFICIENT`
  - ☐ `VERSIONED_REGISTER_OR_REFERENCE_CHANGE_REQUIRED`
  - ☐ `UNRESOLVED_BLOCKED`
- Exact existing approved contract ID/version (only if supplied and approved): ______________________________
- Remaining blocker/limits: ______________________________

This template creates no evidence ID and no approval. Do not choose an existing reference as sufficient merely because it is a candidate listed below.

## Canonical PQ-02 item-mapping decision (blank until authorized)

This is the **only authoritative decision selector** in this template. It maps the allowlist assertion either to exactly one existing named PQ-02 item with normative coverage, or to a formal versioned registry/reference extension. This row is a document decision prompt, not a schema field or evidence reference. Enter exactly one choice; blank, multiple, conflicting or partially supported input remains `UNRESOLVED_BLOCKED`. The deprecated legacy choice above has no authority and does not create a second decision.

### Decision authority and single choice

- PQ-02 register owner / role / authority reference: ______________________________
- Authority/schema owner / role / authority reference: ______________________________
- Independent verifier / role / authorization reference: ______________________________
- Decision revision/date: ______________________________
- **Canonical decision selector — exactly one choice (none selected):** ☐ `EXISTING_NAMED_ITEM_COVERS_ALLOWLIST` ☐ `FORMAL_VERSIONED_REGISTRY_EXTENSION_REQUIRED` ☐ `UNRESOLVED_BLOCKED`
- Owner signature or authenticated decision reference: ______________________________
- Required quorum/threshold and authorization basis: ______________________________
- Independent verifier disposition/evidence reference/revision/limits: ______________________________

### Existing named item branch (complete only if that choice is selected)

- Exact one PQ-02 item number and title (one only): ______________________________
- Exact approved contract/registry version: ______________________________
- Exact normative clause and field path binding the allowlist assertion to that item: ______________________________
- Exact allowlist artifact reference/version resolved by the clause: ______________________________
- Exact allowlist bytes, byte boundary, byte length and SHA-256 covered: ______________________________
- Protocol/purpose, scope, accepted algorithms/parameters and membership rule covered: ______________________________
- Publisher identity/role and authorization reference covered: ______________________________
- Approver identity/role, authorization and signature coverage covered: ______________________________
- Custody/source, resolver and immutable readback covered: ______________________________
- Revocation/status source, generation, trusted time, `checkedAt`, freshness and recheck covered: ______________________________
- How existing `PQ02-EV-REGISTRY-REFS` and/or `PQ02-EV-SIGNER-REFERENCE` resolve those exact semantics (cite exact clauses; do not infer): ______________________________
- Existing approved refusal/status for any missing or mismatched component: ______________________________
- Remaining limits/blocker: ______________________________

### Formal versioned registry/reference extension branch (complete only if that choice is selected)

- Reason no single existing PQ-02 item/contract covers the allowlist: ______________________________
- Extension decision owner and authority reference: ______________________________
- Proposed change description and affected registry/reference contract (version/ID remain unassigned): ______________________________
- Required allowlist bytes, scope/purpose, publisher/approver, signature, custody/readback and revocation semantics to be covered: ______________________________
- Registry/schema review and compatibility dependency: ______________________________
- Old/unknown-reader refusal requirement: ______________________________
- Required approving roles/quorum and independent verifier disposition: ______________________________
- Existing approved refusal/status while extension is absent or unapproved: ______________________________
- Remaining limits/blocker: ______________________________

Generic availability of `raw bytes/digest`, `source role`, `custody`, `trusted time/revocation`, or signer/quorum fields elsewhere in the PQ-02 response form is not normative coverage by itself. No branch or signature is preselected, and this section assigns no evidence ID or schema field. Required evidence slots in the selected branch and the sections below provide the evidence for the single canonical choice; they are not additional decision selectors. Any conflict between a legacy value and the canonical choice is refused pending owner clarification; the legacy value cannot override the canonical selector.

## Exact allowlist artifact, bytes and scope

- Allowlist artifact name and exact version/revision: ______________________________
- Source path or protected immutable URI/reference: ______________________________
- Exact bytes or approved protected bytes reference: ______________________________
- Byte boundary (which exact bytes are hashed/signed): ______________________________
- Byte length: ______________________________
- SHA-256 over those exact bytes; who computed/independently verified it: ______________________________
- Canonicalization/media/schema version, if applicable: ______________________________
- Protocol and use covered (e.g. TLS negotiation and/or package-signature verification): ______________________________
- Allowed algorithm identifiers and exact parameters/constraints: ______________________________
- Applicable package/schema/registry version: ______________________________
- Endpoint, audience, policy and generation scope, including exclusions: ______________________________
- Effective revision/time and expiry: ______________________________
- Selected signer algorithm and exact membership rule/result against these bytes: ______________________________
- Limits and unsupported algorithms/uses: ______________________________

## Publisher, approver, signature and authority

Record the allowlist publisher and the decision approver separately from the signer whose algorithm is checked.

### Publisher

- Publisher accountable owner/role: ______________________________
- Publisher authorization source, role scope and exact key reference: ______________________________
- Publisher signature/authentication bytes or protected reference: ______________________________
- Signature algorithm and trust/chain reference: ______________________________
- Exact bytes/decision covered by signature: ______________________________
- Publisher key validity/revocation source and check time: ______________________________

### Approver / decision authority

- Approving owner name/role and authority scope: ______________________________
- Independently resolvable approver authorization/key reference: ______________________________
- Approval signature or authenticated approval evidence reference: ______________________________
- Exact allowlist bytes, scope and decision revision covered: ______________________________
- Required quorum/threshold and conflict/abstention rule reference: ______________________________
- Approver key validity/revocation source and check time: ______________________________
- Effective decision date/revision: ______________________________

## Custody, resolver and readback

- Original source owner/custodian: ______________________________
- Authenticated source/delivery channel and recipient role: ______________________________
- Custody/transfer event references and times: ______________________________
- Exact length/SHA-256 check at source and each required handoff: ______________________________
- Independent verifier/resolver role and authorization reference: ______________________________
- Resolver reference, exact returned object and readback result: ______________________________
- Retention and immutable-byte/readback rule: ______________________________
- Transformation/canonicalization (if any) and approved rule/version: ______________________________
- Custody limits and failure/refusal behavior: ______________________________

## Revocation, expiry and freshness

- Applicable allowlist, publisher and approver generation/revision: ______________________________
- Trusted time source and authorization reference: ______________________________
- Revocation/status source and authenticated response reference: ______________________________
- Status for the allowlist and relevant signing keys: ______________________________
- `checkedAt`: ______________________________
- Approved maximum age/freshness window and source decision reference: ______________________________
- Required recheck event (intake, package acceptance, use, rotation or other): ______________________________
- `issuedAt` / `expiresAt` and validity check: ______________________________
- Future/rollback clock handling: ______________________________
- Missing, stale, revoked, indeterminate status behavior: ______________________________

## Existing PQ-02 reference mapping decision

Candidate references below are not selected by this template. For each candidate, state its exact normative coverage and the exact missing coverage. Do not assign new IDs.

| Existing reference | Exact approved artifact/bytes it resolves | Normative clause and signature coverage | Scope/purpose and membership semantics | Custody/resolver/readback | Revocation/freshness | Coverage result / gap |
|---|---|---|---|---|---|---|
| `PQ02-EV-REGISTRY-REFS` |  |  |  |  |  |  |
| `PQ02-EV-SIGNER-REFERENCE` |  |  |  |  |  |  |

- Are both references required? Explain with exact contract clauses: ______________________________
- Does either reference resolve the full allowlist artifact, approval and custody, or only a related registry/signer value? ______________________________
- PQ-02 register owner decision and exact evidence reference mapping: ______________________________
- If no existing reference is sufficient, separately versioned change decision owner/dependency (leave ID unassigned): ______________________________
- Applicable existing refusal behavior from the approved contract: ______________________________

## Reviewer disposition and signatures

### PQ-02 register owner

- Name/role and authority source: ______________________________
- Decision and reasoning against the exact references above: ______________________________
- Signature/authenticated decision evidence reference/date: ______________________________
- Limits and unresolved gaps: ______________________________

### Authority/schema owner

- Name/role and authority source: ______________________________
- Decision and approved scope/version: ______________________________
- Signature/authenticated decision evidence reference/date: ______________________________
- Limits and unresolved gaps: ______________________________

### Independent verifier

- Name/role and authorization reference: ______________________________
- Exact bytes, signatures, membership, custody and freshness checks performed: ______________________________
- Result (one): ☐ `ACCEPTED_UNDER_EXISTING_REFERENCE` ☐ `REFUSED_OR_INCOMPLETE` ☐ `UNRESOLVED_BLOCKED`
- Existing approved refusal/status and reason (do not invent a code): ______________________________
- Evidence/review artifact reference, revision and date: ______________________________
- Limits and remaining gaps: ______________________________
- Signature/authenticated review reference: ______________________________

## Fail-closed disposition

Until the decision is authorized and all required bytes, scope, signer/approver, signature, custody/readback and revocation/freshness semantics are independently resolved, the allowlist slot remains `UNRESOLVED`; the decision remains `Proposed` / `Blocked`; missing inputs remain `EvidenceUnavailable`; checks not performed remain `NotRun`. Unknown algorithm membership is not treated as an authenticated negative decision, and no PQ-07/08 readiness or verdict follows from this form.

## Limits, blockers and next pool

**Limits:** blank decision template only. It adds no schema field, evidence ID, allowlist value, pin, owner approval, signer, provenance, receipt or verdict. It selects neither candidate PQ-02 reference.

**Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of README, algorithm-link review, owner form, PQ-02 owner form/register and current handoffs; updated only this existing untracked template. No tests, build, restore, runtime, live evidence check or production-source inspection. WinUI and its graph were not accessed.

**Blockers:** exact approved allowlist bytes/scope; publisher and approver authority/signatures; independent custody/resolver/readback; revocation/freshness semantics; PQ-02 register-owner decision on existing references or a versioned change.

**Next pool:** PQ-02 register owner + Authority/schema owner complete the decision fields and independently authorized verifier checks exact artifacts. Until then keep the slot unresolved and D1–D6 blocked.
