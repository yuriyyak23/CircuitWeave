# PQ-09/10 · ordered-envelope edge-case review

**ID:** `PQ-09-10-ORDER-EDGE-REVIEW-v1`  
**Owner:** HB governance + independent observer (capture/wire); Core verifier (reader); Deployment/controller (G1 scope).  
**Status:** `Proposed`; live capture `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`.

## Revision basis and exact inputs

Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` from fresh handoff. Core has local changes and concurrent QualificationTrustPlan docs; HB has a local `SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs` change. Preserve all. Inputs: [ordered-envelope proposal](PQ-09-10-ordering-proposal.md), [PQ-09 checklist](PQ-09-capture-checklist.md), [PQ-10 contract](PQ-10-observer-contract.md), [coverage crosswalk](PQ-09-10-capture-crosswalk.md), [queue](README.md), phase [03 deployment/capture](03-deployment-capture.md), and fresh Core/HB + Studio handoffs. No live evidence was inspected or created.

## Edge-case reader refusal review

| Case | Reader refusal | State that must remain |
|---|---|---|
| Duplicate or replayed global ordinal | Reject duplicate ordinal, replay across attempt, second source claiming same ordinal, or ordinal reused after restart. Never deduplicate and continue. | `EvidenceUnavailable` for original attempt; no G2 pass. |
| Concurrent source streams | Require owner-defined merge point, registered source identity, per-source sequence and tie rule. If two records race with no authoritative order, reject; timestamp sorting cannot settle it. | `EvidenceUnavailable` where ordering cannot be reconstructed. |
| Clock reset or non-monotonic timestamps | Do not use wall-clock order as global order. Refuse when a timestamp moves outside process/observer interval or makes required lifetime relation ambiguous. Preserve collector sequence if valid, but do not infer missing sequence from time. | `EvidenceUnavailable` for ambiguous chronology; monotonic clock source/epoch remains an owner decision. |
| Missing control event | Missing start, stop, health, backpressure, loss, unavailable or closure record refuses when required by approved profile. Unknown control source or unresolved null/process reference also refuses. | `EvidenceUnavailable`; no synthetic control event. |
| Late observer start | If start is not proven before evaluator and Csc creation, refuse even when later inventories look complete. | `EvidenceUnavailable`; another attempt cannot repair it. |
| Partial child shutdown | Closure waits for evaluator, compiler and all registered descendants to exit. If a child remains live, exit is absent, or collection loss might hide a child, closure is unconfirmed and receipt must not pass. | `EvidenceUnavailable`; signed receipt cannot replace missing process observation. |
| Digest/closure disagreement | Refuse count/first-last ordinal mismatch, raw length/SHA mismatch, ordered digest mismatch, missing source counters, nonzero loss/gap, event after close, stale/revoked/invalid signer or attempt/G1 binding mismatch. | `EvidenceUnavailable`; retain exact reason and original bytes. |

## Required unresolved decisions

Owners must still define the exact byte framing and canonicalization, ordinal assignment point/type, merge and tie order, process/control identity representation, clock source/epoch semantics, digest inputs/recurrence, per-source loss accounting, closure authority and signature profile. No numeric bounds or digest recurrence are chosen here. No fixture, trace, signature or G1 input is created.

## Evidence and outcomes

Existing Core per-process witness digest/end marker cannot establish global order, complete process collection or receipt closure. This review is design-only. Commands/outcomes: read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of named docs/handoffs; no build, tests, restore, runtime, WinUI or graph operations. Evidence links above are design references only.

Blockers: owner-approved global ordering/framing/identity/clock/closure semantics, G1 tuple and independent pins, observer adapter/deployment/key custody/revocation, and one original-attempt signed closure receipt. Next pool: owners settle the wire decisions and provide independent reader fixtures; Core reviews the reader before any live capture. G1/G2 remain `NotRun`.
