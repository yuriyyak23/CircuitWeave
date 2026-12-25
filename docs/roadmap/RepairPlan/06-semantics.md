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

## SEM1/SEM2 · semantic request pin v2 · pre-change · 2026-12-25

Editor sem_current. Core HEAD 6313e59d8be88631ef40a9c2087cefa4f1a8423d. Target src/CircuitWeave.Orchestration/SemanticCheckpointCodec.cs is clean; concurrent documentation edits belong to other owners. HardwareSourceRequest contains ordered SourcePaths, OwnedBodyReferences, MetadataOnlyReferences, RootSelectors, Toolchain, SourceInputsDigest and RetainBehavioralBoundary. The current request hash omits the last flag, which controls frontend behavior.

Bind every field using semantic-request/v2 at Encode and Decode. Keep semantic-checkpoint/v1 layout, 64 MiB cap, existing source reprojection, caller and flags. Old v1 request hashes cannot establish the omitted flag and will be refused. Migrate by fresh source admission and a new checkpoint. Rollback requires the previous reader and its original artifact set, with no reinterpretation of v2 hashes. Build and runtime remain pending.

## SEM1/SEM2 · semantic request pin v2 · BuildConfirmed · 2026-12-25

Request hash now binds RetainBehavioralBoundary alongside every existing HardwareSourceRequest field. The outer schema remains semantic-checkpoint/v1. Every existing payload with a semantic-request/v1 digest is refused, including requests with RetainBehavioralBoundary=false. There is no fallback acceptance. Migration requires fresh source admission and a new checkpoint. Rollback requires the compatible previous reader and its original artifact set.

Core CLI Release --no-restore, SDK 11.0.101, no explicit RID, default EnableBridgeHwirCompat=false, exit 0, 0 errors, 5943 warnings. Core HEAD before change was 6313e59d8be88631ef40a9c2087cefa4f1a8423d and after build c32cf27e0be5df39c731176526775daa924044d2. The exact HEAD transition during the build was not sampled. [Inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/repair-sem-request-v2/inventory.json>) records source, assets, DLL and log hashes. Runtime and independent equivalence remain NotRun.

## SEM1/SEM2 · bounded checkpoint encoding · pre-change · 2026-12-25

Editor sem_current. Core HEAD c32cf27e0be5df39c731176526775daa924044d2. Target src/CircuitWeave.Orchestration/SemanticCheckpointCodec.cs has local request/v2 changes from the preceding entry. Encode currently serializes the complete output before checking the 64 MiB bound. Use a bounded output stream to reject writes exceeding that existing limit before growing the output buffer. Apply the same bound to canonical reserialization during Decode. Preserve JSON options, byte format, schema, request pins and callers. Serializer internal buffers and the pre-existing in-memory graph are outside the output-stream bound. Build and runtime remain pending.
