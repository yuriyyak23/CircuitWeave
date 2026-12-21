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

### COST1 · Studio · локальная проверка Retain/Replace v1 · Proposed

Studio 58d3b4f8d4248c0fe8cc3c6a784f262da8901030, Core 5ae486cd1de04d572b48b4533fb0ad7b1f310c66, HB 7dd59759f91dadd612bc9eb8d4ba76345891c1f5. До этапа Studio, Core src и HB HardwareBridge чисты в проверенных областях. В Core изменены TEST_TODO, 02-policy и handoff-core-hb. Studio занимает UIv2/Import/CSharpHlsBuildCoordinator.cs и HardwareSourceExportDialog.cs. LeaseObservedProjectAsync → RetainObservedAsync → OpenCandidateAsync. Сверить один pending lease, approved request SHA-256, Retain/Replace и полный ObservedPin. Схема, лимиты и флаги без изменений. Общий baseline Blocked до R1/R2 и correlation ID Core/HB/Studio.

**ReaderReady · локальный COST1 v1.** Implemented и ProductionConnected в UIv2. RetainObservedAsync связывает pendingCommit с pin выданного lease после сверки capture SHA, approved request SHA и типа операции. OpenCandidateAsync после FinishRetentionAsync сверяет SameRevision (project/snapshot/capture/compiler graph/generation/ledger), commit и доставку. При расхождении UI пропускает длительность, admission независим. Субагент COST1 сверил поставщика и обновил 09-cost.md. Субагент U3 нашёл точки admission, сверка исходного attempt и staging не завершена. Следующий локальный узел — U3, StudioRoot → publication session.

BuildConfirmed на указанных HEAD с двумя локальными правками UIv2, SDK 11.0.101 Release --no-restore без bridge flags. Integration и ToolProviders по 0 предупреждений и ошибок, UIv2 -p:Platform=x64 -r win-x64 154 предупреждения и 0 ошибок. CrossProjectIntegrated для baseline Blocked, EvidenceUnavailable для общей серии и applied policy. COST2 ждёт baseline. Native/Race NotRun, запрос COST1 добавлен в TEST_TODO.md.

### U3 · pipe-v2/v3, UI v7, Host receipt v9 · Proposed

Владелец Studio. Заняты ToolProviders/External/CSharpHlsPublicationSession.cs и CSharpHlsProducerHost.cs. Studio 58d3b4f8d4248c0fe8cc3c6a784f262da8901030 с двумя локальными правками COST1 в UIv2/Import. Core 5ae486cd1de04d572b48b4533fb0ad7b1f310c66 с правками документации. HB 7dd59759f91dadd612bc9eb8d4ba76345891c1f5 с локальной правкой CscLaunchProbe/ScopedExecutionSources.cs. BoundedProcessRunner → callback READY → CSharpHlsPublicationSession → private-file/v2 или pipe-v3 → UIv2. Одно разрешение на исходный ID под замком сессии, с удержанием staging до завершения пути. Схемы и общий лимит pipe-v3 512 КиБ сохранены. Pins request/challenge/attempt, manifest и inventory сохраняются. Protected acceptance ждёт утверждённые DLL/SHA, runtime/launcher pins, live authority/lease и G4 от Core/HB/Studio.

**U3 · ReaderReady.** Implemented и ProductionConnected для consumer. TryAuthorizeClaim однократно закрепляет READY ID за исходным Attempt и резервирует единственный активный claim сессии. Host сверяет ID launcher с разрешённым ID до чтения receipt. Для live профиля успешный результат без READY и запуск без сессии отклоняются. CommitUnknown после разрешения сохраняет исходный staging и ID при подтверждённой остановке процесса. При неподтверждённой остановке stage оставляется на месте по существующему пути. ObserveOnceAsync читает исходный указатель только для диагностики и не даёт admission. Ни один путь сверки не вызывает повторный CAS. Статически прослежены Core CSharpHlsProduceCommand и HB RAM PendingRamSave → ReadOriginalVariant с проверкой исходных handles, записи и authority. Субагент RAM проверил выдачу одноразового дескриптора и актуализировал абзац Host в фазе 05.

