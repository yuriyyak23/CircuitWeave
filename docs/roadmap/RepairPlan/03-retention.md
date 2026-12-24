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

### 2026-12-23 — R2 · live scalar input preflight, Standard generation 22

HB `LocalMsBuildCompiler.RunVerifiedAsync` runs Core `prepare-local-scalar` with `CW_LOCAL_PREPARE_SCALAR=1`. The held receipt is bounded to 64 KiB, is bound to the live attempt, and is compared with the subsequent compilation outputs before store admission. The first run exceeded the allowed capture document count by adding the receipt to the bundle. The retry kept it in the attempt capture directory as diagnostic evidence and preserved the store document bound. The Release Core and caller builds used `--no-restore`. The caller selected the separate Core build with `CW_LIVE_CORE_IMAGE`, supplied its Host provenance, and ran with `CW_LIVE_COLLECT_BEFORE_ADMISSION=1`. It exited 0 after Standard CAS and Studio draft 1 acceptance. This ran fresh lowering after preflight. Predecessor execution remains open.

Preflight SHA-256 2e3fbb4b9be68f2c8606888cefc6231cd7cfd3841930858a74a6c52464b6a742
Base HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"627bfd22c9e4dd7407392142c1a9ae12436e8d0562067c618d70da3f6ec41291","invocation":"15ec7eac-1b19-493d-b719-428e536fa5b2","attempt":"547582b5-040f-4a65-b141-d0e087decced","claim":"026a072e-c64f-4896-8b60-d947b8857ab3","commitSha":"6406ea49c4941efa4e96601539d44bbab601b443d91ce5881960aac878d0717c","ledgerSha":"07578da52ef3d12d5e081dcbd62cdfe60a10f9bf1775e6aff05cacd7f988e6ce","generation":22,"workspaceSha":"5e9ed3498a838c109334c0186ab5a8b357207c1921a32a3ca6dfab6c97f0c6dc","appliedManifestSha":"69e275369a92315b36a68eab0dc74170e6be1bd7b33ba5a245cb7b7611439a91","commitDocumentSha":"6406ea49c4941efa4e96601539d44bbab601b443d91ce5881960aac878d0717c","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"policy":"790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4","session":"89f976b69f7fcbc2923aa575cfcf94b4a6ed9c76a4503611f43453817ec8811a","execution":"dc4a6f721a5be5f98600dba02f9cae27f5b75a72afc9ca6cdce532d19635daa6","result":"014d502e194b96443e377bbbd5a4ffff0d8b1a143205e70aa7d6307f6d786461","manifest":"69e275369a92315b36a68eab0dc74170e6be1bd7b33ba5a245cb7b7611439a91","commit":"6406ea49c4941efa4e96601539d44bbab601b443d91ce5881960aac878d0717c"}
```

### R2 · Core consumes an explicit scalar BIR checkpoint

The `BoundedRoslynHardwareFrontend` checkpoint constructor owns bounded bytes and binds them to the checkpoint SHA and semantic input digest. Extraction validates the resolved symbol and source-text SHA, requires a pure scalar checkpoint, and shares the existing CFG admission and HWIR validation. In the compatible scalar CFG branch `RoslynHardwareBodyInspector` uses the checkpoint instead of constructing a fresh BIR. Release frontend build with `--no-restore` succeeded. The Host and CLI still need to pass the checkpoint selected under the live predecessor lease. Live resumed publication and fresh/resumed equivalence are unverified.

### 2026-12-23 — R2 · Core CLI resumes scalar lowering with the retained BIR

`csharp-hls resume-local-scalar` shares the frozen Local input binding and consumes bounded BIR bytes by explicit SHA-256 and semantic input digest. It requires the resolved Host policy and confirms the result retains the same checkpoint SHA before writing a successful scalar stage. Release CLI build with `--no-restore` succeeded in a separate output directory. Running against generation 22 captured inputs produced a new compilation invocation, `ResumedScalarBir`, and byte-identical canonical HWIR and BIR files when compared with the fresh result. This was an offline compile using captured inputs. Publication was NotRun, and the live Host predecessor admission and CAS still require wiring and verification.

Core base HEAD 079091004f375b80b7d15a2d4b3c190b6eadd8a7
CLI DLL SHA-256 ab19aea8f8e08b7670d35c6e84e775dd5cde1f9b998238d86c86ea14e1606ede
Scalar result SHA-256 8fc4caab734d064da993b193aeb8f45b2e4f5be1887dc93ea3c7bd355c4e8af0

```json
{"attemptId":"547582b5-040f-4a65-b141-d0e087decced","checkpointUse":"ResumedScalarBir","compilationInvocationId":"b3e7b6aa-ac07-4d26-a544-7e4fe8ea5922","hwirArtifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","behavioralBoundarySha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20","publication":"NotRun"}
```

### 2026-12-23 — R2 · live fresh and resumed Local Standard generations 23 and 24

HB `LocalMsBuildCompiler.RunVerifiedAsync` now opts into `resume-local-scalar` with `CW_LOCAL_RESUME_SCALAR=1`. The current Host scope checks its pinned predecessor and reads that committed capture under AuthorityLock, binds the checkpoint to Core preflight, and requires the resumed result to retain the selected BIR SHA. The regular store admission and publication ticket follow compilation. The CAS checks the original predecessor again. The caller treats reuse as verified only for a verified fresh or resumed compilation. A missing or incompatible predecessor stops this explicit resume route before publication. Ordinary fresh compilation remains selectable without the resume flag.

Both live runs used Release net11.0, SDK 11.0.101, the same pinned Core image and provenance, and builds with `--no-restore`. The successor used `CW_LOCAL_PREPARE_SCALAR=1`, `CW_LOCAL_RESUME_SCALAR=1` and `CW_LIVE_COLLECT_BEFORE_ADMISSION=1`. The fresh and resumed invocations differed and their canonical HWIR and BIR matched byte for byte. Generation 24 completed CAS and Studio draft 1 acceptance. Independent hashes matched all six documents, the outer manifest and the capability. This confirms live resume from the committed predecessor. A separate renewable store lease before compilation and selective dependent-stage rebuild remain open.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"1b1755f260d73cc345ac5f909542a5bd2e2cda3346c87273b987f3a940273108","invocation":"bdb5f561-1daf-4932-b474-739949b81f31","attempt":"2bb15864-4b30-4f83-ad28-60c9be62150f","claim":"6aa9bd20-7d56-4834-a765-380d33cc1cc1","commitSha":"2fc56f7b1f300bfa83d6e1471a6c05a7eae34bf50ff99ee29e91c51467e854c5","ledgerSha":"7e8c5cbf7855e94a2d86f6313df37fe9b706f2a31048eb7ef522db44bd22a6f1","generation":23,"workspaceSha":"df904fc27dc0701229ea4a318188568498f4523451529047e5aef7ca1a25460e","appliedManifestSha":"a73ae168f5712eeff065873d1bb890224242c9054bd7b63e7d0b2b049b24059e","commitDocumentSha":"2fc56f7b1f300bfa83d6e1471a6c05a7eae34bf50ff99ee29e91c51467e854c5","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"db7711c38e86587cacb691cc42eadfe8f8be69a94faa168b11a3c384077bf426","invocation":"61bf2e28-2fd4-4775-ad09-1cf347b916fb","attempt":"3be020bb-2415-4c20-b067-0389505ca62c","claim":"63c4597a-d132-4b17-8796-56e97a108489","commitSha":"7df26160cd581e3c470d3dab816c21d933c9623561a8eb828ae9662e29bbd81a","ledgerSha":"517fb79063dd06766e03eaae97eb2f8cbb95240eb1b058434c86ef944625fbb7","generation":24,"workspaceSha":"17f2fb26e131a3f6b61fcc2b632663ef4f1f0bbb08472d743be914f750a61d3e","appliedManifestSha":"4030cf0e902ac3cccfda8e390e3c41249cc48b79df86676a346bd154bffea56f","commitDocumentSha":"7df26160cd581e3c470d3dab816c21d933c9623561a8eb828ae9662e29bbd81a","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"checkpointUse":"ResumedScalarBir","compilationInvocationId":"32a06cf5-1510-4783-95b4-16aaf96f8e1d","hwirArtifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","behavioralBoundarySha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20"}
{"policy":"790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4","session":"cedd57be21ca6bb68fbbb6ec4eee3891769ed82551c5e969e2e612391b2912ac","execution":"a7bec3bbfe442cd191e4ec9ac4517a7dc002d5a92de34d0104120d5e14cb513a","result":"85b282f103109d0ee0c24278e3c3fbf7dec6225216a295eccd52d03152ef54d6","manifest":"4030cf0e902ac3cccfda8e390e3c41249cc48b79df86676a346bd154bffea56f","commit":"7df26160cd581e3c470d3dab816c21d933c9623561a8eb828ae9662e29bbd81a"}
```

