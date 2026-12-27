# PQ-02 · Final approval handoff readiness checklist v1

Статус: `Proposed` / `Blocked`. Это финальный reader-only handoff checklist для [schema-decision handoff](PQ-02-schema-decision-handoff.md). Он не подписывает package, не вычисляет digest и не создаёт pins, credentials или authority.

## Readiness matrix

| Item | Reader-side verification | External authority input required |
|---|---|---|
| Exact package bytes | read exact bytes, encoding, BOM, duplicate/unknown-field policy and declared length | authority must approve/sign those exact bytes |
| Schema registry | resolve frozen IDs/versions and compare references | approved registry revision and compatibility decision |
| `deploymentRevision` | compare signed field with Host/launcher selection and deployment pin reference | controller approval of revision, scope and deployment tuple |
| Canonical/digest rules | enforce UTF-8/no normalization and `sha256:<64 lowercase hex>` format | trusted digest references for package and pin sources; no local substitution |
| Challenge boundary | verify challenge only for PQ-07/08 transport and match context/frame/receipt | authority approval that base role-pin v1 remains unchanged |
| Signer reference | validate role/keyRef/algorithm against approved chain | authority owner assigns signer role and opaque key reference |
| Validity | check `issuedAt < expiresAt`, UTC format and approved maximum window | authority sets validity window and signs it |
| Revocation freshness | check status/reference/checkedAt/generation and freshness before issuance/recovery | trusted revocation source and approved freshness window |
| Independent pin custody | verify sourceRole, exact length/SHA reference, correlation and custody chain | named `pin-issuer`, independent verifier, DER pin package and deployment approval |
| Refusal mapping | return typed code with bounded correlation/evidence reference; no secrets | authority freezes code meanings and compatibility policy |
| Deployment/context binding | compare audience, policy, scope, invocation, attempt, correlation and live context | approved live Host/launcher context and same-attempt transport |

## Reader-side gate

The reader may mark an item verified only from an externally supplied, bounded reference. It may validate syntax, canonical byte rules, schema IDs, field presence, tuple equality, expiry ordering, revocation freshness, pin format/length, custody role names and refusal mapping. A local hash, producer receipt, current handshake, CSR, UI state or build result cannot replace an external trust reference.

The reader must refuse when any required field is missing or mismatched:

- `PQ02_SCHEMA_UNKNOWN` for unknown schema/registry version or algorithm;
- `PQ02_SCHEMA_PROMOTION_UNVERSIONED` for silent base-v1 field/ownership/canonicalization changes;
- `PQ02_SCOPE_MISMATCH` for missing or inconsistent `deploymentRevision`, audience, policy or scope;
- `PQ02_REVOCATION_UNKNOWN` with `EvidenceUnavailable` for stale/unavailable revocation;
- `PQ02_PIN_MISSING`, `PQ02_PIN_CUSTODY_UNAVAILABLE` or `PQ02_PIN_MISMATCH` for absent, untrusted or unequal pins;
- `PQ02_SIGNATURE_INVALID` for missing/untrusted signer reference or signature;
- `PQ02_CORRELATION_MISMATCH`, `PQ02_NONCE_REPLAY` or `PQ02_ONE_CONSUME_VIOLATION` for same-attempt/replay failures.

Refusal does not auto-downgrade to a PQ verdict or activate writer. ACK remains transport consumption only.

## External authority gate

`ReaderReady` cannot be declared until the authority owner supplies one signed decision over the exact package bytes containing:

1. approved schema registry IDs/versions and compatibility policy;
2. explicit `deploymentRevision` and deployment/controller scope;
3. signer role, opaque key reference and approved signature algorithm;
4. `issuedAt`, `expiresAt`, revocation status/reference/checkedAt/generation and freshness window;
5. frozen refusal-code meanings and challenge extension boundary;
6. named pin issuer, independent verifier and externally delivered expected pin references;
7. CA/DER references, live revocation result and same-attempt Host context binding.

No signer, digest, pin, credential or approval is present in this workspace. The current state remains `Proposed` / `Blocked`; tests, restore and runtime are `NotRun`.
