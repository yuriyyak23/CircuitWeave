# PQ-13–16 · G5 constituent artifact closure proposal

**ID:** `PQ-13-16-ARTIFACT-CLOSURE-v1`. **Owner:** Publishing + independent verifier for receipt closure; IP/Architecture, supplier/Release, EDA/Release and independent observer provide artifacts; Deployment approves trust and custody inputs. **Status:** `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; G5 `NotRun`. Proposal only: no shared schema is changed and no evidence is instantiated.

## Revisions and exact inputs

Checked Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`. Core has concurrent edits in docs/handoffs and source; preserved. Inputs reviewed: [PQ-13–16 evidence template](PQ-13-16-evidence-template.md), [verdict crosswalk](PQ-13-16-verdict-crosswalk.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [negative/refusal review](../archive/QualificationTrustPlan/PQ-17-20-negative-refusal-review.md), [QualificationTrustPlan queue](README.md), latest visible [Core/HB handoff](../RepairPlan/handoff-core-hb.md) and [Studio handoff](../RepairPlan/handoff-studio.md). Read-only commands: `Get-Content`, `git rev-parse HEAD`, `git status --short --untracked-files=no`. No build, test, restore, runtime, WinUI or project-graph command was run.

## Proposed versioned envelope

Propose a separate `pq-g5-artifact-closure/v1` canonical manifest, referenced by an evidence ID and digest from the G5 evidence package. It does not change `pq-scoped-verdict/v1`. It records the exact inventory bytes and a Merkle/root digest over canonical ordered rows. Every row identifies one immutable raw artifact or one signature/receipt artifact; rows never identify evidence by path alone.

```yaml
schema: pq-g5-artifact-closure/v1
closure_evidence_id: <assigned by authorized owner; absent until supplied>
closure_digest: <sha256 of canonical closure bytes>
subject_digest: <sha256>
policy_digest: <sha256>
scope_digest: <sha256>
attempt_id: <required uuid>
invocation_id: <required uuid>
claim_id: <required uuid>
challenge: <approved challenge reference>
limits_digest: <sha256 of approved limits manifest>
artifacts:
  - evidence_id: <unique immutable id>
    kind: <subject|intent|supplier|runtime-lock|constraint|report|observer-trace|receipt|signature>
    role: <exact role>
    raw_byte_length: <exact integer>
    raw_sha256: <sha256 of original bytes>
    media_type: <declared type>
    owner_id: <externally verified owner identity reference>
    custodian_id: <externally verified custodian reference>
    recipient_id: <approved recipient reference>
    transfer_id: <external transfer identity>
    received_at: <RFC3339>
    parent_evidence_ids: []
    tuple:
      subject_digest: <sha256>
      policy_digest: <sha256>
      scope_digest: <sha256>
      attempt_id: <uuid>
      invocation_id: <uuid>
      claim_id: <uuid>
      challenge: <approved challenge reference>
receipts:
  - receipt_evidence_id: <inventory evidence id>
    signature_evidence_id: <inventory evidence id>
    signer_key_id: <trusted external key ref>
    receipt_scope: G5
    covered_evidence_ids: [<complete set of required artifact IDs>]
    covered_artifact_root: <sha256 over canonical ordered covered rows>
    tuple: <same complete canonical tuple>
    signed_at: <RFC3339>
    expires_at: <RFC3339>
    revocation_ref: <trusted external reference>
required_roles: [<owner-approved role set>]
unavailable_roles: []
completeness: <Complete|Incomplete|Blocked>
```

Fields and enum names above are proposals. Owner-issued identity references and actual values must come from external trust inputs. A receipt row and signature are artifacts in the inventory themselves and cannot self-assert their trust.

## Constituent closure and G5 receipt coverage

The closure inventory contains separate raw-byte rows for: canonical subject manifest and source/BIR/HWIR/implementation/mapping; sequential intent and rights/signature; supplier release manifest, approval receipt, license, SBOM, component inventory, collateral and installed bytes; runtime lock, tool/PDK/image/path/environment pins; every constraint and corner/unit declaration; each raw report by required stage; observer configuration, ordered trace, loss/gap record, independent receipt and its signature. Each row has immutable ID, exact raw length/SHA, owner, custodian, authenticated recipient, transfer reference/time and the shared subject/policy/scope/attempt tuple.

The independent G5 receipt must cover the closure digest and the complete ordered set of constituent evidence IDs and raw digests, including signature/receipt artifacts, and attest which required stages it evaluated. It binds the full subject tuple, policy, canonical scope, attempt/invocation/claim/challenge, approved limits digest, source/runtime pins, report-stage completeness, unavailable events, parser versions, units/corners and result. If a receipt intentionally excludes a constituent artifact, that role must be explicitly outside the approved required role set; omission cannot be inferred as optional. Producer or supplier receipts alone do not establish independent G5 evaluation.

## Per-artifact closure crosswalk

`parent_package_digest` identifies the package/container bytes only. It never substitutes for child rows: every child is independently hashed from its original raw bytes and covered by the closure inventory and G5 receipt. The following cardinalities are structural expectations; the owner-approved required role set and stage matrix determine actual completeness.

| Parent / artifact role | Child evidence IDs and raw proof | Custody / recipient | Canonical tuple | Independent G5 receipt coverage | Cardinality / completeness | Refusal |
|---|---|---|---|---|---|---|
| Supplier package parent | One parent `evidenceId`, `parent_package_digest`, parent raw length/SHA; not proof for children | Supplier owner → named custodian → authenticated Release recipient, transfer reference/time for parent | Full closure tuple | Receipt names parent ID/digest and each required child ID/digest | Exactly one parent package reference when PQ-14 applies; parent alone is incomplete | `ParentDigestMismatch`, `CustodyGap`, `ReceiptCoverageIncomplete` |
| Supplier release manifest | Separate child ID, raw byte length/SHA, media type and parent ID | Supplier source owner, custodian, Release recipient and transfer metadata | Full closure tuple, release subject binding | Explicit child ID + digest in covered set | Exactly one selected manifest per subject/release | `ArtifactReferenceMissing`, `RawArtifactDigestMismatch` |
| Approval receipt and signature | Distinct receipt and signature child IDs, each with raw length/SHA; detached signature cannot inherit receipt digest | Issuer/signer and custody/recipient chain separately referenced | Full closure tuple and signer scope | Receipt and signature IDs separately covered; signer trust checked independently | Exactly one valid approval receipt and its required signature set | `UntrustedSigner`, `ReceiptBindingMismatch` |
| License manifest and SBOM | One child row per raw manifest, each length/SHA and parent package reference | Supplier owner/custodian → Release recipient | Full tuple and package digest relation | Receipt covers each required manifest ID/digest | At least one of each required format/role per approved package profile | `RequiredRoleMissing`, `ReceiptCoverageIncomplete` |
| Component inventory and installed bytes | One child per component inventory record and one row per installed component byte object; explicit child-to-component relation | Supplier source and install/receiving Release custodian; authenticated transfer reference | Full tuple, supplier release and installed-set digest | Receipt covers inventory and every installed child ID/digest | One-to-one closure for each installed component; no unlisted child | `InstalledBytesUnlisted`, `ChildInventoryMismatch` |
| Collateral files | One child ID per collateral file and separate IDs for detached signatures/issuer receipts | Named collateral owner/custodian and authenticated recipient for each transfer | Full tuple, component/release relation | Receipt covers every required collateral and signature child | Every owner-required collateral role exactly once unless approved multiplicity is specified | `CustodyGap`, `RequiredRoleMissing` |
| Runtime lock parent | One lock child ID with canonical lock raw length/SHA; parent lock digest is distinct from installed child hashes | Release owner/custodian → authenticated verifier recipient | Full tuple plus supplier release binding | G5 receipt covers lock ID/digest and linked child IDs | Exactly one active lock per subject/attempt | `RuntimeTupleMismatch`, `ScopeBindingMismatch` |
| Tool binaries, PDK, image, path/environment manifests | Separate child ID + raw length/SHA for each file/object/manifest; do not treat lock digest as child proof | EDA/Release owner, custodian, recipient and transfer metadata per object | Full tuple and exact lock digest | Receipt covers every object required by resolved lock, including paths/flags manifests | One child per required resolved object; complete resolution required | `AppliedPinMismatch`, `RequiredRoleMissing`, `ArtifactReferenceMissing` |
| Constraint manifest and constraint files | Manifest is a parent with its own raw length/SHA; each LEF/Liberty/SDC/clock/delay/exception/corner object has a separate child row and digest | EDA owner/custodian → Release/verifier recipient | Full tuple, runtime-lock digest, exact corner/units | Receipt covers manifest and each used raw constraint child | One manifest; every actually used constraint/corner present; no implicit defaults | `ConstraintMissing`, `ConstraintTupleMismatch`, `ReceiptCoverageIncomplete` |
| Physical reports | One immutable child ID per raw report; parent report-bundle digest is additional and cannot replace child hashes | Stage producer → observer/evaluator custodian → authenticated verifier recipient | Full tuple plus implementation, runtime, constraint and stage identity | Receipt covers each report ID/digest and stage/result metadata | Exactly one record per required stage/declared repetition; missing stages listed explicitly | `ReportMissing`, `ReportBindingMismatch`, `ObserverGap` |
| Observer receipt/signature | Receipt ID and signature ID are distinct child rows with raw length/SHA; observer trace and closure/loss record are separate child artifacts | Independent observer signer and custodian; authenticated verifier recipient | Full tuple, challenge, limits, ordered trace digest and complete report IDs | G5 receipt must cover its own raw receipt/signature artifacts through a trusted outer receipt/attestation, avoiding self-asserted signature coverage | One valid independent receipt per approved closure/attempt; every referenced trace/report child resolves | `UntrustedSigner`, `ReceiptCoverageIncomplete`, `SameAttemptMismatch` |

All row references are unique and resolve exactly once. An owner-approved role may specify cardinality greater than one; that multiplicity and ordering must be frozen in the limits/requirements manifest before capture. The G5 receipt covers the canonical ordered child-ID/digest set and declares required roles, observed roles and unavailable roles. Missing a required child or receipt reference makes closure `Incomplete`; untrusted custody, tuple mismatch, or unresolved identity makes it `Blocked`.

## Proposed G5 receipt cardinality and binding decision

There are two viable receipt forms; this proposal does not choose or approve one:

| Form | Parent package binding | Child artifact binding | Signer/source | Completeness and invalidation |
|---|---|---|---|---|
| **A · one aggregate G5 receipt per closure** | Receipt signs the closure evidence ID/digest and, when present, the parent package ID/raw length/SHA as a distinct row | Receipt signs the canonical ordered set of every required child evidence ID, exact raw length/SHA, role, and shared tuple; child omission, reorder where order is normative, or digest change invalidates the aggregate receipt | Independent verifier/observer identity and trusted key; supplier signature remains separate and cannot substitute for G5 signer | Exactly one accepted G5 receipt for one closure/attempt. Any missing required child, invalid signature, changed bytes, tuple mismatch or untrusted signer invalidates the whole closure |
| **B · one G5 receipt per child plus a closure receipt** | Parent package receives its own receipt/reference; parent digest never transitively proves child bytes | Each child has its own receipt binding its raw ID/length/SHA and tuple; an independent closure receipt then binds the ordered child receipt IDs/digests and completeness set | Every per-child signer/source must be explicitly approved for that role; the closure signer must be independent and trusted. Supplier signatures prove only supplier-issued claims | Exactly one valid child receipt for each required child and exactly one closure receipt. Missing/mismatched child receipt invalidates that child and the closure; no partial set may produce complete G5 |

For either form, bytes are hashed exactly as received; parsed or reserialized JSON is not the raw artifact digest. Receipt/signature files are themselves inventory children and must be authenticated by a distinct trust chain or an explicitly approved detached-signature rule. A receipt cannot authenticate itself merely by listing its own digest. Any changed or omitted required parent/child after signing makes the affected receipt stale and the closure `Incomplete` or `Blocked`; it cannot be repaired by retaining the parent package digest alone.

## Current PQ-17 v1 boundary and owner decision

PQ-17 v1 currently supports one evidence row with `evidenceId`, `kind`, evidence `digest`, same-attempt subject/policy/scope pins, one `receiptId` and one `receiptDigest`, plus `independentSource` and `limitsDigest`. Its prose requires a signed receipt to bind evidence kind/digest and the complete subject/policy/scope/pins/outcome, and requires a passed row's receipt to verify. It does **not** define a child artifact inventory, a receipt cardinality rule for a package containing many files, an ordered child-set digest, per-child receipt rows, custody/recipient fields, or recursive receipt-signature coverage. Therefore neither Form A nor Form B can be claimed as supported or approved by the current v1 shape; `receiptId`/`receiptDigest` alone does not establish constituent closure.

Required decision: Publishing + independent verifier, with Deployment and artifact owners, must select one form, define exact cardinality, canonical child ordering/set digest, signer/source roles, receipt and detached-signature custody, and omission/mismatch invalidation. They must then version a compatible evidence envelope/receipt contract or separately version the verdict schema. Do not silently extend or reinterpret PQ-17 v1. Until that decision and trusted keys/receipts are supplied, G5 closure remains `Proposed` / `Blocked`, evidence `EvidenceUnavailable`, G5 `NotRun`.

## Completeness and refusal

`Complete` is allowed only if every owner-approved required role has exactly one resolvable raw artifact, every row's bytes rehash to its declared length/SHA, custody references resolve to approved identities, all row tuples equal the closure tuple, and a trusted independent G5 receipt/signature covers the closure root and all required constituent IDs. Otherwise use `Incomplete` for a bounded, evaluable omission and `Blocked` for missing trust, authority, required tuple, custody or unresolved references. No incomplete closure maps to G5 `Passed`.

Refuse on non-canonical or duplicate fields/IDs, unknown schema/status, duplicate or unresolvable reference, missing raw bytes/length/SHA, digest mismatch, invalid parent/receipt set, untrusted or expired/revoked signer, custody/recipient gap, missing `invocation_id` or `claim_id`, any tuple mismatch, cross-attempt or cross-scope join, missing required report/stage, absent loss/gap accounting, changed runtime/constraints/pins, unapproved limits, or receipt that omits a required artifact. Suggested reasons: `ClosureNonCanonical`, `ArtifactIdDuplicate`, `ArtifactReferenceMissing`, `RawArtifactDigestMismatch`, `CustodyGap`, `UntrustedSigner`, `SameAttemptMismatch`, `ScopeBindingMismatch`, `RequiredRoleMissing`, `ObserverGap`, `LimitsUnapproved`, `ReceiptCoverageIncomplete`, `BoundExceeded`. Preserve original bytes and report the exact missing IDs; never synthesize, replace or join by path/name.

## Bounds and compatibility boundary

Propose only that the closure manifest and every raw artifact be bounded independently, with aggregate bytes, row count and ID sizes checked before allocation. No numeric PQ-13–16 artifact/package/report/closure limits are approved here. The PQ-17 v1 limits (1 MiB verdict, 256 evidence refs, 7 rows, 256-byte IDs) apply to the verdict artifact and its listed evidence references; they do not define nested closure size or artifact bytes. A compact G5 receipt may reference the closure evidence ID/digest, but a reader cannot treat that reference as covered until a separately versioned PQ-17-compatible envelope or explicitly approved receipt extension binds it. Do not silently add nested inventory fields to immutable PQ-17 v1.

## Scope separation

This proposal covers G5 physical evidence closure for one exact `Physical` subject, scope and attempt. Standard and ExtendedLocal remain separate; Protected and Remote require their own deployment, credential and containment evidence. COST1 and COST2 remain separate paired measurement rows and cannot supply physical reports, nor can physical reports fill COST evidence. Reuse across profiles, attempts or G5/COST rows is refused absent an independently approved new binding and receipt.

## Missing external inputs and next pool

Missing inputs: owner-approved canonical closure schema and required role set; trusted owner/custodian/recipient identities and custody records; canonical subject/policy/scope/attempt binding; IP and supplier collateral; installed supplier/runtime/PDK/constraint bytes; raw stage reports; observer identity/configuration, ordered trace and gap accounting; approved limits; independent G5 receipt/signature and verifier key/revocation source; and a versioned compatibility decision from Publishing/verifier for PQ-17 evidence references.

Next: Publishing + independent verifier define whether a separately versioned G5 receipt envelope can bind `closure_evidence_id`, `closure_digest` and all covered constituent IDs without changing PQ-17 v1; owners supply custody/trust and raw inputs; then conduct bounded reader/refusal review. Until then G5 is `Blocked`/`EvidenceUnavailable`, `NotRun`. No collateral, mapping, approval, pin, receipt, signature or verdict has been invented.

