# 06 · Семантика и BIR

## SEM1/SEM2 · приёмка после ADR-0031

Изменения профиля не должны менять BIR. Сравнить путь формирования snapshot и ключей до lowering с [матрицей инвалидации](../../adr/ADR-0031-optional-qualification.md). В MemoryBoundaryCheckpointCodec и MemoryBirPersistence проверять version, symbol, source и ordered metadata до materialization. Производственный архив должен включать исходную попытку, ожидаемый canonical graph и пределы. Повторить для alias/effects и разных ветвей CFG. Синтетические v2/v3 относятся к указанным в QA ревизиям. Независимая аттестация исполнения вынесена, функциональная матрица ниже сохраняется.

<a id="sem1"></a>
<a id="sem2"></a>
Вход, архив и replay связывают snapshot, ordered source/metadata bytes, точный symbol, semantic profile и версию BIR. Проверка обязательна до materialization в MemoryBoundaryCheckpointCodec и MemoryBirPersistence, далее в scheduler, verifier и export. Покрыть alias/effects, memory dependencies, типы/ширины, mixed use, folded и controlled overlap, limits. Приёмка требует production snapshot-bound архива с ожидаемым canonical graph. Исторический synthetic archive не закрывает production replay. Смена evidence identity меняет assessment, изменения inputs/SDK/backend/constraints инвалидируют зависимые стадии по ADR.


## Исторические записи
Хронология, pins и результаты прошлых попыток сохранены в [архивном приложении](archive/phase-history-legacy-20261230.md). Применяй их только к указанным входам. Текущий статус смотри в [CURRENT.md](CURRENT.md) и handoff по тому же ID.
