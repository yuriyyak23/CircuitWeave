# PQ-18 · resolver owner-response completeness review

## Record

- **ID:** `PQ18-RESOLVER-RESPONSE-REVIEW-20261227-01`
- **Owner:** Governance + Host admission reader; independent resolver owner and approver remain unassigned. Architecture/IP/EDA performs this static review.
- **Status:** form `Proposed` / `Blocked`; lifecycle evidence `EvidenceUnavailable`; runtime `NotRun`.
- **Authority:** completeness review only. Values, mechanism, identities, approval, authority, receipt and verdict remain absent.
- **Revisions:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`.

## Exact inputs and limits

Read [status-resolver owner response](PQ-18-status-resolver-owner-response.md), [status-resolver contract review](PQ-18-status-resolver-contract-review.md), [status-resolver input contract](PQ-18-status-resolver-input-contract.md), [admission race decision template](PQ-18-admission-race-owner-decision-template.md), [admission sequence review](PQ-18-admission-control-sequence-review.md), [governance packet](PQ-18-governance-decision-packet.md), current [queue](README.md), [PQ-18 phase](02-authority.md#pq-18-ротация-и-отзыв), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff references. Core target docs have concurrent local changes; HB has a local modified source file; Studio scoped tree was clean at observation. Changes were preserved. Status cannot establish all parallel-chat work. WinUI and its graph were not inspected.

No owner response, status resolver, authoritative epoch, freshness rule, revocation artifact or admission receipt is present. No build, test, restore or runtime action was performed.

## Form completeness review

| Area | Present in form | Remaining gap to make it reader-checkable | Refusal implication |
|---|---|---|---|
| **Canonical bytes / exact scope** | R1 asks exact governance record bytes, scope and signature path. Common section asks canonical byte/version profile, exact scope and resolver. | Specify the signed projection precisely: whether the full canonical record or a named subset is signed; bind role, subject, event/receipt kind, resource/context scope, validity and delegation to those bytes. Specify resolver content-address/reference validation, length/digest fields, duplicate/unknown-field and noncanonical-byte handling, and how attachments/recusal records are joined. Bind the exact requested evidence artifact bytes and scope to the admission result, not only to resolver lookup. | Signature over a subset, detached scope not authenticated, unresolved reference or artifact/scope mismatch => refuse admission. Digest alone is not authority. |
| **Decision/status enums** | Form describes lifecycle states (effective, superseded, suspended, compromised, revoked) and outcomes such as refused, unknown and unavailable. | No closed status enum/version or transition table; “effective” and “active” equivalence is unstated. Define allowed states, terminal/nonterminal nature, transitions, unknown/error classes, precedence, and distinction between malformed/unauthorized input (`Refused`) and missing status (`EvidenceUnavailable`/`Blocked`). Define whether `reinstated` is a new revision or state transition. | Unknown enum, invalid transition or ambiguous projection => reject input; never map unknown to effective or to an authenticated failed check. |
| **Evidence freshness** | R3 requests trusted time/source, timestamp precision, a freshness rule/bound, cache/replica rules, uncertainty and check points. | The form does not require the exact status response's signed observation time, source sequence/version, resolver clock basis, or evidence that the response was produced under the named freshness policy. Owner should state whether admission and transfer both check, and how stale/uncertain clock is represented. Do not populate numeric limits here. | Missing policy reference, missing source observation, stale/uncertain time, or untrusted clock => refuse; no last-known-good success. |
| **Authority and revocation** | R1 asks governance authority/trust source; R5 separates assignment revocation and CA credential revocation and asks precedence. | Name distinct status namespaces/issuers for governance role revocation vs signer/CA credential revocation; define source authenticity, conflict resolution, propagation/effective time, and what assignment revision is authorized to supersede a prior revocation. Include current signer authority/status in verification of the governance decision itself. | Any unknown authority, applicable revocation or unresolved cross-source conflict => refuse. No source can self-assert that another source's revocation does not apply. |
| **Atomicity / recheck boundary** | R4 enumerates snapshot, lease and version recheck and requests linearization/commit binding and revocation race behavior. | Form must require one chosen strategy or a complete hybrid, name the exact commit event/linearization point and source, and bind the final check to that commit. For recheck, specify version continuity through commit; for lease, prove lease status at use and revocation propagation; for snapshot, prove snapshot is authoritative/serialized. “Exact supporting evidence” currently describes options, not a required commit receipt. | No verifiable check-to-commit linkage or observed version change => refuse; ambiguous commit remains `Unknown`. |
| **Retry / idempotency** | R6 requests request identity, durable outcome source, same-request read-only retry, ambiguous commit behavior, revocation race and receipt replay. | Define idempotency key construction and scope; state whether resolver read retry is safe, how duplicate submissions return one durable decision, how a timeout after commit is reconciled, and how revocation between decision and receipt publication is handled. Require original request/artifact bytes and resolver outcome to remain the same. | New or changed request/attempt is not a retry. If exact same-request outcome cannot be resolved, retain `Unknown`/`EvidenceUnavailable`; do not repeat operational side effects. |

## Exact owner decisions still outstanding

1. Canonical encoding and signed field projection; complete role/resource/artifact scope and attachment join rules.
2. Closed lifecycle/admission result enums and valid transitions, including `Effective`, `Superseded`, `Suspended`, `Compromised`, `Revoked`, `Unknown`, `Refused` and `EvidenceUnavailable` semantics.
3. Signed status observation fields, trusted source/clock, freshness policy and admission/transfer recheck points; numeric bounds remain blank.
4. Independent governance authority and resolver identities, separate from CA/signer revocation authority; cross-source precedence and reissue after revocation.
5. Selected or rejected atomic snapshot/lease/version recheck mechanism, commit linearization source and exact immutable receipt proving the bound.
6. Idempotency key and same-request retry resolution, including admission-commit timeout and revocation race; no side-effect replay.
7. Governance signature trust source, resolver availability/conflict handling, and who independently verifies the response artifact.

## Commands, evidence and status

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg`; only this new review file is owned. `git diff --check -- docs/roadmap/QualificationTrustPlan/PQ-18-resolver-response-review.md` is the document check. No tests, build, restore or runtime.
- **Evidence links:** the form, contract/review, race template, sequence review, queue, phase and handoff references above; all are planning inputs. No signed owner response, authority artifact, status response, revocation proof or admission receipt was supplied.
- **Limits:** no values or identities filled; no mechanism selected; no operational gate closure inferred from documents or RepairPlan outcomes.
- **Status:** response form `Proposed` / `Blocked`; resolver evidence `EvidenceUnavailable`; runtime `NotRun`.
- **Blocker:** canonical signed projection, enums/transitions, freshness proof, source authority/revocation precedence, check-to-commit receipt and idempotent retry contract remain unresolved.
- **Next pool:** Governance + Host admission reader return a versioned form response covering the listed gaps, or an explicit refusal to decide. Core/independent reader owners then verify whether exact bytes, scope, status and final commit can be resolved without ambiguity. Operational gates remain separate and `NotRun` until actual same-attempt evidence exists.
