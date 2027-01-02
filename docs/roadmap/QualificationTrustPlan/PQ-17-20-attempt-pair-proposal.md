# PQ-17/20 assessment-level paired-attempt proposal · 2026-12-27

- **ID:** `PQ-17-20-attempt-pair-proposal-20261227-01`
- **Owner:** Independent verifier + COST measurement owner + schema/publishing owners; Core/HB supplies pinned raw evidence, Deployment owns approved cohort and environment inputs.
- **Status:** proposal `Proposed / Blocked`; COST1 `NotRun`; COST2 `NotRun`; paired assessment `NotRun`; schema unchanged; no verdict, measurement, approval or qualification issued.
- **Scope:** link a pinned baseline and one-change follow-up as two distinct attempt-scoped evidence sets through an assessment-level pair relation. Preserve existing per-attempt signatures and IDs; do not flatten pair evidence into one attempt.
- **Observed revisions:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core contains parallel tracked/untracked edits, preserved. HB tree was reported clean; scoped Studio Integration/ToolProviders tree was clean at observation. HEADs do not freeze working-tree bytes.

## Exact inputs and commands

Read: current [QualificationTrustPlan queue](README.md), [PQ-17/20 schema v1](PQ-17-20-scoped-verdict-schema.md), [phase 06](06-verdict.md), prior [verdict completeness review](../archive/QualificationTrustPlan/PQ-17-20-verdict-review.md), [COST intake proposal](PQ-COST-intake.md), [COST next-pool review](../archive/QualificationTrustPlan/PQ-COST-next-pool-review.md), [COST correlation handoff](PQ-COST-correlation-handoff.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md) and [Studio handoff](../RepairPlan/handoff-studio.md).

Relevant stated contract facts: schema requires each evidence ref and signed receipt to share the verdict subject attempt/invocation/claim and to bind subject, policy, canonical scope, challenge, pins, outcome and publication state. Phase 06 says different executions have different attempts and evidence from repeated attempts cannot be assembled into one original interval. COST intake says a cohort ID identifies comparison while every measured invocation has fresh attempt/invocation IDs and an original per-call Origin UUID; COST1 baseline and COST2 follow-up are distinct outcomes. Existing COST correlation review reports no approved durable pair sink or paired cohort. Current handoffs retain independent-pins, same-attempt context, receipt custody and authority blockers.

Read-only commands: `git rev-parse HEAD`, `git status --short`, scoped `Get-Content`, and `rg` for attempt/cohort/pair/evidence/receipt fields and handoff updates. No build, tests, restore, measurement, runtime qualification, WinUI access or dependency-graph inspection. Review is document-contract only; no source or live artifact was tested. No numeric bounds or approval are selected.

## Conflict and design boundary

The current verdict schema’s ordinary evidence invariant is one verdict subject tuple: `attemptId`, `invocationId`, `claimId`, `subjectDigest`, `policyDigest`, and `scopeDigest` must agree across all referenced evidence. Phase 06 separately requires different executions to have different attempts. Therefore COST1 baseline and COST2 follow-up from distinct executions cannot both be flattened into ordinary evidence refs under one attempt without violating one of those requirements.

This proposal places comparison at an **assessment level** above two independently signed, immutable, attempt-scoped COST evidence sets. The pair assessment references each side exactly; it does not rewrite, relabel, merge or res-sign source evidence as if both came from one attempt. This does not yet authorize the existing PQ scoped verdict schema to consume the pair as `Passed`; schema/publishing owners must version an explicit assessment relation or keep pair assessment outside the current verdict until that relation is specified.

## Proposed relation

Names and shape below are illustrative and **Proposed**, not a new wire schema. The owner may choose equivalent names, but must preserve the stated invariants.

