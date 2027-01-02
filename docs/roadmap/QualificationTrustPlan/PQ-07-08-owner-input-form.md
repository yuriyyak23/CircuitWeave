# PQ-07/08 · D1–D6 owner input form

**ID:** `PQ-07-08-OWNER-INPUT-FORM-20261227-01`  
**Owner:** Host + Studio Integration; authority/schema + Deployment; CA/endpoint + independent pin issuer; independent verifier/Publishing  
**Revision:** v3  
**Status:** `Proposed` / `Blocked`; D1–D6 remain unanswered. Blank fields are intentionally empty.

## Revision basis and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- [Owner input sequence v2](PQ-07-08-owner-input-sequence.md), [sequence review](../archive/QualificationTrustPlan/PQ-07-08-sequence-review.md), [pin decision status](PQ-07-08-pin-decision-status.md), [pin owner decisions](PQ-07-08-pin-owner-decisions.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs (F18/ST07 and F16).

These documents/handoffs contain uncommitted content; the HEAD values do not freeze those bytes. The base transport contract header is older than current handoff revisions (Core `fb14dc8…`, HB `add92ff…`, Studio `5f5e585…`); its ACK note cites Studio `76ffca4…`. F18/ST07 says the approved transport tuple and producer receipt are absent; F16 says Host owns the immutable ExpectedContext/receipt source and same-attempt authority, whose inputs are still needed.

**Revision note v2:** incorporates R1–R4 from [owner form completeness review](../archive/QualificationTrustPlan/PQ-07-08-owner-form-review.md): stage 0 has only a non-readiness intake disposition; signer algorithm allowlist approval is captured as external evidence; pin-selection binding is explicitly a versioned deployment artifact reference and not an evidence ID; CA and Deployment D5 approvals have separate fields. All fields remain blank and all D1–D6 states remain Proposed.

**Revision note v3:** the allowlist-to-PQ-02 evidence-reference link is unresolved after reader-first review. `PQ02-EV-SIGNER-REFERENCE` records a signer's approved algorithm/key reference, while `PQ02-EV-REGISTRY-REFS` names schema-registry records; the reviewed contracts do not explicitly map either slot to the exact allowlist artifact, its approval/signature and custody. No slot is selected by inference. See [PQ-07/08 algorithm link review](../archive/QualificationTrustPlan/PQ-07-08-algorithm-link-review.md).

## How to fill this form

For every artifact, name one accountable owner and provide an exact immutable artifact reference. Record byte length and SHA-256 from the supplied artifact, signature/key or authenticated-source details where applicable, validity/revocation facts, tuple correlation, and limits. Do not paste secrets into this document; identify the approved protected reference and custody owner. A blank or unavailable value remains `EvidenceUnavailable`/`NotRun`; it is not inferred. Reviewer disposition is separate from owner submission. No new evidence IDs, pins, credentials, approvals or status upgrades are created by this form.

## Stage 0 · frozen grant and deployment identity

**Decisions dependent:** D1–D6 common prerequisite  
**Existing PQ-02 refs:** `PQ02-EV-PACKAGE-BYTES`, `PQ02-EV-REGISTRY-REFS`, `PQ02-EV-SIGNER-REFERENCE`, `PQ02-EV-DEPLOYMENT-REVISION`

### Authority/schema owner submission

- Accountable owner / role: ______________________________
- Exact canonical grant/package artifact reference and version: ______________________________
- Source path or protected URI; source/custody owner: ______________________________
- Canonical byte length: ______________________________
- SHA-256 (externally supplied or computed from the exact supplied bytes; identify which): ______________________________
- Signature bytes/reference, signer role/key reference, algorithm and chain/trust source: ______________________________
- Approved TLS/signature algorithm allowlist artifact reference and version: ______________________________
- Allowlist byte length / SHA-256 / signature or authenticated registry source: ______________________________
- Allowlist approving owner/role and approval signature/evidence reference: ______________________________
- Algorithm membership result for the signer/package and exact applicable rule: ______________________________
- Allowlist validity/expiry/revocation lookup and checked time: ______________________________
- PQ-02 evidence-reference slot for exact allowlist artifact, approval and custody: **UNRESOLVED** (do not enter a new evidence ID; existing `PQ02-EV-REGISTRY-REFS` / `PQ02-EV-SIGNER-REFERENCE` are candidate references only pending owner mapping): ______________________________
- Registry artifact reference and revision: ______________________________
- `issuedAt` / `expiresAt` / signer revocation lookup and checked time: ______________________________
- Package scope, audience and policy identifiers: ______________________________
- Owner limits/refusal behavior: ______________________________

