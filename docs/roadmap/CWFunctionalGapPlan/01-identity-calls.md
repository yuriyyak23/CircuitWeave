# P0 · Идентичность объектов и межпроцедурный BIR

## Порядок

Cpu.Step хранит объектное состояние, вызывает методы и изменяет память. Сначала нужны устойчивые identity receiver/storage, finite instance model, межпроцедурные эффекты и alias facts. Затем можно безопасно назначить control flow и hardware resources. Gap анализа в §5 аудита не содержит оценок зрелости, поэтому здесь нет числовой шкалы или переноса непроверенных оценок. §11 не содержит собственно списка рекомендуемой последовательности. Приведённый здесь порядок является плановым выводом из зависимостей семантики и имеющихся evidence.

## FG-01 · GAP-01 — object identity, instances и aliasing

| Поле | План |
|---|---|
| Владелец, приоритет | Core Semantic Core / Roslyn frontend; P0. Studio владеет только будущей визуализацией диагностики. |
| Текущая → целевая поддержка | Ограниченные receivers, same-receiver/disjoint-bank профили и отказ при неизвестном alias. Этот срез расширяет packed-state путь только для точного вызова instance-помощника на выбранном receiver и передачи scalar result в local assignment вызывающего метода, представленное как simple assignment в Roslyn CFG. До конечной compile-time heap и общей identity-модели для Cpu.Step путь не доведён. |
| Зависимости и точные входы | Roslyn typed symbols/CFG, constructor initialization, все достижимые методы, конечные allocation sites/counts, field paths, memory regions/views/accesses, entry point/target/semantic profile. FG-02 читает identities и alias proofs. |
| Ожидаемые результаты | Версионируемая Core-модель logical object identity и экземпляра; карта heap/storage, provenance allocation site, границы регионов; межпроцедурные `MustAlias`, `MayAlias`, `ProvenDisjoint`, Unknown summaries; source spans и диагностические reason codes. Schema/DTO меняется только владельцем контракта после согласования. |
| Инварианты и ограничения | Разные bounded instances не сливаются; identity транзитивна; отсутствие disjoint proof не трактуется как disjoint. Поля сохраняют layout, type и width. Разрешены только finite statically bounded objects. Reflection, GC, finalizers, неограниченный `new` и произвольная CLR heap semantics вне subset. Bounds/Unknown alias дают отказ до BIR/HWIR с точным местом причины. |
| Приёмка и evidence | Входной symbol для сквозной цели — `emu8080.Core.Cpu.Step(Memory)`; первая целевая инструкция — `Ops.STA(Memory,Cpu)`, выбранная dispatch-ветвью `0x32`. Исходник находится в `CircuitWeave-Studio-main/samples/Actual8080/source/emu8080.Core/Cpu.cs` и `Ops.cs`. В `STA` результат `Registers.ReadImmediate(memory)` записывается в local `res`, затем выполняется запись памяти и сдвиг PC. Это показывает нужную связь receiver, результата и порядка эффектов, но FG-01 identity slice не включает эти методы целиком; отдельные FG-02/04 slices покрывают bounded reader/STA producer. Реализованные формы: точный pinned non-virtual instance helper на выбранном receiver; scalar value arguments; scalar return, сохранённый присваиванием в local, представленном как simple assignment в Roslyn CFG. Вызов внутри более крупного выражения, несовпадение типа local/result, неизвестный receiver и неполное или неоднозначное тело helper отклоняются. Для неподдержанного result назначения отказ содержит symbol метода, line span и source span; текст начинается с `Packed helper result requires a direct exact-type scalar local`. Порядок аргументов и CFG-эффектов сохраняется при клонировании helper SSA. Общая heap identity и alias summaries не добавлены. |

## FG-02 · GAP-02 — instance calls, межпроцедурный BIR и порядок эффектов

