# PQ-02 · Approval package checklist v1

Статус: `Proposed` / `Blocked`. Checklist предназначен для reader-only проверки [schema-decision handoff](PQ-02-schema-decision-handoff.md). Он не подписывает package, не вычисляет digest и не создаёт credentials или pins.

## Package identity

| Check | Required evidence | Missing/mismatch result |
|---|---|---|
| Decision ID | exact `PQ02-SD-20261227-v1` | `PQ02_SCHEMA_UNKNOWN`; no approval |
| Package schema | `cw.qualification.schema-decision-handoff/v1` | typed refusal; preserve package bytes |
| Frozen schemas | role-pin v1, G3 provision/1, applied-pin-handoff/v1 | refusal; no transport promotion |
| Deployment revision | approved controller/deployment revision and scope | `PQ02_SCOPE_MISMATCH` or `PQ02_EVIDENCE_INCOMPLETE` |

## Byte and registry freeze

- [ ] Read package as exact bytes; record byte length and externally supplied SHA-256 reference without recomputing or substituting a local digest.
- [ ] Confirm UTF-8 without BOM, no normalization, duplicate-key refusal and unknown-field refusal.
- [ ] Resolve each frozen schema ID/version in the approved schema registry and retain registry revision/reference.
- [ ] Confirm registry definitions match the handoff package and freeze checklist byte-for-byte at the approved reference.
- [ ] Refuse any base-v1 payload that silently adds `challenge`, changes ownership, canonicalization, required pins or refusal meanings (`PQ02_SCHEMA_PROMOTION_UNVERSIONED`).
- [ ] Require a new schema ID/version, compatibility note and fresh reader review for any base promotion.

## Signer and key reference

| Check | Required evidence | Refusal |
|---|---|---|
| signer role | approved authority owner role, distinct from producer and verifier where required | `PQ02_ROLE_COLLISION` |
| key reference | opaque approved key reference and algorithm; no private key material in package | `PQ02_SIGNATURE_INVALID` |
| signature | signature over exact canonical package bytes, verified through approved chain | `PQ02_SIGNATURE_INVALID` |
| decision scope | signer covers the listed schemas, deployment revision and compatibility policy | `PQ02_SCOPE_MISMATCH` |

No key material, credentials or signature is fabricated by this checklist. An unassigned placeholder is never an approval value.

## Validity and revocation

- [ ] `issuedAt` and `expiresAt` are UTC RFC3339 values and fall inside the approved maximum window.
- [ ] Expiry is later than issue time and is checked before issuance, recovery and rotation.
- [ ] Revocation status, reference, checkedAt and generation are present and independently readable.
- [ ] Unknown/unavailable revocation returns `PQ02_REVOCATION_UNKNOWN` plus `EvidenceUnavailable`; it is never treated as success.
- [ ] Revoked or stale generations cannot be fallback targets; rotation preserves decision ID, correlation and historical receipt references.

## Independent pins and deployment binding

- [ ] Named `pin-issuer` and independent verifier are identified by role and custody reference.
- [ ] Expected pins have externally supplied exact length/SHA references; producer output, CSR, local hash and current handshake are rejected as custody proof.
- [ ] Approved deployment/controller revision, audience, policy and scope match the handoff decision.
- [ ] Live Host `ExpectedContext`, invocation, attempt, correlation and transport challenge are same-attempt bound.
- [ ] Independent client/server DER pin package, CA references and live revocation input are present; otherwise status remains `Blocked`.

Missing or mismatched pins return `PQ02_PIN_MISSING`, `PQ02_PIN_CUSTODY_UNAVAILABLE` or `PQ02_PIN_MISMATCH` as applicable. They do not authorize a local substitute or automatic downgrade.

## Reader outcome

| Outcome | Meaning |
|---|---|
| `ReaderReady` | all package, registry, signer, validity, revocation, deployment and independent-pin inputs are externally supplied and verified |
| `Proposed` | checklist is complete as a design, but external approval/evidence is not present |
| `Blocked` | any mandatory approval input, signer reference, revocation result, deployment revision or independent pin is absent/mismatched |
| `EvidenceUnavailable` | required external source cannot be read or independently verified |

The current package is `Proposed` / `Blocked`. No digest, signature, credentials, pins, authority activation, tests, restore or runtime execution is claimed.

## Exact external approval input

The authority owner must provide one signed decision over the exact package bytes, containing approved schema-registry references, deployment/controller revision, signer role and opaque key reference, signature algorithm, `issuedAt`/`expiresAt`, revocation status/reference/generation, compatibility policy and refusal mapping. `ReaderReady` additionally requires independently delivered expected pins, CA/DER references and a live revocation result.

## Correction appendix · explicit deployment and revocation binding

The cross-document audit requires two fields to be explicit in the signed decision, rather than inferred from prose or a broad scope:

1. `deploymentRevision` — the exact approved controller/deployment revision (with its externally supplied digest reference and bounded scope). A package that names only `scope`, `manifest` or a human-readable deployment label without this field returns `PQ02_SCOPE_MISMATCH` or `PQ02_EVIDENCE_INCOMPLETE`. The reader must compare it with the live Host/launcher selection and the expected `deployment.manifest` pin; it cannot be replaced by a producer-reported revision.
2. `revocation.checkedAt` plus an approved freshness window — the reader must re-check revocation immediately before issuance and during recovery/rotation. A present but stale `checkedAt`, unknown freshness window, or unavailable revocation source returns `PQ02_REVOCATION_UNKNOWN`/`EvidenceUnavailable`; it does not satisfy the gate. Historical revocation events remain immutable and do not authorize a revoked generation.

These are compatibility-preserving approval requirements for the existing handoff package. Adding either field to the base role-pin envelope would still require an explicit schema version change; the package decision may carry them as signed approval metadata without silently changing `cw.qualification.role-pin/v1`.
