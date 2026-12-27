# PQ-18 · status-resolver contract review

## Record

- **ID:** `PQ18-STATUS-RESOLVER-CONTRACT-REVIEW-20261227-01`
- **Owner:** Governance + Host admission reader; independent resolver owner and approver remain unassigned. Architecture/IP/EDA performs this document review.
- **Status:** contract `Proposed` / `Blocked`; lifecycle input `EvidenceUnavailable`; runtime `NotRun`.
- **Authority:** independent static review only. No mechanism, authority, assignment, approval, status response, receipt or operational evidence is selected or created.
- **Revisions:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`.

## Exact inputs and limits

Read [status-resolver input contract](PQ-18-status-resolver-input-contract.md), [admission sequence review](PQ-18-admission-control-sequence-review.md), [admission race decision template](PQ-18-admission-race-owner-decision-template.md), [governance packet](PQ-18-governance-decision-packet.md), [PQ-18 authority phase](02-authority.md#pq-18-ротация-и-отзыв), [current queue](README.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff references. Core scoped status includes existing concurrent modifications; HB has a local modified source file; Studio scoped tree was clean at observation. Changes were preserved. Status cannot establish all parallel-chat work. WinUI and its graph were not inspected.

No approved governance trust source, assignment bytes, resolver response, lifecycle/revocation status, admission receipt or live trace was supplied. No freshness interval, epoch encoding, mechanism, retry count or authority was selected.

## Invariant-by-invariant review

| Area | Finding | Owner decision still required | Fail-closed consequence |
|---|---|---|---|
| **Exact bytes and scope binding** | Contract requires immutable assignment bytes, signature against governance authority, full role/resource scope and receipt linkage to artifact/status. Race template also calls for artifact digest/scope and exact assignment reference. This is directionally consistent. | Define whether the signature covers a canonical record containing all scope fields or an explicitly defined signed scope projection; specify canonical byte grammar, signature envelope, how resolver reference resolves to exactly those bytes, and whether artifact identity includes original invocation/challenge/attempt/generation/context. Bind recusal/substitution and quorum/delegation proof inside those signed bytes or a separately authenticated join. | Unresolvable or noncanonical bytes, signature not covering complete scope, missing artifact binding or ambiguous join => refuse. A digest alone is not authority. |
| **Version/epoch monotonicity** | Contract requires the reader to detect stale, replayed, rollback and conflicting observations and bind status epoch/version to the receipt. It correctly avoids wall-clock-only “latest” inference. | Define who issues the epoch/version, its namespace and scope, initial state, monotonic transition relation, supersession/reinstatement, resolver replica consistency, replay handling, and behavior across recovery/backup restore. State whether version is per assignment, role, governance authority or another scope. | Missing, rolled-back, incomparable or conflicting version => `EvidenceUnavailable`/`Blocked`; do not infer current status. |
| **Freshness** | Contract says status must be evaluated under an approved freshness policy, with trusted time and cache/replica rules, but supplies no values. | Define trusted clock/source and timestamp semantics, status observation time/preimage, any stale boundary, cache and replica rules, clock uncertainty, and checks at admission vs later transfer. No value is selected by this review. | Missing policy, stale/uncertain timestamp or unavailable current status => refuse; last-known-good is not current by default. |
| **Atomic snapshot / recheck** | Three candidates are listed, and the contract correctly notes that two reads alone do not close the gap unless the commit boundary is provable. The exact race remains open. | Choose one mechanism or fully specify a hybrid; identify the linearization point and authority that serializes status transition with admission. For leases, specify their status/revocation check and binding. For recheck, define version equality through commit and how an intervening revocation is detected. | If assignment can change after the accepted read without detection or immutable binding, refuse admission. |
| **Revocation precedence** | A currently authoritative suspended/compromised/revoked state must override older active state; conflicting sources fail closed. This is a safe proposed invariant but not a complete precedence model. | Name authoritative source for assignment revocation separately from PQ-18 CA credential revocation; define ordering between assignment status, signer/CA revocation, supersession and reissue; decide effect on pending, admitted-but-untransferred and historical receipts. Specify whether a newly active revision can supersede a prior revocation only through a separately verifiable event. | Any applicable revocation or unresolved authority/order conflict blocks new admission. Historical artifact treatment remains unresolved; never silently rebind or erase history. |
| **Retry and refusal** | Contract distinguishes invalid/unauthorized input from missing/stale status and disallows operational side-effect retry. It proposes same-request idempotence only for identical binding. | Define request/admission idempotency key and durable outcome source; distinguish retrying a status read from retrying admission after ambiguous commit; specify what happens if assignment is revoked between initial request and response, and if a valid receipt is replayed after revocation. Keep original request/attempt identity. | Ambiguous admission result remains unknown; resolve only the same request if approved, otherwise refuse. No new attempt or side effect may repair it. |

## Sequence check

The proposed order is coherent as a fail-closed reader outline:

1. Resolve exact signed assignment bytes and independent governance trust.
2. Verify authority, quorum/delegation and full signed scope.
3. Resolve explicit recusal/substitution under the same signed/joined decision.
4. Check current status/revocation for the exact assignment version and scope.
5. Bind status result and exact requested artifact at the chosen atomic/recheck boundary.
6. Return an immutable admission receipt or refuse; re-evaluate at later transfer if the approved contract requires it.

The sequence is not yet a complete implementable contract because step 4 lacks authoritative epoch/freshness semantics and step 5 lacks a selected or fully specified race boundary. Also keep governance evidence admission separate from PQ-18 operational admission: success of these checks only permits evaluation of the bound artifact under a governance role; it does not prove a generation switch, complete inventory, terminal state or lease/session closure.

## Outstanding owner decisions

1. Governance trust root, approver/quorum source, canonical signed bytes and scope coverage.
2. Assignment status source, epoch/version scope, monotonicity and resolver consistency/recovery rules.
3. Trusted freshness semantics and any owner-selected bound; no numeric value here.
4. Atomic snapshot, lease-backed authority, version recheck or specified hybrid, with commit linearization and revocation race proof.
5. Precedence among governance assignment revocation, CA credential revocation, supersession and reissue; historical/pending receipt impact.
6. Idempotency and retry behavior for read, ambiguous admission commit and post-admission revocation, tied to the same original artifact/request.
7. Receipt writer/store, exact assignment/status/artifact bindings, signature trust, independent resolver and transfer-time recheck.

## Commands, evidence, status and next pool

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg`; only this new review file is owned. `git diff --check -- docs/roadmap/QualificationTrustPlan/PQ-18-status-resolver-contract-review.md` is the document check. No tests, build, restore or runtime.
- **Evidence links:** queue, PQ-18 phase, handoffs and the three reviewed input documents above. Planning references only; no signed assignment, authoritative status response, revocation artifact or admission receipt exists here.
- **Limits:** no authority, identities, mechanism, interval, credentials, pins, provenance, approvals, receipt or verdict was fabricated. Operational gates remain separate; runtime `NotRun`.
- **Status:** contract `Proposed`; resolver/admission `Blocked`; lifecycle inputs `EvidenceUnavailable`; runtime `NotRun`.
- **Blockers:** status authority/version semantics, freshness, check-to-commit boundary, revocation precedence and retry/idempotency are unresolved; governance owners/resolver are unassigned.
- **Next pool:** Governance + Host admission reader decide these fields in a versioned owner response, retaining blank/Blocked state until authority is independently verifiable. Core/independent reader owners then map the response and receipt to refusal semantics. Any operational same-attempt proof remains a separate later gate.
