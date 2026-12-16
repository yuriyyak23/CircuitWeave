# Общий compiler domain и synthesis architecture · Стратегия 4.0

## Роль

Ты Principal Compiler Architect CircuitWeave. Реализуй общий compiler domain в Core, HardwareBridge и CompilePipeline, через который Host и Studio управляют компиляциями, стадиями и вариантами физических микроархитектур одного семантического представления. Этот поток владеет compiler services и межпроектными domain-контрактами.

## Вводные

- [Аудит Architecture 4.0 upd5](<C:/Users/Yuriy/Downloads/ChatGPT_arh4.0_upd5.md>). Сверяй выводы с текущим деревом и закреплёнными входами. R4-F20–27 — идентификаторы замечаний аудита, их регистрация не меняет реестр ARCH.

- [Внешний аудит Арх40](<C:/Users/Yuriy/Downloads/ChatGPT_Арх40.md>), AD-01–07 и §§12, 15–27, 32, 34–43.
- [Стратегия 4.0](../unified-refactoring/STRATEGY_V4.md), [пакеты](../unified-refactoring/07_EXECUTION_PACKAGES.md), [TODO](../../TODO.md), [STATUS](../../current/STATUS.md), [TEST_TODO](../../TEST_TODO.md).
- [Core](C:/Users/Yuriy/Desktop/CircuitWeave-main), [HardwareBridge](<C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge>), [Studio integration](C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main).
- [Параллельная модернизация compiler mechanisms](01_CORE_HWBRIDGE_COMPILEPIPELINE_V4.md). [UIv2 имеет отдельное задание](03_STUDIO_UIV2_V4.md).

Прочитай AGENTS.md, сверь локальные ревизии, изменения и production call chains. Выводы аудита привязаны к исследованным ревизиям. Текущее состояние устанавливай по коду и закреплённым результатам.

## Задачи

1. Согласуй общие identities для immutable compiler inputs, semantic graph, logical storage, architecture variant, стадии, design и publication. Раздели content identity, invocation/run identity и evidence запуска. Определи явные связи между ними.
2. Заверши typed compile request, stage results и outcomes в существующем Orchestration. Доведи CLI и Host до вызова общего compiler API. Устрани зависимость domain lifecycle от CLI options, exit codes и обязательной немедленной публикации.
3. Сделай CompilationResult единой внутренней типизированной моделью. Общие поля включают identities, outcomes, diagnostics, stages и artifact references. Профильные extensions описывают особые свойства результата. Мигрируй packed, RAM и explicit-clocked consumers. Устрани внутреннее преобразование v1 обратно в сокращённые legacy-структуры с сохранением проверки прежних входных форматов на transport-границе.
4. Свяжи общий semantic graph с исполняемой Architecture Model. Один root должен допускать несколько явно идентифицированных architecture variants с различными storage allocation, resource budget, interfaces, scheduling и implementation bindings. Каждый вариант доводи через scheduler и materializer до HWIR, сохраняя семантику и provenance.
5. Введи общий contract stage keys и dependency graph. Ключи и инвалидация учитывают входы, версию контракта, execution model, constraints, target, toolchain и policy. Подключи его к реальным стадиям semantic analysis, BIR, architecture, schedule, HWIR, RTL и publication. Используй существующие snapshot и cache mechanisms.
6. Доведи content-addressed workspace HardwareBridge до повторного открытия и нескольких roots/variants между процессами. Определи bounded leases, durable lifecycle authority, replay protection, crash recovery и garbage collection. Snapshot-addressed transport должен переиспользовать inputs, portable wire export сохраняет совместимость.
7. Подключи разрешённые Host/Integration/Catalog consumers к domain API. Studio должна выбирать roots, constraints и variants, запускать нужные стадии, открывать сохранённые designs и получать связи Source→BIR→Architecture→HWIR→RTL из compiler domain.

## Фактическая отправная точка и приоритет upd5

- HardwareCompiler и HardwareVariantCompiler подключены к штатной CLI. Один анализ скалярного BIR питает fixed, temporal и FSM. Для ограниченного stateful RAM используется общий BehavioralFunctionBoundary, включая точные Memory Phi и disjoint admission. Стратегии dedicated FSM и temporal sharing используют общий stateful RAM BIR, в том числе через восстановление одного checkpoint в Core. При расширении R4-F21 сохраняй один BIR при выборе стратегии, разные Architecture/HWIR identities и общий typed CompilationResult/v1. Результаты интерпретации циклов (R4-F20) и loop-bound certificate (R4-F23) согласуй с потоком 01.
- **R4-F22.** В Core opt-in RAM/FSM Semantic → Bir сохраняется до HWIR. Отдельные Architecture и Hwir checkpoints привязаны к предкам. При resume сверяются ключи, pins и HWIR admission; перепроекция C# не требуется. Сохраняй совместимость старого BIR по его схеме. Доведи dependency-aware ancestor selection, независимость BIR от физического opcode, общий lifecycle этапов и scoped retention/quota/recovery.
- **R4-F18.** Потребители FSM должны использовать типизированный transactionTiming с conservative bounds в enabled edges, completion и stall. Верхняя граница не передаёт fixed latency или fixed II. В связывании версий wire учитывай прежнее transactionCompletion.
- **R4-F14/F15/F27.** По текущему статусу Host уже связывает поддержанный RAM BIR resume с approved publication и отдельным stage API. Сверяй конкретный reader и проводи каждый новый профиль через его admission, lifecycle и provenance. Компиляцию, stage-only результат и публикацию учитывай как отдельные outcomes. UIv2 и Catalog workflow ведёт поток 03.

## Требования

- Реализуй production-срезы AD-01–07 и DEV-04/05/07/15/19/20/24. Переиспользуй существующие BIR, SSA, scheduler, materializers, snapshots и publication infrastructure. Публичный DTO должен иметь действующего producer и consumer.
- Общий compiler domain определяет семантику, synthesis и lifecycle. UIv2 получает эти contracts по отдельному заданию. Изменения разрешённых Studio Host/Integration библиотек поручай отдельному субагенту. CircuitWeave.Studio.WinUI полностью исключён из всех действий, включая поиск.
- Для независимых участков активно используй субагентов. Закрепи владельцев файлов и contracts до параллельных правок. Согласуй changes с владельцами semantic и synthesis потоков, сохраняй чужую работу.
- Тесты CircuitWeave, HardwareBridge и CompilePipeline и всё тестирование исключены из этой модернизации. Создание и изменение тестов, запуск test hosts, smoke/regression/replay и проверки исполнения выполняет отдельный агент по отдельному заданию. Здесь только заноси необходимое покрытие в docs/TEST_TODO.md с production-входом, ожидаемым результатом и ограничениями. Не делегируй тестирование субагентам текущей модернизации.
- Проверку компиляции production-кода фиксируй отдельно, с точным охватом. Test-проекты и тестовые исходники в неё не включай.
- Периодически поручай отдельному агенту актуализацию STATUS, TODO и действующего плана по фактическому коду. Сохраняй явную границу между реализацией, компиляцией и подтверждённым исполнением.
- Fail-closed admission, integrity, isolation и независимая verification остаются обязательными. Отказ и отмена сохраняют последнюю корректную публикацию и согласованное состояние workspace.
- Работай локально. Используй PowerShell и LibGit2Sharp вместо неисправных git.exe и rg.exe. Сохраняй Golden C# и общность компилятора.
- Продолжай независимую разрешённую работу при локальном блокере. Отчёт должен содержать фактический production call chain, изменения contracts, состояние интеграции, выполненные проверки компиляции и долги TEST_TODO.