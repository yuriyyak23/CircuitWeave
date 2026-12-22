# 03 · Удержание, публикация и восстановление

## R1/R2 · локальная приёмка после ADR-0031

**R1.** HB выделяет из [Engine](</C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/CoreHlsCaptureEngineV1.cs>) общие операции удержания и сверки bytes. Развести проверенный local input lease и AcquireApprovedInputLease. Не конструировать фиктивные approved pins. На вход подать snapshot, revision, selection, inventory и срок. Зафиксировать immutable manifest с ключами стадий, фактическим runtime и ссылкой на execution record. При сборке мусора учитывать активные чтения, pending commit, last-good и незавершённое восстановление. Под блокировкой повторить проверку достижимости перед удалением. При истечении аренды прервать выдачу.

**R2.** В [ReopenCoreAsync](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs) вынести общую проверку после авторизации. Новый local caller получает capability host, старый ResumeApprovedAsync сохраняет challenge и protected deployment. Не переносить доверие из имени API. Сверить revision, request, compatibility key, selection и SHA каждой зависимости до чтения, повторно после RenewLease и перед выдачей. При частичной несовместимости запускать заново только зависимые стадии по явному запросу. Возобновление создаёт новую запись исполнения со ссылкой на origin. Recovery неизвестного commit ищет исходную запись.

Критерий — конкурентный читатель переживает GC, проигравший writer не меняет указатель, restart восстанавливает прежний или целиком новый набор. После [X2](04-host.md) сравнить resumed и fresh на одних входах. [PQ-11](../QualificationTrustPlan/03-deployment-capture.md) и [PQ-12](../QualificationTrustPlan/04-protected-host.md) добавляют независимую проверку. Далее исторический контекст и детали реализации.


<a id="r1"></a>
## R1 · Retained checkpoint и live lease

