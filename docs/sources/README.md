# Grounded source inventory / provenance

This inventory records the reviewed Golden snapshot below, not an automatically approved input for every compilation. Core's current exact capture and companion contracts, local integration evidence and remaining gates are in the [HLS progress report](../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md) and [current status](../current/STATUS.md). Golden sources remain unchanged; capture SHA, assembly, overload identity and declaration span bind a selected input.

- Golden repository: https://github.com/yuriyyak23/HybridCPU-v2
- Checked commit: [6946ccab9d888f7dae0a4d8e18480f436138acd9](https://github.com/yuriyyak23/HybridCPU-v2/commit/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- Golden SDK pin at that commit: `11.0.100-rc.2.26504.105` (`global.json`).
- [ScalarAluOps.cs](https://github.com/yuriyyak23/HybridCPU-v2/blob/6946ccab9d888f7dae0a4d8e18480f436138acd9/HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs): candidate `AddWord` (wrap32 + signextend64), not qualified.
- [MicroOpScheduler.cs](https://github.com/yuriyyak23/HybridCPU-v2/blob/6946ccab9d888f7dae0a4d8e18480f436138acd9/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs): GlobalCycleCounter / fixed nomination ports; state timing unproven; blocked.
- [StreamRegisterFile.cs](https://github.com/yuriyyak23/HybridCPU-v2/blob/6946ccab9d888f7dae0a4d8e18480f436138acd9/HybridCPU_ISE/CloseToHSL/Memory/Registers/StreamRegisterFile.cs): RegisterEntry[] and byte[]; port/RDW unknown; blocked.
- [ManagedSourceCompanionV1.cs](https://github.com/yuriyyak23/HybridCPU-v2/blob/6946ccab9d888f7dae0a4d8e18480f436138acd9/Compilers/HybridCPU_Compiler/Roslyn/ManagedSourceCompanionV1.cs): Roslyn source ingress to restricted CIL/VLIW, not a hardware frontend.
- [KernelNoHeapAnalyzer.cs](https://github.com/yuriyyak23/HybridCPU-v2/blob/6946ccab9d888f7dae0a4d8e18480f436138acd9/Compilers/HybridCPU_Compiler/Analyzers/KernelNoHeapAnalyzer.cs): NoHeap guard only, insufficient for RTL admission.
- [LLVM SemanticMapping](https://github.com/yuriyyak23/HybridCPU-v2/blob/6946ccab9d888f7dae0a4d8e18480f436138acd9/Compilers/HybridCPU_Compiler/LLVM/LlvmSemanticMappingV1.cs): useful fail-closed pattern, not an RTL lowering.
- [CIRCT docs](https://circt.llvm.org/docs/) · [Roslyn](https://learn.microsoft.com/dotnet/csharp/roslyn-sdk/) · [Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/) · [FuseSoC](https://fusesoc.readthedocs.io/).

**Evidence limitations:** The initial scaffold review checked source presence, selected contents and project structure only. Later bounded HLS and loader runs are documented in the progress report; they do not qualify the complete CPU or independently verify its RTL.
