# 04 · Изолированный host и typed stage

## X1/X2 · локальная приёмка после ADR-0031

**X1.** Владелец Host вводит внутреннюю фабрику ограниченной invocation lease перед [CompileCoreAsync](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.cs). Реестр связывает одноразовый challenge, attempt, request, workspace root, права чтения и записи, поколение, deadline и CancellationToken. Не принимать полномочия из JSON. Для доверенного вызова в процессе передавать непрозрачный handle. Для отдельного процесса использовать приватный канал с ограничением доступа и привязкой к запущенному child. Передать только handles, нужные конкретной стадии. Отклонить повторное подключение. Сначала подтвердить Local в процессе, затем отдельно подтвердить WSL.

Studio ToolProviders сохраняет WslCgroupProcessRunner, bubblewrap, минимальные mounts, лимиты и очистку дерева. Host наблюдает завершение, сверяет фактические runtime и exit status. На timeout, отмене или разрыве закрыть право публикации, остановить дерево, дождаться cleanup и пометить незавершённый результат. Если доступен только PID посредника без контроля lifecycle, не объявлять такой маршрут поддержанным. Независимая аттестация конечного гостя вынесена в [PQ-08](../QualificationTrustPlan/04-protected-host.md).

**X2.** После H3/R1 взять из [Reopen](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs) неизменённые bytes retained-stage/v1. Версию authority указать во внешнем envelope. Проверить лимиты всей стадии, run, revision, origin, stage SHA и фактическую policy. Обновить lease до передачи и проверить срок после последнего чтения. Получатель сверяет с контекстом host, удерживает lease до решения U2 и освобождает его при любом исходе. Повторная доставка читает прежний outcome. Запрещены повторное выполнение и новый claim из-за потери ответа.

Приёмка требует наблюдаемого lifecycle, bounded delivery и отказа при чужом attempt, истёкшем lease и подмене stage. Далее сохранены требования защищённой версии и история.

### X1 · Windows in-process compiler launch · 22.12.2026

В HardwareBridge `LocalCompilerHost.Issue` закрепляет invocation, attempt, request SHA, root, generation, deadline и immutable compiler selection. Выданный `LaunchLease` принимается один раз только своим host. Host lifetime cancellation, `Dispose` и истечение срока закрывают запуск и выдачу completion. Windows compiler process начинается suspended, проходит проверку токена AppContainer и назначается в ограниченный Job до resume. При отмене host завершает Job и проверяет опустошение. Успешная выдача completion требует завершения дерева и повторной сверки закреплённых runtime files.

Lease разрешает запуск внутри trusted in-process host. Публикация зависит от будущего Host ExpectedContext, exact capture admission, исходного claim и workspace CAS. Production Core CLI, MSBuild child IPC, Windows/WSL end-to-end containment и cleanup общих ресурсов требуют отдельного подключения и приёмки. Для Windows caller host предоставляет provisioned AppContainer identity, разрешённые чтения и отдельный пустой TEMP. Сборки H/HP подтверждают одну конфигурацию. Native/Race `NotRun`.

### X1 · Local MSBuild IPC v1

`LocalMsBuildCompiler.RunAsync` запускает выбранный MSBuild в Job. У CscLaunchProbe есть явный режим клиента с одноразовым current-user Named Pipe. Host сверяет PID с kernel pipe handle, проверяет image path, членство в своём Job и прямого родителя MSBuild под открытыми process handles. Канал передаёт ограниченные argv и код возврата. Local lease, выбор `csc.dll` и право запуска остаются внутри Host. Обрыв соединения отзывает попытку. Возврат требует ACK от probe и завершения дерева MSBuild. Этот вариант принимает один вызов Csc доверенного MSBuild проекта и его доверенных imports/tasks. Сам Csc работает через существующие AppContainer и отдельный Job.

Core CLI и Studio ещё не получают live ExpectedContext. Workspace CAS и writer остаются закрыты. WSL и передача возобновлённой стадии требуют отдельного маршрута. Native/Race `NotRun`.


<a id="x1"></a>
## X1 · Доверенный launcher