BuildConfirmed на HEAD из записи Proposed с двумя изменениями U3 в ToolProviders и двумя ранее существовавшими изменениями COST1 в UIv2. Release SDK 11.0.101, --no-restore без bridge flags. ToolProviders 0 предупреждений и 0 ошибок. UIv2 -p:Platform=x64 -r win-x64 154 предупреждения и 0 ошибок. CrossProjectIntegrated для защищённого U3 остаётся Blocked. HB deployment/Core Publishing/Studio требуются утверждённые DLL/SHA, runtime/launcher pins, U2/R2, live authority/lease, применимая P2 и G4. Protected acceptance EvidenceUnavailable, Native/Race NotRun. Запрос U3 добавлен в TEST_TODO.md. Зависимый узел V3 ждёт защищённый U3.

### V1–V3 · prefix/v1–v2 и exact replay · Proposed

Владелец Studio. Заняты ToolProviders/External/CSharpHlsProducerHost.cs и CSharpHlsRamCatalog.cs, UIv2/Application/StudioRoot.cs и UIv2/Import/HardwareSourceExportDialog.cs, RamArchitecturePresentation.cs. Studio 58d3b4f8d4248c0fe8cc3c6a784f262da8901030 с локальными U3/COST1. Core 2ae4fe88396d0cd45c878df65b3c657d0c5d02c4 и HB 7dd59759f91dadd612bc9eb8d4ba76345891c1f5 с параллельными правками H3/QA. CSharpHlsCompileService → SynthesizeRamAsync → StudioRamSearchPrefixV1.Read → UIv2. RevalidateAsync → ResumeSavedPhysicalAsync / ResumeSavedFoldedAlternativeAsync → ReadSavedPhysicalAsync → HB OpenPhysical или pinned local checkpoints. Лимиты 8 МиБ prefix, 300 секунд exploration, 64 МиБ на manifest. Форматы без изменений. Request, snapshot, intent, BIR, stage/HWIR и поддерживаемые schedule pins сохраняются. V3 остаётся CandidateOnly до G5, ждёт EDA provenance и runtime lock, A2, protected U3 и применимую P2.

**V1 · ReaderReady.** Implemented и ProductionConnected. Ветка interruptedPrefixResponse применяет оставшийся бюджет к InspectRamBir, StudioRamSearchPrefixV1.Read и ReadRamLineageAsync, включая пустой prefix. StudioRoot и HardwareSourceExportDialog показывают проверенные строки через DescribeInterruptedPrefix с Publication/Verification NotRun. Для exact replay ReadSavedPhysicalAsync сравнивает переданный BIR с байтами lineage, полученными по HB OpenPhysical. Folded replay сохраняет pins исходного report, certificate, lowered HWIR и mapping. Профиль v1 без отдельного schedule digest по-прежнему проверяет lineage, v2 сверяет поддерживаемые schedule pins. Субагент сверил prefix и актуализировал V1 в фазе 08.

**V2/V3.** Прямой вызов StudioRoot → OpenRoadWslPhysicalRun.RunRamCandidateAsync сверяет RTL с pinned target subject. Результат локального запуска пригоден для диагностического просмотра. StudioRamVariantComparisonReaderV1 и RamCatalogPage сохраняют структурный CandidateOnly и TargetMeasurements=EvidenceUnavailable. Core OpenBound/Rank доступны как API. Production-потребитель независимого решения G5 в сверенной цепочке отсутствует. CrossProjectIntegrated для G5 Blocked. EDA отвечает за provenance, digest поставки, лицензии, SBOM и утверждённый runtime lock. Владелец G5 отвечает за exact correctness и physical verdict после A2, protected U3 и применимой P2. EvidenceUnavailable для G5. Следующий доступный межпроектный шаг V2 — передача EDA lock с pins поставки.

