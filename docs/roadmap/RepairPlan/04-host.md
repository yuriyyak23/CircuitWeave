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

### 2026-12-23 — R1/R2 · Host-owned Local store lease renewal

Added `LocalPublicationScope.RenewStoreLease`, `CoreHlsCaptureEngineV1.RenewLocalLease` and the snapshot-store renewal path. Renewal runs under `AuthorityLock`, verifies the admitted lease ID, content-addressed capture SHA, retained Local snapshot and live Host binding, advances the durable lease deadline atomically, then rechecks cancellation. The live caller accepts `CW_LIVE_RENEW_STORE_LEASE=1` and records the renewed deadline while preserving the original lease and capture pins. HardwareBridge CSharpCapture Release build with `--no-restore` completed with 5 pre-existing CA1416 warnings and 0 errors. Caller Release build completed with 2 pre-existing CA1416 warnings and 0 errors.

An earlier live renewal attempt was refused before CAS by `CoreHlsPinConflictException`. It is superseded by the later fresh-authority renewal run, which emitted `LocalStoreLeaseRenewed` and completed `CrossProjectIntegrated`.

### 2026-12-23 — R1/R2 · live bounded lease renewal and Integrated publication

Fixed the post-admission ledger refresh race. If the authenticated ledger SHA advances while the admitted project retention remains byte-identical, Host refreshes only the admission revision. Any retention change still raises typed `CoreHlsPinConflictException`. A fresh live Local run with `CW_LIVE_RENEW_STORE_LEASE=1` emitted `LocalStoreLeaseRenewed`, then completed Studio workspace inspection, one CAS and applied-run/v2 draft 1 acceptance.

```json
{"status":"LocalStoreLeaseRenewed","attempt":"6cbfb4b3-fc0d-4aa3-862f-734fa400011d","lease":"df08522d-a1b9-47aa-a9c7-ca164f512896","captureSha":"8ae8faccb769c36bfe3a4b500b164cda7eae779c228d68b30fd5b3bbbe0c5da9","renewedUntil":"2026-12-23T19:45:54.2475229+00:00"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"e344776f052437d8e470d2ad4280cd381c749648a51f703d1a5f147e0cc4cc03","invocation":"cc8ece6e-64ba-4cbf-9b70-55de1aeee9b5","attempt":"6cbfb4b3-fc0d-4aa3-862f-734fa400011d","claim":"2c7ad52e-af46-471d-9e59-a09ca5d706bd","commitSha":"6b2ebd1fa454a7be3f72a23996da8411157e542a67847285a0c1e6271cdca262","ledgerSha":"c8fe7167c1c1247e7b0c5262ccc15b7dfba60e9da06b9e52c827e9ea3a075c63","generation":1,"workspaceSha":"7f9a97a4f3a6e5a0251492d47b70370754aa4bcaee8eb9e921f5ac7830fa5a60","appliedManifestSha":"64f60bcc0aa2be2f46938d7bb4ce4fc8029bcd1aaa401949a2b7dbd91b0af9d5","reader":"applied-run/v2 draft 1"}
```

The capability file SHA matched `e344776f052437d8e470d2ad4280cd381c749648a51f703d1a5f147e0cc4cc03`. This closes the bounded Host-owned lease renewal slice with one live CrossProjectIntegrated attempt.

### 2026-12-23 — U3 · cancellation after CAS recovered without replay

A fresh Local live caller used `CW_LIVE_CANCEL_AFTER_CAS=1`. The Host canceled after the authority CAS and before reader acknowledgement. Recovery returned the original publication with no second CAS and no capability replacement.

```json
{"status":"CancelledAfterCasRecovered","invocation":"f95a6445-ae98-4dbb-bd1d-9ee1f9ad9199","attempt":"4c70ba9d-ebc5-40d6-8068-b39524398212","claim":"a32bdf04-37f0-417c-9634-dd760ecf5f45","AppliedRunManifestSha256":"b7b919267b7620409b9084d882aba57ddddfc5108b24605c39c9761c20083236","WorkspaceManifestSha256":"62f70bc1079637a5ac71ba00c20bcae80f8ad02757b9ec169b808783d7945722","LedgerSha256":"d302231e93d08f5df0e81898b5d4b29c0e41861f0cfe7580ae04547db8340e39","publicationGeneration":1,"casRepeats":0,"readerAcceptedBeforeAckLoss":false}
```

This closes the cancellation-after-CAS recovery slice. No `Integrated` capability was emitted by the fault run, and the prior capability remained protected.

### 2026-12-23 — X/U status reconciliation

The earlier retained-stage and cancellation entries are historical observations. Current evidence supersedes them for the Local applied-run path: bounded lease renewal is `CrossProjectIntegrated`, and cancellation after CAS is `CancelledAfterCasRecovered` with zero repeated CAS. Retained-stage/v1 delivery remains a separate open contract and has not been promoted to Integrated.

