# Открытые пункты RepairPlan · Core и HardwareBridge

По [ADR-0031](../../adr/ADR-0031-optional-qualification.md) это функциональная очередь. Все пункты открыты до проверки соответствующей конфигурации. [Индекс и сборки](../RepairPlan/README.md) · [отдельный план PQ](../QualificationTrustPlan/README.md).

1. **H1** · HB фиксирует фактический runtime, права и lease штатного SDK без HC. Подписанный deployment → PQ-03/04. [Задачи](../RepairPlan/01-capture.md)
2. **H2** · HB и Core сверяют SDK, imports, graph и конечные inputs. Неполная инвалидация запрещает reuse. Внешний observer → PQ-09. [Задачи](../RepairPlan/01-capture.md)
3. **H3** · Actual8080 на штатном Roslyn, generated trees, references, точный snapshot и повторяемость. Свидетельство callbacks → PQ-10. [Задачи](../RepairPlan/01-capture.md)
4. **P1/P2** · Согласовать SDK, CLI и reader Studio. Атомарно принять local applied-run без CA с честными статусами. Защищённый G3 → PQ-07/08. [Задачи](../RepairPlan/02-policy.md)
5. **R1/R2** · Retention и возобновление под локальным lease с точными pins, restart, GC и конкурентными writers. Независимые pins → PQ-11. [Задачи](../RepairPlan/03-retention.md)
6. **X1/X2** · Управляемый host, изоляция, остановка и exact retained-stage/v1. Подписанная доставка → PQ-12. [Задачи](../RepairPlan/04-host.md)
7. **U1–U3** · Open/reopen, stale, cancel, one claim и recovery исходной попытки без повторного CAS. Защищённая часть G4 → PQ-20. [Задачи](../RepairPlan/05-workspace.md)
8. **SEM1/SEM2** · CFG, alias/effects, source/metadata и production replay одной версии BIR остаются обязательными. [Задачи](../RepairPlan/06-semantics.md)
9. **A1/A2** · Проверить календарь, lowering, verifier, materializer, mixed use, overlap и пределы. [Задачи](../RepairPlan/07-architecture.md)
10. **A3** · Проверить каналы, спецификацию протокола и mapping по точному HWIR. Независимый intent/IP → PQ-13. [Задачи](../RepairPlan/07-architecture.md)
11. **V1–V3** · Архив и replay, фактический OpenROAD, инженерное сравнение CandidateOnly. Supplier и G5 → PQ-14–17. [Задачи](../RepairPlan/08-variants.md)
12. **COST1/COST2** · После R1/R2 измерить сопоставимую серию, затем оптимизировать. Независимая приёмка серии → PQ-20. [Задачи](../RepairPlan/09-cost.md)

## Очередь следующей разработки

1. **R1 Local store admission.** Implemented и ProductionConnected для ordinary fresh scalar: Actual8080 с GeneratedRegex проходит Host → HG → Core → Local store. Ledger атомарно удерживает capture и lease исходной попытки. Readback проверяет bytes и актуальный head, Host освобождает lease при выходе. Подтверждён и повторный запуск после простоя workspace более часа. Local resume и приёмка гонок остаются открытыми.
2. **U3 mutation-bound CAS.** Ordinary Local CAS теперь подтверждён live-проходом Core/HB → Studio. `LocalPublicationScope` проверил исходный claim, active lease, predecessor, ledger, staged workspace и commit под AuthorityLock, после чего Studio принял тот же six-document bundle. Recovery после lost ACK теперь подтверждена live через `ReconcileLocalPublication` без повторного CAS. Для machine authority подтверждены restart после lost ACK, восстановление после неопределённого Advance, отмена до и после CAS и отказ stale predecessor. GC сохранил активный capture и удалил освобождённый. Remote authority и resumed execution остаются открытыми.
3. **P2 live ExpectedContext и Studio admission.** Закрыт для ordinary Local Standard. Live caller провёл Core CompilePipeline, Local store admission, один CAS, commit delivery и `StudioTrustedPublicationAdapter` reader admission. Capability `circuitweave.csharp-hls-applied-run-capability/v1` опубликована с `WriterReady=true` и `Integrated=true`. ExtendedLocal принят с `Incomplete`, дополнительное наблюдение Native осталось `NotRun`. Отдельный CLI без Host ticket возвращает typed refusal. Resumed execution, Native/Race и строгие PQ-профили остаются открытыми.

Точные попытки, версии, конфигурации и границы подтверждений ведутся в [handoff Core/HB](../RepairPlan/handoff-core-hb.md). [Handoff Studio](../RepairPlan/handoff-studio.md) фиксирует состояние consumer. Наличие внутренних API не закрывает пункты 4–7.

H1–H3 доводятся в той же попытке и с фактическими входами. SEM/A/V могут продвигаться независимо. COST начинается после приёмки retention/resume. Строгая независимая квалификация выполняется отдельно в PQ и не блокирует обычный Local из-за отсутствия CA или HC.

Закрытие каждой группы требует прямого production caller, версии/pins, реального прохождения её контракта и раздельных статусов Implemented, ProductionConnected, CrossProjectIntegrated, BuildConfirmed. Сценарии, Native/Race и тесты остаются NotRun до отдельного выполнения. История вынесена в [архив](../archive/RepairPlan-20261223/RepaiePlanErrorsTask/README.md).




### 2026-12-23 — live queue reconciliation

R1/R2 now includes a production-connected bounded Local store lease renewal in the same Host session as CAS and Studio applied-run/v2 acceptance. U3 now includes live cancellation-after-CAS recovery with `casRepeats=0`. These slices are recorded in RepairPlan handoffs. Remaining open work includes negative resumed-output pin evidence, remote authority, Native/Race and independent qualification profiles.
