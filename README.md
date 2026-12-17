# CircuitWeave

**C# hardware compilation, architecture synthesis and incremental design exploration on .NET 11.**

CircuitWeave is an architecture-first, fail-closed hardware compiler and structural composition research platform. It develops a path from admitted C# compiler inputs to executable behavioral semantics, physical architecture variants, portable HWIR and SystemVerilog candidates. Its companion [CircuitWeave Studio](https://github.com/yuriyyak23/CircuitWeave.Studio) provides the engineering workbench; [HardwareBridge](https://github.com/yuriyyak23/HybridCPU-Compilers/tree/master/Compilers/HybridCPU_Compiler/HardwareBridge) captures and retains compiler inputs for the applicable routes.

> **Development status — 2026-12-17.** Selected bounded Roslyn and C# HLS paths have concrete production implementations, including stateful RAM/FSM, resource sharing and retained architecture variants. This is not unrestricted C# synthesis, general pipeline synthesis or independently qualified RTL. Native production CIRCT `EmitAsync` refuses `HWC0709`; supported managed candidate paths have a separate scope. See [current status](docs/current/STATUS.md), [test backlog](docs/TEST_TODO.md) and the [producer contract](docs/csharp-hls-producer.md).

## Architecture 4.0

The [Architecture 4.0 strategy](docs/roadmap/unified-refactoring/STRATEGY_V4.md) targets one unchanged admitted C# program, one common executable Behavioral IR (BIR), multiple physical implementations and a persistent engineering workspace. Physical constraints should select an architecture without repeating semantic extraction when compiler inputs and semantic options are unchanged.

```mermaid
flowchart TD
    A["C# project / pinned compiler inputs"] --> B["Admission and Roslyn semantic analysis"]
    HB["HardwareBridge capture / provenance"] -.-> A
    B --> C["Behavioral IR: value, state, memory, control"]
    C --> D["Architecture selection and allocation"]
    D --> E["Scheduling / physical execution plan"]
    E --> F["HWIR materialization and validation"]
    F --> G["RTL backend"]
    G --> H["CompilationResult and candidate publication"]
    F -.->|Backend failure: retained HWIR| H
    W["Persistent compiler stage DAG"] -.-> C
    W -.-> D
    W -.-> E
    W -.-> F
    H --> S["Studio workspace / Design Catalog"]
    H --> V["Independent verification and target-specific evidence"]
```

This diagram describes the target ownership and data flow. Existing scalar/scheduled and bounded RAM/FSM paths share parts of this model, but are not yet one universal scheduling or materialization engine.

| Component | Responsibility |
|---|---|
| [Frontend.Roslyn](src/CircuitWeave.Frontend.Roslyn) | Admitted C# semantics, CFG/SSA, typed behavioral projection and bounded memory/state/control profiles. |
| [Frontend.Abstractions](src/CircuitWeave.Frontend.Abstractions) | Typed frontend and physical allocation contracts; separation of semantic inputs from implementation choices. |
| [Orchestration](src/CircuitWeave.Orchestration) | `HardwareCompiler`, variant synthesis, stage keys/checkpoints, candidate validation and typed compiler results. |
| [HWIR](src/CircuitWeave.HWIR) | Portable hardware representation and structural/semantic validation. |
| [Backend.Circt](src/CircuitWeave.Backend.Circt) | Backend adapter and supported emission paths; backend support is profile-specific. |
| [CLI](src/CircuitWeave.Cli) | Request admission, approved compiler invocation, stage/variant commands and publication. |
| HardwareBridge | Compiler-input closure and provenance; content-addressed capture and optional authoritative stage retention. |
| CircuitWeave Studio | Explicit build requests, validated publication admission, saved architecture variants and engineering views; not a second hardware compiler. |

## Implemented capabilities and their limits

