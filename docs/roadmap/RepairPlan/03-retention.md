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

## Current status · 2026-12-23 · ordinary admission boundary

Ordinary Local admission is exercised by the live P2 caller and is bound to the same CAS attempt as Studio acceptance. R1/R2 is not fully closed because restart, resumed execution, recovery after CommitUnknown, GC during readers and concurrent writer rejection have not been run. Those scenarios remain `NotRun` and are the next retention work.

## Current status · 2026-12-23 · lost-ACK recovery evidence

A live fault run accepted the same Studio reader bytes, intentionally lost the consumer ACK after acceptance, and called `CoreHlsCaptureEngineV1.ReconcileLocalPublication` with the original recovery pin and outer workspace manifest. It returned the original applied manifest and ledger tuple with `casRepeats=0`. This closes the ordinary lost-ACK recovery slice. CommitUnknown after an uncertain Authority advance, restart, GC during readers and concurrent writers remain `NotRun`.

## Current status · 2026-12-23 · restart recovery evidence

A separate process recovered a persisted lost-ACK recovery pin and authority key after the publishing process exited. `CoreHlsCaptureEngineV1.ReconcileLocalPublication` returned the original applied manifest and workspace manifest with `casRepeats=0`. This closes the ordinary restart recovery slice. CommitUnknown after an uncertain Advance, GC during readers and concurrent writers remain `NotRun`.

## Current status · 2026-12-23 · stale-head race evidence

After bounded AuthorityLock retry was added, two independent callers opened the same authority. The delayed caller committed generation 6. The fast caller reached `VerifyPredecessor` after the head changed and received `CoreHlsPinConflictException` before CAS. Ordinary stale-predecessor scheduling is closed. GC during active readers, CommitUnknown after uncertain Advance and full reader/writer overlap remain open.

### 2026-12-23 — live Local GC with a Host-owned lease

`CW_LIVE_GC_ACTIVE_READER=1` calls `CoreHlsCaptureEngineV1.CollectUnleasedCaptures` after `ReadAdmissionContext` and before publication authorization while the live Host lease is active. The same Standard Release net11.0 / SDK 11.0.101 attempt completed CAS and Studio applied-run/v2 draft 1 acceptance. `dotnet build --no-restore -c Release tools/LiveLocalPublicationCaller/LiveLocalPublicationCaller.csproj` finished with 7 warnings and 0 errors. Runtime command `dotnet LiveLocalPublicationCaller.dll` exited 0 after staging the existing CscLaunchProbe distribution beside the caller.

- Invocation `47a92ea0-313d-4c7a-821c-5559080b217f`, attempt `cd00dbf2-f10f-4432-8bc3-b9561f2d6e00`, claim `dafe5ed7-abbb-4c1b-b051-add8d541eb19`.
- Generation `1`, ledger `b9649d2104096bbd886de81981966661cdc46c515df66167e6a749dca04bda3c`, commit `817ddeea3747d9ffb90500171728b90909d782df1817dfa533c30a3fac804ecc`.
- Outer workspace manifest `2921c48c76639653d57688dbcc764605d9987b60de950021dec149fe27cdf36c`, applied-run manifest `c0eae5611554d52230c30354dfff258f33fa4a42dfad21d016271536534f207f`, published capability `8cced7747834cd3784d7dc2b30ed803a87e72b875500d2a56dd77b980c11a733`.
- This confirms collection with the active admission lease and subsequent acceptance. Independent reader-handle overlap and reclamation of an unleased object remain open. The ordinary publication still requires confirmed CAS and reader acceptance before emitting capability.

### 2026-12-23 — independent capture handle during Local collection

`CW_LIVE_GC_ACTIVE_READER=1` holds an independent read handle on the admitted capture while a second `CoreHlsCaptureEngineV1` instance opens the same authority and runs `CollectUnleasedCaptures`. SHA readback on the held handle and path presence were verified after collection. The same Host attempt then completed CAS and Studio acceptance. The caller Release net11.0 production build with `--no-restore` finished with 2 CA1416 warnings and 0 errors. The live caller exited 0.

This completes the held capture handle slice. Reclamation of an unleased ledger object, resumed execution, and uncertain Advance remain open.

