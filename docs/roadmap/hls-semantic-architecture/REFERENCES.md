# Research references and adoption boundaries

Reviewed 2026-11-29 for these design proposals. Online upstream documentation can track a different revision from the currently pinned Core toolchain. The references support architecture choices, not proof of an installed capability, code compatibility or production qualification. No external code has been imported. Before adopting external code/tools, review license, maintenance cost, version/hash, isolation, budgets and positive/negative evidence.

## Internal source anchors

- [Current status](../../current/STATUS.md), [producer contract](../../csharp-hls-producer.md), [HLS gap report](../../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md).
- [External review modernization](../circuitweave/EXTERNAL_REVIEW_MODERNIZATION_2026-11-29.md), [CW-INT execution packages](../circuitweave/12_CW_INT_Execution_Packages.md).
- [Whitebook HWIR](../../whitebook/05_HWIR_Specification.md), [lowering](../../whitebook/06_Passes_and_Backend.md), [module contracts](../../whitebook/12_Module_Contracts.md), [Golden ISA boundary](../../whitebook/17_Golden_ISA_Boundary.md), [verification](../../whitebook/09_Verification.md), [ADR authority](../../whitebook/13_Architecture_Decisions.md).
- [LiveHD-informed pass planning](../../architecture/Pass_Planning_LiveHD.md): internal behavioral IR and module-pass concurrency already proposed; do not duplicate.
- [Studio refactoring roadmap, pinned](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/3514f8df3895487a19c0a46e8580d31e9bbcc334/docs/roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md): UI consumption, V0–V7, INV-01–20 and external review traceability.

## Primary technical references

| Reference | Relevant idea and boundary |
|---|---|
| [Roslyn ControlFlowGraph](https://learn.microsoft.com/en-us/dotnet/api/microsoft.codeanalysis.flowanalysis.controlflowgraph) and [IConversionOperation](https://learn.microsoft.com/en-us/dotnet/api/microsoft.codeanalysis.operations.iconversionoperation) | Semantic operations and control flow; build SSA/effects and validate ownership independently. |
| [C# language specification: expressions](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/expressions) | Evaluation order, checked/unchecked, shifts and conversions; source semantics must precede width optimization. |
| [MLIR LangRef](https://mlir.llvm.org/docs/LangRef/) and [Side Effects and Speculation](https://mlir.llvm.org/docs/Rationale/SideEffectsAndSpeculation/) | Typed SSA, block arguments, effects and speculation model; adopt ideas without assuming implicit CLR memory semantics. |
| [CIRCT Scheduling](https://circt.llvm.org/docs/Scheduling/), [problem types](https://circt.llvm.org/doxygen/Problems_8h.html), [SSP rationale](https://circt.llvm.org/docs/Dialects/SSP/RationaleSSP/) | Reusable static scheduling problem types/algorithms and interchange; check installed CLI capabilities, problem translation and independent feasibility. |
| [CIRCT HLS](https://circt.llvm.org/docs/HLS/), [pass catalog](https://circt.llvm.org/docs/Passes/) | Research HLS pipelines; no assumed complete C# lowering or qualification. |
| [CIRCT HW](https://circt.llvm.org/docs/Dialects/HW/), [Seq](https://circt.llvm.org/docs/Dialects/Seq/), [dialects](https://circt.llvm.org/docs/Dialects/) | Explicit structure and sequential logic; qualify exact ops and reset/memory semantics. |
| [Calyx static timing](https://docs.calyxir.org/lang/static.html), [CIRCT Calyx](https://circt.llvm.org/docs/Dialects/Calyx/) | Control/datapath and explicit static vs dynamic latency; prototype only after semantic contracts. |
| [Handshake rationale](https://circt.llvm.org/docs/Dialects/Handshake/RationaleHandshake/) | Elastic dataflow; token order, finite buffering and progress require separate contract. |
| [KiwiC internal operation](https://www.cl.cam.ac.uk/research/srg/han/hprls/orangepath/manual/kiwic/node8.html) | Distinct CIL frontend, memory/control and resource decisions. Keep Roslyn; externalize time constraints rather than mandatory Pause calls. |

Further research candidates from the attached comparison: [Quokka.RTL](https://github.com/EvgenyMuryshkin/Quokka.RTL) (explicit synchronous state/composition), [Hastlayer SDK](https://github.com/Lombiq/Hastlayer-SDK) (optional accelerator/differential execution), [SME](https://github.com/kenkendk/sme), [Bluespec](https://github.com/B-Lang-org/bsc), [Chisel](https://www.chisel-lang.org/), [Vitis HLS](https://www.amd.com/en/products/software/adaptive-socs-and-fpgas/vitis/vitis-hls.html), [Kanagawa](https://github.com/microsoft/kanagawa), [PipelineC](https://github.com/JulianKemmerer/PipelineC). These are research leads, not an independently re-audited implementation comparison in this package. Keep optional CIL and accelerator ABI separate from core execution. The uploaded reviews are historical input, not normative evidence; their original bytes are not copied into this repository.

## Required upstream feasibility spike before adoption

Use exact current Core toolchain lock (including firtool-1.160.0 candidate pin where applicable), OS and SHA. Record version/registered dialect/pass inventory and reproducible tiny examples: pure hw/comb, seq register reset/enable, SSP acyclic resource constraint and recurrence if supported, Calyx static control, Handshake bounded token flow. Validate resulting IR/RTL and compare independently to reference. Missing capability: record refusal and compare a bounded native adapter, a reviewed upgrade or keeping the scope closed. No changes to pins or executable tooling are part of this documentation PR.
