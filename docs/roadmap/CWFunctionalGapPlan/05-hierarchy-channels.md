# Фаза 05 · Иерархия, каналы, backpressure и clock domains

## FG-08 · GAP-08 · behavioral multi-root и иерархия

HWIR выражает модули, экземпляры и связи. Пакетное планирование нескольких корней поддерживает проверку вариантов. Общая исполняемая композиция нескольких корней с раздельным состоянием и общими ресурсами остаётся открытой. Следующий результат Core — два экземпляра одного типа с закреплённой идентичностью, общим ресурсом и проверяемым порядком эффектов от BIR до RTL. [Фаза 01](01-identity-calls.md)

## FG-09 · GAP-09 · executors, channels, FIFO, backpressure и CDC

Доступны ограниченные elastic-переходы. Core владеет контрактом ready/valid, ёмкостью FIFO и назначением clock domain. `ElasticHandshakePlan.ReplayTransfers` принимает независимые упорядоченные входные и ожидаемые выходные tuples, а также pre-edge наблюдения сигналов для каждого фронта. Replay закреплён за `Invocation` и `WrapperSha256`; форма полей и ширины сверяются с портами выданного плана. Модель учитывает synchronous reset (ready/valid закрыты, незавершённые элементы считаются dropped), удержание неизменного входного tuple при stall, занятость core и выходных slots, порядок передач и полный drain. Для профиля 0–16 выходных стадий это даёт bounded проверку наблюдаемой трассы, но не независимое RTL-измерение.

Холодная CLI-проверка opt-in: `csharp-hls produce ... --result-format elastic-v2 --stage-store <store> --resume-elastic <checkpoint-sha256> --elastic-module <module> --elastic-stages <0..16> --schedule <json> --schedule-sha256 <sha256> --elastic-trace <trace.json> --elastic-trace-sha256 <trace-sha256>`. CLI открывает указанный retained checkpoint, повторно выпускает wrapper из текущего RTL и проверяет точные wrapper bytes, архитектуру и sidecar, включая исходный invocation. Trace pin проверяется до разбора. Отчёт проверки имеет `CandidateOnly` и фиксирует исходный и текущий invocation, pins и числа accepted/retired/dropped/edges. Отсутствие trace пары, resume pin, stage store или несовпадение invocation/wrapper/bytes приводит к диагностическому отказу. Это проверяет retained replay path на исходниках; независимая трасса, cold-open запуск и replay execution пока `NotRun`.

Текущий исходный статус — `SourceReviewed`; адресный прогон — `NotRun`. Приёмка должна предъявить один выданный wrapper, invocation и его SHA, независимые упорядоченные tuples, трассу с reset, stall и полным drain, а также отрицательные случаи для подменённого invocation/wrapper pin, неверного payload, нарушения hold или готовности и незавершённого drain. Нужен также профиль без выходных стадий и границы 16 стадий. CDC и rate-driven scheduling остаются отдельными открытыми задачами.

