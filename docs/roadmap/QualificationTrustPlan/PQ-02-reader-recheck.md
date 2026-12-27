# PQ-02 · policy/authority reader recheck

- **ID / editor / owner:** `PQ-02-reader-recheck-20261227-01` / Root / Deployment + Core.
- **Revisions:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` (revision only; no Studio production files inspected). Core had local TEST_TODO, both handoffs and two Verification production files modified; HB status was clean. Other owners' work was preserved.
- **Exact inputs:** [qualification index](README.md), [authority phase](02-authority.md), [role/pin schema](PQ-02-role-pin-schema.md), current Core/HB and Studio handoff tails, `src/CircuitWeave.Cli/CSharpHlsRunPolicyReaderV1.cs`, `src/CircuitWeave.Cli/CSharpHlsCompileService.Policy.cs`, and HB `Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/RemoteWorkspaceAuthority.cs`. No external package, pins, credentials or runtime evidence was supplied.
- **Limits:** scoped static source review; not a whole-program reachability proof or independent custody assessment. Policy JSON parser: 64 KiB, depth 8, 128 rows, 256-character strings. HB authority HTTP timeout 8 seconds, response buffer 4096 bytes; its deployment path accepts primary and optional next server certificate digest. These are existing component bounds, not PQ-02 envelope limits.

## Source mapping

1. `PreflightRunPolicyV2` in Core policy caller returns `AppliedRunAuthorityUnavailable` after its request checks. The older session preflight reads bounded session bytes, compares a supplied session pin when present, matches request/snapshot/producer/profile, constructs local evidence and invokes `Evaluate`. In the v3 branch the session pin is mandatory; the supplied evidence does not establish independent qualification.
2. `CSharpHlsRunPolicyReaderV1.Evaluate` requires `independent-qualification` in Qualification, adds absent mandatory checks as `NotRun` and requires all mandatory checks `Passed`. `TryResolveBound` binds a policy pair to request, snapshot, producer and semantic profile; its own comment says binding diagnostics cannot establish execution or authorize publication. These are local policy semantics, not an implementation of PQ-02 issuer/verifier or pin custody.
3. HB `RemoteWorkspaceAuthority.FromDeployment` validates externally supplied server leaf digest and optional distinct next digest; TLS callback requires normal TLS policy success plus leaf hash equality. `Exchange` creates a random challenge and verifies the returned request equals it. This is a separate protected-secret authority exchange, not the PQ-02 grant, G3 mTLS or evidence that the deployment pin was independently approved.

## Confirmed documentation mismatch

The role/pin schema formerly said the verifier source cannot be the same **exact byte stream** that the producer submitted. That wording conflated custody with byte identity: independently obtained expected evidence can legitimately contain the same bytes as the producer's candidate; verifying equality is the purpose of an expected digest. PQ-07/08 compares an independently supplied DER pin to the peer certificate, and PQ-18 requires an independently approved pin-delivery channel. The schema paragraph now explicitly requires independent issuance, provenance and delivery, while permitting equal subject bytes. A same-byte match alone does not establish independent custody. This is a draft documentation clarification, not an approved policy, wire change or authority grant; existing fail-closed refusal and missing-input status remain.

**Correction pass:** editor Root; owner Deployment/Core; Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` (revision only). Exact inputs: qualification index, authority phase, PQ-02 schema and this recheck, PQ-07/08 reader contract, PQ-18 runbook and fresh Core/HB and Studio handoff tails. Scope: wording and this record only; no code or reader behavior changed. External approval and live ExpectedContext remain absent. Status `Proposed` / `Blocked`; independent evidence `EvidenceUnavailable`; build, tests, restore and runtime qualification `NotRun`.

## Outcome and handoff

Static review found the documentation mismatch above; no confirmed local production defect was established in the inspected paths. It does not show that a production reader consumes `cw.qualification.role-pin/v1`, checks its full signed field set, or validates independent expected-pin custody. `ReaderReady` is **not** claimed. Status `Proposed` / `Blocked`; external custody evidence `EvidenceUnavailable`.

