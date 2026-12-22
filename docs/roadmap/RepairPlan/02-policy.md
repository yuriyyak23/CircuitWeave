# 02 · Политика фактического запуска

## Действующая спецификация P1/P2 · Proposed

[ADR-0031](../../adr/ADR-0031-optional-qualification.md) определяет совместимость. Прежние разделы P1/P2 ниже описывают v1 и исторический отказ. Их нельзя использовать как условие старта нового локального профиля. Владелец Core Contracts согласует схему со Studio Integration до изменения writer. Возможное имя новой версии — `applied-run/v2`. Все новые имена и лимиты ниже предлагаются к согласованию.

### P1.1 · CW-RP-01, 05, 07–09, 18 · модель и SDK

- В [контрактах](../../../src/CircuitWeave.Contracts/) разместить неизменяемые request, resolved policy и assessment. Сопоставлять ValidationMode и типы исходов [reader v1](../../../src/CircuitWeave.Cli/CSharpHlsRunPolicyReaderV1.cs) явным закрытым преобразованием. Добавить в [CSharpHlsCompileInput и Response](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.cs) опциональные typed свойства без изменения позиционных конструкторов. Сохранить CompilerOutcome и PublicationOutcome. Не сериализовать внутренние handles, ключи или CommittedPins.
- Запрос содержит mode, profile, версию набора требований и идентификаторы провайдеров. Resolver сопоставляет capability, ограничения проекта и host, тип операции и доверенную конфигурацию. Заморозить итог и digest до старта. Запретить пользовательский флаг «считать квалифицированным». Standard собирает факты запуска. ExtendedLocal добавляет объявленные наблюдения с состоянием каждого. Для обязательного отсутствующего провайдера отказать, для необязательного указать Incomplete. StrictIndependent требует полный перечень своего профиля.
- Вернуть requested и nullable applied mode/profile, authority kind, функциональный исход, публикацию, перечень проверок с Passed/Failed/NotRun и причиной, полноту evidence, отдельный qualification outcome и ссылку на verdict. Различать NotRequested, Unavailable, Rejected и подтверждённое решение. Успех процесса не заполняет непроведённые проверки. Strict preflight refusal оставляет applied пустым. При поздней потере witness сохранить факт применения и пометить незавершённую оценку. CLI сообщает неуспех явно заказанной квалификации даже при сохранённых функциональных данных.

### P1.2 · CW-RP-19 · точка входа

[ProduceCommand](../../../src/CircuitWeave.Cli/CSharpHlsProduceCommand.cs) → CompileAsync → CompileCoreAsync. Обновить справку, whitelist и совместную проверку policyOptions, формат, передачу опций в дочерний вызов и [reopen](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs). Предложение — `--run-policy-format applied-run/v2 --validation-mode Engineering --evidence-profile Standard` с адресами session/result по согласованному контракту. В v2 отсутствие профиля означает Standard, отсутствие версии у старого клиента сохраняет LegacyStrict. Неизвестный enum, дубли, противоречие SDK и CLI, смешение refusal-v3/v1 с v2 или unsupported capability дают InvalidPolicyRequest либо typed unsupported до побочных эффектов. Оставить [refusal-v3](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Policy.cs) читаемым без добавления полей.

### P1.3 · CW-RP-02–04, 06, 10–13 · исполнение и запись

1. Перед существующим безусловным отказом для v1 маршрутизировать только согласованный v2. Получить authority из [host](04-host.md), не из Options. Отсутствие нужной authority даёт AppliedRunAuthorityUnavailable. До готовности reader и writer v2 не рекламировать поддержку. [Encode v1](../../../src/CircuitWeave.Cli/CSharpHlsAppliedRunV1.cs) остаётся строгим.
2. Создать неповторяющийся invocation и attempt, закрепить request digest, snapshot, semantic profile, producer image/source, runtime, predecessor и deadline под lease. RunIdForRequest детерминирован и не заменяет attempt. Передать cancellation через существующий domain.CompileAsync. Сформировать receipt из наблюдённых фактов после выполнения, сверить с resolved policy. Отсутствие требуемой фактической изоляции запрещает admission.
3. Подготовить session, result, execution receipt и inventory в staging. Session закрепляет входы и намерение, receipt привязывает выходы к session, result ссылается на receipt, manifest хеширует документы. Commit receipt с manifest digest хранится снаружи. Поздний verdict отдельной записью ссылается на immutable manifest. Исключить циклические хеши и самоссылки.
4. Ограничить v2 до разбора. Предложение для каждого документа — 64 KiB, глубина 16, 128 записей проверок, строки 256 символов, SHA-256 в 64 hex. Крупный inventory остаётся отдельным bounded artifact по digest. Обе стороны отказывают при неизвестном поле, дубле, переполнении, пропуске обязательного поля или лишних байтах. Брать SHA исходных байтов до декодирования. Лимиты v1 не менять.
5. [U3](05-workspace.md) проверяет живой lease, текущий predecessor, cancellation и единственный claim перед CAS. Только подтверждённый commit выдаёт pins. При неоднозначном исходе читать ledger по исходной попытке. Новая оценка не переписывает результат и не повторяет CAS.

