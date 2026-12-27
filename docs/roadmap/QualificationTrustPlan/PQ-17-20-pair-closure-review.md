# PQ-17/20 paired assessment closure review · 2026-12-27

- **ID:** `PQ-17-20-pair-closure-review-20261227-01`
- **Owner:** Independent verifier + COST measurement owner + schema/publishing owners; Core/HB supplies per-attempt evidence, Deployment owns approved cohort and environment inputs.
- **Status:** pair relation `Proposed / Blocked`; schema issuance/integration `Blocked / EvidenceUnavailable`; COST1 `NotRun`; COST2 `NotRun`; pair assessment `NotRun`.
- **Observed revisions:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core contains parallel tracked/untracked edits, preserved. HB tree reported clean; scoped Studio Integration/ToolProviders status clean at observation. Shared trees can change.
- **Limits:** document-only consistency review. No schema edit, measurement, approval, receipt, pair artifact, verdict or qualification. No tests/restore/build/runtime; no WinUI or dependency graph.

## Exact inputs and commands

Read the current [QualificationTrustPlan queue](README.md), [attempt-pair proposal](PQ-17-20-attempt-pair-proposal.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [verdict completeness review](PQ-17-20-verdict-review.md), [phase 06](06-verdict.md), [COST intake](PQ-COST-intake.md), [COST next-pool review](PQ-COST-next-pool-review.md), [COST correlation handoff](PQ-COST-correlation-handoff.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

Read-only commands: `git rev-parse HEAD`, `git status --short`, `Get-Content` for named docs/handoff tails and scoped `rg` for pair/cohort/attempt/scope/receipt/outcome fields. Observed Core, Studio and HB HEADs are listed above. Core has parallel work; no changes were reverted. No `dotnet`, test, restore, measurement or runtime command ran. This review does not inspect source/runtime behavior or establish live evidence.

## Pair-identity closure check

| Invariant | Proposal coverage | Closure result / required gate |
|---|---|---|
| Distinct attempts and original signed side evidence | Pair proposal has baseline and follow-up subrecords with their own attempt/invocation/claim/challenge/correlation, artifact/evidence/receipt IDs and digests; requires distinct attempt and invocation IDs. | Sufficient as a proposal invariant. Require both side IDs to be independently verified from original signed bytes before pair assessment; never rewrite or copy an attempt ID. |
| Same cohort and common subject | `cohortId`, `pairPlanDigest` and common subject/candidate/manifest/snapshot/input digests are proposed. | Owner plan must freeze cohort membership and common subject tuple before capture. Side receipts must independently bind that plan and common tuple; cohort ID alone is not proof or authority. |
| Policy and scope equality | Common binding names policy, requirements and scope digests. | Require exact equality of policy/version/requirements and scope/profile/operation/target for both sides by default. If any scope field must differ, the verifier plan must predeclare that exact allowed delta and a schema owner must version the exception; otherwise refuse pair. No post-result exception. |
| Machine/cache protocol and pins | Pair proposal names runtime/tool/deployment pins and environment/machine/cache plan digests. | COST intake says workload, runtime, policy, machine and cache conditions match except the single declared change. Freeze an equality vector: all environment/machine/cache protocol and all unaffected pins equal; the sole changed pin/value is named in the pair plan with before/after digests. Do not compare display labels or infer equality from omission. |
| Explicit side roles and ordering | `role=COST1` baseline and `role=COST2` follow-up; plan contains intended change. | Require exactly one baseline role and one follow-up role per pair assessment, each bound to the side’s distinct attempt. Pair plan fixes side/order and planned sample ordinals before runs; signed side timestamps/outcomes and attempt links must match the declared order. Reordered, duplicate-role or missing ordinal input is not repaired by list order. |
| Exact relation / no flattening | Pair record covers both side refs and common binding under its own signature. | Assessment signature must bind pair/plan IDs and versions, role-to-side mapping, exact source verdict/evidence/receipt IDs+digests, both attempt tuples, common equality vector and declared change. Source receipts remain intact; pair digest is not a replacement receipt. |
| No substitution, duplicate or replay | Proposal prohibits ID reuse, source receipt reuse, cross-subject/policy/scope join and attempt rewriting. | Require unique `pairAssessmentId`, one side per role, unique side attempt/invocation, no cross-side reuse of evidence/receipt IDs unless a versioned resolver rule explicitly permits it, and replay checks across pair IDs/cohorts. Reusing an old receipt under a fresh cohort or swapping sides is `Refused`. Duplicate source IDs/ordinal or changed bytes refuse; missing side remains incomplete/unavailable. |
| Per-attempt independent receipts | Proposal verifies each receipt against its own complete attempt tuple before pairing. | Each side must have its own independently signed exact-byte evidence/receipt set and approved source/role, digest, scope/policy/subject and freshness/revocation checks. Pair assessor does not substitute for side receipt authority. Missing/unknown source or resolver is `EvidenceUnavailable`; verified mismatch/replay is `Refused`. |

## Equality vector and the one-change rule

**Proposed common-equality vector:** `subjectDigest`, `candidateDigest`, `manifestDigest`, `snapshotDigest`, `inputDigest`, policy digest/version/requirements digest, scope digest/profile/operation/target, workload/request digest, measurement method/units, deployment/observer/host pins, runtime/environment, machine and cache protocol/state requirements, and functional output acceptance contract. Actual machine/cache observations must satisfy the frozen protocol; a common plan digest by itself does not prove equal observed state.

**Proposed single-difference vector:** the pair plan names one causal change ID and its baseline/follow-up values/digests before execution. Only those fields may differ; every other field in the approved equality vector must match. The plan must say whether the changed field is source revision, selected binary/tool, or another approved factor. Do not silently classify a runtime, policy, machine or cache change as the one causal difference when the frozen COST contract requires those conditions equal. COST/Deployment owner must approve the exact allowed change class.

Attempt-local fields stay different: attemptId, invocationId, claimId, challenge/nonce, Origin/correlation UUID, sample ordinal/time, outcome and immutable source IDs/digests. Pair/cohort IDs link the relation only; they never replace any attempt-local field. Both side attempts and invocations must be distinct for distinct executions. Their signed receipts are verified separately before the pair relation.

## Ordering, duplicate/replay and failure mapping

| Condition | Reader/assessment outcome | COST1/COST2 handling |
|---|---|---|
| Both sources verify, plan order is satisfied, exact common fields match and exactly one declared follow-up change is evidenced | Pair relation may be assessed under its approved contract; this alone is not an overall PQ-20 Passed verdict. | Keep baseline and follow-up row decisions separate; comparability can be reported separately from cost direction/threshold. |
| Baseline or follow-up side/evidence is genuinely absent | `Incomplete`; if provider/resolver cannot establish presence or absence, `EvidenceUnavailable / Blocked`. | Do not fabricate a side. Missing COST2 never changes an independently assessed COST1 result; no pair result. |
| Same attempt/invocation reused across different executions, roles swapped, duplicate side/ordinal, receipt reused/replayed, bytes/digest changed, wrong binding or proven unapproved difference | `Refused` for established invalidity/replay/mismatch. | Preserve source bytes and each side’s history; no row substitution or retry to manufacture a pair. |
| Required source, trusted signer, current time/revocation, pair plan or resolver is stale/unknown/unavailable | `EvidenceUnavailable / Blocked`. | Neither side gets a positive pair inference; preserve any already independently established single-side outcome. |
| Side run is cancelled, failed, refused or unknown | Preserve that side’s signed/observed typed outcome; do not convert it to missing success or replace with another attempt. | COST1 may retain its own failure/unknown; COST2 independently retains its own. Pair is non-positive/Incomplete or Refused as D7 contract determines. |
| A valid signed side verdict has `decision=Rejected` | Preserve authenticated negative decision, distinct from reader-level `Refused`. | Pair remains non-positive; do not reinterpret a failed baseline or follow-up as causal improvement. |

Pair serialization must not reorder sides to make a run appear eligible: explicit roles and plan order govern. If run order is randomized/predeclared by the plan, the relation preserves that declared schedule and actual timestamps, rather than assuming baseline must always run first. The exact schedule/ordinal rules are frozen by the COST owner before capture.

## Can COST1 be assessed separately?

**Proposed answer: yes, as a single-attempt baseline assessment only.** A complete COST1 baseline may be independently evaluated against its own approved workload, policy/scope, pins, raw samples, method, machine/cache protocol and signed same-attempt receipts without COST2. That outcome is only COST1 baseline completeness/acceptance; it does not assert follow-up comparability, improvement, pair closure or overall qualification. COST2 remains `NotRun`/`Incomplete` until its own distinct-attempt evidence exists and a valid pair relation binds it to the baseline.

This separate evaluation must still satisfy the current one-attempt evidence rule for the COST1 assessment. Whether its result can be embedded in the final PQ-17/20 verdict is an owner/schema decision: the final verdict’s ordinary evidence array currently enforces one attempt, so a separate attempt-scoped COST1 assessment cannot be joined with a different-attempt COST2 assessment there without a versioned pair relation. Do not use the pair proposal to retroactively promote COST1 or final verdict status.

## Minimally necessary versioned owner decisions

1. **Schema + independent verifier:** select separate signed pair assessment vs versioned pair relation referenced by a final verdict; define canonical signed fields and how final verdict consumes it without weakening ordinary same-attempt checks.
2. **COST + Deployment:** freeze common equality vector, machine/cache protocol, exact single-change class, predeclared order/ordinal and missing/failed sample rules. Keep numeric caps/thresholds out until separately owned and approved.
3. **Evidence/Host/Core/HB + Publishing:** define immutable side receipt set/cardinality, source roles, exact-byte resolution, side tuple mapping and replay/duplicate policy; preserve separate attempt IDs and original Origin UUIDs.
4. **Independent signer/verifier:** define pair assessor identity/role/key, signature coverage, freshness/revocation and authority to attest the relation.
5. **Studio reader owner:** define typed diagnostic/admission outcomes and separate COST1/COST2 UI row mapping only after 1–4 have IDs/versions.

Each decision remains `Proposed / Blocked` until owner, authority, contract version, fields, refusal mapping and compatibility rule are recorded. No decision or external input is approved by this review.

## Evidence, status and next pool

Evidence: [pair proposal](PQ-17-20-attempt-pair-proposal.md), [schema](PQ-17-20-scoped-verdict-schema.md), [verdict review](PQ-17-20-verdict-review.md), [COST intake](PQ-COST-intake.md), [COST next-pool review](PQ-COST-next-pool-review.md), [COST correlation handoff](PQ-COST-correlation-handoff.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).

Current result: closure `Proposed / Blocked`; COST1 `NotRun`; COST2 `NotRun`; pair assessment `NotRun`; no live receipts/provider/cohort evidence. Blockers are the versioned pair relation, equality/change plan, per-side receipt/custody and replay semantics, assessor role/trust, and final-verdict integration decision. Next pool: schema/verifier owners choose assessment-level encoding; COST/Deployment freeze equality and one-change plan; Host/Core/HB/Studio agree per-side exact signed receipts and sink; then statically review a concrete versioned contract. Tests, restore, build, measurement and runtime remain NotRun; no WinUI/graph accessed.
