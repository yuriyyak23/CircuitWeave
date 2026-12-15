# Поддержанные механизмы и границы
| Механизм | Код подключён | Дальнейшая граница |
|---|---|---|
| Scalar/state SSA | Да | Полный receiver identity и alias |
| Mixed-width registers | Да | Более широкие state profiles |
| Nested paths и accessors | Ограниченный production lowering | Дополнительные объекты, dispatch, произвольные accessors |
| Scalar return + state | v3 | Несколько return paths и fresh real-method evidence |
| ROM | Materializer, interpreter, event projector | Более общий immutable static storage proof |
| Bounded RAM | Source-derived bounded profile | General Memory SSA и memory scheduling |
| Fixed pipeline | Multi-stage materialization | Автоматическое scheduling общего effect graph |
| Isolated RTL | Существующий dispatch | Explicit Prototype receipt activation |
| Publication/Catalog | Candidate artifacts и index | Общий receipt и consumer admission |

Наличие кода не задаёт Passed или IndependentlyVerified. Значения статусов определены в [TODO](../../TODO.md). Исторические результаты отдельных semantic fixtures исключены из текущей очереди.
