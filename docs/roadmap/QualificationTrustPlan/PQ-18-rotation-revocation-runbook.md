# PQ-18 · Rotation and revocation runbook

## Record

- **ID:** PQ-18
- **Owner:** CA + Host + Studio trust owners, with Core verifier as reader/cross-check owner
- **Revision basis:** QualificationTrustPlan `02-authority.md` PQ-18, `04-protected-host.md` PQ-07/PQ-08/PQ-12 gate, current Core/HB and Studio handoff records reviewed for this document
- **Status:** `Proposed` / `Blocked`
- **Authority:** This runbook is a design artifact. It grants no issuer, verifier, deployment, transport, or qualification authority.
- **Scope:** Strict Independent trust lifecycle for credential, pin, lease, session and signed-receipt rotation/revocation. Standard and ExtendedLocal remain separate.

## Exact inputs

1. An approved deployment/controller tuple containing protected revision, exact SDK/root, Core/HB/runtime identities, roles, allowed paths, invocation/challenge, SID, budgets, observation plan and expiry.
2. Independent expected server and client DER SHA-256 leaf pins, delivered through an approved channel and kept separate from producer-measured documents.
3. CA-approved roots/intermediates, EKU, SAN/hostname, validity and revocation procedure, plus deployment-issued client/server credential references. The Linux CSR digest recorded in the phase document is an enrollment reference only and does not prove issuance.
4. Versioned TLS/mTLS contract and endpoint identity for the Host and Studio reader. Private keys remain in protected stores and are never placed in CLI arguments, environment dumps, projects, logs or evidence exports.
5. A live lease/session identity bound to invocation, challenge, attempt, manifest, audience, expiry and one-time nonce. The Host and Studio must retain the same-attempt correlation.
6. Immutable signed execution receipt fields covering invocation/challenge, attempt, manifest, input/snapshot identity, applied pins, outcome and publication. A receipt is separate from the final PQ-17 verdict.
7. Recovery and revocation inputs that identify the active generation, lease, session lifetime and outstanding permissions without relying on a second attempt.

## Rotation procedure

1. Freeze the current generation, manifest digest, expected pins and active lease identity in an immutable record.
2. Obtain the next CA chain and independent DER pins through the approved authority. Validate roots, EKU, SAN/hostname, validity, endpoint and key enrollment before writer use.
3. Run a reader-only check for both Host and Studio against the new generation. Keep the writer disabled until both sides agree on the same invocation scope, audience, expiry and correlation.
4. Permit two generations only within an explicitly approved overlap interval. Every use records which generation and pins were consumed.
5. Switch the writer under the existing lease and record the signed receipt with the new generation, exact pins, attempt and manifest digest.
6. Close the prior generation after the overlap interval. Preserve its immutable history and refusal decisions.

## Revocation and recovery procedure

1. Mark the revoked credential, pin generation, lease and session as unavailable before issuing any new authority.
2. Close the Linux lease and Studio `sessionLifetime`. Revoke unused permissions and reject any new publication for the revoked session.
3. Re-check revocation status before every new issuance and during recovery. An unavailable revocation source is an inconclusive check and cannot be treated as success.
4. Recovery must re-bind the original attempt, manifest, invocation/challenge, audience, expiry and expected pins. It cannot attach a receipt or verdict to another attempt.
5. Never roll back to a revoked generation. If the original outcome is unknown, preserve `CommitUnknown`/equivalent evidence and reconcile the original attempt without a second CAS.
6. Retain the prior signed receipt and revocation event as history. Expiry or revocation removes the current trust mark and does not alter historical bytes.

## Limits and refusal rules

- The two-generation window is valid only for the approved interval and scope.
- Expected pins must be independently sourced. A current handshake, local hash, CSR, producer claim, or build result cannot establish a trusted pin.
- Unknown issuer/version, wrong audience, stale or expired lease, nonce reuse, replay, revoked signer, changed SDK/file/runtime, mismatched manifest, missing correlation, or missing signed receipt must refuse issuance or publication.
- A timeout, malformed context, missing revocation source, shutdown failure, or lifetime mismatch remains `NotRun`, `EvidenceUnavailable`, or `Blocked` according to the affected scope.
- ACK or successful `Consume` confirms transport consumption only. It does not prove qualification.
- Local Integrated, CandidateOnly, BuildConfirmed, ordinary Local authority and local receipts cannot be promoted to StrictIndependent or PQ verdict.
- Native, Race, remote execution and runtime qualification acceptance are `NotRun` unless separately executed with the required authority and evidence.

## Evidence links and current basis

- [QualificationTrustPlan authority and PQ-18](02-authority.md#pq-18-rotation-и-отзыв)
- [Protected Host PQ-07/PQ-08/PQ-12 gate](04-protected-host.md#pq-0708-pq-12-pq-19--строгий-host-профиль)
- [Deployment, G1 and observer dependencies](03-deployment-capture.md)
- [Verdict scope and signed receipt requirements](06-verdict.md#pq-17--g5)
- [Current Core/HB handoff](../RepairPlan/handoff-core-hb.md)
- [Current Studio handoff](../RepairPlan/handoff-studio.md)

The handoffs establish existing reader/build scopes and preserve `AppliedRunAuthorityUnavailable` or equivalent local refusal states. They do not provide approved CA credentials, independent pins, a live ExpectedContext, a protected containment tuple, or a signed independent receipt.

## Acceptance state

- **Reader design:** `Proposed`
- **Writer integration:** `Blocked`
- **Independent authority:** unavailable
- **Qualification verdict:** unavailable
- **Runtime, tests and qualification execution:** `NotRun`

**Blocker:** No approved deployment/controller manifest, CA-issued credential set, independently delivered expected pins, live same-attempt lease/session, revocation source, protected Host containment evidence or independent signed receipt is present in the current evidence scope. This document may guide a future reader-first implementation, but it cannot close PQ-18 or activate authority.
