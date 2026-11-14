# Project graph and ownership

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
