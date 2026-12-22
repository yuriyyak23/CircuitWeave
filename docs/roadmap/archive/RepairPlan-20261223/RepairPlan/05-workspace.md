# 05 · UIv2 workspace admission и публикация

## U1–U3 · локальная приёмка после ADR-0031

1. **U1.** Studio при открытии проверяет выбранный root, ticket, generation, manifest и каталог под PublicationCommitLease. Для старого workspace без policy показывать неизвестный исторический уровень. Разрешить просмотр только валидных данных. Для resume запросить свежую authority и сверить [R2](03-retention.md). Не запускать инструмент по пути из импортированных настроек.
2. **U2.** [ProducerHost](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs) получает ожидаемый контекст от host, [P2](02-policy.md) сопоставляет admitted documents, inventory и original receipt. Под тем же ticket передать immutable view model. Повторить проверку владельца UI непосредственно при переключении. Не использовать TLS ACK как workspace admission.
3. **U3.** [ProduceCommand](../../../src/CircuitWeave.Cli/CSharpHlsProduceCommand.cs) и AuthorizePublicationClaim проверяют attempt, predecessor и deadline один раз на выдачу права. HB ReplaceProjectPin сверяет ожидаемую revision внутри CAS. До CAS отмена исключает запись. После подтверждённого commit отмена блокирует устаревшее обновление UI, сохраняя факт commit. При CommitUnknown recovery читает ledger по исходному attempt и сопоставляет manifest, claim и predecessor. Чужой latest не подтверждает успех. Пока исход неизвестен, сохранять last-good и не повторять CAS.
4. Версионировать projection отдельно от pipe-v3/v7/v9. Не подавать local receipt в protected reader. Зафиксировать реальные DLL/SHA, runtime и flags для обычного и resumed пути раздельно. Приёмка включает конкуренцию, отмену, потерю доставки, restart и GC. Дополнительное подтверждение утверждённого комплекта G4 — [PQ-20](../QualificationTrustPlan/06-verdict.md).

Ниже — детали исходных маршрутов и исторические срезы.


<a id="u1"></a>
## U1 · Обычное открытие и last-good

