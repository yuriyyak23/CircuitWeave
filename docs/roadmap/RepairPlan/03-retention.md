# 03 · Удержание, публикация и восстановление

<a id="r1"></a>
## R1 · Retained checkpoint и live lease

`CompilerStageStore.Open/Retain/Collect` и `PersistentHardwareMemoryStages` разделяют локальное кэширование и authority. HB выполняет retained callback под `AuthorityLock` после проверки ownership и адреса. Неопределённая публикация корня сверяется одним bounded readback по исходным generation, ledger digest и полной closure. Повторного Advance нет. Проверки отмены, отсутствия корня и повреждения различают причины отказа. Синхронизация, restart/GC и competing writers остаются предметом G4.

<a id="r2"></a>
## R2 · Публикация resumed result

`ResumeApprovedAsync` → `ReopenCoreAsync` проверяет input identity, retention и живой lease. Core сверяет неизвестный Advance до Release, который сам может продвинуть ledger. Перед выдачей receipt проверяются отмена и срок последней аренды после Release. Подключение к штатной публикации resumed result ждёт X2 и G4. Удержание исходной физической попытки и допуск UI описаны в [U3](05-workspace.md#u3).

Владельцы Core Orchestration/CLI и HB Capture. Активная защищённая цепочка требует [G1–G3](README.md#gates).
