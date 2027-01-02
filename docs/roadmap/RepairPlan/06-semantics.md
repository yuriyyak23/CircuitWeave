# 06 · Семантика и BIR

## SEM1/SEM2 · приёмка после ADR-0031

<a id="sem1"></a>
<a id="sem2"></a>

Core Semantic и Verification связывают source snapshot, точный symbol, ordered source/metadata bytes, semantic profile и версию BIR с исходной попыткой. MemoryBoundaryCheckpointCodec и MemoryBirPersistence проверяют эти данные до materialization. Scheduler, verifier и export сохраняют identity и порядок эффектов.

Приёмка требует независимого canonical expected graph и сравнения BIR/interpreter/HWIR/RTL по значениям, состоянию, памяти, типам, spans и порядку эффектов. Проверить alias, ветвления, memory dependencies, mixed use и пределы. Изменённые inputs, SDK, backend и constraints инвалидируют зависимые стадии по [ADR-0031](../../adr/ADR-0031-optional-qualification.md). Reader-only и synthetic evidence не подтверждают production replay.

## Текущая работа

- [SEM1/SEM2 independent vectors](../CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md) содержит предложенные pins и ожидаемые наблюдения Actual8080. CPU/sample owner подтверждает исходные входы; Host предоставляет custody той же попытки. Положительное совпадение и отрицательные мутации требуют фактической проверки.
- Развитие typed storage, effects, CFG и вызовов ведётся в [FG-03/04](../CWFunctionalGapPlan/02-control-memory.md) и [FG-15/16](../CWFunctionalGapPlan/09-bounded-runtime.md). Ограничения числовой семантики — [FG-10](../CWFunctionalGapPlan/06-numerics.md).
- Независимая квалификация ведётся отдельно в [PQ](../QualificationTrustPlan/README.md). Статус и недостающие входы см. [CURRENT](CURRENT.md), [Core/HB](handoff-core-hb.md) и [Studio](handoff-studio.md).
