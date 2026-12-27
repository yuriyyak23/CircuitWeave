# PQ-13–16 · reader-first evidence intake template

Этот файл — пустой шаблон приёма доказательств. Его заполнение не создаёт supplier approval, provenance, authority или qualification verdict. Reader обязан отказать при отсутствии обязательного поля, несовпадении pin, неясном владельце или смешении попыток.

## 0. Общая оболочка записи

```yaml
record:
  evidence_id: "<assigned by owner; do not invent>"
  pq_ids: [PQ-13, PQ-14, PQ-15, PQ-16]
  status: Proposed # Proposed|ReaderReady|WriterReady|Integrated|Blocked|EvidenceUnavailable|NotRun
  owner: "<named owner>"
  independent_reviewer: "<named reviewer or null>"
  created_utc: "<RFC3339>"
  source_revision:
    core_head: "<exact HEAD or unavailable>"
    hardwarebridge_head: "<exact HEAD or unavailable>"
    studio_consumer_revision: "<exact revision or unavailable>"
  profile: Standard # Standard|ExtendedLocal|Protected|Remote|Physical
  qualification_scope: "<exact profile, target, implementation and expiry>"
  correlation:
    attempt_id: "<same attempt across all documents>"
    invocation_id: "<required exact invocation; missing is refusal>"
    claim_id: "<required exact claim; missing is refusal>"
  subject_digest: "<SHA-256 of canonical subject manifest>"
  canonical_binding: # Proposed; one immutable tuple referenced by every evidence item and receipt
    schema: "pq-13-16-binding/v1 (proposed)"
    binding_evidence_id: "<assigned by authorized owner; do not invent>"
    subject_digest: "<exact SHA-256>"
    policy_digest: "<exact SHA-256>"
    scope_digest: "<exact canonical scope SHA-256>"
    attempt_id: "<required exact UUID>"
    invocation_id: "<required exact UUID>"
    claim_id: "<required exact UUID>"
    challenge: "<required approved challenge/nonce reference>"
    canonical_bytes_item_id: "<raw inventory item reference>"
    canonical_bytes_length: "<exact integer>"
    canonical_bytes_sha256: "<exact SHA-256>"
  supplied_files: [] # Proposed per-artifact tuple: evidence_id, path/ref, byte_length, sha256, media_type, owner, custodian, recipient, transfer_id, received_utc, raw_bytes_item_id
  limits:
    max_document_bytes: "<declared limit>"
    max_report_bytes: "<declared limit>"
    max_manifest_entries: "<declared limit>"
  missing_inputs: []
  refusal_reasons: []
```

`subject_digest` is calculated from supplied canonical bytes only. A path, filename, local build result or producer assertion is not a substitute for a digest. Every file entry must carry exact byte length and SHA-256; unknown values remain unknown and force `Blocked` or `EvidenceUnavailable`.

**Proposed custody/evidence extension, pending owner approval:** every supplied artifact, detached signature, report, lock, manifest and receipt has a stable immutable `evidence_id`, raw `byte_length`, raw-byte `sha256`, media type, source owner, custodian, authenticated recipient/transport reference, transfer ID and received time. The exact raw bytes remain available read-only. Each cross-reference names the evidence ID and digest; names or paths alone do not identify evidence. These fields create no owner, custodian, recipient, provenance or approval until external owners supply and authenticate them.

The `canonical_binding` is one immutable record for subject, policy, scope, attempt, invocation, claim and challenge. Every PQ-13–16 package, installed-byte manifest, report and signed receipt references its evidence ID/digest and repeats or verifiably binds this tuple. Missing `invocation_id` or `claim_id`, an unavailable value, or a mismatch is `SameAttemptMismatch`/`ScopeBindingMismatch` and refuses the package; neither field is a wildcard. This proposed binding must be approved and versioned before reader activation.

## 1. PQ-13 · subject digest and sequential intent

```yaml
pq13:
  subject:
    source_snapshot_sha256: "<exact or unavailable>"
    bir_sha256: "<exact or unavailable>"
    hwir_sha256: "<exact or unavailable>"
    rtl_or_implementation_sha256: "<exact or unavailable>"
    mapping_sha256: "<exact or unavailable>"
    selected_root: "<fully qualified identity>"
    implementation_id: "<immutable id>"
  intent:
    schema: "<version>"
    ports: "<canonical bytes or digest>"
    clock_reset_protocol: "<canonical bytes or digest>"
    latency_and_stall: "<canonical bytes or digest>"
    state_and_memory_contract: "<canonical bytes or digest>"
    source_to_bir_to_hwir_mapping: "<canonical bytes or digest>"
  ip_owner:
    identity: "<issuer identity>"
    signature: "<detached signature file and digest>"
    signed_subject_digest: "<must equal record.subject_digest>"
    rights_and_expiry: "<canonical bytes or unavailable>"
  reader_checks:
    - exact subject digest equality across all six identities
    - implementation and mapping belong to the same attempt
    - protocol, reset, widths and latency are explicit
    - signature scope and expiry are valid
```

