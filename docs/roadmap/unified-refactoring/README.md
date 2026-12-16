# Единый план рефакторинга

Выводы upd5 по Core и текущий статус R4-F20–23 приведены в [STATUS](../../current/STATUS.md). Ранний semantic checkpoint уже доступен для свежего циклического RAM/FSM. Отдельные этапы Architecture и HWIR, общий циклический интерпретатор и независимое доказательство завершения остаются открытыми.

Host теперь может получать diagnostic result v1 для direct packed, RAM и explicit clocked и проверяет managed inventory/index/provenance. Admission остаётся CandidateOnly. Общие стадии, сравнение forwarding и компиляция variants подключены к Host. Snapshot-addressed staging включён по умолчанию. Stage-only checkpoint export и resume доступны при EnableStageCheckpoints. Отдельными задачами остаются политика допуска и публикация через Host при resume.
Актуализировано 16.12.2026 по стратегии 4.0 и состоянию Core Compile Service. Действующий список задач ведётся в [TODO](../../TODO.md), фактическая интеграция в [STATUS](../../current/STATUS.md). Архив прошлых решений доступен [Текущее состояние](../../current/STATUS.md).

## Цель
P0 — сформировать Architecture Synthesis Engine: один неизменённый stateful C# semantic graph должен стать входом для различных физических архитектур с согласованными state, memory effects, scheduling, allocation и materialization. Сквозная цель продукта — штатная свежая компиляция такого метода с возвращаемым значением, nested object-state, helper calls и memory до canonical HWIR, RTL и принятой публикации UIv2.

## Граница реализации 16.12.2026

Общая композиция scheduled roots находится в Orchestration. FixedPipelinePlan объединяет эквивалентные чистые операции одного цикла и закрепляет за физическим представителем `PhysicalNode`. При недостаточной capacity `ConditionalUnitAllocation` перестраивает подходящие приватные ветви одного `Select` в общий FU с одним или двумя настоящими input mux до scheduler/solver. Это bounded fixed-II преобразование, не runtime либо temporal sharing между циклами. Variant compiler всё ещё ограничен straight-line/fixed-pipeline маршрутом без общей циклической stateful модели и hardware hierarchy. Для RAM, packed, explicit clocked и scheduled публикация принимает ClockedCandidate после валидации и опциональной эмиссии. Studio ToolProviders managed Host требует `CompilationResult/v1` без legacy fallback, но UI handoff и независимая verification остаются отдельными gates. Привязка исходных контрактов и адаптер публикации остаются частично в CLI. MemoryEffects projection общая для interpreter/materializer; projector допускает до 16 disjoint targets, при этом исходная RAM realization ограничена 1R/1W. Memory SSA строит bounded loop-header/merge phis на reducible CFG; RAM NewData materializer фиксирует точные store/bypass версии в phi. Это статический анализ и ограниченный materialization slice, не runtime исполнение циклов. Bounded `OldData` CFG сохраняет прежние BIR effects; общие executable state, циклы и transaction semantics ещё требуют развития.

Для bounded stateful переходов Core добавлен выбор direct или temporal при неизменном входном запросе. Temporal переиспользует один FU выбранного opcode по фазам и публикует HWIR и при запросе RTL с картой logical operation → issue phase → shared FU → slot. Это первая фазовая реализация транзакции из закреплённого перехода. Общий переход от cyclic BIR и Memory SSA к FSM остаётся открытым.

Stateful RAM маршрут Core синтезирует фазовую FSM для bounded поддерживаемой формы `for` из Roslyn CFG и per-region Memory SSA. Несколько byte-array formals получают отдельные bounded initial images и физические banks; guarded store обновляет выбранный регион, а conditional branches и joins сохраняют версии состояния неисполняемых ветвей. Companion требует `memoryAliasing: disjoint` вместе с `additionalImages`; общая модель алиасов и совместного storage остаётся открытой. Для bounded transaction FSM стандартный `CompilationResult/v1` несёт типизированный `transactionTiming`: conservative minimum/maximum enabled rising-edge bounds включают launch и completion, запуск автоматически происходит на enabled edge в idle, зарегистрированный `out_valid` удерживается при stall, reset имеет приоритет, fixed II не заявляется. Legacy HWIR representation сохраняется для совместимости. Эти bounds не являются точной latency. Общая variable timing model для произвольных FSM и многотактовых блоков, более общий cyclic CFG, многопортовая память и независимая проверка эквивалентности остаются открытыми; наличие bounded materializer не доказывает runtime поведение.

