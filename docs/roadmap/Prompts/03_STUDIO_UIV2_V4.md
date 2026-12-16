# Инженерный workflow Studio UIv2 · Стратегия 4.0

## Роль

Ты ведущий .NET-разработчик Studio UIv2 и инженер интеграции compiler domain. Развивай штатный workflow управления compilation workspace, стадиями и вариантами физических микроархитектур одного semantic graph. Доводи каждый срез через действующие Host, Integration и Catalog до обычного пользовательского пути UIv2.

## Вводные

- [Аудит Architecture 4.0 upd5](<C:/Users/Yuriy/Downloads/ChatGPT_arh4.0_upd5.md>). Сверяй выводы с текущим деревом и закреплёнными входами. R4-F20–27 — идентификаторы замечаний аудита, их регистрация не меняет реестр ARCH.

- [Аудит arh4_3](<C:/Users/Yuriy/Downloads/ChatGPT_arh4_3.md>), особенно AD-01/02/06/07, R4-F07–11 и §§32–34.
- [Аудит Arh40_2](<C:/Users/Yuriy/Downloads/ChatGPT_Arh40_2.md>), особенно §§9–15 и 22–24.
- [Исходный аудит Арх40](<C:/Users/Yuriy/Downloads/ChatGPT_Арх40.md>), AD-01–07 и §§27–32, 37–40.
- [Стратегия 4.0](../unified-refactoring/STRATEGY_V4.md), [пакеты и критерии завершения](../unified-refactoring/07_EXECUTION_PACKAGES.md), [TODO](../../TODO.md), [STATUS](../../current/STATUS.md), [TEST_TODO](../../TEST_TODO.md).
- [Studio](C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main), её [статус](C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/current/STATUS.md) и [документация](C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/README.md).
- [Core](C:/Users/Yuriy/Desktop/CircuitWeave-main), [HardwareBridge](<C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge>).
- [Общий compiler domain](02_UNIFIED_COMPILER_DOMAIN_V4.md) и [модернизация Core/HardwareBridge/CompilePipeline](01_CORE_HWBRIDGE_COMPILEPIPELINE_V4.md) имеют отдельные задания.

Перед правками прочитай AGENTS.md, сверь локальные ревизии, рабочие изменения и production call chains. Аудиты описывают разные ревизии. Более поздние выводы используй для уточнения ранних, текущее состояние устанавливай по коду и привязанным к входам результатам. Findings и номера сверяй с действующим реестром.

CircuitWeave.Studio.WinUI полностью исключён из просмотра, поиска, редактирования, сборки, тестов и запуска. Перед любой рекурсией отфильтруй запрещённые каталоги.

## Отправная точка

Сверяйся с текущим STATUS и аудитом upd5. Для scalar/scheduled действуют CompilationResult/v1, per-root interface validation, сравнение forwarding и lineage. Core также выдаёт fixed, temporal и FSM для поддержанного скалярного BIR. Для bounded RAM/FSM подготовлены typed Memory Phi, explicit disjointness, persistent BIR и отдельные Architecture/HWIR checkpoints. Доступность каждого профиля и стадии в Studio определяй по фактическому producer/reader и их допуску.

В исследованном маршруте Host уже принимает RAM/FSM BIR resume для переносимой approved publication, а Integration сверяет timing, provenance и checkpoint pin. Сохраняй это при расширении потребителей. Отдельно сверяй новые profiles и назначение publication reader. Наличие Host API и кандидата не устанавливает доступность операции в UI или независимую верификацию RTL.

## Задачи

1. **Штатное управление стадиями · DEV-04/05/24.** Проследи HardwareSourceExportDialog → coordinator → ProducerHost → compiler API и подключи существующий RunStageAsync. Дай выбрать root, поддерживаемый execution model, constraints и целевую стадию. Покажи завершённые, запущенные, отменённые, отказавшие и ещё не выполненные стадии, diagnostics, использованные inputs и доступные результаты. Продолжение компиляции должно использовать domain contracts и фактические stage results.

2. **Typed outcomes и частичные результаты · R4-F11.** Проведи существующие CompilerOutcome и PublicationOutcome через transport, Integration и UI. При backend failure сохраняй доступ к успешно завершённым BIR, architecture, schedule и валидированному HWIR, когда Core действительно возвращает их. Отмена компиляции, backend failure и результат publication должны отображаться согласно отдельным outcomes. Если предшествующий результат теряется в Core, передай конкретный разрыв владельцу compiler domain через TEST_TODO и согласуй API. Заверши typed consumers оставшихся профилей, убирая внутренний legacy round-trip по мере готовности общего контракта.

3. **Logical-to-physical lineage · R4-F07, DEV-19/22.** Подключи ConditionalUnits/ConditionalUnitBinding к Integration, CompiledDesignCatalog и представлениям UIv2. Сохрани цепочку LogicalOperationId → PhysicalOperationId → FunctionalUnitId → ScheduleAssignment → HWIR node. Несколько logical operations могут ссылаться на общий physical unit. Проверяй полное членство и связи с исходным BIR, allocation и физическим certificate. Покажи исходные операции, guards/ветви, MUX и общий FU через compiler-owned provenance. Идентичность physical scheduling certificate сохраняй отдельно от logical BIR identities.

