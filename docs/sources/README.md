# Grounded source inventory / provenance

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

**Evidence limitations:** Only source presence/selected contents and project structure were checked. No .NET11 build, CIRCT synthesis, formal proof, FPGA PPA, end-to-end CPU run or live toolchain qualification performed as part of initial scaffold authoring.