| Area | Current implementation | Boundary / remaining work |
|---|---|---|
| Semantic Core | Typed value/state/memory/control BIR for bounded RAM/FSM; scalar and Memory Phi, ordered effects, reference execution, limited independent local receivers and instance updates. | General object formals, multi-field state, aliasing, interprocedural effects and wider C# admission remain open. |
| Architecture synthesis | Scalar fixed/temporal/FSM selection and bounded RAM dedicated, shared ADD/MUL, multi-cycle MUL and explicit channel-capacity variants. | Common physical model across profiles, general FU/memory-port scheduling, loop pipelining, overlapping transactions and hierarchy remain open. |
| Design exploration | `HardwareCompiler.CompileRamVariantsAsync`, bounded capacity search, retained RAM variant sets and structural Pareto comparison. | Structural counts and enabled-edge bounds are not mapped area, Fmax, throughput or power. Target-aware PPA exploration requires separate tool evidence. |
| Execution checks | Allocation/operand/consumer wiring checks, retained HWIR replay, phase reference model and bounded two-state `RamHwirTrace` with regression/mutation tests. | Not universal equivalence, four-state RTL simulation or independent hardware qualification. |
| Incremental compilation | Semantic/BIR, Architecture and HWIR checkpoints, scheduled stage retention, compatible BIR reuse and authoritative workspace discovery for supported RAM paths. | Full cross-profile dependency invalidation, lifecycle, efficient reuse and recovery acceptance remain open. |
| Results and interchange | Typed `CompilationResult`, candidate publication, retained partial HWIR/checkpoint references on supported backend failures and versioned Studio artifacts. | Consumer contract alignment, complete partial-artifact transport and end-to-end acceptance remain open. |

See the [Compiler Domain](docs/current/COMPILER_DOMAIN.md), [execution packages](docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md), [HLS semantic slices](docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md), [TODO](docs/TODO.md) and [test backlog](docs/TEST_TODO.md) for exact contracts and outstanding work.

### Evidence and current integration gates

Source implementation, a passing build, a passing test, an admitted publication and independent verification are different milestones. Candidate artifacts remain `CandidateOnly` unless the independent evidence required for the requested scope exists. Prototype, Engineering and Qualification modes do not implicitly promote or downgrade results.