### Deployment/controller owner submission

- Accountable owner / role: ______________________________
- Exact deployment identity artifact reference and version: ______________________________
- `deploymentRevision`: ______________________________
- Endpoint / audience / scope / manifest reference: ______________________________
- Explicit credential-generation identifier(s) (identity only; no pin refs in stage 0): ______________________________
- Artifact byte length / SHA-256 / signature or authenticated controller source: ______________________________
- Validity/revocation and controller-generation facts: ______________________________
- Correlation to authority package/schema version: ______________________________
- Owner limits/refusal behavior: ______________________________

### Stage 0 reviewer disposition

- Reviewer / role: ______________________________
- Exact artifacts and revisions reviewed: ______________________________
- Byte/signature/registry/deployment tuple checks performed: ______________________________
- Refusal if absent/mismatched: ☐ `PQ02_SCHEMA_UNKNOWN` ☐ `PQ02_SIGNATURE_INVALID` ☐ `PQ02_SCOPE_MISMATCH` ☐ `PQ02_AUDIENCE_MISMATCH` ☐ `PQ02_EVIDENCE_INCOMPLETE` ☐ other existing approved code: __________
- Disposition and limits: ______________________________
- Reviewer signature/evidence reference and date: ______________________________
- Stage-0 intake disposition (does not change PQ-07/08 readiness): ☐ Artifact not supplied ☐ EvidenceUnavailable ☐ NotRun ☐ Submitted for reviewer decision
- Stage-0 reviewer result/limits: ______________________________

## Stage 1 · D4 independent client/server pin refs and custody

**Existing PQ-02 refs:** `PQ02-EV-DER-PINS`, `PQ02-EV-INDEPENDENT-PINS`  
Complete the following separately for the **client leaf** and **server leaf**.

| Field | Client-leaf expected pin | Server-leaf expected pin |
|---|---|---|
| Accountable CA/endpoint owner and role |  |  |
| Exact immutable pin/chain artifact reference and version |  |  |
| Protected source path/URI and custody owner |  |  |
| Exact source bytes or protected bytes reference |  |  |
| Byte length and SHA-256 of exact source bytes |  |  |
| Signature/authenticated source, signer/key role and algorithm |  |  |
| Named independent pin issuer and source role |  |  |
| Independent delivery/custody proof reference |  |  |
| Endpoint, audience/scope and generation correlation |  |  |
| Validity/revocation source and check/reference |  |  |
| Owner limits/refusal behavior |  |  |

### Deployment pin-selection binding (separate versioned artifact)

- Accountable Deployment owner / role: ______________________________
- Versioned deployment pin-selection binding artifact reference and version (**not a new evidence ID**): ______________________________
- Frozen stage-0 identity/package reference and digest: ______________________________
- Client pin ref from above: ______________________________
- Server pin ref from above: ______________________________
- Endpoint/audience/scope/generation tuple: ______________________________
- Binding byte length / SHA-256 / signature or authenticated source: ______________________________
- Explicit statement that stage-0 bytes were not silently changed: ______________________________
- Refusal behavior for missing/duplicate/non-independent refs: ______________________________

### Stage 1 reviewer disposition

- Independent reviewer / role: ______________________________
- Exact pin and custody artifacts reviewed: ______________________________
- Verification of exact bytes, side labels, distinct roles and stage-0 correlation: ______________________________
- Refusal: ☐ `PQ02_PIN_MISSING` ☐ `PQ02_PIN_CUSTODY_UNAVAILABLE` ☐ `PQ02_PIN_SOURCE_NOT_INDEPENDENT` ☐ `PQ02_ROLE_COLLISION` ☐ `PQ02_CORRELATION_MISMATCH` ☐ other existing approved code: __________
- Disposition, limits and signature/evidence reference: ______________________________
- Stage state: ☐ Proposed ☐ EvidenceUnavailable ☐ NotRun

## Stage 2 · D5 generation/revocation policy and current status

### CA + Deployment policy decision (versioned, separate from status)

- Accountable CA owner / role: ______________________________
- Accountable Deployment owner / role: ______________________________
- Exact policy artifact reference, version, path/URI, byte length and SHA-256: ______________________________
- Signature/authenticated source, signer/key role and algorithm: ______________________________
- Selected generation(s) and overlap rule: ______________________________
- Trusted-time source/tolerance and freshness bound: ______________________________
- Recheck points, cutover and retirement rules: ______________________________
- Credential/session expiry relationship: ______________________________
- Policy limits/refusal behavior: ______________________________

### Separate D5 owner approvals for the policy decision

