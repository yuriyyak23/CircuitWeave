# Текущее состояние CircuitWeave

Действующие задачи приведены в [TODO](../TODO.md), критерии завершения — в [пакетах Стратегии 4.0](../roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md), проверки — в [TEST_TODO](../TEST_TODO.md).

## 17.12.2026 · AD-03–07, изменения после локального baseline

Состояние до правок определено по refs/heads/master и объектам commit. Для Core HEAD 0adbe60978e558eb5fcd6bd63c7eeed252d171b8, tree e5659e16819d779eb931f3eaecf1f17123390a25. Studio HEAD e7a8dadea491cdc44ee91c8c8a39dfbfa190cd9f, tree cbb207d33811b5ea49f9e405271fa14e209e1f6a, новее исторического 8b3a0c61. HybridCPU Compilers HEAD 6478ecaf5919c4386aea2b30051a7e084e1cbadd, tree 9892e951c84e41b7a97a1ee032ab7635f667424c. Сверка Git blob с индексом в ограниченной области исходников и документов Studio (285 файлов) и HB (258 файлов) расхождений не обнаружила. Это не полный git status и не проверка untracked. Каталог docs/roadmap/hls-semantic-architecture в этом Core не найден. Действуют STRATEGY_V4.md и 07_EXECUTION_PACKAGES.md.

