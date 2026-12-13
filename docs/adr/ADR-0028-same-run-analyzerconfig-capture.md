# ADR-0028 — Same-run Csc analyzerconfig byte capture for U2

**Status:** Proposed / Pending review by Core Project/Evidence, Core Contracts/Trust, Universal HardwareBridge Capture, and Windows Host owners. No owner approval is recorded. This draft authorizes no writer, host integration, request binding, or admission change. **Date:** 2026-12-13.

## Context

The latest exact GetValue r4 capture (`20261212T192618280Z-fc4bc077095a48f2818212634620153d`) records two `/analyzerconfig:` operands in the actual Csc command line: the same-run `GeneratedMSBuildEditorConfig.editorconfig` under isolated restore `obj`, and SDK `11.0.101` `analysislevel_11_default.globalconfig`. Their bytes, lengths, and hashes are absent from the retained run package and source snapshot. The exact r4 inputs cannot be reconstructed by copying a live SDK file, a current `obj` file, or a file from another run. Keep r4 immutable.

The existing project-capture `generatorInputs.analyzerConfigs` inventory describes the project-capture phase; it does not by itself prove which final `/analyzerconfig:` paths and bytes were supplied to the actual Csc invocation. The current HardwareBridge `CscLaunchProbe` captures argv/response and analyzer roots, but does not stage `/analyzerconfig:` operand bytes. Its final Analyzer crosswalk likewise does not cover analyzer-config operands.

Core and HardwareBridge already have the versioned `circuitweave.csharp-hls-node-build-evidence/v2` diagnostic schema/readers. V2 parses `/analyzerconfig:` paths from the pinned Csc response, matches `finalCompilerInputs.analyzerConfigs` paths, and verifies retained artifact size/SHA. It always reports `DiagnosticOnly/NotAdmitted`; it is not connected to an actual writer/host or admission path. Existing shared positive/refusal fixtures are synthetic, not 8080 evidence, and do not provide a complete analyzerconfig-specific mutation matrix.

ADR-0023 P-01 establishes a proposed versioned per-node evidence boundary and readers-first ordering. P-02 defines the policy meaning of absent Csc child-consumption observation (`cscProcessObservation=NotRun`); it does not specify complete same-invocation analyzerconfig byte staging. This proposal is a narrow supplement: it neither redefines P-02 nor claims that response paths or a prelaunch snapshot prove Csc consumed/read bytes.

## Decision proposed

Define an additive, versioned diagnostic same-invocation capture/sidecar for `/analyzerconfig:` inputs, joined to the existing Core `NodeBuildEvidenceV2` envelope. Keep the existing V2 schema and reader semantics unchanged. The sidecar or associated retained-artifact rows must identify every analyzer-config path parsed from the pinned Csc response and bind each exact raw byte array, byte length, SHA-256, canonical compiler path, staged relative path, `runId`, `nodeKey`, project/assets digests, Csc response/argv digests, and same-run target/crosswalk identities. The exact packaging choice and observation hook remain subject to owner review; this ADR does not prescribe or authorize a writer implementation.

The reader result remains `DiagnosticOnly/NotAdmitted` and reports Csc consumption as `NotEstablished` (or `NotRun` where no approved observer ran). A response operand plus a captured same-run byte copy establishes a pinned input package, not that the Csc child opened or consumed those bytes. A prelaunch `BeforeCoreCompile` snapshot must not be relabeled as consumption evidence. Project-evaluated analyzer-config inventory, final Csc `/analyzerconfig:` operands, generated-source bytes/zero-output evidence, and runtime dependency closure remain distinct facts and joins.

This diagnostic contract does not satisfy the existing strict generator gate. It does not create a signed V1 `RoslynGeneratorExecutionAttestationV1`, prove callbacks or accepted zero-output, establish complete analyzer/runtime or SDK closure, bind a typed request/companion, or prove an exact owned symbol. Strict `CWHLS1017` remains unchanged; `CandidateOnly`, `DiagnosticOnly`, `NotEstablished`, `NotRun`, and `EvidenceUnavailable` retain their current meanings.

## Ownership and review requested

These are role assignments for review, not named assignees or approvals:

- **Core Project/Evidence owner** reviews phase identity, project/assets/Csc/target/crosswalk joins, and the relationship between the sidecar and NodeBuildEvidenceV2.
- **Universal HardwareBridge Capture owner** reviews observation of the actual Csc invocation and same-invocation path/byte staging for every `/analyzerconfig:` operand.
- **Core Contracts/Trust owner** reviews versioning, refusal/status vocabulary, external pins, and the limit on consumption/zero-output claims.
- **Windows Host owner** reviews launch identity, process/observation ordering, path stability, isolation and any file-read collector requirements. A collector capability or trust claim must not be inferred from local tool presence.
- **Independent verifier** reviews byte-identical positive/refusal fixtures and the current Core/HardwareBridge reader pair before any writer/host integration.

Accountable individuals, collector privilege, and approvals remain `NotEstablished` until recorded by the relevant owners.

## Compatibility, ordering, and refusal behavior

Implement this only as an additive versioned diagnostic boundary. Preserve project-capture V1–V11 meanings, NodeBuildEvidenceV2 bytes/reader behavior, generated-output V1/V2 meanings, current strict legacy behavior, and `CWHLS1017`. Do not edit historical receipts or retrofit analyzerconfig bytes into r4. Unknown versions fail closed; no fallback to the project-capture inventory, live SDK/obj files, another run, or a less complete probe is permitted.

Before a future writer/host, the owners must review the sidecar schema and byte-identical Core/HardwareBridge fixtures. Required positive coverage joins at least one captured analyzerconfig row to its exact Csc response operand and retained bytes. Required refusal coverage includes missing/extra/duplicate config rows; missing or changed bytes; path, length, SHA, argv/response, run/node/project/assets/Csc/target/crosswalk mismatch; stale or cross-run config substitution; unsafe/traversing/reparse paths; unknown version/field; and failed Csc exit. Mutating a config byte, length, path, or SHA must be detected. The fixture/result must preserve `CscConsumptionNotEstablished` absent an approved process/file-read observer and must never promote empty generated output to accepted zero-output.

Rollback disables only the additive sidecar capability and any future call site. Preserve current V2 readers/fixtures, existing receipts, `CWHLS1017`, and all strict legacy behavior. No request, publication, admission, or status promotion may result from a sidecar refusal or missing artifact. If review rejects the proposal, keep the current reader-only diagnostic boundary and record fresh U2 analyzerconfig capture as `EvidenceUnavailable` until an approved mechanism exists.

## Retry conditions and current disposition

Resume implementation review only after the owner roles above review the versioned boundary and shared fixtures. Then run a **new isolated** U2 capture using the exact pinned source/project and SDK `11.0.101`; observe the actual Csc invocation and include all `/analyzerconfig:` bytes with exact size/SHA in that same run package. Recheck the NodeBuildEvidenceV2 response-path join and every retained byte, plus same-run project/assets/target/crosswalk identities. Keep process consumption `NotEstablished` unless a separately approved observer proves the agreed observation level. Generated-output signed V1 evidence, analyzer/runtime and full SDK closure, typed request/companion binding, exact symbol, canonical HWIR, RTL, publication, and Studio loader remain separate gates.

As of this proposal, r4 remains `CandidateOnly`: the two analyzerconfig byte inputs are unavailable in its package; full Csc input integrity and SDK closure are `NotEstablished`; strict typed request is `NotRun`; no retrospective r4 repair is allowed. Canonical HWIR, RTL, Core publication, and a Studio loader result for this exact r4 run remain `NotRun`. No owner decision is inferred.
