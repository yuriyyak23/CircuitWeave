# Единый план рефакторинга
Актуализировано 16.12.2026. Действующий список задач ведётся в [TODO](../../TODO.md), фактическая интеграция в [STATUS](../../current/STATUS.md).

## Цель
Штатная свежая компиляция неизменённого stateful C# метода с возвращаемым значением, nested object-state, helper calls и memory до canonical HWIR, RTL и принятой публикации UIv2.

## Приоритет

[Стратегия 3.0, M1–M5 и DEV-01–24](STRATEGY_V3.md) · [Зависимости и история пакетов](07_EXECUTION_PACKAGES.md) · [Очередь проверок](../../TEST_TODO.md)

1. Объединить CompilationResult, Core Compile Service и публикацию всех профилей.
2. Развивать общий executable BIR, межпроцедурные эффекты и Memory SSA.
3. Выделить Architecture IR, провести ресурсные ограничения и циклы до HWIR.
4. Связать единый workspace HardwareBridge с Host, автоматическим scheduling и Design Catalog.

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
