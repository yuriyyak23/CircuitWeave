# Карта production-кода
| Граница | Код |
|---|---|
| Roslyn → typed state/value SSA | src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedPackedStateAnalysis.cs, RoslynPackedStateProjection.cs, PackedStateLocation.cs, PackedStateSsaBuilder.cs, PackedStateExecutableGraph.cs |
| Helpers/accessors | PackedInstanceHelperBinder.cs, PackedStateGetter.cs, BehavioralScalarExpressionLowerer.cs |
| Mixed return/state → HWIR | PackedClockedTransition.cs, BehavioralStateEquation.cs, BehavioralFunctionHwirMaterializer.cs |
| Capture → request | HardwareBridge/CSharpCapture/CoreHlsCaptureEngineV1.cs, CscCaptureHost.cs, HardwareBridge/SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs |
| Compile → produce → publication | src/CircuitWeave.Cli/CSharpHlsCompileService.cs, CSharpHlsCompilationResult.cs, CSharpHlsProduceCommand.cs, CSharpHlsProduceCommand.Transition.cs, StudioSnapshotPublisher.cs |
| Request/result → Studio | Studio.Integration/CSharpHlsRequestEnvelopeReader.cs, CSharpHlsTransitionResultReader.cs; scalar Host: CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost |
| Publication → Catalog | Studio.Integration/CompiledDesignCatalog.cs |

Пути Core отсчитываются от CircuitWeave-main, Studio от CircuitWeave-Studio-main/src, HardwareBridge от HybridCPU Compilers/Compilers/HybridCPU_Compiler. Семантические статусы ведутся в [TODO](../../TODO.md), подробные прошлые evidence в [Текущее состояние](../../current/STATUS.md).
