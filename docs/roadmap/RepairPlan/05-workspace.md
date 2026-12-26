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

## Актуальность и оставшаяся работа

Действующая очередь и межпроектные зависимости: [CURRENT.md](CURRENT.md). Верхние разделы этого документа сохраняют acceptance contract; формулировки исходного предложения не означают, что перечисленная реализация всё ещё отсутствует. Статус устанавливается по CURRENT и свежим handoff.

Полная прежняя хронология, исходные ID/заголовки, точные pins и runtime evidence сохранены в [архиве](../archive/RepairPlan-refresh-20261224/RepairPlan/05-workspace.md) и [индексе](../archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md). Исторические результаты действуют только для своих входов; не переносятся на новый runtime.

### 2026-12-25 · studio-local-claim-composition-20261225-01 v1 · pre-change

Owner Studio ToolProviders, editor review. Studio HEAD 1b1b075efc9cd47fdb8cc1d21a917f5fea08dd52, Core f6135c1948c24f0b5303e5c3e34f0b6ec7a976ed, HB 37dea556c717784a505d071c0334b58d8eb9e88d. Target External/CSharpHlsProducerHost.LocalPublication.cs clean at registration. Concurrent Studio Integration editorconfig reader/materializer and sample documentation changes retained.

Add a claim-bound composition entry point using the existing RunLocalPublicationAsync and BindLocalPublicationConsumer(claimId, ...) with deployment-supplied retain, authorize, workspace loader, consumer and UI commit callbacks. Preserve original claim, typed refusals, existing X2 selection approval and retention callbacks. No wire, bounds, authority or publication pipeline changes. Deployment-owned policy/provenance pins, claim, approval and staged workspace remain required. Production runtime and CAS remain NotRun until a trusted deployment supplies them.

Source ready. RunClaimBoundLocalPublicationAsync binds the original claim once and forwards all callbacks to the existing Local route. Source SHA-256 B894086CD38B0025D6968869857CE38BCFD5C25A860E5BA0E2D955770786874D. git diff --check passed. ToolProviders graph has eight production projects with local assets. Build and runtime remain pending.

Studio HEAD after external commit 1698e92b8ce92a1183b4e3cf277bc8620a0dfe41. The new entry point is guarded by STUDIO_BRIDGE_LOCAL_PUBLICATION_V2. Build NotRun because the enabled graph requires an independently approved HardwareBridge SDK assembly and SHA-256. A locally computed hash cannot establish that approval. Runtime, authorization, CAS and reconciliation remain NotRun. The deployment must provide the approved SDK and pin, original claim, policy and producer provenance pins, live authorization and retention callbacks, staged workspace and UI consumer. Roll back by omitting the opt-in flag and retaining the ordinary Local route. Reject changed claim or pins through the existing typed refusals.

Read-only caller clarification at Studio HEAD 1698e92b8ce92a1183b4e3cf277bc8620a0dfe41. tools/LiveLocalPublicationCaller/Program.cs:599 already calls RunLocalPublicationAsync under PINNED_STUDIO_LOCAL_PROVIDER. Its Consume callback creates BindLocalPublicationConsumer(claim, ...) at line 502 and reuses the resulting delegate for duplicate delivery checks. The new RunClaimBoundLocalPublicationAsync is currently unreferenced by that caller. Existing callback wiring remains active. Adopting the new entry point requires a coordinated caller change that preserves workspace ownership, retained X2 evidence, typed refusals and acknowledgement handling. No caller change or runtime verification was made in this entry.

### 2026-12-25 · studio-local-caller-relocation-20261225-01 v1 · pre-change

Owner Studio tools/LiveLocalPublicationCaller/Program.cs, editor review. Studio HEAD 1698e92b8ce92a1183b4e3cf277bc8620a0dfe41, Core HEAD c32cf27e0be5df39c731176526775daa924044d2. Caller clean at registration. Existing unrelated HB and Core work retained.

