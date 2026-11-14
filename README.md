# CircuitWeave

**Architecture-first, fail-closed .NET 11 hardware composition and synthesis research scaffold.**

> Status: API/contract skeleton, **not a functional C#→RTL compiler**. No verified bindings, emitted RTL or synthesizable CPU is claimed.

## Three independent responsibilities

1. **Hardware Attributes** express *intent*; they do not prove synthesis legality.
2. **Hardware Bindings Manifest** connects exact Golden C# source identity to hardware contract, implementation and independent evidence. Unverified/blocked bindings cannot produce accepted RTL.
3. **HwComponent** is a Reactor-inspired **structural authoring** API. `Describe()` elaborates a static graph on the host; it is not a CPU tick nor runtime UI reconciliation.

Portable HWIR remains independent of CIRCT and Golden HybridCPU ISE. CIRCT is an adapter, not the public IR. Provider-supplied IP is checked for functional, temporal, structural, technology, licence and evidence compatibility. Verification is independent of both the importer and RTL generator.

## Tool integration added after v0.2

- **`CircuitWeave.ToolBridge`**: pinned-process invocation, SHA-256 executable identity, no shell, argv-safe, explicit environment, timeout/cancellation, bounded stdout/stderr capture. Integrates with existing `IExternalToolRunner`. Includes a bounded scheduler for CPU-bound Roslyn stages.
- **`CircuitWeave.Orchestration`**: stage coordinator for Bindings → Roslyn → HWIR validation → backend → independent verification/evidence gate. It refuses every unverified/blocked binding and does not infer proof from an exit code.
- See [ToolBridge and orchestration](docs/architecture/ToolBridge_And_Orchestration.md) and [ADR-0016](docs/adr/ADR-0016.md).

## Navigate

- [Architecture and dependencies](docs/architecture/README.md)
- [Whitebook v0.2 adaptation](docs/whitebook/README.md)
- [Roadmap P0–P10](docs/roadmap/README.md)
- [ADRs](docs/adr/README.md)
- [Golden ISE bindings (proposed/blocked)](samples/HybridCPU/bindings.v0.2.json)
- [Contracts / schema](schemas/bindings.v0.2.schema.json)
- [Toolchain and verification](docs/architecture/toolchain.md)

## Build (pinned .NET 11 RC2, see global.json)

```bash
dotnet restore CircuitWeave.slnx
dotnet build CircuitWeave.slnx --no-restore
dotnet run --project tests/CircuitWeave.Architecture.Smoke
dotnet run --project tests/CircuitWeave.ToolBridge.Smoke
dotnet run --project src/CircuitWeave.Cli -- --help
```

The SDK is pinned to `11.0.100-rc.2.26504.105`, corresponding to the reference Golden HybridCPU-v2 toolchain. Upgrades require a separately qualified compatibility change. C# 15 is for host tooling; the synthesizable C# subset remains independently restricted. Semantic services currently throw `NotImplementedException`.

## Golden model ownership

Upstream ISE: https://github.com/yuriyyak23/HybridCPU-v2 ; reference revision: `6946ccab9d888f7dae0a4d8e18480f436138acd9`. This repository does not vendor or modify Golden ISE.

## Implementation readiness audit

See [the v0.2 architecture audit](docs/architecture/AUDIT_2026-11-10.md), [LiveHD-informed module pass waves](docs/architecture/Pass_Planning_LiveHD.md), and the [Russian master implementation prompt](docs/prompts/IMPLEMENTATION_MASTER_PROMPT_RU.md). The pass planner is a deterministic **planning-only** utility, not a concurrent backend or a verification proof.

## CircuitWeave-Studio interchange (.NET 11, cross-platform)

Compiler-owned read-only integration: `CircuitWeave.Visualization` (versioned Studio-compatible JSON DTOs) and `CircuitWeave.Visualization.Export` (HWIR structural graph, DOT, partial source maps and project artifact exporter). **No dependency on WinUI 3/Reactor or Studio binaries.**

```bash
mkdir /tmp/cwstudio-preview
dotnet run --project src/CircuitWeave.Cli -- studio export-demo /tmp/cwstudio-preview
```

This command exports a **synthetic unverified fixture**, not a compiled HybridCPU CPU. `studio.project.json` can be read by [CircuitWeave-Studio](https://github.com/yuriyyak23/CircuitWeave-Studio); the default `hwir-preview.json` can be shown with its existing structural importer. The additional `graph.json` is a standalone `cwstudio.graph/v1` snapshot, not mislabelled as a DOT artifact. See [interchange contract](docs/architecture/Studio_Interchange.md). The source map is partial; RTL signal links and verification proof are not fabricated.

## Studio immutable publication (CW-STUDIO-06/08/09, incremental)

The additive `CircuitWeave.Visualization.Publishing` package writes already-produced compiler artifacts as **content-addressed, read-only candidate snapshots**. `snapshots/<digest>/` is immutable; the top-level `studio.project.json` is atomically replaced **last** and stays at a stable path for CircuitWeave-Studio's FileSystemWatcher. The output contains exact SHA-256, byte lengths, a candidate-only `studio-build-state.json`, optional SystemVerilog and simulation/retire traces, and no fabricated verification certificate.

```bash
mkdir -p /tmp/studio-workspace
dotnet run --project src/CircuitWeave.Cli -- studio publish-demo /tmp/studio-workspace
```

`publish-demo` still uses **synthetic HWIR**; it does not execute C#→HWIR→CIRCT or Golden HybridCPU, and never claims proof. A real `StudioCompilationPublicationService` has been connected to `IHardwareCompilationCoordinator`; it will publish a candidate only once that coordinator actually returns a validated HWIR design. See [Studio compiler TODO implementation matrix](docs/architecture/STUDIO_COMPILER_TODO_IMPLEMENTATION.md).
