# PQ-18 · policy/runtime gate matrix consistency review

## Record

- **ID:** `PQ18-GATE-MATRIX-REVIEW-20261227-01`
- **Owner:** Architecture/IP/EDA review. Gate owners remain those assigned in the matrix and event-decision register; this review grants no authority.
- **Status:** `Proposed` / `Blocked`; runtime `NotRun`.
- **Authority:** consistency review only. It does not edit the matrix/source contracts or select policy values.
- **Revisions checked:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio `76ffca4459ac417b072cc06288601538a0dad062`.

## Exact inputs and limits

Read [policy/runtime matrix](PQ-18-policy-runtime-gate-matrix.md), [event model](PQ-18-inflight-event-model.md), [event decisions](PQ-18-event-model-decisions.md), [event-model review](PQ-18-event-model-review.md), [D2 owner decisions](PQ-18-owner-decisions.md), [PQ-18 runbook](PQ-18-rotation-runbook.md), [PQ-09/10 G2 receipt proposal](PQ-09-10-g2-receipt-proposal.md), [PQ-09/10 receipt scenarios](PQ-09-10-receipt-scenarios.md), [PQ-09/10 ordered-envelope proposal](PQ-09-10-ordering-proposal.md), [PQ-09/10 ordering decisions](PQ-09-10-ordering-decisions.md), and current Core/HB + Studio handoff references. Core HEAD/status, HB HEAD/status, and Studio HEAD/status were checked; concurrent changes were preserved. Status cannot identify every parallel chat. WinUI and its graph were not inspected.

PQ-09/10 aggregate and split receipt options remain unapproved G2 observer proposals and do not provide PQ-18 lifecycle receipts or same-attempt evidence. No live trace, complete inventory, approved authority/revocation input, durable operation outcome or signed receipt is in scope. No numeric policy is selected.

## Consistency findings

**Dependency graph:** no inherent cycle remains if the event model's distinction is preserved: define event vocabulary and D4 state/refusal semantics before actual D2 switch; observe actual D4 transitions after switch; then close inventory/D5 and retire. The matrix must keep “D4 contract defined” separate from “D4 runtime outcome observed.” Treating the post-switch terminal observation as a prerequisite to performing that same switch would reintroduce a cycle.

**Document policy vs operational gate:** the matrix generally separates owner-authored semantics, external trust inputs and runtime proof correctly. The distinction needs to be explicit at each row: a decided schema, refusal table or completeness rule remains `Proposed` until approved, and approval alone does not demonstrate a live gate. `ReaderReady` cannot be inferred from document consistency.