BuildConfirmed на HEAD из Proposed с локальными V1 поверх U3/COST1. SDK 11.0.101, Release --no-restore без bridge flags. ToolProviders 0 предупреждений и 0 ошибок, UIv2 -p:Platform=x64 -r win-x64 154 предупреждения и 0 ошибок. Исполнение exact replay, Native/Race NotRun. Запрос V1 добавлен в TEST_TODO.md.

### A3 · Graph v2 / canonical HWIR v1 · Proposed

Владелец Studio. Занят Integration/StudioHierarchyValidator.cs. Studio 58d3b4f8d4248c0fe8cc3c6a784f262da8901030 с локальными V1/U3/COST1. Core 2ae4fe88396d0cd45c878df65b3c657d0c5d02c4 и HB 7dd59759f91dadd612bc9eb8d4ba76345891c1f5 с параллельными H3/QA правками. StudioWorkspaceLoader.OpenCoreAsync → StudioHierarchyValidator.Validate → UIv2 workspace. Сверка свойств canonical clock/reset. Лимиты 32 clock domains на модуль, 4096 occurrences и 65536 bindings/channels. Схема и digest pins сохранены. Расширение ждёт Core Architecture/Export и поставщика IP.

**A3 · ReaderReady.** Implemented и ProductionConnected для Graph v2. Core StudioSnapshotPublisher сверяет ProjectGraph. В Studio OpenCoreAsync сверяет manifest и HWIR digest, затем Validate проверяет occurrence paths, fixed bindings, signal types, payload и valid/ready по pinned HWIR. Validate теперь проверяет edge и optional resetName у всех до 32 доменов перед отображением, а у register reset проверяет signal, kind и polarity. Channel protocol и IP implementation provenance остаются EvidenceUnavailable. Внешний binding сохраняет ExternalContractUnavailable. Субагенту поручена сверка exporter и актуализация фазы 07. Сверка exporter завершена основным агентом.

**BuildConfirmed.** На записанном срезе SDK 11.0.101, Release --no-restore без bridge flags. Integration и UIv2 x64 win-x64 завершились с 0 предупреждений и 0 ошибок в выборочной инкрементальной сборке. CrossProjectIntegrated для расширенного A3 Blocked. Core Architecture/Export должен передать versioned physical mapping и clock/reset по InstancePathId, protocol по ModuleId/ChannelNodeId и pins canonical HWIR/intent/export. Поставщик IP должен передать identity, digest и authority provenance. Это следующий вход для A3 и зависимой приёмки V3. Native/Race NotRun, запрос добавлен в TEST_TODO.md.

### X2/U2 · reopened-stage/v1 · Proposed

Владелец Studio, ToolProviders/External/CSharpHlsReopenedStage.cs. Studio 6f5b8d9fc26da9a686cdfec1b299848a6c8acde0, разрешённые production-области чисты. Core 8c67871e7fb2511f8c65b8dbfee378be3fda8d47, локально фаза 01, индекс, handoff и очередь. HB 9d79fd6311023cb027579dee3f42ffd051d374ed с правками HC и ScopedExecution. InspectCoreRecordAsync → Inspect, independently supplied SHA-256, 1 МиБ envelope, 96 КиБ inline composition. Сверка присутствия composition с проверенным PhysicalBindings по контракту Core FreezeReopenedStage. Схема и флаги сохранены. Live ResumeApprovedAsync ждёт G1/G2/G3 и R1.

**X2/U2 · ReaderReady.** Implemented и ProductionConnected для исторического Inspect. Для scalar receipt проверяется совместное наличие composition и проверенного PhysicalBindings, в том числе при превышении лимита inline. Для inline сверяются digest и байты. Live transport CrossProjectIntegrated Blocked до approved G1/G2/G3 и R1 от HB deployment и Core Host. EvidenceUnavailable для live resumed result. U2 и R2 зависят от этой поставки.

