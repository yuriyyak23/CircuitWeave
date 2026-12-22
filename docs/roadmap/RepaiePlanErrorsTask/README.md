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
