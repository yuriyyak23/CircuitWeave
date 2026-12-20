# Core · локальная передача C1–C6

## Продолжение на 5ff2004 · вложенные заголовки и скалярное продолжение

Ниже приведены изменения этого прохода относительно сохранённой рабочей копии. Локальные HEAD Core 5ff2004, HB e7c6aec, Studio 4735bff. Пути относительно src. Изменения Implemented и ProductionConnected подтверждены просмотром вызовов и компиляцией. Исполнение NotRun.

| Область | Файлы, строки и символы |
|---|---|
| C1 · N03/N04 · AD-01/06 | CircuitWeave.Cli/CSharpHlsExactCaptureBindingV1.Execution.cs 89. Для подписи наблюдателя проверяется точное совпадение импортированного и экспортированного SPKI с закреплёнными байтами, как в HB CoreHlsExecutionEvidenceV1.cs 92. Допуск по диагностике исключён. |
| C2 · N05/N11 · AD-03 | CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs 192–292 Build и 398 ValidateRegions, RoslynMemoryAccessAnalysis.cs 111. Группировка по заголовкам, отдельные счётчики и шаги, проверка всех phi за один проход по банкам. |
| C2 · тот же каталог | TransactionLoopBound.cs 44–251 Derive и Prove, BehavioralStateSnapshotTransitionInterpreter.Addresses.cs 102 MatchesCounter, BehavioralStateSnapshotTransitionInterpreter.Transaction.cs 107 и 291 Headers. Для каждого заголовка доказываются обязательный проход через продолжающее ребро, тип и шаг индукции, входные версии памяти. Вход в цикл и возврат проверяются отдельно. |
| C2 · тот же каталог | RoslynBoundedRamMaterializer.cs 119 Forwarded, TransactionBoundaryProjector.cs 290 Build. Один прямой вызов в выражении возврата или через единственную локальную переменную результата. Циклический CFG вызываемого метода сохраняется. В блок возврата добавляются до 64 встроенных unchecked операций int32 ADD/SUB/MUL/AND/OR/XOR, справа константа или скалярный параметр корня. Передача аргументов по значению в исходном порядке. |
| C3/C5 · N06/N08 · AD-04/05/07 | CircuitWeave.Frontend.Abstractions/RamLoopBound.cs 26–111 NestedLoops, AllLoops, HasCanonicalLoop, RamAllocationPlan.cs 244 MatchesLoop, RamMemorySchedule.cs 330–343. Плоский список дополнительных заголовков в порядке фаз, общее расписание, зависимости через все обратные дуги. Верхняя оценка 1 + число фаз × произведение (trips + 1) по заголовкам. Это консервативная оценка также для последовательных циклов. |
| C3/C4 | CircuitWeave.Frontend.Roslyn/Behavioral/RamAllocationPlanner.cs 147, CircuitWeave.Orchestration/RamControlBinding.cs 174 ValidateLoop, HardwareCompiler.Writeback.cs 55, CircuitWeave.Cli/Program.cs 185 ram-loop-v2. Зарегистрированная арифметика исключает все шаги индукции. Проверка физических сравнений и переносов для каждого заголовка. Writeback overlap по-прежнему требует один безусловный latch. |
| C6 · N10 | CircuitWeave.Orchestration/RamExploration.cs 52–84 EncodeMemoryPlan сверяет по каждому банку входы phi с выходами предшественников и версией заголовка на общем BIR. |

BuildConfirmed · dotnet build src/CircuitWeave.Cli --no-restore -v:q -clp:ErrorsOnly. С параметрами protected из следующей записи и новым SHA-256 E78CEE21E5C49D3AFFBCC258A93436DD5EF17EEC62F03C4588CD5BDB7C9C7BA9 для локального HardwareBridge.CSharpCapture.dll получено 2904 предупреждения, standalone 895. Обе последние сборки без ошибок. Промежуточный CS0136 устранён. Хеш локального файла не подтверждает происхождение SDK.

