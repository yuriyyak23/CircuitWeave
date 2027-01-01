# Фаза 00 · фактические входы, контракт и Studio

## FG-00 / FG-HB · capture фактической попытки

HardwareBridge фиксирует точные исходники, ссылки, параметры компилятора, конфигурацию и TFM. Core проверяет request и snapshot pins, разрешает выбранный символ и владеет артефактами BIR, HWIR и RTL. Host связывает захват, runtime snapshot и артефакты одной попыткой, владением и lease. Runtime snapshot дополнительно требует согласованных регистров, состояния управления и памяти.

Для Whole CPU штатные CLI-входы принимают закреплённый обычный C#-запрос и независимые CPU-входы. Связанный с генераторами или анализаторами захват требует своего пути допуска. Локальный checkpoint и отчёты C587–C592 доступны в диагностическом профиле. Следующий результат для FG-00-RUNTIME — повторное открытие и обмен точными байтами с действительным Host custody и независимыми pins. [Маршрут Whole CPU](03-cpu-schedule.md)

## Реестр межрепозиторных переходов

Core ведёт экспортные контракты, HB — capture, Host — контекст попытки и custody, Studio Integration — чтение согласованных результатов. Схема и версия согласуются до включения writer по цепочке `Proposed → ReaderReady → WriterReady → Integrated`. Точные версии, поля, владельцы и незакрытые передачи ведутся в [Core/HB](../RepairPlan/handoff-core-hb.md) и [Studio](../RepairPlan/handoff-studio.md).

| ID | Назначение Studio Integration/UIv2 |
|---|---|
| FG-S01 | Исходники и происхождение выбранного символа |
| FG-S02 | Привязки, параметры цели и IP |
| FG-S03 | BIR/HWIR и архитектурная композиция |
| FG-S04 | Расписания и варианты распределения ресурсов |
| FG-S05 | RTL и доступные форматы экспорта |
| FG-S06 | Симуляция и фактические наблюдения |
| FG-S07 | Диагностика, независимые результаты проверки |
| FG-S08 | Измеренный физический результат с точной областью применимости |

Для сквозного импорта нужны независимые ожидаемые pins, утверждённые версии и фактическое чтение одной попытки. Локальное чтение кандидата имеет статус `CandidateOnly`.

## Обмен кандидатом NOP

`cw.nop-reader-ready/v1` передаёт canonical bytes и source pins с привязкой к попытке. Роли Step и ProcessOp могут указывать на один файл, поэтому одинаковый путь объединяется только при совпадении байтов и SHA. Действительный Host-контекст и сквозной обмен остаются открытыми. [Core/HB](../RepairPlan/handoff-core-hb.md) · [Studio](../RepairPlan/handoff-studio.md)

## Чтение наблюдений CPU

C610. `pipeline inspect-cpu-runtime` холодно открывает checkpoint по внешним pins и сопоставляет 2…64 завершения с state/trace и HWIR обеих схем. Для STA/NOP сверяются PC, A, bus effects и T-состояния; другие регистры, порты и control fields проверяются на непрерывность. Результат `CandidateOnly`; выполнение C# и владение входами подтверждают CPU и Host.

