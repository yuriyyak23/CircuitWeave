# COST1 consumer scope behavior matrix cross-review · 2026-12-27

- **ID:** `PQ-COST1-consumer-scope-matrix-review-20261227-01`
- **Owner:** Core/HB + Deployment own baseline expected context and evidence; Publishing owns immutable receipt/resolver; trust governance owns roles/time/revocation; Studio reader/UI owns consumer scope/type behavior; PQ schema/profile owner owns any future cross-reference.
- **Status:** review `Proposed / Blocked`; COST1 `NotRun`; COST2 `NotRun`; no consumer behavior, reader, cache, measurement or verdict executed.
- **Revisions observed:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core local changes preserved; HB `src` and scoped Studio Integration/ToolProviders status clean at check.
- **Limits:** document-only cross-review. No schema/source/handoff change, policy approval or evidence created. No tests, build, restore, runtime, cache, reader or measurement run. No WinUI or dependency graph accessed.

## Exact inputs and commands

Read current [QualificationTrustPlan queue](README.md), [consumer scope behavior matrix](PQ-COST1-consumer-scope-behavior-matrix.md), [D1–D7 owner template](PQ-COST1-owner-decision-template.md), [owner template v2 review](PQ-COST1-owner-template-v2-review.md), [non-projection contract](PQ-COST1-nonprojection-contract.md), [contract adversarial review](PQ-COST1-contract-adversarial-review.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

Read-only commands/outcomes: `git rev-parse HEAD`, `git status --short`, scoped `git status --short -- src`, `Get-Content` of named docs/handoff tails and scoped `rg` for exact context, scope, type/version, cache, invalidation/recheck, status and projection. Actual Core HEAD matches the expected revision above; unrelated local work preserved. No build/test/restore/runtime/measurement/cache/reader command ran. This review is textual only; no consumer API or UI behavior was exercised.

## Cross-review result

The matrix is consistent with D7 and the non-projection contract: it requires a standalone type/version, exact artifact bytes, one baseline attempt, subject/policy/scope, evidence membership, receipt and role authority; it separates a valid same-scope baseline display from refusal cases; and it prohibits conversion to PQ status. No concrete contradictory field mapping was found. All paths remain Proposed because the owner inputs, trusted sources and consumer implementation evidence are absent.

## Invariant-by-invariant review

| Invariant | Matrix coverage | Cross-review finding | Residual owner input / fail-closed boundary |
|---|---|---|---|
| **Exact context propagation** | Context groups cover type/version/profile, artifact bytes, baseline attempt, original correlation, subject, policy, canonical scope, provider/units/method/limitations, evidence IDs/ordinals, receipt members, roles, keys, trust epoch and cache context. | Good field inventory. It must not be mistaken for an actual propagated tuple; there is no provider, ExpectedContext, pin set, signed sample or receipt in reviewed inputs. The cache tuple and receipt must bind the same canonical subject/policy/scope/attempt values, not independently supplied display values. | Host supplies independently issued ExpectedContext and lifetime; Deployment supplies approved expected/applied pins; Core/HB + Studio preserve original correlation; Publishing supplies exact receipt members. Missing authority/source => `EvidenceUnavailable`/`Blocked`; known tuple mismatch => `Refused`. |
| **Accepted same-scope display** | Positive display only after all trust/evidence gates, with provider/scope, baseline role, units, method/version, validity and limitations adjacent to values. | Correctly blocks a verified signature from being treated as sufficient to support a broader display claim. Scope display evidence is not present and UI behavior is not executed. | COST owner approves metric meaning/scope sufficiency; observer and provider attest coverage; Studio verifies consumer contract. Missing known signed field => `Incomplete`; unavailable scope/provider => `EvidenceUnavailable`/`Blocked`; consumer unable to keep scope attached => suppress positive/numeric output. |
| **Cross-scope/type coercion** | Unknown/mismatched type/version and scope are refusal paths; no parsing as PQ v1 defaults; no `Passed` conversion. | Consistent with D7. Matrix should preserve distinction between unavailable contract registry and a contradictory unsupported claim; it does. No implicit COST1 row mapping exists in PQ v1. | Contract/schema owners version media type, namespace and cross-reference rules. Conflict/unsupported claim => `Refused`; approved contract unavailable => `EvidenceUnavailable`/`Blocked`; no PQ row/decision mutation. |
| **Cache identity** | Requires exact artifact digest+length, media/version/profile, assessment ID, attempt tuple, subject/policy/scope, baseline/cohort, evidence/receipt sets, roles/keys, limits and trust epoch. | Correctly rejects partial-key cache hits. Canonical encoding/order and digest domain are not defined by the matrix or v1 schema. | D1 owner approves exact canonical key and vectors. Until then positive cache use disabled; alias, collision or tuple mismatch => `Refused`. |
| **Invalidation and recheck** | Lists contract/context/evidence/receipt/role/key/scope/attempt/revocation/freshness/source changes, supersession, terminal state; requires pre-display recheck and stale positives never reused. | Broad invalidation coverage is sound, but it does not set max-age, trusted time, event ordering, revocation epoch monotonicity or resolver outage semantics. Those choices are correctly left unapproved. | D2/D3 owners provide approved max-age, trusted-time source, revocation/supersession protocol and epoch. Confirmed terminal event invalidates before display; if freshness cannot be established => `EvidenceUnavailable`/`Blocked`; confirmed expiry/revoke => `Expired`/`Revoked`. |
| **Status isolation** | Distinct standalone type; no mapping to PQ `decision`, row status or G1–G5/COST2; `NotRun` and reader outcomes differentiated. | Consistent. Cross-reference remains blocked because PQ v1 lacks standalone applicability/exclusion and mapping/cardinality. | D4 owner versions standalone state machine and terminal precedence; PQ schema owner separately versions any mapping. Missing status/unknown enum/contradiction => `Refused`; known missing evidence => `Incomplete`; absent external source => `EvidenceUnavailable`/`Blocked`. |
| **Evidence/cardinality closure** | Requires exact IDs, ordinals, members and approved cardinality; distinguishes missing, unavailable and conflicting sets. | Consistent with D5. Actual requirement IDs/counts/bounds and whether one receipt may cover many members are unresolved. | COST/Deployment, Core/HB, Publishing and verifier approve D5 relation and raw bounds. Missing known member => `Incomplete`; resolver unavailable => `EvidenceUnavailable`; duplicate, replay or member-set mismatch => `Refused`. |

## Adversarial case walkthrough

1. **Cross-scope data under matching subject digest:** the matrix compares canonical scope and receipt to expected context; a digest alone is insufficient. Refuse a known scope mismatch and suppress positive display if scope is absent.
2. **Standalone type/version relabeled as PQ v1:** exact media type/profile check occurs before evidence admission; no fallback. Contradictory or unsupported label refuses; unavailable approved contract blocks.
3. **Mixed-attempt aggregate with valid individual receipts:** one original attempt is required across plan, samples and receipts. Any member from another attempt refuses; a later run cannot repair the baseline.
4. **COST1 standalone `Complete` copied to overall PQ `Passed`:** status namespaces are separate; reject conversion and leave PQ rows to the PQ evaluator. COST2 absence cannot be inferred as exclusion or pair completion.
5. **Stale positive cache after verifier/policy/revocation change:** key binds those values, and fresh trust/revocation recheck precedes display. Invalidate; unavailable trust state blocks; confirmed revoke/expiry becomes typed terminal state.
6. **Missing sample but consumer renders summary:** known planned ordinal missing is `Incomplete`; no zero-fill, drop or substitute; no positive numeric output.
7. **Correct evidence but scope caveat hidden by consumer:** display gate requires adjacent scope and limitations; if consumer cannot preserve them, suppress positive/numeric result.

These are expected textual behaviors only; no case was executed.

## Residual owner inputs

- **D1:** canonical cache-key encoding/order/digest domain and vectors.
- **D2:** trusted-time source, approved max age, uncertainty/equality and recheck boundaries.
- **D3:** revocation/supersession feed, epoch, ordering, outage/fork semantics and invalidation events.
- **D4:** standalone status vocabulary, `NotRun` placement and terminal/unavailable precedence.
- **D5:** versioned requirement IDs, exact evidence/sample/receipt cardinality and raw bounds.
- **D6:** Publisher/verifier/signer identities, role authority, key/framing and separation policy.
- **D7:** signed type/scope/limitations fields, consumer result/display contract, exact scope-preservation evidence and refusal on inability to display.
- **External tuple:** independent ExpectedContext, approved pins, original correlation path, durable exact-byte evidence/receipt source, provider and observer coverage. None are present/approved here.

## Status and next pool

Review result is `Proposed / Blocked`; COST1/COST2 `NotRun`. The matrix is textually consistent with D7 and the contract, but cannot establish a valid result, an actual cache key, a runtime recheck or consumer display. Next pool: owners provide versioned D1–D7 and external tuple artifacts; independent verifier reviews their cross-field binding; Studio reader/UI owner reviews against exact approved versions. Only then consider reader-first validation. No cache, reader or measurement run before blockers and separate authorization are resolved.

Evidence: [consumer scope matrix](PQ-COST1-consumer-scope-behavior-matrix.md), [D1–D7 owner template](PQ-COST1-owner-decision-template.md), [owner template v2 review](PQ-COST1-owner-template-v2-review.md), [non-projection contract](PQ-COST1-nonprojection-contract.md), [contract adversarial review](PQ-COST1-contract-adversarial-review.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). No shared files edited; no WinUI graph accessed.
