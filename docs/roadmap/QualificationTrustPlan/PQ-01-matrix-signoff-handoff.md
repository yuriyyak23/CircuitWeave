# PQ-01 · unsigned-to-signed matrix sign-off handoff v1

**Handoff ID:** `PQ-01-SIGNOFF-HANDOFF-2026-12-27-v1`  
**Target envelope:** `pq01.matrix-signoff/v1`  
**Status:** `Unsigned` / `EvidenceUnavailable` / `Proposed`  
**Owner:** Core policy reader + governance coordinator  
**Matrix:** `PQ-01-TCEM-v2-2026-12-27`  
**Crosswalk:** `PQ-01-XW-2026-12-27-v1`  
**Scope:** prepare the governance handoff from an unsigned matrix to a future signed approval. This document does not contain a signature, key, credential, authority, verdict or capability.

## Canonical digest handoff

The coordinator must create a frozen copy of `PQ-01-threat-control-evidence-matrix-v2.md`, record its repository revision and exact byte length, and canonicalize only according to the agreed document rule: UTF-8 bytes, no BOM, LF line endings, no trailing whitespace changes, no appended signature field, and no reserialization of Markdown. The digest is SHA-256 over those exact bytes. The handoff records the lowercase hexadecimal digest, byte length, matrix version, crosswalk ID and source revision together; a digest calculated from a producer receipt, rendered Markdown, or a newline-normalized copy is invalid.

Before signing, the coordinator must compare the frozen bytes to the reviewed working tree and refuse if the file, Appendix A/B/C, matrix version or crosswalk changed. The unsigned handoff may record a placeholder state `digestStatus=Pending`; it must never invent a digest or mark it `Passed`.

## Required signers and independent duties

The future sign-off envelope must contain separate approved role/key references for all of the following:

| Signer role | Required decision | Cannot substitute for |
|---|---|---|
| Core policy reader owner | T01–T12 controls, refusal mapping and reader limits | Deployment approval or independent verdict |
| Deployment issuer/controller | approved roles, audience, policy version, expected-pin custody and expiry | Observer coverage or semantic/physical verdict |
| HB governance / independent observer owner | G2 adapter, event classes, limits, loss and closure rules | CA/endpoint approval or final verdict |
| Independent verifier | evidence-ID binding, G1–G5/COST row completeness and receipt independence | Producer self-report or deployment signer |
| Studio Integration/UIv2 readiness owner | requested/applied projection, CandidateOnly separation and refusal display | WinUI status, authority or qualification verdict |
| Governance approver | final policy acceptance and signer-set approval | Any missing technical evidence |

One subject may not sign both producer and independent-verifier decisions for the same PQ attempt. The signer set, key references and role separation must be approved before any signature is accepted.

## Version, expiry and revocation gate

The signed envelope must bind `matrixVersion`, `crosswalkId`, policy version, signer-set version, issued-at and expiry timestamps, and a revocation reference. Expiry must be checked against a trusted clock; an unavailable, rolled-back or ambiguous clock is refusal. A revoked signer, key, role assignment or policy generation invalidates the sign-off for future consumption while preserving the original unsigned/signed bytes and refusal reason. Rotation requires a new envelope version and a new matrix digest; an old signature cannot authorize changed Appendix A/B/C content.

## Coverage completeness gate

Before signing, the verifier checks every T01–T12 row for: one threat ID; one or more contract/evidence IDs; named owner; exact control; explicit refusal boundary; UI readiness projection or an explicit `N/A`; and status consistent with missing evidence. It also checks all eight Appendix B IDs and the seven verdict rows G1–G5/COST1/COST2. Any duplicate ID, orphan evidence ID, owner collision, missing refusal, inconsistent status or unbound UI row yields `PQ01_MATRIX_COVERAGE_INCOMPLETE`.

## Refusal codes

| Code | Trigger | Required result |
|---|---|---|
| `PQ01_MATRIX_DIGEST_MISSING` | no exact matrix digest, byte length or signature envelope | `EvidenceUnavailable`; do not sign or promote |
| `PQ01_MATRIX_DIGEST_MISMATCH` | digest/length differs from frozen canonical bytes | refusal; retain original bytes and mismatch metadata |
| `PQ01_MATRIX_SIGNER_UNTRUSTED` | unknown, expired, revoked or role-ineligible signer/key | refusal; no local-authorship fallback |
| `PQ01_MATRIX_VERSION_MISMATCH` | matrix, crosswalk, policy or signer-set version differs | refusal; no status change |
| `PQ01_MATRIX_EXPIRED` | trusted clock says issued-at is future or expiry has passed | refusal; preserve historical artifact |
| `PQ01_MATRIX_REVOCATION_UNKNOWN` | signer/key/role revocation cannot be checked | `EvidenceUnavailable`; no consumption |
| `PQ01_MATRIX_COVERAGE_INCOMPLETE` | any T row, evidence ID, owner, refusal or UI projection is missing/inconsistent | `Incomplete`/`Blocked`; authority remains off |
| `PQ01_MATRIX_ROLE_COLLISION` | producer and verifier/approver roles overlap without approved exception | refusal; no auto-downgrade |