Субагент сверил P2. CSharpHlsBuildCoordinator вызывает RequireAvailableRoute, Core CompileCoreAsync возвращает AppliedRunAuthorityUnavailable до публикации. P2 explicit Blocked до P1 atomic writer, authority receipt и независимых pins от Core Policy/Publishing. LegacyStrict и typed refusal действуют. Субагент актуализировал фазу 04.

BuildConfirmed на HEAD из Proposed с локальной правкой CSharpHlsReopenedStage.cs. Release SDK 11.0.101, --no-restore без bridge flags. ToolProviders 0 предупреждений и 0 ошибок, UIv2 x64 win-x64 154 предупреждения и 0 ошибок. Native/Race NotRun. Запрос исторической приёмки добавлен в TEST_TODO.md. Следующий межпроектный узел — получение утверждённого X2 deployment tuple и typed result.

### U1/G4 · Workspace admission · Proposed

Владелец Studio, UIv2/Application/StudioRoot.cs. Studio 6f5b8d9fc26da9a686cdfec1b299848a6c8acde0 с локальной правкой X2 CSharpHlsReopenedStage.cs. Core 8c67871e7fb2511f8c65b8dbfee378be3fda8d47 и HB 9d79fd6311023cb027579dee3f42ffd051d374ed с параллельными HC/CompilerWitness изменениями. OpenCoreAsync → PrepareAsync → PublicationCommitLease.AcquireAsync → TryAccept → Claim → PublishAccepted. При выборе root сохранять уже установленный отказ revalidation, даже если отмена пришла к доставке отказа. Точный ticket, identity, manifest и artifact pins. Формат и лимиты сохранены. G4 ждёт approved pins и живую authority Core/HB.

**U1 · ReaderReady.** Implemented и ProductionConnected. Обычное открытие и выбор root сверены до PublishAccepted. При выборе root завершённый отказ AcquireAsync теперь проходит через AtDelivery и TryRetainAfterUnprepared. Поздняя отмена сохраняет observation при владении ticket и document identity, а отменённое чтение и supersession не меняют freshness. Last-good сохраняет Session, bindings и документы. Субагент сверил Integration и lease и обновил фазу 05.

BuildConfirmed на HEAD из Proposed с локальными X2 и U1. SDK 11.0.101, UIv2 Release --no-restore -p:Platform=x64 -r win-x64 без bridge flags, 154 предупреждения и 0 ошибок. G4 Partial, CrossProjectIntegrated для protected G4 Blocked. HB/Core Publishing должны передать approved DLL/SHA, runtime/launcher pins и live authority/lease для совместной приёмки. Native/Race NotRun, protected evidence EvidenceUnavailable. Сценарий добавлен в TEST_TODO.md. Следующий доступный шаг G4 — приёмка open/recovery в утверждённой связке.

### R2 · сохранённый RAM receipt v5–v9 · Proposed

Владелец Studio, ToolProviders/External/CSharpHlsRamCatalog.cs. Studio 577d68a8e3878f578f328fce99f96ddce4bccf54 с локальной правкой U1 StudioRoot. Core 4e6a32c9ca4d949e70b73655143a3c668ab4401d и HB 52d98c36af839df07be8c80cdb97e5ab50f52a86 с параллельными правками HC и handoff. StudioRoot → RevalidateAsync → TryReadRetainedRamResumeInputsAsync → ReacquireRamVariantAsync → HB ReopenPhysicalVariant. Проверить record SHA и request SHA до обращения к HB, повторно record после получения BIR. Лимиты существующих reader сохранены. Защищённый X2/R2 ждёт утверждённые deployment, live authority/lease и G4.