## Приоритет

### R4 follow-up

В Orchestration теперь есть общий typed `HardwareCompiler` domain. По аудиту `ChatGPT_arh4_3.md` добавлены checkpoints Schedule/HWIR/RTL с immutable DAG зависимостей и CLI resume по SHA-256 записи. Semantic/BIR/Architecture вычисляются повторно. Studio Host передаёт snapshot-addressed запрос в изолированный Core, поддерживает portable режим и опциональную выдачу checkpoint из guest. HardwareBridge умеет атомарно заменить project pin. Исполнение и восстановление после сбоя требуют отдельной проверки. Для schedule реализованы `--schedule-store` / `--resume-schedule` с SHA-addressed certificate, а R4-F02 разделяет schedule identity от forwarding architecture identity, чтобы schedule key оставался прежним при переключении forwarding. Реализованы segmented `ReadSnapshot` и `PinProject` / `UnpinProject` для retention. Это закрывает часть persistent workflow, но не общий сохраняемый DAG всех stage results и resume с произвольной стадии. Полноту artifact persistence, проверку retained certificate против всех scheduler inputs и поведение при процессном crash следует подтвердить адресными проверками.

Capture workspace теперь различает project retention pins и bounded leases. Проверить lifecycle, quota/expiry взаимодействие, crash recovery и anti-rollback authority. Architecture synthesis пока ограничен straight-line fixed-II моделью, без общей state/memory/control semantics, temporal resource sharing и target resource catalog. Эти ограничения остаются открытыми направлениями DEV-01/09/10/11/12/18/19/21/23.

[Стратегия 4.0 и решения AD-01–07](STRATEGY_V4.md) · [Рабочий промпт](EXECUTION_PROMPT.md) · [Очередь проверок](../../TEST_TODO.md)

1. P0 Architecture Synthesis Engine: объединить DEV-01/02/08/19, DEV-09/10/12/23 и DEV-10/11/13/21 вокруг общего stateful graph, memory/control effects и выбора физических реализаций; один graph должен поддержать несколько вариантов архитектуры. Существующие CSE одного цикла, Select-conditional FU allocation до scheduler и общий MemoryEffects projection/ограниченный reducible-CFG Memory SSA являются основой, не завершением этого результата.
2. Завершить DEV-04/05/24: распространить Unified CompilationResult на оставшиеся profile consumers, подтвердить scalar admission и закончить UI handoff и independent verification. Studio ToolProviders managed Host уже требует v1; согласовать Core service с Orchestration. Базовый CLI service уже выделен; его вызов на каждый запрос ожидает bounded request read, обе ветви pipeline, изоляцию и publication.
3. В рамках Engine реализовать общие версии/merge effects, Logical Storage Graph, executable cyclic CFG/FSM, Functional Unit Model и temporal resource sharing. Разделять logical memory targets и физические порты; исходная RAM realization ограничена 1R/1W. CSE одного цикла и условное объединение приватных Select-ветвей в один FU не подтверждают runtime или temporal sharing между циклами.
4. Развивать DEV-06/07/14–18/20/22 как content-addressed workspace, инкрементальные стадии, аппаратную иерархию и навигацию Source→BIR→HWIR→RTL.
5. Провести неизменённый Actual8080 ADC через подписанное наблюдение, общий pipeline, RTL и admission в UIv2.

## Ответственность
- [Core](03_CIRCUITWEAVE_CORE.md)
- [HardwareBridge](02_HARDWAREBRIDGE.md)
- [Studio](04_STUDIO.md)
- [Общие правила](01_POLICY.md)
- [Стратегические пакеты](07_EXECUTION_PACKAGES.md)
- [Карта production-входов](05_TRACEABILITY.md)
- [Профили и статусы](08_SEMANTIC_SLICES.md)
- [Согласование UIv2](09_UIV2_V2_CROSSWALK.md)

Исторические аудиты и журналы доступны через [Текущее состояние](../../current/STATUS.md). Старые распределения усилий, номера циклов и количества проверок исключены из текущего плана.
# Остаточный объём

Общий scheduled маршрут и opt-in durable capture workspace подключены частично. Остаётся миграция профильных Host consumers на полный общий result contract, общий semantic graph для произвольных roots и architecture variants, повторное использование графа и cache по stage keys, а также rollback-защита доверенного workspace ledger. Эти возможности требуют production-интеграции и последующей runtime-проверки.