The governance registry must freeze the final case convention for `PQ01_MATRIX_EXPIRED` before approval. An unknown spelling is treated as an unknown-code refusal rather than accepted.

## Handoff state

Current state is `Unsigned / EvidenceUnavailable`: no digest, signature, trusted signer set, revocation source or owner decisions are present. No authority, writer, verdict or UI capability may be activated from this handoff. Build, tests, restore and runtime are `NotRun`; CircuitWeave.Studio.WinUI is excluded.

**Next governance input:** provide the approved signer/key registry and revocation source, then return the frozen matrix bytes with exact SHA-256/length and owner decisions for all six roles. Only after those inputs may a separate signing operation be considered.

## Appendix A · signer-registry intake

**Intake ID:** `PQ-01-SIGNER-REGISTRY-2026-12-27-v1`  
**State:** `Pending / Unsigned / EvidenceUnavailable`

The registry below is an intake template. Every `<pending>` value is intentionally unresolved; it is not a key, digest, approval or signature. The registry must be delivered through an approved governance channel and must reference opaque protected custody, never private key bytes.

| Required role | Owner decision required | Key custody reference | Algorithm | Public key digest | Issued / expires | Revocation lookup | Current state |
|---|---|---|---|---|---|---|---|
| Core policy reader owner | Accept T01–T12 controls, limits and refusal mapping | `<pending protected reference>` | `<pending approved algorithm>` | `<pending sha256>` | `<pending UTC / UTC>` | `<pending approved lookup>` | `Unsigned` |
| Deployment issuer/controller | Accept role separation, audience, policy version and expected-pin custody | `<pending protected reference>` | `<pending approved algorithm>` | `<pending sha256>` | `<pending UTC / UTC>` | `<pending approved lookup>` | `Unsigned` |
| HB governance / independent observer owner | Accept G2 adapter, event classes, limits, loss and closure | `<pending protected reference>` | `<pending approved algorithm>` | `<pending sha256>` | `<pending UTC / UTC>` | `<pending approved lookup>` | `Unsigned` |
| Independent verifier | Accept evidence-ID binding, G1–G5/COST completeness and receipt independence | `<pending protected reference>` | `<pending approved algorithm>` | `<pending sha256>` | `<pending UTC / UTC>` | `<pending approved lookup>` | `Unsigned` |
| Studio Integration/UIv2 readiness owner | Accept requested/applied projection, CandidateOnly separation and refusal display | `<pending protected reference>` | `<pending approved algorithm>` | `<pending sha256>` | `<pending UTC / UTC>` | `<pending approved lookup>` | `Unsigned` |
| Governance approver | Accept the signer set and final matrix policy decision | `<pending protected reference>` | `<pending approved algorithm>` | `<pending sha256>` | `<pending UTC / UTC>` | `<pending approved lookup>` | `Unsigned` |

### Intake validation

The registry reader must verify, before accepting any sign-off envelope:

1. each role has exactly one approved owner and one opaque custody reference;
2. the algorithm is in the approved registry and the public key digest is computed from the exact approved public-key bytes;
3. issued/expiry timestamps are UTC, ordered, within the approved maximum window and checked against a trusted clock;
4. revocation lookup is reachable, names its source/version and returns a current non-revoked result;
5. no producer, issuer, verifier or governance approver key is reused across incompatible roles without an explicit approved exception;
6. role decisions bind the exact matrix version, crosswalk ID and matrix digest once that digest exists.

The reader must refuse on missing custody, unknown algorithm, malformed or duplicate key digest, expired/future key, unavailable or stale revocation, owner collision, or a key digest that does not match the approved public-key bytes. No local filesystem owner, Git author, producer receipt, TLS handshake or rendered UI state can substitute for this registry.

### Additional refusal codes