Any missing BIR/HWIR/implementation/mapping link, cross-attempt substitution, or unsigned transfer is a refusal. A local candidate or replay does not establish IP ownership.

## 2. PQ-14 · supplier package

```yaml
pq14:
  supplier:
    legal_name: "<supplier>"
    release_name: "<release>"
    release_version: "<version>"
    release_digest: "<SHA-256 of signed release manifest>"
    approval_receipt: "<evidence_id, raw byte_length, sha256, signed receipt file reference>"
    license_manifest: "<file, length, sha256>"
    sbom: "<SPDX/CycloneDX file, length, sha256>"
    component_inventory: [] # component, version, installed evidence_id, raw byte_length, sha256, source owner/custodian/recipient refs
    collateral_manifest: [] # evidence_id, file, role, raw byte_length, sha256, signature/issuer evidence refs, custody refs
  package_to_attempt:
    subject_digest: "<must equal record.subject_digest>"
    installed_bytes_manifest: "<file, length, sha256>"
    tool_pdk_binding: "<canonical bytes or digest>"
  reader_checks:
    - every installed component is present in the signed inventory
    - license and SBOM cover every component used by the run
    - approval signer and validity are explicit
    - collateral is exact bytes, not a generated summary
```

Supplier collateral, provenance and approval must be supplied by the named owner. The reader must not infer them from local hashes, package names, or a successful build.

## 3. PQ-15 · runtime lock and constraints

```yaml
pq15:
  runtime_lock:
    schema: "<version>"
    lock_digest: "<SHA-256 of canonical lock>"
    openroad_version: "<exact version>"
    yosys_version: "<exact version>"
    pdk: "<exact name/version>"
    lef_liberty_sdc: [] # each file, length, sha256, corner
    container_or_host_image: "<digest>"
    toolchain_paths: "<canonical manifest digest>"
    environment_and_flags: "<canonical bytes or digest>"
    expiry_or_revocation: "<explicit value>"
  constraints:
    constraint_manifest: "<file, length, sha256>"
    clocks: "<canonical bytes or digest>"
    io_delays: "<canonical bytes or digest>"
    exceptions: "<canonical bytes or digest>"
    corners_and_units: "<canonical bytes or digest>"
  installed_tuple:
    supplier_release_digest: "<must equal PQ-14>"
    runtime_lock_digest: "<must equal pq15.runtime_lock.lock_digest>"
    subject_digest: "<must equal record.subject_digest>"
  reader_checks:
    - lock resolves to the exact installed bytes
    - all constraints are present, bounded and unit-tagged
    - no package update, revocation or expiry occurred during the attempt
```

If any tool, PDK, LEF/Liberty, SDC, image, flag or constraint is absent or changed, set `Blocked`; do not reuse reports from another tuple.

## 4. PQ-16 · reports and independent observer receipt

```yaml
pq16:
  observer:
    identity: "<independent observer>"
    role_and_independence: "<canonical statement>"
    receipt_schema: "<version>"
    receipt_file: "<evidence_id, file ref, raw byte_length, sha256, custodian/recipient refs>"
    signature: "<evidence_id, signature file ref, raw byte_length, sha256, signer/custodian refs>"
  attempt_observation:
    attempt_id: "<must equal record.correlation.attempt_id>"
    invocation_id: "<must equal record.correlation.invocation_id>"
    claim_id: "<must equal record.correlation.claim_id>"
    challenge: "<same challenge/nonce as approved capture pins>"
    policy_digest: "<exact>"
    input_manifest_digest: "<exact>"
    limits_manifest_digest: "<exact>"
    output_manifest_digest: "<exact>"
    start_utc: "<RFC3339>"
    end_utc: "<RFC3339>"
    unavailable_events: []
  reports: [] # stage, report_type, implementation_id, input_sha, output_sha,
             # parser_version, units, corner, constraints_sha, warnings, file tuple
  completeness:
    required_stages: []
    observed_stages: []
    missing_stages: []
    metrics_withheld: []
  independent_checks:
    raw_bytes_rechecked: false
    pins_rechecked: false
    constraints_replayed: false
    supplier_claims_accepted_as_fact: false
```

