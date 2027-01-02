# 05 · UIv2 workspace admission и публикация

<a id="u1"></a>
## U1 · Открытие workspace

Studio проверяет root, ticket, generation, manifest и каталог под PublicationCommitLease. Для старого workspace без policy показывать неизвестный исторический уровень. Просмотр разрешён для валидных данных. Resume требует свежей authority и сверки [R2](03-retention.md). Импортированные настройки не дают права запускать инструмент по указанному пути.

<a id="u2"></a>
## U2 · Приём результата

Host передаёт независимый ExpectedContext, original receipt и живую authority. [ProducerHost](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs) и [P2](02-policy.md) сопоставляют документы, inventory и receipt. Передать immutable view model под исходным ticket и повторно проверить владельца непосредственно при присвоении UI. До подтверждения сохранять last-good и корректно снимать устаревшие флаги. TLS ACK сам по себе не подтверждает workspace admission.

<a id="u3"></a>
## U3 · Единственный commit и восстановление

Непрозрачный scope передаётся до операции CAS. Под общей AuthorityLock перед единственным изменением сверить исходный claim, invocation/attempt, живую lease, predecessor, весь ledger digest и generation. После последнего чтения повторно проверить deadline и отмену. Read-only validation не выдаёт право на будущую запись.

Успех выдаёт receipt исходной попытки и immutable manifest. Отмена после commit блокирует устаревшее обновление UI и сохраняет факт commit. При CommitUnknown читать ledger по исходным attempt/manifest/claim; чужой latest не подтверждает успех. Повторный CAS запрещён. При неизвестном исходе сохранить last-good. Для durable UI ACK требуется receipt после фактического присвоения и независимая Host authority с безопасной custody, rotation и recovery. Raw key в sidecar не даёт доверия.

## Текущая граница доказательств

Studio reader проверяет копии шести raw документов, SHA и bounds 2–65536 байт, контекст попытки, ledger, deadline и commit. Шесть SHA не устанавливают независимо ожидаемые ID и точные длины. Generic adapter доверяет вызывающему Host и сам не удостоверяет его. ReaderReady относится к source seam, а условный caller и UI assignment требуют отдельного подтверждения.

**Blocked / NotRun.** Host/HB предоставляет исходные invocation/attempt/claim/request/snapshot/deadline, live lease и same-attempt commit receipt. Core/Host согласуют независимые ID/length/SHA и выбранный root; Deployment предоставляет approved Bridge DLL, независимый SHA, API/SDK/runtime/RID и flags. Studio UI владеет ticket/session/generation и доказательством присвоения. Для durable ACK Host Security предоставляет защищённый key provider и правила хранения/восстановления. Подключать reader до writer. Integrated требует фактического same-attempt прохождения, включая recovery, и не следует из сборки.

[Core/HB](handoff-core-hb.md) · [Studio handoff](handoff-studio.md) · [CURRENT](CURRENT.md) · [FG-00](../CWFunctionalGapPlan/00-capture-studio.md) · [PQ](../QualificationTrustPlan/README.md). Local, protected и remote имеют отдельные области приёмки.
