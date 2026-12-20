# 04 — Изолированный host и typed stage

## Результат фазы

Studio получает отдельный production entry point для продолжения только после admission и retained-input gates. Host проверяет точную identity, принимает живую аренду HB, вызывает Core `ResumeApprovedAsync` в предусмотренном изолированном контексте и возвращает точный stage result. Ответ никогда не является публикацией. Candidate остаётся `CandidateOnly`; публикацию формирует только существующий producer/commit маршрут после отдельного admission.

## Условия входа

- Для X2 обязательны [01-capture.md#h3](01-capture.md#h3) G1/G2 и [03-retention.md#r1](03-retention.md#r1) с действующей live lease.
- X1 разрешено готовить независимо от завершения G1/G2, но вызов SDK и production включение запрещены до этих gates.
- Требуются точные provisioned Core и HardwareBridge DLL, их SHA-256 и совместимые signatures. Локальная Studio csproj сейчас условно проверяет HardwareBridge assembly reference, hash и имя, но не гарантирует что SDK экспортирует `ResumeApprovedAsync`.
- Сверить HEAD Core `../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs`, Studio `../../../../CircuitWeave-Studio-main` и HB `../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge` с базовыми ревизиями README. При отличии точечно перепроверить перечисленные сигнатуры и прямых потребителей.

## Выходной контракт

Предлагаемая Studio DTO на границе host:

```csharp
public sealed record StudioApprovedResumeRequestV1(
    Guid CorrelationId,
    string RunId,
    string RequestSha256,
    string ApprovedRevisionSha256,
    string SelectionSha256,
    string Profile,
    ReadOnlyMemory<byte> PinnedSelection,
    string? ScalarInputSha256,
    string? TransitionSha256);

public sealed record StudioApprovedStageResultV1(
    Guid CorrelationId,
    string ApprovedRunId,
    string RunId,
    string RequestSha256,
    string ApprovedRevisionSha256,
    Guid Invocation,
    string Stage,
    string Status,
    string PayloadSha256,
    ReadOnlyMemory<byte> Payload,
    string PublicationStatus,
    string VerificationStatus);

public interface IStudioApprovedResumeHost
{
    Task<StudioApprovedStageResultV1> ResumeAsync(
        StudioApprovedResumeRequestV1 request,
        CancellationToken cancellationToken);
}
```

Предложенный UI-to-provider DTO не передаёт paths, keys, challenge, governance statement/signature или lease token. Они создаются/получаются только в protected Host из установленного deployment record и provisioned trust authority. Вызов Core сегодня требует явных `CoreHlsExecutionChallengeV1`, signed `statement`, statement hash, governance key hash, SPKI/signature, bridge/core commits, manifest, executor/probe/compiler paths, exact revision/reuse pins, selection hash, request context, workspace/options и scalar bytes/hash либо transition/hash. HB владеет проверкой authority и открытием `AcquireApprovedInputLease` внутри `ResumeApprovedAsync`; этот `InputLease` живёт до выхода метода, Core вызывает `CheckLive` перед возвратом. UI и внешний transport не владеют этой lease. Конкретный protected Host issuance API, способ получить challenge и trust authority из deployment остаются неподтверждённым контрактом, значит production подключение заблокировано до их наличия. `UnconfirmedWorkspaceAdvance` содержит `ProposedGeneration`, `ProposedLedgerSha256`, `ObservedRevision`, `MatchesProposal`; это recovery observation, не право на replay/commit.

Транспорт должен быть bounded authenticated IPC между UI/provider клиентом и отдельным protected Host процессом. Использовать существующие каналы/изоляцию, если они экспортированы provisioned Host SDK; локально `CSharpHlsProducerHost` изолирует внешний producer через WSL/cgroup runner и pinned runtime, но это само по себе не является IPC/API для Core `ResumeApprovedAsync`. До установления фактического IPC endpoint, ACL/peer identity, message size limits, cancellation/stop semantics и process containment X2 остаётся `Blocked`. Не передавать challenge, credentials, lease handles или filesystem paths по UI IPC.

### Обязательная реализация X1 и X2

* X1, исполнитель Core. В [Program.Main](../../../src/CircuitWeave.Cli/Program.cs#L267) рядом с produce добавить отдельный opt-in dispatch `resume-approved-v1` в новом предлагаемом файле Core `src/CircuitWeave.Cli/CSharpHlsApprovedResumeCommand.cs`. Предложенный `internal static Task<int> RunAsync(Stream input, Stream output, CancellationToken token)` доступен только в [защищённой сборке](../../../src/CircuitWeave.Cli/CircuitWeave.Cli.csproj#L32) и в изолированном дочернем процессе, которому доверенный launcher передал защищённые каналы и контекст. Не принимать identity поставки из argv. Получить однократный challenge, сверить [scope HB](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/CoreHlsExecutionEvidenceV1.cs#L1186) и привязку к запуску, разрешить ровно одну approved revision и её reuse pins из [HB](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/CoreHlsCaptureEngineV1.cs#L29). При отсутствии issuer либо подтверждения containment остановиться до открытия файлов. Затем вызвать ResumeApprovedAsync. Параметры сборки Core и Studio приведены [в индексе](README.md#build).
* Различать RunId входной сессии и новый RunId, выданный HB. Guid CorrelationId связывает запрос и ответ, ApprovedRunId повторяет идентификатор входной сессии. RunId ответа брать только из receipt. ApprovedRevisionSha256 — SHA-256 точных согласованных байтов project pin, которые host сверяет с текущей полной записью. SelectionSha256 закрепляет выбор проекта, для scalar использовать отдельный string? ScalarInputSha256 по [ReadPinned](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs#L48). Для transition PinnedSelection пуст, ScalarInputSha256 null, host разрешает типизированный transition из одобренной записи по TransitionSha256. Для scalar наоборот. Запретить две пустые или две активные ветви.
* Предложенный IPC — один length-prefixed кадр в каждую сторону по унаследованным приватным handles с проверкой peer доверенным launcher. Длина uint32 little-endian до выделения, UTF-8 JSON без дублей и неизвестных полей, глубина 32, строки идентификаторов 1–256, digest 64 lowercase hex. Вход до 3 МиБ включая base64 скалярного контейнера до 2 МиБ, schedule до 1 МиБ. Ответ до 2 МиБ, Payload — копия полных байтов ReopenedStageReceiptV1.Encode до 1 МиБ, PayloadSha256 внешний, внутренний digest проверять отдельно. Stage = Stop. Для отказа не создавать фиктивный DTO успеха. Предложенная отдельная ветвь StudioApprovedResumeFailureV1 в том же файле адаптера содержит Guid CorrelationId, string Reason из закрытого набора Core, long? ProposedGeneration, string? ProposedLedgerSha256, полную наблюдаемую ревизию либо null и bool MatchesProposal. Передать её через типизированное исключение адаптера. При EOF или отмене после отправки дождаться закрытия процесса и выполнить [R2](03-retention.md#r2) при возможной записи.
* X2. Расширить [ReadReopenedStageV1](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/StudioArchitectureCapabilities.cs#L80) отдельной capability новой версии, не менять обязательные поля старой. В [ветвях scalar и transition](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsBridgeWorkspace.cs#L201) и [InvocationUnavailable](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsBridgeWorkspace.cs#L224) открыть dispatch только при подтверждённых SDK, issuer, ACL и входе R1. По-прежнему использовать [Inspect](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsReopenedStage.cs#L35) для внутренних байтов, Integration читает только внешний конверт и не зависит от ToolProviders. Новый файл Studio `src/CircuitWeave.Studio.Integration/CSharpHlsApprovedStageResultReaderV1.cs` — предлагаемое место DTO и reader. Сопоставить Invocation, RunId, project, ledger, inputs, transition, format/stop, snapshot, optional HWIR/RTL и composition с тем же вызовом. Для BackendFailed показать только фактически подтверждённую часть. Поддержку старого read-only receipt сохранить. [Пакет AD-02](../unified-refactoring/07_EXECUTION_PACKAGES.md#L6) и [ограничения VI.3](../CircuitWeave_4_RU.md#L258) применимы к обеим задачам.

## Задачи в порядке исполнения

<a id="x1"></a>
### X1 — Подготовить изолированный Core host entry point

| Раздел | Что указать |
|---|---|
| **ID и основание** | `X1`, AUD-Δ11, G3, N02, AD-02/07, DEV-04/05/24. Core содержит `CSharpHlsCompileService.ResumeApprovedAsync`, но Studio entry point к нему отсутствует. Источник [внешний аудит, N02/G3](../CircuitWeave_4_RU.md#L450) и локальная сигнатура [CSharpHlsCompileService.Reopen.cs:98](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs#L98). |
| **Область правок** | Studio `src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsApprovedResumeHost.cs` (новый файл, предлагаемое место), `CircuitWeave.Studio.ToolProviders.csproj`; при необходимости только публичный SDK контракт Domain/SDK-владельца Core/HB. Использовать текущие `BridgeCaptureAssembly` reference/hash checks в [ToolProviders csproj:12](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj#L12). |
| **Текущий вызов** | Core `ResumeApprovedAsync(engine, challenge, signed statement, governance pins, deployment pins, exact revision/reuse pins, current selection, context, workspace, host options, scalar input or transition, cancellation)` открывает `AcquireApprovedInputLease`, вызывает reopen и проверяет `CheckLive` перед возвратом [Core signature/body](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs#L98). Studio production `CSharpHlsProducerHost.RunAsync` сейчас запускает producer, сверяет candidate transition и формирует producer receipt [ToolProviders RunAsync](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs#L1273), но отдельного ResumeApproved call site нет. |
| **Точное решение** | 1. Добавить host-owned адаптер к существующему защищённому SDK, без повторного capture и без обхода signed deployment statement. 2. Задать предлагаемую внутреннюю сигнатуру `Task<StudioApprovedStageResultV1> ResumeAsync(StudioApprovedResumeRequestV1 request, CancellationToken cancellationToken)`. 3. До вызова проверить request/run/revision/selection pins и `Profile`; отказать при отсутствующем capture/lease или SDK identity mismatch. 4. Для scalar передавать существующий pinned scalar selection, для transition передавать Core `CoreHlsTransitionV1` и ожидаемый digest, взаимоисключающе. 5. Вызывать Core только внутри утверждённого изолированного Host с HB lease. Не предоставлять UI непосредственный доступ к credentials, paths, SDK engine или handles. 6. Возвратить invocation, stage/status, точные input identity и payload hash/bytes, `PublicationStatus="NotRun"`, `VerificationStatus="NotRun"`. |
| **Ошибки и lifecycle** | До открытия аренды stale/mismatch даёт `Refused`, lease не создаётся. Protected Host получает challenge/authority из provisioned deployment service (пока конкретный provider contract не найден, это blocker), передаёт их только в SDK method. HB `AcquireApprovedInputLease` владеет input lease внутри метода до завершения Core операции, `CheckLive` проверяет lease перед выдачей receipt, scope закрывается SDK/Host при выходе. Cancellation возвращает `Cancelled`; host дождётся подтверждённого завершения/cleanup перед releasing retained runtime и pins. При потере IPC ответа Host сохраняет invocation и возвращает recovery observation, включая `UnconfirmedWorkspaceAdvance` поля, если ledger write advance uncertain; не переигрывает write автоматически. Stage receipt не передаёт и не продлевает live lease. |
| **Порядок интеграции** | Нет предшественника для проектирования/добавления entry point. Production вызов заблокирован до X2 и gates G1/G2 из [01-capture.md#h3](01-capture.md#h3) и lease из [03-retention.md#r1](03-retention.md#r1). Core/HB поставщики должны предоставить реальную согласованную DLL/signature; затем Studio consumer можно подключить. После этого независимые представления stage и candidate могут разрабатываться параллельно, публикация остаётся за отдельной задачей. |
| **Проверка** | Статически сверить `ResumeApprovedAsync`, conditional symbols и `ReopenedStageReceiptV1` в [Core Reopen source](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs#L72), а также Studio route [CSharpHlsProducerHost](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs#L1273). Для исполнения фазы разрешена выборочная production build команда `dotnet build src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj -c Release --no-restore "-p:BridgeCaptureAssembly=$dll" "-p:BridgeCaptureAssemblySha256=$sha"`; если provisioned dependency недоступна, статус `Blocked`. Не запускать тесты, smoke checks, harnesses, simulations или qualification workflows. Приёмка статическая до получения DLL; состояния Implemented, ProductionConnected и BuildConfirmed отмечать раздельно. |
| **Минимальный контекст** | Прочитать [Core Reopen file](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs#L72) (`ReopenedStageReceiptV1`, `ResumeApprovedAsync`, `RefuseReuse`), [ToolProviders csproj](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj#L12), [CSharpHlsProducerHost](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs#L1273), [Integration transition reader](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/CSharpHlsTransitionResultReader.cs#L8). Ожидается signature из Core source и receipt с Publication=`NotRun`. При несовпадении условной компиляции или SDK signature перечитать только этот контракт и его прямые consumer call sites. |

<a id="x2"></a>
### X2 — Подключить ToolProviders вызов и Integration stage result

| Раздел | Что указать |
|---|---|
| **ID и основание** | `X2`, AUD-Δ11, G3/G4, N02/N07, AD-01/02/07, F11/F12 S01–S08. Stage receipt и publication должны иметь независимые статусы и authority. Аудит [N02/N07/G3/G4](../CircuitWeave_4_RU.md#L450). |
| **Область правок** | Studio ToolProviders `External/CSharpHlsApprovedResumeHost.cs` и UIv2 coordinator caller; Integration новый `CSharpHlsApprovedStageResultReaderV1.cs` (предлагаемое место), с переиспользованием bounded readers. `CSharpHlsBuildCoordinator` уже принимает candidate only [line 515](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/Import/CSharpHlsBuildCoordinator.cs#L515). Не менять loader admission/commit authority без отдельной фазы. |
| **Текущий вызов** | UIv2 `CSharpHlsBuildCoordinator` собирает producer candidate, проверяет `TransitionResult.PublicationStatus == CandidateOnly`; ToolProviders `CSharpHlsProducerHost.RunAsync` возвращает host result после producer/publication pipeline. `CSharpHlsTransitionResultReader` принимает `Blocked` или `CandidateOnly` [enum and result](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/CSharpHlsTransitionResultReader.cs#L8). Ни один из этих путей не доказывает вызов SDK ResumeApproved. |
| **Точное решение** | 1. После X1 и gates вызвать provider с `StudioApprovedResumeRequestV1` точного accepted run, revision, request, selection, profile и cancellation. 2. Reader сверяет schema, invocation, все ожидаемые identity pins, bounded payload длину/hash и допустимые stage/status. 3. Не добавлять `PublicationStatus=CandidateOnly` как автоматический promote: stage receipt обязан сохранять `PublicationStatus="NotRun"` до downstream producer commit. 4. Передать typed stage result UI coordinator как отдельный тип, не `CSharpHlsProducerRun` и не публикационный DTO. 5. UI может показывать stage и structural/estimated показатели отдельно от measured evidence. 6. Удалять/переключать старый путь можно только после всех consumers используют typed result и legacy callers явно отказывают или остаются совместимыми. |
| **Ошибки и lifecycle** | Перед вызовом фиксируется ожидаемая identity. Cancellation до dispatch не открывает lease; cancellation после dispatch запрашивает остановку и сохраняет invocation как uncertain, пока SDK/HB подтвердит завершение и освобождение lease. Stale revision или несовпадающий digest — `Refused`; partial stage — отдельный status с точными имеющимися pin-ами; timeout не трактовать как failure commit, а помечать `Uncertain`. Receipt parsing не меняет accepted workspace и last-good. CandidateOnly сохраняет этот статус. Независимые verification receipts не приклеиваются к stage receipt. |
| **Порядок интеграции** | Предшественники X1, [01-capture.md#h3](01-capture.md#h3) G1/G2, [03-retention.md#r1](03-retention.md#r1) live lease. Core/HB producer contracts first, Studio provider second, Integration reader third, UIv2 caller last. После typed stage DTO можно параллельно работать над policy/candidate/artifact presentation; переход к publication требует отдельного gate и explicit publication receipt. |
| **Проверка** | Статически проследить production call sites `CSharpHlsBuildCoordinator`, `CSharpHlsProducerHost.RunAsync`, `CSharpHlsTransitionResultReader.Read`, а также admission/publication flow, чтобы typed stage result не попадал в accepted loader. Разрешённая выборочная сборка после production правок `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release --no-restore "-p:BridgeCaptureAssembly=$dll" "-p:BridgeCaptureAssemblySha256=$sha"`. Недоступный SDK или проекты зависимостей — `Blocked`. Запрещены тесты, smoke checks, harnesses, simulations и qualification workflows. Указывать отдельно `Implemented`, `ProductionConnected`, `CrossProjectIntegrated`, `BuildConfirmed`; Native execution и race acceptance `NotRun`, отсутствующие независимые receipts `EvidenceUnavailable`. |
| **Минимальный контекст** | Прочитать [ToolProviders host](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs#L1273), [transition reader](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/CSharpHlsTransitionResultReader.cs#L8), [UI coordinator](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/Import/CSharpHlsBuildCoordinator.cs#L515), Core [ReopenedStageReceiptV1](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs#L72). Ожидаемые текущие факты: result profile и exact pins валидируются, transition result пока только CandidateOnly/Blocked, ResumeApproved call site не найден. При изменении сигнатуры повторно проверить Core method, provider adapter и непосредственно caller/reader. |

## Делегирование исполнения

- `X1` — агент Core/HB SDK boundary: сверяет поставщицкие signatures, conditional symbols, receipt и ownership lease; выдаёт только согласованный API change. Владелец реализации host adapter — Studio ToolProviders.
- `X2` — агент Studio Integration/ToolProviders: добавляет provider adapter и bounded typed stage reader, не меняет UIv2 caller до утверждения DTO.
- Затем агент UIv2 подключает coordinator к provider DTO и отображает stage result; владелец accepted publication lifecycle остаётся отдельной фазой.
- Параллельная работа допустима для UI представления candidate/policy и независимых evidence, если она не меняет stage receipt или admission authority.

## Ограничение проверок

Запрещено создавать, изменять и запускать тесты, smoke checks, тестовые harnesses, симуляции и qualification workflows. Разрешены статическая сверка и выборочные сборки изменённых production проектов с `--no-restore`, как указано в задаче. Сборки в рамках подготовки плана не выполнялись.
