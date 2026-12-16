# Текущее состояние CircuitWeave

Действующие задачи приведены в [TODO](../TODO.md), критерии завершения — в [пакетах Стратегии 4.0](../roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md), проверки — в [TEST_TODO](../TEST_TODO.md).

## DEV-12A · Общий BehavioralFunctionBoundary для RAM FSM

Штатный RAM frontend проецирует допущенный исходный CFG в общий `BehavioralFunctionBoundary`. В блоках передаются типизированные инструкции, упорядоченные memory effects, scalar/capture phi и per-region Memory Phi с точной таблицей исходных версий. Материализатор выбирает вход scalar phi по ребру FSM и сверяет входные и выходные версии памяти по каждому предшественнику. Roslyn operations и symbols остаются на стороне source projection. HWIR timing, completion и fail-closed admission сохраняются в действующем bounded профиле.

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