```text
PairAssessment (independently signed, immutable)
  pairAssessmentId
  pairPlanId + pairPlanVersion + pairPlanDigest
  cohortId
  pairStatus + reasonCode
  commonBinding:
    subjectDigest, candidateDigest, manifestDigest, snapshotDigest, inputDigest
    policyDigest, requirementsDigest
    scopeDigest + profile + operation + target + runtime/tool pin set
    workloadDigest + environment/machine/cache plan digests
  declaredChangeId + declaredChangeDigest        # exactly one COST2 causal change
  baseline:
    role = COST1
    attemptId + invocationId + claimId + challenge + correlationId
    sourceVerdictId? + evidenceIds[] + receiptIds[] + artifact/evidence/receipt digests[]
  followup:
    role = COST2
    attemptId + invocationId + claimId + challenge + correlationId
    sourceVerdictId? + evidenceIds[] + receiptIds[] + artifact/evidence/receipt digests[]
  assessorId + assessorRole + organization + signerKeyId + signature
  signedAt + validity/revocation references
```

The `?` indicates an owner decision: sides may be bound directly to signed per-attempt evidence/receipts, or additionally to separate per-attempt scoped-verdict artifacts. The pair assessment must contain immutable exact references and digests either way; a label/URL without digest binding is insufficient. Pair assessment signer trust, canonical bytes, signature framing, freshness and revocation follow the versioned PQ-17/20 trust contract and are not invented here.

## Required invariants

### Preserve attempt identity and source signatures

- Baseline and follow-up each retain their own original signed raw sample/evidence bytes, artifact/evidence IDs, receipt IDs/digests, source role, attempt, invocation, claim, challenge and original correlation/Origin UUID.
- `baseline.attemptId != followup.attemptId` and their invocation identities remain distinct for distinct executions. Pair/cohort IDs are comparison identifiers, never attempt IDs, claims, challenges or proof that a run occurred.
- Each source receipt is verified against its own complete attempt tuple before pairing. No consumer rewrites its `attemptId`, reuses the other side’s receipt, attaches a later attempt to an earlier claim, or treats a pair digest as a replacement receipt.
- Pair assessment signature covers the ordered role-to-reference relation and common binding. Removing/reordering/replacing one side or changing its role changes the signed assessment bytes.

### Common binding equality

Before a pair can be assessed, compare both sides for exact equality on owner-approved common fields: subject/candidate/manifest/snapshot/input digests; policy/version/requirements digests; applicable profile/operation/target; approved runtime/tool/deployment pin sets; workload/request digest; measurement method and units; and required machine/cache/environment contract. Scope digest equality is required if the approved scope is defined identically for both sides; if per-side scope intentionally differs (for example one declared runtime change), the plan must state the allowed delta and verifier must validate it explicitly. No field may be declared “same” from omission or matching display text.

Pair-only fields remain distinct: side role, attempt/invocation/claim/challenge, correlation/Origin UUID, timestamps, raw sample IDs, outcomes and side-specific artifact/evidence/receipt IDs/digests. Each side must bind to the common `pairPlanDigest`/`cohortId` through its approved plan/receipt contract or the signed assessment’s verified references. A correlation ID observed on only one side cannot stand in for the pair relation.

### COST rows stay separate

- `COST1` means baseline only; `COST2` means follow-up only. Each has a separate row outcome, evidence kind, IDs, signed receipts and original attempt.
- The pair assessment can report whether comparability and declared-change conditions pass, but cannot turn missing COST1 into COST2 or vice versa, copy samples across rows, or state cost improvement without separately authorized metric/acceptance rules.
- A valid pair assessment is not itself a Passed independent qualification verdict. Final PQ-20 integration remains blocked until schema owners define how assessment-level evidence relates to the one-attempt verdict subject without violating ordinary G1–G5 bindings.

## Proposed refusal and incomplete rules

