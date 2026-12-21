# 04 · Изолированный host и typed stage

<a id="x1"></a>
## X1 · Доверенный launcher

`CSharpHlsProducerHost` проверяет pinned runtime inventory, exact capabilities и staged inputs до запуска. Snapshot передаётся отдельно с исходным request pin. G3 требует утверждённый protected launcher и issuer для challenge/governance, проверенные IPC ACL, peer identity, bounded messaging и process containment. Локальный launcher-кандидат требует независимого утверждения SHA и установки. Публикационный claim [U3](05-workspace.md#u3) привязан к уже запущенной операции.

<a id="x2"></a>
## X2 · Штатный resumed stage

**Implemented** для локального Core API. `ReopenCoreAsync` проверяет полный закодированный envelope через `ReopenedStageReceiptV1.Encode` до освобождения retained run. `ResumeApprovedAsync` повторно проверяет отмену после последней проверки живых входов. При отказе retained run сохраняет ответственность за cleanup.

**ProductionConnected** до Core host API. `AttachReopenedCatalog` в Studio потребляет capability. Для исторического receipt `HardwareSourceExportDialog.InspectCoreRecordAsync` вызывает `CSharpHlsReopenedStage.Inspect` с independently pinned bytes, статус `ReaderReady` по X2/v1. Composition без проверенного `PhysicalBindings` отклоняется, включая случай без inline payload. Живой transport для `ResumeApprovedAsync` остаётся открытым.

**CrossProjectIntegrated** — `Blocked` до G1/G2/G3 и R1. Владельцы Core host/HB authority предоставляют утверждённые launcher/runtime, challenge issuer, peer identity и живую доставку stage. Studio подключает U2 после получения совместимого комплекта, R2 принимает resumed result.

Диагностический H3 `hardwarebridge/execution-evidence/v4` имеет статус `WriterReady`. Локальный unsigned HC сохраняет `NotAdmitted`. Для live X2 нужны принятый unchanged Actual8080 по G1/G2, R1 с живой authority и lease и G3. `CSharpHlsProducerHost.ScalarResumeRoute` возвращает отказ при недоступности полномочий или защищённого invocation. [Фаза H3](01-capture.md#h3) · [Сверка Studio](handoff-studio.md#studio-recheck).

**BuildConfirmed** только для CLI Release net11.0, SDK 11.0.101, `--no-restore`, без bridge flags. Сборка прошла; защищённая ветвь X2 исключена из конфигурации. Для неё требуются approved HB DLL/SHA и `BridgeProjectPinV1=true`, `BridgeProtectedDeploymentV1=true`, для переходов `BridgeTransitionReuseV1=true`. Native/Race — `NotRun`, независимые evidence — `EvidenceUnavailable`.

Передача и ограничения зафиксированы в [журнале Core/HB](handoff-core-hb.md).
