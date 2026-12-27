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
    invocation_id: "<same invocation or unavailable>"
    claim_id: "<same claim or unavailable>"
  subject_digest: "<SHA-256 of canonical subject manifest>"
  supplied_files: [] # path, byte_length, sha256, media_type, owner, received_utc
  limits:
    max_document_bytes: "<declared limit>"
    max_report_bytes: "<declared limit>"
    max_manifest_entries: "<declared limit>"
  missing_inputs: []
  refusal_reasons: []
```

`subject_digest` is calculated from supplied canonical bytes only. A path, filename, local build result or producer assertion is not a substitute for a digest. Every file entry must carry exact byte length and SHA-256; unknown values remain unknown and force `Blocked` or `EvidenceUnavailable`.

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
    approval_receipt: "<signed receipt file and digest>"
    license_manifest: "<file, length, sha256>"
    sbom: "<SPDX/CycloneDX file, length, sha256>"
    component_inventory: [] # component, version, installed bytes, sha256, source
    collateral_manifest: [] # file, role, length, sha256, signature/issuer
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
    receipt_file: "<file, length, sha256>"
    signature: "<signature file, length, sha256>"
  attempt_observation:
    attempt_id: "<must equal record.correlation.attempt_id>"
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

## 7. Current intake record

```yaml
current_record:
  status: EvidenceUnavailable
  reason: "No approved supplier collateral, independent observer receipt, or complete same-attempt physical report set is present in this workspace."
  tests: NotRun
  restore: NotRun
  runtime: NotRun
  next_owner: "Architecture/IP/EDA/Release/independent observer"
```