**Implemented in code** в рамках ограниченной транзакции. [Production chains, условия допуска и handoff](COMPILER_DOMAIN.md#17122026--общая-семантика-транзакции-и-локальная-передача-hb).

| Пакет | Изменение и граница |
|---|---|
| AD-03, DEV-01–03/08/09/19, R4-F12/17/20/23 | Единый план ветвей helper, однократный suffix после обычного join, полная идентичность доступа, локальные ссылки на банк и проверка инвариантной границы по SSA и фазам. Общий межпроцедурный CFG всех профилей и независимая проверка исполнения открыты. |
| AD-04/05, DEV-10–13/19B/21/23, R4-F13/21 | Проверка зависимостей свернутых FU, типизированные назначения по capacity/instance и сверка control/reset до сохранения. Ограниченная эвристика. Нет общего планировщика портов, произвольных многоцикловых FU, перекрытия транзакций, Elastic и общего межпрофильного DSE. |
| AD-06/07, DEV-06/07/15/20 | Раздельные ключи совместимости, один декодированный циклический BIR на batch, проверка сохранённых предков и replay. Перезапуск, leases и производительность не измерены. |
| AD-01/02, DEV-04/05/24 | Контроль invocation, размера stdout и покрытия attestation. Существующие SDK, CLI и Studio contracts сохранены по исходникам. Сквозной общий Host/CLI publication для всех профилей не подтверждён. |
| ARCH-01/02 и DEV-14–18/22 | Разные сигнатуры roots, готовность на общем фронте и hierarchy/channel composition остаются отдельными критериями. Нет нового подтверждения multi-root и Catalog admission. |

**Состав правок production** в src, имена ниже относительно проектов CircuitWeave, расширение .cs. SHA-256 списка 27 файлов 19391f71aa475b6e904c29631032bb5a04bb8d3b284d45829ada46c5f4bb5cfb. Для каждого пути строка содержит lowercase SHA-256 байтов, два пробела, путь от корня с прямыми слешами и LF. Список отсортирован PowerShell Sort-Object -CaseSensitive, кодировка UTF-8 без BOM.

- Frontend.Roslyn/Behavioral — TransactionHelperFlow (новый), TransactionHelperComposer, TransactionLocalReceivers, TransactionBoundaryMemoryProjection, TransactionBoundaryProjector, RoslynMemoryAccessAnalysis, TransactionFsmBir, TransactionLoopBound, RamAllocationPlanner, TransactionFsmMaterializer, RoslynBoundedRamMaterializer, MemoryBirPersistence.
- Frontend.Abstractions — HardwareFrontend, HardwareMemoryBir, RamAllocationPlan.
- Orchestration — CompilationResult, CompilerStageStore, HardwareCompiler, HardwareVariantCompiler, PersistentHardwareMemoryStages, RamControlBinding, RamExploration, RamHwirTrace.
- Cli — CSharpHlsCompileService, CSharpHlsGeneratorAttestationVerifierV1, CSharpHlsRequestV2. RoslynSandbox — RoslynGeneratorExecutionAttestationV1.

**Проверки этого среза.** In-process Roslyn 5.9 / .NET 11 CSharpCompilation.Emit в MemoryStream успешен для RoslynSandbox (8), Frontend.Abstractions (7), Frontend.Roslyn (97), Orchestration (50), Cli (88). Использованы локальные reference assemblies net11.0, существующие Debug GlobalUsings, ранее собранные зависимости и последовательно выпущенные в памяти изменённые компоненты. Ветка HARDWAREBRIDGE_CAPTURE_HOST и legacy BridgeHwirCompat выключены. Blocked для dotnet build и git.exe из-за ошибки запуска дочерних процессов Windows «Недостаточно ресурсов памяти для обработки этой команды». Статус BuildPassed не установлен. Исторические CI и сборки ниже относятся к другим снимкам.

**NotRun** для тестов, smoke, симуляции, формальной проверки, runtime acceptance целевого kernel, fresh ADC, Studio end-to-end, performance и target QoR. **Blocked / EvidenceUnavailable** для R4-F26 и CWHLS1017 без свежего trusted capture, runtime pins и подписи. Независимая RTL equivalence отсутствует. CandidateOnly сохраняется. Открытые проверки R4-F12/17/20/21/23 включают ранние void и scalar returns, read/write после join, один backing через aliases, нулевую и максимальную итерации, неизменность phi, обратный порядок ADD/MUL, подмену edge/port и восстановление после смены revision. Тестовая очередь и gates не изменялись.

## DEV-21/24, DEV-15/20 и DEV-19 · продолжение 17.12.2026

Implemented и Integrated. HardwareCompiler.ExploreRamStructureAsync использует общий ExploreCoreAsync и один admitted BIR для всех вариантов. CLI принимает --architecture ram-variants --stop-after hwir --result-format ram-structural-v1. Результат circuitweave.ram-structural-exploration/v1 содержит layouts, constraints, stage pins, feasible/infeasible rows, structural metrics и Pareto. Размер CLI envelope ограничен 8 MiB. Discovery доступен через csharp-hls ram-capabilities --result-format ram-structural-v1 с отдельной схемой circuitweave.ram-structural-capabilities/v1. Старые capabilities v1, budget-exploration/v1 и publication v5 сохраняют свои границы. Новый маршрут допускает недоступные base selections как строки отказа. BudgetPublication=false.

RamAllocationPlanner при недозаполнении pool пробует два детерминированных порядка распределения. Диагностика исчерпания ограниченного поиска явно обозначает search exhausted. TransactionBoundaryProjector поддерживает unchecked int compound Subtract/Multiply через общий typed BIR. RamHwirTrace использует общую RequireResetImage и сверяет удерживаемый result на каждой границе. Prefix discovery переиспользует уже проверенный explicit BIR envelope внутри вызова. HardwareBridgeStageRetention повторно использует вычисленные адреса stage artifacts. Generator receipt traversal ограничен 64 project nodes.

Built. dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj --no-restore -m:1 -p:EnableBridgeHwirCompat=false -p:BridgeCaptureProject= -p:UseSharedCompilation=false -v:q -clp:ErrorsOnly завершился exit 0, 0 ошибок и 0 предупреждений в финальной инкрементальной сборке. Предыдущая сборка пакета после исправления CS0136 завершилась с 1641 предупреждением. HB conditional adapter требует отдельной сборки у владельца совместимого Host, поскольку BridgeCaptureProject отключён в этом прогоне.

NotRun для runtime, regression, RTL/formal/PPA и fresh Actual8080 ADC. Открыты general helper CFG/results/memory formals, common cyclic scheduling/memory ports, modulo/Elastic и независимая приёмка. Studio handoff требует явного запроса нового result format и чтения producer Pareto. HB handoff сохраняет FindCompilerCheckpoints с exact ancestor artifact addresses и последующее открытие manifest с проверкой prefix. AD-01–07 остаются открытыми по совокупным критериям.
## DEV-12A · Общий BehavioralFunctionBoundary для RAM FSM

Штатный RAM frontend проецирует допущенный исходный CFG в общий `BehavioralFunctionBoundary`. В блоках передаются типизированные инструкции, упорядоченные memory effects, scalar/capture phi и per-region Memory Phi с точной таблицей исходных версий. Материализатор выбирает вход scalar phi по ребру FSM и сверяет входные и выходные версии памяти по каждому предшественнику. Roslyn operations и symbols остаются на стороне source projection. HWIR timing, completion и fail-closed admission сохраняются в действующем bounded профиле.

## Аудит Architecture 4.0 · AUD-R4-F20–23 · 17.12.2026

Идентификаторы `AUD-R4-F20`…`AUD-R4-F23` относятся только к замечаниям аудита; они не являются пунктами нормативного реестра `ARCH-*` или заменой DEV backlog. Scope ограничен Core: Studio UIv2, HardwareBridge runtime и любые проверки/сборки не оценивались.

**AUD-R4-F20 — общий cyclic interpreter:** `HardwareRamFsmPlan` теперь предоставляет `ReferenceState` типа `IRamTransactionState`, создаваемый из того же допущенного `BehavioralFunctionBoundary` и BIR digest. Пошаговое исполнение применяет scalar и Memory Phi по выбранному ребру, упорядочивает инструкции и эффекты, сохраняет банки между транзакциями и моделирует reset, hold, `out_valid` и бюджет enabled edges. Общий interpreter ещё ограничен bounded RAM/FSM профилем, текущими admission limits и поддерживаемыми операциями. Поведение не подтверждено исполнением.

**AUD-R4-F21 — единый variant selector:** общий multi-root/stateful selector и совместная композиция профилей не подтверждены. В RAM checkpoint path temporal architecture использует schema v2, dedicated сохраняет schema v1, обе архитектуры используют один Bir checkpoint. `MemoryBirCheckpointResult.ReferenceState` восстанавливается в reset state для cyclic BIR при свежем анализе и resume; результат не сериализует mutable execution state. Статус: частично реализовано.

**R4-F21 update (upd5).** Production source now admits bounded RAM through `AnalyzeBoundedRamAsync` into a deferred FSM carrying the same `BehavioralFunctionBoundary` BIR, then selects default stock FSM or explicit `--architecture fsm`. The explicit RAM temporal option accepts only an admitted cyclic BIR and supported opcode, and materializes independent physical FU groups for the same opcode across distinct one-hot phases. Each FU takes at most one operation per phase; dependency checks fail closed. Checkpoint validation and publication verify the opcode and dense FU identifiers. Same-phase groups remain separate physical resources. The candidate retains common BIR digest lineage, existing Memory Phi and `CandidateOnly` publication. Both implementations can resume one BIR checkpoint through `--stage-store` and `--resume-stage`. The opcode is a physical architecture input. An already materialized checkpoint must name a matching strategy. Pipelined-loop sharing, multi-cycle FU scheduling, and loop-bound certificates remain open; no runtime/equivalence claim is made.

`RamArchitectureMetrics` фиксирует BIR/HWIR pins, число операций, физических FU, парных operand mux и регистров. Temporal allocator строит несколько antichain групп одного opcode, исключая combinational dependencies между выбранными группами; same-phase operations остаются разными ресурсами. Temporal Architecture checkpoint использует schema v2, dedicated остаётся v1. `RamLoopBound`/`TransactionLoopBound.Derive` выводит bounded witness из admitted BIR; `RamControlBinding.Bind` связывает witness с candidate control topology и pins, publication прикладывает `ram-loop-bound.json` как CandidateRunProvenance supplement. Это structural binding, не доказательство исполнения, termination или equivalence.

**AUD-R4-F22 — граница semantic persistence.** Штатный `CompileMemoryBirAsync` сохраняет общий BIR до выбора архитектуры. Для v2 cyclic RAM при открытии BIR восстанавливается `ReferenceState` по digest границы и закреплённым начальным образам. `Architecture` и `Hwir` сохраняются отдельно. Dedicated использует Architecture v1, temporal с несколькими физическими FU одного opcode использует v2. Для прежней temporal Architecture требуется повторный выбор из общего Bir. Межпроцессное восстановление и изоляция нескольких roots остаются в очереди проверок.

**AUD-R4-F23 — bounded completion evidence:** `TransactionLoopBound.Derive` выводит ограниченную границу из BIR/SSA induction structure. `RamControlBinding.Bind` сверяет request/snapshot, метрики архитектуры, HWIR, необязательный RTL и физические узлы сравнения, инкремента и завершения. При публикации добавляется digest архитектурного артефакта. Штатная publication прикладывает `ram-loop-bound.json` как candidate-run provenance supplement. Это структурно связанный witness в bounded admitted profile, без runtime termination, timing closure или equivalence proof; независимая проверка и execution evidence открыты.

**DEV-04/05/24 · typed publication.** CLI packed, RAM, explicit-clocked и scheduled consumers получают `CompilationResult` и используют `OpenClockedPublication` для извлечения допустимого domain candidate с проверкой pins и artifact digests. Runtime lifecycle и внешнее admission не подтверждены.

## Semantic Core · upd6 §§17, 34

Анализ CFG в Roslyn сохраняет границу локального индекса после маскирования, слияния ветвей и обратного ребра. Для исходного и восстановленного BIR общий путь интерпретатора и HWIR проверяет адреса по SSA, порядок определений, типы эффектов и полный набор входов Phi. При отказе RTL backend сохраняется валидированный HWIR без RTL. Вызов `OpenPartialHwir` сверяет запрос, снимок и digest. Охват компиляции и открытые проверки исполнения перечислены в [TEST_TODO](../TEST_TODO.md).

**CWHLS1017 · Actual8080 ADC.** Закреплённый gate останавливает путь до admission: capture требует generated sources либо zero-output observation с подписанной generator attestation. Qualified Linux host и подписанные pinned inputs недоступны. Локальные fixture/runtime artifacts не закрывают требование; сквозной путь до canonical HWIR, RTL и принятой publication не выполнен.

17.12.2026 прошла компиляция в памяти Roslyn Emit для 19 production-сборок Core, включая portable CLI. Точный охват и digest снимка приведены в [очереди проверок](../TEST_TODO.md). MSBuild, тесты и исполнение не подтверждены. R4-F20–23 остаются идентификаторами аудита вне реестра ARCH.

## R4-F13 · Bounded RAM variant cutover · 16.12.2026

RAM variant path now has an explicit analysis/materialization split. `HardwareMemoryStages.AnalyzeBoundedRamAsync` copies the primary and additional images and pins the source parameter list before dispatching frontend analysis. `IHardwareRamAnalysisFrontend` returns a `HardwareRamAnalysis`: bounded acyclic RAM can carry an already validated design, while cyclic RAM carries a deferred typed FSM plan. The legacy frontend fallback remains available and may materialize during analysis.

`HardwareVariantCompiler.CompileRamAsync` consumes that single analysis result without resolving or analyzing the source again. It dispatches the deferred FSM plan through `MaterializeFsmAsync`, or accepts the bounded legacy RAM validation, then routes both through `HardwareClockedCompilation`. The clocked validation/publication path retains the validated `transactionTiming` contract when FSM is selected. This RAM variant path is specialized; it does not establish general multi-architecture selection or make the straight-line `CompileVariantsAsync` engine cover RAM/FSM. CandidateOnly and the bounded admission limits still apply.

## Scalar architecture selection · fixed / temporal / FSM

The production CLI now selects a scalar architecture over the captured common semantic graph with `--architecture fixed|temporal|fsm`; `--architecture-unit <opcode>` is required for `temporal`. `fixed` remains the default. The non-fixed scalar branch uses `CompileScalarClockedVariantAsync` and the shared architecture selection contract to materialize the temporal or transaction-FSM candidate. This is a one-root selection slice: additional semantic roots continue through the fixed path and are not jointly selected or composed with the chosen root.

The proof boundary is candidate generation and validated, pinned inputs. Results remain CandidateOnly; source-to-RTL equivalence, executable/runtime behavior, timing closure and multi-root compositional correctness have not been established. Temporal scalar selection is limited to the admitted operations and clocked profile. Cyclic multi-region RAM remains available only through its bounded FSM route; it is not selected among fixed/temporal/FSM by this scalar option.

## Production compilation record · 16.12.2026

Roslyn 5.9 in-memory Emit against net11.0 references succeeded on current production sources. Coverage was Contracts (10), HWIR (24), Backend.Circt (11), Frontend.Abstractions (2), Frontend.Roslyn (78), Orchestration (39), CLI (83), HardwareBridge.CSharpCapture (9), Studio Integration (76), and Studio ToolProviders (101). LibGit2Sharp HEAD observations were Core f61708481c48, Studio 3cbbb020571d, and HardwareBridge 5098433e8f79. Emit included working-tree edits.

The Roslyn check used in-memory project metadata for selected components and prebuilt Debug references for remaining dependencies. CLI default mode excluded CandidateCliWorkflow.cs, InventoryEvidenceValidator.cs, and CapturedWordContext.cs. Studio excluded TestAccess.cs. An SDK build was not confirmed because starting the dotnet host failed with Win32Exception 8, insufficient memory. Tests and runtime execution were not performed.
## Bounded RAM transaction FSM · 16.12.2026

В Core добавлен ограниченный source-derived маршрут для stateful RAM-методов с циклом: `CSharpHlsCompileService` сохраняет RAM companion как единственный source selector и вызывает `HardwareMemoryStages.ExtractBoundedRamAsync`; `RoslynBoundedRamMaterializer` при обнаружении циклического CFG и Memory SSA направляет метод в `TransactionFsmBir` и `TransactionFsmMaterializer`. BIR проверяет bounded CFG, ограниченный `for`-цикл, индукцию и Memory SSA; материалizer разворачивает multi-region control/data в регистровый FSM с отдельным persistent byte bank на регион, локальным и operand state, conditional store и join с сохранением состояния неактивных ветвей. RAM companion закрепляет образы по ordinal и требует `memoryAliasing: disjoint` при `additionalImages`. Типизированный Core API также требует явного допуска независимых областей. Контракт завершения различает границу `MaximumEdges` (консервативный максимум enabled edges) и фактическое событие завершения через `out_valid`; это не точная latency и не полный timing model. HWIR проходит fail-closed validation, включая `TransactionFsmValidator`; managed clocked SystemVerilog emitter принимает профиль. CLI provenance различает `circuitweave.csharp-hls-ram-transaction-fsm-candidate/v1`. Публикация остаётся CandidateOnly; механизм не доказывает runtime-поведение или эквивалентность.

Проверки, сборка и package closure для этого среза ожидают отдельной верификации; текущая запись фиксирует наличие кода и штатного пути, не успешное исполнение.

Текущие production-исходники Core, включая Transaction FSM и CLI, прошли Roslyn Emit в памяти в сеансе `68008`. Охват и входной digest записаны в [TEST_TODO](../TEST_TODO.md#dev-12a--циклический-bir-и-transaction-fsm). Проверка исполнения и полной SDK-сборки остаётся открытой.

## Bounded transaction timing contract · R4-F18 · 16.12.2026

Стандартный `CompilationResult/v1` передаёт для bounded transaction FSM типизированный `transactionTiming`. Его консервативные minimum/maximum enabled rising-edge bounds считают и запуск, и завершение; это границы, а не заявленная точная latency. Запуск происходит автоматически на enabled edge в idle. `out_valid` регистрируется при завершении и удерживается при stall; reset имеет приоритет. Фиксированный II не заявляется. Для совместимости сохранено legacy HWIR-представление. Общая модель variable latency для произвольных FSM и функциональных блоков остаётся открытой; runtime-поведение и эквивалентность не доказаны.

## DEV-12A: несколько RAM-регионов в bounded transaction FSM · 16.12.2026

RAM companion теперь может задавать отдельный bounded initial image для каждого byte-array formal по его ordinal. Для циклического source-derived маршрута принимаются 1–4 региона с изображениями power-of-two размера 2–16 байт; decoder закрепляет ordinals и SHA-256 изображений. `RoslynBoundedRamMaterializer` строит Memory SSA отдельно для каждого formal на одном и том же CFG, а `TransactionFsmBir` сверяет per-region версии, guarded effects и join/loop-header phi с фактическими predecessor exit versions. `TransactionFsmMaterializer` создаёт отдельный bank на регион: guarded store меняет только состояние выбранного formal, а условно неисполняемая ветвь сохраняет состояние через phase-controlled join. RAM companion и типизированный Core API допускают дополнительные образы только при явно объявленной независимости областей. Эквивалентность для вызовов с общей CLR-ссылкой остаётся открытой.

Область остаётся ограниченной поддерживаемой формой `for`-цикла, multi-region bounded CFG и лимитами транзакционного FSM; это не общее исполнение циклов. Требуют дальнейшей работы явный disjoint admission contract, общая alias/storage-domain модель и общий variable timing model для произвольных FSM и многотактовых блоков. Multi-region runtime verification, полная SDK-сборка и package closure ещё не выполнены. Кандидат остаётся CandidateOnly.

## UIv2 accepted variants and schedule projection · 16.12.2026

Studio working sources at revision 82d666d1cec1111f5d2ca80802757e2ec0a86d25 read accepted scheduled designs in ProjectOverviewPage through DesignCatalog. CSharpHlsScheduledPublication projects Core fixed-schedule timing, initiation interval, certified assignments and start cycles, explicit null assignments, retained resource capacity, and issue interval. The import dialog keeps last completed stage distinct from current status and derives null-certificate constraints from the chosen retained schedule for resume. These are source-level findings. Production UI build, Host execution, and runtime behavior remain unconfirmed. Catalog saved variant discovery beyond accepted designs, project pin lifecycle, and complete conditional logical-to-physical/FU lineage remain open.
## Studio UIv2 stages and persistent schedule workflow · 16.12.2026

At Studio revision 244a832ef90dc56524cea6db3eb94d3a808c9148, UIv2 routes capture and project stages through CSharpHlsBuildCoordinator to managed Host and Core --stop-after; successful observations return stage DAG and physical IDs. The UI exposes BIR, Architecture, Schedule, HWIR and RTL targets. It supports --schedule-store / --resume-schedule and separate --stage-store / --resume-stage. A Schedule result can be saved as .cw-schedule and reopened with exact request and null-certificate constraints to continue through Schedule, HWIR or RTL. Approval pins schedule entry bytes and stage key, verified by Core. Forwarding comparison is exposed where supported. Build could not start twice because Windows could not allocate process resources. No tests, host execution or persistence runtime checks were performed. Project retention pin replacement and Catalog saved-variant browsing remain disconnected. Full logical-to-physical operation/FU lineage is absent from producer payload. ADC still requires qualified Linux run with pinned signed generator observation inputs.

## Stateful temporal sharing · 16.12.2026

Core CLI `csharp-hls produce --result-format compilation-v1 --temporal-unit <opcode>` выбирает ограниченный temporal-вариант для того же закреплённого direct packed или explicit clocked перехода. `HardwareClockedCompilation` повторно проверяет исходный HWIR, упорядочивает операции по зависимостям, материализует захват входов и фазовую FSM с одним общим FU. На заключительном разрешённом фронте состояние и выходы обновляются совместно и выставляется `out_valid`. HWIR и опциональный managed RTL публикуются как CandidateOnly с закреплённым `temporal-allocation` и отдельной идентичностью сборки по digest HWIR. Исходный переход сохраняет прежний режим CLI.

Срез ограничен 2–16 операциями одного выбранного opcode и точного типа, одним общим enable и одной активной транзакцией. Статическая фазовая FSM не охватывает циклический CFG, RAM и функциональные блоки с многотактовой занятостью. Эквивалентность, исполнение RTL и физический timing отложены в TEST_TODO.

## Повторное открытие ранних стадий и Host publication · 16.12.2026

Новые scheduled checkpoints включают semantic projections и BIR, начиная с остановки Bir, и подготовленную Architecture с проблемой расписания, начиная с остановки Architecture. Resume проверяет текущие root bindings, снимок, toolchain и DAG, восстанавливает порядок и использует сохранённые результаты вместо Roslyn projection и Compose. Старые Schedule/HWIR/RTL записи читаются с восстановлением ранних стадий прежним путём. Host RunAsync допускает ResumeCheckpoint при StopAfter=null после нового approval и сверяет pinned constraints и опубликованный retained schedule до возврата CandidateOnly. Описание приведено в [COMPILER_DOMAIN](COMPILER_DOMAIN.md).

## Предыдущий срез compiler domain по ChatGPT_arh4_3 · 16.12.2026

В scheduled production chain `HardwareVariantCompiler` сохраняет checkpoints Schedule, HWIR и RTL через `CompilerStageStore`. `--resume-stage` принимает SHA-256 всего манифеста с payload. После повторного admission Core сверяет DAG, проверяет сертификат и повторно валидирует HWIR. Восстановление HWIR пропускает materializer. При смене pins RTL backend выполняется заново. Ошибка RTL сохраняет HWIR в типизированном результате и указывает адрес его checkpoint в CLI. До общего сохраняемого runtime-представления Semantic/BIR/Architecture остаётся повторное вычисление этих стадий.

Studio ToolProviders выбирает snapshot-addressed staging по умолчанию. Поддерживаются portable fallback для wrapped transition, ограничения envelope и явное отключение в runtime profile. Изолированный stage run с EnableStageCheckpoints принимает и выдаёт проверенные checkpoints. Host resume ограничен Schedule, HWIR и RTL в stage-only вызовах. В HardwareBridge ReplaceProjectPin атомарно заменяет закрепление только при совпадении старой пары и действующей новой аренде.

## Compiler domain после предыдущего аудита · 16.12.2026

Вход C# HLS проходит через `CSharpHlsProducerHost` → `CSharpHlsProduceCommand` → `CSharpHlsCompileService` → `HardwareCompiler`. Общая точка в Orchestration получает закреплённые request и snapshot, frontend, scheduler и emitter. CLI сохраняет проверку transport, выбор профиля, извлечение packed и explicit-clocked, а также подготовку публикации. Scalar, RAM, packed и explicit-clocked получают `CompilationResult<TProfile>` до публикации. `CompilerPublication<T>.CommitAsync` сообщает об успешной публикации только после возврата атомарного publisher. Отказ emitter, отмена и отказ публикации различаются. До commit отмена вычислительных стадий распространяется стандартным CancellationToken. Кандидат сам по себе не имеет независимого подтверждения.

Для scheduled `AnalyzeAsync` создаёт один семантический граф. `Variants` передаёт его в `HardwareVariantCompiler`. При переключении forwarding ключ Schedule опирается на BIR, задачу, target и назначения. HWIR зависит одновременно от Architecture и Schedule. Кэш графа хранит последнюю композицию и до четырёх HWIR без RTL суммарно до 16 МиБ. Повторное открытие сохраняет валидацию, текущий emitter вызывается заново. Вне процесса реализовано [сохранение расписания](COMPILER_DOMAIN.md), подготовка BIR повторяется.

HardwareBridge отделяет project pins от часовых leases. Первый pin переводит ledger на v2, старые writers отказываются от этой версии. Сегментированный запрос проверяется по исходному SHA-256 и точным границам snapshot, без сборки общего byte array в Core. Studio Host пока сохраняет portable transport. Отдельный общий сервис защиты от отката каталога, свободное возобновление с любой стадии, общий stateful/циклический synthesis и выбор реализации по каталогу target остаются открытыми.

## Clocked-кандидат и выходы RAM CFG · 16.12.2026

- Scheduled production chain проходит через CLI `AnalyzeAsync` и `HardwareVariantCompiler.CompileAsync`, подготавливает общий граф, затем использует retained scheduling или CIRCT, `FixedPipelinePlan.Build/Emit`, `HardwareClockedCompilation` и `PublishTransitionAsync`. Последняя composed problem повторно используется для графа. Scalar primary и secondary обрабатываются `HardwareFrontendStages.CompileAsync`. Prepared publication типизирована как `CompilationResult<TProfile>`, CLI отображает её outcome в exit code. Scheduled lineage с HWIR node origins передаётся в Catalog. Integration reader напрямую потребляет поля v1.
- HardwareBridge capture использует opt-in durable ledger `CoreHlsCaptureEngineV1(directory, authorityKey, create)`, leases сроком в один час, сохранённые capture blobs, `Reopen(snapshot, capture, context)` для создания нового run без binding и `CollectUnleasedCaptures`. Ledger пока не защищает доверенную директорию от rollback и не управляет lifecycle сервиса автоматически.
- `CSharpHlsProducerHost.PrepareAsync` / `RunAsync` теперь запрашивают result v1 и для direct packed, RAM и explicit clocked, проверяя managed inventory, index и provenance. Результат остаётся CandidateOnly, Host admission не присваивается.
- Studio ToolProviders Host для managed profiles требует `CompilationResult/v1` вместо legacy fallback. Этот admission не завершает UI handoff и независимую verification: это отдельные gates.
- `RunStageAsync` подключён через `--stop-after` для bir/architecture/schedule/hwir/rtl; `--compare-forwarding` сравнивает оба режима на retained HWIR/RTL. `CompileVariantsAsync` использует общий graph с отдельными invocations. Snapshot transport разделён на `ExportSnapshotAddressed` и Core `--snapshot-input` с полным request pin. Host пока использует portable export.

- В Core вызовы packed, explicit clocked, RAM и fixed pipeline проходят через HardwareClockedCompilation. Стадия закрепляет canonical HWIR до передачи в scheduler, повторно валидирует снимок и по запросу вызывает managed emitter. ClockedCandidate хранит приватные байты с SHA-256 и восстанавливает порядок портов и узлов при открытии. PublishTransitionAsync получает готовый кандидат. Контекст публикации и перевод отказов в CLI остаются в Compile Service.
- Композиция scheduled roots, сопоставление входов, выходов и reset и вызов ScheduleProblemBuilder перенесены в HardwareSchedulingStages. FixedPipelinePlan объединяет эквивалентные чистые операции одного назначенного цикла; последующие physical operations используют общий `PhysicalNode` представителя. При недостаточной capacity `ConditionalUnitAllocation` до scheduler переносит допустимые операции из приватных ветвей одного `Select` на общий FU, добавляя реальные 1/2 input mux и перестраивая физическую задачу до вызова solver. Преобразование локально и не подтверждает runtime или temporal sharing между циклами.
- RoslynBoundedRamMaterializer использует CFG из AnalyzeResolvedMemory для двух выходов после guarded write. Поддержан `OldData` шаблон: guarded local init из hold-параметра, conditional load, guarded write и return local. MemoryEffects projection общая для interpreter и materializer; projector допускает до 16 disjoint targets, тогда как исходная bounded RAM realization остаётся 1R/1W. Memory SSA анализирует bounded reducible CFG с back edges, merge/loop-header phis и ограниченным dataflow reaching effects. Для guarded NewData load materializer сохраняет phi с точными store/bypass версиями. Это статический CFG/Memory SSA анализ и bounded materialization slice, а не runtime execution или синтез циклической stateful программы. Также поддержан `OldData` hold-init/conditional-load/guarded-write/return-local шаблон; широкие effects и общая transaction semantics остаются открыты.

## Production-интеграция

- CompilePipeline использует CSharpHlsCompileService. Типизированные HardwareFrontendStages, HardwareMemoryStages и HardwareSchedulingStages в Orchestration вызываются из CLI. Отмена передаётся в frontend, scheduling и publication. RAM stage фиксирует initial image и parameter types до очереди scheduler.
- CompilationResult/v1 используется scalar и scheduled Host. Scheduled Integration consumer сверяет request, toolchain, manifest, inventory фактических артефактов, все roots и интерфейсы с design index/HWIR, timing и период с retained schedule. Scalar сохраняет строгие receipt/evidence gates.
- RAM frontend разрешает источник и Memory SSA, строит общий BIR с address/data/guard/hold и материализует те же проверенные эффекты в HWIR. Маски адреса материализуются существующими AND-узлами. Для полной маски сохраняется узкий вход, для разреженной — signed32.
- Общий BIR memory interpreter исполняет упорядоченные эффекты вместе со scalar вычислениями. Поддержаны OldData/NewData, guard-off hold, неизменяемые снимки и атомарный commit. Повторная активация использует возвращённый snapshot и новую версию. Приём snapshot проверяет logical targets, версию и геометрию.
- HardwareBridge закрепляет compiler inputs и переиспользует content graph между активными leases. Envelope и evidence остаются привязаны к каждому запуску. Учёт квоты выполняется до commit.
- Публикация проверяет identities и SHA артефактов до замены manifest. CandidateOnly и успешная структурная проверка не присваивают RTL независимую верификацию.

## Проверки
### R4-F22 · Отдельные checkpoints RAM/FSM

В opt-in CLI цепочке CompilerStageStore запись Semantic → Bir создаётся до HWIR. Отдельная Architecture запись фиксирует штатную стратегию 1R/1W RAM или Transaction FSM и адрес BIR. HWIR checkpoint привязан к Architecture. При открытии Core сверяет DAG и повторно валидирует сохранённый HWIR, сохраняя порядок объявления портов и узлов. Legacy BIR по-прежнему открывается. Host продолжает использовать BIR checkpoint, а остановки Architecture и Hwir доступны через CLI. Несколько физических реализаций одного сохранённого stateful BIR отслеживаются в R4-F21.

Roslyn Emit на текущих исходниках без подмены прошёл для 260 production-файлов Core. Contracts 10, HWIR 24, Backend.Circt 11, Frontend.Abstractions 3, Frontend.Roslyn 86, Orchestration 43, CLI 83. Использованы net11.0 reference assemblies, ссылки в памяти между проверенными проектами и локальные Debug dependencies остальных проектов. CLI fixture-mode исключён. Тесты, SDK build и исполнение не включались.


### Host RAM/FSM resume и обновление аудита · 17.12.2026

ToolProviders сохраняет memory BIR через RunStageAsync и возобновляет публикацию через RunAsync с новым approval. Host сверяет SHA-256 записи и DAG с отчётом Core, а Integration проверяет ожидаемый checkpoint в provenance RAM/FSM. Результат CandidateOnly. Stage-only preview отклоняется в RunAsync независимо от resume. R4-F22, R4-F20/21/23 и оставшиеся workflow-задачи внесены в TODO.

Roslyn Emit текущих исходников без подмены прошёл для Core (259 файлов: Contracts 10, HWIR 24, Backend.Circt 11, Frontend.Abstractions 3, Frontend.Roslyn 85, Orchestration 43, CLI 83) и Studio Integration 77, ToolProviders 101. HEAD по LibGit2Sharp после проверки: Core 416f227ef31c, Studio 9b242c4433f3. В выборку вошли рабочие правки, использованы net11.0 reference assemblies и локальные Debug assemblies остальных зависимостей. SDK-сборка и execution в этом срезе не проверялись. Тестовые и UIv2 проекты исключены.

### Persistent typed BIR RAM/FSM · 17.12.2026

Roslyn Emit текущих production files без подмены прошёл для 258 файлов Core при HEAD 355a762a3d94 и изменениях рабочего дерева: Contracts 10, HWIR 24, Backend.Circt 11, Frontend.Abstractions 3, Frontend.Roslyn 85, Orchestration 42, CLI 83. Использованы reference assemblies net11.0, текущие in-memory references проверенных проектов и локальные Debug references других зависимостей. CLI fixture-mode и тестовые исходники исключены.

Проверенный срез подключает typed BehavioralFunctionBoundary прямого RAM и Transaction FSM к существующему CompilerStageStore, сохраняет SHA-addressed Semantic → Bir и восстанавливает HWIR из BIR при --resume-stage. Проверка межпроцессного исполнения и совпадения результата для конкретных production-входов остаётся в TEST_TODO.

### R4-F15/F18 · Контракт завершения до Host

Для одобренного bounded-RAM входа Core может вернуть Transaction FSM в CandidateOnly. Нижняя граница берётся из структурного пути FSM, верхняя — из допуска исходного цикла. Core передаёт обе границы в enabled rising edges, автоматический запуск из idle, зарегистрированный out_valid и удержание при stall с приоритетом reset. Host сверяет закреплённый RAM companion и canonical HWIR, включая профиль, clock, границу и порты. Integration проверяет совпадение stdout и provenance и возвращает типизированный TransactionCompletion. LatencyCycles для FSM остаётся пустым.

Roslyn Emit текущих Studio Integration (76 файлов) и ToolProviders (101 файл) прошёл без ошибок, с актуальной Integration в памяти и локальными Debug assemblies остальных зависимостей. После подключения TransactionFsmMaterializer к BehavioralFunctionBoundary Roslyn Emit на текущих исходниках без подмены прошёл в Core (252 файла): Contracts 10, HWIR 24, Backend.Circt 11, Frontend.Abstractions 2, Frontend.Roslyn 81, Orchestration 41, CLI 83. Вместе со Studio проверено 429 production-файлов. Ссылки на остальные проекты брались из локальных Debug assemblies. Тестовые исходники и CLI fixture-mode исключены, execution и SDK build не подтверждены.

### arh4_4 · Core и Host на текущих исходниках

После согласования с владельцем RAM/FSM рабочие исходники без подмены прошли Roslyn Emit в памяти. Core (247 файлов): Contracts 10, HWIR 24, Backend.Circt 11, Frontend.Abstractions 2, Frontend.Roslyn 78, Orchestration 39 и CLI 83. Studio (177 файлов): Integration 76 и ToolProviders 101. HEAD при проверке по LibGit2Sharp: Core e39283ff025c, Studio 86cc75b5df54. Emit включал изменения рабочих файлов, в том числе typed disjoint admission для RAM и исправление Host guards для resume-to-publication. Использованы reference assemblies net11.0, актуальные ссылки между проверенными проектами в памяти и локальные Debug assemblies остальных зависимостей. Исключены три исходника CLI режима Bridge compatibility и Studio TestAccess.cs.

Запуск dotnet.exe завершился Win32Exception 8 на этапе создания процесса, до MSBuild. Результат относится к production-компиляции этих выборок. SDK-сборка, тесты и исполнение не подтверждены.

Для повторного открытия ранних стадий Roslyn Emit в памяти прошёл на текущих Core Contracts (10), HWIR (23), Backend.Circt (11), Frontend.Abstractions (2), Orchestration (39), Studio Integration (76) и ToolProviders (101). Полный проход по текущим рабочим файлам Frontend.Roslyn и CLI выявил ошибки параллельной ветви Transaction FSM/RAM, включая CS1513 в TransactionFsmMaterializer, CS1628 в TransactionFsmBir, CS0165 в RoslynMemoryAccessAnalysis и отсутствующую константу HwClockedProfiles.TransactionFsm. Затем CLI (83 файла) прошёл адресную компиляцию с локальной ссылкой Frontend.Roslyn и единственным замещённым исходником CSharpHlsProduceCommand.Transition.cs из `60fde452ac1a`, прочитанным через LibGit2Sharp в память. Проверка использовала net11.0 reference assemblies и production sources. Тесты и исполнение не запускались.

По аудиту arh4_3 выполнен Roslyn Emit в памяти для Core Contracts (10), HWIR (23), Backend.Circt (11), Frontend.Abstractions (2), Frontend.Roslyn (76), Orchestration (36), CLI (83), HardwareBridge.CSharpCapture (9), Studio Integration (76) и ToolProviders (101). Использованы net11.0 reference assemblies, локальные зависимости и актуальные in-memory references между указанными выборками. Исключены CLI fixture-mode sources и Studio TestAccess. Ревизии HEAD на момент сверки по LibGit2Sharp — Core `60fde452ac1a`, Studio `dab2862b19b5`, HybridCPU Compilers `c3ef549ac1b2`. Emit выполнялся по рабочим файлам. SDK build, запуск сборок и проверка исполнения остались вне этой проверки.

16.12.2026 · Compiler domain. Roslyn 5.9.0.0 Emit в MemoryStream завершён без ошибок на семи выборках production-кода. Core Frontend.Abstractions (2 файла), Frontend.Roslyn (76), Orchestration (33), CLI (83), HardwareBridge.CSharpCapture (9 явных Compile Include), Studio Integration (76) и ToolProviders (100). Ориентиры HEAD после Emit по LibGit2Sharp — Core `45b715eb51e2`, Studio `993789e4bf9d`, HybridCPU Compilers `c3ef549ac1b2`. Компилировались рабочие файлы при параллельных изменениях. Не заявляется воспроизводимая сборка этих коммитов.

Использованы reference assemblies net11.0 из 11.0.1, локальные Debug-зависимости и in-memory metadata, включая актуальную Integration для ToolProviders. В CLI исключены CandidateCliWorkflow.cs, InventoryEvidenceValidator.cs, CapturedWordContext.cs. В Studio исключён TestAccess.cs. Без SDK build, запуска полученных сборок, тестовых проектов, тестовых исходников и runtime-проверок. Остальные записи раздела относятся к другим проходам.

Выборочная компиляция Roslyn в памяти прошла для Core Contracts, HWIR, Frontend.Abstractions, Backend.Circt, Orchestration, Roslyn frontend, CLI и трёх Core test hosts. После выделения scheduling stage компилировались 2 файла Frontend.Abstractions и 24 файла Orchestration. HardwareBridge Capture и четыре contract test файла также прошли выборочную компиляцию.

Type compilation Studio ToolProviders (102 исходника) и Integration (78) прошла в памяти.

Адресная CheckSourceDerivedMemoryExecution прошла в изолированном collectible ALC. Проверены source-derived BIR/HWIR, OldData/NewData при mask 5, guards и hold, атомарный commit, повторная активация и отказ malformed snapshot без частичного результата. Подробные границы приведены в очереди проверок.

Полная SDK-сборка, выполнение остальных test hosts, runtime Studio и квалифицированный Linux Actual8080 ADC остаются неподтверждёнными.

## Открытые задачи

- Расширить общий сервис и `CompilationResult/v1` на остальные профили и подтвердить scalar admission; завершить отдельные UI handoff и independent verification gates.
- P0 Architecture Synthesis Engine: один stateful semantic graph как основа нескольких различных реализаций; развивать согласованно Logical Storage Graph, Memory SSA/control, functional units, scheduling/allocation и materialization. Текущий HardwareVariantCompiler остаётся ограниченным straight-line/fixed-pipeline маршрутом; hardware hierarchy и циклическая stateful семантика не заявляются как готовые.
- Более широкие memory effects, alias и межпроцедурные эффекты, executable loop-carried state/Memory SSA и FSM. Общая MemoryEffects projection и анализ ограниченного reducible CFG с back edges/phis уже есть; развивать общий graph/projector и runtime/materialization, различая logical targets и физические порты (исходная RAM реализация 1R/1W).
- Functional Unit Model, общее физическое temporal resource sharing и constraints Host до scheduler. CSE с `PhysicalNode` и условное объединение допустимых приватных Select-ветвей в один FU с input mux уже подключены; последнее перестраивает ScheduleProblem до solver, но не является runtime или межцикловым temporal sharing.
- Доверенная anti-rollback защита ledger directory, автоматический lifecycle authority, Compilation DAG и полноценная stage invalidation.
- Штатное подписанное наблюдение генераторов Actual8080 на квалифицированном Linux с закреплёнными входами, затем HWIR, RTL и принятие публикации UIv2.



## Studio saved architecture variants and profile limits · 17.12.2026

UIv2 currently discovers same-profile scheduled variants by shared Core snapshot, root, SemanticId and BirId. ProjectId is derived from request identity and intentionally differs across requests, so it is not used to group them. ArchitectureId, schedule digest and HWIR digest distinguish candidates. Switching reopens through normal workspace admission and compares the requested design, architecture, schedule and pinned HWIR before commit. Recent publication paths alone do not establish trusted scheduled request context. This is source-level integration; no Studio build or runtime was performed.

The grouping is profile-specific. The list reports latency and II deltas against the active variant, while related-assembly identity and cross-profile comparisons remain open. Host publication/stage API crossover is fail-closed. Both Studio import routes now pass a selected .cw-stage checkpoint through one-use approval to the publication API. Integration checks the original constraints and produced retained schedule separately, then uses the retained schedule for Catalog and reopen. This is source integration; Windows resource exhaustion blocked build confirmation and runtime checks remain queued.

## upd6 · R4-F28/29/31/33 · 17.12.2026

- **R4-F28:** штатный CLI допускает `temporal`/`fsm` stage-only RAM только при паре `--stop-after` и `--stage-store`; temporal selection запрещает несовместимые legacy temporal/schedule flags. Полный publication по-прежнему требует `compilation-v1`.
- **R4-F29:** cyclic Architecture checkpoint v3 содержит `RamAllocationPlan` с фазами, банками, FU, исходными операциями, использованием, фазами исполнения, mux и consumers. Для старого cyclic Architecture checkpoint schema v2 с тем же BIR resume отказывает с требованием переоткрыть Bir и заново принять allocation. Dedicated cyclic v3 и temporal сохраняют общий Bir; прямой 1R/1W сохраняет Architecture v1. Старые cyclic dedicated v1 и temporal v2 требуют повторного выбора из BIR v2.
- **R4-F31:** `RamArchitectureMetrics` сверяет allocation с HWIR и фиксирует BIR/HWIR pins, physical operations, FU count, paired operand mux count и registers. Plan сохраняет связи original operation/result/phase/mux/consumers. Это structural lineage, без утверждений об area, timing или эквивалентности.
- **R4-F33:** CLI production publication требует `RamAllocationPlan`, matching metrics и `RamControlBinding` для нового cyclic BIR; failures fail closed. Публикация cyclic RAM без полного witness отклоняется.

Ограничения: один opcode, bounded cyclic RAM/FSM и текущие классы allocations. Свидетельства описывают связь BIR с candidate HWIR/control topology, не подтверждают execution, termination либо RTL equivalence. Пакеты остаются открытыми.
- **§17.** Для clocked и scheduled пути `OpenPartialHwir` проверяет отдельный HWIR при BackendFailed. CLI сообщает digest и publication=NotRun, в том числе при сравнении forwarding. Изолированный non-clocked backend вне этого среза.
- **Компиляция.** Roslyn Emit 19 production-сборок Core, сеанс 39673. Точный охват и digest записаны в TEST_TODO. Исполнение не проверялось.


## upd6 §34 · Совместное выделение ADD и MUL

CLI принимает `--architecture temporal --architecture-unit add,mul` для cyclic RAM/FSM. Architecture v3 сохраняет общий BIR pin и opcode каждой физической FU в комбинированном плане. HWIR lowering и publication проверяют привязки. `ram-allocation.json` сохраняет операции, фазы, mux и потребителей по каждой FU. Одиночный opcode сохраняет прежнее представление. Текущий алгоритм обрабатывает ADD перед MUL, проверяет зависимости всего выбранного набора и отказывает, если не нашёл независимую пару для каждого opcode. Проверки исполнения записаны в TEST_TODO.

## upd6 §34 · MUL с частичными произведениями

Для cyclic RAM `--architecture temporal --architecture-unit mul3` сохраняет в Architecture v3 timing FU 3/3/4 и исходный BIR. HWIR использует один общий множитель на группу, регистры операндов и частичного результата, две фазы произведения и исходную фазу commit. Lineage связывает физические фазы и регистр результата с SSA use. Поддержаны wrapping 32/64-битные операции. Выбор независимых групп и транзакции без перекрытия сохраняются.

Roslyn Emit, сеанс 48246, выпустил 19 production-сборок Core и portable CLI по 444 входным файлам с SHA-256 `19b4eb9c4c2d7831d77074398db6cc01ad6f90cf93bc4754731892eeaeec13b8`. Компиляция в памяти, без MSBuild, тестов и исполнения. Сценарии проверки записаны в TEST_TODO.

## upd7 · R4-F34 и R4-F36

Для mul3 общий RamArchitectureMetrics проверяет operand steering по исходному типу, восстановленному из выходного регистра. MatchesPlan сверяет этот тип с Architecture, проверяет unsigned datapath, обе половины множителя, маску, сдвиги, сумму, удержание и фазы регистров. Проверка включена в HardwareVariantCompiler, PersistentHardwareMemoryStages и CLI publication. Область этого среза — структурная проверка существующего split MUL 32/64. Независимая сверка исполнения и сопоставление каждого logical SSA operand с конкретным входным проводом остаются в работе.

## upd8 · R4-F35 · Физические фазы reference execution

CompileRamAsync связывает исходное логическое состояние и проверенный allocation с RamExecutionState для fresh и retained cyclic кандидатов. На физическом commit оболочка делегирует шаг существующему BIR interpreter. На подготовительных фазах mul3 сохраняется логический snapshot. Счётчик физических фронтов учитывает stall, reset и повторный запуск из idle. CLI включает executionMap v1 с физическими фазами в закреплённый ram-allocation.json. Независимое сравнение HWIR/RTL и промежуточных значений остаётся в TEST_TODO.

### 17.12.2026 · AD-03/04/05/07 · ограниченный RAM FSM
SDK поддерживает переданные non-null sealed receivers с явным StorageId и начальными полями int/byte. Равные идентичности разделяют состояние. Изменения полей переносятся SSA и фиксируются при завершении. Проверен один локальный kernel с Update, двумя раздельными банками, signed int результатом и пятью CandidateOnly реализациями на каждую из двух конфигураций объектов. SDK discovery проверен на заданных корнях. Сведения о прогоне в TEST_TODO. Независимая RTL equivalence и интеграция внешних consumers не подтверждены.

### 17.12.2026 · пауза после компиляции production-кода
Локальный master при начале работ 35c00f24e523f115150931868b8441404ff544c0, при паузе 36e450c4d58a9512755d406014f0a41c205020c6. Чистота дерева не подтверждена. Коммиты агентом не создавались.
- AD-01/02, R4-F33.a. Cli/Program.cs:240 → Visualization.Publishing/StudioSnapshotPublisher.cs:52, PublishDemoAsync. Единственный SourceAdmission NotRun на обычном пути давал Blocked. Отдельная публикация фиксированного структурного preview ограничена CandidateOnly. Фактические bytes и atomic smoke в этом проходе не проверялись.
- AD-03, R4-F12/17/20. Frontend.Roslyn/Behavioral/TransactionLocalReceivers.cs:116 и TransactionBoundaryProjector.cs:177 обрабатывают вложенные void-вызовы на том же экземпляре с ограниченной глубиной. RamHwirTrace.cs:52 проверяет разрядность и фазы split MUL. R4-F35/36 остаются открыты для проверки.
- AD-04/05, R4-F21/25. Frontend.Abstractions/RamAllocationPlan.cs:142 и Orchestration/FixedPipelinePlan.cs:46 используют FunctionalUnitReservation. HardwareMemoryBir.cs:34, MemoryBirPersistence.cs:93, RamAllocationPlanner.cs:24 и HardwareCompiler.cs:90 связывают оценку ADD/MUL до lowering с независимым подсчётом HWIR для допущенных планов. Оценка не является PPA.
- AD-07, R4-F16/22/26. Orchestration/CompilerStageStore.cs:52 и PersistentHardwareMemoryStages.cs:45 индексируют связи BIR → Architecture → HWIR внутри автоматического запроса по корням HB. Явный BIR pin не запускает этот поиск. Первичный обход корней остаётся. Нужны измерения и проверка crash recovery.
- Для Studio/Host. Cli/Program.cs:16, Orchestration/RamCapacitySearch.cs:5, Cli/CSharpHlsCompileService.cs:469. Команда csharp-hls ram-capabilities выдаёт circuitweave.ram-exploration-capabilities/v1. Для --architecture ram-variants --stage-store <dir> --stop-after hwir --ram-operator-budget add2,mul1 ответ circuitweave.ram-budget-exploration/v1 содержит birCheckpointSha256, birSha256, achieved, infeasible с reasonCode, required, available, isLowerBound. Это stage-only. Публикация v5 отдельно. Consumer нового ответа не подтверждён. В HB и Studio найден request/v17, полная проверка байтов не выполнялась.
- PowerShell с TEMP и TMP внутри CORE/TempEnv, & ./TempEnv/r4-production-emit.ps1, exit 0. Roslyn Emit в памяти для Frontend.Abstractions, Frontend.Roslyn, Verification, Backend.Circt, Orchestration, Visualization.Publishing, Cli. Штатный MSBuild не подтверждён из-за ошибки запуска процесса Win32 8. Тесты, fresh Actual8080 ADC, RTL equivalence и PPA NotRun. Для ADC необходимы штатный HB executor и доверенные внешние pins. Нет нового Verified/Qualified или закрытия AD/DEV/ARCH/M.
- Продолжить с проверки целостности retained-плана перед ранним отказом по бюджету и переноса структурного Pareto из CSharpHlsOpenRamVariantsCommand в SDK. Общие зависимости, порты, overlap, Elastic и target DSE остаются открыты.