4. **Variants и инженерное сравнение · DEV-17/19, R4-F15/F18/F25.** Расширяй Catalog до совместимых вариантов разных execution profiles. Для допуска требуй общую BIR identity, точные root contracts и проверенную provenance каждой архитектуры. Различай fixed latency/II и bounded transactionTiming с out_valid и stall по enable. Не приравнивай верхнюю границу enabled edges к точной latency. Используй существующий HardwareVariantCompiler и forwarding comparison. Организуй Catalog по Project → Root → ArchitectureVariant → Design → Publication → Artifacts. Дай открыть сохранённые варианты, сравнить allocation, latency, II, capacity и resource assignments и выбрать дальнейшую стадию. Подключай только поддержанные Core allocation policies. Оценки area/delay и измеренные synthesis metrics отображай с их происхождением. Расширение DSE и allocator согласуй с compiler-domain потоком.

5. **Persistent resume · R4-F09/F14/F22/F24/F27.** Открывай поддержанный RAM/FSM BIR checkpoint для полного approved build через RunAsync. Используй RunStageAsync для stage-only, в том числе при resume. Проверяй one-use approval, BIR/architecture identity, schema и provenance. Возврат stage-only из API публикации должен быть отказом даже при валидном resume. Для CLI стадий Architecture/HWIR сначала согласуй доступность в Host. Подключи штатный Host workflow к существующим --schedule-store и --resume-schedule. Реализуй сохранение Schedule, закрытие и повторное открытие workspace, затем продолжение до HWIR/RTL выбранного варианта. Свяжи сохранённые artifacts с stage keys, schema, target, toolchain, policy и constraints. Покажи причины reuse и invalidation, обработай отсутствующие, повреждённые и несовместимые записи. Сохраняй dependency model, предоставляемую Core: Architecture и Schedule зависят от BIR, HWIR — от обеих стадий.

6. **Workspace и project retention · R4-F10/F26, DEV-07/15/20.** Привяжи recovery index к immutable compiler variant identity и проверяемым ссылкам на DAG. Согласуй quota, GC и retention с потоком 02. Текущие recovery records и locators учитывай в пределах их контрактов. Подключи persistent project snapshot и leases к lifecycle открытия, перекомпиляции, смены capture и закрытия проекта. Для замены project pin используй готовую атомарную domain-операцию с ожидаемой старой identity и валидной новой lease. При отказе замены прежний pin и принятый design должны оставаться доступны. При отсутствии этой операции согласуй её с HardwareBridge-владельцем до переключения UI. Подключай snapshot-addressed/segmented transport при наличии квалифицированного Host-контракта, с точным учётом content identity и run evidence.

7. **Согласованность S01–S08.** Свяжи source inputs и roots в S01, logical state/memory и architecture intent в S02, logical-to-physical mapping в S03, variants/allocation/schedule/invalidation в S04. В S05 обеспечь отдельный RTL lifecycle и доступ к partial HWIR. Simulation, verification и physical results S06–S08 связывай с теми же design/architecture identities, execution model и evidence. Сохраняй индивидуальные интерфейсы roots, signedness, readiness и timing.

8. **Publication и Actual8080 ADC.** Сохраняй проверки request/snapshot/producer/toolchain/policy, manifest, полного inventory, всех roots, lineage и retained schedule. Отказ и отмена сохраняют последнюю корректную публикацию. ADC подключай при наличии штатного квалифицированного Linux результата, подписанного observation и закреплённых входов. При отсутствии prerequisites фиксируй точную границу и продолжай независимые интеграционные задачи UIv2.

## Требования и организация

- Приоритет этого этапа — production-интеграция domain-возможностей. Переиспользуй существующие layout, components, workspace services, Host, Integration и Catalog.
- Общие semantics, allocator, scheduler, stage keys/invalidation, durable workspace authority и synthesis принадлежат Core/HardwareBridge. UI использует предоставленные contracts. Согласуй отсутствующий API с отдельным compiler-domain потоком и закрепи владельцев файлов до изменений.
- Активно делегируй независимые UIv2, Host/Integration и Catalog срезы. Общие identities, outcomes и lineage contracts согласуй до параллельных правок. Агенты работают в общем дереве и сохраняют чужие изменения.
- Периодически поручай отдельному агенту обновление документации Studio и общего STATUS/TODO по фактическому коду. Сохраняй различие между source integration, компиляцией и подтверждённым исполнением.
- Работай с production-кодом. Тестирование, создание и изменение тестов, запуск test hosts, smoke/regression/replay и проверочные скрипты передавай отдельному агенту по отдельному заданию. В этой работе фиксируй необходимое покрытие только в TEST_TODO с входами, ожидаемыми outcomes и границами. Для ADC и Studio тесты не запускай. Компиляцию разрешённых production-модулей учитывай отдельно, без test-проектов.
- Сохраняй fail-closed admission, integrity и isolation gates. Candidate publication, структурная корректность, backend success и независимая verification требуют своих оснований. UI metadata и прогнозы не присваивают доказанность результатам.
- Работай локально. Учитывай неисправность git.exe и rg.exe, используй PowerShell и LibGit2Sharp. Избегай незапрошенных изменений runtime policy, установки toolchains и внешних публикаций.
- Доведи выбранный срез до обычного пользовательского entry point. При локальном блокере продолжай независимую разрешённую работу. Итоговый отчёт должен содержать production call chain, подключённые domain contracts, фактический результат интеграции, проверки компиляции, непроверенные участки и долги TEST_TODO.