# Фаза 03 · Планирование FU, памяти и retirement

<a id="t29rw48--late-low-byte-response"></a>

### T29/RW48 · Late low-byte response

STA-first probe принимает fetch и low-byte read, но пропускает ответ low в due slot. Повторный start с точным байтом сохраняет fault; disabled reset восстанавливает запуск. High read, store и retirement отсутствуют, образ не меняется. Общий reader сверяет native/CIRCT. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. CPU/Host предоставляет pinned SEM и 64 KiB image, target — serial calendar, RAM/Host и Host/Linux — события и captures. [Очередь](../../TEST_TODO.md#t29rw48--late-low-byte-response).

<a id="fg-0506c553--fixed-binding-certificate-join"></a>

### FG-05/06 · C553 fixed binding and materialization

`ValidateMaterialization` сверяет typed BIR и certificate Issue с FU reservation, ready cycle, dependencies и materialized logic. Полный typed port inventory, включая data, clock/reset/enable/valid, сравнивается с `BoundaryPorts` и `WithValidPorts`; проверяются clock/reset domain, forwarding и valid register count. При CSE physical binding указывает на representative operation. Producer и checkpoint/cache используют одну генерацию valid-цепочки: сверяются точные registers, `NextValue`, enable, reset/policy и driver, включая детерминированные имена при коллизиях, а также module ID/name и II=1. Несовпадение даёт `InvalidDataException` до RTL. Та же проверка действует при cache/cold-open. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun; сохранение штатных HWIR bytes следует из конструкции, replay NotRun. Target owner предоставляет pinned schedule/FU profile; kernel и verification owners — независимые ожидания и mutation cases. [План](../../../src/CircuitWeave.Orchestration/FixedPipelinePlan.cs) · [Очередь привязки](../../TEST_TODO.md#fg-0506c553--fixed-binding-certificate-join) · [Очередь valid-цепочки](../../TEST_TODO.md#fg-0506c553--fixed-valid-chain).

<a id="fg-0506c553--fixed-boundary-inventory"></a>

### FG-05/06 · C553 · Boundary inventory

Подмена портов, domain или valid-цепочки проверяется и при cold-open. [Очередь](../../TEST_TODO.md#fg-0506c553--fixed-boundary-inventory)

<a id="fg-0506c553--exact-materialization-inventory"></a>

`ValidateMaterialization` сверяет полный inventory узлов — logic, forwarding registers, outputs и valid chain — с планом. Проверяет origin модуля и узлов, schema/toolchain/semanticId, поля контракта и пустой evidence. Прямой путь и cache/cold-open используют ту же проверку; несовпадение даёт `InvalidDataException` до RTL. Wire v4 прежний. SourceReviewed, Release CLI BuildConfirmed (1131 предупреждение, 0 ошибок), acceptance NotRun. [Очередь](../../TEST_TODO.md#fg-0506c553--exact-materialization-inventory).

<a id="fg-0506c552--narrow-comparator-routes"></a>

### FG-05/06 · C552 narrow comparator routes

Штатный вход — `csharp-hls produce --result-format scalar-mapping-v4 --architecture fixed --stop-after hwir`. В контракте `CW-C552-OPERAND-ROUTES` каждая conditional unit, включая форму без mux, сверяется с сертифицированной combined operation по resource, capacity, occupancy, II и latency. Производный Select закрепляется за одним слотом, сохраняет типы и порядок operands, имеет точное назначение ресурса и готовность до issue. Требуется единственная Value dependence к combined operation с distance 0 и separation по route latency. Source mappings покрывают операции C#; производный Select покрывается operand row. Нарушение даёт `InvalidDataException`. Допуск v3 и схема v4 сохраняются.

Для приёмки нужны закреплённые C# и CLR-векторы обеих ветвей от kernel owner и schedule/FU rows от владельца цели. Сравнить формы с одним, двумя и нулём operand mux, затем передать точные v4 bytes в Studio ToolProviders для live/reopen. Подмены resource/latency/occupancy/II и повтор Value edge должны отклоняться до выдачи отчёта. RTL наблюдение проверяется отдельно по захвату Host/Linux.

Core WriterReady, Studio ReaderReady. Release CLI и Studio Integration BuildConfirmed, исполнение и live/cold обмен NotRun. [Узкие сравнения](../../TEST_TODO.md#fg-0506c552--narrow-comparator-routes) · [Reservation и векторы](../../TEST_TODO.md#fg-0506c552--v4-conditional-unit-reservation) · [Studio handoff](../RepairPlan/handoff-studio.md#cw-c552-operand-routes-v4)

## FG-05 · GAP-05 — multi-opcode FU и resource sharing

Core Scheduling и HWIR отвечают за привязку операций BIR к ресурсам цели. `HardwareVariantCompiler` принимает `Cpu8080P0AllocationCatalog` для одиночной сборки, пакетных вариантов и поиска совместимого checkpoint. Каталог задаёт типы операций, ёмкость, задержки, занятость, II и ресурсы мультиплексоров.

`ConditionalUnitAllocation` объединяет совместимые чистые взаимоисключающие операции с единственным потребителем. Поддерживаемые формы включают сравнения, сдвиги, унарные операции и преобразования разрядности. При объединении сохраняются исходные идентификаторы операций, порядок и типы операндов, знаковость и маски сдвигов. При недостатке ресурсов или доказательств сохраняется исходное размещение. [Привязка FU](../../../src/CircuitWeave.Orchestration/ConditionalUnitAllocation.cs)

<a id="fg-0506a06--net-fu-route-capacity"></a>

### FG-05/06 · A06/C552 · Чистая ёмкость FU для маршрутов операндов

Проверка учитывает полное изменение спроса в каждом pool после rewrite. Удалённая mutually exclusive arm и result Select освобождают reservations, добавленные operand routes расходуют typed Select pool. Например, две signed Int32 comparisons занимают comparator pool ёмкостью 2, а Boolean Select — отдельный pool ёмкостью 1. Перенос одного operand mux в comparator pool освобождает reservation comparison, но добавляет typed Select reservation; Boolean Select освобождается. Rewrite допускается, если снижает перегрузку и не перегружает pool, ранее бывший в capacity. Иначе сохраняется исходное размещение. Схема и pins прежние. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Следующий результат — независимые branch values и RTL replay при давлении в одном pool и общей comparator pool. Kernel owner предоставляет ожидания; target owner — FU profile; Host/Linux — captures. [Очередь](../../TEST_TODO.md#fg-0506a06--net-fu-route-capacity).

<a id="fg-0506t12--unsigned-logical-shift-bir"></a>

### FG-05/06 · T12 — Unsigned logical shift through typed BIR

Exact built-in unsigned `uint` and `ulong` `>>>` requests use the existing typed `ShiftRight` BIR form, matching unsigned `>>`. The signed qualifier retains its previously admitted direct-lowering path. `ConditionalUnitAllocation` can therefore share mutually exclusive unsigned `>>` and `>>>` operations when their typed signatures, data types and FU profiles match. The existing Int32 shift-count input and width-specific 5/6-bit mask are preserved. SourceReviewed, Release CLI BuildConfirmed,  The next independent result is exact BIR/HWIR and RTL comparison with CLR values, count boundaries and preservation of the previously admitted signed direct path. [Queue](../../TEST_TODO.md#fg-0506t12--unsigned-logical-shift-bir)

<a id="fg-0506t12--fixed-shift-wiring"></a>

### FG-05/06/T12 — Fixed shift wiring

The shared shift-chain matcher also runs in `FixedPipelinePlan.Build` after conditional allocation and before CSE/forwarding. It checks signed and unsigned 32/64-bit `ShiftLeft` and `ShiftRight`, exact Int32 count and data identities, required bitcast wrappers, zero extension only for 64-bit counts, and the exact operation opcode with its 5/6-bit mask. Conditional allocation still requires private auxiliary nodes. The verifier requires auxiliary nodes to stay unscheduled. SourceReviewed, Release CLI BuildConfirmed,  The next independent result is all four data types across both directions, count boundaries including negative values, and exact refusal on mutated wrapper, extension, operand or mask. [Queue](../../TEST_TODO.md#fg-0506t12--fixed-shift-wiring)

<a id="fg-0506a06--fixed-conversion-wiring"></a>

### FG-05/06/A06 — Fixed conversion wiring

`ConditionalUnitAllocation` and `FixedPipelinePlan.Build` share one exact integral-conversion matcher. Before CSE, it verifies the BIR conversion kind and exact source/result types and source ID against `sext`, `zext`, `trunc` or `bitcast`. Signedness-changing widening also requires the expected private-result `bitcast` wrapper around the widening node. The exact BIR signature disambiguates `char` from `ushort`, which share the same 16-bit HWIR representation. Allocation retains its private-auxiliary requirement and FixedPipeline requires auxiliary nodes to be unscheduled. SourceReviewed, Release CLI BuildConfirmed,  The next independent result covers widening, narrowing, reinterpretation, signedness bridges and char/ushort, with mutations for source ID, type, opcode and wrapper. [Queue](../../TEST_TODO.md#fg-0506a06--fixed-conversion-wiring)

## FG-06 · GAP-06 — scheduling BIR, FU и задержек памяти

`ScheduleProblemBuilder` строит граф зависимостей SSA и принимает явные ограничения портов. Проверяющий сертификата сверяет намерение BIR, размещение, зависимости, ёмкость, занятость и время готовности результата. `StepStaScheduleV1.CreateSerial` использует один общий ресурс памяти 1R/1W с handshake, задержку чтения 0…30 тактов, немедленный commit записи и II от задержки чтения плюс 2 до 32. Аппаратное расписание и архитектурные T-состояния учитываются раздельно. Для циклической RAM действуют ограничения [фазы 04](04-loop-banking.md).

<a id="fg-0506a06--fixed-negation-wiring"></a>

### FG-05/06/A06 — Fixed unary negation wiring

`FixedPipelinePlan` проверяет `Negate:Int32` и `Negate:Int64` тем же `MatchNegation`, что используется в `ConditionalUnitAllocation`. Допускается только точный BIR operand во втором входе `sub(0, value)`, private zero-константа того же signed типа, `Wrap` overflow и отсутствие fault semantics; BIR signature должна совпасть точно. При расхождении fixed путь отказывает с `Fixed HWIR negation differs from the BIR projection` до forwarding. Для общего FU сохраняются прежние проверки private zero auxiliary node. Штатный вход `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`.  [Queue](../../TEST_TODO.md#fg-0506a06--fixed-negation-wiring)
<a id="fg-06a07--fixed-value-dependence-reconciliation"></a>

### FG-06/A07 — Fixed value-dependence reconciliation

`FixedPipelinePlan.Build` requires the projection and certificate problem to have the same operation IDs and exact typed Value edge set. It also walks each physical scheduled-root operand through auxiliary HWIR nodes and compares the resulting producer/consumer frontier with those Value edges before CSE aliasing and forwarding. Constants and root inputs are leaves. Casts, negation wrappers, shift masks, muxes, ROM address cones and ConditionalUnitAllocation routes remain supported when their scheduled root frontier matches the BIR graph. No timing, default or schema changes.  [Queue](../../TEST_TODO.md#fg-06a07--fixed-value-dependence-reconciliation)

<a id="fg-06a07--fixed-direct-operand-identity"></a>
<a id="fg-06a07--fixed-direct-operation-types"></a>

### FG-06/A07 — Fixed direct operand identity

For directly lowered nodes, `FixedPipelinePlan.Build` checks exact projected intermediate result type, Wrap overflow mode, no fault semantics, physical opcode and ordered operands for Add, Subtract, Multiply, And, Or, Xor, Not, Select and RomRead. Formal operands resolve by exact input-port ordinal and constants by value identity. A synthesized route Select uses its actual typed route result, such as an Int32 shift count. Projection result types are internal JsonIgnore data and are recovered from current admission at cold reopen. Unrecognized direct signatures refuse. The existing scheduled-root frontier check remains responsible for auxiliary chains and conditional rewrites.  The next independent result is a CLR/HWIR comparison that permutes operands and substitutes type, overflow/fault mode or ROM address, then checks exact refusal while confirming commutative operations and constant identity. [Queue](../../TEST_TODO.md#fg-06a07--fixed-direct-operation-types)

<a id="fg-06a07--fixed-rom-image"></a>

### FG-05/06/A07 — Fixed ROM image binding

`FixedPipelinePlan.Build` сверяет RomRead с typed BIR projection: точный тип результата, все ROM words в исходном порядке и адресный SSA operand. При mismatch fixed путь отказывает с `Fixed HWIR ROM differs from the BIR projection`. `RomImage` в проекции исключён из JSON wire, поэтому semantic/architecture reopen использует свежие admission evidence после прежней byte-equality проверки checkpoint; внешняя схема и pins не меняются. Штатный вход `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`.  [Queue](../../TEST_TODO.md#fg-06a07--fixed-rom-image)
<a id="fg-06a07--fixed-literal-payload"></a>

### FG-06/A07 — Fixed literal payload binding

`FixedPipelinePlan.Build` сверяет каждый non-formal BIR input с HWIR constant по exact SSA ID, `HwBitVectorType` и битовому payload. Проверка охватывает constants во вложенных/auxiliary routes до forwarding и literal-valued additional output в совместном расписании, где есть хотя бы одна операция; расхождение получает `Fixed HWIR literal differs from the BIR projection`. При composition root-local literals входят в scoped SSA namespace, ConditionalUnitAllocation сохраняет словарь literals без payload-based deduplication. Projection `InputLiterals` помечен `JsonIgnore`; cold semantic/architecture path восстанавливает его из текущих admission evidence после прежнего byte-equality checkpoint. Внешняя схема и pins не меняются. Штатный вход `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`.  [Queue](../../TEST_TODO.md#fg-06a07--fixed-literal-payload)
<a id="fg-06a07--fixed-port-types"></a>

### FG-06/A07 — Fixed formal and output type continuity

`FixedPipelinePlan.Build` сверяет каждый formal BIR input с HWIR input port по сохранённому ordinal и точному типу. Для outputs сравнивает упорядоченные BIR return types, HWIR output ports и drives. Несовпадение типа formal даёт `Fixed HWIR formal type differs from the BIR projection`; порядок или тип output — `Fixed HWIR output order or type differs from the BIR projection`, до forwarding. Joint roots могут иметь разный порядок formal inputs, если общие ports имеют равные полные contracts; root-local ordinals отображаются на shared port ordinals. Projection type maps исключены из wire через `JsonIgnore`; cold путь восстанавливает их из текущих admission evidence после checkpoint byte equality. Внешняя схема/pins сохранены.  [Queue](../../TEST_TODO.md#fg-06a07--fixed-port-types)
<a id="fg-06a07--fixed-comparison-identity"></a>

### FG-06/A07 — Fixed comparison identity

`FixedPipelinePlan.Build` checks all six comparison BIR kinds against their exact formal operand identities and physical `eq`, `lt_signed` or `lt_unsigned` nodes. GreaterThan and LessThanOrEqual reverse physical operands. NotEqual, LessThanOrEqual and GreaterThanOrEqual require the private Boolean `not` wrapper around the expected comparator. The same mapping applies to conditional-unit rewrites. SourceReviewed, Release CLI BuildConfirmed,  The next independent result permutes each comparison's operands and wrapper, then checks CLR values and typed refusal for a missing or shared `not` node. [Queue](../../TEST_TODO.md#fg-06a07--fixed-comparison-identity)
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

C593 сверяет владельца Step и исходники привязок явного и выводимого BIR. HWV1040 отклоняет смену источника или тела NOP, нарушение порядка чтений STA, адреса или данных записи, PC и числа тактов.

**RW-47 / T28 · P0 · SourceReviewed, Release CLI BuildConfirmed; execution NotRun.** `BindingSha256` v2 связывает одну Compilation и достижимые методы; Semantic/BIR pins отделены от Schedule/HWIR/RTL. Manifest остаётся v1, граф ключей v2 отклоняет старые ключи. Для сравнения нужны два retained manifest и два внешне закреплённых набора pins. [Вычисление binding](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedCpuWindow.cs#L84) · [Ключи checkpoint](../../../src/CircuitWeave.Orchestration/CpuWindowCheckpointStore.cs#L113)

C622 добавляет `pipeline preview-cpu-mixed` для семантической сверки STA/NOP/CMA с покадровыми ожиданиями; аппаратное планирование и replay смешанного профиля не заявлены. Подробности — [фаза 02](02-control-memory.md) и [очередь C622](../../TEST_TODO.md#c622--cpu--mixed-window-preview).

**C593 · Isolated FU capacity and II.** См. [изолированные оси](#c593--isolated-fu-capacity-and-ii) для `target-fu-capacity` и `target-fu-ii`. Изменение несвязанного ресурса даёт `FG-CPU-WINDOW-TARGET`. [Реализация](../../../src/CircuitWeave.Cli/CpuWindowPhysicalAxes.cs) · [Очередь C593](../../TEST_TODO.md#c593--isolated-fu-capacity-and-ii)

[SEM1/SEM2](SEM1-SEM2-independent-vectors.md) · [Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance) · [Core/HB](../RepairPlan/handoff-core-hb.md)

<a id="c624-смешанный-checkpoint-и-rtl"></a>

## C624 · Смешанный checkpoint и RTL

Для `pipeline preview-cpu-mixed` нужны pinned request, точные Step/ProcessOp/STA/NOP/CMA symbols одной Compilation, compiler inputs, полный образ 64 КиБ и независимые кадры. Preview сверяет ordered reads/write, cycles, состояние и SHA каждого образа. Admission SEM1/SEM2 требует отдельной проверки source и lineage одной попытки. Предложенные vectors остаются без подтверждённого admission. Checkpoint v1 покрывает STA/NOP, v2 добавляет CMA. Preview, dedicated/shared HWIR, retain/cold-open и EXT03 capture/reopen имеют отдельные свидетельства. Physical reports и Studio имеют отдельные критерии. [Preview](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.CpuMixed.cs) · [Capture и Studio](00-capture-studio.md) · [PPA](08-ppa-backends.md).

SourceReviewed; acceptance и внешний обмен NotRun. CPU/sample owner утверждает независимые SEM1/SEM2, владелец компиляции предоставляет конфигурацию и pins, Host/HB — same-attempt pins, Host/Linux — RTL captures. [SEM1/SEM2](SEM1-SEM2-independent-vectors.md) · [Очередь C624](../../TEST_TODO.md#c624--whole-cpu--mixed-checkpoint-and-ext03)

<a id="c624-mixed-proposed-vectors"></a>

### C624 · Proposed mixed vectors

CPU/sample owner должен утвердить два предложенных окна с PC `0100h` и wrap PC `FFFCh`, CMA на `FFFFh`, `A=5Ah → A5h`, stores на `2010h` и `2011h` и SHA исходного/итогового 64 КиБ образа. Admission и acceptance NotRun. [Векторы](SEM1-SEM2-independent-vectors.md#c624-mixed-proposed-vectors) · [Очередь](../../TEST_TODO.md#c624--proposed-mixed-sem-vectors)

<a id="c624--retirement-state-inspection-v1"></a>

`--include-retirement-state true` в `pipeline inspect-cpu-window` и `inspect-cpu-rtl` выдаёт списки dedicated/shared: opcode, PC/A до и после, reads/write, cycles, SHA образов, BIR и effect map. Cold schema `cw.cpu-window-inspection/v3`, RTL и fault — `cw.cpu-window-rtl-inspection/v2` и `cw.cpu-window-rtl-fault-inspection/v2`. RTL pins включают capture и native RTL обеих схем. Fault не даёт retirement на fault edge. `memoryScope` — `replayed-memory-model`. Для физического состояния нужен независимый RAM/Host artifact. Без флага схемы прежние. SourceReviewed, BuildConfirmed, acceptance NotRun. [CLI](../../../src/CircuitWeave.Cli/CpuWindowInspectCommand.cs) · [Очередь](../../TEST_TODO.md#c624--retirement-state-inspection-v1)

<a id="c624--distinct-ext03-tool-invocations"></a>

### C624 · EXT03 pair preparation and invocation separation

<a id="c624--paired-ext03-preflight"></a>

Linux `CaptureRetainedCpuWindowRtlAsync` preflights both staged requests before either invocation, checking paths, pins, Icarus plan/harness budgets and readback. A failure identifies the side with `FG-CPU-WINDOW-RTL-PREPARE`; import retains the existing schema. External execution remains NotRun. [Queue](../../TEST_TODO.md#c624--paired-ext03-preflight).

Каждая сторона требует уникальные invocation SHA (`HWV1044`), отдельные run directories и transcript SHA. У matched dedicated/shared пары invocation SHA не пересекаются; повтор между сторонами даёт `FG-CPU-WINDOW-RTL-PAIR`. Это CandidateOnly, acceptance NotRun. Host/Linux предоставляет captures и custody; проверка cold-open пары остаётся отдельной границей. [Очередь](../../TEST_TODO.md#c624--distinct-ext03-tool-invocations).

## T29/RW48 · Live Step preview

STA-first preview связывает исходные `Step`, `ProcessOp`, STA и NOP в одной Compilation. Кандидат HWIR сверяется по серийному C554 календарю, где архитектурные T-states остаются 13/4; для `OperandAddress` одна ADD16 линия вычисляет оба адреса, а latency 1/2, II, occupancy и выдача после ответа задаются профилем. Ранний speculative issue отклоняется. Задержка слота или retirement должна расходиться с независимыми ожиданиями даже при совпадающих конечных эффектах. SourceReviewed, Release CLI BuildConfirmed; execution NotRun. CPU/Host предоставляет pinned request/capture и STA/NOP ожидания, target owner — календарь; RAM events, native/CIRCT capture и cold parity проверяются отдельными маршрутами ниже. [Очередь](../../TEST_TODO.md#t29rw48--live-cpustep-stanop)

## T29/RW48 · Live Step bus plan v1

`pipeline preview-cpu-step --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin> --step-bus-plan <profile>` выдаёт PreviewOnly v2 с кандидатом HWIR и планом EXT03; без опции сохраняется preview v1. Профили: `sta-nop`, `missing-fetch-response`, `unsupported-opcode`, `unsolicited-response`, `late-high-response`, `post-store-response`, `busy-start`, `parity-reset`, `reset-stale-fetch`, `store-stall`, `early-high-response`, `early-low-response`, `reset-before-store`, `reset-after-store`. Область ограничена 2–64 кадрами STA/NOP, одним кандидатом и образом памяти 64 KiB.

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

Профили `parity-reset`, `reset-stale-fetch`, `store-stall`, `early-high-response`, `early-low-response`, `reset-before-store` и `reset-after-store` требуют для холодного `inspect-cpu-step-circt` независимые `--expected <absolute-json> --expected-sha256 <pin>` со схемой `circuitweave.clocked-expectations/v1`. Для остальных профилей таблица необязательна, а при наличии сверяются все фронты. SourceReviewed, внешний экспорт и исполнение NotRun.

Профиль `reset-stale-fetch` требует положительную latency памяти. Reset отменяет ожидающий fetch на слоте ответа, после чего replay проверяет поведение запоздалого ответа. `pipeline reopen-cpu-step-parity` всегда принимает закреплённые expectations, Host profile и парный receipt. SourceReviewed, запуск NotRun. [Очередь](../../TEST_TODO.md#t29rw48--live-step-paired-replay-v1).

## T29/RW48 · Live Step store stall

`pipeline preview-cpu-step --step-bus-plan store-stall` удерживает активный STA store на двух disabled edges с изменёнными входами. Replay проверяет сохранение выходов, принимает запись на разрешённом фронте и удерживает состояние после записи. Сверка образа и retirement выполняется штатным replay. `inspect-cpu-step-circt` требует независимые `--expected` и `--expected-sha256` для этого профиля. SourceReviewed, внешнее исполнение и parity NotRun. [Очередь](../../TEST_TODO.md#t29rw48--live-step-store-stall).

## C593 · RW-47/T28 · оси сравнения v3

`pipeline compare-cpu-window` принимает два pinned checkpoint с `--stage-root`, `--manifest-sha256`, `--pins`, `--pins-sha256` и соответствующими `--baseline-manifest-sha256`, `--baseline-pins`, `--baseline-pins-sha256`. Для `--change source|reference|options` нужны `--baseline-request` и `--request`, чьи байты сверяются с pins. Выбранная ось меняет Semantic/BIR keys при сохранении остальных входов, target и эффектов. Generator и framework authority исключены из профиля.

До открытия checkpoint CLI предварительно проверяет оба request по `RequestSha256` из отдельно проверенных pins. Недоступный, неканонический, linked, превышающий лимит или подменённый request даёт `RW47-COMPILATION-AXIS`, exit 2, указывает сторону `baseline`/`candidate` и не публикует stdout отчёт. [Очередь](../../TEST_TODO.md#c593--compiler-axis-request-preflight).

<a id="c593--compiler-axis-step-binding"></a>

Для каждого обычного pinned request выбранный Step повторно разрешается из его compiler snapshot текущим Roslyn. Raw source SHA сверяется с сохранёнными Step bytes, exact symbol digest — со всеми STA-календарями dedicated/shared. Версия Roslyn должна совпадать с request. Подмена даёт `RW47-COMPILATION-AXIS`. Generator/framework authority вне допуска; ProjectSha256 фиксирован на всех трёх осях. CaptureSha256 исключён из сравнения и не подтверждает provenance независимым pin. Физические оси проверяются отдельно. SourceReviewed, acceptance NotRun. [Очередь](../../TEST_TODO.md#c593--compiler-axis-step-binding).

<a id="c593--compiler-axis-exact-symbol"></a>

Resolver использует compiled source nodes cached snapshot и одну owner compilation. `ResolveWithEvidence` разрешает метод; его точный documentation ID и digest сверяются со всеми STA-календарями обеих схем. Неразрешимый символ или несовпадение дают `RW47-COMPILATION-AXIS`. Форматы схем сохраняются. SourceReviewed, Release CLI BuildConfirmed (2132 предупреждения, 0 ошибок), acceptance NotRun. [Очередь](../../TEST_TODO.md#c593--compiler-axis-exact-symbol).

Для target-осей request, ранние ключи, BIR, образ и эффекты сохраняются. `target-clock` меняет период, `target-fu-budget` допускает capacity или II non-memory FU; изолированные оси ниже ограничены одним полем. Отчёт `cw.cpu-window-comparison/v3` содержит evidence оси, stage keys и SHA обеих схем. Изменение соседних входов отклоняется.

Для compiler-осей cold-open подтверждает uniform target и перестраивает календарь каждого кадра. Dedicated/shared calendars сверяются по назначению, зависимостям, resource intervals и retirement slots; нормализуется только BIR intent. Serial и `OverlapNextPc` сохраняют разные режимы. [Классификация](../../../src/CircuitWeave.Cli/CpuWindowCompilationAxes.cs) · [Физические оси](../../../src/CircuitWeave.Cli/CpuWindowPhysicalAxes.cs) · [CLI](../../../src/CircuitWeave.Cli/CpuWindowInspectCommand.cs) · [Очередь v1](../../TEST_TODO.md#c593--rw47t28-comparison-axes-v1) · [Schedule mode](../../TEST_TODO.md#c593--compiler-axis-schedule-mode) · [Полные календари](../../TEST_TODO.md#c593--compiler-axis-full-calendars).

SourceReviewed, Release CLI BuildConfirmed; результат v3 — CandidateOnly. Повторный retain, cold-open, парное сравнение и внешнее исполнение остаются NotRun. CPU/Host предоставляет requests, companion, pins и независимый oracle; владелец цели — period и FU profiles.

<a id="c593--cold-native-rtl-lineage"></a>

### C593/C624 · Cold native RTL lineage

`OpenScheduledCpuWindowCheckpoint` после HWIR/BIR replay восстанавливает ABI и повторно выдаёт native RTL обеих схем. Проверка допускает LF/CRLF, сохраняя исходный raw digest pin; несовпадение даёт `FG-CPU-WINDOW-CHECKPOINT`. SourceReviewed, Release CLI BuildConfirmed (6408 warnings, 0 errors); cold-open NotRun. CPU/Host предоставляет pinned checkpoint. [Reader](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.CpuWindow.cs) · [Очередь](../../TEST_TODO.md#c593--cold-native-rtl-lineage).

Compiler axes фиксируют `ProjectSha256` и project bytes, выделяя изменения snapshot inputs. `CaptureSha256` остаётся отдельной границей provenance: independently pinned capture bytes не проверяются. [Классификация](../../../src/CircuitWeave.Cli/CpuWindowCompilationAxes.cs).

<a id="c593--paired-retirement-comparison"></a>

### C593 · Paired retirement comparison

После сверки осей и calendar comparison проверяет архитектурный retirement обеих схем: ordinal, PC/A до и после шага, cycles, порядок RAM reads, write и SHA начального/итогового образов на каждом кадре. Несовпадение отклоняется до публикации. CPU/Host предоставляет независимые ожидания и pinned checkpoint pair; acceptance/execution NotRun. [Реализация](../../../src/CircuitWeave.Cli/CpuWindowInspectCommand.cs) · [Очередь](../../TEST_TODO.md#c593--paired-retirement-comparison).

<a id="c593--isolated-fu-capacity-and-ii"></a>

`target-fu-capacity` и `target-fu-ii` допускают изменение одного поля занятого non-memory FU во всех retained кадрах. Остальные schedule facts и ранние pins сохраняются. Физические ключи сверяются отдельно. Владелец цели предоставляет pinned пару для проверки отказа при изменении соседнего поля. [Очередь](../../TEST_TODO.md#c593--isolated-fu-capacity-and-ii).

<a id="c593--target-ram-read-latency"></a>

### C593 · Target RAM read latency

`target-ram-read-latency` нормализует только read latency и производные latency/occupancy fetch, low, high и зависимости. Memory II, порты и ранние pins должны совпадать. Отчёт содержит latency и retirement cycle каждого кадра до и после. Владелец цели предоставляет pinned пару. [Очередь](../../TEST_TODO.md#c593--target-ram-read-latency).

<a id="c593--target-ram-ii"></a>

### C593 · Target RAM II

`target-ram-ii` меняет serial RAM II в обеих схемах в пределах read latency + 2…32. Нормализуются только II памяти и EffectOrder fetch → low → high → store. Остальные target facts, ранние keys и retirement effects сохраняются. Отчёт CandidateOnly v3 содержит II и retirement cycle каждого кадра до и после. Владелец цели предоставляет pinned пару, CPU — независимые ожидания. [Очередь](../../TEST_TODO.md#c593--target-ram-ii).

## T29/RW48 · Ранний ответ и граница NOP-first

`early-high-response` использует первый фактический STA и слот перед ответом старшего байта при положительной latency. Старший байт берётся из текущего образа, отказ проверяется на копии состояния, затем проверяются повторный start, штатный слот ответа и reset. SourceReviewed, приёмка NotRun. CPU/Host предоставляет закреплённые request, capture и независимые ожидания, владелец цели — серийный календарь с положительной latency. [Очередь](../../TEST_TODO.md#fg-12t29--early-high-byte-response).

<a id="t29rw48--early-low-byte-response"></a>

Профиль CLI `early-low-response` использует первый STA с положительной latency и предъявляет верный low byte в слоте `lowSlot + latency − 1`. При L=1 предъявление совпадает с принятием low read, а штатный ответ должен прийти в следующем enabled slot. Fetch и low read принимаются один раз; ранний ответ устанавливает sticky fault без high read, store или retirement. Повтор с тем же байтом в штатный слот не снимает fault; disabled reset очищает его, затем новый fetch принимается нормально. SourceReviewed, acceptance NotRun. CPU/Host предоставляет pinned SEM, image и независимые expected pins; target owner — serial calendar; Host/Linux — captures. [Очередь](../../TEST_TODO.md#t29rw48--early-low-byte-response).

В текущем live профиле первый кадр остаётся STA. CLI связывает исходные pins с первым STA, derivation и replay требуют начальный STA, а проверка SEM закрепляет исходный PC, полный образ и результат. Для NOP-first нужны отдельные независимые SEM pins и образ с ожиданиями от CPU/Host, серийная цель от владельца и согласованное расширение reader и календаря. SourceReviewed, приёмка NotRun. [Очередь](../../TEST_TODO.md#t29rw48--nop-first-admission).


## T29/RW48 · Reset before and after store

`reset-before-store` проверяет сброс на фронте ещё не принятой STA-записи, `reset-after-store` проверяет сброс после принятия и до retirement. На обоих путях replay сверяет состояние контроллера и повторный fetch по reset PC, затем продолжает чистую архитектурную сверку. Принятая внешней RAM запись сохраняется, а подавление записи при reset/disabled требует отдельного контракта и проверки владельца RAM. SourceReviewed, Release CLI BuildConfirmed, внешнее исполнение NotRun. CPU/Host и владелец цели предоставляют закреплённые входы, ожидания и серийный календарь, Host/Linux — независимый захват. [Очередь](../../TEST_TODO.md#fg-12t29--reset-store-profiles).

<a id="t29rw48--paired-ram-observation-v1"></a>

T29/RW48 принимает независимое RAM observation и в `reopen-cpu-step-parity` для CIRCT paired replay. Схема `circuitweave.live-step-circt-memory/v1` связывает observation с receipt SHA, CIRCT RTL и invocation. При передаче CIRCT observation отчёт использует schema v2 и включает `circtMemoryObservation`. Опциональная paired native сторона задаётся отдельно закреплёнными `--native-memory-observation` и SHA; её envelope `circuitweave.live-step-native-memory/v1` связан с тем же receipt, native RTL и каноническим SHA native capture. CIRCT и native envelopes имеют собственные pins. Отчёт schema v3 требует совпадения initial/final image SHA и числа reads/writes; `memoryParityScope` равен `accepted-events-and-image-hash`. Каждый reader проверяет принятые event records против соответствующих кадров, но этот результат не доказывает физический Q sampler или custody. Standalone native остаётся отдельным путём через `inspect-cpu-step-rtl` и `--memory-observation`.  CPU/Host предоставляет request, образ и ожидания SEM. RAM/Host закрепляет независимые события и SHA образа. Владелец цели задаёт календарь. Host/Linux отвечает за capture и custody. Следующий результат — независимые native и CIRCT observations/captures, cold reopen и mutation refusals. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [CIRCT pair](../../../src/CircuitWeave.Cli/CpuStepCirctCommand.cs) · [Очередь](../../TEST_TODO.md#t29rw48--paired-ram-observation-v1).

## T29/RW48 · RAM retirement v1

RAM observation сверяет каждое принятое чтение/запись с независимым кадром STA/NOP, моделирует latency по enabled slots, применяет write ровно один раз и на retirement проверяет ordinal, PC, отсутствие активного запроса/write/fault, завершение чтений и image SHA кадра. Поддержанные preview profiles читают native и paired native/CIRCT readers; `store-stall` проверяет удержание write, `reset-before-store`/`reset-after-store` — соответственно ноль/одну принятую запись. Input image — ровно 64 KiB, latency 0…30, до 4096 rising edges, observation JSON до 1 MiB и 160000 tokens. Native inspection и CIRCT paired replay используют отдельные capture bindings; CIRCT envelope привязан к receipt, CIRCT RTL и invocation. Это проверка RAM-модели по независимым observations и кадрам, не физического RAM sampler. Остаются нужны pinned CPU/Host и RAM/Host inputs, serial target calendar, native/CIRCT captures и cold reopen. [Профили](#t29rw48--live-step-bus-plan-v1) · [Очередь](../../TEST_TODO.md#t29rw48--ram-retirement-v1).

<a id="t29rw48--ram-reader-cpu-frame"></a>

### T29/RW48 · RAM reader CPU frame binding

Общий `CheckCore` связывает standalone native observation и paired native/CIRCT observations с независимыми CPU frames. На initial reset сверяются PC/A первого кадра, ordinal 0, отсутствие request/write и отсутствие retirement. При retirement проверяются PC, следующий ordinal, A и точное число cycles кадра вместе с RAM version/image SHA. Профиль ограничен STA-first STA/NOP. Несовпадение возвращает типизированный `T29-LIVE-STEP-MEMORY`.  CPU/Host предоставляет закреплённые кадры, Host/Linux — captures; следующий результат — адресный native/CIRCT replay с cold reopen. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Очередь](../../TEST_TODO.md#t29rw48--ram-reader-cpu-frame)
<a id="t29rw48--reset-image-binding"></a>

Для `reset-before-store` и `reset-after-store` reader дополнительно связывает текущий образ с независимым первым кадром. Начальный SHA кадра должен совпасть с начальным pin образа. До store принимается ноль записей и SHA остаётся начальным. После store требуется одна принятая запись и SHA равен `ResultImageSha256` кадра. Финальный SHA сверяется с тем же pin и с observation. Проверка применяется к standalone native и paired native/CIRCT через общий reader. Схемы и предел 64 KiB сохранены.  Владелец CPU предоставляет pinned кадр, RAM/Host — события и образ, Host/Linux — захваты. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs)

<a id="t29rw48--ram-reader-response-fault-state"></a>

### T29/RW48 · RAM reader response fault state

Общий RAM reader сверяет одинаковые start, response_valid и read_data на отключённом фронте и следующем fault-фронте. Он проверяет удержание Q, состояние по независимому кадру CPU и sticky fault на retry. На disabled reset остаётся активным start, а response_valid и read_data обнулены. Следующий разрешённый фронт выставляет первый fetch из reset PC/A. Несовпадение даёт `T29-LIVE-STEP-MEMORY`. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Состояние при fault](../../TEST_TODO.md#t29rw48--ram-reader-response-fault-state) · [Стимул и reset](../../TEST_TODO.md#t29rw48--disabled-fault-offer)

<a id="t29rw48--response-latch-destination"></a>

Общий RAM reader сохраняет ordinal каждого pending read byte. На due enabled response меняются только соответствующие opcode, low или high latch. Поздний ответ отменённого reset fetch не имеет destination и не меняет ни один latch. Проверка выполняется по expected Q каждого фронта до сверки retirement. Отказ возвращает `T29-LIVE-STEP-MEMORY`.  Профиль fault probes продолжает использовать отдельную проверку fault state. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Очередь](../../TEST_TODO.md#t29rw48--response-latch-destination)

## T29/RW48 · RAM response probes v1

Поддержанные профили `pipeline preview-cpu-step` доступны читателям RAM в `inspect-cpu-step-rtl` и `reopen-cpu-step-parity`. Неизменны STA-first, независимые pins, ограничение 4096 фронтов и 1 MiB на observation. При ошибке ответа сверяется только записанная часть трассы. Последний fetch после reset остаётся запросом на выходе контроллера до следующего разрешённого фронта. В `reset-stale-fetch` запись продолжается через штатные кадры. [Фаза 07](07-interfaces.md#t29rw48--ram-response-probes-v1) · [Очередь](../../TEST_TODO.md#t29rw48--ram-response-probes-v1)

<a id="t29rw48--stale-fetch-restart-calendar"></a>

### T29/RW48 · Reset-stale-fetch restart calendar

Shared RAM reader для `reset-stale-fetch` проверяет после отмены outstanding fetch точную последовательность: stale response byte при disabled edge, тот же due byte на enabled edge, новый start с пустым response, disabled hold свежего fetch и disabled second reset. Игнорирование stale ответа сохраняет reset PC/A, idle и нулевые write/retirement; новый fetch использует тот же начальный PC и остаётся непринятым. Несовпадение возвращает `T29-LIVE-STEP-MEMORY`.  CPU/Host и RAM/Host предоставляют pinned frame, календарь и observation; следующий результат — native/CIRCT cold reopen с положительной latency и mutation refusals. [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Queue](../../TEST_TODO.md#t29rw48--stale-fetch-restart-calendar)

SourceReviewed, Release CLI BuildConfirmed, CandidateOnly. CPU/Host и владелец цели предоставляют STA-first SEM и календарь, RAM/Host — отдельно закреплённые события и образ, Host/Linux — захваты для повторного открытия. Исполнение и обмен NotRun.

## T29/RW48 · Store hold and busy start stimulus

RAM reader сверяет входные сигналы трёх disabled фронтов перед первым store и фронта после него. В `busy-start` после cooldown требуется idle без start и новый start для следующего fetch. На reset проверяется восстановление всего выходного состояния контроллера. Изменение проверяется в standalone native и paired native/CIRCT.  CPU/Host передаёт независимые кадры и образ, RAM/Host — события, владелец цели — календарь, Host/Linux — захваты. [Очередь](../../TEST_TODO.md#t29rw48--store-hold-and-busy-start-stimulus).

<a id="t29rw48--post-store-response-calendar"></a>

### T29/RW48 · Post-store response calendar

В `post-store-response` общий reader проверяет видимый store до принятия, включая disabled hold и reset. Адрес, данные, opcode, low/high, PC/A и ordinal должны совпасть с независимым STA кадром. Только enabled фронт без reset принимает запись. На этом фронте request/write очищаются без retirement. До retirement producer подаёт один и тот же unsolicited high byte на disabled и следующем enabled фронтах. Reader сверяет чередование enable, отсутствие нового запроса и записи, сохранение A и байтов инструкции, PC/ordinal/cycles и продвижение phase до retirement. Несовпадение даёт `T29-LIVE-STEP-MEMORY`. Протокол сохранён. SourceReviewed, CLI Release BuildConfirmed, CandidateOnly,  CPU/Host и RAM/Host предоставляют pinned кадры и события, Host/Linux — независимые native/CIRCT captures. [Producer](../../../src/CircuitWeave.Verification/IndependentLadder/LiveCpuStepReplay.cs) · [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Очередь](../../TEST_TODO.md#t29rw48--post-store-response-calendar).

<a id="t29rw48--certified-ram-issue-calendar"></a>

### T29/RW48 · Certified RAM issue calendar (C554)

Подготовка live Step передаёт source-derived `CpuWindowPlan` как внутренний CLR witness в RAM reader. Reader связывает его с pinned input и invocation и сверяет issue fetch/low/high/store, адреса при hold, фазу, gap, cooldown и retirement по C554. Disabled slots не продвигают календарь, reset и fault прерывают последовательность. Архитектурные T-states 13/4 сохраняются отдельно от серийных слотов. Несовпадение даёт `T29-LIVE-STEP-MEMORY`. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), CandidateOnly, внешнее исполнение и обмен NotRun. [Producer](../../../src/CircuitWeave.Cli/LiveCpuStepBusPlan.cs) · [Capture preparation](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.CpuWindowCapture.cs) · [Reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [Очередь](../../TEST_TODO.md#t29rw48--certified-ram-issue-calendar).

<a id="t29rw48--architectural-state-outside-retirement"></a>

### T29/RW48 · Architectural state outside retirement

Общий native/paired native/CIRCT reader сверяет initial reset Q с PC/A первого кадра, `write_data=A` и нулевыми `next_pc/cycles/opcode/low/high/address`. Вне reset и enabled retirement PC, A, ordinal и cycles сохраняются. `next_pc` сверяется с независимым `frame.NextPc` на enabled pre-retirement cadence и удерживается до/после, включая fault. `write_data` вне reset равен прежнему A. Phase Retire захватывает latch, Retire+1 публикует retirement, disabled hold не повторяет retired pulse. Несовпадение даёт `T29-LIVE-STEP-MEMORY`. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), шины/capture/cold NotRun. CPU/Host предоставляет pinned SEM и 64 КиБ образ, target owner — календарь, RAM/Host — события и образ, Host/Linux — captures. [Очередь](../../TEST_TODO.md#t29rw48--architectural-state-outside-retirement) · [next_pc latch](../../TEST_TODO.md#t29rw48--c554-next-pc-latch).

Per-edge address latch проверяется независимо от accepted RAM events. Launch fetch захватывает prior PC, фазы Low/High — адреса соответствующих чтений. Адрес store захватывается при завершении `sta.form-address` на `start + latency` (1…2). В остальных фазах адрес удерживается, включая disabled и inactive slots. Reset проверяется отдельно. Несовпадение даёт `T29-LIVE-STEP-MEMORY`. [Address latch](../../TEST_TODO.md#t29rw48--c554-address-latch).

## C624 · Retained source binding

<a id="c624--cold-processop-fetch-origin"></a>
<a id="c624--retained-nop-symbol-binding"></a>
<a id="c624--cold-legacy-nop-replay"></a>

Store и typed BIR replay связывают Step с STA schedule и ProcessOp с retained BIR. Все NOP имеют одинаковые канонические BIR bytes и непустой documentation ID `M:…` без пробельных и управляющих символов. STA/NOP допускает BIR headers v1/v3. Mixed окно использует v3 и требует совпадения opcode fetch origin (path/span/raw SHA) для всех STA и CMA. Несовпадение отклоняется до публикации. SourceReviewed, Release CLI BuildConfirmed, cold-open и acceptance NotRun. [Fetch origin](../../TEST_TODO.md#c624--cold-processop-fetch-origin) · [NOP identity](../../TEST_TODO.md#c624--retained-nop-symbol-binding) · [STA/NOP compatibility](../../TEST_TODO.md#c624--cold-legacy-nop-replay).

<a id="c624--cold-cma-backing-field"></a>
<a id="c624--cold-cma-memory-bir"></a>
<a id="c624--cold-cma-memory-boundary"></a>
<a id="c624--cold-cma-state-commit"></a>
<a id="c624--cold-cma-state-commits"></a>
<a id="c624--cold-cma-result-selectors"></a>

### C624 · Cold CMA memory and state

Все STA кадры имеют общий `sourceRegionId` с documentation ID поля и source hash, а CMA `backingRegionId` указывает на то же поле. Для schema 3 Store сверяет Step, semantic digest и все байты memory target с текущим образом. Единственное чтение opcode по PC сохраняет `mem_v0` (вход/выход 0), memory phi запрещены. State commits обновляют `cpu.Registers.A` (unsigned byte), затем `cpu.Registers.ProgramCounter` (unsigned ushort), версии 0→1. Четыре result selectors сверяются по ordinal, block, value и effectOrder; cycles/opcode не имеют порядка эффекта. Несовпадение отклоняется. CPU/Host предоставляет pinned mixed checkpoint и независимый SEM. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. [Reader](../../../src/CircuitWeave.Orchestration/CpuWindowCheckpointReader.cs) · [Backing field](../../TEST_TODO.md#c624--cold-cma-backing-field) · [Memory BIR](../../TEST_TODO.md#c624--cold-cma-memory-bir) · [State commits](../../TEST_TODO.md#c624--cold-cma-state-commit) · [Selectors](../../TEST_TODO.md#c624--cold-cma-result-selectors).
