# RepairPlan · Core, HardwareBridge и Studio · P2/U3

## Общая цель

Провести один реальный Local запрос от Host через HB/Core CompilePipeline, Local store admission и атомарный CAS к Studio reader по `applied-run/v2` draft 1 под исходным ticket. Сохранить обычный Standard или ExtendedLocal маршрут, LegacyStrict и typed refusal старых клиентов.

## Владение

Core владеет `C:\Users\Yuriy\Desktop\CircuitWeave-main`, HardwareBridge владеет `C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge`, Studio владеет Integration, ToolProviders и UIv2 в `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main`. `CircuitWeave.Studio.WinUI` полностью исключён.

## Единый public contract

HB `LocalProjectHost.RunForPublicationAsync` принимает `authorize`, `stagedWorkspace` и `PublicationConsumer`. Host сохраняет исходные invocation, attempt, claim, ticket/lease, request/snapshot pins, policy, producer provenance и deadline. После pre-CAS checks выполняется один CAS под AuthorityLock, создаётся commit document, затем Host передаёт шесть raw documents, outer workspace manifest SHA и `StudioAppliedRunV2ExpectedContext` в Studio `StudioTrustedPublicationAdapter`.

Studio adapter вызывает `CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV2`, проверяет SHA исходных owned bytes, authority `Local`, positive generation, ledger SHA, deadline, claim и outer manifest, после чего вызывает `IAcceptedPublicationConsumer.Accept`. Adapter возвращает bounded refusal при stale, expiry, duplicate claim, lost ACK, lease revocation или pin mismatch.

## Порядок работ

1. Core/HB фиксирует Host delivery delegate, его caller, ticket binding, staged bundle и CAS receipt.
2. Studio принимает reader-side delivery и сверяет six-document schema, limits, pins и ExpectedContext.
3. Обе стороны собирают одинаковые pinned configurations с `--no-restore`.
4. Один live attempt проходит ExpectedContext → CAS → Studio reader. В handoff записываются attempt IDs, raw SHAs, manifest SHA, ledger generation, ticket, configuration, commands и result.
5. Только после этого status меняется на `WriterReady`, затем `Integrated`, и capability может быть опубликована. До live прохода используется `AppliedRunAuthorityUnavailable`.

## Ограничения

Тесты не создавать, не менять и не запускать. WinUI не читать и не затрагивать. Не выводить authority из producer payload. Не считать сборку или ReaderReady доказательством Integrated. При отсутствии Host-owned ticket, staged documents или live lease сохранять `Blocked`, `NotRun` и rollback к прежнему reader/refusal.

## Evidence и handoff

Core/HB пишет в `handoff-core-hb.md`, Studio пишет в `handoff-studio.md`. Запись должна содержать дату, ID, версии, полные HEAD, локальные изменения, файлы и символы, schema, bounds, raw SHA, pins, flags, команды сборки, runtime outcome, отказ и условие отката. `CrossProjectIntegrated` требует фактического прохода совместимого contract одной попытки.