| Condition | Pair outcome | Effect |
|---|---|---|
| Either side or its signed receipt is missing, incomplete, unverified, or unavailable | `Incomplete` when absence is established, otherwise `EvidenceUnavailable`/`Blocked` | Keep each COST row independent; no pair pass and no final qualification. |
| Attempt/invocation/claim/challenge reused across distinct sides, wrong role, source receipt reused, digest mismatch, cross-subject/policy/scope join, or artifact bytes changed | `Refused` | Preserve both original byte sets and reason; reject pair relation. Never repair by changing attempt IDs. |
| Common workload/policy/required pins/machine-cache/method differ outside the plan’s explicitly permitted single change | `Refused` for proven mismatch or `Incomplete` if required comparison input is absent | Do not compare or claim causal result; keep COST1 and COST2 outcomes separate. |
| Pair/cohort plan, authorized relation, trusted signer, current revocation/time, or resolver is absent/stale/indeterminate | `EvidenceUnavailable`/`Blocked` | No positive pair assessment. Do not treat unknown status as current/not revoked. |
| Exactly one declared follow-up change is absent, ambiguous, or multiple undeclared changes appear | `Incomplete` if declaration/evidence is absent; `Refused` if evidence proves a forbidden mismatch | No COST2 comparability/pass; baseline COST1 is not rewritten. |
| Valid pair relation is verified but one side reports a failed functional/measurement acceptance | Preserve each side’s authenticated negative decision; pair remains non-positive | Do not collapse a valid `Rejected` verdict into reader `Refused`; no improvement/qualification inference. |

## Explicit pair invariant/refusal matrix · `PQ-17-20-pair-invariants-20261227-02`

The pair relation stays **Proposed / Blocked pending versioned owner decisions**. This matrix makes the minimum checks explicit; it does not approve any source, policy, trust input, numeric freshness period, metric threshold or schema field.

| Invariant/check | Required comparison | Refusal or blocked result when it fails |
|---|---|---|
| **Each side verifies on its own** | Before pairing, verify each immutable side artifact/evidence and its own independent signed receipt against that side’s exact attempt/invocation/claim/challenge, subject, policy, scope, pins, outcome and publication state. Hash the exact retained bytes and bind their IDs/digests to the pair record. | Unknown/missing authority, signer, receipt source or resolver ⇒ `EvidenceUnavailable / Blocked`; invalid signature, digest mismatch, malformed bytes, binding mismatch or replay ⇒ `Refused`. Never let the pair assessor stand in for either side’s signer. |
| **Distinct attempts and role binding** | Require distinct baseline and follow-up attempt IDs and invocation IDs for distinct executions. Bind `role=COST1/baseline` to exactly one side and `role=COST2/followup` to exactly one different side. Preserve each side’s claim, challenge/nonce and Origin/correlation UUID as issued. | Reused attempt/invocation, missing/duplicate role, swapped source side, attempt relabel or receipt reused across sides ⇒ `Refused`; missing side/role ⇒ `Incomplete` when absence is established, otherwise `EvidenceUnavailable`. |
| **Shared cohort/subject/scope/policy** | Both sides bind to one independently approved, versioned cohort/pair plan and the same exact subject tuple, policy/version/requirements, scope digest/profile/operation/target and workload digest. Both must bind to the plan digest, not only to a display cohort name. | Missing plan or unavailable expected context ⇒ `EvidenceUnavailable / Blocked`; proven subject/policy/scope/cohort mismatch ⇒ `Refused`. Do not normalize/omit a differing field. |
| **Machine/cache and common pins** | Verify exact common machine/cache protocol and observed-state requirements, workload, measurement method, deployment/observer/Host/runtime pins and all pins other than the one predeclared change. The plan declares the precise allowed baseline/follow-up before/after pin or value. | Missing observed state/protocol ⇒ `Incomplete`/`Blocked`; proven environment or undeclared pin difference ⇒ `Refused`. `cohortId` or matching labels do not establish equality. |
| **Baseline/follow-up order and samples** | The signed plan names planned order, side roles, ordinal/sample IDs and timing/interval rules before capture. The assessment binds each required sample to its side’s original attempt and receipt; side assignment comes from signed role/plan binding, never list position or PID. | Missing required ordinal/sample ⇒ `Incomplete`; duplicate ordinal, wrong order/role, sample from another attempt or digest change ⇒ `Refused`; unknown timing/freshness source ⇒ `EvidenceUnavailable`. Do not replace a failed/missing run with a later attempt. |
| **Expiry and revocation of source sides and pair assessor** | At assessment time check trusted time against each side’s scope and signer validity, each side verdict/receipt status as required by approved policy, and the pair assessor’s own signer/assessment validity. Recheck after potentially delayed resolution and at later use when owner-approved freshness/lifetime expires. All results share the same approved cohort/common binding. | If any required side, receipt authority, verdict or pair assessor is expired/revoked, clear current pair-positive state and preserve all original bytes/reasons. Confirmed expiry/revocation maps to typed `Expired`/`Revoked` (and no admissible pair); unknown/stale/unavailable status ⇒ `EvidenceUnavailable / Blocked`. Exact max-age, receipt-status scope and revocation supersession remain D4/D5 owner decisions; no pair can extend a child’s validity. |
| **Final result separation** | Pair assessment reports only relation/comparability and declared-change validation. COST1 and COST2 remain distinct outcomes and source evidence sets; a pair record is not an overall PQ verdict. | Pair valid but COST2 fails/missing ⇒ preserve COST1 decision and leave COST2/pair non-positive. No pair result may infer `Passed`, improvement or qualification without the separately versioned final admission rule. |

