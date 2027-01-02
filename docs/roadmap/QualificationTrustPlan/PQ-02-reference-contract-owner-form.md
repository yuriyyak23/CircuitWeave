# PQ-02 · referenced-evidence contract owner form

**Form ID:** PQ-02-reference-contract-owner-form-20261227-01
**Status:** Proposed / Blocked · all owner decisions below are intentionally unselected
**Purpose:** Record whether existing PQ-17/20 v1 evidence references are sufficient for each PQ-02 provenance item or a versioned extension is required. This form is blank by design. Do not infer approval, contract identity, evidence ID or supplied bytes from the form.

## Common owner decision record

Complete one record for each item in the sections below. If evidence is unavailable or the owner cannot establish v1 coverage, select neither option and leave the item Blocked.

- Item:
- Decision owner(s):
- Decision date/revision:
- Decision: [ ] existing approved v1 referenced-evidence contract is sufficient  [ ] versioned referenced-evidence extension required  [ ] unresolved / Blocked
- Exact approved contract ID/version (only if one exists):
- Registry/source resolving that contract:
- Exact signed bytes and signature coverage:
- Independent verifier identity/role and authorization source:
- Exact source role, capture point and event:
- Raw object schema/version, byte boundary, length and digest rule:
- Same-attempt join fields and binding source:
- Transfer/custody, resolver, retention and readback rule:
- Trusted time/revocation/freshness requirement:
- Refusal codes and outcome on unavailable/indeterminate data:
- Effective version and old-reader behavior:
- Actual evidence received and exact source reference (leave blank until supplied):
- Remaining blocker:

A form response is a design decision record only. Reader acceptance requires actual approved bytes, source authorization, exact digest/length verification and live same-attempt evidence. No free-text answer in this form becomes authority by being recorded.

## Typed per-item mapping decision records

Complete one record for each item below. The Choice is one single-valued enum field, not independent checkboxes. Enter exactly one token: V1_REFERENCE_SUFFICIENT, VERSIONED_EXTENSION_REQUIRED, or UNRESOLVED_BLOCKED. Leave it blank until an authorized owner decides; blank, conflicting, partially completed, or unsupported values mean UNRESOLVED_BLOCKED. No default is V1_REFERENCE_SUFFICIENT.

| Provenance item | Choice token (blank until decided) | Exact existing v1 field(s) and normative receipt semantics relied on | Or exact proposed extension schema/version and fields | Owner/source role and capture point | Raw bytes, length/digest, custody/evidence link | Verifier/refusal, effective version | Decision signer/quorum authorization reference | Unresolved state |
|---|---|---|---|---|---|---|---|---|
| Capture source/role |  |  |  |  |  |  |  | UNRESOLVED_BLOCKED until filled and authorized |
| Raw observation bytes/digest |  |  |  |  |  |  |  | UNRESOLVED_BLOCKED until filled and authorized |
| Host ExpectedContext construction |  |  |  |  |  |  |  | UNRESOLVED_BLOCKED until filled and authorized |
| Studio admission equality |  |  |  |  |  |  |  | UNRESOLVED_BLOCKED until filled and authorized |
| Trusted time/revocation |  |  |  |  |  |  |  | UNRESOLVED_BLOCKED until filled and authorized |
| Nonce replay transition |  |  |  |  |  |  |  | UNRESOLVED_BLOCKED until filled and authorized |
| Consume/ACK durability |  |  |  |  |  |  |  | UNRESOLVED_BLOCKED until filled and authorized |
| Custody/transfer |  |  |  |  |  |  |  | UNRESOLVED_BLOCKED until filled and authorized |

For each populated row, the owner decision must cite the exact contract clause/bytes for v1 or exact extension field IDs and signature coverage. “Receipt reference exists”, “independentSource is populated”, a generic contract title, or an evidence digest without source/custody resolution is not an accepted mapping. Any empty column needed for that item keeps the row UNRESOLVED_BLOCKED. Do not invent evidence IDs in this form; the evidence/custody cell may remain blank until the register owner has approved the mapping and the actual source is supplied.

## Decision signer and quorum record

- Governance authority defining the decision quorum and threshold:
- Required approving roles for v1 coverage decision:
- Required approving roles for extension/version decision:
- Quorum rule (unanimous or explicit threshold), abstention and conflict handling:
- Decision signer identities/roles and independently resolvable key authorization references:
- Signer revocation/freshness source and check event:
- Canonical owner-decision bytes/schema/version and exact signature coverage:
- Effective decision revision/date and old-reader behavior:
- Decision result: [ ] approved under named quorum  [ ] unresolved / Blocked
- Exact signed decision bytes/reference (leave blank until owners supply them):

No row becomes approved because this section is filled informally. The quorum and signer authorization contract itself must be defined by governance and verifiable from external references. Until then all item rows remain UNRESOLVED_BLOCKED.

