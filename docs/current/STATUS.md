# Текущее состояние CircuitWeave

Действующие задачи приведены в [TODO](../TODO.md), критерии завершения — в [пакетах Стратегии 4.0](../roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md), проверки — в [TEST_TODO](../TEST_TODO.md).

## Clocked-кандидат и выходы RAM CFG · 16.12.2026

- Scheduled production chain проходит через CLI `AnalyzeAsync` и `HardwareVariantCompiler.CompileAsync`, подготавливает общий граф, затем использует retained scheduling или CIRCT, `FixedPipelinePlan.Build/Emit`, `HardwareClockedCompilation` и `PublishTransitionAsync`. Последняя composed problem повторно используется для графа. Scalar primary и secondary обрабатываются `HardwareFrontendStages.CompileAsync`. Prepared publication типизирована как `CompilationResult<TProfile>`, CLI отображает её outcome в exit code. Scheduled lineage с HWIR node origins передаётся в Catalog. Integration reader напрямую потребляет поля v1.
- HardwareBridge capture использует opt-in durable ledger `CoreHlsCaptureEngineV1(directory, authorityKey, create)`, leases сроком в один час, сохранённые capture blobs, `Reopen(snapshot, capture, context)` для создания нового run без binding и `CollectUnleasedCaptures`. Ledger пока не защищает доверенную директорию от rollback и не управляет lifecycle сервиса автоматически.
- `CSharpHlsProducerHost.PrepareAsync` / `RunAsync` теперь запрашивают result v1 и для direct packed, RAM и explicit clocked, проверяя managed inventory, index и provenance. Результат остаётся CandidateOnly, Host admission не присваивается.
- Studio ToolProviders Host для managed profiles требует `CompilationResult/v1` вместо legacy fallback. Этот admission не завершает UI handoff и независимую verification: это отдельные gates.
- `RunStageAsync` подключён через `--stop-after` для bir/architecture/schedule/hwir/rtl; `--compare-forwarding` сравнивает оба режима на retained HWIR/RTL. `CompileVariantsAsync` использует общий graph с отдельными invocations. Snapshot transport разделён на `ExportSnapshotAddressed` и Core `--snapshot-input` с полным request pin. Host пока использует portable export.

- В Core вызовы packed, explicit clocked, RAM и fixed pipeline проходят через HardwareClockedCompilation. Стадия закрепляет canonical HWIR до передачи в scheduler, повторно валидирует снимок и по запросу вызывает managed emitter. ClockedCandidate хранит приватные байты с SHA-256 и восстанавливает порядок портов и узлов при открытии. PublishTransitionAsync получает готовый кандидат. Контекст публикации и перевод отказов в CLI остаются в Compile Service.
- Композиция scheduled roots, сопоставление входов, выходов и reset и вызов ScheduleProblemBuilder перенесены в HardwareSchedulingStages. FixedPipelinePlan объединяет эквивалентные чистые операции одного назначенного цикла; последующие physical operations используют общий `PhysicalNode` представителя. Это уже подключённый CSE в пределах цикла, но он сохраняет dedicated resources и II=1 и не выполняет temporal resource sharing.
- RoslynBoundedRamMaterializer использует CFG из AnalyzeResolvedMemory для двух выходов после guarded write. Поддержан `OldData` шаблон: guarded local init из hold-параметра, conditional load, guarded write и return local. MemoryEffects projection общая для interpreter и materializer; projector допускает до 16 disjoint targets, тогда как исходная bounded RAM realization по-прежнему ограничена одной read и одной write (1R/1W). Пути связываются с прежними effects, масками и Memory SSA. Широкие эффекты, несколько логических регионов, циклы и общая transaction semantics не покрыты.

## Production-интеграция

