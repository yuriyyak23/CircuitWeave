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