The observer receipt must bind the original attempt, policy, inputs, limits, outputs and every report. A repeated run, provider-generated summary, or report without raw bytes is separate evidence and cannot repair a gap in the original attempt. Missing timing/DRC/LVS/CTS/RC or other required physical stages stay explicit in `missing_stages` or `metrics_withheld`; never insert zero or estimated values.

PQ-16 capture identity follows [PQ-09](PQ-09-capture-checklist.md): the receipt must also bind the approved expected-pins challenge, observer configuration identity, ordered trace digest and loss/gap accounting. `EvidenceUnavailable` is required for an unavailable event; it cannot be converted to `Passed` by a repeated capture.

## 5. Scope and status matrix

| Scope | Allowed evidence | Qualification effect |
|---|---|---|
| Standard | Local functional candidate with exact subject and runtime tuple | May remain `CandidateOnly`; never StrictIndependent |
| ExtendedLocal | Standard plus declared local extensions and their pins | `Incomplete` unless every extension is independently observed |
| Protected/Remote | Approved deployment, credentials, containment and observer evidence | Separate attempt and separate verdict |
| Physical | PQ-13–16 complete, same-attempt reports and independent receipt | Eligible for PQ-17 review only; does not itself issue a verdict |

Reader outcomes are monotonic: missing or mismatched evidence yields `Blocked`/`EvidenceUnavailable`; a template or local build yields `ReaderReady` at most. `WriterReady` and `Integrated` require an actual owner-supplied receipt and same-attempt consumer acceptance.

## 6. Refusal checklist

- subject digest absent, malformed, or unequal across BIR/HWIR/implementation/mapping;
- attempt, invocation, claim, policy or profile differs between documents;
- supplier, IP, EDA or observer identity is missing or not independent for its role;
- file length, SHA-256, signature, expiry, revocation or installed-byte identity is unknown;
- runtime lock, PDK, constraints, corner, units or report parser is missing or changed;
- report is detached from the exact implementation or substitutes a repeated attempt;
- observer receipt omits unavailable events, limits, raw outputs or required stages;
- evidence asks the reader to infer approval, provenance, equivalence, or a verdict.

### Per-PQ validation/refusal rules

| PQ | Validate | Refuse / status |
|---|---|---|
| PQ-13 | Canonical subject digest, source/BIR/HWIR/implementation/mapping pins, selected root, protocol, widths, reset, latency and signed IP scope all match one attempt | Refuse on any missing identity, cross-attempt pin, unsigned transfer, ambiguous mapping, expired rights or digest mismatch; `Blocked` when the required owner input is absent |
| PQ-14 | Signed release manifest covers every installed component; license, SBOM, inventory and collateral entries have exact bytes, lengths and SHA-256 | Refuse on an unlisted component, detached collateral, unverifiable signer, missing license/SBOM coverage or inferred provenance; `EvidenceUnavailable` when supplier package is not supplied |
| PQ-15 | Runtime lock resolves to installed tool/PDK/image bytes; constraints are complete, bounded, unit-tagged and tied to the same subject and supplier release | Refuse on update, revocation, expiry, changed flag/path, missing corner/constraint or tuple mismatch; `Blocked` until the release owner supplies the exact lock |
| PQ-16 | Independent receipt binds original attempt, policy, input/limit/output manifests, report pins, unavailable events, parser, units, corner and stage completeness | Refuse on provider-only observation, repeated-attempt substitution, missing raw report, omitted gap or unbound metric; `EvidenceUnavailable` without the independent receipt |

Validation is fail-closed: a reader may record a missing field and preserve the original bytes, but may not synthesize a value, downgrade a mismatch to a warning, or promote a scope from Standard/ExtendedLocal to Physical.

## 8. Separate acceptance checklists

These checklists are intake gates. An unchecked item is missing evidence, not an implicit pass.

### PQ-13 · subject and intent acceptance

- **Owner:** IP owner with Architecture reviewer.
- **Scope:** one named implementation and one `attempt_id`; Standard or ExtendedLocal only until PQ-17 review.
- **Exact byte/SHA inputs:** canonical subject manifest; source snapshot; BIR; HWIR; RTL/implementation; source-to-BIR-to-HWIR mapping; selected-root identity; sequential intent; detached signature and rights/expiry record. Every item requires byte length and SHA-256.
- **Accept when:** all six subject identities resolve to one `subject_digest`; selected root, ports, widths, clock/reset, latency/stall, state/memory and mapping are explicit; signed intent scope equals the subject and attempt.
- **Refuse when:** any byte/SHA is absent or unequal, mapping is ambiguous, signature is detached from the subject, rights are expired, or an item comes from another attempt.
- **Minimal external handoff:** IP owner supplies the signed intent bundle and canonical manifest; Architecture supplies the selected-root/mapping confirmation. No local build or replay substitutes for either handoff.