[Очередь, пункт 7](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Поздняя загрузка может заменить last-good после смены root.

**Исправление.** Studio перепроверяет ticket, выбранный root и артефакты под PublicationCommitLease до переключения документов.

**Критерий закрытия.** В G4 предъявить исходный и итоговый root. При отказе сохранить last-good, при доказанной потере актуальности пометить stale.

### Текущее состояние U1

`StudioWorkspaceLoader.OpenCoreAsync` проверяет artifact/Graph и pinned HWIR. `WorkspaceLoadCoordinator.PrepareAsync` готовит bindings и выбранный root. `PublicationCommitLease.AcquireAsync` удерживает проверенные manifest и артефакты через `StudioPublicationFiles.HoldAsync`. Затем `StudioRoot` вызывает `AcceptedWorkspaceState.TryAccept` и публикует состояние после claim. Проверяются ticket, identity, revision и отмена. Stale, отмена или отказ сохраняют last-good. Для G4 нужны обычное открытие и гонки в утверждённой конфигурации.

При смене root отказ повторной проверки lease проходит через `TryRetainAfterUnprepared`. Если операция сохраняет владение ticket и документами, наблюдённый отказ помечает last-good как stale даже при поздней отмене. Отменённое чтение без наблюдённого отказа и операция, потерявшая владение, сохраняют текущее состояние.

<a id="u2"></a>
## U2 · Typed host result

[Очередь, пункт 7](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Опоздавший typed result может попасть в другую сессию.

**Исправление.** Studio сопоставляет результат X2 с текущим ticket, request и exact receipt перед обновлением UIv2.

**Критерий закрытия.** Связать host result и принятую UI identity. Смена владельца ticket исключает применение устаревшего ответа.

### Текущее состояние U2

Штатная доставка обычных результатов подключена через `CSharpHlsProducerHost` и workspace coordinator. `PreparedScalarPublication` сверяет manifest и фактически загруженные артефакты с путями, размерами и SHA-256 Host inventory. При наличии authenticated commit дополнительно сверяются request, manifest и response digests с Host result. Отсутствие такого commit само по себе не подтверждает полномочия публикации. Resumed result требует X2 и точный stage response. Core/HB передают approved G1–G3, R1 и живую authority до подключения U2/R2. Stage, подтверждение публикации и решение о допуске остаются отдельными.

2026-12-22 · Статический аудит обычной доставки U2. `PreparedScalarPublication.CaptureAsync` открывает одну pinned loader snapshot и сверяет Host inventory с manifest и каждым загруженным artifact; `Consume` требует точный project path и одноразовую передачу. `WorkspaceLoadCoordinator.PrepareAsync` сохраняет это состояние при подготовке и проверяет admission. `StudioRoot` сверяет ticket/cancellation, удерживает `PublicationCommitLease` и вызывает claim непосредственно перед синхронной публикацией принятого состояния; отмена или отказ сохраняют last-good. Подтверждённого дефекта normal path не найдено. Это не даёт runtime/G4 свидетельства: external authority остаётся недоступна. Тесты и сборки не запускались.

<a id="u3"></a>
## U3 · Сверка исходной попытки в текущей сессии

[Очередь, пункт 7](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Потеря ответа после CAS оставляет CommitUnknown. Повторный CAS создаёт риск второй публикации.

**Исправление.** Core Publishing, HB и Studio сверяют в той же сессии исходный AttemptId, exact receipt и один claim. Для pipe-v3/v7 и receipt v9 проверить отказ доставки, отмену, stale и конкуренцию.

**Критерий закрытия.** Предъявить единственный переход ledger и подтверждённый pin либо сохранить неопределённость и last-good. Для resumed пути нужны U2/R2 и применимая P2. G4 открывает V3.

### Текущее состояние U3

- **Core.** Publisher сверяет исходное предложение под тем же lock и file witness. Live claim расходуется один раз. `CSharpHlsProduceCommand` проверяет имена private receipt и размер frame до CAS. Предел 512 КиБ в pipe-v3 включает READY, тег, MAC и точный UTF-8 payload. При сбое файловой доставки после подтверждённого commit, когда оба имени receipt свободны, Core выдаёт один attempt-bound stderr frame с пустым stdout и exit 2. Усечённая доставка не пересылается. При ошибке Move witness сверяет исходный pending и ready. Подтверждённый pending при свободном ready даёт отказ доставки и сохраняется. Повторного Move или CAS нет.
- **Host.** `CSharpHlsPublicationSession.TryAuthorizeClaim` под lock атомарно резервирует один attempt ID в живой сессии и отвергает второй claim, отменённый или закрытый attempt. Профиль live claim без publication session закрывается до запуска, поэтому fallback без сессии не выдаёт claim. `BoundedProcessRunner` передаёт READY ID callback текущей сессии, а host требует точного совпадения выданного и разрешённого ID до чтения private receipt. ID затем сохраняется в pending attempt для сопоставления receipt и recovery; повторный CAS не выполняется. `GetPublicationClaimReadyByteCount` и `DeliveryKey.ClaimStream` учитывают READY, тег, MAC и payload в общем лимите 512 КиБ для pipe-v3, включая маршруты с повышенным лимитом stderr. Поддерживаются private-file/v2 и отдельная capability pipe-v3 в opt-in профиле v7. Stderr recovery требует отсутствия конфликтующего file receipt, точного MAC, request/challenge, пустого stdout, exit 2 и полного вывода.
- **Допуск и reopen.** После проверки receipt Host штатно сверяет manifest, inventory и актуальность сессии. UIv2 принимает профиль v7. RAM catalog читает Host receipt v9 и v5–v8. Архив закрепляет response и метаданные доставки. MAC проверяется при живом приёме. Прежние профили сохраняют согласованные transports.
- **HB RAM save.** `CSharpHlsRamCatalog` удерживает исходную попытку с точным receipt и дескрипторами staging. Отложенный claim одноразовый, выполняется после проверки stage и под той же HB authority. Смена authority отклоняется до validation или cleanup. Подтверждённый pin сохраняется при сбое локальной доставки или неподтверждённой очистке. При неизвестном исходе staging сохраняется для допустимой сверки, без повторного CAS или Move.
- **Отказ.** Stale, cancellation, конфликтующий receipt, потеря ID или подтверждения не заменяют last-good. Если commit остаётся неопределённым, Host удерживает исходный контекст `CommitUnknown`. Диагностическое чтение указателя не авторизует допуск. Гарантия ограничена текущей сессией.

2026-12-22 · Статическая сверка U3 Studio/HB RAM save. PendingRamSave.ReconcileAsync забирает pending через Interlocked.Exchange(ref pending, null), связывает исходные дублированные parent/stage handles и token lifetime, поэтому reconcile claim одноразовый. До восстановления сверяются SHA записи и тот же HB authority; callback только читает исходный pin и валидирует его по сохранённым capture/BIR/architecture. Публикация проверяет stage witness и выполняет один Directory.Move; при неопределённом исходе повторного move нет, подтверждённый HB pin сохраняется при сбое локальной доставки. Stream reader требует исходный challenge, attempt ID, proposed/observed manifest и predecessor; несовпадающий attempt остаётся CommitUnknown. Это статическая сверка, без нового runtime/G4 свидетельства. Build и Native/Race acceptance не обновлялись, тесты не запускались.

Core CLI Release net11.0 `--no-restore` без bridge flags собран локально с SDK 11.0.101, exit 0, 5911 предупреждений и 0 ошибок. ToolProviders, Integration и UIv2 также собраны без bridge flags для среза Studio с проверкой полного лимита pipe-v3. Защищённый запуск ждёт утверждённые Core/HB DLL/SHA и launcher/runtime pins, G4 и применимую P2. Native execution и race acceptance — `NotRun`. [Команды и границы сборок](README.md#build) · [QA](../../TEST_TODO.md).


### 2026-12-22 · U3 · срок сверки RAM set

`ConfirmVariantSetInstallationAsync` проверяет монотонный срок 15 секунд от исходного Move до чтения, claim и после проверки исходного proposal witness, включая подтверждение private proposal. По истечении срока результат остаётся `CommitUnknown` с исходным attempt и pins. Claim, CAS и wire не менялись. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` с локальной правкой U3; C Release net11.0, SDK 11.0.101, `--no-restore`, без bridge flags, 19 project assets, 5911 warnings и 0 errors. G4 ждёт approved DLL/SHA, runtime и live acceptance. Native/Race и тесты `NotRun`.

### 2026-12-22 · U1 · Integrity проверки manifest и полного каталога

В Core `StudioCurrentSnapshotIntegrity.VerifyAsync` проверяет внутренний manifest при publisher pre-CAS проверке текущего snapshot и при recovery через `VerifyInstalledAsync`, в том числе для read-only сверки исходной попытки U3. Дубликаты свойств manifest и коллизии имён без учёта регистра во всех фактических файлах, включая неиндексированные, дают отказ `CWSP1309`. Прежние форматы и лимиты сохранены. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` с локальной правкой StudioCurrentSnapshotIntegrity.cs; CLI Release SDK 11.0.101 `--no-restore`, 1005 warnings, 0 errors. U1 admission остаётся EvidenceUnavailable до G4 и проверки исходной попытки. Native/Race и тесты `NotRun`.

### 2026-12-22 · U3 · срок publisher recovery

`StudioSnapshotPublisher` применяет единый монотонный deadline 15 секунд от исходного Move до и после обычной проверки witness, readback после ошибки Move, включая подтверждение ещё private proposal, и readback после consume единственного claim. Просрочка сохраняет `CommitUnknown` с исходными attempt и pins. Повторных Move/CAS и wire изменений нет. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` с локальной правкой `StudioSnapshotPublisher.cs`; C Release net11.0, SDK 11.0.101, `--no-restore`, 19 production projects после проверки refs/assets, 1005 warnings и 0 errors (4.77 s). G4 ждёт approved DLL/SHA, runtime и live evidence. Native/Race и тесты `NotRun`.
