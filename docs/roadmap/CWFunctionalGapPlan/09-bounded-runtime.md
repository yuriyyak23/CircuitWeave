# Фаза 09 · Допустимые подмножества вызовов и динамической памяти

## FG-15 · specialization, конечные вызовы, delegates и recursion

Core Roslyn поддерживает точные вызовы в границах [FG-02](01-identity-calls.md) и ограниченный выбор STA/NOP в сохранённом окне и STA/NOP/CMA в preview [Whole CPU](03-cpu-schedule.md). Следующий шаг — конечный граф целей с явной диспетчеризацией в BIR, точной идентичностью receiver и порядком эффектов. Интерфейсные вызовы и делегаты требуют полного множества целей и доказательства отсутствия escape. Для замыканий нужен доказанный срок жизни захватов. Ограниченная рекурсия требует явного стека, глубины и семантики переполнения. Эти возможности остаются открытыми.

C614 расширяет выбор STA/NOP в общем Roslyn reader для Step, BIR и закреплённой границы. Помимо switch expression допускается switch statement по байту opcode с необязательной локальной копией значения. Для меток нужны константные байты, выбранная секция возвращает прямой вызов. Guards, неподдержанные метки, переходы и эффекты в выбранной секции, подмена receiver, target или pins приводят к отказу. Область остаётся STA/NOP CandidateOnly. Runtime NotRun, общий граф вызовов остаётся открытым. [Очередь C614](../../TEST_TODO.md#c614--whole-cpu--processop-dispatch)

## FG-16 · экспериментальная динамическая память

Общий allocator остаётся открытым. Первый проверяемый профиль Core — конечная ёмкость, явные allocation/free, идентичность и время жизни объектов, детерминированный отказ при исчерпании. Для приёмки нужны независимые проверки переиспользования, alias, переполнения и отсутствия эффектов при отказе. Studio Integration отображает только профиль и границы, объявленные Core.

[Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)

## FG-15 · Immediate static delegate v1

Roslyn принимает только непосредственный `Invoke` свежесозданной static method group. Resolver проверяет точный delegate type и target в той же Compilation, равные scalar типы аргументов и результата, каждый аргумент ровно в свой ordinal. У target единственное source declaration; запрещены instance/receiver, generic, async, virtual, extern, ref/out и void. Локальное сохранение delegate, capture, escape и несколько возможных targets не входят в профиль.

Уже существующий bounded helper closure раскрывает тело target в обычный typed BIR. Аргументы вычисляются в исходном порядке выражения. Дальше применяется штатное fixed scheduling и clocked HWIR. Отдельная delegate память или runtime dispatch не вводятся. Project graph остаётся вне admission, recursive calls отклоняются действующими depth/closure лимитами.

The bounded `pipeline qualified-candidate` consumer is the independent combinational binding profile for an immediate ordinary static delegate. It uses the shared resolver to bind the exact same-compilation method target and completes full behavioral admission before binding/capture proof; DTOs are unchanged. The existing `csharp-hls produce` fixed scheduling path remains a separate consumer of the same closed delegate profile and helper closure rules.

SourceReviewed, Release CLI BuildConfirmed (1170 warnings, 0 errors). Runtime, RTL and external exact capture remain NotRun. Owners still need a pinned source request, schedule/target and independent observations. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/ImmediateStaticDelegate.cs) · [Fixed compilation queue](../../TEST_TODO.md#fg-15--immediate-static-delegate-v1) · [Capture review queue](../../TEST_TODO.md#fg-15--immediate-static-delegate-capture-review).

## FG-15 · Immediate static local delegate

Профиль допускает статическую локальную функцию из верхнего блока обычного метода, если точный символ связан с непосредственным вызовом делегата. Прямой вызов локальной функции, неиспользуемое объявление, хранение делегата, захват и escape получают отказ. Closure связывает локальную цель с внешним методом и позицией объявления. Независимый capture reader восстанавливает тот же граф, а scalar BIR поступает в штатный fixed scheduler. Профиль ограничен одной Compilation.

SourceReviewed, Release CLI BuildConfirmed. Выполнение, RTL и внешний capture остаются NotRun. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/ImmediateStaticDelegate.cs) · [Очередь](../../TEST_TODO.md#fg-15--immediate-static-local-delegate).

## FG-16 · Fresh bounded zero array v1

Scalar Behavioral допускает shape queries свежесозданного одномерного SZ массива встроенного scalar type, если динамический Int32 размер доказан в диапазоне 0..256. Например, `(new byte[n & 255]).Length` превращается в extent expression без heap allocation. Нулевая длина допустима для shape queries.

Чтение элемента вроде `(new byte[(n & 255) + 1])[0]` допускается, когда анализ доказывает положительную минимальную длину и `0 <= index < min(length)`. Размер и индекс вычисляются в исходном порядке. Массив полностью zero-initialized, поэтому чтение даёт typed zero. Ref/out, адресуемое или записываемое место, размер вне 0..256, отрицательный индекс и недостаточная положительная нижняя граница получают отказ. Lowering выдаёт обычный pure SSA/BIR expression.

Профиль не выделяет runtime heap и не меняет allocator. Runtime allocation, object lifetime, aliasing и exhaustion handling из O11/M17 остаются открытыми. SourceReviewed, Release CLI BuildConfirmed. Runtime/RTL NotRun. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Lowerer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Очередь](../../TEST_TODO.md#fg-16--fresh-bounded-zero-array-v1).

## FG-16 · Owned local bounded zero array v1

Расширение допускает локальную декларацию одномерного SZ массива встроенного scalar type, если динамический Int32 размер доказан в диапазоне 0..256 и место используется только для shape queries либо чтений с индексом, доказанно лежащим в `0..minimumLength-1` при положительной минимальной длине. Линейная проекция исходника и CFG вычисляют длину один раз в SSA при декларации; shape query ссылается на тот же extent, а чтение элемента lowering преобразует в typed zero после lowering индекса. Линейная проекция принимает такой локальный массив только после `SubstitutionBody` gate, который доказывает allocation и все допустимые uses. Декларация должна иметь точную идентичность локального символа; aliases, escape, запись, ref/out и reassignment не допускаются.

У массива нет phi: на join привязка сохраняется, только если одна и та же декларация и тот же extent SSA приходят по всем predecessor edges. Локальные массивы, объявленные на части ветвей, не выходят за эту ветвь. Ранее поддержанные compile-time constant tables сохраняют прежний путь. Это pure SSA/BIR профиль с исключённым физическим выделением памяти и без модели CLR OutOfMemoryException. O11/M17, object lifetime и общий allocator остаются открытыми.

SourceReviewed, Release CLI BuildConfirmed (2120 предупреждений, 0 ошибок, ревизия 9655d88 с локальным diff Roslyn). Runtime и RTL NotRun. [CFG](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs) · [Lowerer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Очередь](../../TEST_TODO.md#fg-16--owned-local-bounded-zero-array-v1).

## FG-16 · Bounded zero-array shape queries

Fresh and exact owned-local bounded arrays admit `Length`, `LongLength`, `Rank`, `GetLength(0)`, `GetLongLength(0)`, `GetLowerBound(0)` and `GetUpperBound(0)` for exact instance `System.Array` members with literal/compile-time constant Int32 axis 0. Extent is 0..256; lowering returns the captured Int32 extent for Length/GetLength and a typed Int64 sign extension for LongLength/GetLongLength, plus rank 1, lower bound 0, and upper bound extent minus 1 (therefore −1 for an empty array). Fresh-array queries lower the dimension expression once per query; local queries reuse the CFG-captured extent SSA. Element reads still require positive proven minimum length. Exact type, same-owner, symbol, no-alias, no-escape and no-write constraints remain in force; nonzero or dynamic axes and casts that break the exact receiver are rejected.

SourceReviewed, Release CLI BuildConfirmed. Внешнее исполнение NotRun. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Linear gate](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs) · [Lowerer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Zero-length shape](../../TEST_TODO.md#fg-16--zero-length-array-shape) · [Int64 shape](../../TEST_TODO.md#fg-16--int64-bounded-array-shape).

## FG-16 · Constant empty array shape

Fresh and exact owned-local `new int[0]` allocations (including an empty initializer with an exact constant Int32 zero extent) now use the same scalar shape projection as bounded dynamic arrays. A compile-time Int32 dimension is admitted by this path only when it is zero; nonzero constant tables retain their previous path. The CFG captures the zero extent without materializing memory. Length and LongLength are zero, Rank is one, lower bound is zero, and upper bound is minus one. Element reads still require a positive minimum and therefore refuse for an empty array. Ownership and escape checks remain in force.

SourceReviewed. Acceptance and external execution NotRun. Runtime allocation and the general allocator remain open. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Очередь](../../TEST_TODO.md#fg-16--constant-empty-array-shape).

## FG-16 · Framework empty array shape

Scalar behavioral lowering projects direct shape queries on exact `System.Array.Empty<T>()` calls when T is a supported scalar. Length and LongLength are zero, Rank is one, and the axis-0 dimension queries yield zero except for the upper bound, which is minus one. The resolver checks the framework method and matching SZ array type. The source closure removes the call only when it is the immediate receiver of a supported shape query. Stored or escaping arrays, element reads, unsupported types and other axes remain outside this profile. Structured helper planning may still refuse expressions containing property queries.

SourceReviewed. Acceptance and external execution NotRun. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Lowerer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Очередь](../../TEST_TODO.md#fg-16--framework-empty-array-shape).

## FG-16 · Framework empty array structured helpers

The structured scalar helper planner treats a proven direct `System.Array.Empty<T>()` shape query as total when planning branches and returns. `OwnedScalarExpressions.Total` skips only the exact query subtree after the shared resolver proves the framework method, scalar element type and supported constant axis. Other expressions retain their existing effect and fault checks. Stored arrays, element reads, escaping values and unsupported queries remain outside the profile. The normal scalar lowering emits the same typed shape constants.

SourceReviewed. Acceptance and external execution NotRun. [Planner](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs) · [Очередь](../../TEST_TODO.md#fg-16--framework-empty-array-structured-helpers).

## FG-16 · Constant zero initialized array

Fresh and exact owned-local SZ arrays with a constant Int32 extent from 1 through 256 and no initializer use the bounded zero-array projection. Shape queries use the extent and proven in-bounds element reads produce typed zero. The local binding retains exact symbol identity and the captured extent. Aliases, escape, writes and ref/out remain rejected. Nonempty explicit initializers retain the previous constant-table path. No physical memory is materialized.

SourceReviewed. Acceptance and external execution NotRun. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Очередь](../../TEST_TODO.md#fg-16--constant-zero-initialized-array).

## FG-16 · Initialized SZ table Int64 shape

Fresh and exact owned-local nonempty rank-1 SZ constant tables admit `LongLength` and `GetLongLength(0)` on the exact built-in `System.Array` receiver. The existing table validator checks the constant initializer and bounded shape. The scalar consumer emits the length as Int64 and preserves the original initializer values for element lookups. Local ownership checks still reject aliases, escape, writes and ref/out. Jagged arrays, other axes and receiver-breaking casts are outside this Int64 profile.

SourceReviewed. Acceptance and external execution NotRun. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs) · [Ownership](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.Shape.cs) · [Очередь](../../TEST_TODO.md#fg-16--initialized-sz-table-int64-shape).

## FG-16 · Initialized rectangular Int64 shape

Fresh and exact owned-local rectangular constant tables of rank 2 through 4 admit built-in `System.Array.LongLength` and `GetLongLength(axis)`. The existing shape validator proves every dimension and constant initializer, with at most 256 elements in total. `GetLongLength` requires an explicit constant Int32 axis in `0..rank-1`. The scalar consumer emits the total or selected dimension as Int64. Exact local ownership and no-alias, no-escape, no-write checks remain in force. Jagged arrays, dynamic or invalid axes and receiver-breaking casts remain outside this profile.

SourceReviewed. Acceptance and external execution NotRun. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs) · [Ownership](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.Shape.cs) · [Очередь](../../TEST_TODO.md#fg-16--initialized-rectangular-int64-shape).

## FG-15 · Direct static local helper

The scalar behavioral profile admits direct calls to a static local function declared in the top-level block of the same ordinary method. The resolver binds the exact same-tree symbol and lexical owner, with one source declaration and supported scalar by-value arguments and result. The owned closure rejects recursion, nested local owners, escapes and captures. Existing helper substitution evaluates arguments in source order and binds them by ordinal. Immediate static delegate support remains available.

The ordinary `csharp-hls produce` path and independent `pipeline qualified-candidate` consumer use the same source-owned closure. No credentials or external capture are required for source admission. Project graph and general delegate dispatch remain outside this profile.

SourceReviewed, Release CLI BuildConfirmed. Acceptance and external execution NotRun. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/ImmediateStaticDelegate.cs) · [Queue](../../TEST_TODO.md#fg-15--direct-static-local-helper).
FG-15. Прямые вызовы между статическими локальными функциями одного верхнего блока используют точный символ и достижимый ациклический граф (32 метода, 16384 операции). Циклы, захваты, escape и вложенная локальная область получают отказ. Штатные produce и независимый closure используют общий resolver. SourceReviewed, acceptance NotRun. [Очередь](../../TEST_TODO.md#fg-15--static-local-sibling-graph).

## FG-15 · Static local sibling graph

A top-level static local helper may directly call another top-level static local helper of the same ordinary method. The resolver requires exact symbols and the same lexical owner and source tree. The owned declaration check follows reachable local targets, rejects cycles and escaping method groups, and bounds the graph to 32 methods and 16,384 operations. Existing immediate delegate and ordinary helper paths remain available. Scalar argument substitution preserves source evaluation order and binds by ordinal.

The ordinary `csharp-hls produce` and independent `pipeline qualified-candidate` consumers share this source-owned profile. SourceReviewed, Release CLI BuildConfirmed (2,195 warnings, 0 errors). Acceptance and external execution NotRun. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/ImmediateStaticDelegate.cs) · [Queue](../../TEST_TODO.md#fg-15--static-local-sibling-graph).
