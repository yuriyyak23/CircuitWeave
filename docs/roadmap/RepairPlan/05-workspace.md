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
