# Project graph and ownership

The table is an allowed dependency policy, not a resolved MSBuild graph. The Roslyn frontend additionally declares Bindings and RoslynSandbox project references and mixed SDK/NuGet Roslyn references. See [toolchain](toolchain.md). HardwareBridge is a data producer, Studio a read-only consumer; neither may own HWIR semantics or acceptance. Actual whole-solution project graph remains NOT RUN.

| Assembly | May depend on | Must not depend on |
|---|---|---|
| Contracts | BCL only | CIRCT, ISE, FPGA SDK |
| HWIR | Contracts | Roslyn, CIRCT, ISE |
| Components | Contracts, HWIR | ISE, FPGA vendor |
| Bindings | Contracts, HWIR | ISE assembly |
| Frontend.Abstractions | Contracts, HWIR, Bindings | concrete CIRCT |
| Frontend.Roslyn | Frontend abstractions, SDK Roslyn | ISE machine runtime |
| Backend.Abstractions | HWIR, Contracts | specific EDA tool |
| Backend.Circt | Backend abstractions | Golden ISE |
| IP | Contracts, HWIR | Roslyn implementation |
| Verification | HWIR, Bindings | frontend semantics owner |
| Templates | Components | specific CPU |
| HybridCPU | Components, Bindings, Frontend abstractions | mutate golden |
| CLI | assembly adapters | proof ownership |

**No circular project references.** Backend must not accept unvalidated HWIR. Evidence of pass requires own toolchain/inputs and independent oracle. This scaffold does not enforce every runtime boundary yet and explicitly fails closed.

## Studio integration (producer-side)

`CircuitWeave.Visualization` references only BCL; it mirrors the stable Studio JSON v1 DTO contract. `CircuitWeave.Visualization.Export` references Visualization and portable HWIR; it must not reference Reactor, WinUI, a Golden ISE assembly, CIRCT CLI adapter, or an untrusted tool provider. `CircuitWeave.Cli` and compiler orchestration are optional entry points. No reverse dependency from HWIR to Visualization. See [Studio interchange](Studio_Interchange.md).

The [captured-project HLS producer](../csharp-hls-producer.md) is a Core-owned entry point: Studio passes a pinned capture and semantic context and consumes immutable published artifacts; Core performs admission, lowering and candidate publication. HardwareBridge may supply captured compiler facts, but is not required as an intermediary for every supported general-project capture. Neither Studio's display nor a candidate artifact transfers semantic or verification authority. Exact current support and the limitations of the reviewed integration are recorded in [status](../current/STATUS.md).

