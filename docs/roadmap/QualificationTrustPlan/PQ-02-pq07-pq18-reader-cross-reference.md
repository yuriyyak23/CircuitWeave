# PQ-02 ↔ PQ-07/08 ↔ PQ-18 · reader-only cross-reference v1

Статус: `Proposed` / `Blocked`. Это cross-reference для reader-проверок custody, revocation, one-consume и replay; он не выдаёт credentials, pins, authority или qualification verdict.

## Record

| Поле | Значение |
|---|---|
| ID | `PQ-02-XREF-07-08-18-v1` |
| Owner | Deployment + Core reader/refusal + Host/Studio trust owners |
| Schema basis | `cw.qualification.role-pin/v1`; PQ-07/08 `cw-g3-provision/1`; applied frame `circuitweave.g3-applied-pin-handoff/v1` |
| Revision basis | Core `fb14dc894e8575fa357df9a5c48bbfc1c842d126`; HB `add92ff373951a41771e220d9dcc04cf1c284b41`; Studio `5f5e585dc2e4df16150e2b675903fc32a79ad961` |
| Evidence basis | [PQ-02 role/pin schema](PQ-02-role-pin-schema.md), [PQ-07/08 reader contract](PQ-07-08-reader-contract.md), [PQ-18 runbook](PQ-18-rotation-revocation-runbook.md) |
| Status | `Proposed` / `Blocked`; writer inactive |
| Validation | reader-only document review; tests, restore, runtime and transport execution `NotRun` |

## Expected-pin custody matrix

| Stage | Custodian / source | Reader check | Permitted handoff |
|---|---|---|---|
| 1. Deployment tuple | `deployment-controller` | approved policy/version, audience, scope, exact manifest digest | controller → grant issuer; producer cannot rewrite it |
| 2. Expected-pin issuance | named `pin-issuer` and independent verifier | source reference, exact byte length, SHA-256, acquisition record and `correlation` | pin source → verifier; no producer-derived substitution |
| 3. Endpoint identity | CA/endpoint owner | independently delivered client/server DER references, chain, EKU/SAN and revocation | protected store → Host/Studio endpoint; current handshake never creates a pin |
| 4. Host context | launcher/Host | challenge, invocation, attempt, manifest/runtime/supervisor/producer pins and request pins | Host → Studio `ExpectedContext`; exact same-attempt tuple only |
| 5. Applied frame | Studio receiver | HMAC-SHA256, original challenge/context, lower-case digest pins, payload ≤16,384 bytes, no trailing bytes | receiver → one `Consume`; ACK only after reader validation |
| 6. Receipt/verdict | verifier then decision publisher | same-attempt receipt, scope, expiry, revocation and required evidence rows | verifier receipt → immutable verdict; no local receipt promotion |

`pin-issuer` is a named custody role, separate from the grant issuer. Until deployment names and approves it, expected pins remain `EvidenceUnavailable`. A producer receipt, local hash, CSR, TLS handshake or UI projection is not an independent custody source.

## Correlation and one-consume binding

The reader compares this exact tuple across the PQ-02 grant, Host `ExpectedContext`, applied frame, producer/verifier receipts and Studio admission:

`(schema, policy.id, policy.version, audience, invocation, attempt, correlation, scope.operation, scope.subject, challenge, nonce, expiresAt)`.

The PQ-07/08 context additionally requires `manifestSha256`, `runtimeLockSha256`, `supervisorApprovalSha256`, producer image/source pins and the bounded `requestPins` set. Outer and nested producer image/source values must agree. Pin records retain `(name, sourceRole, length, digest, correlation)` and ordered position. `claim`, `snapshot`, `request` or manifest digests may identify `scope.subject`, but cannot replace `invocation`/`attempt` or authorize cross-attempt recovery.

`Consume` spends the session atomically before parsing. A second call, closed/expired/revoked session, cancellation, timeout, malformed context, HMAC mismatch, trailing bytes, context mismatch or publication mismatch refuses. ACK means transport consumption only; it is not qualification or publication. An ambiguous delivery keeps the original session/staging state for owner-controlled diagnostic reconciliation and never creates a new nonce, claim or CAS attempt.

## Rotation and revocation cross-reference

