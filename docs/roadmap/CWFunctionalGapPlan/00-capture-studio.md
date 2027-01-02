# Фаза 00 · фактические входы, контракт и Studio

## FG-00 / FG-HB · capture фактической попытки

Core принимает закреплённый запрос и snapshot, проверяет их identity и выдаёт BIR/HWIR/RTL. HardwareBridge владеет capture исходников, ссылок, compiler options, конфигурации и TFM. Host отвечает за attempt context, ownership, lease и custody артефактов. Эти роли сохраняются раздельными до согласованного обмена.

Ревизии и локальные diff для каждой передачи сверяются по [Core/HB](../RepairPlan/handoff-core-hb.md) и [Studio](../RepairPlan/handoff-studio.md). Срез исходников сам по себе не подтверждает совместный обмен.

Для Whole CPU штатные CLI и checkpoint reader открывают локальные артефакты и проверяют pins внутри Core. Это не подтверждает capture из HB, Host custody, повторное исполнение или внешний импорт. Для C624 независимые mixed SEM1/SEM2 входы остаются у владельца CPU; текущие STA/NOP-векторы не подтверждают CMA. [Маршрут Whole CPU](03-cpu-schedule.md) · [очередь C624](../../TEST_TODO.md#c624--whole-cpu--mixed-checkpoint-and-ext03)

## Реестр межрепозиторных переходов

Studio Contracts проверяет формат и возвращает CandidateOnly либо отказ. Подключение каждого потребителя Integration/UIv2 подтверждается отдельно. Версию и состояние передачи ведут в [handoff Core/HB](../RepairPlan/handoff-core-hb.md) и [handoff Studio](../RepairPlan/handoff-studio.md).

| FG | Потребитель Studio Integration/UIv2 |
|---|---|
| FG-S01 | Исходники и происхождение выбранного символа |
| FG-S02 | Привязки, параметры цели и IP |
| FG-S03 | BIR/HWIR и архитектурная композиция |
| FG-S04 | Расписания и варианты распределения ресурсов |
| FG-S05 | RTL и форматы экспорта |
| FG-S06 | Симуляция и фактические наблюдения |
| FG-S07 | Диагностика и независимые результаты проверки |
| FG-S08 | Измеренный физический результат с областью применимости |

## NOP ReaderReady · `cw.nop-reader-ready/v1`

Core создаёт facade через `TryCreateNopReaderReadyFacadeV1` и экспортирует его через `NopReaderReadyExportCodecV1.TryExport`. HB `NopReaderReadyExportReaderV1.TryRead` требует caller-held context и проверяет source path→SHA. Studio Contracts `StudioNopReaderReadyExportBoundaryV1.TryRead` проверяет независимые pins; отсутствие обоих digest-входов допускает прежний CandidateOnly просмотр, частичный набор отклоняется. Integration предоставляет `ReadNopReaderReadyCandidate`. Capability flags выключены. JSON UTF-8 camelCase, глубина 16, до 96 МиБ и до 3 source pins по 1–16 МиБ.

Для `CWFG-C1-F00-WIRE` C2 Studio Contracts и Integration имеют `ReaderReady` по исходникам, Core — `WriterReady` по исходникам после reader. HB проверяет canonical bytes и custody по внешним pins. Совместный export→HB→Studio обмен и `Integrated` остаются NotRun. Host предоставляет independently held same-`AttemptId` context с owner/custody/lease и точными artifact pins, deployment — approved DLL/runtime и независимые pins. UIv2 consumer и публикация ждут принятого результата. Кандидат остаётся `CandidateOnly`. [Core/HB](../RepairPlan/handoff-core-hb.md) · [Studio](../RepairPlan/handoff-studio.md).

<a id="f00--core-frozen-reader-context"></a>

Core codec копирует envelope один раз для preflight, разбора и проверки повторной сериализацией. Expected context ограничен 1–3 путями и 1–16 МиБ на файл до копирования; неверный набор даёт `FG03-NOP-EXPECTED`. Null source pin при записи отклоняется. Wire не меняется. SourceReviewed, Release CLI BuildConfirmed, обмен NotRun. [Очередь](../../TEST_TODO.md#f00--core-frozen-reader-context).

<a id="f00--hb-frozen-reader-input"></a>

### F00 · HB frozen reader input

HB public reader и локальный store capture копируют исходные export bytes один раз до проверки envelope и canonical bytes. `HostAuthorityTransportV1` передаёт собственную копию в тот же reader. Ожидаемые наборы путей и digests фиксируются с ordinal comparison до сверки. Wire и pins сохранены. SourceReviewed, CSharpCapture Release BuildConfirmed, runtime NotRun. Для обмена требуется внешний Host context с owner/custody и pins одной попытки. [Очередь](../../TEST_TODO.md#f00--hb-frozen-reader-input).

## Чтение наблюдений CPU

`inspect-cpu-runtime` локально проверяет pinned checkpoint, independent state/trace и, при наличии, RTL capture/retention report. Результат — `CandidateOnly`; receipt сам по себе не подтверждает Host custody или authority. T34/RW52 admission и недостающий same-attempt bundle описаны ниже. [Очередь runtime evidence](../../TEST_TODO.md#c610--whole-cpu--runtime-evidence)

## Подготовка и custody RTL

`prepare-cpu-rtl` готовит планы по закреплённым HWIR/RTL и независимым vectors. `inspect-cpu-rtl` и профильные readers проверяют предъявленные observations, но сами по себе не запускают утверждённые Host/Linux инструменты и не подтверждают custody. Требуются владелец CPU для независимых ожиданий, владелец цели для параметров и pins, Host/Linux для workspace, tool pins и четырёхглазого контроля попытки, а Studio Integration/UIv2 — для чтения согласованной версии. [Очередь C620](../../TEST_TODO.md#c620--whole-cpu--rtl-plan-preparation) · [Фаза 08](08-ppa-backends.md)

<a id="t34rw52--retained-cpu-input-pin"></a>

## T34/RW52 · runtime receipt v1

`pipeline inspect-cpu-runtime` связывает independently pinned state, Step trace, paired RTL captures, receipt и Host context. Опциональные `--cpu-input`/`--cpu-input-sha256` требуют pinned retention report; raw SHA сверяется с `cpuInputSha256`, затем attempt, snapshot, expectation, 64 KiB image и HWIR pair — с reopened checkpoint. Несовпадение даёт `FG-CPU-WINDOW-RETENTION-REPORT`. `cw.cpu-window-runtime-receipt/v1` несёт owner/custody/lease/deadline и artifact pins; отдельно pinned `cw.cpu-window-runtime-context/v1` связывает receipt с тем же attempt. Inspection report v4 остаётся `CandidateOnly`.

Prepare и Compare копируют по одному входному и итоговому 64 KiB image snapshot на вызов. Prepare строит ожидания из тех же snapshots и сверяет подтверждённый образ. Raw pins сохраняются. [Очередь](../../TEST_TODO.md#t34rw52--runtime-image-snapshot).

Receipt/context pins и deadline проверяются до открытия CPU store; после replay срок повторно проверяется перед retain/open и выдачей результата. Bind без deadline может вычислить key, но retain или чтение evidence manifest завершается `FG-CPU-WINDOW-RUNTIME-RECEIPT-CONTEXT` без store operation. [Очередь deadline/admission](../../TEST_TODO.md#t34rw52--runtime-receipt-admission).

<a id="t34rw52--runtime-input-preflight"></a>

До cold-open CLI читает state/trace по pins и строго разбирает их. Отказ чтения даёт `FG-CPU-WINDOW-RUNTIME-PINS`, формата — `FG-CPU-WINDOW-RUNTIME-FORMAT` с именем опции. Receipt/context имеют отдельный `FG-CPU-WINDOW-RUNTIME-RECEIPT-PIN`. Проверка capture использует тот же reader; схемы и лимиты прежние. SourceReviewed, Release CLI BuildConfirmed, исполнение NotRun. [Очередь](../../TEST_TODO.md#t34rw52--runtime-input-preflight).

Local replay и retain/reopen проверяют предъявленные байты. Host владеет same-attempt receipt/context и custody. Studio Integration/UIv2 читает согласованный результат read-only и отображает доказанный уровень. Внешний комплект одной попытки, обмен, публикация и холодное открытие с независимыми байтами остаются NotRun. [Reader](../../../src/CircuitWeave.Cli/CpuWindowRuntimeInspect.cs) · [Receipt](../../../src/CircuitWeave.Cli/CpuWindowRuntimeReceipt.cs) · [Хранение](../../../src/CircuitWeave.Orchestration/CpuWindowRuntimeEvidenceStore.cs) · [Очередь](../../TEST_TODO.md#t34rw52--cpu-runtime-receipt-v1)

<a id="t34rw52--runtime-deadline-local-commit"></a>

### T34/RW52 · Runtime deadline at local commit

Deadline из проверенного Host context сверяется до и после reopen и непосредственно перед локальным atomic rename под lock. При истечении до commit reader отказывает с `FG-CPU-WINDOW-RUNTIME-RECEIPT-EXPIRED`. Проверка на этой границе ограничена локальным store. Host authority подтверждается отдельным свидетельством. [Хранение](../../../src/CircuitWeave.Orchestration/CpuWindowRuntimeEvidenceStore.cs) · [Очередь](../../TEST_TODO.md#t34rw52--runtime-deadline-local-commit).