### P2 · UI-RP-12–18, 21, 24 · обязательная проекция

Studio Integration расширяет [compatibility](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/CSharpHlsRunPolicyCompatibility.cs) отдельным reader и проверяет документы против ожидаемого контекста host, полученного вне результата. Сверить scope authority, invocation, request, attempt, manifest, inventory, producer, snapshot, applied policy и допустимость статусов. Local receipt не удовлетворяет strict. [Coordinator](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/Import/CSharpHlsBuildCoordinator.cs) согласует capability до вызова [producer](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs). RunPolicyPresentation показывает подтверждённые поля после admission. Отсутствие данных отображается как неизвестное. Полная [панель настроек](../QualificationTrustPlan/01-ui-v2.md) вынесена.

**Закрытие** требует совместимого SDK/CLI/Studio для одной версии, успешно принятой локальной пары без CA, отказов при подмене и явном неподдерживаемом strict, сохранения last-good и корректного старого клиента. Порядок — reader, writer под capability, совместная приёмка. Откат снимает capability без перезаписи архива. Сборки C и Integration/S по [индексу](README.md#build), UIv2 отдельно владельцем. Проверки NotRun.

<a id="applied-run-v2-draft-1"></a>
### P1.1/P2 · applied-run/v2 draft 1 · предложение для Studio reader

Первый комплект для обычной локальной атомарной публикации. Он поддерживает только authority `Local` и профили `Standard` и `ExtendedLocal`. Отдельное решение PQ принимает только собственный профиль и набор условий. Для resumed и recovery нужен отдельный согласованный вход X2/R2/U3.

Имена schema образуются по шаблону `circuitweave.csharp-hls-applied-run-<name>/v2`. В каждом документе обязательны `schema` и все поля строки. `?` означает явный JSON null либо указанное значение. Вложенные объекты также закрыты.

| name | Остальные поля |
|---|---|
| policy | `mode`, `profile`, `requirementsVersion`, `providerIds`, `requiredChecks`, `declaredObservations` |
| session | `invocationId`, `attemptId`, `requestSha256`, `snapshotSha256`, `semanticProfile`, `producerImageSha256`, `producerSourceSnapshotSha256`, `runtimeInventorySha256`, `predecessorManifestSha256?`, `deadlineUtc`, `policySha256`, `requested` |
| execution | `sessionSha256`, `runtimeInventorySha256`, `compilationSha256`, `isolationReceiptSha256`, `checks` |
| result | `executionSha256`, `applied`, `authority`, `compilation`, `verification`, `publication`, `evidence`, `qualification` |
| manifest | `sessionSha256`, `policySha256`, `executionSha256`, `resultSha256`, `runtimeInventorySha256`, `designSetSha256` |
| commit | `attemptId`, `claimId`, `predecessorManifestSha256?`, `manifestSha256`, `generation`, `ledgerSha256` |

- `requested` и `applied` содержат `mode`, `profile`, `requirementsVersion` и `providerIds`. В этой поставке `applied` соответствует заранее принятой policy. `policy` фиксируется до запуска после ограничений среды и проекта. Каждая запись `checks` содержит `id`, `outcome` (Passed, Failed, NotRun) и `reasonCode` (null для Passed, обязательный для остальных). Массивы идентификаторов содержат до 128 уникальных строк с ordinal-сопоставлением. Исходный порядок остаётся частью digest.
- Допустимый комплект для admission имеет `authority=Local`, `compilation=CandidateOnly`, `verification=Passed`, `publication=PendingCommit`, `qualification=NotRequested` или `NotRun`. Для `evidence=Complete` все required checks и объявленные observations прошли. Для `Incomplete` обязательные проверки прошли, а одна или более дополнительных заявленных проверок имеют Failed или NotRun. Отсутствие обязательного check ID исключает admission. До подтверждения внешней записи `commit` поле PendingCommit не подтверждает публикацию.
- `invocationId`, `attemptId`, `claimId` — непустые UUID в lowercase формате N. `deadlineUtc` — UTC по шаблону `yyyy-MM-ddTHH:mm:ss.fffffffZ`. Срок проверяется живым Host, внутренний lease использует монотонный источник. `generation` — положительный JSON integer в пределах signed 64-bit. `predecessorManifestSha256=null` допускается только при отсутствии предшественника по данным workspace authority.
- Лимиты и SHA применяются к точным bytes до декодирования. Запрещены неизвестные поля, повторяющиеся JSON property names, дублирующиеся идентификаторы checks, пропуски и завершающие байты. Inventory и isolation receipt читаются как отдельные bounded artifacts после согласования их версий и лимитов по H1/H3/X1. Ни один документ не включает свой собственный digest.
- Host передаёт Studio ожидаемые invocation, attempt, request, snapshot, semantic profile, producer pins, runtime inventory, policy digest, predecessor, deadline и authority scope отдельно от файлов. После CAS Host отдельно подтверждает исходный claim, manifest, generation и ledger. Reader сверяет оба контекста и закрывает admission при отзыве или несовпадении. Повторная доставка читает тот же подтверждённый commit. Межпроектная capability объявляется после проверки writer/reader одного draft и снимается при откате.

Предложенные artifact IDs для первого scalar publication caller: `csharp-hls-applied-run-policy-v2`, `csharp-hls-applied-run-session-v2`, `csharp-hls-applied-run-execution-v2`, `csharp-hls-applied-run-result-v2` и `csharp-hls-applied-run-manifest-v2`. Имена файлов совпадают с ID плюс `.json`. Планируемый путь — `CompileCoreAsync` → `StudioCompilerPublicationRequest.Supplements` → `StudioSnapshotPublisher`, существующая категория `CandidateRunProvenance`. `designSetSha256` закрепляет существующий `csharp-hls-design-index`. Внешний workspace manifest индексирует все пять документов. Внутренний applied-run manifest закрепляет четыре документа и design set. `commit.manifestSha256` закрепляет внутренний manifest, а подтверждённый Host context отдельно закрепляет внешний workspace manifest и claim. `commit` выдаётся из подтверждённой записи Host/ledger после CAS и не индексируется ни одним из двух manifest. Для H1/H3 inventory и X1 isolation receipt IDs и лимиты согласуются с владельцами, поэтому читатель draft сначала принимает эти pins из trusted context. Для действующего pipe-v3 сохраняется общий предел 512 КиБ. В него планируется включить ссылки и pins после согласования формата с владельцем транспорта.

Пример допустимой проекции `result` после выполнения обязательных проверок и потери одного дополнительного наблюдения. Digest в примере условный.

```json
{"schema":"circuitweave.csharp-hls-applied-run-result/v2","executionSha256":"1111111111111111111111111111111111111111111111111111111111111111","applied":{"mode":"Engineering","profile":"ExtendedLocal","requirementsVersion":"1","providerIds":[]},"authority":"Local","compilation":"CandidateOnly","verification":"Passed","publication":"PendingCommit","evidence":"Incomplete","qualification":"NotRequested"}
```

Фактический ожидаемый stderr для команды `produce` с `--run-policy-format applied-run/v2 --validation-mode Engineering`. Exit 2. Такой же ответ возвращает typed SDK preflight в Payload. Сессия, receipt и публикация не создаются.

```json
{"schema":"circuitweave.csharp-hls-policy-preflight-refusal/v1","status":"Refused","code":"CWHLS2010","requestedMode":"Engineering","requestedProfile":"Standard","requirementsVersion":"1","appliedMode":null,"appliedProfile":null,"authority":"None","reasonCode":"AppliedRunAuthorityUnavailable","compilation":"NotRun","publication":"NotRun","verification":"NotRun"}
```

Engineering или Qualification с StrictIndependent получают `PolicyProviderUnavailable` при отсутствии обязательного provider. Prototype с StrictIndependent, неизвестные enum, конфликт typed request и CLI policy options и смешение v2 с session/result v1 получают `InvalidPolicyRequest`. SDK с неподдерживаемой версией требований получает `UnsupportedPolicyRequirements`. Старые clients используют прежний маршрут. Пример настоящего local acceptance и утверждённые SDK/runtime pins появятся после H1/H3/X1 и совместимого ответа Studio.

## Исторический контракт v1 и состояние до миграции


<a id="p1"></a>
## P1 · Applied policy в Core

[Очередь, пункт 4](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Запрошенная policy может расходиться с фактически применённой изоляцией.

**Исправление.** Core связывает решение CompileCoreAsync с identity запуска, isolation receipt и итоговыми pins. Перед публикацией повторно проверяет authority и отмену.

**Критерий закрытия.** Одна атомарная публикация связывает session, result и решение. При недоступной authority явный режим возвращает AppliedRunAuthorityUnavailable до запуска.

### Текущее состояние P1

`CSharpHlsCompileService.CompileCoreAsync` возвращает `AppliedRunAuthorityUnavailable` для `applied-run/v1` до компиляции и публикации. Если переданы параметры явной политики без authority, `RefuseUnestablishedPolicyAsync` выпускает refusal с `effectiveMode=null`; для v3 отказ связан с исходной попыткой через session pin, attempt digest и canonical refusal result. Studio подтверждает прямой consumer `CSharpHlsBuildCoordinator` → `RequireAvailableRoute`: без explicit режима сохраняется `LegacyStrict`, явный запрос получает typed refusal. `CSharpHlsAppliedRunV1.Encode` имеет только внутренний pre-publication boundary и проверяет policy decision, session/result binding, isolation receipt digest, compilation/inventory/design-set pins и требуемые session-lock/qualification pins. Производственный вызов Encode из `CompileCoreAsync` отсутствует, поэтому текущая реализация не доказывает фактическое применение изоляции и атомарную публикацию. P1 остаётся Blocked до authoritative isolation receipt и атомарного writer, связывающего exact request, invocation, inventory и результат. Запрошенная policy сама по себе не подтверждает фактически применённую policy.

<a id="p2"></a>
## P2 · Чтение и выбор режима

[Очередь, пункт 4](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** UI может показать запрошенный режим для неполной пары session/result.

**Исправление.** Studio сверяет bounded applied-run/v1 через TryReadAppliedRunV1, независимые pins, runtime lock для Engineering и решение для Qualification.

**Критерий закрытия.** Доказательство — согласованная пара документов P1 и отображённый applied mode. При несовпадении явный режим получает typed refusal. LegacyStrict сохраняет свой маршрут.

### Текущее состояние P2

Studio `CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV1` ограничивает размер всех трёх документов и глубину JSON, проверяет envelope и независимо переданные pins до разбора пары session/result. Затем сверяет результат и решение policy. Engineering требует session lock и receipt изоляции, Qualification — независимое решение по точной публикации. Успешное чтение само по себе не даёт полномочия на публикацию.

Статически подтверждённый путь UIv2 `CSharpHlsBuildCoordinator` → `CSharpHlsRunPolicyCompatibility.RequireAvailableRoute` → `CSharpHlsProducerHost` сохраняет `LegacyStrict` для отсутствующего явного режима. Явный запрос получает `StudioRunPolicyRouteRefusedException`; `RunPolicyPresentation.RefusalDetails` отображает typed refusal с requested, effective, исходами публикации и проверок. Локальный typed preflight отображается в обоих UI; StudioRoot проверяет ownership и lifetime перед обновлением сообщения. Reader applied-run в production не активирован. `Implemented` для bounded reader и отказа, `ProductionConnected` для LegacyStrict и отказа, `CrossProjectIntegrated` для явных режимов `Blocked`. `BuildConfirmed` фиксируется в индексе по результату выборочной сборки.

Для явных режимов нужны P1 receipt фактической изоляции, atomic writer и inventory с pins точного applied-run. Engineering дополнительно требует live session lock, Qualification требует независимое решение по точной публикации. До получения этих входов явные режимы остаются закрытыми. P2 требуется U3 и V3 для применимых явных режимов. Native и race acceptance остаются `NotRun`.


2026-12-22 · Closed inventory discovery подключён в `StudioWorkspaceLoader.OpenCoreAsync` после pinned artifact reads и до последнего pointer check. `StudioAppliedRunPublication.CaptureAsync` захватывает ровно три согласованных CandidateRunProvenance ID (`csharp-hls-run-policy-session`, `csharp-hls-run-policy-result`, `csharp-hls-applied-run`) из admitted inventory, all-or-none. Каждый документ ограничен 64 КиБ, envelope depth 8, sidecars depth 32. Читатель перепроверяет kind, basename, размер, inventory digest и байты, захваченные через pinnedFiles; частичный комплект, duplicate, malformed или pin mismatch возвращает отказ загрузки до принятия публикации. Session и loader Admission сохраняют одну immutable publication reference, `MatchesAdmission` проверяет её identity. UIv2 показывает `effectiveMode=null` и `EvidenceUnavailable` при наличии захваченного комплекта. `StudioAppliedRunPublication.TryRead` требует отдельно supplied expected envelope digest и request/applied pins. Independent execution pins, parent/provider authority и живой WriterReady для положительного Core пути пока не поставлены, поэтому production success caller отсутствует и явные режимы остаются `Refused`. `Implemented` и `ProductionConnected` относятся только к bounded inventory discovery и fail-closed UI. `CrossProjectIntegrated` остаётся `Blocked`; runtime, Native и Race — `NotRun`. BuildConfirmed: UIv2 SDK 11.0.101 Release x64 win-x64 без bridge flags на срезе до финальной сборки, 154 предупреждения и 0 ошибок; более поздний rebuild зафиксирует главный редактор handoff.
### P1 · сверка applied-run/v1 reader/writer · 22.12.2026

Core CLI `CSharpHlsCompileService.CompileCoreAsync` проверяет `--run-policy-format=applied-run/v1` и до компиляции возвращает typed `AppliedRunAuthorityUnavailable`, если нет approved isolation receipt и authorized atomic publication route. Локальный `CSharpHlsAppliedRunV1.Encode` не имеет production caller. Это сохраняет fail closed.

Studio Integration `CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV1` совместим со статическим Core writer по схеме и exact ordered fields. Reader и writer ограничивают artifact, session и result 64 КиБ. Reader сверяет independently supplied request/session/result pins и identity. Engineering требует session lock, Qualification требует independent decision. Успешное чтение является наблюдением и само не активирует маршрут.

Доступный P1 узел — подготовка и проверка writer, не включение его до authority. Без прямого approved receipt и atomic writer, связывающего applied decision, exact session/result, isolation и inventory с одной публикацией, производственный вызов добавлять нельзя. Typed refusal остаётся действующим. WriterConnected и критерий атомарной публикации остаются открытыми.

P1, 22.12.2026. CSharpHlsPublicationService.PublishAsync → CSharpHlsAppliedRunV1.PreparePublication готовит session/result/envelope одной request до CompilerPublication.CommitAsync, с проверкой invocation/request/snapshot, границ и обязательного claim. Статический ProductionConnected для publisher и отказа. Явный success из CompileCoreAsync ждёт поставщика authority. Studio согласовала ID; discovery ждёт independently pinned inventory. BuildConfirmed C Release net11.0 SDK 11.0.101 без bridge flags, 895 предупреждений и 0 ошибок. CrossProjectIntegrated Blocked, Native/Race NotRun.

### P1 · authority source audit · 22.12.2026 · Blocked

Core P1 проверил isolation source: CSharpHlsProcessIsolationReceiptReaderV1.TryRead использует внешние PinsV1, ограничивает receipt 256 КиБ и проверяет только CandidateOnly. Production-вызова reader в CLI нет. Linux prototype dispatch сохраняет TrustState и emission.Receipt как CandidateOnly supplements для RTL, но это не receipt применённой policy и не связывает scalar invocation с конкретным PID/creation time через trusted host state.

CSharpHlsProduceCommand.AuthorizeClaimAsync получает publication attempt Guid и вызывает ReadClaimDecisionAsync на delivery challenge. Эта проверка подтверждает разрешение claim для публикации, но не проверяет isolation receipt, process identity или applied policy pins. CSharpHlsCompileService отклоняет applied-run до компиляции; этот отказ сохраняется.

Для продвижения success нужен Core Policy/Host выдающий caller-independent receipt и pins для точного invocation, request/snapshot, producer и host image/source, PID+creation time, isolation grants, manifest, результат/compilation, admitted inventory/design set. Нужна проверка receipt через TryRead с pins, полученными из доверенного parent-process context, а не самого документа. Связать invocation с claim transaction и повторно удостоверить authority непосредственно в authorize callback до commit. Студия подтверждает reader schema/pins, но не является поставщиком этих host данных. Пока implementation отсутствует, authority EvidenceUnavailable, ProductionConnected только для typed refusal, applied-run success Blocked. Тесты не запускались.

### P1 · ParentInvocationLease · 22.12.2026 · Core Host · Proposed

Core ParentInvocationLease реализован как внутренний authority provider, привязанный к одному producer invocation, immutable proposal/pin set и staged manifest digest. Проверка перед publication move сверяет точный proposal. При успешном подтверждённом manifest provider фиксирует internal pins единожды. Повторный claim не переиспользует CAS. WriterReady live не подтверждён: production parent caller и IPC доставка authority context отсутствуют. Без них CompileCoreAsync сохраняет AppliedRunAuthorityUnavailable с effectiveMode=null до компиляции и публикации.

Потребитель Studio согласовал closed discovery трёх immutable документов applied-run/v1 из admitted inventory. Независимые StudioAppliedRunPinsV1 должны поступать от защищённого parent Host вместе с authority identity и подтверждённым manifest. Сам inventory или envelope не назначают effective mode. До появления caller и IPC применяются штатный отказ и Studio EvidenceUnavailable.

BuildConfirmed на Core HEAD 87eec2b7d892e6e989de5d60f065db0e6c17280e, SDK 11.0.101, CLI Release net11.0 --no-restore без bridge flags: 895 предупреждений, 0 ошибок. Тесты не запускались, Native/Race NotRun. Следующий узел принадлежит Core Host/IPC owner: передать live ParentInvocationLease для exact producer invocation и pins, удерживаемые до завершения manifest claim.


### 2026-12-22 · P2 · сверка лимитов reader

На Studio `7303b17881eb6da90ee337a786a55df91254952a` текущий `StudioAppliedRunPublication.CaptureAsync` применяет предел 65 536 байт и JSON depth 8 ко всем трём документам. `CSharpHlsRunPolicyReader` также разбирает session/result с depth 8. Запись выше о depth 32 описывает прежний срез. Core `fbf80bef58be0f89535d5d7ac4d7686a569c6afa` с локальной правкой `CSharpHlsCompilationResult.cs` использует depth 8 для session/result. Wire v1 сохранён.

Критерий P2 Integrated — одно раскрытие applied mode после проверки того же admitted комплекта с независимо переданными pins исходной попытки и принятым live G3. P2 сохраняет ReaderReady, положительное раскрытие Blocked. Core Host/HB deployment ожидается с утверждёнными launcher, CA и leaf credentials, independently supplied leaf pins и источником полномочий для `ParentInvocationLease`. От Studio deployment требуется утверждённый endpoint и исходный `ExpectedContext` того же запуска.

### 2026-12-22 · P1 · dispose while authority callback is in flight

`ParentInvocationLease` разделяет сериализацию чтения и lock состояния. Dispose помечает lease и очищает live state, не ожидая внешнего authority callback; завершившийся callback не может после dispose закрепить результат или раскрыть applied data. Перед выдачей повторно проверяются exact proposal, pins и cancellation token. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` плюс локальные правки; C Release `net11.0`, SDK 11.0.101, `--no-restore`, без flags, 19 projects/assets, 1005 warnings, 0 errors, 8.26 s. Live G3 caller, deployment и authority остаются недоступны; production activation не выполнялась. Native/Race и tests `NotRun`.

### 2026-12-22 · P1 · cancellation and revoke while awaiting live pins

`ParentInvocationLease.ReadLivePins` теперь ожидает занятый `readGate` через `Monitor.TryEnter` с интервалом 50 ms, проверяя отмену и Dispose во время ожидания. Второй authority callback не запускается при обнаруженной отмене или отзыве; уже выполняющееся чтение зависит от срока authority, поздние pins отклоняются. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` плюс локальная правка `CSharpHlsAppliedRunV1.cs`. C Release `net11.0 --no-restore`, SDK 11.0.101, 19 transitive project/assets проверены: 895 warnings, 0 errors, 3.23 s. Live writer/production caller G3 и P2 disclosure Blocked; отказ и `LegacyStrict` сохранены. Native/Race/tests `NotRun`.
