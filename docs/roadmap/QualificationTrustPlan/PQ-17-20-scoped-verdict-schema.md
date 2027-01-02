# PQ-17/20 · immutable scoped verdict schema v1

**Status:** `Proposed`, `Blocked` for issuance. This document defines a reader-first contract only. It does not contain a verdict, grant authority, or promote any existing `BuildConfirmed`, `CandidateOnly`, or Local result.

## Contract identity and canonical bytes

The verdict is a standalone artifact with media type `application/vnd.circuitweave.pq-scoped-verdict+json;v=1`. The writer must serialize UTF-8 canonical JSON, reject duplicate or unknown properties, and preserve the exact `unsignedBytes`, `unsignedSha256`, `signatureBytes`, and final artifact SHA. Property order and number/string forms are versioned by this schema; a reader must refuse a non-canonical re-encoding. The signature covers `unsignedBytes` and the signer key reference, not a parsed or re-created object.

The bounded reader refuses an artifact larger than 1 MiB, more than 256 evidence references, more than 7 required rows (G1–G5, COST1, COST2), an ID longer than 256 UTF-8 bytes, a digest that is not exactly 64 lowercase hexadecimal characters, or a string field containing a control character. These bounds are schema limits, not evidence of qualification.

## Required shape

```json
{
  "schema": "pq-scoped-verdict/v1",
  "verdictId": "<uuid>",
  "status": "Incomplete",
  "decision": "Incomplete",
  "subject": {
    "subjectDigest": "<sha256>",
    "subjectKind": "<candidate-kind>",
    "candidateDigest": "<sha256>",
    "manifestDigest": "<sha256>",
    "snapshotDigest": "<sha256>",
    "inputDigest": "<sha256>",
    "attemptId": "<uuid>",
    "invocationId": "<uuid>",
    "claimId": "<uuid>",
    "challenge": "<nonce-or-challenge-id>"
  },
  "scope": {
    "profile": "Qualification",
    "operation": "<operation-id>",
    "target": "<target-id>",
    "runtime": "<runtime-pin>",
    "validFrom": "<RFC3339>",
    "expiresAt": "<RFC3339>"
  },
  "policy": {
    "policyDigest": "<sha256>",
    "policyVersion": "<version>",
    "requirementsDigest": "<sha256>"
  },
  "evidence": [
    {
      "evidenceId": "<content-addressed-id>",
      "kind": "<G1|G2|G3|G4|G5|COST1|COST2>",
      "digest": "<sha256>",
      "status": "Passed",
      "attemptId": "<same subject attempt>",
      "invocationId": "<same subject invocation>",
      "claimId": "<same subject claim>",
      "subjectDigest": "<same subject sha256>",
      "policyDigest": "<same policy sha256>",
      "scopeDigest": "<canonical scope sha256>",
      "receiptId": "<signed-receipt-id>",
      "receiptDigest": "<sha256>",
      "independentSource": "<approved-source-id>",
      "limitsDigest": "<sha256>"
    }
  ],
  "rows": [
    { "id": "G1", "status": "Blocked", "evidenceIds": [], "reasonCode": "MissingApprovedDeployment" },
    { "id": "G2", "status": "Blocked", "evidenceIds": [], "reasonCode": "MissingSameAttemptTrace" },
    { "id": "G3", "status": "Blocked", "evidenceIds": [], "reasonCode": "MissingProtectedHostReceipt" },
    { "id": "G4", "status": "Blocked", "evidenceIds": [], "reasonCode": "MissingPublicationReceipt" },
    { "id": "G5", "status": "Incomplete", "evidenceIds": [], "reasonCode": "MissingIndependentChecks" },
    { "id": "COST1", "status": "Blocked", "evidenceIds": [], "reasonCode": "MissingPinnedBaseline" },
    { "id": "COST2", "status": "Blocked", "evidenceIds": [], "reasonCode": "MissingPairedCohort" }
  ],
  "verifier": {
    "verifierId": "<independent-verifier-id>",
    "role": "IndependentVerifier",
    "organization": "<approved-owner>",
    "keyId": "<trusted-key-id>"
  },
  "signer": {
    "signerId": "<approved-signer-id>",
    "keyId": "<trusted-signing-key-id>",
    "algorithm": "<approved-signature-algorithm>",
    "signature": "<base64url-signature>",
    "signedAt": "<RFC3339>",
    "expiresAt": "<RFC3339>",
    "revocationRef": "<revocation-record-id>"
  }
}
```

