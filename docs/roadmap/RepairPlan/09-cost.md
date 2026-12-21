# 09 · Production-стоимость

<a id="cost1"></a>
## COST1 · Сопоставимые измерения

`HardwareSemanticGraph.PrepareAsync` измеряет composition и ожидание, `CompilerStageStore` — open/retain/collect и чтение, HB — ledger read/commit и lock wait/hold. Studio `CommitObserved` измеряет исход конкретного вызова и показывает длительность при совпадении generation и ledger digest. Метрики отмены учитывают ожидание перед повторной выдачей composition.

Для baseline нужен повторяемый production-вызов на подтверждённых R1/R2, correlation ID, одинаковые request/project identity, pins и фактически применённая policy. Latest/cumulative counters не являются серией измерений. Владельцы Core, HB и Studio согласуют корреляцию на границе выбранной операции.

<a id="cost2"></a>
## COST2 · Оптимизация

Выбрать cost center после measured baseline. Изменение проверять на той же операции, входах, pins и policy, с сохранением retention, isolation, provenance и cancellation. До сравнимого baseline COST2 — `Blocked`.
