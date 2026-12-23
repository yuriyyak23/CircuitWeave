# 05 · UIv2 workspace admission и публикация

## U1–U3 · локальная приёмка после ADR-0031

1. **U1.** Studio при открытии проверяет выбранный root, ticket, generation, manifest и каталог под PublicationCommitLease. Для старого workspace без policy показывать неизвестный исторический уровень. Разрешить просмотр только валидных данных. Для resume запросить свежую authority и сверить [R2](03-retention.md). Не запускать инструмент по пути из импортированных настроек.
2. **U2.** [ProducerHost](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs) получает ожидаемый контекст от host, [P2](02-policy.md) сопоставляет admitted documents, inventory и original receipt. Под тем же ticket передать immutable view model. Повторить проверку владельца UI непосредственно при переключении. Не использовать TLS ACK как workspace admission.
3. **U3.** [ProduceCommand](../../../src/CircuitWeave.Cli/CSharpHlsProduceCommand.cs) и AuthorizePublicationClaim проверяют attempt, predecessor и deadline один раз на выдачу права. HB ReplaceProjectPin сверяет ожидаемую revision внутри CAS. До CAS отмена исключает запись. После подтверждённого commit отмена блокирует устаревшее обновление UI, сохраняя факт commit. При CommitUnknown recovery читает ledger по исходному attempt и сопоставляет manifest, claim и predecessor. Чужой latest не подтверждает успех. Пока исход неизвестен, сохранять last-good и не повторять CAS.
4. Версионировать projection отдельно от pipe-v3/v7/v9. Не подавать local receipt в protected reader. Зафиксировать реальные DLL/SHA, runtime и flags для обычного и resumed пути раздельно. Приёмка включает конкуренцию, отмену, потерю доставки, restart и GC. Дополнительное подтверждение утверждённого комплекта G4 — [PQ-20](../QualificationTrustPlan/06-verdict.md).

Ниже — детали исходных маршрутов и исторические срезы.

<a id="u1"></a>
<a id="u2"></a>
<a id="u3"></a>
Приоритет U3 — после Local store admission передать непрозрачный scope до самой операции Commit. Под общей AuthorityLock сравнить исходный claim, invocation/attempt, active lease, predecessor, весь ledger digest и generation. Проверить отмену и deadline после последнего чтения, непосредственно перед изменением. Отдельная read-only ValidateLocalPublicationScope не выдаёт разрешение на будущий CAS.

Успех CAS должен выдать receipt исходной попытки и immutable manifest. CommitUnknown сверяется по исходным attempt/manifest/claim, чужой latest не подтверждает доставку. Повторная доставка читает прежний outcome и не выполняет второй CAS. Last-good сохраняется до подтверждения. Studio получает ExpectedContext из живого Host и отдельное подтверждение commit под исходным admission ticket. ReaderReady не активирует writer. До выполнения всего комплекта writer выключен.

## Current status · 2026-12-23 · U3 ordinary CAS boundary

The ordinary U3 path is `Integrated` through the live Local caller. The accepted receipt binds the original claim, invocation, attempt, predecessor, ledger generation, staged workspace, outer manifest and commit document. U3 recovery after lost ACK, CommitUnknown, restart, cancellation races and concurrent writers remains open and must not be inferred from this single successful pass.

## Current status · 2026-12-23 · lost-ACK recovery evidence

A live U3 fault run intentionally dropped the Studio ACK after reader acceptance. Recovery matched the original attempt, claim, applied manifest and workspace manifest and returned the historical receipt without another CAS (`casRepeats=0`). CommitUnknown after an uncertain authority advance, cancellation races, restart, GC and concurrent writers remain open.

## Current status · 2026-12-23 · restart recovery evidence

The lost-ACK recovery pin was persisted, the publishing process exited, and a separate process reopened the authority and reconciled the exact original publication. Result `RestartRecovered`, invocation `66d5bd18-8805-4b1b-893f-e02ae9682fe7`, attempt `c6c64f3f-ec9a-4cae-8472-75149b2ca900`, claim `9b476059-2039-45ec-82ee-4257ac4a24ee`, applied manifest `66a9aba9ece70958d8b4134c993ca171991199f4a38f0fe84d71147f2d04674f`, workspace manifest `e5a44d600126f38068690d6513136931accdabf5b2ded32a9b557710df86e0e5`, ledger `60a0e4a50dfa178fcf766be27967e515a2c47a00f1958e938925c977868a26de`, `casRepeats=0`. CommitUnknown after uncertain Advance, GC, cancellation races and concurrent writers remain open.

## Current status · 2026-12-23 · stale-head race evidence

A delayed and a fast independent caller shared one authority. The delayed caller committed generation 6. The fast caller was refused by `CoreHlsPinConflictException` during `VerifyPredecessor` after the authoritative head changed, before CAS. No second mutation occurred. Ordinary stale-predecessor scheduling is closed. CommitUnknown, GC and concurrent reader/writer overlap remain open.

### 2026-12-23 — capability emission after Host delivery

`LiveLocalPublicationCaller/Program.cs` holds the accepted capability bytes in memory until `RunForPublicationAsync` returns successfully after final delivery validation and cleanup. The caller publishes by same-directory replacement. A refusal skips replacement and retains the previous capability. Release net11.0 `dotnet build --no-restore` had 2 CA1416 warnings and 0 errors. An ordinary Standard run exited 0 and the on-disk capability SHA matched the emitted receipt. Uncertain Advance remains open.

```json
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"2b6622b24a2c0e40999502fdffda0cc42fdbc9c3a4cb4fd95b9c822a5dc31a96","invocation":"f75cb921-46a6-49a8-8aba-90e817e4b64d","attempt":"4dde1523-c7da-4f1e-80f3-6761947e4fc3","claim":"633d6440-16c9-4bb0-84d8-bc95dab67e45","commitSha":"cffe0891355c2a15869fd9363871ee97324f39e3e48c5072caa93e01c52d97e5","ledgerSha":"edc5e75c2651ec885cea289270a2e0e5f426f0a4c3a23de00fa6da21147da667","generation":1,"workspaceSha":"a44706c8a8fa80a6fe6c8daf605207d0b2cce4c69d0e5d08bab50f3a0f7d5244","appliedManifestSha":"af5de08930b38d06155237a5aa8d39c9c52af213db6124d07c7bbe77b106c030","commitDocumentSha":"cffe0891355c2a15869fd9363871ee97324f39e3e48c5072caa93e01c52d97e5","commitLength":364,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — live Local uncertain Advance recovery

On a fresh Local authority, `CW_LIVE_INTERRUPT_LEDGER_INSTALL=1` holds `authority.v1` open without delete sharing after authorization. The Windows replacement fails after machine-head advance and the caller receives `CoreHlsAdvanceUncertainException.LocalPublicationRecovery`. After the handle closes, `ReconcileLocalPublication` reopens the authority with the original attempt, claim, staged snapshot and outer manifest and returns the original receipt without another CAS. The Studio callback had not accepted a publication and no capability was emitted by this run. Release net11.0 `dotnet build --no-restore` reported 2 CA1416 warnings and 0 errors. The caller exited 0.

This confirms the Local machine-authority recovery branch after head advance. The remote authority failure branch and resumed execution remain open.

```json
{"status":"UncertainAdvanceRecovered","invocation":"9dc90343-6694-49dc-84e7-0536988b50bb","attempt":"716684ce-7b3c-498e-adaa-2fb64d61f077","claim":"bc671b03-2dc1-46d6-bfe4-4ee3309dda79","LedgerSha256":"b6fdd237f88bfe68c1e28fb0297398390053ce0886aa6d9e38417035046233fc","Generation":1,"WorkspaceManifestSha256":"3bf1490de54e8d939a7e9711011f7ab9871165848520c3f2c5fc2e13893f0673","AppliedRunManifestSha256":"87995b13a60f7f2248182b9aeda2db8fb83a5ac82b992f3735a5bcefda319d0a","casRepeats":0}
```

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

### 2026-12-23 — live Local successor after a committed predecessor

Two Standard processes used a dedicated output parent and one machine authority. The first reached Studio acceptance and intentionally dropped the ACK, preserving its original generation 1 receipt. The second performed a fresh compilation, committed generation 2 and received Studio acceptance. Its raw session predecessor pin matched the first outer workspace manifest SHA. The new capability SHA matched the emitted result. The caller now accepts `CW_LIVE_OUTPUT_PARENT` and preserves early failures instead of misclassifying them as lost ACK. The initial longer output path failed during pinned-file open before a recoverable receipt. Both processes exited 0 on retry with the shorter output root. Caller Release net11.0 `--no-restore` build had 2 warnings and 0 errors. Cross-attempt compiler checkpoint resume remains separate.

```jsonl
{"projectId":"csharp-hls-local-a43966528b148e6ffad53cc9e8137557ba19a643","publication":{"invocationId":"7e66817f-9fc2-4554-8129-0e40b1b4c118","attemptId":"edac8306-500d-4c12-b668-605cb5243c36","claimId":"f031b782-cd1e-4ebe-95fd-6369b194dee1","leaseId":"fc6fbf98-c754-4ee4-b015-5a1c6d7f3381","intentSha256":"ed8a15fcd0af7e0975a2b1d81e5205f0543c2c026d74bfbd28a0e09b0946c879","leaseDeadlineUtcTicks":639336332003069752,"captureSha256":"490deede205f5328f7c3008203afceca290cf2f0ec715d2c805857a21edb797d","appliedRunManifestSha256":"cc9b8281211ca103cddc60b45590ca193ac68d713efaec124704de55a87e15e1","workspaceManifestSha256":"12d4c9fcd8d0fc99418d8d48c9e85f0ac0a0fa7c44a5a16e17bc90bb8236e410","predecessorManifestSha256":null,"generation":1,"snapshotAddress":"c2ca5a8150e67fb0e834e579b0a84a914578be998be4a47e017f525a887e7415"},"ledgerSha256":"5988b53556b55355aa084ca0a470cd14c0f512c74d4ff337535e99e0973b61fb","authorityGeneration":null}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"db40546c56dac2999ca3631be452072fc5e0a5004fb76201b6de66589a83742f","invocation":"7040d566-3553-42e7-b947-dba8c4c47be4","attempt":"8a8bf84f-be0a-472f-afb9-fa06bc3a3162","claim":"93324f9c-c77b-4e66-b667-ec1e135333fb","commitSha":"22d29f7aef359c93863819cbb89c0541e60e1a489f6b1cf3f7b3ad3c875a0981","ledgerSha":"407e74769c864f72e597d9f741612c4d4135d3915d2a7a3dc51bd5a0d14d3202","generation":2,"workspaceSha":"b6e346d4a6ae9b1fe8cfb171fd8d935f257321f8e21d7dbe264a073b254bdd39","appliedManifestSha":"a7e9c3133401759142f0a1f685faa90654bcabdca246a9bebde6d6936e328f29","commitDocumentSha":"22d29f7aef359c93863819cbb89c0541e60e1a489f6b1cf3f7b3ad3c875a0981","commitLength":426,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — all six raw documents verified from one Local commit

