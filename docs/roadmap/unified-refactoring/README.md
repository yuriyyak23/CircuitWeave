# Единый план рефакторинга
Актуализировано 16.12.2026 по стратегии 4.0 и состоянию Core Compile Service. Действующий список задач ведётся в [TODO](../../TODO.md), фактическая интеграция в [STATUS](../../current/STATUS.md). Архив прошлых решений доступен [Текущее состояние](../../current/STATUS.md).

## Цель
Штатная свежая компиляция неизменённого stateful C# метода с возвращаемым значением, nested object-state, helper calls и memory до canonical HWIR, RTL и принятой публикации UIv2.

## Граница реализации 16.12.2026

Общая композиция scheduled roots находится в Orchestration. Для RAM, packed, explicit clocked и scheduled публикация принимает ClockedCandidate после валидации и опциональной эмиссии. Привязка исходных контрактов и адаптер публикации остаются частично в CLI. Следующий шаг AD-01/02 охватывает общий consumer и lifecycle Host. Для AD-04 два прямых выхода RAM CFG используют прежние read/hold effects. До выхода DEV-09/10 остаются общий перенос эффектов, циклы и транзакции.

## Приоритет

[Стратегия 4.0 и решения AD-01–07](STRATEGY_V4.md) · [Рабочий промпт](EXECUTION_PROMPT.md) · [Очередь проверок](../../TEST_TODO.md)

1. Завершить DEV-04/05/24: подключить Host/Studio consumer к Unified CompilationResult и согласовать Core service с Orchestration. Базовый CLI service уже выделен; его вызов на каждый запрос ожидает bounded request read, обе ветви pipeline, изоляцию и publication.
2. Параллельно развивать DEV-01–03 и DEV-09 как общий исполняемый Behavioral IR со state, memory, effects, адресами и данными.
3. Реализовать DEV-10–12, DEV-19/21/23 через функциональные ресурсы, Architecture Model, resource sharing и циклические CFG/FSM.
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