### PQ-14 · supplier package acceptance

- **Owner:** EDA supplier; Release owner is the receiving verifier.
- **Scope:** the exact supplier release used by the subject and attempt; no package-name-only acceptance.
- **Exact byte/SHA inputs:** signed release manifest; approval receipt; license manifest; SPDX/CycloneDX SBOM; component inventory; collateral manifest; installed-bytes manifest; tool/PDK binding. Each file and installed component requires byte length and SHA-256.
- **Accept when:** every installed component and collateral file is enumerated by the signed release, license/SBOM coverage is complete, signer validity is explicit, and the package-to-attempt `subject_digest` matches.
- **Refuse when:** any installed byte is unlisted, collateral is only a generated summary, signer/approval cannot be checked, license/SBOM coverage is incomplete, or provenance is inferred from local hashes.
- **Minimal external handoff:** supplier provides the signed release bundle and its manifest; Release owner provides the installed-bytes inventory and signer/validity check.

### PQ-15 · runtime lock and constraints acceptance

- **Owner:** Release owner; EDA owner confirms tool and PDK resolution.
- **Scope:** one immutable runtime tuple for the same subject, supplier release and attempt; Standard/ExtendedLocal scope remains separate.
- **Exact byte/SHA inputs:** canonical runtime lock; OpenROAD/Yosys versions; PDK identity; LEF/Liberty/SDC files per corner; container/host image digest; toolchain path manifest; environment/flags manifest; constraint manifest covering clocks, I/O delays, exceptions, corners and units; expiry/revocation state.
- **Accept when:** the lock resolves to the installed bytes, all constraints are present and bounded, units/corners are explicit, and supplier release, runtime lock and subject digests form one tuple.
- **Refuse when:** any tool/image/PDK/constraint changed, expired or was revoked; a path/flag is unpinned; a corner or unit is missing; or reports are imported from another tuple.
- **Minimal external handoff:** Release owner supplies the signed lock and installed tuple; EDA owner supplies resolved tool/PDK and constraint manifests.

### PQ-16 · independent reports and observer receipt acceptance

- **Owner:** independent observer; physical evaluator checks report completeness.
- **Scope:** the original attempt only, including its policy and declared profile; repeated attempts are separate records.
- **Exact byte/SHA inputs:** observer identity/independence statement; signed receipt; policy digest; input, limits and output manifest digests; report files for every required stage; parser version; implementation ID; input/output SHA; units; corner; constraints SHA; warning list; unavailable-event log; start/end timestamps.
- **Accept when:** the receipt binds the original attempt and all reports, raw bytes can be rechecked, required stages and gaps are enumerated, and metrics are tied to the exact implementation and constraints.
- **Refuse when:** observation is provider-only, a repeated run substitutes for the original, raw report bytes are absent, an unavailable event or required stage is omitted, or a metric is unbound or replaced with zero/estimate.
- **Minimal external handoff:** observer supplies the signed receipt and raw report manifest; evaluator supplies the independent completeness and pin recheck.

## 9. PQ-17/20 cross-scope handoff binding

PQ-13–16 physical evidence is eligible only as a G5 input to [PQ-17/20](06-verdict.md). Before a verifier opens any report, the evidence reference and its signed receipt must carry the complete verdict subject tuple:

```yaml
verdict_binding:
  evidence_kind: G5
  evidence_id: "<content-addressed id>"
  evidence_digest: "<sha256 of immutable evidence bytes>"
  receipt_id: "<signed receipt id>"
  receipt_digest: "<sha256>"
  attempt_id: "<same>"
  invocation_id: "<same>"
  claim_id: "<same>"
  challenge: "<same approved nonce/challenge>"
  subject_digest: "<same>"
  candidate_digest: "<exact candidate sha256>"
  manifest_digest: "<exact manifest sha256>"
  snapshot_digest: "<exact snapshot sha256>"
  input_digest: "<exact input sha256>"
  policy_digest: "<same applied policy sha256>"
  scope_digest: "<canonical scope sha256>"
  limits_digest: "<exact limits sha256>"
```

The reader refuses a PQ-13–16 package when any binding above is absent, differs from the PQ-17/20 subject, or points to a different profile/attempt. PQ-09's independent expected pins, observer identity, ordered trace and gap accounting must be represented by the PQ-16 receipt; a supplier or producer report alone is not a G5 evidence reference. Standard and ExtendedLocal use separate `scope_digest` values and cannot be joined into one verdict row.

## 10. Handoff readiness matrix (PQ-02 → PQ-09 → PQ-17/20)