**R2 · ReaderReady.** Implemented и ProductionConnected для проверки RAM replay inputs. После выбора record и перед ReacquireRamVariantAsync проверяются canonical path, request SHA по receipt и record SHA. После HB повторно проверяется record SHA. Reacquire сверяет точный locator, удержание, capture/snapshot/request и checkpoint closure. При отказе запуск не получает input, protected resume не активирован. Субагент сверил Core ResumeApprovedAsync → ReopenCoreAsync → FreezeReopenedStage и актуализировал фазу 03.

BuildConfirmed на HEAD из Proposed, с локальными правками U1 и R2. SDK 11.0.101 Release --no-restore без bridge flags. ToolProviders 0 предупреждений и 0 ошибок, UIv2 x64 win-x64 154 предупреждения и 0 ошибок. Protected CrossProjectIntegrated Blocked, EvidenceUnavailable. Core CLI/Orchestration и HB Capture предоставляют утверждённые X2 deployment, typed receipt и live authority/lease, Studio/Core/HB подтверждают G4. Зависимые задачи U3 и COST1. Native/Race NotRun, запрос R2 в TEST_TODO.md.

### COST1 · Retain/Replace UUID · ответ Studio на Proposed

Владелец Studio. Заняты ToolProviders/External/CSharpHlsBridgeWorkspace.cs, UIv2/Import/CSharpHlsBuildCoordinator.cs и HardwareSourceExportDialog.cs. Studio 577d68a8e3878f578f328fce99f96ddce4bccf54 с локальными R2 и U1. Core 4e6a32c9ca4d949e70b73655143a3c668ab4401d и HB 52d98c36af839df07be8c80cdb97e5ab50f52a86 с параллельными HC/QA правками. Studio принимает предложение UUID на один вызов. RetainObservedAsync → LeaseObservedProjectAsync → CommitObserved → lease → OpenCandidateAsync. Локально связать UUID с request, project, capture, reviewed и confirmed pins и runtime preview. Wire-схемы и флаги сохранены. Для общей серии ещё нужны R1/R2, pins selection/stage и фактически применённая policy.

**COST1 · ReaderReady для локальной корреляции.** Implemented и ProductionConnected по прямому вызову. LeaseObservedProjectAsync создаёт UUID один раз перед вызовом HB. CommitObservedWithOrigin принимает его в той же authority и сохраняет в исходном measurement вместе с approved request, project/capture, reviewed pin и runtime preview pins. ConfirmedPin отдельно хранит snapshot/capture/graph и generation/ledger. ReviewedPin — одобренная ревизия до операции, а не техническая ревизия CAS после lease acquisition. Lease и LatestCommitMeasurement возвращают тот же ID при повторном чтении. UI сверяет исходную операцию, request/capture, reviewed и confirmed pins и показывает UUID с длительностью только после доставленного lease и совпадения текущей ревизии. UUID не даёт authority. Субагент сверил предложение Core/HB и обновил фазу 09.

BuildConfirmed на HEAD из записи выше с локальными R2, U1 и COST1. SDK 11.0.101 Release --no-restore без bridge flags. ToolProviders 0 предупреждений и 0 ошибок, UIv2 x64 win-x64 154 предупреждения и 0 ошибок. Protected path подтверждён статически. CrossProjectIntegrated для baseline Blocked, EvidenceUnavailable для общей серии. Следующий вход от Core/HB и владельцев R1/R2 — согласованные selection/runtime/stage pins, applied policy и передача UUID в общий измерительный маршрут. COST2 ждёт measured baseline. Native/Race NotRun, сценарий в TEST_TODO.md.

### P2 · applied-run/v1 и local preflight · Proposed

Владелец Studio. Заняты Integration/CSharpHlsRunPolicyCompatibility.cs и UIv2/Safety/RunPolicyPresentation.cs, UIv2/Application/StudioRoot.cs, UIv2/Import/HardwareSourceExportDialog.cs. Studio 577d68a8e3878f578f328fce99f96ddce4bccf54 с локальными U1/R2/COST1. Core 4e6a32c9ca4d949e70b73655143a3c668ab4401d и HB 52d98c36af839df07be8c80cdb97e5ab50f52a86 с параллельными HC/QA правками. CSharpHlsAppliedRunV1.Encode → bounded reader, 64 КиБ на документ и глубина envelope 8. Сначала envelope и независимо заданные pins, затем session/result и canonical decision. BuildCoordinator → RequireAvailableRoute → typed preflight в обоих UI. Формат и флаги сохранены. P1 ждёт authority receipt, atomic writer и inventory pins.

