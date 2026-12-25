# 07 · Ресурсы, расписание и mapping

## A1–A3 · приёмка после ADR-0031

CW-RP-14. На production channel-bearing HWIR получить исходный BIR, snapshot и явную ожидаемую спецификацию от проекта. До генерации закрепить digest спецификации в host request. [ReadPinned](../../../src/CircuitWeave.HWIR/HwSequentialIntentReader.cs) и [preflight](../../../src/CircuitWeave.HWIR/SequentialIntentPreflight.cs) проверяют соответствие дизайну. Запретить вывод intent из проверяемого результата. При отсутствии intent оставить protocol unavailable, при противоречии отклонить соответствующий экспорт.

В [PublicationContracts](../../../src/CircuitWeave.Visualization.Publishing/PublicationContracts.cs) проверить семантику WithPinnedChannelIntent. Если она требует независимого источника, выделить typed local binding и общий валидатор без повышения статуса. Сохранить Graph v2 и отдельный bounded sidecar. Передать Studio artifact IDs, SHA исходных байтов, domain-separated HWIR SHA, provenance и scope. Reader проверяет обе привязки и disclosure до отображения protocol. Неизвестный scope скрывает утверждение. Mapping, порты и handshake проверяются функционально. Независимый intent и внешнее IP → [PQ-13](../QualificationTrustPlan/05-physical.md). A1/A2 сохраняют обязательные ограничения корректности.

<a id="a1"></a>
<a id="a2"></a>
<a id="a3"></a>
Приёмка A1/A2 охватывает общий ресурсный календарь scheduler/verifier/materializer, ResourceId, backing pools, alias/effect order, memory dependencies, mixed use, положительные folded/controlled overlap и пределы. Привязать ожидаемый результат к production BIR/snapshot и semantic version.

Для A3 взять production channel-bearing HWIR с BIR/snapshot и project intent. Закрепить raw SHA intent до генерации. ReadPinned и SequentialIntentPreflight сверяют clock/reset, channel mapping и protocol. Сохранить Graph v2 и отдельный bounded sidecar, raw artifact SHA и domain-separated HWIR SHA. Передать Studio IDs, pins и provenance. Отсутствующий intent оставляет protocol unavailable; конфликт отклоняет export. Независимый intent/IP approval относится к PQ-13.

## Актуальность и оставшаяся работа

### A1 · architecture-checkpoint/v1 · проверка записи в batch · до изменения

Core HEAD `c32cf27e0be5df39c731176526775daa924044d2`. Владелец Core/HB. Файлы `ArchitectureCheckpointCodec.cs` и точечный вызов в `HardwareVariantCompiler.cs`. Прямой вызов `BatchEncoding.EncodeArchitecture` возвращает байты по ссылочной идентичности плана. Вложенные `IReadOnlyList` и `IReadOnlyDictionary` не гарантируют неизменность исходных коллекций. Требуется кодировать текущий admitted plan перед записью checkpoint, сохранив схему v1, лимит 48 MiB, pins и отмену. Повторное кодирование увеличит стоимость batch; измерения отсутствуют.

Действующая очередь и межпроектные зависимости: [CURRENT.md](CURRENT.md). Верхние разделы этого документа сохраняют acceptance contract; формулировки исходного предложения не означают, что перечисленная реализация всё ещё отсутствует. Статус устанавливается по CURRENT и свежим handoff.

Полная прежняя хронология, исходные ID/заголовки, точные pins и runtime evidence сохранены в [архиве](../archive/RepairPlan-refresh-20261224/RepairPlan/07-architecture.md) и [индексе](../archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md). Исторические результаты действуют только для своих входов; не переносятся на новый runtime.

## A1–A3 · interim pass journal producer binding · 2026-12-25

The Core change retains an in-process immutable normalized original canonical design snapshot before pass callbacks. The snapshot property is `JsonIgnore` and internal-init only. The existing `cw-int/pass-journal/v1` codec now has `RequireOriginal`, which canonical-roundtrips and checks the retained original digest, plus the existing candidate check and a stable completed-stage message. The currently available supplement remains v1. This is identity binding and candidate validation, not equivalence. Bounds remain the existing codec limits. Runtime execution of this journal publication path is NotRun, as are Studio reader acceptance and publication. See the same-session Core build and inventory in [build-inventory.json](</C:/Users/Yuriy/Desktop/CW-S2/repair-capture-20261225/build-inventory.json>) and the contract diff. Rollback is to leave the existing supplement inactive.

## A1 · architecture-checkpoint/v1 · BuildConfirmed · 2026-12-25

Reopen заново кодирует текущий admitted plan перед сравнением с retained bytes. Batch cache продолжает обслуживать обычную запись и исключён из проверки replay. Возвращается исходный plan, поэтому последующая мутация остаётся вне защиты этой проверки. Схема v1, лимит 48 MiB и cancellation сохранены.

Core CLI Release `--no-restore`, SDK 11.0.101, без RID, `EnableBridgeHwirCompat=false`: exit 0, 0 ошибок, 5403 предупреждения. Build-time HEAD `f6135c1948c24f0b5303e5c3e34f0b6ec7a976ed` с локальными изменениями, HEAD при записи `6313e59d8be88631ef40a9c2087cefa4f1a8423d`. [Inventory](</C:/Users/Yuriy/Desktop/CW-S2/repair-r1-a1-20261225/inventory.json>) содержит source, assets, DLL и log pins. Runtime и независимая equivalence остаются NotRun. Pass-journal publication, Studio acceptance и точная Source→RTL lineage требуют отдельных согласованных inputs и evidence.
