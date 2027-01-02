# Proposed standalone COST1 assessment envelope · 2026-12-27

- **ID:** `PQ-COST1-assessment-envelope-proposal-20261227-01`
- **Owner:** COST/Deployment contract owner; Publishing/storage owner; Host/HB evidence producer; independent observer; independent verifier and signer authority. This editor proposes a reader-first shape only.
- **Status:** `Proposed / Blocked`; COST1 `NotRun`; COST2 `NotRun`; no measurement, envelope instance, receipt or verdict issued.
- **Revisions observed:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`; HybridCPU Compilers HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`. Core local parallel changes preserved; HB `src` and scoped Studio Integration/ToolProviders status clean at check.
- **Limits:** new document only. No schema/handoff/source edits, no owner policy decision, no sample or verdict. No tests, restore, build or runtime. No WinUI or dependency graph accessed.

## Exact inputs and commands

Read [row mapping completeness review](../archive/QualificationTrustPlan/PQ-COST1-row-completeness-review.md), [row mapping review](../archive/QualificationTrustPlan/PQ-COST1-row-mapping-review.md), [verdict boundary](PQ-COST1-verdict-boundary.md), [evidence boundary](../archive/QualificationTrustPlan/PQ-COST1-evidence-boundary-review.md), [COST intake](PQ-COST-intake.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [phase 06](06-verdict.md), current [queue](README.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails.

Read-only commands: `git rev-parse HEAD`, `git status --short`, scoped `git status --short -- src`, `Get-Content` of named docs/handoff tails and scoped `rg` for COST1/2, profile, evidence, receipt, signer/publisher and refusal terms. Revisions above were rechecked. No build/test/restore/runtime/measurement command ran. Review is document-only; no live provider, credential, trust key, authority, sample or receipt was tested.

## Purpose and non-qualification boundary

This proposal describes a **separate immutable assessment artifact** for one baseline plan and one original measured attempt. It is not PQ verdict schema v1 and does not issue qualification. It can only express whether that baseline's predeclared evidence package is complete and independently reviewable under a future approved COST1 contract. Even a future accepted baseline disposition cannot imply COST2, pair comparability, improvement, causality, target attainment, G1–G5, PQ-20, or whole-Host usage outside the named provider scope.

No instance should be created until owners approve the format/version, expected context and pins, bounds, byte/signature rules, publisher/resolver, signer/verifier roles and freshness/revocation rules. Names and cardinality below are proposals, not assigned evidence IDs or evidence values.

## Proposed envelope shape (illustrative, no instance data)

```json
{
  "mediaType": "application/vnd.circuitweave.cost1-assessment+json;v=1",
  "schema": "cost1-baseline-assessment/v1",
  "assessmentId": "<owner-assigned immutable ID>",
  "contract": { "id": "<approved profile ID>", "version": "<version>", "digest": "<sha256>" },
  "purpose": "SingleBaselineAttempt",
  "qualification": false,
  "scopeClaim": "<approved provider scope and units>",
  "limitations": ["No COST2", "No pair or improvement claim", "No G1-G5 or PQ qualification"],
  "plan": {
    "planId": "<approved immutable plan ID>", "planDigest": "<sha256>",
    "cohortId": "<approved comparison label>", "side": "Baseline",
    "workloadDigest": "<sha256>", "methodId": "<versioned method ID>",
    "requirementsDigest": "<sha256>", "limitsDigest": "<sha256>"
  },
  "subject": {
    "subjectDigest": "<sha256>", "candidateDigest": "<sha256>",
    "manifestDigest": "<sha256>", "snapshotDigest": "<sha256>",
    "inputDigest": "<sha256>", "policyDigest": "<sha256>",
    "scopeDigest": "<canonical scope sha256>",
    "attemptId": "<original attempt ID>", "invocationId": "<original invocation ID>",
    "claimId": "<original claim ID>", "challenge": "<approved challenge or null by contract>",
    "originCorrelationId": "<original Origin UUID>"
  },
  "requirements": [
    { "requirementId": "<versioned COST1 requirement ID>", "required": true,
      "evidenceIds": ["<content-addressed evidence ID>"],
      "expectedCardinality": { "min": "<owner-approved count>", "max": "<owner-approved count>" },
      "observedCardinality": "<count>", "status": "<typed status>", "reasonCode": "<reason>" }
  ],
  "samples": {
    "warmupPlanEvidenceId": "<evidence ID>",
    "measuredSampleEvidenceIds": ["<ordered exact sample evidence IDs>"],
    "plannedOrdinals": ["<frozen ordinals>"],
    "unitAndSummaryMethod": "<versioned method reference>"
  },
  "evidence": [
    { "evidenceId": "<content-addressed ID>", "requirementIds": ["<requirement ID>"],
      "kind": "<versioned kind>", "digest": "<sha256>", "lengthBytes": "<bounded length>",
      "attemptId": "<same original attempt>", "invocationId": "<same invocation>",
      "claimId": "<same claim>", "subjectDigest": "<same subject>",
      "policyDigest": "<same policy>", "scopeDigest": "<same scope>",
      "receiptId": "<signed receipt ID>", "receiptDigest": "<sha256>" }
  ],
  "publisher": { "publisherId": "<approved identity>", "role": "<approved role>", "keyId": "<trusted key>" },
  "verifier": { "verifierId": "<independent identity>", "role": "<approved role>", "keyId": "<trusted key>" },
  "signer": { "signerId": "<approved identity>", "role": "<approved role>",
    "keyId": "<trusted key>", "algorithm": "<approved algorithm>",
    "signedAt": "<trusted timestamp>", "expiresAt": "<approved expiry>",
    "revocationRef": "<trusted revocation reference>" },
  "disposition": "<owner-approved baseline-only enum>",
  "reasonCode": "<typed reason>",
  "unsignedBytes": "<exact canonical bytes by approved framing>",
  "signature": "<signature over exact approved domain>",
  "artifactDigest": "<sha256 of exact final bytes>"
}
```

This is a field inventory only. It intentionally supplies no concrete ID, digest, count, bound, signature, result or approval. Owners must decide whether canonical JSON and signature are inline or detached; exact canonicalization, unsigned-byte projection, domain separation and final-artifact digest framing are unresolved. Do not copy PQ verdict v1's 1 MiB/256-ref limits as COST raw-byte bounds.

## Proposed baseline requirements and cardinality decisions

`C1`–`C9` are temporary proposal labels from the completeness review, not approved IDs. Owners must version them and set numeric cardinality/bounds; placeholders must never be treated as defaults.

| Requirement | Required evidence and binding | Cardinality proposal needing approval | Refusal / missing evidence |
|---|---|---|---|
| `C1 Plan/workload` | Frozen plan, baseline side, exact workload/request/project/snapshot/input, command, source revision/dirty state, expected output and units. | One plan artifact per assessment; its digest referenced by all included samples. | Missing approved plan/cohort ⇒ EvidenceUnavailable/Blocked; missing frozen field ⇒ Incomplete; changed plan ⇒ Refused. |
| `C2 Subject and expected pins` | Independent ExpectedContext and expected/applied tool/runtime/deployment/provider pins, subject/policy/scope, attempt/invocation/claim/challenge and Origin correlation. | Exactly one original attempt tuple; pin manifests have owner-defined count and order. | Missing independent authority/pins ⇒ EvidenceUnavailable; mismatch, cross-attempt join or replay ⇒ Refused. |
| `C3 Machine/cache` | Declared protocol and separate observed machine/cache state with source and interval. | One protocol artifact plus enough observed records for every planned measured interval; exact count owner-set. | Unavailable provider ⇒ EvidenceUnavailable; missing planned observation ⇒ Incomplete; verified mismatch ⇒ Refused/non-accepted. |
| `C4 Warmup/repeat method` | Frozen warmup and measured ordinals, order, interval boundaries, units, failure/outlier/summary rules. | One immutable method/plan; one unique outcome for each planned ordinal. Warmup samples separately typed. | Absent/duplicate ordinal ⇒ Incomplete or Refused as specified; post-result method mutation ⇒ Refused. |
| `C5 Raw samples` | Exact bytes/digest/length and per-sample raw counters, monotonic frequency/ticks, outcomes/reasons, explicit availability and interval semantics. | Owner must choose per-sample IDs or a single aggregate with a signed ordered member list; all planned members must resolve. No silent omissions. | Missing planned sample ⇒ Incomplete; provider unavailable ⇒ EvidenceUnavailable; malformed/digest mismatch/overflow/duplicate/replay ⇒ Refused. |
| `C6 Coverage and scope` | Provider/scope, process/source tree, interval, loss/gaps and closure, observer identity and coverage digest. | At least one exact coverage record for the declared metric scope and full measured intervals; whether shared receipt is allowed must be decided. | Unknown/partial coverage ⇒ Incomplete; unavailable observer ⇒ EvidenceUnavailable; overstated scope ⇒ Refused. |
| `C7 Correlation/lifecycle` | Same original attempt for plan, every sample and outcome; cancellation/expiry/CommitUnknown preserved with that attempt. | Exactly one attempt for this artifact; no substituting another attempt. | Cross-attempt evidence/replay ⇒ Refused; `CommitUnknown` unresolved ⇒ incomplete/blocked according to approved contract, never retry CAS. |
| `C8 Publisher receipt` | Immutable exact-byte resolution and signed receipt binding a declared list of evidence IDs/kinds/digests/lengths/cardinality plus complete same-attempt tuple, pins, scope and outcome. | Owner must select one receipt per evidence item or one receipt covering an exact signed set; no implicit reuse. | Missing resolver/receipt ⇒ EvidenceUnavailable/Blocked; altered bytes, wrong tuple, duplicate or replay ⇒ Refused. |
| `C9 Independent review` | Requirement-by-requirement verifier record, trusted time/revocation check and baseline-only disposition. | One verifier decision per assessment; signer may be separate or same role only by explicit authority policy. | Missing role authority/time/revocation ⇒ EvidenceUnavailable/Blocked; invalid signature or unauthorized role ⇒ Refused. |

## Roles, status and refusal contract requiring owner approval

Proposed separation (not an authority grant):

- **Producer/observer** creates raw measurements and coverage records; it cannot self-assert an accepted assessment.
- **Publisher** retains and resolves exact immutable evidence bytes and issues a receipt only under a versioned source/role contract. Transport ACK is not publication evidence.
- **Independent verifier** resolves every evidence ID, checks completeness/cardinality, exact attempt/context, pins, limits, scope, trusted time and revocation, then records a disposition.
- **Assessment signer** signs exact canonical assessment bytes under a versioned role/profile authority. Owners must decide if this must be distinct from publisher and verifier; no role is considered approved here.

Proposed typed outcomes: `Complete` (evidence complete only; not qualification), `Incomplete` (known required item absent), `EvidenceUnavailable` (external provider/authority/time/resolver absent), `Blocked` (gate not satisfied), `Refused` (malformed, mismatch, replay, unauthorized, over-bound or integrity failure), `Cancelled`, `Expired`, and `Revoked`. Owners must decide final enum names and transitions. Preserve original bytes and terminal history. Expired/revoked artifacts lose current validity; no downgrade or rewriting. A complete label is not a performance success or threshold pass unless a separately approved method defines that claim.

The contract must refuse unknown schema/version, duplicate/unknown fields, noncanonical bytes, duplicate evidence IDs/ordinals, unresolved references, wrong attempt or subject/policy/scope, invalid signature or role, stale/expired/revoked authority, missing mandatory sample, incomplete observer coverage, bound overflow/truncation, digest drift, unauthorized plan change, and receipt replay. It must distinguish known missing evidence from unavailable provider/authority and preserve the original terminal attempt. No numeric threshold, limit, trusted identity, pin or verdict is provided here.

## Hard projection firewall

This artifact has no PQ `decision` field. `qualification=false`, `purpose=SingleBaselineAttempt`, and the limitations are proposed explicit markers; owners must decide their canonical representation and signature coverage. Any downstream UI/export must render it as a COST1-only baseline assessment with scope and limitations visible.

- It cannot be wrapped, copied or mapped to PQ `decision=Passed` under schema v1.
- It cannot mark G1–G5 passed, excluded or not applicable.
- It cannot populate COST2, create a pair relation, imply a follow-up, or establish improvement, causality, whole-Host cost or target attainment.
- COST2 requires a distinct follow-up attempt, independent evidence/receipt, and separately approved assessment-level pair relation. COST1 evidence IDs remain bound to the baseline attempt.
- Any future PQ reference to this artifact needs versioned profile applicability/exclusion, row requirement/cardinality mapping and status-propagation rules; a matching digest alone is insufficient.

## Blockers and next pool

Current state: COST1/COST2 `NotRun`; no envelope instance or evidence exists. External blockers: approved baseline plan/workload/cohort and metric scope; independent pins and same-attempt Host ExpectedContext; raw provider and complete observer coverage; approved preallocation/per-record/aggregate bounds; durable exact-byte publisher/resolver; signer/verifier role/key authority and trusted time/revocation; canonical-byte/signature framing decision; versioned disposition and receipt cardinality; independent review authority. Existing COST numeric proposals remain unapproved.

Next pool: COST/Deployment, Publishing, Host/HB, observer and trust owners version the fields, requirement IDs, cardinalities, bounds, byte/signature profile, roles and outcome transitions. Then PQ schema/profile owners review a non-qualification reference mapping without editing v1 by implication. Only after approvals and actual external evidence arrive can a reader review or measurement be considered. No measurement, COST2, pair or qualification is authorized by this proposal.

Evidence: [row completeness review](../archive/QualificationTrustPlan/PQ-COST1-row-completeness-review.md), [row mapping review](../archive/QualificationTrustPlan/PQ-COST1-row-mapping-review.md), [verdict boundary](PQ-COST1-verdict-boundary.md), [evidence boundary](../archive/QualificationTrustPlan/PQ-COST1-evidence-boundary-review.md), [COST intake](PQ-COST-intake.md), [PQ schema](PQ-17-20-scoped-verdict-schema.md), [phase 06](06-verdict.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md). No shared file edited; no WinUI graph accessed.
