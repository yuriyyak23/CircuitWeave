# 03 · Удержание, публикация и восстановление

## R1/R2 · локальная приёмка после ADR-0031

Ниже приведены критерии приёмки и границы контракта. Указанные операции описывают требуемое поведение; факт реализации и доказательства по конкретным ревизиям см. в разделе текущей границы и handoff.

**R1.** HB выделяет из [Engine](</C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/CoreHlsCaptureEngineV1.cs>) общие операции удержания и сверки bytes. Развести проверенный local input lease и AcquireApprovedInputLease. Не конструировать фиктивные approved pins. На вход подать snapshot, revision, selection, inventory и срок. Зафиксировать immutable manifest с ключами стадий, фактическим runtime и ссылкой на execution record. При сборке мусора учитывать активные чтения, pending commit, last-good и незавершённое восстановление. Под блокировкой повторить проверку достижимости перед удалением. При истечении аренды прервать выдачу.

**R2.** В [ReopenCoreAsync](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs) вынести общую проверку после авторизации. Новый local caller получает capability host, старый ResumeApprovedAsync сохраняет challenge и protected deployment. Не переносить доверие из имени API. Сверить revision, request, compatibility key, selection и SHA каждой зависимости до чтения, повторно после RenewLease и перед выдачей. При частичной несовместимости запускать заново только зависимые стадии по явному запросу. Возобновление создаёт новую запись исполнения со ссылкой на origin. Recovery неизвестного commit ищет исходную запись.

Критерий — конкурентный читатель переживает GC, проигравший writer не меняет указатель, restart восстанавливает прежний или целиком новый набор. После [X2](04-host.md) сравнить resumed и fresh на одних входах. [PQ-11](../QualificationTrustPlan/03-deployment-capture.md) и [PQ-12](../QualificationTrustPlan/04-protected-host.md) добавляют независимую проверку.

<a id="r1"></a>
<a id="r2"></a>

## Текущая граница R1/R2

HB/Core удерживают реальные content-addressed blobs, а не только evidence request/result. Store-owned lease привязывается к исходным invocation/attempt, revision, selection, pins и deadline. При чтении и перед возвратом проверять InputLease.CheckLive; срок ограничен исходной input lease и run lease. Истёкшая или отозванная аренда запрещает выдачу и commit.

CollectRetainedCopies сверяет ответ провайдера с однократным синхронным завершением callback. Несогласованность, повторный или отложенный callback исключают успешный отчёт. Удаление локальной копии не откатывается, авторитетный store сохраняется. Произвольный синхронный Studio consumer нельзя безопасно отделить через Task.Run/WaitAsync: требуется Host/Studio контракт ограниченного решения с проверкой полномочий в точке побочного эффекта. До согласования ждать завершения consumer перед освобождением run.

### Условия возобновления

- HB/Host предоставляет исходный live handle, активную input lease и отдельно утверждённые scalar selection bytes/SHA. Deployment предоставляет согласованные BridgeCaptureAssembly и независимый BridgeCaptureAssemblySha256. Локальный hash не создаёт approval.
- Core/HB сверяют сохранённые bytes/length/SHA, predecessor, revision и оригинальный scope под authority lock. После restart reacquire только по независимо утверждённому tuple; отсутствие lease означает отказ. retained-stage/v1 bytes неизменны.
- Studio/Host подтверждают тот же attempt при fresh/resumed comparison и CAS/ACK. Lost ACK сверяется по исходному ledger без второго CAS. GC, restart, expiry и конкурентные writers требуют отдельного runtime evidence; сейчас NotRun.
- Условная CLI сборка требует BridgeProjectPinV1=true и approved assembly. Сборка обычного CLI не включает Reopen.cs. Команда и результат конкретной конфигурации фиксируются в handoff; restore и тесты не запускать.

[Текущая очередь](CURRENT.md) · [Core/HB](handoff-core-hb.md) · [Studio](handoff-studio.md) · [Архив](archive/phase-history-legacy-20261230.md).