[Очередь проверок](../../TEST_TODO.md#fg-09--elastic-readyvalid-replay)

[Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)

## FG-08/09 · Dual elastic workers v1

`csharp-hls produce --result-format elastic-dual-v1` использует один C# root с fixed scheduling, закреплённый schedule, `--elastic-module <top>`, `--elastic-stages <0..16>`, `--architecture fixed --stop-after rtl --clocked-rtl CandidateOnly`. Выдаётся `circuitweave.elastic-dual-stage-result/v1`. В ответ входят точные core, worker и top SV с SHA, sidecar handshake и порты.

Два экземпляра выданного elastic worker имеют отдельные состояния и входные ready/valid `w0` и `w1`. Общие clock/reset синхронны. Арбитр round-robin принимает данные в один зарегистрированный выходной slot с тегом `out_worker`. При backpressure slot удерживает данные и тег, reset очищает slot и предпочтение. Общая граница inflight равна двум границам worker плюс один slot. Проверяются идентичность worker и sidecar, ширины и отсутствие конфликтов имён.

SourceReviewed, Release CLI BuildConfirmed. Реальное RTL исполнение и независимый replay двух потоков с отдельными stall остаются NotRun. Общая behavioral-композиция нескольких roots, общий банк памяти и CDC требуют отдельных контрактов. [Реализация](../../../src/CircuitWeave.Orchestration/DualElasticWorkers.cs) · [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Elastic.cs) · [Очередь](../../TEST_TODO.md#fg-0809--dual-elastic-workers-v1).

## FG-08/09 · Dual elastic replay v1

Для `elastic-dual-v1` опционально передать `--dual-elastic-export <json> --dual-elastic-export-sha256 <sha> --dual-elastic-expectations <json> --dual-elastic-expectations-sha256 <sha> --dual-elastic-trace <json> --dual-elastic-trace-sha256 <sha>`. Все три входа обязательны при сверке. Core повторяет компиляцию с тем же request и schedule, сверяет точные core/worker/top SV и sidecar исходной попытки. Исходный и текущий invocation сохраняются в отчёте.

Строгий camelCase JSON использует `cw.dual-elastic-expectations/v1` и `cw.dual-elastic-trace/v1`. Каждый файл наблюдений ограничен 16 MiB, трасса содержит до 65 536 pre-edge строк и начинается с reset. Независимые упорядоченные tuples двух workers сверяются с входами и выходами. Модель учитывает заполнение обоих pipelines, round-robin grant, общий зарегистрированный slot, tag, hold при stall, reset/drop и полный drain. Нарушение порядка, ready/valid, tag, payload или удержания отклоняется. Отчёт `cw.dual-elastic-inspection/v1` содержит accepted/retired/dropped по каждому worker, ContendedGrants, SharedStallEdges и ResetEdges.

SourceReviewed, Release CLI BuildConfirmed. Результат CandidateOnly, independentlyVerified=false. Независимые наблюдения Host и RTL исполнение остаются NotRun. [Replay](../../../src/CircuitWeave.Orchestration/DualElasticTransferReplay.cs) · [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticReplay.cs) · [Очередь](../../TEST_TODO.md#fg-0809--dual-elastic-replay-v1).

## FG-08/09/14 · Dual elastic EXT03 v1

Для `elastic-dual-v1` добавить `--dual-elastic-vectors <json> --dual-elastic-vectors-sha256 <sha>` к трём закреплённым входам replay. Векторный файл `cw.dual-elastic-vectors/v1` связывает trace SHA с полными векторами EXT03. План `cw.dual-elastic-ext03-plan/v1` выдаёт точный объединённый SV из core, worker и top с переводами строк между модулями, SHA плана и clock, порты и digest harness/driver.

Профиль `cw-clocked-handshake/v1` допускает изменение входов на низкой фазе и проверяет стабильность между low и high. Первый high выполняет reset warmup, последующие low samples показывают pre-edge handshake, high samples содержат полные наблюдаемые значения после фронта. Входы и ожидаемые результаты предоставляет независимый владелец нагрузки. Поддерживаются 5–4096 rising edges, 9–8191 samples, до 64 портов, 17 выходов и 256 выходных бит. Векторы и объединённый RTL ограничены 8 MiB.

После каждого фронта проверка EXT03 сверяет `out_valid`, тег worker и данные действительного общего слота с той же моделью арбитража и независимыми tuples, что и до фронта. Сюда входят reset, чтение с одновременным заполнением и удержание при stall. Когда `out_valid=0`, биты payload сверяются с полным внешним вектором при импорте наблюдения Icarus. SourceReviewed, Release CLI BuildConfirmed, внешнее исполнение NotRun. [Очередь post-edge](../../TEST_TODO.md#fg-080914--dual-elastic-post-edge).

На каждом high sample verifier также сверяет `w0_in_ready` и `w1_in_ready`. Значения заново вычисляются по состояниям arbiter/slot/preference после фронта при удержанном `out_ready`; reset применяет маску reset-state. Existing pins, schema and ordinary replay остаются прежними. SourceReviewed, Release CLI BuildConfirmed (3322 warnings, 0 errors); external execution NotRun. [Очередь post-edge ready](../../TEST_TODO.md#fg-080914--dual-elastic-post-edge-ready).

Для холодной проверки добавить вместе `--dual-elastic-host` и `--dual-elastic-capture` с отдельными `-sha256` pins. Host profile связывает план, clock, RTL, векторы, рабочий каталог и pins iverilog/vvp. Capture ограничен 32 MiB. Reader повторно открывает сырое observation через ReplaySingle, сверяет вызовы инструментов, harness и samples. Отчёт `cw.dual-elastic-ext03-inspection/v1` сохраняет CandidateOnly и independentlyVerified=false. Старые профили EXT03 сохраняют свои digest-контракты.

SourceReviewed, Release CLI BuildConfirmed. Реальный Host/Linux запуск и независимый RTL replay остаются NotRun. Host владеет утверждёнными инструментами и capture, владелец kernel — независимыми ожиданиями двух workers. [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticExt03.cs) · [Provider](../../../src/CircuitWeave.Verification/External/Simulation/IcarusVectorSimulationProvider.cs) · [Очередь](../../TEST_TODO.md#fg-080914--dual-elastic-ext03-v1).

## FG-08/09/14 · Dual elastic EXT03 Host writer

`CSharpHlsCompileService.CaptureDualElasticRtlAsync` принимает независимо закреплённые пути и SHA плана, vectors и Host profile, approved IHardwareToolBridge и cancellation token. Требуется Linux и канонический рабочий каталог Host с точными `vectors.json` и `candidate.sv`. API сверяет staged bytes и pins, повторно вычисляет plan/clock/harness/driver digests. Входные файлы сохраняются.

После исполнения через существующий Icarus provider reader `ReplaySingle` сверяет наблюдение и число фронтов. API возвращает исходную сериализацию camelCase `ExternalSimulationObservation` до 32 MiB для существующего холодного reader. SourceReviewed, Release CLI BuildConfirmed. Реальный Host/Linux запуск остаётся NotRun. Владелец kernel предоставляет независимые векторы и ожидания, Host утверждает профиль, инструменты и custody. [Host entry](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticCapture.cs) · [Очередь](../../TEST_TODO.md#fg-080914--dual-elastic-ext03-host-writer).
