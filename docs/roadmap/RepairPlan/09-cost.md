# 09 · Production-стоимость

## COST1/COST2 · приёмка после ADR-0031

<a id="cost1"></a>
<a id="cost2"></a>

Core/HB/Studio начинают COST1 после подтверждения R1/R2 на одинаковом workload. Закрепить input digests, revision, runtime, applied policy, машину и cache state. Исходный correlation UUID проходит до ReplaceProjectPin; сверять UUID и Stopwatch frequency. Записывать wall time, lock wait, read/commit ticks, counts, bytes, отмены и отказы. Вложенные интервалы не суммировать повторно, отсутствующие samples не считать нулём.

До серии согласовать прогрев, повторы и метрики разброса. Хранить raw samples, медиану и хвост с объёмом серии. COST2 меняет одну причину и повторяет тот же cohort с проверкой точных выходов и семантики. Strict overhead измерять отдельно.

## Текущая работа

Владелец измерений предоставляет approved cohort, correlation и raw samples. Без них COST1 остаётся открытым, COST2 зависит от его baseline. Независимая приёмка ведётся в [PQ-20](../QualificationTrustPlan/06-verdict.md). Статус и передачи см. [CURRENT](CURRENT.md), [Core/HB](handoff-core-hb.md) и [Studio](handoff-studio.md).
