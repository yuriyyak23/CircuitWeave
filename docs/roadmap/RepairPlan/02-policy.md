# 02 · Политика фактического запуска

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