```jsonl
{"status":"GcReaderPreserved","AttemptId":"9288488e-eb1e-4ae6-919a-7175901ea901","CaptureSha256":"7a51c8e05e452a55c1bb4e326369c19c21bdc4e1184353207a8f76e3398d8edc","readback":"7a51c8e05e452a55c1bb4e326369c19c21bdc4e1184353207a8f76e3398d8edc"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"c77ca679b8b818708fcc2ef0c62912ce2c5b8ea981614a34eb312df79677e3d7","invocation":"afde1c62-339f-405a-ba80-343880ab67fb","attempt":"9288488e-eb1e-4ae6-919a-7175901ea901","claim":"ce5e7360-0bfa-40d5-83a2-640b2b2324f1","commitSha":"fd3d2eaf0e3a1150a8c8585ab8606596b4b58eecb6e17ae338d0ac88203ba3d0","ledgerSha":"341a4595e95902b5972fbf9786dca6708b9d906eac4ca2638146619d82122f5f","generation":1,"workspaceSha":"1992d9527bebc67308b2613e1856ed0eda443252382c8b31f99844a21921cca0","appliedManifestSha":"ec8f9b7d17287431ffb2b268ad7f0032f5aee9fa3673279bc39844e03eacf934","commitDocumentSha":"fd3d2eaf0e3a1150a8c8585ab8606596b4b58eecb6e17ae338d0ac88203ba3d0","commitLength":364,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — live reclamation after Local lease release

`CW_LIVE_GC_RELEASED_CAPTURE=1` runs Standard on a fresh authority and returns from the Host retention callback immediately after real store admission. The Host disposes the scope and releases its lease. The caller observes the admitted capture on disk, runs `CoreHlsCaptureEngineV1.CollectUnleasedCaptures`, and verifies removal of the exact admitted capture path. Authorization, publication CAS, Studio reader and capability emission are outside this run. The caller build (`dotnet build -c Release --no-restore`, net11.0, SDK 11.0.101) had two CA1416 warnings and zero errors. `dotnet LiveLocalPublicationCaller.dll` exited 0.

Together with the independent held-reader run above, this covers preservation of an actively leased capture and reclamation after scope release. Resumed execution and uncertain Advance remain open.

```json
{"status":"GcReleasedCaptureReclaimed","invocation":"dfeafb41-1a20-42ba-b4b4-5a271e621387","attempt":"f3c7fb17-2b72-468e-acf7-7312560bc682","claim":"f6ef5437-566b-4fc9-b5db-d8482f03a5d1","captureSha":"5a781c24dc6912ee90b5294c321ff3fb67242757c451e4b849ccaf885ac52c16"}
```

### 2026-12-23 — live Local uncertain Advance recovery

On a fresh Local authority, `CW_LIVE_INTERRUPT_LEDGER_INSTALL=1` holds `authority.v1` open without delete sharing after authorization. The Windows replacement fails after machine-head advance and the caller receives `CoreHlsAdvanceUncertainException.LocalPublicationRecovery`. After the handle closes, `ReconcileLocalPublication` reopens the authority with the original attempt, claim, staged snapshot and outer manifest and returns the original receipt without another CAS. The Studio callback had not accepted a publication and no capability was emitted by this run. Release net11.0 `dotnet build --no-restore` reported 2 CA1416 warnings and 0 errors. The caller exited 0.

This confirms the Local machine-authority recovery branch after head advance. The remote authority failure branch and resumed execution remain open.

```json
{"status":"UncertainAdvanceRecovered","invocation":"9dc90343-6694-49dc-84e7-0536988b50bb","attempt":"716684ce-7b3c-498e-adaa-2fb64d61f077","claim":"bc671b03-2dc1-46d6-bfe4-4ee3309dda79","LedgerSha256":"b6fdd237f88bfe68c1e28fb0297398390053ce0886aa6d9e38417035046233fc","Generation":1,"WorkspaceManifestSha256":"3bf1490de54e8d939a7e9711011f7ab9871165848520c3f2c5fc2e13893f0673","AppliedRunManifestSha256":"87995b13a60f7f2248182b9aeda2db8fb83a5ac82b992f3735a5bcefda319d0a","casRepeats":0}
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

### 2026-12-23 — R1/U3 · ordinary GC restores admission on the same authority

