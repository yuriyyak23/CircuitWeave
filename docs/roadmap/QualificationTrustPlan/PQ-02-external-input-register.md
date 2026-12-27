# PQ-02 · External-input register v1

Статус: `Proposed` / `Blocked`. Реестр согласует final readiness, schema-decision handoff, approval checklist и PQ-18. Он не содержит фактических credentials/pins, не вычисляет digest и не подписывает package.

## Register

| Input ID | Owner | Exact bytes / reference required | Evidence ID | Expiry / revocation | Missing or mismatch refusal |
|---|---|---|---|---|---|
| `PQ02-IN-PACKAGE` | authority owner | exact canonical bytes of `PQ02-SD-20261227-v1`; externally supplied length/SHA reference | `PQ02-EV-PACKAGE-BYTES` | decision validity and signer revocation | `PQ02_SIGNATURE_INVALID` / `PQ02_SCHEMA_UNKNOWN` |
| `PQ02-IN-REGISTRY` | schema registry owner | registry records for `cw.qualification.role-pin/v1`, `cw-g3-provision/1`, `circuitweave.g3-applied-pin-handoff/v1` | `PQ02-EV-REGISTRY-REFS` | registry revision must remain valid; revoked entry refuses | `PQ02_SCHEMA_UNKNOWN` / `PQ02_SCHEMA_PROMOTION_UNVERSIONED` |
| `PQ02-IN-DEPLOYMENT` | deployment-controller | approved controller/deployment tuple with explicit `deploymentRevision`, scope, audience and manifest reference | `PQ02-EV-DEPLOYMENT-REVISION` | expiry and controller-generation revocation checked before issuance/recovery | `PQ02_SCOPE_MISMATCH` / `PQ02_EVIDENCE_INCOMPLETE` |
| `PQ02-IN-SIGNER` | authority owner | signer role, opaque keyRef, approved algorithm and signature chain reference | `PQ02-EV-SIGNER-REFERENCE` | `issuedAt < expiresAt`; signer/key generation not revoked | `PQ02_ROLE_COLLISION` / `PQ02_SIGNATURE_INVALID` |
| `PQ02-IN-REVOCATION` | CA/authority trust owner | revocation status/reference, `checkedAt`, generation and approved freshness window | `PQ02-EV-REVOCATION-FRESHNESS` | re-check before issuance, recovery and rotation; unavailable is inconclusive | `PQ02_REVOCATION_UNKNOWN` + `EvidenceUnavailable` |
| `PQ02-IN-PINS` | named pin-issuer + independent verifier | independent expected-pin records with exact source length/SHA references, sourceRole and correlation | `PQ02-EV-INDEPENDENT-PINS` | pin generation and lease/session expiry/revocation checked | `PQ02_PIN_MISSING` / `PQ02_PIN_CUSTODY_UNAVAILABLE` / `PQ02_PIN_MISMATCH` |
| `PQ02-IN-DER` | CA/endpoint owner | independently delivered client/server DER pin package and CA chain references | `PQ02-EV-DER-PINS` | endpoint generation and certificate validity/revocation checked | `PQ02_PIN_CUSTODY_UNAVAILABLE` / `PQ02_REVOCATION_UNKNOWN` |
| `PQ02-IN-CONTEXT` | Host/launcher + Studio reader | live `ExpectedContext`, invocation, attempt, correlation, challenge extension and request pins | `PQ02-EV-LIVE-CONTEXT` | session/lease expiry and one-consume state checked before use | `PQ02_CORRELATION_MISMATCH` / `PQ02_ONE_CONSUME_VIOLATION` |
| `PQ02-IN-RECEIPT` | independent verifier | signed same-attempt receipt binding deployment revision, challenge, pins, outcome and publication | `PQ02-EV-SAME-ATTEMPT-RECEIPT` | receipt validity/expiry and signer revocation checked | `PQ02_EVIDENCE_INCOMPLETE` / `PQ02_SCOPE_MISMATCH` |

## Reader-side versus authority-side

Reader-side verification may check exact byte shape, schema lookup, field presence, tuple equality, expiry ordering, revocation freshness against an external source, pin format/length, custody role references and refusal mapping. It may not invent the external bytes, trust anchor, signer role, deployment revision, expected pin, revocation result or live context.

Authority-side approval must supply and sign the package bytes, approve registry and deployment revisions, assign signer/key references, set validity and revocation policy, name pin custody roles and provide the independent pin/DER/context references. A local hash or producer claim cannot satisfy any register row.

## Gate outcome

`ReaderReady` requires every register row to have its exact external input and evidence ID, with valid expiry/revocation and matching deployment/correlation. Any absent, stale, revoked or mismatched row keeps PQ-02 `Proposed` / `Blocked`; no writer, authority or capability activation follows. Tests, restore and runtime remain `NotRun`.

## Correction appendix · cross-row identity and ownership

- Every evidence ID must point to one exact external byte object and one declared owner. Duplicate ownership of the same approval duty, missing owner, or a producer assigned as an independent pin/verifier source returns `PQ02_ROLE_COLLISION` or `PQ02_PIN_CUSTODY_UNAVAILABLE`.
- The reader compares one identity tuple across all applicable rows: `(decisionId, packageSchema, deploymentRevision, policy, audience, invocation, attempt, correlation, generation)`. A row that omits a required member, introduces a second value, or binds a different exact package/pin reference returns `PQ02_CORRELATION_MISMATCH` or `PQ02_SCOPE_MISMATCH`.
- `PQ02-IN-PACKAGE` and `PQ02-IN-REGISTRY` must identify the same frozen schema decision and canonical-byte rules. A registry reference that resolves to different bytes or version is `PQ02_SCHEMA_UNKNOWN`; no local recomputation may repair it.
- The revocation freshness window is a required external policy value, not inferred from `checkedAt`. The reader re-checks before issuance, recovery and rotation; stale, future or unverifiable timestamps return `PQ02_REVOCATION_UNKNOWN` with `EvidenceUnavailable`.
- Refusal completeness requires bounded `schema/version`, `decisionId` or `correlation`, typed refusal code and evidence ID. No refusal may expose secrets, and no missing row may be converted into a PQ approval or automatic downgrade.
