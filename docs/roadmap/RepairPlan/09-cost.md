# 09 · Production-стоимость

## COST1/COST2 · приёмка после ADR-0031

CW-RP-17. После local R1/R2 закрепить cohort по input digests, revision, runtime, applied policy, машине и режиму cache. Studio передаёт исходный Origin UUID до HB ReplaceProjectPin. Сверять UUID и Stopwatch frequency. Разнести total wall time, ожидание блокировки, чтение и commit. Не суммировать вложенные интервалы повторно. Пропущенный sample считать отсутствующим. Записывать количество операций, bytes, отмены и отказы отдельно.

До COST1 согласовать число прогревов, повторов и метрики разброса. Хранить raw samples, медиану и хвост распределения с объёмом серии. Для COST2 менять одну причину, повторять тот же workload, сравнивать корректность выходов и стоимость. Strict overhead измерять отдельно. Независимая приёмка серии → [PQ-20](../QualificationTrustPlan/06-verdict.md). Далее исходные измерительные границы.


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

### 2026-12-22 · COST1 · первая сопоставимая серия · Proposed

После R1/R2 выбрать один уже закреплённый project и exact capture. Один начальный Retain подготавливает рабочее состояние. Измеряемая операция — повторный Replace того же capture в прогретой Studio/HB сессии, с живой арендой и переданным reviewed pin. В этой серии ожидается `LedgerAdvanced=false` на границе замены project pin. `BindObservedGraph` до начала замены получает аренду и может продвинуть ledger. Первый Retain, реальная смена capture, cold start и восстановление после потери подтверждения относятся к отдельным сериям.

Перед серией зафиксировать approved Core/HB DLL/SHA и runtime lock, Studio revision, project/snapshot/capture/compiler graph, request SHA, selection, exact retained-stage/BIR и policy применённого режима. Если применяется штатный LegacyStrict, указать его в записи. Для явного режима взять подтверждённый applied receipt той же попытки. Параметры рабочей станции, режим кэша, число прогревов и число запланированных повторов зафиксировать до запуска. План серии — 3 разогрева и 20 измеряемых вызовов с последовательной выдачей и завершением аренды. Сохранить каждый исход из этих 20 и указать число строк, вошедших в итог.

| Поле | Источник и граница |
|---|---|
| Correlation ID | `StudioBridgeCommitOrigin.CorrelationId` из measurement на lease исходного вызова. Для допуска сверяется весь Origin и подтверждённая project revision. |
| Reviewed, pre-CAS и confirmed revisions | `Origin.ReviewedPin`, `PreCommitGeneration`/`PreCommitLedgerSha256` и `ConfirmedPin`. PreCommit фиксирует exact authenticated revision после acquire, переданную в `ReplaceProjectPin`. |
| Время до подтверждения | `ConfirmedLedgerElapsed` от входа в CommitObserved до подтверждения ledger. Оно включает проверку слота, bind/acquire и возможный readback. `Task.Run` и получение deployment lease выполняются до CommitObserved. |
| Полное время и доставка | `Elapsed` и `LeaseDelivered`; разница `Elapsed - ConfirmedLedgerElapsed` измеряет оставшуюся часть вызова до возврата, включая передачу lease. Допуск UI учитывать отдельно. |
| Разбивка ожидания и IO | Слот Studio занят или захватывается сразу: конкурирующий вызов получает Busy. Для HB lock wait/hold и ledger read/commit нужны per-attempt данные. HB `CoreHlsLedgerMeasurementsV1.Snapshot()` и cumulative counters годятся только для диагностики процесса. |

Для основной серии принять только строки с matching origin, прямым подтверждением (`ConfirmedByReconciliation=false`), доставкой lease и idempotent проектным pin. Отмену, stale, `CommitUnknown`, подтверждение через readback, смену pin и потерю доставки сохранить отдельно с причинами. Для принятых строк сохранить исходные ticks или TimeSpan и показать миллисекунды, число измерений, медиану и диапазон для каждой измеренной границы. Изменение generation между входом и acquire сохраняется как часть исходной попытки. COST2 ждёт завершённую сопоставимую серию и выбор измеренного узкого места.

2026-12-22 · HB добавил локальный измерительный overload `ReplaceProjectPin` с correlation UUID. Он возвращает длительности authority lock acquisition/hold, count/bytes/ticks Ledger/Prepared reads и count/prepared bytes/ticks commits для одного синхронного вызова. Существующий overload и процессные счётчики сохранены. Метрики начинаются внутри CaptureWorkspace, после gate и проверки replacement; граница commit включает подготовку, authority acknowledgement и установку ledger. H Release net11.0 SDK 11.0.101 `--no-restore`, 0 предупреждений и 0 ошибок. Studio ждёт approved SDK и согласованный reader этой модели. Baseline после R1/R2, Native/Race и tests NotRun.

Для проверки Studio consumer на одобренной DLL используется S Release net11.0 `--no-restore -p:TargetFramework=net11.0 -p:BridgeProjectPinMeasurementsV1=true -p:BridgeCaptureAssembly=<approved-absolute-DLL> -p:BridgeCaptureAssemblySha256=<independent-SHA256>` после проверки транзитивных ссылок/assets. Прежняя конфигурация S сохраняет прежний вызов и пустое HB измерение. Для сопоставимой серии использовать только per-attempt данные, присоединённые по исходному UUID и входной ревизии. Отличать отсутствие HB sample от измеренного нулевого числа commits.

Studio reader добавляет nullable `ProjectPinMeasurement` к существующему `StudioBridgeCommitMeasurement`. При включённом opt-in и непустом Origin UUID слот выполняет один измеряемый SDK вызов. HB sample прикладывается только после сверки UUID, вместе с исходными pre-CAS полями; StopwatchFrequency сохраняется для перевода ticks в время. В finally доступные частичные данные попадают в diagnostic measurement исходного отказа. Latest остаётся диагностикой процесса. Без включённого свойства или UUID используется прежний SDK overload.
