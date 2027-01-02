# COST1 consumer scope/type reader-first capture checklist · 2026-12-27

- **ID:** `PQ-COST1-consumer-scope-capture-checklist-20261227-01`
- **Owner:** Core/HB + Deployment own baseline plan, expected pins and source evidence; Publishing owns immutable evidence/receipt custody; trust governance owns time/revocation and role authority; Studio reader/UI owner owns D7 capture; independent verifier reviews outcomes.
- **Status:** checklist `Proposed / Blocked`; COST1 `NotRun`; COST2 `NotRun`; no inputs, receipt, consumer run, cache observation, measurement or verdict captured by this document.
- **Revisions observed:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core local work preserved; HB `src` and scoped Studio Integration/ToolProviders status clean at check.
- **Limits:** preparation checklist only; it does not prove execution, implementation, reader readiness, a valid COST1 result or qualification. No tests, build, restore, runtime, cache, reader or measurement run. No WinUI or dependency graph accessed.

## Exact inputs and commands

Read current [QualificationTrustPlan queue](README.md), [consumer scope behavior matrix](PQ-COST1-consumer-scope-behavior-matrix.md), [consumer scope v2 review](../archive/QualificationTrustPlan/PQ-COST1-consumer-scope-v2-review.md), [D1–D7 owner template](PQ-COST1-owner-decision-template.md), [non-projection contract](PQ-COST1-nonprojection-contract.md), [assessment envelope proposal](PQ-COST1-assessment-envelope-proposal.md), [PQ-17/20 schema v1](PQ-17-20-scoped-verdict-schema.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

Read-only commands/outcomes: `git rev-parse HEAD`, `git status --short`, scoped `git status --short -- src`, `Get-Content` of named docs/handoff tails and scoped `rg` for D7, exact tuple, evidence custody, status, cache and refusal. Actual Core HEAD matches the expected revision above; unrelated local work preserved. No build/test/restore/runtime/reader/cache/measurement command ran. This checklist is not execution evidence.

## Gate 0 · authentic inputs and custody before capture

Do not begin evidence capture until all required source artifacts below are supplied by their named owners with their own authentic provenance and approvals. Do not copy example fields from proposals as real inputs. For every supplied artifact, the owner must record exact source/path or resolver ID, media type/version, byte length, digest, owner role, revision, acquisition time/source and receipt/custody reference. An absent field remains absent; no values are invented.

| Input package | Required owner/source | Record before use | Missing/invalid handling |
|---|---|---|---|
| **Standalone envelope contract** | COST/Deployment schema owner; approved non-qualification media type, exact version/profile digest, canonical byte/signature framing, status vocabulary, refusal and applicability rules. | Source artifact identity and approval reference; exact required fields/cardinality and approved bounds. | Contract or approval unavailable ⇒ `Blocked`/`EvidenceUnavailable`; malformed/contradictory claimed version ⇒ `Refused`. No fallback to PQ v1. |
| **Expected context and pins** | Host supplies independently issued original `ExpectedContext`, attempt lifetime/lease and challenge if required; Deployment supplies approved independent expected/applied binary/runtime/provider pins. | Exact source/resolver IDs, version, raw bytes or canonical fields and digest, attempt/invocation/claim/challenge binding, subject, policy, scope and effective/expiry time. | Missing authority/context/pins ⇒ `EvidenceUnavailable`/`Blocked`; known mismatch/replay ⇒ `Refused`. |
| **Baseline plan and scope** | COST owner + Deployment. | Frozen plan ID/version/digest, baseline side, approved cohort label, exact workload/request/project/snapshot/input, command, source revision/dirty state, expected output, provider boundary, units, method and limitations. | No approved/frozen plan ⇒ `Blocked`; known absent mandatory field ⇒ `Incomplete`; changed/unauthorized plan ⇒ `Refused`. |
| **Observer/provider contract** | Core/HB provider owner + independent observer. | Versioned metric/provider scope, process/source coverage, interval boundaries, loss/gap semantics, machine/cache protocol and observation schema. | Provider/observer unavailable ⇒ `EvidenceUnavailable`/`Blocked`; known incomplete coverage ⇒ `Incomplete`; scope conflict ⇒ `Refused`. |
| **Publisher/receipt/resolver and roles** | Publishing + trust governance/CA + independent verifier governance. | Authenticated publisher and verifier/signer role policy, approved public roots/key IDs, exact receipt schema/member-set rule, resolver source, trusted time and revocation epoch. | Missing source/authority ⇒ `EvidenceUnavailable`/`Blocked`; invalid/unauthorized role, signature, member set or replay ⇒ `Refused`. |
| **D1–D7 owner decisions** | Each owner named in [owner template](PQ-COST1-owner-decision-template.md). | Completed owner answer backed by versioned source artifact, exact revision/digest, accountable approver and effective time; independent consistency review. | Blank/unapproved answer ⇒ remain `Proposed / Blocked`; never treat template prose as approval. |

## Capture record · fill only from authentic evidence

Use a new capture record per exact consumer review. Leave every blank until a real source supplies it. Do not put secret credentials/private keys in this record; use approved references and custody metadata.

| Field | Captured value/reference (blank until supplied) |
|---|---|
| Capture record ID / owner / reviewer / UTC time source | `________________________________` |
| Consumer build/artifact identity and version (only after allowed scope is approved) | `________________________________` |
| Standalone media type / schema version / contract-profile ID+version+digest | `________________________________` |
| Assessment artifact source / exact byte length / SHA-256 / custody or resolver receipt | `________________________________` |
| Plan ID+digest / baseline side / workload+cohort binding | `________________________________` |
| ExpectedContext source / attemptId / invocationId / claimId / challenge / lease expiry | `________________________________` |
| Origin correlation / subject digest / policy digest / canonical scope digest | `________________________________` |
| Provider scope / units / method version / limitations | `________________________________` |
| Expected and applied pin-set source IDs+digests | `________________________________` |
| Requirement IDs / planned sample ordinals / expected cardinality | `________________________________` |
| Evidence ID+kind+length+digest set / ordered membership | `________________________________` |
| Receipt ID+digest / signed member set / publisher source | `________________________________` |
| Verifier/signer identities+roles/key references / time and revocation source+epoch | `________________________________` |
| Canonical cache-key value or digest / D1 algorithm-version reference | `________________________________` |
| Pre-display recheck source and timestamp / cache invalidation event observations | `________________________________` |
| Consumer output status and exact displayed scope/limitations capture reference | `________________________________` |
| Refusal/status reason / evidence custody location / reviewer disposition | `________________________________` |

Do not fill this table using this checklist, historical handoffs, local hashes, a file name or producer assertion as a substitute for authentic source evidence.

## Reader-first case capture matrix

For each case, record the case ID, exact test input artifact identities, expected behavior source/version, actual consumer output bytes or approved capture reference, status/reason, cache state before/after, reviewer and custody. These rows are plans only; no case is run or passed here.

| Case | Required authentic input variant | Expected outcome to confirm | Required captured evidence |
|---|---|---|---|
| **A · Same-scope accepted display** | One complete, approved standalone baseline assessment; exact expected attempt/context/pins; all evidence and receipt members; current trust/time/revocation. | Standalone `Complete` only if all versioned gates pass. Display exact provider scope, baseline role, units, method/version, validity and limitations beside values. | Exact input/envelope/evidence/receipt digests; ExpectedContext source; authorized role/time/revocation evidence; raw consumer result and UI/API output showing scope/limitations attached; cache key and pre-display recheck references. This is not a PQ verdict. |
| **R1 · Wrong media type/version/namespace** | Authentic malformed/conflicting or supported refusal fixture supplied by contract owner. | Contradictory/unsupported claimed type/version refuses; unavailable contract registry blocks/unavailable. No PQ v1 fallback. | Input bytes/digest, expected refusal source, returned typed result/reason, evidence that no positive cache or PQ state changed. |
| **R2 · Scope/units/method mismatch** | Fixture with a deliberate conflict between declared envelope, evidence, receipt or ExpectedContext, authored and labeled by contract owner. | Known conflict `Refused`; known missing required scope field `Incomplete`; unavailable provider contract `EvidenceUnavailable`/`Blocked`. Suppress positive/numeric output. | Each conflicting artifact digest and binding; exact expected tuple; returned result/reason; display capture proving no over-broad output. |
| **R3 · Mixed attempts/subject/policy** | Contract-owner fixture with member/receipt from a distinct attempt or changed subject/policy. | `Refused`; no splice, repair or alternate attempt substitution. | Per-member tuple/receipt IDs and digests, expected original attempt authority, refusal result, unchanged prior history/cache proof. |
| **R4 · Incomplete evidence/cardinality** | Frozen approved plan plus fixture missing a planned ordinal/requirement/receipt member. | `Incomplete` for known missing item; resolver/provider outage is `EvidenceUnavailable`/`Blocked`; duplicate/collision/membership mismatch is `Refused`. | Frozen expected requirement/ordinal/cardinality source, available exact members, resolver result, exact typed status/reason, no zero-fill/substitution evidence. |
| **R5 · Expiry/revocation/freshness outage** | Authentic receipt/key/contract validity and current trusted-time/revocation source, including owner-approved expiry/revoke/unavailable variants. | Recheck before positive render; invalidate stale positives. Confirmed terminal status `Expired`/`Revoked`; unavailable freshness `EvidenceUnavailable`/`Blocked`. | Signed validity source, time/revocation epoch, prior cache identity, invalidation event, current consumer result and historical artifact custody. |
| **R6 · Altered policy/verifier/key** | Authentic changed policy digest or authority/key status fixture from owners. | Re-resolve trust and key; mismatch/unauthorized role `Refused`; unavailable authority blocks. No stale assessment reuse. | Old/new source artifact digests and authorized owner statements, cache-key difference/invalidation, recheck and result references. |
| **R7 · Standalone status copied into PQ** | Contract-owned consumer request/input attempting `Complete`/`Passed` to PQ overall `Passed` or row mutation. | Reject conversion. Preserve standalone namespace; PQ rows/decision unchanged. | Exact standalone artifact/result; consumer request and output; resulting separate PQ state or refusal capture; no COST2/G1–G5 mutation evidence. |
| **R8 · COST2 absent / pair inference** | Valid baseline-only artifact with no follow-up artifact/receipt/pair relation. | Show baseline only and “no follow-up/pair result”; no comparability/improvement/causality/target claim. | Baseline artifact identity, absence source/context as defined by owner contract, display capture, no COST2 or pair object created. |
| **R9 · Scope omitted by consumer** | Consumer pathway that cannot preserve scope and limitations, supplied as an approved review fixture. | Suppress all positive/numeric output; return a non-positive blocked/unavailable presentation. | Input tuple and the consumer output/capture showing scope loss trigger and suppression; consumer version, case owner and custody. |
| **R10 · Missing/unknown/contradictory status** | Owner-provided malformed or conflicting status/receipt/resolver fixture. | `Refused`; no `NotRun` fallback, no preference for old cached Complete. | Exact source bytes, conflict, trust resolver response, prior cache identity/invalidation and returned reason. |

Accepted/refused cases require owner-approved expected-result definitions and authentic controlled fixtures. The matrix is not authority to generate those fixtures, interact with credentials, enable capabilities or run a consumer.

## PQ status isolation assertions

Before a future capture can be called complete, verify from approved source and consumer evidence that:

- the standalone result type and media-type/version remain distinct from PQ v1 artifact/status/decision types from ingress through cache and display;
- standalone `Complete` or any `Passed`-like producer word does not update PQ `decision`, row statuses or reason codes;
- missing COST2 evidence does not become an exclusion, Passed row, pair relation, comparison or improvement;
- G1–G5 remain independently owned and unchanged by COST1 display;
- any future PQ reference is blocked absent a versioned schema/profile with explicit applicable/excluded rows, COST1 requirement/cardinality mapping, exact immutable reference and independent verifier policy.

The outcome of this checklist cannot be `PQ Passed` and cannot elevate RepairPlan `Integrated`, `BuildConfirmed` or historical status into PQ evidence.

## Evidence custody and integrity

For every artifact actually supplied in a future capture, preserve exact original bytes, byte length, digest, media type/version, source/owner role, acquisition/resolution time and trusted-time source, receipt/member set, expected attempt/scope binding and approved retention location. Store review notes and captures under the approved evidence policy; record read access and every transform. Any transform gets its own ID/digest and must not replace the original. Keep refusal and terminal evidence alongside the original attempt. Do not place secrets in logs; keep credential/key references under their designated owners.

Evidence not supplied stays blank and `EvidenceUnavailable`/`Blocked`; no negative or positive execution is inferred. A completed checklist is only a traceability aid. It is not proof that a reader ran, cache invalidation occurred, a display was correct, a receipt was valid or any COST/PQ gate passed.

## Current status, blockers and next pool

Checklist `Proposed / Blocked`; no capture data. COST1/COST2 `NotRun`. Blockers: owner-approved D1–D7 source decisions; authentic standalone contract and envelope; independent ExpectedContext and pins; baseline plan and scope; evidence provider/observer; Publisher/resolver receipt and member set; authorized verifier/signer and current time/revocation; allowed Studio consumer capture scope and version; approved fixture/custody policy. No identities, credentials, approvals, evidence, receipt or verdict are fabricated.

Next pool: Core/HB + Deployment provide versioned plan, pin, provider and evidence-boundary inputs; Publishing/trust governance provide receipt, role, time/revocation and custody contracts; Studio owner confirms a permitted non-WinUI reader/UI evidence path; independent verifier approves expected-result fixtures. Only then can a separately authorized reader-first capture be considered. Do not execute this checklist as evidence.

Evidence: [consumer scope matrix](PQ-COST1-consumer-scope-behavior-matrix.md), [consumer scope v2 review](../archive/QualificationTrustPlan/PQ-COST1-consumer-scope-v2-review.md), [D1–D7 owner template](PQ-COST1-owner-decision-template.md), [non-projection contract](PQ-COST1-nonprojection-contract.md), [assessment envelope proposal](PQ-COST1-assessment-envelope-proposal.md), [PQ v1 schema](PQ-17-20-scoped-verdict-schema.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). No shared files edited; no WinUI graph accessed.
