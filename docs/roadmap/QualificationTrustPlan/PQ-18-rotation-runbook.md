# PQ-18 · credential rotation and revocation runbook draft

## Record

- **ID:** `PQ18-ROTATION-RUNBOOK-20261227-01`
- **Owner:** CA + Host/Deployment + Studio trust owners; Core verifier reviews reader bindings.
- **Revision basis:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio `76ffca4459ac417b072cc06288601538a0dad062`.
- **Status:** `Proposed`; live rotation/revocation `Blocked`; runtime `NotRun`.
- **Scope:** reader-first lifecycle design for trust generations, credentials, pins, leases, sessions and receipts. No authority or credential is issued here.

## Inputs and ownership

Every future handoff must be immutable bytes with exact length and SHA-256, owner, role, source, revision, audience, scope, attempt correlation and validity/revocation state.

| Input | Owner | Required reader check | Current state |
|---|---|---|---|
| Approved G1 deployment/controller tuple and independent expected pins | Deployment/controller + issuer | Signature/key role, audience, invocation/challenge/attempt, SDK/root/Core/HB/runtime pins, allowed paths, lease and expiry | Missing; `Blocked` |
| CA roots/intermediates, credential references, DER pins, EKU/SAN and revocation source | CA + credential owner | Chain, endpoint identity, independently delivered pins, validity and current revocation | No approved credentials/pin package; `EvidenceUnavailable` |
| Host generation/window and lease lifecycle contract | Host/Deployment | Active generation, overlap eligibility, issuance cutover, lease-to-session correlation, shutdown result | Owner decision missing; `Proposed` |
| Studio generation selection/session lifetime contract | Studio | Expected peer pin, one-use consume, generation binding, cancellation/revocation propagation and terminal result | Owner decision missing; `Proposed` |
| Original-attempt receipt and recovery source | Host + Studio; verifier checks | Exact immutable receipt bytes, digest/signature, attempt/invocation/challenge/claim, scope, policy, pins and outcome | Missing; `EvidenceUnavailable` |

Credential secrets stay in approved protected stores. This draft carries no private key, credential, trust anchor, actual pin, approval, or receipt.

## Lifecycle gates

### 1. Prepare next generation · Proposed

CA issues the next credential chain and a separately delivered expected-pin set. The package identifies generation ID, issuer/key, audience, endpoints, validity, revocation source, intended scope and exact credential-reference bytes. Host and Studio readers validate the new generation while the writer still uses the active generation.

**Reader gate:** both readers verify their own side's pins and the peer identity against the same approved generation/scope. Unknown issuer, audience, key, pin, schema, validity or revocation status refuses. A current handshake, local hash or CSR is not an expected-pin source.

### 2. Two-generation overlap · Proposed, window unselected

Overlap is permitted only after CA, Deployment/Host and Studio approve one explicit time interval, scope, generation pair and audit rule. No duration is selected in this draft. During overlap, every operation must bind the consumed generation to the original invocation, challenge, attempt, audience and lease/session. Readers must reject generations outside the approved interval.

**Writer gate:** remain disabled until both Host and Studio readers accept the next generation and the same scope/pins. If either side cannot establish generation identity or freshness, refuse new issuance and preserve the active last-known state without silently selecting another generation.

### 3. Cutover and old-generation retirement · Proposed

The authorized owner records cutover against an approved generation and exact scope. New issuance selects only the approved current generation. Existing in-flight operations follow an owner-approved drain rule; the old generation cannot be retired while an allowed operation still depends on it. Close overlap only after the required readers confirm retirement and the audit record captures which generation each operation consumed.

The overlap duration, drain deadline, clock source/tolerance, and behavior for a long-running operation are **owner decisions**, not defaults in this draft.

### 4. Revocation and shutdown · Proposed

On a trusted revocation event, the CA/revocation owner supplies the exact revoked identity/generation and freshness evidence. Host maps it to the matching lease and stops new issuance; Studio maps it to the matching session lifetime and stops new consume/publication. Each side returns an explicit closed, refused, or closure-unconfirmed observation bound to the same attempt/session.

If the revocation source is unavailable, stale, contradictory or untrusted, do not treat that as a good status. Refuse new protected operations and mark the affected check `EvidenceUnavailable` or `Blocked` until the owner-defined recovery procedure resolves it. The precise stale threshold and source-outage policy require CA/Deployment approval.

### 5. In-flight operation handling · Proposed

Each in-flight operation retains its original generation and attempt binding. A cutover does not rewrite its pins. On revocation during an operation, the approved owners define whether it is canceled, drained or marked outcome-unknown; this draft selects no policy. Never retry a consume, publication or CAS based only on a transport timeout. Preserve the original attempt and use only an approved read-only reconciliation path.