`CW_LIVE_COLLECT_BEFORE_ADMISSION=1` opts the live caller into ordinary `CollectUnleasedCaptures` on the explicitly supplied shared authority before the Host takes its predecessor pin. On CW-S2, the prior ExtendedLocal attempt had refused admission on byte budget. The next invocation reclaimed ten superseded captures (449,660,518 bytes), preserved the generation 10 predecessor, and committed generation 11 with the exact previous outer manifest SHA in the session. Studio admitted the workspace and applied-run/v2 draft 1 and the capability matched its recorded SHA. The final count of two includes the newly committed capture. No quota change or manual capture deletion was used. Caller Release net11.0 / SDK 11.0.101 build with `--no-restore` had 2 warnings and 0 errors. Checkpoint resume remains open.

```jsonl
{"before":11,"after":2,"reclaimed":10,"reclaimedBytes":449660518.0}

{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"8ec6c9506c926e3d3e75652d0e2777ab07264b5968e2fbe893e5c5c07f7f4f6d","invocation":"9b2d54ec-f8a4-4cd4-8318-f0b7ebd0fb98","attempt":"2751833f-d0ee-4425-b31d-1e3b13337d8d","claim":"f51724c7-0bd1-43e3-942f-0fb13f4563dc","commitSha":"a921a613f706c288b432042db6b85cf6c91506282567f418c0aa157d883e4752","ledgerSha":"45dfc574e3f497dfa9710eadab9351aa14cc78ce4b698ed1ac331a87537ca696","generation":11,"workspaceSha":"7f6e4dc179e890bb94e3422d50486b4e6e415722f59908ddd691df274df66a5b","appliedManifestSha":"435dc08548e678d18a3801df6fca37f7a5dd4eef3226cf4bc21da869471153e4","commitDocumentSha":"a921a613f706c288b432042db6b85cf6c91506282567f418c0aa157d883e4752","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — R2 · exact BIR bytes in the durable Local capture

A read-only audit of the generation 11 ExtendedLocal authority located the capture by the accepted attempt ID after the Host process exited. The raw `.capture` SHA-256 matched its content address. The archive contained one scalar BIR row. Its decoded bytes matched both the row digest and the compilation checkpoint pin. The staged BIR and canonical HWIR independently matched the archived checkpoint and replay expectations. The audit used PowerShell `Get-FileHash`, base64 decode and SHA-256 over owned bytes. No new build, lease, CAS or Studio delivery occurred in this audit. This identifies the input for a future store-backed resume. Authorization under a new Host lease, current-head verification during read and resumed execution remain open.

```json
{"attemptId":"2751833f-d0ee-4425-b31d-1e3b13337d8d","captureSha256":"62f350515d5c0b2d7a3307974a1d33e46b86472e2d289b7dbbfeaebb1a0063f7","captureBytes":44966968,"checkpointSha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20","checkpointBytes":3173,"semanticSnapshotSha256":"840c1a391060e5892428bcc8a76bb55cedb206a34c5cb88bce7910abaa65a478","symbolDigest":"a11bb1e74d167797b293019d95713c14e11f0b98397926f11881defe6cc59fab","expectedHwirSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","publicationGeneration":11}
```

### 2026-12-23 — R2 · store-backed predecessor BIR under a new Host lease

`LocalPublicationScope.ReadPredecessorBir` reads the authenticated committed predecessor under the new attempt's active admission and the authority lock. It verifies capture bytes, origin, exact predecessor manifest, semantic snapshot, symbol, profile and checkpoint SHA. It verifies the head and lease again before returning owned bytes. The opt-in `CW_LIVE_READ_PREDECESSOR_BIR=1` caller read 3173 exact bytes from generation 11, matching the prior archive audit, and then completed fresh Standard generation 12 CAS and Studio acceptance. Release net11.0 / SDK 11.0.101 HB plus caller build with `--no-restore` had 7 warnings and 0 errors. Because this validation compares with the already-compiled fresh BIR, it establishes compatible readback under a new lease. Driving the compilation from the predecessor checkpoint remains open.

```jsonl
{"status":"LocalPredecessorBirRead","attempt":"b937d8ea-5781-4018-9146-f673b6fb600b","LeaseId":"a15d9034-4ca0-43cc-af14-215854e5f394","PredecessorManifestSha256":"7f6e4dc179e890bb94e3422d50486b4e6e415722f59908ddd691df274df66a5b","Sha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20","byteLength":3173}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"56aa5e3c724dba5029ffcce5810bc85f56309a89cada35f29130c310d90040db","invocation":"0786a877-0a69-4e7f-9b7d-92f5fc32ad71","attempt":"b937d8ea-5781-4018-9146-f673b6fb600b","claim":"5b97e1c5-b2a0-45cd-8120-d006814bbd1a","commitSha":"05f6975614c5f8f00a75f4ae30106f8555c8a392b489274c6cbc88bf099e248a","ledgerSha":"7b49c82c7ca0ce977aebf20193ea8acc7b7c4b4c9ed345765df0795d7a4b6207","generation":12,"workspaceSha":"89465e3abe565d31a9ebce4b93b676c9526abccb4c7c167a168b8051fdbd1a65","appliedManifestSha":"99035ea14e20e68253e2e4de1ddccbb71e43e522b29155991a85459d0fab9bc2","commitDocumentSha":"05f6975614c5f8f00a75f4ae30106f8555c8a392b489274c6cbc88bf099e248a","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — R2 · predecessor compatibility pins, Standard generation 13