| ID | PQ-02 pin handoff | PQ-09 capture linkage | Exact evidence handoff to PQ-17/20 | Ready gate / refusal |
|---|---|---|---|---|
| PQ-13 | Independent issuer provides `invocation`, `audience`, `expiry`, one-use `nonce/challenge`, `attempt_id` and `scope_digest`; each pin has canonical bytes, length and SHA-256 | Selected root and mapping must identify the same request/attempt; no observer claim substitutes for signed intent | Subject manifest, snapshot/BIR/HWIR/implementation/mapping and signed intent; `subject_digest`, candidate/manifest/snapshot/input digests and receipt tuple | `ReaderReady` only when all identity and intent pins match; refuse unknown audience, expired/duplicate nonce, absent signature or cross-attempt mapping |
| PQ-14 | Issuer pins release owner/audience and expiry/revocation state separately from supplier documents | Capture records package/image/tool reads and signed package loads; producer inventory alone is insufficient | Signed release manifest, approval receipt, license/SBOM, component and installed-bytes manifests, collateral receipts; all exact length/SHA | `ReaderReady` only when every installed byte is covered; refuse unlisted component, detached collateral, unverifiable signer or missing issuer pin |
| PQ-15 | Issuer pins runtime profile, audience, expiry/revocation, nonce and exact policy/scope digest | PQ-09 resolver/environment reads and update/remove activity must match runtime lock and flags | Runtime lock, tool/PDK/image and LEF/Liberty/SDC manifests, constraints, policy and limits digests | `ReaderReady` only when lock resolves to installed bytes and constraints; refuse changed/expired/revoked tuple, unknown flag/path or scope mismatch |
| PQ-16 | Independent expected pins arrive separately: invocation, audience, expiry, nonce/challenge, attempt and scope; observer identity/config is pinned | PQ-09 supplies pre-start coverage, process keys, ordered trace digest, closure and loss/gap accounting | Signed independent receipt plus raw report manifest; binds attempt/invocation/claim/challenge, policy, input/limits/output, required stages, unavailable events and report pins | `ReaderReady` only with complete same-attempt receipt; refuse late observer, missing expected pin, PID/process-key gap, unordered/truncated trace, replay or provider-only report |

The matrix is a handoff contract, not evidence. `Standard` and `ExtendedLocal` must use distinct `scope_digest` and independent rows in the verdict intake. A missing PQ-02 pin or PQ-09 capture item leaves the corresponding PQ ID `Blocked` or `EvidenceUnavailable`; it cannot be repaired by a local hash, build, replay or supplier assertion.

## 11. Issuer-backed handoff checklist

This checklist records what an issuer must hand over. Placeholder fields remain empty until the named issuer supplies signed bytes through the approved channel.

### Common issuer envelope

```yaml
issuer_handoff:
  issuer_id: "<approved issuer identity>"
  issuer_key_id: "<trusted key reference>"
  schema: "<version>"
  audience: "<exact consumer audience>"
  invocation_id: "<exact uuid>"
  attempt_id: "<exact uuid>"
  claim_id: "<exact uuid or null>"
  challenge_nonce: "<one-use value>"
  issued_at: "<RFC3339>"
  expires_at: "<RFC3339>"
  revocation_ref: "<record or null>"
  profile: "<Standard|ExtendedLocal|Physical>"
  scope_digest: "<canonical scope SHA-256>"
  policy_digest: "<applied policy SHA-256>"
  signed_bytes: "<file path, byte length, SHA-256>"
  signature_bytes: "<file path, byte length, SHA-256>"
```

The reader checks issuer trust, audience, freshness, one-use nonce, profile and signature over the exact canonical bytes. Unknown issuer, audience, nonce reuse, expired/revoked envelope, missing length/SHA or scope mismatch is an immediate refusal.

### Per-ID handoff fields

| ID | Issuer-backed handoff must include | PQ-09 linkage | PQ-17/20 transfer gate |
|---|---|---|---|
| PQ-13 | Signed intent bundle; subject manifest; source snapshot/BIR/HWIR/implementation/mapping file tuples; selected root; rights/expiry; `subject_digest` | Request/attempt identity and selected root must match the capture request; no observer-generated substitute | Transfer only if subject, candidate, manifest, snapshot and input digests plus `scope_digest` match the signed receipt |
| PQ-14 | Signed release manifest; approval receipt; license; SBOM; component/collateral and installed-bytes manifests; supplier release digest | Package/image/tool reads and signed loads in capture must match the installed manifest | Transfer only if every installed component is covered and supplier release digest equals the PQ-15 tuple |
| PQ-15 | Runtime lock; tool/PDK/image and LEF/Liberty/SDC tuples; constraints; flags/environment; expiry/revocation; lock digest | Resolver/environment/update-remove reads must match lock, flags and constraints | Transfer only if runtime lock, policy, limits and subject digests match the evidence receipt |
| PQ-16 | Independent observer identity/config; expected-pin receipt; ordered trace digest; raw report manifest; loss/gap log; stage completeness; receipt/signature tuples | Must cover the full PQ-09 interval from pre-start through closure, including unavailable events | Transfer only if receipt binds attempt/invocation/claim/challenge, all subject digests, policy/scope/limits and G5 evidence digest |

