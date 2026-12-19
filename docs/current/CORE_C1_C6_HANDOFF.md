# Core · локальная передача C1–C6

Исходный HEAD Core `03fe3dba3dc8efe38a2f9aa3418484ba89053549`, рабочая копия перед правками чистая. HB `0c6e944139c53ef57d1844d43c4137cedc597d25`, Studio `9c62acc164d0437fb49d5f8f3e1ec1acb5ba855e`. В разрешённой части Studio уже были локальные правки. Изменения этого запуска ограничены Core. В Core отсутствует каталог `docs/roadmap/hls-semantic-architecture`.

Сопоставление опирается на [стратегию](../roadmap/unified-refactoring/STRATEGY_V4.md), [пакеты](../roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md), [срезы](../roadmap/unified-refactoring/08_SEMANTIC_SLICES.md), [границы Domain](COMPILER_DOMAIN.md), [таблицу M1–M5, строки 22–28](CORE_ARCHITECTURE_DELTA_20261218.md), [передачу HB](CORE_AD_HANDOFF_20261219.md), [ADR-0023](../adr/ADR-0023-validation-modes.md) и [очередь](../TODO.md). N и AUD-Δ используются как обозначения задания.

## Implemented и ProductionConnected

| Область | Производственный маршрут и предел |
|---|---|
| C1 · N03/N04 · M2 · AD-01/06 · DEV-04/06/07/24 | Exact capture → Read → ValidateRuntime теперь требует точного написания путей, исключает управляющие символы, алиасы и повтор MVID. При reopen Core сравнивает TFM, конфигурацию и scalar pin. CWHLS3001/3011/1017 сохраняют отказы. Уточнена причина отсутствия независимого provenance. Набор обязательных проверок policy v1 сохранён для сверки Studio. Explicit P/E/Q по-прежнему дают CWHLS2010 без applied mode. |
| C2 · N05/N11 · M1/M3 · AD-03 · DEV-01–03/08/09/12/19 · R4-F12/17/20/23 · AUD-Δ13 | TransactionFsmBir → TransactionBoundaryProjector → TransactionLoopBound → RamControlBinding. Один for и одна обратная дуга, неотрицательный int start, постоянный шаг в обе стороны. Для убывания требуется неотрицательная константная граница. Число итераций и последний адрес вычисляются отдельно. Для прежнего start=0, stride=1 расширение свидетеля опускается. Interpreter пропускает неактивный доступ с сохранением hold и версий. Helper использует диапазон формального byte/sbyte либо маски, отдельный отказ при переполнении latch. Лимит развёртки остаётся. |
| C3 · N06/N08 · M4 · AD-04/05 · DEV-10/11/13/19B/21/23 · ARCH-01/02 · R4-F28–36 · AUD-Δ10 | CSharpHlsScheduling → ModuloScheduling → ScheduleCertificateVerifier. Транзитивные ограничения времени старта, исключение перестановок свободных одинаковых FU, отдельный TimingBound. Modulo выдаёт аналитический сертификат. RAM проверяет резервации и различает превышение минимального портового расписания и исчерпание поиска. Ветка execution-models-v1 публикует поддержанные области SDK. |
| C4 · N02/N07 · M2 · AD-02/07 · DEV-04/05/24 · R4-F24–26 · AUD-Δ07/11 | ReopenCoreAsync → CompileCoreAsync → FreezeReopenedStage. Заимствованный HB run продлевается через 15 минут при длительной работе и перед возвратом результата. HB хранит часовой lease. InputLease остаётся у вызывающего Host. Рабочая ревизия проверяется HB при выдаче, после работы Core сверяет retention. Новый опциональный probe reopened-stage-v1 не меняет прежние схемы. Независимый SHA всего scalar input обязателен для ReadPinned. Receipt хранит исторические pins, исходные байты ответа, их SHA и PartialHwir, исключает publication и fresh Csc. Transition по-прежнему извлекается из одобренного запроса. StudioSnapshotPublisher ограничивает размеры до выделения памяти и повторно сверяет указатель. RAM set сверяет прежний SHA под общей блокировкой. Гарантия сериализации относится к писателям, соблюдающим эту блокировку. |
| C5 · N07/N09 · AD-07 · DEV-06/07/15/20 · AUD-Δ06/09 | BatchBir и BatchCompositions разделяют вычисления внутри пакета. До 64 ключей, одновременная подготовка одинаковой композиции объединена. Add проверяет DAG. CompilerStageStore хранит один канонический манифест до 4 МиБ при RequireRetainedOwnership. Совпадение всех байтов позволяет пропустить повторное хеширование. Проверка текущего владения сохранена. |
| C6 · N10 · M5 · DEV-14/16/17/18/22 | CompileCoreAsync → DescribeRoots → FixedBindingReport.EncodeComposition. Отображение аргументов, операций, conditional steering и выходных драйверов для существующей композиции до 16 скалярных roots. Сохранены байты fixed-bindings/v1. Новый явный encoder v2 и reopened-stage/v1 передают составной план, в receipt до 96 КиБ inline, выше только длина и SHA. |