| Поле | План |
|---|---|
| Владелец, приоритет | Core Semantic Core, BIR и semantic verification; P0. Studio — consumer BIR и diagnostics. |
| Текущая → целевая поддержка | Bounded helper calls и ограниченный BIR. Реализован узкий шаг: receiver-bound packed helper возвращает built-in scalar в local assignment, представленное как simple assignment в CFG, после чего local участвует в дальнейшей SSA lowering. При подстановке тела помощника из той же Compilation `RequiresDirectLowering` допускает операции T11 на степени двойки. `BehavioralScalarExpressionLowerer` вычисляет делимое один раз и сохраняет локальные `uint`/`ulong` `/=` и `%=` на 2^k в CFG и helper пути. Это не lowering полного `Cpu.Step` и не общий call/result контракт. |
| Зависимости и точные входы | FG-01 object/storage identities и alias proofs; Roslyn CFG/symbol binding; constructor semantics; ref/out mode; call graph; memory state; diagnostics/source provenance для неподдерживаемых узлов. |
| Ожидаемые результаты | Typed BIR с межпроцедурным call/lowering, receiver identity, параметрами/результатами, control edges, effect tokens и source provenance; summaries чтений/записей storage, fault и termination boundary. Inlining допустим только при сохранении наблюдаемой семантики. |
| Семантические инварианты, границы | Допуск требует pinned exact non-virtual target, точного receiver binding и конечного helper expansion. Ссылочный receiver должен удовлетворять выбранному non-null profile; mutable struct helper на readonly struct root отвергается. Результат допустим только при присваивании local точного возвращаемого типа, которое Roslyn CFG представляет как simple assignment. Helper SSA клонируется с remap входного state и value arguments; выходные state writes коммитятся в порядке вызова. Общие ref/out, call graph summaries, fault/termination boundary и доказательства alias между произвольными receiver не реализованы. Неизвестный target/effect получает отказ. Делегаты, Func/Action/closures и interface calls ограниченного конечного набора остаются GAP-15. |
| Приёмка и evidence | Production diff: `PackedInstanceHelperBinder.cs` разрешает scalar-return helper; `RoslynPackedStateProjection.cs` связывает exact helper и требует точный scalar local destination; `PackedStateExecutableGraph.cs` сопоставляет результат SSA и записи состояния в одном месте вызова. |

## Граница реализации FG-01/02

<a id="c23"></a><a id="c24"></a><a id="c25"></a><a id="c27"></a><a id="c28"></a><a id="c29"></a><a id="c30"></a><a id="c31"></a><a id="c37"></a><a id="c38"></a>При встраивании помощников сохранять локальные области, версии внешних переменных, приоритет ранних выходов и принадлежность break конкретному switch. Проверять возврат и продолжение отдельно.

### C237 · FG-02/10 · T11 · signed power-of-two division

The scalar Roslyn, owned helper and transaction paths (FG-02) and bounded hardware paths (FG-10) lower signed Int32/Int64 division and remainder by a positive constant power of two greater than one. The sign mask supplies a bias of divisor minus one for negative dividends, preserving truncation toward zero. Remainder is reconstructed from the quotient. Initialized by-value local compound updates use the same lowering. A nonnegative Int32 mask permits the simpler shift or low-bit remainder.

