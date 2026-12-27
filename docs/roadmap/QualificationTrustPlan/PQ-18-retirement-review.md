# PQ-18 · independent D2 cutover/retirement review

## Record

- **ID:** `PQ18-RETIREMENT-REVIEW-20261227-01`
- **Owner:** Architecture/IP/EDA review; D2 remains owned by Deployment/Host + Studio with CA credential/revocation input.
- **Status:** `Proposed` / `Blocked`; runtime `NotRun`.
- **Authority:** independent document review of the proposed D2 ordering only. No policy value, approval, credential, pin, provenance, receipt or verdict is created.
- **Revisions checked:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio `76ffca4459ac417b072cc06288601538a0dad062`.

## Inputs and limits

Read [updated PQ-18 owner decisions](PQ-18-owner-decisions.md), [dependency review](PQ-18-decision-dependency-review.md), [lifecycle join review](PQ-18-lifecycle-join-review.md), [rotation runbook](PQ-18-rotation-runbook.md), [PQ-07/08 reader contract](PQ-07-08-reader-contract.md), [PQ-07/08 context crosswalk](PQ-07-08-context-crosswalk.md), [PQ-17/20 verdict review](PQ-17-20-verdict-review.md), current [queue](README.md), and current Core/HB and Studio handoff references. Core HEAD/status, HB HEAD/status, and Studio HEAD/status were checked. Existing changes from other work were preserved; status does not enumerate every parallel chat. WinUI and its graph were not inspected.

This review is static. The available documents do not provide approved generation/pin/revocation packages, live same-attempt contexts, reader acknowledgements, active lease/session inventory, authoritative terminal outcomes, or signed receipts. Local contract bounds are not generation validity, revocation freshness, drain or shutdown policy. No unapproved value is selected.

## D2 review

**Assessment:** splitting cutover from retirement is directionally sound and removes the earlier D1-only retirement prerequisite. The proposed row keeps exact generation/audience/scope/validity context at reader acknowledgement, requires D3 and D4 for retirement, and requires D5 closure where an affected lease/session remains. It also correctly refuses to treat ACK, timeout or cancellation as closure. The row remains incomplete as an acceptance gate until the observable evidence set and race boundary below are named.

| Check | Finding | Required owner clarification / refusal |
|---|---|---|
| **Cutover vs retirement** | The register says cutover requires D1 + D3 + D4, while retirement also requires D5 when a lease/session remains. This can be acyclic if D4 defines behavior for the proposed cutover event before cutover is executed. As written, D4 handles operations “during cutover/revocation” and depends on D1–D3, while the prerequisite prose makes D2 cutover depend on D4. That is a vocabulary/order cycle unless the event model is explicitly predeclared. | Deployment/Host + Studio should first define a proposed cutover event and state vocabulary as document policy; then D4 binds operation states to that event; only after D1/D3 and reader acknowledgements can the event be exercised. Keep switch blocked if this predeclared transition contract is missing. This does not select an execution policy. |
| **D3 freshness at the transition** | “Current D3 revocation evidence” does not say which exact generation/credential(s) are checked or how the observation is ordered with writer switch. A status can become stale between check and switch; a fresh status for new generation does not prove old generation retirement is safe. | CA + Deployment must bind response bytes, source/key, credential and generation IDs, checked-at and policy digest to the transition, and define an owner-approved freshness/race rule. If status cannot be established at the required transition point, block protected switch/retirement. No threshold is chosen here. |
| **D4 completeness of in-flight state** | “Resolved D4 in-flight/terminal state” lacks a discoverable completeness proof. A list of known operations cannot prove there is no unreported lease/session or operation still consuming the old generation. ACK and local receiver return do not establish durable terminal outcome. | Host + Studio must name the authoritative enumeration/snapshot boundary and bind every included operation to original invocation/challenge/attempt/claim, generation and context. If inventory is unavailable, incomplete, racing or has `Unknown` outcomes, retirement remains blocked. Never infer no work from absent receipt or ACK. |
| **D5 applicability and closure** | “Where an affected lease/session remains” needs a stable inventory and a rule for sessions already closed, expired, revoked or not yet issued. A closure result for a different session/attempt cannot discharge this gate. D5 itself depends on D4 state definitions, so it is not circular if D4 state vocabulary is fixed first. | Host owns lease mapping/close observation; Studio owns session lifetime/disposal; CA owns revocation-event identity. Bind each closure or explicit not-applicable result to exact generation, session/lease and original attempt. Unknown mapping or unconfirmed close blocks retirement. Cancellation requested is not closure. |
| **Generation and expiry continuity** | The new D2 row requires reader acknowledgements to bind exact generation, audience, scope and validity/expiry context, and D6 keeps original generation/expiry in recovery receipt. PQ-07/08 crosswalk says generation/`expiresAt` are not explicit G3 wire fields; placement in `ExpectedContext`, certificate/session state or another versioned input remains unresolved. | CA + Deployment/Host + Studio must name one authenticated carrier and exact comparison rule used at both readers, operation record and recovery receipt. An ACK or receipt from changed generation/scope/expiry is stale and cannot be reused. Missing or mismatched carrier blocks cutover and recovery. |
| **Receipt and PQ-17/20 admission** | D2 mentions recovery receipt retention, but the reviewed contracts still leave the PQ-18 canonical byte contract and direct-vs-verifiable-join mapping to PQ-17/20 unresolved. A D2 acknowledgement is not itself a lifecycle receipt or verdict evidence. | Host/Studio identify durable receipt writer/source and immutable bytes; CA establishes signer trust/revocation; Core + Independent verifier/Publishing confirm complete attempt/claim/subject/policy/scope join and transfer-time rechecks. Missing fields, signer status or exact bytes refuse transfer; no verdict is inferred. |

