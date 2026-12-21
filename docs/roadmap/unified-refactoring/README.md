# Architecture 4.0 · единый план

Один допущенный C# semantic graph и общий исполняемый BIR служат основой для выбора физической реализации. Смена физической политики с неизменными semantic inputs переиспользует закреплённый BIR. Core владеет компиляцией, архитектурой, HWIR и producer evidence. HardwareBridge владеет capture и retention, Studio — consumer admission, UX и каталогом.

| Область | Действующий документ |
|---|---|
| Цели, решения AD-01–07 и зависимости | [Стратегия 4.0](STRATEGY_V4.md) |
| Очередь и критерии | [TODO](../../TODO.md), [пакеты реализации](07_EXECUTION_PACKAGES.md), [TEST_TODO](../../TEST_TODO.md) |
| Архитектурные границы | [Policy](01_POLICY.md), [HardwareBridge](02_HARDWAREBRIDGE.md), [Core](03_CIRCUITWEAVE_CORE.md), [Studio](04_STUDIO.md) |
| Текущий срез | [Core status](../../current/STATUS.md), [RAM producer handoff](../../current/CORE_STUDIO_HANDOFF_20261217.md), [Studio status](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/ca96ad2def56c04e147725c47394a05e91d77c24/docs/current/STATUS.md) |

Порядок интеграции для RAM выстроен вокруг capability negotiation и exact staged resume. Следующие приоритеты — согласованный сквозной прогон, closure Actual8080 ADC и ADR-0023. Более общие execution models, target metrics и hardware composition расширяются через новые opt-in версии.
