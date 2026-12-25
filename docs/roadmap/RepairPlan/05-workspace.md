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

### 2026-12-25 · u3-delivery-lifetime-20261225-01 v1 · pre-change

Owner HB CSharpCapture/LocalPublicationScope.cs. HB HEAD cac5c4c68cf426b48ae632655fd2913c24eb97f3; local SourceSnapshot renewal changes owned separately. Core HEAD c32cf27e0be5df39c731176526775daa924044d2 plus SEM/docs local work. No wire, bounds, authority or caller changes. Direct caller DeliverConfirmedCommitAsync -> DeliverOnceAsync -> Host PublicationConsumer. Await the consumer only until the original linked Host/caller lifetime expires; revalidation and the cached single delivery outcome remain mandatory. Cancellation cannot forcibly stop arbitrary consumer code: a late callback must still pass the original revalidation and must not be reported as delivered. Missing inputs: independently approved producer, actor and live publication; runtime and same-attempt CAS remain NotRun. Roll back with the previous matching Host assembly if cancellation semantics are incompatible.