### X2 · Studio Host-context validation for reopened stage receipts

ToolProviders adds `CSharpHlsReopenedStage.InspectForHost` in `External/CSharpHlsReopenedStage.cs`. It reuses the bounded 1 MiB reader and compares the parsed run, invocation, project, ledger revision, generation, request, snapshot, format and stop against the caller's independent context. The caller supplies the SHA-256 of the original receipt bytes. Historical `Inspect` retains its existing signature. The reader grants no lease or execution authority.

`dotnet build src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj -c Release --no-restore -v q` passed with zero warnings and zero errors. Studio HEAD: a3c7d939e2f4cac523051fef1eaebd25f6d9f686. Live X2 delivery remains `NotRun`; the Host lease and outer envelope binding, policy pin, U2 callback and delivery replay still need to be connected. The Local applied-run/v2 contract carries no X2 capability.

### X2 · preserve the bounded Core receipt bytes

`ReopenCoreAsync` now returns the exact immutable `ReopenedStageBytes` it encoded and bounded at 1 MiB while holding the retained run. The existing `ReopenedStage` JSON contract is preserved. These bytes are available to in-process callers. The current return path still releases the run before the external caller receives the response, so live delivery through U2 remains `NotRun`.

Core HEAD 7688d0f618aa355721c2efd1705d530e60f3763f with local changes in `CSharpHlsCompileService.cs` and `CSharpHlsCompileService.Reopen.cs`. CLI Release build used `--no-restore -p:BridgeProjectPinV1=true` with the live caller HB DLL and its raw SHA-256 supplied as `BridgeCaptureAssembly` and `BridgeCaptureAssemblySha256`. The separate output build completed with 5949 warnings and zero errors. Build log: `CW-S2/x2-reopen-build.log`.

### X2 · Core delivery callback inside the retained run lifetime

`CompileReopenedAndDeliverAsync` awaits an in-process recipient after the existing input and retention checks and lease renewal. The immutable receipt bytes are available on the response passed to the callback. Its cancellation token is linked to the caller and bounded by the renewed run deadline. Core rechecks input and project retention after the callback, then releases the temporary run through the existing finally path. The historical reopen entry points retain their signatures. The callback does not confer workspace publication authority.

Core CLI Release `--no-restore` with `BridgeProjectPinV1=true` and the SHA-256-pinned live caller HB DLL built in a separate output directory with 5409 warnings and zero errors. Log: `CW-S2/x2-delivery-build.log`. Studio caller wiring, the independently pinned Local envelope, the U2 decision and same-outcome retry remain open. Live X2 status is `NotRun`.

### X2 · scoped Core revalidation at the delivery boundary

`CompileReopenedAndDeliverAsync` now passes the renewed deadline and a scoped revalidation action to the consumer. Core checks retained inputs, project retention, cancellation and deadline before and after the callback. A consumer can invoke the same check before its decision. Core closes the action before releasing the temporary run. The action verifies the existing scope and grants no publication authority. Studio/U2 wiring and live delivery remain `NotRun`.

Core CLI Release `--no-restore` with `BridgeProjectPinV1=true` and the SHA-256-pinned live caller HB DLL passed with 5409 warnings and zero errors. Log: `CW-S2/x2-revalidation.log`.

### X2 · Studio decision boundary for in-process receipt delivery

`CSharpHlsReopenedStage.DeliverForHost` in ToolProviders checks cancellation and the UTC deadline, validates owned receipt bytes against the independent Host context, runs Core's scoped revalidation, and checks the deadline again immediately before invoking the synchronous workspace decision callback. It returns the callback's decision. Historical inspection still uses its existing API.

Studio ToolProviders Release `dotnet build --no-restore` succeeded with zero warnings and zero errors. The Core-to-Studio production caller, Local envelope policy/lease binding, and same-outcome retry remain open. Live X2 status is `NotRun`.

### X2 · authoritative retained-run lease check

Core's scoped revalidation now calls HB `VerifyRetainedRunLease` before exposing a reopened-stage decision. HB resolves the original run and verifies its lease ID, capture, snapshot, expiry and project retention together under the workspace authority lock. This check neither renews nor releases the run and skips lease maintenance. It rejects unresolved prepared advances.

HB CSharpCapture and Core CLI Release builds with `--no-restore` succeeded with 5 and 5409 warnings respectively and zero errors. Core used `BridgeProjectPinV1=true` and the SHA-256-pinned HB DLL from the same build. Logs: `CW-S2/x2-store-check-hb.log` and `CW-S2/x2-store-check-core.log`. Studio caller and live X2 remain open.

### X2 · one authority-lock check at the recipient decision