The caller now retains the exact Studio-delivered commit bytes and Host-pinned outer workspace manifest under the successful attempt's capture directory after the Host returns. Both are checked before the capability file is replaced. These are evidence files outside the staged snapshot inventory. With `CW_LIVE_OUTPUT_PARENT` set to `CW-S2` and the existing Local authority from the previous U3 run, `dotnet LiveLocalPublicationCaller.dll` exited 0 after generation 3 CAS and Studio draft 1 acceptance. SHA-256 matched all six raw documents, the outer manifest and the capability file. Release net11.0 / SDK 11.0.101 caller build with `--no-restore` had two warnings and zero errors. This verifies publication evidence for fresh Standard. Checkpoint resume remains open.

```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"1ed3af4534146beb126215568f8fd70142eb37f913d3b045784ff5a2ca398c8a","invocation":"18978ce2-277a-4c7c-bb14-d814bade2164","attempt":"11da4281-d6a3-4f6a-97a9-1f8523aa31bb","claim":"6e68964a-c887-4606-8c16-3f830f67b8c8","commitSha":"c583de177923e20ebe4229f03b6ba338833070b3fcc9efbb5b837f7f78232ba2","ledgerSha":"1cdd2e8c040c97930fd96ed1abb7ef546fc4e107b70e25dbed83f4be88e6d6c9","generation":3,"workspaceSha":"9573542d78cfe1bb224d70c7e0154211b487a1b59763f86e7943b5e11fb3b8eb","appliedManifestSha":"e117a071f162ff1f11402592b8934ebd18c7f94221faf81708eb0747f0b71e63","commitDocumentSha":"c583de177923e20ebe4229f03b6ba338833070b3fcc9efbb5b837f7f78232ba2","commitLength":426,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"schema":"circuitweave.csharp-hls-applied-run-capability/v1","status":"Integrated","writerReady":true,"integrated":true,"authority":"Local","mode":"Engineering","profile":"Standard","requirementsVersion":"1","invocationId":"18978ce2-277a-4c7c-bb14-d814bade2164","attemptId":"11da4281-d6a3-4f6a-97a9-1f8523aa31bb","claimId":"6e68964a-c887-4606-8c16-3f830f67b8c8","generation":3,"ledgerSha256":"1cdd2e8c040c97930fd96ed1abb7ef546fc4e107b70e25dbed83f4be88e6d6c9","workspaceManifestSha256":"9573542d78cfe1bb224d70c7e0154211b487a1b59763f86e7943b5e11fb3b8eb","documents":{"policy":"790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4","session":"144db70ef9360f19ab90107235bf2fb79327ae5e8b140a6db9e744cdb544731a","execution":"96e3f91889ab6a8fd6d80d18d08fd382cb398cb643474dc6b42f77191ba70145","result":"9c1e64d8a9edeb8464f41aa2556c75d511cc5c8adf4622e0f6f055e1bc97aa94","manifest":"e117a071f162ff1f11402592b8934ebd18c7f94221faf81708eb0747f0b71e63","commit":"c583de177923e20ebe4229f03b6ba338833070b3fcc9efbb5b837f7f78232ba2"},"coreRevision":"1fa3e56020e19b7c8d2b9aea68a075b9a1f3f4eb","hardwareBridgeRevision":"ab909db76906273598e03a9b1b0badd1fa665084","studioRevision":"d7dc3529106bd18870d7aa6f7f84d2f8cb7658cc","configuration":"net11.0 Release SDK 11.0.101","commands":["dotnet build --no-restore","LocalProjectHost.RunForPublicationAsync","StudioTrustedPublicationAdapter.AcceptAsync"],"issuedUtc":"2026-12-23T14:32:23.8835111+00:00"}
```

### 2026-12-23 — U2 · Host revalidation at Studio claim consumption

The live caller passes its original Host revalidation callback to `StudioTrustedPublicationAdapter.AcceptAsync`. Studio calls it after draft 1 parsing and raw manifest validation and before consuming the claim. It also checks deadline and cancellation inside the claim gate. Revalidation faults can produce bounded `LeaseRevoked`; caller-token cancellation still propagates. The existing adapter overload is preserved. Release net11.0 `--no-restore` caller build had 2 warnings and 0 errors. A fresh Standard run using the prior machine authority exited 0 after generation 4 CAS, reader admission and capability publication. The capability SHA matched the output file. The new typed refusal branch was not exercised in this run. Production UI ownership switch and cross-attempt checkpoint resume remain open.

