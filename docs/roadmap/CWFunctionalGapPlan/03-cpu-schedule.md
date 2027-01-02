# Фаза 03 · Планирование FU, памяти и retirement

## FG-05 · GAP-05 — multi-opcode FU и resource sharing

Core Scheduling и HWIR отвечают за привязку операций BIR к ресурсам цели. `HardwareVariantCompiler` принимает `Cpu8080P0AllocationCatalog` для одиночной сборки, пакетных вариантов и поиска совместимого checkpoint. Каталог задаёт типы операций, ёмкость, задержки, занятость, II и ресурсы мультиплексоров.

`ConditionalUnitAllocation` объединяет совместимые чистые взаимоисключающие операции с единственным потребителем. Поддерживаемые формы включают сравнения, сдвиги, унарные операции и преобразования разрядности. При объединении сохраняются исходные идентификаторы операций, порядок и типы операндов, знаковость и маски сдвигов. При недостатке ресурсов или доказательств сохраняется исходное размещение. [Привязка FU](../../../src/CircuitWeave.Orchestration/ConditionalUnitAllocation.cs)

<a id="fg-0506a06--net-fu-route-capacity"></a>

### FG-05/06 · A06/C552 — Net capacity for FU operand routes

Capacity is checked after accounting for the complete rewrite in each declared pool. The rewrite releases one mutually exclusive arm and the result Select, then charges each inserted operand route against its typed Select pool. For example, two signed Int32 comparisons share a comparator pool of capacity two while their Boolean result Select uses a separate pool of capacity one. If one Int32 operand mux is routed through that comparator pool, the rewrite releases one comparison reservation and adds one typed Select reservation there. The Boolean Select reservation is released. The transformation is admitted only when it reduces demand in an already overloaded pool and no pool that was within capacity becomes overloaded. If any pool fails the net check, the original placement is retained. The source schema and pins are unchanged. SourceReviewed, Release CLI BuildConfirmed with 2200 warnings and 0 errors, acceptance NotRun. The next independent result is the C552 branch-value and RTL replay with one-pool pressure, the shared comparator pool and a typed refusal when net capacity fails. [Queue](../../TEST_TODO.md#fg-0506a06--net-fu-route-capacity)

<a id="fg-0506t12--unsigned-logical-shift-bir"></a>

### FG-05/06 · T12 — Unsigned logical shift through typed BIR

Exact built-in unsigned `uint` and `ulong` `>>>` requests use the existing typed `ShiftRight` BIR form, matching unsigned `>>`. The signed qualifier retains its previously admitted direct-lowering path. `ConditionalUnitAllocation` can therefore share mutually exclusive unsigned `>>` and `>>>` operations when their typed signatures, data types and FU profiles match. The existing Int32 shift-count input and width-specific 5/6-bit mask are preserved. SourceReviewed, Release CLI BuildConfirmed with 2200 warnings and 0 errors, acceptance NotRun. The next independent result is exact BIR/HWIR and RTL comparison with CLR values, count boundaries and preservation of the previously admitted signed direct path. [Queue](../../TEST_TODO.md#fg-0506t12--unsigned-logical-shift-bir)

<a id="fg-0506t12--fixed-shift-wiring"></a>

### FG-05/06/T12 — Fixed shift wiring

The shared shift-chain matcher also runs in `FixedPipelinePlan.Build` after conditional allocation and before CSE/forwarding. It checks signed and unsigned 32/64-bit `ShiftLeft` and `ShiftRight`, exact Int32 count and data identities, required bitcast wrappers, zero extension only for 64-bit counts, and the exact operation opcode with its 5/6-bit mask. Conditional allocation still requires private auxiliary nodes. The verifier requires auxiliary nodes to stay unscheduled. SourceReviewed, Release CLI BuildConfirmed with 2200 warnings and 0 errors, acceptance NotRun. The next independent result is all four data types across both directions, count boundaries including negative values, and exact refusal on mutated wrapper, extension, operand or mask. [Queue](../../TEST_TODO.md#fg-0506t12--fixed-shift-wiring)

<a id="fg-0506a06--fixed-conversion-wiring"></a>

### FG-05/06/A06 — Fixed conversion wiring

`ConditionalUnitAllocation` and `FixedPipelinePlan.Build` share one exact integral-conversion matcher. Before CSE, it verifies the BIR conversion kind and exact source/result types and source ID against `sext`, `zext`, `trunc` or `bitcast`. Signedness-changing widening also requires the expected private-result `bitcast` wrapper around the widening node. The exact BIR signature disambiguates `char` from `ushort`, which share the same 16-bit HWIR representation. Allocation retains its private-auxiliary requirement and FixedPipeline requires auxiliary nodes to be unscheduled. SourceReviewed, Release CLI BuildConfirmed with 2200 warnings and 0 errors, acceptance NotRun. The next independent result covers widening, narrowing, reinterpretation, signedness bridges and char/ushort, with mutations for source ID, type, opcode and wrapper. [Queue](../../TEST_TODO.md#fg-0506a06--fixed-conversion-wiring)

## FG-06 · GAP-06 — scheduling BIR, FU и задержек памяти

`ScheduleProblemBuilder` строит граф зависимостей SSA и принимает явные ограничения портов. Проверяющий сертификата сверяет намерение BIR, размещение, зависимости, ёмкость, занятость и время готовности результата. `StepStaScheduleV1.CreateSerial` использует один общий ресурс памяти 1R/1W с handshake, задержку чтения 0…30 тактов, немедленный commit записи и II от задержки чтения плюс 2 до 32. Аппаратное расписание и архитектурные T-состояния учитываются раздельно. Для циклической RAM действуют ограничения [фазы 04](04-loop-banking.md).

<a id="fg-0506a06--fixed-negation-wiring"></a>

### FG-05/06/A06 — Fixed unary negation wiring

`FixedPipelinePlan` проверяет `Negate:Int32` и `Negate:Int64` тем же `MatchNegation`, что используется в `ConditionalUnitAllocation`. Допускается только точный BIR operand во втором входе `sub(0, value)`, private zero-константа того же signed типа, `Wrap` overflow и отсутствие fault semantics; BIR signature должна совпасть точно. При расхождении fixed путь отказывает с `Fixed HWIR negation differs from the BIR projection` до forwarding. Для общего FU сохраняются прежние проверки private zero auxiliary node. Штатный вход `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`. SourceReviewed, Release CLI BuildConfirmed (2203 warnings, 0 errors), acceptance NotRun. [Queue](../../TEST_TODO.md#fg-0506a06--fixed-negation-wiring)
<a id="fg-06a07--fixed-value-dependence-reconciliation"></a>

### FG-06/A07 — Fixed value-dependence reconciliation

`FixedPipelinePlan.Build` requires the projection and certificate problem to have the same operation IDs and exact typed Value edge set. It also walks each physical scheduled-root operand through auxiliary HWIR nodes and compares the resulting producer/consumer frontier with those Value edges before CSE aliasing and forwarding. Constants and root inputs are leaves. Casts, negation wrappers, shift masks, muxes, ROM address cones and ConditionalUnitAllocation routes remain supported when their scheduled root frontier matches the BIR graph. No timing, default or schema changes. SourceReviewed, acceptance NotRun. [Queue](../../TEST_TODO.md#fg-06a07--fixed-value-dependence-reconciliation)

<a id="fg-06a07--fixed-direct-operand-identity"></a>
<a id="fg-06a07--fixed-direct-operation-types"></a>

### FG-06/A07 — Fixed direct operand identity

For directly lowered nodes, `FixedPipelinePlan.Build` checks exact projected intermediate result type, Wrap overflow mode, no fault semantics, physical opcode and ordered operands for Add, Subtract, Multiply, And, Or, Xor, Not, Select and RomRead. Formal operands resolve by exact input-port ordinal and constants by value identity. A synthesized route Select uses its actual typed route result, such as an Int32 shift count. Projection result types are internal JsonIgnore data and are recovered from current admission at cold reopen. Unrecognized direct signatures refuse. The existing scheduled-root frontier check remains responsible for auxiliary chains and conditional rewrites. SourceReviewed, Release CLI BuildConfirmed (1130 warnings, 0 errors), acceptance NotRun. The next independent result is a CLR/HWIR comparison that permutes operands and substitutes type, overflow/fault mode or ROM address, then checks exact refusal while confirming commutative operations and constant identity. [Queue](../../TEST_TODO.md#fg-06a07--fixed-direct-operation-types)

<a id="fg-06a07--fixed-rom-image"></a>

### FG-05/06/A07 — Fixed ROM image binding

`FixedPipelinePlan.Build` сверяет RomRead с typed BIR projection: точный тип результата, все ROM words в исходном порядке и адресный SSA operand. При mismatch fixed путь отказывает с `Fixed HWIR ROM differs from the BIR projection`. `RomImage` в проекции исключён из JSON wire, поэтому semantic/architecture reopen использует свежие admission evidence после прежней byte-equality проверки checkpoint; внешняя схема и pins не меняются. Штатный вход `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`. SourceReviewed, Release CLI BuildConfirmed (6183 warnings, 0 errors), acceptance NotRun. [Queue](../../TEST_TODO.md#fg-06a07--fixed-rom-image)
<a id="fg-06a07--fixed-literal-payload"></a>

### FG-06/A07 — Fixed literal payload binding

`FixedPipelinePlan.Build` сверяет каждый non-formal BIR input с HWIR constant по exact SSA ID, `HwBitVectorType` и битовому payload. Проверка охватывает constants во вложенных/auxiliary routes до forwarding и literal-valued additional output в совместном расписании, где есть хотя бы одна операция; расхождение получает `Fixed HWIR literal differs from the BIR projection`. При composition root-local literals входят в scoped SSA namespace, ConditionalUnitAllocation сохраняет словарь literals без payload-based deduplication. Projection `InputLiterals` помечен `JsonIgnore`; cold semantic/architecture path восстанавливает его из текущих admission evidence после прежнего byte-equality checkpoint. Внешняя схема и pins не меняются. Штатный вход `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`. SourceReviewed, Release CLI BuildConfirmed (6187 warnings, 0 errors), acceptance NotRun. [Queue](../../TEST_TODO.md#fg-06a07--fixed-literal-payload)
<a id="fg-06a07--fixed-port-types"></a>

### FG-06/A07 — Fixed formal and output type continuity

`FixedPipelinePlan.Build` сверяет каждый formal BIR input с HWIR input port по сохранённому ordinal и точному типу. Для outputs сравнивает упорядоченные BIR return types, HWIR output ports и drives. Несовпадение типа formal даёт `Fixed HWIR formal type differs from the BIR projection`; порядок или тип output — `Fixed HWIR output order or type differs from the BIR projection`, до forwarding. Joint roots могут иметь разный порядок formal inputs, если общие ports имеют равные полные contracts; root-local ordinals отображаются на shared port ordinals. Projection type maps исключены из wire через `JsonIgnore`; cold путь восстанавливает их из текущих admission evidence после checkpoint byte equality. Внешняя схема/pins сохранены. SourceReviewed, Release CLI BuildConfirmed (6189 warnings, 0 errors), acceptance NotRun. [Queue](../../TEST_TODO.md#fg-06a07--fixed-port-types)
<a id="fg-06a07--fixed-comparison-identity"></a>

### FG-06/A07 — Fixed comparison identity

`FixedPipelinePlan.Build` checks all six comparison BIR kinds against their exact formal operand identities and physical `eq`, `lt_signed` or `lt_unsigned` nodes. GreaterThan and LessThanOrEqual reverse physical operands. NotEqual, LessThanOrEqual and GreaterThanOrEqual require the private Boolean `not` wrapper around the expected comparator. The same mapping applies to conditional-unit rewrites. SourceReviewed, Release CLI BuildConfirmed with 2200 warnings and 0 errors, acceptance NotRun. The next independent result permutes each comparison's operands and wrapper, then checks CLR values and typed refusal for a missing or shared `not` node. [Queue](../../TEST_TODO.md#fg-06a07--fixed-comparison-identity)
Уточнения календаря: C601 отделяет latency результата от occupancy FU и резервирует операцию на `max(II, occupancy)`. C603 допускает latency PC ADD16 1–2 при occupancy не меньше latency. Обе HWIR-схемы удерживают зарегистрированные PC/opcode и захватывают результат только в сертифицированный момент; комбинационный путь по-прежнему должен укладываться в один период цели. C604 допускает latency адреса STA 1–2; общий ADD16 удерживает байты адреса в обоих тактах и захватывает на втором, а EXT03 проверяет удержание. C605 допускает отдельный ADD16 адреса операнда с latency 1–2: выдача после предыдущего ответа памяти, захват до запроса чтения; при недостатке места календаря компиляция отказывает.
C616 добавляет отдельный operand ADD16 с latency 2 и RAM II = L + 2. В обеих ранних фазах выбирается PC + 1, ресурс зарезервирован для STA/NOP; NOP отбрасывает результат без захвата адреса, для STA захват и запрос разрешены, а PC + 2 захватывается по ответу low до запроса high. Сохраняются порядок RAM и календари старых профилей. Опция `CpuWindowTarget.OverlapNextPc` из C619 перекрывает вычисление PC в dedicated-схеме с принятием STA только при свободной второй линии двухканального пула ADD16; shared остаётся последовательной. При L=0, RAM II=2, latency/occupancy адреса 1/3, latency/occupancy PC 2/2 и FU II=1 dedicated принимает запись и захватывает PC на такте 6, retirement — на 7 (выдача PC на 5); shared выдаёт PC на 8 и завершает на 10. Для изменённого HWIR C616 нужны новые pins и повторный retain. Runtime и квалификация не подтверждены.
[Очередь C619](../../TEST_TODO.md#c619--whole-cpu--overlapped-pc) · [C616](../../TEST_TODO.md#c616--whole-cpu--early-operand-address) · [C605](../../TEST_TODO.md#c605--whole-cpu--operand-address-latency) · [C604](../../TEST_TODO.md#c604--whole-cpu--sta-address-latency) · [C603](../../TEST_TODO.md#c603--whole-cpu--pc-latency) · [C601](../../TEST_TODO.md#c601--whole-cpu--fu-occupancy)

## Граница реализации

Whole CPU сейчас имеет маршрут кандидата для окна из 2…64 завершений. Первый кадр — STA в пределах SEM1, продолжение — закреплённые STA или NOP. Модель переносит PC и образ памяти между кадрами, сохраняет A и фиксирует точные ожидаемые чтения. Для этого checkpoint-пути произвольные программы, полный ISA, IRQ, HALT, сброс внутри сохранённого окна и переменная задержка памяти остаются открытыми. Отдельные reset-профили live Cpu.Step проверяются по T29/RW48 ниже.

| Этап | Штатный вход и результат |
|---|---|
| C# и BIR | `pipeline preview-cpu-window` и `pipeline retain-cpu-window` читают закреплённые C#-запрос и CPU-входы. `Artifacts: []` выводит BIR и карты эффектов из той же Compilation с проверкой независимых SHA и ожидаемых эффектов. |
| A/B и checkpoint | `CompareScheduledCpuWindowPairAsync` строит две схемы адреса и PC с отдельной и общей выдачей ADD16. Опциональный отдельный FU обслуживает PC+1 и PC+2. Оба календаря учитывают зависимости от записи к следующей выборке и ожидание при занятом ресурсе. Preview выдаёт HWIR для независимой сверки. Retain требует утверждённые HWIR SHA и сохраняет BIR, планы, HWIR и RTL. |
| Холодное чтение | `pipeline inspect-cpu-window` повторно проверяет BIR, оба HWIR и расписания по отдельным pins. |
| RTL | `CaptureRetainedCpuWindowRtlAsync` формирует точный парный захват EXT03 через утверждённый ToolBridge. `pipeline inspect-cpu-rtl` восстанавливает обращения к памяти и retirement по закреплённым отчётам без запуска инструментов. |
| Физические отчёты | `CompareRetainedCpuWindowPhysicalReports` сопоставляет отчёты Sky130HD закреплённой пары. [Фаза 08](08-ppa-backends.md) |

C623 подключает смешанный STA/NOP/CMA к `pipeline preview-cpu-window`. Команда связывает точный CMA BIR, отдельный FU и два HWIR replay с одними ожиданиями. A меняется на retirement вместе с PC, последующий STA читает обновлённый A. Release CLI BuildConfirmed. Исполнение, смешанный checkpoint, RTL и квалификация остаются `NotRun`. Граф checkpoint v1 требует повторного retain для v2. Для сквозного прогона нужны одна попытка, независимый C# oracle и две RTL-трассы. Входы предоставляют CPU, владелец цели и Host/Linux. [Очередь C623](../../TEST_TODO.md#c623--whole-cpu--cma-calendar-and-replay)

C593 проверяет одного владельца Step и исходники всех привязок для явного и выводимого BIR. HWV1040 отклоняет смену источника или тела NOP, нарушение порядка чтений STA, адреса или данных записи, PC и числа тактов.

**RW-47 / T28 · P0 · SourceReviewed, BuildConfirmed, Synthetic/NotRun.** `BindingSha256` v2 закрепляет digest входов одной Compilation и точных достижимых методов. Ключ Semantic больше не зависит от расписания цели; BIR закрепляет попытку, ожидаемый trace и построчные source/BIR/effect pins. Ключ Schedule содержит сертификаты диспетчеризации обеих схем и digest задачи каждого STA-календаря. Запрос и invocation относятся к HWIR, точные RTL bytes — к RTL. Таким образом цель меняет физические ключи, а исходники, ссылки и compiler options входят в snapshot и меняют Semantic/BIR. Схема manifest остаётся v1. Проверка графа v2 отклоняет старые ключи. Штатный `pipeline compare-cpu-window` принимает два manifest и два внешне закреплённых pins набора через `--baseline-*`, а `--change target|compilation` задаёт ожидаемый вид изменения. В `target`-режиме оба чтения уже сверены с ожиданиями, ранние pins и C#/BIR сохраняются, меняются Architecture/Schedule/HWIR/RTL. В `compilation`-режиме проверяются изменения ранних ключей и принадлежность результатов двум явно закреплённым входам. Команда не компилирует новый checkpoint: repeat retain, compare, cold-open и A/B остаются `NotRun` до появления входных пар. C602 добавляет `--include-calendar true` к inspect и compare. С этой опцией отчёт v2 содержит проверенный календарь каждой схемы с размещением, зависимостями, задержками и занятостью. Номера тактов отсчитываются по разрешённым фронтам от первой выборки opcode. По умолчанию CLI выдаёт отчёт v1. Исполнение команды остаётся `NotRun`. [Вычисление binding](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedCpuWindow.cs#L84) · [Ключи checkpoint](../../../src/CircuitWeave.Orchestration/CpuWindowCheckpointStore.cs#L113)

C622 добавляет `pipeline preview-cpu-mixed` для семантической сверки STA/NOP/CMA с покадровыми ожиданиями; аппаратное планирование и replay смешанного профиля не заявлены. Подробности — [фаза 02](02-control-memory.md) и [очередь C622](../../TEST_TODO.md#c622--cpu--mixed-window-preview).

**C593 · Isolated FU capacity and II · SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun.** `pipeline compare-cpu-window --change target-fu-capacity|target-fu-ii` проверяет изолированное изменение соответствующего non-memory resource field. Изменяемый ресурс должен быть занят операцией сертифицированного STA schedule либо закреплён в отдельном `OperandAddress`/`CmaComplement`; изменение незанятого или несвязанного ресурса отклоняется как `FG-CPU-WINDOW-TARGET`. Для всех кадров сравнивается полный problem digest после нормализации только выбранного поля, включая сохранение памяти и остальных характеристик. BuildConfirmed: Release CLI, 959 предупреждений, 0 ошибок. Приёмка остаётся `NotRun`; нужны pinned baseline/candidate checkpoints, целевые профили C552–C554 и независимый SEM oracle. [Реализация](../../../src/CircuitWeave.Cli/CpuWindowPhysicalAxes.cs) · [Очередь C593](../../TEST_TODO.md#c593--isolated-fu-capacity-and-ii)

[SEM1/SEM2](SEM1-SEM2-independent-vectors.md) · [Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance) · [Core/HB](../RepairPlan/handoff-core-hb.md)

<a id="c624-смешанный-checkpoint-и-rtl"></a>

## C624 · Смешанный checkpoint и RTL

- **FG-00/03 · Core Orchestration.** Codec сохраняет `circuitweave.cpu-window-checkpoint/v1` для прежнего STA/NOP и v2 для CMA профиля. Store reader сверяет версию с opcode, pins обеих схем, восстанавливает PC/A и image по кадрам. При наличии NOP ограниченно разбирает уже закреплённый STA BIR schemaVersion 1, извлекает exact `ProcessOp` symbol и сверяет его во всех STA/NOP кадрах. Проверка shared calendar реконструирует `ReserveSingleAdder` и сравнивает `SemanticId`, `OperandAddress`, `CmaComplement`; для каждого кадра сопоставляет `Problem.ComputeDigest`, `BirIntentDigest`, assignments, resource calendar и retirement. Полный typed BIR replay, включая STA effect maps и CMA boundary, остаётся в CLI; Orchestration не зависит напрямую от Frontend.Roslyn. Прежние pins и ABI сохранены. SourceReviewed, BuildConfirmed: 2202 warnings, 0 errors; acceptance NotRun. Retain, cold-open и mutation refusals ещё не исполнены.
- **FG-05/06/12/13/14 · Core Verification / EXT03.** Scenario формирует mixed ports с A и временным результатом, удерживает их на disabled edge и фиксирует A/PC при retirement. Topology отдельно проверяет PC capture control для dedicated/shared. Provider принимает один из двух точных наборов CPU портов, driver проверяет имена и ширины, trace reader сверяет временный и архитектурный A на retirement и gap. Оба варианта должны сохранять общий BIR digest и отдельные физические pins. Исполнение provider/RTL, холодный импорт trace и одинаковый порядок наблюдаемых эффектов — `NotRun`.
- **Блокер исполнения.** `ClockedStaReplay.RequireSemVector` закрепляет исходный 64 KiB образ тремя SEM1 векторами, и каждый из них после STA содержит только NOP. Такая admission не позволяет предъявить mixed CMA. CPU-владелец должен предоставить независимые SEM1/SEM2 mixed vectors с initial и after-STA image hashes, архитектурным state и упорядоченной trace. Core должен явно принять эти векторы для смешанного preview/replay. До этого mixed preview/retain и RTL исполнения не заявляются, несмотря на готовый code path и успешную сборку.
- **Следующий проверяемый результат.** После входа и admission проверить на одной попытке прежний STA/NOP, затем смешанный минимум STA → CMA → STA → NOP и 64 кадра. Подтвердить переход PC через `0xFFFF`, перенос A в следующий STA, совпадающий порядок эффектов двух схем и отказ при замене pins, профиля или версии. Выполнить `prepare-cpu-rtl`/`inspect-cpu-rtl` с одним закреплённым EXT03 профилем. Дополнительно нужны target pins BIR/manifest/HWIR/RTL и Host/Linux custody с утверждёнными инструментами.
- **Очередь проверки.** В [C624](../../TEST_TODO.md#c624--whole-cpu--mixed-checkpoint-and-ext03) указать Blocked для исполнения до получения SEM1/SEM2 vectors и Core admission. Успешная Release CLI сборка подтверждает только компиляцию. Retain/cold-open, RTL и импорт trace — `NotRun`; external evidence отсутствует.

<a id="c624-mixed-proposed-vectors"></a>

### C624 · Proposed mixed vectors

SEM1/SEM2 document now records two proposed windows for CPU/sample-owner review: normal PC `0100h` and wrap PC `FFFCh` with CMA at `FFFFh`. They exercise `A=5Ah → A5h` and distinct stores at `2010h` and `2011h`; each vector includes complete initial and expected 64 KiB image digests. The proposal is not independent SEM approval or Core admission. CPU/sample owner approval, compiler input/configuration pins, and Host/HB same-attempt pins are still pending; `ClockedStaReplay.RequireSemVector` and mixed-profile admission are unchanged. SourceReviewed, acceptance NotRun. [Proposed vectors](SEM1-SEM2-independent-vectors.md#c624-mixed-proposed-vectors) · [C624 queue](../../TEST_TODO.md#c624--whole-cpu--mixed-checkpoint-and-ext03).

<a id="c624--retirement-state-inspection-v1"></a>

Опциональный `--include-retirement-state true` для `pipeline inspect-cpu-window` и `inspect-cpu-rtl` добавляет две проверенные списковые трассы `dedicated`/`shared`. Cold report получает schema `cw.cpu-window-inspection/v3`; RTL report — `cw.cpu-window-rtl-inspection/v2`, а fault report — `cw.cpu-window-rtl-fault-inspection/v2`. Каждая запись содержит opcode, PC/nextPC, A/nextA, reads/write, cycles, initial/result image SHA, canonical BIR SHA и effect-map SHA. RTL report отдельно pins `rtlCaptureSha256` и SHA native RTL каждой схемы. Fault остаётся без retirement на fault edge; список описывает только завершённые retirements. `memoryScope` равен `replayed-memory-model`, не физическому RAM observation. Без флага сохраняются прежние схемы и manifest/pins binding. SourceReviewed, BuildConfirmed, acceptance NotRun: внешние SEM1/SEM2 admission и vectors, а также Host/Linux RTL captures остаются входами следующей проверки. [CLI](../../../src/CircuitWeave.Cli/CpuWindowInspectCommand.cs) · [Очередь](../../TEST_TODO.md#c624--retirement-state-inspection-v1)

## T29/RW48 · Live Step preview

Профиль использует серийный календарь STA и отдельный срок завершения NOP. Каждый переход начинается по явному `start` после паузы, покрывающей максимальные II и occupancy ресурсов. `enable=0` удерживает контроллер и шину. Недопустимый opcode и ошибка времени ответа до принятого store переводят контроллер в sticky fault. Архитектурные циклы STA/NOP равны 13/4 независимо от физического календаря. `LiveCpuStepReplay` проверяет наблюдаемый порядок слотов fetch → low → high → store и retirement ровно на сертифицированном фронте. Контрольный вариант, который сохраняет конечные эффекты, но сдвигает слот или retirement на один такт, должен быть отклонён. Эта адресная проверка остаётся `NotRun`.

При заданном `OperandAddress` одна выделенная линия ADD16 вычисляет оба адреса операндов. Допускаются задержки 1/2 при сертифицированных II, occupancy и выдаче после готовности предшествующего ответа. Cooldown включает occupancy этой линии. Ранний спекулятивный issue отклоняется. Во время replay проверяются пропуск ответа, неподдержанный opcode и лишний ответ до записи на копии состояния HWIR. Для каждого отказа проверяются удержание на disabled edge, отсутствие записи и retirement и сохранение fault после повторного start.

Core Semantic и Scheduling владеют одной схемой HWIR и повтором по живой шине до PreviewOnly. SourceReviewed и Release CLI BuildConfirmed. Адресное исполнение NotRun. Для приёмки нужны закреплённые пакеты CPU с обеими ветвями, допустимая цель и независимые ожидания повторного старта и смены байтов шины. [Очередь](../../TEST_TODO.md#t29rw48--live-cpustep-stanop)

## T29/RW48 · Live Step bus plan v1

`pipeline preview-cpu-step --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin> --step-bus-plan <profile>` выдаёт PreviewOnly v2 с кандидатом HWIR и планом EXT03. Без опции сохраняется preview v1. Профили `sta-nop`, `missing-fetch-response`, `unsupported-opcode`, `unsolicited-response`, `late-high-response`, `post-store-response`, `busy-start`, `parity-reset`, `reset-stale-fetch`, `store-stall`, `early-high-response`, `reset-before-store` и `reset-after-store` выбирают нормальную трассу или адресный bus probe. Исходный C# Step, ProcessOp, STA и NOP проверяются в одной Compilation. Область ограничена 2–64 кадрами STA/NOP, одним кандидатом и образом памяти 64 KiB.

План `circuitweave.live-cpu-step-bus-plan/v1` строится из фактической трассы HWIR. Первый фронт выполняет reset, disabled edge удерживает состояние. `post-store-response` начинается с первой фактически исполненной STA и сохраняет пробу до retirement. `unsupported-opcode` проверяет 254 байта на копиях состояния, а в EXT03 остаётся один `0xFF` probe. Store-reset probes проверяют контроллер по обе стороны принятой записи. Пропущенный, неподдержанный или лишний ответ проверяет sticky fault, отсутствие записи и retirement, повторный start и reset recovery. Недостижимый probe получает отказ. До 4096 фронтов дают до 8191 samples с низким уровнем между фронтами. План содержит native SV bytes и SHA, pins HWIR, plan, clock, harness и inert driver. Без `--expected` Q остаются HWIR-derived; закреплённая таблица сверяет все входы и Q каждого фронта. Независимые RTL-наблюдения остаются NotRun. Владелец CPU предоставляет закреплённый request и независимые ожидания, Host/Linux — утверждённые инструменты и захваты. [План](../../../src/CircuitWeave.Cli/LiveCpuStepBusPlan.cs) · [Повтор](../../../src/CircuitWeave.Verification/IndependentLadder/LiveCpuStepReplay.cs) · [Очередь](../../TEST_TODO.md#t29rw48--live-step-bus-plan-v1).

### T29/RW48 · Busy start

`pipeline preview-cpu-step --step-bus-plan busy-start` удерживает `start=1` на каждом активном фронте STA и NOP. Replay сопоставляет все наблюдаемые регистры с переходом при `start=0` из того же состояния и с тем же ответом памяти, отдельно для disabled и enabled. В образ памяти попадает только реальная принятая запись. На каждом такте cooldown отключённый фронт удерживает регистры, включая импульс retirement, а разрешённый уменьшает gap ровно на один. При нулевом gap ещё один разрешённый фронт со снятым start проверяет, что контроллер не поставил повторный запуск в очередь. Следующая явная команда начинает один fetch с архитектурного PC.

Штатный reader `pipeline inspect-cpu-step-rtl` повторяет профиль по закреплённому Host profile и сверяет прежние pins и samples. Лимит 4096 фронтов сохраняется. SourceReviewed, внешний обмен NotRun. CPU/Host владеет ordinary request и независимыми STA/NOP ожиданиями, владелец цели закрепляет серийный календарь, Host/Linux предоставляет независимый захват. [Очередь](../../TEST_TODO.md#t29rw48--busy-start).

## T29/RW48 · Live Step EXT03 capture v1

`pipeline inspect-cpu-step-rtl --request <absolute-json> --request-sha256 <pin> --cpu-input <absolute-json> --cpu-input-sha256 <pin> --host-profile <absolute-json> --host-profile-sha256 <pin> --rtl-capture <absolute-json> --rtl-capture-sha256 <pin>` холодно проверяет одну native RTL ветвь. Четыре файла закрепляются внешними SHA-256. Core повторно строит исходный HWIR и план из request и CPU input, сверяет контекст попытки, snapshot, ожидания и pins артефактов. Результат `circuitweave.live-cpu-step-rtl-inspection/v1` имеет статус CandidateOnly.

Host предоставляет `circuitweave.live-cpu-step-host/v1` с AttemptId, pins request, CPU input, snapshot, expectations, HWIR, native RTL, plan и clock, профилем шины, рабочим каталогом и путями и pins iverilog/vvp. `CaptureLiveCpuStepRtlAsync` принимает approved IHardwareToolBridge на Linux. В рабочем каталоге Host размещает точные `step.cs` и `candidate.sv`. Провайдер получает восстановленный план и проверяет исходник и RTL. Параметры инструментов, версии, fingerprints, harness, driver и фронты сверяются при открытии наблюдения.

Receipt `circuitweave.live-cpu-step-rtl-capture/v1` сохраняет hostProfileSha256 и полное observation EXT03. Host profile ограничен 8 KiB, receipt — 16 MiB и 160 000 JSON tokens. Профиль допускает до 4096 фронтов и 8191 samples. Ожидаемые Q имеют источник HWIR-derived, архитектурные эффекты сверяются с закреплёнными ожиданиями CPU. SourceReviewed, Release CLI BuildConfirmed. Реальный Linux запуск и холодное чтение capture остаются NotRun. Host/Linux владеет custody и утверждёнными инструментами, владелец CPU — исходным request и независимыми ожиданиями. [Host entry](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.LiveCpuStepRtl.cs) · [Reader](../../../src/CircuitWeave.Cli/CpuLiveStepInspectCommand.cs) · [Очередь](../../TEST_TODO.md#t29rw48--live-step-ext03-capture-v1).

## T29/RW48 · Live Step CIRCT v1

`pipeline inspect-cpu-step-mlir` использует закреплённые request, CPU input и `--step-bus-plan`. Команда `pipeline export-cpu-step-circt` повторяет подготовку Step и проверяет ожидаемые SHA HWIR, MLIR и bus plan перед Linux firtool export. `pipeline inspect-cpu-step-circt` холодно открывает закреплённый export, пересоздаёт Step и сверяет attempt, профиль, pins входа, план, HWIR и native RTL. Результат CandidateOnly. Поддержанные bus profiles, включая `busy-start`, используют один контекст `circuitweave.live-step-circt-context/v1`.

SourceReviewed, внешний экспорт и проверка parity NotRun. CPU/Host предоставляет закреплённый запрос и независимые ожидания, Host/Linux утверждает firtool и workspace. [CLI](../../../src/CircuitWeave.Cli/CpuStepCirctCommand.cs) · [Очередь](../../TEST_TODO.md#t29rw48--live-step-circt-v1).

Профили `parity-reset`, `reset-stale-fetch`, `store-stall`, `early-high-response`, `reset-before-store` и `reset-after-store` требуют для холодного `inspect-cpu-step-circt` независимые `--expected <absolute-json> --expected-sha256 <pin>` со схемой `circuitweave.clocked-expectations/v1`. Для остальных профилей таблица необязательна, а при наличии сверяются все фронты. SourceReviewed, внешнее исполнение NotRun.

Профиль `reset-stale-fetch` требует положительную latency памяти. Reset отменяет ожидающий fetch на слоте ответа, после чего replay проверяет поведение запоздалого ответа. `pipeline reopen-cpu-step-parity` всегда принимает закреплённые expectations, Host profile и парный receipt. SourceReviewed, запуск NotRun. [Очередь](../../TEST_TODO.md#t29rw48--live-step-paired-replay-v1).

## T29/RW48 · Live Step store stall

`pipeline preview-cpu-step --step-bus-plan store-stall` удерживает активный STA store на двух disabled edges с изменёнными входами. Replay проверяет сохранение выходов, принимает запись на разрешённом фронте и удерживает состояние после записи. Сверка образа и retirement выполняется штатным replay. `inspect-cpu-step-circt` требует независимые `--expected` и `--expected-sha256` для этого профиля. SourceReviewed, внешнее исполнение и parity NotRun. [Очередь](../../TEST_TODO.md#t29rw48--live-step-store-stall).

## C593 · RW-47/T28 · оси сравнения v3

`pipeline compare-cpu-window` принимает `--change source|reference|options` вместе с `--baseline-request <absolute-json> --request <absolute-json>`. SHA каждого request берётся из соответствующего внешне закреплённого набора pins. Оба retained manifest открываются и сверяются с независимыми pins. Core классифицирует изменённую ось исходников, metadata references или compiler options, сверяет неизменные входы, target facts и наблюдаемые эффекты одной нагрузки. Semantic/BIR keys должны инвалидироваться при смене выбранного входа. Ограничение первого профиля исключает generator и framework authority.

Для `--change target-clock|target-fu-budget|target-fu-capacity|target-fu-ii` сохраняются request, ранние ключи, BIR, образ и эффекты. `target-clock` меняет только период такта. Legacy `target-fu-budget` допускает изменение capacity или issue interval FU вне памяти; новые `target-fu-capacity` и `target-fu-ii` разрешают менять соответственно только одно выбранное поле FU, кроме memory resources. Для каждого retained frame cold-open и compare требуют неизменности всех остальных полей, memory ports и target facts. Физические ключи Architecture/Schedule/HWIR/RTL сравниваются отдельно, при сохранении ранних pins. Отчёт `cw.cpu-window-comparison/v3` содержит evidence оси, stage keys и SHA артефактов каждой схемы. Несогласованная ось или изменение иных входов получает отказ. Режимы target и compilation сохраняют прежние версии отчёта.

Для compiler-axis сравнения `RequireSameTarget` сверяет зависимости первого schedule entry и certificate placements для dedicated/shared, чтобы отличить canonical serial от `OverlapNextPc` и не смешать schedule mode с изменённой compiler axis. Холодное открытие перед этим подтверждает target uniformity по всему checkpoint и повторно строит расписание каждого кадра; поэтому compare использует первый entry только после этого допуска.

SourceReviewed, Release CLI BuildConfirmed. Repeat retain, cold-open и адресное сравнение остаются NotRun по RepairPlan. Владелец CPU и Host предоставляют точные requests, companion, внешние pins и независимый oracle одной нагрузки. Владелец цели предоставляет период и FU profiles. [Классификация](../../../src/CircuitWeave.Cli/CpuWindowCompilationAxes.cs) · [Физические оси](../../../src/CircuitWeave.Cli/CpuWindowPhysicalAxes.cs) · [CLI](../../../src/CircuitWeave.Cli/CpuWindowInspectCommand.cs) · [Очередь v1](../../TEST_TODO.md#c593--rw47t28-comparison-axes-v1) · [Schedule mode](../../TEST_TODO.md#c593--compiler-axis-schedule-mode).

<a id="c593--paired-retirement-comparison"></a>

### C593 · Paired retirement comparison

После холодного открытия `compare-cpu-window` явно сверяет обе последовательности retirement для dedicated и shared вариантов при source/reference/options и target/изолированных физических осях. Для каждой пары кадров проверяются ordinal, PC/A до и после шага, cycles, упорядоченные RAM reads, write, initial image SHA и result image SHA. Несовпадение получает типизированный отказ до публикации сравнения; сериализованные схемы и pins отчёта сохранены. SourceReviewed, Release CLI BuildConfirmed (959 warnings, 0 errors), acceptance NotRun. CPU/Host предоставляет независимые ожидания и pinned пары checkpoint; следующий результат — адресное исполнение на этих входах, cold-open и mutation refusal. [Реализация](../../../src/CircuitWeave.Cli/CpuWindowInspectCommand.cs) · [Очередь](../../TEST_TODO.md#c593--paired-retirement-comparison).

<a id="c593--isolated-fu-capacity-and-ii"></a>

Для `target-fu-capacity` и `target-fu-ii` владелец цели меняет только capacity либо только issue interval не-memory FU во всех retained кадрах. Сверка cold checkpoint подтверждает равенство остальных schedule facts кадр за кадром; исходные Semantic/BIR pins остаются теми же, а Architecture/Schedule/HWIR/RTL keys сверяются отдельно. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Следующий результат — пара pinned retained checkpoints с независимым oracle и проверкой отказа при изменении соседнего поля. [Очередь](../../TEST_TODO.md#c593--isolated-fu-capacity-and-ii).

<a id="c593--target-ram-read-latency"></a>

### C593 · Target RAM read latency

`compare-cpu-window --change target-ram-read-latency` сверяет обе холодно открытые схемы каждого checkpoint. Меняется только read latency памяти и производные latency/occupancy операций fetch, low и high, а также соответствующие зависимости. Сравнение нормализует их на разницу latency и требует совпадения остальных фактов, включая memory II, порты и ранние pins. Отчёт сохраняет latency и retirement cycle до и после для каждого кадра. SourceReviewed, CLI Release BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Владелец цели предоставляет пару закреплённых checkpoints для проверки и отказа при изменении соседнего поля. [Очередь](../../TEST_TODO.md#c593--target-ram-read-latency).

## T29/RW48 · Ранний ответ и граница NOP-first

`early-high-response` использует первый фактический STA и слот перед ответом старшего байта при положительной latency. Старший байт берётся из текущего образа, отказ проверяется на копии состояния, затем проверяются повторный start, штатный слот ответа и reset. SourceReviewed, приёмка NotRun. CPU/Host предоставляет закреплённые request, capture и независимые ожидания, владелец цели — серийный календарь с положительной latency. [Очередь](../../TEST_TODO.md#fg-12t29--early-high-byte-response).

В текущем live профиле первый кадр остаётся STA. CLI связывает исходные pins с первым STA, derivation и replay требуют начальный STA, а проверка SEM закрепляет исходный PC, полный образ и результат. Для NOP-first нужны отдельные независимые SEM pins и образ с ожиданиями от CPU/Host, серийная цель от владельца и согласованное расширение reader и календаря. SourceReviewed, приёмка NotRun. [Очередь](../../TEST_TODO.md#t29rw48--nop-first-admission).
C593 · При сравнении compiler-осей проверяется каждый retained календарь обеих схем, включая retirement, назначения, зависимости и ресурсные интервалы. Нормализация исключает только BIR intent. Измерение ключей остаётся NotRun до получения закреплённых пар. [Очередь](../../TEST_TODO.md#c593--compiler-axis-full-calendars).

## T29/RW48 · Reset before and after store

`reset-before-store` проверяет сброс на фронте ещё не принятой STA-записи, `reset-after-store` проверяет сброс после принятия и до retirement. На обоих путях replay сверяет состояние контроллера и повторный fetch по reset PC, затем продолжает чистую архитектурную сверку. Принятая внешней RAM запись сохраняется, а подавление записи при reset/disabled требует отдельного контракта и проверки владельца RAM. SourceReviewed, Release CLI BuildConfirmed, внешнее исполнение NotRun. CPU/Host и владелец цели предоставляют закреплённые входы, ожидания и серийный календарь, Host/Linux — независимый захват. [Очередь](../../TEST_TODO.md#fg-12t29--reset-store-profiles).

<a id="t29rw48--paired-ram-observation-v1"></a>

T29/RW48 принимает независимое RAM observation и в `reopen-cpu-step-parity` для CIRCT paired replay. Схема `circuitweave.live-step-circt-memory/v1` связывает observation с receipt SHA, CIRCT RTL и invocation. При передаче CIRCT observation отчёт использует schema v2 и включает `circtMemoryObservation`. Опциональная paired native сторона задаётся отдельно закреплёнными `--native-memory-observation` и SHA; её envelope `circuitweave.live-step-native-memory/v1` связан с тем же receipt, native RTL и каноническим SHA native capture. CIRCT и native envelopes имеют собственные pins. Отчёт schema v3 требует совпадения initial/final image SHA и числа reads/writes; `memoryParityScope` равен `accepted-events-and-image-hash`. Каждый reader проверяет принятые event records против соответствующих кадров, но этот результат не доказывает физический Q sampler или custody. Standalone native остаётся отдельным путём через `inspect-cpu-step-rtl` и `--memory-observation`. SourceReviewed, acceptance NotRun. CPU/Host предоставляет request, образ и ожидания SEM. RAM/Host закрепляет независимые события и SHA образа. Владелец цели задаёт календарь. Host/Linux отвечает за capture и custody. Следующий результат — независимые native и CIRCT observations/captures, cold reopen и mutation refusals. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [CIRCT pair](../../../src/CircuitWeave.Cli/CpuStepCirctCommand.cs) · [Очередь](../../TEST_TODO.md#t29rw48--paired-ram-observation-v1).

## T29/RW48 · RAM retirement v1

RAM observation сверяет каждое принятое чтение/запись с текущим независимым кадром STA/NOP, моделирует latency по enabled slots, применяет write ровно один раз и на retirement проверяет ordinal, PC, отсутствие активного запроса/write/fault, завершение чтений и image SHA кадра. Исходный набор профилей до расширения [RAM response probes](#t29rw48--ram-response-probes-v1) включает `sta-nop`, `busy-start`, `post-store-response`, `parity-reset`, `store-stall`, `reset-before-store` и `reset-after-store`; для stall проверяется удержание write, для reset-before/after-store — соответственно ноль/одна принятая запись. Input image должен быть ровно 64 KiB, latency 0…30, до 4096 rising edges, observation JSON до 1 MiB и 160000 tokens. Native inspection и CIRCT paired replay используют разные capture binding; CIRCT envelope привязан к receipt, CIRCT RTL и invocation. Это проверка независимой RAM модели по наблюдениям и кадрам, без утверждения о физическом RAM sampler. SourceReviewed, acceptance NotRun. Следующий результат — утверждённые CPU/Host и RAM/Host входы, serial target calendar, native и CIRCT захваты и cold reopen. [Очередь](../../TEST_TODO.md#t29rw48--ram-retirement-v1).

<a id="t29rw48--ram-reader-cpu-frame"></a>

### T29/RW48 · RAM reader CPU frame binding

Общий `CheckCore` связывает standalone native observation и paired native/CIRCT observations с независимыми CPU frames. На initial reset сверяются PC/A первого кадра, ordinal 0, отсутствие request/write и отсутствие retirement. При retirement проверяются PC, следующий ordinal, A и точное число cycles кадра вместе с RAM version/image SHA. Профиль ограничен STA-first STA/NOP. Несовпадение возвращает типизированный `T29-LIVE-STEP-MEMORY`. SourceReviewed, Release CLI BuildConfirmed с 959 warnings и 0 errors, acceptance NotRun. CPU/Host предоставляет закреплённые кадры, Host/Linux — captures; следующий результат — адресный native/CIRCT replay с cold reopen. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Очередь](../../TEST_TODO.md#t29rw48--ram-reader-cpu-frame)
<a id="t29rw48--reset-image-binding"></a>

Для `reset-before-store` и `reset-after-store` reader дополнительно связывает текущий образ с независимым первым кадром. Начальный SHA кадра должен совпасть с начальным pin образа. До store принимается ноль записей и SHA остаётся начальным. После store требуется одна принятая запись и SHA равен `ResultImageSha256` кадра. Финальный SHA сверяется с тем же pin и с observation. Проверка применяется к standalone native и paired native/CIRCT через общий reader. Схемы и предел 64 KiB сохранены. SourceReviewed, acceptance и Host execution NotRun. Владелец CPU предоставляет pinned кадр, RAM/Host — события и образ, Host/Linux — захваты. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs)

<a id="t29rw48--ram-reader-response-fault-state"></a>

### T29/RW48 · RAM reader response fault state

Shared CLI RAM reader checks response-fault profiles against pinned CPU frames. At the fault edge it checks idle phase and that A matches the frame, preserves cycles/opcode/low/high from pre-edge Q, then checks sticky fault on retry. After disabled reset it verifies PC/A at the first fetch. Mismatches return `T29-LIVE-STEP-MEMORY`. SourceReviewed, CLI Release BuildConfirmed (959 warnings, 0 errors), acceptance NotRun. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Queue](../../TEST_TODO.md#t29rw48--ram-reader-response-fault-state)

<a id="t29rw48--response-latch-destination"></a>

Общий RAM reader сохраняет ordinal каждого pending read byte. На due enabled response меняются только соответствующие opcode, low или high latch. Поздний ответ отменённого reset fetch не имеет destination и не меняет ни один latch. Проверка выполняется по expected Q каждого фронта до сверки retirement. Отказ возвращает `T29-LIVE-STEP-MEMORY`. SourceReviewed, CLI Release BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Профиль fault probes продолжает использовать отдельную проверку fault state. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Очередь](../../TEST_TODO.md#t29rw48--response-latch-destination)

## T29/RW48 · RAM response probes v1

Все 13 текущих профилей `pipeline preview-cpu-step` доступны читателям RAM в `inspect-cpu-step-rtl` и `reopen-cpu-step-parity`. Неизменны STA-first, независимые pins, ограничение 4096 фронтов и 1 MiB на observation. При ошибке ответа сверяется только записанная часть трассы. Последний fetch после reset остаётся запросом на выходе контроллера до следующего разрешённого фронта. В `reset-stale-fetch` запись продолжается через штатные кадры. [Фаза 07](07-interfaces.md#t29rw48--ram-response-probes-v1) · [Очередь](../../TEST_TODO.md#t29rw48--ram-response-probes-v1)

<a id="t29rw48--stale-fetch-restart-calendar"></a>

### T29/RW48 · Reset-stale-fetch restart calendar

Shared RAM reader для `reset-stale-fetch` проверяет после отмены outstanding fetch точную последовательность: stale response byte при disabled edge, тот же due byte на enabled edge, новый start с пустым response, disabled hold свежего fetch и disabled second reset. Игнорирование stale ответа сохраняет reset PC/A, idle и нулевые write/retirement; новый fetch использует тот же начальный PC и остаётся непринятым. Несовпадение возвращает `T29-LIVE-STEP-MEMORY`. SourceReviewed, CLI Release BuildConfirmed (959 warnings, 0 errors), acceptance NotRun. CPU/Host и RAM/Host предоставляют pinned frame, календарь и observation; следующий результат — native/CIRCT cold reopen с положительной latency и mutation refusals. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Queue](../../TEST_TODO.md#t29rw48--stale-fetch-restart-calendar)

SourceReviewed, Release CLI BuildConfirmed, CandidateOnly. CPU/Host и владелец цели предоставляют STA-first SEM и календарь, RAM/Host — отдельно закреплённые события и образ, Host/Linux — захваты для повторного открытия. Исполнение и обмен NotRun.

## T29/RW48 · Store hold and busy start stimulus

RAM reader сверяет входные сигналы трёх disabled фронтов перед первым store и фронта после него. В `busy-start` после cooldown требуется idle без start и новый start для следующего fetch. На reset проверяется восстановление всего выходного состояния контроллера. Изменение проверяется в standalone native и paired native/CIRCT. SourceReviewed, CLI Release BuildConfirmed, acceptance NotRun. CPU/Host передаёт независимые кадры и образ, RAM/Host — события, владелец цели — календарь, Host/Linux — захваты. [Очередь](../../TEST_TODO.md#t29rw48--store-hold-and-busy-start-stimulus).

<a id="t29rw48--post-store-response-calendar"></a>

### T29/RW48 · Post-store response calendar

В `post-store-response` общий reader проверяет видимый store до принятия, включая disabled hold и reset. Адрес, данные, opcode, low/high, PC/A и ordinal должны совпасть с независимым STA кадром. Только enabled фронт без reset принимает запись. На этом фронте request/write очищаются без retirement. До retirement producer подаёт один и тот же unsolicited high byte на disabled и следующем enabled фронтах. Reader сверяет чередование enable, отсутствие нового запроса и записи, сохранение A и байтов инструкции, PC/ordinal/cycles и продвижение phase до retirement. Несовпадение даёт `T29-LIVE-STEP-MEMORY`. Протокол сохранён. SourceReviewed, CLI Release BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance NotRun. CPU/Host и RAM/Host предоставляют pinned кадры и события, Host/Linux — независимые native/CIRCT captures. [Producer](../../../src/CircuitWeave.Verification/IndependentLadder/LiveCpuStepReplay.cs) · [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Очередь](../../TEST_TODO.md#t29rw48--post-store-response-calendar).

<a id="t29rw48--certified-ram-issue-calendar"></a>

### T29/RW48 · Certified RAM issue calendar (C554)

Подготовка live Step сохраняет source-derived `CpuWindowPlan` как внутренний CLR witness и передаёт его в RAM reader без изменения сериализуемых схем. Reader связывает witness с теми же pinned input и invocation, затем на каждом фронте сверяет issue fetch/low/high/store, адреса во время hold, фазу, gap, cooldown и retirement по C554. Disabled slots не продвигают календарь; reset и fault прерывают ожидаемую последовательность. Архитектурные T-states остаются отдельными от серийных слотов. Несовпадение даёт `T29-LIVE-STEP-MEMORY`. SourceReviewed, CLI Release BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Внешнее исполнение и обмен NotRun. [Producer](../../../src/CircuitWeave.Cli/LiveCpuStepBusPlan.cs) · [Capture preparation](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.CpuWindowCapture.cs) · [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Очередь](../../TEST_TODO.md#t29rw48--certified-ram-issue-calendar).

## C624 · Retained NOP symbol binding

При записи и холодном чтении checkpoint `Step` у каждого NOP сверяется с точным символом расписаний STA. Для NOP обязательны непустые имена методов и одинаковые канонические BIR байты во всех NOP кадрах. CLI затем сверяет точный `ProcessOp` с BIR STA через Roslyn replay. SourceReviewed, CLI Release BuildConfirmed, cold-open и приёмка NotRun. CPU/Host передаёт независимые SEM и retained checkpoint обеих схем. [Очередь](../../TEST_TODO.md#c624--retained-nop-symbol-binding).

<a id="c624--cold-cma-memory-bir"></a>

### C624 · Cold CMA memory boundary

Store reader при записи и холодном чтении CMA проверяет ограниченную форму BIR schema 3. Заголовок содержит точный символ Step и канонический digest семантического текста. Все байты единственного memory target совпадают с текущим образом; единственная операция читает opcode по PC без изменения версии. `mem_v0` и входная и выходная версии 0 сохраняются, memory phi запрещены. Типизированный BIR replay в CLI и независимый SEM admission остаются отдельными проверками. SourceReviewed, CLI Release BuildConfirmed (1130 warnings, 0 errors), acceptance NotRun. [Reader](../../../src/CircuitWeave.Orchestration/CpuWindowCheckpointReader.cs) · [Очередь](../../TEST_TODO.md#c624--cold-cma-memory-bir).

<a id="c624--cold-cma-state-commit"></a>

### C624 · Cold CMA state commits

Store reader дополнительно сверяет два точных storage `cpu.Registers.A` и `cpu.Registers.ProgramCounter`, unsigned byte/ushort ширины и переход версий 0→1. Проверяются входные чтения, выходные selectors и порядок эффектов A, затем PC. SourceReviewed, CLI Release BuildConfirmed (1130 warnings, 0 errors), acceptance NotRun. [Reader](../../../src/CircuitWeave.Orchestration/CpuWindowCheckpointReader.cs) · [Очередь](../../TEST_TODO.md#c624--cold-cma-state-commit).