HardwareBridge changed `SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs` in `LocalPublicationScope.ReadPredecessorBir`. It reads bounded owned capture bytes and checks the raw digest before parsing. It binds the predecessor header to the claim and request intent and compares source snapshot, semantic context, Core CLI image, compiler and MSBuild SHA-256 pins in addition to the existing semantic snapshot, symbol, profile and checkpoint checks. Compatibility failures leave the verified predecessor unavailable for reuse. The ordinary Standard route can still start a fresh compilation.

Core HEAD `1fa3e56020e19b7c8d2b9aea68a075b9a1f3f4eb`, HB HEAD `ab909db76906273598e03a9b1b0badd1fa665084`, Studio HEAD `d7dc3529106bd18870d7aa6f7f84d2f8cb7658cc`. This iteration used the locally modified HB reader, the pinned Core producer and the existing Studio adapter. HB and caller built with `dotnet build -c Release --no-restore` under SDK 11.0.101, targeting net11.0. The live caller used `CW_LIVE_READ_PREDECESSOR_BIR=1` and the existing Host authority. The attempt read 3173 exact bytes from generation 12 under its new lease, committed generation 13 by CAS and received Studio acceptance through `applied-run/v2` draft 1. The published capability file matches the recorded raw SHA-256. Compilation still ran fresh. Store-backed resume remains open.

```jsonl
{"status":"LocalPredecessorBirRead","attempt":"93c96bea-6d4d-45fb-a5dd-c277acbaaaf8","LeaseId":"87f827b2-2c30-46e1-aade-1516a4bf8a40","PredecessorManifestSha256":"89465e3abe565d31a9ebce4b93b676c9526abccb4c7c167a168b8051fdbd1a65","Sha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20","byteLength":3173}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"041d167fbf806d4db8ba05762c7320caf4a175d5a0b43a4e69a3ae29da56a8e2","invocation":"9685e3c7-7dd8-4423-aefd-8aa9778e7777","attempt":"93c96bea-6d4d-45fb-a5dd-c277acbaaaf8","claim":"f47c24d5-44e6-4c18-ac07-53a38c0c770a","commitSha":"7693998f42d9d95392d5833b3c37dd63d268666a1dbd93db70901ef672cd8f40","ledgerSha":"3c76c419f74f9953729dedaf72eb219e7808e7edf0ac37495e9291fd74d7a5eb","generation":13,"workspaceSha":"a7a91cd411c39c738a9594bf16695140c7b1bc2af1393915542b708c52f7dc2f","appliedManifestSha":"33bd04e81b0293585969b443294d76a573595e990d6e56352c2566b222ad8fd2","commitDocumentSha":"7693998f42d9d95392d5833b3c37dd63d268666a1dbd93db70901ef672cd8f40","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — R2 · predecessor lease and snapshot binding, Standard generation 14

`LocalPublicationScope.ReadPredecessorBir` now matches the retained predecessor lease ID and deadline to the committed ledger entry, and the archived compilation snapshot to the capture index. The current attempt still requires its own live Host lease. A predecessor origin mismatch makes the read unavailable. The compatible Standard attempt below used the same pinned revisions and producer as generation 13, with the additional HB checks in the working tree. Release net11.0 `dotnet build -c Release --no-restore` succeeded with five CA1416 warnings and zero errors. `dotnet LiveLocalPublicationCaller.dll` with `CW_LIVE_READ_PREDECESSOR_BIR=1` exited 0, and the published capability file matched the receipt SHA. The fresh compilation still precedes readback. R2 execution from the predecessor checkpoint remains open.

```jsonl
{"status":"LocalPredecessorBirRead","attempt":"900ca70a-88f8-4d4d-94d3-e343528804ae","LeaseId":"4c9f8060-a83a-4b4e-8ccf-e417e76f63ab","PredecessorManifestSha256":"a7a91cd411c39c738a9594bf16695140c7b1bc2af1393915542b708c52f7dc2f","Sha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20","byteLength":3173}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"98e52f868abd3f2d2788fb898a9c4c854f8db053d2bdc4c35d9335b624c45270","invocation":"0a86e00d-d788-4e1b-b639-457d13914932","attempt":"900ca70a-88f8-4d4d-94d3-e343528804ae","claim":"c18316bc-80d4-48e1-840e-1b630982cfa7","commitSha":"f6126c608f6b05e954b94a72dce5b926b7398cde01524296e1f6674449f1eb41","ledgerSha":"ce7a34305a63f851532c9cc97f53e71c75b24569118bd49cd8357275bcf52de4","generation":14,"workspaceSha":"469bc5f3b477e3b4f5be577e06d76eee68873102da8bfc615f2b57266da7c769","appliedManifestSha":"0144f82aa24b032b5868c267c8f9a0522d968651471489e485ce87ca6e87bdee","commitDocumentSha":"f6126c608f6b05e954b94a72dce5b926b7398cde01524296e1f6674449f1eb41","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — R2 · derive scalar HWIR operation meanings from the checkpoint

