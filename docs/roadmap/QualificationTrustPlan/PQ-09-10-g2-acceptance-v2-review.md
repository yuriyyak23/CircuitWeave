# PQ-09/10 · adversarial review of corrected G2 acceptance contract

**ID:** `PQ-09-10-G2-ACCEPTANCE-V2-REVIEW-v1`  
**Owner:** Core owns reader refusal review; HB governance + independent observer own coverage/receipt; Deployment/Host own G1 and process closure; key custodian owns observer signer trust; Independent Verifier + schema owner own verdict admission.  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. Document-only adversarial review; no schema or live execution.

## Revision basis and exact inputs

Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c` with unrelated local source change preserved; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` per handoff. Concurrent Core documents and HB source change are preserved.

Inputs: amended [G2 reader acceptance checklist](PQ-09-10-g2-reader-acceptance.md), prior [false-pass review](PQ-09-10-false-pass-review.md), [typed field proposal](PQ-09-10-g2-receipt-field-proposal.md), [receipt scenarios](PQ-09-10-receipt-scenarios.md), [PQ-10 observer contract](PQ-10-observer-contract.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md), [Studio](../RepairPlan/handoff-studio.md), [Studio roadmap](../handoff-studio.md) handoffs. These are design references, not trust evidence.

## Re-run of false-pass cases

| Attack | Corrected rule that must catch it | Result if check is enforced | Remaining path/gap |
|---|---|---|---|
| Self-declared profile authority | Resolve profile through independently trusted issuer; validate issuer, version/digest, scope and G1 binding before using class list, exclusions or limits. | Missing authority → `Blocked`/`EvidenceUnavailable`; unauthorized reference → `Refused`. | Still open: who anchors the authority registry/trust root, how rotation/revocation/rollback is handled, and whether the profile digest covers exact canonical profile bytes. V1 contains no such registry or profile fields. |
| Fabricated closure summary | Derive interval/process/source closure, class inventory, order/count and loss from exact signed event bytes plus authorized profile and external identity evidence; booleans alone cannot pass. | Unavailable derivation → G2 `EvidenceUnavailable`, verdict `Incomplete`/`Blocked`; contradictory signed bytes → `Refused` or authenticated `Rejected` only for a verified failed requirement. | Still open: which independently sourced evidence proves source/process inventory exhaustiveness, and whether reader can resolve every underlying event/registry object. A signed summary remains insufficient. |
| Missing child events | Check complete process discovery, parent/containment, starts/exits and observer health; prove loss could not hide a descendant. | Missing/unprovable child closure → `EvidenceUnavailable`; forged identity relation → `Refused`. | Still open: OS/Host authority for process enumeration, races around process start/observer registration, PID namespace and containment proof. PQ-09/10 document fields alone cannot prove unseen child absence. |
| Reordered events | Recompute global ordering and ordered digest from exact bytes under approved merge/source/ordinal rules; timestamps cannot repair order. | Gap/order unavailable → `EvidenceUnavailable`; tampered/noncanonical signed bytes → `Refused`. | Still open: owner-approved merge point, source registration, tie/reset/restart semantics, digest domain/recurrence and independent vectors. No implemented reader or adapter evidence exists. |
| Replayed ordinal | Enforce unique contiguous global ordinal plus per-source sequence/epoch and attempt binding; reject replay without deduplication. | Replay or duplicate → `EvidenceUnavailable`/refusal; cross-attempt identity contradiction → `Refused`. | Still open: ordinal/source namespace, restart epoch, replay retention/window and exact byte fixtures. A locally unique ordinal list does not prove a record was not replayed from another signed stream. |
| Partial receipt | Enforce exact model cardinality derived from approved profile; require all immutable parts and final closure; no subset acceptance. | Missing part/bytes → `EvidenceUnavailable`, verdict `Incomplete`/`Blocked`; malformed/duplicate/reused part → `Refused`. | Still open: aggregate vs split selection, receipt count/IDs, object resolver completion and no-extra/no-reuse rule. V1 lets row evidence IDs remain opaque. |
| Stale/revoked key | Verify observer signer authorization, current revocation evidence/freshness, trusted-time source, anti-rollback and deployment binding independently of signature validity. | Missing status input → `Blocked`/`EvidenceUnavailable`; revoked/unauthorized/invalid signer → `Refused`. | Still open: revocation authority, freshness window, trusted clock, cache/rollback policy and key rotation. V1 top-level signer is not observer signer. |
| Valid signature over incomplete bytes | After signature validation, compare resolved exact bytes to authoritative coverage profile and independently derive all required classes, interval/tree closure, counters and digests. | Missing required data → `EvidenceUnavailable`; authenticated verified failed requirement → `Rejected`; no positive G2. | Still open: exhaustive coverage oracle/manifest and how producer-independent observation is established. Signature only authenticates what was signed, not omitted events. |
| Cross-attempt receipt join | Match each part and final receipt to the exact G1 tuple, independent pins, invocation, challenge, attempt, input, subject, policy and scope; reject replay. | Missing authority/pins → `Blocked`; mismatch/replay → `Refused`; another attempt cannot repair. | Still open: external ExpectedContext/pin issuer and evidence that each nested receipt is bound, not only the outer verdict evidence ref. V1 generic joins do not validate nested joins. |

## Residual apparent-Passed path

Under the **proposed acceptance rules**, none of the nine attacks may produce positive G2 if every authority, exact-byte resolution and derivation check is implemented and independently reviewed. There is still an apparent-Passed path in the current v1 shape: an issuer can place opaque evidence with `status=Passed` and a `receiptDigest` in `rows[G2].evidenceIds`, while the schema has no typed G2 profile, cardinality, observer signature, event bytes, process-tree or loss proof to validate. A naïve reader that treats those producer/verdict fields as sufficient could display Passed. The current schema text requires signed receipts and same-attempt joins, but those generic requirements do not close this G2-specific semantic gap.

Therefore this review cannot claim the route is technically blocked by an implemented reader. Safe status is acceptance `Blocked`, G2 `NotRun`, verdict issuance `Blocked`/`EvidenceUnavailable` until a versioned external G2 contract or schema revision supplies typed fields and a reader enforces them. Any UI/verifier must not project a positive status from the opaque v1 row before that gate.

## Owner decisions still open

- Trusted profile issuer/root, exact profile bytes/digest, scope, validity, revocation and rollback rules.
- Aggregate vs split cardinality, stable class/interval IDs, exact receipt counts, object resolution and anti-reuse/replay policy.
- Independently verifiable process/source inventory completeness and interval boundary proof.
- Global merge/ordinal/source reset and digest recurrence with independent vectors.
- Observer signer role, custody, revocation freshness and trusted time.
- External G1 tuple/ExpectedContext and independently sourced pin join for every nested receipt.
- Bounded v1 external-contract binding or schema evolution, plus positive and adversarial reader fixtures.

## Limits, commands, evidence and next pool

PQ-10 limits remain `Proposed`; no fixture, trace, signature or verdict was created. Read-only commands/outcome: `git rev-parse HEAD`, scoped `git status --short`, and `Get-Content` of exact inputs above. Only this new review file is owned. No tests, restore, build, runtime, WinUI or graph operation. Evidence links above are design references only.

**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. **Blockers:** profile trust root/issuer, exact G2 contract and cardinality, complete independent process/coverage proof, merge/digest contract, observer key/revocation inputs, G1 tuple/pins, immutable resolver and independent fixtures. **Next pool:** schema/Independent Verifier and deployment/security/observer owners resolve trust roots and nested receipt semantics; Core then reviews bounded reader behavior against independent adversarial fixtures before live capture.
