# Единый план рефакторинга

Host теперь может получать diagnostic result v1 для direct packed, RAM и explicit clocked и проверяет managed inventory/index/provenance. Admission остаётся CandidateOnly. Общие стадии, сравнение forwarding и компиляция variants подключены к Host, но snapshot-addressed transport пока доступен Core, тогда как Host сохраняет portable export. Следующий срез должен закрыть admission policy и транспортное подключение.
Актуализировано 16.12.2026 по стратегии 4.0 и состоянию Core Compile Service. Действующий список задач ведётся в [TODO](../../TODO.md), фактическая интеграция в [STATUS](../../current/STATUS.md). Архив прошлых решений доступен [Текущее состояние](../../current/STATUS.md).

## Цель
Штатная свежая компиляция неизменённого stateful C# метода с возвращаемым значением, nested object-state, helper calls и memory до canonical HWIR, RTL и принятой публикации UIv2.

## Граница реализации 16.12.2026

Общая композиция scheduled roots находится в Orchestration. FixedPipelinePlan схлопывает идентичные чистые операции одного цикла, сохраняя dedicated resources и II=1; это не temporal sharing. Для RAM, packed, explicit clocked и scheduled публикация принимает ClockedCandidate после валидации и опциональной эмиссии. Studio ToolProviders managed Host требует `CompilationResult/v1` без legacy fallback, но UI handoff и независимая verification остаются отдельными gates. Привязка исходных контрактов и адаптер публикации остаются частично в CLI. RAM CFG сохраняет прежние BIR effects и поддерживает bounded `OldData` форму с hold local init, conditional load, guarded write и return local на том же BIR. До DEV-09/10 остаются общий перенос эффектов, циклы и transaction semantics.

## Приоритет

[Стратегия 4.0 и решения AD-01–07](STRATEGY_V4.md) · [Рабочий промпт](EXECUTION_PROMPT.md) · [Очередь проверок](../../TEST_TODO.md)

1. Завершить DEV-04/05/24: распространить Unified CompilationResult на оставшиеся profile consumers, подтвердить scalar admission и закончить UI handoff и independent verification. Studio ToolProviders managed Host уже требует v1; согласовать Core service с Orchestration. Базовый CLI service уже выделен; его вызов на каждый запрос ожидает bounded request read, обе ветви pipeline, изоляцию и publication.
2. Параллельно развивать DEV-01–03 и DEV-09 как общий исполняемый Behavioral IR со state, memory, effects, адресами и данными.
3. Реализовать DEV-10–12, DEV-19/21/23 через функциональные ресурсы, Architecture Model, temporal resource sharing и циклические CFG/FSM. Объединение идентичных операций в одном цикле не заменяет sharing между циклами.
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
