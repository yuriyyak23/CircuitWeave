# PQ-18 · resolver owner-response v3 review

## Record

- **ID:** `PQ18-RESOLVER-RESPONSE-V3-REVIEW-20261227-01`
- **Owner:** Governance + Host admission reader; accountable identities remain blank. Architecture/IP/EDA performs this independent reader-contract review.
- **Status:** response form `Proposed` / `Blocked`; resolver evidence `EvidenceUnavailable`; runtime `NotRun`.
- **Authority:** static completeness review only. No owner response, values, trust source, mechanism, approval, receipt or operational evidence is inferred.
- **Revisions:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`.

## Exact inputs and limits

Read [QualificationTrustPlan queue](README.md), [PQ-18 authority phase](02-authority.md#pq-18-ротация-и-отзыв), current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs, [status-resolver owner response](PQ-18-status-resolver-owner-response.md), and [v2 response review](PQ-18-resolver-response-v2-review.md). Core HEAD matches the expected revision and has concurrent local changes; HB HEAD matches the prior handoff and a local source change is present; Studio HEAD matches the prior handoff and scoped tree was clean at observation. Changes were preserved. Status cannot establish all parallel-chat work. WinUI and its graph were not inspected.

The review covers response shape and reference consistency, not resolver implementation. All owner fields remain blank. No status response, trust source, assignment, approval, receipt or runtime observation was supplied. No build, test, restore or runtime was run.

## Closure check against v2 findings

| Prior finding | New response-shape coverage | Closure assessment / remaining ambiguity |
|---|---|---|
| **Canonical signed projection, digest preimage and artifact join** | R13 now asks for canonical profile/version and projection ID, covered fields, exact projection/preimage, digest domain/preimage per digest, resolver-reference validation, malformed-field treatment, attachment join and artifact/receipt binding. | **Shape covered; values unbound.** Still needs a precise definition of whether projection bytes are the complete record or a signed projection and an unambiguous canonicalization/test vector set. The artifact join asks for attempt/context but does not require the exact selected PQ/G1 or governance role namespace to be named. Resolver reference authentication/immutability must be proved, not merely specified. |
| **Closed enums and transitions** | R14 asks for closed vocabulary/version, state meaning, from→to table, authority/evidence per transition, initial/terminal states, reinstatement/reissue and error mappings. | **Shape covered; not yet closed.** Candidate enum values remain Proposed and no transition entries are filled. Need clarify separation between assignment lifecycle status, resolver transport/result status and evidence-admission outcome; `Refused` currently may describe both invalid input and a decision. No empty/default state may mean Effective. |
| **Trusted freshness observation** | R15 requests signer/source, exact signed fields and projection, timestamp, trusted clock/uncertainty, epoch/scope, policy/bound, replica proof and admission/transfer points. | **Shape covered; trust unbound.** The form does not require an explicit proof that signer authority is distinct/authorized for status assertions, nor define if freshness is evaluated at observation, commit, receipt delivery or transfer. Policy digest/preimage and clock attestation remain blank. |
| **Authority split and revocation precedence** | R16 names governance assignment and CA credential/signer namespaces, conflict resolver, effective time, reissue and historical receipt treatment through a blank pairwise matrix. | **Shape covered; precedence unresolved.** Matrix rows are coarse: it lacks an explicit assignment superseded/suspended/compromised × credential state cross-product and does not specify whether a revocation response can be superseded, by whom, or which authority resolves contradictory sources. Keep all conflicts fail-closed until owner rules exist. |
| **Atomicity / commit evidence** | R17 asks for mechanism, status version, admission commit event/source, proof through commit, change detection, persistence ordering, writer/store/resolver and a receipt joining assignment/status/artifact/result. | **Shape covered; evidence semantics open.** Need define whether receipt is written before, atomically with, or after the commit and how a crash between commit and receipt persistence is reconciled. “Receipt” cannot prove the transaction was atomic unless its source/causal relation is independently resolvable. The candidate mechanisms remain unselected. |
| **Exact idempotency key semantics** | R18 requests grammar/version, canonical preimage, namespace, duplicate handling, outcome resolver, timeout phases, revocation race, replay and retention. | **Shape covered; values unbound.** Need explicitly require the key preimage to bind the complete R13 artifact scope plus assignment revision and status epoch; define collision behavior, concurrent duplicate serialization and lookup authorization. “Same request” alone is not a reader-checkable key. |

## Cross-section and reference gaps

1. **Signed-record coverage conflict:** the common signed-decision paragraph says the signed record covers the selected R1–R6 response, while R13–R18 were added later. It does not explicitly bind the new sections. Update the response form so the canonical projection and signature cover every selected R1–R18 field, the decision version, scope and attachments, or specify an equally verifiable versioned join. Until then the form is internally ambiguous about what the approver signed.
2. **Revision/reference gap:** the record keeps the same ID and lists repository HEAD revisions but has no explicit response-form revision. Its exact-input list does not link the v2 review that motivated R13–R18. Add a document revision and review reference in a later owned update; do not infer v3 just from the new section heading.
3. **Status vocabulary collision:** candidate `Refused` and `EvidenceUnavailable` may refer to a resolver input, status assertion or evidence-admission result. Require separate typed domains/result fields and mappings before reader acceptance.
4. **Artifact and receipt join:** common binding mentions digest/revision, status observation and artifact digest, but no required receipt ID/version or exact status-to-receipt causal reference is filled. A digest/reference without immutable resolution and signature does not establish evidence.
5. **Current status at admission vs transfer:** R15 calls for both check points, but the form leaves whether transfer requires a new resolver lookup vs validating the original admission-time decision unanswered. Preserve both observations or an explicitly approved historical-validity rule; do not silently reuse a stale status result.

## Overall result and owner decisions still open

The new sections cover each v2 review topic as a blank questionnaire, but do not close any gate. Most significant exact form gap is that the common signature text still names R1–R6 and not R13–R18. Other unbound areas are enum-domain separation, status-source signature authority, revocation cross-product precedence, commit/receipt crash ordering, and exact idempotency-key preimage/serialization.

All such choices remain owner decisions. No status should be projected as Effective, no assignment admitted, and no operational gate promoted until a signed, exact-byte, scope-bound owner response and independent resolver evidence are returned. Runtime remains `NotRun`.

## Commands, evidence and status

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg`; only this new review file is owned. `git diff --check -- docs/roadmap/QualificationTrustPlan/PQ-18-resolver-response-v3-review.md` is the document check. No build, tests, restore or runtime.
- **Evidence links:** queue, phase, handoffs, owner response and v2 review above; planning references only. No signed response, resolver status, revocation record, admission receipt or live trace was supplied.
- **Limits:** values and identities remain blank; mechanisms are unselected; no owner decision or operational evidence was inferred.
- **Status:** response form `Proposed` / `Blocked`; resolver evidence `EvidenceUnavailable`; runtime `NotRun`.
- **Blocker:** R13–R18 are not bound by the common R1–R6 signature statement; closed domains, trusted resolver authority and commit/idempotency evidence remain unresolved.
- **Next pool:** governance + Host admission reader update the exact signed projection to cover the full selected response version/scope and resolve typed outcome domains, source authority, revocation cross-product, receipt persistence ordering and idempotency key preimage. Then an independent reader review can check the returned exact bytes. Operational gates remain separate.