### COST1 standalone decision boundary

**Proposed:** an independently complete COST1 baseline may be assessed on its own exact single attempt, signed receipt set, approved plan and acceptance rules. Preserve its own baseline outcome. It does not imply a paired result, COST2, causal comparison, cost improvement or overall PQ qualification. COST2 remains `NotRun` until its distinct follow-up attempt and receipts pass their own checks and a pair relation passes. A final verdict that combines the two sides remains blocked until schema owners version an assessment-level relation compatible with the existing same-attempt invariant.

## Complete pair edge-case disposition · `PQ-17-20-pair-edge-cases-20261227-03`

The dispositions below are a **Proposed** reader contract pending versioned owner approval from schema, verifier, COST and trust owners. They do not change the scoped-verdict schema or establish that a pair was collected. `Incomplete` means an established required element is absent; `EvidenceUnavailable` means its existence/trust cannot be established; `Refused` means established invalidity, mismatch, replay or unauthorized binding. An authenticated side `decision=Rejected` remains distinct from reader-level `Refused`.

| Edge case | Pair disposition | COST1 disposition | COST2 disposition | Capability / qualification effect |
|---|---|---|---|---|
| **Missing baseline side** | `Incomplete` when the authoritative plan/resolver establishes no baseline artifact/receipt; otherwise `EvidenceUnavailable / Blocked`. | No baseline accepted; `NotRun` or diagnostic `Incomplete` according to actual artifact state. | `NotRun`/`Incomplete`; cannot stand in for baseline. | No pair pass or qualification. |
| **Missing follow-up side** | `Incomplete` when absence is established, otherwise `EvidenceUnavailable / Blocked`. | A separately complete COST1 baseline may retain its own independent outcome. | `NotRun`/`Incomplete`; never infer follow-up or paired result from COST1. | No COST2, pair success, improvement or overall qualification. |
| **Duplicate side or role** | More than one baseline/follow-up role where contract requires one, both records claim one side, or one artifact is assigned to both roles ⇒ `Refused`. Duplicate source ID/ordinal refuses unless a future versioned cardinality rule explicitly permits it. | Preserve source bytes/outcome; do not silently select a duplicate. | Preserve source bytes/outcome; do not silently select a duplicate. | No pair pass; history remains append-only. |
| **Replay or cross-attempt substitution** | Reused receipt/evidence, reused attempt/invocation across distinct executions, nonce/challenge replay, copied attempt ID, later sample attached to earlier claim or pair reference to different source bytes ⇒ `Refused`. | Only original COST1 tuple and receipt can support baseline. | Only original COST2 tuple and receipt can support follow-up. | No retry/relabel to clear refusal; no qualification. |
| **Expired side, receipt authority or pair assessor** | If trusted time proves any required scope/signer/pair-assessment validity expired, derive `Expired` and clear current pair-positive state. Preserve original bytes and reason. | Preserve historical baseline; an expired required source blocks current paired use. | Preserve historical follow-up; an unexpired side cannot extend the expired side. | No active pair or qualification; any recovery follows versioned owner lifecycle rules. |
| **Revoked side, receipt signer or pair assessor** | Confirmed revocation derives `Revoked` and invalidates current pair admission. Unknown/stale status ⇒ `EvidenceUnavailable / Blocked`. Supersession cannot revive the pair until D5 defines signed supersession/effective-time rules. | Preserve baseline history; no current pair admission if a required baseline trust object is revoked. | Preserve follow-up history; no current pair admission if a required follow-up trust object is revoked. | No pair pass or qualification; never trust pre-revocation cached “not revoked”. |
| **Wrong role or ordering** | Baseline/follow-up role swapped, missing role, pair role not bound to exact source attempt, or actual schedule violates frozen order/ordinal ⇒ `Refused`; absent schedule/ordinal evidence ⇒ `Incomplete` or `EvidenceUnavailable` by source state. | Must be explicitly tagged baseline role under signed plan. | Must be explicitly tagged follow-up role and declared change under signed plan. | No sorting by list position, PID or timestamp guess; no pair pass. |
| **Changed subject, scope, policy, cohort or machine/cache protocol** | Proven mismatch against common equality vector or wrong plan/cohort digest ⇒ `Refused`. Missing field/observation ⇒ `Incomplete`/`Blocked`; unknown expected value/provider ⇒ `EvidenceUnavailable`. | Preserve only an independent result for its own binding. | Preserve only an independent result for its own binding. | No comparison or qualification; only a pre-run versioned owner-approved exact delta may differ. |
| **Undeclared or multiple follow-up deltas** | Proven changed fields outside the single predeclared COST2 change ⇒ `Refused`; missing/ambiguous declaration ⇒ `Incomplete`; unavailable pin/evidence ⇒ `EvidenceUnavailable`. | Baseline may retain its standalone status if otherwise valid. | No paired comparability or COST2 acceptance. | No causal claim, performance improvement inference or overall qualification. |
| **Valid COST1 without COST2** | Pair is not complete; remains `Incomplete`/`NotRun` as appropriate. | May be evaluated separately against its own approved single-attempt plan/evidence/receipt contract; preserve COST1-only outcome. | Remains `NotRun` until its own distinct-attempt evidence and valid pair relation exist. | COST1 alone proves neither COST2, paired comparison, improvement nor overall PQ qualification. |
| **Valid side has authenticated negative decision** | Preserve side’s signed `decision=Rejected`; pair is non-positive and must not relabel it as reader `Refused` unless the pair itself has an invalidity. | Keep authenticated baseline negative decision. | Keep authenticated follow-up negative decision. | No positive pair/qualification; no replacement run to erase outcome. |
| **Resolver, trusted time/revocation or signer authority unavailable** | `EvidenceUnavailable / Blocked`; do not infer missing-vs-present, current-vs-revoked or authorized. | No new accepted baseline decision from unresolved evidence. | No accepted follow-up or pair decision. | Capability stays Off; no positive result. |