Update the provisioned context path and default output parent to the relocated samples/Actual8080/CW-Local8080 directory. Keep CW_LIVE_OUTPUT_PARENT override, the original context bytes and SHA calculation, existing project selection and Host callbacks. Refuse missing context before authority creation. Direct caller RunLocalPublicationAsync and its existing claim-bound consumer remain unchanged. No wire or authority change. Runtime requires the independently pinned producer, policy, context and live Host inputs. Roll back the two paths only if the original location is provisioned again.

Source ready. Program.cs SHA-256 B7EC1E8E967348D95034BC204232914A1B580F4E2F4E28C07CEF1E793E1F3C37. Relocated context SHA-256 8D5F83CD773564C64239CF0F9213142BFAABF1CE4BEBABF39C8B0C7C7B2FBC65 is a local readback. The original bytes were left unchanged. git diff --check passed. Caller and Studio Integration/Contracts/Model/Traces assets exist. HB CSharpCapture default obj/project.assets.json is absent. Build NotRun pending the approved graph assets and pinned provider configuration. Runtime and CAS NotRun.

### 2026-12-25 · studio-u3-claim-lifetime-20261225-01 v1 · pre-change

Owner Studio tools/LiveLocalPublicationCaller/Program.cs, editor review. Studio HEAD 1698e92b8ce92a1183b4e3cf277bc8620a0dfe41, Core HEAD 49486cb19de3f6bef5b3d384505da91d0b384ddf. Preserve the uncommitted context/output relocation in Program.cs and unrelated concurrent work.

Bind the existing claim-bound Studio consumer once per RunAsync for the pinned provider route. Guard concurrent or reentrant delivery, check the loaded session against the confirmed claim and manifest, and retain existing deferred commit, duplicate refusal, X2 evidence and lost ACK handling. Direct caller remains RunLocalPublicationAsync. No wire or authority change. Missing independently pinned deployment inputs prevent runtime and CAS evidence. Roll back the binding change if the existing callback lifetime cannot be preserved.

Source ready. The pinned provider binds one consumer for the RunAsync claim. The loader checks claim and workspace manifest identity. Consume rejects concurrent entry with the existing DuplicateClaim refusal and releases its guard in finally. Existing duplicate, deferred commit and ACK handling remain in ConsumeCore. Program.cs SHA-256 B71A63ABF0658123A623DA7925840EA6E55A220E081D0CD55CE81833E0150BD9. git diff --check passed. Build, runtime and CAS NotRun.

### 2026-12-25 · studio-u3-reentrant-delivery-20261225-01 v1 · pre-change

Owner Studio ToolProviders, editor review. Studio HEAD 1698e92b8ce92a1183b4e3cf277bc8620a0dfe41, Core HEAD 49486cb19de3f6bef5b3d384505da91d0b384ddf. ToolProviders target clean. Preserve the uncommitted caller claim lifetime and relocation changes.

BindLocalPublicationConsumer holds its semaphore through workspace loading and consumer callbacks. Reentry can await the same semaphore indefinitely. Use a zero-timeout acquisition with the original cancellation token and the existing typed DuplicateClaim refusal when busy. Release only an acquired gate. Preserve first host context, live revalidation and the adapter's single claim outcome. Build and runtime remain NotRun without the approved SDK and deployment pins. Roll back only with a caller contract that prevents reentry.

Source ready. The claim-bound overload checks cancellation and uses WaitAsync(0, token). A busy gate throws StudioTrustedPublicationAdapter.RefusedException with DuplicateClaim before entering the try/finally. Successful acquisition retains the existing release and single outcome handling. Source SHA-256 411C504E4868FD5B009FE87FAAFCEF3D55038F295ECDE82205834DBE5FFC1EA5. git diff --check passed. Build, runtime and CAS NotRun.

### 2026-12-25 · u3-delivery-lifetime-20261225-01 v1 · pre-change

