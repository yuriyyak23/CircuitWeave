# Proposed COST1 consumer scope/type behavior matrix · 2026-12-27

- **ID:** `PQ-COST1-consumer-scope-behavior-matrix-20261227-01`
- **Owner:** Core/HB + Deployment own baseline evidence and expected context; Publishing owns immutable receipt/resolver; trust governance owns signer/verifier validity; Studio reader/UI owns consumer type/scope handling. All behavior below is Proposed pending owner decisions.
- **Status:** `Proposed / Blocked`; COST1 `NotRun`; COST2 `NotRun`; no runtime, reader, cache, measurement or verdict.
- **Revisions observed:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core local work preserved; HB `src` and scoped Studio Integration/ToolProviders status clean at check.
- **Limits:** document-only matrix. No schema/source/handoff change, policy approval or evidence created. No tests, build, restore, runtime, cache or reader execution. No WinUI or dependency graph accessed.

## Exact inputs and commands

Read current [QualificationTrustPlan queue](README.md), [owner template v2 review](../archive/QualificationTrustPlan/PQ-COST1-owner-template-v2-review.md), [owner decision template with D7](PQ-COST1-owner-decision-template.md), [non-projection contract](PQ-COST1-nonprojection-contract.md), [contract adversarial review](../archive/QualificationTrustPlan/PQ-COST1-contract-adversarial-review.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

Read-only commands/outcomes: `git rev-parse HEAD`, `git status --short`, scoped `git status --short -- src`, `Get-Content` of named docs/handoff tails and scoped `rg` for D7, scope, type/version, cache, invalidation/recheck, status and projection. Actual Core HEAD matches the expected revision above; unrelated changes were preserved. No build/test/restore/runtime/measurement/cache/reader command ran. This matrix is a proposal, not observed consumer behavior.

## Exact input context for a possible consumer

No instance is admitted until a separately versioned standalone contract and all owner decisions exist. The proposed consumer input is an immutable byte artifact plus exact context, not a row label or display string:

| Context group | Required proposed input | Same-scope acceptance condition |
|---|---|---|
| **Type/version/contract** | Exact media type, schema version, contract/profile ID + version + digest, decision namespace, canonical-byte/signature framing reference. | Exact approved version resolves; no fallback, alias or “latest” selection; signed bytes cover purpose, baseline side, scope, limitations and disposition. |
| **Artifact identity** | Original envelope bytes, byte length, digest, assessment ID and immutable storage reference. | Resolved bytes match exact declared length/digest; no mutation or ambiguous duplicate object. |
| **Baseline attempt** | Baseline role, approved plan/workload/cohort binding, original Origin correlation, one `attemptId`/`invocationId`/`claimId` and challenge when required. | Every plan, sample, observer item and receipt joins one independent ExpectedContext and this original attempt. Cohort label never serves as attempt identity. |
| **Subject, policy and scope** | Complete subject tuple/digest; policy/version and requirements digest; canonical scope digest; named provider, process/source boundary, intervals, units, method/version and limitations. | Envelope, each evidence item and receipt agree exactly; displayed values stay attached to same provider/scope and baseline role. |
| **Evidence set** | Versioned requirement IDs and applicable set; exact ordered evidence IDs, digest/length, sample ordinals/outcomes, requirement membership and approved cardinality. | Every required member resolves with no missing, duplicate, extra or cross-attempt item; raw and aggregate bounds come from the COST1 contract. |
| **Receipt and authority** | Publisher/resolver identity, exact receipt ID/digest/member set, verifier and signer identities/roles/key IDs, freshness and revocation data. | Authorized roles and valid signatures bind exact bytes, all members, same attempt/subject/policy/scope/pins and current validity. A transport ACK is insufficient. |
| **Cache context** | Canonical cache identity over artifact digest/length, type/version/profile, attempt, subject, policy, canonical scope, evidence/receipt set, authorized role/key identities, limits and trust/resolver epoch. | Cache key is generated only by the approved canonicalization and fully matches current reader inputs. If encoding or any tuple field is unspecified, positive cache use is disabled. |

All field values and numeric bounds are currently absent. This is a requirements inventory, not an actual envelope, accepted context or approved scope.

## Consumer behavior matrix

| Input/result case | Required result | Display/cache behavior | Status boundary |
|---|---|---|---|
| **All type, context, evidence, receipt, authority, freshness and same-scope checks pass** | Future standalone verifier may return owner-defined baseline-only `Complete` for one attempt and exact provider scope. | May show “COST1 baseline evidence complete” with exact provider/scope, baseline role, units, method/version, validity and limitations adjacent to any numeric values. Cache is only a memoized result and must be fresh-rechecked before positive use. | `Complete` is standalone evidence completeness, not PQ `Passed`, target success or qualification. COST2 remains independent. |
| **Unknown/missing/conflicting type, version, contract or decision namespace** | Refuse conflicting/unsupported claims; block if the approved contract registry/source is unavailable. Never parse under PQ v1 defaults. | Suppress all positive/numeric output; do not cache positive. | `Refused` for contradiction/unsupported claim; `EvidenceUnavailable`/`Blocked` for unavailable approved contract source. |
| **Attempt, subject, policy, expected pins or scope differs between envelope, evidence, receipt, cache key or current ExpectedContext** | Reject the join; no field repair or attempt substitution. | Invalidate cache entry; preserve original bytes and exact mismatch reason. | `Refused` for known mismatch/replay; `EvidenceUnavailable`/`Blocked` if independent ExpectedContext/provider cannot be obtained. |
| **Required requirement/sample/ordinal/observer coverage absent** | Do not fill zero, drop the sample, select another attempt, or infer “not applicable.” | Show exact missing requirement/sample IDs only if scope remains known; no positive values/summary. | `Incomplete` for known missing evidence; `EvidenceUnavailable` if provider/resolver is inaccessible. |
| **Evidence cardinality/receipt membership unspecified or ambiguous** | Completeness cannot be established; no receipt reuse or aggregate membership inferred. | Positive cache disabled; do not display a completed assessment. | `Blocked`/`EvidenceUnavailable` until contract resolves; `Refused` for duplicate/collision/membership mismatch. |
| **Receipt or signer expired/revoked; trusted time/revocation source changed** | Recheck before positive render; invalidate all dependent positive cache entries on observed epoch/status change. | Preserve historic artifact as historical only; current valid/complete display suppressed. | Confirmed terminal state is `Expired`/`Revoked`; unavailable freshness source is `EvidenceUnavailable`/`Blocked`; invalid signed/binding state is `Refused`. |
| **Policy, verifier role/key, publisher role/key or contract applicability changes** | Re-resolve trust and recompute canonical key; previous cache result is not reusable across the change. | Force full re-admission; no old verifier decision or status is carried forward. | `Refused` for unauthorized/conflicting role or policy; `EvidenceUnavailable`/`Blocked` if authority is unavailable. |
| **Consumer omits provider scope, baseline role, units, method or limitations** | Do not render a positive result or numeric summary. | Show only non-positive blocked/unavailable message with artifact identity and reason. | `Incomplete` for a known absent signed field; `EvidenceUnavailable`/`Blocked` for unavailable scope contract; `Refused` for contradictory scope claim. |
| **Standalone status is `Passed`/`Complete` and consumer attempts PQ status conversion** | Reject conversion. Preserve status in standalone namespace; PQ evaluator remains separate. | No generic green qualification badge, PQ verdict navigation, row mutation or qualification summary. | Never change PQ `decision`, G1–G5 or COST2. Current PQ v1 cannot express a standalone applicability/exclusion profile. |
| **COST2 absent or only baseline side exists** | Keep the baseline result standalone; pair procedure is not eligible. | Explicitly label “no follow-up/pair result.” | No COST2 Passed, pair complete, comparability, improvement, causality or target attainment. |
| **Serialized status missing, unknown or conflicts with receipt/resolver/current trust** | Refuse; do not prefer cached or producer-positive state. | Preserve exact source bytes/reason and invalidate old positive state. | `Refused`; `NotRun` is not a fallback for malformed or failed evaluation. |

## Cache invalidation and recheck sequence

This sequencing is proposed; max-age and source semantics are not approved:

1. On lookup, compare the entire canonical cache key to exact artifact/type/version/profile, original attempt, subject, policy, scope, evidence and receipt member set. A partial-key hit is a miss, never an approximate match.
2. Before any positive display or consumer handoff, re-resolve the approved contract/applicability and current ExpectedContext/lease validity as required; verify artifact and evidence bytes/digests/lengths and receipt membership.
3. Refresh trusted time and current publisher/verifier/signer authorization and revocation state. Recheck at the approved freshness boundary and on any contract, key, policy, scope, resolver or trust epoch change. Numeric interval remains blank pending owner approval.
4. Invalidate dependent entries if any artifact/evidence/receipt/subject/policy/verifier/role/key/scope/attempt/context/lease/contract/applicability/revocation/freshness input changes, becomes unavailable, expires, is revoked, is superseded or is refused. No cache invalidation event may be reconstructed from a local clock or local status alone.
5. After invalidation or a negative/unavailable result, never reuse the last positive status. Preserve it as historical with old identity and time only. A new attempt or new contract creates a distinct assessment, not an update to old bytes.

## PQ status isolation

The standalone consumer produces a distinct COST1 baseline assessment type. It has no PQ `decision` field. PQ v1 has fixed G1–G5/COST1/COST2 rows and says overall `Passed` requires every required applicable row and valid evidence/receipts. Phase 06 requires explicit per-profile applicability and exclusions, which v1 does not encode. Therefore:

- No standalone status is copied to PQ overall `Passed`, `Rejected`, row `status`, or reason code by enum cast, string match, badge reuse or evidence pointer.
- G1–G5 and COST2 are not marked passed, excluded or not applicable by omission of their evidence.
- A future PQ reference requires a new owner-approved profile/schema contract defining applicable rows/exclusions, requirement-to-evidence/cardinality, exact artifact reference, independent verifier and status propagation. A reference digest alone is insufficient.
- A valid standalone result means only complete, independently reviewed evidence for the declared single baseline attempt and provider scope at the verified time. It does not assert comparison, favorable performance or qualification.

## Owner decisions and blockers

All behavior remains Proposed. Required decisions/evidence: canonical cache-key serialization; approved media type/version and signed-field coverage; exact baseline plan/scope and independent same-attempt ExpectedContext/pins; evidence requirement IDs and cardinality; durable Publisher/resolver and receipt member rules; authorized verifier/signer roles; trusted-time max-age, revocation epoch and supersession semantics; terminal status precedence; Studio consumer contract demonstrating scope/type retention. No such input is supplied or approved here.

## Status and next pool

Matrix status `Proposed / Blocked`; COST1/COST2 `NotRun`; no envelope, reader, cache result, measurement or verdict. Next pool: Core/HB + Deployment provide versioned baseline plan, expected pin and evidence-boundary inputs; Publishing/trust governance resolve receipt and freshness/revocation; COST owner/verifier resolve status/cardinality; Studio reader/UI owner reviews only after those sources exist. Then static reader/consumer review may proceed. No cache, reader or measurement run until external inputs and separate authorization exist.

Evidence: [owner template v2 review](../archive/QualificationTrustPlan/PQ-COST1-owner-template-v2-review.md), [D1–D7 owner template](PQ-COST1-owner-decision-template.md), [non-projection contract](PQ-COST1-nonprojection-contract.md), [contract adversarial review](../archive/QualificationTrustPlan/PQ-COST1-contract-adversarial-review.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). No shared files edited; no WinUI graph accessed.