### Transfer decision

```yaml
transfer_gate:
  source_scope_digest: "<must equal issuer_handoff.scope_digest>"
  destination_scope_digest: "<must equal source; never inferred>"
  evidence_id: "<content-addressed immutable id>"
  evidence_digest: "<exact SHA-256>"
  receipt_id: "<signed receipt id>"
  receipt_digest: "<exact SHA-256>"
  pq09_trace_digest: "<exact SHA-256 or unavailable>"
  required_pins_present: false
  same_attempt: false
  transfer_status: "Blocked"
  refusal_reasons: []
```

The transfer gate is `ReaderReady` only when every required pin and exact byte/SHA tuple is present and equal. It remains `Blocked` or `EvidenceUnavailable` for any missing issuer field, PQ-09 gap, detached report, scope mismatch or absent signed receipt. It never creates an issuer, supplier, observer or verdict record.

## 12. Issuer envelope correction appendix

The following ownership and naming rules reconcile this envelope with PQ-02, PQ-09 and PQ-17/20:

| Field | Issuing/owning party | Reader correction |
|---|---|---|
| `issuer_id`, `issuer_key_id`, signature | Approved pin issuer / authority | Producer, supplier or observer may not self-issue expected pins. Unknown key or untrusted role is refusal. |
| `audience` | Pin issuer; consumer identity is fixed before issuance | Must equal the receiving consumer exactly; a producer audience or wildcard is refused. |
| `invocation_id`, `attempt_id`, `claim_id` | Issuer/Host authority; observer copies, never invents | PQ-17/20 transfer requires equality across subject, receipt and evidence. A missing `claim_id` is allowed only before transfer and forces `Blocked` at transfer. |
| `challenge_nonce` / `challenge` | Issuer creates one-use nonce; PQ-09 observer records it | Use the same canonical field value and bytes. Reuse, substitution or post-hoc generation is refusal. |
| `issued_at`, `expires_at`, `revocation_ref` | Issuer and revocation authority | Reader checks validity at capture start, throughout the interval and at transfer. Unknown revocation state is not success. |
| `scope_digest` | Issuer over canonical profile/target/operation scope | Never derive it from a report or filename. Standard, ExtendedLocal and Physical require distinct values. |
| `policy_digest`, `limits_digest` | Policy owner / approved capture configuration | PQ-09 records the applied values; PQ-17/20 requires exact equality before opening reports. |
| observer receipt and trace digest | Independent observer | Observer signs observations and gaps, not issuer authority. Provider-only receipts cannot satisfy PQ-16. |

Correction rules: `challenge_nonce` is the canonical envelope field and maps to the PQ-09/PQ-17 `challenge`; `claim_id` may be nullable in a pre-admission draft only, never in a PQ-17/20 evidence reference; expiry/revocation is checked at start, end and transfer; and `scope_digest` is an issuer-pinned canonical digest, not a local recomputation from partial fields. Any disagreement leaves the ID `Blocked` or `EvidenceUnavailable` and prevents transfer.

### Transfer-time fail-closed audit

Immediately before PQ-17/20 admission, the reader rechecks the immutable signed envelope and receipt against current authority state. The checks are ordered and all must pass:

1. verify canonical bytes, signature, trusted issuer key and audience;
2. verify `issued_at <= transfer_time < expires_at` and query revocation; unknown or unavailable revocation is refusal;
3. verify the one-use `challenge_nonce` has not been consumed by another attempt and equals the PQ-09/PQ-17 `challenge` bytes;
4. require non-null `claim_id` and exact equality of invocation, attempt, claim, subject, policy, limits and `scope_digest` across envelope, evidence and receipt;
5. verify source and destination scope are byte-identical and belong to the same declared profile; Standard, ExtendedLocal and Physical cannot be joined;
6. verify evidence and receipt SHA-256/length against immutable stored bytes, then verify the PQ-09 trace and report completeness.

The reader must not cache a prior `Passed` result across expiry, revocation, scope change or claim consumption. A transfer-time failure preserves the original bytes and returns a refusal code; it does not downgrade to CandidateOnly.