Owner HB CSharpCapture/LocalPublicationScope.cs. HB HEAD cac5c4c68cf426b48ae632655fd2913c24eb97f3; local SourceSnapshot renewal changes owned separately. Core HEAD c32cf27e0be5df39c731176526775daa924044d2 plus SEM/docs local work. No wire, bounds, authority or caller changes. Direct caller DeliverConfirmedCommitAsync -> DeliverOnceAsync -> Host PublicationConsumer. Await the consumer only until the original linked Host/caller lifetime expires; revalidation and the cached single delivery outcome remain mandatory. Cancellation cannot forcibly stop arbitrary consumer code: a late callback must still pass the original revalidation and must not be reported as delivered. Missing inputs: independently approved producer, actor and live publication; runtime and same-attempt CAS remain NotRun. Roll back with the previous matching Host assembly if cancellation semantics are incompatible.

### u3-delivery-lifetime-20261225-01 v1 · BuildConfirmed

`DeliverOnceAsync` bounds the await of the returned consumer task with the linked Host/caller token. The cached single outcome and revalidation remain in place. This does not preempt synchronous consumer work before it returns a task, a blocking cancellation callback, or arbitrary work continuing after cancellation; such work has no authority to bypass the original revalidation. No same-attempt delivery, expiry or CAS was executed. HB Release `--no-restore` SDK 11.0.101 exited 0 with 0 warnings on an incremental build; [inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/u3-delivery-lifetime-20261225/inventory.json>) pins source, assets and DLL. A non-incremental compile of adjacent code previously reported five CA1416 warnings. Rollback and missing independent inputs are as above.

### u3-consumer-quiescence-20261225-01 v1 · pre-change

Owner HB CSharpCapture/LocalPublicationScope.cs. HB HEAD c91aed8d2610457c394840b5e2dea79e6973829a; SourceSnapshot local readback work belongs to another editor. Core HEAD 250a293dc7be20419360eb50af10869794cab434 with documentation and parallel SEM/A1 work. Direct caller DeliverConfirmedCommitAsync -> DeliverOnceAsync -> deployment-owned PublicationConsumer. Supersede u3-delivery-lifetime-20261225-01: WaitAsync can detach a noncooperative consumer while lease cleanup runs, violating quiescence. Await the original consumer to completion under linked cancellation and retain cached single outcome, original revalidation and no second CAS. A noncooperative synchronous or asynchronous consumer can delay completion; no bounded termination claim. No wire or authority change. Missing external actor/approved producer and live attempt mean runtime remains NotRun. Roll back only with a contract that proves detached work cannot perform side effects after Host revocation.

### u3-consumer-quiescence-20261225-01 v1 · BuildConfirmed

HB `dotnet build CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release --no-restore -o C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\u3-callback-quiescence-20261225\hb --nologo`, SDK 11.0.101, exit 0, 0 errors, 5 CA1416 warnings. [Inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/u3-callback-quiescence-20261225/inventory.json>) pins both callback sources, readback source, assets and DLL. This supersedes the earlier bounded-task-wait statement: a callback that ignores cancellation can hold the scope indefinitely. Runtime, same-attempt delivery, expiry and recovery remain NotRun. Studio committed-but-ACK-lost handling still requires an independently observable single outcome at the existing commit boundary.

### u3-ui-commit-cancellation-20261225-01 v1 · pre-change

Owner Studio UIv2: Application/StudioRoot.cs and Import/HardwareSourceExportDialog.cs. Studio HEAD 36bd3b9e54bd5a98952a2ed5aa2ca1ad3244fabe; these files clean at registration. Direct caller Local Host delivery -> DispatchAsync -> trusted.ValidateCommit -> PublishAccepted. Preserve a completed Local dispatch result after cancellation and perform ticket/cancellation check immediately before the single-use commit validation; keep non-Local dispatch behavior. No wire or authority change. Runtime and same-attempt UI acceptance remain NotRun; approved deployment inputs absent. Roll back both call-site and dispatcher changes together if the ownership contract changes.

