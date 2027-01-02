# PQ-13–16 · receipt cardinality owner decision framework

**ID:** `PQ-13-16-RECEIPT-CARDINALITY-DECISIONS-v1`. **Owners:** Publishing + independent verifier; Deployment and artifact owners supply trust/custody inputs. **Status:** `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; G5 `NotRun`. Decision framework only; no receipt form is selected or implemented.

## Revisions and exact inputs

Reviewed Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`. Core has concurrent edits, preserved. Inputs: [artifact closure proposal](PQ-13-16-artifact-closure-proposal.md), [PQ-13–16 evidence template](PQ-13-16-evidence-template.md), [verdict crosswalk](PQ-13-16-verdict-crosswalk.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [negative/refusal review](../archive/QualificationTrustPlan/PQ-17-20-negative-refusal-review.md), current queue and latest visible Core/HB + Studio handoffs. Read-only commands: `Get-Content`, `git rev-parse HEAD`, `git status --short --untracked-files=no`. No build, test, restore, runtime, WinUI or graph command was run.

## Owner decisions required

| Decision | Options / question | Accountable owner | Required record | State |
|---|---|---|---|---|
| RD-01 · cardinality | A: one aggregate G5 receipt per closure; B: one receipt per required child plus one closure receipt. Decide exactly one, including which trusted role signs each layer | Publishing + independent verifier | Versioned signed decision with scope and refusal semantics | `Pending` |
| RD-02 · child set | Define whether the set is an ordered sequence or canonical sorted set; define duplicate handling, role multiplicity, required/optional/unavailable role declarations and the exact bytes hashed | Publishing schema owner + verifier | Canonical encoding/order specification and digest test vectors supplied by owner | `Pending` |
| RD-03 · receipt subject | Define exact signed fields for parent package, each child, full subject/policy/scope/attempt tuple, limits, outcomes and G5 stage coverage | Independent verifier | Receipt schema/version and trusted signer-role policy | `Pending` |
| RD-04 · custody | Define source owner, custodian transitions, authenticated recipient, transfer identity/time and how the verifier authenticates each transition | Deployment + artifact owners + Publishing | Approved custody/recipient references and trust roots | `Pending` |
| RD-05 · replay and lifecycle | Define nonce/challenge consumption, receipt uniqueness, expiry/revocation lookup, immutable historical retention and whether replacement requires a new closure/attempt | Deployment + independent verifier | Replay/revocation lifecycle contract | `Pending` |
| RD-06 · failure behavior | Define omission, unresolved reference, byte/SHA mismatch, duplicate child, tuple mismatch, missing receipt and partial delivery outcomes | Independent verifier + Publishing | Stable reason-code table and state transitions | `Pending` |
| RD-07 · versioning/migration | Define compatibility with existing PQ-17 v1 evidence row and migration to any new receipt/envelope schema; reject implicit reinterpretation | Publishing + PQ-17 schema owner | Versioned migration/reader policy and legacy refusal behavior | `Pending` |

## Responsibilities

**Publisher** serializes the chosen version, computes the canonical child-set digest from exact raw identity tuples, assigns immutable closure references under its approved authority, and emits no partial accepted closure. It must not infer ownership, signature validity or optionality.

**Independent verifier** independently resolves every child, rechecks original raw length/SHA, verifies signer roles, custody chain, revocation and the complete tuple, then checks that the receipt covers the exact declared required set. A publisher-generated summary alone is not independent G5 evidence.

**Deployment and artifact owners** provide approved keys/roots, recipient identity, custody evidence, allowed roles, limits and lifecycle sources. Role labels do not establish trust.

## Canonical child-set decision surface

The selected contract must define a canonical row containing at least `evidenceId`, artifact kind/role, raw byte length, raw SHA-256, parent package reference (if any), owner/custodian/recipient/transfer references, and subject/policy/scope/attempt/invocation/claim/challenge tuple. It must say whether ordering is owner-declared or canonical sort by stable fields, whether repeated roles are legal, and how unavailable roles enter the digest. The digest covers the exact canonical rows, not paths or parsed/re-serialized child contents. These are decision requirements, not a frozen wire schema.

## Replay, omission and mismatch policy to decide

- **Replay:** bind receipts to closure ID, full tuple, challenge/nonce and validity interval; reject a reused receipt/nonce under the approved one-use policy. Historical artifacts remain immutable and visibly revoked/expired.
- **Omission:** if an owner-required child/role is absent from the declared set, the closure is incomplete. If the receipt's covered set omits a required declared child, refuse the receipt. Optionality must be declared in the signed requirements before evaluation; it cannot be inferred afterward.
- **Mismatch:** any changed raw length/SHA, tuple, parent-child relation, role, ordering where normative, or signer/custodian trust result invalidates the relevant receipt and closure. Preserve bytes and identify the exact row; do not repair by substituting a later attempt.
- **Partial delivery:** no partial child set or acknowledgement becomes G5 `Passed`. Keep `Incomplete` for a bounded missing requirement and `Blocked` for trust, authority, custody or identity failure, subject to owner approval of exact codes.

## What PQ-17 v1 currently supports

The current v1 verdict shape supports one evidence row with one `evidenceId`, evidence digest, kind/status, same-attempt subject/policy/scope fields, and one `receiptId` plus `receiptDigest`, `independentSource` and `limitsDigest`. Its prose requires a signed receipt to bind the evidence kind/digest and complete subject, policy, scope and pins. It does **not** specify an aggregate closure child inventory, per-child receipt cardinality, child-set canonical ordering/digest, recursive receipt/signature coverage, custody transitions or receipt replay policy for a constituent set. Therefore v1 can identify a single G5 evidence item and receipt reference, but it does not establish closure of a multi-artifact package under either proposed form. No implementation or accepted form is claimed.

## Migration/version gate

If the owners select either form, define a new versioned G5 closure/receipt contract and a versioned mapping to the existing PQ-17 evidence row. Preserve old v1 bytes and behavior; do not insert nested properties into immutable v1 or reinterpret its single `receiptId` as a child set. A reader must reject unknown/unnegotiated versions and missing closure references. Decide whether PQ-17 requires a separately versioned outer verdict schema or whether a compatible external closure artifact can be referenced by the existing evidence digest and receipt; document exactly what is signed at each layer. Reader acceptance must precede any publisher/writer activation.

## Limits, blocker and next pool

No numeric constituent artifact, package aggregate or child-set limits are approved here. Existing PQ-17 v1 limits apply to the verdict artifact and listed references only; they do not imply nested closure limits. Owners must separately define per-file, child-count, aggregate bytes, identifier and pre-allocation checks before implementation.

Missing inputs: signed owner choice for RD-01–RD-07; approved signer/verifier identities, trust roots and revocation source; canonical child-set bytes/order rules; custody/recipient records; required role set; versioned receipt/closure contract; compatible migration decision; actual same-attempt raw artifacts and independent receipts. Next pool: Publishing and independent verifier record the receipt form and version decision, Deployment provides trust/custody roots, and artifact owners supply raw child inventory; then prepare bounded reader negative/refusal review. G5 remains `Blocked` / `EvidenceUnavailable` / `NotRun`.