### 2026-12-23 — R2 · durable checkpoint origin, Standard generation 25

HB carries the authenticated predecessor receipt from the bounded preflight read into `LocalCompilationPins.ScalarCheckpointOrigin`. Store admission compares that origin with the current committed predecessor under AuthorityLock and archives it with the resumed compilation. Release HB and live caller builds used `--no-restore` and succeeded. With `CW_LOCAL_RESUME_SCALAR=1` and `CW_LIVE_COLLECT_BEFORE_ADMISSION=1`, the pinned Core producer and live caller completed Standard CAS and Studio draft 1 acceptance. After Host exit the capture content address matched its raw SHA-256, and the archived origin matched the invocation, attempt, claim, generation and workspace manifest from generation 24. The capability SHA matched the published file. Selective dependent-stage rebuild remains open. The renewable store lease is closed by the later live bounded-renewal record.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"490bafb5ee0ddb011976c2314a261881397a24a958a49afb269df0a69ebf7953","invocation":"ab180e8e-8917-465d-abf9-a0778eee96d9","attempt":"e7fa91dc-5f62-4c6d-a18a-eedb1d7e59ff","claim":"ee577422-7f20-49f1-b30f-3a3ad7bab39a","commitSha":"77d05e1a854b2f0ab2a1ab0e86aa0d47ffe4d97045cc632a544a229cb428dff7","ledgerSha":"4f3cb10d43e26ab354acb315fd553de79bcf69c2fa126111679303828f239b0f","generation":25,"workspaceSha":"6e9384a3d1fda6e4c7c50978ac7fa72171b8a4cdfea4dac728c19f99d906160f","appliedManifestSha":"ffaa8a628ede7de1c7b160e9bf9e8dbf48ee09a60f1178dd6a591cf15b1f6af8","commitDocumentSha":"77d05e1a854b2f0ab2a1ab0e86aa0d47ffe4d97045cc632a544a229cb428dff7","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"InvocationId":"61bf2e28-2fd4-4775-ad09-1cf347b916fb","AttemptId":"3be020bb-2415-4c20-b067-0389505ca62c","ClaimId":"63c4597a-d132-4b17-8796-56e97a108489","LeaseId":"80d65b76-890f-435e-bb3c-044be5289448","IntentSha256":"37148755f96ee7d969bf4c7c94cecb2ef37c0b39a2d97e75f4a63cb61fa65e96","LeaseDeadlineUtcTicks":639336370686715938,"CaptureSha256":"1e77533fe8783b92c83baa65e2b0305e5088f6eaad780c2ac9ef66c1241e5d1b","AppliedRunManifestSha256":"4030cf0e902ac3cccfda8e390e3c41249cc48b79df86676a346bd154bffea56f","WorkspaceManifestSha256":"17f2fb26e131a3f6b61fcc2b632663ef4f1f0bbb08472d743be914f750a61d3e","PredecessorManifestSha256":"df904fc27dc0701229ea4a318188568498f4523451529047e5aef7ca1a25460e","Generation":24,"SnapshotAddress":"081395002051688a9541b0695115b6a1a95666bb4b35bb0787ffb00110e548ee"}
```

### R2 · revalidate the predecessor after resumed execution

After the resumed Core invocation exits, HB reads the committed predecessor again under AuthorityLock and compares its authenticated receipt and BIR pin with the values selected before launch. The read checks the live Host binding and the original revision, verifies raw capture and BIR bytes, and refuses a change before exposing the new output to store admission. Release HB build with `--no-restore` succeeded. Generation 25 remains the latest live evidence. This change has build evidence only. The renewable store lease is closed by the later live bounded-renewal record.

### 2026-12-23 — R2 · post-compile predecessor revalidation, Standard generation 26

The Release live caller built with `--no-restore` and ran with `CW_LOCAL_RESUME_SCALAR=1`, `CW_LIVE_COLLECT_BEFORE_ADMISSION=1` and the previously pinned Core producer. HB repeated the predecessor read after the resumed compiler exited, matched the original receipt and BIR pin, and admitted the result. The successor completed CAS and Studio draft 1 acceptance. The six raw documents, outer manifest and capability matched on disk. Selective dependent-stage rebuild remains open. The renewable store lease is closed by the later live bounded-renewal record.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"a3de9ba78840b7037b01e809ece74d48b1b84e67520684ec98c69f1c9900e637","invocation":"8ae2a487-ad7e-4a8b-b7d7-6d9ffd9d1fd2","attempt":"f5abc8b9-96d3-427a-a1dc-6dc661fa9f99","claim":"91eb5a38-9805-4023-8083-8a2d108293af","commitSha":"1b93bd4d473a3717531da15087af9d6ed5f0053604301b9c055b30d231f86721","ledgerSha":"921779a67f34176cf4ca9dbbdb9789ae849fc5d1ea2c78df730d944a58853925","generation":26,"workspaceSha":"f4eabd54698074b34db0429f289bb8e3f312e030eb3de497f79d1072247ce324","appliedManifestSha":"5f2ec0d9e42c959aec5556a03469b75e598d9d8f79c78d28b07950c093ad2e8a","commitDocumentSha":"1b93bd4d473a3717531da15087af9d6ed5f0053604301b9c055b30d231f86721","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"checkpointUse":"ResumedScalarBir","compilationInvocationId":"488396ab-6705-41d1-a166-3bcbdd4f0990","hwirArtifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","behavioralBoundarySha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20"}
{"policy":"790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4","session":"11425de970e52648760dee582996351294c9d11add7e8cff59dbe46225217c01","execution":"a21e89ffec60874f4821def8d68566581724d7d6ddd6078b9abaa0f3b9f009aa","result":"fcfd3dc51814f91426a617a83480ab90677b92ba71ee8d1a9d3ce237c94cb491","manifest":"5f2ec0d9e42c959aec5556a03469b75e598d9d8f79c78d28b07950c093ad2e8a","commit":"1b93bd4d473a3717531da15087af9d6ed5f0053604301b9c055b30d231f86721"}
```

### R2 · retain the resolved policy pin on scalar resume

HB now passes the current Host policy SHA into scalar checkpoint compatibility and compares it with the authenticated predecessor capture. This check applies to preflight, post-compile revalidation, and post-admission readback. A different resolved policy refuses explicit scalar checkpoint reuse. Release HB build with `--no-restore` succeeded. The prior generation 26 receipt remains live evidence for the preceding implementation. Policy mismatch behavior and a renewable store lease remain unverified. Store lease renewal must account for the original CAS revision because existing lease updates advance the same authority ledger.

### 2026-12-23 — R2 · live refusal on a changed resolved policy

Release caller built with `--no-restore`. The pinned Core producer and live caller ran with `CW_LOCAL_RESUME_SCALAR=1` and the previously admitted ExtendedLocal policy against the committed Standard predecessor at generation 26. The preflight receipt verified a different policy SHA. HB refused checkpoint selection with InvalidDataException before scalar execution or publication. The runner exited nonzero, and no Studio delivery was recorded. The authority ledger and both capability files had identical raw hashes before and after the request. This verifies fail-closed behavior. Mapping this failure to a bounded typed caller refusal remains open.

```json
{"invocation":"04636742-e8b3-4f75-b1ba-a70826303e31","attempt":"e6aca4fb-3731-43b3-8b19-8e589807ccaa","predecessorGeneration":26,"predecessorManifestSha256":"f4eabd54698074b34db0429f289bb8e3f312e030eb3de497f79d1072247ce324","predecessorPolicy":"790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4","requestedPolicy":"ff5c67848dd9174526b49b58ea089f4d13de231bd6a256079f49322a1a0b8b8b","ledgerSha256":"921779a67f34176cf4ca9dbbdb9789ae849fc5d1ea2c78df730d944a58853925","compilation":"NotRun","publication":"NotRun"}
```

### 2026-12-23 — R2 · typed refusal for a changed policy

HB raises `LocalScalarResumePolicyMismatchException` after the other predecessor compatibility checks. The Release caller built with `--no-restore` and mapped a live ExtendedLocal resume request against Standard generation 26 to the refusal below. Both capability files still matched their recorded hashes and the latest retained capture belongs to generation 26. The authority file digest changed during the verification window, so an unchanged authority file and the child exit code are unconfirmed for this run. The prior mismatch run separately verified unchanged authority bytes.