### Refusal codes

| Code | Trigger | Result |
|---|---|---|
| `IssuerUnknown` | issuer/key/role is absent or untrusted | `Blocked` |
| `AudienceMismatch` | audience differs from the receiving consumer | `Blocked` |
| `NonceReplay` | challenge nonce already consumed or differs from capture/verdict | `Blocked` |
| `EnvelopeExpired` | transfer occurs at/after expiry | `Blocked` |
| `EnvelopeRevoked` | issuer, envelope or credential is revoked | `Blocked` |
| `ClaimRequired` | nullable pre-admission claim reaches PQ-17/20 transfer | `Blocked` |
| `ScopeDigestMismatch` | source/destination or evidence scope differs | `Blocked` |
| `AttemptBindingMismatch` | invocation/attempt/claim/subject/policy/limits differ | `Blocked` |
| `ReceiptBytesMismatch` | receipt/evidence length or SHA differs from stored bytes | `EvidenceUnavailable` |
| `CaptureGap` | PQ-09 missing, unordered, truncated or unavailable required event | `EvidenceUnavailable` |

These codes are diagnostics only; they do not create an approval, supplier provenance or qualification verdict.

## 13. Final transfer readiness summary

| ID | Issuer envelope ready | Scope digest | PQ-09 linkage | Signed receipt | PQ-17/20 admission | Current status |
|---|---|---|---|---|---|---|
| PQ-13 | Required issuer identity/key, audience, invocation/attempt, one-use challenge, expiry/revocation and signed intent bytes | Must be issuer-pinned and equal across subject, evidence and receipt; separate per profile | Request/attempt and selected-root identity must match capture; observer cannot replace intent | Required for intent/subject bundle with exact length/SHA | Admit only when subject/candidate/manifest/snapshot/input tuple and `scope_digest` match | `Blocked` |
| PQ-14 | Required issuer-backed release owner, audience, validity and signed release manifest | Must bind supplier release to the same subject and runtime profile | Package/image/tool reads and signed loads must match installed inventory | Required for release, license/SBOM, collateral and installed-bytes manifests | Admit only when every installed component is covered and receipt digest matches | `EvidenceUnavailable` |
| PQ-15 | Required issuer-backed runtime profile, policy, nonce, expiry/revocation and lock bytes | Must bind exact runtime/constraints tuple to subject and supplier release | Resolver, environment and update/remove reads must match lock and flags | Required for runtime lock, constraints and limits manifest | Admit only when lock resolves to installed bytes and all pins equal | `Blocked` |
| PQ-16 | Required independent observer identity/config, expected pins, audience, challenge, expiry/revocation | Must bind observer receipt to the declared profile and original attempt | Full PQ-09 interval, ordered trace, process keys, closure and gap accounting | Required signed observer receipt plus raw report manifest | Admit only when receipt, evidence digest and G5 tuple match; unavailable events remain explicit | `EvidenceUnavailable` |

No row is transfer-ready in the current workspace. The summary is a readiness projection only: it does not assert issuer issuance, supplier provenance, physical reports, observer coverage or PQ-17/20 qualification. A missing envelope, digest, PQ-09 linkage or signed receipt keeps the row fail-closed.

## 14. External evidence input register

This register is an empty intake list for external owners. `received` remains `false` until the owner supplies immutable bytes through the approved channel; no path, filename or local hash is evidence by itself.

| ID | External owner | Required artifact set | Exact byte/SHA and scope fields | PQ-09 linkage | PQ-17/20 gate | received |
|---|---|---|---|---|---|---|
| PQ-13 | IP owner + Architecture | Issuer envelope; signed sequential intent; subject manifest; source snapshot, BIR, HWIR, implementation and mapping; selected-root and rights records | Each file: byte length + SHA-256; `subject_digest`, `candidate_digest`, `manifest_digest`, `snapshot_digest`, `input_digest`, `scope_digest`, attempt/invocation/challenge | Request, attempt and selected root must match the capture request | Signed receipt binds the complete subject tuple and scope before G5 intake | `false` |
| PQ-14 | EDA supplier + Release owner | Signed release manifest; approval receipt; license; SBOM; component/collateral inventory; installed-bytes manifest | Each component/file: byte length + SHA-256; release digest, supplier identity, audience, expiry/revocation and profile scope | Package/image/tool reads and signed loads must match installed inventory | Receipt binds release digest to subject, runtime profile and evidence digest | `false` |
| PQ-15 | Release owner + EDA owner | Runtime lock; OpenROAD/Yosys/PDK/image manifests; LEF/Liberty/SDC per corner; flags/environment; constraints and limits | Each lock/input: byte length + SHA-256; runtime lock, supplier release, policy, limits, subject and `scope_digest` | Resolver/environment/update-remove reads must match lock and flags | Receipt proves exact installed tuple and complete bounded constraints | `false` |
| PQ-16 | Independent observer + physical evaluator | Observer identity/config; independent expected-pin receipt; ordered trace; raw report manifest; loss/gap log; stage completeness; signed receipt | Each trace/report/receipt: byte length + SHA-256; attempt/invocation/claim/challenge, policy, input/limits/output, subject and `scope_digest` | Full PQ-09 interval, process keys, closure, unavailable events and ordered trace digest | G5 transfer only after same-attempt receipt and report completeness checks | `false` |

