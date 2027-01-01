# Фаза 09 · Допустимые подмножества вызовов и динамической памяти

<a id="fg-15--immediate-static-delegate-v1"></a><a id="fg-15--immediate-static-local-delegate"></a><a id="fg-15--direct-static-local-helper"></a><a id="fg-15--static-local-sibling-graph"></a><a id="fg-15--immediate-sibling-delegate"></a>

## FG-15 · Закрытые scalar helpers и static local graph

Roslyn допускает exact source-owned scalar helpers в пределах одной Compilation. Аргументы lowerятся в исходном порядке и связываются по ordinal. Для immediate static delegate допускается точный target с одним source declaration, scalar value parameters и scalar result. Статическая локальная функция должна быть в верхнем блоке обычного метода, без capture. Прямые sibling calls разрешены только внутри этого же lexical owner и source tree.

Closure проходит только достижимые local targets. Он отклоняет dynamic dispatch, рекурсию, вложенные owners, захват, сохранение или escape method group и неподтверждённые calls. Граф sibling helpers ограничен 32 методами и 16 384 операциями. Обычный потребитель — csharp-hls produce. Независимый pipeline qualified-candidate использует тот же pinned source closure. Project graph и runtime delegate dispatch остаются вне профиля.

Статическая локальная функция A может непосредственно вызвать соседнюю B через делегат, например `((Func<int,int>)B)(x)`. Обе функции должны быть объявлены в верхнем блоке одного метода. Прямой вызов и вызов через делегат используют общую проверку символа вызывающей функции и дерева исходника. Сохранение делегата, рекурсия и захват переменных отклоняются. SourceReviewed, acceptance NotRun. [Immediate sibling delegate](../../TEST_TODO.md#fg-15--immediate-sibling-delegate)

<a id="fg-15--cfg-static-local-source-model"></a>

Для CFG-lowering builder передаёт validated source `SemanticModel` в scalar lowerer. Если CFG `IInvocationOperation` не содержит модели, immediate-delegate и direct-static-local resolvers повторно получают operation по точному source syntax, сравнивают target method с CFG target и только затем выполняют прежние owner/declaration checks. Подписи параметров, static/capture-free профиль, запреты escape и ref/out не меняются. SourceReviewed, acceptance NotRun. [Очередь](../../TEST_TODO.md#fg-15--cfg-static-local-source-model)

<a id="fg-15o14--immediate-delegate-identity-conversion"></a>

Immediate static method-group calls accept an explicit built-in identity conversion when it keeps the exact same delegate type around the freshly created delegate. Direct invocation and `.Invoke` use the shared resolver, source-closure walk, independent verifier and existing BIR lowering path. Non-identity or user-defined conversions, ref/out arguments, captures, stored delegates and escape remain refused. Dynamic delegate selection remains open. SourceReviewed, Release CLI BuildConfirmed with 2130 warnings and 0 errors, acceptance NotRun. Independent CLR assertions and runner are tracked in the [O14 queue](../../TEST_TODO.md#fg-15o14--immediate-delegate-identity-conversion).

SourceReviewed, Release CLI BuildConfirmed. Runtime, RTL и внешнее исполнение NotRun. Владелец CPU предоставляет pinned source request и независимые expectations; Host/Linux предоставляет approved tools и capture для внешней проверки.

[Immediate delegate](../../TEST_TODO.md#fg-15--immediate-static-delegate-v1) · [Capture review](../../TEST_TODO.md#fg-15--immediate-static-delegate-capture-review) · [Static local delegate](../../TEST_TODO.md#fg-15--immediate-static-local-delegate) · [Direct local helper](../../TEST_TODO.md#fg-15--direct-static-local-helper) · [Sibling graph](../../TEST_TODO.md#fg-15--static-local-sibling-graph)

<a id="fg-16--fresh-bounded-zero-array-v1"></a><a id="fg-16--owned-local-bounded-zero-array-v1"></a><a id="fg-16--bounded-zero-array-shape-queries"></a><a id="fg-16--constant-empty-array-shape"></a><a id="fg-16--framework-empty-array-shape"></a><a id="fg-16--framework-empty-array-structured-helpers"></a><a id="fg-16--constant-zero-initialized-array"></a><a id="fg-16--initialized-sz-table-int64-shape"></a><a id="fg-16--initialized-rectangular-int64-shape"></a>

## FG-16 · Bounded array shape and scalar projection

Fresh and exact owned-local SZ arrays use a bounded scalar projection. A dynamic Int32 extent must be proven in 0..256. Shape queries include Length, LongLength, Rank, and exact System.Array dimension methods with supported constant Int32 axes. Length/GetLength return Int32, LongLength/GetLongLength return Int64, Rank is one, lower bound is zero, and upper bound is extent minus one. A local extent is captured once and reused in SSA. Fresh extent expressions are evaluated once per query.

Element reads are admitted only when a positive minimum extent and in-bounds index are proven. The array must be zero-initialized. Exact local symbol, receiver and ownership checks reject aliases, escape, writes, ref/out and reassignment. CFG joins preserve a local binding only when the same declaration and extent SSA reach each predecessor. No physical memory is materialized.

Constant empty SZ arrays, including zero-length empty initializers, use the same shape projection. Exact direct System.Array.Empty<T>() calls project shape constants for supported scalar T. Structured helper planning accepts only those proven direct shape queries as total. Stored/escaping values and element reads remain outside this framework-empty profile.

Fresh and exact owned-local initialized SZ tables retain constant initializer validation and additionally admit LongLength/GetLongLength(0) as Int64. Initialized rectangular tables of rank 2..4 admit LongLength and GetLongLength with a constant axis from 0 to rank-1, with at most 256 total elements. Initialized jagged tables admit Int64 LongLength and GetLongLength(0) on the exact outer array and on a selected row whose index is proven in range. The row selector is evaluated once as a bounded Int32 address. The lookup or constant result is Int64. Every row must pass the existing initialized scalar table checks and the aggregate remains bounded to 256 elements. The Int64 profile excludes unproven row indices, dynamic or invalid axes, aliases, escape and casts that break receiver identity. Dimension queries require an explicit constant Int32 axis within the receiver rank. Fresh/exact owned-local arrays with positive constant extent 1..256 and no initializer use zero projection; nonempty explicit initializers retain the table path.

Outer and [selected row Int64 queries](../../TEST_TODO.md#fg-16--jagged-row-int64) are SourceReviewed. Acceptance, runtime and RTL execution are NotRun. [Jagged outer Int64](../../TEST_TODO.md#fg-16--jagged-outer-int64)

SourceReviewed. Acceptance, runtime and RTL execution NotRun. Vectors and independent expected results belong to the workload owner. Host/Linux owns approved simulation tools and external capture. The shared allocator, object lifetime, general aliasing and exhaustion behavior remain open FG-16 work.

[Fresh bounded arrays](../../TEST_TODO.md#fg-16--fresh-bounded-zero-array-v1) · [Owned local arrays](../../TEST_TODO.md#fg-16--owned-local-bounded-zero-array-v1) · [Shape queries](../../TEST_TODO.md#fg-16--bounded-zero-array-shape-queries) · [Empty constant](../../TEST_TODO.md#fg-16--constant-empty-array-shape) · [Framework Empty](../../TEST_TODO.md#fg-16--framework-empty-array-shape) · [Framework helper planning](../../TEST_TODO.md#fg-16--framework-empty-array-structured-helpers) · [Zero initialized](../../TEST_TODO.md#fg-16--constant-zero-initialized-array) · [SZ Int64](../../TEST_TODO.md#fg-16--initialized-sz-table-int64-shape) · [Rectangular Int64](../../TEST_TODO.md#fg-16--initialized-rectangular-int64-shape) · [FG-16 acceptance queue](../../TEST_TODO.md#cw-functional-gap-acceptance)

<a id="fg-16m02--owned-local-rectangular-shape"></a>

### FG-16/M02 · Owned local rectangular shape

An exact owned local rectangular array creation with no element initializer may use the same bounded shape profile. Each extent is captured once as an immutable scalar value at declaration and shape queries reuse that binding. At a CFG join, the binding is retained only when the same declaration and captured extents reach every predecessor. No physical memory projection is introduced. Existing fresh and initialized constant-table paths are unchanged.

<a id="fg-16m02--owned-local-rectangular-zero-read"></a>

### FG-16/M02 — Owned local rectangular zero read

Every read of the exact owned local must have one Int32 index per axis, each proven within the captured positive minimum extent. The declaration proof checks all reads with a shared 2048-step index-analysis budget. Lowering evaluates extents once at declaration and each read's indices in source order, then returns the typed default element value. Writes, ref/out/address-taking, alias, escape and uncertain indices remain refused. SourceReviewed, acceptance NotRun. The next independent result checks CLR/HWIR values across each axis and CFG join, then verifies refusal on an unsafe index or attempted mutation. [Queue](../../TEST_TODO.md#fg-16m02--owned-local-rectangular-zero-read)

<a id="fg-16m02--fresh-bounded-rectangular-shape"></a>

### FG-16/M02 · Форма свежего прямоугольного массива

Запросы формы допускают точный fresh rectangular receiver ранга 2…4 со скалярным элементом и без initializer. Каждая размерность Int32 должна быть доказана в диапазоне 0…256, а верхняя граница произведения должна быть не больше 256. Допускаются нулевые оси, включая постоянную пустую форму. Положительные постоянные формы используют прежний путь.

Preflight, проверка totality и lowering обходят все размерности по порядку исходника. BIR вычисляет произведение для Length и LongLength, выбирает константную ось для GetLength и GetLongLength и возвращает точные Rank, GetLowerBound и GetUpperBound. LongLength и GetLongLength дают Int64. В HWIR используются скалярные операции без размещения массива. SourceReviewed, acceptance и cold-open NotRun. [Очередь](../../TEST_TODO.md#fg-16m02--fresh-bounded-rectangular-shape)

<a id="fg-16m02--fresh-rectangular-zero-read"></a>

### FG-16/M02 — Fresh rectangular zero read

An exact fresh rectangular array creation without an element initializer may also admit a read when every dimension remains within the existing 0..256 bounds and the product upper bound is at most 256. All dimension expressions are checked first in CLR order, followed by every Int32 index expression in CLR order. Each dimension must have a positive proven minimum and each index upper bound must be below that dimension's minimum. The read yields the typed default element value without allocating or projecting memory. Writes, ref/out/address-taking and stored-array reads remain outside this form. Existing constant-table reads and owned-local shape-only behavior are unchanged. SourceReviewed, Release CLI BuildConfirmed with 2130 warnings and 0 errors, acceptance NotRun. The next independent result is CLR/HWIR vectors for every axis and boundary, plus typed refusals for zero minimum, unsafe index, write, ref or alias. [Queue](../../TEST_TODO.md#fg-16m02--fresh-rectangular-zero-read)

### FG-16 · Fresh row helper totality

Для проверки обоих плеч Select в structured helper метод OwnedScalarExpressions.Total допускает запрос формы строки свежей константной таблицы после доказательства диапазона. Селектор проходит отдельную проверку допустимости вычисления. Локальная таблица без контекста владения остаётся вне этого допуска. SourceReviewed, Release CLI BuildConfirmed. Владелец kernel передаёт исходник и эталон CLR. [Приёмка NotRun](../../TEST_TODO.md#fg-16--fresh-row-helper-totality)

<a id="fg-16--fresh-bounded-array-helper-totality"></a>

### FG-16 · Fresh bounded array helper totality

В `OwnedScalarExpressions.Total` fresh bounded zero-array shape queries и element reads допускаются только после доказательства extent в 0..256 и доказанного positive in-range index для read. Перед speculative evaluation заново проверяются extent и index на вызовы, мутации и возможный fault. Lowering использует существующий exact bounded-array путь; локальная ownership-модель не расширяется. SourceReviewed, acceptance NotRun. Следующий результат — независимый CLR/HWIR vector replay для shape и element reads, включая refusal при неподтверждённом extent/index и speculative-unsafe выражениях. [Приёмка](../../TEST_TODO.md#fg-16--fresh-bounded-array-helper-totality)

<a id="fg-021116--fresh-table-helper-rom"></a>

### FG-02/11/16 · Fresh table helper ROM

`OwnedScalarExpressions.Total` допускает чтение непосредственно из свежей initialized table. `TryBind` подтверждает точное создание массива, каждую координату и все элементы initializer. Индексы повторно проверяются на безопасность speculative evaluation. Локальные и field tables, а также escape остаются вне этого допуска. `ForkAndApply` передаёт существующий `emitRom` в копию scalar arm для прежнего ROM lowering. Контекст состояния и capture не расширяется. SourceReviewed, acceptance NotRun. Kernel owner предоставляет независимые CLR-векторы для ветвей и отказов, Core проверяет ROM и HWIR. [Total](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs) · [Lowerer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Очередь](../../TEST_TODO.md#fg-021116--fresh-table-helper-rom)

<a id="fg-16--fresh-shape-index-range"></a>

### FG-16/M02 · Fresh shape in index ranges

`TryIndexRange` учитывает запрос формы непосредственно свежего bounded scalar array при доказательстве диапазона индекса. Например, для `var a = new byte[4]; return a[(new byte[n & 3, 2]).GetLength(0)];` диапазон оси 0 лежит в 0..3. Поддержаны shape queries одномерного и прямоугольного массива в существующем профиле. Доказательство проверяет все размерности в исходном порядке, использует общий бюджет и ограничение глубины, требует Int32 размерности в 0..256 и максимальный объём до 256. Запрос оси требует допустимого константного аргумента. Для нулевой оси верхняя граница равна -1. LongLength и GetLongLength сохраняют тип Int64 при lowering. Недоказанные размеры, индексы и неподдержанные формы остаются за границей допуска. Допуск не распространяется на alias или escape локального массива.

SourceReviewed, acceptance NotRun. Core Roslyn владеет доказательством и lowering. Kernel owner передаёт независимые CLR-векторы для крайних значений индекса, нулевой оси, недопустимой оси и превышения объёма. Core Verification сверяет typed BIR, порядок вычисления размерностей и отказ при недоказанном диапазоне. Target owner передаёт расписание, Host/Linux — захват. [Доказательство](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Очередь](../../TEST_TODO.md#fg-16--fresh-index-acceptance)

<a id="fg-16--local-shape-index-range"></a>

### FG-16/M02 · Local shape in index ranges

Для `var shape = new byte[n & 3, 2]; n = 0; var a = new byte[4]; return a[shape.GetLength(0)];` Core доказывает диапазон индекса 0…3 по размерам в объявлении `shape`. Нужны единственное объявление точного ILocalSymbol в исходном SemanticModel, тот же владелец, точный тип массива и проверка каждого использования в блоке. Присваивание ссылки, alias, escape, захват и изменяющий доступ закрывают допуск. Один проход проверки диапазона делит бюджет 2048 между анализом владения и размерностями, глубина рекурсии ограничена 32. Действуют пределы [свежей формы](#fg-16--fresh-shape-index-range).

В CFG для чтения одномерного массива исходное выражение индекса восстанавливается по дереву, символу, span и типу. После доказательства lowerer вычисляет индекс из текущей операции CFG и использует сохранённые в SSA размеры. Изменение n после объявления не влияет на размеры. SourceReviewed, acceptance и cold reopen NotRun. Kernel owner передаёт независимые CLR значения, Core Roslyn и Verification сверяют SSA и порядок вычисления через штатный produce, target owner закрепляет расписание, Host/Linux передаёт захват. [Доказательство](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Lowering](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Очередь](../../TEST_TODO.md#fg-16--local-shape-index-range)