`status` is the artifact lifecycle and must be one of `Active`, `Expired`, `Revoked`, `Refused`, `Incomplete`, or `Blocked`; `decision` is one of `Passed`, `Rejected`, `Incomplete`, or `Blocked`. `Active` is allowed only before `expiresAt` and while the signer and verdict are not revoked. A `Passed` decision is valid only when every required row is `Passed`, every referenced evidence item is present and `Passed`, every item has the same `attemptId`, `invocationId`, `claimId`, `subjectDigest`, `policyDigest`, and `scopeDigest`, and all required signed receipts verify against the complete subject, policy, pins, and scope. `Rejected` requires a verified failed check. Missing, stale, unavailable, refused, or unrecognized required evidence produces `Incomplete` or `Blocked`; it cannot be converted to `Passed` by omission or by a producer claim.

## Row and evidence rules

* G1 covers the approved deployment/controller tuple and independent expected pins.
* G2 covers the complete observer interval, process identity/lifetime, ordered trace, loss/gap accounting, and closure for the original attempt.
* G3 covers protected Host containment, lease/session, deadline, mTLS/guest checks, and one-consume completion.
* G4 covers the approved Core/HB/Publishing/Studio tuple, exact runtime and flags, publication receipt, cancellation/expiry, stale and concurrent-writer outcomes, restart/GC, lost delivery, and `CommitUnknown` reconciliation.
* G5 covers independent semantic, RTL, physical, and implementation checks for the exact subject. Producer-reported checks are not independent evidence.
* COST1 records a pinned baseline with raw samples, units, warmup/repeat policy, machine/cache state, correlation, and outcome. COST2 records the paired follow-up cohort with one declared causal change and the same workload and pins.

Each evidence reference must resolve to immutable bytes and a signed receipt. The receipt must bind `receiptId`, evidence `kind` and `digest`, `attemptId`, `invocationId`, `claimId`, `challenge`, the complete subject tuple (`subjectDigest`, `candidateDigest`, `manifestDigest`, `snapshotDigest`, `inputDigest`), `policyDigest`, canonical `scopeDigest`, applied pins, outcome, and publication state. The evidence row repeats these bindings so a reader can reject a cross-scope join before opening the receipt. A receipt from another attempt, scope, policy, or subject; a receipt without an independent signer; or a receipt whose digest no longer matches is refused. Repeating an execution cannot fill a missing event in the original attempt.

## Refusal and lifecycle semantics

The reader refuses issuance or use on unknown schema/version, duplicate or unknown fields, non-canonical bytes, missing subject or policy digests, mismatched attempt/invocation/claim/challenge, missing or duplicate evidence IDs, receipt replay, invalid signer/verifier role, untrusted key, expired or revoked signer, scope expiry, changed pins, or an incomplete required row. It must return the reason code and keep the original artifact bytes; it must not downgrade a refusal into `CandidateOnly` or infer qualification from local hashes.

The verifier may issue a new immutable artifact for a new attempt or scope. It must never edit an issued artifact or attach it to a different BIR/candidate with a matching digest. Expiry or revocation removes current validity while preserving the historical bytes and reason. A signed execution receipt remains separate from this final verdict.

## Current PQ-17/20 gate

No approved verifier/signer identities, deployment/controller tuple, independent expected pins, signed same-attempt receipts, or complete G1–G5/COST evidence are present in the reviewed workspace. Therefore the schema is `Proposed`; issuance is `Blocked` and evidence is `EvidenceUnavailable`/`NotRun` as applicable. No verdict is issued and no writer or UI capability is activated.

The bounded negative/refusal review matrix is maintained in [PQ-17/20 negative/refusal review](../archive/QualificationTrustPlan/PQ-17-20-negative-refusal-review.md). It specifies expected outcomes for missing evidence, expiry, revocation, scope and attempt mismatch, nonce replay, unknown status, incomplete rows and bounded input violations; it does not report executed cases.

