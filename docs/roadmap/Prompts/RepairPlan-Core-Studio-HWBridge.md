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

## Текущее состояние и обязательные следующие задачи

Обычный Local Standard и ExtendedLocal уже имеют фактическое live evidence Host → HB/Core CompilePipeline → Local admission → один CAS → Studio `applied-run/v2` draft 1. Для этих попыток capability содержит `WriterReady=true` и `Integrated=true`. Это evidence относится только к зафиксированным invocation, attempt, claim, ticket, policy и pinned binaries. Его нельзя переносить на X2, Protected, LegacyStrict success, physical qualification или whole-CPU RTL.

Core/HB должны продолжать следующие задачи по порядку.

1. Сохранять атомарность Local CAS и bounded отказов при stale ledger, expiry, duplicate claim, lost ACK, lease revocation, input pin mismatch и изменении staged bytes. Каждый новый runtime должен включать исходную и конечную authority revision, claim, lease, request/snapshot/policy/producer pins и доказательство отсутствия побочного commit при отказе.
2. Закрыть X2 только через отдельный Host-owned live handle. Нужны approved scalar selection bytes, независимый SHA, original input lease, retained-stage callback, один outcome per in-process handle, CAS receipt и restart recovery. Build или CLI capability negotiation не являются X2 runtime evidence.
3. Сохранять LegacyStrict compatibility и typed refusal старых клиентов. Reader должен принимать exact refusal-v1/v3 bytes, проверять session/result pins и оставлять compilation, verification и publication `NotRun` при refusal.
4. Для RAM V1/V3 поддерживать `ram-transition/v1|v2`, bounded initial images, common BIR checkpoint, `ram-variants` archive, positive open/compare replay и refusal при изменении ordering, request, snapshot или lineage pins. Existing archive is CandidateOnly. Studio publication and independent semantic verification remain separate gates.
5. Не расширять `PackedStateSsaBuilder` limits без причины. Любое изменение bounds должно иметь production build, exact request, raw artifact inventory и refusal/acceptance evidence. Не повышать CandidateOnly до Integrated на основании структурного synthesis.

Studio должны продолжать следующие задачи.

1. Сохранять reader-side verification six raw documents, outer manifest, ExpectedContext, authority, generation, ledger, deadline, claim и bounded refusal. Любой новый reader result должен быть принят только через production Integration/ToolProviders entry point.
2. Поддерживать Studio readers для imported `snapshot-bound-v2` BIR, Linux-to-Windows checkpoint transfer, semantic snapshot mismatch refusal и exact policy refusal-v1/v3. UI replay остаётся отдельной задачей и должен иметь собственные runtime logs.
3. Для V2 physical evidence хранить target, constraints, units, tool/runtime identities, raw collateral SHA и route status. Distinguish measured, estimated, provider-reported and CandidateOnly. Supplier approval, independent DRC and G5 are not implied by OpenROAD exit 0.

## Actual8080 parallel workstream

Параллельно субагентами продолжать актуализацию `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080`. Этот проект должен в итоге содержать весь Intel 8080 CPU в исходниках C# и целиком собираться до единого CPU RTL, как только это позволяют кодовая база и инфраструктура.

Работать только в sample-owned source, `Actual8080.cwproject`, `Actual8080.cwsolution` и связанных `cmd`/`ps1`/JSON launch/config files при необходимости. Не заменять полный managed CPU частичным demo entry point. Сохранять существующие `Cpu.Step`, opcode dispatch, flags, memory, I/O, interrupts, halt, reset и cycle behavior. Каждый новый clocked slice должен иметь явный state, clock/reset/enable, bus request/response semantics, bounded refusal for unsupported opcodes and a documented cycle contract.

Уже подтверждены CandidateOnly packed RTL slices для fetch/PC, NOP/HLT, MOV, ALU `80–BF`, immediate ALU, register MVI, MVI `(HL)`, INR/DCR, JMP/Jcc, `LXI`/`INX`/`DCX`/`DAD`. Они не доказывают whole CPU. Открытые Actual8080 задачи включают PUSH/POP, CALL/RET, returns and interrupts, remaining opcode groups, complete bus/stack timing, PSW and flag equivalence, full dispatch integration, one canonical top module, independent semantic checks and a single whole-CPU RTL emission. Packed state must remain within the current compiler bounds or require a separately justified production change.

Каждый Actual8080 step обязан иметь Release `dotnet build --no-restore`, exact source/request/companion SHA, raw RTL and manifest inventory, Yosys hierarchy/synthesis/check evidence where applicable, and a handoff entry. Обновлять `Actual8080.cwproject`, `Actual8080.cwsolution`, `cmd`, `ps1` and JSON only when the normal sample entry point requires it. Never touch, inspect, build, test or launch `CircuitWeave.Studio.WinUI`.

## Queue fallback

Если в RepairPlan нет свободной задачи, брать открытые задачи из `C:\Users\Yuriy\Desktop\CircuitWeave-main\docs\roadmap\QualificationTrustPlan`, сохраняя владельца, scope, required evidence and refusal boundaries. Не смешивать PQ verdict, supplier approval, CA/witness evidence с Standard Local Integrated status. Перед началом такой задачи записать выбранный ID в соответствующий handoff и вернуть его в очередь после завершения или точного блокирующего отказа.