Blocker owner Deployment / authority / Host + Studio: approve the corrected custody wording and versioned schema, identify issuer/verifier/pin issuer and independent pin-source channel, supply approved deployment tuple and live same-attempt `ExpectedContext`, expected raw pin references, credential/revocation references and signed receipts. Reader integration and refusal mapping must be reviewed before writer activation.

**Commands/outcome:** read-only `git rev-parse`, scoped `git status`, `Get-Content` and `rg`; no build, test, restore, smoke or runtime qualification was executed (`NotRun`). WinUI and its transitive graph were not inspected. Evidence is the source paths and planning documents linked above, not a runtime or qualification verdict.

## Cross-document custody/subject-bytes audit · PQ-02

**ID / editor / owner:** `PQ-02-subject-bytes-audit-20261227-01` / Root / Deployment + Core. **Revisions:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio `76ffca4459ac417b072cc06288601538a0dad062` (HEAD only). Core carried local schema, PQ-07/08, handoff, TEST_TODO and Verification edits and untracked parallel review documents; HB status was clean. Other edits were preserved; parallel ownership inferred from handoffs and status, not from an exhaustive chat inventory.

**Inputs and limits:** current QualificationTrustPlan README, `02-authority.md`, fresh Core/HB and Studio handoff tails, and current `QualificationTrustPlan/PQ-02*.md` and `PQ-18*.md` documents. Scoped document review only; no source, graph, runtime or external custody verification in this pass.

**Confirmed remaining conflicts — none found in this scope.** The corrected [schema](PQ-02-role-pin-schema.md) says “subject bytes могут совпадать” while requiring separately sourced expected pins. The former prohibition appears in this recheck only as explicitly historical text, not an active requirement.

The following potentially relevant statements concern the source of a pin or custody proof, not a requirement for subject bytes to differ:

