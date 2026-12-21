# RepairPlan handoff · Studio

Владелец передачи — Studio. Ответы поставщика ведутся в [журнале Core/HB](handoff-core-hb.md). Срез Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. Текущие HEAD и конфигурации сборок закреплены в [индексе](README.md#build).

<a id="studio-recheck"></a>
<a id="h3-x2-v4"></a>
## H3/X1/X2 · reopened-stage/v1

Диагностический writer Core/HB `execution-evidence/v4` подключён после reader. HC собран и выдаёт локальный unsigned witness. Раздел ExecutionV2 создан, для защищённого запуска нужны утверждённые политика и комплект G1, независимый G2 для unchanged Actual8080, живая workspace authority и lease R1, launcher/issuer/IPC/containment и живой receipt G3. [Текущий статус поставщика](handoff-core-hb.md).

Studio `ReaderReady` для исторического `reopened-stage/v1`. `HardwareSourceExportDialog.InspectCoreRecordAsync` → `CSharpHlsReopenedStage.Inspect`, capability проверяется в `AttachReopenedCatalog`. Защищённый `ResumeApprovedAsync` требует `BRIDGE_PROTECTED_DEPLOYMENT_V1`. Live X2/U2/R2 остаётся `Blocked` до поставки входов.

<a id="p2-v1"></a>
## P2 · applied-run/v1

`CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV1` проверяет envelope `circuitweave.csharp-hls-applied-run/v1` до 64 КиБ и глубины JSON 8 с независимо переданными digest, pins и парой session/result. До получения входов P1 штатный `CSharpHlsBuildCoordinator` вызывает `RequireAvailableRoute`, сохраняя `LegacyStrict` при отсутствующем явном режиме. Для явного запроса `RunPolicyPresentation.RefusalDetails` отображает typed refusal. После передачи P1 Studio сверяет формат и pins с тем же ID и версией перед подключением reader.

Для подключения Core Policy/Publishing должен выдать atomic applied-run, authority receipt изоляции и независимые pins. Engineering требует live lock, Qualification — независимое решение. [Фаза P1/P2](02-policy.md).

<a id="u3-g4"></a>
## U1–U3/G4 · Graph v2 и pipe-v3/v7/v9

`StudioWorkspaceLoader.OpenCoreAsync` и `StudioRoot.TryAccept` проверяют pinned HWIR, workspace identity и last-good. Для U3 Studio `ReaderReady` по статической сверке. UIv2 читает профиль v7, RAM catalog — receipts v5–v9.

Сверен прямой путь `CSharpHlsProduceCommand` → `BoundedProcessRunner` → `CSharpHlsProducerHost` → UIv2 admission и `CSharpHlsRamCatalog` при reopen. Pipe-v3 принимает резервный stderr receipt только после подтверждённого commit, при отсутствии private receipt entries и при совпадении разрешённого attempt, request/challenge, пустом stdout и exit 2. Общий предел 512 КиБ включает READY, тег, MAC и payload. При сорванном rename и подтверждённом pending Core сообщает delivery failure. Штатный отказ сохраняет last-good и исходный контекст `CommitUnknown`; повторного CAS нет.

G4 `Partial`. Core Publishing и HB предоставляют approved DLL/SHA, runtime/launcher pins, живую authority и lease исходной попытки. Совместной приёмки ждут open/recovery, cancellation, stale, конфликт и потеря receipt, competing writers, restart/GC. Для resumed маршрута требуются U2/R2 и применимая P2.

<a id="a3-export"></a>
## SEM2/A3 · BIR и hierarchy export

`InspectRamBir` проверяет snapshot binding. Действующий `HwirStudioHierarchyProjection.ProjectGraph` выдаёт Graph v2. `StudioHierarchyValidator.Validate` сверяет exact occurrence paths, соединения, типы, объявленные clock/reset, сигналы valid/ready и ширину с закреплённым canonical HWIR. Проверка подключена через `StudioWorkspaceLoader.OpenCoreAsync` и `CSharpHlsProducerHost`. Согласованные лимиты Graph v2 — 4096 occurrences, 65 536 строк bindings/channels суммарно, глубина 128 и 1024 байта на segment. Для внешнего экземпляра текущий контракт выдаёт `ExternalContractUnavailable`.

Расширенный consumer `Blocked`. Владелец Core Architecture/Export должен передать идентификатор версии, точную схему, лимиты и правила отказа, digest закреплённого HWIR/intent и export, однозначную привязку cross-instance physical mapping и clock/reset к `InstancePathId`, явный protocol по `ModuleId/ChannelNodeId` с развёрткой по occurrence. Владелец поставки IP должен дать независимо закреплённые identity/digests и authority для provenance. Независимые свидетельства поведения при stall остаются отдельным входом. После согласования Studio подключает bounded reader с чтением Graph v1/v2 до активации writer.

<a id="v1-v3-verdict"></a>
## V1–V3 · comparison/v1 и evidence

Штатный путь Studio `CSharpHlsProducerHost` → `StudioRamSearchPrefixV1.Read` и `SavedRamVariants.RevalidateAsync` сохраняет проверенный bounded prefix и replay identity. `StudioRamVariantComparisonReaderV1` допускает `CandidateOnly`/`Partial` с `TargetMeasurements=EvidenceUnavailable`, `RamCatalogPage` отображает этот статус и structural comparison. Независимые correctness и physical verdict в UIv2 остаются закрытыми.

Studio `ReaderReady` для bounded comparison. Независимый verdict `Blocked` до exact replay V1, утверждённой EDA-поставки V2, A2, защищённого U3, применимой P2 и независимого решения G5 по тем же реализациям. [Условия V1–V3](08-variants.md).

<a id="cost1-baseline"></a>
## COST1 · Измерение Retain/Replace

`RetainObserved`/`ReplaceObserved` → `CommitObserved` → `StudioBridgeCommitMeasurement` → `CSharpHlsBuildCoordinator.PendingCommitMeasurement` → `HardwareSourceExportDialog` остаётся локальной цепочкой измерения. UI показывает операцию и длительность при подтверждённом commit, доставленном lease и совпадении generation/ledger. После передачи входов COST1 подключается к общей корреляции. COST2 ждёт measured baseline.

Baseline `Blocked`. Core/HB/Studio должны согласовать correlation ID общей production-операции после R1/R2 с одинаковыми входами, pins и applied policy. [Условия измерения](09-cost.md).

Native/Race `NotRun`. Запросы на приёмку ведутся в [TEST_TODO](../../TEST_TODO.md).
