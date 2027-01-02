# Фаза 05 · Иерархия, каналы, backpressure и clock domains

<a id="fg-080914--dual-ext03-vector-diagnostics"></a>

### FG-08/09/14 · Dual EXT03 vector diagnostics

Общий dual EXT03 reader сообщает фазу reset warmup, pre-edge или post-edge, индекс фронта с нуля и точное имя несовпавшего порта в `FG-08/09-EXT03`. Проверки значений и pins прежние. SourceReviewed, acceptance NotRun. Kernel owner предоставляет независимо закреплённые vectors и expectations для двух workers, Host/Linux — capture и tool pins. [Reader](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticExt03.cs) · [Очередь](../../TEST_TODO.md#fg-080914--dual-ext03-vector-diagnostics).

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

На каждом high sample verifier также сверяет `w0_in_ready` и `w1_in_ready`. Значения заново вычисляются по состояниям arbiter/slot/preference после фронта при удержанном `out_ready`; reset применяет маску reset-state. Existing pins, schema and ordinary replay остаются прежними. SourceReviewed, Release CLI BuildConfirmed; external execution NotRun. [Очередь post-edge ready](../../TEST_TODO.md#fg-080914--dual-elastic-post-edge-ready).

Для холодной проверки добавить вместе `--dual-elastic-host` и `--dual-elastic-capture` с отдельными `-sha256` pins. Host profile связывает план, clock, RTL, векторы, рабочий каталог и pins iverilog/vvp. Capture ограничен 32 MiB. Reader повторно открывает сырое observation через ReplaySingle, сверяет вызовы инструментов, harness и samples. Отчёт `cw.dual-elastic-ext03-inspection/v1` сохраняет CandidateOnly и independentlyVerified=false. Старые профили EXT03 сохраняют свои digest-контракты.

SourceReviewed, Release CLI BuildConfirmed. Реальный Host/Linux запуск и независимый RTL replay остаются NotRun. Host владеет утверждёнными инструментами и capture, владелец kernel — независимыми ожиданиями двух workers. [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticExt03.cs) · [Provider](../../../src/CircuitWeave.Verification/External/Simulation/IcarusVectorSimulationProvider.cs) · [Очередь](../../TEST_TODO.md#fg-080914--dual-elastic-ext03-v1).

## FG-08/09/14 · Dual elastic EXT03 Host writer

`CSharpHlsCompileService.CaptureDualElasticRtlAsync` принимает независимо закреплённые пути и SHA плана, vectors и Host profile, approved IHardwareToolBridge и cancellation token. Требуется Linux и канонический рабочий каталог Host с точными `vectors.json` и `candidate.sv`. API сверяет staged bytes и pins, повторно вычисляет plan/clock/harness/driver digests. Входные файлы сохраняются.

После исполнения через существующий Icarus provider reader `ReplaySingle` сверяет наблюдение и число фронтов. API возвращает исходную сериализацию camelCase `ExternalSimulationObservation` до 32 MiB для существующего холодного reader. SourceReviewed, Release CLI BuildConfirmed. Реальный Host/Linux запуск остаётся NotRun. Владелец kernel предоставляет независимые векторы и ожидания, Host утверждает профиль, инструменты и custody. [Host entry](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticCapture.cs) · [Очередь](../../TEST_TODO.md#fg-080914--dual-elastic-ext03-host-writer).
## FG-06/09/14 · CIRCT fixed pipeline core

The ordinary elastic compilation exposes a bounded FixedPipeline core through `csharp-hls produce --result-format elastic-core-circt-mlir-v1`. It validates the fixed schedule, common synchronous reset/enable, valid chain and distinct registered outputs; lowering is capped at 128 registers, 512 nodes and 64 ports. The report pins canonical HWIR, core MLIR, native core/wrapper, schedule and handshake metadata. SourceReviewed and Release CLI BuildConfirmed; CandidateOnly. External firtool export, Host/RTL execution and cold exchange remain NotRun.

The same entry point supports cold report replay (`--elastic-core-check-report` plus SHA), pinned SV export (`--clocked-firtool`, expected HWIR/MLIR hashes and optional `--elastic-core-check-sv` receipt), and wrapper pair preparation (`--elastic-core-prepare-pair true`). The pair reuses native wrapper logic and changes only the core hash marker. Paired EXT03 pins independent expectations; compact v2 (`--elastic-core-compact-plan true`) stores the contract and vector count while the Host and cold readers reconstruct full vectors from the separately pinned expectations. V1 bytes remain compatible; response and expectations limits are 512 KiB and 8 MiB respectively. Actual export, capture, replay and parity are NotRun. [MLIR](../../TEST_TODO.md#fg-060914--elastic-core-circt-mlir) · [cold replay](../../TEST_TODO.md#fg-060914--elastic-core-mlir-cold-replay) · [SV](../../TEST_TODO.md#fg-060914--elastic-core-circt-sv-v1) · [wrapper pair](../../TEST_TODO.md#fg-060914--elastic-core-circt-wrapper-pair) · [paired EXT03](../../TEST_TODO.md#fg-060914--elastic-core-circt-paired-ext03) · [compact v2](../../TEST_TODO.md#fg-060914--elastic-compact-ext03-plan-v2).

## FG-08/09 · Dual elastic instance lineage

Для `elastic-dual-v1` передать `--dual-elastic-lineage true` и закреплённый `--dual-elastic-export <file> --dual-elastic-export-sha256 <sha>`. Отдельный отчёт `circuitweave.dual-elastic-instance-lineage/v1` связывает выданный top с двумя экземплярами worker, их ordinal/tag, путями до core и точными соединениями портов. Карта строится из тех же списков сигналов и соединений, что и SV. Общий slot, grant, tag и preference имеют собственные имена.

При обычной проверке dual replay опциональная пара `--dual-elastic-check-lineage <file> --dual-elastic-check-lineage-sha256 <sha>` сверяет отчёт с заново построенной топологией и закреплённым export до обработки trace или EXT03. Прежние export и SV сохраняют формат. Общая иерархия произвольных C# roots, shared RAM и CDC остаются вне этого профиля.

SourceReviewed, Release CLI BuildConfirmed. Внешняя приёмка NotRun. [Карта](../../../src/CircuitWeave.Orchestration/DualElasticWorkers.cs) · [Reader](../../../src/CircuitWeave.Cli/DualElasticLineage.cs) · [Очередь](../../TEST_TODO.md#fg-0809--dual-elastic-instance-lineage).

## FG-08/09 · Dual elastic coverage and conservation v1

Опция `--dual-elastic-require-coverage true` добавляет к обычному dual replay проверку покрытия. Replay требует хотя бы один contended grant и для каждого из двух workers наблюдает input isolation stall, удержание общего output при `out_ready=0`, reset-drop непустой очереди и последующий retirement после восстановления. EXT03-вариант применяет ту же проверку к закреплённому trace и обеим worker expectations. По каждому edge обычный replay дополнительно проверяет conservation и ordinal-порядок отдельно для каждого worker, обходя shared slot и внутренние очереди от старшего элемента к младшему; reset очищает occupancy и учитывает dropped transfers.

Coverage остаётся opt-in и доступен только при dual elastic inspection; неизвестное значение или вызов без inspection получает typed refusal `FG-08/09-COVERAGE`. Лимит trace — 5…4096 edges для EXT03. Это проверяет выбранные случаи каждого worker и сохранение порядка/числа transfers в модели, но не доказывает fairness вне предъявленного trace и не расширяет профиль на разные C# roots, shared RAM или CDC.  Kernel owner предоставляет независимо закреплённые vectors с contended grant, изолированным stall каждого worker, held output, reset/drop и восстановленным retirement; Host/Linux — захват и pins. Следующий результат — штатный dual replay и paired EXT03 inspection с coverage flag, затем cold reopen и mutation refusals. [Replay](../../../src/CircuitWeave.Orchestration/DualElasticTransferReplay.cs) · [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticReplay.cs) · [Очередь](../../TEST_TODO.md#fg-0809--dual-elastic-coverage-v1).

<a id="fg-0809--dual-distinct-roots-v1"></a>

## FG-08/09 · Dual elastic distinct roots v1

SDK API `DualElasticRootPair.CreateAsync` принимает две отдельные однокорневые compilation results, проверяет различные RootId и invocation, выпускает каждый root как свой single-root elastic candidate и строит общую top с разными wrapper/core module names. Пары должны иметь одинаковый упорядоченный port contract; каждому root можно задать собственную глубину pipeline в пределах 0…16. Обычный `Replay` принимает обе handshake plans и проверяет общий output slot, используя независимые stage counts каждого worker; conservation сверяется по worker отдельно.

## FG-08/09/14 · Dual root EXT03 v1

CLI теперь предоставляет `csharp-hls dual-root-export` и `csharp-hls dual-root-inspect` через `Program.cs`. Оба принимают закреплённый `--composition`; его схема `cw.dual-root-request/v1` содержит composition invocation, top module, producer image/source snapshot pins и две записи root с request/schedule bytes pins, workspace и outputStages 0…16. CLI выпускает `cw.dual-root-identity/v2` с обязательным `compositionSha256`. SDK ExportDualRootIdentity и InspectDualRootExt03 сохраняют отдельный профиль `cw.dual-root-identity/v1`. [SDK и захват](../../TEST_TODO.md#fg-080914--dual-root-ext03-v1) · [Два корня](../../TEST_TODO.md#fg-0809--dual-distinct-roots-v1). Inspect повторно компилирует оба root и сверяет identity, expectations, trace и vectors через закреплённые option/pin пары v1 `--dual-elastic-export`, `--dual-elastic-expectations`, `--dual-elastic-trace`, `--dual-elastic-vectors`; `--dual-elastic-host` и `--dual-elastic-capture` задаются вместе и добавляют проверку Host observation.

Перед запуском любой из двух компиляций CLI читает и pin-checks оба schedule artifacts, сохраняет их exact bytes в `OwnedSchedule` и строит оба inputs. Module admission проверяет, что имена двух core modules различаются между собой, top, обоими worker wrappers и зарезервированным `cw_ext03_tb`. При сборке pair и EXT03 RTL порты workers сопоставляются по уникальным exact-case именам и полным `HwPortContract` значениям, включая type/signedness, direction, kind и clock domain. Порядок объявления может различаться, а переименованные или отличающиеся контракты отклоняются. Порядок входных и выходных tuple полей остаётся каноническим по worker 0/top для обоих workers. Каждый root sidecar и RTL сохраняется и сверяется по собственным точным bytes/pins без сортировки или переписывания. Schedule bytes остаются привязаны к request SHA и их собственным input pins.

CLI `dual-root-inspect` принимает legacy opt-in `--dual-elastic-require-coverage true`; тот же флаг доступен SDK inspection. Он требует contended grant и per-worker stall, held output, reset/drop и recovery retirement из предыдущего раздела. Оба EXT03 readers — обычный dual elastic и distinct-root pair — сверяют физические `out_worker`/tag и payload даже при `out_valid=0`: low sample должен удерживать ранее зарегистрированные биты, grant обновляет слот на rising edge, синхронный reset очищает слот только в post-edge sample. Эти проверки покрывают предъявленный capture и ожидания, но не подтверждают физическую RAM или fairness за пределами trace.  Следующий результат — CLI inspect с coverage flag и независимыми invalid/reset vectors в обоих readers, затем cold reopen и mutation refusals. [Legacy reader](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticExt03.cs) · [Distinct-root reader](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualRootExt03.cs) · [Очередь](../../TEST_TODO.md#fg-080914--dual-root-coverage-and-slot-v1).

<a id="fg-080914--dual-root-ext03-replay-summary"></a>

### FG-08/09/14 · Dual-root EXT03 replay summary

Opt-in `csharp-hls dual-root-inspect --include-replay-summary true` проходит общий CLI/SDK guard: значение должно быть ровно `true`, а Host и capture должны присутствовать как pinned file pairs до запуска replay. CLI может отказать на неполной паре раньше в `PinnedFileOptions`. После точного replay capture отчёт использует `cw.dual-elastic-ext03-inspection/v2` и включает per-worker accepted, retired, dropped, contended grants и shared-slot replacements, а также nullable `coverageMode` и `coverage` со значением `Matched` или `NotRun`. Без флага остаётся report v1; legacy dual-elastic inspection не меняется. Результат остаётся `CandidateOnly`, `independentlyVerified=false`; счётчики подтверждают только предъявленные replay-входы.  Следующий результат — pinned Host/capture, cold inspection с флагом и refusal при mutation либо отсутствии обязательной пары. [Distinct-root reader](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualRootExt03.cs) · [CLI entry](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualRootCommand.cs) · [Очередь replay summary](../../TEST_TODO.md#fg-080914--dual-root-ext03-replay-summary) · [Opt-in acceptance](../../TEST_TODO.md#fg-080914--dual-root-summary-opt-in).

<a id="fg-080914--round-robin-coverage-v2"></a>

Coverage opt-in `--dual-elastic-require-coverage round-robin-v2` теперь доступен legacy dual replay в SDK/CLI и distinct-root CLI inspection. Значение `true` сохраняет прежний критерий. v2 требует contended grants, где оба workers были победителями, и как минимум одну пару последовательных contended grants с чередованием winners. No-grant edges, включая shared-output stalls, не разрывают последовательность; reset и любой non-contended grant сбрасывают её. Для каждого worker по-прежнему обязательны isolated input stall, held output, reset/drop непустой очереди и retirement после восстановления. Report schema не меняется.  Следующий результат — pinned traces с обеими alternating grants и refusal vectors для reset/non-contended break в legacy и distinct-root пути. [Replay](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticReplay.cs) · [Очередь](../../TEST_TODO.md#fg-080914--round-robin-coverage-v2)

<a id="fg-0809--reset-input-observation"></a>

На reset edge producer может выставить `in_valid` и передать явный input tuple. Старые trace rows без tuple остаются допустимы. Если tuple указан, replay проверяет его форму, а EXT03 reader сверяет поля с pinned VCD/vector inputs. При reset `in_ready` и `out_valid` маскированы, поэтому tuple не принимается и не попадает в очередь. Payload при `in_valid=0` отклоняется.  Следующий результат — независимые reset vectors и отказ при подмене tuple или неактивном payload для обоих readers. [Replay](../../../src/CircuitWeave.Orchestration/DualElasticTransferReplay.cs) · [Очередь](../../TEST_TODO.md#fg-0809--reset-input-observation)

<a id="fg-08091214--dual-root-named-port-compatibility"></a>

`DualElasticPairRtl.Assemble` закрепляет пять упорядоченных модулей: core и wrapper worker 0, core и wrapper worker 1, затем общий top. Имена должны быть корректными и уникальными, SHA каждого модуля сверяется с issued plan, общий RTL ограничен 8 MiB. Host `CaptureDualElasticRtlAsync` запускает pinned EXT03 plan через approved isolated Linux ToolBridge с Icarus pins. Host custody сверяет staged exact vectors и RTL bytes. Capture ограничен 32 MiB и 5…4096 rising edges. Порты сопоставляются по уникальным exact-case именам и полным контрактам, включая тип/signedness, direction, kind и clock domain. Перестановка объявления допустима, rename и различие контракта отклоняются. Worker 0 задаёт порядок top и positional tuple полей для обоих workers. Sidecar/RTL bytes каждого root остаются точными и привязанными к своим pins. Shared RAM и CDC остаются открытыми. SourceReviewed, Core Release CLI BuildConfirmed, acceptance и Host execution NotRun. Core владеет composition, двумя pinned requests/schedules и независимыми worker expectations. Host/Linux владеет approved profile, staged bytes, tool pins и custody. Следующий результат — pinned dual-root traces с переставленными портами, асимметричными payload, проверкой replay conservation и cold Host capture/reopen. [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualRootCommand.cs) · [SDK](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualRootExt03.cs) · [RTL pair](../../../src/CircuitWeave.Orchestration/DualElasticPairRtl.cs) · [Host capture](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticCapture.cs) · [Очередь](../../TEST_TODO.md#fg-08091214--dual-root-named-port-compatibility).

<a id="fg-080914--joint-reset-coverage-v3"></a>

## FG-08/09/14 · Joint reset coverage v3

Опция `--dual-elastic-require-coverage joint-reset-v3` добавляет к требованиям round-robin-v2 совместный reset. В legacy dual inspection и distinct-root CLI inspection общий reader требует stall общего выхода непосредственно перед reset и непустую очередь каждого worker на этом же reset. После него оба workers должны выполнить хотя бы один retirement до следующего reset. Восстановление после разных reset не удовлетворяет совместному критерию. Прежние `true` и `round-robin-v2` сохраняют свои условия.

Проверка использует валидированный trace и учёт принятых, завершённых и dropped transfers каждого worker. Сохраняются требования alternating contended grants и отдельного покрытия каждого worker. Схемы и предел 5…4096 rising edges для EXT03 прежние.  Владелец kernel предоставляет независимые ожидания и vectors для общего reset после stall, раздельных reset и прерванного восстановления. Host/Linux предоставляет pinned capture. Следующий результат — штатный inspect обеих форм и отказ `FG-08/09-COVERAGE` на отрицательных traces. [Reader](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticReplay.cs) · [Distinct-root reader](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualRootExt03.cs) · [Очередь](../../TEST_TODO.md#fg-080914--joint-reset-coverage-v3).

<a id="fg-080914--shared-slot-coverage-v4"></a>

## FG-08/09/14 · Shared slot coverage v4

Opt-in `--dual-elastic-require-coverage shared-slot-v4` сохраняет весь критерий joint-reset-v3 и добавляет доказательство одновременного retirement и grant противоположному worker на одном edge в обоих направлениях. Reader считает каждое направление отдельно по pre-edge shared output и выбранному grant. Контроли счётчиков имеют `JsonIgnore`, схемы отчётов и pins не меняются. Путь доступен SDK replay и CLI inspections legacy dual и distinct-root.

 Kernel owner предоставляет pinned trace с обоими направлениями одновременного retirement/grant и независимыми ожиданиями. Host/Linux предоставляет capture и pins. Следующий результат — штатный replay и cold reopen для обеих форм, затем mutation/refusal vectors, включая случаи, где оба события произошли только в одном направлении. [Replay](../../../src/CircuitWeave.Orchestration/DualElasticTransferReplay.cs) · [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticReplay.cs) · [Очередь](../../TEST_TODO.md#fg-080914--shared-slot-coverage-v4).

<a id="fg-080914--distinct-worker-replay-identity"></a>

### FG-08/09/14 · Distinct worker replay identity

Двухплановый `DualElasticTransferReplay.Replay` требует разные непустые invocation и четыре уникальных core/wrapper module names до проверки transfers. Повторный план или конфликт модулей отклоняется с `FG-DUAL-ELASTIC`. Одноплановый legacy-путь сохранён. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel owner предоставляет два pinned roots и независимые expectations; Host/Linux — capture. [Replay](../../../src/CircuitWeave.Orchestration/DualElasticTransferReplay.cs) · [Очередь](../../TEST_TODO.md#fg-080914--distinct-worker-replay-identity).

<a id="fg-060914--single-elastic-reset-input-conservation"></a>

### FG-06/09/14 · Single elastic reset input and conservation

Single elastic replay допускает на reset edge явный valid input tuple или прежнее отсутствие tuple. Указанный tuple проверяется по форме и сверяется с точным EXT03 vector. Reset маскирует ready/valid и не принимает input. После каждого edge reader проверяет непрерывные ordinals занятых слотов и стадий после retired/dropped и равенство суммарному accepted. Схемы и pins сохранены.  Kernel owner предоставляет независимые pinned reset vectors, Host/Linux — captures. [Replay](../../../src/CircuitWeave.Orchestration/ElasticTransferReplay.cs) · [EXT03](../../../src/CircuitWeave.Cli/ElasticCoreCirctScenario.cs) · [Очередь](../../TEST_TODO.md#fg-060914--single-elastic-reset-input-conservation).