### u3-ui-commit-cancellation-20261225-01 v1 · source outcome

StudioRoot checks the live ticket immediately before trusted single-use commit and avoids a second cancellation refusal between successful validation and publication. Local delivery opts into preserving a successfully completed dispatcher callback result; other callers retain existing cancellation behavior. Source pins: StudioRoot.cs length 269343 SHA-256 86991AC7C3B1268B5863F7D25260FB7F8EB83207B9990935BF03CAF5912AC18B; HardwareSourceExportDialog.cs length 291937 SHA-256 0E61E7906A93FFD155ECAE859DF0318D6C1F201D7A43CD16C4989CF6ED22F5F2. `git diff --check` passed. Build NotRun: the UIv2 graph and pinned LocalImportHostAssembly were not independently established for this configuration; runtime, accepted publication, lost ACK and recovery NotRun. This change does not establish an independently observable UI commit receipt; a PublishAccepted failure or lost acknowledgement remains unresolved.

### u3-ui-commit-cancellation-20261225-01 v1 · ordinary UIv2 build

Studio HEAD 36bd3b9e54bd5a98952a2ed5aa2ca1ad3244fabe plus registered source deltas. SDK 11.0.101: `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release --no-restore -p:Platform=x64 -r win-x64 --nologo` exited 0, 0 errors, 169 warnings. Evaluated restore graph contained 14 production projects, all assets present, no excluded project reference. LocalImportHostAssembly was unset: this is an ordinary UIv2 build and does not establish a provisioned Local Host attempt. Assets length 313571 SHA-256 60AD4CA8E6552EEEBDE8F38A635EEBF92990F6D50C07D5F5513B6E513F754494; UIv2 DLL length 3354624 SHA-256 CD9E44C22D49934DA866CC609D28AE8D09889D6C7AFF40CFEAB6A28338DC18DD; raw build log `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\u3-uiv2-ordinary-build.log` length 187259 SHA-256 0C00CF519713E22EB14ED00B102A3AA818C3FDEEC87FFA018608B76DDDEE6E55. Runtime, approved host build, lost-ACK reconciliation and UI acceptance remain NotRun. Independent source review confirmed Local precommit ordering and unchanged non-Local dispatch cancellation behavior, not runtime equivalence.

### u3-ui-commit-observation-20261225-01 v1 · pre-change

Studio UIv2 owner: Application/StudioRoot.cs, HEAD 36bd3b9e54bd5a98952a2ed5aa2ca1ad3244fabe plus existing Local cancellation delta. Direct path: trusted ValidateCommit -> PublishAccepted -> outer cancellation/exception handlers. The previous `committed = true` preceded PublishAccepted, so an exception before assignment of `_acceptedWorkspace` could be reported as UI acceptance. Set committed from reference equality with the intended accepted state in a finally around publication, distinguishing pre-assignment failure from ancillary post-assignment failure. No wire or authority change. Runtime and same-attempt UI acceptance remain NotRun; rollback with previous UIv2 assembly if publication ownership changes.

### u3-ui-commit-observation-20261225-01 v1 · ordinary build

The UI reports `committed` only when its current accepted workspace is the intended state, including if ancillary presentation throws after assignment. This does not independently prove durable Host publication or resolve lost ACK. Studio UIv2 Release SDK 11.0.101, `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release --no-restore -p:Platform=x64 -r win-x64 --nologo`, exit 0, 0 errors, 169 warnings; LocalImportHostAssembly unset. StudioRoot.cs length 269412 SHA-256 9E1EB24FB74D24C48623EF8558346B3F1543F2CD7C5975BDB084DCFC26B7A587; UIv2 DLL length 3354624 SHA-256 0CF9614C1D4896DE448249543E8E62F7D4EE5D0CEB90B8696B94BB8D48130B19; build log `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\u3-ui-commit-observation-build.log` length 187259 SHA-256 4A07731D926D1A09455387E292C3B2D7FDEF816A90285A4BDDC218E017706803. Provisioned Host build, runtime, CAS, delivery and reconciliation NotRun.

