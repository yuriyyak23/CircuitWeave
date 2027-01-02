# Фаза 04 · Циклическое планирование и размещение RAM

<a id="t36rw54--all-bank-reset-image"></a>

### T36/RW54 · All-bank reset image

Opt-in `circuitweave.ram-guarded-vectors/v3` (до 256 KiB) задаёт ordered `bankTargets` (1…4 именованных банков) и полный reset image в `resetBanks`; writes сохраняют исходный порядок v2. FG-11 producer сопоставляет approved order с обеими allocations и reset images с independent inputs. Write-probe plans при vectors/v3 несут allocation-derived `bankTargets`; FG-14 cold reader сверяет их с independent pins и затем проверяет каждый именованный HWIR bank на reset и retirement. Несовпадение даёт `FG14-GUARDED-COVERAGE`. Vectors v1/v2 и прежние probe schemas сохраняют контракт. RTL/VCD scope остаётся selected-bank capture: это не independent all-bank RTL evidence. SourceReviewed, acceptance NotRun. Kernel owner предоставляет reset/commit vectors; Host/Linux — pinned selected-bank captures. [Reader](../../../src/CircuitWeave.Cli/GuardedRamProbeCoverage.cs) · [Очередь](../../TEST_TODO.md#t36rw54--named-bank-history-v3).

<a id="t36rw54--guarded-lane-per-commit"></a>

### T36/RW54 · Guarded lane per commit

Общий reader сверяет exact write step/phase и допускает максимум одного writer на объявленную lane за commit. Нарушение даёт `FG14-GUARDED-COVERAGE`. SourceReviewed, Release BuildConfirmed, acceptance NotRun. Kernel owner предоставляет независимые vectors, Host/Linux — pinned captures. [Очередь](../../TEST_TODO.md#t36rw54--guarded-lane-per-commit).

<a id="fg-0711c618--integer-guard-thresholds"></a>

### FG-07/11/C618 · Целочисленные условия общей полосы записи

Между 7 и 8 нет целого числа, поэтому записи под условиями `x > 7` и `x < 8` могут делить порт. Для пары `(x >= 8) & (y <= 8)` и `x < y` первое условие гарантирует `x >= y`. В обоих случаях `RamGuardExclusion` использует точные SSA-значения в одной фазе. При нехватке портов в `v1-r1w1` планировщик группирует соседние записи одного банка только при попарно несовместимых условиях. Различие адресов может исключить локальную зависимость, но не даёт права на общий порт. Межитерационные зависимости сохраняются.

Core RAM сверяет общий и раздельный варианты по одному BIR. Владелец ядра передаёт исходник и независимые CLR-векторы для границ сравнения. Host/Linux предоставляет отдельные RTL-захваты. SourceReviewed, Release CLI BuildConfirmed, исполнение NotRun. [Очередь C618](../../TEST_TODO.md#fg-0711c618--integer-guard-thresholds).

<a id="fg-0703--bounded-loop-compilation-symbol"></a>

### FG-07/03 · Bounded loop compilation symbol

Builder проверяет принадлежность syntax tree и точный method symbol текущей Compilation до чтения тела и unroll. Чужой символ получает `BIRLOOP0001`. Штатный bounded scalar loop сохраняет прежний профиль. SourceReviewed, CLI Release BuildConfirmed, acceptance NotRun. Владелец frontend предоставляет независимый source/BIR сценарий и чужую Compilation для проверки отказа. [Builder](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralLoopBuilder.cs) · [Очередь](../../TEST_TODO.md#fg-0703--bounded-loop-compilation-symbol).

<a id="t36rw54--vcd-harness-port-bit-order"></a>

### T36/RW54 · VCD harness port bit order

VCD reader требует целые logic/wire/reg сигналы для наблюдаемых TB портов и RAM Q. Объявленный range должен быть descending в порядке битов harness. Несовпадение даёт `FG14-GUARDED-BANK-VCD`. SourceReviewed, CLI Release BuildConfirmed, acceptance NotRun. Host/Linux предоставляет четыре pinned captures и CIRCT cell map; Kernel owner — независимые vectors. [Reader](../../../src/CircuitWeave.Cli/GuardedRamBankVcd.cs) · [Очередь](../../TEST_TODO.md#t36rw54--vcd-harness-port-bit-order).

<a id="t36rw54--guarded-probe-calendar"></a>

### T36/RW54 · FG-04/07/14 · Guarded probe calendar

В профиле без многоцикловых арифметических блоков reader находит такты ожидания по сигналам выборки регистров `cw_read_` и проверяет, что их PC образуют непрерывный хвост физических фаз. После исключения этих тактов сверяются число commits, шаг каждой записи и общий логический путь обеих схем. Для всех банков на каждом завершении сверяется полная история образов с независимыми vectors. HWIR задаёт номера банков, vectors содержат имена целей. Reader требует одно соответствие на всю последовательность и совпадение обеих схем по каждому номеру. Точную привязку имени к символу подтверждает отдельное повторное открытие allocation и BIR.

`GuardedRamRtlInspectCommand` сверяет фазу принятой записи с фактическим pre-edge PC. `ProbeCalendar` использует `RamHwirEdge` для вычисления write mux condition и данных по текущему stimulus и состоянию регистров. Выбранная ячейка и байт должны совпадать с ожидаемым событием, а `Store.Phase` должен соответствовать активному PC. Все next-state значения вычисляются из одного pre-edge состояния. Reset и disabled hold не принимают запись. Enabled edges учитываются до completion в пределах `MaximumEnabledEdges`.

Независимая BIR трасса проверяет фазу, порядок, адрес и данные исходных эффектов. В vectors v2 сохраняется исходный порядок записей между банками. Native/CIRCT captures и mapped netlist остаются отдельными входами проверки.  Владелец CPU предоставляет pinned store phases и независимые ожидания, Host/Linux предоставляет захваты для обеих схем и backend. [Reader](../../../src/CircuitWeave.Cli/GuardedRamRtlInspectCommand.cs) · [HWIR edge](../../../src/CircuitWeave.Orchestration/RamHwirEdge.cs) · [BIR trace](../../../src/CircuitWeave.Cli/GuardedRamTrace.cs)

`GuardedRamBankWrites` проверяет физические write mux всех банков, включая запись прежнего значения байта. Внешний RTL probe наблюдает один выбранный банк. `GuardedRamProbeCoverage` сопоставляет логический путь с заявленным числом commits, шагами записей в vectors и флагами обоих writers и отсутствия записи для каждой lane. Shared и separate должны иметь одинаковый логический путь. `CheckSequence` проверяет эти условия на enabled edges с учётом reset и hold. Timing receipt при передаче через `--probe-timing` проверяется отдельно по pins плана и имеет статус CandidateOnly. Он не подтверждает физический sharing или внешнее исполнение.  [Bank writes](../../../src/CircuitWeave.Cli/GuardedRamBankWrites.cs) · [Coverage](../../../src/CircuitWeave.Cli/GuardedRamProbeCoverage.cs) · [Timing](../../../src/CircuitWeave.Cli/GuardedRamProbeTiming.cs)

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

`RomDecisionPlan` проверяет add/sub/xor с индексом, умноженным на степень двойки больше единицы. Кандидат принимается только если совпадают все ROM слова по ширине результата и его оценочная стоимость строго меньше действующего плана. Для равной стоимости сохраняется прежний план. Среди новых равных вариантов порядок выбора add, sub, xor. `RomHwirExpansion` применяет выбранный opcode и multiplier в CIRCT scalar, clocked и hierarchical lowering. Native SV ROM emitter сохраняет прежнюю семантику.  Следующий результат — pinned ROM source и exhaustive independent words с проверкой выбранного HWIR и отказов на несовпадении/равной стоимости. [Scaled XOR очередь](../../TEST_TODO.md#fg-11--scaled-xor-rom) · [Descending stride очередь](../../TEST_TODO.md#fg-11--descending-rom-stride)

<a id="fg-11--shifted-masked-xor-rom"></a>

Для bounded basis XOR планировщик также проверяет форму `basis ^ ((index & selector) << shift)`. Он выводит selector из различий с базовым словом и подтверждает точное совпадение каждого ROM entry с сохранением result width. Ширина результата ограничена 1..64; shift строго положительный и меньше ширины результата, поэтому power-of-two multiplier остаётся представимым в этой ширине. `RomDecisionPlan` выбирает этот кандидат только при строгом выигрыше по фактическому числу HWIR nodes, включая mask/multiply и zero guard; при равной цене остаётся прежний план. `RomHwirExpansion` сохраняет ширину при `and`, затем выполняет width-preserving power-of-two `mul` перед XOR. Проверка OOB продолжает использовать исходный unsigned address до сужения.  Следующий результат — exhaustive independent words, node-count comparison и OOB expectations. [Очередь](../../TEST_TODO.md#fg-11--shifted-masked-xor-rom)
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

Холодный reader классифицирует служебные порты по точным именам cw_write_N, сгенерированным для выбранного банка. Обычный выход cw_write_result допустим. Совпадение с одним из сгенерированных имён приводит к отказу. Текущий probe выдаёт 10 бит события на ячейку. Добавление 8 бит состояния на каждую из 16 ячеек потребовало бы 288 бит ещё до выхода результата при лимите EXT03 256 бит.  Следующий результат — независимая проверка принятого имени с общим prefix и отказа при настоящем collision; post-edge bank-state evidence остаётся отдельным входом. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-probe-port-names)

## T36/RW54 · FG-07/11/14 · независимое post-edge bank observation

`inspect-guarded-ram-circt-probe-parity` принимает необязательные `--bank-observation <json> --bank-observation-sha256 <pin>`. Reader проверяет отдельный JSON до 2 MiB со схемой `circuitweave.ram-guarded-bank-observation/v1`, plan SHA и выбранным bank. Для каждого из четырёх capture sides — shared native, separate native, shared CIRCT и separate CIRCT — observation содержит capture SHA, RTL SHA, invocation SHA и post-edge snapshots. Reader начинает от reset image, восстановленного из pinned HWIR, применяет только checked write-probe events при `enable=1` и reset image при reset, после чего сравнивает полный byte state каждой rising edge. Возвращаемый `matchedBankEdges` разделён по четырём сторонам.

Independent post-edge Q observation producer и внешний обмен пока pending. Reader принимает только независимо закреплённые snapshots; проверка Q, schema, lineage и state replay доступна на Core. Вместе с ограничением 256 output bits сохраняется размерная граница: 16 cells × (10 probe event bits + 8 state bits) = 288 bits до result output.  Kernel/Host предоставляет четыре pinned post-edge snapshot streams; target/RTL owner обеспечивает capture lineage. Следующий результат — независимое Q producer и холодный inspection при acceptance/hold/reset и mutation всех четырёх bindings. [Reader](../../../src/CircuitWeave.Cli/GuardedRamBankObservation.cs) · [CLI](../../../src/CircuitWeave.Cli/GuardedRamCirctParityCommand.cs) · [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-bank-observation-v1)

## T36/RW54 · FG-07/11/14 · guarded RAM probe waveforms

`--probe-vcd true` является opt-in для `prepare-guarded-ram-circt-probe-parity` и `inspect-guarded-ram-circt-probe-parity`. SDK `CaptureGuardedRamCirctProbeParityAsync(..., captureVcd: true, ...)` возвращает четыре исходных `.vcd` byte arrays с ключами сторон, рядом с четырьмя существующими JSON capture receipts. Каждый VCD ограничен 4 MiB; receipt при запросе waveform несёт `waveformSha256`. Cold reader связывает подготовленные harness и VCD pin с соответствующим capture, а provider проверяет top-level output declarations и наличие recorded value для каждого выхода.

Провайдер структурно проверяет объявление, ширину и наличие значения каждого выхода в верхней области VCD. Для проверки Q нужна подтверждённая привязка физических сигналов к ячейкам и отдельный bank-observation sidecar. Host/Linux владеет утверждёнными инструментами и четырьмя захватами. Core владеет привязкой harness и холодным reader.  [Capture API](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.GuardedRamCirctParity.cs) · [Provider](../../../src/CircuitWeave.Verification/External/Simulation/IcarusVectorSimulationProvider.cs) · [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-probe-waveforms-v1)

<a id="t36rw54--rising-slot-bank-q"></a>
<a id="t36rw54--falling-slot-bank-q"></a>

## T36/RW54 · FG-07/11/14 · guarded RAM bank VCD map v1

Opt-in inspection принимает `--probe-vcd true`, `--bank-waveform-map <json> --bank-waveform-map-sha256 <pin>` и отдельные `--shared-vcd`, `--separate-vcd`, `--shared-circt-vcd`, `--separate-circt-vcd` с отдельными pins. Map schema `circuitweave.ram-guarded-bank-vcd-map/v1` связывает plan SHA, bank и каждую сторону с RTL SHA и упорядоченными полными cell signal paths. Native paths сверяются с точной структурой wrapper. CIRCT paths задаются явно в map, но независимые CIRCT path map, intended pinned VCD set и acceptance пока отсутствуют.

Reader связывает VCD pins с `waveformSha256` соответствующего Host capture и проверяет 1 ps timescale, planned top-level inputs, clock и framed outputs по каждому stimulus slot. Post-edge bank snapshots сверяются с моделью записи, top-level transcript — с capture. Scope ограничен selected-bank VCD, pins Host capture, RTL и map. Физический sampler и mapped sharing требуют отдельных свидетельств. SourceReviewed, CLI Release BuildConfirmed, Host/Linux предоставляет четыре approved captures и CIRCT cell map, Core владеет cold reader. Acceptance NotRun. [Initial dump/reset](#t36rw54--initial-reset-vcd) · [Rising slot Q](../../TEST_TODO.md#t36rw54--rising-slot-bank-q) · [Falling slot Q](../../TEST_TODO.md#t36rw54--falling-slot-bank-q) · [Falling slot probe output](#t36rw54--falling-slot-probe-output) · [Reader](../../../src/CircuitWeave.Cli/GuardedRamBankVcd.cs) · [CLI](../../../src/CircuitWeave.Cli/GuardedRamCirctParityCommand.cs) · [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-vcd-port-reconciliation)

<a id="t36rw54--falling-slot-probe-output"></a>

### T36/RW54 · Falling-slot public probe output

На падающем слоте публичные зарегистрированные выходы держат прежнее значение до конца интервала. Переход с восстановлением до stdout-отсчёта даёт `FG14-GUARDED-BANK-VCD`; повторная запись того же значения разрешена. [Очередь](../../TEST_TODO.md#t36rw54--falling-slot-probe-output)

<a id="t36rw54--initial-reset-vcd"></a>

### T36/RW54 · Initial VCD dump and reset

Первый `$dumpvars` задаёт каждый наблюдаемый VCD ID ровно один раз, включая общий ID допустимых алиасов. Пропущенный ID, повторная инициализация или обновление до блока дают `FG14-GUARDED-BANK-VCD`. После блока ячейка Q может один раз установиться в известное значение на каждом растущем слоте, включая первый reset. На падающем слоте Q удерживается. [Очередь](../../TEST_TODO.md#t36rw54--initial-reset-vcd)

<a id="t36rw54--public-state-probe-v2"></a>

<a id="t36rw54--bank-vector-declarations"></a>

Проверка VCD требует, чтобы каждый выбранный Q был объявлен как `reg`, `wire` или `logic` шириной 8 бит, с необязательным диапазоном `[7:0]`. Скалярное изменение выбранного многобитного сигнала отклоняется. Сокращённая векторная запись `b1` допустима. Диагностика отказа — `FG14-GUARDED-BANK-VCD`.  Host/Linux предоставляет четыре pinned VCD и независимую карту ячеек CIRCT. [Reader](../../../src/CircuitWeave.Cli/GuardedRamBankVcd.cs) · [Очередь](../../TEST_TODO.md#t36rw54--bank-vector-declarations).

<a id="t36rw54--vcd-header-directives"></a>

VCD header reader принимает metadata directives `$date`, `$version`, `$comment` и один `$timescale`. Metadata может занимать несколько строк и не участвует в поиске signal declarations. Timescale должен быть ровно 1 ps в форме `1ps` или `1 ps`. Дубликат timescale, незакрытая metadata, посторонняя header directive или неверная шкала времени приводят к `FG14-GUARDED-BANK-VCD`.  [Reader](../../../src/CircuitWeave.Cli/GuardedRamBankVcd.cs) · [Очередь](../../TEST_TODO.md#t36rw54--vcd-header-directives).

Объявленная ширина VCD должна быть положительной. Все объявления одного выбранного identifier, включая ненаблюдаемые aliases в любом порядке, должны иметь одинаковую ширину. Конфликт даёт `FG14-GUARDED-BANK-VCD` до чтения значений. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. [Очередь](../../TEST_TODO.md#t36rw54--vcd-selected-alias-widths).

<a id="t36rw54--vcd-internal-value-encoding"></a>

Reader проверяет binary tokens и declared width также у объявленных, но ненаблюдаемых identifiers; значения `X/Z` допустимы. Некорректный binary token или UTF-8 получает `FG14-GUARDED-BANK-VCD`. SourceReviewed, acceptance NotRun. [Reader](../../../src/CircuitWeave.Cli/GuardedRamBankVcd.cs) · [Очередь](../../TEST_TODO.md#t36rw54--vcd-internal-value-encoding).

## T36/RW54 · FG-07/11/14 · public state probe v2

`--result-format ram-guarded-pair-write-probe-plan-v2` выдаёт `circuitweave.ram-guarded-pair-write-probe-plan/v2` со scope `return-valid-write-state-probe`. Native и CIRCT используют существующие `cw_write_N` с 10 битами на ячейку. Биты [9:8] содержат зарегистрированные write-intent flags, [7:0] — фактический Q ячейки. Это сохраняет ширину probe и позволяет предъявить полный банк из 16 ячеек в пределах EXT03. План связывает reset image с исходными регистрами. Проверка сопоставляет независимые store events и полные bank snapshots на фронтах, включая удержание на low, reset и hold. Формат v1 сохраняет схему и байтовое представление.

 Проверка независимых captures для v3 и физического sharing описана в [v3](#t36rw54--public-intent-and-state-probe-v3). V2 сохраняет прежнюю схему и bytes. [Очередь](../../TEST_TODO.md#t36rw54--public-state-probe-v2)

<a id="t36rw54--public-state-capture-report-v2"></a>

Для state probe `inspect-guarded-ram-rtl` и `inspect-guarded-ram-circt-probe-parity` добавляют `capturedBankState` в отчёты v2. Native отчёт содержит две стороны, CIRCT parity — четыре. После `ReplaySingle` проверенные stdout samples проецируются в per-side RTL и invocation SHA, `resetBank`, post-edge Q snapshots (base64) и write events с rising-edge index, cell и `postEdgeData`. Scope `registered-write-flags-and-post-edge-q` описывает зарегистрированные флаги и состояние после фронта. Независимые pre-edge write data относятся к отдельному v1 probe.  Host/Linux предоставляет внешние captures и pins. [Projection](../../../src/CircuitWeave.Cli/GuardedRamCapturedState.cs) · [Очередь](../../TEST_TODO.md#t36rw54--public-state-capture-report-v2)

<a id="t36rw54--public-intent-and-state-probe-v3"></a>

## T36/RW54 · FG-07/11/14 · public intent and state probe v3

`--result-format ram-guarded-pair-write-probe-plan-v3` выдаёт scope `return-valid-write-intent-state-probe`. Вместе с Q и flags из v2 выводится `cw_write_intent[13:0]`. Биты [7:0] содержат выбранные pre-edge write data, [11:8] — cell, [12] — valid, [13] — collision. Зарегистрированная выборка очищается при reset или disabled edge. Collision при нескольких активных ячейках или двойной записи одной ячейки отклоняется. Для 16 ячеек probe занимает 174 бита, общий выход — до 239 бит. V1/v2 сохраняют прежние bytes и schemas.

Native и CIRCT prepare/inspect и timing receipt связывают v3 с закреплённым планом. `capturedBankState` проецирует проверенные samples с `preEdgeData`, `postEdgeData`, write events и полными post-edge Q snapshots выбранного банка. Reader сверяет intent, независимые store events, reset, hold и запись. Host/Linux предоставляет четыре отдельные capture с независимыми pins: shared/separate × native/CIRCT. Их parity не доказывает физический sharing. Для такого вывода нужны mapped netlist и отчёты той же попытки с одинаковыми constraints и tool pins. [PPA](08-ppa-backends.md) · [План](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.GuardedRamPair.cs) · [Проекция](../../../src/CircuitWeave.Cli/GuardedRamCapturedState.cs) · [Очередь](../../TEST_TODO.md#t36rw54--public-intent-and-state-probe-v3)

### FG-11 · Masked XOR ROM

Для `basis ^ (index & selector)` планировщик вычисляет selector побитовым OR всех различий с первым словом и сверяет каждое слово. Две константы и две операции должны стоить меньше текущего решения с учётом преобразований и проверки адреса. Потребитель RomHwirExpansion сохраняет проверку исходного адреса. SourceReviewed, Release CLI BuildConfirmed. Владелец kernel предоставляет эталон, Host/Linux — независимые захваты. [Приёмка NotRun](../../TEST_TODO.md#fg-11--masked-xor-rom)
