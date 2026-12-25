# 09 · Production-стоимость

## COST1/COST2 · приёмка после ADR-0031

CW-RP-17. После local R1/R2 закрепить cohort по input digests, revision, runtime, applied policy, машине и режиму cache. Studio передаёт исходный Origin UUID до HB ReplaceProjectPin. Сверять UUID и Stopwatch frequency. Разнести total wall time, ожидание блокировки, чтение и commit. Не суммировать вложенные интервалы повторно. Пропущенный sample считать отсутствующим. Записывать количество операций, bytes, отмены и отказы отдельно.

До COST1 согласовать число прогревов, повторов и метрики разброса. Хранить raw samples, медиану и хвост распределения с объёмом серии. Для COST2 менять одну причину, повторять тот же workload, сравнивать корректность выходов и стоимость. Strict overhead измерять отдельно. Независимая приёмка серии → [PQ-20](../QualificationTrustPlan/06-verdict.md). Далее исходные измерительные границы.

<a id="cost1"></a>
<a id="cost2"></a>
Начать после R1/R2. Cohort использует одинаковые inputs, runtime, policy, машину и cache state. Исходный correlation UUID проходит до ReplaceProjectPin. Снимать wall time, lock wait, read/commit ticks, frequency, counts/bytes и исход. Заранее определить прогрев, повторы и разброс. Отсутствующий sample оставлять отсутствующим. COST2 меняет одну причину и повторяет серию. Strict overhead измерять отдельно.

## Актуальность и оставшаяся работа

Действующая очередь и межпроектные зависимости: [CURRENT.md](CURRENT.md). Верхние разделы этого документа сохраняют acceptance contract; формулировки исходного предложения не означают, что перечисленная реализация всё ещё отсутствует. Статус устанавливается по CURRENT и свежим handoff.

Полная прежняя хронология, исходные ID/заголовки, точные pins и runtime evidence сохранены в [архиве](../archive/RepairPlan-refresh-20261224/RepairPlan/09-cost.md) и [индексе](../archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md). Исторические результаты действуют только для своих входов; не переносятся на новый runtime.
