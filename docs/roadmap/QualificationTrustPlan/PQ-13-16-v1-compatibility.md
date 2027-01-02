# PQ-13–16 · PQ-17 v1 compatibility and version decision

**ID:** `PQ-13-16-V1-COMPATIBILITY-v1`. **Owners:** Publishing + independent verifier; Deployment owns trust roots/identity; artifact owners supply raw inputs and custody. **Status:** `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; G5 `NotRun`. No schema policy is selected here.

## Revisions and exact inputs

Checked Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`. Core has concurrent edits, preserved. Reviewed [cardinality cross-review](../archive/QualificationTrustPlan/PQ-13-16-cardinality-cross-review.md), [owner decision framework](PQ-13-16-receipt-cardinality-decisions.md), [artifact closure proposal](PQ-13-16-artifact-closure-proposal.md), [evidence template](PQ-13-16-evidence-template.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), current queue and latest visible Core/HB + Studio handoffs. Commands were read-only `Get-Content`, `git rev-parse HEAD`, `git status --short --untracked-files=no`. No build, test, restore, runtime, WinUI or graph command was run.

## Exact v1 gaps

PQ-17 v1 defines an evidence row with one `evidenceId`, evidence `digest`, `kind`, `status`, attempt/invocation/claim and subject/policy/scope pins, one `receiptId` and one `receiptDigest`, `independentSource`, and `limitsDigest`. Receipt prose requires binding to evidence kind/digest and complete subject, policy, scope and pins. It does not define:

- a parent package identity distinct from child artifact identities, or a parent-to-child relation;
- a nested inventory of child IDs, raw byte lengths/SHA-256, roles, multiplicities or required/optional/unavailable declarations;
- whether a G5 closure uses one aggregate receipt, per-child receipts, or both, and the required cardinality for any form;
- canonical child ordering, duplicate policy, exact canonical bytes or a child-set/root digest;
- custody transitions, source owner, custodian, authenticated recipient, transfer ID/time, or their trust evidence;
- recursive receipt/signature coverage, receipt-to-child mapping, replay handling for child sets, or invalidation cascade when a child is omitted, replaced or mismatches;
- migration rules connecting an external closure envelope to one v1 row or defining a new outer verdict schema.

General v1 receipt/digest mismatch and replay refusals do not supply these missing constituent semantics. A local package digest, filename, parsed summary, or a parent receipt reference cannot stand in for child byte proof.

## Compatibility choices for owner decision

| Choice | What it can represent | What it cannot claim | Migration/refusal requirement |
|---|---|---|---|
| **A · one existing v1 G5 evidence row for an aggregate artifact** | One immutable aggregate/closure artifact is named by a single evidence ID + digest and one signed receipt reference; the receipt can bind that aggregate object's bytes and the v1 subject/policy/scope/attempt tuple | Under current v1, no reader-checkable constituent inventory, child raw byte pins, canonical child-set digest/order, custody chain, or child omission/mismatch invalidation. It cannot claim verified closure of every supplier/runtime/constraint/report/receipt component merely because a parent package or summary was hashed | Allowed only as the semantics already defined for one evidence object. Mark constituent closure `EvidenceUnavailable`/`Blocked`; refuse any policy claiming G5 child coverage without a separately approved closure contract. Do not overload the aggregate digest or `receiptId` to imply children |
| **B · versioned outer evidence/receipt schema extension** | A new negotiated version could reference a nested closure ID/digest, explicit parent/child inventory, one of the selected receipt cardinality models, custody and invalidation semantics while preserving v1 bytes | It cannot be treated as compatible with v1 readers or silently parsed as the old single evidence row. It does not itself provide trust roots, receipts, supplier collateral or proof | Publishing + verifier must version the extension and define exact signed bytes, child-set encoding, receipt coverage and v1 coexistence. Legacy readers refuse unknown version/required closure semantics before qualification; new readers refuse missing closure, untrusted signer, omitted child, tuple mismatch and digest mismatch |

These are decision alternatives, not an accepted policy. The owners may define a separately versioned external closure artifact referenced by a v1 evidence row, but they must specify how its raw bytes, receipt and every constituent child are verified; without that additional contract, it has Choice A's limitation.

## Required migration and refusal decision

Publishing and the independent verifier must decide whether to retain v1 for a single aggregate evidence object and create a separately versioned closure/receipt contract, or to define a versioned outer verdict extension. In either case, preserve immutable v1 serialization and meaning. The migration record must name supported reader versions and exact refusal behavior; no implicit upgrade, downgrade, unknown-field tolerance, or reinterpretation of one receipt reference as a set is allowed.

Before G5 can pass, the selected version must define parent/child identities, per-child raw length/SHA, canonical ordered child-set bytes and digest, custody/recipient trust, signer roles, receipt cardinality and coverage, replay/expiry/revocation, omission/mismatch invalidation, and per-file/aggregate bounds. A missing child or receipt, unavailable invocation/claim, untrusted custody, wrong tuple or changed raw bytes yields `Incomplete` or `Blocked` under the approved reason table; no partial closure may become `Passed`.

## Limits, blockers and next pool

PQ-17 v1 limits apply to the verdict artifact and listed references; they do not establish nested closure, package, report, or child-set limits. No numeric extension limits are selected. Owners must set per-file, child-count, aggregate bytes, identifier and pre-allocation checks for any new contract.

Missing inputs: signed owner choice between compatibility paths; versioned schema and migration policy; trusted signer/verifier identities and revocation source; canonical child inventory/order/digest; custody/recipient records; actual immutable child bytes and signatures/receipts. Status remains `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; G5 `NotRun`. Next pool: Publishing + independent verifier record the version/cardinality decision, Deployment provides trust/custody inputs, then reviewers can prepare version-specific reader refusal coverage. No schema edit, receipt or evidence was created.

