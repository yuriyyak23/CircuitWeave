# PQ-02 · External-input register closure summary v1

Статус: `Proposed` / `Blocked`. Это документный closure review для [external-input register](PQ-02-external-input-register.md); он не создаёт inputs, signatures, pins или credentials.

## Review result

| Review area | Reader-verifiable result | External authority dependency |
|---|---|---|
| Cross-row identity | reader can compare `(decisionId, packageSchema, deploymentRevision, policy, audience, invocation, attempt, correlation, generation)` and refuse omissions/duplicates | authority must supply one authoritative value per tuple member |
| Owner uniqueness | reader can reject missing/duplicate duty owners and producer-as-verifier/pin-issuer collisions | authority/deployment must name distinct approved owners |
| Exact bytes | reader can enforce UTF-8/no BOM, canonical rules, exact length and externally supplied SHA reference | authority must approve/sign exact package bytes and registry references |
| Freshness | reader can compare `issuedAt`, `expiresAt`, `checkedAt` and an external freshness window | trust owner must set validity window and provide live revocation result |
| Correlation | reader can bind package, deployment, pins, context, receipt and generation to same attempt | Host/launcher/verifier must provide live same-attempt context and receipt |
| Refusal completeness | reader can require bounded schema/version, decisionId/correlation, typed code and evidence ID | authority must freeze code meanings and compatibility policy |

## Closure checklist

- [x] Register rows identify owner, exact byte/reference class, evidence ID, expiry/revocation requirement and refusal.
- [x] Correction appendix defines owner uniqueness and cross-row identity tuple.
- [x] Package and registry identity are required to resolve to the same frozen canonical decision.
- [x] Revocation freshness is an external policy value and is rechecked before issuance, recovery and rotation.
- [x] Missing, stale, revoked, duplicate or mismatched rows remain refusal/`EvidenceUnavailable`.
- [x] No local hash, producer claim, CSR, handshake or UI state can satisfy an external trust row.
- [x] No automatic downgrade, writer activation or PQ verdict follows a missing row.

## Outstanding authority fields

The following remain external-only and are not present in the workspace: signed exact package bytes; approved schema registry revision; explicit deployment/controller revision; signer role/key reference and signature; validity and revocation policy/result; named independent pin issuer and verifier; DER/CA references; live Host context and signed same-attempt receipt. Until supplied and verified, PQ-02 remains `Proposed` / `Blocked`, and tests, restore and runtime remain `NotRun`.