```json
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"9823b31f92d5d7c20384698521d15e1f99d945a89bcc615c69679d1bd3f9bc95","invocation":"631bf74a-882d-4b6a-afc6-2a3291d7358f","attempt":"e998e4ac-e735-45f2-a339-f8bf40f3326a","claim":"fc1ef5b0-2fa7-4ee5-a6b3-2e429b48f943","commitSha":"2d5a8f5cd30929c0e5073a97935df4d14aba2021459a3fa9985f297e61f739bc","ledgerSha":"490904d6bf9e78e8513ace0bf0b1bc9d2d0c5617217db0af87393730841804b5","generation":4,"workspaceSha":"4af8518a8ec857551ce8c9f467265803cf0c83d7fb78266ccc569db7aebb46f1","appliedManifestSha":"82606628cfd724bfc1ea40bed18ba986abf707cc41077cf7219197cd618f2847","commitDocumentSha":"2d5a8f5cd30929c0e5073a97935df4d14aba2021459a3fa9985f297e61f739bc","commitLength":426,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — U2 · typed Studio publication consumer

Studio Integration exposes `IAcceptedPublicationConsumer.Accept(StudioAppliedRunV2)`. The trusted adapter binds the typed consumer and original Host revalidation callback at construction. The live caller emits capability only after the actual interface callback acknowledges the reader result and the Host returns successfully. UIv2 workspace-session admission remains a separate integration boundary. Release net11.0 / SDK 11.0.101 caller build with `--no-restore` had 2 warnings and 0 errors. `dotnet LiveLocalPublicationCaller.dll` using the existing CW-S2 authority exited 0 after Standard generation 5 CAS and draft 1 reader acceptance. Capability SHA matched the output file.

```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"b7d41c97ed88e189872c732077c20629392aa577bbc192fb8558b7d418eb412c","invocation":"3afe4614-4291-4cdf-8031-1ae638ca4b1f","attempt":"9f8623bb-fd12-457f-8ed5-211eff26b66d","claim":"d3273d43-8b17-45d4-876b-9f3c4ae439ac","commitSha":"618611becefecce3c3f897830fcb9166854122e757b45dd4bf8d67ee26bd90f0","ledgerSha":"f618858fe6b3abbc9e8769d3d08f9544bfb958f77d9d817ff3e7f5790f7ca34a","generation":5,"workspaceSha":"5064d2af942f5e097a047a9e6327465eee7479012038490b9330cf0f53f0d150","appliedManifestSha":"610fbb3c9b9402e8b7b3157a703aaccf7ba557e47bada1aac8fa73782b3cf22d","commitDocumentSha":"618611becefecce3c3f897830fcb9166854122e757b45dd4bf8d67ee26bd90f0","commitLength":426,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"schema":"circuitweave.csharp-hls-applied-run-capability/v1","status":"Integrated","writerReady":true,"integrated":true,"authority":"Local","mode":"Engineering","profile":"Standard","requirementsVersion":"1","invocationId":"3afe4614-4291-4cdf-8031-1ae638ca4b1f","attemptId":"9f8623bb-fd12-457f-8ed5-211eff26b66d","claimId":"d3273d43-8b17-45d4-876b-9f3c4ae439ac","generation":5,"ledgerSha256":"f618858fe6b3abbc9e8769d3d08f9544bfb958f77d9d817ff3e7f5790f7ca34a","workspaceManifestSha256":"5064d2af942f5e097a047a9e6327465eee7479012038490b9330cf0f53f0d150","documents":{"policy":"790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4","session":"fbaaccac06b3c54fb33f2cb31e97ab3ddab4db3db59d85479f55c62cdbcd0538","execution":"2d355a59dd7394d63defc321573eb1ee6793c54438900fab3c3c455f97f58c90","result":"9870fbfed18245b7666109687cc221858402087f53b224b3530485ce7e8e8a86","manifest":"610fbb3c9b9402e8b7b3157a703aaccf7ba557e47bada1aac8fa73782b3cf22d","commit":"618611becefecce3c3f897830fcb9166854122e757b45dd4bf8d67ee26bd90f0"},"coreRevision":"1fa3e56020e19b7c8d2b9aea68a075b9a1f3f4eb","hardwareBridgeRevision":"ab909db76906273598e03a9b1b0badd1fa665084","studioRevision":"d7dc3529106bd18870d7aa6f7f84d2f8cb7658cc","configuration":"net11.0 Release SDK 11.0.101","commands":["dotnet build --no-restore","LocalProjectHost.RunForPublicationAsync","StudioTrustedPublicationAdapter.AcceptAsync"],"issuedUtc":"2026-12-23T14:34:36.0504263+00:00"}
```

### 2026-12-23 — U2 · full workspace load rejected the Local scalar candidate

The live caller tried `StudioWorkspaceLoader.OpenPinnedAsync` with the exact outer manifest after confirmed CAS. The reader refused because the Local scalar design index v3 has no manifest-admitted `csharp-hls-rtl-location-map`. That candidate stops at HWIR and has no RTL location map to supply. Generation 6 committed, but this run did not reach typed applied-run consumer acceptance or replace the capability. The temporary wiring was removed. The ordinary typed adapter route then accepted fresh generation 7 and the emitted capability matched its file SHA. Release net11.0 / SDK 11.0.101 caller `--no-restore` build had 2 warnings and 0 errors. U2 workspace-session admission needs an explicit HWIR-only design-index contract or genuine RTL output and mapping. Existing v3 validation was preserved.

```json
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"afc2f12889313d8aa18bab57703e5a77e381b6e05f20640d1427c191754a9f8a","invocation":"9ba62c45-891c-4004-9586-523981ff0e04","attempt":"0d46c68c-31ea-4302-8f71-b2eecbdb60e3","claim":"e751749d-5b33-47c9-b623-2bd468884047","commitSha":"f3a1d8b209513ee82fdd53969b7ac4d3b6b8fc39f862cafc4e4276d983cd8e4d","ledgerSha":"71159fcae636459c4fdbad53be9c30a3df62e1b731a027059e83eb150baaa51b","generation":7,"workspaceSha":"af7533e560598fcf5720662594f81e21af4e0390e8dd6c8773298ec2e6f6ba84","appliedManifestSha":"950b4bc372e89ef6b75fa34641d033528a84156ec2c47c0790c8da076d939c73","commitDocumentSha":"f3a1d8b209513ee82fdd53969b7ac4d3b6b8fc39f862cafc4e4276d983cd8e4d","commitLength":426,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — U2 · pinned Studio workspace inspection for HWIR-only Local

Core reuses the established v3 RTL location-map writer to publish an explicit `Unmapped` row with no endpoints. RTL remains `NotRun`. The caller opens the private staged workspace with `StudioWorkspaceLoader.OpenPinnedAsync` before authorization and CAS. The first retry reached a successful loader result but rejected its hex casing in the caller; the final comparison uses ordinal-ignore-case as the loader does. The same Standard attempt then committed generation 8 and reached the typed Studio consumer with the exact inspected outer manifest SHA. Capability SHA matched the output file. Release net11.0 / SDK 11.0.101 Core CLI and caller builds with `--no-restore` had 897 and 2 warnings respectively, zero errors. UIv2 state ownership switch and checkpoint resume remain open.