### 2026-12-25 · studio-lost-ack-callback-outcome-20261225-01 v1 · pre-change

Owner Studio tools/LiveLocalPublicationCaller/Program.cs. Studio HEAD d39f0c647271cbb77cefeef142a0584d2fc30251, Core 364aeae34c6ac2ba55509861e739def6c33d70fa, HB 1086a7eeec2be5c9edad1f8be0ebbe54bb76236e. Caller clean at registration. Existing UI commit observation remains in StudioRoot and uncommitted state is preserved.

Record a bounded completed-UI-callback outcome in the caller's lost-ACK reconciliation evidence only after the existing delivery callback returns successfully and its immutable StudioAppliedRunV2 binding matches the original Host invocation, attempt, claim, document manifest and workspace manifest. The reader consumer callback alone is insufficient because it executes before UI publication. Recovery must continue reconciling the original CAS receipt once and must never redeliver the UI callback. Persist the callback outcome with the original recovery pin so restart can report only the previously observed completion. Roll back the evidence fields if matching or completion checks are not reproducible.

Source ready. The caller emits separate CAS-confirmed and reader acceptance diagnostic fields. In-process callback completion is recorded only after the dispatcher callback returns successfully and invocation, attempt, claim, manifest and workspace manifest equal the original Host expected context. On restart, the local recovery sidecar is mutable and unauthenticated. Its recorded UI callback value is labeled UntrustedLocalRecoverySidecar and remains diagnostic only. Matching the recovery proposal checks consistency but does not authenticate the recorded UI outcome or establish Studio acceptance after restart. Recovery reconciles the original CAS once and does not invoke the consumer again. A present readerAcceptanceObservedDiagnostic must be a JSON boolean or recovery refuses it. Caller Program.cs SHA-256 E70EF84AF67360EE18CDA80D2233C164578895F25FF5C7297EAC29050D9700DF. git diff --check passed. Build and runtime remain NotRun.

### studio-host-durable-ui-ack-20261225-01 v1 · Proposed

Status Proposed. This contract does not activate a reader or writer and does not change applied-run/v2. The proposed immutable receipt identifier is cwstudio.local-ui-commit-ack/v1, subject to sequential Core/HB and Studio Integration review.

Review pins are Core HEAD 364aeae34c6ac2ba55509861e739def6c33d70fa, Studio HEAD d39f0c647271cbb77cefeef142a0584d2fc30251, and HB HEAD 1086a7eeec2be5c9edad1f8be0ebbe54bb76236e. The Studio caller has a local implementation delta for untrusted lost-ACK diagnostics. This Proposed record does not own or replace that caller change.

The owners and direct path are:

- HB CSharpCapture/LocalPublicationScope.cs owns the Host lifecycle and durable outcome path through CommitAndDeliverAuthorizedPublicationAsync, DeliverConfirmedCommitAsync, and ReconcileAndDeliverAuthorizedPublicationAsync.
- src/CircuitWeave.Studio.Integration/StudioTrustedPublicationAdapter.cs owns admitted reader delivery.
- src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs owns the UI commit transition that assigns the intended AcceptedWorkspaceState.
- tools/LiveLocalPublicationCaller/Program.cs owns deployment caller and recovery orchestration through the existing Local publication route and ConfirmedLocalPublication recovery.

The existing Host consumer is PublicationConsumer, returning only Task. StudioAppliedRunV2 is a reader projection; the claim-bound adapter's accepted-claim state is in-process. The current Host caches a single in-process delivery task. The caller's persisted lost-ACK sidecar is mutable and unauthenticated. It remains diagnostic and cannot establish a trusted post-restart UI outcome.

The proposed receipt is Host-owned and created only after the UI commit owner confirms that the intended accepted state became current. Reader acceptance, callback return, UI commit observation, and Local CAS confirmation remain distinct outcomes. The receipt grants no compile, verification, publication, policy, or CAS authority.