| Code | Condition | Result |
|---|---|---|
| `PQ01_SIGNER_REGISTRY_MISSING` | one or more role rows or custody references are absent | `EvidenceUnavailable`; do not sign |
| `PQ01_SIGNER_KEY_DIGEST_MISMATCH` | supplied public-key digest differs from approved key bytes | refusal; preserve intake record |
| `PQ01_SIGNER_ALGORITHM_UNKNOWN` | algorithm is not in the approved registry | refusal; no fallback algorithm |
| `PQ01_SIGNER_EXPIRED` | key validity window is future, expired or outside policy maximum | refusal; preserve historical records |
| `PQ01_SIGNER_REVOCATION_UNKNOWN` | current revocation cannot be obtained or is ambiguous | `EvidenceUnavailable`; no consumption |
| `PQ01_SIGNER_ROLE_COLLISION` | one key/owner covers incompatible roles without approved exception | refusal; no auto-downgrade |
| `PQ01_SIGNER_OWNER_UNDECIDED` | required owner decision is missing or unsigned | `Incomplete`/`Blocked`; matrix remains unsigned |

Until all six rows have approved values and owner decisions, `pq01.matrix-signoff/v1` remains unsigned and cannot promote PQ-01 or any dependent capability.

## Appendix B · owner-decision matrix and collision gate

Each decision below must be recorded as an explicit `Approve`, `Reject` or `Defer` with a bounded reason. Silence is `Defer`, not approval. An `Approve` is valid only when the role's custody, key, validity and revocation proofs are present and match the frozen matrix metadata.

| Role | Required decision | Minimum custody/revocation proof | Validity and algorithm decision | Collision check |
|---|---|---|---|---|
| Core policy reader owner | Approve T01–T12 controls, refusal codes, limits and matrix/crosswalk versions | Protected key reference, public-key bytes digest, current revocation response and owner identity | Algorithm must be on allowlist; validity covers signing time and policy window | Cannot also be independent verifier for the same matrix |
| Deployment issuer/controller | Approve role separation, audience, policy version, expected-pin custody and expiry | Protected issuer custody reference, deployment owner record and revocation response | Issuer algorithm/key generation must be approved for grants and matrix sign-off | Cannot use producer key or verifier key for the same scope |
| HB governance / independent observer owner | Approve G2 event classes, adapter identity, limits, loss and closure semantics | Observer deployment/key custody, adapter owner record and revocation response | Algorithm must support observer receipt signing and approved validity window | Observer key cannot be the producer or final decision-publisher key |
| Independent verifier | Approve evidence-ID binding, G1–G5/COST completeness and receipt independence | Independent verifier custody, verifier identity approval and revocation response | Verifier algorithm/key must be approved for evidence assessment | Cannot be producer, issuer or decision publisher for the same attempt |
| Studio Integration/UIv2 readiness owner | Approve requested/applied projection, CandidateOnly separation and refusal display | Protected Studio signer reference and revocation response | Algorithm/key must be approved for readiness metadata only | Cannot approve its own authority or qualification verdict |
| Governance approver | Approve the complete signer set, policy version and final matrix decision | Governance custody reference, quorum/approval record and revocation response | Governance signing algorithm must be allowlisted and unexpired | Cannot waive a collision, missing proof or failed refusal gate |

### Collision and proof rules

The registry reader builds a tuple `(role, ownerId, keyRef, publicKeyDigest, policyVersion, matrixVersion, crosswalkId)`. It refuses when two incompatible roles share `ownerId`, `keyRef` or `publicKeyDigest`, unless a versioned governance exception names both roles, scope, expiry and approving authority. A producer identity may never be reused as independent verifier, governance approver or decision publisher for the same subject/attempt. A Studio readiness signer may not approve the authority that supplies its own readiness input.

Custody proof must identify the protected store or HSM reference, key version, public-key export bytes digest, access owner and retrieval timestamp. Revocation proof must identify the lookup source, response version, checked-at timestamp and non-revoked result. A local path, environment variable, Git identity, producer receipt or current TLS handshake is not custody or revocation proof.

The validity window must satisfy `issuedAt <= checkedAt < expiresAt`, use UTC timestamps, fit the approved maximum duration and remain valid for the matrix policy window. Future-issued, expired, clock-ambiguous or rollover-overlapping keys refuse unless the approved rotation record explicitly names both generations and the transition interval. A new matrix or crosswalk version always requires a new sign-off envelope.

The algorithm allowlist is an external governance input. Until it is supplied, any algorithm value is `unknown`, not implicitly accepted. The reader must reject weak, deprecated, unregistered or key-type-incompatible algorithms before signature verification.

