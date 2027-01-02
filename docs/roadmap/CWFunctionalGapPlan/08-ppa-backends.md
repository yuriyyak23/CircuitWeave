# Фаза 08 · Измеряемый PPA и backend

## FG-13 · target-aware PPA и измеряемый DSE

Core управляет генерацией и сравнением вариантов. `CompareRetainedCpuWindowPhysicalReports` принимает два отчёта одного checkpoint только при совпадении target, clock, constraints, PDK и tools. Импорт даёт `ReportOnly`; измерение пары и qualification — `NotRun`.

C609. Команда `pipeline inspect-cpu-physical` повторно открывает пару из одного checkpoint и сравнивает два набора Sky130HD без запуска EDA. Используются те же `--stage-root`, `--manifest-sha256`, `--pins` и `--pins-sha256`, что и в inspect-cpu-window. Для каждой стороны передаются абсолютный путь и независимо закреплённый SHA-256 исходных байтов через `--dedicated-physical`, `--dedicated-physical-sha256`, `--shared-physical` и `--shared-physical-sha256`.

Каждый JSON соответствует [CpuWindowPhysicalReportInput](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.CpuWindowPhysical.cs) с полями `Target`, `Pins`, `Report` и `Chain`. Включить Descriptor и Sky130HdProfile, передать byte[] в base64, enum числом и исключить вычисляемый DeterministicDigest. Лимиты на файл составляют 256 MiB, 16 384 токена и глубину 32. Повторы и неизвестные поля отклоняются. Отчёт `cw.cpu-window-physical-inspection/v1` содержит разности shared минус dedicated при успешной проверке обеих цепочек. Статус ReportOnly ограничен предъявленными отчётами. Связь между RTL и входной сетью синтеза имеет статус Unverified. Release BuildConfirmed, внешние измерения NotRun. [Очередь C609](../../TEST_TODO.md#c609--whole-cpu--physical-inspection).

Следующий результат — EDA-владелец предоставляет два закреплённых набора отчётов и происхождение mapped netlist от точных RTL. Host обеспечивает custody, независимый проверяющий подтверждает метрики и условия сравнения. Studio Integration показывает измерения в области подтверждённого отчёта. Автоматический поиск по измеренному PPA остаётся открытым. [Очередь C586](../../TEST_TODO.md#c586--whole-cpu--fg-1314--reportonly--notrun)

## FG-14 · расширяемые output backends

Core владеет HWIR, backend API и экспортными контрактами. SystemVerilog выдаётся в кандидатном маршруте; CIRCT/MLIR имеют отдельные ограниченные профили. Новые форматы и физические выходы требуют закреплённых producer, reader, версии, цели и инструмента. При отсутствии capability возвращается отказ.

RTL пары Whole CPU поступает в EXT03 через утверждённый ToolBridge. Захват и независимое чтение одной попытки описаны в [фазе 03](03-cpu-schedule.md). Следующая проверка Core и Linux/Host — реальный парный EXT03-запуск и повторное чтение его точных байтов. [Очередь C592](../../TEST_TODO.md#c592--whole-cpu--fg-1314--candidateonly--notrun).

По принятому расширению Architecture 4.0 первая вертикаль — один синхронный регистр из штатного C# входа до native/CIRCT SV parity. Core Backend владеет clocked lowering и допустимым профилем, владелец kernel — входом и таблицей ожидаемых фронтов, Host/Linux — pins инструмента и двумя независимыми captures. Профиль проверяет active-high reset с приоритетом над enable, загрузку по фронту и удержание при enable=0. Clocked CIRCT lowering для одного регистра и ограниченной комбинационной логики подключён к `csharp-hls produce --result-format clocked-mlir-v1`, SourceReviewed и Release BuildConfirmed. При `--stop-after rtl --clocked-rtl CandidateOnly` результат содержит HWIR, MLIR и native SV одной попытки. CIRCT export и parity остаются `NotRun`. [План расширения](architecture-4-circt.md) · [Сценарий и критерии](../../TEST_TODO.md#fg-14--clocked-nativecirct-sv-parity)

FG-06/14 · clocked CIRCT. `clocked-mlir-v1` подключён к ordinary и packed transition-stage. Профиль допускает 1–17 регистров, включая отдельный ReturnPort для packed object state, 4–64 порта и 2–512 узлов. Каждый выход связан напрямую с соответствующим Q. Регистры имеют общие clock/reset, собственные enable и reset value. `clocked-circt-sv-v1` на Linux связывает экспорт с ранее предъявленными HWIR/MLIR SHA и закреплённым firtool. Результат CandidateOnly. SourceReviewed; внешний экспорт и parity остаются NotRun. Для холодной сверки подключён `csharp-hls inspect-clocked-parity` с внешними pins результата экспорта, независимых ожиданий и двух трасс. [Протокол](architecture-4-circt.md#холодная-сверка-парных-sv) · [Очередь parity](../../TEST_TODO.md#fg-14--clocked-nativecirct-sv-parity). [Очередь](../../TEST_TODO.md#fg-0614--packed-clocked-circt-export).

Masked shifts в clocked lowering поддерживают shl/lshr/ashr для 32 и 64 бит. Младшие 5/6 бит счётчика извлекаются и дополняются нулями до ширины операнда перед comb.shl/shru/shrs. Это сохраняет маскирование C# для переменного счётчика и арифметический сдвиг по знаковому биту. Типы и отсутствие fault проверяются на validated HWIR. Неподдержанные формы получают HWC0710. Packed materializer использует shl32_mask5 при сборке адреса из байтов. Парный план и вызов описаны в [протоколе](architecture-4-circt.md#парный-запуск-ext03). Запуск NotRun.

FG-14 · парный receipt. Host вызывает EncodeClockedParityReceipt после CompareClockedParityAsync и закрепляет полученные байты вместе с независимым Host profile. Команда reopen-clocked-parity повторно связывает план, обе трассы и tool audits с исходным экспортом. SourceReviewed, запуск NotRun. [Протокол receipt](architecture-4-circt.md#холодное-открытие-парного-receipt).

FG-06/14 · EXT03 именованный clock. Парный профиль принимает имена clock/reset из HWIR и закрепляет их в плане. Прежние CPU и обычный EXT03 сохраняют свои digest-контракты. Cocotb driver остаётся инертным. SourceReviewed, внешняя parity NotRun. [Протокол](architecture-4-circt.md#именованный-clock-в-парном-ext03--fg-0614) · [Очередь](../../TEST_TODO.md#fg-0614--ext03-именованный-clock).

FG-06/14 · `clocked-circt-sv-v2` добавляет к прежнему экспорту пути firtool, stdout версии и холодный пересчёт двух audits. Общий reader сверяет пары SHA запроса и снимка и проверяет формат SHA producer. Его вызывают команды prepare/inspect/reopen, SDK CompareClockedParityAsync и producer v2 при самопроверке. В обеих версиях проверка формы требует один заголовок с именем из HWIR и endmodule после него. При лишнем токене module, NUL или U+FFFD экспорт возвращает HWC0707, а холодное открытие возвращает FG14-CLOCKED-PARITY. CandidateOnly, SourceReviewed, Release CLI BuildConfirmed, внешняя parity NotRun. [Профиль](architecture-4-circt.md#clocked-circt-sv-v2--fg-0614) · [Экспорт](../../TEST_TODO.md#fg-0614--clocked-circt-sv-v2) · [Identity](../../TEST_TODO.md#fg-0614--clocked-export-identity) · [Shape](../../TEST_TODO.md#fg-0614--clocked-sv-output-shape).

FG-06/14 · Packed ROM lowering расширяет `clocked-mlir-v1` через существующий `RomHwirExpansion` с общим бюджетом 512 узлов. Исходный validated HWIR остаётся источником canonical pins; тот же lowerer используют `clocked-circt-sv-v2` produce и холодное открытие paired parity. HWC0710 сохраняется для неподдержанной формы или превышения бюджета, non-ROM output bytes совместимы. SourceReviewed, Release CLI BuildConfirmed, внешнее исполнение и parity NotRun; kernel owner предоставляет независимые ожидания, Host/Linux — утверждённые firtool pins и captures. [Протокол](architecture-4-circt.md#packed-rom-in-clocked-circt-lowering--fg-0614) · [Очередь](../../TEST_TODO.md#fg-0614--clocked-packed-rom).

T29/RW48 · FG-03/06/12/14. Live Step CIRCT связывает экспорт v2 с CPU input, attempt, bus profile и plan SHA. `inspect-cpu-step-circt` повторно строит исходный HWIR и native RTL и открывает экспорт через общий clocked reader. Для `parity-reset` и `reset-stale-fetch` требуются `--expected` и `--expected-sha256`. Другие профили допускают открытие с expectations NotRun. Переданная таблица должна совпасть с планом на всех фронтах. CandidateOnly, SourceReviewed, внешний запуск и parity NotRun. [Протокол](architecture-4-circt.md#live-step-circt-v1--t29rw48) · [Очередь](../../TEST_TODO.md#t29rw48--live-step-circt-v1).

Для paired replay `pipeline reopen-cpu-step-parity` требует закреплённые expected, Host profile и receipt обоих RTL. Профиль `reset-stale-fetch` требует положительную memory latency и проверяет отменённый fetch и запоздалый ответ. SourceReviewed, внешнее исполнение NotRun. [Очередь](../../TEST_TODO.md#t29rw48--live-step-paired-replay-v1).

## T31/RW50 · CPU mapped input capture v1

`pipeline inspect-cpu-physical` принимает обычные закреплённые stage root, manifest, pins и два файла `--dedicated-physical`, `--shared-physical` с отдельными SHA-256. Для проверки происхождения mapping добавить `--mapping-capture <absolute-json> --mapping-capture-sha256 <external-pin>`. Capture `cw.cpu-window-mapping-capture/v1` ограничен 32 KiB. Физические входы ограничены 256 MiB и 16 384 JSON tokens каждый.

Reader связывает attempt/manifest, compiler invocation, RTL и physical-input pins обеих схем с mapped-netlist capture; первая synth stage обязана потреблять эту сеть. Стороны должны иметь одинаковые target, clock, constraints, corner и Liberty pins. Yosys pin берётся из target profile; Host предъявляет ABC path/SHA. Audit пересчитывается по Yosys script, paths, timeout и stdout/stderr SHA; нужны разные workspaces и invocation fingerprints. Подмена pin или audit отклоняется.

Без tool declaration report `cw.cpu-window-physical-inspection/v2` добавляет `mappingEvidence` и `PinnedMappingCaptureMatched`; с `--mapping-tools` cold reader выдаёт schema v3 и pin `mappingToolIdentity: PinnedToolDeclarationMatched`. Оба остаются `ReportOnly`. SourceReviewed, Release CLI BuildConfirmed; mapped pair execution, external comparison and qualification NotRun. Host/EDA owns approved PDK TT Liberty, Yosys/ABC and two same-attempt captures. [Reader](../../../src/CircuitWeave.Cli/CpuWindowPhysicalMapping.cs) · [Audit](../../../src/CircuitWeave.ToolBridge/ToolInvocationFingerprint.cs) · [Queue](../../TEST_TODO.md#t31rw50--cpu-mapped-input-capture-v1).

<a id="t31rw50--mapping-tool-pins-v1"></a>

Opt-in `--mapping-tools <absolute-json> --mapping-tools-sha256 <external-pin>` требует pinned `--mapping-capture`. Declaration до 8 KiB использует `cw.cpu-window-mapping-tools/v1`: `AttemptId`, `ManifestSha256`, `LibertySha256`, `Yosys`, `Abc`; tools задают `ExecutablePath` и `ExecutableSha256`. Reader сверяет attempt/manifest/liberty и ABC с capture, Yosys — с approved target profile обеих сторон. Schema v3 содержит `mappingToolsSha256` и `mappingToolIdentity: PinnedToolDeclarationMatched`. CLI сверяет declaration, SDK ниже проверяет exact runs. Без флага сохраняются прежние схемы. Host/Linux предоставляет authority на tools/library и независимые captures; custody/runtime closure требуют отдельных свидетельств. [Reader](../../../src/CircuitWeave.Cli/CpuWindowPhysicalMapping.cs) · [CLI](../../../src/CircuitWeave.Cli/CpuWindowPhysicalInspect.cs) · [Очередь](../../TEST_TODO.md#t31rw50--mapping-tool-pins-v1)

<a id="t31rw50--mapping-capture-sdk-v1"></a>

Host writer `CaptureRetainedCpuWindowMappedNetlistsAsync` checks pinned stage pair, mapping-tools v1, RTL/Liberty bytes and Host-owned Linux ABC path/SHA around each approved Yosys invocation. Strict UTF-8 stdout is capped at 4 MiB per side and becomes the mapped-netlist input; stderr remains in the audit digest. Binder verifies it against `Descriptor.Inputs["netlist"]`, emits `cw.cpu-window-mapping-capture/v1` and invokes the cold reader. Report stays schema v3 and `ReportOnly`; mapping identity covers decoded stdout. Runtime closure and custody need separate evidence. SourceReviewed, BuildConfirmed; external captures NotRun. Host/Linux provides pinned stages, approved ToolBridge and authority. [Capture/binder](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.CpuWindowMapping.cs) · [Очередь](../../TEST_TODO.md#t31rw50--mapping-capture-sdk-v1)

<a id="t31rw50--exact-physical-report-decimals"></a>

Импорт физических отчётов требует точной представимости Decimal. После удаления лишних нулей дробной части reader проверяет масштаб и отклоняет значения, требующие округления, включая малые отрицательные timing violations. Повтор поля отклоняется даже при повреждённом втором значении. То же правило действует для целочисленных полей. Каждая разность shared−dedicated проверяется как точное scaled integer. Если обе стороны представимы, но разность требует округления, reader выдаёт `FG-CPU-WINDOW-PHYSICAL-PAIR` до delta report. Область результата остаётся `ReportOnly`. Парные измерения NotRun. [Импортер](../../../src/CircuitWeave.Orchestration/External/TargetFlows/ExternalTargetReportImporter.cs) · [Reader](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.CpuWindowPhysical.cs) · [Очередь](../../TEST_TODO.md#t31rw50--exact-physical-report-decimals) · [Дельты](../../TEST_TODO.md#t31rw50--exact-physical-deltas).

<a id="t31rw50--physical-stage-invocation-separation"></a>

### T31/RW50 · Physical stage invocation separation

Для полной пары `ReportOnly` reader проверяет непересечение `InputSha256` стадий по снимку, из которого получены метрики и digest цепочки. Исходный список повторно не читается. Cold mapping требует разные канонические рабочие каталоги Linux вне `/`. Повтор идентификатора стадии даёт `FG-CPU-WINDOW-PHYSICAL-PAIR`. SourceReviewed, Release CLI BuildConfirmed (6409 предупреждений, 0 ошибок), обмен NotRun. [Reader](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.CpuWindowPhysical.cs) · [Mapping](../../../src/CircuitWeave.Cli/CpuWindowPhysicalMapping.cs) · [Очередь](../../TEST_TODO.md#t31rw50--validated-stage-invocations) · [Раздельность](../../TEST_TODO.md#t31rw50--physical-stage-invocation-separation).

<a id="t31rw50--stage-invocation-and-delta-range"></a>

Внутри одной цепочки повтор `Audit.InputSha256` блокирует импорт с `CW-INT16-STAGE-TOOL-AUDIT`. Между схемами проверяется раздельность идентификаторов. Переполнение Decimal при shared−dedicated, включая разнознаковые setup/hold slack, даёт `FG-CPU-WINDOW-PHYSICAL-PAIR` до отчёта. SourceReviewed, Release CLI BuildConfirmed (2091 предупреждение, 0 ошибок), исполнение NotRun. [Очередь](../../TEST_TODO.md#t31rw50--stage-invocation-and-delta-range).

### FG-06/11/14 · guarded RAM CIRCT MLIR · T36/RW54

Закреплённые BIR и обе аллокации проходят ограниченное lowering через TransactionFsm. Лимиты, cold reader и типизированный отказ описаны в [архитектуре CIRCT](architecture-4-circt.md#guarded-ram-circt-mlir--t36rw54). Сценарий с return/valid проверяется отдельно от write probe. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-nativecirct-parity-v1)

### FG-06/11/14 · guarded RAM CIRCT write probe SV · T36/RW54

Путь probe добавляет порты `cw_write_N` для банка. SV export вызывает утверждённый firtool отдельно для обеих аллокаций. Cold reader сверяет exact SV, audits и полный ABI с native сценарием. [Контракт](architecture-4-circt.md#guarded-ram-circt-write-probe-sv--t36rw54) · [Проверка ABI](../../TEST_TODO.md#t36rw54--guarded-ram-circt-probe-sv-abi)

### FG-06/11/14 · guarded RAM CIRCT write probe parity · T36/RW54

Host/Linux предоставляет четыре независимо закреплённых захвата. Семантика банка, reset/hold/retirement и timing receipt описаны в [фазе 04](04-loop-banking.md), подготовка и холодное чтение пары — в [архитектуре CIRCT](architecture-4-circt.md#guarded-ram-circt-write-probe-parity--t36rw54). Отдельно нужен mapped netlist для доказательства физического sharing. Захваты, физическое подтверждение и публикация NotRun. [Parity](../../TEST_TODO.md#t36rw54--guarded-ram-circt-write-probe-parity-v1) · [VCD identifiers](../../TEST_TODO.md#t36rw54--vcd-declared-identifiers) · [Timing](../../TEST_TODO.md#t36rw54--guarded-ram-probe-cold-timing-receipt)

### FG-06/09/14 · elastic FixedPipeline CIRCT core

Путь от MLIR и SV до native/CIRCT wrapper pair и компактного EXT03 v2 описан в [фазе 05](05-hierarchy-channels.md#fg-060914--circt-fixed-pipeline-core) и [архитектуре CIRCT](architecture-4-circt.md#fixed-pipeline-core--fg-060914). Следующий результат — два exact RTL захвата и холодный импорт с independently held expectations. Экспорт, parity и обмен NotRun. [Очередь](../../TEST_TODO.md#fg-060914--elastic-compact-ext03-plan-v2)