```json
{"schema":"circuitweave.project-reuse-refusal/v1","status":"Refused","code":"CWHLS3001","reasonCode":"Incompatible","detailCode":"PolicyPinMismatch","attemptId":"6bcd4955-371f-41ba-89a4-efaf483e644d","hasFreshCscEvidence":false,"compilation":"NotRun","verification":"NotRun","publication":"NotRun"}
```

### 2026-12-23 — R2 · policy refusal exit code and authority boundary confirmed

The Release caller built with `--no-restore` and ran with `CW_LOCAL_RESUME_SCALAR=1`, `CW_LIVE_OBSERVE_AUTHORITY=1` and the ExtendedLocal policy against the Standard predecessor. The child exited 2 with the structured refusal. The authority SHA matched before workspace open, after open, at refusal, and after exit. Both capability files also matched their pre-launch SHA-256. This run establishes a refusal with no ledger change. It does not identify the source of the earlier changes during workspace opening.

```json
{"exitCode":2,"beforeOpen":"8836573F0ED3360ABE2B91DBD27B910B1ED5F3867F45D332BA5D2CDB15BC95C7","refusal":{"schema":"circuitweave.project-reuse-refusal/v1","status":"Refused","code":"CWHLS3001","reasonCode":"Incompatible","detailCode":"PolicyPinMismatch","attemptId":"b8b52651-2ffc-4447-9d32-b23d3c46cad5","hasFreshCscEvidence":false,"compilation":"NotRun","verification":"NotRun","publication":"NotRun","openedAuthoritySha":"8836573f0ed3360abe2b91dbd27b910b1ed5f3867f45d332ba5d2cdb15bc95c7","refusedAuthoritySha":"8836573f0ed3360abe2b91dbd27b910b1ed5f3867f45d332ba5d2cdb15bc95c7"}}
```

### 2026-12-23 — R2 · explicit fresh compile on incompatible policy, ExtendedLocal generation 27

With `CW_LOCAL_RESUME_SCALAR=1` and `CW_LOCAL_RECOMPILE_ON_POLICY_MISMATCH=1`, HB handles only a typed policy mismatch at checkpoint selection by compiling fresh against the same captured attempt and resolved inputs. Other checkpoint failures still fail closed. Release caller built with `--no-restore` and used the pinned Core producer, ExtendedLocal policy and `CW_LIVE_COLLECT_BEFORE_ADMISSION=1`. The process exited 0 after CAS and Studio draft 1 acceptance. The scalar receipt reported `FreshWithoutCheckpoint` and no predecessor BIR file was staged. The ExtendedLocal capability digest matched the output and the Standard capability was unchanged. This covers the explicit full scalar rebuild after preflight. Finer stage-level reuse and a renewable store lease remain open.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"5960e8634323d459d60e79fb1a9f1b5978f79e5f916b7e997a33e76e71f3a5ea","invocation":"19e4d7e2-41c0-4866-96d7-5214d3f3c40d","attempt":"f193d5c1-4c10-4306-847c-b763e0710698","claim":"c50aa4e1-c17e-4fea-a49f-329ef5b1d0b6","commitSha":"936f0a558b8638df7eba50a190463b46342765685cbd7c3df8d79fbc9343076f","ledgerSha":"76f4472039d87a575b7d8e6d1ec39dc749f4d7bed1b1bd09b7188d4d8f390c21","generation":27,"workspaceSha":"3ae7aa4e2e44b956255950c7cbd86c7da1523d31384541cd35579da39c1936d4","appliedManifestSha":"69476553d7825c0ddb9f42118399d3ea0302b62ce25bc939e55d3313def17560","commitDocumentSha":"936f0a558b8638df7eba50a190463b46342765685cbd7c3df8d79fbc9343076f","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"checkpointUse":"FreshWithoutCheckpoint","compilationInvocationId":"acfb3675-872e-458d-9876-22e20e288182","verifiedPolicySha256":"ff5c67848dd9174526b49b58ea089f4d13de231bd6a256079f49322a1a0b8b8b","hwirArtifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191"}
{"policy":"ff5c67848dd9174526b49b58ea089f4d13de231bd6a256079f49322a1a0b8b8b","session":"a88ffd1cb19237f7be1ea6c92e16fcb9a59408e165208515818d48b0b45c7686","execution":"21155c5a289978f1e8d898f2a6782bc4948aa2674c054578a3d6f1ff44ee8bfa","result":"b55f8de9c7f4f5b0ebcc3782451802c17f3f4aa6ea83685f1e8b623a114803e8","manifest":"69476553d7825c0ddb9f42118399d3ea0302b62ce25bc939e55d3313def17560","commit":"936f0a558b8638df7eba50a190463b46342765685cbd7c3df8d79fbc9343076f"}
```

### 2026-12-23 — R2 · strict ExtendedLocal resume after the explicit policy rebuild, generation 28

The existing Release caller and pinned Core producer ran with `CW_LOCAL_RESUME_SCALAR=1`, `CW_LOCAL_RECOMPILE_ON_POLICY_MISMATCH=0`, the same ExtendedLocal policy as generation 27 and `CW_LIVE_COLLECT_BEFORE_ADMISSION=1`. The process exited 0 after CAS and Studio draft 1 acceptance. The receipt reported `ResumedScalarBir`. BIR and canonical HWIR both matched the fresh generation 27 output byte for byte. All six raw documents, the outer manifest and published capability matched their pins. Finer stage-level reuse remains open. The renewable store lease is closed by the later live bounded-renewal record.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"1dfe9b10cc67bf00feeca61c3fa9675cff3ffbbc2371ed6e39eca2d60083bdfb","invocation":"62537867-7c5c-4039-909b-f4da6565552d","attempt":"74ebd36d-6ed3-4a00-9326-42c8e134ee32","claim":"3dbd94fd-79ed-4768-9992-aa10d9f5c0ae","commitSha":"b872d11fca0285d55a272d554a8636bc50ed69afcc54d722db92c79e60f67138","ledgerSha":"1a62e66b0f0d63a415d22a269b4c2d74d7b6ab93f848d602b436565b77314704","generation":28,"workspaceSha":"1cabce6950f5055e9c54ab651655c29db5a58a3c02b6f8598be643a6c2293ac0","appliedManifestSha":"0a2c437f3d0a1b684d455eb7fad11e165ddb861144e94ad90e3a5bfa5d936b8e","commitDocumentSha":"b872d11fca0285d55a272d554a8636bc50ed69afcc54d722db92c79e60f67138","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"checkpointUse":"ResumedScalarBir","compilationInvocationId":"012c7a4e-1e81-4b7c-98bc-7ec9c927bc8f","verifiedPolicySha256":"ff5c67848dd9174526b49b58ea089f4d13de231bd6a256079f49322a1a0b8b8b","hwirArtifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","behavioralBoundarySha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20"}
{"policy":"ff5c67848dd9174526b49b58ea089f4d13de231bd6a256079f49322a1a0b8b8b","session":"8a58464583249464fc9d2aa0b28955c4d59b3e3e8a05c073a83430f0129e2b51","execution":"ddd469684e7bc6ab8377b84227b3a3b9d10b08cc9ee56e39d7676df141389545","result":"06fd1caec610096f37dd1ae807388974a21202981a4cdade0839082b580d7168","manifest":"0a2c437f3d0a1b684d455eb7fad11e165ddb861144e94ad90e3a5bfa5d936b8e","commit":"b872d11fca0285d55a272d554a8636bc50ed69afcc54d722db92c79e60f67138"}
```

### 2026-12-23 — R2 · retain the immediate checkpoint capture through collection

