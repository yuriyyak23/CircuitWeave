# 02 · Политика фактического запуска

## Действующая спецификация P1/P2

[ADR-0031](../../adr/ADR-0031-optional-qualification.md) задаёт совместимость. Обычные Standard/ExtendedLocal имеют отдельные подтверждённые live publication проходы. Для packed CPU admission/publication остаются открыты; CandidateOnlyVerified не закрывает их. Сохранить чтение прежних архивов и typed refusal до появления authority.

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

<a id='p1'></a>
<a id='p2'></a>
Текущая зависимость — Local store admission и mutation-bound CAS из фаз 03/05. До live ExpectedContext из того же Host scope и подтверждённого commit сохранять AppliedRunAuthorityUnavailable; capability не объявлять. ReaderReady draft 1 не является WriterReady.

## Historical status · 2026-12-23 · P2 ordinary Local reported closed for one attempt

The recorded ordinary Local Standard attempt reported Core CompilePipeline, Local store admission, one AuthorityLock CAS, commit document delivery and Studio `TryReadAppliedRunV2` passing with the same invocation, attempt, claim, ledger and manifest pins. Its capability record was `circuitweave.csharp-hls-applied-run-capability/v1` with `WriterReady=true` and `Integrated=true`. This is a historical, attempt-scoped report, not current approval for later revisions. LegacyStrict and typed refusal remain unchanged. ExtendedLocal, resumed/recovery, lost ACK, concurrent writers and protected PQ acceptance remain separate.

Current cross-project status is **not confirmed as WriterReady/Integrated**. The latest 2026-12-27 reconciliation in [RepairPlanErrorsTask](../RepairPlanErrorsTask/README.md) requires current same-attempt Host `ExpectedContext`, independently pinned raw receipt/observation, approved bridge DLL/SHA and durable ACK evidence before promoting the historical claim.

## Актуальность и оставшаяся работа

Действующая очередь и межпроектные зависимости: [CURRENT.md](CURRENT.md). Верхние разделы этого документа сохраняют acceptance contract; формулировки исходного предложения не означают, что перечисленная реализация всё ещё отсутствует. Статус устанавливается по CURRENT и свежим handoff.

Полная прежняя хронология, исходные ID/заголовки, точные pins и runtime evidence сохранены в [архиве](../archive/RepairPlan-refresh-20261224/RepairPlan/02-policy.md) и [индексе](../archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md). Исторические результаты действуют только для своих входов; не переносятся на новый runtime.

## F15/P1/P2 · Core source audit · 2026-12-27 · Blocked/NotRun

Independent read-only review `/root/review_f15_policy` found no confirmed local policy-resolution defect. `CompileCoreAsync` calls `PreflightRunPolicyV2` before request parsing/compilation. A resolvable v2 request still returns typed `AppliedRunAuthorityUnavailable` with `authority=None` when the trusted Host route is absent; `StrictIndependent` and nonempty provider selections return typed `PolicyProviderUnavailable`. The direct CLI recognizes applied-run/v2 or an explicit evidence profile and refuses before execution. The v2 resolver profiles are Standard, ExtendedLocal and StrictIndependent; Core has no `LegacyStrict` symbol, so LegacyStrict compatibility remains a legacy/external contract and is not inferred from this source review.

Applied-run/v2 staging requires every mandatory check to pass. Optional ExtendedLocal observations are declared in the policy; if any declared observation is not Passed, staged result evidence is `Incomplete`. Core stages its three policy supplements before publish, but exposes applied pins only after `Outcome == Committed`, exact manifest match and fresh live-pin readback. HB `CommitAndDeliverAuthorizedPublicationAsync` performs CAS before delivery; its confirmed commit is the sixth document. This source trace does not establish that Studio admitted six raw documents on a current same-attempt run.

Current status remains **not WriterReady/Integrated**. Host must supply immutable policy/selection derived from the original invocation scope, original claim/lease/deadline, exact same-attempt ExpectedContext and confirmed CAS/ledger; Deployment must provide the approved HB assembly, independent SHA and matching SDK/runtime/flags; Studio must provide the agreed six-document reader/raw-pin contract and post-commit same-attempt readback. Resume reader-first after those inputs match one attempt; then use the exact conditional Release graph and separately authorized runtime evidence. Keep direct CLI typed refusal while authority/policy is unresolved. Tests, smoke and restore remain NotRun; WinUI excluded.
