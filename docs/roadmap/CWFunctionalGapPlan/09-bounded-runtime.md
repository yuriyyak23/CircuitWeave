# Фаза 09 · Допустимые подмножества вызовов и динамической памяти

<a id="fg-15--immediate-static-delegate-v1"></a><a id="fg-15--immediate-static-local-delegate"></a><a id="fg-15--direct-static-local-helper"></a><a id="fg-15--static-local-sibling-graph"></a><a id="fg-15--immediate-sibling-delegate"></a><a id="fg-15-02--exact-static-helpers-and-immediate-delegates"></a>

## FG-15/02 · Exact static helpers and immediate delegates

`csharp-hls produce` допускает source-owned scalar helpers одной Compilation, direct static local calls и immediate static method groups с точной сигнатурой. Static local functions объявляются в верхнем блоке одного метода. Достижимые sibling calls, включая immediate delegate, ограничены 32 методами и 16 384 операциями. Source closure отклоняет рекурсию, захват storage, escape, сохранённый delegate, dynamic dispatch и неподтверждённые calls. Project graph остаётся вне профиля. `pipeline qualified-candidate` использует тот же pinned source closure.

[Immediate delegate](../../TEST_TODO.md#fg-15--immediate-static-delegate-v1) · [Capture review](../../TEST_TODO.md#fg-15--immediate-static-delegate-capture-review) · [Static local delegate](../../TEST_TODO.md#fg-15--immediate-static-local-delegate) · [Direct local helper](../../TEST_TODO.md#fg-15--direct-static-local-helper) · [Sibling graph](../../TEST_TODO.md#fg-15--static-local-sibling-graph) · [Sibling delegate](../../TEST_TODO.md#fg-15--immediate-sibling-delegate)

<a id="fg-15--cfg-static-local-source-model"></a><a id="fg-15o14--immediate-delegate-identity-conversion"></a><a id="fg-15--captured-static-delegate-exact-arguments"></a>

### Source and CFG binding

Identity conversion допускается только для того же freshly created delegate type. Source resolver, verifier и lowering сверяют точный target и Invoke. CFG восстанавливает source operation по syntax и сохраняет receiver metadata лишь при одинаковой definition на всех предшественниках. Scalar и receiver capture IDs не пересекаются, общий лимит 64. Target signature и invocation site проверяются до использования текущих CFG arguments. Delegate value и scalar phi для receiver не выпускаются.

[CFG builder](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs) · [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/ImmediateStaticDelegate.cs) · [CFG source model](../../TEST_TODO.md#fg-15--cfg-static-local-source-model) · [Identity conversion](../../TEST_TODO.md#fg-15o14--immediate-delegate-identity-conversion) · [Captured arguments](../../TEST_TODO.md#fg-15--captured-static-delegate-exact-arguments)

<a id="fg-15o14--delegate-literal-default"></a><a id="fg-15o14--direct-local-literal-default"></a><a id="fg-15--typed-optional-default"></a><a id="fg-15--user-conversion-arguments"></a><a id="fg-15--parenthesized-user-conversion"></a>

### Arguments and refusal

Explicit arguments вычисляются в source order и связываются по ordinal. Omitted scalar default допускается для exact immediate delegate по контракту Invoke или direct static local helper по его сигнатуре. Literal/typed default должен совпадать с explicit default формального параметра без атрибутов. Обычный direct helper с omitted default, caller-info, params и ref/out остаются вне допуска. User-defined conversion отклоняется также под скобками; checked narrowing требует существующего range proof с ownedExpressions.

`RoslynScalarOperationFacts` вычисляет bounded result range для exact immediate static delegate, связывая аргументы с Invoke и target formals по ordinal. Scoped helper proof и lowering сохраняются. CFG captured receiver без точного receiver proof не входит в этот range-путь. [Range proof](../../../src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs) · [Очередь](../../TEST_TODO.md#fg-15--checked-immediate-delegate-result).

SourceReviewed, Release CLI BuildConfirmed, acceptance и runtime NotRun. Kernel и Verification предоставляют pinned source и независимый CLR/BIR oracle для named/reordered, branching и omitted arguments; Host/Linux — captures. Следующий результат — сверить значения и порядок, отказ при изменённом target, default или user conversion.

[Delegate default](../../TEST_TODO.md#fg-15o14--delegate-literal-default) · [Direct local default](../../TEST_TODO.md#fg-15o14--direct-local-literal-default) · [Typed default](../../TEST_TODO.md#fg-15--typed-optional-default) · [User conversion](../../TEST_TODO.md#fg-15--user-conversion-arguments) · [Parenthesized conversion](../../TEST_TODO.md#fg-15--parenthesized-user-conversion)

<a id="fg-16--fresh-bounded-zero-array-v1"></a><a id="fg-16--owned-local-bounded-zero-array-v1"></a><a id="fg-16--bounded-zero-array-shape-queries"></a><a id="fg-16--constant-empty-array-shape"></a><a id="fg-16--framework-empty-array-shape"></a><a id="fg-16--framework-empty-array-structured-helpers"></a><a id="fg-16--constant-zero-initialized-array"></a><a id="fg-16--initialized-sz-table-int64-shape"></a><a id="fg-16--initialized-rectangular-int64-shape"></a>

## FG-16 · Bounded array shape and scalar projection

Профили формы — [fresh rectangular](#fg-16m02--fresh-bounded-rectangular-shape), [owned rectangular](#fg-16m02--owned-local-rectangular-shape), [checked bounded](#fg-16m02--checked-fresh-bounded-shape) и [checked constant](#fg-16m02--checked-fresh-constant-shape). Чтения — [fresh](#fg-16m02--fresh-rectangular-zero-read), [owned](#fg-16m02--owned-local-rectangular-zero-read), [correlated rectangular](#fg-16m02--correlated-rectangular-zero-read), [correlated mask](#fg-16--correlated-fresh-mask-read). Доказательства — [fresh shape](#fg-16--fresh-shape-index-range), [local shape](#fg-16--local-shape-index-range), [CFG index](#fg-16m02--cfg-source-owned-array-index-proof), [CFG dimensions](#fg-16m02--cfg-fresh-dimension-proof), [masked local index](#fg-1516--masked-local-index). [Owned initialized shape](#fg-16m02--owned-initialized-table-shape-range).

Fresh and exact owned-local SZ arrays admit bounded scalar shape projection. Dynamic Int32 extents require proof of 0…256. Exact `Length`, `LongLength`, `Rank` and `System.Array` dimension queries accept supported constant Int32 axes. Length/GetLength return Int32, LongLength/GetLongLength return Int64. SZ lower bound is zero, Rank is one, and upper bound is extent minus one. Local extents are captured once in SSA, fresh extents once per query.

Zero-array reads require a proven positive minimum extent and in-bounds index. Exact receiver and ownership checks reject aliases, escape, writes, ref/out and reassignment. CFG joins preserve a local binding only when its declaration and extent SSA reach every predecessor. No physical memory is materialized. Fixed-pipeline ROM uses typed BIR projection; cold validation rebinds ROM words, result type and address SSA from fresh admission evidence after checkpoint byte equality. See [FG-06 fixed ROM](03-cpu-schedule.md#fg-06a07--fixed-rom-image).

Constant-empty SZ arrays use the same projection. Exact immediate `System.Array.Empty<T>()` calls project shape constants for supported scalar T and can make direct shape queries total in helper planning. Stored values, escapes and element reads remain outside this profile.

<a id="fg-16m01--framework-empty-shape-index"></a>

### FG-16/M01 · Framework Empty shape as index bound

An exact immediate `System.Array.Empty<T>()` shape query provides a scalar value for index-bound analysis. `Rank` is 1, `GetUpperBound(0)` is -1, and other supported shape results are zero. BIR emission preserves the Int64 type of `LongLength` and `GetLongLength(0)`. Admission requires the exact framework method symbol and immediate receiver. Invalid axes and same-name lookalike methods are refused.

For `int[] t = { 11, 22 }; return t[System.Array.Empty<int>().Rank] + n;`, index analysis uses the exact Rank value 1 and BIR emits the same typed constant once. Entry point is `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`. SourceReviewed, Release CLI BuildConfirmed, acceptance and cold-open NotRun. [Queue](../../TEST_TODO.md#fg-16m01--framework-empty-shape-index)

<a id="fg-16m01--checked-framework-empty-shape"></a>

Checked Int64-to-Int32 narrowing is admitted when the exact current framework shape query proves a singleton value and the destination range includes it. For example, checked conversion of `System.Array.Empty<int>().GetLongLength(0)` to Int32 retains the typed BIR conversion and uses the existing destination range proof. A negative upper bound such as `UpperBound(0) == -1` converted to UInt32 remains refused with HWR0404. Invalid axes and same-name lookalikes remain refused.  [Queue](../../TEST_TODO.md#fg-16m01--checked-framework-empty-shape)

Initialized SZ tables retain constant-initializer checks and admit Int64 `LongLength`/`GetLongLength(0)`. Initialized rectangular tables have rank 2…4, constant axes and at most 256 elements. Jagged outer/selected-row Int64 queries require a proven row index, exact receiver and every row passing initialized scalar-table checks. Invalid/dynamic axes, aliases, escape and receiver-breaking casts are refused. Fresh or exact owned-local arrays with no initializer and constant extent 1…256 use zero projection; explicit initializers use the table path.

Outer and [selected row Int64 queries](../../TEST_TODO.md#fg-16--jagged-row-int64) are SourceReviewed. [Jagged outer Int64](../../TEST_TODO.md#fg-16--jagged-outer-int64)

FG-16 remains open for shared allocation, object lifetime, general aliasing and exhaustion. Acceptance, runtime and RTL execution are NotRun. The workload owner supplies independent vectors and expected results; Host/Linux owns approved simulation tools and external capture.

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

<a id="fg-16m02--cfg-fresh-dimension-proof"></a>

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

Для fresh zero-initialized SZ сохраняется профиль `(new int[(n & 3) + 1])[n & 3]`, где index mask является подмножеством extent mask. Расширенная форма с отдельными offsets описана в [FG-16/A05](#fg-16--correlated-offset-submask-index). Объём и порядок вычисления остаются теми же. SourceReviewed, CLI Release BuildConfirmed, acceptance NotRun. Kernel owner предоставляет независимый CLR/BIR oracle. [Proof](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Queue](../../TEST_TODO.md#fg-16--correlated-fresh-mask-read) · [Submask](../../TEST_TODO.md#fg-16--correlated-submask-index).

<a id="fg-16m02--correlated-rectangular-zero-read"></a>

### FG-16/M02 · Correlated rectangular zero read

Свежие прямоугольные zero-initialized reads допускают константные пары extent/index или отношение масок одного formal по каждой оси. Offset форма описана в [FG-16/A05](#fg-16--correlated-offset-submask-index). Произведение размеров остаётся не больше 256, безопасные sibling axes допускаются. Lowering вычисляет размеры перед текущими CFG indices и возвращает typed zero без RAM. SourceReviewed, acceptance NotRun. Kernel owner предоставляет независимые CLR/BIR vectors. [Proof](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Queue](../../TEST_TODO.md#fg-16m02--correlated-rectangular-zero-read) · [Submask](../../TEST_TODO.md#fg-16--correlated-submask-index).

<a id="fg-16--correlated-offset-submask-index"></a>

### FG-16/A05 · Correlated offset submask index

Fresh SZ и rectangular zero-array reads допускают на каждой оси extent `(n & D) + d` и index `(n & I) + i` для одного exact by-value Int32 formal. Встроенные Add/And допускают литерал с любой стороны. Если у index нет Add, `i=0`. Условия допуска: `I & D == I`, `0 ≤ i < d` и `D + d ≤ 256`. Сохраняются пределы произведения размеров и безопасные sibling constant axes. Lowering вычисляет фактические extents и coordinates в прежнем порядке и выдаёт typed zero без RAM. Неподдержанная форма получает штатный отказ `HWR0407`, если нет другого доказательства. SourceReviewed, Release CLI BuildConfirmed (2132 warnings, 0 errors), acceptance NotRun; HWIR/cold replay NotRun. Kernel owner предоставляет независимые CLR/BIR vectors; Core Roslyn/Verification сверяет текущие CFG values и порядок. [Доказательство](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Очередь](../../TEST_TODO.md#fg-16--correlated-offset-submask-index).

<a id="fg-16m02--owned-initialized-table-shape-range"></a>

### FG-16/M02 · Owned initialized table shape range

`TryBoundedShapeRange` допускает shape query точной owned initialized table после `TryReadShape`. Например, `int[] t={11,22}; int[] z=new int[t.Length]; return z.Length;` использует проверенную длину как extent. Для прямоугольной таблицы аналогично проверяется каждая ось. Инициализаторы должны быть scalar constants, объём до 256, alias и escape запрещены. Range служит доказательством, lowering сохраняет существующую table binding. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel owner предоставляет независимый CLR/BIR oracle и отрицательные входы. [Proof](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Очередь](../../TEST_TODO.md#fg-16m02--owned-initialized-table-shape-range).

<a id="fg-16m02--checked-fresh-constant-shape"></a>

### FG-16/M02 · Checked narrowing from fresh constant shape

`TryPromotedRange` переиспользует `TryBindLength` и `TryBindDimension` с пустой таблицей локальных aliases для непосредственно свежей bounded constant shape. Допуск включает initialized SZ arrays и прямоугольные arrays с primitive scalar elements, когда текущий exact allocation даёт singleton shape. Поэтому `LongLength`/`GetLongLength` сохраняет Int64, а checked Int64→Int32 narrowing использует существующее range proof и preflight/lowering; source value не заменяется константой в BIR. Local alias/stored receiver и initializer с effectful или недоказанными элементами остаются вне этой проверки.  Следующий результат — независимые CLR/BIR vectors для checked conversion и refusal при выходе за диапазон или неподтверждённой форме. [Proof and range](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Lowering](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Queue](../../TEST_TODO.md#fg-16m02--checked-fresh-constant-shape).
