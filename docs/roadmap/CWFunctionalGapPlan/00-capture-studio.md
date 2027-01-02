# Фаза 00 · фактические входы, контракт и Studio

## FG-00 / FG-HB · capture фактической попытки

Core принимает закреплённый запрос и snapshot, проверяет их identity и выдаёт BIR/HWIR/RTL. HardwareBridge владеет capture исходников, ссылок, compiler options, конфигурации и TFM. Host отвечает за attempt context, ownership, lease и custody артефактов. Эти роли сохраняются раздельными до согласованного обмена.

Сверка исходников выполнена для Core `600cc585c276501cf8a290956779b190df493f26`, HybridCPU Compilers `4668d3c5d703f5174e45fc088645304fa18f500d`, Studio `af339ae12977c6fcb56a3b25c65c63a3f19c9373`.

Для Whole CPU штатные CLI и checkpoint reader открывают локальные артефакты и проверяют pins внутри Core. Это не подтверждает capture из HB, Host custody, повторное исполнение или внешний импорт. Для C624 независимые mixed SEM1/SEM2 входы остаются у владельца CPU; текущие STA/NOP-векторы не подтверждают CMA. [Маршрут Whole CPU](03-cpu-schedule.md) · [очередь C624](../../TEST_TODO.md#c624--whole-cpu--mixed-checkpoint-and-ext03)

## Реестр межрепозиторных переходов

Core владеет producer и wire schema. HardwareBridge владеет capture и чтением поддержанных экспортов. Host предоставляет независимый attempt context и custody. Studio Contracts проверяет формат и возвращает CandidateOnly либо отказ. Подключение соответствующего UIv2 consumer подтверждается для каждого профиля отдельно. Переходы фиксируются по версии в [handoff Core/HB](../RepairPlan/handoff-core-hb.md) и [handoff Studio](../RepairPlan/handoff-studio.md), со статусами `Proposed → ReaderReady → WriterReady → Integrated`.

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

Core содержит strict canonical producer codec с typed refusal. HB reader требует caller-held expected context и проверяет source path→SHA. Studio Contracts boundary проверяет внешние pins, если они переданы; без полного independently pinned context сохраняет прежний CandidateOnly путь. Оба сохраняют capability flags выключенными. Studio Integration предоставляет `ReadNopReaderReadyCandidate`, но scoped поиск не нашёл его потребителя в UIv2 или ToolProviders.

Текущий handoff ограничивает Core/HB состояние исходниками и локальными проверками. Studio `ReaderReady` относится к bounded consumer seam. Совместный export→HB→Studio обмен не предъявлен, поэтому `WriterReady` и `Integrated` не подтверждены. Не хватает approved F00 facade/dependency для UIv2, Host independently held same-`AttemptId` context с owner/custody и точными artifact pins, а также реальных export bytes. До их появления кандидат остаётся `CandidateOnly`, публикация и capability не включаются. Подробные записи и владельцы находятся в [handoff Core/HB](../RepairPlan/handoff-core-hb.md) и [handoff Studio](../RepairPlan/handoff-studio.md).

<a id="f00--hb-frozen-reader-input"></a>

### F00 · HB frozen reader input

HB public reader и локальный store capture копируют исходные export bytes один раз до проверки envelope и canonical bytes. `HostAuthorityTransportV1` передаёт собственную копию в тот же reader. Ожидаемые наборы путей и digests фиксируются с ordinal comparison до сверки. Wire и pins сохранены. SourceReviewed, CSharpCapture Release BuildConfirmed (6 warnings, 0 errors), runtime NotRun. Для обмена требуется внешний Host context с owner/custody и pins одной попытки. [Очередь](../../TEST_TODO.md#f00--hb-frozen-reader-input).

## Чтение наблюдений CPU

`inspect-cpu-runtime` холодно проверяет закреплённый checkpoint и независимые state/trace; дополнительные RTL capture и retention report имеют собственные pins. Локальный результат остаётся `CandidateOnly`. Ни source capture из HB, ни Runtime receipt без внешнего контекста не создают Host custody. Текущая проверка публикации требует receipt/context одной попытки и повторного чтения; внешний обмен и право публикации не подтверждены. [Очередь runtime evidence](../../TEST_TODO.md#c610--whole-cpu--runtime-evidence)

## Подготовка и custody RTL

`prepare-cpu-rtl` готовит планы по закреплённым HWIR/RTL и независимым vectors. `inspect-cpu-rtl` и профильные readers проверяют предъявленные observations, но сами по себе не запускают утверждённые Host/Linux инструменты и не подтверждают custody. Требуются владелец CPU для независимых ожиданий, владелец цели для параметров и pins, Host/Linux для workspace, tool pins и четырёхглазого контроля попытки, а Studio Integration/UIv2 — для чтения согласованной версии. [Очередь C620](../../TEST_TODO.md#c620--whole-cpu--rtl-plan-preparation) · [Фаза 08](08-ppa-backends.md)

<a id="t34rw52--retained-cpu-input-pin"></a>

## T34/RW52 · runtime receipt v1

`pipeline inspect-cpu-runtime` принимает separately pinned runtime state, Step trace, RTL captures, receipt и Host context. Опциональные `--cpu-input` / `--cpu-input-sha256` допустимы только вместе с pinned retention report: reader сверяет SHA исходных bytes с `cpuInputSha256` отчёта, затем проверяет decoded attempt, snapshot, expectation, 64-КиБ image и пару HWIR с reopened checkpoint. Несовпадение возвращает `FG-CPU-WINDOW-RETENTION-REPORT`. Wire schemas и существующие pins не меняются. Receipt `cw.cpu-window-runtime-receipt/v1` связывает owner, custody, lease и deadline с request/snapshot/manifest и raw artifact pins. Context `cw.cpu-window-runtime-context/v1` independently binds receipt and matching attempt identity. Reader сохраняет `CandidateOnly`; local retain/reopen не заменяет Host custody.

SourceReviewed; CLI Release BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Same-attempt Host bundle, внешний обмен, publication и cold-open по фактическим независимым байтам остаются `NotRun`. Нужны Host-owned receipt/context и точные state/trace/RTL inputs одной попытки; для расширенного retention check также нужны исходные CPU input bytes вместе с pinned report. Затем требуется согласованный Studio reader. [Reader](../../../src/CircuitWeave.Cli/CpuWindowRuntimeInspect.cs) · [Receipt](../../../src/CircuitWeave.Cli/CpuWindowRuntimeReceipt.cs) · [Хранение](../../../src/CircuitWeave.Orchestration/CpuWindowRuntimeEvidenceStore.cs) · [Очередь](../../TEST_TODO.md#t34rw52--cpu-runtime-receipt-v1)

<a id="t34rw52--runtime-deadline-local-commit"></a>

### T34/RW52 · Runtime deadline at local commit

Deadline из проверенного Host context сверяется до и после reopen и непосредственно перед локальным atomic rename под lock. При истечении до commit reader отказывает с `FG-CPU-WINDOW-RUNTIME-RECEIPT-EXPIRED`. Опциональная защита относится только к local store и не выдаёт Host authority. Прежний диагностический API остаётся совместимым. SourceReviewed, CLI Release BuildConfirmed (2205 warnings, 0 errors), acceptance NotRun. [Хранение](../../../src/CircuitWeave.Orchestration/CpuWindowRuntimeEvidenceStore.cs) · [Очередь](../../TEST_TODO.md#t34rw52--runtime-deadline-local-commit).
