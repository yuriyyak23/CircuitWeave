# Фаза 05 · Иерархия, каналы, backpressure и clock domains

## FG-08 · GAP-08 · behavioral multi-root и иерархия

HWIR выражает модули, экземпляры и связи. Пакетное планирование нескольких корней поддерживает проверку вариантов. Общая исполняемая композиция нескольких корней с раздельным состоянием и общими ресурсами остаётся открытой. Следующий результат Core — два экземпляра одного типа с закреплённой идентичностью, общим ресурсом и проверяемым порядком эффектов от BIR до RTL. [Фаза 01](01-identity-calls.md)

## FG-09 · GAP-09 · executors, channels, FIFO, backpressure и CDC

Доступны ограниченные elastic-переходы. Core владеет контрактом ready/valid, ёмкостью FIFO и назначением clock domain. `ElasticHandshakePlan.ReplayTransfers` принимает независимые упорядоченные входные и ожидаемые выходные tuples, а также pre-edge наблюдения сигналов для каждого фронта. Replay закреплён за `Invocation` и `WrapperSha256`; форма полей и ширины сверяются с портами выданного плана. Модель учитывает synchronous reset (ready/valid закрыты, незавершённые элементы считаются dropped), удержание неизменного входного tuple при stall, занятость core и выходных slots, порядок передач и полный drain. Для профиля 0–16 выходных стадий это даёт bounded проверку наблюдаемой трассы, но не независимое RTL-измерение.

Холодная CLI-проверка opt-in: `csharp-hls produce ... --result-format elastic-v2 --stage-store <store> --resume-elastic <checkpoint-sha256> --elastic-module <module> --elastic-stages <0..16> --schedule <json> --schedule-sha256 <sha256> --elastic-trace <trace.json> --elastic-trace-sha256 <trace-sha256>`. CLI открывает указанный retained checkpoint, повторно выпускает wrapper из текущего RTL и проверяет точные wrapper bytes, архитектуру и sidecar, включая исходный invocation. Trace pin проверяется до разбора. Отчёт проверки имеет `CandidateOnly` и фиксирует исходный и текущий invocation, pins и числа accepted/retired/dropped/edges. Отсутствие trace пары, resume pin, stage store или несовпадение invocation/wrapper/bytes приводит к диагностическому отказу. Это проверяет retained replay path на исходниках; независимая трасса, cold-open запуск и replay execution пока `NotRun`.

Текущий исходный статус — `SourceReviewed`; адресный прогон — `NotRun`. Приёмка должна предъявить один выданный wrapper, invocation и его SHA, независимые упорядоченные tuples, трассу с reset, stall и полным drain, а также отрицательные случаи для подменённого invocation/wrapper pin, неверного payload, нарушения hold или готовности и незавершённого drain. Нужен также профиль без выходных стадий и границы 16 стадий. CDC и rate-driven scheduling остаются отдельными открытыми задачами.

[Очередь проверок](../../TEST_TODO.md#fg-09--elastic-readyvalid-replay)

[Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)
