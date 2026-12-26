# CircuitWeave

**C# hardware compilation, architecture synthesis and incremental design exploration on .NET 11.**

CircuitWeave is a research and engineering platform for translating admitted C# hardware behavior into portable Hardware IR (HWIR) and SystemVerilog candidates. Unlike an HDL-first workflow, the developer can retain the same behavioral description while exploring different physical implementations of that behavior: dedicated or shared resources, register and memory placement, scheduling and interface timing.

The platform includes [CircuitWeave Studio](https://github.com/yuriyyak23/CircuitWeave.Studio), a Windows engineering workbench, and integrates with [HardwareBridge](https://github.com/yuriyyak23/HybridCPU-Compilers/tree/master/Compilers/HybridCPU_Compiler/HardwareBridge) for compiler-input capture and persistent retention. HybridCPU Compilers is a separate software compiler, not a CircuitWeave hardware backend.

> **Development status:** bounded scalar, explicit clocked, scheduled, elastic-wrapper and RAM/FSM compilation routes exist. Their admitted language subsets and evidence differ. Some routes generate RTL candidates; none should be interpreted as general-purpose C# HLS or automatic hardware qualification. See [current status](docs/current/STATUS.md) and the [active RepairPlan](docs/roadmap/RepairPlan/CURRENT.md).

## Architecture 4.0

The [Architecture 4.0 strategy](docs/roadmap/unified-refactoring/STRATEGY_V4.md) is built around **one unchanged admitted C# program, pinned compiler inputs and a shared executable Behavioral IR (BIR), with multiple physical realizations through the Architecture Synthesis Engine and a unified incremental CompilePipeline.**

```mermaid
flowchart TD
    A["C# project / explicit sources"] --> H["HardwareBridge capture, when required"]
    A --> C["Core admission / Roslyn"]
    H --> C
    C --> B["Semantic Core / executable BIR"]
    B --> V["Architecture synthesis: allocate, schedule, bind"]
    V --> W["HWIR materialization and validation"]
    W --> R["SystemVerilog emission"]
    W -. "Partial result on backend failure" .-> P["CompilationResult / candidate publication"]
    R --> P
    D["Content-addressed stage DAG and workspace"] -.-> B
    D -.-> V
    D -.-> W
    P --> S["Studio / Design Catalog"]
    P --> E["Separate verification and physical evidence"]
```

This is the ownership model, not an assertion that all profiles already share a universal scheduler or materializer.

| Component | Responsibility |
|---|---|
| HardwareBridge | Capture compiler inputs, project/SDK context and provenance; retain immutable snapshots and applicable leases. |
| [Semantic Core / Roslyn frontend](src/CircuitWeave.Frontend.Roslyn) | Admit supported C# semantics; preserve types, widths, control flow, def-use and ordered state/memory effects in BIR. |
| [Architecture Synthesis Engine / Orchestration](src/CircuitWeave.Orchestration) | Select storage, memory, functional units and interfaces; allocate and bind operations, schedule subject to latency, occupancy, capacity and initiation interval. |
| [CompilePipeline / Compiler Domain](docs/current/COMPILER_DOMAIN.md) | Coordinate stages, typed results, identities, dependency keys, checkpoints and reuse. |
| [HWIR](src/CircuitWeave.HWIR) / [backend](src/CircuitWeave.Backend.Circt) | Materialize and validate physical hardware; emit through admitted backend paths. |
| [CLI / compiler SDK services](src/CircuitWeave.Cli) | Expose supported operations and versioned request/result contracts without reimplementing the compiler. |
| Studio | Orchestrate approved requests, open validated publications, inspect and compare variants and collect separate engineering evidence. |

The semantic model preserves what the C# design computes; the architecture model determines how hardware computes it. Hardware attributes and bindings express intent and contracts, not proof. `HwComponent` is a structural authoring API: its host-side elaboration is distinct from a clocked state transition.

## Implemented capabilities and boundaries

| Area | Available scope | Important limit |
|---|---|---|
| Behavioral semantics | Typed scalar CFG/SSA, ordered effects, bounded state/memory control, Memory Phi and reference execution; selected helper, local receiver and bounded span/array patterns. | Arbitrary C# objects, aliasing, recursion, dynamic allocation and interprocedural effects are not universally admitted. |
| Stateful hardware | Explicit clocked and packed transitions, bounded RAM/FSM, dedicated or shared ADD/MUL, selected multi-cycle and staged/writeback variants. | General resource arbitration, memory-port scheduling and overlapping transactions remain bounded/profile-specific. |
| Variant exploration | Common BIR checkpoints, capacity search, structural/ranked RAM exploration, retained variant sets and replay. | Structural ranks and enabled-edge bounds are not measured PPA; general target-aware DSE remains open. |
| Stage results | Typed `CompilationResult`, supported stage-only stops, checkpoint reuse, partial HWIR on supported backend failures, immutable candidate artifacts. | Reuse requires compatible input/semantic/architecture pins; full cross-profile automatic resume, lifecycle and recovery acceptance remain open. |
| RTL and evidence | Supported scalar and clocked candidate emitters, structural/candidate validation, reference comparisons and separately scoped tool experiments. | Native production CIRCT `EmitAsync` still refuses with HWC0709; generation or structural validation is not independent equivalence. |

### Execution models

The producer advertises bounded capabilities through `execution-models-v1`; these are profiles, not universal support for arbitrary C#.

| Execution model | Current producer scope |
|---|---|
| Combinational | Pure scalar logic, no clock. |
| CycleExact | Explicit clocked transitions with reset/hold contracts. |
| FixedLatency | Temporal implementations with latency in enabled edges. |
| AutoScheduled | Supplied solver and checked scheduling certificate for supported fixed schedules. |
| Pipelined | Dedicated fixed pipeline; supported profile advertises II = 1, not general cyclic loop pipelining. |
| Elastic | Globally stalled wrapper around an admitted fixed pipeline, not general elastic scheduling. |
| TransactionFsm (additional bounded profile) | Single transaction with bounded variable completion, not a fixed latency or arbitrary overlapping transactions. |

Modulo scheduling capability is analytical-certificate-only. Target measurements, independent verification and publication are separately assessed. See [HardwareCompiler](src/CircuitWeave.Orchestration/HardwareCompiler.cs) and [Compiler Domain](docs/current/COMPILER_DOMAIN.md).

## Getting started

Install the exact stable .NET SDK **11.0.101** from [global.json](global.json). Core targets `net11.0`; SDK roll-forward and prerelease are disabled. C# 15 is an implementation language choice, not a guarantee of hardware admission. For IDE builds use Visual Studio 2026 18.12+ as appropriate; the CLI uses the pinned SDK's MSBuild. See [toolchain](docs/architecture/toolchain.md) for conditional dependencies.

From the repository root:

```sh
dotnet --info
dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release
dotnet run --project src/CircuitWeave.Cli -c Release -- --help
dotnet run --project src/CircuitWeave.Cli -c Release -- csharp-hls architecture-capabilities --result-format execution-models-v1
```

To explore the interchange format without a C# capture or EDA setup, create a new empty directory and export a demonstrative bundle:

```sh
mkdir cwstudio-preview
dotnet run --project src/CircuitWeave.Cli -c Release -- studio export-demo cwstudio-preview
```

Open its generated `studio.project.json` in Studio. This is a **synthetic unverified example**, not compiled CPU hardware. For real C# compilation, use `csharp-hls produce` with an admitted versioned request and the required input, producer and runtime identities. See the [producer contract](docs/csharp-hls-producer.md), [structural authoring example](docs/architecture/component-example.md) and [Studio Actual8080 sample](https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/samples/Actual8080). Commands are source-based usage guidance, not fresh execution receipts.

### SDK and incremental compilation

The SDK is currently a set of in-repository typed services and contracts, not a standalone distribution. The Core entry points include `HardwareCompiler.CompileAsync`, `AnalyzeAsync`, `Variants(...).CompileVariantsAsync`, `CompileRamVariantsAsync` and the CLI-hosted `CSharpHlsCompileService`. HardwareBridge provides capture/retention services; Studio Integration and ToolProviders consume the supported interfaces and artifacts. Do not treat those layers as alternative compilers.

The stage DAG links Semantic → BIR → Architecture / Schedule → HWIR → RTL → Publication. Compatible semantic checkpoints can be reused when only architecture or target constraints change. A change to sources, references, generated output, semantic options or an unknown capture dependency requires fresh admission or invalidation. Retention and reopen use exact content digests, independently established input pins and a live lease where required.

Supported candidate publication writes immutable snapshots and updates the manifest last. Host-owned Local publication additionally requires a live claim, store admission, matching predecessor and atomic compare-and-swap before the consumer commits its workspace. Failed, stale or cancelled attempts do not authorize a new publication; preserve the last accepted result. Protected and resumed execution require their own evidence.

The [RepairPlan](docs/roadmap/RepairPlan/README.md) records bounded ordinary Local Standard and ExtendedLocal integration, plus open capture closure, retained-stage recovery, packed publication and comparison work. A previous integration receipt does not authorize a new attempt.

## Verification and Physical Design

[ADR-0031](docs/adr/ADR-0031-optional-qualification.md) separates mandatory functional checks from optional independent qualification. Prototype, Engineering and Qualification are requested run modes; Standard, ExtendedLocal and StrictIndependent are evidence profiles. Supported ordinary Local paths do not require unavailable strict infrastructure. Explicit strict requests without their required providers refuse rather than silently downgrade; legacy routes retain their own policies.

- **CandidateOnly:** artifacts are not independently qualified; structural or reader acceptance is scoped to the artifacts and checks performed.
- **BuildConfirmed / Integrated:** component build or a particular cross-project contract passage; neither is a semantic verdict.
- **Verified / Qualified:** require the applicable independent checks or qualification verdict bound to exact inputs, target and execution evidence.

Physical tools may report mapping, timing or layout measurements for specific artifacts and constraints. Structural counts, estimated timing, reported synthesis area and independently accepted measurements must not be conflated.

The [Intel 8080 whole-CPU demonstration](https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/samples/Actual8080) exercises a packed clocked C# transition with CPU state, memory/bus interactions and control flow. Candidate HWIR/RTL, managed and clocked reference execution, bounded MAME/RTL comparisons and Sky130 synthesis have documented separate evidence. Full opcode/state/interrupt and bus equivalence, packed Host publication and independent physical acceptance remain open. A standalone strict scalar ADC capture is a separate route.

## Documentation and contributing

- [Compiler Domain](docs/current/COMPILER_DOMAIN.md) · [Producer contract](docs/csharp-hls-producer.md) · [Studio interchange](docs/architecture/Studio_Interchange.md)
- [Architecture and dependencies](docs/architecture/README.md) · [Whitebook](docs/whitebook/README.md) · [ADRs](docs/adr/README.md)
- [Architecture 4.0](docs/roadmap/unified-refactoring/STRATEGY_V4.md) · [Execution packages](docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md) · [Semantic slices](docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md)
- [Current RepairPlan](docs/roadmap/RepairPlan/CURRENT.md) · [Open functional work](docs/roadmap/RepairPlanErrorsTask/README.md) · [Separate QualificationTrustPlan](docs/roadmap/QualificationTrustPlan/README.md)
- [Status](docs/current/STATUS.md) · [TODO](docs/TODO.md) · [Test backlog](docs/TEST_TODO.md) · [License](LICENSE)

When contributing, record exact revisions, SDK and tool identities, inputs, commands and scope of observed results. External evidence archives may not be available in a checkout; missing bytes prevent independent replay, not necessarily the historical observation.