## BuildConfirmed

Локальный SDK .NET 11.0.101. Только production, `dotnet build src/CircuitWeave.Cli --no-restore -v:q -clp:ErrorsOnly`. В финальной серии обычная конфигурация дала 3285 предупреждений, с BridgeProjectPinV1=true и BridgeTransitionReuseV1=false получено 905, с обоими true получено 905. В каждой сборке 0 ошибок. Числа зависят от инкрементального состояния. Первая промежуточная сборка остановилась на CS0246 в TransactionProgram.Targets, после исправления типа Frontend.Roslyn собран отдельно с 0 ошибок и 1024 предупреждениями. git diff --check прошёл.

Обе конфигурации HB используют локальный BridgeCaptureAssembly [HardwareBridge.CSharpCapture.dll](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/obj/HBLocalCompile/artifacts/bin/HardwareBridge.CSharpCapture/HardwareBridge.CSharpCapture.dll) с BridgeCaptureAssemblySha256 `6d933f3550b1111c26df23eaac47223005a08ce89fd196d229d59b0f8b1ec044`. Измерен SHA локальной DLL. Соответствие этой сборки HEAD HB независимым свидетельством не установлено.

## CrossProjectIntegrated и открытые условия

- G1 частично. Совместимость компиляции с локальным SDK HB подтверждена. Потребление дополнительных форматов Studio и runtime negotiation не проверены.
- G2 Blocked у HB и владельца deployment. [CoreHlsCaptureEngineV1.cs](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/CoreHlsCaptureEngineV1.cs), строки 65, 654 и 1083, ограничивает closure диагностическим статусом. [CoreHlsExecutionEvidenceV1.cs](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/CoreHlsExecutionEvidenceV1.cs), строки 33, 104 и 1359–1362, требует независимой authority и сохраняет NotAdmitted. Нужны полная одобренная closure и одноразовое решение authority. N04 также требует receipt изоляции, session lock и независимых свидетельств в привязке к запуску и публикации.
- G3 Blocked у владельцев Host, Studio и HB. [CSharpHlsBridgeWorkspace.cs](../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsBridgeWorkspace.cs), строки 165–205, не предоставляет изолированный вызов с текущим InputLease. Core не создаёт собственный capture. Транспорт не подтверждает изоляцию.
- G4 частично. Нет подтверждённого сквозного restart и принятия Studio. Остаются общая публикация из resume, восстановление после аварии и согласованная с HB сборка мусора.
- У Core остаются обобщение CFG и Memory SSA через вызовы и aliases, снятие ограничений materializers, общий multi-opcode datapath, арбитраж, modulo lowering и backpressure, полная иерархия instances/channels. Stateful two-bank MAC на одном BIR с набором физических реализаций не подтверждён.
- G5 EvidenceUnavailable. Эквивалентность, A/B/A, restart, Actual8080 ADC, физические измерения и qualification имеют статус NotRun. Тесты, smoke, симуляции и сетевой restore не запускались.

## Изменённые файлы Core

Строки обозначают точки входа или начало изменения в рабочей копии. Дополнительно изменена [очередь проверок](../TEST_TODO.md) и создан этот отчёт.