HB sets the optional `CoreHlsLocalPublishedProject.ScalarCheckpointCaptureSha256` when committing a resumed scalar publication and treats it as an additional collection root. Ledger loading checks that the capture exists in the index, differs from the publication capture and has a predecessor manifest. Null fields are omitted for older receipts and fresh commits. Retention covers the immediate origin only, so successive resumes do not pin the full history. Release HB and live caller builds used `--no-restore`. ExtendedLocal resume from generation 28 committed generation 29 and Studio accepted draft 1 using the existing Core producer with `CW_LOCAL_RESUME_SCALAR=1` and `CW_LIVE_COLLECT_BEFORE_ADMISSION=1`. The output capability hash matched. This confirms CAS and reader interoperability for the new ledger field. Collection after the new commit and precompile renewable leases remain unverified.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```json
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"4c25ccb3aad1f26b3802bd7b54f6b44f25218ecb93c9044b8a0ed6b931a598e8","invocation":"444eef95-3932-44ce-afad-a75776f1bae4","attempt":"f85d5f0d-c4b2-40b7-a5a3-c168088bdd87","claim":"d4622c8f-18ca-4d1c-bb6c-1b27820708ae","commitSha":"bafcb28dd10c89ba889fe1d6b2a0434edb5e18544f5a5bfb24608df8859e4ce6","ledgerSha":"00730f03a79ebab386fcdb29a932b52c9113685aa90f6516f61ad4c4b5b2a4bd","generation":29,"workspaceSha":"09e172959df8c4d4788d398e266dc1dd21ebcd0f456b04c4a546670bb14de73c","appliedManifestSha":"7a4a5a7f5b806775ea3a919a392dbf79c061aa9cf2309d47a01eb601d9a306c6","commitDocumentSha":"bafcb28dd10c89ba889fe1d6b2a0434edb5e18544f5a5bfb24608df8859e4ce6","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — R2 · post-commit collection observation, generation 30

A live ExtendedLocal resume committed generation 30 and Studio accepted draft 1. The next caller ran `CollectUnleasedCaptures` before an explicit Standard resume, which returned PolicyPinMismatch. The generation 30 capture and its generation 29 origin remained present, and their file hashes matched the content addresses. Generation 28 also remained present after the sweep, so immediate reclamation of the older origin remains unverified. The ExtendedLocal capability matched the generation 30 receipt after the refusal.

```json
{"commit":{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"8dc771eea0f157a81c4f03d6face7788aea6649105ae620685db702db5016f92","invocation":"6be42206-9160-4759-a014-95bebbae5eb8","attempt":"f1fde894-c56b-4d56-9008-732e80bf625e","claim":"dbce2f13-0040-4c0d-9ede-98218a7435a5","commitSha":"c289b60c5c5922378aa32023791f1b564ee16b3023d9eccfc59eb8265dc808d8","ledgerSha":"2f9f792852fd4a7ac6898fe1d1e7a0e2497e2ae796d4d11adbb72c12c3be36c0","generation":30,"workspaceSha":"651a0d460fa3d6a260533dbaeb5aecca255f617e41a3ee1a7b9aba8ba1fd555f","appliedManifestSha":"b37b0062aa579456bb00df4ed7d9c188bd73ce284844ceee23e6905ec40ea7fd","commitDocumentSha":"c289b60c5c5922378aa32023791f1b564ee16b3023d9eccfc59eb8265dc808d8","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"},"refusal":{"schema":"circuitweave.project-reuse-refusal/v1","status":"Refused","code":"CWHLS3001","reasonCode":"Incompatible","detailCode":"PolicyPinMismatch","attemptId":"46d22c8f-dc33-4906-b5ee-7a3fc34e9e16","hasFreshCscEvidence":false,"compilation":"NotRun","verification":"NotRun","publication":"NotRun","openedAuthoritySha":null,"refusedAuthoritySha":null},"retainedCaptures":[{"attempt":"f1fde894-c56b-4d56-9008-732e80bf625e","hash":"22c4feb40136ad3ff08cd801e4c1cc68c540638234b18dbe41c8c301751a8811","origin":"f85d5f0d-c4b2-40b7-a5a3-c168088bdd87"},{"attempt":"f85d5f0d-c4b2-40b7-a5a3-c168088bdd87","hash":"6d1956d096611a0c623fc8d553c91bc2c6d97b6c039d8308548c2a30d93e6198","origin":"74ebd36d-6ed3-4a00-9326-42c8e134ee32"},{"attempt":"74ebd36d-6ed3-4a00-9326-42c8e134ee32","hash":"cc070d3a8c1911242021e05fbbedd7f706ab85aa369e90000a3c507c1123bbfc","origin":"f193d5c1-4c10-4306-847c-b763e0710698"}]}
```

### 2026-12-23 — R2 · reclaim the previous checkpoint source after its lease expires

A confirmed Host commit intentionally preserves its active lease row through the original deadline so exact receipt recovery can read the original ledger head. The follow-up live caller ran `CollectUnleasedCaptures` after the generation 28 deadline. The generation 28 capture disappeared, while the generation 30 capture and its direct generation 29 origin remained and matched their content addresses. The subsequent Standard resume returned `PolicyPinMismatch` with exit code 2 before publication. The generation 30 capability SHA was unchanged. This establishes that retaining the immediate checkpoint origin does not retain the entire chain once its other leases expire. A renewable lease before compilation remains open.

```json
{"collectionStartedUtc":"2026-12-23T15:48:29.4609721Z","oldLeaseDeadlineUtc":"2026-12-23T15:47:17.8628264Z","removedAttempt":"74ebd36d-6ed3-4a00-9326-42c8e134ee32","removedSha":"cc070d3a8c1911242021e05fbbedd7f706ab85aa369e90000a3c507c1123bbfc","retained":["6d1956d096611a0c623fc8d553c91bc2c6d97b6c039d8308548c2a30d93e6198","22c4feb40136ad3ff08cd801e4c1cc68c540638234b18dbe41c8c301751a8811"],"capabilitySha":"8DC771EEA0F157A81C4F03D6FACE7788AEA6649105AE620685DB702DB5016F92","refusal":{"schema":"circuitweave.project-reuse-refusal/v1","status":"Refused","code":"CWHLS3001","reasonCode":"Incompatible","detailCode":"PolicyPinMismatch","attemptId":"b741ac89-a933-43a6-9435-7c5416034dda","hasFreshCscEvidence":false,"compilation":"NotRun","verification":"NotRun","publication":"NotRun","openedAuthoritySha":null,"refusedAuthoritySha":null}}
```

### 2026-12-23 — R2 · pin resumed HWIR to the committed predecessor, generation 31

HB reads the canonical HWIR SHA from the authenticated predecessor compilation, rechecks it after Core exits, and compares it with the independently pinned output artifact before admitting the result as verified resume. Release caller build with `--no-restore` succeeded. ExtendedLocal with `CW_LOCAL_RESUME_SCALAR=1` and `CW_LIVE_COLLECT_BEFORE_ADMISSION=1` used the existing pinned Core producer and committed generation 31, with Studio draft 1 acceptance and a matching capability file. A negative HWIR mismatch run and a renewable precompile lease remain open.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"03587eb1fc6b4f4c2fdf30d06777fc44b7f50cb4e138af72e490d80402980166","invocation":"f6a52149-62fa-4d28-bd9c-ce43aad8d5a7","attempt":"a5513172-7a89-4d03-896b-0e6ac1517605","claim":"67ea90d0-4512-4429-a1ab-3bd4e7c23e3e","commitSha":"b16004fbc0d9168f17535cfa7cccfd2ea2d979736e573a65c93af489e7f450ea","ledgerSha":"7eb63fb2f2f1f1b3938fde988a99259e494946944b10d54a2f837189435ef12b","generation":31,"workspaceSha":"9ea76a960c12b74e51c0c08a039cd537e40bc9a2fce06a27be55a0eb609f6808","appliedManifestSha":"22891b3265f99ae15066d52deb219bf5e0b8826b896eaf29eaa71ed6fd5ee192","commitDocumentSha":"b16004fbc0d9168f17535cfa7cccfd2ea2d979736e573a65c93af489e7f450ea","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"checkpointUse":"ResumedScalarBir","hwirArtifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","behavioralBoundarySha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20"}
```

### 2026-12-23 — R2 · companion pin compatibility, ExtendedLocal generation 32

HB now verifies the exact companion SHA-256 from the authenticated predecessor against the fresh Core preflight at checkpoint selection and rechecks it after Core returns. The already-admitted reader uses the retained companion artifact pin for the same check. Release caller build with `--no-restore` succeeded. ExtendedLocal resume generation 32 exited 0 with Studio draft 1 acceptance. The preflight, retained result and raw companion agreed, and the published capability matched. Renewable lease before compilation remains open.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718
Companion SHA-256 54b4d6bb79145b7aa92107e4c37f8235f978c16236df384b61223a5d88f66c75

