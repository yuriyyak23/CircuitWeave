# 05 · UIv2 workspace admission и публикация

<a id="u1"></a>
## U1 · Обычное открытие и last-good

`StudioWorkspaceLoader.OpenCoreAsync` проверяет artifact/Graph и pinned HWIR. `WorkspaceLoadCoordinator.PrepareAsync` готовит bindings и выбранный root. `PublicationCommitLease.AcquireAsync` удерживает проверенные manifest и артефакты через `StudioPublicationFiles.HoldAsync`. Затем `StudioRoot` вызывает `AcceptedWorkspaceState.TryAccept` и публикует состояние после claim. Проверяются ticket, identity, revision и отмена. Stale, отмена или отказ сохраняют last-good. Для G4 нужны обычное открытие и гонки в утверждённой конфигурации.

<a id="u2"></a>
## U2 · Typed host result

Штатная доставка обычных результатов подключена через `CSharpHlsProducerHost` и workspace coordinator. Resumed result требует X2 и точный stage response. Core/HB передают approved G1–G3, R1 и живую authority до подключения U2/R2. Stage, подтверждение публикации и решение о допуске остаются отдельными.

<a id="u3"></a>
## U3 · Сверка исходной попытки в текущей сессии

- **Core.** Publisher сверяет исходное предложение под тем же lock и file witness. Live claim расходуется один раз. `CSharpHlsProduceCommand` проверяет имена private receipt и размер frame до CAS. Предел 512 КиБ в pipe-v3 включает READY, тег, MAC и точный UTF-8 payload. При сбое файловой доставки после подтверждённого commit, когда оба имени receipt свободны, Core выдаёт один attempt-bound stderr frame с пустым stdout и exit 2. Усечённая доставка не пересылается. Исправлен `StoreCommittedFrame`: если Move завершился ошибкой и witness подтверждает исходный pending при свободном ready, возвращается false. Pending сохраняется, stream fallback при занятом имени запрещён. Повторного Move или CAS нет.
- **Host.** `BoundedProcessRunner` передаёт READY ID callback текущей сессии. `CSharpHlsProducerHost` сохраняет разрешённый ID до отправки решения и сверяет его с результатом launcher. До расходования разового ключа требуется разрешение именно на этот ID. `BoundedProcessRunner.GetPublicationClaimReadyByteCount` и `DeliveryKey.ClaimStream` учитывают READY, тег, MAC и payload в общем лимите 512 КиБ при приёме pipe-v3, включая маршруты с повышенным лимитом stderr для других результатов. Поддерживаются private-file/v2 и отдельная capability pipe-v3 в opt-in профиле v7. Stderr recovery допускается только при отсутствии конфликтующего file receipt, с точным MAC, request/challenge, пустым stdout, exit 2 и полным выводом.
- **Допуск и reopen.** После проверки receipt Host штатно сверяет manifest, inventory и актуальность сессии. UIv2 принимает профиль v7. RAM catalog читает Host receipt v9 и v5–v8. Архив закрепляет response и метаданные доставки. MAC проверяется при живом приёме. Прежние профили сохраняют согласованные transports.
- **HB RAM save.** `CSharpHlsRamCatalog` удерживает исходную попытку с точным receipt и дескрипторами staging. Отложенный claim одноразовый, выполняется после проверки stage и под той же HB authority. Смена authority отклоняется до validation или cleanup. Подтверждённый pin сохраняется при сбое локальной доставки или неподтверждённой очистке. При неизвестном исходе staging сохраняется для допустимой сверки, без повторного CAS или Move.
- **Отказ.** Stale, cancellation, конфликтующий receipt, потеря ID или подтверждения не заменяют last-good. Если commit остаётся неопределённым, Host удерживает исходный контекст `CommitUnknown`. Диагностическое чтение указателя не авторизует допуск. Гарантия ограничена текущей сессией.

Core CLI Release net11.0 `--no-restore` без bridge flags собран локально с SDK 11.0.101, exit 0, 5911 предупреждений и 0 ошибок. ToolProviders, Integration и UIv2 также собраны без bridge flags для среза Studio с проверкой полного лимита pipe-v3. Защищённый запуск ждёт утверждённые Core/HB DLL/SHA и launcher/runtime pins, G4 и применимую P2. Native execution и race acceptance — `NotRun`. [Команды и границы сборок](README.md#build) · [QA](../../TEST_TODO.md).
