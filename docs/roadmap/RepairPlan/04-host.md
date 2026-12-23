# 04 · Изолированный host и typed stage

## X1/X2 · локальная приёмка после ADR-0031

**X1.** Владелец Host вводит внутреннюю фабрику ограниченной invocation lease перед [CompileCoreAsync](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.cs). Реестр связывает одноразовый challenge, attempt, request, workspace root, права чтения и записи, поколение, deadline и CancellationToken. Не принимать полномочия из JSON. Для доверенного вызова в процессе передавать непрозрачный handle. Для отдельного процесса использовать приватный канал с ограничением доступа и привязкой к запущенному child. Передать только handles, нужные конкретной стадии. Отклонить повторное подключение. Сначала подтвердить Local в процессе, затем отдельно подтвердить WSL.

Studio ToolProviders сохраняет WslCgroupProcessRunner, bubblewrap, минимальные mounts, лимиты и очистку дерева. Host наблюдает завершение, сверяет фактические runtime и exit status. На timeout, отмене или разрыве закрыть право публикации, остановить дерево, дождаться cleanup и пометить незавершённый результат. Если доступен только PID посредника без контроля lifecycle, не объявлять такой маршрут поддержанным. Независимая аттестация конечного гостя вынесена в [PQ-08](../QualificationTrustPlan/04-protected-host.md).

**X2.** После H3/R1 взять из [Reopen](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs) неизменённые bytes retained-stage/v1. Версию authority указать во внешнем envelope. Проверить лимиты всей стадии, run, revision, origin, stage SHA и фактическую policy. Обновить lease до передачи и проверить срок после последнего чтения. Получатель сверяет с контекстом host, удерживает lease до решения U2 и освобождает его при любом исходе. Повторная доставка читает прежний outcome. Запрещены повторное выполнение и новый claim из-за потери ответа.

Приёмка требует наблюдаемого lifecycle, bounded delivery и отказа при чужом attempt, истёкшем lease и подмене stage. Далее сохранены требования защищённой версии и история.

<a id="x1"></a>
<a id="x2"></a>
Для Local host scope удерживать request/attempt/root, разрешения, generation и deadline. In-process использует непрозрачный handle, child — приватный IPC, привязанный к наблюдаемому процессу. Отмена/expiry/disconnect закрывают право commit. Проверить остановку дерева и cleanup. Подтверждение Windows посредника не подтверждает конечный Linux guest. Protected GuestPeerLease и независимые pins относятся к PQ-07/08/12.
System.Management.Automation.Internal.Host.InternalHost

## Срез 2026-12-23 · X1/X2 · Host lifecycle

Typed Host handles и cancellation/lifetime проверки присутствуют в Core/HB. Наблюдаемый production lifecycle, удерживающий одну Host lease от capture через retained-stage до Studio admission, не подключён. Отмена, expiry и disconnect закрывают право commit. До появления trusted caller с live `ExpectedContext` и подтверждённым CAS publication capability остаётся gated.

### 2026-12-23 — live cancellation between authorization and CAS

`CW_LIVE_CANCEL_BEFORE_CAS=1` cancels the original Host token immediately after `AuthorizePublicationClaimAsync` and before `CommitAndDeliverAuthorizedPublicationAsync`. The caller received `OperationCanceledException`, verified no prepared ledger or Studio acceptance, and reclaimed the capture after scope disposal. The prior capability SHA remained `2b6622b24a2c0e40999502fdffda0cc42fdbc9c3a4cb4fd95b9c822a5dc31a96`. Release net11.0 `dotnet build --no-restore` finished with 2 CA1416 warnings and 0 errors. The live caller exited 0 after verification. Cancellation after CAS and before reader acknowledgement remains a separate open boundary.

```json
{"status":"CancelledBeforeCas","invocation":"1cb34d4b-a0f2-4e72-ad1f-08c7753b8f2a","attempt":"539a4f27-dc56-4b2f-90c5-b24c5111680a","claim":"695af8b5-5aa9-4c71-b9e7-bd4cad7cfb8b","captureSha":"6dea9ee7571e6cb68a441709bde380de91e84b178895ac243e5bc21a464d9798"}
```

### 2026-12-23 — live cancellation after CAS before Studio admission

`CW_LIVE_CANCEL_AFTER_CAS=1` captures the confirmed receipt in the production delivery delegate, cancels the original Host token after revalidation, and observes cancellation before Studio adapter admission. Historical `ReconcileLocalPublication` returned the full original receipt by value with the same staged manifest and zero repeated CAS. `AuthorityGeneration=null` denotes machine-only authority in this historical receipt. No new capability was emitted and the existing file SHA remained `2b6622b24a2c0e40999502fdffda0cc42fdbc9c3a4cb4fd95b9c822a5dc31a96`. Release net11.0 `dotnet build --no-restore` finished with 2 CA1416 warnings and 0 errors. The live caller exited 0 after verification.

```json
{"status":"CancelledAfterCasRecovered","invocation":"d08fcfbc-84c4-4b65-8e32-7c9e88f9a32b","attempt":"93289fbf-1e95-41d1-b8aa-0a04b6d8ce72","claim":"0bc85047-4c7b-48d9-be31-ee9981f7374e","AppliedRunManifestSha256":"368dfc470f2b0e5aa28076a463cedd4371c25047305bd84c7d890956b8314d97","WorkspaceManifestSha256":"ca33acf8941235691c25e8082c55bb4c9cec15854192e8615efa869615ade351","LedgerSha256":"5c5d7c7b8b4329bce1a2dc9e133de93115e74608b458ddbfcc77c92055870737","AuthorityGeneration":null,"casRepeats":0,"readerAcceptedBeforeAckLoss":false}
```