Ограничения. Один preheader на заголовок, самостоятельная индукция, единственный return, прежние лимиты BIR и физических фаз. Произвольные эффекты вызывающего метода после helper, несколько циклических вызовов и зависимые границы произвольной формы не покрыты. Проверка исполнения двухбанкового MAC на dedicated, temporal ADD/MUL и registered memory, A/B/A, ADC и qualification NotRun. G2 Blocked по HB CoreHlsCaptureEngineV1.cs 78. Новый VerifyRecoveredPublication требует независимо рассмотренной ревизии и события прерывания публикации HB, stage-only Core его не использует. G3 Studio CSharpHlsBridgeWorkspace.cs 224 сохраняет InvocationUnavailable. CrossProjectIntegrated не подтверждён, G4/G5 EvidenceUnavailable, CandidateOnly.

## Продолжение на 5ff2004 · условные возвраты и вызов циклического helper

Эта запись уточняет нижеследующие границы. Изменены следующие файлы относительно src. Implemented / ProductionConnected означает подключение к коду, без подтверждения исполнения.

| Компонент | Файлы, строки и символы |
|---|---|
| C2 · N05/N11 · AD-03 | CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs 192 Build, RoslynMemoryAccessAnalysis.cs 114 и 180, TransactionLoopBound.cs 42 Derive. Условное ребро в общий заголовок допускается при прямом втором пути. После обновления счётчика на выходе прежний диапазон адреса недействителен. |
| C2 · межпроцедурный путь | Там же RoslynBoundedRamMaterializer.cs 114–239, RoslynMemoryAccessAnalysis.cs 232 и 322 AnalyzeResolvedMemory, TransactionBoundaryProjector.cs 48 и 120 Build. Прямой возврат результата статического метода того же типа с передачей всех параметров по значению в исходном порядке. Один CFG вызываемого метода без развёртки, оба исходника проверяются, обе проекции используют TransactionInvocationPath.Enter, внешние порты и символ корня сохранены. |
| C2 · вложенность | Там же TransactionHelperFlow.cs 74–89 Register и OuterLimit, 177 и 268. Вложенный for или while может сравниваться со счётчиком охватывающего цикла. Диапазон определяет верхнюю оценку для предикатной развёртки с прежним общим бюджетом. |
| C3/C5 · AD-04/05/07 | CircuitWeave.Frontend.Abstractions/RamLoopBound.cs 15 и 39 Latches и HasCanonicalLoop, CircuitWeave.Orchestration/RamControlBinding.cs 138 и 175 ValidatePhysical проверяет комплементарность сигналов, HardwareCompiler.Writeback.cs 55 исключает условный latch из overlap. CircuitWeave.Cli/Program.cs 186 сообщает возможности ram-loop-v2. |
| C6 · N10 | CircuitWeave.Frontend.Abstractions/IRamTransactionState.cs 21 и 40 RamMemorySsaView, CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Transaction.cs 107 и 131 TransactionProgram.MemorySsa, CircuitWeave.Orchestration/HardwareCompiler.cs 541 и RamExploration.cs 48–76 EncodeMemoryPlan. Одна проекция проверенных версий, входов phi и source IDs на общий BIR для физических вариантов. |

BuildConfirmed · последние две инкрементальные сборки CLI с прежними параметрами --no-restore. Локальная HB DLL изменилась, новый SHA-256 63211E3CEAE896308C88DD4F081ECECA84B11722382834A99BF450F5F3D2C739. Protected 1930 предупреждений, standalone 895, обе без ошибок. HB e7c6aec и Studio 4735bff без правок со стороны Core. Происхождение бинарника независимо не подтверждено.

Открыты несколько вложенных заголовков в исполняемом CFG, вызов циклического helper с продолжением и произвольная подстановка аргументов. Двухбанковый MAC с dedicated, temporal ADD/MUL и registered memory, E2E, A/B/A, ADC и qualification NotRun. G2 Blocked по SdkClosureComplete=false (HB CoreHlsCaptureEngineV1.cs 78), G3 Studio CSharpHlsBridgeWorkspace.cs 224 InvocationUnavailable. G4/G5 EvidenceUnavailable, CrossProjectIntegrated не подтверждён, CandidateOnly.

## Продолжение на 5ff2004 · несколько обратных дуг

Этот раздел уточняет прежнее ограничение одной дугой. HB e7c6aec и Studio 4735bff читались локально. Перечень включает сохранённые при прерывании изменения. Пути ниже относительно src.

