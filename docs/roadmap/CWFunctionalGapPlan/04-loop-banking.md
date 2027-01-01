# Фаза 04 · Циклическое планирование и размещение RAM

## FG-07 · GAP-07 · cyclic loop pipeline

Core Scheduling проверяет ограниченный периодический календарь с фиксированным II, зависимостями между итерациями и отдельными issue, capture, forwarding и commit. Чтение ждёт все потенциально видимые записи. При совпадении адресов сохраняется исходный порядок. Недоказанная дистанция требует консервативного календаря либо отказа.

C618. Политика `v1-r1wN` объединяет записи одного банка и фазы только при доказанной попарной несовместимости SSA guards. Сохраняются отдельные эффекты, приоритет, hazards и memory versions. Штатный вход `csharp-hls produce --result-format ram-structural-v4 --architecture ram-variants` формирует размещение; `ram-compilation-v2` повторно открывает закреплённые стадии. Без BIR общий lane отклоняется с `FG11-WRITE-LANE-PROOF`. SourceReviewed и Release BuildConfirmed согласно C618; независимые сценарии, исполнение и квалификация остаются NotRun. [Очередь C618](../../TEST_TODO.md#c618--fg-0711--guarded-ram-write-lanes)

## T18 · FG-07 · ограниченное вычитание индексов и длины Copy

Для динамических аргументов `Array.Copy` range analysis принимает встроенное вычитание одинаковых Int32/UInt32 только при доказанных границах `0 <= rightLower <= rightUpper <= leftLower <= leftUpper <= 16`. Checked-форма требует существующего доказательства promoted arithmetic. Например, `((x & 7) + 8) - (y & 7)` имеет максимум 15. При пересекающихся диапазонах без отдельного доказательства сохраняется отказ. Backing extent и snapshot-чтения до записей проверяются отдельно. SourceReviewed, Release BuildConfirmed, приёмка NotRun. [Очередь](../../TEST_TODO.md#t18--bounded-copy-range-subtraction)
## FG-11 · GAP-11 · RAM partitioning, banking и reshaping

Текущий профиль ограничен закреплёнными byte-memory областями и 1D bank plan. `RamInductionAddress` распознаёт поддержанные кольцевые индексы, включая точные узкие truncate/reinterpret/extend и маску. `RamScheduleProjection` проверяет видимость записи и назначение физического порта. Общая разбивка банков и арбитраж остаются открытыми. C608 учитывает деление на константу внутри динамических сдвигов и условий при вычислении периодических адресов. При делении UInt32 на степень двойки анализу достаточно соответствующих битов числителя. Для знакового деления анализ использует полное значение числителя и округление к нулю. C608 SourceReviewed и Release BuildConfirmed; execution NotRun. [Очередь C608](../../TEST_TODO.md#c608--fg-0711--периодическое-деление-адреса)

<a id="fg-11--descending-rom-stride"></a>

## FG-11 · scaled ROM stride and XOR

Для таблиц до 256 слов Core также проверяет формулы `index & mask` и `index | basis` на всей области ROM. Маска AND равна побитовому OR всех слов, константа OR равна первому слову. При совпадении цены с действующим деревом оно сохраняется. Проверка выхода за границы использует исходный беззнаковый адрес до сужения, результат вне диапазона равен нулю. SourceReviewed, Release CLI BuildConfirmed. Владелец kernel предоставляет независимые значения CLR, Host/Linux — захваты обоих RTL. [Проверка масок](../../TEST_TODO.md#fg-11--rom-address-masks)

`RomDecisionPlan` проверяет add/sub/xor с индексом, умноженным на степень двойки больше единицы. Кандидат принимается только если совпадают все ROM слова по ширине результата и его оценочная стоимость строго меньше действующего плана. Для равной стоимости сохраняется прежний план. Среди новых равных вариантов порядок выбора add, sub, xor. `RomHwirExpansion` применяет выбранный opcode и multiplier в CIRCT scalar, clocked и hierarchical lowering. Native SV ROM emitter сохраняет прежнюю семантику. SourceReviewed, acceptance NotRun. Следующий результат — pinned ROM source и exhaustive independent words с проверкой выбранного HWIR и отказов на несовпадении/равной стоимости. [Scaled XOR очередь](../../TEST_TODO.md#fg-11--scaled-xor-rom) · [Descending stride очередь](../../TEST_TODO.md#fg-11--descending-rom-stride)
Core и владелец цели подтверждают раскладку, число портов, latency и collision policy. Следующий результат — независимая сверка BIR/HWIR/RTL на совпадающих адресах, wrap и повторном commit, с отказом при неизвестном alias или подмене сертификата. Full-BIR остаётся `CandidateOnly`. [Фаза 03](03-cpu-schedule.md) · [Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)
<a id="c212--fg-03-04-07-11--m13a17--finite-low-mask-induction-rings"></a>

<a id="rw54-общие-линии-записи"></a>

## RW54 · Общие линии записи

T36 дополняет C618 как долг проверки. Сравнить независимые ожидания для раздельных и общих линий в одном банке и фазе. Подтвердить, что при разрешении одной записи mux выбирает её адрес и данные, при обоих false запись отсутствует, а stalls, reset и холодный повтор сохраняют наблюдаемые версии и порядок эффектов. Для пересекающихся или недоказуемых guards сохранить раздельные порты либо штатный отказ. Нужны независимые HWIR/RTL-наблюдения обеих схем; одной разницы числа портов недостаточно. [Очередь C618](../../TEST_TODO.md#c618--fg-0711--guarded-ram-write-lanes)

## T36/RW54 · FG-07/11/14 · парный повтор guarded RAM

`csharp-hls produce --request <json> --request-sha256 <sha> --workspace <dir> --producer-image-sha256 <sha> --producer-source-snapshot-sha256 <sha> --result-format ram-guarded-pair-replay-v1 --architecture temporal --clocked-rtl CandidateOnly --stop-after rtl --stage-store <dir> --memory-bir-format snapshot-bound-v1 --ram-pair-pins <json> --ram-pair-pins-sha256 <sha>` повторно открывает две физические реализации одного BIR. Поддерживается также `snapshot-bound-v2`. Внешний файл pins до 32 KiB содержит schema `circuitweave.ram-guarded-pair-pins/v1`, requestSha256, snapshotSha256, birCheckpointSha256, birSha256 и объекты shared и separate. Каждый содержит architectureCheckpointSha256, hwirCheckpointSha256, hwirSha256, rtlSha256. SHA файла pins задаётся независимо.

Core повторяет `v1-r1w1` и `v1-r1w2` по разным закреплённым HWIR checkpoints. Проверяются одинаковые BIR и контекст запроса, разные физические checkpoints и байты HWIR/RTL. Сопоставляются фазы, банки, logical accesses, версии и hazards. Общая линия должна содержать две записи с различными доказанно несовместимыми guards в одном цикле, раздельный вариант резервирует две линии. Ограничения сравнения составляют 32 фазы, 512 accesses и 16 384 dependencies. Повреждённые pins или отсутствие реального sharing вызывают отказ. Результат `circuitweave.ram-guarded-pair/v1` сохраняет CandidateOnly и logicalEffects=Matched для структуры повторно построенных планов.

SourceReviewed. Независимые HWIR/RTL наблюдения адреса, данных и числа записей при reset, stall и обоих ложных guards остаются NotRun. Владелец kernel предоставляет исходный request и независимые ожидания, Core владеет replay и сертификатом, Host/Linux предоставляет независимые захваты. [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.GuardedRamPair.cs) · [Сравнение](../../../src/CircuitWeave.Orchestration/GuardedRamPairComparison.cs) · [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-pair-replay).

RW54 · FG-07/11. После `BindMemoryPorts` планировщик проверяет каждый общий write lane по порядку эффектов BIR. Повторно использует `program.Orders` либо результат `TransactionMemoryVersions.Check` и сверяет банк, адрес, данные, guard и входную и выходную версии каждой записи. Для каждой пары требуется `WritesDisjoint`; несовпадение или отсутствие доказательства приводит к отказу. Проверка не устанавливает результат холодного открытия. SourceReviewed, приёмка NotRun. [Очередь RW54](../../TEST_TODO.md#rw54--shared-write-lane-recheck).

## T36/RW54 · FG-04/07/11/14 · холодная трасса пары

В предыдущем вызове заменить формат на `ram-guarded-pair-trace-v1` и добавить `--ram-pair-vectors <json> --ram-pair-vectors-sha256 <sha>` вместе с закреплёнными `--ram-pair-pins` и `--ram-pair-pins-sha256`. Схема входа `circuitweave.ram-guarded-vectors/v1` связывает pinsSha256 с файлом pins и содержит transactions с inputs, resultBits, banks, fields и упорядоченными writes (step, phase, bank, order, address, data). Пределы 256 KiB, 1–64 транзакции и 4096 физических фронтов на схему. Результат `circuitweave.ram-guarded-pair-trace/v1` остаётся CandidateOnly.

Cold reader повторно открывает обе реализации из закреплённых стадий. При reset проверяется восстановление после незавершённого запуска, при stall состояние удерживается. На commit сверяются порядок, адрес и данные записей с независимым вектором, затем результат, поля и образы банков. HWIR trace проходит цепочки физических mux до собственного регистра каждой ячейки и сравнивает активные ступени с BIR guard/address/data, включая запись прежнего значения. Общая линия должна показать оба отдельных исхода и оба false; пересечение guards и лишние записи отклоняются. Сравнение версий охватывает промежуточные чтения и свежие SSA-версии.

SourceReviewed. Независимые входы и oracle предоставляет владелец kernel. Реальное RTL-исполнение и публикация остаются NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-pair-trace-v1)

## T36/RW54 · FG-11/14 · план RTL пары

Для того же вызова с pins и vectors выбрать `--result-format ram-guarded-pair-rtl-plan-v1`. После сверки BIR/HWIR результат `circuitweave.ram-guarded-pair-rtl-plan/v1` содержит для каждой схемы точные байты RTL, SHA RTL, плана, clock, harness и driver, а также сценарий и число samples. План включает reset и hold; наблюдаемая область `return-valid` охватывает completion и result, включая удержание между фронтами. Независимый вектор задаёт результат транзакции и порядок записей для предварительной сверки. План готовит вход для внешнего запуска, RTL simulation и publication остаются NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-rtl-plan-v1)

Для внешнего обмена использовать `csharp-hls prepare-guarded-ram-rtl` с независимо закреплёнными `--plan`, `--vectors`, `--host-profile` и SHA каждого файла. `inspect-guarded-ram-rtl` принимает те же входы и `--shared-capture`, `--separate-capture` с SHA каждого захвата. Host profile привязан к плану и закрепляет пути и tool pins. Запрос каждой стороны использует собственные candidate.sv и рабочий каталог, общий исходный файл vectors.json с SHA векторов. Холодное чтение сверяет байты и digests плана, clock, harness и driver, затем воспроизводит оба наблюдения с раздельными tool invocation audits. В результате `circuitweave.ram-guarded-rtl-inspection/v1` область return-valid может получить Matched. Внутренние записи RTL, публикация и квалификация остаются NotRun. Внешний запуск требует Host approval и независимых захватов.

Векторы `circuitweave.ram-guarded-vectors/v2` задают writes в исходном порядке BIR между банками одной фазы. V1 сохраняет прежний порядок по банкам. inputs и resultBits передаются как беззнаковые битовые представления в пределах ширины порта, включая знаковые значения. SourceReviewed, внешний обмен NotRun. [Очередь reader](../../TEST_TODO.md#t36rw54--guarded-ram-rtl-receipt-reader-v1)

`CSharpHlsCompileService.CaptureGuardedRamRtlAsync` принимает закреплённые план, vectors, Host profile и approved bridge на Linux. До запуска обеих схем проверяются заранее размещённые `shared/vectors.json`, `shared/candidate.sv` и соответствующие файлы `separate` под Host workspace. Общий reader связывает SHA и ABI стимулов с запусками, reset и hold. Провайдер использует закреплённые iverilog/vvp через bridge. Первый захват проходит холодную сверку до второго запуска, затем проверяется пара. Метод возвращает байты двух observations для независимого закрепления и `inspect-guarded-ram-rtl`. ReaderReady и WriterReady относятся к коду передачи. Фактический Host/Linux запуск и обмен захватами остаются NotRun. [Очередь Host capture](../../TEST_TODO.md#t36rw54--guarded-ram-rtl-host-capture-v1)

## T36/RW54 · FG-07/11/14 · write-probe

`--result-format ram-guarded-pair-write-probe-plan-v1` выбирает один полный банк с 1–16 байтами и добавляет наблюдение записей к return-valid. Схема плана `circuitweave.ram-guarded-pair-write-probe-plan/v1` закрепляет банк, число ячеек и HWIR обеих сторон. Холодный reader восстанавливает native SV и wrapper из проверенного canonical HWIR и сравнивает точные байты. Поля `cw_write_N` содержат по ячейкам данные, бит события и бит дублирования. Лишнее событие, дублирование, неверные адрес или данные и запись при reset/hold отклоняются, включая запись прежнего значения.

Тот же `CaptureGuardedRamRtlAsync` на Linux и `inspect-guarded-ram-rtl` используют закреплённые план, vectors и Host profile для обеих схем. Сверка событий опирается на независимый порядок записей выбранного банка. SourceReviewed, внешнее RTL-исполнение и обмен NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-write-probe-v1)