| Gate | Runtime proof → same-attempt receipt/refusal mapping | Unowned or incomplete proof edge / precise owner decision |
|---|---|---|
| **Admission freeze** | Freeze transition, racing admission classification and refusal observations must bind original invocation/challenge/attempt, generation/context and causal predecessor; unresolved admission yields explicit `Unknown`/refusal in the attempt record. | Name who issues/persists the authoritative coordinated freeze event and how Host/Studio observations reconcile. Current owner is shared, but event issuer/store is unspecified. A local ACK is not the event record. |
| **Drain completeness** | One closure/inventory artifact or explicitly joined event set must bind the freeze boundary, complete operation/lease/session population, per-source health/gaps, attempt IDs, terminal states and closure boundary. Missing/gapped coverage maps to `EvidenceUnavailable`, not empty-success. | “Observer/custodian as applicable” leaves the independent coverage owner conditional. Host/Studio must name the enumeration authority and independent observer role/key owner (or state why independence is not required for this gate) before evidence collection. Decide who certifies snapshot completeness and late-event closure. |
| **Switch** | Immutable switch record binds exact old/new context bytes/digests, both reader acknowledgements, D3 status and freeze event to each relevant attempt. Mismatch or missing context is a recorded refusal. | Distinguish switch authorization/effectiveness event from reader readiness acknowledgements; name durable writer/authority event source. Decide whether an inventory snapshot is a switch prerequisite or only a retirement prerequisite. Avoid making a complete drain proof necessary for a switch strategy that intentionally allows already-admitted old work to drain. |
| **Revocation ordering** | Exact CA response/reference and checked-at/policy identity must be joined to transition and affected credential/generation/attempt. Missing, stale, misordered or unverifiable status is `EvidenceUnavailable`/`Blocked`. | CA owns source/status; Deployment owns applying it. Name authoritative response issuer, persistence/reader path, and who emits a transition-bound observation. Define which identities are checked at switch and retirement; no freshness interval can be assumed. |
| **In-flight terminal/cancel/retry** | Per original attempt, a durable receipt/result must distinguish Consume, ACK attempt/flush, receiver return, cancellation request/observation, publication/commit and terminal outcome. Unknown/post-ACK failure refuses retry and keeps retirement blocked. | Host + Studio are named, but the authoritative durable outcome store/query owner and producer of terminal receipt are not. Decide which component can report each state and how same-attempt read-only recovery verifies it after restart. |
| **Lease/session close** | Per inventoried identity, a same-attempt close/disposal observation or authenticated not-applicable record must join to the closure artifact and retirement record. Unconfirmed/mismatched close refuses retirement. | Host/Studio component owners are named; the owner/source for authenticated `not-applicable`, complete identity enumeration and final close aggregation is not. Specify issuer and reader. No empty inventory substitutes. |
| **Recovery receipt/transfer** | Exact immutable PQ-18 lifecycle receipt binds original attempt, generation and expiry context, D3, inventory, terminal and closure results; transfer reader checks signer status and full PQ-17/20 tuple. Failure is admission refusal, not inferred verdict. | Receipt writer/store, lifecycle signer owner/custody, and PQ-18-to-PQ-17/20 direct/verified join remain open. PQ-09/10 observer receipt cardinality/signature cannot be copied as this receipt contract. Name each producer and resolver; decide whether the observer receipt is a nested evidence item or separate reference. |

## Exact review edits / owner decisions needed

No source edit is proposed. For the next owner pass, the matrix or a linked decision record should:

1. Label each D4 item as **contract definition before switch** or **runtime observation after switch**; only the former gates the act of switching.
2. Separate admission-switch prerequisites from old-generation-retirement prerequisites. Require full drain/terminal/closure proof for retirement; require it at switch only if the selected owner strategy requires old-generation quiescence.
3. Name authoritative event and evidence producers/resolvers for freeze, inventory completeness, switch, terminal outcome, not-applicable/closure aggregation and recovery receipt. Explicitly assign independent observer/key custody if used.
4. Map each proof/refusal to an immutable record under the original invocation/challenge/attempt and generation/context; define how late events append or invalidate closure without mutating earlier bytes.
5. Keep PQ-09/10 observer receipt and PQ-18 lifecycle receipt distinct, with an explicit cross-reference and separate signer/role checks; no receipt cardinality or signer is inherited implicitly.

These are owner-contract gaps, not evidence that an implementation is faulty. Until owners assign the missing source and provide observable artifacts, the affected proof is unestablished and the gate remains `Blocked`.

## Commands, evidence, status and next pool

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg`; only this new review file is owned. No tests, restore, build, runtime, graph traversal or WinUI activity. `git diff --check -- docs/roadmap/QualificationTrustPlan/PQ-18-gate-matrix-review.md` is the document check.
- **Evidence:** planning docs and current handoff references only. No live same-attempt receipt/refusal, authority/revocation input, complete inventory, terminal result or closure proof was supplied.
- **Status:** matrix `Proposed`; lifecycle gates `Blocked`; runtime `NotRun`.
- **Blockers:** event/evidence issuer and durable source assignments; observer role/custody; exact switch-vs-retirement proof boundary; terminal outcome source; lifecycle receipt producer and PQ-17/20 join.
- **Next pool:** Deployment/Host + Studio assign event and durable evidence owners, with CA assigning revocation source/transition semantics. Observer/key custodian defines any independent coverage role. Then refine switch vs retirement proof requirements and receipt cross-reference; only after approved inputs, demonstrate one authorized same-attempt trace and reader refusal cases. Keep runtime `NotRun` until then.