**P2 · ReaderReady.** Implemented bounded reader и typed refusal. TryReadAppliedRunV1 сверяет лимиты всех трёх документов и envelope с independently supplied pins до чтения пары. Сверены Core CSharpHlsAppliedRunV1.Encode, обязательные check IDs, canonical decision и дополнительные lock/qualification pins. UIv2 ProductionConnected для LegacyStrict и typed preflight. Диалог показывает local refusal отдельно от wire refusal. StudioRoot проверяет ticket и lifetime перед доставкой сообщения. Субагент сверил UI и актуализировал фазу 02.

BuildConfirmed на HEAD из Proposed, с ранее существовавшими U1/R2/COST1 и тремя локальными P2 изменениями. SDK 11.0.101 Release --no-restore без bridge flags. Integration 0 предупреждений и 0 ошибок, UIv2 x64 win-x64 154 предупреждения и 0 ошибок. CrossProjectIntegrated для explicit P2 Blocked, EvidenceUnavailable для applied-run в production. Core Policy/Publishing должен выдать atomic writer с authority receipt и inventory pins. Engineering требует live lock, Qualification требует независимое решение. От входов зависят U3 и V3 для применимых режимов. Native/Race NotRun, запрос добавлен в TEST_TODO.md.

### U2 · ordinary CompilationResult/v1 → scalar admission · Proposed

Владелец Studio. Занят UIv2/Services/ReadOnlyProjectGateway.cs. Studio 577d68a8e3878f578f328fce99f96ddce4bccf54 с локальными U1/R2/COST1/P2. Core 4e6a32c9ca4d949e70b73655143a3c668ab4401d и HB 52d98c36af839df07be8c80cdb97e5ab50f52a86 с параллельными HC/QA правками. CSharpHlsProducerHost → PreparedScalarPublication.CaptureAsync → WorkspaceLoadCoordinator.PrepareAsync → lease/Claim → StudioRoot. Сверить exact manifest, inventory и при наличии authenticated commit с typed Host result. Existing bounded receipt/response и лимит 4096 файлов сохранены. X2 resumed route ждёт G1–G3/R1 и живую authority и typed transport.

**U2 · ReaderReady для ordinary scalar.** Implemented и ProductionConnected. PreparedScalarPublication.CaptureAsync сверяет authenticated commit, если он выдан, по request/manifest/response. После OpenPinnedAsync сверяет manifest и загруженные артефакты с bounded Host inventory по path/size/SHA. Core producer receipt по-прежнему проверяется с atomic receipt pin и producer pins. Конфликт возвращает отказ до выдачи typed handoff. WorkspaceLoadCoordinator принимает одноразовый Consume, затем StudioRoot удерживает lease до Claim и PublishAccepted. Raw receipt остаётся закрытым. Субагент сверил Core FreezeReopenedStage и актуализировал фазу 05.

BuildConfirmed на HEAD из Proposed с локальными U1/R2/COST1/P2 и U2. SDK 11.0.101, UIv2 Release --no-restore -p:Platform=x64 -r win-x64 без bridge flags, 154 предупреждения и 0 ошибок. CrossProjectIntegrated для resumed U2 Blocked, EvidenceUnavailable для live result. Core Host/HB deployment требуются approved G1/G2/G3, R1 live lease и authority, точный typed транспорт X2. Следующий вход — deployment tuple и typed result для U2/R2 и зависимого U3. Native/Race NotRun, запрос U2 в TEST_TODO.md.
