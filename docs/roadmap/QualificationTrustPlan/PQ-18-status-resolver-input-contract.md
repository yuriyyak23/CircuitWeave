# PQ-18 · status-resolver input contract

## Record

- **ID:** `PQ18-STATUS-RESOLVER-INPUT-CONTRACT-20261227-01`
- **Owner:** Governance + Host admission reader; independent resolver owner and approver remain unassigned.
- **Status:** `Proposed` / `Blocked`; runtime `NotRun`.
- **Authority:** reader-input contract proposal only. No status resolver, assignment, authority, approval, credential, signature, receipt or operational evidence is created.
- **Revisions checked:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio `76ffca4459ac417b072cc06288601538a0dad062`.

## Exact inputs and limits

Read [QualificationTrustPlan queue](README.md), [PQ-18 authority phase](02-authority.md#pq-18-ротация-и-отзыв), current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs, [admission race decision template](PQ-18-admission-race-owner-decision-template.md), [admission-control sequence review](../archive/QualificationTrustPlan/PQ-18-admission-control-sequence-review.md), and [governance decision packet](PQ-18-governance-decision-packet.md). Core HEAD/status, HB HEAD/status, and Studio HEAD/status were checked. Existing local changes were preserved; status cannot establish the complete parallel-chat inventory. WinUI and its graph were not inspected.

This document defines candidate invariants for an eventual reader input. It deliberately does not choose snapshot, lease or recheck strategy; epoch/version encoding; freshness interval; atomicity mechanism; or retry count. No external authority/status source, owner approval or live admission evidence is available. The contract is not an implemented reader or operational gate closure.

## Resolver result shape · Proposed

A resolver response must be sufficient for the reader to decide whether one exact governance assignment may authorize one exact evidence admission. Candidate logical fields (wire names/encodings not selected):

- exact immutable assignment decision bytes or immutable resolvable reference, length/digest, version/revision and the signature-verification result;
- authorized approver role/source, quorum/delegation evidence and trust reference used to validate the signature over those exact bytes and full scope;
- exact assigned role, subject/organization, event or receipt kind, resource/context scope and validity carrier;
- lifecycle state as of the resolver observation, including effective, superseded, suspended, compromised or revoked, plus status epoch/version or causal reference;
- explicit conflict disclosure, recusal and substitute record, bound to the same decision bytes and approved authority;
- resolver identity/source, observation reference, status freshness basis, consistency/availability result and any conflict/error reason;
- requested artifact exact bytes/digest and scope, and final admission result bound to the assignment/status result.

All field names, canonical representation, authority root, signature profile and status vocabulary require owner decisions. A local digest without an authorized signature and independently established authority is not proof of assignment.

## Reader-checkable invariants

| Invariant | Required check | Unresolved owner input | Refusal if absent or inconsistent |
|---|---|---|---|
| **Exact decision bytes** | Resolve the exact immutable signed record; verify its signature against the approved governance authority and bind signature to full assignment scope. Preserve the bytes/digest used by the reader. | Canonical byte profile, signature coverage, authority source and resolver. | Missing/unresolvable bytes, signature mismatch, unverifiable authority or altered bytes => refuse evidence admission. |
| **Scope equality** | Requested role, producer/resolver/signer function, artifact kind, resource/context and generation/attempt scope must be covered by the signed assignment. No role or scope expansion by team name or adjacent assignment. | Scope grammar and permitted delegation/role combinations. | Missing, ambiguous or mismatched scope => refuse; keep dependent gate `Blocked`. |
| **Monotonic epoch/version binding** | Resolver response identifies which assignment revision and lifecycle-status epoch/version it describes. Reader must detect stale, replayed, rollback or conflicting observations under the owner-approved ordering rule. Receipt binds the exact assignment and status reference. | Epoch/version type, issuer, increment/causal semantics, supersession chain, replay protection and consistency model. | Missing, rolled-back, incomparable or conflicting version => `EvidenceUnavailable`/`Blocked`; do not assume latest from wall-clock alone. |
| **Freshness bounds** | Status observation is evaluated under an approved freshness policy, with trusted time/source semantics and explicit behavior at boundary/uncertain clock. Freshness must apply to the exact role/scope and lifecycle state, not just resolver availability. | Freshness interval/value, trusted clock, timestamp precision, cache/replica rules and transfer recheck points. No numeric bound is selected. | Stale, time-uncertain, source-unavailable or policy-missing status => refuse. Do not treat cached last-known-good as current by default. |
| **Atomic snapshot or recheck** | Chosen mechanism must bind status check to admission commit. Candidate strategies are atomic assignment snapshot, lease-backed authority, or versioned recheck; each needs an observable linearization/version boundary. | Strategy, mechanism owner, race resolution, lease semantics or final recheck boundary. | If status can change between read and admission without detection/binding, refuse. Merely doing two reads does not close a race unless versions/causality prove no intervening change through commit. |
| **Revocation precedence** | A currently authoritative suspended, compromised or revoked state cannot be overridden by an older active/effective record, local cache or producer claim. If status sources conflict, reader requires the governance-defined authoritative ordering and explicit resolution. | Revocation issuer/source, precedence among lifecycle states, propagation and effective-time semantics, historical artifact treatment. | Any applicable revocation or unresolved conflict takes the refusal path; no positive admission from a stale active record. No assumption is made about retroactive invalidation beyond the owner-approved rule. |
| **Recusal/substitution binding** | Verify disclosure, recusal, substitute and authority decision are in the same signed assignment record or immutably joined under approved rules; verify substitute has current scope and is not disqualified by the conflict. | Required fields, independence test, substitute approver authority and evidence join. | Missing/contradictory recusal/substitution or producer as sole resolver of a claimed independent proof => refuse. |
| **Admission receipt and retry** | Emit/resolve immutable receipt binding the exact artifact bytes/scope, assignment digest/revision, status epoch/version and observation, recusal record and result. Any retry is idempotent/read-only with the same original evidence-attempt identity unless owners explicitly approve another behavior. | Receipt writer/store, idempotency key and retry semantics, same-attempt query source and whether a second admission request is allowed. | Timeout/ambiguous receipt means admission outcome unknown; do not treat as admitted, mint new attempt, or duplicate side effects. Resolve the same request or refuse. |

## Candidate race mechanisms · no selection

| Candidate | Minimum reader-visible binding | Gap that remains if binding is absent |
|---|---|---|
| **Atomic snapshot** | Resolver gives one authenticated assignment/status snapshot; admission result references that exact snapshot and artifact scope in a transaction/receipt. | Without proof that snapshot and admission are one serialized operation, revocation can race after read. |
| **Lease/versioned capability** | Authority-issued lease references assignment digest/version, role/scope, current lifecycle epoch, artifact and admission receipt; reader checks its authority and revocation path. | Lease may be superseded/revoked during use; owner must define and prove how that invalidates or stops admission. No lease lifetime is set here. |
| **Version recheck** | Initial and final reads bind the same monotonic version/causal state; admission receipt commits against the final version and exact scope. | Final read can still race with commit unless there is a defined linearization point or equivalent revalidation. Two reads alone are not atomic. |

Governance + Host admission reader must select, reject or further specify an option. No option is preferred here.

## Retry and refusal semantics · Proposed

- Missing resolver response, unavailable lifecycle source, or timeout before a verifiable admission receipt: admission result is unknown; refuse use and query only the same request/assignment/artifact binding if an owner-approved read-only resolver exists.
- A valid receipt for the exact same request may be returned idempotently only if owners define that behavior and the reader verifies identical assignment revision, status epoch, artifact bytes and scope.
- Assignment version/status change, revocation, conflict, or scope change between attempts requires a fresh decision; a later assignment cannot silently rewrite a prior evidence attempt.
- Do not retry operational Consume, publication, CAS or generation switch as part of this governance status lookup. Governance admission is not operational admission.
- Invalid signature/authority/scope is refused input; missing/stale/unavailable status is `EvidenceUnavailable` / gate `Blocked`; no case is a Passed/Rejected PQ verdict by itself.

## Commands, evidence, status and blockers

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg`; only this new input contract is owned. `git diff --check -- docs/roadmap/QualificationTrustPlan/PQ-18-status-resolver-input-contract.md` is the document check. No build, tests, restore or runtime.
- **Evidence links:** queue, phase, handoffs, admission race template and sequence review, and governance packet above. These are planning references only; no signed assignment, status response, revocation record, admission receipt or live trace was supplied.
- **Limits:** no mechanism, values, identities, authority, approvals, credentials, pins, provenance, receipts or verdicts were generated. Operational gates remain separate; runtime `NotRun`.
- **Status:** input contract `Proposed`; resolver/admission gate `Blocked`; lifecycle status evidence `EvidenceUnavailable`.
- **Blockers:** resolver owner/trust source, epoch/version and freshness semantics, atomicity or recheck boundary, revocation precedence, recusal binding, receipt writer and same-request retry/refusal policy are unapproved or absent.
- **Next pool:** Governance + Host admission reader return a versioned decision selecting or rejecting the mechanism and filling the semantics without inventing evidence; designate resolver/source and trust path. Core/independent reader owners then map accepted fields/refusals. Only after external status inputs exist may a separate same-attempt runtime proof be planned.