**Equality and permitted delta rule:** baseline/follow-up must share the exact preapproved cohort plan, subject tuple, scope, policy/version/requirements, workload, functional acceptance contract, measurement method, machine/cache protocol and all unaffected pins. The plan names the one permitted COST2 delta and its expected before/after identity before collection. If the owner’s COST contract cannot keep scope/policy/machine conditions equal for that delta, schema owners must version an explicit exception first; otherwise mismatch is `Refused`. Pair/cohort IDs never replace either attempt tuple.

**Independent COST1 rule:** when COST1 is complete and independently reviewable but COST2 is missing, preserve only a COST1-specific outcome if an authorized standalone assessment path exists. Pair and COST2 remain `NotRun`/`Incomplete`; no COST1 state propagates into COST2 or final qualification. If the current schema has no approved single-side COST1 assessment form, COST1 itself remains `Proposed / Blocked` while retaining evidence for later review.

**Owner/version gate:** this table becomes authoritative only after versioned decisions define the assessment-level relation and status projection (schema/verifier), side/equality/change/order/cardinality contract (COST/Deployment), receipt and expected-context custody (Host/Core/HB/Publishing), signer/revocation/freshness and supersession (trust/CA), and final COST1/COST2 presentation/admission (Studio reader). Until then pair state is `Proposed / Blocked`, COST1 `NotRun`, COST2 `NotRun`; no schema edit, measurement or verdict is made.