| Файлы и строки | Implemented / ProductionConnected |
|---|---|
| CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs 192–284, 425, RoslynMemoryAccessAnalysis.cs 114–175, 530 | C2 · N05/N11 · AD-03. StepSites и проверка одного заголовка, одного входа и одинакового направленного шага всех безусловных возвратов. |
| В том же каталоге TransactionHelperFlow.cs 211–293, 327, 394, TransactionHelperComposer.cs 313, TransactionLocalReceivers.cs 256 | Build и композиция ограниченного while с соседней константной инициализацией int, последним шагом, защитой диапазона и предикатами runtime bound. Сохраняется бюджет развёртки. |
| TransactionMemoryVersions.cs 26–95, TransactionLoopBound.cs 42–60, 111–133, 226, BehavioralStateSnapshotTransitionInterpreter.Transaction.cs 282 | Check, порядок операций после композиции helper, проверка phi и версий выхода каждого банка на каждой дуге. |
| CircuitWeave.Frontend.Abstractions/RamLoopBound.cs 12–66, 102, RamAllocationPlan.cs 244, RamMemorySchedule.cs 329–343 | C3/C5 · AD-04/05/07. LatchBindings, HasCanonicalLoop, MatchesLoop, зависимости через все обратные дуги. Для одной дуги поле опущено. |
| CircuitWeave.Frontend.Roslyn/Behavioral/RamAllocationPlanner.cs 143, 192, CircuitWeave.Orchestration/RamControlBinding.cs 167, 204, 306, HardwareCompiler.Writeback.cs 55 | Исключение шагов индукции из registered FU, ValidatePhysical по каждому пути. Специализированный overlap записи ограничен одной дугой. |
| CircuitWeave.Orchestration/RamExploration.cs 26–33, 47–76, 257 | C6 · N10. Measure сохраняет Allocation в RamStructuralRow. RamExplorationReport.EncodeMemoryPlan выдаёт выбранный план, общие BIR и checkpoint, guards, RequiredReadOrders, версии, расписание при наличии и reservations. Только живой отчёт SDK. Экспорт не является свидетельством. |
| CircuitWeave.Cli/Program.cs 180, CSharpHlsCompileService.Reopen.cs 338, CircuitWeave.Cli.csproj 43 | C1/C4 · AD-01/06/07. Отдельный ram-loop-v2, прежний v1 сохранён. ReconcileProjectPin для неопределённого результата фиксации HB. |

BuildConfirmed · dotnet build src/CircuitWeave.Cli --no-restore -v:q -clp:ErrorsOnly. Сначала BridgeProjectPinV1, BridgeTransitionReuseV1 и BridgeProtectedDeploymentV1 включены с BridgeCaptureAssembly из локального HB artifacts/HardwareBridge/BuildCache/bin/HardwareBridge.CSharpCapture/HardwareBridge.CSharpCapture.dll и BridgeCaptureAssemblySha256 0603DF8D1C68114816C04A802546574E284DC88EAD7B5E25BE5417BF77B6F1A9, 3303 предупреждения. Затем standalone, 895 предупреждений. Обе сборки без ошибок. Хеш фиксирует локальные байты, происхождение DLL независимо не подтверждено.

CrossProjectIntegrated не подтверждён. G2 Blocked · HB CSharpCapture/CoreHlsCaptureEngineV1.cs 78 сообщает SdkClosureComplete=false. G3 · Studio ToolProviders/External/CSharpHlsBridgeWorkspace.cs сохраняет InvocationUnavailable. Живой изолированный Host, G4 restart и G5 EvidenceUnavailable. Произвольные вложенные заголовки, условные обратные дуги и произвольный CFG helper без развёртки остаются открыты. MAC с двумя банками на одном BIR и разными физическими политиками, A/B/A, ADC, эквивалентность и физические измерения NotRun. CandidateOnly.

## Продолжение после исходного среза

В ходе работ локальные HEAD изменились на Core `5ff200406cb2fb48e5b3f154534e0f7c3541536b`, HB `e7c6aec3b89c98d1d0162b9cea4b5568edd87513`, Studio `4735bffa5c5a378c3289602921ebcfcaeb629d06`. Агент коммитов не создавал. Ниже указаны дополнения к первоначальному отчёту. На момент сверки поверх Core HEAD остались последние правки TransactionHelperFlow и TransactionMemoryVersions и обновление документации.

