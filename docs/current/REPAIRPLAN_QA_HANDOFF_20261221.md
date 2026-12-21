# RepairPlan · передача автоматизированных проверок · 21.12.2026

Покрытие сверено по [графу, условиям G1–G5 и матрице RepairPlan](../roadmap/RepairPlan/README.md), [очереди](../TEST_TODO.md) и [аудиту, §XI–XIII](../roadmap/CircuitWeave_4_RU.md#L409). Входы локальных fixtures синтетические. Статус `PASS` относится к указанному локальному запуску. `NotRun` означает отсутствие исполнения, `Blocked` — недоступный контракт, зависимость или утверждённый вход, `EvidenceUnavailable` — отсутствие независимого свидетельства.

## Исходные ревизии и рабочие изменения

`git rev-parse HEAD` и `git status --short` перед правками. Для HB статус ограничен `Compilers/HybridCPU_Compiler/HardwareBridge`.

| Область | Полный HEAD | Исходный `git status --short` |
|---|---|---|
| Core | `c1eed4df9e4cf289093d2080fbbb46f2cd70b516` | `M docs/TEST_TODO.md`<br>`M docs/roadmap/RepairPlan/01-capture.md`<br>`M docs/roadmap/RepairPlan/05-workspace.md`<br>`M src/CircuitWeave.Cli/CSharpHlsProduceCommand.Transition.cs`<br>`M src/CircuitWeave.Visualization.Publishing/StudioSnapshotPublisher.cs` |
| Studio | `dea1a5c480e7b95f4acd7a723527ad7f0ea8b795` | `M src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs`<br>`M tests/CircuitWeave.Studio.WorkspaceReload.Smoke/Program.cs` |
| HB | `60c8e7fb1a560923266113466f0fede3abf89923` | Пусто |

Во время работы HEAD сменились на Core `d3f4b61ae67ad8e53350dbe03ae638ff6041769b`, затем `1858d062556266bf645a752175450c63974aa925`, Studio `431bc2186155c2e870168dfaeb6a42c1bc845fe9` и HB `4f464621160539522c2f07d40134b8a19c8b6cf8`. Эти коммиты включили часть тестовых правок и параллельные пользовательские изменения. В этом задании выполнены правки тестов и документации. SDK `11.0.101`. Для локальных команд ниже проверялись project references. `CircuitWeave.Studio.WinUI` исключён.

## Матрица покрытия

| ID | Критерий | Тест и результат | Следующий вход и владелец |
|---|---|---|---|
| [H1](../roadmap/RepairPlan/01-capture.md#h1) | Deployment identity, отсутствие или несовместимость pins до lease | [HB V2](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Tests/BridgeIndexV2Tests.cs) проверяет SDK/Csc pins и отказ consumer. `PASS`. Protected deployment `Blocked` по G1. | Независимый владелец HB deployment и сборщик Core предоставляют защищённый ref, отдельно pinned governance и observer, подписанный statement для фактических revisions, DLL, runtime, manifest, capabilities, SID и selection. Контрольная мутация каждого binding должна дать `Refused` до аренды. |
| [H2](../roadmap/RepairPlan/01-capture.md#h2) | V1/V2, порядок и полнота closure, лимиты codec | [HB V2](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Tests/BridgeIndexV2Tests.cs) читает V1 его reader, отклоняет реальные V1 bytes в V2 и проверяет incomplete inputs, chunks и лимит envelope. [Core V3](../../tests/CircuitWeave.BridgeV3Import.Tests/Program.cs) добавляет отказ на `MaxIndexBytes + 1`, проверяет generated-source order. [Core V4](../../tests/CircuitWeave.BridgeV4OutputImport.Tests/Program.cs) проверяет порядок UTF-16, точный closure и несовместимые pins. `PASS` для трёх локальных fixtures. | HB evaluation предоставляет независимо снятый ordered SDK/import/project/package graph, включая `Update` без изменений и удалённые items, и точные bytes случая AUD-Δ08. Core admission сверяет тот же ordered closure, отказывает при пропуске, перестановке или недопустимом файле. G2 `Blocked`. |
| [H3](../roadmap/RepairPlan/01-capture.md#h3) | Точные Csc/generator receipts, отсутствие evidence, допуск неизменённого ADC | [HB V2](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Tests/BridgeIndexV2Tests.cs) отклоняет переставленные options для тех же остальных входов. `PASS`. [HB capture contracts](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Tests/CoreCSharpHlsRequestV2Tests.cs) дошёл до `CWHLS1017`. [Core analyzer join](../../tests/CircuitWeave.CscAnalyzerLoadOutputJoin.Tests/Program.cs) содержит сценарии PID, response/artifact pins и отсутствующих bytes. Для точного ADC run `NotRun`. | Владелец HB fixture обновляет compiler output root и generated receipt pin для текущего synthetic binding. G2 отдельно требует от HB и Core неизменённый Actual8080 ADC, ordered closure и независимые receipts Csc, generator с нулевым/ненулевым выходом и isolation. Полный точный комплект допускается, любая отсутствующая/устаревшая запись возвращает `CWHLS1017`. |
| [P1](../roadmap/RepairPlan/02-policy.md#p1) | Applied decision → run, attempt, request, snapshot, publication, обязательные checks и LegacyStrict | [RunPolicy.Smoke](../../tests/CircuitWeave.RunPolicy.Smoke/Program.cs) проверяет v1 session/result, mode substitution, обязательные поля, checks, отказы и сохранение прежней публикации. `PASS`. End-to-end applied-run `Blocked`. | Core policy/publisher должен выдавать applied-run с exact request, snapshot, run/attempt, manifest и checks по фактической операции. Сопоставить новый и архивный LegacyStrict на тех же входах, проверить null effectiveMode при недоступной authority и подменах каждого pin. |
| [P2](../roadmap/RepairPlan/02-policy.md#p2) | Чтение реально применённого режима и отказ без замены accepted state | [Studio request-bound policy](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.ToolProviders.Smoke/ContractRequestBoundPolicySmoke.cs) содержит consumer assertions. Селектор `Blocked` на `CS0117` при компиляции общего проекта. [CandidatePublicationBoundary](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/Program.cs) подтверждает сохранение last-good на текущей admission-границе. `PASS`. | Core даёт согласованный applied-run. Studio Integration и UIv2 подключают потребление в admission. Проверить совпадение всех pins и обязательных checks, отказ, `effectiveMode=null` и неизменный accepted identity при недоступной authority или stale envelope. |
| [R1](../roadmap/RepairPlan/03-retention.md#r1) | Retained checkpoint, live lease, ownership, expiry/cancel/release | [RAM replay](../../tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs) открывает exact checkpoint, отзывает synthetic ownership после прогрева и проверяет один запрос ownership на попытку, отказ и ноль записей. `PASS`. Реальная аренда `Blocked` по G1/G3. | HB authority и Core host предоставляют утверждённую deployment и управляемую точку отмены во время вызова. Проверить expiry, отзыв, смену owner и один release после EOF/исключения/отмены. Для restart/GC использовать provisioned MachineHead, HttpsAuthority или PinnedHttpsAuthority в выделенном workspace с закреплёнными current/last-good/pending roots. |
| [R2](../roadmap/RepairPlan/03-retention.md#r2) | CAS, CommitUnknown, сверка той же попытки, отсутствие повторной записи | [StudioPublication.Smoke](../../tests/CircuitWeave.StudioPublication.Smoke/Program.cs) проверяет успешный manifest CAS, устаревший digest, прежние pointer bytes и отсутствие нового snapshot. `PASS`. Реальный CommitUnknown `Blocked` по G4. | HB/Core Publishing/ToolProviders предоставляют событие сбоя после `Advance` или pointer move и до ответа. Для proposed head подтвердить ту же попытку по generation/digest и retained artifacts. Для старой, чужой и недоступной головы сохранить last-good, вернуть неподтверждённый результат и проверить ноль повторных `Advance`/GC. После restart нужен authenticated ReadProjectPin и исходное authoritative событие. |
| [X1](../roadmap/RepairPlan/04-host.md#x1) | Capabilities, несовместимый host, обязательные isolation/lease | [ReopenedStageCapabilitiesSmoke](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/ReopenedStageCapabilitiesSmoke.cs) проверяет доступность обеих SDK ветвей, отсутствие SDK, отказ при несовместимой схеме/изоляции/аренде/повторе и `publication=NotRun`. `PASS`. Live host `Blocked`. | Core host и HB authority предоставляют утверждённые SDK identity, challenge, isolated launcher и live lease. ToolProviders должен отказаться до dispatch при несовместимых pins. |
| [X2](../roadmap/RepairPlan/04-host.md#x2) | Exact typed stage result, partial, publication `NotRun` | Синтетическая capability граница проверена тестом [X1](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/ReopenedStageCapabilitiesSmoke.cs). [Backend failure reader fixture](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.ToolProviders.Smoke/Program.cs#L526) проверяет привязку snapshot; его компиляция `Blocked`. | Core host и Studio ToolProviders согласуют live G3 result с invocation, run, attempt, request, snapshot, exact stage key/digest и producer identity. Мутации каждого pin и несовместимого host дают refusal, partial сообщает только имеющиеся pins, `PublicationStatus=NotRun`. |
| [U1](../roadmap/RepairPlan/05-workspace.md#u1) | Ранний manifest refusal, свой/чужой ProjectId, отмена и supersession | [CandidatePublicationBoundary](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/Program.cs) проверяет manifest pin до observation/prepare, согласованные session/binding/documents, чужой binding и supersession. [WorkspaceReload](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.WorkspaceReload.Smoke/Program.cs) покрывает same-project reload, отказ чужого проекта, отмену и burst revisions. Оба `PASS`. | UIv2 выполняет end-to-end admission поверх связанной P2 policy и U3 authority на G4. |
| [U2](../roadmap/RepairPlan/05-workspace.md#u2) | Partial typed outcome сохраняет состояние, корректное освобождение | [CandidatePublicationBoundary](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/Program.cs) подтверждает отказ raw handoff и сохранение accepted state. `PASS`. Live G3 `Blocked`. | ToolProviders и UIv2 передают receipt X2 и verified lease. Проверить, что partial остаётся доступным в своей стадии и не открывает accepted workspace. После dispatch cancel дождаться подтверждения cleanup. |
| [U3](../roadmap/RepairPlan/05-workspace.md#u3) | Одноразовый claim, reconcile, last-good | [WorkspaceReload](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.WorkspaceReload.Smoke/Program.cs) проверяет локальные переходы и last-good. `PASS`. [Core CAS](../../tests/CircuitWeave.StudioPublication.Smoke/Program.cs) `PASS`. Authority-backed one-shot claim `Blocked`. | HB, Core Publishing и Studio предоставляют G4 exact accepted manifest, expected predecessor, attempt и claim receipt. Доставить один и тот же receipt дважды, пересечь CAS → claim с отменой и заменой head, проверить ровно один claim и сохранение last-good при conflict/unknown. |
| [SEM1](../roadmap/RepairPlan/06-semantics.md#sem1) | CFG/RAM, alias, порядок и границы итераций, reset/hold/stall | [Typed state checks](../../tests/CircuitWeave.CWINT06.PublicFrontend.Tests/TypedStateSnapshotCommitEntryChecks.cs), [RAM variants](../../tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs) и [RAM milestone](../../tests/CircuitWeave.CWINT06.PublicFrontend.Tests/StatefulRamMilestoneChecks.cs) содержат локальные oracle и trace scenarios. Общий executable остановился на split product; последующие сценарии `NotRun`. | Core владелец frontend исправляет или уточняет ожидаемый split-product input в `RamWiringChecks`. Независимый G5 verdict требует unchanged MAC, нулевой/максимальный проход, wrap, alias effect-order и reset/hold/stall traces. |
| [SEM2](../roadmap/RepairPlan/06-semantics.md#sem2) | BIR round-trip и чужой snapshot, чтение старых схем | [RAM replay](../../tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs) сохраняет и открывает checkpoint из нового store, сверяет адрес и отказывает другому snapshot с `incompatibleMemoryCheckpoint` и без записи. `PASS`. Архивные схемы `NotRun`. | Core frontend предоставляет неизменённые writer fixtures старых BIR схем вместе с source/metadata pins и expected canonical graph. Сопоставить старое чтение и выполненные эффекты с текущим writer. |
| [A1](../roadmap/RepairPlan/07-architecture.md#a1) | Ресурсы, memory ports, conflict и зависимости | [ScheduleCertificate](../../tests/CircuitWeave.CWINT06.ScheduleCertificate/Program.cs) проверяет occupancy, capacity, issue interval, recurrence и effect order. [P08](../../tests/CircuitWeave.P08.Orchestration/Program.cs) подтверждает ограничение одной lane. Оба `PASS`. | Core архитектура предоставляет общий calendar producer fixture для банков/портов и materializer, включая конфликт capacity и несовпадающий address domain. Сверить schedule и HWIR соединения. |
| [A2](../roadmap/RepairPlan/07-architecture.md#a2) | `SearchExhausted`, сертификат, HWIR/mapping pins, materializer | [P08](../../tests/CircuitWeave.P08.Orchestration/Program.cs) проверяет детерминированное исчерпание одного placement, ordered trials, отсутствие certificate, успех с большим бюджетом и отказ на другом II. `PASS`. RAM exact replay в [RAM variants](../../tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs) дальше отдельного BIR сценария `NotRun`. | Core владелец folded fixture передаёт один сохранённый план с pinned certificate/HWIR/mapping и изменяет каждый pin по отдельности. Материализатор принимает только проверенный план, отказ даёт ноль RTL/publication. RTL/elastic equivalence `EvidenceUnavailable` без независимого входа. |
| [A3](../roadmap/RepairPlan/07-architecture.md#a3) | Mapping root, occurrence, port и canonical HWIR | [HierarchyIdentitySmoke](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/HierarchyIdentitySmoke.cs) проверяет совпадение Graph v2 с HWIR для двух occurrences и отказы при подмене root, occurrence, port и родительского сигнала того же типа. `PASS`. Canonical HWIR digest по production loader `NotRun`. | Core export и Studio Integration закрепляют реальный Graph v2/fixed-bindings v4 bundle с root, двумя occurrences и разными typed ports. Открыть через loader, заменить canonical HWIR digest и проверить отказ до показа mapping. Общие cross-instance mapping и IP authority требуют producer contract. |
| [V1](../roadmap/RepairPlan/08-variants.md#v1) | Полный выбор/replay, ограниченный ordered prefix, категории стоимости | [RAM variants](../../tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs) содержит replay нескольких реализаций. [Studio review fixture](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/RamMeasurementBindingSmoke.cs) подтверждает сохранение `CandidateOnly` и diagnostic `EvidenceUnavailable`. Этот consumer `PASS`; production folded prefix/replay `NotRun`. | Core/Studio владельцы предоставляют exact folded v2 result и в том же search input управляемую остановку после известного checkpoint. Проверить order и запрет выбора prefix, выбор на complete и replay с exact certificate/HWIR/mapping, отдельные structural и estimated поля. |
| [V2](../roadmap/RepairPlan/08-variants.md#v2) | Review exact candidate, общий context, полный inventory, missing metrics/authority | [RamMeasurementBindingSmoke](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/RamMeasurementBindingSmoke.cs) проверяет context pin, binding/manifest bytes, точного кандидата, полный inventory, отсутствие catalog admission и неизменный статус. `PASS`. [EXT13](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.EXT13.Physical/Program.cs) добавляет отказ отчёта OpenSTA без TNS. Запуск `Blocked`, отсутствует assets. | EDA release owner предоставляет approved runtime provenance/SBOM и tool/collateral locks, включая OpenROAD lock и совпадающие LEF для HybridCPU. Независимый измеритель предоставляет baseline и вариант с общим context, точными candidate/inputs и всем перечнем файлов. |
| [V3](../roadmap/RepairPlan/08-variants.md#v3) | Отдельные structural/estimated/measured, независимые verdict | [Review fixture](../../../CircuitWeave-Studio-main/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/RamMeasurementBindingSmoke.cs) оставляет synthetic review `EvidenceUnavailable`, `Verification=NotRun` и `CandidateOnly`. `PASS`. Независимые verdict `EvidenceUnavailable`. | Владельцы semantic, RTL reset/hold и physical evidence поставляют три verdict для одного unchanged MAC и трёх exact candidate IDs при одинаковых target/constraints/toolchain по G5. Studio сверяет identity, единицы и показывает measured отдельно, при неполном наборе не повышает disposition. |
| [COST1](../roadmap/RepairPlan/09-cost.md#cost1) | Атрибуция, units, outcome, лимиты, побочные эффекты | [P08 collection](../../tests/CircuitWeave.P08.Orchestration/CompilerStageCollectionMetricsChecks.cs) проверяет per-call TimeSpan, counts/bytes, успех, отмену, mismatch, entry budget и отсутствие invocation fields в structural JSON. `PASS`. Реальная цепочка `Blocked`. | Core, HB и Studio предоставляют общую correlation identity и approved R1/R2 config. Для конкретного run проверить read/retain/lock/CAS duration и bytes, proposal/observed при `CommitUnknown` и инвариант authoritative outcome при отказе внешнего sink, когда sink появится. |
| [COST2](../roadmap/RepairPlan/09-cost.md#cost2) | Сопоставимый baseline и повторное измерение | `Blocked`. Сценарий ниже. | Владелец выбранной операции предоставляет measured production baseline и фиксирует request/project/snapshot, source/artifact/SDK/deployment pins, applied policy, исходный ledger и сценарий. |

### COST2 · сценарий сравнения

В выделенном authority workspace выполнить одну и ту же операцию `Open`, `Retain` либо `CommitObserved` в исходной и изменённой поставках. Для обоих рядов зафиксировать одинаковые request/project/snapshot, source и deployment pins, applied policy, начальное состояние ledger, состояние кэша и порядок вызовов. Собрать попарные duration (`TimeSpan`/ms), bytes, counts, outcome, generation и manifest. Проверить равенство результата, политики, lease/cleanup и last-good. Проверку выигрыша запускать после получения воспроизводимого baseline с этими входами.

## Выполненные команды и отложенный пакет

Команды выполнялись из корня соответствующей рабочей области. Полный пакет оставлен на отдельный запуск. Перед повтором сверить pinned SDK `11.0.101`, `git rev-parse HEAD`, `git status --short`, транзитивные project references и `obj/project.assets.json`. Фиксировать stdout и exit каждой строки.

### Команды локального пакета

Следующие селекторы и executable fixtures прошли адресно. Этот список можно повторить как отдельный локальный пакет.

```powershell
# Core
dotnet run --project tests/CircuitWeave.BridgeV3Import.Tests/CircuitWeave.BridgeV3Import.Tests.csproj --no-restore
dotnet run --project tests/CircuitWeave.BridgeV4OutputImport.Tests/CircuitWeave.BridgeV4OutputImport.Tests.csproj --no-restore
dotnet run --project tests/CircuitWeave.RunPolicy.Smoke/CircuitWeave.RunPolicy.Smoke.csproj --no-restore -- tests/CircuitWeave.RunPolicy.Smoke/Fixtures
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -- --ram-bir-replay
dotnet run --project tests/CircuitWeave.CWINT06.ScheduleCertificate/CircuitWeave.CWINT06.ScheduleCertificate.csproj --no-restore
dotnet run --project tests/CircuitWeave.StudioPublication.Smoke/CircuitWeave.StudioPublication.Smoke.csproj --no-restore -- --publication-cas
dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-restore -- --stage-collection-metrics
dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-restore -- --modulo-search

# Studio
dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.WorkspaceReload.Smoke/CircuitWeave.Studio.WorkspaceReload.Smoke.csproj -c Release --no-restore

# HB, из HardwareBridge
dotnet run --project Tests/HardwareBridge.V2.ContractTests.csproj --no-restore -- --codec-contracts
```

### Другие выполненные команды

```powershell
# Core
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore
dotnet run --project tests/CircuitWeave.CscAnalyzerLoadOutputJoin.Tests/CircuitWeave.CscAnalyzerLoadOutputJoin.Tests.csproj --no-restore
dotnet test --project tests/CircuitWeave.BridgeV3Import.Tests/CircuitWeave.BridgeV3Import.Tests.csproj --no-restore
dotnet test --project tests/CircuitWeave.BridgeV4OutputImport.Tests/CircuitWeave.BridgeV4OutputImport.Tests.csproj --no-restore
dotnet test --project tests/CircuitWeave.CscAnalyzerLoadOutputJoin.Tests/CircuitWeave.CscAnalyzerLoadOutputJoin.Tests.csproj --no-restore

# Studio
dotnet run --project tests/CircuitWeave.Studio.EXT13.Physical/CircuitWeave.Studio.EXT13.Physical.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.SchemaContract.Smoke/CircuitWeave.Studio.SchemaContract.Smoke.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -- --self-test-reopened-stage-capabilities
dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -- --self-test-ram-contract
dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -- --self-test-csharp-hls-producer-response
dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -- --csharp-hls-run-policy-smoke

# HB, из HardwareBridge
dotnet run --project Tests/HardwareBridge.V2.ContractTests.csproj --no-restore
dotnet run --project Tests/HardwareBridge.V2.ContractTests.csproj --no-restore -- --capture-contracts
```

| Проверка | Фактический результат |
|---|---|
| Core V3 и V4 import | `PASS`, 24 и 42 проверки. |
| Core RunPolicy | `PASS`, exit 0. |
| Core PublicFrontend | Executable без селектора остановился в `RamWiringChecks.Run`, строка 38, `Valid split product rejected`. `--ram-bir-replay` прошёл, включая отказ при смене snapshot и отозванном ownership. |
| Core ScheduleCertificate | Исходный тест считал issue interval 2 неподдерживаемым. Fixture теперь проверяет успешный старт через 2 цикла и отказ через 1 цикл при непересекающейся occupancy. Повторный запуск `PASS`. |
| Core StudioPublication `--publication-cas` | `PASS`, exit 0. |
| Core P08 | Оба селектора `PASS`. Первый запуск metrics выявил оставшийся активным token в новом тесте. Повтор прошёл после исправления fixture. |
| Studio CandidatePublicationBoundary и WorkspaceReload | `PASS`. CandidatePublicationBoundary прошёл 34 на исходном состоянии, 38 после workspace assertions, 39 после review, 47 после capabilities и 52 после hierarchy. WorkspaceReload повторно прошёл на Studio `431bc2186155c2e870168dfaeb6a42c1bc845fe9`. |
| Studio EXT13.Physical и SchemaContract | `Blocked`, `NETSDK1004`, отсутствует `obj/project.assets.json`. Проверка EXT13 ожидает отказ `InvalidDataException` по контракту projection. |
| Studio ToolProviders selectors | `Blocked`, `CS0117` для `RequestUsesGeneratorAttestation` и `ValidateRequestToolchain`. Новый capability test перенесён в CandidatePublicationBoundary и прошёл там. |
| HB default и `--capture-contracts` | `FAIL`, exit 1. В `CoreCSharpHlsRequestV2Tests` synthetic capture не передаёт compiler output root и generated receipt pin, отказ `CWHLS1017`. Default успевает выполнить codec assertions. |
| HB `--codec-contracts` | `PASS`, exit 0. |
| Core analyzer | Без каталога run достигнута проверка аргумента `Pass the exact 8080 run directory`. Сценарий ADC `NotRun`. Нужны утверждённые bytes run `20261208T135056703Z-3108c7684ad5480b90d37dff18d60730` и input inventory из [fixture](../../tests/CircuitWeave.CscAnalyzerLoadOutputJoin.Tests/Program.cs). |
| Core `dotnet test` для трёх executable проектов | Exit 0 без исполнения сценариев. |

После исправления split product повторить Core PublicFrontend без аргументов. После обновления HB synthetic capture повторить `--capture-contracts`. После восстановления согласованной конфигурации ToolProviders повторить три существующих селектора из таблицы команд. После provision assets повторить EXT13. Для ADC join передать утверждённый каталог run как единственный аргумент executable. Команды для G1–G5 зависят от утверждённых входов и конфигурации из матрицы.

## Вклад исполнителей

| Исполнитель | Работа |
|---|---|
| `capture` | H1–H3. Capture/importer, новый лимит Core V3, запуски V3/V4 и диагностика HB capture fixture. |
| `policy_retention` | P1–P2/R1–R2. Сверка policy и protected retention, запуск Core RunPolicy. |
| `host_workspace` | X1–X2/U1–U3. Сверка workspace smokes, четыре assertions CandidatePublicationBoundary, запуски двух Studio fixtures. |
| `sem_arch` | SEM1–SEM2/A1–A2. Сверка BIR/RAM/certificate fixtures и фиксация исходного сбоя PublicFrontend. |
| `variants_mapping` | A3/V1–V3. Сверка evidence fixtures, сценарий отсутствующего TNS и диагностика missing assets. |
| Основной исполнитель | Журнал, матрица, HB schema/options, R1/SEM2 replay, R2 CAS, A1 issue interval, A2 modulo budget/certificate, COST1 collection telemetry, Studio capabilities/hierarchy/review и итоговая проверка. |

## Изменённые файлы задания

- Core. `docs/TEST_TODO.md`, `docs/current/REPAIRPLAN_QA_HANDOFF_20261221.md`, `tests/CircuitWeave.BridgeV3Import.Tests/Program.cs`, `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/{Program,RamVariantPipelineChecks}.cs`, `tests/CircuitWeave.CWINT06.ScheduleCertificate/Program.cs`, `tests/CircuitWeave.P08.Orchestration/{Program,CompilerStageCollectionMetricsChecks}.cs`, `tests/CircuitWeave.StudioPublication.Smoke/Program.cs`.
- Studio. `tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/{Program,RamMeasurementBindingSmoke,ReopenedStageCapabilitiesSmoke,HierarchyIdentitySmoke}.cs`, `tests/CircuitWeave.Studio.EXT13.Physical/Program.cs`.
- HB. `Tests/{BridgeIndexV2Tests,BridgeIndexV2TestHost}.cs` внутри HardwareBridge.

## QA · U3 / P2 · 21.12.2026

Срез Core 4cb3a906dcc93ebaf9a6ec1f2e11b905e42afbd8, Studio 2ef8657d5d53f7922f081dff81f9b894adcee962, HB 4f464621160539522c2f07d40134b8a19c8b6cf8. Проверки выполнены на рабочих деревьях с незакоммиченными изменениями. WinUI исключён.

### Фактические команды

Из Core

```powershell
dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -- --committed-frame
dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -- --policy-refusal-v3
dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -- --policy-refusal-v3 $fixture
dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -- --compile-service-checks
dotnet run --project tests/CircuitWeave.RunPolicy.Smoke/CircuitWeave.RunPolicy.Smoke.csproj --no-restore -- tests/CircuitWeave.RunPolicy.Smoke/Fixtures
```

Все итоговые запуски PASS, exit 0. fixture обозначает абсолютный каталог Studio tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/Fixtures/PolicyV3Synthetic. Экспорт создаёт новые файлы и требует пустого каталога. Промежуточные два запуска compile-service-checks завершились exit 1 из-за устаревших ожиданий отмены и исключений. Fixture исправлен под текущие ответы API, повтор прошёл. Компилятор сообщил CS8604 и CS8619 в существующем Program.cs.

Из Studio

```powershell
dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -- --csharp-hls-run-policy-smoke
```

Первый PASS, exit 0, 75 проверок в последнем запуске. Ранее 62 и 71 до расширения. Второй Blocked, exit 1, CS0117 для ReadCapturedArtifacts, RequestUsesGeneratorAttestation и ValidateRequestToolchain в старых тестах. P2 проверен через отдельный smoke с синтетическими отказами, созданными кодом Core. Стандартный Core RunPolicy проверяет общие лимиты, включая строки 128/129. Полная граница 128/129 для v3 не запускалась.

### Остаток

U3 локально проверены кадр и разделение каналов, отказ по pins и лимиту, одноразовый claim и Dispose, отмена до claim, чтение частного файла с MAC. Успешный HB reconciliation с исходным exception, тем же workspace/slot, обеими точками UI, pinned open и проверкой числа CAS — Blocked. Владелец HB/Studio должен предоставить утверждённый SDK с ReconcilePhysicalVariant, доверенный SHA и authority. Реальные WSL isolation, потеря каналов после flush, обрыв до flush, cleanup, подмена inventory, закрытие сессии и сохранение last-good на полном маршруте — NotRun. Для них нужны закреплённые producer и изолированная конфигурация Core/Studio. Независимые свидетельства EvidenceUnavailable.

### Изменения

Core tests/CircuitWeave.CWINT05.Cli/{Program,CompileServiceChecks,CommittedFrameChecks,PolicyRefusalChecks}.cs. Studio tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/{Program,CommittedResponseSmoke,PendingRamSaveSmoke,PolicyV3SyntheticSmoke}.cs, файл проекта и Fixtures/PolicyV3Synthetic/*.json. Обновлены TEST_TODO.md и этот журнал. Production не изменялся в рамках проверки.

### Дополнение · U3 / V2 · 21.12.2026

После чтения очереди обнаружен дополнительный запрос v5/v6 и OpenROAD. Из Studio выполнены

```powershell
dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -- --openroad-inventory
```

PASS, exit 0. Итоговый первый запуск дал 87 проверок, второй дал 4. Новый файл HostReceiptV6Smoke.cs проверяет синтетические host receipts v5/v6 и обход 4096/4097 элементов с отменой. Ранее первый запуск дал 75 проверок до добавления v6.

Полный CaptureAsync с 512/513 файлами и пропажей файла после хеширования NotRun, нужен утверждённый OpenROAD runtime lock и поставка. Реальные folded export, scalar, packed, scheduled, сохранение и повторное открытие RAM с v6 Blocked до предоставления закреплённого producer, изолированной конфигурации и артефактов. Владелец Studio/EDA для runtime, Core/Studio для handoff. Полная проверка не заменяется проверкой MatchesResponse.

## QA · U3 stdin, discovery и receipt v7 · 21.12.2026

Core 9807283cf53261c8f831c1a2c0bc13add31d4071, Studio e750c359641df17a28bafda25a671a2debc297a8. Выполнены адресные проверки на рабочих деревьях. WinUI исключён.

Из Core

```powershell
dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -- --delivery-pipe
```

PASS, exit 0. Проверены точные 32 байта и EOF, отказ при 0/31/33 байтах. Реальный Core ConsumeDeliveryKey вызван в дочернем процессе с синтетическим stdin. Probe на Windows вернул exit 2 без вывода. Первая параллельная попытка Core завершилась exit 1 без сохранённой диагностики, повтор прошёл. Компиляция сообщила существующие CS8604 и CS8619.

Из Studio

```powershell
dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore
```

PASS, exit 0, 102 проверки. Реальный WslCgroupProcessRunner проверен с IToolProcessRunner без запуска WSL. Проверены старый stdin и delivery-v1, точная последовательность дескрипторов и ключа, очистка буфера, отсутствие ключа в argv/env и cleanup, отказ на неверной длине. Receipt v7 проверен на синтетических байтах UTF-8 и границах префикса.

### Остаток

Полный профиль v5, положительный Linux discovery, старый CLI и повреждённые ответы discovery, отмена до CAS и обход probe для v2–v4 требуют интеграционного прогона с утверждёнными CLI/launcher. Профиль без capture, отсутствие ключа на диске и у дочерних инструментов, потеря stdout и cleanup на WSL Blocked до предоставления такой поставки. Для v7 реальное сохранение и открытие RAM, конфликт байта, неверный MAC/manifest, OutputTruncated, отмена, last-good и отсутствие повторного CAS NotRun. Владелец Core/Studio предоставляет закреплённый producer, launcher и изолированные входы. Синтетическая проверка MatchesResponse не подтверждает полный admission.

Изменены Core tests/CircuitWeave.CWINT05.Cli/{Program,DeliveryPipeChecks}.cs и Studio tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/{Program,HostReceiptV6Smoke,DeliveryLauncherSmoke}.cs. Production не изменялся в рамках проверки.
## QA · U3 publication session, File.Move recovery и A3 GraphV2 · 21.12.2026

Рабочие срезы Core 5090d7faafd11019e8905f24dfce3ca3ce1d65c2 и Studio 858fb74045a250144362ef450261c000c2ad3ff0. В Studio перед прогоном были изменения production StudioHierarchyValidator и ObjectInspector, а в Core — изменения roadmap документов. Они сохранены.

Команды

~~~powershell
dotnet run --project tests/CircuitWeave.StudioPublication.Smoke/CircuitWeave.StudioPublication.Smoke.csproj --no-restore
dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -- --openroad-inventory
wsl.exe -d Ubuntu-24.04 -- dotnet --info
~~~

Первая команда PASS, exit 0. Reflection вызвал ConfirmPointerAfterMoveErrorAsync с идентичными до и после pointer bytes, synthetic Move IOException и без исходного descriptor. Результат остался CompilerPublicationUnconfirmedException, как ожидается для Windows неоднозначности. Studio основной smoke PASS, exit 0, 118 checks. OpenROAD inventory PASS, exit 0, 4 checks.

GraphV2 smoke проверяет matching Clock/Reset, все шесть несовпадений parent Clock/Reset к child Data/Channel/Memory и InOut root refusal. PublicationSession smoke удерживает реальный private stage и вызывает ObserveOnceAsync. Проверены nonce, точный request/pointer digest, единственное наблюдение, pre-cancel и supersession с удалением старого stage. До теста два промежуточных прогона выявили несовпадение числа reflection-параметров и отсутствие регистрации synthetic stage, после настройки тестового fixture итоговый запуск прошёл.

WSL перечислил Ubuntu и Ubuntu-24.04, но последний вызов завершился exit 1: /bin/bash: dotnet: command not found. Linux statx identity, hardlink/symlink, rename identity, EINTR/EAGAIN retries, substitution during VerifyAsync, common deadline и cancellation остаются NotRun. Нужен утверждённый .NET SDK в Ubuntu-24.04. Concurrent ObserveOnce, close during read и cleanup error также NotRun, production test seam не предоставлен. Владелец Core для Linux publisher и Studio для session lifecycle. Изменён тест tests/CircuitWeave.StudioPublication.Smoke/Program.cs и перечисленные Studio smoke fixtures. Production не редактировал. WinUI исключён.

## QA replay · latest TEST_TODO requests · 21.12.2026

Observed revisions before logging: Core `c1a77a3e69e5871b8b0c42eb4deb4e727ea6ea37`, Studio `edea1ecc7c68bde130fcee215d20021ac5f79299`. `git status --short` was empty in both repositories. No source or test files were changed in this replay.

| Request | Command and result | Status / missing evidence |
|---|---|---|
| P15 isolated docs replay | `git worktree add --detach $path HEAD`; in isolated worktree `python tests/CircuitWeave.P15.DocAudit/audit.py --root . --live`; `python -m unittest discover -s tests/CircuitWeave.P15.DocAudit -p test_doc_audit.py -v`; worktree removed | PASS at current Core HEAD; live links audit PASS; 2/2 tests PASS. No sibling repositories were available to the isolated checkout. |
| SEM1 bounded Roslyn | `dotnet run --project tests/CircuitWeave.CWINT06.BoundedRoslyn/CircuitWeave.CWINT06.BoundedRoslyn.csproj --no-restore` | Blocked before test cases. Mandatory preflight lacks approved `artifacts/processor-20261114/addword-immediate-golden-oracle-20261124/{input/HybridCPU_ISE.dll,output/golden-vectors.txt,oracle.json}`. All requested BranchValue, induction, for/while and negative-step cases remain NotRun; owner Core must provide the pinned oracle package. |
| A3 existing hierarchy boundary | `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore` | PASS, exit 0, 118 checks. Confirms pre-existing matching Clock/Reset and incompatible parent Clock/Reset to child Data/Channel/Memory plus root InOut refusals. Does not cover the new 1024/1025 pins, duplicate key, externalPort mismatch, valid/ready, or same-module occurrence/focus/page requests. |
| A3 ObjectInspector projection | `dotnet run --project tests/CircuitWeave.Studio.ObjectInspector.Smoke/CircuitWeave.Studio.ObjectInspector.Smoke.csproj --no-restore` | Blocked, exit 1, NETSDK1004: test project's `obj/project.assets.json` is absent. No restore was run. Studio owner to run after approved restore/assets are available, adding occurrence-specific valid/ready, internal wire, stale selection and page reset coverage. |
| A2 scheduling verifier | No command run | NotRun. The newly appended request needs focused tests for invalid kind, zero-separation EffectOrder, producer-mismatched Value delay, invalid graph ID, verifier rejection, cancellation at 16384 edges and preservation of existing certificates. Core test owner. |

The main checkout also ran `python tests/CircuitWeave.P15.DocAudit/audit.py --root . --live` (PASS) and the same unittest command (2/2 PASS). The isolated replay was repeated against current HEAD after detecting that the branch tip had advanced during the first isolated run; only the second replay is considered current evidence. Full RepairPlan batch remains deferred. No WinUI project was inspected, built, tested, or launched.

## QA replay · newly appended A1 requests · 21.12.2026

Observed Core HEAD before this documentation update: `2c36f8930d2a255cb76c081627f0f63278c26353`. At final status, Core shows the two documentation edits plus a separate modification in `src/CircuitWeave.Orchestration/ModuloScheduling.cs`; that production change was not made or inspected as part of this QA replay and was preserved. Studio HEAD remains `edea1ecc7c68bde130fcee215d20021ac5f79299`, with clean status.

| Request | Command and result | Status / missing evidence |
|---|---|---|
| A1 allocation and time domains | `dotnet run --project tests/CircuitWeave.CWINT06.ScheduleCertificate/CircuitWeave.CWINT06.ScheduleCertificate.csproj --no-restore` — PASS, exit 0; verifier reports 21 refusal cases. `dotnet run --project tests/CircuitWeave.Architecture.Smoke/CircuitWeave.Architecture.Smoke.csproj --no-restore` — PASS, exit 0. | Existing tests prove generic certificate refusal and strict bindings only. They do not prove same-opcode/different width/sign initial RAM placement, deterministic pool ID/lane replay, concurrent independent lane allocation, TemporalAllocation cancellation, unrepresentable SSP ready cycle, or EnabledCycles/ClockCycles independence. New focused scenarios remain NotRun; owner Core orchestration/scheduler. |
| A1 SSP adapter | No SSP runtime command run; adapter source reports `SSPAdapter=NotImplemented`. | NotRun. Required exact executable/configuration pin and input/response fixture are absent. Once supplied, cover LF/CRLF, indentation, comment-only header, suffix/duplicate/digest/order refusal, large response cancellation, and prior certificate digest preservation. Owner Core CLI/EDA. |

No restore or package-wide run was performed. These results do not close A1. Older A3/SEM1/A2/P15 residuals recorded in the previous replay remain as stated.

## QA replay · latest TEST_TODO additions · 21.12.2026

Observed revisions remained Core `2c36f8930d2a255cb76c081627f0f63278c26353`, Studio `edea1ecc7c68bde130fcee215d20021ac5f79299`. Core already contained user changes in RepairPlan 05–08 and `ModuloScheduling.cs`; Studio already contained changes in `CSharpHlsRamStructuralV3.cs`, `StudioRankedRamReader.cs`, and `CSharpHlsProducerHost.cs`. Those files were preserved and not edited. This replay only appended documentation.

| Request | Command and result | Status / missing evidence |
|---|---|---|
| A1 clarified Linux SSP | No `--schedule-circt` command run. The request names `CSharpHlsCompileService.Solve` / `CirctSspRunner.ScheduleAsync`. | Native NotRun. No pinned CIRCT executable, approved Linux configuration, or schedule fixture was present. A1 remains open despite correcting the earlier mistaken inference from a test's `SSPAdapter=NotImplemented` output. |
| A2 cancellation during graph preparation | `dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-restore` — PASS, exit 0. Output includes `A2 modulo search budget and certificate PASS`. | Existing budget/certificate/cancellation checks passed. The newly requested fixed 32-resource/128-operation/512-dependence cancellation during preparation and ExploreIntervals was not established by this output; exact scenario remains NotRun. |
| U3 Windows v5 lost stdout / committed prefix and reopen | `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore` — PASS, exit 0, 118 checks. | Existing CommittedResponseSmoke/HostReceiptV6Smoke are synthetic consumer tests (prefix digest/version binding, sample refusal/cancel last-good). They do not execute the specified Windows v5 end-to-end admission, observe lock release/reopen count, prove max four reopen attempts, cancellation during retry, or prove no second CAS. Those remain NotRun; needs approved v5 producer and pinned files. |
| U3 full stdout committed.v2 / pending / v6-v7 | Same Studio boundary smoke PASS as above. | Does not establish producer success with full stdout and absent/single pending file, conflict/MAC-manifest cases through real admission, pending recovery refusal for empty/partial stdout, or v6/v7 reopen. NotRun; needs the same pinned route and fixtures. |
| V1 ranked publication validator | No direct ranked inventory command or focused test was available. | NotRun. Current checkout has user changes in the ranked Core/Studio production files; they were preserved. Need tests for reordered successes/refusals, cross-group duplicates, omitted nondominated/included dominated rows, stable equal-cost order, interleaved results, 259 rows, and same six structural costs across live v3 and ranked/v1. Owner Core/Studio test maintainers. |
| Core CLI suite observation | `dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore` — FAIL, exit 1. The run reached an unhandled assertion at `tests/CircuitWeave.CWINT05.Cli/Program.cs:2891`: “CW-INT-05 integration: request v13 must bind captured analyzer dependencies, project LangVersion/outputType, generator inputs and generated-source lineage in its compiler digest”. | No production/test edits were made in response. This is a separate observed failure, not evidence for the fresh U3/V1 cases; owner Core to triage the v13 fixture/assertion. |

Other passing command: `dotnet run --project tests/CircuitWeave.Architecture.Smoke/CircuitWeave.Architecture.Smoke.csproj --no-restore` — PASS, exit 0. Full RepairPlan batch remains deferred. No Studio WinUI project was inspected, built, tested, or launched.

## QA replay · V1 ranked ordering addendum · 21.12.2026

The latest queue addition asks for Core `StudioRankedPublication → ValidatePublishedInventory` ordering/selection and Studio live/reopen consistency against Core `OrderFront`. `rg` across current test sources found no direct test call to `ValidateRankedSelection`, `OrderFront`, or `RankedPublication`; the already-run general Studio smoke does not exercise these claims. No new command was run for this exact row. Status is NotRun, owner Core ranked publication verifier/CLI and Studio ToolProviders. Required fixture must include mixed accepted/refused rows, Pareto loser, second-priority winner, equal declared metrics with ordinal tie-break, dominated low-name row, contradictory/overflowing loser counters, and proof that mismatch refuses without replacement. Existing user edits in `src/CircuitWeave.Cli/CSharpHlsCompileService.RankedPublication.cs`, `src/CircuitWeave.Studio.Integration/StudioRankedRamReader.cs`, and `src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs` were preserved.

## QA replay · latest H2/H3, R1/R2, U3, A3 requests · 21.12.2026

Observed revisions before this report: Core `df4edbce4ede09244d9b0f2e9ae9987c50ca5587`; Studio `f8ce6fc3569f674e178fff9b2d245a7d60613ba5`. Both worktrees contained extensive user edits in capture/retention/publication/generator-route/GraphV2 source and UIv2. No production files were edited by QA. `CircuitWeave.Studio.WinUI` was not inspected or invoked.

| Request group | Actual check | Status / next required evidence |
|---|---|---|
| H2/H3 v13 generatedRequestRead and positive attested digest | `dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore` | FAIL, exit 1 at `Program.cs:2891`: expected diagnostic/digest behavior is not established; exception is “request v13 must bind captured analyzer dependencies, project LangVersion/outputType, generator inputs and generated-source lineage in its compiler digest”. The fixture currently reaches `GeneratedSourcesAttached`, then assertion fails. Core owner to fix/clarify fixture and assert diagnostic `CWHLS1017`, then add positive canonical attestation/receipt case. |
| H3 Studio route receipt / retained handoff | `dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore` | Blocked at compile, exit 1, CS0117 in `ContractRequestBoundPolicySmoke.cs:756` and `Program.cs:1448+`: stale references include missing `ReadCapturedArtifacts`, `RequestUsesGeneratorAttestation`, and `ValidateRequestToolchain`. Receipt byte limit, isolation digest branch duplication, capture depth/node/source budgets and retained handoff v2/v3 validations remain NotRun. ToolProviders test owner. |
| H3 observation bundle size/race limits | No exact bundle-size/race test run | NotRun. Needs pinned coordinator→Studio fixture exercising request/manifest/attestation/aggregate ZIP budgets and lstat/open/read growth races without partial publish. Owner Core/Studio route integration. |
| R1/R2 authority lifecycle and ledger reconciliation | No HB authority-backed test run | NotRun. The newly queued sweep, lease, acquire/renew/reconcile/release cases require authority backend/runtime plus controlled remote Read/Advance fault points and synchronized races. Owner HardwareBridge and Studio integration. Current Core/Studio smoke evidence does not establish one-advance semantics, ownership, expiry, generation/digest or no-delete guarantees. |
| U3 Windows/Linux publication, CommitUnknown, delivery pipe v5 and variant/RTL lineage | `dotnet run --project tests/CircuitWeave.StudioPublication.Smoke/CircuitWeave.StudioPublication.Smoke.csproj --no-restore` — PASS, exit 0. | Generic publication/trace/provenance smoke passed, not the new filesystem identity cases. Linux WSL previously has no .NET SDK; no approved native x64/arm64 fixture was present. NTFS FileId/hardlink/reparse/Move races, nine-field opt-in envelope, variant set and attach-rtl-lineage, v5 delivery-lock/ClaimAsync, held witness/inventory and StageAndMoveAsync race cases remain NotRun. Owner Core publisher + Studio/HardwareBridge delivery. |
| A3 GraphV2 and ObjectInspector occurrences | `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore` — PASS, 118 checks. | Previous structural clock/reset refusal checks passed. New ProjectValidated/reopen valid-ready top/child and two-occurrence fanout/Focus/paging/stale/cancel cases were not asserted; remain NotRun. Studio owner. |
| P15 isolated Core check | Detached worktree at Core `df4edbce`, `python tests/CircuitWeave.P15.DocAudit/audit.py --root . --live`; `python -m unittest discover -s tests/CircuitWeave.P15.DocAudit -p test_doc_audit.py -v` | PASS: documentation links PASS; 2/2 unit tests. Temporary worktree removed. |
| Workspace reload boundary | `dotnet run --project tests/CircuitWeave.Studio.WorkspaceReload.Smoke/CircuitWeave.Studio.WorkspaceReload.Smoke.csproj -c Release --no-restore` | PASS, exit 0; synthetic loader only, no RTL verification. Does not close the new GraphV2/ObjectInspector or filesystem races. |

No restore or package-wide run was performed. These results leave the listed native/authority/fault-injection rows open; no production implementation was altered by this replay.

The final appended A2 row explicitly says not to create or run tests for `RequireBoundaryUses` / `CSharpHlsRamWritebackReader` full-BIR v4–v9 boundary-use validation. It is recorded NotRun by that request. Existing broad smoke output is not counted as coverage for this contract.

## QA 21.12.2026 · обработка новых запросов

Ревизии в ходе работы изменялись параллельно. Наблюдавшиеся в конце Core `ed27586fd7d651fc310fa477c7eb666cd29fe0e2`, Studio `dad1831699c326ba9bd4bd118fe7c5efe66fc96d`. Существующие пользовательские изменения сохранены. Синтетические signatures и receipts проверяют только поведение потребителя.

| Запрос | Фактическая проверка | Результат и остаток |
|---|---|---|
| H3 v13 и inventory | `dotnet build tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1`, затем `dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore --no-build -- --generator-inventory-checks` и без аргументов | PASS, оба запуска exit 0. Обновлены фикстуры подписанного v13/v11 и независимых pins. Inventory проверяет отсутствие pin, дубликат, неверный SHA, лимит и отмену. Реальная поставка и native evidence остаются NotRun. |
| A2 RequireSharedUses | `dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` | PASS, exit 0. Синтетические mixed units и отказы origin, operand, type, opcode, phase, duplicate и ReadyAfter. Checkpoint 1024/1025 и last-good NotRun. |
| U3 session и stage | `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1`, затем `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` | PASS, exit 0, 136 checks. Synthetic проверяет defensive copies v5–v7, порядок approval, отмену и Windows stage ownership/delete. Использованы ранее собранные зависимости, полная пересборка NotRun. Реальные publication/reopen, Move fault injection, ACL и race сценарии остаются NotRun. |
| V2 activity | `dotnet build tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -m:1 -nr:false -p:EnableSourceLink=false -p:UseSharedCompilation=false -p:Optimize=false` | Первый запуск FAIL CS0103/CS0246 в новых тестах из-за отсутствующего using, исправлено. Повторный запуск выполняется. Реальные Icarus/EDA входы и measured evidence остаются EvidenceUnavailable. |
| Новые H1/H3 и U3 | CopyProjectTreeAsync 100000/100001, подмена staged inputs и RemoveStageContents race | NotRun. Нужны управляемые точки синхронизации, подтверждённые SDK/generator inputs и отдельный Windows fixture. Владелец Studio ToolProviders QA. |

Предыдущие промежуточные запуски CWINT05 обнаружили устаревшие pins и ожидания тестов, после обновления полная проверка выше прошла. Промежуточный Candidate smoke сначала завершился ошибкой старой фикстуры PendingRamSave и затем session approval, фикстуры обновлены. Сборка ToolProviders с оптимизацией остановлена вручную после длительной компиляции. WinUI не читался и не запускался. Полный пакет RepairPlan не запускался.

## QA · активная обработка следующей очереди

Заняты V2 activity, A3 hierarchy и отдельный запрос из последних H1/H3/X1. Параллельные пользовательские изменения сохраняются. Результаты будут добавлены ниже после адресных запусков.

## QA · V2 и новые запросы A3 · 21.12.2026

Наблюдавшиеся HEAD Core `4be54da71802658339b7227403e2f5cbb2c7bb9d`, Studio `474edeb732518f7a9b7ac661c5b707dea2c18ac1`. Репозитории менялись параллельно, пользовательские изменения сохранены.

| Запрос | Фактические команды и результат | Остаток |
|---|---|---|
| V2 activity и Yosys | `& 'C:/Program Files/dotnet/sdk/11.0.101/Roslyn/bincore/csc.exe' "@$env:TEMP/cw-v2-qa/build3.rsp"`, затем `dotnet "$env:TEMP/cw-v2-qa/qa.dll"` — PASS, exit 0. Синтетические проверки `VerifiedActivityGuardSmoke`, `VerifiedActivityCompatibilitySmoke`, `YosysRuntimeAdmissionSmoke` используют ранее собранные Release DLL ToolProviders и net11.0 reference assemblies. Проверены отказы при отсутствии receipt, подмене VCD у неподтверждённого snapshot, отказе approval, отмене, legacy digest, отсутствующих файлах и неверных pins. | Это изолированный запуск с временным response-файлом и ранее собранными DLL. Неподтверждённый snapshot отказывает до проверки отдельного testbench pin. Успешный capture, реальная Icarus receipt и measured evidence остаются EvidenceUnavailable. Новые тесты подключены к `--openroad-verified-activity-guard-smoke`. |
| V2 большая сборка | `dotnet build tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -m:1 -nr:false -p:EnableSourceLink=false -p:UseSharedCompilation=false -p:Optimize=false` — прервана вручную после нескольких минут. | Компиляция началась до исправления недостающего аргумента `OpenRoadWslRuntimeProfile` и добавления Yosys smoke. Финальная сборка проекта с текущими файлами NotRun. |
| A3 Studio hierarchy | `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1`, затем `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, exit 0, 140 проверок. Добавлены отказы output parent, ширины, signedness и отсутствующего parent port. | Использованы ранее собранные зависимости. Прямые проверки Core HwirStudioHierarchyProjection и штатный экспорт Graph v2 остаются NotRun. |
| H1/H3/X1 и U3 новые запросы | Адресные проверки race, пределов каталога, staged inputs и transport не запускались. | NotRun. Нужны управляемые точки синхронизации, подтверждённые SDK/generator inputs и Windows fixture. Владелец Studio ToolProviders QA. |

Субагенты подготовили Yosys admission, V2 адресный запуск и A3 hierarchy. Тестовые входы синтетические. Проект WinUI не читался, не собирался и не запускался.

## QA · активная обработка запросов

Заняты A2/Core, U3/Studio и H1/H3/X1/ToolProviders. Тестовые файлы распределены между исполнителями. Действующие пользовательские изменения сохраняются.

## QA · новые адресные проверки · 21.12.2026

Зафиксированы Core HEAD `786a0dd2fef9e45e2b284955489db39fdf743e69` и Studio HEAD `474edeb732518f7a9b7ac661c5b707dea2c18ac1` в начале работы. Production-файлы содержали пользовательские изменения, они сохранены.

| Запрос | Тест, команда и результат | Непроверенные условия |
|---|---|---|
| X1 runtime inventory | `tests/CircuitWeave.Studio.ToolProviders.Smoke/RuntimeInventoryBoundsSmoke.cs` проверяет синтетические пути traversal/root/colon/backslash, регистровую коллизию, пустой inventory, длину ±1, отмену и успешную точную длину. Изолированная сборка `& 'C:/Program Files/dotnet/sdk/11.0.101/Roslyn/bincore/csc.exe' "@$env:TEMP/cw-lease-qa/build.rsp"` и `dotnet "$env:TEMP/cw-lease-qa/CircuitWeave.Studio.ToolProviders.Smoke.dll"` — PASS, exit 0. Использованы ранее собранные Release DLL и временный response-файл. Добавлен selector `--runtime-inventory-bounds-smoke`. | File/count/total пределы и доказательство отказа до хеширования остаются NotRun. |
| A2 shared uses | В `tests/CircuitWeave.P08.Orchestration/SharedUseChecks.cs` добавлена проверка отмены. `dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` — PASS, exit 0. | Суммарная проекция RAM schedule 1024/1025 и ProfileLimitRefused остаются NotRun. Нужен полноценный RAM loop и transaction-state fixture. Владелец Core QA. |
| A3 Studio hierarchy | `tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/HierarchyCancellationSmoke.cs` проверяет отмену до чтения повреждённого графа. `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` и `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, 141 проверка. | Использованы ранее собранные зависимости. Прямой Core projection и Graph v2 export остаются NotRun. |
| V2 ToolProviders | `dotnet build tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -m:1 -nr:false -p:EnableSourceLink=false -p:UseSharedCompilation=false -p:Optimize=false` запущен, компиляция продолжается. | Итог полной сборки на момент записи неизвестен. Сборка началась до добавления нового runtime inventory selector, для него проведён отдельный запуск выше. |

Другие открытые H1/H3/X1, U3 и V2 сценарии перечислены выше в очереди и сохраняют статус NotRun или EvidenceUnavailable согласно требуемым входам. В работе участвовали субагенты Core, Studio и ToolProviders. WinUI не читался, не собирался и не запускался.

## QA · проверка очереди после сборки · 21.12.2026

Сборка `dotnet build tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -m:1 -nr:false -p:EnableSourceLink=false -p:UseSharedCompilation=false -p:Optimize=false` завершилась PASS, exit 0, 0 предупреждений, 0 ошибок, 8:24. Она началась до добавления selector runtime inventory. Из Studio выполнено `dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore --no-build -- --openroad-verified-activity-guard-smoke` — PASS, exit 0, синтетические guard и legacy digest. Подтверждение реального Icarus и measured evidence остаётся EvidenceUnavailable.

В очереди остаются новые U3 private-file/v2 и v8, A2 ограничения графа и SEM1 induction helper. Адресные тесты этих новых условий в данном прогоне не запускались, статус NotRun. Нужны fixture оригинальной попытки и управляемые сбои Move для U3, полный RAM schedule fixture для A2, тесты interpreter/lowering для SEM1. Владельцы соответственно Studio/Core QA, Core architecture QA и Core frontend QA. Пользовательские изменения сохранены.

## QA · активная обработка U3, A2 и SEM1

В работе независимые проверки U3 private-file/v2 и v8, A2 ограничений расписания и графа, SEM1 induction helper. Пользовательские изменения сохранены, результаты будут записаны после запусков.

## QA · U3, A2, SEM1 и реестр RepaiePlanErrorsTask

Проверен `docs/roadmap/RepaiePlanErrorsTask/README.md`. Это реестр открытых критериев и зависимостей, а не перечень подтверждённых дефектов. Существующие пользовательские изменения Core и Studio сохранены. Новые тесты в этом проходе не добавлены.

| Критерий | Фактический результат и остаток |
|---|---|
| SEM1 | Из Core выполнено `dotnet run --project tests/CircuitWeave.CWINT06.BoundedLoop/CircuitWeave.CWINT06.BoundedLoop.csproj --no-restore -p:UseSharedCompilation=false` — FAIL, exit -532462766, assertion `Program.cs:839`, ожидался отказ HWR0610 для byte N=16 post-loop expression. Это существующий сценарий, он не проверяет запрошенный induction helper с conditional. Причина расхождения не установлена, владелец Core frontend QA. |
| A2 | Требуемые суммарные 1024/1025 и 16384/16385 остаются NotRun. Existing SharedUseChecks не доказывают границы полного графа. Нужен валидный RAM loop и transaction-state fixture, владелец Core architecture QA. |
| U3 | Existing HostReceiptV6Smoke содержит часть private-file/v2 и отказов stdout, но Move identity, потерянное подтверждение и проверка HMAC оригинальной попытки остаются NotRun. Требуются управляемый fault injection и fixture ключа исходной попытки, владелец Core/Studio publication QA. |
| Реестр H1–H3, P1–P2, R1–R2, X1–X2, A3, V1–V3, COST1–COST2 | Дополнительные адресные тесты не созданы и не запущены. Позитивные G1–G5, авторитетные receipts и production baseline требуют внешних входов, перечисленных в реестре. Остальные доступные локальные ветви требуют отдельной реализации тестов. Владельцы указаны в реестре. |

Три субагента и отдельный агент по реестру провели сверку, но новых проверок не представили. Полный пакет не запускался. Studio WinUI не читался, не собирался и не запускался.

## QA · активная обработка CWINT06, U3, A2 и реестра

Проверяются диагностический отказ CWINT06 и доступные синтетические границы U3, A2 и локальных критериев RepairPlan. Рабочие деревья содержат пользовательские изменения, они сохраняются.

## QA · продолжение CWINT06, U3, A2, SEM1 и RepairPlan

Заняты CWINT06/SEM1, Core schedule A2, Studio committed frame U3 и Core applied policy. Параллельные пользовательские изменения сохраняются. Результаты будут внесены после адресных проверок.

## QA · продолжение разбора CWINT06 и новых задач · 21.12.2026

CWINT06: воспроизведено, что `LoopPairReturnExpression16` допускается без диагностики. Production budget — 256 HWIR nodes, N=16 не превышает его. Тест ожидал HWR0610 без измерения фактического размера графа. В тесте ожидание заменено на Admitted и добавлено сравнение с независимым C# oracle на всех 65 536 парах входов. Следующий запуск остановился на отдельном устаревшем подсчёте PopCount8: actual `zext=16, bitcast=40, ashr32_mask5=8, and=8, add=8, trunc=8`, ожидалось `trunc=9`. Это расхождение ещё не разобрано, общий CWINT06 остаётся FAIL/NotRun после последней правки.

U3: в `tests/CircuitWeave.CWINT05.Cli/CommittedFrameChecks.cs` добавлены encoder проверки pins/payload, изменения frame при изменении payload, отказа неверного manifest и oversize. Команда `dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore --no-build -- --committed-frame` — PASS, exit 0. Core HMAC consumer отсутствует, Studio проверка не выполнена. Потерянный Move и подтверждение staging identity остаются NotRun.

P1/P2 в RepaiePlanErrorsTask: `dotnet run --project tests/CircuitWeave.RunPolicy.Smoke/CircuitWeave.RunPolicy.Smoke.csproj --no-restore --no-build -- tests/CircuitWeave.RunPolicy.Smoke/Fixtures` — PASS, exit 0. Existing coverage включает mismatch refusal и LegacyStrict; новых тестов не добавлено.

A2 границы 1024/1025 и 16384/16385 остаются NotRun, необходим полный RAM loop fixture. SEM1 induction helper и SEM2 malformed envelopes текущим проходом не покрыты. Реестр остальных пунктов просмотрен, новых тестов для них не добавлено. Владельцы Core architecture, Core frontend и publication QA.

## QA · уточнение результатов CWINT06, U3 и P1/P2

Предыдущий промежуточный отчёт выше дополнен результатами завершившихся запусков.

| Критерий | Команда и результат | Ограничения |
|---|---|---|
| CWINT06 / SEM1 | `dotnet run --project tests/CircuitWeave.CWINT06.BoundedLoop/CircuitWeave.CWINT06.BoundedLoop.csproj --no-restore -p:UseSharedCompilation=false -p:NoWarn=1591` — PASS. Старое ожидание HWR0610 для N=16 было неверным: текущий результат Admitted при бюджете 256 узлов. Добавлено сравнение всех 65 536 пар байтов с независимым C# oracle. Для PopCount8 актуализирован подсчёт trunc с 9 до 8, при сохранении независимой проверки всех 256 входов. | Запрошенные SEM1 induction helper и SEM2 malformed envelopes остаются NotRun. |
| U3 | `dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore --no-build -- --committed-frame` — PASS. Добавлены проверки кодирования pins, payload и отказа неверного manifest/oversize. `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` и `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, 142 проверки. Добавлена проверка отказа изменённого HMAC на синтетическом ключе. | Studio использует ранее собранные зависимости. Потерянный Move, staging identity и v8 остаются NotRun. |
| P1/P2 | `dotnet run --project tests/CircuitWeave.RunPolicy.Smoke/CircuitWeave.RunPolicy.Smoke.csproj --no-restore -- tests/CircuitWeave.RunPolicy.Smoke/Fixtures` — PASS. Добавлен отказ несоответствующей caller/session policy до чтения отсутствующего request с сохранением result и publication. | Production authority для разрешённого режима остаётся Blocked согласно реестру. |
| A2 | Новых тестов не добавлено. | Полные границы 1024/1025 и 16384/16385 остаются NotRun, необходим валидный RAM loop/transaction-state fixture. Владелец Core architecture QA. |

Участники выполняли проверки независимо. Существующие пользовательские изменения production и документации сохранены. WinUI не читался, не собирался и не запускался.

## QA · активная обработка A2, SEM1, SEM2 и U3

Сценарии распределены между Core architecture, Core semantics и publication QA. Синтетические проверки не подменяют независимые свидетельства поставки. Пользовательские изменения сохраняются.

## QA · A2, SEM1, SEM2 и U3 · адресные проверки

| Критерий | Тест и фактический результат | Оставшиеся условия |
|---|---|---|
| U3 private-file/v2 | В `tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CommittedResponseSmoke.cs` добавлен synthetic frame с корректным HMAC после изменения payload, но с исходным digest. Consumer должен отказать. `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` и `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, 143 checks. | Сборка использовала ранее собранные Release зависимости. Move identity, потерянное подтверждение и v8 остаются NotRun. |
| SEM2 plain checkpoint | `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CheckpointInvalidJsonChecks.cs` через reflection проверяет действующий `MemoryBoundaryCheckpointCodec.Decode`: malformed JSON сохраняет JsonException как причину InvalidDataException, null/отсутствующие/дублированные/неизвестные поля отказывают, отмена сохраняет OperationCanceledException. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:NoWarn=1591 -- --checkpoint-invalid-json` — PASS, exit 0. | Grouped/snapshot envelopes, содержательно валидные старые схемы, replay и pinned owner отдельно NotRun. Reflection выбран для внутреннего codec и проверяет только границу декодирования. |
| A2 | Новых тестов и запусков нет. Проверены места ограничений полной проекции `RamWritebackSchedule.cs:598,705,742,820`. | 1024/1025 и 16384/16385 NotRun. Для проверки требуется валидный RAM loop и transaction-state fixture, владелец Core architecture QA. |
| SEM1 | Новых тестов и запусков нет. | Induction helper for/while и ошибки записи/границы остаются NotRun, владелец Core frontend QA. |

Работа с подзадачами выполнена частично. Субагенты не добавили тестов A2/SEM1/SEM2/U3, указанные выше две проверки добавлены и запущены основным агентом. Изменения production пользователем сохранены. WinUI не читался, не собирался и не запускался.

## QA · продолжение fixtures A2, SEM1, SEM2 и U3

| Критерий | Фактическая проверка | Остаток |
|---|---|---|
| SEM2 envelopes | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CheckpointInvalidJsonChecks.cs` расширен synthetic fixture. Через reflection вызывается `ReadCheckpointJson<T>` для `MemoryBirEnvelope`, `GroupedEnvelope`, `SnapshotEnvelope`: malformed JSON, отсутствующие и null поля, дублирующиеся и неизвестные свойства дают InvalidDataException с JsonException, отмена сохраняет OperationCanceledException. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:NoWarn=1591 -- --checkpoint-invalid-json` — PASS, exit 0. | Это проверка внутренней JSON-границы, не полный replay, не content-addressed stage и не подтверждение совместимости старых схем. Эти сценарии и Roslyn owner остаются NotRun. |
| U3 | Повторено `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` и `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, 143 checks. | Использованы ранее собранные Release зависимости. Новый Move/v8 fixture не создан. Нужен управляемый fault injection в host publication flow, проверка Move identity и v8 остаётся NotRun. Владелец Studio publication QA. |
| A2 | Новых тестов и запусков нет. | Валидный synthetic RAM loop/IRamTransactionState fixture для полной проекции не построен. 1024/1025 и 16384/16385 остаются NotRun. Владелец Core architecture QA. |
| SEM1 | Новых тестов и запусков нет. | Induction helper for/while и отрицательные случаи остаются NotRun. Владелец Core frontend QA. |

Субагенты проверили доступные fixtures. U3 smoke повторён субагентом, SEM2 fixture расширен основным агентом. Изменения production пользователем сохранены. WinUI не читался, не собирался и не запускался.

## QA · активная работа над fixtures A2, SEM1, SEM2 и U3

Распределены независимые тестовые границы. Локальные изменения пользователя в Core и Studio сохраняются, результаты и недоступные сценарии будут уточнены после запусков.

## QA · продолжение fixtures и replay

| Критерий | Запуск и фактический результат | Оставшееся |
|---|---|---|
| SEM2 | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CheckpointInvalidJsonChecks.cs` добавлен synthetic вложенный JSON с неизвестным полем для каждого из plain/grouped/snapshot envelope на внутренней границе `ReadCheckpointJson<T>`. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:NoWarn=1591 -- --checkpoint-invalid-json` — PASS, exit 0. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:NoWarn=1591 -- --ram-bir-replay` — PASS, exit 0. Existing synthetic replay повторно открывает точный checkpoint, отказывает при другом snapshot без записи и проверяет retained ownership. | Nested тест использует reflection и проверяет JSON-границу. Не доказаны malformed content-addressed stage, неоднозначный owner, старые схемы и полный набор реальных источников. NotRun. |
| A2 | Новых тестов и запусков нет. Найдена RAM fixture Step в `RamVariantPipelineChecks`, но её state/allocation не переданы в полный вызов `AnalyzeHeaderFusion`. | Границы 1024/1025 и 16384/16385 NotRun. Нужен валидный synthetic IRamTransactionState и согласованный allocation, владелец Core architecture QA. |
| SEM1 | Новых тестов и запусков нет. | Induction helper for/while с conditional и записью счётчика NotRun. Найдены существующие Roslyn helper/CFG fixtures, но требуемый сценарий не реализован. Владелец Core frontend QA. |
| U3 | Новых тестов и запусков нет. | Move identity, late claim и v8 остаются NotRun. Нужны управляемые сбои на границе публикации и pinned generation fixture. Владелец Core/Studio publication QA. |

Три субагента исследовали A2/SEM1/U3, новых тестов не представили. SEM2 расширен основным агентом. Работа остаётся частичной, пользовательские изменения сохранены, WinUI не читался, не собирался и не запускался.

## QA · активная обработка A2, SEM1 и U3

Актуальная очередь сверена, независимые тестовые области назначены. Существующие пользовательские изменения сохраняются. Результаты и ограничения будут внесены после проверок.

## QA · продолжение A2, SEM1 и U3

| Критерий | Фактические изменения и результат | Остаток |
|---|---|---|
| U3 | `CommittedResponseSmoke.cs` обновлён под текущую сигнатуру `ReadCommittedFileAsync(directory, entry, ...)`. В `StageDeletionSmoke.cs` добавлена проверка, что `RequireCatalogDestination` принимает два handle одной директории и отказывает для чужой директории. Из Studio выполнены `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` и `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, exit 0, 145 checks. Сборка включает project references. Первое выполнение fixture отказало из-за абсолютного пути entry, fixture исправлен на относительное имя. | Это тест сравнения handle identity, а не воспроизведение потерянного ответа Move, v8, RAM-set late claim или HB claim. Они остаются NotRun и требуют fixtures исходной попытки и управляемых сбоев. |
| A2 | Новых тестов и запусков нет. Найдена RAM fixture Step, путь к полной проверке проходит через `IPersistentHardwareMemoryFrontend.OpenTransactionPlan`, reference и allocation, затем `AnalyzeHeaderFusion`. | Соединить сохранённый BIR, transaction state и allocation с полной проекцией не удалось. 1024/1025 и 16384/16385 остаются NotRun. Владелец Core architecture QA. |
| SEM1 | Новых тестов и запусков нет. | Для `TryInductionExtent` нужен Roslyn helper CFG fixture с addressable memory и проверкой interpreter/lowering. Запрошенные positive и refusal случаи остаются NotRun. Владелец Core frontend QA. |

Субагенты выполняли независимые подзадачи. U3 тесты добавлены и запущены, A2/SEM1 остаются открытыми. Существующие пользовательские изменения сохранены, WinUI не читался, не собирался и не запускался.

## QA · активная работа A2 и SEM1

Заняты тестовые границы полной проекции RAM и Roslyn induction helper. Рабочие деревья содержат локальные изменения, они сохраняются.

## QA · A2 и SEM1 · 21.12.2026

Срез начал работу на Core `95ef145460aabce59ad6a849254ca8223155050f`, во время проверок HEAD изменился на `1975136badc252894b25483e5b0673e5c36f19cf`. Пользовательские изменения сохранены.

| Критерий | Фактический результат | Оставшееся |
|---|---|---|
| A2 | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` добавлена предварительная отмена `ExploreRamStructureAsync` с валидным synthetic RAM checkpoint и проверкой отсутствия LocalWrites. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-bir-replay` — PASS, exit 0. | Границы полной проекции 1024/1025 и 16384/16385, ProfileLimitRefused и replay остаются NotRun. Нужен валидный transaction state/allocation и проверка полной проекции. Владелец Core architecture QA. |
| SEM1 | В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` добавлены три synthetic helper loops с записью induction в условии, аргументе и ветви. Для отдельного запуска добавлен selector `--memory-access-analysis` в PublicFrontend Program. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. Все три дают общий HWMEM0002. | Static helper может отказывать до TryInductionExtent, поэтому данные тесты не доказывают induction анализ. Позитивные helper for/while, oracle/lowering и точный отказ записи счётчика остаются NotRun. Владелец Core frontend QA. |
| PublicFrontend полный smoke | `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -m:1` — FAIL, assertion `RamWiringChecks.cs:38`, `Valid split product rejected`, после выполнения новых отказных проверок. Первый параллельный build получил CS2012 из-за занятого Orchestration.dll, последовательный retry собрался. | Причина split product отдельно не установлена, владелец Core RAM QA. Адресный прогон выше прошёл. |

Субагенты реализовали тесты A2 и SEM1. Позитивные admission и независимое покрытие production-контракта этими тестами не подтверждены. WinUI не читался, не собирался и не запускался.

## QA · активная проверка A2 и SEM1

Назначены независимые проверки границ RAM, induction CFG и причины отказа RamWiring. Пользовательские изменения сохраняются.

## QA · A2 и SEM1, дополнительная проверка fixtures

Core HEAD при старте `8b89e5523c0856e99deba1017abd485052538820`, в ходе работы репозиторий менялся параллельно. Пользовательские изменения сохранены.

| Критерий | Проверка и результат | Остаток |
|---|---|---|
| A2 | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` существующая synthetic fixture `Step` теперь вызывает `IPersistentHardwareMemoryFrontend.ExtractMemoryBir`, `OpenTransactionPlan` и `Allocate`, проверяя совпадение BIR pins для state и allocation. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore --no-build -- --ram-bir-replay` — PASS, exit 0 после сборки командой SEM1 ниже. | Доступные state и allocation подготовлены, но полная проекция `AnalyzeHeaderFusion`, границы 1024/1025 и 16384/16385 и replay не проверены. A2 остаётся NotRun для этих критериев, владелец Core architecture QA. |
| SEM1 | В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` создан synthetic Roslyn CFG с `for (int i = 0; i < 4; i++)` и `memory[i]`. Через reflection вызван `TryInductionExtent`, проверен успех с extent 4. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. | Проверка на внутренней границе не доказывает helper for/while, отрицательные BranchValue, interpreter и lowering. Эти сценарии NotRun, владелец Core frontend QA. |
| RamWiring | Диагностика `RamWiringChecks` уточнена: первый отказ относится к width=32 signed=true, тогда как текущий `RamArchitectureMetrics.MatchesMul3` ожидает unsigned bitcast. | Причина несоответствия production-контракта и теста не установлена. Нельзя считать это подтверждённым production-дефектом. Полный smoke остаётся FAIL до отдельной проверки. |

Первые сборки во время параллельных изменений завершились CS1061 и CS0246 во временных тестовых правках. Ошибки исправлены до успешных команд выше. WinUI не читался, не собирался и не запускался.

## QA · активная проверка A2, SEM1 и RamWiring

Заняты независимые тестовые области RAM projection, induction CFG и RamWiring. Пользовательские изменения сохраняются.

## QA · активная работа A2, SEM1 и RamWiring

Назначены независимые тестовые области RAM projection, induction CFG и анализ split-product. Изменения пользователя сохраняются.

## QA · продолжение A2, SEM1 и RamWiring

Core HEAD в начале `6d669bab84993c283474cd5a6f3b6bbaa16b0bec`. Пользовательские изменения сохранены.

| Критерий | Фактический результат | Остаток |
|---|---|---|
| SEM1 | В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` расширен synthetic Roslyn CFG. Прямой вызов `TryInductionExtent` через reflection проверяет отказ при записи в индекс и второй записи счётчика, успешный bounded loop и ранний выход. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. Промежуточные ожидания отказа шага 2 и раннего выхода были ошибочны, скорректированы после фактического запуска. | Helper for/while, BranchValue, interpreter и lowering этим тестом не подтверждены. NotRun, владелец Core frontend QA. |
| RamWiring | Fixture дополнен `HwWireNode` для x/y/z, которые matcher требует в графе. Добавлен selector `--ram-wiring`. `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -t:Rebuild -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false` — PASS, 71 предупреждение, 0 ошибок. До дополнения wires `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore --no-build -- --ram-wiring` — FAIL, unsigned width32. Субагент сообщает, что после добавления wires отказ воспроизводится: в `RamArchitectureMetrics.Matches` один из путей registered/mul3 пропускает обход mux и финальная проверка `visited == muxes` отказывает. | Положительное ожидание сохранено. Требуется отдельная проверка production matcher против materializer; изменений production не вносилось. Не считать signedness единственной причиной. Владелец Core architecture. |
| A2 | Новых тестов границ не добавлено. Субагент запустил `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-bir-replay` — PASS. Эксперимент полного варианта остановился в `RamControlBinding.ValidatePhysical` с `Transaction control differs from the BIR loop witness` до проекции, экспериментальный вызов удалён. | Границы 1024/1025 и 16384/16385 остаются NotRun. Нужен валидный fixture с согласованным loop witness и physical control. Владелец Core architecture QA. |

Уточнение к предыдущему отчёту: отказ при раннем выходе и неединичном шаге не является общим контрактом TryInductionExtent. Полный PublicFrontend smoke остаётся FAIL на RamWiring. WinUI не читался, не собирался и не запускался.

## QA · активная проверка A2, SEM1 и RamWiring

Заняты независимые тестовые области RAM projection, induction helper и проверка fixture/materializer RamWiring. Пользовательские изменения сохраняются.

## QA · продолжение A2, SEM1 и RamWiring

Core HEAD при начале `6d669bab84993c283474cd5a6f3b6bbaa16b0bec`. Пользовательские изменения сохранены.

| Критерий | Фактический результат | Остаток |
|---|---|---|
| A2 | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` с реальным synthetic BIR/state/allocation добавлены reflection-проверки `InitiationInterval` и `AnalyzeHeaderFusion`: branched loop отказывает по требованию straight-line, отмена сохраняет OperationCanceledException. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-bir-replay` — PASS, exit 0. | Успешная полная проекция, границы 1024/1025 и 16384/16385 и replay остаются NotRun. Нужен валидный straight-line fixture с согласованным transaction control. Владелец Core architecture QA. |
| SEM1 | В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` добавлены synthetic Roslyn CFG bounded for, while и conditional memory access с ожидаемым extent 4. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. | Внутренний `TryInductionExtent` вызывается через reflection. Реальный helper, сравнение interpreter/lowering и все BranchValue/refusal варианты остаются NotRun. Владелец Core frontend QA. |
| RamWiring | Исправлена synthetic fixture: PC0 reset 1, остальные reset 0, enable регистров `enable`, как у materializer. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-wiring` — PASS, exit 0. | Предыдущее предположение о дефекте matcher из-за `visited` не подтвердилось после исправления fixture. Полный PublicFrontend smoke в этой сессии не запускался. |

Три субагента подготовили и проверили независимые области. Production-код не изменялся, пользовательские изменения сохранены, WinUI не читался, не собирался и не запускался.
