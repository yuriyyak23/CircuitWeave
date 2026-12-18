# Стратегия 4.0 · общий компилятор CircuitWeave

Один допущенный C# метод и закреплённые semantic inputs дают общий исполняемый Behavioral IR для нескольких физических реализаций. При смене архитектуры неизменные semantic checkpoints переиспользуются. Результаты стадий и публикации связываются по точным identities.

| Решение | Цель |
|---|---|
| AD-01 | Один версионированный CompilationResult для всех аппаратных профилей. Studio проверяет pins запроса, toolchain, манифеста и артефактов и применяет действующие правила допуска. |
| AD-02 | Переиспользуемые сервисы Core и единый маршрут Orchestration. CLI и Host делят стадии admission, extraction, synthesis и publication. |
| AD-03 | Один исполняемый Behavioral IR для значений, состояния и памяти. Сохраняются порядок эффектов C#, def-use, типы, версии и происхождение. |
| AD-04 | Общая Architecture Model для storage, memory, ресурсов, интерфейсов и иерархии. |
| AD-05 | Планирование с учётом latency, occupancy, II и capacity. Назначение преобразуется в реальные разделяемые функциональные блоки с проверяемым управлением. |
| AD-06 | Постоянный content-addressed workspace для compiler inputs и compilation graph, с проверкой хешей, lease и лимитами. |
| AD-07 | Инкрементальный CompilePipeline с зависимостями стадий и инвалидацией по содержимому. |

## Порядок развития

1. Подтвердить существующий scoped RAM маршрут от закреплённого входа до staged v2 и authoritative reopen.
2. Закрыть trusted capture и evidence для Actual8080 ADC. Активировать новые режимы только по согласованному атомарному policy contract.
3. Развивать единые memory, state, control и functional unit models. Расширения execution models, hierarchy, overlap и target metrics заводить как явные versioned capabilities.
4. Развивать stage invalidation, recovery и многокорневую работу на текущем workspace. Раздельно фиксировать semantic, physical, run и publication identity.

[Очередь работ](../../TODO.md) · [Пакеты](07_EXECUTION_PACKAGES.md) · [Текущее состояние](../../current/STATUS.md) · [Проверки](../../TEST_TODO.md)
