# Единый план рефакторинга
Актуализировано 16.12.2026. Действующий список задач ведётся в [TODO](../../TODO.md), фактическая интеграция в [STATUS](../../current/STATUS.md).

## Цель
Штатная свежая компиляция неизменённого stateful C# метода с возвращаемым значением, nested object-state, helper calls и memory до canonical HWIR, RTL и принятой публикации UIv2.

## Приоритет

[Стратегия v2.0, M1–M5 и соответствие DEV-01–24](07_EXECUTION_PACKAGES.md) · [Очередь проверок для агентов тестирования](../../TEST_TODO.md)

1. Завершить logical location identity, alias и mixed return/state через существующий typed BIR.
2. Согласовать HB → Core → Studio → Host по v3 и всем исполняемым профилям.
3. Связать capture, consumption observation, generated outputs и request одним execution context.
4. Завершить общий publication receipt и explicit Prototype isolation.
5. Интегрировать typed scheduling, multi-stage HWIR и memory dependencies.

## Ответственность
- [Core](03_CIRCUITWEAVE_CORE.md)
- [HardwareBridge](02_HARDWAREBRIDGE.md)
- [Studio](04_STUDIO.md)
- [Общие правила](01_POLICY.md)
- [Пакеты и зависимости](07_EXECUTION_PACKAGES.md)
- [Карта production-входов](05_TRACEABILITY.md)
- [Профили и статусы](08_SEMANTIC_SLICES.md)
- [Согласование UIv2](09_UIV2_V2_CROSSWALK.md)

Исторические аудиты и журналы доступны через [архив](../../archive/2026-12-16/README.md). Старые распределения усилий, номера циклов и количества проверок исключены из текущего плана.
