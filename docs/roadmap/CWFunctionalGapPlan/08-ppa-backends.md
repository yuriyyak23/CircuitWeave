# Фаза 08 · Измеряемый PPA и backend

## FG-13 · target-aware PPA и измеряемый DSE

Core управляет генерацией вариантов и сравнением. `CompareRetainedCpuWindowPhysicalReports` проверяет полные цепочки CW-INT-16 для двух RTL из одного checkpoint. Дельты площади, мощности, setup и hold slack выдаются при совпадении условий цели, такта, ограничений, PDK и инструментов. Результат импорта — `ReportOnly`. Структурные оценки имеют собственные метрики. Фактическое измерение пары и квалификация — `NotRun`.

C609. Команда `pipeline inspect-cpu-physical` повторно открывает пару из одного checkpoint и сравнивает два набора Sky130HD без запуска EDA. Используются те же `--stage-root`, `--manifest-sha256`, `--pins` и `--pins-sha256`, что и в inspect-cpu-window. Для каждой стороны передаются абсолютный путь и независимо закреплённый SHA-256 исходных байтов через `--dedicated-physical`, `--dedicated-physical-sha256`, `--shared-physical` и `--shared-physical-sha256`.

Каждый JSON соответствует [CpuWindowPhysicalReportInput](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.CpuWindowPhysical.cs) с полями `Target`, `Pins`, `Report` и `Chain`. Включить Descriptor и Sky130HdProfile, передать byte[] в base64, enum числом и исключить вычисляемый DeterministicDigest. Лимиты на файл составляют 256 MiB, 16 384 токена и глубину 32. Повторы и неизвестные поля отклоняются. Отчёт `cw.cpu-window-physical-inspection/v1` содержит разности shared минус dedicated при успешной проверке обеих цепочек. Статус ReportOnly ограничен предъявленными отчётами. Связь между RTL и входной сетью синтеза имеет статус Unverified. Release BuildConfirmed, внешние измерения NotRun. [Очередь C609](../../TEST_TODO.md#c609--whole-cpu--physical-inspection).

Следующий результат — EDA-владелец предоставляет два закреплённых набора отчётов и происхождение mapped netlist от точных RTL. Host обеспечивает custody, независимый проверяющий подтверждает метрики и условия сравнения. Studio Integration показывает измерения в области подтверждённого отчёта. Автоматический поиск по измеренному PPA остаётся открытым. [Очередь C586](../../TEST_TODO.md#c586--whole-cpu--fg-1314--reportonly--notrun)

## FG-14 · расширяемые output backends

Core владеет HWIR, backend API и экспортными контрактами. SystemVerilog выдаётся в кандидатном маршруте; CIRCT/MLIR имеют отдельные ограниченные профили. Новые форматы и физические выходы требуют закреплённых producer, reader, версии, цели и инструмента. При отсутствии capability возвращается отказ.

RTL пары Whole CPU поступает в EXT03 через утверждённый ToolBridge. Захват и независимое чтение одной попытки описаны в [фазе 03](03-cpu-schedule.md). Следующая проверка Core и Linux/Host — реальный парный EXT03-запуск и повторное чтение его точных байтов. [Очередь C592](../../TEST_TODO.md#c592--whole-cpu--fg-1314--candidateonly--notrun).

По принятому расширению Architecture 4.0 первая вертикаль — один синхронный регистр из штатного C# входа до native/CIRCT SV parity. Core Backend владеет clocked lowering и допустимым профилем, владелец kernel — входом и таблицей ожидаемых фронтов, Host/Linux — pins инструмента и двумя независимыми captures. Профиль проверяет active-high reset с приоритетом над enable, загрузку по фронту и удержание при enable=0. Clocked CIRCT lowering и parity остаются `NotRun`. [План расширения](architecture-4-circt.md) · [Сценарий и критерии](../../TEST_TODO.md#fg-14--clocked-nativecirct-sv-parity)
