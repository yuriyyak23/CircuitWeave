# Фаза 02 · Управление и память

## FG-03 · GAP-03 — CFG, runtime control и sequencer

Core строит typed CFG/SSA для закрытых ветвей и ограниченных переходов. Достижимые predecessor edges сохраняют short-circuit semantics и порядок вычисления. Whole CPU имеет source-bound STA/NOP и semantic preview STA/NOP/CMA. Это ограниченные профили одной Compilation, не общий ISA runtime. IRQ, HALT, произвольные opcodes и общий stateful Step остаются открытыми.

C599/C600 закрепляют сохранение PC, единственный вызов ProcessOp и единственное фактическое чтение opcode из памяти. C617 закрепляет проверенные control storage и Bus receiver в bounded Step guards. Подмена symbols или storage отклоняется. Полная семантика interrupt и задержек требует независимых CPU inputs. [Очередь C617](../../TEST_TODO.md#c617--whole-cpu--control-storage-and-retention-report)

C621 preview-cpu-cma формирует PreviewOnly для одного закреплённого CMA Step с побитовой инверсией A и modulo UInt16 PC. C622 preview-cpu-mixed сверяет 2…64 кадра STA/NOP/CMA, последовательно перенося PC, A и memory image. Readers используют покадровые независимые expectations и отказывают при неподдержанном opcode или несовпадающем переходе. Hardware parity и квалификация не подтверждены. [Очередь C621](../../TEST_TODO.md#c621--cpu--typed-cma-preview) · [Очередь C622](../../TEST_TODO.md#c622--cpu--mixed-window-preview)

<a id="fg-04--память-от-c-к-birhwir"></a><a id="fg-04--память-от-c-до-birhwir"></a>

## FG-04 · Память от C# до BIR/HWIR

Snapshot-bound Memory SSA сохраняет backing identity, исходный image, memory versions и упорядоченные read/write effects. BoundedRam1R1W принимает ограниченные адресные helpers при доказанных диапазонах. Checked arithmetic проверяется до mask. При неопределённом alias, порядке или port requirement применяется предусмотренный консервативный календарь либо типизированный отказ.

`RoslynBoundedRamMaterializer.RamAddressWord` допускает точный одноразрядный XOR как wrapping Int32 Add через toggled bit только при явном учёте carry uncertainty выше этого бита. Неизвестные старшие разряды должны быть полностью убраны последующей маской: `((index ^ 32) & 63)` допускается, `((index ^ 1) & 63)` — нет, поскольку carry может менять разряды 1…5. Это доказательство адресного профиля; persistent canonical BIR остаётся ADD → AND, и общий memory contract не расширяется. SourceReviewed, acceptance NotRun. Следующий результат — независимая address/CLR сверка обоих допусков и отказов на других масках. [Реализация](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBoundedRamMaterializer.cs) · [Очередь](../../TEST_TODO.md#fg-04--bounded-ram-single-bit-xor-address)

Для STA capture закрепляет fetch и два чтения адреса перед единственной записью, последующим PC update и возвратом 13 циклов. Допускаются только перечисленные в source binding точные copies PC/address/A. Проверка зависит от ширины и latency цели. Владелец цели предоставляет clock, ports, latency и ресурсные ограничения. Runtime и RTL проверки остаются NotRun.

## T29/RW48 · Live Cpu.Step · profile STA/NOP

<a id="t29rw48--live-cpustep--profile-stanop"></a>

Штатный pipeline preview-cpu-step принимает pinned C# request и CpuWindowCapturedInput. Step, ProcessOp, STA и NOP проверяются в одной Compilation. Принимаются 2…64 кадра с первым STA и хотя бы одним NOP, 64 KiB memory image и независимым SHA expectations. Профиль декодирует 00h и 32h из memory response, собирает STA address из low/high bytes и пишет captured A. NOP продвигает PC без store. PC wrap остаётся UInt16. Результат PreviewOnly, после retirement сверяется с независимыми ожиданиями.

Bus plan закрепляет STA/NOP ответы, disabled-edge hold, sticky fault и reset recovery. inspect-cpu-step-rtl повторно открывает одну native RTL ветвь из request, CPU input, Host profile и EXT03 receipt. Владелец CPU предоставляет pinned request и independent expectations. Владелец цели предоставляет serial memory latency/resource profile. Host/Linux владеет approved tools и захватом. До поступления этих входов независимый RTL run и cold exchange остаются NotRun. [Bus plan](03-cpu-schedule.md#t29rw48--live-step-bus-plan-v1) · [Bus-plan queue](../../TEST_TODO.md#t29rw48--live-step-bus-plan-v1) · [EXT03](03-cpu-schedule.md#t29rw48--live-step-ext03-capture-v1) · [EXT03 queue](../../TEST_TODO.md#t29rw48--live-step-ext03-capture-v1)

Контроллерский ответ задаёт opcode и операнды. Изменение фактического response должно изменить ветвь либо вызвать pinned mismatch. Штатный повтор старта проверяет повторное чтение с bus addresses. Серийная цель и независимые expectations принадлежат владельцу CPU/цели, пока отдельные pins не предъявлены. [Протокол](03-cpu-schedule.md#t29rw48--live-step-preview) · [Очередь](../../TEST_TODO.md#t29rw48--live-cpustep-stanop)

## Проверки и владельцы входов

Для CFG/memory нужны адресные проверки семантики, typed BIR, memory versions, RAW/WAR/WAW, wrap, self-overwrite и retirement. Владелец CPU предоставляет pinned source, начальные состояния и независимые expectations. Владелец цели предоставляет physical resource profile. Host/Linux владеет утверждёнными инструментами и независимым RTL capture. До поступления входов соответствующий результат остаётся NotRun.

[Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)
