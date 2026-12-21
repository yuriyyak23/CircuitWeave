# RepairPlan handoff · Studio

Владелец записи — направление Studio. Ответы поставщика ищи в [handoff-core-hb.md](handoff-core-hb.md). Область production — UIv2, Integration, ToolProviders и необходимые публичные компоненты Studio.

Срез повторной сверки: Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030` (разрешённая область чиста), Core `df58b9c4b52e79a07074d2e23bd4d42d7d534061`, HB `7c48d14b224359b2e81e4039e51665707f9e71e4`. В Core локальны план, handoff и QA, в HB — уточнения execution evidence и observer. Утверждённые deployment pins учитываются отдельно.

| ID / версия | Статус передачи | Готовый потребитель и следующий шаг |
|---|---|---|
| H3/X1/X2, U2/R2 · reopened-stage/v1 | H3 v4 diagnostic WriterReady; ReaderReady для исторического X2; protected Blocked | Core/HB подключили writer execution-evidence/v4 после reader. Studio wire contract не изменился. Для live X2 нужны подтверждённые G1/G2/R1/G3. `HardwareSourceExportDialog.InspectCoreRecordAsync` → `CSharpHlsReopenedStage.Inspect` остаётся историческим reader, `AttachReopenedCatalog` проверяет capability v1. [Актуальная сверка H3/X2](#h3-x2-v4). |
| P2 · applied-run/v1 | Blocked для явных режимов | Повторная сверка подтверждает штатный `LegacyStrict` и typed refusal. `CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV1` готов для ограниченного чтения закреплённых данных. Подключение ждёт [поставку P1 и полномочия допуска](#p2-v1). |
| U1/G4 · Graph v2 | ReaderReady статически; G4 Partial | `StudioWorkspaceLoader.OpenCoreAsync` и `StudioRoot.TryAccept` проверяют pinned HWIR, workspace identity и last-good. Для следующего шага нужны утверждённая конфигурация и доказательства по cancellation, stale, конфликтам и restart/GC. |
| U3 · pipe-v3 / v7 / receipt v9 | ReaderReady по статической сверке; protected Blocked | Повторная сверка подтверждает WriterReady Core/HB и ReaderReady Studio для capability pipe-v3. UIv2 читает профиль v7, RAM catalog читает receipt v9 и v5–v8. [Недостающие pins, live authority и приёмка G4](#u3-g4). |
| SEM2/A3 · BIR и hierarchy export | ReaderReady для текущих схем; расширение Proposed и Blocked для подключения | `InspectRamBir` проверяет snapshot binding. `StudioHierarchyValidator` сверяет Graph v2 с pinned HWIR. [Недостающий контракт Core и свидетельства по IP](#a3-export). |
| V1–V3 · comparison/v1 и evidence | ReaderReady для bounded comparison, verdict Blocked | `SavedRamVariants.RevalidateAsync` сверяет ordered rows, identity, structural metrics и статус evidence при повторном открытии. Studio читает bounded prefix и сохраняет `CandidateOnly`. [Повторная сверка V1/V2/G5 и недостающие входы](#v1-v3-verdict). |
| COST1 · per-call retention | Implemented, baseline Blocked | `CSharpHlsBridgeWorkspace.CommitObserved` закрепляет Retain/Replace в `StudioBridgeCommitMeasurement`. UIv2 показывает длительность подтверждённой операции и доставки lease при совпадении generation/ledger. [Повторная сверка baseline и недостающие входы](#cost1-baseline). |

Последняя зафиксированная сборка Studio относится к изменениям в `BoundedProcessRunner.cs`, `CSharpHlsProducerHost.cs`, `CSharpHlsBridgeWorkspace.cs`, `SavedRamVariants.cs`, `HardwareSourceExportDialog.cs`. SDK 11.0.101, Release `--no-restore`, без bridge flags. ToolProviders и Integration net11.0 собраны с 0 предупреждений и 0 ошибок, UIv2 x64/win-x64 с 154 предупреждениями и 0 ошибок. Protected HB ветвь измерений требует утверждённую SDK DLL/SHA. Core/HB подтвердил ReaderReady исторического X2/v1 и статическую совместимость U3. [Конфигурации](README.md#build).

<a id="h3-x2-v4"></a>
## H3/X2 · Сверка execution-evidence/v4

Редактор Studio. Core `9098c1719438cec825f9c0d08298ad03a6987bb7`, HB `268be107df9be1609ef531d71ab64b3b2451563c`, Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. Studio и HB в разрешённых областях чисты; Core handoff, план и параллельные QA-файлы локально изменены. По свежей передаче после ReaderReady подключён writer HB `hardwarebridge/execution-evidence/v4`, статус WriterReady для диагностического маршрута. V4 добавляет compiler witness до 16 МиБ с отдельным внешним pin ключа, attempt/nonce/run, compiler и consumed inputs/callbacks. Покрытие — до 65 узлов, 256 входов и 4096 callbacks на узел; ранее согласованные v1–v3 сохраняются. Studio wire не меняется.

Защищённые X2/U2/R2 остаются `Blocked`. HB deployment/governance должны утвердить G1 и совместимый DLL/SHA/runtime/launcher tuple и машинную политику ExecutionV2, которую Core/HB не обнаружили на локальной машине. Для G2 независимый владелец выполнения и generator host должны подключить collector к фактическому Csc и предоставить независимую подпись, внешний pin witness-ключа, полное покрытие узлов, isolation и callback evidence для утверждённого unchanged Actual8080. R1 ждёт от HB/Core живую workspace authority и lease с approved revision и input pins. G3 ждёт от Core host/HB authority утверждённые launcher, challenge issuer, peer identity, IPC/containment и живой stage receipt. `AttachReopenedCatalog` и исторический `CSharpHlsReopenedStage.Inspect` сохраняют свой текущий маршрут. Конфигурация Core CLI без bridge flags не включает защищённый `ResumeApprovedAsync`. После получения входов подключить ToolProviders и typed U2/R2, сверив версии и pins по журналам.

Production-код в этой сверке не менялся. Тесты и сборки не запускались, Native/Race и независимые evidence защищённой цепочки остаются открытыми.

<a id="studio-recheck"></a>
## Повторная сверка всех открытых узлов Studio

По свежему handoff Core/HB согласованные production-маршруты Studio сохраняются. Новых входов с полномочиями для защищённой интеграции нет. Текущие блокеры (предыдущие разделы ниже относятся к историческим сверкам):

| Узел | Готовность и точный следующий вход |
|---|---|
| H3 → X2 | `hardwarebridge/exact-evaluation/v3` и `hardwarebridge.evaluation-evidence/v1` передают ordered Update/Remove, package digests, resolver и negative probes. `hardwarebridge/execution-evidence/v3` WriterReady после Core reader. Core/HB проверяют ordered Csc operands и manifest, ETW reads, PID/creation, command digest и outputs. Лимиты 16 МиБ cscInputs, 64 МиБ на compilerInput, 256 входов и 128 МиБ на узел, 4096 raw и 1 ГиБ уникальных байтов, statement 1 МиБ. Сохраняется `NotAdmitted`; v1/v2 диагностические. G1 ждёт подписанный deployment tuple от HB governance. G2 ждёт от HB запуска RawRoot с входами каждого узла unchanged Actual8080, от независимого observer полноту OS/SDK/ETW events, подтверждение потреблённых байтов, isolation и generator callback receipts, включая нулевой выход. Это внутренний обмен Core/HB, новых wire-изменений Studio нет. |
| X1/X2, U2/R2 | Исторический reader `reopened-stage/v1` и bounded capability остаются готовыми. В Core `ResumeApprovedAsync` условен под `BRIDGE_PROTECTED_DEPLOYMENT_V1`. Core host/HB authority должны предоставить G3: approved DLL/SHA и launcher/runtime, challenge issuer, peer identity, IPC ACL, containment и live stage receipt. Также нужны H3 и R1. Живой вызов ToolProviders и доставка typed U2/R2 остаются Blocked. |
| P2 | `RequireAvailableRoute` сохраняет LegacyStrict и typed refusal; reader `applied-run/v1` до 64 КиБ готов. Core Policy/Publishing должен подключить atomic writer, authoritative isolation receipt и независимо закреплённый inventory, session/result и policy pins. Engineering требует live lock, Qualification — independent verdict. |
| R1/R2, U1–U3/G4 | Обычное открытие и one-shot pipe-v3/v7/v9 статически подключены. Core/HB должны выдать утверждённые SDK/runtime/launcher pins, живую authority с exact revision/lease и X2 для resumed результата. G4 остаётся Partial до полномочной приёмки open/recovery, cancellation, stale, конфликтов, конкуренции и restart/GC. Last-good, исходная попытка и отказ при отсутствии receipt сохраняются; повторного CAS нет. |
| SEM2/A3 | Graph v2 и BIR snapshot binding сохраняются. Последняя QA классификация synthetic codec и SEM1 helper oracle не подтверждают полный архивный replay или lowering. Core Architecture/Export должны дать новую bounded схему mapping/clock/reset/channel protocol, pins HWIR/intent и instance identities, поставщик IP — независимые provenance pins и authority. |
| V1–V3 | Bounded prefix и comparison/reopen подключены; `CandidateOnly` и `EvidenceUnavailable` сохраняются. Core/Studio ждут exact replay acceptance, EDA — approved distribution/provenance, лицензии, SBOM, runtime lock. Независимые владельцы G5 должны предоставить отдельные correctness/physical verdict для закреплённых реализаций с общими inputs/target/toolchain/constraints. Дополнительно A2, защищённый U3 и применимая P2. |
| COST1/COST2 | Локальные измерения Retain/Replace и UI остаются подключены. Core/HB/Studio ждут R1/R2 и общий correlation ID для повторяемой операции с одинаковыми request/project/capture/snapshot/revision, runtime/selection/stage pins и фактически применённой policy. COST2 ждёт measured baseline. |

По проверенным данным H3/X2 остаётся первым защищённым узлом для следующего подключения. Локальные C/H/HP/HG сборки Core/HB для v3 подтверждают только их заявленные конфигурации без bridge flags. Studio production не изменён, новых сборок и проверок не запускалось. Native/Race — `NotRun`, новые independent evidence ещё `EvidenceUnavailable`.

## X2/v1 · Предыдущая сверка защищённого подключения

Редактор Studio. Сверены Core `b6a060cf5ae0c1509aa8940d49afc6379c143863`, HB `5ac03380d89be64209c98ca8fc552a7631e4f531` и Studio `7f6c557c340fe843e7e1dbeb51406c5746d0c7a0`. Локальная правка Studio в `HardwareSourceExportDialog.cs` сохранена. `CrossProjectIntegrated` для живого X2/U2/R2 остаётся `Blocked`.

| Вход | Владелец и недостающий артефакт |
|---|---|
| H3 | HB deployment/governance и Core Capture. G1 ждёт утверждённый protected ref и подписанный комплект HB DLL/SHA/MVID, Core runtime, manifest и selection. G2 ждёт принятый unchanged Actual8080 capture, полный SDK/import closure с ordered Update и package digests, точные Csc/generator и isolation receipts. |
| R1 | Core Orchestration/HB Capture. Локальный retention API доступен. Для запуска нужны живая workspace authority, exact approved revision и input pins, действующий retention lease и подтверждение restart/GC и competing writers. |
| G3 | Core host/HB authority совместно со Studio. Нужны утверждённые launcher/runtime, challenge issuer, подтверждённые peer identity и IPC ACL, bounded transport с process containment и живой stage receipt. |

`ResumeApprovedAsync` в Core доступен под `BRIDGE_PROTECTED_DEPLOYMENT_V1`. Зафиксированная сборка CLI Release net11.0 без bridge flags исключает этот API. Для защищённой сборки нужны approved HB DLL/SHA, `BridgeProjectPinV1=true`, `BridgeProtectedDeploymentV1=true`, для переходов `BridgeTransitionReuseV1=true`. После поставки ToolProviders подключает защищённый вызов, UIv2 принимает typed result через U2, Core подключает R2 к публикации после G4. Повторная сверка выполнена по коду и handoff, production-файлы, сборки и QA-очередь в этом проходе не менялись.

<a id="p2-v1"></a>
## P1/P2 · Повторная сверка applied-run/v1

Редактор Studio. Сверены Core `b6a060cf5ae0c1509aa8940d49afc6379c143863`, HB `5ac03380d89be64209c98ca8fc552a7631e4f531` и Studio `7f6c557c340fe843e7e1dbeb51406c5746d0c7a0`. Локальная правка Studio в `HardwareSourceExportDialog.cs` сохранена. `CrossProjectIntegrated` для явных режимов остаётся `Blocked`.

- **P1, Core policy/publishing.** В `CSharpHlsCompileService.CompileCoreAsync` запрос `applied-run/v1` получает `AppliedRunAuthorityUnavailable` до компиляции и публикации. `CSharpHlsAppliedRunV1.Encode` доступен как кодек, штатного вызова writer нет. Для допуска Core должен передать authoritative receipt фактической изоляции и атомарно опубликованный envelope с inventory и независимо закреплёнными request/snapshot, run/invocation, session, policy, result и compilation pins. Для Engineering требуется live session lock, для Qualification — независимое решение по точной публикации.
- **P2, Studio.** `CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV1` проверяет envelope `circuitweave.csharp-hls-applied-run/v1` до 64 КиБ и глубины JSON 8 с независимо переданными digest, pins и парой session/result. До получения входов P1 штатный `CSharpHlsBuildCoordinator` вызывает `RequireAvailableRoute`, сохраняя `LegacyStrict` при отсутствующем явном режиме. Для явного запроса `RunPolicyPresentation.RefusalDetails` отображает typed refusal. После передачи P1 Studio сверяет формат и pins с тем же ID и версией перед подключением reader.

<a id="u3-g4"></a>
## U3/G4 · Повторная сверка pipe-v3 / v7 / receipt v9

Редактор Studio. Сверены Core `b6a060cf5ae0c1509aa8940d49afc6379c143863`, HB `5ac03380d89be64209c98ca8fc552a7631e4f531` и Studio `7f6c557c340fe843e7e1dbeb51406c5746d0c7a0`. Локальные изменения Core/HB относятся к exact evaluation и SDK/import closure. Локальная правка Studio в `HardwareSourceExportDialog.cs` сохранена. `CrossProjectIntegrated` для защищённого U3 остаётся `Blocked`, G4 — `Partial`.

| Владелец | Недостающий вход |
|---|---|
| Core Publishing и HB deployment/governance | Утверждённый совместимый комплект Core producer и HB SDK, включая точную HB DLL и независимо утверждённый SHA-256 для `BridgeCaptureAssembly` / `BridgeCaptureAssemblySha256`, runtime lock/inventory и pin launcher для профиля v7. Локальные сборки без bridge flags не подтверждают этот комплект. |
| HB Workspace Authority и Core Publishing | Живая workspace authority и действующий lease для исходной retention попытки, привязанные к workspace, request и attempt ID. Нужен полномочный одноразовый claim в той же сессии для сверки исходного commit и pinned manifest/inventory. |
| Core Publishing, HB и Studio | Приёмка G4 на этом комплекте для штатного open/recovery, потери или конфликта receipt, cancellation, stale, конкурирующих операций и restart/GC. Для сквозного resumed маршрута также требуются U2/R2 и применимая P2. |

Сверен прямой путь `CSharpHlsProduceCommand` → `BoundedProcessRunner` → `CSharpHlsProducerHost` → UIv2 admission и `CSharpHlsRamCatalog` при reopen. Pipe-v3 принимает резервный stderr receipt только после подтверждённого commit, при отсутствии private receipt entries и при совпадении разрешённого attempt, request/challenge, пустом stdout и exit 2. Общий предел 512 КиБ включает READY, тег, MAC и payload. При сорванном rename и подтверждённом pending Core сообщает delivery failure. Штатный отказ сохраняет last-good и исходный контекст `CommitUnknown`; повторного CAS нет. Production-код в этой сверке не менялся, native/race acceptance `NotRun`.

<a id="a3-export"></a>
## A3 · Повторная сверка расширения Core export

Редактор Studio. Сверены Core `d0baed754e6c1bf5a304cec20a36bdd7aef511fd`, HB `31fdf391885109bc3c5bae6873ee7390d17e9a20` и Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. Разрешённая область Studio чиста. Локальные правки Core/HB относятся к H2/H3. Свежий handoff сохраняет `Proposed` для расширения A3.

Действующий `HwirStudioHierarchyProjection.ProjectGraph` выдаёт Graph v2. `StudioHierarchyValidator.Validate` сверяет exact occurrence paths, соединения, типы, объявленные clock/reset, сигналы valid/ready и ширину с закреплённым canonical HWIR. Проверка подключена через `StudioWorkspaceLoader.OpenCoreAsync` и `CSharpHlsProducerHost`. Согласованные лимиты Graph v2 — 4096 occurrences, 65 536 строк bindings/channels суммарно, глубина 128 и 1024 байта на segment. Для внешнего экземпляра текущий контракт выдаёт `ExternalContractUnavailable`.

Расширенный consumer `Blocked`. Владелец Core Architecture/Export должен передать идентификатор версии, точную схему, лимиты и правила отказа, digest закреплённого HWIR/intent и export, однозначную привязку cross-instance physical mapping и clock/reset к `InstancePathId`, явный protocol по `ModuleId/ChannelNodeId` с развёрткой по occurrence. Владелец поставки IP должен дать независимо закреплённые identity/digests и authority для provenance. Независимые свидетельства поведения при stall остаются отдельным входом. После согласования Studio подключает bounded reader с чтением Graph v1/v2 до активации writer. Production-код и сборки в этой сверке не менялись.

<a id="v1-v3-verdict"></a>
## V1–V3 · Повторная сверка independent verdict

Редактор Studio. Сверены Core `bb78fcfb106964cf708f0492c8ee48bcc64f6710`, HB `8632fe449e059bcda87890e9653f412bdce84287` и Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. HB и разрешённая область Studio чисты. В Core локальны план, handoff и работа QA. Свежий handoff сохраняет `Blocked` для verdict, G5 — `EvidenceUnavailable`.

| Вход | Владелец и недостающий артефакт |
|---|---|
| V1 | Core Comparison и Studio. Bounded prefix и exact replay реализованы, выдача independent verdict ждёт подтверждённого exact replay на исходных request/snapshot/BIR, constraints, architecture/HWIR и RTL pins, включая отмену и повторное открытие. `RamTargetComparison.Rank` и `RamEvidenceImport.OpenBound*` сверены статически, приёмка replay/race открыта. |
| V2 | Владелец поставки EDA. Нужны утверждённые provenance исходников и версии, SHA-256 дистрибутива, лицензии, SBOM с digest компонентов и exact runtime lock с collateral и технологическими файлами. `OpenRoadWslPhysicalRun.RunRamCandidateAsync` связывает локальную операцию с pinned runtime, комплект поставки не подтверждён. |
| V3 / G5 | Независимые владельцы семантики, RTL и physical evidence. Нужны отдельные correctness и physical verdict для exact candidate identities, на одинаковых входах, target, toolchain и constraints, с закреплёнными measurement context и evidence digests. Также требуются A2, защищённый U3 и применимая P2. До активации согласовать версию, bounded schema, authority и отказ для отсутствующих или несовпадающих pins. |

Штатный путь Studio `CSharpHlsProducerHost` → `StudioRamSearchPrefixV1.Read` и `SavedRamVariants.RevalidateAsync` сохраняет проверенный bounded prefix и replay identity. `StudioRamVariantComparisonReaderV1` допускает `CandidateOnly`/`Partial` с `TargetMeasurements=EvidenceUnavailable`, `RamCatalogPage` отображает этот статус и structural comparison. Независимые correctness и physical verdict в UIv2 остаются закрытыми. Production-файлы, сборки и QA-очередь в этой сверке не менялись.

<a id="cost1-baseline"></a>
## COST1 · Повторная сверка сквозного baseline

Редактор Studio. Сверены Core `5f22877c2ff64d8fe0743053c38451ac12e37c40`, HB `b98eea724df5cb709791501380fc39bde03c2aaa` и Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. Разрешённая область Studio чиста. В Core локальна запись handoff, в HB — `ScopedExecutionHost.cs` области CscLaunchProbe. Свежий handoff сохраняет `Blocked` для baseline.

| Вход | Владелец и недостающий артефакт |
|---|---|
| R1/R2 | Core Orchestration/CLI и HB Capture/Workspace Authority. Нужны утверждённые SDK/runtime pins, живая workspace authority, точный lease и retained input identity, подключённая публикация typed resumed result X2, приёмка G4 для cancellation, competing writers, restart/GC. |
| Correlation ID | Core Orchestration, HB и Studio. Требуется согласованный ключ одной повторяемой production-операции, передаваемый по всем трём границам, с привязкой к исходным run/attempt, outcome и измеряемому интервалу. Схема, лимиты и правила отказа при несовпадении ещё не переданы. |
| Одинаковые входы и pins | Владельцы R1/R2 и deployment Core/HB/Studio. Для серии требуется один вид операции и закреплённый набор request/project/capture/snapshot, исходной revision/ledger и selection/stage identity, утверждённые версии SDK/runtime/launcher. Отсутствует согласованный комплект с общей корреляцией. |
| Applied policy | Core Policy/Publishing и Studio P2. Требуется полномочно закреплённая фактически применённая policy для той же операции. Явные режимы P1 возвращают `AppliedRunAuthorityUnavailable`; для применимого applied-run/v1 ещё нужны atomic writer, isolation receipt и независимо закреплённые pins. LegacyStrict сохраняет текущий маршрут. |

`RetainObserved`/`ReplaceObserved` → `CommitObserved` → `StudioBridgeCommitMeasurement` → `CSharpHlsBuildCoordinator.PendingCommitMeasurement` → `HardwareSourceExportDialog` остаётся локальной цепочкой измерения. UI показывает операцию и длительность при подтверждённом commit, доставленном lease и совпадении generation/ledger; latest/cumulative counters не формируют сопоставимую серию. После передачи входов COST1 подключается к общей корреляции. COST2 ждёт measured baseline. Production-файлы, сборки и QA-очередь в этой сверке не менялись.

Сверяй версию, limits, полномочия, совместимый комплект и правила отказа перед подтверждением передачи. QA-запросы ведутся в [TEST_TODO.md](../../TEST_TODO.md). Native execution, race acceptance и воспроизведение архивных fixtures остаются `NotRun`.
