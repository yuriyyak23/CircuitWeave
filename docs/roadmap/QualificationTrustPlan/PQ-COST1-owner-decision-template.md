# COST1 owner decision template · 2026-12-27

- **ID:** `PQ-COST1-owner-decision-template-20261227-01`
- **Owner:** Core/HB + Deployment for COST1 source, workload/pins and limits; Publishing for durable bytes/receipts; trust governance for roles and revocation; independent verifier for assessment disposition. Each field below names its decision owner.
- **Status:** template `Proposed / Blocked`; all owner decisions `NotProvided`; COST1 `NotRun`; COST2 `NotRun`; no assessment or verdict.
- **Revisions observed:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core local parallel changes preserved; HB `src` and scoped Studio Integration/ToolProviders status clean at check.
- **Limits:** blank owner-input form only. No value, owner approval, authority, pin, credential, evidence, receipt or verdict is created. No schema/source/handoff change, tests, build, restore, measurement, cache/reader execution or runtime. No WinUI or dependency graph accessed.

## Exact inputs and commands

Read current [QualificationTrustPlan queue](README.md), [COST1 contract adversarial review](../archive/QualificationTrustPlan/PQ-COST1-contract-adversarial-review.md), [updated non-projection contract](PQ-COST1-nonprojection-contract.md), [cache boundary review](../archive/QualificationTrustPlan/PQ-COST1-cache-boundary-review.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

Read-only commands/outcomes: `git rev-parse HEAD`, `git status --short`, scoped `git status --short -- src`, `Get-Content` of named docs/handoff tails and scoped `rg` for cache, freshness, revocation, status, cardinality, roles, evidence and refusal. Actual Core HEAD matches the expected revision above; other local changes were preserved. No build/test/restore/runtime/measurement/cache/reader command ran. Review is documentary only.

## Owner response instructions

Fill each response only with an owner-authored, versioned decision and link to its exact source evidence. Do not write an approval based only on this form. If a value/source is unavailable, leave the response blank and record the blocker as `Blocked` or `EvidenceUnavailable`; retain COST1/COST2 `NotRun`. Each choice remains Proposed until the named authority records and approves it.

For every field, record:

- decision owner and accountable approver;
- chosen value and version/effective date;
- exact source artifact URI/path, revision, byte length and digest;
- evidence IDs, receipt IDs/digests and attempt/scope binding where applicable;
- refusal behavior and cache/display consequence;
- approval record and lifecycle/revocation source (if applicable).

## D1 · Canonical cache-key encoding

- **Decision owner(s):** COST envelope/schema owner + reader/cache owner; Publishing confirms receipt-member identity fields.
- **Question:** define the exact ordered, unambiguous canonical encoding and digest domain for cache identity. It must bind exact assessment artifact bytes/digest/length, media type/schema and contract/profile ID/version/digest, assessment ID, original attempt/invocation/claim/challenge, subject, policy, canonical scope, baseline/cohort binding, ordered evidence ID/digest/length/requirement membership, exact receipt ID/digest/member set, publisher/verifier/signer identities/roles/key IDs, limits digest and trust/resolver epoch. State which derived lifecycle values are outside the artifact identity but separately keyed.
- **Owner decision — leave blank:** `________________________________`
- **Required source/evidence:** versioned standalone schema/canonicalization specification; exact test-vector fixtures for stable encoding, field/order perturbation and distinct attempt/scope/policy producing distinct identities; owner approval and source revision/digests.
- **Refusal/cache behavior:** until specified, disable positive cache use. Missing/unknown key fields → `Blocked`/`EvidenceUnavailable`; conflicting key vs envelope/receipt or alias/collision → `Refused`; never return a positive result keyed only by assessmentId/evidenceId/cohort/status.

## D2 · Freshness limits and recheck boundaries

- **Decision owner(s):** trust governance + Publishing; reader owner records enforcement points.
- **Question:** specify trusted-time source, max age and equality/uncertainty boundary for contract, evidence receipt, signer/verifier authorization, expected context/lease and revocation data; define recheck before every positive render/handoff and any approved reuse window. Numeric values remain blank until approved.
- **Owner decision — leave blank:** `________________________________`
- **Required source/evidence:** versioned trusted-time policy, issuer/resolver freshness fields, approved max-age and uncertainty rules, current source health/epoch, signed receipt validity and source revision/digests.
- **Refusal/cache behavior:** no positive display without demonstrable fresh trusted time. Missing source/policy → `EvidenceUnavailable`/`Blocked`; confirmed expiry → `Expired`; invalid time/signature → `Refused`. Invalidate current positive cache at the approved boundary; no local-clock renewal.

## D3 · Revocation and supersession semantics

- **Decision owner(s):** CA/trust governance + Publishing/resolver owner.
- **Question:** define revocation source and version/epoch, update ordering, key/role/contract/receipt revocation meaning, superseded receipt behavior, outage/fork/staleness handling and cache invalidation event. Decide how revoked historical bytes remain inspectable without current validity.
- **Owner decision — leave blank:** `________________________________`
- **Required source/evidence:** versioned revocation/supersession contract; authenticated feed or resolver response schema; trust-root/publisher provenance; monotonic version or other approved freshness proof; refusal test vectors as documentation only until separately authorized.
- **Refusal/cache behavior:** recheck before positive display and invalidate on newer epoch, revocation, supersession or source uncertainty. Confirmed revoke → `Revoked`; unavailable/stale feed → `EvidenceUnavailable`/`Blocked`; malformed/forked/conflicting feed → `Refused`. Preserve history; never serve stale positive.

## D4 · Status vocabulary and precedence

- **Decision owner(s):** COST/Deployment contract owner + independent verifier; Publishing resolves lifecycle events.
- **Question:** define `NotRun` as pre-evaluation/no result; choose standalone outcomes (including proposed `Complete`, `Incomplete`, `EvidenceUnavailable`, `Blocked`, `Refused`, `Cancelled`, `Expired`, `Revoked`) and exact precedence among simultaneous cancellation, expiry, revocation, refusal, missing evidence and resolver outage. Define which states are terminal and whether a later check may only create a new immutable artifact.
- **Owner decision — leave blank:** `________________________________`
- **Required source/evidence:** versioned lifecycle/state-transition table; reason-code catalog; approved verifier decision contract; exact mapping from source/receipt facts to disposition and historical/current validity.
- **Refusal/cache behavior:** no default or unknown status. Missing/unrecognized/contradictory status → `Refused`; known missing required evidence → `Incomplete`; unavailable external source → `EvidenceUnavailable`/`Blocked`. Preserve terminal history; no downgrade to cached Complete. `NotRun` must not mask a reader error or imply a valid outcome.

## D5 · Evidence and receipt cardinality

- **Decision owner(s):** COST measurement owner + Core/HB producer + Publishing + independent verifier.
- **Question:** version exact standalone requirement IDs/applicable set and min/max evidence counts; choose per-sample IDs or aggregate-with-signed-ordered-members; define warmup/measured ordinal uniqueness, coverage cardinality, one-to-many receipt rules, duplicate/replay behavior and separate raw byte/count/aggregate limits. COST1 contains one original baseline attempt only.
- **Owner decision — leave blank:** `________________________________`
- **Required source/evidence:** frozen COST1 plan/method and approved scope; evidence schema with requirement-to-evidence relation; receipt schema that signs exact member set, kinds, digests, lengths and attempt/subject/policy/scope/pin tuple; versioned bounds and approval records.
- **Refusal/cache behavior:** missing known planned member/ordinal → `Incomplete`; absent provider/resolver → `EvidenceUnavailable`/`Blocked`; duplicate ID/ordinal, undeclared cardinality, cross-attempt member, altered bytes or receipt-set mismatch → `Refused`. Never assume PQ v1's 256-reference verdict bound is a raw COST limit.

## D6 · Publisher, verifier and signer role separation

- **Decision owner(s):** trust governance/CA + Publishing + independent verifier governance + Deployment.
- **Question:** bind publisher, receipt signer, assessment verifier and assessment signer to identities, organizations, exact roles, profile/scope, key IDs, permitted algorithms/framing and revocation. Decide which roles must be distinct and whether one authority can perform more than one role. No identity or key is prefilled.
- **Owner decision — leave blank:** `________________________________`
- **Required source/evidence:** versioned trust/role policy; approved public key/trust root and revocation source; authenticated Publisher/resolver identity; role authority and independent verifier appointment; signed receipt vectors binding exact bytes and full attempt tuple; owner approval with revision/digests.
- **Refusal/cache behavior:** unavailable role authority/key status → `EvidenceUnavailable`/`Blocked`; unknown, unauthorized, conflicting or forbidden-collocated role; invalid signature/framing; expired/revoked key → `Refused` or typed `Expired`/`Revoked` as decided. Mathematical signature alone does not establish role.

## Cross-field check before closure

Before any owner marks a decision complete, the owner and independent verifier must confirm:

- the D1 key commits to the D2/D3 freshness and revocation epochs without allowing stale reuse;
- D4 precedence agrees with D2/D3 terminal invalidation and D5 missing/unavailable distinctions;
- D5 receipt member set is exactly what D1 keys and D6 authorizes;
- every artifact/evidence/receipt binds one original baseline attempt and declared scope;
- no standalone result maps to PQ overall `Passed`, G1–G5, COST2, pair or improvement without a separately approved future profile/schema contract.
- the D7 consumer contract preserves standalone type/version and exact scope/limitations through display and handoff, refuses cross-scope coercion, and rechecks/invalidate stale results before positive use.

If any cross-field binding cannot be proven from linked versioned source evidence, leave affected decisions blank and keep the contract Blocked. This template does not authorize an envelope, a positive standalone disposition, measurement or a PQ verdict.

## D7 · Consumer scope/type isolation firewall

- **Decision owner(s):** Studio reader/UI owner + COST contract owner; PQ schema/profile owner for any future cross-reference. Publishing and the independent verifier confirm the referenced signed fields and receipt semantics.
- **Decision status:** `NotProvided / Proposed / Blocked`. Leave the response blank until an owner-authored, versioned consumer contract and its evidence exist.
- **Question:** define how a consumer recognizes and retains the exact standalone COST1 media type/schema/profile and decision namespace; how baseline attempt, provider scope, units, method and limitations remain attached to status and values; and what the consumer must refuse when type, version, status, scope or an attempted PQ mapping conflicts.
- **Owner decision — leave blank:** `________________________________`
- **Exact answer shape:** `input media type + schema version + contract/profile ID/version/digest → parsed standalone result type → bound attempt/subject/policy/canonical scope → displayed provider + baseline role + units + method/version + validity + limitations → allowed standalone labels → prohibited PQ fields/rows/status coercions → missing/contradictory input behavior → invalidation and recheck triggers`. Include consumer/API version, owner, approver, effective date, and exact source artifact IDs/revisions/byte lengths/digests. Do not populate those values in this template.
- **Required source/evidence:** versioned reader/display contract; standalone envelope and signature profile with purpose/baseline side/scope/limitations covered by signed bytes; exact publisher receipt/member-set and verifier-role contract; profile mapping or explicit statement that no PQ mapping exists; reviewable consumer evidence that the full provider scope and limitations cannot be dropped between reader result, cache, API handoff and display. No such implementation evidence is asserted here.
- **Cross-scope coercion and display refusal:** unknown or conflicting media type/version/namespace, missing or mismatched scope/units/method, altered status, or attempted conversion of standalone `Passed`/`Complete` into PQ overall `Passed`, G1–G5, COST2, pair or improvement must be refused. If the consumer cannot preserve and display provider scope and limitations adjacent to any positive label/value, suppress all positive/numeric output and return the owner-approved non-positive `Blocked`/`EvidenceUnavailable`/`Incomplete` or `Refused` outcome according to cause. Never infer applicability or exclusion from an absent row.
- **Invalidation and recheck:** specify exact cache identity and canonical encoding including artifact bytes/digest, media type/version/profile, original attempt, subject, policy, canonical scope, evidence/receipt set and authorized verifier/keys. Require trusted freshness/revocation recheck before positive display and define max-age, receipt/contract supersession, revocation epoch, context/lease change, invalidation feed and outage behavior. List every event that invalidates a prior positive result and the exact recheck source/evidence. No cache key, freshness interval or invalidation policy is selected here.
- **Refusal/cache behavior while blank:** no positive consumer display or PQ conversion; cache use for positive display disabled. Missing consumer/type/scope contract or recheck source → `Blocked`/`EvidenceUnavailable`; known absent display-bound field → `Incomplete`; conflicting type/version/scope/status, unauthorized mapping or stale/altered evidence → `Refused` or typed `Expired`/`Revoked` after owner precedence is approved. Invalidate any prior positive cache on evidence, subject, policy, verifier/role/key, revocation/freshness, contract or scope mismatch. Preserve historical bytes/status without presenting them as current.

## Current status, blockers and next pool

No owner responses or source artifacts are supplied by this template. D1–D7 remain blank, Proposed/Blocked; COST1/COST2 `NotRun`. Blockers: canonical cache encoding; approved trusted-time/max-age; revocation and supersession source; status vocabulary/precedence; evidence/receipt cardinality and raw bounds; authorized Publisher/verifier/signer role separation; Studio consumer scope/type isolation and invalidation contract. No authority, pins, credentials, approvals, provenance, receipts or verdict are fabricated.

Next pool: named owners fill D1–D7 with versioned source artifacts and approval provenance; independent verifier checks cross-field consistency and refusal semantics; then the reader/UI contract can be statically cross-reviewed against those exact versions. No measurement/cache/reader run before the external inputs and separate authorization exist.

Evidence: [COST1 contract adversarial review](../archive/QualificationTrustPlan/PQ-COST1-contract-adversarial-review.md), [non-projection contract](PQ-COST1-nonprojection-contract.md), [cache boundary review](../archive/QualificationTrustPlan/PQ-COST1-cache-boundary-review.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). No shared files edited; no WinUI graph accessed.