Core no longer reads the project pin separately inside the callback revalidation action. HB verifies the retained-run lease and project retention together and reports a typed conflict carrying the observed pin when retention changed. Core maps that conflict to the existing CWHLS3001 Stale response. Historical reopen behavior is preserved. HB and pinned Core CLI Release builds with `--no-restore` succeeded with 5 and 5409 warnings respectively and zero errors. Logs: `CW-S2/x2-atomic-check-hb.log` and `CW-S2/x2-atomic-check-core.log`. Studio caller and live X2 remain open.

### X2 · Studio caller connected to Core reopen delivery

Opt-in Studio ToolProviders `CSharpHlsReopenedStageHost.DeliverAsync` now calls Core `CompileReopenedAndDeliverAsync` and forwards its immutable receipt bytes, deadline and scoped revalidation into `DeliverForHost`. It obtains expected pins from the independent Host callback and maps a declined workspace decision to the existing Core refusal path. The default Studio build has no Core CLI reference. The opt-in build verifies the Core CLI and HB DLL SHA-256 build pins. The process owner supplies the runtime deployment and the original approved input lease.

Release ToolProviders with `--no-restore` and SHA-256 properties for the X2 Core CLI and HB DLLs under `CW-S2/x2-atomic-check` succeeded with zero warnings and zero errors. The caller is compiled against both sides. A provisioned live Host supplying independent X2 context, the Local policy/lease envelope and same-outcome retry remain open. No X2 capability is published.

### X2 · check the provisioned Core image before invoking reopen

The opt-in Studio caller embeds the build-approved Core CLI SHA-256. At invocation it checks the HB SDK using the existing Studio validation and hashes the Core assembly's backing file before calling Core. It holds that file open with read sharing through callback completion. The process owner still supplies the deployment and its approved inputs. This is a backing-file check. Live X2 remains `NotRun`.

Release ToolProviders with `--no-restore` and the pinned Core/HB DLLs from `CW-S2/x2-atomic-check` built to `studio-runtime-pin` with zero warnings and zero errors.

### X2 · cancel while waiting for the retained-run authority lock

CaptureWorkspace.Check passes the caller token to AuthorityLock acquisition. The X2 delivery deadline can now cancel the wait for a busy workspace before ledger validation begins. HB CSharpCapture Release with --no-restore completed with five warnings and zero errors. Log: CW-S2/x2-cancel-lock.log. Runtime contention and live X2 delivery remain NotRun.

### X2 · bound delivery by both input and store leases

The in-process reopen callback uses the earlier of the HB input challenge deadline and the renewed retained-run deadline. Core invokes InputLease.CheckLive at delivery even in the BridgeProjectPinV1 build with protected deployment disabled, and rechecks it alongside the retained-run lease before and after the callback.

Release HB and Core CLI builds with --no-restore succeeded with 5 and 5949 warnings and zero errors. Core used BridgeProjectPinV1=true with the SHA-256-pinned HB DLL under CW-S2/x2-input-deadline. Live delivery remains NotRun.

### X2 · propagate the workspace decision

The in-process reopen callback returns the Studio workspace decision. After revalidation, Core maps a declined decision to CWHLS3001 ConsumerRejected. Invalid receipt data continues to produce Untrusted. Historical reopen entry points retain their signatures and behavior.

Pinned Core and Studio ToolProviders Release builds with --no-restore passed with 5409 and zero warnings respectively and zero errors. Logs are core-decision.log and studio-decision.log under CW-S2/x2-input-deadline. Live delivery and same-outcome retry remain NotRun.

### X2 · normalize malformed receipt errors before the workspace decision

Studio InspectForHost translates malformed JSON, missing fields, wrong JSON types and invalid values to InvalidDataException. Core maps it to CWHLS3001 Untrusted and releases the retained run. The workspace decision callback remains outside the parser error handler. Historical Inspect is unchanged. ToolProviders Release --no-restore completed with zero warnings and zero errors. Live delivery remains NotRun.

### X2 · bind Studio delivery to the approved reopen inputs

2026-12-23. Studio ToolProviders local change in External/CSharpHlsReopenedStageHost.cs, symbol DeliverAsync. Before the workspace decision, compare ExpectedContext project, ledger and generation with the approved revision and compare the request SHA-256 with the approved scalar request. A missing or mismatched context follows the existing InvalidDataException to CWHLS3001 Untrusted path. The delivery retains its existing schema and lease bounds.