[Очередь, пункт 6](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Подмена launcher, peer или staged bytes разрушает привязку к проверенному runtime.

**Исправление.** Core host и HB authority сверяют issuer, challenge, peer SID и образ, capabilities, containment, runtime inventory и staged inputs до передачи управления.

**Критерий закрытия.** Для G3 приложить утверждённые launcher/runtime pins и подтверждение IPC peer. Отказ любой проверки завершает маршрут до передачи результата.

### Текущее состояние X1

`CSharpHlsProducerHost` проверяет pinned runtime inventory, exact capabilities и staged inputs до запуска. Snapshot передаётся отдельно с исходным request pin. G3 требует утверждённый protected launcher и issuer для challenge/governance, проверенные IPC ACL, peer identity, bounded messaging и process containment. Локальный launcher-кандидат требует независимого утверждения SHA и установки. Публикационный claim [U3](05-workspace.md#u3) привязан к уже запущенной операции.

<a id="x2"></a>
## X2 · Штатный resumed stage

[Очередь, пункт 6](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Историческое чтение receipt не покрывает доставку под live lease.

**Исправление.** После H3, R1, X1 и G3 Core ограничивает весь Encode до освобождения retained run. Studio принимает reopened-stage/v1 через ToolProviders с точным receipt и проверяет composition.

**Критерий закрытия.** Зафиксировать одинаковые digest и identity на выдаче и приёме, включая inline и внешний payload. Превышение лимита или отмена исключают выдачу U2/R2.

### Текущее состояние X2

**Implemented** для локального Core API. `ReopenCoreAsync` проверяет полный закодированный envelope через `ReopenedStageReceiptV1.Encode` до освобождения retained run. `ResumeApprovedAsync` повторно проверяет отмену после последней проверки живых входов. При отказе retained run сохраняет ответственность за cleanup.

**ProductionConnected** до Core host API. `AttachReopenedCatalog` в Studio потребляет capability. Для исторического receipt `HardwareSourceExportDialog.InspectCoreRecordAsync` вызывает `CSharpHlsReopenedStage.Inspect` с independently pinned bytes, статус `ReaderReady` по X2/v1. Composition без проверенного `PhysicalBindings` отклоняется, включая случай без inline payload. Живой transport для `ResumeApprovedAsync` остаётся открытым.

**CrossProjectIntegrated** — `Blocked` до G1/G2/G3 и R1. Владельцы Core host/HB authority предоставляют утверждённые launcher/runtime, challenge issuer, peer identity и живую доставку stage. Studio подключает U2 после получения совместимого комплекта, R2 принимает resumed result.

Диагностический H3 `hardwarebridge/execution-evidence/v4` имеет статус `WriterReady`. Локальный unsigned HC сохраняет `NotAdmitted`. Для live X2 нужны принятый unchanged Actual8080 по G1/G2, R1 с живой authority и lease и G3. `CSharpHlsProducerHost.ScalarResumeRoute` возвращает отказ при недоступности полномочий или защищённого invocation. [Фаза H3](01-capture.md#h3) · [Сверка Studio](handoff-studio.md#studio-recheck).

**BuildConfirmed** только для CLI Release net11.0, SDK 11.0.101, `--no-restore`, без bridge flags. Сборка прошла; защищённая ветвь X2 исключена из конфигурации. Для неё требуются approved HB DLL/SHA и `BridgeProjectPinV1=true`, `BridgeProtectedDeploymentV1=true`, для переходов `BridgeTransitionReuseV1=true`. Native/Race — `NotRun`, независимые evidence — `EvidenceUnavailable`.

Передача и ограничения зафиксированы в [журнале Core/HB](handoff-core-hb.md).

### X1/G3 · 22.12.2026 · комплект для сверки P1

Хеши локального ELF launcher и наблюдаемого Windows CLI inventory зафиксированы в handoff Core/HB. Для live нужны independently approved installed launcher, exact Linux runtime/tool locks и подтверждение protected peer/containment на том же producer invocation. Текущий WSL delivery claim покрывает challenge/attempt. IPC acceptance для P1 описан в handoff и передан Studio. Live Blocked, applied-run сохраняет typed refusal, Native/Race NotRun.

### X1/G3 · 22.12.2026 · независимая сверка Studio IPC

Статическая сверка Studio: `CSharpHlsBindDataLauncher.c` снимает привилегии и завершает запуск через `execv` bubblewrap. Удерживаемого Linux-родителя в этом пути нет. `WslCgroupProcessRunner` передаёт delivery challenge и callback claim. Они подтверждают доставку по существующему протоколу, но не идентичность Linux peer. PID процесса Windows/wsl.exe не идентифицирует исходный Linux producer.

Для защищённого пути требуется Linux supervisor, удерживающий endpoint и lifetime исходного producer. Проверять credentials принятого Unix-соединения через SO_PEERCRED в соответствующем PID namespace, связывать PID с lifetime/pidfd, pinned executable identity и containment, затем с original invocation/attempt и свежим challenge. У socketpair credentials могут относиться к моменту создания пары, поэтому сам по себе socketpair не доказывает identity подключившегося процесса. Проверку и выдачу lease выполнять на защищённой стороне. Без подтверждённого supervisor, peer и approved runtime сохраняется typed refusal. Studio получает authenticated transport только после утверждения. Candidate pins сами по себе не подтверждают live authority.

Сверка статическая, production Studio не изменён. Native/Race NotRun, live peer evidence EvidenceUnavailable.

### X1/G3 · runtime-lock/v2 · Studio reader

Studio CSharpHlsProducerRuntimeSnapshot.CaptureAsync проверяет build-toolchain/v1 для runtime-lock/v2, включая SDK 11.0.100 и 11.0.101, точные поля и пределы. Core candidate 7b6afcd3fe233dee6a542da231310536b38c6217, lock SHA-256 79b26b2fc5cd0dbabdee8d044a33fd47ab1a14e9e6315258ce3a14dd04c1fd20. Совместимость проверена статически. Capture/generator сохраняют отдельные SDK pins.

Текущий execv → bubblewrap не удерживает защищённый Linux supervisor. GuestPeerLease требует прямой parent-owned Popen, pidfd/starttime, image/cgroup и SO_PEERCRED принятого AF_UNIX соединения. Candidate не утверждён для активации. P1 сохраняет typed refusal. Native/Race NotRun, live evidence EvidenceUnavailable.

Независимая статическая сверка WSL inventory: 334 файла, 128676701 байт, 0 несовпадений SHA-256 и размеров. Core 7b6afcd3fe233dee6a542da231310536b38c6217, lock 79b26b2fc5cd0dbabdee8d044a33fd47ab1a14e9e6315258ce3a14dd04c1fd20. Запуск и утверждение профиля не выполнялись, live evidence EvidenceUnavailable, тесты NotRun.

BuildConfirmed для Studio ac9a6ba834b6ca82384b2a76bf7dc1eff3f6d3d3 с локальным CSharpHlsProducerHost.cs, включая проверку точных полей v2 file entries. SDK 11.0.101, UIv2 Release x64 win-x64 --no-restore, bridge flags off, 154 предупреждения, 0 ошибок, 21.76 s. Тесты NotRun.

X1/G3 scoped supervisor and handoff/v1 framing implemented in Core for a protected caller. Dedicated accepted AF_UNIX endpoint and independently confirmed original commit are required. Deployment integration, Studio authenticated reader and live authority remain open. See Core/HB handoff for exact schema and status.

### X1/G3 · authenticated pin handoff/v1 · Studio reader plan
Core schema schemas/csharp-hls-g3-applied-pin-handoff.v1.schema.json согласуется с текущими StudioRunPolicyRequestPins и StudioAppliedRunPinsV1: 13 полей payload, 6 request pins и 15 applied pins, explicit nullable values, строковый mode. Studio reader принимает целый ограниченный frame только вместе с исходным защищённым session context. После аутентификации frame проверяет точную schema, tuple и независимо закреплённые runtime, approval, executable/image/source и request pins, затем сверяет envelope/session/result через admitted StudioAppliedRunPublication.TryRead. Одноразовое потребление в исходной сессии, отказ и отмена сохраняют last-good и исходную attempt identity без повторного CAS. Reader пока не реализован, transport provisioning и production caller не подтверждены. Статус Proposed, активации нет, тесты и сборки NotRun.
### X1/G3 · authenticated pin handoff/v1 · ReaderReady
Studio добавил Integration/StudioG3AppliedPinSession.cs: одноразовый ReaderReady parser для ограниченного CW-G3-PINS/1 frame. Проверяет magic/length/exact trailing frame, HMAC-SHA256, строгие JSON поля/depth, исходные challenge/invocation/attempt/manifest/runtime/approval/executable/image/source/request pins и режим. До раскрытия повторно проверяет cancellation и lifetime сессии, затем сопоставляет envelope/session/result с admitted StudioAppliedRunPublication.TryRead под session gate. Формат Core schema совпадает с reader. Это статический reader contract, не production caller: защищённая передача ключа/session context и live supervisor ещё не подключены. Статус ReaderReady только для Studio reader. ProductionConnected и CrossProjectIntegrated Blocked, applied mode не активируется. Studio 93bf2dccd9e841ba425334e1c50950369e63e03b + новый файл; Integration Release net11.0, SDK 11.0.101, --no-restore, проверены 4 project assets, WinUI исключён, 0 warnings/0 errors, 7.25 s. Тесты, Native/Race NotRun.
### X1/G3 · Linux→Studio TLS transport/v1 · Studio receiver implemented
Studio добавил Integration/StudioG3TlsReceiver.ReceiveAsync для caller-owned stream. Функционально согласован с Core studio_tls_provisioner: TLS 1.3, обязательная chain validation и exact approved client leaf SHA-256, ALPN cw-g3-provision/1. Точный SESSION заголовок, bounded context/key, independently-held ExpectedContext и один bounded PIN frame передаются в ReaderReady StudioG3AppliedPinSession. ACK 0x01 отправляется только после Consume; EOF/deadline/cancellation отзывает сессию. Receiver не открывает listener и не меняет профиль запуска.

Protected launcher остаётся отдельным открытым узлом у Core Host/HB deployment. Текущий Studio WslCgroupProcessRunner.RunCoreAsync и native CSharpHlsBindDataLauncher через execv bubblewrap не удерживают конечный guest Popen и не могут подтвердить его identity. Нужен approved adapter, которому deployment передаёт exclusive AF_UNIX SOCK_SEQPACKET listener и launch callback с прямым guest Popen в namespace supervisor, pinned executable/containment и reap lifecycle. ProductionConnected и CrossProjectIntegrated Blocked, отказ P1 сохраняется. Build и тесты будут записаны после фактической выборочной сборки. WinUI вне области.
### X1/G3 · Linux→Studio TLS transport/v1 · Studio ReaderReady
Студия добавила Integration/StudioG3TlsReceiver.ReceiveAsync для caller-owned stream и получила ReaderReady для TLS receiver вместе с handoff Consume. Статус транспорта остаётся Proposed до утверждённого deployment caller/provisioning. TLS1.3, client chain и exact DER leaf pin, ALPN cw-g3-provision/1. Порядок Core session preamble → bounded independently-matched ExpectedContext/key → один CW-G3-PINS/1 frame → Consume → ACK 0x01 → server ShutdownAsync/EOF. Deadline, cancellation, EOF и закрытие scoped session завершают lifetime. Core подтвердил graceful ShutdownAsync после EOF на unwrap9cfa1af1.

UIv2 Release x64 win-x64, SDK 11.0.101, --no-restore без bridge flags до добавления ShutdownAsync: 154 warnings/0 errors, 58.24 s. Финальная выборочная Integration Release net11.0, SDK 11.0.101, --no-restore после ShutdownAsync: 0 warnings/0 errors, 2.35 s. Комплект Studio 93bf2dccd9e841ba425334e1c50950369e63e03b + StudioG3AppliedPinSession.cs и StudioG3TlsReceiver.cs. ProductionConnected/CrossProjectIntegrated остаются Blocked, потому что нет approved launcher, cross-WSL provisioner и independent authority. Тесты, live TLS/native/race NotRun.
### X1/G3 · close_notify candidate verification and U3 cancellation
Studio сверила candidate lock 606271c3b981fad0d4c297fd14f6a3f3f835bf7a54d1c2b0a466ed21a8a59bcc по точным bytes: все 335 runtime файлов, 128696528 bytes, совпали по длинам/SHA. Guest helper pin 9cfa1af1c94efe1a758b5e4be2bed7ca95374df3673fb0f1724ffcb7e0825fad. Root также нормализовал транспортные IOException/ObjectDisposedException/AuthenticationException в OperationCanceledException, когда linked cancellation/deadline уже сработал. Прямая граница U3/G4 здесь — ReceiveAsync → cancellation registration → tls.Dispose → transport reads/shutdown. Integration Release net11.0 SDK 11.0.101 --no-restore после исправления: 0 warnings/0 errors, 1.86 s, Studio 93bf2dccd9e841ba425334e1c50950369e63e03b + два новых G3 файла. Новый bundle подтверждён статически, live TLS и protected caller не подтверждены. Production activation остаётся Blocked. Native/Race и тесты NotRun.
### 2026-12-22 · X1/G3 · Linux deployment enrollment candidate

Core/HB собрал в Ubuntu-24.04 WSL комплект `/var/tmp/cw-g3-7b6afcd/core-g3-supervisor-enrollment` на конфигурации из предыдущей записи Proposed TLS context loader. Publisher завершился успешно. Проверены 335 файлов суммарно 128697997 байт; изменён только helper с SHA-256 `88edf7011e5d7d1fc5edfeb59d9f2a58acd8dacc23f751a5378ceba02ee6d9eb`. Новый runtime lock — `b8cc20c32030bc24c970001b3b4e86784c437f44a39e4f1c4642ff1e891bf8c1`, snapshot — `12d28df46f9428172231508d69412b267c8c9973e7a0b5547e897733f6f99ddf`. Это подтверждает candidate inventory для данной конфигурации; deployment approval, выданные TLS credentials/pins, protected guest launcher и live producer/session остаются недоступны. X1/G3 activation и P1 сохраняют Blocked/refusal. ProductionConnected/CrossProjectIntegrated не подтверждены. BuildConfirmed относится только к publisher-комплекту, не к live маршруту. Тесты, live evidence и Native/Race — `NotRun`/`EvidenceUnavailable`.

### 2026-12-22 · X1 · проверка текущих guest UID/GID

`GuestPeerLease` при создании и каждой проверке lease сверяет четыре UID/GID из `/proc/<pid>/status` с закреплёнными guest identities. Проверка дополняет pidfd, start time, cgroup, executable digest и `SO_PEERCRED` на admission, pre-CAS, recovery и delivery. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f`, локальный helper SHA-256 `45edb9b3a12ff5f74ab9a10e3c474808f1786e6a4401a8701cfe1a9b48bf9445`; Python AST parse прошёл. Изменение требует нового runtime lock, исторические bundles сохранены. Нет approved launcher, endpoint, credentials или authority, поэтому live WriterReady отсутствует. Native/Race и тесты `NotRun`.

2026-12-22 · X1 · отдельный runtime-lock/v2 для UID/GID guard. WSL Ubuntu-24.04, SDK 11.0.101, Release linux-x64 self-contained, --no-restore без bridge flags. Изолированный Core `7b6afcd3fe233dee6a542da231310536b38c6217` с прежними 19 RID locks и новым helper. Lock `bcd8fa2e790d47ddbf2647423df50c449806de28ca58c84ed51976bef2379bad` связывает 335 файлов на 128698500 байт. Сверка Core не выявила расхождений, от enrollment отличается один helper. BuildConfirmed относится к этому кандидату. G3 live acceptance, approved caller, credentials и authority остаются Blocked; Native/Race и tests NotRun.

### 2026-12-22 · X2 · deadline check after final resumed inputs

`ResumeApprovedAsync` теперь после финальных `inputs.CheckLive` и проверки cancellation повторно сверяет исходный `ReopenedStageDeadline`; внутренний срок удерживается от последнего `RenewLease` до cleanup, как и в `ReopenCoreAsync`. При отсутствующем или истёкшем сроке возвращается `AuthorityUnavailable`. Wire contract не изменён. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` плюс локальные правки. Protected BuildConfirmed заблокирован до approved SDK/flags; unflagged build исключённого кода не выполнялся. Live X2/U2/R2 ждут authority, original receipt под live lease и G4. Native/Race и tests `NotRun`.
