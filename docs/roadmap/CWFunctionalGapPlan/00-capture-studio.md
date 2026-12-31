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

C610 добавляет `pipeline inspect-cpu-runtime`. Команда повторно открывает checkpoint по внешним pins, сверяет входной образ 65 536 байт и 2…64 завершения с наблюдениями HWIR обеих схем. Для STA/NOP проверяются PC, аккумулятор A, порядок чтений, запись и число T-состояний. Для SP, остальных регистров, портов и управляющих полей проверяется непрерывность предоставленных состояний. Успех имеет статус CandidateOnly. Подтверждение фактического запуска C# и владения входами остаётся за CPU и Host.

В дополнение к аргументам `inspect-cpu-window` для одного manifest требуются `--runtime-state`, `--runtime-state-sha256`, `--step-trace` и `--step-trace-sha256`. Передаются абсолютные пути и независимо закреплённые SHA-256 исходных байтов. Входы [cw.cpu-window-state/v1 и cw.cpu-window-step-trace/v1](../../../src/CircuitWeave.Verification/IndependentLadder/CpuWindowRuntimeEvidence.cs) используют точные имена полей PascalCase, массивы памяти в base64 и числовой UInt64 Registers со старшим байтом A. Лимит каждого файла составляет 256 КиБ при максимальной глубине 16. StateSha256 связывает трассу с исходными байтами начального состояния. StepSourceSha256 закрепляет исходный файл Step. [Очередь C610](../../TEST_TODO.md#c610--whole-cpu--runtime-evidence)

C611. Пара `--rtl-capture` и `--rtl-capture-sha256` добавляет к этой же команде сверку двух внешних потоков завершения EXT03 с каждым шагом исходной трассы. Reader открывает их по тому же manifest, сверяет исходные отсчёты и публикует отчёт `cw.cpu-window-runtime-inspection/v2` с адресами обоих RTL и наблюдений. Диагностический отказ C607 даёт ноль завершений и отклоняется для этой сверки. Без пары выдаётся v1. Release BuildConfirmed, исполнение `NotRun`. [Очередь C611](../../TEST_TODO.md#c611--whole-cpu--source-and-rtl).
C615. При одном холодном открытии checkpoint команда inspect-cpu-runtime получает раздельные трассы двух HWIR и сверяет каждую с закреплёнными state и trace до отчёта CandidateOnly. Проверка выполняется и без RTL capture. Схемы отчёта и checkpoint сохраняются. Runtime и квалификация NotRun. [Очередь C615](../../TEST_TODO.md#c615--whole-cpu--dual-hwir-replay)

C617. `inspect-cpu-runtime` принимает пару `--retention-report` и `--retention-report-sha256` вместе с закреплёнными state и trace. Reader проверяет точные байты отчёта `cw.cpu-window-retention/v2`, manifest, все pins кандидата, число завершений и сумму циклов для обеих HWIR схем. Отчёт v3 остаётся CandidateOnly. Writer и формат checkpoint сохраняются. Runtime, custody и квалификация требуют внешнего подтверждения. [Очередь C617](../../TEST_TODO.md#c617--whole-cpu--control-storage-and-retention-report)

## Приём наблюдений при preview и retain

C612 позволяет передать в `pipeline preview-cpu-window` и `pipeline retain-cpu-window` полный набор `--runtime-state`, `--runtime-state-sha256`, `--step-trace`, `--step-trace-sha256`. Core сверяет наблюдения с ожидаемыми эффектами до построения HWIR. Отчёт v2 содержит `runtimeEvidence` и вложенный `candidate` v1. Формат checkpoint сохраняется. Host отвечает за владение артефактами попытки. Release BuildConfirmed, исполнение `NotRun`. [Очередь C612](../../TEST_TODO.md#c612--whole-cpu--runtime-admission)
## Подготовка ожиданий CPU

C613 добавляет `pipeline prepare-cpu-expectations`. Команда принимает `--runtime-state`, `--step-trace` и `--artifact-pins` с абсолютными путями и отдельным внешним SHA-256 для каждого файла. Набор `cw.cpu-window-artifact-pins/v1` закрепляет попытку, запрос, snapshot, исходник Step и построчные SHA BIR и карты эффектов. Владелец CPU проверяет `Frames` и `ExpectationSha256` из `cw.cpu-window-expectations/v1` перед preview и retain. Команда не запускает C# и не подтверждает квалификацию.

## Подготовка планов RTL

C620. `pipeline prepare-cpu-rtl` открывает закреплённый checkpoint только для чтения и строит планы обеих HWIR схем. Входы — stage root, manifest SHA, pins и их SHA, явный профиль `start-only`, `first-write`, `all-boundaries` или `missing-high-response`. Ответ PreviewOnly содержит канонические векторы, отдельные TestPlanDigest и TimingContractDigest, SHA исходника и pins HWIR/RTL и invocation. Импорт использует те же профили. Host независимо утверждает план, clock и tool pins и обеспечивает custody до размещения и захвата. Исполнение EDA и runtime NotRun, новый checkpoint не создаётся. [Очередь C620](../../TEST_TODO.md#c620--whole-cpu--rtl-plan-preparation)