For `-7 / 4` the quotient is -1 and the remainder is -3. Minimum signed values divided by 4 remain representable. Checked and unchecked contexts agree for these positive divisors. Zero, negative divisors, nonconstant divisors and user-defined operators retain existing admission rules. General division and MinValue/-1 require separate proof. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C237 vectors](../../TEST_TODO.md#c237--fg-020410--t11m01--syntheticnotrun).

### C243 · FG-02/10 · T11 · negative constant powers

Owned helpers and initialized by-value local updates accept signed negative powers of two with magnitude at least two. The quotient uses truncation toward zero and sign reversal. Remainder follows the dividend sign. Identity conversions are required for compound updates. General division and MinValue/-1 retain existing rules. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C243 vectors](../../TEST_TODO.md#c243--fg-100204--t11m01--syntheticnotrun).

### C248 · FG-02 · local choices without escaping targets

PlanChoice accepts bounded pure branches with no externally updated local targets. Branch-private declarations and nested scopes remain local. LowerLocalChoice forks each arm from the same incoming frame and merges declared target values through Select. A local missing a value on either path remains unavailable until a later definite assignment. Reads before initialization retain refusal. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C248 vectors](../../TEST_TODO.md#c248--fg-02--syntheticnotrun).

### C250 · FG-01/04 · captured array receiver

BindArrayCaptures recognizes a unique direct by-value `byte[]` formal captured before conditional index evaluation. The exact CFG capture object is bound to the owning formal. Every use must be an array receiver, with the unique definition reached on every backward path. The source memory analysis resolves the original storage identity and transaction projection skips scalar lowering of this receiver capture. Unknown identities, ambiguous definitions and unsupported aliases retain refusal.

For `a[c ? (i&3) : (j&3)]`, preserve the receiver before evaluating the index and retain each index branch's SSA value. This does not enable general CFG diamond writeback scheduling. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C250 vectors](../../TEST_TODO.md#c250--fg-0104--syntheticnotrun).

### C269 · FG-01/04 · M08 · captured Array.Copy receiver

TransactionArrayCopy preserves a receiver flow-capture reference for the direct framework call shape, including an implicit reference upcast to `System.Array`. TransactionLocalReceivers binds the exact CFG capture and its uses to a by-value `byte[]` formal only when definitions and uses are proven within the declaring region and every incoming path reaches a matching definition. C271 extends this to multiple capture definitions when all definitions have the same type and canonical backing and cover every incoming path. The source analysis and transaction projector consume the same canonical storage identity; unresolved aliases, type mismatches, unsupported uses or incomplete paths refuse. C265 scalar argument bounds remain a separate path. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C269/C271 vectors](../../TEST_TODO.md#c269-c271--fg-0104--m01m08--syntheticnotrun).

### C270 · FG-01/04 · M01/M08 · immutable local byte-array view

An immutable local view of an admitted `byte[]` formal resolves to that same canonical backing. It creates no additional bank or independent SSA chain. Captured view receivers preserve the same backing identity through C269/C271 capture binding. Reassignment, escape, different backing, mutable alias and unknown receiver remain outside this profile. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C270 vectors](../../TEST_TODO.md#c269-c271--fg-0104--m01m08--syntheticnotrun).


### C354 · FG-02/03/04/10 · C12 · transaction shift composition

The transaction helper composer uses the scalar compound shift lowering for local and admitted field updates. The previous SSA value is bound before evaluating the count. Signed logical right shift preserves the unsigned reinterpretation and restores the destination type. SourceReviewed, Synthetic/NotRun.


### C363 · FG-02/03/04/10 · C12/M01

WordUpdate shares the identity-conversion 32-bit update gate for locals and Int32 helper fields. Shift updates use the existing bound left operand and count lowering. Storage identity and evaluation order remain unchanged. Checked arithmetic without proof retains refusal. SourceReviewed, Synthetic/NotRun.


### C364 · FG-02/04/10 · T01/T13/M01

IsSafeCheckedNarrowUpdate proves checked 8/16-bit storage updates before scalar truncation or byte-bank commit. Arithmetic right shift is safe for any count. Unsigned right shift and AND admit dynamic Int32 RHS for unsigned storage. For signed logical right shift the masked constant must be zero or at least 25 for sbyte and 17 for short. Left shift permits only a zero masked count. Other accepted constants must preserve the storage range. SourceReviewed, Synthetic/NotRun.


### C365 · FG-02/03/10 · T01/T13

PackedStateExecutableGraph.LocalUpdateTarget admits standalone checked narrow updates through C364 and exact checked integral or Boolean bitwise updates. PackedStateSsaBuilder.LowerAssignedValue handles exact checked bitwise operations with identity conversions. Checked overflow, lifted and unsupported forms retain refusal. Packed storage identity and evaluation order remain unchanged. SourceReviewed, Synthetic/NotRun.


### C409 · FG-02 · T01/T02 · unchecked-преобразование целых

`OwnedConstantLookup.TryIndexRange` переносит интервал через встроенное unchecked-преобразование целого: первое значение отображается в диапазон целевого типа, а ширина интервала сохраняется, только если последнее значение не пересекает границу destination range. Исходный `Convert` остаётся в BIR, координата вычисляется общим lowering-путём. Для checked conversion сохраняется прежний gate точного попадания в тип. Пересечение границы переполнения, неподдержанное преобразование или недоказанный диапазон сохраняют отказ. `unchecked((byte)(256 + (x & 3)))` доказывает диапазон 0..3, а `unchecked((byte)(254 + (x & 3)))` отклоняется для extent 4. SourceReviewed, Synthetic/NotRun.