The minimum origin and pin set includes:

- InvocationId, AttemptId, ClaimId, LeaseId, original DeadlineUtc, request SHA-256, capture SHA-256, and semantic snapshot SHA-256.
- Policy SHA-256, producer image and source snapshot SHA-256, runtime inventory SHA-256, compilation SHA-256, isolation receipt SHA-256, and design set SHA-256.
- Exact expected document SHA-256 pins for policy, session, execution, result, applied-run manifest, and commit, plus the outer workspace manifest SHA-256.
- Predecessor manifest SHA-256, admitted authority revision and ledger SHA-256, committed generation, authority scope, and the original CAS receipt identity.
- The applied selection and all request pins already carried by the original StudioAppliedRunV2ExpectedContext.

The Host must construct expected values from its original in-process admission and confirmed receipt. It must compare the returned outcome byte-for-byte or by the contract's exact typed fields before persistence. A value asserted only by Studio or loaded from the recovery sidecar is not an independent Host observation.

The proposed lifecycle has six steps:

1. Complete exactly one existing Local CAS. Retain the original receipt, lease, claim, manifest and authority revision.
2. Deliver the existing six documents with independent ExpectedContext. Studio validates their pins and checks the live Host lease immediately before UI commit.
3. At the UI state assignment boundary, Studio reports a typed UiCommitObserved result for that exact loaded workspace and publication. A reader callback before this boundary does not count.
4. The Host compares the typed result against the original context and receipt, then writes one immutable, authenticated Host-owned acknowledgment under claim serialization. Receipt persistence must be atomic for that receipt and fsynced before the Host reports durable delivery. It must not advance generation or create another CAS.
5. Cache that receipt as the claim's one delivery outcome. A repeat with identical origin pins reads the same outcome. A changed pin or different outcome is refused.
6. After restart, recovery validates the receipt authentication and all original pins before reporting UiCommitObserved. It reconciles only the original CAS receipt and never replays the UI callback. If no valid durable receipt exists, report UICommitOutcomeUnknown while preserving the original CAS result.

Failure handling covers the following cases:

- Expiry, lease revocation, altered stage, or pin mismatch before UI assignment produces no UI-commit acknowledgment. Preserve the typed refusal and original CAS state.
- Reader acceptance without the UI assignment produces ReaderAccepted at most. It cannot be upgraded to UiCommitObserved.
- A crash or I/O failure after UI assignment but before durable acknowledgment leaves the UI outcome unknown after restart. Do not retry the callback or CAS automatically.
- A lost transport acknowledgment after durable receipt persistence is reconciled by reading the same receipt under the original claim. CAS repeats remain zero.
- A malformed, unauthenticated, expired-for-delivery, mismatched, or duplicate conflicting acknowledgment is refused with bounded diagnostics and no side-effect commit.

Compatibility and rollback follow these conditions:

- Ordinary Local, ExtendedLocal, LegacyStrict, existing refusal codes, and the current applied-run/v2 six-document reader remain unchanged until the v1 receipt contract is reviewed and a Studio reader is connected.
- Existing clients that return only Task continue to provide callback-completion behavior. They do not gain durable UI-outcome claims.
- Roll back the opt-in acknowledgment writer by disabling it and returning the existing typed delivery result. Never fall back to trusting caller output files.

Implementation requires these missing inputs:

- Agreed v1 typed DTO, bounds, canonical encoding, authentication key ownership and key rotation/revocation rules.
- Exact UI commit event/API and proof that its result is emitted only after the accepted state assignment.
- Host-owned durable receipt location, retention/GC rules, atomic write and recovery locking behavior, plus confirmation that it does not mutate the CAS ledger or generation.
- Direct caller and deployment inventory for all consumers, approved paired Host/Studio binaries, SDK/assets, and a production same-attempt runtime with expiry, duplicate, lost-ACK and restart-recovery observations.