## A. Capture source and role

- Item-specific decision: [ ] existing v1 reference contract  [ ] versioned extension  [ ] unresolved / Blocked
- Authorized issuer/observer role and scope:
- Key/trust reference and how role authorization is independently resolved:
- Capture-point type/instance and exact event:
- Who captures the event when the producer itself is Host or Studio:
- Signed receipt fields covering source identity, capture event, evidence reference and role:
- Verifier check and independent-source rule:
- Unsupported/unknown role refusal:
- Effective contract/version or extension/version:
- Exact external evidence needed before acceptance:
- Owner/blocker:

## B. Raw observation bytes and digest

- Item-specific decision: [ ] existing v1 reference contract  [ ] versioned extension  [ ] unresolved / Blocked
- Raw object type/schema/media version:
- Exact byte boundary (what bytes are retained):
- Byte length source and validation:
- Digest algorithm/domain and canonicalization version:
- Independent source for expected digest/reference:
- Receipt signature coverage over object reference/length/digest:
- Resolver, immutable retention and readback mechanism:
- Allowed transformations and separate source/destination identities:
- Missing/mismatch/changed-byte refusal:
- Effective contract/version or extension/version:
- Exact external evidence needed before acceptance:
- Owner/blocker:

## C. Trusted time, expiry and revocation

- Item-specific decision: [ ] existing v1 reference contract  [ ] versioned extension  [ ] unresolved / Blocked
- Trusted clock source/role and authorization:
- Grant acceptance observation bytes/reference and event:
- Studio admission observation bytes/reference and event:
- Grant issuedAt/expiresAt binding and deployment/key generation:
- CA/authority revocation response bytes/reference:
- checkedAt, maximum-age/freshness window, rollback/future handling:
- Whether admission must refresh instead of reuse issuance observation:
- Verifier check and stale/unavailable/revoked refusal:
- Effective contract/version or extension/version:
- Exact external evidence needed before acceptance:
- Owner/blocker:

Verdict signer signedAt/expiresAt/revocationRef apply to the verdict signer lifecycle; they do not by themselves prove grant or endpoint status at these upstream events.

## D. Nonce replay transition

- Item-specific decision: [ ] existing v1 reference contract  [ ] versioned extension  [ ] unresolved / Blocked
- Authoritative replay-state owner/service and source authorization:
- Exact nonce value or approved opaque reference representation:
- Issuer, audience and policy/version binding:
- Operation type: [ ] lookup  [ ] atomic consume  [ ] other (specify):
- State version/sequence and operation result bytes:
- Atomicity, durability and immutable readback rule:
- Bindings to deploymentRevision, invocation, attempt, correlation, Host session:
- Challenge-to-nonce relation (state rule or explicitly separate):
- Verifier replay check and duplicate/unknown refusal:
- Effective contract/version or extension/version:
- Exact external evidence needed before acceptance:
- Owner/blocker:

Do not infer nonce from challenge without an explicit approved mapping. Do not retry an unknown transition as a new attempt.

## E. Consume / ACK and durability

- Item-specific decision: [ ] existing v1 reference contract  [ ] versioned extension  [ ] unresolved / Blocked
- Studio local event owner and capture point:
- Host peer event owner and capture point:
- Governance-named durable store/observer owner:
- Event vocabulary and exact result states:
  - Consume accepted/refused:
  - ACK write attempted/completed:
  - receiver returned/failed:
  - peer receipt (if observable):
  - durable commit/readback:
- Exact event record bytes, length/digest and signed receipt coverage:
- Session/deploymentRevision/invocation/attempt/correlation/challenge binding:
- Event order/time source, retention and readback:
- Whether each fact is producer-side, independently observed or durably stored:
- Verifier check and unknown post-ACK/ACK-scope refusal:
- Effective contract/version or extension/version:
- Exact external evidence needed before acceptance:
- Owner/blocker:

An ACK write is not automatically peer receipt, receiver return, durable commit, publication, qualification or verdict. Existing PQ02-EV-LIVE-CONTEXT remains a context reference unless owners separately approve and register an outcome object.

## F. Custody and transfer

- Item-specific decision: [ ] existing v1 reference contract  [ ] versioned extension  [ ] unresolved / Blocked
- Source and recipient roles at each hop:
- Authenticated sender/recipient identity references:
- Transfer event/order/time and source/destination exact object reference:
- Length/digest comparison at each hop:
- Transformation, if any, and approved versioned rule:
- Revocation/expiry of custody references:
- Immutable retention/readback and resolver:
- Verifier chain-of-custody check and refusal:
- Effective contract/version or extension/version:
- Exact external evidence needed before acceptance:
- Owner/blocker:

Two copies supplied by the same producer and a producer-generated digest do not establish independent custody.

## G. Common PQ-17/20 tuple and version compatibility