### 2026-12-23 — live Local retained stage read under the original lease

`LocalPublicationScope.ReadAdmittedCompilationStageAsync` obtains the Core scalar result pin from live admission, reads at most 64 KiB using the same evidence reader as authorization, and verifies the store capture and live Host binding before returning owned bytes. The Standard live caller emitted the original attempt, lease, exact byte length and raw SHA. The staged file independently matched both. Release net11.0 / SDK 11.0.101 HB plus caller build with `--no-restore` had 7 CA1416 warnings and 0 errors. The caller finished with `AppliedRunAuthorityUnavailable`, exit 2, before authorization or CAS due to unavailable mandatory execution assessments. This covers readback of `circuitweave.local-scalar-stage/v2`. The Local resumed CompilePipeline and delivery of `retained-stage/v1` remain open.

```json
{"status":"RetainedCompilationStageRead","AttemptId":"7ab64802-9eea-4bcf-b184-6323b2207491","LeaseId":"2cb4dabe-fdc0-4321-b40b-71b9a2c31560","Sha256":"d4b07c6cca39c957122e277c5c5cf5d3bf63ed1d232c8dbca179fc3d18d4444b","byteLength":2366}
```

### 2026-12-23 — live Local retained-stage read refusal after Host disposal

The existing `CW_LIVE_GC_RELEASED_CAPTURE=1` production caller read the pinned stage under the live Host scope, returned from the retention callback, then called `ReadAdmittedCompilationStageAsync` with that exact retained scope. The reader refused with `ObjectDisposedException` while the stage bytes still matched the original raw SHA. The subsequent ordinary GC reclaimed the released capture. This confirms lifecycle revocation through Host scope disposal, separately from stage or capture file deletion. The caller did not authorize or publish. Release net11.0 / SDK 11.0.101 caller `dotnet build --no-restore` had 2 CA1416 warnings and 0 errors. The caller exited 0 after observing the expected refusal and reclamation. Time expiry, external disconnect, `retained-stage/v1` delivery and resumed CompilePipeline remain separate acceptance work.

```json
{"status":"GcReleasedCaptureReclaimed","invocation":"dbf14952-5d72-40e3-88f1-7c6902d87452","attempt":"96503c90-234f-4333-867f-56aaa1db3f35","claim":"0460c9a7-beb8-4fb9-90b3-0e95785e095d","captureSha":"c71314089751d6be82abb0f73a1efe84757ed5d4febddbb0be3b3819c578ef19","retainedStageSha256":"0799b8a419b822774d1ed01a5c85957a75fbb3cfad89fa104c799f8ddbbbf863","postReleaseRead":"ObjectDisposedException"}
```

### 2026-12-23 — live `isolation` assessment for Windows Standard

`LocalPublicationScope.ReadVerifiedCompilerIsolationAsync` validates the Host-retained `hardwarebridge/local-isolation-observation/v1` under the original admitted lease. It checks the raw receipt pin, invocation, attempt, intent, UTC deadline, Host-pinned AppContainer SID, confirmed compiler token and drained compiler/MSBuild jobs, and then rechecks live store binding. The ordinary Windows `isolation` row is now based on that Host observation. This records the Windows compiler AppContainer and job lifecycle. Guest isolation and independent deployment qualification remain separate.

The Actual8080 attempt completed CandidateOnly compilation and Local admission. Exactly seven mandatory checks stayed unavailable. The verified isolation receipt SHA matched the captured file. HB plus Studio caller Release net11.0 / SDK 11.0.101 `--no-restore` build passed with 7 CA1416 warnings and 0 errors. Runtime exited 2 with `AppliedRunAuthorityUnavailable` before authorization and CAS. Capability stays withdrawn.

```jsonl
{"status":"RetainedCompilationStageRead","AttemptId":"244632e2-19e2-44e4-bb6a-957a680b2644","LeaseId":"e3c399e6-2ab3-4524-9f46-3f05234b6fd6","Sha256":"f0355d6933cc28c584b7c7fb3faec257c1f6ca1835e15620ae1cbe2a78bc6e96","byteLength":2947,"isolationReceiptSha256":"8e8215aa9147270639fb655ec2e48c656cc568b7f3f8945d9e915e7cb35c690e"}
{"invocation":"4017651c-aa38-4a58-be65-111598e42c48","attempt":"244632e2-19e2-44e4-bb6a-957a680b2644","claim":"109397d1-c188-4fb3-9e37-99f1a945f780","VerifiedAdmissionChecks":["identity","integrity","freshness"],"MissingChecks":["cfg-ssa-bir","effect-order","alias","scheduling","allocation","reuse","cancellation"],"CompilationTrace":{"DomainInvocationId":"bb3bf3c5-3bba-4bb8-bc0d-c94795a1bc70","StagesSha256":"6fb8b7a80b279934af45c08ebee824abb95b46a9f3bf83b8817409b994e69962","Stages":[{"Stage":"BindingAuthorization","Status":"NotRun"},{"Stage":"SymbolResolution","Status":"NotRun"},{"Stage":"SourceAdmission","Status":"Completed"},{"Stage":"HardwareIrValidation","Status":"Completed"},{"Stage":"RtlEmission","Status":"NotRun"},{"Stage":"IndependentVerification","Status":"NotRun"},{"Stage":"EvidencePromotion","Status":"NotRun"}]}}
```
