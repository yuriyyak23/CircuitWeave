# Фаза 09 · Допустимые подмножества вызовов и динамической памяти

<a id="fg-15--immediate-static-delegate-v1"></a><a id="fg-15--immediate-static-local-delegate"></a><a id="fg-15--direct-static-local-helper"></a><a id="fg-15--static-local-sibling-graph"></a><a id="fg-15--immediate-sibling-delegate"></a>

## FG-15 · Закрытые scalar helpers и static local graph

Roslyn допускает exact source-owned scalar helpers в пределах одной Compilation. Аргументы lowerятся в исходном порядке и связываются по ordinal. Для immediate static delegate допускается точный target с одним source declaration, scalar value parameters и scalar result. Статическая локальная функция должна быть в верхнем блоке обычного метода, без capture. Прямые sibling calls разрешены только внутри этого же lexical owner и source tree.

Closure проходит только достижимые local targets. Он отклоняет dynamic dispatch, рекурсию, вложенные owners, захват, сохранение или escape method group и неподтверждённые calls. Граф sibling helpers ограничен 32 методами и 16 384 операциями. Обычный потребитель — csharp-hls produce. Независимый pipeline qualified-candidate использует тот же pinned source closure. Project graph и runtime delegate dispatch остаются вне профиля.

Статическая локальная функция A может непосредственно вызвать соседнюю B через делегат, например `((Func<int,int>)B)(x)`. Обе функции должны быть объявлены в верхнем блоке одного метода. Прямой вызов и вызов через делегат используют общую проверку символа вызывающей функции и дерева исходника. Сохранение делегата, рекурсия и захват переменных отклоняются.  [Immediate sibling delegate](../../TEST_TODO.md#fg-15--immediate-sibling-delegate)

<a id="fg-15--cfg-static-local-source-model"></a>

Для CFG-lowering builder передаёт validated source `SemanticModel` в scalar lowerer. Если CFG `IInvocationOperation` не содержит модели, immediate-delegate и direct-static-local resolvers повторно получают operation по точному source syntax, сравнивают target method с CFG target и только затем выполняют прежние owner/declaration checks. Подписи параметров, static/capture-free профиль, запреты escape и ref/out не меняются.  [Очередь](../../TEST_TODO.md#fg-15--cfg-static-local-source-model)

<a id="fg-15o14--immediate-delegate-identity-conversion"></a>

Immediate static method-group calls accept an explicit built-in identity conversion when it keeps the exact same delegate type around the freshly created delegate. Direct invocation and `.Invoke` use the shared resolver, source-closure walk, independent verifier and existing BIR lowering path. Non-identity or user-defined conversions, ref/out arguments, captures, stored delegates and escape remain refused. Dynamic delegate selection remains open. SourceReviewed, Release CLI BuildConfirmed,  Independent CLR assertions and runner are tracked in the [O14 queue](../../TEST_TODO.md#fg-15o14--immediate-delegate-identity-conversion).

For an immediate call whose scalar arguments introduce CFG branches, the builder can retain the exact static method group as receiver metadata. It checks the source invocation and delegate type and keeps a capture at a merge only when every predecessor carries the same definition. Lowering checks the invocation site and target signature, then uses the existing argument values and parameter ordinals. No delegate value or scalar phi is emitted for the receiver. The resolver searches invocation ancestors including the syntax node itself and compares the source method-reference tree and span. At joins, scalar and receiver capture IDs must be disjoint and their combined count must stay within 64. Stored delegates and dynamic selection remain outside the profile.  Check branching arguments against an independent CLR oracle and reject mismatched invocation sites or receiver definitions. [CFG builder](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs) · [Receiver resolver](../../../src/CircuitWeave.Frontend.Roslyn/ImmediateStaticDelegate.cs) · [O14 queue](../../TEST_TODO.md#fg-15o14--immediate-delegate-identity-conversion).

SourceReviewed, Release CLI BuildConfirmed. Runtime, RTL и внешнее исполнение NotRun. Владелец CPU предоставляет pinned source request и независимые expectations; Host/Linux предоставляет approved tools и capture для внешней проверки.

<a id="fg-15o14--delegate-literal-default"></a>

### FG-15/O14 · Literal default on immediate delegate invocation

Для exact immediate static delegate допускается compiler-synthesized implicit `DefaultValue` только когда его литерал имеет тот же scalar type, что и формальный параметр `Invoke`, равен явно заданному default этого параметра и параметр не имеет атрибутов. Явные аргументы по-прежнему вычисляются в source order и связываются с target по ordinal; receiver должен оставаться точным static method group. Пример: `delegate int D(int left, int right, int bias = 7); static int Mix(int a, int b, int z = 99) => a - b + z; ((D)Mix).Invoke(right: y, left: flag ? x : 0)` передаёт `bias = 7` из контракта делегата. Caller-info, `params` и сохранённые delegates остаются вне допуска.  Следующий результат — независимый CLR oracle для named/reordered аргументов и cast/default, с отказами на несовпадающий тип/значение default и attributes. [O14 queue](../../TEST_TODO.md#fg-15o14--delegate-literal-default).

<a id="fg-15o14--direct-local-literal-default"></a>

Тот же `IsLiteralDefaultArgument` допускает omitted default для точного direct static local helper и immediate delegate. Обычный direct helper с omitted default получает отказ. Порядок явных аргументов и привязка к ordinal сохраняются. Проверка диапазона для checked narrowing использует более узкий диапазон helper только при наличии `ownedExpressions` и существующего доказательства. При отсутствии доказательства возможен консервативный отказ.  [O14 queue](../../TEST_TODO.md#fg-15o14--direct-local-literal-default).

[Immediate delegate](../../TEST_TODO.md#fg-15--immediate-static-delegate-v1) · [Capture review](../../TEST_TODO.md#fg-15--immediate-static-delegate-capture-review) · [Static local delegate](../../TEST_TODO.md#fg-15--immediate-static-local-delegate) · [Direct local helper](../../TEST_TODO.md#fg-15--direct-static-local-helper) · [Sibling graph](../../TEST_TODO.md#fg-15--static-local-sibling-graph)

<a id="fg-15--user-conversion-arguments"></a>

### FG-15/02 · User conversion arguments

Exact argument binding для immediate delegate и direct static local helper отклоняет user-defined conversion в In/OutConversion и цепочке `IConversionOperation` значения. Roslyn может разместить преобразование в самом Value. Например, `((D)Mix).Invoke(box)` с `implicit operator int(Box)` получает отказ до lowering. Обычные scalar conversions сохраняют прежнюю проверку, source order и ordinal binding. Kernel и verification owners предоставляют независимый CLR oracle, Host — входы проверки. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/ImmediateStaticDelegate.cs) · [Очередь](../../TEST_TODO.md#fg-15--user-conversion-arguments).

<a id="fg-15--typed-optional-default"></a>

### FG-15/02 · Typed optional default

Для omitted scalar argument допускается Roslyn `IDefaultValueOperation` с непустой constant value, exact scalar type и совпадением с explicit default формального параметра без атрибутов. Прежний literal путь сохраняется. Source/CFG связывают значение по ordinal с Invoke или exact direct static local; caller-info, иной тип и user conversion отклоняются. Lowering выдаёт typed zero для default. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel и verification owners предоставляют независимый CLR oracle для named/branching и omitted default; Host — pinned inputs. [Очередь](../../TEST_TODO.md#fg-15--typed-optional-default).

<a id="fg-15--captured-static-delegate-exact-arguments"></a>

### FG-15/02 · Captured static delegate exact arguments

При восстановлении immediate receiver из CFG capture resolver дополнительно сверяет return type с точным `Invoke` и проверяет каждый аргумент по той же сигнатуре, что source resolver. Сохраняются source order, ordinal binding, допустимые literal defaults и запрет escape. Несовпадающий тип, ordinal или неподдержанный default отклоняется до восстановления target.  Kernel owner предоставляет pinned source и независимый CLR oracle для named/reordered аргументов с ветвлением, Host — inputs для проверки отказов. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/ImmediateStaticDelegate.cs) · [Очередь](../../TEST_TODO.md#fg-15--captured-static-delegate-exact-arguments).

<a id="fg-16--fresh-bounded-zero-array-v1"></a><a id="fg-16--owned-local-bounded-zero-array-v1"></a><a id="fg-16--bounded-zero-array-shape-queries"></a><a id="fg-16--constant-empty-array-shape"></a><a id="fg-16--framework-empty-array-shape"></a><a id="fg-16--framework-empty-array-structured-helpers"></a><a id="fg-16--constant-zero-initialized-array"></a><a id="fg-16--initialized-sz-table-int64-shape"></a><a id="fg-16--initialized-rectangular-int64-shape"></a>

## FG-16 · Bounded array shape and scalar projection

Fresh and exact owned-local SZ arrays use a bounded scalar projection. A dynamic Int32 extent must be proven in 0..256. Shape queries include Length, LongLength, Rank, and exact System.Array dimension methods with supported constant Int32 axes. Length/GetLength return Int32, LongLength/GetLongLength return Int64, Rank is one, lower bound is zero, and upper bound is extent minus one. A local extent is captured once and reused in SSA. Fresh extent expressions are evaluated once per query.

Element reads are admitted only when a positive minimum extent and in-bounds index are proven. The array must be zero-initialized. Exact local symbol, receiver and ownership checks reject aliases, escape, writes, ref/out and reassignment. CFG joins preserve a local binding only when the same declaration and extent SSA reach each predecessor. No physical memory is materialized. Fixed-pipeline ROM uses a typed BIR projection; cold fixed validation rebinds exact ROM words, result type and address SSA from fresh admission evidence after checkpoint byte equality. See [FG-06 fixed ROM](03-cpu-schedule.md#fg-06a07--fixed-rom-image).

Constant empty SZ arrays, including zero-length empty initializers, use the same shape projection. Exact direct System.Array.Empty<T>() calls project shape constants for supported scalar T. Structured helper planning accepts only those proven direct shape queries as total. Stored/escaping values and element reads remain outside this framework-empty profile.

<a id="fg-16m01--framework-empty-shape-index"></a>

### FG-16/M01 · Framework Empty shape as index bound

An exact immediate `System.Array.Empty<T>()` shape query provides a scalar value for index-bound analysis. `Rank` is 1, `GetUpperBound(0)` is -1, and other supported shape results are zero. BIR emission preserves the Int64 type of `LongLength` and `GetLongLength(0)`. Admission requires the exact framework method symbol and immediate receiver. Invalid axes and same-name lookalike methods are refused.

For `int[] t = { 11, 22 }; return t[System.Array.Empty<int>().Rank] + n;`, index analysis uses the exact Rank value 1 and BIR emits the same typed constant once. Entry point is `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`. SourceReviewed, Release CLI BuildConfirmed, acceptance and cold-open NotRun. [Queue](../../TEST_TODO.md#fg-16m01--framework-empty-shape-index)

<a id="fg-16m01--checked-framework-empty-shape"></a>

Checked Int64-to-Int32 narrowing is admitted when the exact current framework shape query proves a singleton value and the destination range includes it. For example, checked conversion of `System.Array.Empty<int>().GetLongLength(0)` to Int32 retains the typed BIR conversion and uses the existing destination range proof. A negative upper bound such as `UpperBound(0) == -1` converted to UInt32 remains refused with HWR0404. Invalid axes and same-name lookalikes remain refused.  [Queue](../../TEST_TODO.md#fg-16m01--checked-framework-empty-shape)

Fresh and exact owned-local initialized SZ tables retain constant initializer validation and additionally admit LongLength/GetLongLength(0) as Int64. Initialized rectangular tables of rank 2..4 admit LongLength and GetLongLength with a constant axis from 0 to rank-1, with at most 256 total elements. Initialized jagged tables admit Int64 LongLength and GetLongLength(0) on the exact outer array and on a selected row whose index is proven in range. The row selector is evaluated once as a bounded Int32 address. The lookup or constant result is Int64. Every row must pass the existing initialized scalar table checks and the aggregate remains bounded to 256 elements. The Int64 profile excludes unproven row indices, dynamic or invalid axes, aliases, escape and casts that break receiver identity. Dimension queries require an explicit constant Int32 axis within the receiver rank. Fresh/exact owned-local arrays with positive constant extent 1..256 and no initializer use zero projection; nonempty explicit initializers retain the table path.

Outer and [selected row Int64 queries](../../TEST_TODO.md#fg-16--jagged-row-int64) are SourceReviewed. Acceptance, runtime and RTL execution are NotRun. [Jagged outer Int64](../../TEST_TODO.md#fg-16--jagged-outer-int64)

SourceReviewed. Acceptance, runtime and RTL execution NotRun. Vectors and independent expected results belong to the workload owner. Host/Linux owns approved simulation tools and external capture. The shared allocator, object lifetime, general aliasing and exhaustion behavior remain open FG-16 work.

[Fresh bounded arrays](../../TEST_TODO.md#fg-16--fresh-bounded-zero-array-v1) · [Owned local arrays](../../TEST_TODO.md#fg-16--owned-local-bounded-zero-array-v1) · [Shape queries](../../TEST_TODO.md#fg-16--bounded-zero-array-shape-queries) · [Empty constant](../../TEST_TODO.md#fg-16--constant-empty-array-shape) · [Framework Empty](../../TEST_TODO.md#fg-16--framework-empty-array-shape) · [Framework helper planning](../../TEST_TODO.md#fg-16--framework-empty-array-structured-helpers) · [Zero initialized](../../TEST_TODO.md#fg-16--constant-zero-initialized-array) · [SZ Int64](../../TEST_TODO.md#fg-16--initialized-sz-table-int64-shape) · [Rectangular Int64](../../TEST_TODO.md#fg-16--initialized-rectangular-int64-shape) · [FG-16 acceptance queue](../../TEST_TODO.md#cw-functional-gap-acceptance)

<a id="fg-16m02--owned-local-rectangular-shape"></a>

### FG-16/M02 · Owned local rectangular shape

An exact owned local rectangular array creation with no element initializer may use the same bounded shape profile. Each extent is captured once as an immutable scalar value at declaration and shape queries reuse that binding. At a CFG join, the binding is retained only when the same declaration and captured extents reach every predecessor. No physical memory projection is introduced. Existing fresh and initialized constant-table paths are unchanged.

<a id="fg-16m02--owned-local-rectangular-zero-read"></a>

### FG-16/M02 — Owned local rectangular zero read

Every read of the exact owned local must have one Int32 index per axis, each proven within the captured positive minimum extent. The declaration proof checks all reads with a shared 2048-step index-analysis budget. Lowering evaluates extents once at declaration and each read's indices in source order, then returns the typed default element value. Writes, ref/out/address-taking, alias, escape and uncertain indices remain refused.  The next independent result checks CLR/HWIR values across each axis and CFG join, then verifies refusal on an unsafe index or attempted mutation. [Queue](../../TEST_TODO.md#fg-16m02--owned-local-rectangular-zero-read)

<a id="fg-16m02--fresh-bounded-rectangular-shape"></a>

### FG-16/M02 · Форма свежего прямоугольного массива

Запросы формы допускают точный fresh rectangular receiver ранга 2…4 со скалярным элементом и без initializer. Каждая размерность Int32 должна быть доказана в диапазоне 0…256, а верхняя граница произведения должна быть не больше 256. Допускаются нулевые оси, включая постоянную пустую форму. Положительные постоянные формы используют прежний путь.

Preflight, проверка totality и lowering обходят все размерности по порядку исходника. BIR вычисляет произведение для Length и LongLength, выбирает константную ось для GetLength и GetLongLength и возвращает точные Rank, GetLowerBound и GetUpperBound. LongLength и GetLongLength дают Int64. В HWIR используются скалярные операции без размещения массива. SourceReviewed, acceptance и cold-open NotRun. [Очередь](../../TEST_TODO.md#fg-16m02--fresh-bounded-rectangular-shape)

<a id="fg-16m02--fresh-rectangular-zero-read"></a>

### FG-16/M02 — Fresh rectangular zero read

An exact fresh rectangular array creation without an element initializer may also admit a read when every dimension remains within the existing 0..256 bounds and the product upper bound is at most 256. All dimension expressions are checked first in CLR order, followed by every Int32 index expression in CLR order. Each dimension must have a positive proven minimum and each index upper bound must be below that dimension's minimum. The read yields the typed default element value without allocating or projecting memory. Writes, ref/out/address-taking and stored-array reads remain outside this form. Existing constant-table reads and owned-local shape-only behavior are unchanged. SourceReviewed, Release CLI BuildConfirmed,  The next independent result is CLR/HWIR vectors for every axis and boundary, plus typed refusals for zero minimum, unsafe index, write, ref or alias. [Queue](../../TEST_TODO.md#fg-16m02--fresh-rectangular-zero-read)

### FG-16 · Fresh row helper totality

Для проверки обоих плеч Select в structured helper метод OwnedScalarExpressions.Total допускает запрос формы строки свежей константной таблицы после доказательства диапазона. Селектор проходит отдельную проверку допустимости вычисления. Локальная таблица без контекста владения остаётся вне этого допуска. SourceReviewed, Release CLI BuildConfirmed. Владелец kernel передаёт исходник и эталон CLR. [Приёмка NotRun](../../TEST_TODO.md#fg-16--fresh-row-helper-totality)

<a id="fg-16--fresh-bounded-array-helper-totality"></a>

### FG-16 · Fresh bounded array helper totality

В `OwnedScalarExpressions.Total` fresh bounded zero-array shape queries и element reads допускаются только после доказательства extent в 0..256 и доказанного positive in-range index для read. Перед speculative evaluation заново проверяются extent и index на вызовы, мутации и возможный fault. Lowering использует существующий exact bounded-array путь; локальная ownership-модель не расширяется.  Следующий результат — независимый CLR/HWIR vector replay для shape и element reads, включая refusal при неподтверждённом extent/index и speculative-unsafe выражениях. [Приёмка](../../TEST_TODO.md#fg-16--fresh-bounded-array-helper-totality)

<a id="fg-021116--fresh-table-helper-rom"></a>

### FG-02/11/16 · Fresh table helper ROM

`OwnedScalarExpressions.Total` допускает чтение непосредственно из свежей initialized table. `TryBind` подтверждает точное создание массива, каждую координату и все элементы initializer. Индексы повторно проверяются на безопасность speculative evaluation. Локальные и field tables, а также escape остаются вне этого допуска. `ForkAndApply` передаёт существующий `emitRom` в копию scalar arm для прежнего ROM lowering. Контекст состояния и capture не расширяется.  Kernel owner предоставляет независимые CLR-векторы для ветвей и отказов, Core проверяет ROM и HWIR. [Total](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs) · [Lowerer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Очередь](../../TEST_TODO.md#fg-021116--fresh-table-helper-rom)

<a id="fg-16--fresh-shape-index-range"></a>

### FG-16/M02 · Fresh shape in index ranges

`TryIndexRange` учитывает запрос формы непосредственно свежего bounded scalar array при доказательстве диапазона индекса. Например, для `var a = new byte[4]; return a[(new byte[n & 3, 2]).GetLength(0)];` диапазон оси 0 лежит в 0..3. Поддержаны shape queries одномерного и прямоугольного массива в существующем профиле. Доказательство проверяет все размерности в исходном порядке, использует общий бюджет и ограничение глубины, требует Int32 размерности в 0..256 и максимальный объём до 256. Запрос оси требует допустимого константного аргумента. Для нулевой оси верхняя граница равна -1. LongLength и GetLongLength сохраняют тип Int64 при lowering. Недоказанные размеры, индексы и неподдержанные формы остаются за границей допуска. Допуск не распространяется на alias или escape локального массива.

 Core Roslyn владеет доказательством и lowering. Kernel owner передаёт независимые CLR-векторы для крайних значений индекса, нулевой оси, недопустимой оси и превышения объёма. Core Verification сверяет typed BIR, порядок вычисления размерностей и отказ при недоказанном диапазоне. Target owner передаёт расписание, Host/Linux — захват. [Доказательство](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Очередь](../../TEST_TODO.md#fg-16--fresh-index-acceptance)

<a id="fg-16--local-shape-index-range"></a>

### FG-16/M02 · Local shape in index ranges

Для `var shape = new byte[n & 3, 2]; n = 0; var a = new byte[4]; return a[shape.GetLength(0)];` Core доказывает диапазон индекса 0…3 по размерам в объявлении `shape`. Нужны единственное объявление точного ILocalSymbol в исходном SemanticModel, тот же владелец, точный тип массива и проверка каждого использования в блоке. Присваивание ссылки, alias, escape, захват и изменяющий доступ закрывают допуск. Один проход проверки диапазона делит бюджет 2048 между анализом владения и размерностями, глубина рекурсии ограничена 32. Действуют пределы [свежей формы](#fg-16--fresh-shape-index-range).

В CFG для чтения одномерного массива исходное выражение индекса восстанавливается по дереву, символу, span и типу. После доказательства lowerer вычисляет индекс из текущей операции CFG и использует сохранённые в SSA размеры. Изменение n после объявления не влияет на размеры. SourceReviewed, acceptance и cold reopen NotRun. Kernel owner передаёт независимые CLR значения, Core Roslyn и Verification сверяют SSA и порядок вычисления через штатный produce, target owner закрепляет расписание, Host/Linux передаёт захват. [Доказательство](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Lowering](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Очередь](../../TEST_TODO.md#fg-16--local-shape-index-range)

<a id="fg-16m02--cfg-source-owned-array-index-proof"></a>

### FG-16/M02 · CFG source proof for bounded reads

Когда CFG operation не содержит SemanticModel, Core может брать исходный index expression только для доказательства диапазона. Каждая координата совпадает по syntax tree, span и типу. Fresh allocation receiver совпадает по tree, span и типу; local или static field receiver сверяется по exact symbol и типу. Это применяется к свежим bounded reads и constant-table lookup. Lowering всё равно вычисляет текущие CFG operands, сохраняя порядок и SSA identity. Поэтому source tree не подменяет runtime value.  Следующий результат — независимые CLR/BIR vectors для fresh reads и constant-table indices, включая source/CFG mismatch отказ. [Доказательство](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Consumers](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs) · [Очередь](../../TEST_TODO.md#fg-16m02--cfg-source-owned-array-index-proof)

<a id="fg-16m03--cfg-jagged-index-proof"></a>

### FG-16/M03 · CFG jagged index proof

For CFG jagged reads and direct row shape queries, `IndexProofRead` can restore the source operation for proof only at the supported nested access depth of one row selection. It matches the outer access and coordinate spans/types, receiver type, and exact local/static-field symbol or fresh allocation source. `SameIndex` then sees the original stable selector expressions for paired row/column and from-end checks. `JaggedRows.Index` remains the current CFG operation, so `LowerJagged` and `LowerRowProperty` emit from actual CFG operands and preserve source evaluation order. A full captured receiver or a deeper nested access is outside this profile.  Next result is independent CLR/BIR replay for direct row shape and nested row reads, including same-selector arms, source/CFG mismatch and deeper-access refusal. [Proof](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Jagged admission](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.Jagged.cs) · [Lowering](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Queue](../../TEST_TODO.md#fg-16m03--cfg-jagged-index-proof)

## FG-16/M02 · CFG fresh dimension proof

Для свежих SZ и прямоугольных массивов доказательство диапазона размера допускает запрос формы ранее объявленного локального массива. Если CFG не содержит SemanticModel, восстанавливаются исходные dimension expressions по точной аллокации, дереву, типу и span каждой оси. Lowering использует текущие CFG dimensions в исходном порядке.  [Очередь](../../TEST_TODO.md#fg-16m02--cfg-fresh-dimension-proof).

<a id="fg-1516--masked-local-index"></a>

### FG-15/16 · Masked static local index

`TryLocalMaskedIndex` допускает точный direct static local helper вида `static int Index(int x) => x & 3` для индекса ограниченной таблицы. Параметр может стоять с любой стороны встроенного `&`, другая сторона должна быть неотрицательной константой Int32. Проверяются точный символ helper, единственный явный аргумент и возвращаемое выражение. Диапазон доказывается для всех значений формального параметра. `TryBind` требует попадания в границы каждой оси. `LowerConstantLookup` вычисляет исходный вызов и его аргумент на месте, включая случай единственной достижимой ячейки. Отрицательная маска, другая операция, захват, произвольный helper или индекс вне границ не получают этого допуска.  [Доказательство](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs) · [Lowering](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Очередь](../../TEST_TODO.md#fg-1516--masked-local-index).

<a id="fg-16m02--checked-fresh-bounded-shape"></a>

### FG-16/M02 · Checked narrowing from fresh bounded shape

`TryPromotedRange` использует `TryBoundedShapeRange` для непосредственно свежего массива с ограниченными размерами. Например, `checked((byte)(new byte[n & 7, 2]).LongLength)` имеет диапазон 0…14. Проверяются все оси и максимальный объём до 256, общий бюджет доказательства 2048. Для `byte` объём 256 не проходит checked narrowing. Верхняя граница пустой оси равна −1 и не представима в `uint`. Локальный receiver остаётся вне этого допуска. Прежняя проверка singleton сохраняется отдельно. Диапазон служит только доказательством, lowering вычисляет размеры в исходном порядке.  [Доказательство](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Range facts](../../../src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs) · [Очередь](../../TEST_TODO.md#fg-16m02--checked-fresh-bounded-shape).

<a id="fg-16--correlated-fresh-mask-read"></a>

### FG-16 · Correlated fresh mask read

Для свежего zero-initialized SZ массива разрешён read `(new int[(n & 3) + 1])[n & 3]`. Range proof требует одинаковый exact by-value Int32 formal и встроенную неотрицательную маску до 255 в extent и index. Extent равен masked value + 1, поэтому index всегда в пределах массива. Lowering вычисляет текущие extent и index в исходном порядке. Другие символы, маски, эффекты и превышение лимита остаются вне допуска. SourceReviewed, CLI Release BuildConfirmed, acceptance NotRun. Kernel owner предоставляет независимый CLR/BIR oracle и отрицательные пары. [Proof](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Очередь](../../TEST_TODO.md#fg-16--correlated-fresh-mask-read).

<a id="fg-16m02--owned-initialized-table-shape-range"></a>

### FG-16/M02 · Owned initialized table shape range

`TryBoundedShapeRange` допускает shape query точной owned initialized table после `TryReadShape`. Например, `int[] t={11,22}; int[] z=new int[t.Length]; return z.Length;` использует проверенную длину как extent. Для прямоугольной таблицы аналогично проверяется каждая ось. Инициализаторы должны быть scalar constants, объём до 256, alias и escape запрещены. Range служит доказательством, lowering сохраняет существующую table binding. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel owner предоставляет независимый CLR/BIR oracle и отрицательные входы. [Proof](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Очередь](../../TEST_TODO.md#fg-16m02--owned-initialized-table-shape-range).

<a id="fg-16m02--checked-fresh-constant-shape"></a>

### FG-16/M02 · Checked narrowing from fresh constant shape

`TryPromotedRange` переиспользует `TryBindLength` и `TryBindDimension` с пустой таблицей локальных aliases для непосредственно свежей bounded constant shape. Допуск включает initialized SZ arrays и прямоугольные arrays с primitive scalar elements, когда текущий exact allocation даёт singleton shape. Поэтому `LongLength`/`GetLongLength` сохраняет Int64, а checked Int64→Int32 narrowing использует существующее range proof и preflight/lowering; source value не заменяется константой в BIR. Local alias/stored receiver и initializer с effectful или недоказанными элементами остаются вне этой проверки.  Следующий результат — независимые CLR/BIR vectors для checked conversion и refusal при выходе за диапазон или неподтверждённой форме. [Proof and range](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Lowering](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Queue](../../TEST_TODO.md#fg-16m02--checked-fresh-constant-shape).