Until these inputs are agreed, this remains Proposed. Current restart-sidecar fields stay untrusted diagnostics. No ReaderReady, WriterReady, or Integrated status is implied.

## U3 Local caller authority-key custody · Blocked · 2026-12-25

Factual blocker, no code change. Core HEAD `ff281a6dc17aeb2b49638304d69e68047b483a4e`; HB HEAD `f5d4d5f43f554265799f630459f4d05fba6cecbd`; Studio HEAD `f37b1665b859deb7edbec32eed5af09eb3c07aba`. Direct caller is `CircuitWeave-Studio-main/tools/LiveLocalPublicationCaller/Program.cs`, 123757 bytes, SHA-256 `E70EF84AF67360EE18CDA80D2233C164578895F25FF5C7297EAC29050D9700DF`.

The caller generates a 32-byte Local authority key in its fresh-authority paths and writes raw bytes to output-parent files named `lost-ack-authority.key` and, for the process-termination probe, `process-crash-authority.key` (source lines 75–91, 444–458, 1390–1395). Restart reconciliation reads the lost-ACK key from that output-parent path (lines 405–408). No key bytes are recorded here. This caller sidecar proves only that the caller can reopen its own Local authority; it is not an independently provisioned deployment key source or authenticated UI ACK authority.

Missing input/owner: a Host-owned secure authority-key reference/provider and its custody/rotation/recovery contract. Until supplied, do not treat caller-persisted key bytes or mutable recovery sidecar as trusted durable UI outcome. Keep original CAS reconciliation bound to the existing Local authority and report post-restart UI outcome as unknown/diagnostic. Runtime and key-custody qualification are NotRun. No production source, schema, status, tests, restore or WinUI changed by this blocker record.

## 2026-12-26 · Repair26 · изолированные копии · редактор Core docs

studio-local-assessment-20261226-01 v1 · Studio Integration. BindLocalPublicationConsumer → StudioTrustedPublicationAdapter.AcceptWorkspaceAsync → CSharpHlsAppliedRunV2Reader. Для Local applied-run/v2 draft 1 проверяются непустые обязательные checks, отсутствие наблюдений Standard, соответствие mode/profile/requirementsVersion запросу, пустой выбор provider и qualification по mode. Одноразовое действие помечается использованным до повторного входа в Host. Сохранены шесть raw документов по 2–65536 байт, глубина 16, до 128 строк, независимый ExpectedContext, outer manifest SHA, generation, ledger, deadline и claim. Durable UI ACK остаётся Proposed.

Studio · SDK 11.0.101, net11.0, RID unset. dotnet build src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj -c Release --no-restore -p:UseSharedCompilation=false -m:1 · exit 0, 0 предупреждений. CircuitWeave.Studio.Integration.dll 2727936 байт, SHA-256 5FCC4358840A7474A9E1E9C15DC43676DC6269490D17C1D94A162BA3B3300469. Это уточняет раннюю запись BuildNotRun только для копии Integration.

Для Core CLI и Studio ToolProviders с BridgeLocalPublicationV2=true владелец deployment должен дать согласованные BridgeCaptureAssembly и независимый BridgeCaptureAssemblySha256. HB/Host должен предоставить исходный live handle, активную input lease и утверждённые отдельно scalar selection bytes/SHA. Требуются fresh/resumed comparison, CAS receipt и restart recovery той же попытки. Для packed нужны утверждённые producer/actor/SDK inventory и независимый ExpectedContext. Runtime, отказные сценарии, CAS, durable ACK и PQ остаются NotRun. Новых invocation/attempt/claim, lease и revision нет.

Корень evidence C:/Users/Yuriy/Documents/ChatGPT/CircuitWeave/TempEnv/Repair26. Preflight и pins находятся в каталогах retention, hb, capture, studio, core и variants рядом с соответствующими patch. Изменений схем, DTO и лимитов нет. Новых Integrated, ReaderReady или WriterReady нет. При несовпадении pins патчи не применять.