## Owner/version decisions before any integration

1. **Schema owner + independent verifier:** choose whether pair assessment is (a) a separate signed assessment outside the current one-attempt verdict, or (b) a versioned assessment-level relation that the final verdict may reference while preserving distinct child attempts. Define exact canonical fields, signer/framing and lifecycle; no implicit exception to same-attempt binding.
2. **COST measurement owner + Deployment:** freeze pair plan/cohort identity, allowed common-equality fields, exact one-change declaration, machine/cache/workload comparability, side ordering and missing/failed sample handling. No numeric run count, bounds, analysis threshold or accepted causal claim is set here.
3. **Core/HB + Studio caller/Host:** define independently sourced side-to-attempt/invocation/claim/challenge/correlation mapping, immutable raw evidence and bounded receipt publication/resolution for each side; preserve existing original UUIDs and side-specific attempt IDs.
4. **Publishing + independent signer/verifier:** define pair assessment identity, authority/role binding, signature and revocation/freshness, exact digest coverage of both sides and pair plan, and append-only retention/recovery.
5. **Studio/reader owner:** only after 1–4 are versioned, map pair diagnostics to separate COST1/COST2 row states and the final admission contract. No implementation or capability activation is authorized by this proposal.

Until these decisions are approved and external inputs exist, pair relation remains `Proposed / Blocked`, COST1 `NotRun`, COST2 `NotRun`. No assessment artifact is issued.

The pair/refusal rules above are themselves `Proposed`, not accepted policy. Versioned owner approval must define the exact pair contract and reason mapping before an implementation or outcome can claim these rules are authoritative.

## Evidence, blockers and next pool

Evidence links: [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [phase 06](06-verdict.md), [verdict review](../archive/QualificationTrustPlan/PQ-17-20-verdict-review.md), [COST intake](PQ-COST-intake.md), [COST next-pool review](../archive/QualificationTrustPlan/PQ-COST-next-pool-review.md), [COST correlation handoff](PQ-COST-correlation-handoff.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).

Current blockers: no approved pinned workload/cohort/pair plan, distinct side attempt receipts and durable resolver/sink; no approved provider/context, independent signer/role/key or revocation input; no schema-level relation allowing a two-attempt COST pair to contribute to the existing one-attempt verdict without a versioned decision. COST1/COST2 measurements and verdict outcomes remain `NotRun`.

Next pool: schema and independent verifier choose the assessment-level relation and exact common-binding contract; COST/Deployment freeze the pair plan; Host/Core/HB/Studio supply the approved per-side receipt/custody contract; then run a static reader crosswalk against that version. No tests, restore, build or runtime until separately authorized; capability stays Off.
