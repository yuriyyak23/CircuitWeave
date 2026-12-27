# PQ-10 · external G1/G2 input register v1

**ID:** `PQ-10-external-input-register-v1`  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`  
**Purpose:** register required external inputs and owners for reader registration and one G2 cross-check. This is not evidence and creates no trace, adapter or signature.

| Input ID | Required exact input | Owner | Current status | Blocking condition |
|---|---|---|---|---|
| G1-01 | Signed deployment/controller tuple bytes, ID, length, SHA-256, lease, scope, expiry | Deployment + controller | `Missing` | No approved tuple or signer evidence |
| G1-02 | Independent expected SDK/root, HB/Core/runtime and request/input pins | G1 controller | `Missing` | Producer/local pins cannot substitute |
| G1-03 | Approved owner decision over PQ-10 contract digest | HB governance | `Missing` | No verified owner signature/key |
| G1-04 | Observer deployment identity, adapter ID/version and signed configuration | HB governance + observer | `Missing` | No source-pinned adapter/profile |
| G1-05 | Observer key custody reference, public key digest and revocation lookup | Deployment/security | `Missing` | Custody and revocation source absent |
| G2-01 | Independent ExpectedContext issuer and binding schema | G1 controller + Core verifier | `Missing` | No independent issuer or same-attempt context |
| G2-02 | Exact compiler request/input and correlation tuple | Host + Core | `Missing` | No live attempt package |
| G2-03 | OP-11 observer receipt: ordered digest, raw length/SHA, zero loss/gap, closure and signature | Independent observer | `PendingRuntimeTrace` | No original same-attempt trace |
| G2-04 | Process keys, lifecycle, resolver/environment, reads, analyzer loads, generated output, visits and cache events | Independent observer | `PendingRuntimeTrace` | No bounded capture interval |
| G2-05 | Loss/gap accounting and closure evidence after child termination | Independent observer + Host | `PendingRuntimeTrace` | No authenticated closure |

## Acceptance dependencies

G1-01 through G1-05 must be present and independently verified before reader registration. G2-01 and G2-02 must match the same invocation/challenge/attempt and compiler input. G2-03 through G2-05 are required for `AcceptedForG2CrossCheck`; `PendingRuntimeTrace` never counts as pass.

Any stale, revoked, unsigned, missing or mismatched input is terminal for the package/attempt and yields `Blocked`/`EvidenceUnavailable`. A second attempt, producer output or local hash cannot repair it. The next checkable result is an owner-supplied signed G1 package; only after that may Core register the reader and await OP-11.

## Completeness correction appendix

Audit against `PQ-10-reader-registration-readiness-v1` and PQ-09 found the register needed explicit subfields. G1-01 must include protected revision, exact SDK/root, HB/Core binaries, runtime, allowed paths, principals, signer, lease and expiry. G1-02 must include audience, nonce, invocation/challenge/attempt, request and snapshot identity; producer claims are not independent pins.

G2-02 must include policy/design set, resolver configuration and environment allow-list alongside the exact compiler request/input. G2-04 must explicitly include file/image reads, negative probes, Update/Remove activity, signed package loads and response bytes, plus evaluator/Csc process creation time, parent/job/LPAC containment and child lineage. G2-05 must bind observer start-before-evaluator, post-child termination closure, loss counters, unavailable declarations, ordered digest and signed receipt.

These additions are documentation-only. They do not change any current status: all listed inputs remain `Missing` or `PendingRuntimeTrace`; no trace, adapter or signature exists.