At the reviewed [Core revision `90a59e5`](https://github.com/yuriyyak23/CircuitWeave/commit/90a59e5a13eafb4c30dd0d42da5369ec6fb0163e), several push workflows passed, but [net11-scaffold](https://github.com/yuriyyak23/CircuitWeave/actions/runs/49955584207) still failed. The fresh, unchanged Actual8080 ADC route remains blocked on the required signed generator observation and qualified capture environment (CWHLS1017); a fixture or historical candidate is not a substitute. Studio and HardwareBridge acceptance are tracked separately. These statements describe a reviewed revision, not a rolling CI badge.

## Contract ownership

1. **Hardware Attributes** express *intent*; they do not prove synthesis legality.
2. **Hardware Bindings Manifest** connects exact Golden C# source identity to hardware contract, implementation and independent evidence. Unverified/blocked bindings cannot produce accepted RTL.
3. **Binding Lock** pins resolved source, contract, implementation, toolchain and target identities; status labels are not authority.
4. **HwComponent** is a Reactor-inspired **structural authoring** API. `Describe()` elaborates a static graph on the host; it is not a CPU tick nor runtime UI reconciliation. Arbitrary host code is not guaranteed deterministic.
5. **HWIR** owns hardware semantics; independent verification owns acceptance. HardwareBridge supplies software facts and Studio consumes artifacts; neither grants hardware authority.

Portable HWIR remains independent of CIRCT and Golden HybridCPU ISE. CIRCT is an adapter, not the public IR. Provider-supplied IP is checked for functional, temporal, structural, technology, licence and evidence compatibility. Verification is independent of both the importer and RTL generator.

## Tool integration and compiler services

- **`CircuitWeave.ToolBridge`**: pinned-process invocation, SHA-256 executable identity, no shell, argv-safe, explicit environment, timeout/cancellation, bounded stdout/stderr capture. Integrates with existing `IExternalToolRunner`. Includes a bounded scheduler for CPU-bound Roslyn stages.
- **`CircuitWeave.Orchestration`**: typed compiler services and stage coordination for Bindings → Roslyn → BIR / architecture → HWIR validation → backend → independent verification/evidence gate. It refuses every unverified/blocked binding and does not infer proof from an exit code.
- See [ToolBridge and orchestration](docs/architecture/ToolBridge_And_Orchestration.md) and [ADR-0016](docs/adr/ADR-0016.md).

## Navigate

- [Current status and blockers](docs/current/STATUS.md)
- [Bridge compatibility](docs/current/COMPATIBILITY.md)
- [Document inventory](docs/current/INVENTORY.md)

- [Architecture and dependencies](docs/architecture/README.md)
- [Whitebook v0.2 adaptation](docs/whitebook/README.md)
- [Strategy 4.0 and execution packages](docs/roadmap/unified-refactoring/README.md)
- [ADRs](docs/adr/README.md)
- [Golden ISE bindings (proposed/blocked)](samples/HybridCPU/bindings.v0.2.json)
- [Contracts / schema](schemas/bindings.v0.2.schema.json)
- [Toolchain and verification](docs/architecture/toolchain.md)

## Build (pinned stable .NET 11, see global.json)

```bash
dotnet restore CircuitWeave.slnx
dotnet build CircuitWeave.slnx --no-restore
dotnet run --project tests/CircuitWeave.Architecture.Smoke
dotnet run --project tests/CircuitWeave.ToolBridge.Smoke
dotnet run --project src/CircuitWeave.Cli -- --help
```

CircuitWeave pins SDK `11.0.101` with roll-forward and prerelease disabled. For IDE builds targeting `net11.0`, use Visual Studio 2026 18.12 or later; the `dotnet` CLI also uses the pinned SDK's MSBuild. Visual Studio 2022's MSBuild 17.x cannot resolve this SDK and reports `NETSDK1141`. The reference Golden snapshot pins RC2 separately. C# 15 is the implementation language, not hardware admission. SDK and NuGet Roslyn references coexist; resolved assemblies remain unverified here. See [toolchain](docs/architecture/toolchain.md). The commands above are examples, not current execution receipts.

Large logs, proofs and evidence can be retained outside this repository. Missing bytes here mean that the artifact cannot be independently inspected from this checkout; they do not establish that a run did not occur. Record location, digest, scope and provenance before relying on external evidence.

## Golden model ownership

Upstream ISE: https://github.com/yuriyyak23/HybridCPU-v2 ; reference snapshot (not blanket approval for every lane): `6946ccab9d888f7dae0a4d8e18480f436138acd9`. This repository does not vendor or modify Golden ISE.

## Implementation readiness audit

See [the v0.2 architecture audit](docs/architecture/AUDIT_2026-11-10.md), [LiveHD-informed module pass waves](docs/architecture/Pass_Planning_LiveHD.md), and the [current execution packages](docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md). The planner is planning-only; the separate bounded pass executor has concrete code. Neither establishes equivalence or arbitrary Describe() determinism.

## CircuitWeave-Studio interchange (.NET 11, cross-platform)

Compiler-owned read-only integration: `CircuitWeave.Visualization` (versioned Studio-compatible JSON DTOs) and `CircuitWeave.Visualization.Export` (HWIR structural graph, DOT, partial source maps and project artifact exporter). **No dependency on WinUI 3/Reactor or Studio binaries.**

```bash
mkdir /tmp/cwstudio-preview
dotnet run --project src/CircuitWeave.Cli -- studio export-demo /tmp/cwstudio-preview
```

This command exports a **synthetic unverified fixture**, not a compiled HybridCPU CPU. `studio.project.json` is intended for [CircuitWeave-Studio](https://github.com/yuriyyak23/CircuitWeave.Studio); the default `hwir-preview.json` can be shown with its existing structural importer. The additional `graph.json` is a standalone `cwstudio.graph/v1` snapshot, not mislabelled as a DOT artifact. See [interchange contract](docs/architecture/Studio_Interchange.md). The source map is partial; RTL signal links and verification proof are not fabricated.

## Studio immutable publication and candidate interchange

The additive `CircuitWeave.Visualization.Publishing` package writes already-produced compiler artifacts as **content-addressed, read-only candidate snapshots**. `snapshots/<digest>/` is immutable; the top-level `studio.project.json` is atomically replaced **last** and stays at a stable path for CircuitWeave-Studio's FileSystemWatcher. The output contains exact SHA-256, byte lengths, a candidate-only `studio-build-state.json`, optional SystemVerilog and simulation/retire traces, and no fabricated verification certificate.

```bash
mkdir -p /tmp/studio-workspace
dotnet run --project src/CircuitWeave.Cli -- studio publish-demo /tmp/studio-workspace
```

`publish-demo` still uses **synthetic HWIR**; it does not execute C#→HWIR→CIRCT or Golden HybridCPU, and never claims proof. A real `StudioCompilationPublicationService` has been connected to `IHardwareCompilationCoordinator`; it will publish a candidate only once that coordinator actually returns a validated HWIR design. See [Studio compiler TODO implementation matrix](docs/architecture/STUDIO_COMPILER_TODO_IMPLEMENTATION.md).
