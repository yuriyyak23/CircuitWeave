# Фаза 04 · Циклическое планирование и размещение RAM

## FG-07 · GAP-07 · cyclic loop pipeline

Core Scheduling проверяет ограниченный периодический календарь с фиксированным II, зависимостями между итерациями и отдельными issue, capture, forwarding и commit. Чтение ждёт все потенциально видимые записи. При совпадении адресов сохраняется исходный порядок. Недоказанная дистанция требует консервативного календаря либо отказа.

C618. При нехватке линий записи политика `v1-r1wN` объединяет соседние по порядку исходника записи одной фазы и банка только при попарно несовместимых SSA guards. Сохраняются hazards, версии, приоритет и отдельные намерения записи. Адрес и данные выбираются по pc и guard. Холодное открытие восстанавливает доказательство из закреплённого BIR. Штатный вход `csharp-hls produce --result-format ram-structural-v3 --architecture ram-variants` использует staged policy `v1-r1wN`, а `ram-compilation-v2` открывает закреплённый этап. Отдельное сравнение без BIR отклоняет общий lane с `FG11-WRITE-LANE-PROOF`. Формат схемы прежний. BuildConfirmed, execution/RTL `NotRun`. [Очередь C618](../../TEST_TODO.md#c618--fg-0711--guarded-ram-write-lanes)

## FG-11 · GAP-11 · RAM partitioning, banking и reshaping

Текущий профиль ограничен закреплёнными byte-memory областями и 1D bank plan. `RamInductionAddress` распознаёт поддержанные кольцевые индексы, включая точные узкие truncate/reinterpret/extend и маску. `RamScheduleProjection` проверяет видимость записи и назначение физического порта. Общая разбивка банков и арбитраж остаются открытыми. C608 учитывает деление на константу внутри динамических сдвигов и условий при вычислении периодических адресов. При делении UInt32 на степень двойки анализу достаточно соответствующих битов числителя. Для знакового деления анализ использует полное значение числителя и округление к нулю. Release BuildConfirmed, исполнение `NotRun`. [Очередь C608](../../TEST_TODO.md#c608--fg-0711--периодическое-деление-адреса)

Core и владелец цели подтверждают раскладку, число портов, latency и collision policy. Следующий результат — независимая сверка BIR/HWIR/RTL на совпадающих адресах, wrap и повторном commit, с отказом при неизвестном alias или подмене сертификата. Full-BIR остаётся `CandidateOnly`. [Фаза 03](03-cpu-schedule.md) · [Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)
<a id="c212--fg-03-04-07-11--m13a17--finite-low-mask-induction-rings"></a>

<a id="rw54-общие-линии-записи"></a>

## RW54 · Общие линии записи

T36 дополняет C618 как долг проверки. Сравнить независимые ожидания для раздельных и общих линий в одном банке и фазе. Подтвердить, что при разрешении одной записи mux выбирает её адрес и данные, при обоих false запись отсутствует, а stalls, reset и холодный повтор сохраняют наблюдаемые версии и порядок эффектов. Для пересекающихся или недоказуемых guards сохранить раздельные порты либо штатный отказ. Нужны независимые HWIR/RTL-наблюдения обеих схем; одной разницы числа портов недостаточно. [Очередь C618](../../TEST_TODO.md#c618--fg-0711--guarded-ram-write-lanes)

## T36/RW54 · FG-07/11/14 · парный повтор guarded RAM

`csharp-hls produce --request <json> --request-sha256 <sha> --workspace <dir> --producer-image-sha256 <sha> --producer-source-snapshot-sha256 <sha> --result-format ram-guarded-pair-replay-v1 --architecture temporal --clocked-rtl CandidateOnly --stop-after rtl --stage-store <dir> --memory-bir-format snapshot-bound-v1 --ram-pair-pins <json> --ram-pair-pins-sha256 <sha>` повторно открывает две физические реализации одного BIR. Поддерживается также `snapshot-bound-v2`. Внешний файл pins до 32 KiB содержит schema `circuitweave.ram-guarded-pair-pins/v1`, requestSha256, snapshotSha256, birCheckpointSha256, birSha256 и объекты shared и separate. Каждый содержит architectureCheckpointSha256, hwirCheckpointSha256, hwirSha256, rtlSha256. SHA файла pins задаётся независимо.

Core повторяет `v1-r1w1` и `v1-r1w2` по разным закреплённым HWIR checkpoints. Проверяются одинаковые BIR и контекст запроса, разные физические checkpoints и байты HWIR/RTL. Сопоставляются фазы, банки, logical accesses, версии и hazards. Общая линия должна содержать две записи с различными доказанно несовместимыми guards в одном цикле, раздельный вариант резервирует две линии. Ограничения сравнения составляют 32 фазы, 512 accesses и 16 384 dependencies. Повреждённые pins или отсутствие реального sharing вызывают отказ. Результат `circuitweave.ram-guarded-pair/v1` сохраняет CandidateOnly и logicalEffects=Matched для структуры повторно построенных планов.

SourceReviewed. Независимые HWIR/RTL наблюдения адреса, данных и числа записей при reset, stall и обоих ложных guards остаются NotRun. Владелец kernel предоставляет исходный request и независимые ожидания, Core владеет replay и сертификатом, Host/Linux предоставляет независимые захваты. [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.GuardedRamPair.cs) · [Сравнение](../../../src/CircuitWeave.Orchestration/GuardedRamPairComparison.cs) · [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-pair-replay).
