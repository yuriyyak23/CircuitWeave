# COST1 owner input intake independent cross-review

**ID:** `PQ-COST1-owner-input-intake-review-20261227-01`  
**Owner:** Core/HB + Deployment; Publishing, trust governance, independent verifier and Studio Integration/UIv2 own their respective inputs. This is a separate document review; no independent external authority is asserted.  
**Status:** `Proposed / Blocked`; D1–D7 unprovided; capture, COST1 and COST2 `NotRun`.

**Revisions:** Core HEAD observed `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`. Studio `76ffca4459ac417b072cc06288601538a0dad062` and HybridCPU Compilers `9b71dd854d34f220998249558c5d5509a8cdf93c` are historical revisions recorded in the inputs, not independently checked in this pass. The intake is untracked; existing work was preserved.

**Exact inputs:** [intake v1](PQ-COST1-owner-input-intake-v1.md), [capture crosswalk](PQ-COST1-capture-evidence-crosswalk.md), [D7 matrix](PQ-COST1-consumer-scope-behavior-matrix.md), [non-projection contract](PQ-COST1-nonprojection-contract.md), [consumer scope v2 review](PQ-COST1-consumer-scope-v2-review.md).

**Limits and commands/outcome:** `git rev-parse HEAD`, scoped `git status --short`, and `Get-Content` of the five named documents; Core HEAD as above, intake untracked. Document-only review; no external inputs verified. No reader, cache, measurement, tests, build, restore or runtime ran. WinUI and its graph were not accessed.

## Decision crosswalk

| Decision | Type and input coverage | Authority, fixture and fail-closed review |
|---|---|---|
| D1 cache key | Ordered fields, encoding/version and digest domain requested; exact primitive types and canonical serialization remain owner decisions. | Common cells request signed-byte identity, authority and custody. Fixture must establish same tuple stability and changed artifact/type/attempt/scope/policy separation. Alias or mismatch must refuse; missing encoding blocks positive cache. |
| D2 freshness | Source/version, max-age **with unit**, uncertainty/equality and recheck points requested; timestamp format and clock uncertainty semantics remain unresolved. | Require authentic time/validity source and owner authority. Fixtures cover expiry boundary and unavailable clock; unavailable source blocks, confirmed expiry yields typed terminal outcome under approved policy. |
| D3 revocation | Source/version/epoch, ordering, supersession, outage/fork and invalidation requested; epoch type and monotonicity remain open. | Authenticated issuer and custody are required. Fixtures cover stale/revoked/outage and supersession; stale or unavailable source cannot justify positive display. |
| D4 status | Standalone enum, NotRun boundary, transitions and precedence requested; no enum is approved by the form. | Require versioned authority and separate fixtures for known incomplete, unavailable, refusal, cancellation, expiry and revocation. Missing or contradictory serialized status refuses; NotRun cannot mask a reader error. |
| D5 cardinality | Requirement IDs, min/max, ordinals, aggregate order, receipt reuse and raw bounds requested; exact numeric types/units and member-to-requirement rules remain unresolved. | The signed receipt must bind exact IDs, kinds, digests, lengths and attempt/subject/policy/scope. Fixtures cover missing, duplicate, replay and wrong attempt; known missing is Incomplete, unavailable resolver is EvidenceUnavailable/Blocked, conflict refuses. |
| D6 role separation | Role/identity/key references, permitted combinations, algorithm/framing and revocation requested; no identity or rule is selected. | Decision authority, receipt signer, assessment signer and independent verifier must be explicitly bound to scope/version by owner evidence. Missing authority blocks; invalid or unauthorized binding refuses. |
| D7 consumer | Type/version/profile → typed result → attempt/subject/policy/scope → displayed provider, units, method, validity and limitations → allowed labels, prohibited PQ mappings, refusal and recheck/invalidation is requested. | Fixture must show same-scope display and refusal for scope/type mismatch, absent display limitations and PQ coercion, with exact consumer output and cache recheck/invalidation custody. Missing evidence blocks; contradiction refuses. |

## Binding and fixture gaps to resolve

- The columns provide locations for source/version, signed-byte identity, signer authority, custody, expected fixture and refusal condition, but **do not define a machine-readable value schema** or a per-field owner assignment. Owners must specify field types, optionality, encoding, multiplicity, exact signature domain and authoritative source before implementation. The general owner roles in the header do not appoint people or grant authority.
- A single `expected fixture` cell per decision must reference a versioned set covering both accepted and refusal cases, including crosswalk A and R1–R10 where applicable. Bind each fixture to exact input bytes/digest, expected result source and original attempt/scope; unavailable-source cases need an authentic outage record rather than a fabricated receipt. Fixtures alone do not prove execution.
- Signed-byte identity must distinguish original artifact bytes, unsigned projection, signature bytes and receipt/member-set bytes; the authoritative signer/role and custody chain must be independently resolvable. Exact framing and whether a shared receipt is permitted remain D5/D6 decisions.
- Blank cells are **unprovided**, never implicit defaults, approval or a negative result. Missing owner policy/source remains `Blocked` or `EvidenceUnavailable`; capture/COST1/COST2 stay `NotRun`. Known contradictory or unauthorized content must refuse under the approved status contract. D4 still must settle simultaneous terminal-state precedence.
- A valid future standalone result is confined to one original baseline attempt and declared provider scope. It cannot change PQ decision, G1–G5, COST2, pair or improvement status. D7 must demonstrate scope and limitations survive cache/API/display and that stale positive entries are invalidated before display.

## Blockers and next pool

All D1–D7 values, approved schemas, source identities/roles, expected context and pins, receipt/custody and trusted time/revocation inputs remain unprovided. No positive reader or display behavior is evidenced. Next: owners supply versioned D1–D7 artifacts and accepted/refusal fixture sets; independent verifier checks the exact byte/role/custody joins and D4 precedence; Studio Integration/UIv2 reviews D7 scope preservation. Capture remains separate and requires authentic inputs and authorization.

Evidence: [intake](PQ-COST1-owner-input-intake-v1.md), [crosswalk](PQ-COST1-capture-evidence-crosswalk.md), [matrix](PQ-COST1-consumer-scope-behavior-matrix.md), [contract](PQ-COST1-nonprojection-contract.md), [v2 review](PQ-COST1-consumer-scope-v2-review.md).