Register refusal: reject an entry with missing owner, absent immutable bytes, unknown length/SHA, missing scope digest, absent PQ-09 linkage, unsigned receipt, expired/revoked envelope, or cross-attempt identity. `received=false` is not a pass and cannot be changed by a local build, replay or producer assertion.

### Register completeness audit

Each row must be rejected unless all six handoff classes are explicitly present:

| ID | Issuer envelope | Exact bytes/SHA | Scope digest | PQ-09 linkage | Signed receipt | PQ-17/20 gate |
|---|---|---|---|---|---|---|
| PQ-13 | issuer/key, audience, invocation/attempt, nonce, expiry/revocation | subject and intent files with length/SHA | subject profile and target `scope_digest` | request/attempt/root identity | signed subject/intent receipt with receipt length/SHA | complete subject tuple equality before G5 |
| PQ-14 | release issuer, audience, validity/revocation | release, license, SBOM, inventory and collateral file tuples | supplier release/profile `scope_digest` | package/image/tool read linkage | signed release/package receipt with length/SHA | installed-byte coverage and digest equality |
| PQ-15 | runtime issuer, policy, nonce, expiry/revocation | lock, tools, PDK, image, constraints and limits tuples | runtime/profile `scope_digest` | resolver/environment/update-remove linkage | signed runtime-lock receipt with length/SHA | installed tuple and policy/limits equality |
| PQ-16 | observer identity/config, expected pins, audience, challenge, expiry | trace, reports, gaps and output manifests with length/SHA | observer/profile `scope_digest` | full pre-start-to-closure trace linkage | signed observer receipt and raw-report receipt tuples | same-attempt G5 binding and completeness |

The audit is complete only when every cell is backed by an immutable external input. A blank, `unavailable`, or locally recomputed cell yields the row's existing `Blocked` or `EvidenceUnavailable` status; no partial row may be marked `ReaderReady`.

## 15. Closure summary

| ID | Reader-checkable envelope fields | Reader-checkable scope/digest fields | Required external artifacts still missing | Closure status |
|---|---|---|---|---|
| PQ-13 | issuer/key, audience, invocation, attempt, challenge nonce, expiry/revocation, signature bytes | subject/candidate/manifest/snapshot/input SHA-256 and issuer-pinned `scope_digest` | signed sequential intent, subject manifest, BIR/HWIR/implementation/mapping and IP rights receipt | `Blocked` |
| PQ-14 | release issuer, audience, validity/revocation and signed release bytes | release, component and installed-bytes SHA-256 plus supplier/profile `scope_digest` | supplier release manifest, approval receipt, license, SBOM, inventory and collateral | `EvidenceUnavailable` |
| PQ-15 | runtime issuer, policy, nonce, expiry/revocation and lock signature | runtime lock, policy, limits, supplier release and subject SHA-256 plus runtime `scope_digest` | exact runtime lock, tool/PDK/image manifests, LEF/Liberty/SDC, constraints and limits receipt | `Blocked` |
| PQ-16 | observer identity/config, expected pins, audience, challenge, expiry/revocation and receipt signature | attempt/invocation/claim, policy, input/limits/output, trace and report SHA-256 plus observer `scope_digest` | independent observer receipt, PQ-09 ordered trace, loss/gap log and complete raw report manifest | `EvidenceUnavailable` |

Closure rule: an ID closes only after its envelope signature, all listed byte lengths/SHA-256, scope digest, PQ-09 linkage and signed receipt pass reader checks and the PQ-17/20 transfer gate. Current rows remain fail-closed because the external artifacts listed above are absent; no local build, replay or producer assertion can close them.

## 16. Current intake record

```yaml
current_record:
  status: EvidenceUnavailable
  reason: "No approved supplier collateral, independent observer receipt, or complete same-attempt physical report set is present in this workspace."
  tests: NotRun
  restore: NotRun
  runtime: NotRun
  next_owner: "Architecture/IP/EDA/Release/independent observer"
```
