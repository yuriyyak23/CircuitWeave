# 09 · Production-стоимость

<a id="cost1"></a>
## COST1 · Сопоставимые измерения

`HardwareSemanticGraph.PrepareAsync` измеряет composition и ожидание. `CompilerStageStore` измеряет open/retain/collect и чтение. HB измеряет ledger read/commit и lock wait/hold. Cancellation учитывает ожидание перед повторной выдачей composition.

Studio `RetainObserved` и `ReplaceObserved` передают `CommitObserved` длительность, тип операции, request SHA, исход и подтверждённые generation/ledger digest. `CSharpHlsBuildCoordinator` сохраняет измерение вместе с подтверждённым `ObservedPin`, только если совпали capture SHA, request SHA и ожидаемый тип операции. `HardwareSourceExportDialog` требует тот же pin и revision (generation/ledger) перед показом подтверждённого commit. Телеметрия не разрешает публикацию и не отменяет durable commit при несовпадении. Отдельные pins проекта и фактически применённая policy в измерение не входят. Защищённое исполнение — `NotRun`.

Measured baseline открыт и зависит от R1/R2. Владельцы Core, HB и Studio должны согласовать correlation ID для повторяемой операции с одинаковыми request/project identity, pins и фактически применённой policy. Счётчики latest/cumulative не заменяют измеренную серию. Нужен также выбранный cost center. Baseline и выбор cost center остаются `NotRun`.

<a id="cost2"></a>
## COST2 · Оптимизация

Оптимизация зависит от измеренного COST1 baseline. Сравнение использует ту же операцию, входы, pins и applied policy, сохраняя retention, isolation, provenance и cancellation. Пока baseline отсутствует, COST2 остаётся `Blocked`.