- Exact mapping source for attemptId:
- Exact mapping source for invocationId:
- Exact mapping source for claimId:
- Exact subject tuple and subjectDigest source:
- Exact policyDigest/version source:
- Exact canonical scopeDigest source:
- Challenge source and relation to nonce:
- Applied/expected pin source roles, ordered references and custody:
- EvidenceId/kind/digest, receiptId/receiptDigest, independentSource and limitsDigest resolver:
- Are all observations bound to the same original attempt and exact grant/package?
- Version negotiation and unknown-version refusal:
- Existing v1 reader behavior with new referenced-evidence object:
- Compatibility test/evidence requirement (do not run here):
- Owner/blocker:

PQ-02 role-pin v1 names invocation and attempt but not claimId. The claimId source/binding must be decided, not guessed. A manifest digest is not automatically deploymentRevision. New fields or semantics must not be silently promoted into an existing v1 schema.

## H. Final owner disposition

- Per-item decisions complete: [ ] yes  [ ] no
- Exact approved contract IDs/versions:
- Exact external input references received:
- Unavailable rows and blockers:
- Refusal behavior for each unavailable or mismatched row:
- Independent verifier concurrence/source:
- Effective version and compatibility decision:
- Authority approval reference (owner-supplied; leave blank until it exists):
- Final disposition: [ ] design approved by named owners  [ ] remains Proposed / Blocked
- Owner names/roles and signed decision bytes (leave blank until supplied):

This form creates no evidence ID or receipt. Register identity updates, if any, require a separate owner decision after the contract and exact bytes exist.

## Revision note

- Review input: PQ-02-reference-form-review.md identified the missing exact v1-field/semantics map, mutually exclusive decision type and signer/quorum authority.
- This revision adds the per-item typed mapping table and explicit decision signer/quorum section. All choice and approval fields remain blank; all rows default to UNRESOLVED_BLOCKED.
- Core HEAD: 64eca38a541f6b1f2e9ea0c30eacc3da583309a4; HybridCPU Compilers HEAD: 9b71dd854d34f220998249558c5d5509a8cdf93c; Studio HEAD only: 76ffca4459ac417b072cc06288601538a0dad062. Other local edits/untracked files were preserved. No WinUI project or graph was inspected.
- Exact additional inputs: PQ-02-reference-form-review.md; current PQ-17-20-scoped-verdict-schema.md; current Core/HB and Studio handoff tails. Read-only commands: git rev-parse HEAD, git status --short, Get-Content and scoped rg. Document diff check only; no tests, restore, build or runtime.
- Limits/status: form refinement only, Proposed/Blocked. No evidence ID, contract ID, signer/quorum, approval, bytes, digest, receipt or verdict was added or claimed. Next pool: schema/verifier and governance owners fill and authorize each row using exact contract/source references; unanswered rows remain Blocked.

## Revisions, inputs, limits and result

- **Core HEAD:** 64eca38a541f6b1f2e9ea0c30eacc3da583309a4; other tracked changes and untracked documents exist and were preserved.
- **HybridCPU Compilers HEAD:** 9b71dd854d34f220998249558c5d5509a8cdf93c.
- **Studio HEAD only:** 76ffca4459ac417b072cc06288601538a0dad062; fresh handoff read. No WinUI project or graph inspected.
- **Exact inputs:** QualificationTrustPlan/README.md; PQ-02-reference-scope-decision-memo.md; PQ-02-referenced-evidence-decision-packet.md; PQ-02-referenced-evidence-review.md; PQ-02-receipt-contract-decisions.md; PQ-17-20-scoped-verdict-schema.md; PQ-17-20-verdict-review.md; current RepairPlan/handoff-core-hb.md; current RepairPlan/handoff-studio.md.
- **Evidence links:** [scope decision memo](PQ-02-reference-scope-decision-memo.md), [referenced-evidence packet](PQ-02-referenced-evidence-decision-packet.md), [gap review](../archive/QualificationTrustPlan/PQ-02-referenced-evidence-review.md), [receipt decision sheet](PQ-02-receipt-contract-decisions.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [PQ-17/20 review](../archive/QualificationTrustPlan/PQ-17-20-verdict-review.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).
- **Commands/outcomes:** read-only git rev-parse HEAD, git status --short, Get-Content and scoped rg completed. No tests, restore, build, runtime, or live evidence checks were run.
- **Limits:** blank owner form only. No decisions filled, evidence IDs, receipts, keys, signatures, bytes, digests or approvals invented.
- **Status/blockers:** Proposed / Blocked. All owner choices remain unselected; actual evidence and approved contract identity are absent.
- **Next pool:** authorized PQ-17/20 schema/verifier owners complete the per-item choice and exact contract references; upstream owners then supply raw bytes/source custody under the selected contract; PQ-02 register owners map only approved existing/new inputs after decisions.