[Очередь, пункт 5](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** GC или другой writer может вытеснить retained root во время чтения или после restart.

**Исправление.** Core/HB сверяют адрес, owner и поколение ledger под AuthorityLock, удерживают lease через использование root. При неизвестном результате перепроверяют исходную запись.

**Критерий закрытия.** Зафиксировать ledger до и после конкуренции, restart и GC. Живой root достижим, истёкший lease исключает выдачу. Требуется G1 для protected пути.

### Текущее состояние R1

`CompilerStageStore.Open/Retain/Collect` и `PersistentHardwareMemoryStages` обеспечивают локальное удержание, а HB исполняет retained callback под `AuthorityLock` после проверки ownership и адреса. Неизвестная публикация корня сверяется одним bounded readback по исходным generation, ledger digest и closure без повторного Advance. Отмена, отсутствующий корень и повреждение дают различимые отказы. Защищённая цепочка ждёт approved SDK, живую workspace authority и G4 для синхронизации, restart/GC и competing writers. Native/Race — `NotRun`.

<a id="r2"></a>
## R2 · Публикация resumed result

[Очередь, пункт 5](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** После reopen результат может ссылаться на сменившийся root или просроченную аренду.

**Исправление.** Core/HB принимают exact receipt X2, сверяют неизвестный Advance до Release, повторно проверяют срок аренды и отмену при выдаче resumed result.

**Критерий закрытия.** Связать retained identity, receipt и подтверждённое поколение публикации. При неопределённом исходе передать исходную попытку в U3.

### Текущее состояние R2

`ResumeApprovedAsync` → `ReopenCoreAsync` проверяет input identity, retention и живой lease. Core сверяет неизвестный Advance до Release, который сам может продвинуть ledger. Перед выдачей receipt проверяются отмена и срок последней аренды после Release. Подключение к штатной публикации resumed result ждёт точный typed результат X2 и G4. Неизвестный исход удерживает исходную попытку для сверки в текущей сессии, без повторного CAS. Для допуска нужны точный receipt, live lease и одноразовый claim. Удержание исходной физической попытки и допуск UI описаны в [U3](05-workspace.md#u3).

Владельцы Core Orchestration/CLI и HB Capture. Активная защищённая цепочка требует [G1–G3](README.md#gates).

Studio `TryReadRetainedRamResumeInputsAsync` сверяет SHA-256 запроса и pin записи до обращения к HB за authoritative checkpoint, затем повторно сверяет запись. Сохраняет request/snapshot origin для exact replay. При изменении записи или запроса возвращает отказ. Защищённый resume остаётся заблокирован до X2, live authority/lease и G4.

### 2026-12-22 · R1 · Локальная очистка при параллельном чтении

На Windows collector оставляет занятую локальную копию до следующего прохода, если удаление после проверки retained bytes возвращает ERROR_SHARING_VIOLATION. Остальные копии обрабатываются в том же проходе. Изменение подключено через --bridge-collect. Core 4ccb5922588a12629e347f3e64dbc8ebd5f3a813, сборка O Release net11.0 SDK 11.0.101 --no-restore прошла с 2956 предупреждениями и 0 ошибок. Native/Race NotRun. Для protected R1 остаются нужны G1 и live authority. R2 ждёт X2 и G4.

### 2026-12-22 · R1 · ограниченное чтение recovery floor

HB `ReadRecoveryFloor` теперь выделяет буфер по единожды проверенной длине 33–4096 байт, выполняет точное чтение и проверяет EOF и неизменность длины. Усечение нормализуется в `InvalidDataException`. Подписанная запись и CAS не менялись. Вызов подключён через `Load` при restart и `ReconcileProjectPin`. HB `2ef8f4b28b6bf0bcc47e6f62d3306bb3084edd81` с локальным изменением `SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs`. Сборка H Release net11.0, SDK 11.0.101, `--no-restore`, без bridge flags, 0 ProjectReference, 0 предупреждений и 0 ошибок. Protected R1 ждёт утверждённый deployment и ledger evidence живой аренды. R2 ждёт X2/G4. Native/Race и тесты `NotRun`.

### 2026-12-22 · R1 · ограниченное чтение Core retention inputs

`HardwareBridgeStageRetention.ReadBounded` теперь выделяет буфер по единожды проверенной длине, выполняет точное чтение с EOF и сверяет длину после чтения. Отмена проверяется до возврата bytes, при ошибке буфер очищается. Через `HardwareBridgeStageRetention.Open` это покрывает reopen manifest размером от 1 байта до 1 МиБ и key ровно 32 байта до открытия HB workspace. Схема и pins не менялись. Core `fbf80bef58be0f89535d5d7ac4d7686a569c6afa` с локальными правками P1/U3, V1 и R1. Метод собирается только при `HARDWAREBRIDGE_CAPTURE_HOST`; индекс требует independently approved SDK DLL/SHA и три bridge flags, поэтому BuildConfirmed для этого пути пока отсутствует. Protected R1 ждёт G1 и ledger evidence живой аренды, R2 ждёт X2/G4. Native/Race и тесты `NotRun`.

### 2026-12-22 · R1 · отмена ожидания retained store gate

`CoreHlsSnapshotStoreV1.WithRetainedCheckpoint` и `FindCompilerCheckpoints` теперь ждут `_gate` с проверкой отмены каждые 50 мс при cancellable token; default token сохраняет blocking ожидание. После входа проверка отмены выполняется до `CaptureWorkspace`. Exact callback остаётся под прежними gate и `AuthorityLock`, CAS не менялся. HB `2ef8f4b28b6bf0bcc47e6f62d3306bb3084edd81` с локальными правками `CoreHlsCaptureEngineV1.cs`, `CscCaptureHost.cs`, `CoreHlsSdkProjectCaptureAdapterV1.cs`. H Release net11.0, SDK 11.0.101, `--no-restore`, 0 ProjectReference, assets проверены, 0 предупреждений и 0 ошибок (1.05 s). Локальная DLL SHA-256 `039a827c8e7a485318aa385dcc63b63c94ca9b6b1b8cf008643760916b5014e1`, без deployment approval. Native/Race и тесты `NotRun`. Live G1/workspace authority evidence отсутствует; R2 ждёт X2/G4.

### 2026-12-22 · R2 · отменяемое ожидание snapshot gate

`ProjectPin`, `ClaimProjectReplacement` и `RenewLease` используют общий `EnterSnapshotGate`: при cancellable token ожидание проверяется каждые 50 мс, после входа token проверяется до IO или claim. Scope lock, wire, pins и CAS сохранены. HB `2ef8f4b28b6bf0bcc47e6f62d3306bb3084edd81` с локальными правками `CoreHlsCaptureEngineV1.cs`, `CscCaptureHost.cs`, `CoreHlsSdkProjectCaptureAdapterV1.cs`. H Release net11.0, SDK 11.0.101, `--no-restore`, 0 ProjectReference, assets проверены, 0 предупреждений и 0 ошибок (1.00 s). Локальная DLL SHA-256 `9f4d1223f5bf88c51ce11843645100c1af748b19cb96eccdd01bacbb3f420ab9`, без approval. Live R2 ждёт X2/U2/G4 и применимую P2. Native/Race и тесты `NotRun`.
