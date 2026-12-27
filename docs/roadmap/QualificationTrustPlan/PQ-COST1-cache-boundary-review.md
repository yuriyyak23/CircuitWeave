# COST1 standalone cache/display boundary review · 2026-12-27

- **ID:** `PQ-COST1-cache-boundary-review-20261227-01`
- **Owner:** COST/Deployment + Publishing + trust governance own freshness/receipt/cache policy; Studio reader/UI owner owns display and cache enforcement after approval; independent verifier owns assessment disposition.
- **Status:** `Proposed / Blocked`; COST1 `NotRun`; COST2 `NotRun`; no assessment, receipt, measurement or verdict.
- **Revisions observed:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core parallel changes preserved; HB `src` and scoped Studio Integration/ToolProviders status clean at check.
- **Limits:** document-only audit, no schema/source/handoff change, implementation, approval, measurement or verdict. No tests, restore, build or runtime. No WinUI or dependency graph accessed.

## Exact inputs and commands

Read updated [non-projection contract](PQ-COST1-nonprojection-contract.md), [adversarial review](PQ-COST1-nonprojection-review.md), [assessment envelope](PQ-COST1-assessment-envelope-proposal.md), [envelope compatibility](PQ-COST1-envelope-compatibility.md), [PQ-17/20 schema v1](PQ-17-20-scoped-verdict-schema.md), current [queue](README.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

Read-only commands: `git rev-parse HEAD`, `git status --short`, scoped `git status --short -- src`, `Get-Content` of named docs/handoff tails and scoped `rg` for cache, key, attempt, scope, digest, expiry, revocation, freshness, status, projection and refusal terms. Revisions above were rechecked. No build/test/restore/runtime/measurement command ran. This is a document review only; no cache, reader, receipt, key or live trust source was exercised.

## Audit result

The contract now names an exact-artifact/type/version/attempt/scope key and says to invalidate on contract, bytes, context, evidence, receipt, role, time and revocation changes. It also prohibits PQ status conversion and requires scope/limitations in display. Those are sound proposed invariants, but remain unapproved and are not implemented. Specific gaps remain in when freshness is rechecked relative to display, what “NotRun” means relative to a reader result, and how a valid standalone COST1 result is positively named without borrowing PQ `Passed` semantics.

## Cache key and display invariants

All terms below are Proposed until owners version the contract. A cache entry is only a memoized reader result; it is never an authority or receipt.

1. **Key identity:** minimum cache identity must bind exact assessment artifact bytes/digest and length; exact media type/schema version; COST1 contract/profile ID, version and digest; assessment ID; original attempt, invocation, claim and challenge when applicable; full subject digest; policy digest; canonical scope digest; baseline side and approved cohort binding; exact ordered evidence ID/digest/length and requirement-membership set; exact receipt ID/digest/member set; publisher, verifier and signer identities/roles/key IDs; limits digest; and the resolver/trust/revocation source version or epoch. Do not key only by assessment ID, evidence ID, cohort, subject, or status.
2. **Freshness before use:** before every positive display or consumer handoff, revalidate the contract version/applicability, current expected-context/lease validity as required, receipt and signer validity, trusted time and current revocation. A prior successful check is not sufficient after any approved max-age boundary or invalidation event. No max-age value is approved here.
3. **Invalidation:** invalidate or require a full recheck on artifact/evidence/receipt byte change; status or member-set change; contract withdrawal/version/applicability change; attempt/scope/policy/pin/lease change; publisher/verifier/signer role/key change; trust/time/revocation source change or unavailability; resolver supersession; and explicit expiry, revocation, refusal, cancellation or terminal status. Historical bytes/results may be retained, visibly historical, but may not be presented as currently valid.
4. **No stale positive:** an expired/revoked receipt, signer, contract, attempt context or assessment invalidates any cached positive. If current freshness cannot be established because trusted time, revocation or resolver is unavailable, suppress positive output and return `EvidenceUnavailable`/`Blocked`. Never renew, extend or relabel expiry from a local clock or a new receipt without a new approved artifact/contract path.
5. **Scope at render:** every displayed measurement or `Complete` label remains joined to provider, baseline role, units, method/version, validity and limitations. A cache result lacking those fields cannot be upgraded by presentation code. If a target UI cannot keep scope visible, do not render a positive result.
6. **No status coercion:** standalone status and PQ `status`, row status and overall `decision` are separate namespaces. No `Passed` copy, enum cast, default mapping, badge reuse or row mutation is allowed. A future explicit cross-reference requires new versioned owner-approved mapping and does not arise from this review.

## Status semantics: NotRun vs reader outcomes

`NotRun` is a planning/evidence state: no assessment was evaluated and no result exists. It is not a serialized positive or negative reader result. A future reader invocation must return a typed outcome below; owners must approve exact names and terminal precedence.

| State | Meaning | Display/cache behavior |
|---|---|---|
| **NotRun** | No assessment/reader evaluation occurred, or no envelope instance exists. | Display “NotRun/no assessment” only. No cache entry implying validity, no COST1 row Passed, no performance claim. |
| **Complete** (proposed standalone term) | All required standalone COST1 evidence and trust gates passed for one baseline plan, provider scope and original attempt under the approved contract. | May display only “COST1 baseline evidence complete” with exact scope, units, method, contract version, attempt, and current validity. It is not `Passed`, target attainment, qualification or pair result. Cache only as memoized output behind fresh-use recheck. |
| **Incomplete** | Contract is known and required planned evidence/sample/coverage is known to be absent or incomplete. | Show exact missing requirement IDs. No zero-fill, alternate-attempt substitution or positive result. |
| **EvidenceUnavailable** | Required external provider, expected authority/context, trusted time/revocation source, Publisher or receipt resolver cannot be obtained. | Show named blocker, suppress positive values/status; do not cache as successful. A retry/recheck may only use the original assessment and approved source semantics. |
| **Blocked** | Admission gate or owner approval is unsatisfied, including unresolved contract/applicability/cardinality. | Show owner/input blocker. No accepted baseline state. |
| **Refused** | Malformed/unknown or contradictory status, unsupported claimed version, invalid bytes/signature, role or applicability, mismatch, replay, collision, over-bound data, wrong attempt/scope or unauthorized input. | Preserve original digest/reason and terminal history. Never downgrade to Incomplete, Blocked-as-success or reuse an earlier Complete cache entry. |
| **Expired / Revoked** | Current validity failed at trusted time or current revocation lookup. | Invalidate cache before display; preserve historical artifact/result and show typed terminal invalidation. |
| **Cancelled** | Original assessment/attempt was cancelled. | Preserve original attempt and terminal status; another attempt is a distinct artifact and cannot repair it. |

Missing or unrecognized envelope status is `Refused`, not `NotRun`. `NotRun` is not a catch-all for reader errors. Known missing evidence maps to `Incomplete`; unavailable external dependencies map to `EvidenceUnavailable`/`Blocked`; contradictory or invalid claims map to `Refused`. Exact precedence among expiry, revocation, cancellation and resolver outage is still a versioned owner decision; until set, no positive result can be shown.

## What a valid independently scoped COST1 result means

Under a future approved standalone contract, a successful independent verifier could issue a baseline-only `Complete` disposition for one frozen plan and original attempt. It would establish only that the declared raw sample set, method, machine/cache observations, provider coverage, identity joins, receipt and trust gates were complete and valid for that scope at the verified time. Whether numeric results may be shown, and which baseline-only interpretation is authorized, must be specified by COST/Deployment and verifier policy; the state does not imply a threshold pass or favorable performance.

It does not establish COST2, pair identity/comparability, a causal change, improvement, target attainment, G1–G5, PQ-20, any qualification, or usage outside the exact provider scope. PQ v1 cannot express a standalone profile/applicability/exclusion and does not define this artifact's requirement/cardinality/Publisher roles. Therefore a valid standalone result remains outside PQ overall decision and cannot change its rows. Any future PQ reference requires a versioned profile/schema and status mapping plus independent required-row applicability decisions.

## Concrete gaps and owner decisions

| Gap | Required owner decision | Fail-closed until resolved |
|---|---|---|
| Max age and exact trusted-time/revocation recheck boundary | Trust governance + Publisher: choose source, freshness interval, clock uncertainty, recheck points and cache lifetime. | No current positive display if freshness cannot be demonstrated. |
| Receipt and contract supersession/revocation event semantics | Publishing + trust governance: define monotonic version/epoch, invalidation feed/resolver behavior and outage response. | Invalidate or force authoritative recheck; do not reuse cached Complete. |
| Full cache key canonicalization | Envelope/schema owner: define exact tuple order/encoding/digest and whether signed/derived status belongs in cache key separately. | Cache key is not interoperable; disable positive cache use. |
| `NotRun` vs result lifecycle and terminal precedence | COST/Deployment + verifier: define pre-run state versus assessment outcomes; define cancellation/expiry/revocation/unavailable precedence and history. | Missing/unknown/contradictory status refuses; no success fallback. |
| Valid baseline-only label/threshold semantics | COST owner + independent verifier: define whether Complete is evidence completeness only or may include an approved baseline disposition; define metric/threshold separately and scope. | Do not say `Passed`, `success`, `improved` or `qualified`; show scope-only evidence state. |
| PQ v1 projection | PQ schema/profile owner: define whether external reference is allowed only in future version, applicable rows/exclusions, requirement IDs/cardinality and status propagation. | No row or decision mutation; no overall Passed. |

## Status, blockers and next pool

Current status: review `Proposed / Blocked`; COST1/COST2 `NotRun`; no valid standalone result, cache entry, receipt or verdict exists. Blockers: approved envelope and type/version; independent expected context and pins; Publisher/resolver and exact receipt membership; trusted time/revocation source, max age and invalidation events; approved status vocabulary and precedence; cache key serialization; independent verifier role; mandatory scope-preserving consumer; future PQ projection policy.

Next pool: trust and Publisher owners version freshness/max-age/revocation and receipt supersession; COST/Deployment and verifier approve outcome vocabulary/terminal precedence and what `Complete` can claim; schema owner freezes cache-key canonicalization/profile applicability; Studio reader/UI owner reviews only after those inputs are versioned. No measurement, cache operation, reader execution or qualification before the blockers clear.

Evidence: [non-projection contract](PQ-COST1-nonprojection-contract.md), [adversarial review](PQ-COST1-nonprojection-review.md), [envelope](PQ-COST1-assessment-envelope-proposal.md), [compatibility review](PQ-COST1-envelope-compatibility.md), [PQ v1 schema](PQ-17-20-scoped-verdict-schema.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). No shared file edited; no WinUI graph accessed.
