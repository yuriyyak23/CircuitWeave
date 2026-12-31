# Фаза 01 · Идентичность объектов и межпроцедурный BIR

## FG-01 · GAP-01 — object identity, instances и aliasing

| Поле | План |
|---|---|
| Владелец, приоритет | Core Semantic Core / Roslyn frontend; P0. Studio владеет только будущей визуализацией диагностики. |
| Текущая → целевая поддержка | Ограниченные receivers, same-receiver/disjoint-bank профили и отказ при неизвестном alias. Этот срез расширяет packed-state путь только для точного вызова instance-помощника на выбранном receiver и передачи scalar result в local assignment вызывающего метода, представленное как simple assignment в Roslyn CFG. До конечной compile-time heap и общей identity-модели для Cpu.Step путь не доведён. |
| Зависимости и точные входы | Roslyn typed symbols/CFG, constructor initialization, все достижимые методы, конечные allocation sites/counts, field paths, memory regions/views/accesses, entry point/target/semantic profile. FG-02 читает identities и alias proofs. |
| Ожидаемые результаты | Версионируемая Core-модель logical object identity и экземпляра; карта heap/storage, provenance allocation site, границы регионов; межпроцедурные `MustAlias`, `MayAlias`, `ProvenDisjoint`, Unknown summaries; source spans и диагностические reason codes. Schema/DTO меняется только владельцем контракта после согласования. |
| Инварианты и ограничения | Разные bounded instances не сливаются; identity транзитивна; отсутствие disjoint proof не трактуется как disjoint. Поля сохраняют layout, type и width. Разрешены только finite statically bounded objects. Reflection, GC, finalizers, неограниченный `new` и произвольная CLR heap semantics вне subset. Bounds/Unknown alias дают отказ до BIR/HWIR с точным местом причины. |
| Приёмка | Различить alias и независимые экземпляры, сохранить копирование struct и упорядоченные эффекты через вызов. При неизвестном receiver или escape проверить типизированный отказ. |

## FG-02 · GAP-02 — instance calls, межпроцедурный BIR и порядок эффектов

| Поле | План |
|---|---|
| Владелец, приоритет | Core Semantic Core, BIR и semantic verification; P0. Studio — consumer BIR и diagnostics. |
| Текущая → целевая поддержка | Bounded helper calls и ограниченный BIR. Реализован узкий шаг: receiver-bound packed helper возвращает built-in scalar в local assignment, представленное как simple assignment в CFG, после чего local участвует в дальнейшей SSA lowering. При подстановке тела помощника из той же Compilation `RequiresDirectLowering` допускает операции T11 на степени двойки. `BehavioralScalarExpressionLowerer` вычисляет делимое один раз и сохраняет локальные `uint`/`ulong` `/=` и `%=` на 2^k в CFG и helper пути. Для составных сравнений в логических условиях действует [профиль Ф02](02-control-memory.md). |
| Зависимости и точные входы | FG-01 object/storage identities и alias proofs; Roslyn CFG/symbol binding; constructor semantics; ref/out mode; call graph; memory state; diagnostics/source provenance для неподдерживаемых узлов. |
| Ожидаемые результаты | Typed BIR с межпроцедурным call/lowering, receiver identity, параметрами/результатами, control edges, effect tokens и source provenance; summaries чтений/записей storage, fault и termination boundary. Inlining допустим только при сохранении наблюдаемой семантики. |
| Семантические инварианты, границы | Допуск требует pinned exact non-virtual target, точного receiver binding и конечного helper expansion. Ссылочный receiver должен удовлетворять выбранному non-null profile; mutable struct helper на readonly struct root отвергается. Результат допустим только при присваивании local точного возвращаемого типа, которое Roslyn CFG представляет как simple assignment. Helper SSA клонируется с remap входного state и value arguments; выходные state writes коммитятся в порядке вызова. Перед созданием `Select` проверяются обе стороны условия. Для `checked` с операциями `+=`, `-=` и `*=` над локальными целыми шириной 8, 16, 32 или 64 бита Roslyn и построитель CFG проверяют, что предыдущая операция в том же блоке определяет ту же переменную. Пример для двух параметров byte — `checked { short x = a; x += b; return x; }`. При неизвестном диапазоне или риске переполнения действует отказ. На поля и RAM это доказательство не распространяется. Для побитовых присваиваний в узкие хранилища отдельно проверяется безопасность сужения. [Числовой профиль](06-numerics.md). Общие ref/out, call graph summaries, fault/termination boundary и доказательства alias между произвольными receiver не реализованы. Неизвестный target/effect получает отказ. Делегаты, Func/Action/closures и interface calls ограниченного конечного набора остаются GAP-15. |
| Приёмка и evidence | Production diff: `PackedInstanceHelperBinder.cs` разрешает scalar-return helper; `RoslynPackedStateProjection.cs` связывает exact helper и требует точный scalar local destination; `PackedStateExecutableGraph.cs` сопоставляет результат SSA и записи состояния в одном месте вызова. |

<a id="c23"></a><a id="c24"></a><a id="c25"></a><a id="c27"></a><a id="c28"></a><a id="c29"></a><a id="c30"></a><a id="c31"></a><a id="c37"></a><a id="c38"></a>
## Граница реализации

- Receiver-bound helper и packed-state SSA поддерживают конкретные невиртуальные вызовы по точному символу в одной Compilation. При встраивании сохраняются аргументы и их порядок, версии локальных значений, state writes, принадлежность `break` к switch и области выхода.
- Ограниченные локальные варианты с чистыми ветвями требуют определённого SSA-значения на каждом достижимом пути. Для скалярных операций и checked/unchecked действует [числовой профиль](06-numerics.md).
- Checked-обновления `+=`, `-=`, `*=` локального символа допускаются цепочкой до 16 смежных операций после инициализации или простой записи этого же символа в том же блоке. Preflight проверяет исходный блок, а CFG повторно проверяет последовательность операций. Каждое промежуточное значение должно помещаться в тип хранилища. Обновления через слияние, постороннюю операцию или другой символ не продолжают доказательство.
- Захват receiver до вычисления индекса или аргументов обязателен для ограниченных array access и `Array.Copy`. Общая модель alias summaries, ref/out и escaping targets остаётся задачей FG-01/02.

**Следующий результат.** Один typed body в общей Compilation с привязкой receiver/storage, summary чтений и записей, source spans и отказом при неизвестном target. Передать его в [управление и память](02-control-memory.md).

- C519 допускает объявление локальной переменной, по одной простой записи в неё в обеих ветвях if/else, затем цепочку из 1–16 смежных checked `+=`, `-=`, `*=` над тем же точным символом и возврат этой переменной. На каждом шаге проверяются оба исходных значения SSA слияния и диапазон результата; пример для локального `short x`, которому одна из ветвей присваивает `byte`: `x += 1; x *= 2;`.

[Identity](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/CoreObjectIdentity.cs) · [Проекция эффектов](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs) · [Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)