Additional fail-closed codes:

| Code | Condition | Result |
|---|---|---|
| `PQ01_OWNER_DECISION_MISSING` | role has no explicit Approve/Reject/Defer decision | `Incomplete`/`Blocked`; matrix unsigned |
| `PQ01_OWNER_DECISION_UNAUTHORIZED` | decision signer is not the registered owner for that role | refusal; no fallback to local authorship |
| `PQ01_CUSTODY_PROOF_MISSING` | protected custody, key version or public-key digest proof absent | `EvidenceUnavailable`; do not sign |
| `PQ01_REVOCATION_PROOF_MISSING` | lookup source, response version or checked-at proof absent | `EvidenceUnavailable`; no consumption |
| `PQ01_VALIDITY_WINDOW_INVALID` | future, expired, ambiguous or out-of-policy validity interval | refusal; preserve historical record |
| `PQ01_ALGORITHM_NOT_ALLOWLISTED` | algorithm is missing, deprecated or not in the approved registry | refusal; no algorithm fallback |
| `PQ01_ROLE_COLLISION_UNRESOLVED` | incompatible roles share identity/key without approved exception | refusal; no auto-downgrade |
| `PQ01_ROTATION_OVERLAP_UNAPPROVED` | two key generations overlap without an approved transition record | refusal; no dual acceptance |

## Appendix C · signer-registry closure checklist

**Closure ID:** `PQ-01-SIGNER-CLOSURE-2026-12-27-v1`  
**Closure state:** `Open / Unsigned / EvidenceUnavailable`

The coordinator may close the registry intake only when every checkbox below has an immutable supporting reference. A checked item means “evidence supplied and independently reviewed”; this working document contains no checked approvals.

| Gate | Required closure evidence | Reviewer / decision | Current state |
|---|---|---|---|
| Six owner decisions | Six explicit `Approve`, `Reject` or `Defer` records, each bound to role, owner identity, matrix version, crosswalk ID and policy version | Governance coordinator verifies no missing or duplicate role | `Open` |
| HSM/custody proof | Protected store/HSM reference, key version, public-key export digest, access owner and retrieval timestamp for each role | Security owner verifies custody does not expose private key material | `EvidenceUnavailable` |
| Algorithm allowlist | Versioned approved algorithm/key-type registry and deprecation state | Governance approver verifies every intake algorithm is allowlisted | `EvidenceUnavailable` |
| Validity window | UTC issued/expiry values, maximum duration and trusted-clock result for each key | Core reader verifies `issuedAt <= checkedAt < expiresAt` | `EvidenceUnavailable` |
| Revocation evidence | Lookup source/version, checked-at timestamp and current non-revoked response for each key/role | Security or CA owner verifies freshness and ambiguity refusal | `EvidenceUnavailable` |
| Collision resolution | Owner/keyRef/publicKeyDigest matrix, incompatibility analysis and any approved exception with scope/expiry | Governance approver resolves every collision before sign-off | `Open` |
| Rotation overlap | Old/new generations, transition interval, dual-read boundary and revocation order | Deployment/CA owner approves overlap or records refusal | `EvidenceUnavailable` |
| Final registry digest | Canonical registry bytes, exact length and SHA-256 bound to signer-set version | Core reader compares frozen bytes before consumption | `Pending` |

Closure is fail-closed: one missing, stale, ambiguous, colliding or unsigned gate keeps the registry `Open` and the matrix `Unsigned`. Closure never creates a key or signature; it only authorizes a later, separate signing operation after all evidence is present.

### Closure refusal codes

| Code | Closure failure | Result |
|---|---|---|
| `PQ01_SIGNER_CLOSURE_OWNER_MISSING` | fewer than six role decisions or duplicate role assignment | `Incomplete`/`Blocked` |
| `PQ01_SIGNER_CLOSURE_CUSTODY_UNPROVEN` | any HSM/protected-custody proof is absent or unreadable | `EvidenceUnavailable`; do not sign |
| `PQ01_SIGNER_CLOSURE_ALGORITHM_UNAPPROVED` | algorithm/key type lacks an allowlist approval | refusal; no fallback |
| `PQ01_SIGNER_CLOSURE_VALIDITY_UNPROVEN` | trusted-clock or validity-window evidence is missing/ambiguous | refusal; preserve historical record |
| `PQ01_SIGNER_CLOSURE_REVOCATION_UNPROVEN` | current revocation response is missing, stale or ambiguous | `EvidenceUnavailable`; no consumption |
| `PQ01_SIGNER_CLOSURE_COLLISION_OPEN` | role/key collision has no approved resolution | refusal; no auto-downgrade |
| `PQ01_SIGNER_CLOSURE_ROTATION_OPEN` | overlapping generations lack a signed transition approval | refusal; no dual acceptance |
| `PQ01_SIGNER_CLOSURE_DIGEST_MISSING` | canonical registry digest/length is absent | `EvidenceUnavailable`; matrix remains unsigned |