```json
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"e0c07e2397a6dc1b0128188a6077e72958634fa3154f65f261d2f89a9b0d9263","invocation":"a844e3e1-8af4-4e9f-ab90-342529caaf47","attempt":"bf60605d-c930-4f5c-a7c0-bf4c65d5a750","claim":"d600f820-f81e-43b4-b9a2-b9ad315c68fa","commitSha":"5b691b3f9c7ebbffa5a4a476b4b118a4f7a526b73ca5afceca1b75a9e62d35ca","ledgerSha":"515d75c2ff4d9899301b409a90c8e726f6af8495f34865ed0f9e39091d3da3ca","generation":32,"workspaceSha":"5b7a52dfacbef46b1f09cdd20709644cf955b359befa3ba9c4cfcf4cd44ec006","appliedManifestSha":"bc849689e0d0315488892c0e7a6e039a796a263a4683d9575daeec02175b7fe9","commitDocumentSha":"5b691b3f9c7ebbffa5a4a476b4b118a4f7a526b73ca5afceca1b75a9e62d35ca","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### R2 · typed refusal when a resumed output fails its pins

HB reports `LocalScalarResumeRefusedException` with `ResultPinMismatch` if the returned stage does not prove the selected predecessor BIR and HWIR. The live caller emits `CWHLS3001` with compilation Refused and publication NotRun. The existing policy-specific exception retains its type and remains the only condition eligible for the explicit policy-recompile option. Release caller and HB build with `--no-restore` succeeded. The negative output mismatch case has build evidence only. The latest accepted live run remains generation 32.

### 2026-12-23 — R2 · retain a verified capture handle across resumed execution

HB opens and hashes a read-only handle to the exact predecessor capture while the path and authority are pinned. The Host holds it through Core execution and releases it with the other attempt inputs. Delete sharing permits GC to unlink an obsolete file, and the original revision still must verify after Core returns. Release build with `--no-restore` succeeded. ExtendedLocal resume generation 33 with `CW_LOCAL_RESUME_SCALAR=1` and `CW_LIVE_COLLECT_BEFORE_ADMISSION=1` used the pinned Core producer and completed CAS and Studio draft 1 acceptance. The capability hash matched the output. This is a file handle with Host lifetime. Concurrent collection overlap remained open at the time of this historical entry. Later live evidence closes bounded store-lease renewal.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```json
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"73d25eed87c1d52fc676eb320b1f4f3936881b97a191b2dff8168e290f497a1c","invocation":"520a2d04-b084-4c6c-8785-29438f276b70","attempt":"5704ffe7-3461-4258-ba82-2fc60a44905c","claim":"a683854c-8589-43f7-8423-574ab7cd696e","commitSha":"f181fe3c3aadf07f825aa893a14ee7e508cd1de008dd0eec71dee6fb55361fcb","ledgerSha":"5317681623cce69abf0a167c9321e6497cd84a600113e8fa81da85798741e0e5","generation":33,"workspaceSha":"c39080f805d6c0eb0fcadbda8d6338ee9d601b5fdf67bdc11603d38a4d91e615","appliedManifestSha":"6d9e0221522e4207866a36b43033e286aedab78d74f2fef06b823ca1d9a0b02c","commitDocumentSha":"f181fe3c3aadf07f825aa893a14ee7e508cd1de008dd0eec71dee6fb55361fcb","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — R2 · read back the retained predecessor handle after compilation