- CompilePipeline использует CSharpHlsCompileService. Типизированные HardwareFrontendStages, HardwareMemoryStages и HardwareSchedulingStages в Orchestration вызываются из CLI. Отмена передаётся в frontend, scheduling и publication. RAM stage фиксирует initial image и parameter types до очереди scheduler.
- CompilationResult/v1 используется scalar и scheduled Host. Scheduled Integration consumer сверяет request, toolchain, manifest, inventory фактических артефактов, все roots и интерфейсы с design index/HWIR, timing и период с retained schedule. Scalar сохраняет строгие receipt/evidence gates.
- RAM frontend разрешает источник и Memory SSA, строит общий BIR с address/data/guard/hold и материализует те же проверенные эффекты в HWIR. Маски адреса материализуются существующими AND-узлами. Для полной маски сохраняется узкий вход, для разреженной — signed32.
- Общий BIR memory interpreter исполняет упорядоченные эффекты вместе со scalar вычислениями. Поддержаны OldData/NewData, guard-off hold, неизменяемые снимки и атомарный commit. Повторная активация использует возвращённый snapshot и новую версию. Приём snapshot проверяет logical targets, версию и геометрию.
- HardwareBridge закрепляет compiler inputs и переиспользует content graph между активными leases. Envelope и evidence остаются привязаны к каждому запуску. Учёт квоты выполняется до commit.
- Публикация проверяет identities и SHA артефактов до замены manifest. CandidateOnly и успешная структурная проверка не присваивают RTL независимую верификацию.

## Проверки

Текущая выборочная in-memory Roslyn type compilation охватила Frontend.Abstractions (2), Frontend.Roslyn (76), Orchestration (30), CLI (83), HardwareBridge Capture (9) и выбранные Integration production files (76), без TestAccess. Это проверка компиляции перечисленных production sources, не SDK build, тесты или runtime.

Выборочная компиляция Roslyn в памяти прошла для Core Contracts, HWIR, Frontend.Abstractions, Backend.Circt, Orchestration, Roslyn frontend, CLI и трёх Core test hosts. После выделения scheduling stage компилировались 2 файла Frontend.Abstractions и 24 файла Orchestration. HardwareBridge Capture и четыре contract test файла также прошли выборочную компиляцию.

Type compilation Studio ToolProviders (102 исходника) и Integration (78) прошла в памяти.

Адресная CheckSourceDerivedMemoryExecution прошла в изолированном collectible ALC. Проверены source-derived BIR/HWIR, OldData/NewData при mask 5, guards и hold, атомарный commit, повторная активация и отказ malformed snapshot без частичного результата. Подробные границы приведены в очереди проверок.

Полная SDK-сборка, выполнение остальных test hosts, runtime Studio и квалифицированный Linux Actual8080 ADC остаются неподтверждёнными.

## Открытые задачи

- Расширить общий сервис и `CompilationResult/v1` на остальные профили и подтвердить scalar admission; завершить отдельные UI handoff и independent verification gates.
- P0 Architecture Synthesis Engine: один stateful semantic graph как основа нескольких различных реализаций; развивать согласованно Logical Storage Graph, Memory SSA/control, functional units, scheduling/allocation и materialization. Текущий HardwareVariantCompiler остаётся ограниченным straight-line/fixed-pipeline маршрутом; hardware hierarchy и циклическая stateful семантика не заявляются как готовые.
- Более широкие memory effects, alias и межпроцедурные эффекты, loop-carried CFG/Memory SSA и FSM. MemoryEffects projection уже общая; расширять общий graph/projector, сохраняя различие logical targets и физических портов (исходная RAM реализация 1R/1W).
- Functional Unit Model, физический temporal resource sharing и constraints Host до scheduler. CSE эквивалентных операций цикла и `PhysicalNode` уже подключены, но не закрывают sharing между циклами.
- Доверенная anti-rollback защита ledger directory, автоматический lifecycle authority, Compilation DAG и полноценная stage invalidation.
- Штатное подписанное наблюдение генераторов Actual8080 на квалифицированном Linux с закреплёнными входами, затем HWIR, RTL и принятие публикации UIv2.
