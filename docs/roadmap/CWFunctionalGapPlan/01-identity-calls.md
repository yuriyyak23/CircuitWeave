# Фаза 01 · Идентичность объектов и межпроцедурный BIR

## FG-01 · GAP-01 — object identity, instances и aliasing

Core Roslyn связывает методы, receiver, storage и memory backing с символами конкретной Compilation. Поддержанные value copies получают самостоятельные SSA bindings. Неизвестный alias, неподтверждённый receiver, escape или неоднозначный backing приводит к отказу. Общее исполнение нескольких stateful roots остаётся задачей [FG-08](05-hierarchy-channels.md).

Для скалярной памяти snapshot-bound BIR фиксирует образ, backing identity, версии и упорядоченные эффекты. Число портов, latency и допустимый календарь предоставляет владелец цели. Без такого профиля остаётся консервативное планирование или отказ. Зависимости и ближайшие адресные проверки собраны в [фазах памяти](02-control-memory.md#fg-04--память-от-c-до-birhwir) и [циклограммах](04-loop-banking.md).

Ограниченный tuple value-copy path сегодня использует прямой HWIR lowering. Behavioral BIR admission отправляет тела с tuple/field operations на прямой lowering, поэтому typed scalar BIR и retain для такого случая пока не заявлены. В исходниках допущена перестановка полей точного ValueTuple2. Обе правые части читают старые значения до присваивания, а копия сохраняет собственные значения полей. SourceReviewed, адресная проверка NotRun. [Очередь](../../TEST_TODO.md#fg-0102--tuple-copy-lane-replacement).

## FG-02 · GAP-02 — instance calls, межпроцедурный BIR и порядок эффектов

Закрытые source-owned scalar helpers раскрываются в отдельные кадры. Аргументы вычисляются в исходном порядке, затем связываются по точным ordinal. Поддержанные value copies не разделяют SSA storage. Рекурсия, dynamic dispatch, capture, escape и неразрешённые alias требуют отказа. Checked arithmetic допускается только при доказанном диапазоне каждого промежуточного значения. Ограничения вызовов и статических локальных helpers описаны в [фазе 09](09-bounded-runtime.md).

Whole CPU Step и ProcessOp сверяются в одной Compilation. Для NOP ReadNopStepV1 привязывает Cpu, Registers и копию PC к точным символам, а запись PC сохраняет UInt16 modulo semantics. Для STA StaSourceBinding разрешает только ведущие локальные ссылки на переданные Memory и Cpu.Registers до чтения адреса. Длинные alias-цепочки и произвольная смена receiver не входят в этот профиль.

## Проверочные границы

Следующий Core результат для identity/calls должен показать точные symbols, исходные и copied значения, typed BIR, эффекты и отказ при подмене receiver, alias или backing. Владелец CPU предоставляет pinned source и независимые expectations. Владелец цели предоставляет ports, latency и ограничения ресурсов. Runtime и RTL исполнение остаются NotRun. Смежная композиция нескольких roots описана в [FG-08](05-hierarchy-channels.md).

[Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)

<a id="c23"></a><a id="c24"></a><a id="c25"></a><a id="c27"></a><a id="c28"></a><a id="c29"></a><a id="c30"></a><a id="c31"></a><a id="c37"></a><a id="c38"></a>
