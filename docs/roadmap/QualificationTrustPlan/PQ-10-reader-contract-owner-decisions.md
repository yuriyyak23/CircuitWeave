# PQ-10 · reader contract owner decision packet (blank)

**ID:** `PQ-10-READER-CONTRACT-OWNER-DECISIONS-v1`  
**Purpose:** collect versioned owner decisions for reader-contract gaps; this packet contains no selected values.  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`.

## Revision basis and exact inputs

Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c` with unrelated local source change preserved; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` per handoff. Concurrent Core documents and HB source change are preserved.

Inputs: [QualificationTrustPlan queue](README.md), [phase 03 deployment/capture](03-deployment-capture.md), [status matrix adversarial review](../archive/QualificationTrustPlan/PQ-10-status-matrix-adversarial-review.md), [PQ-10 observer coverage contract](PQ-10-observer-coverage-contract.md), [PQ-09/10 G2 reader acceptance](PQ-09-10-g2-reader-acceptance.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md), [Studio](../RepairPlan/handoff-studio.md), [Studio roadmap](../handoff-studio.md) handoffs. These are design references, not authority/evidence.

## Submission instructions

For each decision, the assigned owner must fill every answer field, identify the exact immutable evidence/version and signing authority, and state an effective scope/version. Empty, conflicting or unsigned answers remain unresolved. Do not copy proposed values from drafts into an approval by implication. This packet itself grants no authority.

## Canonical one-response envelope (blank)

Submit **one** canonical response envelope for each decision ID, including OD-04a and OD-04b separately. The envelope is the answer record; decision-specific fields below are its `answer` payload. Do not split one decision across informal messages or silently merge conflicting answers.

```text
OwnerDecisionResponse {
  responseSchemaId: [blank]
  decisionId: [OD-01 | OD-02 | OD-03 | OD-04a | OD-04b | OD-05]
  decisionVersion: [blank]
  status: [blank]
  ownerRole: [blank]
  approvingIdentity: [blank]
  authorityReference: [blank]
  effectiveScope: [blank]
  effectiveFrom: [blank]
  expiresOrReviewAt: [blank]
  dependencies: [blank exact decision IDs + artifact versions/digests]
  answer: [blank decision-specific exact shape below]
  evidenceRefs: [blank immutable artifact IDs, media/version, byte lengths,
                 digest algorithm/domain/value, issuer/role, scope/attempt,
                 signature or authority proof, resolver and freshness result]
  exactRawBytes: [blank artifact identity; no fabricated bytes]
  exactRawByteLength: [blank]
  exactRawDigestAlgorithmAndDomain: [blank]
  exactRawDigest: [blank]
  signatureRef: [blank; identify signed bytes and signer authority]
}
```

The schema, canonical encoding and approval/signature format for this response envelope are themselves **unresolved owner decisions**. This diagram is a blank answer shape, not an accepted wire or an instruction to fabricate a signature. A response without exact raw bytes/digest, an independently verifiable authority reference, scope, dependencies and evidenceRefs remains unresolved. Fixture evidence must be marked fixture-only and cannot stand in for deployment authority.

## OD-01 · Profile trust root and resolver

- **Owner role slot:** `[Deployment/controller trust-root owner]` + `[HB governance / independent observer profile owner]` + `[Core reader reviewer]`
- **Decision question:** What externally authorized source establishes the coverage profile issuer, exact profile bytes and the profile’s authority to define classes, exclusions, bounds and receipt cardinality?
- **Exact answer shape:**
  - Profile artifact ID/version/media type: `[owner answer]`
  - Exact profile byte length + digest algorithm/domain/value: `[owner answer]`
  - Authorized issuer identity/role and trust-root artifact ID/version/digest: `[owner answer]`
  - Resolver source and integrity/authentication mechanism: `[owner answer]`
  - Scope and G1 tuple binding fields: `[owner answer]`
  - Validity/trusted-time, revocation, anti-rollback and cache/freshness rules: `[owner answer]`
  - Exclusion authority and pre-attempt binding fields: `[owner answer]`
- **Required evidence:** signed/versioned trust-root and profile artifacts; resolver integrity/issuer evidence; G1 binding definition; independent positive/negative fixtures for unknown issuer, stale/revoked profile, digest mismatch, rollback and out-of-scope exclusion.
- **Fail-closed if unresolved:** acceptance `Blocked`; attempted G2 `EvidenceUnavailable`; verdict `Incomplete`/`Blocked`. Malformed or unauthorized supplied authority → reader `Refused`. No profile self-authorization.
- **Decision status / approver / date:** `[blank]`

## OD-02 · Receipt model and cardinality

- **Owner role slot:** `[Independent Verifier + schema owner]` + `[HB governance / observer issuer]` + `[Publishing resolver owner]`
- **Decision question:** Which model applies: one aggregate receipt, split class/interval receipts plus one final closure receipt, or an explicitly defined hybrid? No option is preselected.
- **Exact answer shape:**
  - Selected model/version: `[owner answer]`
  - Required receipt kinds and exact count rule: `[owner answer]`
  - Required class IDs × interval IDs → expected evidence/receipt cardinality: `[owner answer]`
  - Deterministic part order and range boundary convention: `[owner answer]`
  - Duplicate, extra, reuse, replay and orphan handling: `[owner answer]`
  - Final closure → parts binding fields/digests: `[owner answer]`
  - G2 verdict evidence ID mapping and consumption rule: `[owner answer]`
- **Required evidence:** versioned profile/schema text and exact bytes/digest; immutable resolver contract; independent fixtures for complete set, missing/extra/duplicate/reused part, overlapping/hole ranges, partial delivery and cross-attempt replay.
- **Fail-closed if unresolved:** no G2 positive result. Missing required part → G2 `EvidenceUnavailable`, verdict `Incomplete`/`Blocked`; contradictory/unauthorized/duplicate binding → `Refused`.
- **Decision status / approver / date:** `[blank]`

## OD-03 · Mixed-condition precedence and status mapping

- **Owner role slot:** `[Core reader owner]` + `[Independent Verifier policy owner]` + `[HB governance / observer]`
- **Decision question:** When multiple failures occur, which deterministic reader result wins, and which result is merely a verdict diagnostic?
- **Exact answer shape:**
  - Ordered precedence list for malformed bytes, invalid signature, missing authority, unavailable evidence, verified failed check and incomplete closure: `[owner answer]`
  - Reader result enum and definitions: `[owner answer]`
  - G2 evidence status mapping: `[owner answer]`
  - Verdict `Incomplete`/`Blocked`/`Rejected` mapping and authority: `[owner answer]`
  - Whether any state may be retried within the same attempt: `[owner answer]`
- **Required evidence:** versioned status table; independent compound-failure fixtures (bad signature + missing part, stale key + digest mismatch, missing profile + producer Passed, nonzero loss + valid signature) with one expected deterministic result each.
- **Fail-closed if unresolved:** acceptance `Blocked`; do not map reader `Refused` to verdict `Rejected`, and do not infer G2 Passed. Missing proof remains `EvidenceUnavailable`/`Incomplete`.
- **Decision status / approver / date:** `[blank]`

## OD-04a · Byte grammar and wire boundaries

- **Owner role slot:** `[HB governance / observer wire owner]` + `[Core reader owner]`
- **Decision question:** What exact grammar, canonical encoding and object boundaries define profile, receipt, event stream, process registry and referenced manifests before signature policy is applied?
- **Exact answer shape:**
  - Schema/profile ID and canonical encoding/number/string rules: `[owner answer]`
  - Receipt framing, record terminator, trailing-byte and duplicate-field rules: `[owner answer]`
  - Object inventory and exact signed-vs-referenced byte boundary identifiers (signature algorithm/authority remains OD-04b): `[owner answer]`
  - Digest algorithm/domain/recurrence; raw stream vs ordered digest relation: `[owner answer]`
  - Length/count/range fields and equality checks: `[owner answer]`
  - Size/count limits and reject-before-allocation behavior: `[owner answer]`
- **Required evidence:** owner-signed wire/profile specification; independent byte vectors for canonical encoding, receipt/event/manifest boundaries, digest recurrence, truncation, trailing bytes, overflow, mismatch and noncanonical input. Signature coverage vectors are owned by OD-04b after OD-04a is fixed.
- **Fail-closed if unresolved:** unknown/malformed/noncanonical/oversized or mismatched supplied bytes → `Refused`; unresolved required bytes → `EvidenceUnavailable`; no parsing/reserialization fallback. Signature coverage is not considered settled by OD-04a alone.
- **Decision status / approver / date:** `[blank]`

## OD-04b · Signer and key trust

- **Owner role slot:** `[observer key custodian/security authority]` + `[HB governance / observer issuer]` + `[Core reader owner]`
- **Decision question:** Which authorized observer roles/keys may sign each receipt kind, and how does the reader validate custody, validity, revocation freshness and the exact OD-04a byte input?
- **Exact answer shape:**
  - Authorized observer signer role and deployment binding: `[owner answer]`
  - Key ID/algorithm allowlist and receipt-kind signing cardinality (part/final): `[owner answer]`
  - Custody/trust-root reference and exact resolver: `[owner answer]`
  - Trusted-time source, validity, revocation freshness, anti-rollback and cache rules: `[owner answer]`
  - Exact signature input reference under OD-04a and verification result form: `[owner answer]`
- **Required evidence:** versioned authorized-key/custody and revocation-source artifacts; exact signed-byte vectors; independent valid, invalid, unauthorized, stale, revoked, rollback and key-rotation fixtures. Fixtures do not establish deployment authority.
- **Fail-closed if unresolved:** unavailable/stale key status → `Blocked`/`EvidenceUnavailable`; invalid signature, unauthorized key or signed-byte mismatch → `Refused`; no fallback to verdict signer.
- **Decision status / approver / date:** `[blank]`

## OD-05 · Process discovery and interval completeness

- **Owner role slot:** `[Host/Deployment process-containment owner]` + `[independent observer source owner]` + `[Core reader reviewer]`
- **Decision question:** What independent evidence proves the observer started in time and enumerated every evaluator/Csc descendant through exit, including races and collection loss?
- **Exact answer shape:**
  - Authoritative process source/API and its issuer/identity: `[owner answer]`
  - Observer-start-before-evaluator/Csc proof and clock/epoch semantics: `[owner answer]`
  - Process key namespace/creation identity and PID-reuse rule: `[owner answer]`
  - Parent/job/containment relation and root/unknown-parent semantics: `[owner answer]`
  - Child discovery, start/exit and shutdown-race completeness method: `[owner answer]`
  - Collection-health, source loss and unseen-child proof: `[owner answer]`
  - Stop boundary, lease check and post-close behavior: `[owner answer]`
- **Required evidence:** versioned Host/process-source contract and identity/containment evidence type; observer binding format; independent fixtures for late start, concurrent child creation, PID reuse, missing exit, lost child event, observer restart, expired lease and post-close event.
- **Fail-closed if unresolved:** interval/tree completeness is unverified → G2 `EvidenceUnavailable`, verdict `Incomplete`/`Blocked`. `closed=true` or `allRegisteredChildrenExited=true` alone is never sufficient.
- **Decision status / approver / date:** `[blank]`

## Cross-decision dependencies and current status

Required acceptance order (definitions may be drafted in parallel, but promotion follows this order):

1. **OD-01 profile authority prerequisite:** establish independently authorized issuer/trust root and resolver; without it no profile is trusted.
2. **OD-04a byte grammar/wire:** freeze profile/receipt/event canonical bytes, raw digest framing and exact signed-vs-referenced boundaries.
3. **OD-02 cardinality:** use the approved byte/profile grammar to specify aggregate/split shape, exact receipt set and part binding.
4. **OD-04b signing/key trust:** after OD-04a and OD-02 fix bytes and receipt kinds, define signer role/key authorization, custody, revocation freshness and signature coverage for each receipt kind.
5. **OD-03 status precedence:** map all mixed malformed, unavailable, stale, incomplete and verified-failure cases to separate reader, G2 and verdict outputs using the preceding definitions.
6. **OD-05 process proof:** bind authoritative process discovery/containment, interval and child closure to the now-defined profile, bytes, cardinality, signer and status rules.
7. **Core reader gate:** bounded reader review against independent fixtures covering each dependency and refusal; no live capture follows from ReaderReady alone.

No dependent gate is accepted until its prerequisite decision response and exact evidenceRefs are present and validated. In particular, process closure evidence cannot be interpreted before byte framing/cardinality and signer trust are fixed.

## Supersession, conflicts and partial responses (Proposed)

- **Partial response:** if any required envelope or decision-specific answer field is missing, any required evidenceRef is absent/unresolvable, raw bytes/length/digest/signature fields are incomplete, or dependencies are not version-pinned, that response is incomplete and does not satisfy its OD. Keep the decision `Proposed`/`Blocked`; dependent acceptance stays `Blocked`; no implicit fill from another response or from a draft.
- **Malformed/unauthorized response:** malformed exact bytes, raw digest/signature mismatch, unauthorized signer/role/scope or contradictory dependency digest produces reader `Refused` when validation is available; preserve the exact response bytes and reason. It is not promoted or silently repaired.
- **Supersession:** a new response may supersede an earlier one only when an authorized owner explicitly names the prior response ID/version/digest and supplies a new complete envelope with an effective time and scope. Preserve both immutable records and the supersession reason. No last-writer-wins behavior is assumed.
- **Conflicting responses:** two non-superseding responses for the same decision/scope/version, even if each is individually signed, leave the decision `Blocked` until the authorized conflict-resolution owner issues a complete resolution response referencing both exact response digests. Reader does not choose by timestamp, file order or newer-looking version alone.
- **Expiry/revocation:** expired, revoked or freshness-unverifiable authority/evidence cannot satisfy a current dependency; classify only under the OD-03 approved status table. Absence of that table remains `Blocked`.
- **Fixtures:** fixture-only evidence validates reader behavior and cannot satisfy authority, deployment, G1, observer or process-proof inputs.

## V3 review corrections · Proposed

**ID:** `PQ-10-OWNER-PACKET-V3-CORRECTIONS-v1`; owner roles: HB governance + independent observer, Core reader, Deployment/controller for G1 and security/key custodian for authority. All answer values and evidence remain blank.

### Signed envelope and response lifecycle refinement · Proposed

Candidate non-circular boundary: owners must version an unsigned canonical payload containing decision ID/version, owner role and identity reference, authority reference, effective scope/time, exact version-pinned dependencies, complete answer and evidence references. The signature is a separate envelope field over the exact unsigned payload bytes (and any domain/key binding specified by the approved contract); it is excluded from those bytes. The signed payload's scope and authority must exactly match the scope and authority used by the reader. The raw signed envelope and unsigned payload each need independently specified byte boundaries, length and digest. Encoding, domain, algorithm and trusted issuer remain unresolved; this proposal is not an approved wire.

Exact replay: receipt of identical raw response bytes and identical ID/version/scope must not create another approval or advance a gate; whether it is reported idempotently or refused is an owner decision. Same ID/version with different bytes, or non-superseding conflicting responses, remains Blocked pending authorized resolution; no timestamp selection.

Revalidation: resolve a version-pinned dependency graph from approved response bytes. Supersession, revocation, expiry, missing evidence or changed digest blocks every transitive dependent response until independently revalidated against the exact replacement inputs and scope; preserve historical records. A signature over prior bytes does not authenticate a replacement. No fixture establishes authority. G1 tuple/pins remain independent prerequisites; unresolved inputs leave G1/G2 NotRun.

Revision recheck: Core `f47ed43f64ec43381e4cf6beac0461b063e7b7e2`; HB `062ca5af99a0e4066327c6e66370528f0c92365f`; Studio `f9aac636720271c0ec3529c71672b3b457b7c49d`. Inputs: [queue](README.md), [phase 03](03-deployment-capture.md), [v4 review](../archive/QualificationTrustPlan/PQ-10-owner-decisions-v4-review.md), fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs. The new revisions alone do not provide owner approval, G1 tuple/pins or observer receipt; prior reader-implementation assumptions require renewed source review. No reader source or build graph inspected in this documentation slice. Commands: read-only `git rev-parse`, `git status --short`, `Get-Content`; no build, restore, tests or runtime. Limits remain Proposed. Status Proposed/Blocked/EvidenceUnavailable; G1/G2 NotRun. Blockers: owner-approved canonical bytes and authority, external G1 tuple/pins, observer/key inputs and independent fixtures. Next: owner decisions and Core reader-scope review at current revisions.

- **External G1 prerequisite:** before accepting any profile-to-G1 binding or attempt-scoped decision, independently validate the approved deployment/controller tuple, its scope and separately issued expected pins. Missing or unavailable tuple/pins blocks that binding and dependent capture; G1/G2 remain `NotRun` until separately evaluated. Establishing profile issuer trust may be drafted independently, but it does not establish a G1 tuple.
- **Canonical response completeness:** one response per decision ID must supply every required envelope and decision-specific field, exact immutable raw bytes, byte length, digest algorithm/domain/value, scope, signer authority, version-pinned dependencies and resolvable evidence references. The owner must version the required field set and exact canonical encoding; unknown/duplicate fields, malformed bytes, digest/signature mismatch or unauthorized signer must refuse under that approved grammar. Missing fields or unresolved evidence remain `Proposed`/`Blocked`; do not combine partial responses. The blank diagram above is not a selected grammar.
- **Evidence reference completeness:** each reference must identify exact immutable raw bytes and length/digest, media/schema version, issuer and role, scope/attempt where applicable, signature coverage, resolver and freshness evidence, plus classification as authority, decision, implementation evidence or fixture-only. A fixture cannot supply authority. These are required answer fields, not supplied evidence.
- **Dependency invalidation:** every response pins the exact upstream decision ID/version/digest and scope. If an upstream response is superseded, revoked, expires or no longer resolves, mark dependent decisions `Blocked` pending explicit revalidation against the new authorized inputs; preserve historical bytes and do not silently carry approvals forward. Conflicting or duplicate distinct responses remain `Blocked` until an independently authorized, versioned resolution references all relevant digests. Exact replay handling requires an owner decision; no implicit last-writer-wins.
- **OD-04 boundary:** OD-04a defines immutable byte-set identifiers and grammar for signed and referenced objects. OD-04b chooses signer/key trust and signature coverage only by referencing the exact approved OD-04a version/digest and byte-set identifiers; it must not redefine those bytes. Any desired byte change returns to OD-04a and invalidates dependent decisions pending revalidation.
- **Fail-closed propagation:** unresolved or invalid authority/decision blocks dependent gates; unavailable required evidence for a concrete attempt yields G2 `EvidenceUnavailable` and verdict diagnostic `Incomplete`/`Blocked`; malformed or unauthorized submitted bytes yield reader `Refused`. Only the independent verifier may issue a verdict; this packet issues none.

**Revision/inputs:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c` (unrelated local source change preserved); Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` per handoff. Inputs: [queue](README.md), [phase 03](03-deployment-capture.md), [v3 adversarial review](../archive/QualificationTrustPlan/PQ-10-owner-decisions-v3-review.md), this packet and fresh [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs. **Limits/outcome:** no numeric bounds or owner values selected; read-only `git rev-parse`, scoped `git status --short`, `Get-Content`; only this packet changed. Tests, build, restore and runtime `NotRun`; WinUI and graph excluded. Evidence links are design references. **Status/blockers:** `Proposed`/`Blocked`/`EvidenceUnavailable`; G1/G2 `NotRun`; external authority, G1 tuple/pins, canonical schema, authenticated owner responses and fixtures remain absent. **Next:** owners version the response grammar and provide authorized decisions; Core reviews exact bindings and invalidation behavior before any capture.

No decision is filled or implied by this template. Bounds remain `Proposed`; G1/G2 remain `NotRun`. External blockers: authorized profile/trust root and resolver, approved G1 tuple/independent pins, observer adapter/deployment, observer key custody/revocation, process discovery evidence, immutable receipt resolver, and owner-provided independent fixtures.

**Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of queue/phase/review/handoffs. Only this new packet is owned. No tests, build, restore, runtime, WinUI or graph operation. Evidence links above are design references only; no authority, identity, pin, approval, receipt, fixture or verdict was created.

**Next pool:** named owners fill and sign the split OD-04a/OD-04b responses and other decision rows with exact versioned artifacts/evidence; Core reviews the completed, nonconflicting packet for consistent profile, byte, signer, status and process-closure bindings before any reader activation or capture.