HB now hashes the same open predecessor capture after Core exits, with the live Host cancellation token, before rechecking the authority and staged compilation. A changed held capture produces a typed ResultPinMismatch. Release caller and HB build with `--no-restore` succeeded. The pinned producer resumed ExtendedLocal at generation 34 with `CW_LOCAL_RESUME_SCALAR=1` and `CW_LIVE_COLLECT_BEFORE_ADMISSION=1`, completed CAS and Studio draft 1 acceptance, and published a matching capability file. Concurrent collection is covered by the later live overlap record. The renewable store lease is closed by the later live bounded-renewal record.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```json
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"ab5d7cd1e7bbfaad2211a210a5df213764c424d226b015dc4290532490721eec","invocation":"21120e85-d539-4323-a5d6-b46f7e727721","attempt":"cb3b1c53-03f0-4b26-b80c-e1019ab62d77","claim":"1ddc23cd-751a-4586-8d3b-d11b43e923c0","commitSha":"b563077010d33658c7a3a6f56b69f1e6544b694635f8bca58c09ff3b5c7a7298","ledgerSha":"feda8914f115102f3ff4713f3e5fe334a996e795a9d6da3cbe38816b65e06534","generation":34,"workspaceSha":"f9fc31a7f7b7126c791f2395374e0ae7f6e50fd08cb1ae2d6341950055273893","appliedManifestSha":"7a8f814863448dd31eeb3862169764e4d9a05aca1461c35679acb68f6b1cdbcb","commitDocumentSha":"b563077010d33658c7a3a6f56b69f1e6544b694635f8bca58c09ff3b5c7a7298","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — R2 · separate-process GC while the Host holds the resume capture

The live caller now exposes `CW_LIVE_COLLECT_ONLY=1` for an existing Local authority. Release caller build with `--no-restore` succeeded. An initial collection stabilized the store. A second collector process launched after the pinned predecessor BIR appeared in the new attempt directory and completed before Core wrote the scalar result. The ExtendedLocal attempt consumed the checkpoint and passed CAS and Studio draft 1 at generation 35. The capability hash matched the output. This verifies GC overlap during the predecessor input-handle lifetime on a stable head. A distinct renewable store lease was open at the time of this historical entry. Later live evidence closes bounded store-lease renewal.

```json
{"collectionStartedUtc":"2026-12-23T15:55:19.7528405Z","collectionCompletedUtc":"2026-12-23T18:55:20.0552254+03:00","scalarResultCreatedUtc":"2026-12-23T15:55:22.4141104Z","commit":{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"5f7f630b13862c42bc3564e1a68d03e4eaa9c4668cdcfe197f8cc17e10e37067","invocation":"ca4b15d4-54c7-43df-be7e-033f2573d82c","attempt":"50ffe3fa-ef27-40b8-a71b-f2743d00bef3","claim":"a2b4d6e9-38d8-45f8-abc4-25afbf7d8bae","commitSha":"5504d7dcf86144652ada9de396f3d1bd26f989c220762dd4a37994ee2b73f815","ledgerSha":"a3010529653d32a589f4d216b0091a4a876b23efec0aef20510eb51b38e933ca","generation":35,"workspaceSha":"c9e11d840ebac58012d584660a46dee51e89379e3f0d2c0533fd25b4a32ad59e","appliedManifestSha":"f2e24440a9561d76ffb3cf1e9a11074effa958e0e1f5817a963be08736025312","commitDocumentSha":"5504d7dcf86144652ada9de396f3d1bd26f989c220762dd4a37994ee2b73f815","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}}
```

### 2026-12-23 — R1/R2 · Host-owned Local store lease renewal

Added `LocalPublicationScope.RenewStoreLease`, `CoreHlsCaptureEngineV1.RenewLocalLease` and the snapshot-store renewal path. Renewal runs under `AuthorityLock`, verifies the admitted lease ID, content-addressed capture SHA, retained Local snapshot and live Host binding, advances the durable lease deadline atomically, then rechecks cancellation. The live caller accepts `CW_LIVE_RENEW_STORE_LEASE=1` and records the renewed deadline while preserving the original lease and capture pins. HardwareBridge CSharpCapture Release build with `--no-restore` completed with 5 pre-existing CA1416 warnings and 0 errors. Caller Release build completed with 2 pre-existing CA1416 warnings and 0 errors.

An earlier live renewal attempt was refused before CAS by `CoreHlsPinConflictException`. It is superseded by the later fresh-authority renewal run, which emitted `LocalStoreLeaseRenewed` and completed `CrossProjectIntegrated`.

### 2026-12-23 — R1/R2 · bounded renewal correction

Renewal is bounded by the original Host deadline. The durable Local lease may be refreshed under AuthorityLock only while that Host authority remains live, and it can never outlive the Host-pinned deadline. This preserves the existing `RequireLocalBindingLocked` invariant and keeps subsequent readback checks valid. HB and caller Release `--no-restore` builds still pass with 5 and 2 pre-existing CA1416 warnings respectively, with 0 errors. No new live publication is claimed after the earlier stale-head refusal.

### 2026-12-23 — R1/R2 · live bounded lease renewal and Integrated publication

Fixed the post-admission ledger refresh race. If the authenticated ledger SHA advances while the admitted project retention remains byte-identical, Host refreshes only the admission revision. Any retention change still raises typed `CoreHlsPinConflictException`. A fresh live Local run with `CW_LIVE_RENEW_STORE_LEASE=1` emitted `LocalStoreLeaseRenewed`, then completed Studio workspace inspection, one CAS and applied-run/v2 draft 1 acceptance.

```json
{"status":"LocalStoreLeaseRenewed","attempt":"6cbfb4b3-fc0d-4aa3-862f-734fa400011d","lease":"df08522d-a1b9-47aa-a9c7-ca164f512896","captureSha":"8ae8faccb769c36bfe3a4b500b164cda7eae779c228d68b30fd5b3bbbe0c5da9","renewedUntil":"2026-12-23T19:45:54.2475229+00:00"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"e344776f052437d8e470d2ad4280cd381c749648a51f703d1a5f147e0cc4cc03","invocation":"cc8ece6e-64ba-4cbf-9b70-55de1aeee9b5","attempt":"6cbfb4b3-fc0d-4aa3-862f-734fa400011d","claim":"2c7ad52e-af46-471d-9e59-a09ca5d706bd","commitSha":"6b2ebd1fa454a7be3f72a23996da8411157e542a67847285a0c1e6271cdca262","ledgerSha":"c8fe7167c1c1247e7b0c5262ccc15b7dfba60e9da06b9e52c827e9ea3a075c63","generation":1,"workspaceSha":"7f9a97a4f3a6e5a0251492d47b70370754aa4bcaee8eb9e921f5ac7830fa5a60","appliedManifestSha":"64f60bcc0aa2be2f46938d7bb4ce4fc8029bcd1aaa401949a2b7dbd91b0af9d5","reader":"applied-run/v2 draft 1"}
```

The capability file SHA matched `e344776f052437d8e470d2ad4280cd381c749648a51f703d1a5f147e0cc4cc03`. This closes the bounded Host-owned lease renewal slice with one live CrossProjectIntegrated attempt.

### 2026-12-23 — R2 status reconciliation

The earlier entries that listed renewable store lease as open are superseded by the live bounded-renewal evidence at the end of this file. The successful attempt `6cbfb4b3-fc0d-4aa3-862f-734fa400011d` proves renewal, one CAS and Studio applied-run/v2 acceptance in the same Host session.

### 2026-12-23 — open-gate reconciliation after live evidence

The historical entries that say renewable lease, UIv2 switch or cancellation-after-CAS remain open are superseded by later live records in this file and `05-workspace.md`. Current remaining gates are negative resumed-output pin evidence, remote authority, Native/Race, selective dependent-stage rebuild, retained-stage/v1 delivery and independent QualificationTrustPlan evidence.

### 2026-12-23 — R2 · current producer tuple resumed live

Created a fresh seed authority with the current Core image/provenance tuple, persisted its Host-owned authority key through the existing lost-ACK seed path, and resumed from that predecessor. The resumed attempt completed one CAS and Studio applied-run/v2 acceptance. This removes the prior stale producer-tuple blocker for future negative pin evidence.

```json
{"status":"CrossProjectIntegrated","invocation":"598ff7c2-1c51-4f4b-bbd8-1b5354381cb4","attempt":"93a0ff24-3a11-489d-bbf1-e7012b0fd414","claim":"65fe22dd-df3e-4a2f-8ea8-1f5d333bcac1","capabilitySha":"029f394e0348f63a40239875786faa5519cff1657bba0c3d63042782aee3612c","commitSha":"5e0050fc0ca88767ed6b2de450f92a0dde1bf544bbb1952d742f44b28f192d4b","ledgerSha":"33d20e0c8a39777897b08b430b1645aac28d8944d8de0e21fc80a1efd91af25a","generation":2,"workspaceSha":"3a62bfc8833db95b0221a6b4492c196fe6520bc008e5ee8a1b96ce0914835dca","appliedManifestSha":"658028da9f85f74e4958f76b192e5a6c881caa15cf3383d83b7874e8e33d699f","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — R2 · live resumed output pin refusal

Using the current Core/provenance tuple and the fresh seed authority, the live caller ran with the explicit fault flag `CW_LIVE_FORCE_RESULT_PIN_MISMATCH=1`. HB refused the resumed result before Local store admission and CAS with the typed refusal below. No Studio delivery or capability mutation occurred.

```json
{"schema":"circuitweave.project-reuse-refusal/v1","status":"Refused","code":"CWHLS3001","reasonCode":"Incompatible","detailCode":"ResultPinMismatch","attemptId":"36db1513-f31d-4e90-8d46-6eec2160541f","hasFreshCscEvidence":false,"compilation":"Refused","verification":"NotRun","publication":"NotRun"}
```

This closes the live negative resumed-output pin slice. The fault flag is opt-in and does not affect the ordinary resumed path.

### R2 · scope of the injected refusal record

Attempt `36db1513-f31d-4e90-8d46-6eec2160541f` forced the refusal branch with a temporary environment flag. It confirms the caller's typed CWHLS3001 output. A run with genuinely mismatched resumed output remains `NotRun`. The flag has been removed from `LocalMsBuildCompiler.RunVerifiedAsync`. The HB CSharpCapture Release build with `--no-restore` succeeded with five CA1416 warnings and zero errors.

### R2 · exact admission revision across lease refresh

HB updates the admission revision only from the confirmed lease-refresh write performed under the original AuthorityLock. Ordinary reads compare the exact stored revision. Refresh preserves the Host deadline and is guarded before authorization.

Release LiveLocalPublicationCaller and dependencies built with --no-restore with 7 warnings and zero errors. Fresh Local Standard ran with CW_LIVE_RENEW_STORE_LEASE=1, exited 0 after one publication CAS and Studio draft 1 acceptance, and the capability file matched its emitted SHA. Logs: CW-S2/renew-exact-build.log and CW-S2/renew-exact-live.log. This evidence covers post-admission refresh. The precompile predecessor lease, X2 delivery and unrelated-head refusal runtime gates remain open.

```jsonl
{"status":"LocalStoreLeaseRenewed","AttemptId":"e15923cb-5b63-48d6-8166-29c79a909efb","LeaseId":"15f43694-6d3c-42e6-887c-e3b3160dce6d","captureSha256":"e0191797d7c2bb68a0806854089b230389d1b2ab4ffe7309738aaf48b138f853","renewedUntilUtc":"2026-12-23T20:19:19.3264672+00:00"}
{"status":"StudioWorkspaceInspected","attempt":"e15923cb-5b63-48d6-8166-29c79a909efb","workspaceSha":"2b86e37b215928a9498067716199099de14197b3c5aebe738b6032b9b4372f9e"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"f4e7c2a51939874557828bbc595408f7f60e7afd549969ab2c8feb8d76b70aa5","invocation":"487e32ad-b20c-4300-9802-d827fedec3b6","attempt":"e15923cb-5b63-48d6-8166-29c79a909efb","claim":"79d8f249-c4b0-4054-ad64-2e0b9a6499e2","commitSha":"81deb8bad16047b359ad2f93376e7c5ba1a41aa1e72b8b54d09a05934e1193a8","ledgerSha":"93f32d585d408abb4c273e4aa1f4ca863524dd413392038fccd4587eee321e7a","generation":1,"workspaceSha":"2b86e37b215928a9498067716199099de14197b3c5aebe738b6032b9b4372f9e","appliedManifestSha":"7e99ca85da447150d93248583f19de8254312ed41d2962f724eda32ef2392089","commitDocumentSha":"81deb8bad16047b359ad2f93376e7c5ba1a41aa1e72b8b54d09a05934e1193a8","commitLength":364,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### R2/U3 · serialize authorization against lease refresh

HB now reserves single-use authorization under the same scope gate used by lease refresh, and rejects an admission revision that changed while authorization evidence was staged. Readback refuses if the admission was refreshed during verification. The scope gate is released before store validation and the Host callback.

The Release caller and HB build with --no-restore completed with five warnings and zero errors. Local Standard with CW_LIVE_RENEW_STORE_LEASE=1 exited 0 after one CAS and Studio draft 1 acceptance. The capability SHA matched the file. This pass exercises refresh followed by authorization. Concurrent scheduling and live X2 delivery remain NotRun. Logs: CW-S2/renew-gate-build.log and CW-S2/renew-gate-live.log.
```jsonl
{"status":"LocalStoreLeaseRenewed","AttemptId":"e2ebe008-0a8b-4f7f-9aa6-d63724d8f38e","LeaseId":"f7807dc1-8373-40f7-9e95-1c6b19d79fc9","captureSha256":"0e76110e48c163c0c65821ba798611a74c0a2bd03ee058fb2e6fa5d1ab7dc21a","renewedUntilUtc":"2026-12-23T20:20:41.7917011+00:00"}
{"status":"StudioWorkspaceInspected","attempt":"e2ebe008-0a8b-4f7f-9aa6-d63724d8f38e","workspaceSha":"883e4d9b35ae9fcbbff20051984e58226da7b1a0a5c811f508905aad4a9d4fb5"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"851e16a4176d787ae1a8c9d6ec2b2eab5e4bde8e44f74d9c44b8a522f65f3a01","invocation":"4f306b7e-8234-49ec-b6d6-3c6fbec43e40","attempt":"e2ebe008-0a8b-4f7f-9aa6-d63724d8f38e","claim":"c37bf41e-7d33-49c6-900a-84af0386e045","commitSha":"91c0084f423c86f5622c1e4c2eddc182ac14c62d89aa716f4e7940c1d2262388","ledgerSha":"1b398187cb7b8df3516665c249b5460c9bf733506208f0032485f5ce01d235c2","generation":1,"workspaceSha":"883e4d9b35ae9fcbbff20051984e58226da7b1a0a5c811f508905aad4a9d4fb5","appliedManifestSha":"564e02e840b7c06109f2edec8215de611eb589c18c9f11dbb75d9bdd6247cdda","commitDocumentSha":"91c0084f423c86f5622c1e4c2eddc182ac14c62d89aa716f4e7940c1d2262388","commitLength":364,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### R2 · current Local Standard fresh, restart recovery and scalar BIR resume

The aligned Release net11.0 / SDK 11.0.101 long-path builds recorded above were used without rebuilding or changing pins between invocations. Core DLL d28595e3e97edf69cb371e8d757c8cac286d3e1f553a1557df1564d76a29878c, HB DLL a60a28eedab2a6124a8d29b45b642e9acf44bccbb473502339587b6e7abdd4ef. Three dotnet LiveLocalPublicationCaller.dll invocations used an isolated authority under Desktop/CW-S2/r2-2850ce1a. Logs fresh.log, recover.log and resumed.log.

Fresh attempt 99d4756d-d49e-466c-b564-bb6a1b30ef95, invocation ea96481f-a52f-4c09-85eb-275b12aca9a5, claim 01d00766-da84-4338-b468-6a4b429a16ed. CW_LIVE_LOST_ACK=1 and CW_LIVE_LOST_ACK_EXIT=1 exercised the existing Host loss-of-acknowledgement mode after Studio acceptance. A separate process with CW_LIVE_RECOVER_ONLY=1 recovered generation 1 and the original tuple with casRepeats=0. Ledger 3369d25a3c237ea763d523feaf3c34f0d69890e865ca5f1d73a3c313cd48ecb3, applied manifest 34d3ae0fd77d15079844e0b7818ccfb1dd52b27037768cf44982f6fe5f0eedfe.

CW_SHARED_AUTHORITY_ROOT selected that authority with CW_LOCAL_RESUME_SCALAR=1. Attempt 1b2e3c26-7651-4fb8-823e-f08d35531701, invocation 3fc037c3-fae0-40d4-8a1b-03830c09489a, claim 824b4248-d9ac-4a71-8279-3d4f0a2603ee. The fresh compilation invocation 2db083e8-d4d9-4e95-af1c-7fb708ad3577 and resumed invocation 18e0764c-d9a0-4521-9829-10b7232c9521 both pinned semantic snapshot 840c1a391060e5892428bcc8a76bb55cedb206a34c5cb88bce7910abaa65a478. The stage reported ResumedScalarBir and independent raw file hashing matched both BIR dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20 and HWIR 03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191 across attempts.

One successor CAS at generation 2, ledger eae3c1d78979f2f8dcd7b91cf422b08fb51df7f43872e11f7307217c6f5b6d0e, outer manifest 28a92bd69e27e43a24c86531db88737f57c3ca91ee7624b67d4b3aee09781354, applied manifest 9f6418a39da6dfe7ee0bf611bc7847a017f59b86b31b0e68c87906f243edec7e, commit a85fb7b43c919b1fb7e497cbca765800dd35f68cb3990b2dc01b0f15e1ab09db. Studio accepted applied-run/v2 draft 1 and the emitted capability matched raw SHA-256 01cb1116abea4e1f8631f883676fd0e41a76736d6058623b2578b2947706cfd3. X2 delivery, precompile lease renewal and genuinely altered resumed output remain NotRun.

### R2/H3 · observed-empty analyzer inputs and reuse compatibility

Reviewed CSharpHlsLocalRequestFactory.Bind, LocalMsBuildCompiler.RunVerifiedAsync and CaptureWorkspace.ReadLocalPredecessorBirBytes against the two live BranchCondition captures. Bind verifies the analyzer provenance sidecar for both compilation and scalar preflight. Its semantic input digest receives generatorInputsDigest only when GeneratedFiles is nonempty. The predecessor check compares the semantic digest, context, companion, policy and producer/compiler image pins but has no separate comparison of observed-empty analyzer configuration bytes. Thus the matching semantic digests in the H3 evidence do not establish this missing comparison. The retained capture already keeps snapshot-request.json, which contains the ordered configuration rows.

The repair remains open. Any compatibility key for this input must preserve exact analyzer bytes or bind a separately established path-independent execution contract. Dropping ProjectDir from the comparison before proving that contract would collapse distinct analyzer inputs. A live R2 refusal for this exact input difference remains NotRun.

### R2 · exact analyzer inputs when generator output is empty

Core CSharpHlsLocalRequestFactory.Bind now attaches an ordered digest of verified analyzer, additional, configuration and embedded file rows to the semantic snapshot for empty-output Local compilation and preflight. The digest includes logical path, byte count and raw SHA-256. It preserves per-attempt ProjectDir differences, so the existing R2 semantic snapshot comparison treats differing input bytes as incompatible. Fresh compilation remains available. A checkpoint created with a former key requires fresh compilation. The nonempty generator-output route continues using its existing admission digest.

Core Release --no-restore with BridgeProjectPinV1 and pinned HB passed with 5409 warnings and zero errors. Core DLL dce854cca2a9c947af742523113d49d494d8d8a595aa4210dd2eb01a082138a8. compile-local-scalar replay on captured attempts a1cf3160-a429-4d6d-81cd-c0e6bcf8edd5 and 31c10185-91c4-4b14-8c78-c1bffb03f4d1 exited 0 and produced identical HWIR SHA-256 090f3447b0fdc2d322b821863cc6a455e42f9551deacd8d3e689099bae4749a3 with different semantic digests 72afe7d545f5ed6fed5173a96329454607bb5dc777fb3bae344b05d0148c2c2e and a04022ea5114680389cf32a1cb6613ee26c14f7fdc1f5ece95c985c23e9172c9. Outputs analyzer-pinned-stage.json in the respective capture directories. Live predecessor refusal, CAS and Studio acceptance on this build remain NotRun.

### R2 · live typed refusal of changed semantic inputs

Core image dce854cca2a9c947af742523113d49d494d8d8a595aa4210dd2eb01a082138a8 ran a fresh Standard publication in Desktop/CW-S2/ar-b103747a. Studio accepted attempt a9e809b5-3a2d-46c4-95ee-e2488ac22c0c before the intentional ACK loss. Restart recovery confirmed generation 1 and ledger c885f8e868252833ea47fd86a2a8542ae90929d9f2783f94c65c3bdd41f92374. The first resume stopped before Core compilation with an unhandled predecessor input mismatch.

HB now reports InputPinMismatch through LocalScalarResumeRefusedException for semantic snapshot or companion mismatch. The Studio caller reports compilation NotRun for preflight refusals. Release caller/HB build with --no-restore and ProvisionedCscLaunchProbeDirectory passed with seven warnings and zero errors. HB and caller SHA-256 respectively 0A0D2B58E3929C5C1BF235B9DF3FC46F8DA05D95A7C41FC66D8466FCA215C51E, CB7386A76B1EFE4D1DFF8A573D5BC7104A2DB074732ECA3759F52402E4A73E84. With CW_LOCAL_RESUME_SCALAR=1 the live retry db86b7ff-b41a-412e-a038-fc6c0524d079 exited 2 with typed CWHLS3001 Incompatible/InputPinMismatch and compilation, verification and publication NotRun. Restart recovery after refusal returned the same original tuple, ledger and generation with casRepeats=0. Logs fresh.log, recover.log, resume.log, resume-typed.log and recover-after-refusal.log under Desktop/CW-S2/ar-b103747a. This evidence covers Local preflight refusal and recovery. X2 remains NotRun.

### R2 · authority bytes and analyzer input comparison on refusal

Reused Desktop/CW-S2/ar-b103747a and the same pinned Core/HB/caller builds. The live invocation with CW_LOCAL_RESUME_SCALAR=1 and CW_LIVE_OBSERVE_AUTHORITY=1 exited 2 with CWHLS3001 Incompatible/InputPinMismatch for attempt 4ff3e389-9039-4c09-96fa-f89ee1d23e46. Opened and refused authority SHA-256 both c885f8e868252833ea47fd86a2a8542ae90929d9f2783f94c65c3bdd41f92374. Compilation, verification and publication NotRun. Log resume-authority.log.

Compared stored request inventories of accepted predecessor a9e809b5-3a2d-46c4-95ee-e2488ac22c0c and prior typed refusal db86b7ff-b41a-412e-a038-fc6c0524d079. Ordered source, metadata and analyzer paths and hashes matched (9, 176, 10). All additional, embedded and generated lists were empty. The two-row analyzer configuration inventory differed. Semantic digests e81eddf776fda2c8117145002a5c4fdf076d6d121524af4e2f3e851f0e249a63 and 11f6384fa8c2383e49dee6c03651c5cda078e983abd329dd5503502362d3e919 differed with the same resolved policy. The direct authority observation above comes from a separate attempt.

### R2 · typed refusal through the HB retention CLI

CscLaunchProbe Program.cs now serializes LocalScalarResumeRefusedException as the bounded CWHLS3001 reuse refusal in --local-retain-project-v1. Release Rebuild --no-restore --no-dependencies with the existing BuildCache/obj/CscLaunchProbe assets completed with zero warnings and errors. Probe DLL SHA-256 4d3c1fe7a61b98ac135cf9daf5e7ff20114c60114c4692e200ada88db5560599. The runner was provisioned with the HB DLL from the prior typed-caller build. Early invocations lacked that DLL or omitted named SHA flags. The corrected command with CW_LOCAL_RESUME_SCALAR=1 and pinned policy and provenance exited 2 with InputPinMismatch, compilation NotRun and publication NotRun on attempt 723a801b-92e1-4ba9-8a89-be15a23c2ed0. Log Desktop/CW-S2/hp-d6d1e264/typed-runtime.log.

The external authority file hash changed from c885f8e868252833ea47fd86a2a8542ae90929d9f2783f94c65c3bdd41f92374 before process start to 73e6d40fee68f74467b2c3bf85747ca431107b61d9f84b19a2b816238541da14 after exit. The old recovery pin then refused because the authority no longer reported the proposed ledger revision. The measurement spans workspace open and all Host work. It does not locate the authority write or establish a publication CAS. The unchanged-authority criterion for this CLI pass remains unverified. Log recover.log in the same directory.

Follow-up on CLI attempt `723a801b-92e1-4ba9-8a89-be15a23c2ed0`. HB `CaptureWorkspace` opens existing workspaces with `Load(enrollLegacy: true)` under `AuthorityLock`. That load can remove expired leases and commit the ledger through `CommitLeaseRemoval` before the caller starts scalar resume. The predecessor BIR path uses `Load(requireResolvedPreparation: true, skipMaintenance: true)`. The process-wide SHA measurement therefore includes a maintenance-capable boundary. The runtime evidence does not establish which operation changed this particular ledger. Keep CLI authority invariance open until a single attempt records the revision after workspace open and again at the typed refusal. Compilation and publication outcomes stay `NotRun`.

### 2026-12-24 · R2 · CLI scalar-resume refusal with matching authority SHA

Core HEAD fea836413c44692ebb0d5ea956b495ca75549eb2, HB HEAD 391c4cabb560a1458bebd67589ed62d8fbb115bf, Studio HEAD cb2ae2c55ac3fb64166be6d6c173477f79b41962. HB worktree adds opt-in authority SHA observations in CscLaunchProbe/Program.cs for the existing CWHLS3001 circuitweave.project-reuse-refusal/v1 output. The observation hashes authority.v1 with a shared read handle and returns null on access or I/O failure. Raw key bytes stay outside diagnostics. Studio code was unchanged in this pass.

Build succeeded with zero warnings and errors using dotnet build CscLaunchProbe.csproj -t:Rebuild -c Release --no-restore --no-dependencies -p:MSBuildProjectExtensionsPath=<HybridCPU Compilers>/artifacts/HardwareBridge/BuildCache/obj/CscLaunchProbe -o <CW-S2>/prv/r2-observed-probe. Probe SHA 5a06762c7c7d32b7a243c51c8530c2154cfb9d21bb364425a98cb5e399b02133. Provisioned HB SHA 0a0d2b58e3929c5c1bf235b9df3fc46f8da05d95a7c41fc66d8466fca215c51e. SDK 11.0.101, net11.0 Release, same Core image dce854cca2a9c947af742523113d49d494d8d8a595aa4210dd2eb01a082138a8 and previous exact graph/context/policy/provenance pins.

Runtime used dotnet CscLaunchProbe.dll --local-retain-project-v1 with CW_LOCAL_RESUME_SCALAR=1 and CW_LIVE_OBSERVE_AUTHORITY=1. Exact arguments and pins are in Desktop/CW-S2/hpo-105e4db1/argv.json and the attempt intent.json. Invocation 97f58c5c-eb57-486e-94c7-47bb9655c29d, attempt 0bfc9377-17d6-436e-abf1-ca65d1fb558f, claim 510c6f73-c75c-4d45-b071-854d8f875519. The production CLI returned exit 2 with Incompatible/InputPinMismatch. Opened and refused authority SHA both 73e6d40fee68f74467b2c3bf85747ca431107b61d9f84b19a2b816238541da14. Core compilation, verification and publication NotRun. The live result closes the CLI refusal criterion for the authority bytes at these two observation points. No publication ticket, publication generation or capability was issued. The previous historical write remains unattributed. X2 remains NotRun. Unset CW_LIVE_OBSERVE_AUTHORITY to disable the optional reads. Runtime log Desktop/CW-S2/hpo-105e4db1/runtime.log.

### R2 · precompile predecessor lease assessment

Current production route has an authenticated predecessor BIR read, but it does not renew a predecessor store lease before compilation. `LocalPublicationScope.ReadPredecessorBir` is the post-admission read. Before Core runs, `LocalMsBuildCompiler.RunVerifiedAsync` selects the checkpoint through `ReadPreflightPredecessorBir`, which checks the exact Host claim and full authority revision under `AuthorityLock`, verifies the committed predecessor capture/BIR, and returns a read-only `FileStream` for the capture. The Host keeps that handle open across the Core compiler process, hashes the held bytes after Core exits, then repeats the authenticated predecessor read and compares origin, BIR and HWIR pins before admitting the result. The existing GC-overlap record above exercises collection while this handle is held on a stable head.

There is no `RenewPredecessorLease` production API or predecessor lease token. `LocalPublicationScope.RenewStoreLease` requires `Admission != null`; admission occurs at `LocalMsBuildCompiler.cs:729`, after the preflight BIR selection and Core compilation at lines 421–452. `RenewLocalLease` renews the current attempt's admitted capture and advances the same authority ledger. Calling it before compilation cannot renew the predecessor: the new attempt has no `StoreAdmission`, and changing the method to do so would require a distinct authority-owned predecessor read lease, its expiry/release semantics and stale-head behavior. Existing project retention plus the verified open capture handle protects the current predecessor bytes while the original head remains unchanged; a changed head is refused by `RequireLocalHead` after Core.

Therefore `precompile predecessor lease renewal` itself remains `NotRun`; it must not be inferred from `CW_LIVE_RENEW_STORE_LEASE=1`, which proves post-admission renewal. The already-recorded held-handle and concurrent-GC runs provide a different protection mechanism. No production API or authority model was changed in this assessment. A new renewal gate should proceed only with a specified read-lease contract and live evidence that records the predecessor authority revision before and after the renewal and holds the original BIR/capture pins until compilation and postcompile revalidation.

Source SHA-256: `LocalPublicationScope.cs` `b2d2f5a8712528fb764ed530bbea1127ebc3c75c66a834e1eb72ceda5d988d91`; `LocalMsBuildCompiler.cs` `bd5effeb76d4c75122d1245e4a7cbe74b47023dd5521e60558048ae8bbaea9f3`; `CoreHlsSdkProjectCaptureAdapterV1.cs` `4d1c92eace3979fdff3077860f9e9428ab2275d90b576e0ce7d0173ab18133a2`. This was a source/API review only; no build or runtime was performed and no tests were created, changed or run.
