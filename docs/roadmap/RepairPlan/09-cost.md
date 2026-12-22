# 09 · Production-стоимость

<a id="cost1"></a>
## COST1 · Сопоставимые измерения

[Очередь, пункт 12](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Смешение cold/warm, повторов и неподтверждённых commit искажает baseline.

**Исправление.** После R1/R2 Core/HB и Studio сопоставляют correlation ID, операцию, входы, pins и applied policy. Фиксируют время ожидания, выполнения, IO и исход публикации.

**Критерий закрытия.** Приложить серию по одной операции с числом повторов, единицами, условиями и причинами исключения. Отмены и CommitUnknown учитывать отдельно.

### Текущее состояние COST1

`HardwareSemanticGraph.PrepareAsync` измеряет composition и ожидание. `CompilerStageStore` измеряет open/retain/collect и чтение. HB измеряет ledger read/commit и lock wait/hold. Cancellation учитывает ожидание перед повторной выдачей composition.

Studio создаёт UUID до RetainObserved или ReplaceObserved и передаёт его в ту же HB authority вместе с request, project/capture, reviewed pin и producer/runtime pins. CommitObserved возвращает origin и confirmed pin в измерении. В LeaseObservedProjectAsync Studio сверяет value equality measurement.Origin с точным origin текущего вызова. При несовпадении отбрасывается только измерение, без отказа по durable commit или lease. CSharpHlsBuildCoordinator далее сверяет UUID, project/capture, reviewed pin, confirmed revision, request и тип операции. HardwareSourceExportDialog сверяет текущую revision и доставку lease перед показом длительности. Повторное чтение измерения сохраняет UUID. Телеметрия не даёт полномочий на claim. Selection/stage pins и applied policy требуют согласования с Core/HB. Защищённое исполнение — NotRun.

Measured baseline открыт и зависит от R1/R2. Владельцы Core, HB и Studio должны согласовать correlation ID для повторяемой операции с одинаковыми request/project identity, pins и фактически применённой policy. Счётчики latest/cumulative не заменяют измеренную серию. Нужен также выбранный cost center. Baseline и выбор cost center остаются `NotRun`.

<a id="cost2"></a>
## COST2 · Оптимизация

[Очередь, пункт 12](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Локальное ускорение может перенести затраты в другой этап или изменить результат.

**Исправление.** Владелец операции выбирает измеренное узкое место COST1, повторяет серию с теми же pins входов и policy, сверяет результаты и семантику отказов.

**Критерий закрытия.** Сопоставить затраты этапа и всей операции до и после, разброс и identity результата. При несопоставимых сериях оставить эффект открытым.

### Текущее состояние COST2

Оптимизация зависит от измеренного COST1 baseline. Сравнение использует ту же операцию, входы, pins и applied policy, сохраняя retention, isolation, provenance и cancellation. Пока baseline отсутствует, COST2 остаётся `Blocked`.

### 2026-12-22 · COST1 · Подтверждение ledger

Studio записывает время от начала CommitObserved до подтверждения ledger перед TransferLease. Измерение сохраняет исходный UUID. LedgerAdvanced сравнивает authenticated revision, поданную в ReplaceProjectPin после acquire, с подтверждённой revision. Это позволяет отделить вызов без изменения ledger от принятого перехода. ConfirmedByReconciliation отмечает подтверждение исходной попытки через readback. Существующее полное время вызова и результат lease сохраняются.

BuildConfirmed только для модели ToolProviders без bridge flags. Реализация protected ветки требует утверждённые SDK DLL/SHA. Серию для COST1 ещё нужно провести после R1/R2. COST2 ждёт этой серии. Native/Race NotRun.