## Appendix D · final signer-registry handoff summary

| Closure gate | Owner | Exact input | Evidence ID | Refusal code | Approval dependency |
|---|---|---|---|---|---|
| Six owner decisions | Governance coordinator | Six role-bound decision records for the frozen matrix/crosswalk/policy versions | `pq01.signer.owner-decisions/v1` | `PQ01_SIGNER_CLOSURE_OWNER_MISSING` | Governance approver accepts all six role decisions |
| HSM/custody proof | Security owner + each role owner | Protected store/HSM reference, key version, public-key export bytes, digest, access owner and retrieval time | `pq01.signer.custody-proof/v1` | `PQ01_SIGNER_CLOSURE_CUSTODY_UNPROVEN` | Security owner approves custody without private-key export |
| Algorithm allowlist | Governance + security/CA owner | Versioned algorithm/key-type allowlist and deprecation state | `pq01.signer.algorithm-allowlist/v1` | `PQ01_SIGNER_CLOSURE_ALGORITHM_UNAPPROVED` | Governance freezes approved algorithms before intake |
| Validity window | Core reader + governance | UTC issued/expiry values, maximum duration and trusted-clock result per key | `pq01.signer.validity-proof/v1` | `PQ01_SIGNER_CLOSURE_VALIDITY_UNPROVEN` | Trusted clock and policy window are approved |
| Revocation evidence | CA/endpoint owner | Lookup source/version, checked-at timestamp and current non-revoked response | `pq01.signer.revocation-proof/v1` | `PQ01_SIGNER_CLOSURE_REVOCATION_UNPROVEN` | CA/endpoint owner approves source freshness and ambiguity refusal |
| Collision resolution | Governance approver | Owner/keyRef/publicKeyDigest matrix plus scoped exception records, if any | `pq01.signer.collision-resolution/v1` | `PQ01_SIGNER_CLOSURE_COLLISION_OPEN` | Governance approves separation or a bounded exception |
| Rotation overlap | Deployment + CA owner | Old/new generations, transition interval, dual-read boundary and revocation order | `pq01.signer.rotation-approval/v1` | `PQ01_SIGNER_CLOSURE_ROTATION_OPEN` | Deployment/CA approve overlap or explicit single-generation cutover |
| Final registry digest | Core reader + governance coordinator | Frozen canonical registry bytes, exact length and SHA-256 bound to signer-set version | `pq01.signer.registry-digest/v1` | `PQ01_SIGNER_CLOSURE_DIGEST_MISSING` | Core verifies bytes before separate signing operation |

All eight evidence IDs are proposed references only. None has supplied bytes, signatures or approvals. The summary closes the documentation handoff, not the signer registry itself.

## Appendix E · external signer-input register

This register is the intake contract for the eight proposed evidence IDs. Each row requires an external owner to deliver immutable artifact bytes and references. Empty or placeholder fields remain `EvidenceUnavailable`.

