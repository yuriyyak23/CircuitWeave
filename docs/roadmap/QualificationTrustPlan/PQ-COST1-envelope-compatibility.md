# COST1 envelope to PQ v1 compatibility review · 2026-12-27

- **ID:** `PQ-COST1-envelope-compatibility-20261227-01`
- **Owner:** PQ schema/profile owner + COST/Deployment + Publishing + independent verifier; Host/HB/observer/Studio own respective evidence sources and original-attempt correlation. Static review only.
- **Status:** envelope `Proposed / Blocked`; COST1 `NotRun`; COST2 `NotRun`; no approval, measurement or verdict.
- **Revisions observed:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core parallel changes preserved; HB `src` and scoped Studio Integration/ToolProviders status clean at check.
- **Limits:** compatibility review only, no schema/source/handoff edits and no policy decisions. No tests, restore, build, measurement, runtime, WinUI access or dependency-graph inspection.

## Exact inputs and commands

Read [COST1 assessment envelope proposal](PQ-COST1-assessment-envelope-proposal.md), [row completeness review](../archive/QualificationTrustPlan/PQ-COST1-row-completeness-review.md), [row mapping review](../archive/QualificationTrustPlan/PQ-COST1-row-mapping-review.md), [PQ-17/20 schema v1](PQ-17-20-scoped-verdict-schema.md), [phase 06](06-verdict.md), current [queue](README.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

Read-only commands: `git rev-parse HEAD`, `git status --short`, scoped `git status --short -- src`, `Get-Content` of named docs/handoff tails and scoped `rg` for row/profile applicability, COST1/2, requirements/evidence/cardinality, signature/receipt, status and non-projection terms. Revisions above were rechecked. No build/test/restore/runtime/measurement command ran. This is a declared-contract review; no provider, signer, receipt, external authority or envelope instance was tested.

## Compatibility result

The proposed envelope is **not representable as a COST1-only positive PQ v1 verdict without relying on fields or applicability semantics v1 does not define**. The envelope's `contract`, `purpose`, `qualification=false`, `scopeClaim`, `limitations`, `plan`, `requirements`, `samples`, publisher identity, receipt/cardinality rules and standalone disposition are external artifact concepts. V1's row only has `id/status/evidenceIds/reasonCode`; a v1 evidence reference carries one kind/digest/status, same-attempt tuple, receipt ID/digest, independent source and limits digest. There is no field for profile applicability/exclusions, requirement IDs, sample ordinal/units, exact receipt-member set, publisher role or standalone COST1 disposition.

Some envelope data can be referenced by a future v1 evidence ref if its exact immutable bytes and receipt resolve and its subject/policy/scope/attempt tuple match. That does not make the envelope fields native v1 semantics. In particular:

- A v1 COST1 row can point to an evidence item of kind COST1, but there is no approved required-subrequirement set or cardinality proving complete baseline coverage.
- V1 defines seven row IDs and states overall `decision=Passed` requires every required applicable row/evidence/receipt to pass. Phase 06 requires explicit applicable rows and reasoned exclusions for each profile; v1 does not encode those. Absence of COST2 or G1–G5 evidence cannot be treated as exclusion.
- A standalone `disposition=Complete` (or any future baseline-only label) is not v1 `decision=Passed`; v1 has no standalone envelope schema or authority contract. An external COST1 artifact may be possible under a separately versioned contract, but its existence, outcome and publisher/verifier cannot be claimed from v1.
- Any status mapping from standalone `Incomplete`, `EvidenceUnavailable`, `Blocked`, `Refused`, `Cancelled`, `Expired` or `Revoked` to row `status`/`reasonCode` is unresolved. Do not silently coerce to `Incomplete`, `Blocked`, `Rejected` or `Passed`.

Therefore current compatibility is **reference-only proposal, positive admission blocked**. Do not issue a v1 PQ verdict based solely on this envelope proposal, and do not call a COST1 row Passed until its independent contract and exact evidence mapping are approved. Even a future row-level COST1 Passed must not become overall PQ Passed without a separately approved applicable-row profile and every required row gate.

## Field crosswalk

| Proposed standalone field/group | Possible v1 relation | Gap / required owner decision | Fail-closed result until resolved |
|---|---|---|---|
| `assessmentId`, media type, schema, exact bytes, artifact digest/signature | Could be an immutable evidence artifact referenced by `evidenceId/digest/receiptId/receiptDigest`. | V1's canonical JSON and signature rules describe the PQ verdict, not this new media type. COST1 canonicalization, unsigned bytes, digest domain, algorithm/framing and trust root need a separately versioned contract. | No independent outcome; no v1 signature assumptions reused implicitly. |
| `contract`, `purpose`, `qualification=false`, `limitations` | May be inside exact referenced artifact bytes. | V1 has no standalone profile or non-qualification marker; downstream reader/display needs an explicit type and firewall. Literal `qualification=false` alone is not authority. | Never project as PQ verdict or hide limitations. |
| `plan` and baseline `side` | Could be part of COST1 immutable evidence bytes; referenced row could be kind COST1. | V1 evidence fields do not provide plan ID/version/digest, cohort, workload, baseline role, command, units, freeze-before-run proof or machine/cache protocol. Requirement mapping/cardinality is absent. | Missing approved plan/provider is EvidenceUnavailable/Blocked; missing known plan evidence Incomplete; changed plan Refused. |
| `subject` attempt tuple and expected pins | Maps partly to v1 `subject` and repeated evidence `attemptId/invocationId/claimId/subjectDigest/policyDigest/scopeDigest`; receipt also binds challenge and full subject. | `originCorrelationId`, independent ExpectedContext source, applied vs expected pin set, policy/profile admission and challenge source are external. Equal hashes do not establish issuer authority. | Missing external context/pins blocks; mismatch/replay refuses. |
| `requirements[]` and C1–C9 labels | `evidenceIds` can identify content-addressed refs, and `limitsDigest` can bind an approved limit contract. | IDs are only proposed; v1 has no requirement IDs, required/optional profile set, row-to-subrequirement mapping or exact evidence cardinality. | No completeness or row Passed inference. |
| `samples`, warmups, ordinals, units, aggregate | An exact sample artifact could be referenced by a COST1 evidence ref. | V1 does not define sample ordering, warmup vs measured, count/ordinal uniqueness, unit/frequency, summary method, raw sample/member list or receipt reuse. V1's 256 reference cap is not raw COST bounds. | Missing planned item is Incomplete; missing provider/resolver is EvidenceUnavailable; malformed, duplicate or replayed item Refused. |
| `evidence[]` and receipt binding | Closest mapping is v1 evidence ref: ID/kind/digest/status, attempt tuple, subject/policy/scope, receipt ID/digest, source, limits digest. | Proposed `requirementIds`, byte length, receipt member set, publisher and receipt cardinality are not all v1 fields. Exact bytes must resolve; receipt must independently bind full subject, challenge, applied pins and outcome. | No unresolved ref can pass; wrong digest/tuple, duplicate/replay or unauthorized receipt refuses. |
| `publisher` | Publisher source might be the evidence ref's `independentSource`, if approved. | V1 does not assign that field to publisher identity or define source authority/key role. Publishing identity/role, storage and resolver policy need owner binding. | Local file/hash/transport ACK is not publication evidence; resolver unavailable blocks. |
| `verifier` and `signer` | V1 has verifier and signer objects for the PQ verdict itself. | Those objects do not automatically verify or sign a standalone COST1 envelope. Identity-to-role/org/key/profile authority, distinctness, trusted time and revocation must be separately defined. | Unapproved role/key or unavailable trust state blocks; invalid/unauthorized signature refuses. |
| `disposition`, `reasonCode`, expiry/revocation/cancel | V1 has artifact lifecycle `status` and broader `decision`; evidence/row status fields exist. | Standalone disposition enum and transitions are not v1 enums. No safe mapping is defined, especially terminal state precedence and historical/current validity. | Preserve original artifact/history; no coercion or downgrade. |

## Explicit non-projection requirements

Any separately approved standalone contract should require a downstream reader/export to:

1. Treat the media type/version as a non-qualification COST1 artifact and verify its own exact bytes, issuer/signer roles, receipt, limits, same-attempt context, freshness and revocation before displaying a disposition.
2. Display baseline side, exact provider scope, measured units/method and limitations. Do not display `Complete` as success, target attainment or PQ `Passed`.
3. Keep all v1 PQ rows unchanged. Do not set G1–G5 passed/excluded, do not populate COST2, and do not derive an overall verdict from absence of evidence.
4. If a future PQ verdict references the artifact, require a versioned profile/applicability and exclusion record, versioned COST1 subrequirement-to-evidence/cardinality map, exact receipt membership and explicit status/reason propagation. A v1 `evidenceId` pointer is not those decisions.
5. Keep every baseline sample tied to one original attempt. COST2 needs its distinct follow-up attempt, receipt and approved assessment-level pair relation; no baseline evidence may fill a follow-up gap.

This proposal does not define a profile where COST2 and G1–G5 are not applicable. Phase 06 requires such exclusions to be declared and justified before qualification; the standalone artifact must therefore remain outside PQ qualification unless a later schema/profile version explicitly defines otherwise.

## Blockers and next pool

Blockers: separate media-type/canonical-bytes/signature contract; versioned COST1 contract and C1–C9 IDs; exact sample/evidence/receipt cardinality and raw bounds; approved workload/cohort/pins and same-attempt ExpectedContext; observer coverage/provider; durable Publisher/resolver; trusted signer/verifier role, time and revocation; explicit external status/disposition semantics; downstream non-projection contract; any later PQ profile applicability and row mapping. No one has approved these fields or authorities.

Next pool: contract owners freeze the standalone schema, requirement/cardinality/bounds, receipt and signer/verifier policy; Publishing/Studio define reader/display handling as non-qualification; then PQ profile/schema owners decide whether a future version may reference it while explicitly preserving COST2 and other row semantics. Re-review only against those versioned artifacts and actual trust inputs. Measurement and verdict remain gated.

Evidence: [envelope proposal](PQ-COST1-assessment-envelope-proposal.md), [row completeness](../archive/QualificationTrustPlan/PQ-COST1-row-completeness-review.md), [row mapping](../archive/QualificationTrustPlan/PQ-COST1-row-mapping-review.md), [PQ schema](PQ-17-20-scoped-verdict-schema.md), [phase 06](06-verdict.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). No shared files edited; no WinUI graph accessed.
