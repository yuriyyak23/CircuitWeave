# PQ-18 · status-resolver owner-response v2 review

## Record

- **ID:** `PQ18-RESOLVER-RESPONSE-V2-REVIEW-20261227-01`
- **Owner:** Governance + Host admission reader; identities and independent resolver remain unassigned. Architecture/IP/EDA performs this static review.
- **Status:** response form `Proposed` / `Blocked`; lifecycle evidence `EvidenceUnavailable`; runtime `NotRun`.
- **Authority:** post-update completeness review only. No value, owner identity, mechanism, approval, authority, receipt or operational evidence is inferred.
- **Revisions:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`.

## Exact inputs and limits

Read [updated status-resolver owner response](PQ-18-status-resolver-owner-response.md), [prior resolver response review](PQ-18-resolver-response-review.md), [status-resolver contract review](PQ-18-status-resolver-contract-review.md), [status-resolver input contract](PQ-18-status-resolver-input-contract.md), [admission race template](PQ-18-admission-race-owner-decision-template.md), [admission sequence review](PQ-18-admission-control-sequence-review.md), current [queue](README.md), [PQ-18 phase](02-authority.md#pq-18-ротация-и-отзыв), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff references. Core status includes concurrent local changes; HB has a local modified source file; Studio scoped tree was clean at observation. Changes were preserved. Status cannot enumerate every parallel chat. WinUI and its graph were not inspected.

This review checks the response shape only. All fields are blank; there is no owner response, resolver, external authority/status source, admission receipt or live trace. No mechanism or timing value is selected.

## Six-section review

| Section | Coverage now present | Remaining ambiguous or unbound fields | Fail-closed implication |
|---|---|---|---|
| **R7 · canonical bytes / projection / artifact join** | Requests canonical encoding/version, exact signed bytes, signed scope fields, resolver ref, length/digest, duplicate/unknown/noncanonical handling, recusal attachment, requested artifact bytes and admission receipt join. | Still does not state whether signature covers the whole record, a projection, or both, nor require projection identifier/version and test vectors. Attachment join grammar, resolver immutability/authentication, digest preimage/domain, exact relationship between requested artifact and operational attempt/context, and signature-verification result encoding remain owner decisions. | Missing projection rule, unresolvable reference, unsigned scope/attachment or artifact mismatch => refuse admission. |
| **R8 · enums / transitions** | Supplies a candidate vocabulary and requests version, meanings, terminality, transition table, reinstatement semantics and error mappings. | Candidate list is explicitly non-adopted. No closed table maps each state to allowed predecessors/successors, authority, evidence, whether status is current vs historical, or whether `Refused` describes input vs result. “Effective” versus “active” and transition from compromise/revocation to a new revision remain open. | Unknown enum, transition or state projection cannot be treated as effective; refuse and preserve `Blocked`/`EvidenceUnavailable`. |
| **R9 · signed freshness** | Requests authorized signer/source, exact signed observation, checked-at/time precision, assignment version/scope, policy/bound, check points, cache/replica evidence. | Still blank: which object signs the status (resolver, governance authority or separate status authority), signature coverage, trusted time attestation, policy preimage and response-to-policy binding, handling of clock uncertainty, plus status-version order across replicas. No freshness value is selected. | Missing/unverifiable signature, source, trusted time or policy binding => status is not current; refuse. |
| **R10 · authority split / revocation** | Explicitly separates governance assignment lifecycle/revocation from CA credential/signer revocation and asks precedence, reissue and historical treatment. | Authority trust roots and issuer roles are not named; ownership of cross-source conflict resolution is blank. Precedence among assignment revoked, signer revoked, CA credential revoked, superseded and newly reissued assignment is not tabulated. Effective-time propagation and status check for receipt signer itself are unspecified. | Any applicable revocation or unresolved authority conflict blocks new admission; do not silently reinstate or rebind. |
| **R11 · atomicity / commit receipt** | Requests selected/rejected mechanism, admission linearization event, status binding through commit, change detection, receipt owner, exact bytes/signature/scope and fields binding assignment/status/artifact/result. | Still needs the exact atomic commit guarantee or verifier-visible causal proof; ordering of resolver response, commit and receipt persistence; receipt replay/correction semantics; binding to recusal/delegation and transfer status. The template permits alternatives but does not define evidence that proves a chosen mechanism. | No verifiable status-to-commit boundary or durable receipt => refuse; ambiguous result remains `Unknown`. |
| **R12 · idempotency / retry** | Requests request key/scope, resolver, duplicate behavior, timeout resolution, revocation race, replay rule and original attempt/artifact binding. | Key construction and namespace remain blank; no binding of key to assignment version, status epoch, artifact digest and scope is specified. Clarify whether response retry returns the original admission-time decision or re-evaluates current revocation; define late first response, concurrent duplicates, receipt lookup retention, and revocation after commit but before receipt delivery. | If same-request outcome cannot be proven, keep `Unknown`/`EvidenceUnavailable`; do not mint a new attempt or repeat side effects. |

## Overall assessment

V2 materially improves the response form: each previously identified topic now has explicit fields and an evidence/refusal prompt. It does **not** close the resolver contract. Candidate enums are not closed until a versioned state/transition table is returned; signed freshness is not established by requesting a signed response; naming authority namespaces does not establish trust or precedence; and listing receipt fields does not prove atomicity or idempotency.

The order remains a safe proposal: verify exact decision bytes and authority/scope, verify recusal/substitution, resolve current lifecycle status, bind status to commit, then return an immutable result or refuse. Admission-time and transfer-time checks may differ; owner policy must define where revocation is rechecked and whether an already admitted artifact remains historically valid. These are unanswered policy questions, not evidence to infer either outcome.

## Exact remaining owner decisions

1. Canonical signed-byte projection ID, digest preimage, attachment joins and immutable reference rules.
2. Closed status/result enums and complete authorized transition matrix, including historical/current and reissue semantics.
3. Status signer/source and trusted timestamp proof bound to status version/scope and freshness policy.
4. Independent governance and CA trust roots, conflict resolver, revocation precedence/effective-time rules and signer revocation check.
5. Atomicity mechanism or causal proof, exact commit linearization and durable receipt ordering/replay/correction semantics.
6. Idempotency-key grammar/scope and behavior for duplicate requests, delayed responses, commit timeout and revocation after commit.
7. Named producer, store, resolver, approver and independent verifier with conflict/recusal and outage owners.

## Commands, evidence and status

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg`; only this new review file is owned. `git diff --check -- docs/roadmap/QualificationTrustPlan/PQ-18-resolver-response-v2-review.md` is the document check. No build, tests, restore or runtime.
- **Evidence links:** current queue, PQ-18 phase, handoffs, response form and prior contract/reviews above. Planning references only; no signed response, resolver output, status observation, revocation artifact or admission receipt was supplied.
- **Limits:** no values or identities filled; no enums adopted, mechanism selected, external status inferred, or operational gate closed. Runtime `NotRun`.
- **Status:** response form `Proposed` / `Blocked`; resolver evidence `EvidenceUnavailable`; operational gates remain separate; runtime `NotRun`.
- **Blocker:** exact projection, closed transition table, signed freshness authority, cross-source revocation precedence, commit-proof semantics and idempotency contract remain blank.
- **Next pool:** Governance + Host admission reader return a versioned, signed response covering these gaps or explicitly refuse to decide. Reader owners then independently check the returned bytes/scope and refusal mapping; any operational same-attempt proof remains a later, separate gate.
