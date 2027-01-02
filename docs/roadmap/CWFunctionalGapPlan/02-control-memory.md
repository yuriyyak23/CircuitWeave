# Фаза 02 · Управление и память

## FG-03 · GAP-03 — CFG, runtime control и sequencer

Core строит typed CFG/SSA для закрытых ветвей и ограниченных переходов. Достижимые predecessor edges сохраняют short-circuit semantics и порядок вычисления. Whole CPU имеет source-bound STA/NOP и semantic preview STA/NOP/CMA. Это ограниченные профили одной Compilation, не общий ISA runtime. IRQ, HALT, произвольные opcodes и общий stateful Step остаются открытыми.

C01 допускает вложенный обычный exact-typed `?:` как операнд `&&` или `||`, если селектор и обе ветви доказаны pure и total. Boolean-типизированные scalar operands, включая сравнения, проходят существующую рекурсивную Boolean-проверку. Behavioral integral значения с typed default поддерживаются при exact type. Например, `gate && ((p || q) == !r)` и `gate || (x != default(int))`. Hardware lowering сохраняет результат short-circuit через Select/mux после доказательства pure/total. HWR0405 остаётся для ветвей с эффектом или возможным fault, CFG и retained paths сохраняют прежние проверки. SourceReviewed, Release CLI BuildConfirmed,  Независимые assertions и runner — [C01 nested Boolean](../../TEST_TODO.md#fg-03c01--nested-boolean-short-circuit) и [C01 ternary operands](../../TEST_TODO.md#fg-03c01--ternary-short-circuit-operands).

C599/C600 закрепляют сохранение PC, единственный вызов ProcessOp и единственное фактическое чтение opcode из памяти. C617 закрепляет проверенные control storage и Bus receiver в bounded Step guards. Подмена symbols или storage отклоняется. Полная семантика interrupt и задержек требует независимых CPU inputs. [Очередь C617](../../TEST_TODO.md#c617--whole-cpu--control-storage-and-retention-report)

<a id="fg-010304--processop-fetch-address-copy"></a>

`ProcessOpSourceBinding.RequireDispatch` допускает одну by-value копию UInt16 параметра location для чтения opcode. За ней может следовать прежняя копия byte результата indexer. Проверяются точные symbols параметра и локальной переменной, единственное использование копии адреса в indexer и исходный Memory receiver. Сам indexer остаётся origin единственного эффекта чтения. SourceReviewed, CLI Release BuildConfirmed, исполнение NotRun. [Очередь](../../TEST_TODO.md#fg-010304--processop-fetch-address-copy).

C621 preview-cpu-cma формирует PreviewOnly для одного закреплённого CMA Step с побитовой инверсией A и modulo UInt16 PC. C622 preview-cpu-mixed сверяет 2…64 кадра STA/NOP/CMA, последовательно перенося PC, A и memory image. Readers используют покадровые независимые expectations и отказывают при неподдержанном opcode или несовпадающем переходе. Hardware parity и квалификация не подтверждены. [Очередь C621](../../TEST_TODO.md#c621--cpu--typed-cma-preview) · [Очередь C622](../../TEST_TODO.md#c622--cpu--mixed-window-preview)

<a id="fg-04--память-от-c-к-birhwir"></a><a id="fg-04--память-от-c-до-birhwir"></a>

## FG-04 · Память от C# до BIR/HWIR

Snapshot-bound Memory SSA сохраняет backing identity, исходный image, memory versions и упорядоченные read/write effects. BoundedRam1R1W принимает ограниченные адресные helpers при доказанных диапазонах. Checked arithmetic проверяется до mask. При неопределённом alias, порядке или port requirement применяется предусмотренный консервативный календарь либо типизированный отказ.

`RoslynBoundedRamMaterializer.RamAddressWord` допускает точный одноразрядный XOR как wrapping Int32 Add через toggled bit только при явном учёте carry uncertainty выше этого бита. Неизвестные старшие разряды должны быть полностью убраны последующей маской: `((index ^ 32) & 63)` допускается, `((index ^ 1) & 63)` — нет, поскольку carry может менять разряды 1…5. Это доказательство адресного профиля; persistent canonical BIR остаётся ADD → AND, и общий memory contract не расширяется.  Следующий результат — независимая address/CLR сверка обоих допусков и отказов на других масках. [Реализация](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBoundedRamMaterializer.cs) · [Очередь](../../TEST_TODO.md#fg-04--bounded-ram-single-bit-xor-address)

<a id="fg-04c550--bounded-ram-signed-inner-mask-offset"></a>

Bounded RAM допускает один signed Int32 formal, inner `&` mask, signed nonzero literal ADD с литералом с любой стороны либо SUB с литералом справа, затем outer `&` mask. Обе маски требуют `0 ≤ mask < RAM depth`. Для offset `delta` проверяются `delta` и `delta + inner` в signed Int32, что сохраняет checked semantics до маскирования. Exact pinned same-type helper с одним caller formal допускается при прежних closure/preflight и single expression или return body. При достаточном кратком BIR summary форма сохраняется, иначе Roslyn выдаёт `AND → ADD → AND`. Retained BIR проверяет signed bounds на исходных raw UInt32 bits.

Форма `((index & inner) | literal) & outer` допускает положительный literal меньше depth, включая overlap. Canonicalization использует `inner & ~literal` и `AND → ADD → AND`. XOR с literal требует disjoint bits. SourceReviewed, acceptance NotRun, Release CLI BuildConfirmed. Kernel и verification owners предоставляют независимую CLR сверку mask bounds, overflow, overlap и helper identity. [OR overlap](../../TEST_TODO.md#fg-04c550--bounded-ram-overlapping-or) · [Signed offset](../../TEST_TODO.md#fg-04c550--bounded-ram-signed-inner-mask-offset) · [Implementation](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBoundedRamMaterializer.cs).

<a id="fg-04c550--inner-mask-hwir-consumer"></a>

HWIR допускает `AND → ADD → AND` отдельно для адресов чтения и записи. Две полные цепочки вместе с RAM и выходом занимают до 14 узлов. Константы и операции сохраняют signed Int32 и wrap. Валидатор сверяет маски с глубиной и читает смещение как signed Int32 из исходных 32 бит. Для inner mask проверяется весь диапазон суммы. CIRCT emitter принимает ту же HWIR-форму без изменения схем. SourceReviewed, Release CLI BuildConfirmed (2132 warnings, 0 errors), acceptance NotRun. Kernel и verification owners предоставляют независимые адреса; Host/Linux — captures. [Validator](../../../src/CircuitWeave.HWIR/HwBoundedRamAddress.cs) · [CIRCT emitter](../../../src/CircuitWeave.Backend.Circt/ClockedRegisterSystemVerilogEmitter.cs) · [Очередь](../../TEST_TODO.md#fg-04c550--inner-mask-hwir-consumer).

<a id="fg-04c550--retained-control-and-hold"></a>

Retained BIR допускает один return block для OldData/NewData либо ровно entry/store/join для NewData. Условие entry должно быть identity write guard, true ведёт в store, false — в bypass. Join phi выбирает `v0` или `v1`. Единственный результат — read-data, а read hold связан с опущенным формальным аргументом прежнего выхода. Другие state effects отклоняются с `CW-RAM-BIR-001`. SourceReviewed, Release CLI BuildConfirmed (2132 warnings, 0 errors), acceptance NotRun. Kernel и verification owners предоставляют независимые vectors; Host/Linux — cold inputs и captures. [Очередь](../../TEST_TODO.md#fg-04c550--retained-control-and-hold).

<a id="fg-04c550--bounded-ram-overlapping-or"></a>

### FG-04/C550 · Overlapping OR address bits

Для exact bounded Int32 address `((r & 19) | 17) & 63` overlap безопасен: OR принудительно устанавливает bits `17`, поэтому Core заменяет inner mask на `19 & ~17 = 2`, сохраняет addend `17` и исходную outer mask `63`. Канонический BIR/HWIR адрес получается как `((r & 2) + 17) & 63`; XOR с перекрывающимися bits остаётся вне допуска, поскольку меняет значение уже установленного входного бита. Разрешён тот же маршрут через exact one-formal helper с прежними closure/preflight и symbol-bound проверками.  [Materializer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBoundedRamMaterializer.cs) · [Queue](../../TEST_TODO.md#fg-04c550--bounded-ram-overlapping-or).

<a id="fg-04c550--same-address-mask-union"></a>

### FG-04/C550 · Same-address mask union

OR и XOR масок одного exact signed Int32 formal допускаются при равном wrapping offset. OR объединяет биты, XOR отменяет только известные пересечения, а unknown bits сохраняются до outer mask. Разный formal или offset даёт `CW-RAM-FE-001`. Typed BIR проходит существующий HWIR/SV путь. SourceReviewed, acceptance NotRun. Kernel и verification owners предоставляют независимые адреса; Host/Linux — captures. [OR](../../TEST_TODO.md#fg-04c550--same-address-mask-union) · [XOR](../../TEST_TODO.md#fg-04c550--same-address-mask-xor).

<a id="fg-04c550--same-address-mask-xor"></a>

### FG-04/C550 · Same-address mask XOR

Правила XOR и unknown bits описаны в [same-address mask union](#fg-04c550--same-address-mask-union). Независимые XOR vectors и отказ при несовпадении formal остаются в очереди. SourceReviewed, acceptance NotRun. [Очередь](../../TEST_TODO.md#fg-04c550--same-address-mask-xor).

Для STA capture закрепляет fetch и два чтения адреса перед единственной записью, последующим PC update и возвратом 13 циклов. Допускаются только перечисленные в source binding точные copies PC/address/A. Проверка зависит от ширины и latency цели. Владелец цели предоставляет clock, ports, latency и ресурсные ограничения. Runtime и RTL проверки остаются NotRun.

## T29/RW48 · Live Cpu.Step · profile STA/NOP

<a id="t29rw48--live-cpustep--profile-stanop"></a>

Штатный pipeline preview-cpu-step принимает pinned C# request и CpuWindowCapturedInput. Step, ProcessOp, STA и NOP проверяются в одной Compilation. Принимаются 2…64 кадра с первым STA и хотя бы одним NOP, 64 KiB memory image и независимым SHA expectations. Профиль декодирует 00h и 32h из memory response, собирает STA address из low/high bytes и пишет captured A. NOP продвигает PC без store. PC wrap остаётся UInt16. Результат PreviewOnly, после retirement сверяется с независимыми ожиданиями.

Bus plan закрепляет STA/NOP ответы, disabled-edge hold, sticky fault и reset recovery. inspect-cpu-step-rtl повторно открывает одну native RTL ветвь из request, CPU input, Host profile и EXT03 receipt. Владелец CPU предоставляет pinned request и independent expectations. Владелец цели предоставляет serial memory latency/resource profile. Host/Linux владеет approved tools и захватом. До поступления этих входов независимый RTL run и cold exchange остаются NotRun. [Bus plan](03-cpu-schedule.md#t29rw48--live-step-bus-plan-v1) · [Bus-plan queue](../../TEST_TODO.md#t29rw48--live-step-bus-plan-v1) · [EXT03](03-cpu-schedule.md#t29rw48--live-step-ext03-capture-v1) · [EXT03 queue](../../TEST_TODO.md#t29rw48--live-step-ext03-capture-v1)

Контроллерский ответ задаёт opcode и операнды. Изменение фактического response должно изменить ветвь либо вызвать pinned mismatch. Штатный повтор старта проверяет повторное чтение с bus addresses. Серийная цель и независимые expectations принадлежат владельцу CPU/цели, пока отдельные pins не предъявлены. [Протокол](03-cpu-schedule.md#t29rw48--live-step-preview) · [Очередь](../../TEST_TODO.md#t29rw48--live-cpustep-stanop)

## Проверки и владельцы входов

Для CFG/memory нужны адресные проверки семантики, typed BIR, memory versions, RAW/WAR/WAW, wrap, self-overwrite и retirement. Владелец CPU предоставляет pinned source, начальные состояния и независимые expectations. Владелец цели предоставляет physical resource profile. Host/Linux владеет утверждёнными инструментами и независимым RTL capture. До поступления входов соответствующий результат остаётся NotRun.

[Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)