HEAD Core 4647d6e23356cacf36982f7ad0c2630b610a45b5, HB 002ea040b4c275ab502674c3d256bbe2425fd16d, Studio e9235bdc719a326ed678c88172691c3947f661fe. Pinned local Release inputs from Desktop/CW-S2/x2-input-deadline were Core 18EA05CACE9440E67A368626F009D1B56E2E3128E9DB89B601E55521288CD4CC and HB F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C. The command was dotnet build on CircuitWeave.Studio.ToolProviders.csproj with -c Release --no-restore, CoreReopenAssembly and BridgeCaptureAssembly and their respective Sha256 properties, and -o Desktop/CW-S2/x2-input-deadline/studio-context-binding. Zero warnings and errors. ToolProviders DLL SHA-256 28DA70F68A31DF25EA74C6D1B4B0C5EF6E3E7D44280B9E48A2678EFAA59DA39C. Log studio-context-binding.log.

X2 runtime remains Blocked / NotRun pending a provisioned reopen caller with the independent receipt pins and live approved input lease. There is no X2 attempt ID or receipt SHA for this change. Keep the X2 opt-in disabled until live acceptance and same-outcome retry are evidenced.

### X2 · keep the effective deadline through delivery cleanup

2026-12-23. Core/HB owner. Local Core change in CSharpHlsCompileService.Reopen.cs, ReopenCoreAsync. The delivery response now carries the same deadline as the callback, bounded by the earlier of the input lease and retained-run renewal. After retained-run cleanup the delivery path checks the input lease in the standard BridgeProjectPinV1 build as well. A response that has passed its effective deadline returns CWHLS3001 AuthorityUnavailable. Receipt schema and historical reopen deadline are unchanged.

Core HEAD 4647d6e23356cacf36982f7ad0c2630b610a45b5. HB HEAD 002ea040b4c275ab502674c3d256bbe2425fd16d. Studio HEAD e9235bdc719a326ed678c88172691c3947f661fe. Pinned HB DLL F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C. Core CLI dotnet build -c Release --no-restore -p:BridgeProjectPinV1=true with BridgeCaptureAssembly and BridgeCaptureAssemblySha256 succeeded with 5949 warnings and zero errors. Core DLL DA7E6CEF9F511545C918E71411646F43A375ADCC1E4FEABB999D9A2A9200A450. Studio ToolProviders dotnet build -c Release --no-restore against those DLLs with CoreReopenAssembly, BridgeCaptureAssembly and their Sha256 pins succeeded with zero warnings and errors. ToolProviders DLL BA2A0C1103683E034267C21E2E066CD836600CD808DBAE6B120390679D399C64. Logs core-return-deadline.log and studio-return-deadline.log under Desktop/CW-S2/x2-input-deadline.

Live X2 and cleanup expiry are NotRun. No attempt ID or receipt SHA is available. The earlier workspace-delivery and live-resume-origin logs identify applied-run/v2 publication outcomes and contain no X2 receipt delivery. Keep X2 opt-in disabled until the Host envelope and live delivery with retry are verified.

### X2 · deliver a pinned scalar resume while its retained lease is live

2026-12-23. Core/HB owner. Local Core change in CSharpHlsCompileService.Reopen.cs. ResumeScalarAndDeliverAsync passes the independently pinned ScalarResumeInputV1 and the recipient callback to the same ReopenCoreAsync execution. The scalar selection and frozen schedule checks run before delivery. The callback receives the exact circuitweave.reopened-stage/v1 bytes (maximum 1 MiB) and runs before retained-run release using the existing deadline and refusal handling. Existing scalar and reopen entry points retain their signatures.

Core HEAD 4647d6e23356cacf36982f7ad0c2630b610a45b5 and HB HEAD 002ea040b4c275ab502674c3d256bbe2425fd16d. Studio comparison HEAD e9235bdc719a326ed678c88172691c3947f661fe. Core CLI dotnet build -c Release --no-restore -p:BridgeProjectPinV1=true with BridgeCaptureAssembly and BridgeCaptureAssemblySha256 succeeded with 907 warnings and zero errors. HB DLL F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C. Core DLL C42672EBE68EAC951984A18FF6DD5E4E4A4BB800318F4C3D4E48DDC71CF525CD. Output core-scalar-delivery and log core-scalar-delivery.log under Desktop/CW-S2/x2-input-deadline.

Studio still needs to call this entry point with the originating Host's approved selection and independently pinned context. Live X2 Blocked / NotRun. No attempt ID, stage SHA or replay outcome. Continue using the existing reopen entry points pending live evidence.

### X2 · Studio caller for pinned scalar resume

2026-12-23. Studio owner. Local ToolProviders change in External/CSharpHlsReopenedStageHost.cs. The opt-in ResumeScalarAndDeliverAsync calls the matching Core entry point with the originating Host's ScalarResumeInputV1. The scalar and ordinary reopen routes share the assembly pin checks, independently supplied ExpectedContext, exact circuitweave.reopened-stage/v1 bytes (maximum 1 MiB), live deadline and workspace decision. Existing DeliverAsync retains its signature.