| Event | Reader-first action | Refusal / retained state |
|---|---|---|
| New credential/pin generation | freeze old generation, manifest, pins and lease; validate new chain, DER references, endpoint and revocation before writer | no writer until Host and Studio agree on the same invocation scope, audience, expiry and correlation |
| Approved overlap | accept two generations only inside the approved interval and scope; record consumed generation and pins | stale generation or out-of-window use refuses |
| Revoked credential, pin generation, lease or session | mark unavailable before new issuance; close lease/session and revoke unused permissions | new publication refuses; historical bytes/receipt remain immutable |
| Revocation source unavailable | do not treat unavailable as successful validation | `PQ02_REVOCATION_UNKNOWN` / `EvidenceUnavailable`; no issuance or recovery |
| Recovery after timeout or unknown outcome | re-bind original invocation/challenge, attempt, audience, expiry, expected pins and active generation; reconcile original attempt with one authenticated read | no second consume, second CAS, new nonce or attachment to another attempt |
| Expired lease/session or changed runtime/file/SDK | compare exact expected pins and lifetime before use | stale/changed tuple refuses; do not roll back to revoked generation |

## Reader refusal table

| Code | Trigger at cross-reference boundary | Reader result |
|---|---|---|
| `PQ02_PIN_CUSTODY_UNAVAILABLE` | no approved pin issuer/source reference, or pin source is producer/handshake/local hash | `EvidenceUnavailable`; do not construct a grant |
| `PQ02_PIN_MISMATCH` | exact length or SHA-256 differs from independently expected value | typed refusal; preserve original evidence reference |
| `PQ02_CORRELATION_MISMATCH` | any tuple member differs across grant, context, frame or receipt | typed refusal; no partial publication |
| `PQ02_NONCE_REPLAY` | consumed/reused nonce or recovery presents another attempt | typed refusal; retain replay evidence ID |
| `PQ02_STALE_GENERATION` | expired overlap, revoked generation, stale lease/session or changed runtime/file/SDK | typed refusal; never fall back to revoked generation |
| `PQ02_REVOCATION_UNKNOWN` | issuer/verifier/endpoint/session revocation cannot be checked | refusal plus `EvidenceUnavailable`; no optimistic success |
| `PQ02_ONE_CONSUME_VIOLATION` | second consume, retry after timeout/cancel, closed session or unknown outcome retry | typed refusal; reconcile original state only |
| `PQ02_CONTEXT_OR_FRAME_INVALID` | challenge/context/HMAC/trailing-byte/payload/unknown-field failure | typed refusal; no ACK |
| `PQ02_ACK_SCOPE_ERROR` | ACK is interpreted as qualification/publication | retain transport-consumed state; qualification remains unavailable |

All refusals carry bounded `schema`, `correlation`, typed code and evidence reference. They do not expose credentials, private keys, raw secrets or unbounded handshake data. No refusal is converted automatically to Standard/ExtendedLocal as a PQ result; functional fallback remains a separate status.

## ReaderReady gate and missing input

This cross-reference is statically consistent with the named PQ-02, PQ-07/08 and PQ-18 documents. `ReaderReady` for the live contract still requires the external approved deployment/controller tuple, named pin issuer, independently delivered expected client/server DER pins, CA credential/revocation references, live same-attempt Host `ExpectedContext`, protected lease/session and signed receipt transport. Those inputs are absent; no credentials or pins are fabricated. Writer integration and authority activation remain `Blocked`.

## Correction appendix · challenge scope

The base PQ-02 envelope lists `nonce`, `invocation`, `attempt` and `correlation`, but does not define a top-level `challenge` field. PQ-07/08 and PQ-18 require a fresh transport/authority challenge and bind it to the Host context, applied frame and signed receipt. Therefore `challenge` is a transport-bound extension for `cw-g3-provision/1` and the `circuitweave.g3-applied-pin-handoff/v1` frame, not an unannounced new mandatory field in `cw.qualification.role-pin/v1`.

When the PQ-07/08 transport is in scope, the reader must require one fresh challenge and compare it across the transport context, applied frame and receipt; the grant remains bound through the existing `invocation`/`attempt`/`correlation` tuple. A future schema registry revision may promote `challenge` into the base envelope only with an explicit version bump. This resolves the cross-reference ambiguity without fabricating a challenge or changing the current refusal/ACK semantics.
