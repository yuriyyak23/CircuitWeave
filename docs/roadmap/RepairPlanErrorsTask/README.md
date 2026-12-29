# RepairPlanErrorsTask · активные блокеры Core/HB

Это короткий реестр проверяемых блокеров. Полная историческая очередь сохранена в [архиве](../RepairPlan/archive/RepairPlanErrorsTask-legacy-20261230.md). Исторические claims `Implemented`, `ProductionConnected`, `WriterReady` и `Integrated` не применяются к текущим ревизиям без свежего handoff и same-attempt evidence.

## Активные задачи

1. **H1–H3 · Host capture** — HB/Host: approved SDK/bridge DLL и независимый SHA, live ExpectedContext, фактический compiler call и cleanup evidence.
2. **P1/P2 · reader/admission** — Core + Studio + HB: согласовать caller, capability и exact context; consumer остаётся CandidateOnly до Host inputs.
3. **R1/R2 · retention** — HB/Core: same-attempt pins, restart/GC/конкурентные writers и fresh/resumed comparison.
4. **X1/X2 · custody** — HB/Deployment: Host bundle с OwnerId, CustodyId, AttemptId, LeaseId, DeadlineUtc, source/canonical artifacts и digest pins.
5. **U1–U3 · recovery** — Host/Core/Studio: stale/cancel/one-claim/recovery без повторного CAS и с durable ACK.
6. **SEM1/SEM2 · BIR** — Core: CFG, alias/effect order, source/metadata и production replay одной версии BIR.
7. **A1–A3 · architecture/HWIR** — Core/HB: immutable binding, exact profile, authoritative hardwareBindings и independent intent/IP.
8. **V1–V3 · archive/replay** — Core/Deployment: проверяемый архив, replay и отдельные semantic verdicts.
9. **COST1/2** — HB/Deployment: pinned workload, paired cohort, counters и независимая приёмка.

## Текущие границы

Актуальные ревизии: Core `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`, Studio `0376e142a9f7635104bd4014ded0eb942082192e`, HB `c603dabee94d6968bdd13f5d2a788d882c6e8bcf`. CW-S2 не содержит полного Host custody/export bundle. Поэтому `WriterReady`, `Integrated`, runtime, CAS/ACK и qualification не подтверждены; синтетические и boundary-проверки остаются `Synthetic/NotRun` и `CandidateOnly`.

Исторические archive targets и старые hashes не восстанавливать из неполных patch-файлов. Нужен владелец архива и точный inventory source/artifact SHA. Тесты и restore выполняются только отдельным разрешённым пулом; WinUI исключён.

См. [RepairPlan CURRENT](../RepairPlan/CURRENT.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md) и [QualificationTrustPlan](../QualificationTrustPlan/README.md).
