# Поддержанные механизмы и границы
| Механизм | Код подключён | Дальнейшая граница |
|---|---|---|
| Scalar/state SSA | Да | [PairStep](../../current/PACKED-INTEROP-2026-12-16.md) различает одноимённые поля двух struct по полному пути. Для нескольких параметров `static void` helper подтверждён один и тот же class receiver path, включая local alias и запись через один параметр, читаемую через другой; независимые объекты в этом маршруте не поддержаны |
| Mixed-width registers | Да | Более широкие state profiles |
| Nested paths и accessors | Ограниченный production lowering; `PackedHelperAliasChecks` прошёл in-process .NET 11 до auto layout и validated clocked HWIR | Независимые объекты, dispatch, произвольные accessors |
| Scalar return + state | v3 | Несколько return paths и fresh real-method evidence |
| ROM | Materializer, interpreter, event projector | Более общий immutable static storage proof |
| Bounded RAM | Source-derived bounded profile | General Memory SSA и memory scheduling |
| Fixed pipeline | Multi-stage materialization | Автоматическое scheduling общего effect graph |
| Isolated RTL | Существующий dispatch | Explicit Prototype receipt activation |
| Publication/Catalog | Candidate artifacts и index | Общий receipt и consumer admission |

Наличие кода не задаёт Passed или IndependentlyVerified. Значения статусов определены в [TODO](../../TODO.md). Исторические результаты отдельных semantic fixtures исключены из текущей очереди.
