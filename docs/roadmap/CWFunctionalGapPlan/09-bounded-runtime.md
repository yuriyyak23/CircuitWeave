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

SourceReviewed, Release CLI BuildConfirmed. Runtime и RTL исполнение NotRun. Для сквозного подтверждения нужны закреплённые source request, schedule/target и независимые наблюдения владельца CPU/Host. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/ImmediateStaticDelegate.cs) · [Plan и очередь](../../TEST_TODO.md#fg-15--immediate-static-delegate-v1).

## FG-16 · Fresh bounded zero array v1

Scalar Behavioral допускает чтение `Length` свежесозданного одномерного SZ массива встроенного scalar type, если динамический Int32 размер доказан в диапазоне 1..256. Например, `(new byte[(n & 255) + 1]).Length` превращается в extent expression без heap allocation.

Чтение элемента вроде `(new byte[(n & 255) + 1])[0]` допускается, когда анализ диапазона индекса доказывает `0 <= index < min(length)`. Размер и индекс вычисляются в исходном порядке. Массив полностью zero-initialized, поэтому чтение даёт typed zero. Ref/out, адресуемое или записываемое место, неограниченный размер, отрицательный индекс и недостаточная нижняя граница получают отказ. Lowering выдаёт обычный pure SSA/BIR expression.

Профиль не выделяет runtime heap и не меняет allocator. Runtime allocation, object lifetime, aliasing и exhaustion handling из O11/M17 остаются открытыми. SourceReviewed, Release CLI BuildConfirmed. Runtime/RTL NotRun. [Resolver](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs) · [Lowerer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Очередь](../../TEST_TODO.md#fg-16--fresh-bounded-zero-array-v1).

## FG-16 · Owned local bounded zero array v1

Расширение допускает локальную декларацию одномерного SZ массива встроенного scalar type, если динамический Int32 размер доказан в диапазоне 1..256 и место используется только для `Length` и чтений с индексом, доказанно лежащим в `0..minimumLength-1`. Линейная проекция исходника и CFG вычисляют длину один раз в SSA при декларации; чтение `Length` ссылается на тот же extent, а чтение элемента lowering преобразует в typed zero после lowering индекса. Декларация должна иметь точную идентичность локального символа; aliases, escape, запись, ref/out и reassignment не допускаются.

У массива нет phi: на join привязка сохраняется, только если одна и та же декларация и тот же extent SSA приходят по всем predecessor edges. Локальные массивы, объявленные на части ветвей, не выходят за эту ветвь. Ранее поддержанные compile-time constant tables сохраняют прежний путь. Это pure SSA/BIR профиль с исключённым физическим выделением памяти и без модели CLR OutOfMemoryException. O11/M17, object lifetime и общий allocator остаются открытыми.

SourceReviewed, Release CLI BuildConfirmed (2120 предупреждений, 0 ошибок, ревизия 9655d88 с локальным diff Roslyn). Runtime и RTL NotRun. [CFG](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs) · [Lowerer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) · [Очередь](../../TEST_TODO.md#fg-16--owned-local-bounded-zero-array-v1).