| Файлы и строки относительно src | Изменение |
|---|---|
| CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBoundedRamMaterializer.cs 110–185, TransactionFsmBir.cs 179–247, RoslynMemoryAccessAnalysis.cs 98–193 | C2 · M1/M3. Выбор пути по CFG и повторное использование одного графа для банков. Build и TryInductionExtent проверяют единственную обратную дугу, preheader, самостоятельный шаг, продолжение по истинной ветви и положение адреса до шага. Снято требование синтаксиса for. Поддержка while ограничена этой же формой CFG. |
| В том же каталоге TransactionBoundaryProjector.cs 22–42 и 249, TransactionHelperComposer.cs 241 и 264, RoslynMemoryAccessAnalysis.cs 425–439 | BankUpdate и UpdateByte связывают чтение байта, int promotion, эффекты RHS, unchecked narrowing и запись. В helper доступен также индекс Span с проверкой writable и смещения. Условные представления используют существующие ReadView и WriteView. Checked narrowing отклоняется. |
| TransactionBoundaryMemoryProjection.cs 29–38, TransactionHelperFlow.cs 233 и 304, TransactionMemoryVersions.cs 27–36 и 84–96 | Индекс блоков по банкам, ленивый обход helper до возврата, проверка общего порядка эффектов без исправления перестановок, проверка блока и порядкового номера записи в source SSA. MatchesWrite проверяет форму digest пути вызова. Аутентичность по-прежнему требует исходных pins и проверенного checkpoint. |
| CircuitWeave.Orchestration/HardwareCompiler.cs 302–329 и 523–532 | C3/C5/C6 · M4/M5. Перегрузка ExploreRamArchitecturesAsync с onCandidate передаёт по одному HWIR с allocation и control witness, ожидает потребителя и не удерживает весь пакет. Общий BIR и request проверяются перед передачей. При отмене возможен уже переданный префикс. JointSearch уже включает dedicated, add,mul и mul3. Сочетания портов с размерными каналами и с зарегистрированными FU выбираются отдельно. |
| CircuitWeave.Cli/CSharpHlsSdkImportClosureV1Reader.cs 377, CircuitWeave.Cli.csproj RequireProtectedSdk, CSharpHlsCompileService.Reopen.cs 98–136 и 332–347, CSharpHlsCompileService.cs UnconfirmedAdvance, HardwareBridgeStageRetention.cs 142–255 | C1/C4/C5 · M2. Отказ при лишних Compile inputs. Opt-in BridgeProtectedDeploymentV1 подключает ResumeApprovedAsync к HB AcquireApprovedInputLease и CheckLive. При неопределённом результате записи сохраняются proposed generation и ledger SHA, повторное чтение ревизии не разрешает retry. |

BuildConfirmed для финального production-среза. CLI --no-restore без HB дал 0 ошибок и 5645 предупреждений. С BridgeProjectPinV1, BridgeTransitionReuseV1 и BridgeProtectedDeploymentV1 получено 0 ошибок и 906 предупреждений. Использована [локальная DLL HB](../../../HybridCPU%20Compilers/artifacts/HardwareBridge/BuildCache/bin/HardwareBridge.CSharpCapture/HardwareBridge.CSharpCapture.dll) с SHA-256 `0fbb05a17ff91b802eac6d63bc732addb38fd58f1c374ad1df35141544d6306c`. Ранее промежуточный CS0117 исправлен заменой Count на Length у ImmutableArray. Источник сборки DLL независимо не аттестован.

CrossProjectIntegrated не установлен. Studio EncodeSelection выдаёт поля scalar-resume-input/v1 и читает диапазон induction. CSharpHlsBridgeWorkspace.cs 201–230 сохраняет InvocationUnavailable. HB CoreHlsCaptureEngineV1.cs 76 по-прежнему сообщает SdkClosureComplete=false. Изоляция, внешнее governance approval, nonce и полномочия публикации не следуют из SDK. Множественные backedges и произвольный CFG helper остаются вне покрытия. Двухбанковый MAC, эквивалентность, restart, A/B/A, ADC и qualification — NotRun, независимые результаты EvidenceUnavailable.

## Первоначальный срез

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
