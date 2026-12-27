# PQ-10 · owner decision packet v4 review

**ID:** `PQ-10-OWNER-DECISIONS-V4-REVIEW-v1`  
**Owner:** HB governance + independent observer; Core reader cross-check. Deployment/controller owns G1 inputs; security/key custodian owns signer trust.  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. Document-only review; no owner values or evidence supplied.

## Revision basis and exact inputs

Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c` with unrelated local source change preserved; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` per handoff. Core concurrent documents preserved.

Inputs: [queue](README.md), [phase 03](03-deployment-capture.md), [updated owner decision packet](PQ-10-reader-contract-owner-decisions.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs. These are design references, not trust evidence.

## Review

| Check | Current packet | Remaining issue and fail-closed effect |
|---|---|---|
| Response completeness | One envelope per decision; exact bytes/length/digest, scope, authority, version-pinned dependencies and resolvable evidence required; partial answers cannot be combined. | Required field sets, canonical encoding, duplicate/unknown-field policy and parser bounds remain owner decisions. Until versioned and authenticated, completeness cannot be mechanically asserted: `Blocked`. |
| Duplicate/conflict | Distinct conflicting responses block; resolution references all relevant digests; no last-writer-wins. | Exact replay of identical bytes/ID remains explicitly undecided. The authorized conflict resolver and its independence are unspecified. Do not select either candidate or infer approval; `Blocked`. |
| Supersession | New complete authorized response names prior ID/version/digest and preserves history. | Authority to supersede, effective-time overlap, revocation lookup and whether prior evidence must be repeated remain undefined. An unresolved chain cannot authorize a dependent decision. |
| Dependency invalidation | Superseded, revoked, expired or unresolvable upstream input blocks dependent decisions pending explicit revalidation. | Versioned edge enumeration and transitive traversal/revalidation evidence are not specified. A change must block every affected descendant until the exact new dependency set is checked; unrelated decisions should not be assumed invalid without a mapped edge. |
| G1 prerequisite | Explicit external gate requires approved deployment/controller tuple, scope and independent expected pins before accepting profile-to-G1 or attempt-scoped binding. | Exact issuer, tuple fields, pin provenance, freshness and trusted status remain external. Establishing issuer trust does not establish G1; absence keeps the binding `Blocked`, G1/G2 `NotRun` until separately evaluated. |
| OD-04a / OD-04b | OD-04a defines immutable byte-set IDs/grammar; OD-04b references approved OD-04a version/digest and cannot redefine bytes. | Signature coverage, signer authority and receipt-kind cardinality remain blank. Any changed byte set returns to OD-04a and blocks downstream responses pending revalidation. |
| Exact signed bytes and scope | Envelope includes raw bytes reference, length/digest, authority, scope, dependencies and signatureRef; partial data cannot promote. | It does not yet normatively say the signature covers the same exact canonical envelope bytes containing `decisionId`, version, scope, authority, dependencies and evidence refs, or specify an unsigned/signature boundary without circularity. Owner must define that boundary and verify equality between signed scope and applied scope; reference presence or a valid signature over other bytes is insufficient. |

The ordered graph remains conceptually acyclic: G1/profile authority prerequisite → OD-04a grammar → OD-02 cardinality → OD-04b signing/key trust → OD-03 precedence → OD-05 process proof → reader review. Profile issuer trust and profile byte interpretation must be staged so profile authority does not depend on an as-yet-untrusted grammar chosen by that same profile.

## Fail-closed gate

Missing or partial responses, unverified authority, unavailable exact bytes, unresolved duplicate/conflict/supersession or invalidated dependencies leave the decision and its dependent gates `Blocked`. Invalid supplied bytes, digest/signature mismatch, unauthorized identity/scope or contradictory signed dependencies result in reader `Refused` when the owner-approved validation contract exists. Missing required evidence for a concrete attempt remains G2 `EvidenceUnavailable` and verdict diagnostic `Incomplete`/`Blocked`; only the independent verifier can issue a verdict. Neither an owner packet nor this review establishes G1/G2.

## Limits, commands, evidence and blockers

No owner values, identities, authority, pins, receipts, fixtures or numeric bounds were created. Read-only commands/outcome: `git rev-parse HEAD`, scoped `git status --short`, and `Get-Content` of queue, phase, packet and handoffs. Only this review is owned; packet was not modified. Tests, build, restore and runtime `NotRun`; WinUI and graph excluded. Evidence links above are design references only.

**Blockers:** authorized G1 tuple/pins and profile trust root; canonical envelope grammar and exact signed-scope boundary; duplicate/replay and conflict authority; transitive invalidation/revalidation contract; signed owner responses and independent fixtures. **Next pool:** owners define the signed-envelope scope boundary and deterministic response lifecycle, then issue versioned decisions; Core reviews bindings and dependency propagation before capture.
