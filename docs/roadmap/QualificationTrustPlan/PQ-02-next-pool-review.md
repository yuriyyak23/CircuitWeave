# PQ-02 · next-pool open decisions and refusal matrix

## Record

- **ID / owner:** `PQ-02-next-pool-review-20261227-01` / Deployment + Core; Host, CA, Studio and independent verifier own the listed external decisions.
- **Revisions:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` (HEAD only; no Studio production files inspected).
- **Workspace state:** Core has concurrent edits in TEST_TODO, PQ-02 schema, PQ-07/08 contract, handoffs, Reopen, Verification and other untracked reviews. HB status was clean. Existing work was preserved.
- **Exact inputs:** [QualificationTrustPlan queue](README.md), [PQ-02 role/pin schema](PQ-02-role-pin-schema.md), [PQ-02 reader recheck](PQ-02-reader-recheck.md), [external-input register](PQ-02-external-input-register.md), [approval checklist](PQ-02-approval-package-checklist.md), [PQ-02 freeze checklist](PQ-02-schema-freeze-checklist.md), [PQ-07/08 reader contract](PQ-07-08-reader-contract.md), [PQ-18 runbook](PQ-18-rotation-revocation-runbook.md), fresh Core/HB and Studio handoff tails.
- **Limits:** document-only matrix; no external byte, signature, identity, pin custody, live context or runtime verification. Every evidence ID below is expected by the register; no matching external evidence bytes were provided.
- **Commands/outcome:** `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, `rg`; no build, test, restore, qualification runtime or WinUI access (`NotRun`).
- **Status:** `Proposed` / `Blocked`; no PQ-02 authority or reader readiness is claimed.

## Open decisions and refusals

| Order | Exact open decision / input | Owner | Expected evidence ID | Schema field / binding | Reader refusal if missing or mismatched |
|---:|---|---|---|---|---|
| 1 | Approve exact canonical schema-decision bytes and registry entries for all frozen schema IDs | Authority owner + schema registry owner | `PQ02-EV-PACKAGE-BYTES`, `PQ02-EV-REGISTRY-REFS` | `decisionId`, `packageSchema`, `frozenSchemas`, canonicalization and digest reference | `PQ02_SCHEMA_UNKNOWN`; `PQ02_SCHEMA_PROMOTION_UNVERSIONED` |
| 2 | Assign authority signer role, opaque key reference, algorithm and trusted chain | Authority owner | `PQ02-EV-SIGNER-REFERENCE` | `signer.role`, `keyRef`, algorithm, signature over exact bytes | `PQ02_ROLE_COLLISION`; `PQ02_SIGNATURE_INVALID` |
| 3 | Approve controller tuple and explicit deployment revision, audience and policy scope | Deployment/controller | `PQ02-EV-DEPLOYMENT-REVISION` | `deploymentRevision`, `deployment.manifest`, audience, policy and scope | `PQ02_SCOPE_MISMATCH`; `PQ02_EVIDENCE_INCOMPLETE` |
| 4 | Set validity and revocation source, freshness window, generation and recheck points | CA/authority trust owner | `PQ02-EV-REVOCATION-FRESHNESS` | `issuedAt`, `expiresAt`, revocation `reference`, `checkedAt`, `generation` | `PQ02_EXPIRED`; `PQ02_REVOCATION_UNKNOWN`; `PQ02_STALE_GENERATION` |
| 5 | Name pin issuer and independent verifier; deliver expected pins through approved custody channel with exact source length/digest and correlation | Pin issuer + independent verifier | `PQ02-EV-INDEPENDENT-PINS` | ordered `expectedPins` (`name`, `sourceRole`, `length`, `digest`, `correlation`) and PQ-17/20 `independentSource` | `PQ02_PIN_MISSING`; `PQ02_PIN_CUSTODY_UNAVAILABLE`; `PQ02_PIN_SOURCE_NOT_INDEPENDENT`; `PQ02_PIN_MISMATCH` |
| 6 | Approve independent client/server DER references, CA chain and endpoint-generation mapping | CA/endpoint owner | `PQ02-EV-DER-PINS` | endpoint credential references and transport pin bindings | `PQ02_PIN_CUSTODY_UNAVAILABLE`; `PQ02_REVOCATION_UNKNOWN` |
| 7 | Bind approved tuple and pins into live same-attempt context and transport challenge | Host/launcher; Studio receives and validates | `PQ02-EV-LIVE-CONTEXT` | `invocation`, `attempt`, `correlation`, `audience`, `nonce`, expiry, challenge and request pins | `PQ02_CONTEXT_OR_FRAME_INVALID`; `PQ02_CORRELATION_MISMATCH`; `PQ02_NONCE_REPLAY` |
| 8 | Consume exactly one frame and define ACK/refusal propagation at the specified reader boundary | Studio reader owner | `PQ02-EV-LIVE-CONTEXT` | one `Consume`, applied frame, ACK boundary | `PQ02_ONE_CONSUME_VIOLATION`; `PQ02_ACK_SCOPE_ERROR` |
| 9 | Verify independentSource resolves to signed immutable receipt with the exact attempt, subject, policy, scope, applied pins and outcome | Independent verifier | `PQ02-EV-SAME-ATTEMPT-RECEIPT` plus referenced `independentSource` ID | `evidenceId`, `receiptId`, `receiptDigest`, `independentSource`, attempt/invocation/claim and subject/policy/scope bindings | `PQ02_EVIDENCE_INCOMPLETE`; `PQ02_CORRELATION_MISMATCH`; `PQ02_PIN_MISMATCH` |

All evidence IDs above remain `EvidenceUnavailable` until their exact external bytes or independently verifiable references are supplied. Equality between independently pinned subject bytes and producer bytes is allowed; producer bytes cannot establish custody of the expected pin.

## Prerequisite order

1. Authority and schema registry freeze exact bytes, version, roles and refusal mapping.
2. Deployment/controller approves revision, policy, audience and scope; CA/authority sets validity and revocation freshness.
3. Pin issuer/verifier and CA/endpoint owner provide independent expected-pin and DER custody references.
4. Host/launcher binds those inputs into live `ExpectedContext`, challenge, invocation, attempt and correlation.
5. Studio reader validates and consumes one frame; verifier then checks `independentSource` and signed same-attempt receipt.

A later receipt cannot replace an absent earlier trust input. PQ-07/08 `ReaderReady (static)` describes reader design only; this matrix's PQ-02 gate remains `Blocked` until all applicable external inputs are live and verified.

## Blocker and next pool

Blockers: no signed authority decision or registry evidence; no approved deployment revision; no named and trusted pin issuer/verifier; no independent expected/DER pin references or live revocation result; no live Host context or signed same-attempt receipt. Next pool: authority/deployment owners supply and approve rows 1–4, then pin/CA owners supply rows 5–6; Host/Studio and verifier can proceed in the listed order after those inputs match. No authority, credentials, approvals, pins, provenance or verdicts were fabricated.