The system must distinguish `Consumed`, `Completed`, `Failed` and `Unknown` if owners approve those terms. ACK/transport consumption alone does not establish completion or qualification. Post-ACK failure, cancellation, shutdown failure and uncertain peer receipt remain separately observable outcomes.

### 6. Recovery and re-enrollment · Proposed

Recovery queries the original attempt using the same invocation, challenge, attempt, claim, subject, policy, scope and generation pins. No new attempt may repair missing evidence or be attached to the original receipt. Recovery refuses if the original identity, generation, revocation state or authoritative outcome source is unavailable.

Re-enrollment requires a new owner-approved credential reference and independent expected pins. A revoked generation cannot be restored by rollback. Previous receipts and revocation events remain immutable history; current validity is recalculated from freshness and revocation state.

### 7. Audit receipt and reader transfer · Proposed

The approved receipt schema should bind exact canonical receipt bytes and byte length/SHA-256; issuer/signer and key reference; generation; audience/scope; invocation/challenge/attempt/claim; prior and next pin-set digests; validity and revocation check time/source; lease/session shutdown; in-flight outcome; recovery reference; and refusal/closure result. The trusted signer, canonical encoding, retention, privacy and size bounds remain owner decisions.

Before a reader admits a rotated/revoked result, it verifies the signature over exact bytes, signer role and revocation, complete original-attempt tuple, scope, both reader decisions, lease/session outcome and receipt digest. Missing fields or disagreement leaves `Blocked`/`EvidenceUnavailable`. PQ-17/20 receives a separate evidence reference; this runbook never creates a verdict.

## Refusal matrix

| Condition | Reader result |
|---|---|
| Missing G1 tuple, independent pins, issuer/key or audience | `Blocked`; no writer activation |
| Unknown, expired, revoked or unverifiable credential/generation | Refuse new issuance/use; `Blocked` |
| Overlap interval not approved or generation outside approved scope/window | Refuse generation selection; `Blocked` |
| Revocation source stale/unavailable or state contradictory | `EvidenceUnavailable`; do not infer valid |
| Lease/session shutdown not confirmed | Preserve `Unknown`/closure-unconfirmed; refuse new use and recovery promotion |
| Attempt, invocation, challenge, claim, subject, policy, scope or pin mismatch | Refuse cross-attempt/cross-scope join; preserve original receipt |
| ACK or Consume observed without terminal outcome | Record consumption only; do not mark completed or qualified |
| Receipt missing, unsigned, malformed, digest-mismatched or replayed | `EvidenceUnavailable` or refusal according to approved reader mapping |
| Recovery would require a second consume/publication/CAS or a new attempt as substitute | Refuse; require owner-approved original-attempt reconciliation |

## Limits and approval points

No numerical overlap window, revocation freshness threshold, shutdown timeout, in-flight drain deadline, retry count, receipt size, retention period or clock tolerance is approved here. Owners must set and sign these values in a versioned policy before implementation or activation. Existing component limits in PQ-07/08 readers do not define PQ-18 lifecycle limits.

## Evidence and current status

- Planning inputs: [PQ-18 authority phase](02-authority.md#pq-18-rotation-и-отзыв), [PQ-07/08 protected Host gate](04-protected-host.md), [PQ-02 pins](PQ-02-role-pin-schema.md), [PQ-02 ↔ PQ-07/08 ↔ PQ-18 reader cross-reference](PQ-02-pq07-pq18-reader-cross-reference.md), [PQ-18 reader recheck](PQ-18-reader-recheck.md), and current Core/HB and Studio handoffs.
- Revisions: Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio `76ffca4459ac417b072cc06288601538a0dad062`.
- Commands: read-only `Get-Content`, `rg`, `git rev-parse HEAD`, scoped `git status --short`, `git worktree list`. No build, tests, restore or runtime was run.
- Evidence: design links above only. No CA credentials, approved pins, owner decisions, live lease/session, revocation event, signed receipt or qualification verdict was supplied.
- **Status:** runbook `Proposed`; deployment/credential and live rotation `Blocked`; revocation evidence `EvidenceUnavailable`; tests/restore/runtime `NotRun`.
- **Blockers:** CA-approved chain/credential references and revocation source; Deployment G1 tuple and independent pins; Host and Studio generation/window, in-flight and shutdown decisions; original-attempt receipt and recovery owner; approved bounds and signer/canonicalization contract.

## Next owner handoff

1. CA + Deployment: provide the signed G1/credential and pin-generation contract, including revocation-source freshness and the proposed two-generation interval.
2. Host + Studio: specify cutover, in-flight shutdown, one-use/session lifetime, uncertain ACK and original-attempt recovery outcomes.
3. Independent verifier/Core: define the reader receipt byte/signature contract and the transfer fields required by PQ-17/20.
4. After owners agree, perform reader-only contract review; only after `ReaderReady` may a writer plan be proposed. Live exercise remains separately blocked on approved credentials, observer evidence and runtime authorization.