- CA decision/clauses approved and approval date: ______________________________
- CA accountable approver name/role: ______________________________
- CA approval signature or authenticated approval evidence reference: ______________________________
- Deployment decision/clauses approved and approval date: ______________________________
- Deployment accountable approver name/role: ______________________________
- Deployment approval signature or authenticated approval evidence reference: ______________________________
- If a single joint artifact is used: exact artifact/version, covered clauses, both owner roles and both approval evidence references: ______________________________
- Reviewer confirmation that policy approvals are separate from current client/server revocation observations: ______________________________

### Current authenticated revocation status (separate per exact credential)

| Field | Client credential | Server credential |
|---|---|---|
| Accountable CA/revocation owner and role |  |  |
| Exact credential and generation reference |  |  |
| Authenticated status/source artifact reference |  |  |
| Byte length / SHA-256 / signature or authentication proof |  |  |
| `checkedAt`, validity/expiry and trusted-time reference |  |  |
| Recheck point under the policy above |  |  |
| Correlation to stage-0 identity and stage-1 pin binding |  |  |
| Owner limits/refusal behavior |  |  |

### Stage 2 reviewer disposition

- Reviewer / role: ______________________________
- Policy decision reviewed separately from point-in-time statuses: ______________________________
- Exact source/revision, freshness calculation and credential correlations: ______________________________
- Refusal: ☐ `PQ02_REVOCATION_UNKNOWN` ☐ `PQ02_EXPIRED` ☐ `PQ02_STALE_GENERATION` ☐ `PQ02_CORRELATION_MISMATCH` ☐ other existing approved code: __________
- Disposition, recheck deadline/trigger and limits: ______________________________
- Reviewer signature/evidence reference and date: ______________________________
- Stage state: ☐ Proposed ☐ EvidenceUnavailable ☐ NotRun

## Stage 3a · D1 Host G3 server-leaf validation boundary

- Accountable Host/launcher owner / role: ______________________________
- Exact repository/source revision: ______________________________
- Exact source path and symbol/callback/method: ______________________________
- TLS role and endpoint/audience: Host G3 client → Studio server
- Evidence for when actual remote server leaf is obtained/validated relative to handshake and first G3 application data: ______________________________
- Expected server pin ref and independent custody ref from stage 1: ______________________________
- Chain/SAN/EKU/revocation/freshness policy refs and recheck facts from stage 2: ______________________________
- Refusal path for missing ref, mismatch, stale/unknown status and invalid endpoint: ______________________________
- Source artifact byte length / SHA-256 / signature or repository provenance: ______________________________
- Limits and excluded paths: ______________________________

**Separate later live observation (not satisfied by this source-boundary note):** connection/session reference: __________; observed server-leaf DER length/SHA: __________; expected pin ref: __________; comparison result/refusal: __________; original context/attempt correlation: __________; immutable observation bytes/length/SHA: __________.

**Host reviewer disposition:** reviewer/role __________; exact source revision/path checked __________; point-before-data and fail-closed behavior __________; refusal code __________; limits __________; signature/evidence ref/date __________; state ☐ Proposed ☐ EvidenceUnavailable ☐ NotRun.

## Stage 3b · D2 Studio G3 client-leaf validation boundary

- Accountable Studio Integration owner / role: ______________________________
- Exact repository/source revision: ______________________________
- Exact source path and receiver/listener symbol: ______________________________
- TLS role and endpoint/audience: Studio G3 receiver → Host client
- Evidence for which connecting client leaf is compared and when admission is refused: ______________________________
- Expected client pin ref and independent custody ref from stage 1: ______________________________
- Chain/SAN/EKU/revocation/freshness policy refs and recheck facts from stage 2: ______________________________
- Refusal path for missing ref, mismatch, stale/unknown status and context mismatch: ______________________________
- Source artifact byte length / SHA-256 / signature or repository provenance: ______________________________
- Limits and excluded paths (WinUI and graph stay excluded): ______________________________

**Separate later live observation (not satisfied by this source-boundary note):** connection/session reference: __________; observed client-leaf DER length/SHA: __________; expected pin ref: __________; comparison result/refusal: __________; original context/attempt correlation: __________; immutable observation bytes/length/SHA: __________.

**Studio reviewer disposition:** reviewer/role __________; exact source revision/path checked __________; connecting-leaf/admission and fail-closed behavior __________; refusal code __________; limits __________; signature/evidence ref/date __________; state ☐ Proposed ☐ EvidenceUnavailable ☐ NotRun.

## Stage 4 · D3 same-session, generation and original-attempt binding

