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

Форма `((index & inner) | literal) & outer` допускает положительный literal меньше depth, включая overlap. Canonicalization использует `inner & ~literal` и `AND → ADD → AND`. Для XOR с литералом действует [правило переносов](#fg-04c550--same-address-mask-xor). SourceReviewed, acceptance NotRun, Release CLI BuildConfirmed. Kernel и verification owners предоставляют независимую CLR сверку mask bounds, overflow, overlap и helper identity. [OR overlap](../../TEST_TODO.md#fg-04c550--bounded-ram-overlapping-or) · [Signed offset](../../TEST_TODO.md#fg-04c550--bounded-ram-signed-inner-mask-offset) · [Implementation](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBoundedRamMaterializer.cs).

<a id="fg-04c550--inner-mask-hwir-consumer"></a>

HWIR допускает `AND → ADD → AND` отдельно для адресов чтения и записи; две полные цепочки вместе с RAM и выходом занимают до 14 узлов. Узлы имеют signed Int32 и wrap. Decoder читает константы как raw UInt32: маски должны быть меньше depth (sign-bit masks отклоняются), а только offset переинтерпретируется как signed Int32; для inner mask проверяется верхняя граница суммы. Shared HWIR/SV decoder принимает ту же форму без изменения схемы. SourceReviewed, Release CLI BuildConfirmed (2132 warnings, 0 errors), acceptance NotRun. Kernel и verification owners предоставляют независимые адреса; Host/Linux — captures. [Validator](../../../src/CircuitWeave.HWIR/HwBoundedRamAddress.cs) · [CIRCT emitter](../../../src/CircuitWeave.Backend.Circt/ClockedRegisterSystemVerilogEmitter.cs) · [Очередь](../../TEST_TODO.md#fg-04c550--inner-mask-hwir-consumer).

<a id="fg-04c550--retained-control-and-hold"></a>

Все прямые bounded-RAM straight-профили, включая нулевой offset, материализуются через общий `PersistentStraightRamMaterializer`; retained cold path использует его же. Он требует разные точные argument ordinals для read/write address, read/write enable, write data и prior-output hold; alias или незанятый formal отклоняется с `CW-RAM-BIR-001`. Допустим один return block для OldData/NewData либо ровно entry/store/join для NewData: identity write guard ведёт true в store и false в bypass, а join phi выбирает версии `v0`/`v1`. Единственный результат — read-data; сторонние state effects запрещены. SourceReviewed, Release CLI BuildConfirmed (2132 warnings, 0 errors), acceptance NotRun. Kernel owner поставляет pinned C#/image и независимые CLR ожидания; cold BIR checkpoint создаётся штатным `produce`, Verification сверяет direct/cold HWIR, Host/Linux предоставляет captures/tool pins. [Очередь](../../TEST_TODO.md#fg-04c550--retained-control-and-hold) · [Роли exact inputs](../../TEST_TODO.md#fg-04c550--exact-input-roles).

<a id="fg-04c550--bounded-ram-overlapping-or"></a>

### FG-04/C550 · Overlapping OR address bits

Для exact bounded Int32 address `((r & 19) | 17) & 63` overlap безопасен: OR принудительно устанавливает bits `17`, поэтому Core заменяет inner mask на `19 & ~17 = 2`, сохраняет addend `17` и исходную outer mask `63`. Канонический BIR/HWIR адрес получается как `((r & 2) + 17) & 63`. Разрешён тот же маршрут через exact one-formal helper с прежними closure/preflight и symbol-bound проверками. Пересечение literal XOR отдельно допускается только при доказанном подавлении carry outer mask. [Materializer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBoundedRamMaterializer.cs) · [Queue](../../TEST_TODO.md#fg-04c550--bounded-ram-overlapping-or).

<a id="fg-04c550--same-address-mask-union"></a>

### FG-04/C550 · Same-address mask union

OR и XOR масок одного exact signed Int32 formal допускаются при равном wrapping offset. OR объединяет биты, XOR отменяет известные пересечения, unknown bits сохраняются до outer mask. Для XOR с literal допускается и overlap, если все возможные carry bits исключены outer mask; иначе сохраняется отказ. Разный formal или offset даёт `CW-RAM-FE-001`. Typed BIR проходит существующий HWIR/SV путь. SourceReviewed, acceptance NotRun. Kernel и verification owners предоставляют независимые адреса; Host/Linux — captures. [OR](../../TEST_TODO.md#fg-04c550--same-address-mask-union) · [XOR](../../TEST_TODO.md#fg-04c550--same-address-mask-xor) · [Masked carry](../../TEST_TODO.md#fg-04c550--masked-xor-carries).

<a id="fg-04c550--same-address-mask-xor"></a>

### FG-04/C550 · Same-address mask XOR

Для `((index & inner) ^ literal) & outer` с положительным литералом меньше глубины RAM маска возможных переносов равна `(inner + literal) ^ inner ^ literal`. Установка всех разрешённых битов входа даёт все возможные переносы, поскольку каждый перенос монотонен по входным битам. При inner = 19 и literal = 37 маска переносов равна 14. Внешняя маска 49 скрывает все три бита, а 57 сохраняет бит 3 и приводит к отказу `CW-RAM-FE-001`. Если уже доказана краткая форма BIR, она сохраняется. В остальных допустимых случаях Core формирует signed Int32 `AND → ADD → AND`. SourceReviewed, Release CLI BuildConfirmed, приёмка NotRun. [XOR масок одного адреса](../../TEST_TODO.md#fg-04c550--same-address-mask-xor) · [Переносы XOR](../../TEST_TODO.md#fg-04c550--masked-xor-carries).

Для STA capture закрепляет fetch и два чтения адреса перед единственной записью, последующим PC update и возвратом 13 циклов. Допускаются только перечисленные в source binding точные copies PC/address/A. Проверка зависит от ширины и latency цели. Владелец цели предоставляет clock, ports, latency и ресурсные ограничения. Runtime и RTL проверки остаются NotRun.

<a id="fg-04m08--switch-selector-bounds"></a>

### FG-04/M08/C199 · Границы селектора switch для Array.Copy

В циклическом RAM-профиле Core уточняет диапазон параметра или локальной переменной типа `Int32` при входе в секцию `switch` закреплённого вспомогательного метода той же Compilation. Все метки секции должны быть константами от 0 до 16. Для `case 8: case 16: return mode;` диапазон mode равен 8…16, если вызывающая сторона не доказала более узкие границы. Ветка `default: return 0;` даёт ноль без уточнения mode. Общая секция с default или шаблоном не сужает диапазон. При `goto case` сохраняется значение исходного селектора. Если анализ границ памяти не может доказать требуемые длину и смещения, `AnalyzeResolvedMemory` возвращает `HWMEM0002` через `RefuseMemory`.

Core Memory проверяет привязку каждого вызова к CFG и порядок эффектов. Для перекрывающихся областей BIR читает исходные байты до первой записи и применяет условие `i < count` к обеим операциям пары. Следующий шаг — сверить полный образ банка на retirement с независимым CLR-эталоном владельца ядра. Host/Linux предоставляет RTL-захваты. SourceReviewed, Release CLI BuildConfirmed, исполнение NotRun. [Очередь C199](../../TEST_TODO.md#fg-04m08--switch-selector-bounds).

<a id="fg-04m08--correlated-copy-tail"></a>

### FG-04/M08/C265 · Связанные смещение и длина Array.Copy

Для `n = x & 15` и `Array.Copy(bank, 0, bank, n, 16 - n)` сумма отдельных максимумов равна 31. В банке из 16 байтов Core доказывает, что копирование заканчивается ровно на границе банка. Доказательство применяется к источнику и назначению независимо. Смещение и вычитаемое должны читать одну локальную переменную `Int32` без изменения её значения, оба смещения должны быть константами или прямыми чтениями локальных переменных. Конец диапазона — константа до 16 в пределах банка. Длина требует отдельного доказательства. Если сумма максимумов уже помещается в банк, например при глубине 32, сохраняется прежний путь без дополнительной маски.

Для каждой пары операций с номером i условие `i < 16 - n` гарантирует `n + i < 16`. Маска `depth - 1` оставляет активный адрес прежним и ограничивает адрес неактивной операции. Запись по такому адресу запрещает условие. BIR читает исходные байты до первой записи. После одного копирования ячейки j < n сохраняют значение, а ячейки n ≤ j < 16 получают исходный байт j − n. При недоказанных границах анализ памяти возвращает `HWMEM0002`. Владелец ядра передаёт закреплённый C# и независимые CLR-образы. Core Memory сверяет полный образ после двух итераций, Host/Linux предоставляет RTL-захваты. SourceReviewed, Release CLI BuildConfirmed, исполнение NotRun. [Очередь C265](../../TEST_TODO.md#fg-04m08--correlated-copy-tail).

## T29/RW48 · Live Cpu.Step · profile STA/NOP

<a id="t29rw48--live-cpustep--profile-stanop"></a>

Штатный pipeline preview-cpu-step принимает pinned C# request и CpuWindowCapturedInput. Step, ProcessOp, STA и NOP проверяются в одной Compilation. Принимаются 2…64 кадра с первым STA и хотя бы одним NOP, 64 KiB memory image и независимым SHA expectations. Профиль декодирует 00h и 32h из memory response, собирает STA address из low/high bytes и пишет captured A. NOP продвигает PC без store. PC wrap остаётся UInt16. Результат PreviewOnly, после retirement сверяется с независимыми ожиданиями.

Bus plan закрепляет STA/NOP ответы, disabled-edge hold, sticky fault и reset recovery. inspect-cpu-step-rtl повторно открывает одну native RTL ветвь из request, CPU input, Host profile и EXT03 receipt. Владелец CPU предоставляет pinned request и independent expectations. Владелец цели предоставляет serial memory latency/resource profile. Host/Linux владеет approved tools и захватом. До поступления этих входов независимый RTL run и cold exchange остаются NotRun. [Bus plan](03-cpu-schedule.md#t29rw48--live-step-bus-plan-v1) · [Bus-plan queue](../../TEST_TODO.md#t29rw48--live-step-bus-plan-v1) · [EXT03](03-cpu-schedule.md#t29rw48--live-step-ext03-capture-v1) · [EXT03 queue](../../TEST_TODO.md#t29rw48--live-step-ext03-capture-v1)

Контроллерский ответ задаёт opcode и операнды. Изменение фактического response должно изменить ветвь либо вызвать pinned mismatch. Штатный повтор старта проверяет повторное чтение с bus addresses. Серийная цель и независимые expectations принадлежат владельцу CPU/цели, пока отдельные pins не предъявлены. [Протокол](03-cpu-schedule.md#t29rw48--live-step-preview) · [Очередь](../../TEST_TODO.md#t29rw48--live-cpustep-stanop)

## Проверки и владельцы входов

Для CFG/memory нужны адресные проверки семантики, typed BIR, memory versions, RAW/WAR/WAW, wrap, self-overwrite и retirement. Владелец CPU предоставляет pinned source, начальные состояния и независимые expectations. Владелец цели предоставляет physical resource profile. Host/Linux владеет утверждёнными инструментами и независимым RTL capture. До поступления входов соответствующий результат остаётся NotRun.

[Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)