| Location | Exact excerpt | Interpretation |
|---|---|---|
| [PQ-02 freeze checklist, line 26](PQ-02-schema-freeze-checklist.md#L26) | “producer output, local hash, CSR, current handshake and UI state cannot become custody proof” | Prohibits using those observations alone as custody proof; does not prohibit equal subject bytes. |
| [PQ-02 approval checklist, line 45](PQ-02-approval-package-checklist.md#L45) | “producer output, CSR, local hash and current handshake are rejected as custody proof” | Same custody boundary. |
| [PQ-02 cross-reference, line 28](PQ-02-pq07-pq18-reader-cross-reference.md#L28) | “A producer receipt, local hash, CSR, TLS handshake or UI projection is not an independent custody source.” | A source/provenance restriction, not a content-inequality rule. |
| [PQ-18 runbook, line 43](PQ-18-rotation-revocation-runbook.md#L43) | “A current handshake, local hash, CSR, producer claim, or build result cannot establish a trusted pin.” | Requires independently trusted expected pin; does not forbid comparing equal bytes. |

**Commands/outcome:** read-only `git rev-parse`, `git status`, `Get-Content`, `rg --files` and scoped `rg`; no build, tests, restore or qualification runtime (`NotRun`). Only this recheck was updated; shared trust contracts were not changed. **Status:** `Proposed` / `Blocked`; `ReaderReady` not claimed. **Blocker:** Deployment/authority and Host/Studio must approve the versioned custody contract and provide independently sourced expected-pin references, deployment tuple, live same-attempt `ExpectedContext`, credential/revocation references and signed receipts before reader-first integration.

## Git provenance reconciliation · PQ-02 custody correction

The current Git state was checked directly for these two files. `git status --short` reports `M docs/roadmap/QualificationTrustPlan/PQ-02-role-pin-schema.md` and `?? docs/roadmap/QualificationTrustPlan/PQ-02-reader-recheck.md`. The schema's working-tree diff contains the independent-source wording that permits equal subject bytes; `git show HEAD:docs/roadmap/QualificationTrustPlan/PQ-02-role-pin-schema.md` still contains the prior “Источник verifier не может быть тем же exact byte stream...” wording. Therefore the correction is present as a local schema modification and is not part of HEAD. The recheck is an untracked local file. This record does not infer why those Git states differ.

The document mapping is: current schema working tree = independent pin issuance/provenance/channel must be separate, subject bytes may match; schema at HEAD = ambiguous byte-stream inequality wording; recheck working tree = records the correction and its provenance/status. No commit, staging, restore or further schema mutation was performed in this reconciliation. `git diff --no-index --check` reported no whitespace issue in the untracked recheck. Status remains `Proposed` / `Blocked`; external approval and live inputs remain missing.

## Custody decision table · source mapping and verdict interface

| Claim / field | Reader-verifiable from supplied artifacts | Authority-owned evidence |
|---|---|---|
| Pin source independence | Check `sourceRole`, `independentSource`, evidence IDs, receipt signer role and correlation fields are present and consistent; compare the referenced expected digest with subject bytes, which may be identical to producer bytes. | Approve the pin issuer/verifier identities, custody channel, trust anchor and provenance of the expected digest. |
| Exact subject bytes | Check byte length and digest equality against the independently supplied expected reference; equality is allowed and is the verification result. | Supply and approve the expected reference independently of producer evidence. |
| Verdict binding | PQ-17/20 reader can require evidence/receipt `attemptId`, `invocationId`, `claimId`, subject/policy/scope digests, challenge, applied pins and signer reference to agree. | Trust verifier/signer identity, signing key, deployment tuple and issuance/revocation authority. |
| Policy preflight | Core policy reader checks required evidence rows and refuses missing/non-Passed qualification checks; it does not validate PQ-02 pin custody. | Provide approved policy, independent expected pins, live ExpectedContext and same-attempt receipts. |

**Source references:** `PQ-17-20-scoped-verdict-schema.md` lines 44–58 (`independentSource`), 89–100 (same-attempt evidence and signed receipt), 104–110 (refusal and missing external inputs); Core `CSharpHlsRunPolicyReaderV1.Evaluate` and `TryResolveBound`; `CSharpHlsCompileService.Policy.PreflightRunPolicyV2`; PQ-07/08 contract and PQ-18 runbook. This table records static contract mapping only. No `ReaderReady` claim is made; trust inputs remain `Blocked` / `EvidenceUnavailable`.

## Finite owner decisions · PQ-17/20 and PQ-07/08 custody

| Owner | Exact decision required | Refusal if absent or inconsistent |
|---|---|---|
| Deployment/controller | Name the approved source and custody channel for each expected pin; bind its reference to deployment revision, audience and policy. Permit equality between the expected subject digest and producer bytes when the independent source verifies it. | `PQ02_PIN_CUSTODY_UNAVAILABLE` or `PQ02_SCOPE_MISMATCH` |
| Pin issuer | Define who issues expected pin references, exact subject and length/digest fields, acquisition provenance, generation and correlation binding. | `PQ02_PIN_MISSING` / `PQ02_PIN_SOURCE_NOT_INDEPENDENT` |
| CA/endpoint owner | Approve client/server DER pin source, CA/chain references, revocation source and freshness/rotation rules. | `PQ02_PIN_CUSTODY_UNAVAILABLE` / `PQ02_REVOCATION_UNKNOWN` |
| Host/launcher | Define live `ExpectedContext` fields and bind deployment revision, challenge, invocation, attempt, audience, expiry and expected pins to the original attempt. | `PQ02_CONTEXT_OR_FRAME_INVALID` / `PQ02_CORRELATION_MISMATCH` |
| Independent verifier | Confirm `independentSource` identity/custody and validate signed receipt digest, same-attempt tuple, subject/policy/scope, applied pins and outcome. | `PQ02_EVIDENCE_INCOMPLETE` / `PQ02_PIN_MISMATCH` |
| Studio reader owner | Define one-consume handling for the PQ-07/08 frame, refusal propagation and ACK boundary; ACK confirms consume only. | `PQ02_ONE_CONSUME_VIOLATION` / `PQ02_ACK_SCOPE_ERROR` |
| Authority signer | Approve the versioned schema, trusted role/key references, validity and revocation policy, and refusal mapping. | `PQ02_SIGNATURE_INVALID` / `PQ02_SCHEMA_UNKNOWN` |

These decisions assign responsibilities only; none is supplied or approved by this review. Reader-side checks can compare references, bytes, digest, lengths and correlations after trusted inputs arrive. They cannot establish the authority of the source or signer by themselves. Status remains `Proposed` / `Blocked`; no live inputs or `ReaderReady` evidence is claimed.

## Ownership and dependency-order cross-check · PQ-02

Compared the finite owner decisions above with the current role/pin schema, approval checklist and PQ-17/20 verdict interface. No ownership conflict is confirmed: the schema assigns independent expected-pin custody to the named `pin-issuer` with verifier checking; PQ-17/20's `independentSource` is a reference in the evidence row, while trust in that source and signer remains authority-owned. PQ-07/08 assigns live context and one-consume handling to Host/Studio. These roles are compatible when the signer/controller approves the role mapping and the producer does not serve as its own independent pin source or verifier.

Required dependency order: (1) authority/deployment approves role separation, schema registry, deployment tuple, signer and pin-source trust; (2) pin issuer and CA/endpoint owner provide independently sourced expected and DER pin references with revocation policy; (3) Host/launcher binds the approved tuple and pins into live `ExpectedContext`, challenge, invocation, attempt and correlation; (4) Studio reader consumes one frame and validates its context; (5) independent verifier validates same-attempt evidence and `independentSource`, then decision publisher signs the separate verdict. Missing an earlier input blocks later reader acceptance; it cannot be supplied by a downstream receipt alone.

Inputs: PQ-02 role/pin schema, approval checklist, PQ-17/20 schema, PQ-07/08 contract, current QualificationTrustPlan README and fresh handoff tails. Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` (HEAD only). Limits: static document cross-check; no full schema implementation, external identity/custody or runtime review. Commands: `git rev-parse`, scoped `git status`, `rg`; build/tests/restore/runtime `NotRun`. Evidence links: [PQ-02 schema](PQ-02-role-pin-schema.md), [approval checklist](PQ-02-approval-package-checklist.md), [PQ-17/20](PQ-17-20-scoped-verdict-schema.md), [PQ-07/08](PQ-07-08-reader-contract.md). Status remains `Proposed` / `Blocked`; no external owner decision, live inputs or `ReaderReady` evidence is present.

## Owner-order / external-register consistency check

Compared the sequence above against the external-input register and approval checklist. No concrete ownership or dependency conflict was confirmed. The register's package, registry, deployment, signer and revocation rows supply prerequisites for authority approval; pin issuer/verifier and DER rows supply custody references; Host context follows those approved references; Studio consumes the context/frame; the verifier then checks `independentSource` and signed evidence. This matches the listed order. One boundary remains explicit: approval checklist prose groups a signed decision and live pin/revocation inputs under `ReaderReady`, while PQ-07/08 distinguishes static reader readiness from blocked live readiness. This recheck treats the ordered gate as live PQ-02 readiness and makes no `ReaderReady` claim for either scope.

Inputs: PQ-02 owner-order table in this file, [external-input register](PQ-02-external-input-register.md), [approval checklist](PQ-02-approval-package-checklist.md), PQ-02 schema and [PQ-17/20 interface](PQ-17-20-scoped-verdict-schema.md). Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` (HEAD only). Limits: static document cross-check only. Commands: `git rev-parse`, scoped `git status`, `rg`; build/tests/restore/runtime `NotRun`. Evidence: linked docs and this recheck. Status remains `Proposed` / `Blocked`; blocker remains the missing signed authority decision, approved registry/deployment tuple, independent pin custody and live revocation/context references.

## Focused sequencing/source cross-check · PQ-02 register and PQ-07/08

Static/live boundary is **confirmed, not contradictory**: PQ-07/08 labels its contract `ReaderReady (static) / Blocked (live)` and reports no live TLS or approved pin evidence; PQ-02 register `ReaderReady` requires every external row and live context/receipt. The owner order remains valid for the live PQ-02 gate. Static source verification can check a supplied context and one-consume frame, but does not establish approval or live custody.

No concrete owner-sequence contradiction was found. One precise scope note: the owner sequence's “Studio consumes one frame and validates its context” is a reader action after Host context and pin references exist; the register's combined `PQ02-IN-CONTEXT` row names Host/launcher + Studio because the context is handed to and checked by both. That shared row does not transfer context authorship to Studio or make Studio a pin authority.

**Record:** ID `PQ-02-focused-sequence-crosscheck-20261227-01`; owner Deployment/Core; Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` (HEAD only). Exact inputs: current queue, authority phase, Core/HB and Studio handoff tails, PQ-02 external-input register and PQ-07/08 contract. Limits: static source/document cross-check only; no external owner identity or live evidence verification. Commands: `git rev-parse`, scoped `git status`, `rg`; build/tests/restore/runtime `NotRun`. Evidence: [PQ-02 register](PQ-02-external-input-register.md), [PQ-07/08 reader contract](PQ-07-08-reader-contract.md), owner sequence above. Status `Proposed` / `Blocked`; no live inputs or `ReaderReady` claim. Blocker: approved deployment tuple, trusted pin custody/revocation inputs and live Host context with same-attempt receipt remain absent.

## Owner sequence versus register and freeze checklist · verified no conflict

Verified the owner order against concrete register rows and freeze ownership: authority/package and schema-registry inputs (`PQ02-IN-PACKAGE`, `PQ02-IN-REGISTRY`) precede deployment/controller and signer/revocation (`PQ02-IN-DEPLOYMENT`, `PQ02-IN-SIGNER`, `PQ02-IN-REVOCATION`); named `pin-issuer` plus verifier and CA/endpoint owner supply expected/DER custody (`PQ02-IN-PINS`, `PQ02-IN-DER`); Host/launcher authors and binds live context (`PQ02-IN-CONTEXT`); Studio performs one-consume; verifier checks signed receipt (`PQ02-IN-RECEIPT`). This matches freeze checklist ownership: deployment/controller tuple, issuer grant/nonce, pin-issuer custody, Host context, Studio reader and verifier evidence check. No owner-sequence conflict found.

Concrete evidence: [register rows](PQ-02-external-input-register.md#register), [freeze ownership and gate](PQ-02-schema-freeze-checklist.md#checklist), [current owner sequence](#finite-owner-decisions--pq-1720-and-pq-0708-custody). Limits: document consistency only; no external identities or evidence verified. Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` (HEAD only). Commands: `git rev-parse`, scoped `git status`, `rg`; build/tests/restore/runtime `NotRun`. Status remains `Proposed` / `Blocked`; blocker is still the absent signed authority/schema decision, approved deployment revision, trusted pin custody/revocation references and live same-attempt context/receipt.

## Custody evidence-ID links and reader refusals · PQ-02

The owner chain above now maps to the register's concrete evidence IDs as follows:

| Custody/link checked | Register evidence ID(s) | Reader refusal if missing/mismatched |
|---|---|---|
| Exact schema decision bytes, registry and signer reference supporting `independentSource` trust | `PQ02-EV-PACKAGE-BYTES`, `PQ02-EV-REGISTRY-REFS`, `PQ02-EV-SIGNER-REFERENCE` | `PQ02_SCHEMA_UNKNOWN` / `PQ02_SIGNATURE_INVALID` |
| Approved deployment revision and scope bound to expected pin set | `PQ02-EV-DEPLOYMENT-REVISION`, `PQ02-EV-INDEPENDENT-PINS` | `PQ02_SCOPE_MISMATCH` / `PQ02_PIN_MISSING` |
| Independent source/custody reference for each expected pin | `PQ02-EV-INDEPENDENT-PINS` | `PQ02_PIN_CUSTODY_UNAVAILABLE` / `PQ02_PIN_SOURCE_NOT_INDEPENDENT` / `PQ02_PIN_MISMATCH` |
| DER endpoint pin provenance and current revocation status | `PQ02-EV-DER-PINS`, `PQ02-EV-REVOCATION-FRESHNESS` | `PQ02_PIN_CUSTODY_UNAVAILABLE` / `PQ02_REVOCATION_UNKNOWN` |
| Host context, transport challenge and same-attempt identity | `PQ02-EV-LIVE-CONTEXT` | `PQ02_CONTEXT_OR_FRAME_INVALID` / `PQ02_CORRELATION_MISMATCH` |
| PQ-17 evidence row's `independentSource` resolves to the signed same-attempt receipt | `PQ02-EV-SAME-ATTEMPT-RECEIPT` plus the referenced `independentSource` evidence ID | `PQ02_EVIDENCE_INCOMPLETE` / `PQ02_CORRELATION_MISMATCH` |

These IDs are required references, not evidence that the inputs exist. A missing `independentSource` target, unresolved evidence ID, duplicate ID or receipt whose digest/scope differs refuses use under the listed code; no local digest or producer statement fills the link. This is a static mapping only: owner remains Deployment/Core, status `Proposed` / `Blocked`, external evidence `EvidenceUnavailable`; no signature, pin or live authority input was supplied.

## Evidence-reference audit · expected IDs versus supplied bytes

Audit result: the named links below match the IDs declared by the current PQ-02 external-input register and the fields named by the role-pin/PQ-17/20 schemas. They are **expected references only**: no corresponding external evidence bytes or signed receipts were supplied or inspected in this workspace.

| Expected register ID | Cross-checked schema field(s) | Reference validation | Current evidence state |
|---|---|---|---|
| `PQ02-EV-PACKAGE-BYTES` | exact canonical package bytes, package schema, digest reference | ID matches register; package bytes absent | `EvidenceUnavailable` |
| `PQ02-EV-REGISTRY-REFS` | frozen schema IDs/versions | ID matches register; registry records absent | `EvidenceUnavailable` |
| `PQ02-EV-SIGNER-REFERENCE` | signer role, key reference, algorithm/chain | ID matches register; no trusted signer material | `EvidenceUnavailable` |
| `PQ02-EV-DEPLOYMENT-REVISION` | `deploymentRevision`, scope, audience, manifest pin | ID matches register; approved tuple absent | `EvidenceUnavailable` |
| `PQ02-EV-INDEPENDENT-PINS` | `expectedPins` name/sourceRole/length/digest/correlation; PQ-17/20 `independentSource` reference | ID matches register; pin bytes/references absent | `EvidenceUnavailable` |
| `PQ02-EV-DER-PINS` | independent client/server DER pin references | ID matches register; DER bytes/references absent | `EvidenceUnavailable` |
| `PQ02-EV-REVOCATION-FRESHNESS` | revocation status/reference/checkedAt/generation | ID matches register; live source/result absent | `EvidenceUnavailable` |
| `PQ02-EV-LIVE-CONTEXT` | invocation/attempt/challenge/correlation and request pins | ID matches register; live context absent | `EvidenceUnavailable` |
| `PQ02-EV-SAME-ATTEMPT-RECEIPT` | PQ-17/20 `evidenceId`, `receiptId`, `receiptDigest`, `independentSource`, attempt/invocation/claim/subject/policy/scope bindings | ID matches register; signed receipt bytes absent | `EvidenceUnavailable` |

**Reader refusal mapping:** unknown/unresolved ID or schema reference → `PQ02_SCHEMA_UNKNOWN`; absent package/signature/signer → `PQ02_SIGNATURE_INVALID`; absent deployment binding → `PQ02_SCOPE_MISMATCH`; absent expected-pin source/bytes → `PQ02_PIN_MISSING` or `PQ02_PIN_CUSTODY_UNAVAILABLE`; unequal supplied bytes/digest → `PQ02_PIN_MISMATCH`; absent/stale revocation → `PQ02_REVOCATION_UNKNOWN`; absent/mismatched context or receipt binding → `PQ02_CORRELATION_MISMATCH` / `PQ02_EVIDENCE_INCOMPLETE`. These are planned mappings, not exercised outcomes.

**Record:** ID `PQ-02-evidence-reference-audit-20261227-01`; owner Deployment/Core; Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` (HEAD only). Exact inputs: current PQ-02 register, PQ-02 role-pin schema, PQ-17/20 verdict schema and current recheck. Limits: static ID/field cross-check; no external bytes, signature, pin, credential, trust anchor or live context verification. Commands: `git rev-parse`, scoped `git status`, `rg`; build/tests/restore/runtime `NotRun`. Evidence links: [register](PQ-02-external-input-register.md), [role-pin schema](PQ-02-role-pin-schema.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md). Status remains `Proposed` / `Blocked`; all expected evidence IDs listed above remain `EvidenceUnavailable` until their exact external bytes arrive.