К `inspect-cpu-window` добавляются `--runtime-state`, `--runtime-state-sha256`, `--step-trace` и `--step-trace-sha256`: абсолютные пути и независимые pins исходных байтов. DTO `cw.cpu-window-state/v1` и `cw.cpu-window-step-trace/v1` используют PascalCase, base64 для памяти, UInt64 Registers с A в старшем байте; лимит каждого JSON — 256 КиБ и глубина 16. Trace связывается с state bytes и pins исходника Step. [Очередь C610](../../TEST_TODO.md#c610--whole-cpu--runtime-evidence)

C611 добавляет `--rtl-capture` и SHA для сверки двух EXT03 потоков с каждым исходным шагом. Отчёт v2 содержит адреса RTL и наблюдений; без RTL-пары сохраняется v1. C607 fault trace с нулём завершений для этого режима не принимается. C615 получает обе HWIR трассы при одном cold-open и сверяет каждую с state/trace до `CandidateOnly`; RTL capture необязателен, checkpoint/report schemas не меняются. [Очередь C611](../../TEST_TODO.md#c611--whole-cpu--source-and-rtl) · [C615](../../TEST_TODO.md#c615--whole-cpu--dual-hwir-replay)

C617 добавляет `--retention-report` и SHA к state/trace. Reader сверяет точные байты `cw.cpu-window-retention/v2`, manifest, все candidate pins, число завершений и циклы обеих схем; inspection report v3 остаётся `CandidateOnly`. Writer и checkpoint format не меняются. [Очередь C617](../../TEST_TODO.md#c617--whole-cpu--control-storage-and-retention-report)

## Приём наблюдений при preview и retain

C612 принимает полный state/trace bundle в `pipeline preview-cpu-window` и `pipeline retain-cpu-window`; Core проверяет наблюдения до построения HWIR. Report v2 содержит `runtimeEvidence` и вложенный candidate v1, формат checkpoint прежний. Host владеет артефактами попытки. [Очередь C612](../../TEST_TODO.md#c612--whole-cpu--runtime-admission)
## Подготовка ожиданий CPU

C613 добавляет `pipeline prepare-cpu-expectations`. Команда принимает `--runtime-state`, `--step-trace` и `--artifact-pins` с абсолютными путями и отдельным внешним SHA-256 для каждого файла. Набор `cw.cpu-window-artifact-pins/v1` закрепляет попытку, запрос, snapshot, исходник Step и построчные SHA BIR и карты эффектов. Владелец CPU проверяет `Frames` и `ExpectationSha256` из `cw.cpu-window-expectations/v1` перед preview и retain. Команда не запускает C# и не подтверждает квалификацию.

## Подготовка планов RTL

C620. `pipeline prepare-cpu-rtl` cold-opens checkpoint read-only и строит планы обеих HWIR схем для `start-only`, `first-write`, `all-boundaries` или `missing-high-response`. PreviewOnly содержит канонические векторы, отдельные TestPlanDigest/TimingContractDigest, source, HWIR/RTL и invocation pins. Импорт использует те же профили. Host утверждает plan/clock/tool pins и обеспечивает custody до исполнения; EDA/runtime остаются NotRun и checkpoint не создаётся. [Очередь C620](../../TEST_TODO.md#c620--whole-cpu--rtl-plan-preparation)

## T34/RW52 · runtime receipt v1

`pipeline inspect-cpu-runtime` принимает checkpoint через `--stage-root`, `--manifest-sha256`, `--pins` и `--pins-sha256`. Передать также `--runtime-state`, `--step-trace`, `--rtl-capture`, `--runtime-receipt`, `--runtime-context` с отдельными `--…-sha256` pins. Опциональный `--retention-report` также требует SHA. Runtime receipt и context ограничены 16 KiB каждый. JSON использует PascalCase поля из `CpuWindowRuntimeReceipt`, строгую схему и явный UTC deadline.

Receipt `cw.cpu-window-runtime-receipt/v1` связывает scope `whole-cpu-window-runtime`, AttemptId, owner, custody, LeaseId и deadline с manifest, request, snapshot, raw state/trace/RTL capture и опциональным retention report. Context `cw.cpu-window-runtime-context/v1` закрепляет SHA receipt и те же scope, attempt, owner, custody, lease и deadline. Reader сверяет обе invocation/RTL SHA, повторно открывает обе схемы и проверяет срок до и после проверки. Подмена байтов, другой attempt/lease или истёкший deadline отклоняются. Отчёт `cw.cpu-window-runtime-inspection/v4` сохраняет CandidateOnly.

`--retain-runtime-evidence true` сохраняет локальный diagnostic receipt как отдельного потомка Rtl. `--runtime-evidence-manifest-sha256 <sha>` повторно открывает его по тем же входам. Режимы взаимоисключающие и требуют receipt с paired RTL capture. Родительский graph и старые отчёты v1–v3 сохраняются. Локальный store не принимает Host custody и внешние callbacks. Публикация требует действующего same-attempt контекста HB/Host и custody. Studio Integration/UIv2 ожидает согласования reader и области подтверждения.

SourceReviewed, Release CLI BuildConfirmed. Внешний обмен и холодное чтение с независимым Host контекстом остаются NotRun. [Reader](../../../src/CircuitWeave.Cli/CpuWindowRuntimeReceipt.cs) · [Хранение](../../../src/CircuitWeave.Orchestration/CpuWindowRuntimeEvidenceStore.cs) · [Очередь](../../TEST_TODO.md#t34rw52--cpu-runtime-receipt-v1).
