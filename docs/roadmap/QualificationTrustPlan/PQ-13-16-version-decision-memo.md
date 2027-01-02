# PQ-13–16 · version decision memo for G5 closure

**ID:** `PQ-13-16-VERSION-DECISION-MEMO-v1`. **Status:** `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; G5 `NotRun`. Decision-ready alternatives only; no policy selected.

## Revisions and reviewed inputs

Checked Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`. Core has concurrent edits, preserved. Inputs: [v1 compatibility memo](PQ-13-16-v1-compatibility.md), [receipt cardinality decisions](PQ-13-16-receipt-cardinality-decisions.md), [cardinality cross-review](../archive/QualificationTrustPlan/PQ-13-16-cardinality-cross-review.md), [artifact closure proposal](PQ-13-16-artifact-closure-proposal.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [negative/refusal review](../archive/QualificationTrustPlan/PQ-17-20-negative-refusal-review.md), current queue and latest visible Core/HB + Studio handoffs. Read-only commands: `Get-Content`, `git rev-parse HEAD`, `git status --short --untracked-files=no`. No build, test, restore, runtime, WinUI or graph command was run.

## Decision alternatives

| | A · Existing v1 row for one aggregate evidence object | B · Versioned outer schema with nested children |
|---|---|---|
| Representation | One v1 G5 row names one aggregate object's `evidenceId`, digest, and one `receiptId`/`receiptDigest` | New negotiated outer version contains closure ID/digest, canonical child rows, explicit receipt/cardinality rules and custody links |
| Claims allowed | “This one aggregate byte object was identified and its single receipt was checked against v1 fields,” if actual trusted evidence is later supplied | After implementation and evidence: “Every declared required child was independently pinned, custody-resolved and covered under the selected receipt model,” within the exact scope/attempt |
| Claims refused | Verified closure of supplier package constituents, runtime/PDK, constraints, reports, signature files, child custody or child omission/mismatch | Any child closure or G5 pass before the new schema, trusted inputs, reader and original-attempt receipts are actually accepted |
| Receipt model | V1 has one receipt reference per evidence row; it does not define whether that receipt recursively covers children | Owners must choose aggregate receipt or per-child receipts plus closure receipt, then define exact cardinality and signed fields |
| Ordering/digest | No child ordering or child-set digest exists | Define canonical ordered rows, duplicate/multiplicity rules and digest over raw evidence IDs, lengths, SHA values, roles and tuple |
| Custody | V1 evidence row has no custodian/recipient/transfer chain fields | Add owner, custodian, authenticated recipient, transfer reference/time and trust source for each child and receipt |
| Backward reader | Existing v1 reader remains unchanged; only the aggregate object is visible. Any requirement for constituents must be marked unavailable/blocked | Legacy readers must refuse the unknown outer version before qualification; new readers support explicit versions and refuse missing closure fields |
| Cost/risks | Smaller compatibility surface, but weaker assurance and no constituent-closure claim | Stronger explicit closure potential, with new schema, reader work, trust inputs, limits, migration and refusal coverage required |

## Exact acceptance and refusal boundary

**Under A**, no constituent claims are allowed. A verified parent digest proves only the exact parent bytes. If policy requires child-level supplier/runtime/constraint/report verification, the result is `Incomplete` or `Blocked`; A cannot satisfy that requirement. A v1 `receiptId` must never be treated as a child set, and a package manifest cannot establish closure merely by listing paths.

**Under B**, no closure claims are allowed until the outer version is approved and implemented, and a bounded reader checks each original child length/SHA, canonical child-set digest/order, parent relation, custody/recipient references, complete tuple, signer/revocation, receipt coverage and required-role completeness. Omission, duplicate ID, changed bytes, tuple mismatch, untrusted signer or missing child receipt invalidates the closure. A new version does not supply the actual collateral or authority by itself.

For both alternatives, any missing `invocationId` or `claimId` is a same-attempt refusal, never a wildcard. Evidence cannot cross profile, scope or attempt. No alternative itself issues G5 or PQ verdict.

## Migration and owner responsibilities

Publishing + independent verifier own the A/B decision, receipt cardinality, exact signed subject, child-set encoding, refusal vocabulary and reader compatibility. Deployment supplies trusted signer/verifier roots, authenticated recipient identities, revocation and custody policy. Artifact owners (IP/Architecture, supplier/Release, EDA/Release, observer) provide raw bytes, exact owner/custody/transfer records and stage requirements. Core/Studio reader owners implement only after version/limits are approved and preserve old bytes.

If B is selected, define a new schema/version and a versioned mapping to PQ-17 evidence rows. Preserve v1 bytes and behavior; do not add fields to immutable v1 or reinterpret existing rows. Legacy readers refuse B before qualification; new readers refuse unnegotiated versions and incomplete child closure. If A is selected, document that v1 is aggregate-object-only and keep all constituent-closure requirements unavailable until a separate contract exists. Either path requires explicit versioned migration and rollback/refusal behavior.

## Evidence required before either claim

No external receipt or child artifacts are available. Required inputs include the signed owner decision; approved schema/version and limits; trusted keys and revocation source; canonical subject/policy/scope/attempt tuple; raw constituent inventory and byte pins; authenticated custody/recipient records; original-attempt independent receipt(s); and reader evidence for ordering, omission, replay, mismatch, expiry/revocation and bounds. Numeric child/package limits remain unset here and must be approved per layer.

## Blocker and next pool

Owners have not selected A or B. G5 remains `Proposed` / `Blocked`, evidence `EvidenceUnavailable`, G5 `NotRun`. Next pool: Publishing + independent verifier choose a version/cardinality direction; Deployment provides trust/custody inputs; artifact owners provide the raw child inventory. Then freeze reader requirements and refusal cases for the chosen version before writer or G5 acceptance work.

