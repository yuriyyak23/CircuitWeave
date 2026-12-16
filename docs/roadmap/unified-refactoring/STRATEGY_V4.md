# Стратегия 4.0 · общий компилятор CircuitWeave

Рабочий план по предложению [ChatGPT_ПредлагаемаяСтрат_20261216-1002.md](<C:/Users/Yuriy/Downloads/ChatGPT_ПредлагаемаяСтрат_20261216-1002.md>). Состояние исполнения ведётся в [STATUS](../../current/STATUS.md), последовательность работ в [TODO](../../TODO.md), проверки в [TEST_TODO](../../TEST_TODO.md). Исторические пакеты v3.0 сохранены в [архивной стратегии](STRATEGY_V3.md).

| Решение | Цель |
|---|---|
| AD-01 | Один версионированный CompilationResult для всех аппаратных профилей. Studio проверяет pins запроса, toolchain, манифеста и артефактов и применяет действующие правила допуска. |
| AD-02 | Переиспользуемые сервисы Core и единый маршрут Orchestration. CLI и Host делят стадии admission, extraction, synthesis и publication. |
| AD-03 | Один исполняемый Behavioral IR для значений, состояния и памяти. Сохраняются порядок эффектов C#, def-use, типы, версии и происхождение. |
| AD-04 | Общая Architecture Model для storage, memory, ресурсов, интерфейсов и иерархии. |
| AD-05 | Планирование с учётом latency, occupancy, II и capacity. Назначение преобразуется в реальные разделяемые функциональные блоки с проверяемым управлением. |
| AD-06 | Постоянный content-addressed workspace для compiler inputs и compilation graph, с проверкой хешей, lease и лимитами. |
| AD-07 | Инкрементальный CompilePipeline с зависимостями стадий и инвалидацией по содержимому. |

AD-01–07 идентифицируют решения предложения. Статус внедрения определяется production-вызовом и проверкой соответствующего маршрута. В Core уже выделен `CSharpHlsCompileService.CompileAsync` в CLI: для каждого вызова он ожидает bounded request read, обе ветви pipeline, изоляцию и publication; CLI сохраняет v1 scalar `producerReceipt`. Это базовая интеграция, но ещё не общий Core API и не единый Host/CLI маршрут. In-process Roslyn .NET 11 emit прошёл: 78 frontend и 84 CLI случаев; `CompilationReuseChecks` и `CompileServiceChecks` прошли. Это не `dotnet build` и не проверка ADC, Studio или RTL.

## Параллельные пакеты

1. DEV-04/05 и DEV-24. Довести выделенный CLI Compile Service до общего Core/Orchestration маршрута, подключить Host/Studio consumer CompilationResult и унифицировать publication identity. Базовый per-invocation pipeline и v1 scalar producerReceipt уже работают; остаются consumer и межмаршрутные контракты.
2. DEV-01–03, DEV-09 и DEV-19. Свести исполняемые операции состояния и памяти в общий BIR, связать их идентификаторы с Architecture Model, провести типизированные адрес, данные и guard до синтеза.
3. DEV-10–12 и DEV-21/23. Продвинуть совместно модель функционального блока, materialization resource sharing, cyclic CFG/FSM и доставку ограничений из Host. ARCH-01 требует разных входных сигнатур roots, ARCH-02 требует модели готовности операций на общем фронте.
4. DEV-06/07/20 и DEV-24. Ввести сохраняемый граф и workspace с адресацией по содержимому. Повторно использовать неизменные compiler inputs и результаты стадий с проверкой ключей, политики и toolchain.
5. DEV-14–18 и DEV-22. Связать аппаратные экземпляры и интерфейсы с расписанием и навигацией от исходного метода до HWIR и RTL.

Целевой сквозной сценарий использует неизменённый Actual8080 ADC, штатное подписанное наблюдение генераторов, общий pipeline и принятую публикацию UIv2. Для отказа и отмены проверяется сохранение последней корректной публикации. Независимая эквивалентность RTL требует отдельного свидетельства. Наличие кода, production интеграция и фактический запуск учитываются раздельно в STATUS.