Studio HEAD e9235bdc719a326ed678c88172691c3947f661fe, Core HEAD 4647d6e23356cacf36982f7ad0c2630b610a45b5 and HB HEAD 002ea040b4c275ab502674c3d256bbe2425fd16d. Studio ToolProviders dotnet build -c Release --no-restore with CoreReopenAssembly and BridgeCaptureAssembly and their Sha256 pins completed with zero warnings and zero errors. Core DLL C42672EBE68EAC951984A18FF6DD5E4E4A4BB800318F4C3D4E48DDC71CF525CD. HB DLL F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C. Studio DLL AC0278D980CF0A7D8A2178891F34B4E59DBEBE61906A4BB8BFE7ED62EE77BE09. Output studio-scalar-delivery and log studio-scalar-delivery.log under Desktop/CW-S2/x2-input-deadline.

X2 runtime remains Blocked / NotRun pending a provisioned Host invocation supplying approved scalar selection, independent receipt context and live input lease. No attempt ID, stage SHA or replay outcome from this build. Keep the opt-in disabled until live delivery and same-outcome retry are evidenced.

### X2 · check the Local input lease during reopened execution

2026-12-23. Core/HB owner. Local Core change in CSharpHlsCompileService.Reopen.cs, ReopenCoreAsync. The callback-enabled BridgeProjectPinV1 route now uses the existing HardwareBridgeStageRetention.CheckInputs hook during retained execution and on both sides of timed renewal. Protected and historical entry points retain their configuration. The circuitweave.reopened-stage/v1 schema and 1 MiB bound are unchanged. Invalid input lease follows the existing bounded reuse refusal.

Core HEAD 4647d6e23356cacf36982f7ad0c2630b610a45b5 and HB HEAD 002ea040b4c275ab502674c3d256bbe2425fd16d. Core CLI dotnet build -c Release --no-restore -p:BridgeProjectPinV1=true with BridgeCaptureAssembly and BridgeCaptureAssemblySha256 succeeded with 5409 warnings and zero errors. HB DLL F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C. Core DLL 9B1D3AF369404EB8510B45E9DC74CCC5DF551E257838822DF862B9014EBB209E. Output core-stage-input-check and log core-stage-input-check.log under Desktop/CW-S2/x2-input-deadline.

X2 runtime remains NotRun. ReconcileLocalPublication reads ordinary CAS receipts. The X2 workspace decision has no corresponding retry receipt in that store. The existing Studio pinned build references the prior Core artifact. Keep X2 opt-in disabled until the Host envelope and live delivery with retry are verified.

### X2 · retain one scalar delivery outcome per in-process Host handle

2026-12-23. Studio owner. Local ToolProviders change in External/CSharpHlsReopenedStageHost.cs. PrepareScalarDelivery freezes options and returns one Host-owned ScalarDelivery. Concurrent and repeated ReadOutcomeAsync calls on that handle share the same execution and decision task. An observer can cancel its own wait while the Host operation remains governed by the original host token and input lease. The caller must retain the handle and keep its inputs alive. This handle is process-scoped and supplies no durable outcome after a restart. Existing receipt schema and 1 MiB bound are unchanged.

Studio HEAD e9235bdc719a326ed678c88172691c3947f661fe, Core HEAD 4647d6e23356cacf36982f7ad0c2630b610a45b5 and HB HEAD 002ea040b4c275ab502674c3d256bbe2425fd16d. Studio ToolProviders dotnet build -c Release --no-restore with CoreReopenAssembly and BridgeCaptureAssembly and their Sha256 pins completed with zero warnings and zero errors. Core DLL 9B1D3AF369404EB8510B45E9DC74CCC5DF551E257838822DF862B9014EBB209E. HB DLL F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C. Studio DLL E2019B5F4D25809766D29AB96D6D4A7B64DFE91ECAE663C5E0EA0F1209BE4BF3. Output studio-scalar-outcome and log studio-scalar-outcome.log under Desktop/CW-S2/x2-input-deadline.

Live X2 and retry remain NotRun. A production workspace owner still needs to retain the original handle and supply the approved scalar selection, independent context and live lease. Restart recovery needs an outcome committed by the workspace owner. No X2 capability is published.

### X2 · pin the scalar selection before preparing the Host delivery

2026-12-23. Studio owner. Local ToolProviders change in External/CSharpHlsReopenedStageHost.cs. PrepareScalarDelivery now accepts raw circuitweave.scalar-resume-input/v1 bytes and an independent approval SHA-256. Core ReadPinned copies and validates the bounded 2 MiB selection and its at-most-1 MiB schedule before creating the reusable handle. A selection with a mismatched pin cannot start execution through that handle. The retained-stage callback schema and bounds are unchanged.

