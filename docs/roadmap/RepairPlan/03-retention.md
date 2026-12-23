# 03 · Удержание, публикация и восстановление

## R1/R2 · локальная приёмка после ADR-0031

**R1.** HB выделяет из [Engine](</C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/CoreHlsCaptureEngineV1.cs>) общие операции удержания и сверки bytes. Развести проверенный local input lease и AcquireApprovedInputLease. Не конструировать фиктивные approved pins. На вход подать snapshot, revision, selection, inventory и срок. Зафиксировать immutable manifest с ключами стадий, фактическим runtime и ссылкой на execution record. При сборке мусора учитывать активные чтения, pending commit, last-good и незавершённое восстановление. Под блокировкой повторить проверку достижимости перед удалением. При истечении аренды прервать выдачу.

**R2.** В [ReopenCoreAsync](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs) вынести общую проверку после авторизации. Новый local caller получает capability host, старый ResumeApprovedAsync сохраняет challenge и protected deployment. Не переносить доверие из имени API. Сверить revision, request, compatibility key, selection и SHA каждой зависимости до чтения, повторно после RenewLease и перед выдачей. При частичной несовместимости запускать заново только зависимые стадии по явному запросу. Возобновление создаёт новую запись исполнения со ссылкой на origin. Recovery неизвестного commit ищет исходную запись.

Критерий — конкурентный читатель переживает GC, проигравший writer не меняет указатель, restart восстанавливает прежний или целиком новый набор. После [X2](04-host.md) сравнить resumed и fresh на одних входах. [PQ-11](../QualificationTrustPlan/03-deployment-capture.md) и [PQ-12](../QualificationTrustPlan/04-protected-host.md) добавляют независимую проверку.

<a id="r1"></a>
<a id="r2"></a>
Ближайшая работа Core/HB — зарегистрировать Local capture и его входы в content-addressed workspace, выдать store-owned active lease, связать её с origin invocation/attempt и Host deadline. PersistRetained сейчас сохраняет evidence request/result. LocalRetainedRun не конвертируется в прежний CoreHlsCaptureRunV1. Admission должен удерживать реальный blob от GC и допускать повторное чтение с проверкой SHA. Истечение или отзыв исключает commit. Постоянные файлы после restart сохраняют историю, но не восстанавливают полномочия исполнения.

Сравнить ordinary, resumed и recovery отдельно. Для retained-stage/v1 сохранить точные bytes; новый внешний envelope указывает authority и bounds. Приёмка включает restart до и после commit, гонку reader/GC и точное сравнение fresh/resumed DLL, runtime и flags. Сценарии остаются NotRun до отдельного разрешённого выполнения.

## Срез 2026-12-23 · R1/R2 · production caller и граница admission

`CSharpHlsCompileService.CompileCoreAsync` использует `HardwareBridgeStageRetention` для `CommitRetained`, `OpenRetained`, `FindCheckpoints` и `RenewRunLease`. `ReopenCoreAsync` возвращается в тот же pipeline через `AcquireApprovedInputLease`. `LocalPublicationScope.PersistRetained` сохраняет bounded immutable evidence под lock, но не продвигает ledger и не выдаёт commit receipt. Production caller, связывающий Local retention, `CompilerStageStore.CommitRetained` и Studio `applied-run/v2` под одним исходным ticket, в текущем Core/HB scope не найден. Поэтому resumed, recovery, restart, GC, lost ACK и concurrent-writer сценарии остаются `NotRun`.
