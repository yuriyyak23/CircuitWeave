# PQ-18 · assignment lifecycle/read-to-admission race decision template

## Record

- **ID:** `PQ18-ADMISSION-RACE-OWNER-DECISION-TEMPLATE-20261227-01`
- **Owner:** Governance + Host admission reader. **Accountable identities:** ______; **approver:** ______.
- **Status:** `Proposed` / `Blocked`; runtime `NotRun`.
- **Authority:** blank owner-decision template. It selects no mechanism and creates no operational evidence, approval, role assignment, receipt or verdict.
- **Revision basis:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio `76ffca4459ac417b072cc06288601538a0dad062`.

## Exact inputs and limits

Read [QualificationTrustPlan queue](README.md), [PQ-18 authority phase](02-authority.md#pq-18-ротация-и-отзыв), current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs, [admission-control sequence review](../archive/QualificationTrustPlan/PQ-18-admission-control-sequence-review.md), [governance decision packet](PQ-18-governance-decision-packet.md), and [governance packet v2 review](../archive/QualificationTrustPlan/PQ-18-governance-packet-v2-review.md). Core HEAD/status, HB HEAD/status, and Studio HEAD/status were checked. Existing local changes were preserved; status cannot establish the complete parallel-chat inventory. WinUI and its graph were not inspected.

This template covers only the gap between assignment lifecycle/revocation read and evidence admission. It does not choose an atomicity strategy, define governance authority, or close PQ-18 runtime gates. Assignment existence and operational gate evidence remain separate. No numeric freshness interval, lease duration, retry count or timing is selected.

## Owner decision fields · all unanswered

- **Governance approver / authority source:** ______
- **Host admission-reader owner:** ______
- **Assignment status resolver/store owner:** ______
- **Independent resolver/verifier:** ______
- **Decision revision and effective scope:** ______
- **Chosen strategy and rationale:** ______
- **Conflict/recusal/substitution record reference:** ______
- **Signed decision artifact reference:** ______

No blank field is inferred from a team name, repository state, packet author or handoff.

## Candidate race-control strategies · select only by owner decision

| Candidate | Mechanism shape | Required binding if selected | Race it must address | Fail-closed behavior |
|---|---|---|---|---|
| **A · atomic assignment snapshot** | Resolve and verify one immutable assignment/status snapshot as part of the admission transaction; the admitted artifact is committed against that snapshot/version. | Assignment record exact bytes/digest and signature; exact role/resource scope; effective/superseded/suspended/revoked state; approver/quorum and recusal/substitution record; governance resolver/version; requested artifact digest and scope; admission decision/reference. | Assignment status changes after the reader's initial lookup but before artifact admission. The owner must define what makes lookup + admission one verifiable transaction and how revocation races are serialized. | If atomic snapshot cannot be obtained or bound, refuse admission. No local cache or earlier check is treated as current by default. |
| **B · lease-backed assignment authority** | Resolver grants a bounded authority lease/capability tied to one assignment and scope; admission consumes/validates it under owner-defined lifecycle rules. | Exact assignment bytes/digest, role/scope, lease identity and issuer, issue/expiry/revocation references, artifact digest/scope and admission receipt. Lease authority and status source must be independently verifiable. | Lease may expire, be revoked, or be superseded between grant and evidence admission. Owner must define lease revocation observability and race ordering. | Missing/unverifiable lease, stale status, revocation uncertainty or scope mismatch refuses admission. No lease lifetime is chosen here. |
| **C · versioned status recheck** | Reader performs an assignment status lookup, validates the signed record/scope, then rechecks the same version/status immediately before admission and binds both observations. | Exact signed assignment bytes/digest/scope; first and final status versions/check references; resolver identity; recusal/substitution record; artifact bytes/digest and final admission decision. Owner must specify a version/counter/causal rule that can detect intervening change. | Revocation or reassignment between reads, stale replica, non-monotonic status, and a change after final read but before commit. Reader needs a defined linearization point or equivalent evidence. | Any version change, non-monotonic/unavailable read, ambiguous freshness or post-check race without a verifiable boundary refuses admission. No polling interval selected. |
| **D · other owner-proposed control** | ______ | ______ | ______ | ______ |

These are alternatives, not an endorsement or ranking. A hybrid is possible only if governance specifies the exact state transition and reader-checkable binding. A successful status lookup alone is not an admission receipt.

## Required binding and receipt shape

If an owner later selects a strategy, the admission decision/receipt should bind at minimum:

1. Exact immutable assignment decision bytes, length and digest; version/revision; signature and authorized approver/quorum trust references.
2. Full role and resource scope, including the event/receipt kind and the requested artifact's exact bytes/digest. No scope expansion by team name or inferred role.
3. Current lifecycle state and its resolver/source reference: effective, superseded, suspended, compromised or revoked; any status version/causal marker chosen by owners.
4. Explicit conflict disclosures, recusal and substitute identity/authority records, bound to the same signed governance decision.
5. Admission reader identity/version, resolver response reference(s), selected race-control mechanism, decision time/order evidence as owner-approved, refusal reason if denied, and a link to the original invocation/challenge/attempt and generation/context when operational evidence is involved.
6. Exact admission result bytes and signature/receipt under an approved trust profile, with immutable resolution. This receipt proves only that the governance assignment check was performed for the bound artifact; it does not prove runtime completeness or a PQ verdict.

All field names, canonical encoding, status vocabulary, signature profile, resolver protocol and limits remain owner decisions. Do not copy PQ-09/10 observer receipt cardinality or signer roles into this governance receipt implicitly.

## Proposed refusal states

Map the eventual approved reader outcomes without conflating them:

| Condition | Required fail-closed classification |
|---|---|
| Assignment record absent, unresolved or exact bytes unavailable | `EvidenceUnavailable` / gate `Blocked`; refuse admission. |
| Signature invalid, approver unauthorized, quorum/delegation unproven, exact scope mismatch, or recusal/substitute record invalid | Refuse as invalid/unauthorized input; keep gate `Blocked`. Do not call it an operational failure or approval. |
| Assignment superseded, suspended, compromised or revoked | Refuse use of that assignment for the requested scope; re-evaluate affected pending evidence under governance policy, never silently rebind. |
| Current status resolver unavailable, contradictory, stale under an owner-approved rule, or version changes in the race window | `EvidenceUnavailable` / `Blocked`; no admission based on last-known-good state unless governance explicitly approves and a reader can prove the applicable rule. |
| Admission receipt missing, mutable, unresolvable or not bound to exact assignment and artifact bytes | Refuse evidence admission. No downstream gate promotion. |

These are Proposed refusal requirements, not implemented status codes.

## Ordering constraints

1. Resolve exact signed assignment record and governance trust source.
2. Verify approver authority, quorum/delegation, exact bytes and full scope.
3. Resolve explicit recusal/substitution and independence rules.
4. Read current assignment lifecycle/revocation status using the owner-selected strategy.
5. Bind the status result and exact requested artifact/scope at the admission linearization point.
6. Issue/resolve an immutable admission receipt or refuse. Recheck at later transfer if the approved contract requires it.

A role assignment check is an evidence-admission control. It does not itself authorize a generation switch, prove a freeze/inventory/terminal state/lease closure, or close PQ-18. D1/D3 external trust and same-attempt runtime evidence remain independent prerequisites.

## Commands, evidence, status and blocker

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg`; only this new template is owned. `git diff --check -- docs/roadmap/QualificationTrustPlan/PQ-18-admission-race-owner-decision-template.md` is the document check. No build, tests, restore or runtime.
- **Evidence links:** queue, phase, handoffs, sequence review and governance packet/review above. Planning references only; no signed assignment, status response, lease, admission receipt or live trace was supplied.
- **Limits:** no identities, authorities, signatures, assignments, pins, credentials, approvals, provenance, receipts or verdicts were generated. No timing/limits selected. Runtime `NotRun`.
- **Status:** template/controls `Proposed`; assignment/admission `Blocked`; operational gates `Blocked`; external status evidence `EvidenceUnavailable`.
- **Blocker:** Governance + Host admission reader have not selected a race strategy, named status resolver/authority, defined signed scope binding or supplied an admission-time lifecycle receipt.
- **Next pool:** governance and Host return a versioned decision selecting or rejecting a candidate, with accountable approver, resolver, conflict controls, exact-byte/scope signature rule and race linearization/refusal semantics. Only after external trust inputs are approved should a same-attempt runtime proof be planned; do not treat this template as evidence.