```jsonl
{"schema":"hardwarebridge/local-producer-provenance/v1","producerImageSha256":"13b0764d91e053b1d06ac8e1a29ca504364f309e35989cc3a0207f8b6484a2a7","producerSourceSnapshotSha256":"3df4141c2ec3f2ad18522004321b029e4e746d1a28a0772f61f6f2d08c17d357"}
{"status":"StudioWorkspaceInspected","attempt":"27570d86-b029-46d5-937a-3135fab75a82","workspaceSha":"343659ed06aa58b241c93d010edd042f30de8ef299df8aa0b341eff36a51a81a"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"6793345be7dc6a89b6613653ee7a7aa7d7c35b3c2edabd2536940f6232957bec","invocation":"3d98a2e0-2f9d-4a73-a619-7d4f7ee34bf1","attempt":"27570d86-b029-46d5-937a-3135fab75a82","claim":"f1c0702f-e1f4-4bb3-b6ed-d88e9f25f2bf","commitSha":"f59d5f71efaf31af4d60253e6e44d86a762f28c9171fd4458c5b5a05271d0c1d","ledgerSha":"5c9a25b1429bdb534a764d1f87e662c6ee4bafc117c22bbb31f4d9d8b7739389","generation":8,"workspaceSha":"343659ed06aa58b241c93d010edd042f30de8ef299df8aa0b341eff36a51a81a","appliedManifestSha":"c16ac851da56838abebf750fd0b1f6b655d5d80d14c04173876dc66bc9c60a21","commitDocumentSha":"f59d5f71efaf31af4d60253e6e44d86a762f28c9171fd4458c5b5a05271d0c1d","commitLength":426,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — U2 · pinned Studio workspace through typed delivery

The live caller now retains the loader session for the original attempt and acquires `StudioPublicationFiles.HoldAsync` before calling the Studio adapter. The lease verifies the admitted manifest and artifact bytes and stays open during the typed consumer callback, which also checks the session manifest against the accepted Host binding. Standard generation 9 completed one CAS, held workspace admission and Studio draft 1 acceptance. The capability hash matched the output file. Caller Release net11.0 / SDK 11.0.101 `dotnet build --no-restore` completed with 2 warnings and 0 errors. No active UIv2 state was switched in this run. Checkpoint resume remains open.

```jsonl
{"status":"StudioWorkspaceInspected","attempt":"1922aa9b-78cf-4642-846a-e6075acb20c0","workspaceSha":"42b2bd08d557dcc113762431742c2b005a2f645349a7d97f84ec0a68ac571af9"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"102e4f1b72bc7892c668750cb03c8b0497aedb051c626181d7da0481ab64e910","invocation":"71e73dc4-2160-4fe2-84bf-755a27947f59","attempt":"1922aa9b-78cf-4642-846a-e6075acb20c0","claim":"5f603612-291e-487d-a78f-9adb2502292f","commitSha":"4c0c24917a6954b21c24c4f0ce55c5c4cd0764418151edd79aa94d2fbea44c12","ledgerSha":"06445ec87b12eb105469716cc7d536358ff56e96fe9089f998105ad01e80d164","generation":9,"workspaceSha":"42b2bd08d557dcc113762431742c2b005a2f645349a7d97f84ec0a68ac571af9","appliedManifestSha":"f5014e30abfde16de9eb1a4c680e44b54a934da088cb9e6b5b259e18a8577fc1","commitDocumentSha":"4c0c24917a6954b21c24c4f0ce55c5c4cd0764418151edd79aa94d2fbea44c12","commitLength":426,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — U2 · workspace acceptance owned by Studio Integration

`StudioTrustedPublicationAdapter.AcceptWorkspaceAsync` now acquires the loader-admitted file lease, compares the workspace manifest to the original Host context before consuming the claim, and holds the lease through typed consumer acknowledgement. The caller uses the Integration API directly. Fresh Standard reached CAS generation 10 and Studio acceptance with the exact pre-CAS inspected workspace. The emitted capability SHA matched the output file. Caller Release net11.0 / SDK 11.0.101 build with `--no-restore` had 2 warnings and 0 errors. Active UIv2 state replacement and checkpoint resume remain open.

```jsonl
{"status":"StudioWorkspaceInspected","attempt":"7b263753-b2d6-4755-8f76-173e919b592d","workspaceSha":"7ae75360aa53dcfd68bea8548b02df03ffe8b5f038a27671abee36c11c5f0d96"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"42130154b7fa9f1defb6a9387c599a4eb446a9eb8cd02682b09e430f0c20fa7b","invocation":"01e457ea-85af-43cb-afd2-d97b2215686b","attempt":"7b263753-b2d6-4755-8f76-173e919b592d","claim":"c78b6611-3601-4047-ae19-28d0c0172b3e","commitSha":"94660d0b4b3201a0944d94b8ae67019ab04c72ed1fc279d27cdd40935e320a01","ledgerSha":"9e554a7d369539ba89a2280e6fbe3346c0b891047065e7b5b2f2063c64263fe3","generation":10,"workspaceSha":"7ae75360aa53dcfd68bea8548b02df03ffe8b5f038a27671abee36c11c5f0d96","appliedManifestSha":"49c2ad81fc2fe9c2cdc5896bb450d62c3f4e667c0aecd801d5db68dac21698a2","commitDocumentSha":"94660d0b4b3201a0944d94b8ae67019ab04c72ed1fc279d27cdd40935e320a01","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — U2 · ExtendedLocal workspace delivery

The ExtendedLocal attempt used `AcceptWorkspaceAsync` and the manifest-admitted v3 Unmapped location record. The same inspected manifest passed one Local CAS and typed Studio delivery with all six raw document SHAs, outer manifest SHA and final capability SHA independently matched. The `native-toolchain` observation remained `NotRun` and evidence `Incomplete`. The first run on the CW-S2 authority reached CandidateOnly but failed before store admission due to its byte budget (44,958,800 bytes required, 42,248,403 available). The retry used a fresh isolated CW-E2 authority and exited 0 without changing the quota or removing existing captures. The binaries are the preceding Release net11.0 / SDK 11.0.101 no-restore build. No UIv2 state switch or checkpoint resume occurred.

```jsonl
{"status":"StudioWorkspaceInspected","attempt":"5cff934d-5c75-4635-bf1d-ccc0a6abb5d8","workspaceSha":"3bd0c0beee64f82c6a7f89a73b4c30da645ce80f6291ad7accb617e46494f002"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"2bf4b30960efc2e522f1f96cfc00219244a24810718c9d244db73f300ede5952","invocation":"f746a807-599e-41b0-9238-f7fea5e64b73","attempt":"5cff934d-5c75-4635-bf1d-ccc0a6abb5d8","claim":"4ab6d4eb-2c2e-4405-af94-2da493a2cb43","commitSha":"dc8134987a6467927d9542536b65e23998ca0327d8e9da2df1bf3b6c3c0dc3b1","ledgerSha":"76c9a327e9ff9f0d8dedd90b62ba7d88dba47d59c1d42ab2e028be431406c555","generation":1,"workspaceSha":"3bd0c0beee64f82c6a7f89a73b4c30da645ce80f6291ad7accb617e46494f002","appliedManifestSha":"7612a693258c23849d3203f2b9baedddaa93241a025deb27a3fec350cb986dcc","commitDocumentSha":"dc8134987a6467927d9542536b65e23998ca0327d8e9da2df1bf3b6c3c0dc3b1","commitLength":364,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"schema":"circuitweave.csharp-hls-applied-run-capability/v1","status":"Integrated","writerReady":true,"integrated":true,"authority":"Local","mode":"Engineering","profile":"ExtendedLocal","requirementsVersion":"1","invocationId":"f746a807-599e-41b0-9238-f7fea5e64b73","attemptId":"5cff934d-5c75-4635-bf1d-ccc0a6abb5d8","claimId":"4ab6d4eb-2c2e-4405-af94-2da493a2cb43","generation":1,"ledgerSha256":"76c9a327e9ff9f0d8dedd90b62ba7d88dba47d59c1d42ab2e028be431406c555","workspaceManifestSha256":"3bd0c0beee64f82c6a7f89a73b4c30da645ce80f6291ad7accb617e46494f002","documents":{"policy":"ff5c67848dd9174526b49b58ea089f4d13de231bd6a256079f49322a1a0b8b8b","session":"4e59680cb78645c121822cae502ca63365f253f4d7cadbc7b4402ec45371dab2","execution":"dcaf2d962e29aa4e4ebfd36049725fe7edb6e3fdb65dd4cb3ff070c5de73b67d","result":"718f26b4adc4866e4d8d3fefb379d2562bb13073e1a627c13fcf352089753a01","manifest":"7612a693258c23849d3203f2b9baedddaa93241a025deb27a3fec350cb986dcc","commit":"dc8134987a6467927d9542536b65e23998ca0327d8e9da2df1bf3b6c3c0dc3b1"},"coreRevision":"1fa3e56020e19b7c8d2b9aea68a075b9a1f3f4eb","hardwareBridgeRevision":"ab909db76906273598e03a9b1b0badd1fa665084","studioRevision":"d7dc3529106bd18870d7aa6f7f84d2f8cb7658cc","configuration":"net11.0 Release SDK 11.0.101","commands":["dotnet build --no-restore","LocalProjectHost.RunForPublicationAsync","StudioTrustedPublicationAdapter.AcceptAsync"],"issuedUtc":"2026-12-23T14:42:23.3048293+00:00"}
```

### 2026-12-23 — R1/U3 · ordinary GC restores admission on the same authority

`CW_LIVE_COLLECT_BEFORE_ADMISSION=1` opts the live caller into ordinary `CollectUnleasedCaptures` on the explicitly supplied shared authority before the Host takes its predecessor pin. On CW-S2, the prior ExtendedLocal attempt had refused admission on byte budget. The next invocation reclaimed ten superseded captures (449,660,518 bytes), preserved the generation 10 predecessor, and committed generation 11 with the exact previous outer manifest SHA in the session. Studio admitted the workspace and applied-run/v2 draft 1 and the capability matched its recorded SHA. The final count of two includes the newly committed capture. No quota change or manual capture deletion was used. Caller Release net11.0 / SDK 11.0.101 build with `--no-restore` had 2 warnings and 0 errors. Checkpoint resume remains open.

```jsonl
{"before":11,"after":2,"reclaimed":10,"reclaimedBytes":449660518.0}

{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"8ec6c9506c926e3d3e75652d0e2777ab07264b5968e2fbe893e5c5c07f7f4f6d","invocation":"9b2d54ec-f8a4-4cd4-8318-f0b7ebd0fb98","attempt":"2751833f-d0ee-4425-b31d-1e3b13337d8d","claim":"f51724c7-0bd1-43e3-942f-0fb13f4563dc","commitSha":"a921a613f706c288b432042db6b85cf6c91506282567f418c0aa157d883e4752","ledgerSha":"45dfc574e3f497dfa9710eadab9351aa14cc78ce4b698ed1ac331a87537ca696","generation":11,"workspaceSha":"7f6e4dc179e890bb94e3422d50486b4e6e415722f59908ddd691df274df66a5b","appliedManifestSha":"435dc08548e678d18a3801df6fca37f7a5dd4eef3226cf4bc21da869471153e4","commitDocumentSha":"a921a613f706c288b432042db6b85cf6c91506282567f418c0aa157d883e4752","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — U2 · delivery of the held workspace, Standard generation 15

Studio Integration `StudioTrustedPublicationAdapter.AcceptWorkspaceAsync` now supports delivery of the held session and typed reader result together. The consumer revalidates the original Host lease and deadline immediately before acceptance. The production live caller checks identity against its inspected session, invokes the revalidation and calls `IAcceptedPublicationConsumer.Accept`. Existing typed delivery remains available through the prior overload. Failure leaves capability replacement gated on successful Host return.

Release net11.0 `dotnet build -c Release --no-restore` succeeded for Studio Integration and the live caller. The caller used the same pinned revision inputs and producer as generation 14, with local Studio adapter and caller edits. `dotnet LiveLocalPublicationCaller.dll` exited 0 with the shared Host authority. The published capability file matches the recorded SHA-256. This run exercised the live caller’s consumer. The UIv2 state switch still requires wiring and verification.

```jsonl
{"status":"StudioWorkspaceInspected","attempt":"3ffd65f9-daeb-41f2-9ee3-4f212c600319","workspaceSha":"dd973ea6e2a5f4ea3d8b02061391111a686db69135106c7bc96f3bb861fb8e80"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"75215e6299205a9a2444928fe25362a7cf383d1d89b55fb176a582b1f1e12e4a","invocation":"e77d3c46-fc1c-4f8c-87b3-d022faa4a6a9","attempt":"3ffd65f9-daeb-41f2-9ee3-4f212c600319","claim":"ac6b0fc0-12a8-46a7-a5e1-444e6c41c1ae","commitSha":"e617f6000b686f79cd1b11a255f959229e9a7c483c2eba713b0eeb7ce8ca2561","ledgerSha":"e92dd9b5c49aa2cbb3b31d682452901400e72d018d66353f0166a6738c644430","generation":15,"workspaceSha":"dd973ea6e2a5f4ea3d8b02061391111a686db69135106c7bc96f3bb861fb8e80","appliedManifestSha":"c1edcb207e002d568a9390f2d4d332924f6e16af93d1404a525698932bf37b01","commitDocumentSha":"e617f6000b686f79cd1b11a255f959229e9a7c483c2eba713b0eeb7ce8ca2561","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — U2 · UIv2 workspace commit guard for trusted Local delivery

Studio UIv2 adds `WorkspaceLoadRequest.TrustedLocal` and `TrustedLocalWorkspaceDelivery` in `Services/WorkspaceLoadCoordinator.cs`. Preparation uses the exact held Studio session and rejects mixed admission contexts. `Application/StudioRoot.cs` uses the ordinary load ticket and admission lease, validates the Host delivery immediately before `PublishAccepted`, then repeats the UI ownership and cancellation check. An invalid or expired delivery leaves the current workspace in place. The trusted route requires the exact admitted session, a confirmed Local commit, positive generation and the original outer manifest SHA.

`dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release --no-restore -p:Platform=x64` succeeded with 160 warnings and zero errors. The hardware import producer still needs to supply the trusted request under its original ticket. No live UIv2 state switch was observed. Generation 15 remains the latest live Studio Integration acceptance evidence.

### 2026-12-23 — U2 · same-project predecessor guard and final Host lease refusal

`StudioRoot.OpenAsync` now requires the trusted Local predecessor manifest to match the currently accepted manifest when replacing the same project. A mismatched predecessor leaves the previous workspace active. The downstream Studio adapter now classifies Host lease failures consistently at both admission and consumer commit revalidation as `LeaseRevoked`. UIv2 Release x64 and the live caller Release net11.0 built with `--no-restore` and zero errors. The caller ran with the existing pinned Core producer and shared Host authority, exited 0 and produced the matching capability SHA below. The run exercises the Studio adapter recheck. The import dialog still needs a Host-backed caller for its original ticket, and a live UI state switch remains unverified.

```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"e6c88c998753be80f63bf0422bd01a0b1249c43554f2f280c4f2ce9a66ec9abd","invocation":"25fc7f6d-b4c4-4322-8957-f405844b47d3","attempt":"9af34708-d25e-4fb2-bf22-edb48d515220","claim":"90f69c6e-2fee-4097-83be-3c2ed660b0b4","commitSha":"7c540cb3da14fd546ea0d21bf6df39e3d16c44f9881de8f131764b3c7fe2a65d","ledgerSha":"7322d27a35df355bbdd63956dd02f91b6e0c261e00164cbdd8ef6796d8c99231","generation":16,"workspaceSha":"4963347f44e0a06a8e07a7f36d328dfc488a5f07fa706289a6758a929fb1f407","appliedManifestSha":"caf4ec3830f8b74cf278b5ab9eb1693b46aa2e19fb79aade9b941b80d2b98271","commitDocumentSha":"7c540cb3da14fd546ea0d21bf6df39e3d16c44f9881de8f131764b3c7fe2a65d","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — U2 · ToolProviders binding for a provisioned Local Host

`CSharpHlsProducerHost.BindLocalPublicationConsumer` translates the HB confirmed context into the Studio draft 1 expected context and supplies six owned raw documents to the trusted workspace adapter. It accepts a workspace loader and an owning consumer callback. Explicit `BridgeLocalPublicationV2=true` requires the existing pinned SDK build checks. The ordinary SDK-free build keeps its typed refusal. Release `dotnet build --no-restore` succeeded for both the ordinary ToolProviders build and the build with `BridgeLocalPublicationV2=true`, `BridgeCaptureAssembly` and `BridgeCaptureAssemblySha256`. Pinned SDK SHA-256 follows.

The provisioned callback is ready for an HB Host caller. This build did not invoke it from Hardware Import and did not update live capability evidence. Generation 16 remains the latest accepted live run.

SDK SHA-256: a2f8de80716fad893647699a69e0af8884413f271409de6fc7d1d1d42833a6b8

### 2026-12-23 — U2 · pinned Studio ToolProviders live acceptance, generation 17

The live Local Standard caller was built with `PinnedStudioLocalProvider` set to the Release ToolProviders DLL compiled with `BridgeLocalPublicationV2=true` and the matching pinned HardwareBridge capture SDK. Both builds used `--no-restore`. The caller ran with the existing Host authority and pinned Core producer, invoked `CSharpHlsProducerHost.BindLocalPublicationConsumer` after the original CAS and exited 0 after Studio accepted the held workspace. The six exact document hashes, outer manifest and published capability were recomputed from disk and matched the receipt and capability. The original source revisions are in the capability. Hardware Import UIv2 state switching still requires independent live evidence.

ToolProviders DLL SHA-256: 6e7f7d8887e4aacdd1f56812ade64ff43e102f9bfd99cb42b871c0315c582d10

```jsonl
{"status":"PinnedStudioLocalProviderAccepted","AttemptId":"fbf4ca82-d3ce-4df5-9be4-9bb337456c81"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"440d1b4ff89768cc6cf14e415108a680cabb62695f5ee7347cd08bc05fe9f5d8","invocation":"f6f5d9a6-6ace-43f9-9a4f-5e301bfd1d99","attempt":"fbf4ca82-d3ce-4df5-9be4-9bb337456c81","claim":"111ed238-2135-4df5-a39b-91acc7da7ec1","commitSha":"04d254479f39ac55a691329ea06aa553d917331d4a20efe44f61562ec5ed5b6f","ledgerSha":"c837e586c72c0ba77449440893c765012e0fdcc9850950bbfb09dc2c303f03c5","generation":17,"workspaceSha":"3a59652ff996a2e98d7f00164eef7c93c0571974bdc907339f31a1ffc5dca3a5","appliedManifestSha":"246cc3c4d1392d59371d63b68f21377959a6f198f6a53d34eb01b25fdcedac2b","commitDocumentSha":"04d254479f39ac55a691329ea06aa553d917331d4a20efe44f61562ec5ed5b6f","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"policy":"790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4","session":"739fabc8fb949479704364ec55bd20836e543d6bc5369f5b338a85d747264c21","execution":"820fe6873c6119b9d3994a498a7a7182119b609162ebf2605e78ae1bfb21e820","result":"ef427891b0f94ad4262c7142ef4c16ec6a9861dfc2c8d2a444c110dfdc2d23ec","manifest":"246cc3c4d1392d59371d63b68f21377959a6f198f6a53d34eb01b25fdcedac2b","commit":"04d254479f39ac55a691329ea06aa553d917331d4a20efe44f61562ec5ed5b6f"}
```

### 2026-12-23 — U2 · pinned Studio ToolProviders ExtendedLocal generation 18

The live caller pins the ToolProviders DLL by SHA-256 both before reference resolution and after copying it to the output directory. Release net11.0 `dotnet build --no-restore` with `PinnedStudioLocalProvider` and `PinnedStudioLocalProviderSha256` succeeded with two CA1416 warnings and zero errors. `dotnet LiveLocalPublicationCaller.dll` used the existing Host authority, the pinned Core producer and `CW_LIVE_EXTENDED_POLICY` set to the previously admitted ExtendedLocal policy. The original Local CAS delivered draft 1 through the pinned provider. The caller exited 0 and published the ExtendedLocal capability. Independent hashing matched each raw document, the outer manifest and the capability. Standard generation 17 still has its original capability SHA. This run covers the provider route for ExtendedLocal. Hardware Import UIv2 state switching remains unverified.

```jsonl
{"status":"PinnedStudioLocalProviderAccepted","AttemptId":"bd695b7f-a941-44f3-9833-9ef7b1123bd8"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"497de73d43a80217817e1f5d03e107a1c3ed6b57b8db84de2ce0fd2928e8743d","invocation":"9d7c9843-607f-4d3b-98c5-fb6b84a07805","attempt":"bd695b7f-a941-44f3-9833-9ef7b1123bd8","claim":"60dbda28-ecf1-4805-9ea7-817138603adb","commitSha":"9361cbf1d3ac98d8098d769d88189f5c4e856702ffa378451bba374ec735b9c2","ledgerSha":"b912254b208130c2a1dddf52129c0d84a988dcb416ed638959a8a82ec6493c9d","generation":18,"workspaceSha":"3c9b3b0bcec211a3e1db91135af5bd89268b46d23001984bfcd3c78b6b8e5eb3","appliedManifestSha":"d75f22287e10da58897d12054330ea3ac72453497c6ddbadcb083b0b07b81a23","commitDocumentSha":"9361cbf1d3ac98d8098d769d88189f5c4e856702ffa378451bba374ec735b9c2","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"policy":"ff5c67848dd9174526b49b58ea089f4d13de231bd6a256079f49322a1a0b8b8b","session":"a267e6ebf487dc530521aae8e231016afa8e23d29a6fdb9493b9a791b0a5a040","execution":"54333abf03713b27ab3d02155d57a37d6e98040a1aba158b19a50c6e3daa8ffd","result":"67143d522896fbd1e0f255d5c5f6ab766bfdebfa7566d61881da99f1a6e03151","manifest":"d75f22287e10da58897d12054330ea3ac72453497c6ddbadcb083b0b07b81a23","commit":"9361cbf1d3ac98d8098d769d88189f5c4e856702ffa378451bba374ec735b9c2"}
```

### 2026-12-23 — U2 · ToolProviders launches and consumes the Local Host, Standard generation 19

`CSharpHlsProducerHost.RunLocalPublicationAsync` now validates the runtime HB SDK against the deployment pin and calls `LocalProjectHost.RunForPublicationAsync` with the original claim, store authority, context, policy, producer provenance, authorization and consumer. The live caller used this entry and `BindLocalPublicationConsumer` in the same attempt. Both Release net11.0 builds used `--no-restore` with the matching HB SDK and ToolProviders pins. The caller exited 0 after one CAS and Studio draft 1 acceptance. Independent hashing matched six raw documents, the outer manifest and the capability. Hardware Import UIv2 still needs to call this entry with a Host-owned lease under its original UI ticket.

ToolProviders SHA-256 008de978b4e68a9778f304979068305c8838965ac1e1393e7993bc75de405305
HB SDK SHA-256 a2f8de80716fad893647699a69e0af8884413f271409de6fc7d1d1d42833a6b8

```jsonl
{"status":"PinnedStudioLocalProviderAccepted","AttemptId":"35ec294d-8704-48b9-83c7-cd7c594d3391"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"944220dca03524f3c61108358c6f62ddd59528a33164e2738ba2afa40619a04c","invocation":"434ac0e0-c9b3-4761-bbdf-e164a026ea91","attempt":"35ec294d-8704-48b9-83c7-cd7c594d3391","claim":"9d2c5a80-fbd2-4aa1-b56e-8a283992177c","commitSha":"bef21a54b622e0d34a4e1cd880b820dcc51dbef07a314096346a7133023e3977","ledgerSha":"0e0d42ea38fa2b92abd6db7b4a3da618fa6098e5e50b95921d8b1d6e62ad2f20","generation":19,"workspaceSha":"b5ea6834882e32b5272b75bccfa7d1ca9517b811e253b2192164bc2b1ec05a87","appliedManifestSha":"91bcfb89a5b1fe6374a63ffb86b1f0281ffcb4a9509958af9ee515b1d416a65a","commitDocumentSha":"bef21a54b622e0d34a4e1cd880b820dcc51dbef07a314096346a7133023e3977","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"policy":"790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4","session":"6643cdf685e07fa5bf622e1b047b72a616d5958d7f5c91b6b5b268c8a3942f88","execution":"8f45b7fd27a900350ee575e5889a8401f667658713dce9460b1ceeae4f07e6a5","result":"dc7396d659bc881307e1aac8a1b109585f2d7378c5a765b1d0021c74d382151a","manifest":"91bcfb89a5b1fe6374a63ffb86b1f0281ffcb4a9509958af9ee515b1d416a65a","commit":"bef21a54b622e0d34a4e1cd880b820dcc51dbef07a314096346a7133023e3977"}
```

### 2026-12-23 — U3 · pinned ToolProviders lost ACK and process restart

Standard through pinned ToolProviders accepted the workspace in Studio, lost the caller ACK and recovered the original receipt in process with zero repeated CAS operations. A separate restart run used `CW_LIVE_LOST_ACK=1` and `CW_LIVE_LOST_ACK_EXIT=1`, then reopened with `CW_LIVE_RECOVER_ONLY=1`. Its first attempt stopped during store admission with 42185884 bytes available and 44971442 bytes required. The successful retry used `CW_LIVE_COLLECT_BEFORE_ADMISSION=1` and the existing store quota. Release net11.0 `dotnet build --no-restore` with the pinned provider path and SHA-256 succeeded with two CA1416 warnings and zero errors. After the publishing process exited, the recovery process matched the original invocation, attempt, claim, publication generation 21, outer manifest, applied manifest and ledger SHA. The authenticated receipt reports a null authority generation for the machine-head route, separately from publication generation 21.

The Standard capability file retained the generation 19 SHA-256 `944220dca03524f3c61108358c6f62ddd59528a33164e2738ba2afa40619a04c`. Neither lost-ACK attempt emitted a replacement capability. This confirms lost ACK and restart for the ToolProviders route. UIv2 state switching has separate evidence requirements.

```jsonl
{"status":"LostAckRecovered","invocation":"2c0b412f-b95c-4cc8-89e5-0acfd70c6b5a","attempt":"dbd29e59-eda4-4159-bee9-047a6bfcdae4","claim":"cb37d8a2-2c23-4f67-ac15-3f9ca75cc07b","AppliedRunManifestSha256":"060f8d3c25106722a1301d68a8ff32fc7d67356a4ef59bc78b31c77b37a93b1f","WorkspaceManifestSha256":"207710c8fb029edbfa69d5e7c210fdaaf6c79af8a12346e53f7d7ad5190d14fa","LedgerSha256":"fafae70516fa64fcd4d3bf4be027e3f9912b2a874aa00226a970c11cbf0f162a","AuthorityGeneration":null,"casRepeats":0,"readerAcceptedBeforeAckLoss":true}
{"status":"LostAckPersisted","invocation":"38c2f76f-24a0-490b-8b3f-5e1bacc973f7","attempt":"550fca7c-1956-48d4-b7bc-79e65bfc0e17","claim":"d80f33dc-2e9b-4664-b82d-234192f0fde0","publicationGeneration":21,"readerAcceptedBeforeAckLoss":true}
{"status":"RestartRecovered","InvocationId":"38c2f76f-24a0-490b-8b3f-5e1bacc973f7","AttemptId":"550fca7c-1956-48d4-b7bc-79e65bfc0e17","ClaimId":"d80f33dc-2e9b-4664-b82d-234192f0fde0","publicationGeneration":21,"PredecessorManifestSha256":"207710c8fb029edbfa69d5e7c210fdaaf6c79af8a12346e53f7d7ad5190d14fa","AppliedRunManifestSha256":"88f652546726f3ed8f59c6a600d764940066ad030f068f78b5aa8683dd659bc3","WorkspaceManifestSha256":"3b49744b7d2ba556348253eae10da690a2871e5593e6a1f23f14e625689607f8","LedgerSha256":"764cdd18d82792086a6f2b2617152c4b1b42995d682ba50d2aecaeb5777fe433","AuthorityGeneration":null,"casRepeats":0}
```

### 2026-12-23 — U2 · typed consumer call at the workspace owner commit boundary

The Studio adapter owns the call to `IAcceptedPublicationConsumer.Accept` after the workspace owner invokes the supplied commit action. That action revalidates the original Host lease and deadline and consumes the claim once. This replaces the old workspace callback behavior where the owner had to call the consumer itself. Release caller build with `--no-restore` succeeded. ExtendedLocal resume generation 36 completed CAS and draft 1 acceptance and published the recorded capability. This exercises the live caller as workspace owner. The Hardware Import UIv2 state transition remains open.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```json
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"eedc5b3ec4d59f719554847dae365ed5f290e770563a57dcacad518e6400ef98","invocation":"3dca399c-b39f-4a6f-82df-4b4fba944e89","attempt":"a9743769-72e2-44b1-a356-340846410385","claim":"472757c9-4c88-435e-95b7-f689db5ae2a8","commitSha":"55ca9b56b677dccd51b0817dbe25f64f32c6d5ae2c99d816fb40c6b4686c9f1c","ledgerSha":"36e62a47eefaad5ad699d1d76d61a6dca70848dbdaeddba79dcda7aa2ec4a318","generation":36,"workspaceSha":"a84ae1044af90b9fd44b15bc5e4fd38eafa74a0e7c8d40a7fd65876907e47fdd","appliedManifestSha":"a7f16921f28922e989e61f07ddc497c4c99f85057483fea6554e912f52125966","commitDocumentSha":"55ca9b56b677dccd51b0817dbe25f64f32c6d5ae2c99d816fb40c6b4686c9f1c","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — U2 · bind the workspace commit action to callback lifetime

Studio closes the commit action under a gate when the workspace callback ends, including failure or cancellation. A deferred action after the callback returns is refused as DeliveryUnavailable. An in-progress synchronous acceptance completes before the adapter drops the held workspace. Release build with `--no-restore` succeeded. ExtendedLocal live caller generation 37 completed CAS and draft 1 acceptance and published the matching capability. A direct late-action refusal and the UIv2 Hardware Import state switch remain unverified.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```json
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"e3c32cba36d1c92436e95e9011f2fe3f44d3501d705669cae5bb232011249a47","invocation":"c33eb6f4-830c-4f8e-aeb6-db40da3e25df","attempt":"21c3dc58-86f3-47c4-95e8-26fd21c39e0a","claim":"ab0c12ff-2aab-430e-938d-ef1dc0d1dbf3","commitSha":"e4fb00e29241cf13918501e0199cd3dd8f15184da3368f7bc4a61c217a6ed654","ledgerSha":"e1d9c055748244cf211a36b35b9b08917ab9be428155f20d91438645894de5b5","generation":37,"workspaceSha":"961f53df648eb782a20269a893309c192685c7403c630f75947fcb83a0e2541b","appliedManifestSha":"689c044b43a7bdca7601da4eedf0b300423e9e04a3b8ff6a18c84049294341a5","commitDocumentSha":"e4fb00e29241cf13918501e0199cd3dd8f15184da3368f7bc4a61c217a6ed654","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — U2/U3 · deferred workspace action refused after delivery closure

Release caller built with `--no-restore` and ran ExtendedLocal resume with `CW_LIVE_DEFER_WORKSPACE_COMMIT=1`. The workspace callback returned without consuming its claim. The adapter refused that result as ConsumerRejected. When the live caller invoked the saved action after the adapter returned, it received DeliveryUnavailable and the typed consumer was never invoked. The Host reconciled the original durable generation 38 from its recovery pin with zero additional CAS operations. The ExtendedLocal capability retained generation 37 SHA-256 `e3c32cba36d1c92436e95e9011f2fe3f44d3501d705669cae5bb232011249a47`. Hardware Import UIv2 state switching remains open.

```json
{"status":"DeferredCommitRefusedAndRecovered","invocation":"a52abfc8-9c86-46e8-9179-3d33266d4e74","attempt":"d118e496-f47d-43ac-86aa-41edc02e3c5b","claim":"389a3323-2746-4a45-a911-1012f0f0ff67","AppliedRunManifestSha256":"29e3e685c7a378f3beaf8136dddfc1a4b53400b9a53eef86e3e9761a510c2bc4","WorkspaceManifestSha256":"f87662f56855ce4642f4129db09353784cb85c256fafc14bc7a0208f3f239288","LedgerSha256":"0a5723b02ba51fe1142957da15afd4739b80379803136716bb9bfe64655f2cbf","AuthorityGeneration":null,"publicationGeneration":38,"casRepeats":0,"readerAcceptedBeforeAckLoss":false}
```

### 2026-12-23 — U2 · bind provisioned Local Host delivery to the Hardware Import ticket

UIv2 `Program.RunWithLocalHost` accepts a trusted deployment callback. Hardware Import can request the supplied route for an explicitly approved Engineering Standard or ExtendedLocal .csproj. The root dispatches the held workspace and accepted reader model onto the UI owner, checks requested mode and profile and uses the original producer ticket and accepted revision in `DeliverAsync`. The workspace commit guard invokes the adapter action before publishing the replacement. The ordinary startup still uses the typed unavailable route when no deployment supplies a Host.

`dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release --no-restore -p:Platform=x64` completed with 161 warnings and zero errors. Studio local changes are in Program, StudioRoot and HardwareSourceExportDialog. Provisioning a concrete Host callback at deployment startup and observing a live UI state switch remain open. The generation 38 deferred delivery recovery is separate and emitted no new capability.

Studio base HEAD 20809bc076316031a2e62d33b45d60d09edd3718

### 2026-12-23 — U2 · commit typed Local policy with the UIv2 workspace

`AcceptedWorkspaceState.TryAccept` binds the immutable `StudioAppliedRunV2` result to the loader-admitted outer manifest and commits it with the workspace, bindings and document revision. Root selection and ordinary document or binding updates preserve the value for the same accepted publication. The status bar uses the typed Local mode, profile and authority while that admission is current. The UIv2 Release x64 build with `--no-restore` succeeded with 161 warnings and zero errors. Local changes are in AcceptedWorkspaceState and StudioRoot. Deployment provisioning and a live Hardware Import state switch remain unverified.

Studio base HEAD 20809bc076316031a2e62d33b45d60d09edd3718

### 2026-12-23 — U2 · provision the actual Local Host caller in the UIv2 build

The live caller now exposes an awaitable Local operation with the owning workspace callback and cancellation token. It checks the selected project, Engineering mode and provisioned policy, and runs its existing HB publication route. UIv2 startup binds that route when built with `LocalImportHostAssembly` and `LocalImportHostAssemblySha256`. The specific provisioned project is still the existing emu8080.Core capture. Release net11.0 caller and Release x64 UIv2 builds used `--no-restore` and succeeded. UIv2 output matched the caller assembly, HB SDK and the four CscLaunchProbe distribution files by raw SHA-256. The ordinary startup without the build pin retains its previous route. The provisioned executable is built. A live Hardware Import state switch remains unverified.

Studio base HEAD 20809bc076316031a2e62d33b45d60d09edd3718
Caller SHA-256 719195ea75a1eafdb128999433267dd524762fc548c02a426fa1d511013254a8

### 2026-12-23 — U2 · live Hardware Import reached the Local Host

The provisioned UIv2 Release x64 executable opened the checked emu8080.Core project through Hardware Import. Engineering and ExtendedLocal were selected and the Local run explicitly approved. HB launched attempt `34c7454e-4197-4770-ab96-13717847ac0f`. The UI displayed “Local diagnostic reader refused the capture or left descendants running.” No scalar result, CAS receipt or UI workspace was produced, and the published ExtendedLocal capability still matched generation 37. The exact diagnostic reader also needs identification from the next run. HB now gives diagnostic readers explicit output pipes and reports the assembly name and exit code. The Release caller/HB build with `--no-restore` succeeded. The rebuilt HB must be provisioned into UIv2 for a new live attempt.

### 2026-12-23 — U2 · UIv2 diagnostic process exits successfully before its job reports empty

The provisioned UIv2 Release x64 build with `--no-restore` succeeded and its HB/caller digests and probe files matched the source deployment. A fresh Hardware Import of emu8080.Core with Engineering ExtendedLocal entered live Host attempt `0e8401e7-89c9-4568-9fa8-2bf9f6de5763`. The UI reported that CircuitWeave.Cli.dll exited 0 but the diagnostic job was still nonempty. No publication or UI admission occurred and the ExtendedLocal capability stayed at generation 37. HB now distinguishes nonzero reader exit from a nonempty job and allows up to 500 ms for job accounting to settle with the live cancellation token. Acceptance still requires an empty job and a live scope. The HB/caller Release build with `--no-restore` succeeded. The new drain behavior needs another provisioned UIv2 attempt.

### 2026-12-23 — U2 · package the trace reader dependency closure for UIv2

The live Engineering ExtendedLocal import `e606cbcd-ae66-4e7a-a254-9677d6364fab` passed the earlier diagnostic job boundary and completed MSBuild with zero errors. UIv2 then reported `CscLaunchProbe.dll` exit -532462766. Replaying the same trace projection with the packaged assembly identified FileNotFoundException for Microsoft.Diagnostics.Tracing.TraceEvent 3.0.2. The provisioned UIv2 project now copies TraceEvent, FastSerialization and Dia2Lib from the caller release directory. HB also launches diagnostic readers with CreateNoWindow and retains up to 8192 stderr bytes in the attempt-private capture on reader failure after job drain. Release caller and provisioned UIv2 x64 builds with `--no-restore` succeeded. The three copied binary hashes matched the caller directory. Trace projection from the rebuilt UIv2 output succeeded on the original failed attempt trace, producing SHA-256 `4cc6d4ec8edeec93de77b44360dcd0e8021b79b2ca4d0ab0dbf0e4ebd15295e8`. The failed live attempt produced no CAS or Workspace switch and kept ExtendedLocal capability generation 37. The rebuilt deployment is in CW-S2/uiv2-reader-closure and still needs a full live import.

### 2026-12-23 — U2 · align UI manifest comparison with loader digest format

The provisioned UIv2 Hardware Import for Engineering ExtendedLocal reached the Studio workspace-owner callback for attempt `01b4016b-87c3-48d2-aaeb-aa5c0430cd8d`. The held workspace was loaded and the adapter reported ConsumerRejected while the UI still showed No publication. No successor capability was emitted. Source inspection established that StudioWorkspaceLoader computes uppercase SHA-256 text while the Host draft supplies lowercase. The trusted workspace guard, accepted state binding and same-project predecessor guard now compare manifest SHA text with OrdinalIgnoreCase, matching Integration admission. Release x64 with the pinned caller build arguments and `--no-restore` succeeded in CW-S2/uiv2-manifest-case. The full UI switch with the corrected build is unverified.

```json
{"status":"StudioWorkspaceInspected","attempt":"01b4016b-87c3-48d2-aaeb-aa5c0430cd8d","workspaceSha":"470f482b51d72e4d3812c8ef122e4c371575fa457590770a5d8befdadd979dfd"}
```

### 2026-12-23 — U2 · Hardware Import switched the active UIv2 workspace on Local generation 40

The provisioned UIv2 Release x64 build in CW-S2/uiv2-manifest-case was built with `dotnet build -c Release --no-restore -p:Platform=x64` and the caller path and SHA via `LocalImportHostAssembly` and `LocalImportHostAssemblySha256`. The app ran with the existing Local authority and pinned Core producer, `CW_LOCAL_RESUME_SCALAR=1`, the pinned ExtendedLocal policy and `CW_LIVE_COLLECT_BEFORE_ADMISSION=1`. Hardware Import selected emu8080.Core, Engineering, Extended Local and explicitly invoked Run. The original Host attempt used ResumedScalarBir and committed generation 40. Studio accepted the six draft 1 documents through the UI workspace callback under the original import ticket. The actual UI changed from No publication to the scalar candidate HWIR view and showed Engineering · ExtendedLocal · Local. The capability was published after acknowledgement with WriterReady and Integrated. All six raw document hashes, outer manifest and capability matched on disk. This confirms the live UIv2 switch for this provisioned deployment and profile. R2 renewable store lease and other remaining RepairPlan work are separate.

HEADs 079091004f375b80b7d15a2d4b3c190b6eadd8a7 / a39fcba45e50d20d861ff0785a2cab7b81e8f02b / 20809bc076316031a2e62d33b45d60d09edd3718

```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"e1d8b81731f083a12361b0dae739471cc9652ce4d8334d4e61e223bac7dbf7ea","invocation":"761abe75-af9b-4a7a-a1c6-1b9230ea9d44","attempt":"9096a4af-85c3-473a-8a03-ac023e293a96","claim":"8db0bb63-f898-4a62-aba1-295f83a3c2cb","commitSha":"866971d4955d6f93a1a8b782f091a7063abe80dd56b91e235dc97e35c2efa99d","ledgerSha":"0f8824f09fa374440b65df5ed8d629bdf19e3784fb4b9aad74da6ccb28c93ce0","generation":40,"workspaceSha":"86e8e9f1e78690fb1973c951ebe80da103b1330384110fb06ccdf08da103edd4","appliedManifestSha":"7da66d51857b008b7b8c0266d08d637dd3331a5473613aa7bff431080bdf1c9d","commitDocumentSha":"866971d4955d6f93a1a8b782f091a7063abe80dd56b91e235dc97e35c2efa99d","commitLength":427,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"policy":"ff5c67848dd9174526b49b58ea089f4d13de231bd6a256079f49322a1a0b8b8b","session":"a5615b9958b192a4d6480c639d54e0f9119cb61f33ed45f7b7a08e1448571daa","execution":"10aef15358157294739790e31a446fd9ca482120a49d3adcbfb304c86bd2f4de","result":"2e92c5f8d6ae78733dfac1a880f405805b6104a7c76a4564e8a0a651a5df961c","manifest":"7da66d51857b008b7b8c0266d08d637dd3331a5473613aa7bff431080bdf1c9d","commit":"866971d4955d6f93a1a8b782f091a7063abe80dd56b91e235dc97e35c2efa99d"}
```

### 2026-12-23 — U3 · cancellation after CAS recovered without replay

A fresh Local live caller used `CW_LIVE_CANCEL_AFTER_CAS=1`. The Host canceled after the authority CAS and before reader acknowledgement. Recovery returned the original publication with no second CAS and no capability replacement.

```json
{"status":"CancelledAfterCasRecovered","invocation":"f95a6445-ae98-4dbb-bd1d-9ee1f9ad9199","attempt":"4c70ba9d-ebc5-40d6-8068-b39524398212","claim":"a32bdf04-37f0-417c-9634-dd760ecf5f45","AppliedRunManifestSha256":"b7b919267b7620409b9084d882aba57ddddfc5108b24605c39c9761c20083236","WorkspaceManifestSha256":"62f70bc1079637a5ac71ba00c20bcae80f8ad02757b9ec169b808783d7945722","LedgerSha256":"d302231e93d08f5df0e81898b5d4b29c0e41861f0cfe7580ae04547db8340e39","publicationGeneration":1,"casRepeats":0,"readerAcceptedBeforeAckLoss":false}
```

This closes the cancellation-after-CAS recovery slice. No `Integrated` capability was emitted by the fault run, and the prior capability remained protected.

### 2026-12-23 — open-gate reconciliation after live evidence

The historical entries that say renewable lease, UIv2 switch or cancellation-after-CAS remain open are superseded by later live records in this file and `05-workspace.md`. Current remaining gates are negative resumed-output pin evidence, remote authority, Native/Race, selective dependent-stage rebuild, retained-stage/v1 delivery and independent QualificationTrustPlan evidence.