| Путь | Строки | Символы |
|---|---|---|
| [src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs](../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs) | 42, 66, 127, 222, 284 | ScalarResumeInputV1.ReadPinned · ReopenedStageReceiptV1.Encode · ReopenCoreAsync · MaintainLeaseAsync · FreezeReopenedStage |
| [src/CircuitWeave.Cli/CSharpHlsCompileService.cs](../../src/CircuitWeave.Cli/CSharpHlsCompileService.cs) | 43, 475, 688, 771 | CSharpHlsCompileResponse.ReopenedStage · ExecuteAsync |
| [src/CircuitWeave.Cli/CSharpHlsModuloScheduling.cs](../../src/CircuitWeave.Cli/CSharpHlsModuloScheduling.cs) | 11 | ModuloSearchExhaustedException |
| [src/CircuitWeave.Cli/CSharpHlsProduceCommand.Transition.cs](../../src/CircuitWeave.Cli/CSharpHlsProduceCommand.Transition.cs) | 137 | CommitVariantSet |
| [src/CircuitWeave.Cli/CSharpHlsRunPolicyReaderV1.cs](../../src/CircuitWeave.Cli/CSharpHlsRunPolicyReaderV1.cs) | 86 | PolicyDecision.RefusalReason |
| [src/CircuitWeave.Cli/CSharpHlsSdkImportClosureV1Reader.cs](../../src/CircuitWeave.Cli/CSharpHlsSdkImportClosureV1Reader.cs) | 84 | Read · ValidateRuntime · CanonicalPath · PathEquals |
| [src/CircuitWeave.Cli/HardwareBridgeStageRetention.cs](../../src/CircuitWeave.Cli/HardwareBridgeStageRetention.cs) | 143 | ApprovedTargetFramework · ApprovedConfiguration |
| [src/CircuitWeave.Cli/Program.cs](../../src/CircuitWeave.Cli/Program.cs) | 17 | Main |
| [src/CircuitWeave.Frontend.Abstractions/RamAllocationPlan.cs](../../src/CircuitWeave.Frontend.Abstractions/RamAllocationPlan.cs) | 246 | MatchesLoop |
| [src/CircuitWeave.Frontend.Abstractions/RamLoopBound.cs](../../src/CircuitWeave.Frontend.Abstractions/RamLoopBound.cs) | 12 | RamLoopBound.Induction · RamInductionRange.Trips / FromComparison / RequiredElements |
| [src/CircuitWeave.Frontend.Abstractions/RamMemorySchedule.cs](../../src/CircuitWeave.Frontend.Abstractions/RamMemorySchedule.cs) | 105 | MatchesReservations |
| [src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Addresses.cs](../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Addresses.cs) | 108 | IsInduction |
| [src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Transaction.cs](../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Transaction.cs) | 113 | TransactionProgram.Targets · TransactionState |
| [src/CircuitWeave.Frontend.Roslyn/Behavioral/RamAllocationPlanner.cs](../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RamAllocationPlanner.cs) | 126 | Prepare |
| [src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs](../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs) | 109 | TryInductionExtent |
| [src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBoundaryProjector.cs](../../src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBoundaryProjector.cs) | 181 | Build / Statement |
| [src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs](../../src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs) | 23 | Comparison · SignedStride · FormalRange · SourceLimit · Build |
| [src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionHelperFlow.cs](../../src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionHelperFlow.cs) | 148 | TripCount |
| [src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionLoopBound.cs](../../src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionLoopBound.cs) | 72 | Derive |
| [src/CircuitWeave.Orchestration/ArchitectureCheckpointCodec.cs](../../src/CircuitWeave.Orchestration/ArchitectureCheckpointCodec.cs) | 53 | BatchEncoding.EncodeArchitecture |
| [src/CircuitWeave.Orchestration/CompilerStageGraph.cs](../../src/CircuitWeave.Orchestration/CompilerStageGraph.cs) | 70 | BatchCompositions.FindSlot · PrepareAsync · CompilerStageGraph.Add |
| [src/CircuitWeave.Orchestration/CompilerStageStore.cs](../../src/CircuitWeave.Orchestration/CompilerStageStore.cs) | 12 | VerifiedManifest · ReadVerifiedManifest · Open |
| [src/CircuitWeave.Orchestration/FixedPipelinePlan.cs](../../src/CircuitWeave.Orchestration/FixedPipelinePlan.cs) | 26 | FixedBindingReport.EncodeComposition |
| [src/CircuitWeave.Orchestration/HardwareCompiler.cs](../../src/CircuitWeave.Orchestration/HardwareCompiler.cs) | 35 | ExecutionModelCapability · HardwareCompiler.ExecutionModels |
| [src/CircuitWeave.Orchestration/HardwareScheduleComposition.cs](../../src/CircuitWeave.Orchestration/HardwareScheduleComposition.cs) | 15 | ScheduledRootImplementation · DescribeRoots · Compose |
| [src/CircuitWeave.Orchestration/HardwareVariantCompiler.cs](../../src/CircuitWeave.Orchestration/HardwareVariantCompiler.cs) | 408, 800 | BatchBir.Payload · CompileCoreAsync |
| [src/CircuitWeave.Orchestration/ModuloScheduling.cs](../../src/CircuitWeave.Orchestration/ModuloScheduling.cs) | 7 | ModuloScheduleOutcome · ScheduleModulo |
| [src/CircuitWeave.Orchestration/RamControlBinding.cs](../../src/CircuitWeave.Orchestration/RamControlBinding.cs) | 181 | ValidatePhysical |
| [src/CircuitWeave.Verification/Scheduling/ScheduleCertificateVerifier.cs](../../src/CircuitWeave.Verification/Scheduling/ScheduleCertificateVerifier.cs) | 141 | Verify |
| [src/CircuitWeave.Visualization.Publishing/StudioCompilationPublicationService.cs](../../src/CircuitWeave.Visualization.Publishing/StudioCompilationPublicationService.cs) | 75 | ResearchAndPublishCandidateAsync |
| [src/CircuitWeave.Visualization.Publishing/StudioCurrentSnapshotIntegrity.cs](../../src/CircuitWeave.Visualization.Publishing/StudioCurrentSnapshotIntegrity.cs) | 18 | ReadManifestAsync · VerifyAsync |
| [src/CircuitWeave.Visualization.Publishing/StudioSnapshotPublisher.cs](../../src/CircuitWeave.Visualization.Publishing/StudioSnapshotPublisher.cs) | 37 | AcquireCommitLock · PublishCoreAsync |