Studio HEAD e9235bdc719a326ed678c88172691c3947f661fe, Core HEAD 4647d6e23356cacf36982f7ad0c2630b610a45b5 and HB HEAD 002ea040b4c275ab502674c3d256bbe2425fd16d. Studio ToolProviders dotnet build -c Release --no-restore with CoreReopenAssembly and BridgeCaptureAssembly and their Sha256 pins completed with zero warnings and zero errors. Core DLL 9B1D3AF369404EB8510B45E9DC74CCC5DF551E257838822DF862B9014EBB209E. HB DLL F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C. Studio DLL 1D0F8A835E7C02B92A19C37BDDC9A6FAC5029CB5CA6848C9503A78C3B823DA16. Log studio-scalar-selection.log under Desktop/CW-S2/x2-input-deadline.

Inspected Desktop/CW-S2 artifacts: offline-scalar-resume-547582b5040f4a65b141d0e087decced.json is local-scalar-stage/v2 (CandidateOnly, SHA-256 8FC4CAAB734D064DA993B193AEB8F45B2E4F5BE1887DC93EA3C7BD355C4E8AF0). scalar-input-preflight-35ec294d870448b983c7cd7c594d3391.json is local-scalar-input-pins/v1 (InputsResolved, SHA-256 3810331CE4EFA42A9CF1FBD779D6B63AF6679A64E509FCEFE6FC075A10678E8A). Neither supplies an approved X2 selection and live lease. Live X2 and retry remain NotRun. Keep X2 opt-in disabled until the original Host inputs and decision are verified.

### X2 · encode the scalar selection for independent Host approval

2026-12-23. Core/HB owner. Local Core change in CSharpHlsCompileService.Reopen.cs, ScalarResumeInputV1.Encode. The Host can now obtain candidate approval bytes using the same circuitweave.scalar-resume-input/v1 wire shape as ReadPinned. Encode checks the request and stage pins, stop, copied schedule SHA-256, 1 MiB schedule bound and 2 MiB document bound. The approval digest and live execution lease remain inputs from the Host.

Core HEAD 4647d6e23356cacf36982f7ad0c2630b610a45b5 and HB HEAD 002ea040b4c275ab502674c3d256bbe2425fd16d. Core CLI dotnet build -c Release --no-restore -p:BridgeProjectPinV1=true with BridgeCaptureAssembly and BridgeCaptureAssemblySha256 succeeded with 907 warnings and zero errors. HB DLL F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C. Core DLL 9EDE0333EB7F7D3BA2BE92AE23E8062B6ADBA61944267B77B1586557C9BA2A42. Output core-scalar-selection-writer and log core-scalar-selection-writer.log under Desktop/CW-S2/x2-input-deadline.

Live selection approval, original Host lease, X2 delivery and recovery remain NotRun. Existing opt-in caller remains gated until runtime evidence is available.

### X2 · validate the scalar schedule before reopening the retained run

2026-12-23. Core/HB owner. Local Core change in CSharpHlsCompileService.Reopen.cs, ReopenCoreAsync. For scalar callback delivery the existing ReadSchedule validator checks the owned schedule bytes, hash, schema, bounds and approved request before HB issues the retained-run lease. Invalid schedule data follows the existing CWHLS3001 Untrusted path without issuing the run. The compile pipeline still validates the schedule on use and historical scalar resume keeps its preexisting checks.

Core HEAD 4647d6e23356cacf36982f7ad0c2630b610a45b5 and HB HEAD 002ea040b4c275ab502674c3d256bbe2425fd16d. Core CLI dotnet build -c Release --no-restore -p:BridgeProjectPinV1=true with BridgeCaptureAssembly and BridgeCaptureAssemblySha256 succeeded with 5409 warnings and zero errors. HB DLL F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C. Core DLL 56CDC4FFE3997A261E13D92CD0008301607F28A389A212F0F639CD973DDCA0DF. Log core-scalar-schedule-admission.log under Desktop/CW-S2/x2-input-deadline. Existing Studio build pins an earlier Core image.

The ordinary Actual8080 static-schedule evidence describes a combinational order. Scalar X2 uses pinned retained-schedule/v1 or the compatible schedule-constraints/v1 route through ReadSchedule. No live X2 invocation or retry was observed. Keep the existing opt-in gated.

### X2 · aligned Core and Studio build and BIR route prerequisites

2026-12-23. Studio verification. Core HEAD 4647d6e23356cacf36982f7ad0c2630b610a45b5, HB HEAD 002ea040b4c275ab502674c3d256bbe2425fd16d and Studio HEAD e9235bdc719a326ed678c88172691c3947f661fe. ToolProviders Release dotnet build --no-restore with CoreReopenAssembly and BridgeCaptureAssembly and their Sha256 pins succeeded with zero warnings and zero errors. Core DLL 56CDC4FFE3997A261E13D92CD0008301607F28A389A212F0F639CD973DDCA0DF. HB DLL F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C. Studio DLL 4D3C96160847B99B2955ACBB7B963CFF1FE1233D01D6256B97C5CFEB21C24440. Log studio-scalar-schedule-admission.log under Desktop/CW-S2/x2-input-deadline.

