# Proposed COST1 standalone non-projection reader contract · 2026-12-27

- **ID:** `PQ-COST1-nonprojection-contract-20261227-01`
- **Owner:** COST/Deployment contract owner + Publishing + independent verifier; Studio/reader owner implements only after approval. Host/HB, observer and trust governance own their source records and authorities.
- **Status:** `Proposed / Blocked`; COST1 `NotRun`; COST2 `NotRun`; no envelope, measurement, receipt or verdict.
- **Revisions observed:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core parallel changes preserved; HB `src` and scoped Studio Integration/ToolProviders status clean at check.
- **Limits:** document-only proposal. No schema/source/handoff change, implementation, approval, measurement or verdict. No tests, restore, build or runtime. No WinUI or dependency graph accessed.

## Exact inputs and commands

Read [assessment envelope proposal](PQ-COST1-assessment-envelope-proposal.md), [envelope compatibility review](PQ-COST1-envelope-compatibility.md), [row mapping review](../archive/QualificationTrustPlan/PQ-COST1-row-mapping-review.md), [row completeness review](../archive/QualificationTrustPlan/PQ-COST1-row-completeness-review.md), [PQ-17/20 schema v1](PQ-17-20-scoped-verdict-schema.md), current [queue](README.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

Read-only commands: `git rev-parse HEAD`, `git status --short`, scoped `git status --short -- src`, `Get-Content` of named docs/handoff tails and scoped `rg` for envelope/version, evidence, receipt, publisher/verifier/signer, applicability and terminal status. Revisions above were rechecked. No build/test/restore/runtime/measurement command ran. This is a static proposal; no actual envelope, credential, trust key, authority, receipt or live provider was tested.

## Contract boundary

The contract applies only to a separately versioned, immutable COST1 single-baseline-attempt media type. It describes a baseline evidence disposition and exact provider scope. It has **no PQ `decision` field** and cannot be treated as a PQ verdict or qualification. Version/type recognition is necessary but never sufficient for admission.

PQ v1 has G1–G5, COST1 and COST2 rows; its `Passed` overall decision requires every applicable required row and referenced evidence/receipt to pass. Phase 06 requires explicit per-profile applicability and justified exclusions; v1 does not encode those. V1 evidence refs do not carry the proposal's requirement IDs, sample/cardinality relation, publisher role or standalone status semantics. A COST1 envelope cannot be projected into v1 as a positive qualification result. Any future PQ reference requires a versioned profile/schema mapping, independent applicability/exclusion, exact COST1 requirement-to-evidence cardinality and status propagation. Absence of COST2 or G1–G5 is never inferred as exclusion.

## Proposed reader sequence

The order below is proposed and requires owner approval. Do not short-circuit an earlier integrity/trust failure into a later display outcome.

1. **Bounded exact input:** enforce an independently approved envelope byte/count/depth/string/aggregate bound before allocation; retain exact original bytes, byte length and digest. Reject truncation, duplicate/unknown fields, noncanonical encoding or digest mismatch. COST/PQ bounds do not supply standalone limits.
2. **Version and type:** require exact approved media type, schema version and contract/profile ID/version/digest. Resolve the matching versioned contract and method/limits. Unknown, unsupported, missing or mismatched contract means `EvidenceUnavailable`/`Blocked`; malformed or conflicting type/version means `Refused`. No fallback to PQ v1 defaults or “latest” contract.
3. **Purpose and claim scope:** require approved `SingleBaselineAttempt`, baseline role, explicit provider scope/units, declared limitations and non-qualification marker with defined signed-byte coverage. Reject any assertion that this artifact establishes COST2, pair, improvement, causality, G1–G5 or qualification. Missing/contradictory markers refuse or block under the approved reason model; never silently strip them.
4. **Applicability/completeness:** resolve the exact standalone COST1 requirement set and versioned required/optional/cardinality rules. Require each required requirement ID exactly according to its declared cardinality; ensure every listed evidence ID resolves to exactly one declared requirement relation, and every planned sample ordinal/outcome is accounted for. Missing known items => `Incomplete`; unavailable contract or provider/resolver => `EvidenceUnavailable`/`Blocked`; duplicate/collision, undeclared/extra item, mutation or conflicting mapping => `Refused`. No “not applicable” by omission.
5. **Attempt/subject joins:** compare every plan, sample, pin, observer and receipt to one independently issued `ExpectedContext`: attempt/invocation/claim/challenge as required; complete subject, policy, canonical scope, original Origin correlation, cohort and baseline side; expected/applied pins and authority lifetime. Producer-supplied values do not create expected authority. Missing expected context/pins => `EvidenceUnavailable`/`Blocked`; mismatch/cross-attempt join/replay => `Refused`.
6. **Evidence resolution and bytes:** resolve exact immutable evidence bytes by ID; verify kind, digest, length, ordered sample membership, raw counter/method semantics, machine/cache observation, explicit availability, outcomes, provider scope and approved bounds. Receipt member set and cardinality must exactly match contract. Missing known sample/field => `Incomplete`; unavailable resolver/provider => `EvidenceUnavailable`; changed/malformed/overflow/over-bound bytes, duplicate ordinal, wrong scope or replay => `Refused`.
7. **Publisher and receipt trust:** verify publisher/source is authorized for the exact media type, contract version, scope and lifetime; resolve receipt from approved durable source. Verify signature over exact approved bytes/domain and its binding to exact evidence IDs/kinds/digests/lengths/cardinality, one attempt tuple, complete subject, policy, scope, pins, outcome and publication state. Transport ACK/local hash is not a receipt. Missing publisher role or resolver/receipt => `EvidenceUnavailable`/`Blocked`; unauthorized role, invalid signature, digest or binding mismatch, duplicate/replayed receipt => `Refused`.
8. **Verifier/signer trust and freshness:** independently validate signer/verifier key-to-identity/org/role/profile authority, distinctness rule if any, approved algorithm/framing, trusted time, expiry and current revocation. A mathematically valid signature without role authority is insufficient. Missing authority/time/revocation source => `EvidenceUnavailable`/`Blocked`; invalid/unauthorized signature => `Refused`; confirmed expiry/revocation => typed terminal invalidation with historical bytes preserved.
9. **Disposition and display:** only after gates 1–8 return the typed standalone COST1 disposition and exact scope/limitations. Do not compute a new measurement, infer zero for missing data, infer threshold success without approved method, or create a PQ row/verdict. Preserve all original bytes, refusal reasons and terminal transitions.

## Allowed output states and UI behavior

Exact enum names remain owner decisions; this mapping is Proposed. `Complete` means only that the standalone contract's evidence package is complete and verified for its declared baseline scope. It is not necessarily a good performance outcome, threshold pass, COST1 PQ row pass or qualification.

| Reader outcome | Meaning and display | Prohibited promotion |
|---|---|---|
| `Complete` | Show “COST1 baseline evidence complete” with contract version, baseline role, provider scope, units/method and limitations; measured values only from verified signed evidence. | No PQ `Passed`, no positive G1–G5/COST2, no pair, improvement, causality or target claim. |
| `Incomplete` | Known required requirement/sample/coverage is absent or not closed; show exact missing IDs/reasons. | Never substitute later attempt, zero-fill, hide missing evidence or call complete. |
| `EvidenceUnavailable` | Required external provider, expected authority/context, trusted time/revocation, publisher or receipt resolver cannot be obtained. | Never translate lack of availability into complete, failed measurement or Passed. |
| `Blocked` | Gate is not currently satisfiable or contract/approval is absent; identify owner/input blocker. | Never treat as an accepted baseline or qualification state. |
| `Refused` | Exact bytes, binding, role, signature, bound, replay or contract consistency failed. Preserve reason and original artifact digest. | Never downgrade to `Incomplete`, CandidateOnly success, `Blocked`-as-acceptance or Passed. |
| `Cancelled` | Original attempt cancelled; preserve attempt and cancellation outcome. | No new attempt may repair/replace that attempt's evidence. |
| `Expired` / `Revoked` | Historical artifact remains available, but current use is invalid under trusted time/revocation evidence. | No mutation, silent renewal, stale cache reuse or valid-current display. |

Unknown/contradictory status values are `Refused`. Exact precedence among conflicting terminal facts must be versioned; until then do not return a positive display. Keep contract result separate from the PQ row and final decision layers.

## Publisher/reader and applicability refusals

| Condition | Reader/publisher behavior proposed | Outcome |
|---|---|---|
| Missing or unapproved envelope version/profile digest | Do not parse under guessed schema; no default or fallback to PQ v1. | `EvidenceUnavailable`/`Blocked` if contract is unavailable; `Refused` for conflicting or unsupported claimed version. |
| Missing standalone requirement applicability/cardinality contract | Do not infer the contents of the COST1 row from current v1 evidence IDs. | `EvidenceUnavailable`/`Blocked`; cannot issue `Complete`. |
| Missing or unresolvable evidence ID/sample/receipt | Preserve list and exact unresolved reference; do not make replacement bytes. | `Incomplete` if known missing data; `EvidenceUnavailable` if external resolver is unavailable. |
| Missing receipt or receipt member set/cardinality mismatch | Publisher must not ACK as durable evidence; reader does not accept a generic transport ACK or partial receipt. | `EvidenceUnavailable` if absent source; `Refused` if mismatch/replay. |
| Missing/unknown/unauthorized publisher, verifier or signer role/key | Do not infer identity from artifact fields or valid math signature. | `EvidenceUnavailable`/`Blocked` if trust authority unavailable; `Refused` if identity/role/signature is invalid. |
| Missing explicit single-baseline purpose, non-qualification/applicability boundary, or conflicting qualification/COST2 claims | Reject ambiguous artifact; do not silently strip or reinterpret. | `Refused` if contradiction; otherwise `Blocked` until versioned fields/contract exist. |
| PQ v1 asks to consume standalone artifact without a versioned row/profile mapping | Do not convert external disposition to row Passed or overall decision. | Keep PQ assessment Blocked/Incomplete under its own missing-evidence rules. |

## Fields v1 lacks and owner decisions required

PQ v1 does not contain: standalone COST1 media type/schema and byte/signature profile; non-qualification purpose; COST1 contract/profile and applicability/exclusions; C1–C9 requirement IDs and minimum/maximum cardinality; planned sample ordinals, warmup/measured distinction and raw byte limits; explicit publisher identity/role and receipt resolver/member set; standalone verifier/signer authority and role separation; baseline-only disposition enum and status transitions; an explicit prohibition/projection contract. Required owners: COST/Deployment freezes criteria, metrics, method and limits; Host supplies independent same-attempt context/pins; observer defines coverage; Publishing owns bounded durable exact-byte storage/resolver and receipt; trust governance binds publisher/verifier/signer, time and revocation; Studio reader owner implements display firewall; PQ schema/profile owner decides any later reference/mapping. All remain `Proposed / Blocked`.

## Status, blockers and next pool

Current status: no envelope instance or runtime provider evidence; COST1/COST2 `NotRun`; no verdict. Blockers: versioned envelope and canonical bytes/signature framing; approved workload/cohort and expected pins/context; evidence IDs/cardinality/raw bounds; complete observer coverage; publisher and resolver receipt; role-authorized verifier/signer with trusted time/revocation; explicit external status policy and UI non-projection mapping. No credentials, pins, approvals, receipts or verdict are fabricated.

Next pool: owners version the standalone COST1 contract and role/cardinality/receipt decisions; Publishing and Studio define reader and UI handling against that version; then profile/schema owners decide if a future PQ version can reference it without weakening row applicability and `Passed` semantics. Only after those inputs can static reader review proceed. No measurement, COST2, pair assessment or qualification until separately gated.

Evidence: [envelope proposal](PQ-COST1-assessment-envelope-proposal.md), [compatibility review](PQ-COST1-envelope-compatibility.md), [row completeness](../archive/QualificationTrustPlan/PQ-COST1-row-completeness-review.md), [row mapping](../archive/QualificationTrustPlan/PQ-COST1-row-mapping-review.md), [PQ v1 schema](PQ-17-20-scoped-verdict-schema.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). No shared files edited; no WinUI graph accessed.

## Proposed display and cache boundary · adversarial review follow-up

This supplement is `Proposed`, not owner-approved. It answers the consumer-side gaps in [PQ-COST1 non-projection adversarial review](../archive/QualificationTrustPlan/PQ-COST1-nonprojection-review.md). Preserve the original envelope bytes and typed result through every API/UI layer; do not convert the result into PQ v1 row/status or generic qualification state.

### Type and version isolation

- Require the exact approved standalone media type, schema version, contract/profile ID + version + digest and decision namespace at the entry point. Carry them in a distinct `StandaloneCost1Assessment`-style result type. These are conceptual names, not an API implementation.
- Do not infer the contract from filename, UI route, COST1 row, `evidenceId`, current/latest registry entry, or a valid signature. Unknown version/type or conflicting type/version refuses; an unavailable approved contract registry returns `EvidenceUnavailable`/`Blocked`. Never fall back to PQ v1 parsing.
- Preserve the standalone status vocabulary separately from PQ `status`, row `status` and `decision`. A producer string `Passed` has no cross-namespace conversion. No API adapter may map it to PQ overall `Passed` or mutate G1–G5/COST2.
- The signed bytes must cover the purpose, baseline side, exact provider scope, limitations, profile/version and status/disposition using owner-approved canonicalization and signature framing. A `qualification=false` flag alone is insufficient if the consumer ignores it.

### Scope-preserving display

- A positive standalone display is allowed only after all contract, evidence, receipt, attempt, authority, trusted-time and revocation gates in the reader sequence pass.
- Display the exact provider/scope, baseline role, units, measurement method/version, validity time and limitations adjacent to any numeric values or “complete” label. Do not abbreviate `cscJobObjectTree` or other narrow scope into whole-Host/whole-build cost.
- If scope, units, method or limitations are missing, contradictory or unsupported by evidence, suppress numeric/positive summary. Return `Incomplete` for known missing contract fields, `EvidenceUnavailable`/`Blocked` for unavailable external scope/provider contracts, and `Refused` for conflicting claims or tampering, as the approved reason model specifies.
- A consumer that cannot preserve and render scope/limitations must not render a positive result. It may show a neutral unavailable/refused message with the reason and exact artifact identity; it must not omit caveats while retaining a success badge.
- Always show that no COST2/follow-up, pair comparison or G1–G5/PQ qualification follows. A badge named `Passed`, `Qualified`, `Improved`, or equivalent is disallowed for this artifact absent a separate owner-approved semantics that cannot collide with PQ status.

### Proposed cache identity and invalidation

No cache policy or numeric freshness interval is approved. The minimum proposed cache key is a collision-resistant tuple over exact assessment artifact digest **and** media type/schema version, contract/profile ID+version+digest, `assessmentId`, `attemptId`, `invocationId`, `claimId`/challenge where present, subject digest, policy digest, canonical scope digest, baseline side/cohort binding, evidence ID+digest+length set, receipt ID+digest set, publisher/verifier/signer identities+key IDs, limits digest, and resolver/trust epoch or version. Do not key only by `assessmentId`, `evidenceId`, cohort, subject digest or `Passed` string.

Invalidate or force trusted revalidation before any positive render when any of these changes or can no longer be confirmed: contract/profile version or applicability; artifact bytes/digest; attempt/context/pins/lease; scope or policy; evidence membership/cardinality/digest; receipt bytes/member set/status; publisher/verifier/signer role/key authority; trusted time; revocation source/version; resolver/source availability; or owner-approved freshness maximum age. Also invalidate on explicit `Expired`, `Revoked`, `Refused`, `Cancelled`, resolver supersession, or contract withdrawal. Cached results may preserve historical bytes and historical disposition, but must be labeled historical and cannot show current-valid/complete until a fresh check succeeds.

If the approved max-age, trusted-time source, revocation semantics or cache invalidation event model is absent, do not assume freshness: return `EvidenceUnavailable`/`Blocked` or `Expired`/`Revoked` when confirmed, and suppress positive display. No stale receipt or cached positive result survives an expiry/revocation observation. A missing status, unknown enum, or contradiction between envelope, receipt, resolver and trust source is `Refused`; do not prefer a positive cached status.

### Adversarial status/display checks

| Condition | Required result |
|---|---|
| Standalone status says `Passed`, consumer is asked to set PQ `decision=Passed` | Reject conversion. Preserve standalone field only in its own namespace; PQ must run its own applicability and all-required-row gates. |
| COST2 has no evidence | Keep COST2 absent/Blocked/Incomplete under its own versioned profile. State “no follow-up/pair result”; never infer exclusion or pair completion. |
| Receipt or signing authority has expired, is revoked, or cannot be refreshed | Invalidate current cache; preserve historical artifact. Show typed `Expired`/`Revoked`, or `EvidenceUnavailable`/`Blocked` if freshness/revocation cannot be established. |
| Evidence tuple comes from another attempt or a different scope | `Refused`; do not splice or re-key the evidence. |
| Consumer cannot display scope and limitations | Suppress positive/numeric output and return a non-positive blocked/unavailable presentation. |
| Envelope status is missing, unrecognized, or conflicts with receipt/resolver state | `Refused`; preserve exact bytes/reason and do not downgrade to `Incomplete` or reuse previous positive state. |

### Follow-up audit record

- **Review ID:** `PQ-COST1-nonprojection-contract-display-cache-20261227-01`.
- **Owner:** COST/Deployment + Publishing + trust governance for policy; Studio reader/UI owner for eventual consumer behavior. No implementation authorized here.
- **Observed revisions:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core has parallel local edits preserved; scoped Studio Integration/ToolProviders and HB `src` status were clean when checked.
- **Exact inputs:** this contract; [adversarial review](../archive/QualificationTrustPlan/PQ-COST1-nonprojection-review.md); [envelope proposal](PQ-COST1-assessment-envelope-proposal.md); [compatibility review](PQ-COST1-envelope-compatibility.md); [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md); fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.
- **Commands/outcome:** read-only `git rev-parse HEAD`, `git status --short`, scoped `git status --short -- src`, `Get-Content` of these documents and handoff tails. No tests, restore, build, runtime, measurement or UI inspection ran. No schema or other shared document edited.
- **Status/blockers:** supplement `Proposed / Blocked`; COST1/COST2 `NotRun`. Missing approved standalone version/applicability contract, publisher/resolver and receipt membership, trusted publisher/verifier/signer roles, freshness/revocation source and max-age, cache invalidation decisions, and Studio consumer type/scope handling. No credentials, pins, approvals, receipts or verdict are present or invented.
- **Next pool:** owners version type/status and receipt/freshness/cache rules; Studio reader owner reviews a concrete non-qualification display contract after the versioned inputs exist; then static review any explicit PQ cross-reference. No capability activation or measurement before those gates.