| Evidence ID | Owner | Exact artifact | Byte/SHA requirement | Validity / revocation | Refusal code | Approval dependency |
|---|---|---|---|---|---|---|
| `pq01.signer.owner-decisions/v1` | Governance coordinator | Six canonical role decision records bound to matrix/crosswalk/policy versions | UTF-8 no-BOM canonical bytes; exact byte length and lowercase SHA-256 | Decisions carry issued/expiry and current owner status | `PQ01_SIGNER_CLOSURE_OWNER_MISSING` | Governance approver accepts all six decisions |
| `pq01.signer.custody-proof/v1` | Security owner + role owners | Protected-store/HSM custody attestations with key version and public-key export | Attestation bytes plus exact exported public-key length/SHA-256; no private key bytes | Custody reference must be current; revocation source/version included | `PQ01_SIGNER_CLOSURE_CUSTODY_UNPROVEN` | Security owner approves protected custody |
| `pq01.signer.algorithm-allowlist/v1` | Governance + security/CA | Versioned algorithm/key-type allowlist and deprecation record | Canonical registry bytes, length and SHA-256 | Allowlist version active at sign time; revoked/deprecated algorithms rejected | `PQ01_SIGNER_CLOSURE_ALGORITHM_UNAPPROVED` | Governance freezes approved algorithm set |
| `pq01.signer.validity-proof/v1` | Core reader + governance | Per-key UTC issued/expiry record and trusted-clock observation | Canonical record bytes, length and SHA-256 | `issuedAt <= checkedAt < expiresAt`; clock rollback/unavailability refuses | `PQ01_SIGNER_CLOSURE_VALIDITY_UNPROVEN` | Trusted-clock and policy maximum window approved |
| `pq01.signer.revocation-proof/v1` | CA/endpoint owner | Revocation lookup response with source, version, checked-at and key status | Raw response bytes, length and SHA-256; source identity pinned | Response must be current, authenticated and non-revoked; ambiguity refuses | `PQ01_SIGNER_CLOSURE_REVOCATION_UNPROVEN` | CA/endpoint owner approves source freshness |
| `pq01.signer.collision-resolution/v1` | Governance approver | Owner/keyRef/publicKeyDigest collision matrix and scoped exceptions | Canonical matrix/exception bytes, length and SHA-256 | Exception has scope, roles, policy version and expiry; no implicit reuse | `PQ01_SIGNER_CLOSURE_COLLISION_OPEN` | Governance approves separation or bounded exception |
| `pq01.signer.rotation-approval/v1` | Deployment + CA owner | Old/new key generations, transition interval, dual-read boundary and revocation order | Canonical rotation record, length and SHA-256; each generation pinned | Both generations require valid non-revoked status during approved interval | `PQ01_SIGNER_CLOSURE_ROTATION_OPEN` | Deployment/CA approve overlap or cutover |
| `pq01.signer.registry-digest/v1` | Core reader + governance coordinator | Frozen complete signer registry and signer-set version | Exact canonical registry bytes, byte length and lowercase SHA-256 | Digest is checked before signing; changed registry requires new version | `PQ01_SIGNER_CLOSURE_DIGEST_MISSING` | Core verifies frozen bytes for separate signing operation |

No row may be satisfied by a local path, Git author, producer receipt, rendered document, current TLS handshake, or an invented placeholder. External delivery must preserve the artifact bytes used for each SHA check and identify the responsible owner and approval record.

## Appendix F · closure summary and handoff order

**Summary ID:** `PQ-01-SIGNER-CLOSURE-SUMMARY-2026-12-27-v1`  
**State:** `Open / Unsigned / EvidenceUnavailable`

### Reader-checkable fields

The future reader can validate these fields once bytes are supplied, without creating authority:

- exact artifact schema/version, matrix version, crosswalk ID and signer-set version;
- canonical UTF-8/no-BOM bytes, exact byte length and lowercase SHA-256;
- role, owner ID, key reference, public-key digest and algorithm identifier;
- UTC issued/expiry ordering and policy maximum window;
- revocation source/version, checked-at timestamp and returned key status;
- owner decision enum and bound refusal reason;
- collision tuple `(role, ownerId, keyRef, publicKeyDigest, policyVersion, matrixVersion, crosswalkId)`;
- rotation generation, transition interval and revocation order;
- required refusal code and `Unsigned`/`EvidenceUnavailable` status propagation.

Reader validation cannot establish that a custody reference is real, that an owner is authorized, that a revocation source is trustworthy, or that a governance decision was independently approved. Those remain external deliverables.

### External governance deliverables

Governance must supply, through approved channels:

1. six owner decisions and owner identity approvals;
2. protected HSM/store custody attestations and public-key export bytes;
3. the versioned algorithm/key-type allowlist;
4. trusted-clock validity records;
5. authenticated, current revocation responses;
6. collision matrix and any scoped exception approvals;
7. rotation overlap approval or explicit single-generation cutover;
8. frozen signer-registry bytes with exact length/SHA-256.

### Required handoff order

`owner-decisions` → `custody-proof` → `algorithm-allowlist` → `validity-proof` → `revocation-proof` → `collision-resolution` → `rotation-approval` → `registry-digest` → separate signing operation. A missing or failed predecessor blocks all later steps. The signing operation must consume the frozen registry and matrix bytes; it may not recompute or silently replace them.

Final blockers are the absence of all eight deliverables, trusted signer/key approval, revocation source, collision/rotation decisions and exact frozen registry bytes. No evidence ID is `Passed`; no signer registry is closed; no authority, verdict or capability may be activated.
