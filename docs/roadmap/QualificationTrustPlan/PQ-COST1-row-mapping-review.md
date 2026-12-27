# COST1 row applicability and publisher/verifier mapping review · 2026-12-27

- **ID:** `PQ-COST1-row-mapping-review-20261227-01`
- **Owner:** PQ profile/schema owner + COST/Deployment + Publishing + independent verifier/qualifier; Host/HB owns same-attempt evidence source, observer owns coverage, Studio owns originating correlation propagation.
- **Status:** `Proposed / Blocked`; COST1 `NotRun`; COST2 `NotRun`; G1–G5 `NotRun` in this review; no assessment or verdict issued.
- **Revisions observed:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core contains parallel local edits, preserved. HB `src` and scoped Studio Integration/ToolProviders status were clean when checked.
- **Limits:** document-only row/mapping review. No schema, shared review, source or handoff edited; no measurement, receipt, verdict or status promotion. No tests, restore, build or runtime. No WinUI or dependency graph accessed.

## Exact inputs and commands

Read current [QualificationTrustPlan queue](README.md), [COST1 verdict boundary](PQ-COST1-verdict-boundary.md), [COST1 evidence boundary](PQ-COST1-evidence-boundary-review.md), [COST1 standalone review](PQ-COST1-standalone-review.md), [COST intake](PQ-COST-intake.md), [PQ-17/20 schema v1](PQ-17-20-scoped-verdict-schema.md), [PQ-17/20 verdict review](PQ-17-20-verdict-review.md), [phase 06](06-verdict.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

Commands/outcomes: read-only `git rev-parse HEAD`, `git status --short`, scoped `git status --short -- src`, `Get-Content` of named inputs and fresh handoff tails, scoped `rg` for COST1/2, applicability, row/evidence IDs, receipt cardinality, publisher/verifier/signer and status terms. HEADs are listed above and were rechecked. No build/test/restore/runtime/measurement command ran. This maps declared document contracts only; no live provider, key, credential, sample, receipt or authority was available or tested.

## What schema v1 expresses, and what it cannot express

Schema v1 has seven fixed required row IDs: G1–G5, COST1 and COST2. The example initializes COST1 as `Blocked` with `MissingPinnedBaseline`, and COST2 separately as `Blocked` with `MissingPairedCohort`. Each row has only `id`, `status`, `evidenceIds` and `reasonCode`; no profile ID/version, applicable-row set, explicit exclusion, row requirement ID, or cardinality declaration is present. Each evidence reference has one `evidenceId`, `kind`, digest/status, attempt tuple, subject/policy/scope digests, one receipt ID/digest, independent source and limits digest. The schema requires references to immutable bytes and signed receipts, but the row-to-subrequirement/receipt relation and whether receipt reuse is allowed are unspecified.

The contract says artifact `decision=Passed` is valid only when **every required row** is Passed and every referenced evidence item is present/Passed with same-attempt bindings and valid receipts. Phase 06 separately requires each claimed profile to declare its applicable rows and justify exclusions. Consequently, a COST1 row could syntactically contain `status=Passed` and evidence IDs, but schema v1 does not provide a valid, auditable way to declare a baseline-only profile where COST2 and G1–G5 are excluded. Since those IDs are fixed in the schema and absence cannot mean exclusion, a `Passed` overall decision would either assert qualification beyond the COST1 assessment or rely on unexpressed applicability. **Do not issue or display a PQ `decision=Passed` for COST1 alone.** Keep any future baseline-only disposition in a separately versioned COST1 artifact until owners define a compatible explicit profile/exclusion contract.

Even if a future profile makes COST1 applicable and other rows explicitly excluded, owners must say whether that profile is a qualification profile at all. A row-level COST1 pass is not equivalent to a PQ verdict pass. COST2 remains its own row and needs its own follow-up attempt/receipt and approved pair relation. Do not copy baseline IDs into COST2 or use a cohort string as a pair join.

## Proposed row and status mapping (not approved)

| Situation | COST1-only artifact | COST1 row in current PQ v1 | Overall PQ `decision` | Required refusal/guard |
|---|---|---|---|---|
| No approved plan, workload/cohort, provider, authority or receipt source | `Blocked` or `EvidenceUnavailable` with reason under a future contract; currently `NotRun` | Keep `Blocked` with concrete reason (v1 example: `MissingPinnedBaseline`) | `Blocked`/`Incomplete` under applicable missing-evidence semantics; never Passed | No fabricated evidence IDs, pins, cohort or status. |
| Known required planned sample/field absent or coverage incomplete | `Incomplete` | `Incomplete`/`Blocked`, reason names exact missing requirement | Not Passed | Do not fill missing sample from another attempt or omit requirement. |
| Malformed bytes, digest/tuple mismatch, wrong scope/role, duplicate/replayed ref or confirmed unauthorized evidence | `Refused` / typed terminal lifecycle state | Refused/terminal outcome must propagate under a future versioned row-status contract; v1 does not fully specify that mapping | Not Passed | Preserve artifact bytes and refusal reason; no downgrade to CandidateOnly or Blocked-as-success. |
| Complete baseline evidence under approved COST1 contract, independently reviewed | Separate baseline-specific disposition only | A future row may be `Passed` only after a versioned row mapping, exact required IDs/cardinality and trusted receipts exist; current schema is insufficient to claim this alone | No PQ `Passed` from COST1 alone | Must not imply COST2, pair, improvement, G1–G5 or qualification. |
| COST1 valid, COST2 absent | Baseline assessment can stand alone | COST1 evidence must not appear in COST2 `evidenceIds`; COST2 remains separately `Blocked`/`Incomplete` as the profile specifies | No overall Passed unless a versioned profile explicitly scopes the decision and every applicable row gate is met | Never infer a pair from one side or from `cohortId`. |
| COST1 expired/revoked after issuance | Preserve historical bytes and terminal reason; current validity is lost | Current schema says artifact lifecycle can be Expired/Revoked, but exact row projection/recheck policy is unresolved | No current positive decision from stale/revoked trust | Require trusted time/revocation input and explicit projection; do not mutate signed bytes. |

`Incomplete` describes known missing required evidence; `EvidenceUnavailable` describes unavailable external provider/authority/receipt/time source. `Blocked` is a gate disposition, not a positive state. `Refused` is for invalid or unauthorized evidence. Owners must version exact propagation to artifact `status`, `decision`, row status and reason code; this review does not choose a value where v1 is silent.

## Required versioned decisions

| Decision | Owner / dependency | Minimum decision and artifact fields | Fail-closed behavior while unresolved |
|---|---|---|---|
| **Profile applicability and exclusions** | Qualification profile owner + Independent verifier; first | Profile ID/version/digest; exact applicable required row IDs; explicit excluded row IDs and reason/authority; whether the resulting artifact is a qualification verdict or a scoped non-qualification assessment. Bind to scope/policy/requirements digests. | Do not treat omission, empty IDs, or COST1-only evidence as “not applicable”; no positive qualification decision. |
| **COST1 subrequirements and evidence IDs** | COST measurement owner + Publishing + verifier; after frozen COST1 contract | Immutable requirement IDs for pinned baseline plan/workload, machine/cache, method/warmups/repeats, raw sample set/outcomes, metric scope/observer, and receipt/authorization. For each, exact evidence ID, kind, digest, byte length, attempt tuple and receipt ID/digest. | Missing known required ID ⇒ Incomplete; unavailable source/resolver ⇒ EvidenceUnavailable/Blocked; mismatched/collision/replay ⇒ Refused. No ID or sample is invented. |
| **Cardinality and receipt relation** | Publishing + COST owner + independent verifier | Required minimum/maximum counts for each requirement and sample ordinal; rules for one artifact containing many samples; whether a receipt may cover multiple evidence IDs; if yes, exact signed list/cardinality; unique identity and no duplicate/replay rule. State how `limitsDigest` covers method and bounds. | Unspecified cardinality is not complete. Reject duplicate ID/ordinal or receipt alias/replay; do not use the global 256-ref verdict cap as raw COST limit. |
| **Publisher and immutable resolver** | Publishing/storage owner + Host; depends on durable bounded sink and original attempt ExpectedContext | Publisher identity/role/source; exact-byte retention, digest/length, resolver URI or authority, lifetime and trusted-time checks; signed receipt binds evidence IDs/kinds/digests, attempt/invocation/claim/challenge, complete subject, policy, canonical scope, applied pins and outcome. | Transport ACK or local hash is not a receipt. Missing resolver/source ⇒ EvidenceUnavailable/Blocked; altered bytes, wrong attempt or replay ⇒ Refused. |
| **Verifier/signer separation and authority** | Independent verifier governance + CA/trust owner; depends on approved keys/time/revocation | Define who verifies COST1 content and who signs evidence receipt versus assessment/verdict; key-to-person/org/role/profile mapping; whether roles must be distinct; signature framing/algorithm; authorization and revocation/freshness checks. | Mathematical signature without approved role binding is not admission. Missing authority/time/revocation ⇒ Blocked/EvidenceUnavailable; invalid or unauthorized signature ⇒ Refused. |
| **Standalone artifact to PQ row projection** | PQ schema owner + Publishing + Independent verifier; after all above | Versioned reference format that preserves signed standalone bytes; exact row mapping/status/reason and applicable profile; no rewriting/re-signing evidence under another attempt. Clarify whether only COST1 row may be Passed in a non-qualification profile or whether schema version changes. | Current v1 cannot make COST1-only `decision=Passed`; keep qualification decision non-positive/Blocked or do not issue verdict. |

## Scope and non-implications

A future accepted COST1 row can only mean that its predeclared baseline evidence requirements were met for one approved scope and original attempt. It cannot establish:

- G1 deployment/controller approval or independent expected pins;
- G2 complete observer interval, process tree, ordered trace, or no-loss closure;
- G3 protected Host, TLS/mTLS, lease, guest checks or one-consume;
- G4 publication lifecycle, restart, concurrent writers, lost delivery or `CommitUnknown` reconciliation;
- G5 independent semantic, RTL, physical or implementation checks;
- COST2, a baseline/follow-up pair, comparability, improvement, causal effect or target attainment;
- whole-Host/graph/publication cost outside the named provider scope; or
- a PQ-20/qualification result.

The pair proposal requires distinct baseline/follow-up attempts with separate signed per-attempt receipts joined by an assessment-level pair relation and invariant checks. COST1 evidence remains bound to its own attempt; no cross-attempt substitution or flattening. COST intake numeric caps are still Proposed/unapproved. PQ verdict bounds of 1 MiB and 256 references are bounds on that envelope, not approved raw COST artifact/sink caps.

## Current state, blockers and next pool

Current state: COST1/COST2 and G1–G5 remain `NotRun`; no raw samples, standalone assessment, independent receipt or verdict were reviewed. Static finding is concrete: v1 can name a COST1 row and list evidence IDs, but has no explicit applicability/exclusion profile or COST1 requirement/cardinality mapping, and its overall `Passed` decision is qualification-wide across required rows. Publisher, receipt resolver, signer/verifier role binding and trusted-time/revocation authorities are also unavailable/unapproved.

External blockers: COST/Deployment baseline plan, cohort and approved limits; Host/HB exact same-attempt source/ExpectedContext; observer coverage and scope provider; durable bounded publisher/receipt resolver; independent expected pins; authority-approved publisher/verifier/signer keys and freshness/revocation; profile owner’s applicable-row/exclusion contract; schema owner’s row/evidence mapping.

Next pool: profile and schema owners version an applicability/exclusion contract and decide whether COST1-only output is a non-qualification artifact; COST/Publishing/verifier then freeze exact subrequirement IDs, evidence/receipt cardinality and role binding. After those decisions and external inputs exist, do a static compatibility review of a proposed v2 or explicit non-qualification envelope. No measurement, verdict, COST2 or qualification before those gates.

Evidence: [COST1 verdict boundary](PQ-COST1-verdict-boundary.md), [COST1 evidence boundary](PQ-COST1-evidence-boundary-review.md), [COST1 standalone review](PQ-COST1-standalone-review.md), [COST intake](PQ-COST-intake.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [verdict review](PQ-17-20-verdict-review.md), [phase 06](06-verdict.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). No shared files edited; no WinUI graph accessed.
