# Фаза 01 · Идентичность объектов и межпроцедурный BIR

## FG-01 · GAP-01 — object identity, instances и aliasing

Core Roslyn связывает методы, receiver, storage и memory backing с символами конкретной Compilation. Поддержанные value copies получают самостоятельные SSA bindings. Неизвестный alias, неподтверждённый receiver, escape или неоднозначный backing приводит к отказу. Общее исполнение нескольких stateful roots остаётся задачей [FG-08](05-hierarchy-channels.md).

Для скалярной памяти snapshot-bound BIR фиксирует образ, backing identity, версии и упорядоченные эффекты. Число портов, latency и допустимый календарь предоставляет владелец цели. Без такого профиля остаётся консервативное планирование или отказ. Зависимости и ближайшие адресные проверки собраны в [фазах памяти](02-control-memory.md#fg-04--память-от-c-до-birhwir) и [циклограммах](04-loop-banking.md).

Первый ограниченный tuple value-copy path использовал прямой HWIR lowering. В исходниках допущена перестановка полей точного ValueTuple2. Обе правые части читают старые значения до присваивания, а копия сохраняет собственные значения полей. [Очередь](../../TEST_TODO.md#fg-0102--tuple-copy-lane-replacement).

<a id="fg-0102--tuple-bidirectional-copy-update"></a>

Точный bounded ValueTuple2 local-copy recognizer допускает присваивание новой пары исходному локалу или его копии и возврат `Item1`/`Item2` любого из них. Обе правые части вычисляются из старых снимков обеих локальных пар, после чего обновляется только выбранный локал. Сохраняются прежние ограничения формы и типов. [Очередь](../../TEST_TODO.md#fg-0102--tuple-bidirectional-copy-update)

<a id="fg-0102--tuple-scalar-bir-projection"></a>

`RoslynBehavioralScalarBuilder` и `RoslynAdmission` допускают этот точный профиль в typed source scalar BIR. Scalar lane bindings сохраняют независимость оригинала и копии. Обе replacement lanes читают старые snapshots до обновления выбранного receiver. Существующая canonical retained projection проверяется при открытии, независимый source verifier использует `RequiresSourceSwitch` для выбора behavioral boundary. SourceReviewed, Release CLI BuildConfirmed, acceptance и retain execution NotRun. Kernel owner предоставляет независимые CLR-векторы для обеих целей присваивания и возврата; Core сверяет BIR и canonical projection. [Очередь](../../TEST_TODO.md#fg-0102--tuple-scalar-bir-projection)

<a id="fg-0102--tuple-sequential-copy-updates"></a>

Тот же точный профиль двух ValueTuple2 локалов допускает 1…16 присваиваний пары, всего 4…19 statements: целый by-value tuple можно присвоить любому из двух принадлежащих профилю локалов либо сформировать из двух lanes. Для каждой операции обе исходные lanes читаются до обновления target; последующие операции видят его новую копию без alias между локалами. Preflight, direct HWIR и typed source BIR используют общий recognizer. SourceReviewed, Release CLI BuildConfirmed (2132 warnings, 0 errors); acceptance, cold-open и RTL NotRun. Kernel owner предоставляет pinned source и независимые CLR ожидания, Core сверяет BIR/lane identity. [Whole tuple copies](../../TEST_TODO.md#fg-0102--tuple-whole-copy-updates) · [Последовательные updates](../../TEST_TODO.md#fg-0102--tuple-sequential-copy-updates)

## FG-02 · GAP-02 — instance calls, межпроцедурный BIR и порядок эффектов

Закрытые source-owned scalar helpers раскрываются в отдельные кадры. Аргументы вычисляются в исходном порядке, затем связываются по точным ordinal; поддержанные value copies не разделяют SSA storage. Рекурсия, dynamic dispatch, захват storage, escape и неразрешённые alias требуют отказа. Checked arithmetic требует доказанного диапазона каждого промежуточного значения. FG-15/02 описывает direct static local calls и immediate static method groups; локальная функция должна быть top-level в том же ordinary method, аргументы exact-типа связываются с Invoke/target по ordinal. [Допустимые формы и CFG binding](09-bounded-runtime.md#fg-15-02--exact-static-helpers-and-immediate-delegates).

Whole CPU Step и ProcessOp сверяются в одной Compilation. Для NOP ReadNopStepV1 привязывает Cpu, Registers и копию PC к точным символам, а запись PC сохраняет UInt16 modulo semantics.

<a id="fg-010204--sta-post-read-receivers"></a>

Для STA `StaSourceBinding` и `CoreObjectIdentity` допускают прямые локальные ссылки на исходный Memory formal и закреплённый `Cpu.Registers` сразу после точного чтения адреса, до скалярных копий. Объявления могут быть разделены между началом метода и этим местом. На каждого владельца разрешена одна используемая ссылка. Цепочки, ref, escape и мутации исключены. Порядок чтений операндов, store и обновления PC сохраняется.  [Очередь](../../TEST_TODO.md#fg-010204--sta-post-read-receivers).

<a id="fg-010204--immediate-uint16-snapshot"></a>

`ImmediateReadProjection` и `ImmediateReadSourceEvidence` сохраняют прямую форму `ReadImmediate` и допускают один локальный снимок PC перед unchecked приведением к UInt16 либо снимок адреса UInt16 после него. Допустимы `var` и `ushort`, единственное использование локальной переменной должно быть аргументом точного `memory.ReadAddress`. Чтение младшего и старшего байта сохраняет исходный UInt16 wrap. В закреплённом образце `samples/Actual8080/source/emu8080.Core` оба адреса оборачиваются, пять SHA проверены. Изменённый исходник вне этого образца требует независимых pins владельца CPU. Другой checkout эмулятора этим свидетельством не покрыт.  [Очередь](../../TEST_TODO.md#fg-010204--immediate-uint16-snapshot).

<a id="fg-0102--ref-storage-identity-refusal"></a>

Ref local, ref assignment и by-reference argument не имеют доказанного by-value storage binding. Identity walker возвращает `CWID032` с местом исходника. Штатный STA путь сохраняет точные by-value receiver и аргументы. SourceReviewed, CLI Release BuildConfirmed, acceptance NotRun. Kernel owner предоставляет независимые примеры alias и value-copy, Host — закреплённые входы. [Очередь](../../TEST_TODO.md#fg-0102--ref-storage-identity-refusal).


## Проверочные границы

Следующий Core результат для identity/calls должен показать точные symbols, исходные и copied значения, typed BIR, эффекты и отказ при подмене receiver, alias или backing. Владелец CPU предоставляет pinned source и независимые expectations. Владелец цели предоставляет ports, latency и ограничения ресурсов. Runtime и RTL исполнение остаются NotRun. Смежная композиция нескольких roots описана в [FG-08](05-hierarchy-channels.md).

[Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)

<a id="c23"></a><a id="c24"></a><a id="c25"></a><a id="c27"></a><a id="c28"></a><a id="c29"></a><a id="c30"></a><a id="c31"></a><a id="c37"></a><a id="c38"></a>
