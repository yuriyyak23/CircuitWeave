# 06 · Семантика и BIR

## SEM1/SEM2 · приёмка после ADR-0031

Изменения профиля не должны менять BIR. Сравнить путь формирования snapshot и ключей до lowering с [матрицей инвалидации](../../adr/ADR-0031-optional-qualification.md). В MemoryBoundaryCheckpointCodec и MemoryBirPersistence проверять version, symbol, source и ordered metadata до materialization. Производственный архив должен включать исходную попытку, ожидаемый canonical graph и пределы. Повторить для alias/effects и разных ветвей CFG. Синтетические v2/v3 относятся к указанным в QA ревизиям. Независимая аттестация исполнения вынесена, функциональная матрица ниже сохраняется.

<a id="sem1"></a>
<a id="sem2"></a>
Вход, архив и replay связывают snapshot, ordered source/metadata bytes, точный symbol, semantic profile и версию BIR. Проверка обязательна до materialization в MemoryBoundaryCheckpointCodec и MemoryBirPersistence, далее в scheduler, verifier и export. Покрыть alias/effects, memory dependencies, типы/ширины, mixed use, folded и controlled overlap, limits. Приёмка требует production snapshot-bound архива с ожидаемым canonical graph. Исторический synthetic archive не закрывает production replay. Смена evidence identity меняет assessment, изменения inputs/SDK/backend/constraints инвалидируют зависимые стадии по ADR.

## Актуальность и оставшаяся работа

Действующая очередь и межпроектные зависимости: [CURRENT.md](CURRENT.md). Верхние разделы этого документа сохраняют acceptance contract; формулировки исходного предложения не означают, что перечисленная реализация всё ещё отсутствует. Статус устанавливается по CURRENT и свежим handoff.

Полная прежняя хронология, исходные ID/заголовки, точные pins и runtime evidence сохранены в [архиве](../archive/RepairPlan-refresh-20261224/RepairPlan/06-semantics.md) и [индексе](../archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md). Исторические результаты действуют только для своих входов; не переносятся на новый runtime.
2026-12-25 · SEM replay validates instruction and state-read origins against pinned source spans. Core Release no-restore exit 0. Runtime NotRun. Evidence C:/Users/Yuriy/Desktop/CW-S2/repair-external-editorconfig/inventory.json.
