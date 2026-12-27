# PQ-09/10 · G2 receipt cardinality proposal

**ID:** `PQ-09-10-G2-RECEIPT-PROPOSAL-v1`  
**Owner:** HB governance + named independent observer define G2 coverage and receipt issuance; Core owns the reader; Deployment/controller owns G1 tuple and expected pins; Host/Deployment owns process containment; Independent Verifier owns verdict admission; observer key custodian owns custody/revocation.  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. This compares shapes for owner decision. No schema edit, trace, signature or G2 claim.

## Revision basis and exact inputs

Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c` with unrelated local source change preserved; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` per handoff. Core concurrent local docs are preserved.

Inputs: [closure map](PQ-09-10-verdict-closure-map.md), [ordering decisions](PQ-09-10-ordering-decisions.md), [PQ-10 contract](PQ-10-observer-contract.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [phase 06](06-verdict.md), [PQ-09 checklist](PQ-09-capture-checklist.md), [phase 03](03-deployment-capture.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md), [Studio](../RepairPlan/handoff-studio.md), and [Studio roadmap](../handoff-studio.md) handoffs. These are design references, not trust evidence.

## Common proposed bindings

Any selected receipt shape must bind exact canonical receipt bytes and observer signature to: (1) approved G1 tuple/profile, invocation, challenge, original attempt, compiler input, subject/policy/scope and independent pins; (2) observer deployment/adapter identity/version and a continuous interval starting before evaluator/Csc and ending after all descendants exit, with clock source/epoch, lease state and no post-close event; (3) coverage profile, required classes/exclusions, source/control identities, counts, first/last global ordinal and source checkpoints; (4) process-key registry, PID namespace/creation identity, parent/containment, starts/exits and collection health, including why loss could not hide a child; (5) per-source loss/gap/backpressure counters and explicit unavailable classes/reasons/ranges; (6) raw trace length/SHA, ordered digest/domain, event count/range and process inventory digest, agreeing with immutable resolved bytes; and (7) observer key ID/algorithm, custody reference and current revocation evidence/freshness. Observer signing identity is distinct from the top-level Independent Verifier verdict signer.

Exact field names, encoding and bounds are not selected here. The approved profile/limits digest must be bound to the G1 tuple and attempt; a digest alone does not approve bounds. Required unavailable events, missing counters, nonzero loss or unexplained gaps are terminal for this attempt.

## Cardinality alternatives

| Shape | Proposed cardinality and binding | Advantages | Risks and required reader checks | Current v1 gap |
|---|---|---|---|---|
| **A. Aggregate signed closure receipt** | Exactly one observer-signed closure receipt per G2 evidence item, for one original attempt and one continuous interval. It binds the entire stream and process registry, or immutable digests plus resolvable bytes, all coverage outcomes, counters, raw and ordered digests, boundaries and observer key status. | Simple G2-to-receipt join; one signature covers one final closure statement. | Potentially large. If manifests/trace are external, verify their immutable resolution, exact digest and completeness. One aggregate receipt still cannot claim completeness if observation was lost. | V1 permits generic receipt ID/digest, but specifies neither exactly-one G2 cardinality nor typed interval/order/tree/loss fields. |
| **B. Per-class/per-interval receipts plus final closure receipt** | A versioned profile fixes required class and interval IDs before capture. Each required class × interval has the exact approved number of signed evidence receipts, plus exactly one final observer-signed closure receipt listing every part in deterministic order and binding their IDs/digests, counts/ranges, no-hole/no-overlap result, process closure, loss state and final digest. | Smaller parts and localized class/unavailable reasons; streaming resolution is possible. | More joins and omission/duplication risk. Final receipt must prove exhaustive cardinality and bind every part. Multiple intervals cannot stitch attempts or repair a missing interval in one attempt. | V1 allows up to 256 refs and `rows[G2].evidenceIds`, but does not define subrequirement/class/interval IDs, exact counts, order, reuse prohibition or final-to-part binding. |

These are alternatives, not selected policy. A hybrid is possible only with a versioned exact cardinality and binding rule; do not combine shapes implicitly.

## Proposed refusal and verdict mapping

After owners approve a shape, require exactly its versioned cardinality. Unknown, extra or duplicate refs refuse; missing required refs remain `EvidenceUnavailable`/`Blocked`. Every receipt, manifest and trace resolves by exact digest to immutable bytes and binds the same G1 tuple, profile, original attempt, compiler input, subject, policy and scope. For split receipts, the final closure lists each required class/interval exactly once without holes or overlaps and binds each digest and the final global ordinal/count/digest. Part receipts alone do not close G2.

Late start, live/unaccounted child, missing exit, loss that could hide a child, required unavailable class, missing/nonzero loss counter, unexplained gap, post-close event, digest/count/length mismatch, invalid/stale/revoked observer key or invalid signature prevents positive G2. Missing evidence is not a verified failure: keep G2 `Blocked` or `EvidenceUnavailable`, and verdict `Incomplete`/`Blocked`. `Rejected` requires an authenticated, verified failed check; `Refused` describes invalid/unauthorized input. Preserve the distinctions.

## Current v1 gaps and owner decision

PQ-17/20 v1 can reference evidence/receipt IDs and digests, bind generic attempt/subject/policy/scope/pins, set G2 status and list evidence IDs, and apply a top-level verifier signature. It cannot encode or determine:

- Exactly one aggregate receipt versus per-class/per-interval receipts plus exactly one closure receipt.
- Required class/interval IDs, exact receipt cardinality, duplicate/reuse rules, deterministic part order, or mapping from each closure requirement to evidence IDs.
- Typed raw length/SHA, ordered digest/domain, ordinal range/count, source loss counters, process registry/tree digest, interval boundaries, observer health, unavailable/gap records and closure proof.
- Observer signer/key/custody/revocation fields separately from the Independent Verifier verdict signer.
- Versioned coverage/limits profile binding to G1 and the original attempt.

**Owner decision required:** Independent Verifier + schema owner select and version a typed G2 receipt/cardinality and requirement mapping. HB governance/observer define content and issuance; Deployment/Host define attempt and process-closure joins; key custodian defines observer key validation; Core reviews bounded parsing; Publishing defines immutable resolution. This proposal does not add fields to v1 or decide between A and B.

## Limits, commands, evidence and next pool

PQ-10 event, byte, process, record and receipt caps remain `Proposed`; no numeric bounds are selected or shown enforced. Reader review needs owner-provided independent fixtures for the selected cardinality and refusal cases. Live evidence further requires approved G1 tuple/pins, named source-pinned adapter/deployment, custody/revocation evidence and one original-attempt signed closure receipt.

Read-only commands/outcome: `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of the inputs above. Only this new file is owned. No build, tests, restore, runtime, WinUI or graph operation; no trace, signature, fixture, approval, pin or verdict was created. Evidence links above are design references only.

**Status:** proposal `Proposed`; receipt acceptance `Blocked`/`EvidenceUnavailable`; G1/G2 `NotRun`. **Blockers:** owner choice of A/B/hybrid; versioned exact cardinality and typed coverage mapping; approved bounds/profile; G1 tuple and independent pins; observer adapter/deployment; observer key custody/revocation; independent reader fixtures; eventual same-attempt signed receipt. **Next pool:** schema/Independent Verifier owners version receipt cardinality and requirement-to-evidence mapping; observer and Deployment owners provide field contracts; Core reviews a bounded reader against independent fixtures before capture.