Core `BoundedRoslynHardwareFrontend.ExtractCore` now materializes both fresh and decoded scalar BIR through the same bounded operation checks. Replay derives operation meanings from decoded BIR, while port and source-origin binding still comes from the resolved method. The canonical HWIR byte comparison remains in place. `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore` succeeded with zero errors. This change has no new live publication evidence. The latest accepted capability still corresponds to generation 14. Feeding predecessor bytes into Core before fresh BIR projection and comparing independent resumed and fresh attempts remain open.

### 2026-12-23 — R2 · resolve scalar compatibility before lowering

Core `CSharpHlsLocalRequestFactory.Bind` now supports `csharp-hls prepare-local-scalar`. This path verifies the frozen Host intent, policy, capture and semantic context through the same input binding as `compile-local-scalar`. It emits `circuitweave.local-scalar-input-pins/v1` before the HardwareCompiler runs. The receipt is input compatibility evidence with compilation and publication both NotRun.

Release `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore` succeeded in a separate output directory. Running the new command over the captured generation 19 attempt exited 0. The eleven input and identity fields matched the original scalar stage, including the semantic snapshot and exact symbol. This was an offline check of captured bytes and created no new lease, CAS or Studio delivery. HB must still use the early receipt to validate and retain the predecessor for resumed execution under a new Host lease.

CLI DLL SHA-256 541888d9ed9d7d5faac0e97b3e4f50e1a6bf08c6f6567fe2655c0f293bd4092d
Receipt raw SHA-256 3810331ce4efa42a9cf1fbd779d6b63af6679a64e509fcefe6fc075a10678e8a

```json
{"schema":"circuitweave.local-scalar-input-pins/v1","status":"InputsResolved","invocationId":"434ac0e0-c9b3-4761-bbdf-e164a026ea91","attemptId":"35ec294d-8704-48b9-83c7-cd7c594d3391","localSnapshotSha256":"e0b556c2925c1cfbb3a618a90a258c1b05b52e1a1e54038e98361a6a014d37a9","semanticSnapshotSha256":"840c1a391060e5892428bcc8a76bb55cedb206a34c5cb88bce7910abaa65a478","symbolDigest":"a11bb1e74d167797b293019d95713c14e11f0b98397926f11881defe6cc59fab","semanticProfile":"hwp-scalar-v1","snapshotRequestSha256":"d9d9328d890f4e67367cf52816dc609b5b8298b62f9d89e19be3f59cef10942e","manifestSha256":"a7d03ce422b51fce306aa1835a01b9711ed778fc5519597dbf065ef04defa861","contextSha256":"8d5f83cd773564c64239cf0f9213142bfaabf1ce4bebabf39c8b0c7c7b2fbc65","verifiedPolicySha256":"790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4","companionSha256":"54b4d6bb79145b7aa92107e4c37f8235f978c16236df384b61223a5d88f66c75","compilation":"NotRun","publication":"NotRun"}
```
