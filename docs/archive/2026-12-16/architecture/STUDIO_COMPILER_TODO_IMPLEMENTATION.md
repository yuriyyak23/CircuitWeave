# CircuitWeave ↔ Studio compiler-side TODO: implementation and evidence matrix

**Date:** 2026-11-10 · **Source TODO:** [CircuitWeave-Studio feature-branch task list](https://github.com/yuriyyak23/CircuitWeave-Studio/blob/feat/pipeline-artifact-browser-winui-workbench/docs/roadmap/CIRCUITWEAVE_COMPILER_TODO.md)

This document is an implementation matrix, not a blanket claim that the ten compiler tasks are finished. The Studio architecture consumes immutable `cwstudio.project/v1` + `hwir/v0.1` read-only artifacts. The producer must not claim proof solely from hashes, generated syntax, Roslyn acceptance or a passing native process.

| ID | Status after this PR | Delivered / next gate |
|---|---|---|
| CW-STUDIO-01 C#→admitted HWIR | **Blocked upstream** | Exact Roslyn method identity and owned closure preflight already exist; `RoslynHardwareFrontend.Extract`, `HwComponent` elaboration and behavioral lowering are not implemented. G1/G2 separate PRs must precede a real Golden AddWord demonstration. |
| CW-STUDIO-02 canonical HWIR | **Blocked upstream** | G2a structural validator PR exists separately. `CanonicalHwirSerializer` is not yet implemented. Publisher requires a caller-provided 64-digit validated digest but labels it a **claim**, not proof. Snapshot hashes are reproducible; they do not canonically hash semantically admitted HWIR. |
| CW-STUDIO-03 CIRCT RTL generation | **Blocked upstream; transport implemented** | `CirctMlirLowerer` and `CirctCliBackend` still throw. Publisher now verifies backend-accepted RTL bytes and their SHA-256 and records them as candidate `systemVerilog` artifacts. No CIRCT invocation or successful SV generation is claimed. |
| CW-STUDIO-04 source↔HWIR↔RTL | **Partial contract only** | `StudioRtlMappingCandidateSet` contains exact node, instance path, RTL module/signal, optional bit slice, source/HWIR/RTL/target/toolchain SHA-256 and deterministic uniqueness checks. It is **not** a proven mapping and is not merged into Studio v1 source-map. Need CIRCT transformation-trace and backend naming map before real links. |
| CW-STUDIO-05 independent map evidence | **Fail closed** | `IStudioMappingAttestationVerifier` SPI exists; default `UnqualifiedStudioMappingVerifier` refuses attestation even with a caller-provided file path. Only an independent evidence verifier with pinned hashes/scopes may qualify it later. |
| CW-STUDIO-06 publish transaction | **Implemented for existing artifacts** | `StudioSnapshotPublisher`: content-addressed immutable snapshots, integrity recheck on reuse, staging directory, single-process lock, stable Studio manifest replaced **last** atomically, SHA256/size/IDs/path validation, rollback-on-error of uncommitted files. No historical snapshot overwrite. |
| CW-STUDIO-07 verification trace exports | **Partial transport** | `StudioTraceExportCodec` serializes sorted retire and cycle JSONL with an explicit Golden/RTL source tag and `candidateUnqualified`. VCD/FST can be included as named supplemental artifacts. A real Golden oracle, RTL simulator, independent trace comparison and signed evidence remain unimplemented. |
| CW-STUDIO-08 toolbridge build queue | **Partial state integration** | A real `StudioCompilationPublicationService` invokes `IHardwareCompilationCoordinator` and publishes only if `ValidatedDesign` was returned. `StudioBuildState` records actual compilation stage statuses, target, toolchain/source/lock identity without calling external tools. Live IPC/queued progress is future work. |
| CW-STUDIO-09 schema parity | **Offline pinned Studio v1 schema parity; private consumer test opt-in** | Smoke checks exact Studio v1 JSON enum strings, SHA/size, default hwir artifact, VCD/RTL/retire kind and manifest path. Linux CI runs producer snapshot + Python filesystem verification. CI always validates the produced project/graph against copied Studio v1 schemas pinned to commit `7a762fbc18eb04c212925d98a7f7bf17a7280873`. Private Studio code cannot be fetched by CircuitWeave's default GitHub Actions token: the actual `StudioWorkspaceLoader` test is **opt-in**, requiring `CW_STUDIO_INTEROP_ENABLED=true` and secret `CW_STUDIO_READ_TOKEN` with least-privilege Studio read access. A skipped test is NOT a passing consumer-integration check. |
| CW-STUDIO-10 real HybridCPU | **Blocked upstream** | The CLI publisher demo uses `StudioDemoDesign` ONLY. Golden `ScalarAluOps.AddWord` exact semantic translation, word sign extension, 4-way SMT and 8-lane CPU migration remain future work. |

## Contract ownership

- Studio v1: `cwstudio.project/v1`, `cwstudio.graph/v1`, `cwstudio.sourcemap/v1`, `hwir/v0.1`. Do not invent a `graphSnapshot` artifact kind; `graph.json` stays standalone.
- Compiler-side additions: `cwstudio.build-state/v1`, `cwstudio.rtl-mapping-candidate/v1`, `cwstudio.retire-trace/v1`, `cwstudio.cycle-trace/v1` are additive **candidate/diagnostic contracts**, not accepted equivalence evidence.
- Future Studio UI can display `studio-build-state.json` from a snapshot; current Studio v1 loader uses the stable root manifest, hwir, optional SV/VCD and partial v1 source map. A detached v2 source map must not be silently treated as v1.

## Correct publication order

1. Orchestration attempts Bindings lock → exact method → Roslyn admission → HWIR validation → optional backend → independent verification → evidence gate.
2. `HardwareCompilationResult.ValidatedDesign` is populated **only after** successful HWIR validation and is retained even if later stages fail. Early refusal yields null and no Studio manifest.
3. Publisher creates the structural graph/HWIR/source-map bundle from the existing validated HWIR; checks backend RTL file SHA and optional named supplemental artifact integrity. RTL remains a *candidate*, even if backend emits successfully.
4. Publisher writes all immutable payloads to a private staging folder, renames it to `snapshots/<content digest>`, checks any pre-existing snapshot for byte-exact agreement, then atomically replaces the root `studio.project.json`. Existing snapshot folders are never overwritten.
5. Studio FileSystemWatcher sees only the completed root manifest and reloads all artifact hashes before displaying them.

The `hybridcpu-power-control-csr` candidate additionally publishes the exact
`power-control-csr.hwir.json` run bytes as the `power-control-run-hwir`
`CandidateRunProvenance` supplement. Its receipt's `hwirArtifactSha256` must
match those published bytes. This run artifact is deliberately distinct from
the publisher's default `hwir` preview; neither identity promotes the project
beyond `StructuralOnly` or `Formal NotRun`.

## Security / limitations

- Trusted local workspace only: output root and snapshot directory must not be reparse points; supplemental names must be single-segment and bounded. This **does not** sandbox arbitrary filesystem ancestors, ACL manipulation, symlink races or hostile simultaneous publishers on separate shares.
- Exclusive lock file protects cooperative single-writer publishing. A crashed process may leave a stale lock requiring explicit operator recovery; do not blindly delete it.
- No file from project manifest is ever executed; ToolBridge remains separately pinned, bounded and no-shell. The snapshot publisher never calls PowerShell, CIRCT, Graphviz, Yosys or arbitrary `Task.Run`.
- Source digest, bindings-lock digest and HwValidatedDesign digest are supplied by earlier compiler stages. The publisher checks SHA-256 *shape*, not their authority. No guarantee of Golden→RTL equivalence or clock/retire correctness.
- No unbounded memory or file-size guarantees beyond this publishing layer; snapshot budget is 96 MiB, max per file 32 MiB. Large CPU waveforms need streaming external references and explicit versioned schema.

## Next dedicated PRs

1. Merge/reconcile G1b Bindings lock and G2a HWIR preflight; implement strict canonical HWIR serializer without breaking `hwir/v0.1`.
2. Implement one genuine Roslyn AddWord lowering, explicit 32-bit wrap and 64-bit sign extension, independent Golden reference tests and strict supported-subset refusal.
3. Implement CIRCT `hw/comb/seq` lowering with pinned `circt-opt` and verified tool invocation; produce real `RtlSourceFile` from actual external tool output.
4. Add source-map v2 provenance from actual MLIR/CIRCT transformations and independent evidence authority; only then enable Studio's source↔RTL cross-highlighting and `VerifiedEvidence`.
5. Generate real source-owned HybridCPU retire/memory traces with 4 SMT contexts and typed lanes; do not conflate slot scheduler and RTL timing.

## Composed page-fault Studio receipt byte contract

The historical `pagefault-metadata-winner-studio-v18` publication remains
unchanged and its `candidateRtlSha256` is inconsistent with the published RTL
artifact because the verifier decoded/re-encoded line endings before publication.
Studio keeps that v18 association unbound. The HardwareBridge producer now emits
`circuitweave.processor-composed-pagefault-delivery-rtl-check/v2`: it stages and
tests the exact source RTL byte copy, records its SHA-256 plus `vectorsSha256`,
and the publisher refuses to publish if either receipt digest differs from the
copied artifact bytes. This is a byte-identity contract, not producer
authentication, simulation fidelity, formal equivalence or proof. No new v2
publication has been generated in this update because the verifier invokes
Icarus/vvp; the isolation and explicit execution gates still apply.
