# 07 · Ресурсы, расписание и mapping

## A1–A3 · приёмка после ADR-0031

<a id="a1"></a>
<a id="a2"></a>
<a id="a3"></a>

Core Orchestration и Verification проверяют общий ресурсный календарь scheduler/verifier/materializer, ResourceId, backing pools, alias/effect order, memory dependencies, mixed use, folded и controlled overlap. Проверять положительные и отрицательные случаи для production BIR/snapshot, включая capacity, occupancy, readiness, multi-cycle FU, порты и loop-carried dependencies. Физический план отделён от BIR. Журнал проходов сохраняет identity и pins для publication и Studio.

Для A3 Core Export закрепляет project intent до генерации для production channel-bearing HWIR. [ReadPinned](../../../src/CircuitWeave.HWIR/HwSequentialIntentReader.cs) и [preflight](../../../src/CircuitWeave.HWIR/SequentialIntentPreflight.cs) сверяют clock/reset, mapping и handshake. Graph v2 и bounded sidecar сохраняют artifact IDs, raw SHA, domain-separated HWIR SHA, provenance и scope. Studio reader проверяет привязки до отображения. Отсутствующий intent оставляет protocol unavailable, конфликт отклоняет export.

## Текущая работа

Развитие FU и расписания ведётся в [FG-05/06](../CWFunctionalGapPlan/03-cpu-schedule.md), циклов и banking — в [FG-07/11](../CWFunctionalGapPlan/04-loop-banking.md), каналов — в [FG-08/09](../CWFunctionalGapPlan/05-hierarchy-channels.md). Функциональный mapping сохраняет обязательные ограничения корректности. Независимое подтверждение intent/IP относится к [PQ-13](../QualificationTrustPlan/05-physical.md).

Статус передачи, владельцы и ограничения evidence — в [CURRENT](CURRENT.md) и журналах [Core/HB](handoff-core-hb.md), [Studio](handoff-studio.md).
