# CW-INT-05 — opt-in production Coordinator composition and owned sessions

**Status:** bounded implementation slice; **full CW-INT-05: Blocked** by independently qualified verifier/native backend and evidence prerequisites. CW-INT-02 (#2), CW-INT-04 (#7) and CW-INT-08 (#8) have merged, but merges alone are not execution evidence. No full CPU, native RTL, proof, FPGA/ASIC or signoff claim.

**Baseline inspected 2026-11-19:** CircuitWeave `master@555672232e46cb4e8b157e2d1b1db1e873c4194e` (plan PR #1 merged; previous baseline `58a7c44c3353a9c95108192224b5ea190f96464b`). CW-INT-04 introduced guarded multi-binding resolution; a qualified independent source verifier is not automatically installed by this merge. The P05 frontend requires `BackendId=circt` while the acceptance-facing P00 `CirctCliBackend` reports `circt-cli` and deliberately refuses `EmitAsync`. Do **not** change these pins to manufacture a success.

## Implementation ownership

- `ProductionCompilerComposition` is the **only** new production CLI composition root. It creates the **existing** `HardwareCompilationCoordinator` with real `HardwareBindingResolver`, `RoslynHardwareFrontend` (explicit, snapshotted original source and corelib bytes), `ScalarCombinationalHardwareIrValidator`, `CirctCliBackend`, `HardwareVerificationLadder`, `HardwareBindingEvidenceGate`, and `BoundedManagedWorkScheduler`. It injects **no fake verifier, oracle, backend, all-PASS ladder or evidence authority**. Existing P02/P06 services refuse if their independent authorities are absent. This root never makes a second executor or registry.
- `HardwareBuildSessionFactory` implements existing `IHardwareBuildSessionFactory`, creates a random, fresh leaf under an **existing caller-owned canonical** workspace parent, disallows symlinked ancestors, records sourceInputs/lock/target/toolchain pins in `cw.build-session/v1`, writes a create-new marker and rechecks it. `HardwareBuildSession.OwnedReceiptSha256` is an **optional additive property**; legacy P08 test/consumer sessions remain readable. Production CLI always uses a factory-owned session. `DeleteEmptyOwnedSession` only deletes marker-only workspaces and refuses arbitrary/artifact directories. The owned parent must not be writable by an untrusted adversary: filesystem entry replacement between checks is not an OS-level sandbox.
- `HardwareBuildReceiptCodec` uses `cw.build-stage-receipt/v1`: ordered seven-stage status/name/reason, immutable sourceInputs/lock/target/toolchain identity and SHA-256 of candidate payloads when present. Stage ordinals are **unchanged**. Content-addressed `stage-<sha256>.json` may be reused only on exact byte equality. `Blocked` remains `Blocked`, and `UnqualifiedCandidate` never upgrades to `AcceptedByCoordinator` by a cache hit. The receipt describes a returned backend payload, not proof that the underlying RTL was produced by a qualified tool or frozen on disk. No evidence cache, resume engine or automatic publication is installed.
- `Program.Main` adds opt-in `pipeline candidate|accepted`. It calls the same existing `IHardwareCompilationCoordinator.ResearchCandidateAsync` or `CompileAsync`; historical `candidate addword` / `studio publish-*` compatibility commands remain untouched. The host captures input bytes once and re-reads them after execution, refuses linked source/metadata ancestors, uses a bounded cancellation token, and never writes to Golden.
- An authoring JSON request uses the existing `HardwareCompilationRequest` serialization (PascalCase, strict unknown-property refusal). It **must omit Session** and leave `VerificationWorkspace` empty: the host will create and inject a new factory session. This is an untrusted request, not an independent verification envelope. The JSON must contain complete binding, source request, closure, target and backend options; sourceInputsDigest must match actual `PinnedGoldenRoslynInputs.ComputeInputsDigest`.

## CLI prerequisite and invocation

```powershell
dotnet --info
# .NET SDK 11 and pinned Roslyn required; default CLI is Core-only.
# BridgeHwir compatibility is separately opt-in via EnableBridgeHwirCompat.
dotnet run --project src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -- pipeline candidate --request C:\pinned\request.json --golden-source C:\golden-read-only\source.cs --corelib C:\runtime\System.Private.CoreLib.dll --sessions-root C:\cw-owned-sessions --timeout-seconds 120
dotnet run --project src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -- pipeline accepted --request C:\pinned\request.json --golden-source C:\golden-read-only\source.cs --corelib C:\runtime\System.Private.CoreLib.dll --sessions-root C:\cw-owned-sessions --timeout-seconds 120
```

The parent `--sessions-root` must already exist, be canonical, be non-symlink and be owned by the caller. It is **not** an output leaf to overwrite. The `--corelib` file must be the exact runtime core library image used by the selected .NET 11 process. An accepted request must provide one matching current v0.2 manifest/lock, complete source, target/toolchain pins and independently qualified evidence. A request may carry an unqualified manifest, but its contents do not grant privileges.

Return codes: **0** only if `UnqualifiedCandidate` or `AcceptedByCoordinator` (the latter is an observation of the coordinator, not independent proof by the CLI); **2** for blocked/invalid/missing prerequisites; **3** for cancellation/timeout. The CLI emits JSON with terminal state, stage explanations and SHA receipt; errors are sent to stderr and never represented as a pass.

## Tests and verification

```sh
dotnet run --project tests/CircuitWeave.CWINT05.Composition/CircuitWeave.CWINT05.Composition.csproj
dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj
dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj
dotnet run --project tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj
dotnet run --project tests/CircuitWeave.P02.BindingResolution/CircuitWeave.P02.BindingResolution.csproj
```

These tests are committed, but **NotRun in the authoring environment**: `dotnet --info` exited **127**, `bash: dotnet: command not found`; direct network Git clone also fails DNS resolution. Do not substitute fake PASS results for absent test logs or CLI outputs. The new smoke cases cover schema/enum ordering; source, lock, target, and toolchain mutations; path traversal and symlink refusal (conditional on OS permission); receipt hash and replay; pre-existing outputs; safe cleanup; fake Accepted refusal; real production root wiring, rejected unqualified requests, and cancellation. Native CIRCT, RTL simulator, verifier, oracle, tool pins and Golden source before/after **not executed**. No actual emitted .sv hash is asserted here.

## Dependency and trust gates

| Gate | Current status | Necessary external work |
|---|---|---|
| CW-INT-02 portable CLI/HardwareBridge dependency | **Merged** | Preserve the default Core-only CLI and explicit opt-in BridgeHwir compatibility |
| CW-INT-04 guarded multi-binding lock | **Merged; qualified source verifier Blocked** | Connect independent source/semantic ownership; no fake resolver |
| CW-INT-06 general frontend | **Blocked** | Replace exact AddWord-only subset in separately owned change |
| CW-INT-08 candidate workspace sealing | **Merged; production emission Blocked** | Qualify native isolation and pinned tool/RTL emission; currently `CirctCliBackend.EmitAsync` refuses |
| Independent verification + P02 evidence gate | **Blocked** | Real material/oracle/simulator/formal/equivalence/attestation and evidence verifier |
| CW-INT-09 immutable Studio publication | **NotRun** | Only stage receipt is created here; Studio remains read-only |
| Target observation, Physical signoff, complete Processor | **NotRun/Blocked** | CW-INT-10…16 and P16 closure; no implication from a stage hash |

Resume/invalidation policy v1: every invocation creates a **new** session; stage receipt idempotency is **only** exact byte equality within that session, not cached execution. A changed sourceInputs/lock/target/toolchain pin changes its session receipt and stage receipt hash. Reusing stage outputs across sessions or skipping independent checks is **not implemented** (blocked pending secure replay rules, S3/S9 closure). Versioning is additive; P08 stage index contract and v0.2 consumers remain intact.

## Cross-repo scope and migration

No change to `HybridCPU-v2`, `HybridCPU-Compilers`, HardwareBridge sidecar, Studio, authoritative verification ladder, native ToolBridge, or historical `CandidateCliWorkflow`. No paired HardwareBridge PR is needed for this bounded slice. Replace integrations that previously created ad hoc `HardwareBuildSession` with `HardwareBuildSessionFactory.Create(parent, ...)` and pass the owned leaf to the existing coordinator; validate the factory marker before and after every invocation. An unowned legacy session is **not proof of an owned production workspace**; do not silently treat it as one.

Related: [master plan PR #1](https://github.com/yuriyyak23/CircuitWeave/pull/1), [CW-INT packages](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md), [HardwareBridge plan PR #4](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/4), [P16 incomplete](P16_Processor_Traceability_20261114.md).
