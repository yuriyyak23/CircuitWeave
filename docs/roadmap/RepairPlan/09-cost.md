# 09 · Production-стоимость

<a id="cost1"></a>
## COST1 · Сопоставимые измерения

`HardwareSemanticGraph.PrepareAsync` измеряет composition и ожидание, `CompilerStageStore` — open/retain/collect и чтение, HB — ledger read/commit и lock wait/hold. Метрики отмены учитывают ожидание перед повторной выдачей composition.

Studio `RetainObserved` и `ReplaceObserved` вызывают `CommitObserved`, который записывает длительность, тип операции, request SHA, исход и подтверждённые generation и ledger digest. Измерение передаётся с lease в `CSharpHlsBuildCoordinator` и `HardwareSourceExportDialog`. UI показывает тип и длительность при подтверждённом commit, доставленном lease и совпадении generation и ledger digest. Сборка без bridge flags подтверждает UIv2 и общую модель. Условное тело провайдера под HB SDK сверено статически. Защищённое исполнение остаётся `NotRun`.

Для baseline нужен повторяемый production-вызов на подтверждённых R1/R2, correlation ID, одинаковые request/project identity, pins и фактически применённая policy. Latest/cumulative counters не являются серией измерений. Владельцы Core, HB и Studio согласуют корреляцию на границе выбранной операции. COST1 остаётся `Blocked` для сквозного baseline до поставки этих входов.

Core/HB ожидают подтверждение R1/R2 и сопоставимую серию по одной операции с общими pins и applied policy. CLI Release net11.0 без bridge flags, `--no-restore`, SDK 11.0.101 подтвердил локальную сборку с 5911 предупреждениями и 0 ошибок. Измеренный baseline и выбор cost center остаются открытыми.

<a id="cost2"></a>
## COST2 · Оптимизация

Выбрать cost center после measured baseline. Изменение проверять на той же операции, входах, pins и policy, с сохранением retention, isolation, provenance и cancellation. До сравнимого baseline COST2 — `Blocked`.
