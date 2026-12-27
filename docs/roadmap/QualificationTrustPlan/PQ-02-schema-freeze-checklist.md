# PQ-02 · Schema freeze checklist v1

Статус: `Proposed` / `Blocked`. Это reader-first checklist для заморозки base role-pin envelope и transport-bound challenge extension. Документ не является approval, не содержит credentials/pins и не активирует authority.

## Freeze record

| Item | Frozen decision |
|---|---|
| Base schema | `cw.qualification.role-pin/v1` |
| Transport schemas | `cw-g3-provision/1`; `circuitweave.g3-applied-pin-handoff/v1` |
| Challenge rule | `challenge` остаётся transport-bound extension; promotion в base envelope требует version bump |
| Canonical bytes | UTF-8 без BOM, exact bytes signed/hashed, duplicate and unknown fields refused, no implicit normalization |
| Digest form | `sha256:<64 lowercase hex>`; exact source byte length is carried and checked |
| Status | `Proposed` / `Blocked`; writer inactive |
| Review basis | PQ-02 role/pin schema, PQ-02/PQ-07/08/PQ-18 cross-reference, PQ-07/08 reader contract, PQ-18 runbook |

## Checklist

- [ ] Schema ID and version are explicit in every signed envelope and transport frame.
- [ ] Canonical UTF-8 bytes are fixed before signature/hash; BOM, duplicate keys, unknown fields and alternate encodings refuse.
- [ ] Base mandatory fields remain `issuer`, `verifier`, `audience`, `policy`, `invocation`, `attempt`, `correlation`, `issuedAt`, `expiresAt`, `nonce`, `scope` and ordered `expectedPins`.
- [ ] Field ownership is fixed: deployment/controller owns tuple; issuer owns grant/nonce; named `pin-issuer` owns independent expected-pin custody; Host owns live context; Studio owns one-consume reader; verifier owns evidence check.
- [ ] `challenge` is required only when the PQ-07/08 transport extension is in scope and must match context, applied frame and signed receipt.
- [ ] `challenge` cannot be silently inserted into `cw.qualification.role-pin/v1`; any base promotion requires `v2`, a new schema ID/version, compatibility note and fresh reader review.
- [ ] `invocation`, `attempt` and `correlation` bind grant, context, frame, receipts and admission; recovery cannot substitute a new attempt or nonce.
- [ ] Expected pins remain independently sourced; producer output, local hash, CSR, current handshake and UI state cannot become custody proof.
- [ ] `Consume` is one-shot and atomic; timeout, cancellation, revocation, malformed frame, HMAC mismatch, trailing bytes or unknown outcome do not permit retry.
- [ ] ACK is transport-consumed only and cannot be interpreted as qualification, publication or approval.
- [ ] Revocation and expiry are checked before issuance and recovery; unavailable revocation is refusal/`EvidenceUnavailable`, and revoked generations are never fallback targets.
- [ ] Compatibility is reader-only: a v1 reader may ignore no required field, accept no silent v2 promotion and must return typed refusal for unknown schema/version/algorithm.

## Silent-promotion refusal

`PQ02_SCHEMA_PROMOTION_UNVERSIONED` is returned when a payload claims `cw.qualification.role-pin/v1` but adds a base `challenge` field, changes canonicalization, changes field ownership, or changes required pin semantics without an explicit schema version. The reader preserves the original correlation/evidence reference, does not consume a new nonce, does not ACK, and leaves authority/capability unavailable. This refusal is distinct from transport `PQ02_CONTEXT_OR_FRAME_INVALID` and from `PQ02_NONCE_REPLAY`.

## Compatibility matrix

| Input | v1 reader action |
|---|---|
| Valid base v1 envelope, no G3 transport | parse and apply base refusal rules only; no authority grant implied |
| Valid v1 envelope plus PQ-07/08 transport extension | require fresh challenge and compare it across context/frame/receipt |
| Unknown base version or changed canonical bytes | `PQ02_SCHEMA_UNKNOWN` / typed refusal |
| v1 label with silently promoted base challenge or changed ownership | `PQ02_SCHEMA_PROMOTION_UNVERSIONED`; no consume/ACK |
| Stale, revoked or replayed generation | typed stale/replay refusal; no fallback to revoked generation |

## Freeze gate and external signer input

Static review is complete for the named documents, but the freeze is not approved. `ReaderReady` requires an external signer/authority owner to approve the exact schema IDs, canonical-byte rules, base field ownership, challenge extension boundary, refusal codes and compatibility policy. The approval must identify the signer key reference and deployment/controller revision without disclosing key material. Until that signed schema decision and the independent pin/revocation inputs exist, status remains `Proposed` / `Blocked`; tests, restore and runtime remain `NotRun`.
