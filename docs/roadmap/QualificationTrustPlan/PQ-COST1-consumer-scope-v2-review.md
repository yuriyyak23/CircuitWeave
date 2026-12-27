# COST1 consumer scope behavior matrix post-update review · 2026-12-27

- **ID:** `PQ-COST1-consumer-scope-v2-review-20261227-01`
- **Owner:** Core/HB + Deployment own baseline context/evidence and approved pins; Publishing owns receipt/resolver; trust governance owns signer/verifier validity; Studio reader/UI owns consumer scope/type behavior; PQ schema/profile owner owns any future cross-reference.
- **Status:** review `Proposed / Blocked`; COST1 `NotRun`; COST2 `NotRun`; no consumer behavior, reader/cache execution, measurement or verdict.
- **Revisions observed:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core local parallel changes preserved; HB `src` and scoped Studio Integration/ToolProviders status clean at check.
- **Limits:** document-only post-update review. No schema/source/handoff change, policy approval or evidence created. No tests, build, restore, runtime, cache, reader or measurement run. No WinUI or dependency graph accessed.

## Exact inputs and commands

Read current [QualificationTrustPlan queue](README.md), [consumer scope behavior matrix](PQ-COST1-consumer-scope-behavior-matrix.md), [D1–D7 owner template](PQ-COST1-owner-decision-template.md), [owner template v2 review](PQ-COST1-owner-template-v2-review.md), [non-projection contract](PQ-COST1-nonprojection-contract.md), [contract adversarial review](PQ-COST1-contract-adversarial-review.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

Read-only commands/outcomes: `git rev-parse HEAD`, `git status --short`, scoped `git status --short -- src`, `Get-Content` of named docs/handoff tails and scoped `rg` for same-scope tuple, display states, type coercion, cache identity/invalidation, recheck and PQ status. Actual Core HEAD matches the expected revision above; unrelated local work preserved. No build/test/restore/runtime/measurement/cache/reader command ran. This is textual review only.

## Explicit same-scope acceptance tuple

The matrix lists the tuple groups, and the contract supplies corresponding pre-display gates. For an accepted same-scope display, every group must resolve to one versioned standalone contract and one original baseline attempt:

`mediaType/schemaVersion/profileId+version+digest + exact artifact bytes/length/digest + assessmentId + baseline plan/workload/cohort side + ExpectedContext(attemptId, invocationId, claimId, challenge when required, Origin correlation) + full subject + policy/requirements digest + canonical scope digest + provider boundary/units/method/limitations + ordered requirement/evidence/sample IDs/digests/lengths/cardinality + exact receipt ID/digest/member set + applied/expected pins + authorized publisher/verifier/signer roles/key IDs + limits digest + current trusted-time/revocation/resolver epoch`.

The matrix's context groups cover this tuple consistently; it does not claim that these fields exist in a live message or that Studio propagates them. Two cautions remain:

- Independent ExpectedContext/pins and actual receipt member binding are required inputs, not values to be inferred from envelope fields or cache key. All evidence, receipts, cache identity and display fields must compare to the same authority-sourced tuple.
- The exact canonical tuple encoding and approved member cardinality remain D1/D5 decisions. Until they are versioned, the tuple is a review checklist only and no `Complete` display or positive cache hit is available.

## Display statuses and boundaries

| State represented in the matrix/contract | Post-update review result | Required consumer behavior |
|---|---|---|
| **NotRun** | Correctly treated as no evaluation/artifact, not a fallback. | Show only `NotRun/no assessment`; never cache as valid or map to row status. |
| **Complete** (standalone proposed term) | Correctly limited to all required evidence gates for one baseline attempt/scope; no implication of favorable performance. | Same-scope “COST1 baseline evidence complete” only after fresh full checks, with provider/scope, baseline role, units, method/version, validity and limitations adjacent to values. Never `Passed`/qualified. |
| **Incomplete** | Known required sample/field/coverage absence is distinct from external unavailability. | Show exact missing IDs; no zero fill, dropping or attempt substitution; suppress positive summary. |
| **EvidenceUnavailable** | External context/provider/time/revocation/receipt/contract source unavailable is distinct from known missing evidence. | Name blocker, suppress positive output and do not cache successful state. |
| **Blocked** | Unsatisfied owner/contract/admission gate is not accepted. | Non-positive status plus named blocker; no success badge. |
| **Refused** | Malformed, contradictory, mismatched, replayed or unauthorized content is a refusal, not an ordinary incomplete state. | Preserve exact bytes/reason; invalidate prior positive cache; do not downgrade. |
| **Expired / Revoked** | Current validity loss is separated from historical bytes/result. | Recheck before display, invalidate current positive cache and show typed terminal status; preserve history as historical only. |
| **Cancelled** | Bound to original attempt; no replacement-side repair. | Preserve cancellation and attempt history; a later run is a new assessment. |

Residual: exact outcome precedence (e.g. simultaneous cancellation and revocation, or stale revocation source outage with expired receipt) remains D4/D2/D3 owner input. Matrix does not choose an ordering. Until versioned, no positive result can be shown if those facts conflict.

## Cross-scope/type coercion

The matrix is explicit that unknown/conflicting media type, schema version, contract/profile or namespace does not fall back to PQ v1; type mismatch refuses or blocks according to whether the claim conflicts or the approved registry is unavailable. It binds scope/provider/units/method/limitations to evidence and receipt, refuses attempt/scope joins that differ, and suppresses positive/numeric output if the consumer cannot display the supported scope. It prohibits conversion of standalone `Complete`/`Passed` into PQ overall `Passed`, G1–G5, COST2, pair or improvement.

This is consistent with D7 and the contract. The consumer behavior is not implemented or independently evidenced, and PQ v1 has no standalone applicability/exclusion schema. Therefore “same-scope acceptance” is only a Proposed future reader condition, not current `ReaderReady`, `Integrated`, or a COST verdict.

## Cache-key propagation, invalidation and recheck

The matrix requires exact artifact digest/length, type/version/profile, assessment, attempt tuple, subject/policy/scope, baseline/cohort, evidence/receipt members, roles/keys, limits and trust epoch. It says partial-key hits are misses and invalidation is required for changes to artifact/evidence/receipt/subject/policy/verifier/role/key/scope/attempt/context/lease/contract/applicability/revocation/freshness/source, expiry, revocation, supersession or refusal. Positive use is rechecked against current contract/applicability, ExpectedContext/lease when required, evidence bytes, resolver, trusted time and revocation.

Cross-review finds no textual contradiction. Remaining requirements:

- exact key serialization, order, digest domain and tests/vectors from D1;
- approved max-age, trusted time and recheck boundary from D2;
- authenticated revocation/supersession epoch and outage/fork semantics from D3;
- receipt membership/cardinality and raw limits from D5;
- role-authorized verifier/source/key status from D6;
- Studio evidence that these exact context fields remain attached through cache/API/display from D7.

Until those inputs exist, positive cache use and positive display remain disabled. A stale/changed tuple must not receive the old result even if the `assessmentId` is unchanged.

## Residual owner inputs and status

- **D1:** canonical cache-key encoding and collision/identity test-vector contract.
- **D2:** trusted time, max-age, uncertainty and per-display/reuse freshness boundary.
- **D3:** revocation/supersession source, epoch/order and outage semantics.
- **D4:** standalone status vocabulary and simultaneous terminal/unavailable precedence.
- **D5:** versioned requirement IDs, evidence/sample/receipt cardinality and raw bounds.
- **D6:** publisher/verifier/signer role/key authority and separation.
- **D7:** consumer contract and reviewable evidence for exact type/scope/limitations preservation, no PQ coercion and cache/recheck enforcement.
- **External context:** independent ExpectedContext, approved pins, original correlation propagation, provider/observer coverage and exact durable receipt source.

Current review is `Proposed / Blocked`; all owner inputs are absent, COST1/COST2 `NotRun`. No valid independently scoped COST1 result, cache entry, same-scope UI display, PQ row status or verdict is evidenced.

Next pool: owners version D1–D7 and provide the exact external context/receipt tuple; the independent verifier checks field and status precedence; Studio reviews propagation/display against those versions. Only then consider static reader review. No cache/reader/measurement run before external blockers and separate authorization are resolved.

Evidence: [consumer scope matrix](PQ-COST1-consumer-scope-behavior-matrix.md), [D1–D7 owner template](PQ-COST1-owner-decision-template.md), [owner template v2 review](PQ-COST1-owner-template-v2-review.md), [non-projection contract](PQ-COST1-nonprojection-contract.md), [contract adversarial review](PQ-COST1-contract-adversarial-review.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). No shared files edited; no WinUI graph accessed.