- Accountable Host owner / role: ______________________________
- Accountable Studio owner / role: ______________________________
- Accountable Deployment/schema owner / role: ______________________________
- Mapping artifact reference/version/path, byte length/SHA-256 and signature/source: ______________________________
- Frozen stage-0 identity reference/digest: ______________________________
- Stage-1 client/server pin-binding reference/digest: ______________________________
- Stage-2 policy/status references and applicable checked times: ______________________________
- Exact Host and Studio observation refs: ______________________________
- Same TLS connection/session identity and how independently evidenced: ______________________________
- Original `invocationId` / `attemptId` / `challenge` / correlation binding: ______________________________
- Endpoint / audience / scope / credential generation binding: ______________________________
- Explicit meaning (if any) of existing PQ-17/20 `applied pins`: ______________________________
- Mismatch/refusal behavior; no join based only on equal attempt/challenge: ______________________________
- Artifact limits and unsupported v1 semantics: ______________________________

**Independent reviewer disposition:** reviewer/role __________; exact mapping and observations checked __________; same-session and same-generation acceptance basis __________; refusal code __________; limits __________; signature/evidence ref/date __________; state ☐ Proposed ☐ EvidenceUnavailable ☐ NotRun.

## Stage 5a · D6 receipt-to-verdict mapping decision

- Accountable independent verifier/Publishing owner / role: ______________________________
- PQ-02 register owner / role: ______________________________
- Exact mapping-decision artifact reference/version/path, byte length/SHA-256 and signature/source: ______________________________
- PQ-17/20 schema revision and exact fields considered: ______________________________
- How existing G3 evidence bytes bind Host server-leaf and Studio client-leaf observations: ______________________________
- How expected pin refs/custody, session identity, generation and stage-2 status-policy evidence bind: ______________________________
- How the complete original attempt tuple and publication/outcome bind: ______________________________
- Decision: ☐ Existing v1 mapping sufficient (attach exact rule) ☐ Unsupported; separately versioned schema decision required
- Any schema proposal/version owner and dependency (if unsupported): ______________________________
- Limits, unsupported semantics and exact fail-closed mapping: ______________________________

**Mapping reviewer disposition:** reviewer/role __________; decision/evidence checked __________; rationale/limits __________; refusal if unresolved __________; signature/date __________; state ☐ Proposed ☐ EvidenceUnavailable ☐ NotRun.

## Stage 5b · D6 actual immutable receipt and verdict join

- Accountable Host receipt/observation owner / role: ______________________________
- Accountable Studio observation owner / role: ______________________________
- Accountable independent verifier / role: ______________________________
- Accepted stage-5a mapping artifact/version: ______________________________
- Exact original-attempt receipt ID and artifact reference: ______________________________
- Receipt byte length / SHA-256 / signature and signer/key trust reference: ______________________________
- Exact immutable Host + Studio observation artifact refs, byte lengths and SHA-256: ______________________________
- Stage-0 identity and stage-1 pin-selection refs/digests: ______________________________
- Stage-2 policy and point-in-time client/server status refs/checked times: ______________________________
- Same TLS session, original invocation/attempt/challenge/correlation, endpoint/audience/scope/generation join: ______________________________
- PQ-17/20 evidence row and same-attempt bindings checked: ______________________________
- Receipt/verdict limits; missing evidence disposition; no later-attempt repair: ______________________________

**Independent reviewer disposition:** reviewer/role __________; exact receipt/observation bytes verified __________; tuple and signer checks __________; failure/refusal code __________; limits __________; signature/evidence ref/date __________; state ☐ Proposed ☐ EvidenceUnavailable ☐ NotRun.

## Overall disposition and handoff

- D1 state: `Proposed` (do not promote here); owner/reviewer evidence refs: ______________________________
- D2 state: `Proposed`; owner/reviewer evidence refs: ______________________________
- D3 state: `Proposed`; owner/reviewer evidence refs: ______________________________
- D4 state: `Proposed`; owner/reviewer evidence refs: ______________________________
- D5 state: `Proposed`; owner/reviewer evidence refs: ______________________________
- D6 state: `Proposed`; owner/reviewer evidence refs: ______________________________
- Overall blocker / unavailable input / not-run work: ______________________________
- Next pool and exact owner dependency: ______________________________

**Limits and command outcome for this form:** read-only `git rev-parse HEAD`, scoped `git status --short`, and `Get-Content` of sequence v2, sequence review, pin status/decisions and F18/ST07/F16 handoffs. This is a blank form only; no owner input, approval, pin, digest, signature, source boundary or receipt was supplied. No tests, restore, build, runtime, live TLS or production-source inspection. WinUI and its graph were not accessed.
