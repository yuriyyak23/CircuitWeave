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