## Minimum observable D2 evidence shape

This is a completeness checklist, not a new schema. A future D2 handoff needs to identify:

1. Exact approved context bytes or immutable references with length/SHA-256 and owner/source/revision, including generation, audience, scope, validity/expiry, relevant pins and applicable policy.
2. Separate Host and Studio reader acknowledgement bytes, each bound to the same context digest and role; two local booleans or a hash without issuer provenance are insufficient.
3. An immutable cutover decision/event binding those acknowledgements and its effective context; its exact event ordering relative to D3 revocation observations must be defined by owners.
4. A complete old-generation operation/lease/session inventory at the owner-defined boundary, with each item mapped to original attempt and an observable D4 terminal state; any unknown or unenumerated interval blocks retirement.
5. Per-item D5 close evidence, or explicit authenticated not-applicable state, bound to generation, lease/session and original attempt.
6. Immutable signed retirement record and recovery receipt that preserve original generation and exact expiry context and satisfy the PQ-17/20 receipt join. Transfer rechecks signer/revocation and tuple binding against exact receipt bytes.

Current material supplies none of these external artifacts; this list is therefore not a claim of `ReaderReady` or operational readiness.

## Refusal summary

- Missing/mismatched context or either reader acknowledgement: no writer switch.
- Unknown/stale/unverifiable revocation or ambiguous transition ordering: block protected switch/retirement.
- Incomplete operation inventory, unknown terminal state, or unconfirmed applicable lease/session closure: block old-generation retirement; do not infer safety from ACK, timeout or cancellation.
- Changed generation, scope, audience or expiry: invalidate dependent acknowledgement, operation/recovery binding and receipt admission.
- Missing/noncanonical/unverifiable signer or PQ-17/20 join: refuse transfer; do not infer a verdict.

## Commands, evidence and next pool

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg`; only this new review file is owned for editing. No tests, restore, build, runtime, graph traversal or WinUI activity. `git diff --check -- docs/roadmap/QualificationTrustPlan/PQ-18-retirement-review.md` is the document check.
- **Evidence links:** the planning and handoff references listed above only. No external issuer, revocation, observer, lifecycle or signed receipt artifact was supplied.
- **Status:** D2 `Proposed` / `Blocked`; PQ-18 runtime `NotRun`. This is a contract completeness finding, not a runtime defect or approval.
- **Blockers:** authenticated generation/expiry carrier; transition-time revocation semantics; complete operation/lease/session inventory; durable same-attempt terminal evidence; D5 closure records; canonical receipt and PQ-17/20 join.
- **Next pool:** Deployment/Host + Studio define the cutover event model first; CA/Deployment define transition-bound revocation evidence; Host/Studio define complete operation inventory and terminal receipts, then D5 closure evidence. Core + Independent verifier/Publishing close immutable receipt and transfer mapping after those fields stabilize. Preserve all policy values as `Proposed`, missing artifacts as `Blocked`/`EvidenceUnavailable`, and runtime `NotRun`.
