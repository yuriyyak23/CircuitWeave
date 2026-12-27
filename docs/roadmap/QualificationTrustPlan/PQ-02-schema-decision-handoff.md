# PQ-02 · Schema-decision handoff package v1

Статус: `Proposed` / `Blocked`; package не подписан и не является approval. Он предназначен для внешнего authority owner/signing workflow. Digest values, credentials и signature намеренно не вычисляются и не создаются.

## Decision identity

| Field | Handoff value |
|---|---|
| Decision ID | `PQ02-SD-20261227-v1` |
| Package schema | `cw.qualification.schema-decision-handoff/v1` |
| Decision scope | PQ-02 role/pin envelope plus PQ-07/08 transport challenge extension and PQ-18 lifecycle semantics |
| Status | `Proposed` / `Blocked` |
| Writer/authority | inactive; no capability or authority activation |
| Review basis | [freeze checklist](PQ-02-schema-freeze-checklist.md), [role/pin schema](PQ-02-role-pin-schema.md), [PQ-02/PQ-07/08/PQ-18 cross-reference](PQ-02-pq07-pq18-reader-cross-reference.md), [PQ-07/08 contract](PQ-07-08-reader-contract.md), [PQ-18 runbook](PQ-18-rotation-revocation-runbook.md) |

## Frozen schema IDs and canonical references

```json
{
  "decisionId": "PQ02-SD-20261227-v1",
  "packageSchema": "cw.qualification.schema-decision-handoff/v1",
  "frozenSchemas": [
    "cw.qualification.role-pin/v1",
    "cw-g3-provision/1",
    "circuitweave.g3-applied-pin-handoff/v1"
  ],
  "canonicalization": {
    "encoding": "UTF-8",
    "bom": false,
    "normalization": "none",
    "duplicateKeys": "refuse",
    "unknownFields": "refuse"
  },
  "digest": {
    "algorithm": "SHA-256",
    "form": "sha256:<64-lowercase-hex>",
    "sourceBytes": "exact-bytes-only",
    "values": "UNASSIGNED_UNTIL_AUTHORITY_SIGNS"
  }
}
```

`values` is an explicit unassigned marker, not a digest. The signer must bind exact canonical package bytes and any approved schema registry references before issuing a decision.

## Ownership and compatibility decision

| Decision area | Frozen owner/boundary |
|---|---|
| deployment tuple | `deployment-controller`; producer cannot rewrite it |
| grant, nonce and audience | `issuer`; one-shot consume is reader-enforced |
| independent expected pins | named `pin-issuer` plus independent verifier; producer receipt, CSR, local hash and current handshake are not custody sources |
| live context and transport | Host/launcher supplies `ExpectedContext`; Studio validates one G3 session/frame |
| evidence and verdict | verifier checks same-attempt evidence; decision publisher emits separate immutable verdict |
| base v1 compatibility | no silent new required fields, canonicalization, ownership or pin semantics |
| challenge extension | `challenge` is required only for PQ-07/08 transport and must match context, applied frame and signed receipt |
| base promotion | adding `challenge` to base role-pin requires a new schema ID/version, compatibility note and fresh reader review |

A v1 reader refuses a payload labeled `cw.qualification.role-pin/v1` that silently adds a base `challenge` field or changes any frozen rule. It must return `PQ02_SCHEMA_PROMOTION_UNVERSIONED`, preserve the original evidence/correlation reference, consume no new nonce and emit no ACK.

## Refusal code set

The authority decision must freeze these codes and their typed result mapping:

`PQ02_SCHEMA_UNKNOWN`, `PQ02_SCHEMA_PROMOTION_UNVERSIONED`, `PQ02_SIGNATURE_INVALID`, `PQ02_ROLE_COLLISION`, `PQ02_AUDIENCE_MISMATCH`, `PQ02_SCOPE_MISMATCH`, `PQ02_EXPIRED`, `PQ02_NONCE_REPLAY`, `PQ02_CORRELATION_MISMATCH`, `PQ02_PIN_MISSING`, `PQ02_PIN_SOURCE_NOT_INDEPENDENT`, `PQ02_PIN_MISMATCH`, `PQ02_PIN_CUSTODY_UNAVAILABLE`, `PQ02_REVOCATION_UNKNOWN`, `PQ02_STALE_GENERATION`, `PQ02_ONE_CONSUME_VIOLATION`, `PQ02_CONTEXT_OR_FRAME_INVALID`, `PQ02_ACK_SCOPE_ERROR`, `PQ02_DOWNGRADE`, `PQ02_EVIDENCE_INCOMPLETE`.

Refusals carry only bounded schema/version, decision ID or correlation and evidence reference. They do not expose credentials, private keys, raw secrets or unbounded handshake bytes. ACK remains transport-consumed only; it is never qualification or publication approval.

## Signer, validity and revocation fields

The external signer must populate and sign these fields; placeholders are not valid approval values:

```json
{
  "signer": {
    "role": "UNASSIGNED_AUTHORITY_OWNER",
    "keyRef": "UNASSIGNED_OPAQUE_REFERENCE",
    "signatureAlgorithm": "UNASSIGNED_APPROVED_ALGORITHM"
  },
  "issuedAt": "UNASSIGNED_UTC_RFC3339",
  "expiresAt": "UNASSIGNED_UTC_RFC3339",
  "revocation": {
    "status": "UNASSIGNED",
    "reference": "UNASSIGNED_REVOCATION_REFERENCE",
    "checkedAt": "UNASSIGNED_UTC_RFC3339",
    "generation": "UNASSIGNED_GENERATION"
  },
  "signature": "UNASSIGNED_UNTIL_SIGNED"
}
```

The signer must reject issuance when expiry is missing, in the past, outside the approved maximum window, or when revocation status/reference cannot be checked. Revocation-unavailable is `PQ02_REVOCATION_UNKNOWN`/`EvidenceUnavailable`; revoked generations cannot be used as fallback. Rotation must preserve the original decision ID/correlation history and cannot authorize a second consume or a different attempt.

## Approval gate and blocker

`ReaderReady` requires an external authority owner to approve the exact package bytes, assign the signer role and opaque key reference, freeze the schema registry entries, set validity/expiry and revocation references, and sign the decision. The package remains `Proposed` / `Blocked` until that signed decision exists, together with independent expected pins and live revocation input. No digest or signature is claimed in this handoff.