The pinned Core CLI command csharp-hls architecture-capabilities --result-format reopened-stage-v1 exited 0 and confirmed projectSdk=true, transitionSdk=false, requiresCurrentInputLease=true and automaticRetry=false. Output reopened-stage-cli-capabilities.json in the same directory. The ordinary scalar-stage-v2 BIR stop can approach X2 without a frozen scalar resume schedule. HB ReopenApprovedProject still requires live InputLease, a persistent authority and matching project, manifest, selection, environment and SDK membership. Studio still requires the independent receipt context. These prerequisites apply to BIR as well as late-stage delivery.

Only build and CLI negotiation were observed. BIR delivery and same-outcome retry remain NotRun. Keep X2 opt-in gated.

### X1 · Local Host deadline refusal

The live Standard attempt `local-host-expiry-20261224-03` reached the original Host deadline while retaining the admitted scalar stage. The same scope refused the stage read after expiry. Lease cleanup changed the ledger from `74d320b1c4ef7eeb6e3c95528def8338c5009e48d2566bdfbd9a126d2fb39f10` to `4356f93ed7c52ba980ed127f81930820ff4a1c1e55a2fcf883bf5f96f6be6f9a`. The project publication retention and generation remained absent. No prepared publication or CAS occurred. The caller returned `HostDeadlineRefusedBeforeCas` with exit 0. The Core/HB handoff records the original invocation, claim, lease, pins and commands.

External disconnect and Local `retained-stage/v1` delivery through the resumed CompilePipeline remain `NotRun`. X2 still requires the approved selection and live input lease. The deadline attempt did not publish a capability.


### X1 · Local staged result mutation refusal

The live Standard attempt local-staged-mutation-20261224-01 changed an owned staged result byte after authorization. The Host refused it with Workspace capture digest mismatch before CAS. The lease was released during cleanup, changing the ledger from 032ed94e13b197ba443b5d549a7eb3108296d358e28dcdc9c5ead03053f6061c to e08e7f1516c7834887b80567b41957373f83ddcc58196108f9c25de7377e9082. Project retention and generation remained absent. No commit proposal, reader delivery or publication occurred. The Core/HB handoff records the original and changed SHA, identity, pins and commands.

External disconnect and retained-stage/v1 resumed delivery remain NotRun. X2 requires the approved selection and live input lease.

### X1 · Owner lifetime cancellation

The live Standard attempt `local-owner-disconnect-20261224-01` cancelled the caller's original owner token after authorization. The linked Host scope refused before CAS with `OwnerDisconnectRefusedBeforeCas`. Cleanup released the lease and changed the ledger from `db19c3df674a08f7dc122e1d6170d239c09628da9c8d8c110622ed472d79ee8d` to `955663a29ee84dd24c7e3d095147aea890cc4d8dedf4be3c50b81252256a918a`. Publication retention and generation remained absent. No prepared proposal, CAS, reader delivery or publication occurred. The Core/HB handoff records the original pins and runtime log. This covers in-process owner cancellation. Process and guest disconnect and `retained-stage/v1` resumption remain `NotRun`.

### X1 · Duplicate Host authorization

The live Standard attempt `local-duplicate-authorization-20261224-01` repeated authorization with the same scope and documents. The Host refused the second call as single-use before CAS. The ledger changed from `5f3ad7037776c6a5089c9f4f4f9f0e5f576cbacd0668af3825ea80cdca183443` to `3fe509ddd9c7a2342858ebcee92d5b918ba88edd4293fe3e9f40dca1ffe61b06` during lease cleanup. Publication generation and retention remained absent. No proposal, CAS or Studio delivery occurred. The Core/HB handoff contains the original pins and logs. Studio duplicate delivery and retained-stage/v1 remain separate.

### X1 · Two-scope stale-ledger CAS race

On a newly initialized Host-owned Local authority, two real, separately pinned scopes shared the empty publication predecessor manifest but had different full ledger revisions. B completed one production Standard Local commit and Studio `applied-run/v2` acceptance (`generation=1`, `integrated=true`). A then received `CoreHlsPinConflictException` before CAS because its admitted ledger R1 no longer matched B's resulting R3; A had no commit proposal and CAS/publication/reader delivery were `NotRun`. The Core/HB handoff records both scopes' invocation/attempt/claim/lease and request/snapshot/policy/producer pins, initial/admitted/final authority revisions, raw SHA inventory, commands and runtime evidence. Evidence is specific to these scopes; the producer source inventory/envelope are locally supplied without independent attestation. Duplicate claim, input/stage mutation, expiry and lease revocation remain distinct refusal cases.

