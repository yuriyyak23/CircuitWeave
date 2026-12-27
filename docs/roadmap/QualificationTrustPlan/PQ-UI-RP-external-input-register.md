# UI-RP external readiness input register

- **ID:** `UI-RP-external-input-register-20261227-01`
- **Owner:** Studio Integration/UIv2 reader; supplying owners listed per row
- **Status:** `Proposed / ReaderReady (static) / Blocked (live)`
- **Scope:** register only. No credential, authority, provider, writer, capability or verdict is created.

| Contract | Supplying owner | Required artifact/input | Freshness and binding | Refusal / capability-off behavior |
|---|---|---|---|---|
| PQ-02 | Deployment-controller + issuer | Approved deployment tuple, policy/version, audience, issuer grant, nonce and challenge | Trusted UTC window; exact invocation/attempt/correlation/scope; nonce one-shot | Missing, expired, replayed or mismatched grant ⇒ typed refusal; capability Off; no downgrade |
| PQ-02 | Pin issuer + independent verifier | Ordered expected-pin set with source role, exact byte length/SHA and independent source reference | Same correlation and attempt; no producer-derived or handshake-derived pin | Missing/non-independent/mismatched pin ⇒ `EvidenceUnavailable`/refusal; capability Off |
| PQ-02 | CA/endpoint owner | Credential references, CA chain, EKU/SAN, revocation source and approved DER references | Current generation and revocation status; rotation window explicitly bounded | Unknown revocation or stale generation ⇒ `Blocked`; no local certificate promotion |
| PQ-07 | Host/Studio transport owner | TLS 1.3 mTLS deployment credentials, ALPN binding and independent client/server leaf DER pins | Pin pair bound to endpoint and deployment generation; client leaf checked against raw DER | Missing pin/credential, TLS mismatch or invalid chain ⇒ `Refused`/`Blocked`; capability Off |
| PQ-07 | Host | Exact `ExpectedContext` and fresh challenge containing invocation, attempt, manifest/runtime/supervisor/producer/request pins | Same attempt and session lifetime; no context reconstruction from producer output | Context mismatch, timeout, cancellation or replay ⇒ one-consume refusal; no retry |
| PQ-07 | Studio reader | `CW-G3-SESSION/1` plus one HMAC-authenticated `CW-G3-PINS/1` frame and ACK outcome | One frame, bounded payload, ACK only after reader/publication validation | HMAC/shape/trailing-frame failure ⇒ `Refused`; session remains consumed; capability Off |
| PQ-08 | Deployment + Host/HB supervisor | Signed launcher/deployment, pinned image/runtime, UID/GID/cgroup policy, exclusive IPC and child-lifetime evidence | Same live attempt; independently observed final guest, not intermediary PID/WSL wrapper | Missing containment or lifetime evidence ⇒ `Blocked / EvidenceUnavailable`; writer unavailable |
| PQ-08 | Host authority | Live lease/session, deadline, cancellation and revocation state | Lease tied to original invocation/attempt and authority generation | Stale/expired/revoked lease ⇒ terminal `Blocked`; no new claim or second CAS |
| PQ-17/20 | Independent observer/verifier | Signed same-attempt G1–G5/COST receipts, evidence IDs, limits and scope bindings | Immutable bytes; same subject/policy/scope/attempt, `claimId` and challenge; validFrom/expiresAt and signer revocation checked | Missing, cross-attempt, expired or revoked evidence ⇒ `Incomplete`/`Blocked` or verdict refusal; no Passed |
| PQ-17/20 | Decision publisher | Immutable verdict artifact, canonical bytes, signer/verifier identity, expiry and revocation reference | Cannot edit or rebind an issued verdict; expiry checked at read time | Invalid/incomplete verdict ⇒ retain historical bytes, capability Off |

## Reader handling

The reader records each row as `Available`, `Missing`, `Expired`, `Revoked`, `Incompatible` or `Unverified` with owner, correlation, observed time and bounded artifact reference. Security/schema/refusal conditions take precedence over freshness, custody and completeness. Missing inputs never become provider approval through passive equality or local hashes.

No row may downgrade an explicit Strict request to Standard/ExtendedLocal, and no historical, local or producer-supplied artifact may satisfy an independent row. A terminal refusal, expiry, revocation, cancellation or unknown commit remains capability-off for its original tuple; recovery requires a new approved invocation/attempt/correlation and fresh nonce/challenge.

## Closure summary

The register is reader-checkable without granting authority. For each row the reader can classify `Available`, `Missing`, `Expired`, `Revoked`, `Incompatible` or `Unverified`, and can retain owner, correlation, observed time and bounded artifact reference. The live authority fields required to leave `Missing` are the approved deployment/policy version, audience, issuer/verifier identity, invocation, attempt, correlation, claim/challenge or nonce, expiry, ordered independent pins, credential/DER references, lease/session generation, supervisor/runtime pins, exact `ExpectedContext`, and same-attempt evidence receipts.

The terminal-state rule is persistent: `Refused`, `Expired`, `Revoked`, `Cancelled` and `CommitUnknown` remain in append-only history and keep capability `Off` for their original tuple. A later refresh cannot resurrect them. Recovery requires a new approved attempt, new correlation and fresh nonce/challenge; an authenticated `CommitUnknown` read is outcome recovery only and never a second CAS or capability grant.

Current closure is `ReaderReady (static) / Blocked (live)`. No live authority, approved credential/DER package, supervisor, lease, `ExpectedContext` or signed verdict evidence is present. No writer activation, capability promotion, tests, restore or runtime execution is claimed.

`ReaderReady (static)` means only that the schema and refusal mapping are known. `Ready (observed)` requires a current, scope-matching provider observation. Capability remains `Off` until all required rows are supplied by the approved provider and the same-attempt receipt/verdict checks pass. `CandidateOnly`, `EvidenceUnavailable`, `Incomplete`, `Refused` and `NotRun` remain distinct UI axes.

## Current register state

All live rows above are currently `Missing` or `EvidenceUnavailable`; no approved credentials, DER pin package, deployment authority, supervisor evidence, live lease, `ExpectedContext` or signed verdict set is present. No tests, restore, runtime, TLS session or writer activation was performed. Next pool: Deployment/CA supplies PQ-02/PQ-07 artifacts; Host/HB supplies PQ-08 and live context/lease; independent observer/verifier supplies PQ-17/20 receipts; Studio Integration consumes the bounded set reader-only before any writer review.