### X1 · Host process termination after authorization

The correctly armed isolated Host child PID `13436` reached an authorized Local attempt, then that caller PID was terminated after writing the ready marker. The recorded action was PowerShell `Process.Kill($true)` against PID 13436; no independent process-tree inventory was saved, so no broader process-tree claim is made. Invocation `4de81ff6-48ea-4d98-be0b-464be42f28de`, attempt `363ed3db-cd24-4d1c-b274-ee4e473ff6cd`, claim `1111366b-0745-464a-87aa-3244f616ff04`, lease `897f07ed-88db-4bcd-ab86-b9702b399051`, deadline `2026-12-24T07:43:45.2257124Z`. On reopening the same authority after deadline, the lease expired/reaped, publication state was unchanged, and no prepared publication or capability existed; CAS and reader delivery were NotRun. Full raw pins and recovery revisions are under `local-host-process-termination-20261224-01` in the Core/HB and Studio handoffs. This is Host process death only; guest disconnect remains NotRun.

An earlier incorrectly configured supervisor ran an ordinary Standard Local success (`e03caa6b-ad10-4614-8cfc-502226a2f5db` / `a3d45732-9b14-4672-b7ae-77bc856deb18`, claim `81fd0a2e-eba6-42c3-91c8-a76293132a10`, commit `5d11378689ed520260003fd36ecf3b3130a2a4bb0d2e3b15f494968f44aa4808`). It is ordinary CrossProjectIntegrated evidence, not process termination evidence.

### Local explicit post-authorization lease revocation · Proposed

A separate Host-owned revoke operation is proposed for the original admitted Local scope after its one-shot authorization and before CAS. It must run under the same `AuthorityLock` as CAS, validate the original scope/attempt/claim/lease and admitted revision, and refuse if the attempt has already committed or has uncertain CAS outcome. Revocation-first removes only the exact active lease and forces the original CAS path to fail before proposal; CAS-first makes revoke refuse without touching the publication. Existing `LocalPublicationScope.Dispose` cleanup is not qualifying evidence for this distinct operation. No API or runtime result is claimed until the scoped operation and live no-side-effect refusal are independently reviewed.

### Local explicit post-authorization lease revocation · live result

ID `local-host-lease-revocation-20261224-01`. The production Host now has `LocalPublicationScope.RevokeAuthorizedLocalLease(originalAuthorization)`, backed by exact admission/claim/lease/request/capture/deadline validation under the same `AuthorityLock` as CAS. Revocation and CAS serialize; no caller writes authority bytes directly. Scope disposal, expiry and cancellation were not used as substitutes.

One Host Local attempt reached workspace inspection and authorization, explicitly revoked its own lease, then received `LocalPublicationLeaseRevokedException` when entering the original CAS path. Invocation `a641d808-f784-4e22-bc74-f46d25df5c3d`; attempt `eb0d20a9-5873-48f0-aa0c-99353761f3a3`; claim `bd072aa9-b4c9-4e90-9bf9-83e66dc02417`; lease `649853b5-71bc-48df-84ab-31a450b71351`. Admitted authority revision `a9ce7219f08cb93d9dbbc516d14d550e93b78530ba6ac6c345ffbd5920d37827`; final revision `e2c6d7a5e5dbbe88dd1f98254224e9999d51f671e393aee60ceaaae0fafca256`. CAS, commit proposal, publication and reader delivery were NotRun; no prepared proposal existed. Full input/document pins, commands, build results and refusal SHA are in handoff-core-hb.md and handoff-studio.md. Rollback preserves the previous reader/refusal and leaves capability unpublished.

### Standard Local route compatibility · separate live attempt

After adding the opt-in revoke path, the caller ran with the revoke flag unset and independently completed Standard Local `CrossProjectIntegrated`, `WriterReady=true`, `Integrated=true` at generation 1 through Studio `applied-run/v2` draft 1. Invocation `0dbb06da-41e0-41a5-8108-b7505bbf38a9`, attempt `ac3dc2c6-ba5b-4b6a-84b3-31ae608c01fe`, claim `eb8bbddb-77a5-46c8-b389-473251076086`; ledger `8e88f45e7fb94123759ca0d55ac7c649f26aa4a1318d0bfd5245c179f0544a3b`. Capability SHA `36012c17468634ce85bf1901f197209450afbc16d848055801e4b97cd67e1650`, commit SHA `34bc89a349c9a123bae66a6d4a2ab5348166746003a092fd3354d03ed35ae0d4`, applied manifest SHA `6d0b8aa965837014e1402ac6cb4e74e432d6286712bb6977fbe13f4604637e42`. This is a separate authority and attempt; it demonstrates the default route remains live and is not evidence for the revoke refusal.
