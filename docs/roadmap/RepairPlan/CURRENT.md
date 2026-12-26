# RepairPlan · текущая очередь и координация

Перенос локальных артефактов с Desktop: [таблица новых путей](artifact-relocation-20261225.md). Исторические пути в командах сохраняют исходную конфигурацию запуска и требуют замены префикса для доступа к перемещённым файлам.

Срез чтения: 2026-12-25 04:00–04:05 +03:00. Это наблюдение текущих файлов и доступных сообщений; работа соседних чатов продолжается. Перед исполнением перепроверить HEAD, local changes и последние handoff.

## Что уже подтверждено и не должно возвращаться в очередь как отсутствующая реализация

- Ordinary Local Standard/ExtendedLocal имеют исторические Integrated проходы с точными pins. Это не авторизация новой попытки, X2 или packed CPU publication.
- Whole CPU packed Host05–Host08 и SDK routes получили CandidateOnlyVerified/Accepted; исходный df6814 reader refusal является историческим contract mismatch, не текущим общим запретом reader. Отдельно V1 текущий production `open-ram-variants` reader принял исходный и replay manifest (оба Opened, exit 0) на pinned CLI; raw outputs и manifest pins проверены в [runtime evidence](</C:/Users/Yuriy/Desktop/CW-S2/v1-current-reader-20261225>). Это подтверждает только V1 open/replay, без semantic verification или publication.
- Studio normal opener передаёт независимый canonical root; Sources/HWIR/RTL доступны, 16 registers и точные control/next refs наблюдались в UI. Partial source map существует, но canonical Source→RTL всё ещё Unmapped; hardwareBindings в manifest отсутствуют.
- Core HardwarePassJournalCodec cw-int/pass-journal/v1 реализован. Не хватает согласованного immutable producer/publication binding, а не самого codec.
- CPU-поток уже имеет независимые наблюдения MAME/managed/clocked/RTL для 49/256 opcode bytes и 2592 retirement observations на момент чтения. Полной эквивалентности нет. Проверки IRQ продолжаются.

## Открытые направления

| Группа | Оставшаяся работа / граница | Владелец и зависимость |
|---|---|---|
| H1–H3 | SourceLink/embedded closure для явного одиночного локального SourceLink и ordered embedded files предлагается только в packed Host preparation/compile. `StudioPackedTransitionCandidateV1Reader` в Studio принимает только v2 envelope/request (строки 380 и 496), поэтому callback на v3 остаётся на штатном отказе до согласования и подключения reader. Studio shape: input rows с role `sourceLink/<filename>` и `embeddedFile/<filename>`, embedded является source subset, роли различны, совпадающий путь обязан иметь те же bytes. | HB/Core, request studio-sourcelink-capture-20261224-01 v1; Studio reader owner нужен для v3 shape |
| P1/P2 | Совместимость Standard/ExtendedLocal/LegacyStrict; exact refusal-v1/v3; packed publication contract и реальное принятие через applied-run/v2 | Core/HB + Studio; независимые Host pins |
| R1/R2 | R1 проверяет соответствие callback и его результата при сборке локальных копий. Runtime отказа, reader/GC race, restart и packed admission остаются NotRun | Host/Core; не путать архив с admission |
| X1/X2 | Host реализует проверку approved selection, live lease и deadline, staged workspace sentinel и завершение callback после commit/delivery. Независимое одобрение и live resume/CAS/restart остаются NotRun | Host/Core + Studio; нужен утверждённый SDK и deployment inputs |
| U1–U3 | U3 связывает recovery с исходной authority и живым lease под AuthorityLock. Claim-bound Studio wrapper существует, текущий caller его не использует. Packed publication и CAS остаются NotRun | Studio + Host; требуются trusted producer inventory, original claim, approved SDK и staged workspace |
| SEM1/SEM2 | Независимая семантика, snapshot-bound-v2 replay и изменённые semantic pins; runtime UI replay отдельно | Core + Studio; CPU semantics ведёт соседний чат |
| A1–A3 | A1 Reopen сверяет свежую кодировку admitted plan, обходя batch cache. Pass journal identity binding реализован, публикация и Source→RTL lineage остаются открыты | Core producer + Studio; studio-pass-journal-publication-20261225-01 v1 |
| V1–V3 | RAM transition v1/v2, common BIR, variants archive и pinned replay; structural/physical candidate отдельно от independent verification | Core + Studio + physical owner |
| COST1/COST2 | Коррелированные production cohort metrics, p50/p95/CPU/memory/I/O и проверка оптимизаций без ослабления guard | Core/HB; deployment-specific inputs |
| ST03/05/06/07 | Реальные immutable optimization/simulation/verification/physical receipts с same-attempt pins | Внешний producer и Studio consumer; вкладка не является результатом |
| ST09/10 | Host-owned packed admission, trusted producer pair, claim/ticket/lease/predecessor, один CAS, six raw docs + outer manifest + ExpectedContext | Host/Core/Studio; CandidateOnly callback не даёт authority |

Подробные критерии и действующие ID сохраняются в [01–09 и README](README.md), оба handoff имеют отдельные записи и архивы. Не считать эту таблицу заменой исходных acceptance requirements.

## Параллельные чаты и владение

Прочитан live Codex thread 01a2a988-6109-7300-bfe7-4d0f40073111, «Роль и результат Ты ведущий инженер по переносу Intel 80…». На момент чтения turn inProgress: исследование IRQ, предложенного во время CALL stack write. Предыдущий завершённый turn подтвердил ACK hold при enable=0. Последующий backlog уже содержит IRQ/CALL наблюдение; результаты обновляются. Не дублировать CPU-01–05, managed/clocked source, ROM replay и sample CPU entry changes без согласования владельца. Отдельный Studio thread 01a2a9b1-8207-75b1-9c70-d2876e13a8a4 ведёт Integration/ToolProviders/UIv2; перед правками проверять его текущую область. Чаты не прерывались, сообщений в них не отправлялось.

Источник runtime деталей: [Core/HB handoff](handoff-core-hb.md), [Studio handoff](handoff-studio.md), [CPU backlog](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/samples/Actual8080/whole-cpu-studio-backlog.md). Свежие CPU traces не являются автоматически accepted Studio Simulation/Verification receipt.

## Общие правила

Тесты не создавать/менять/запускать; restore не выполнять без нового явного разрешения на конкретный scope. Ограниченное разрешение restore из другого чата не является общим разрешением. WinUI не читать/собирать/запускать. Архив восстанавливать только в локальный разрешённый runtime path по AGENTS.md. Не фабриковать provenance, authority, mappings или verdicts. CandidateOnly, runtime reader acceptance, semantic verification, publication и PQ qualification вести раздельно.

## 2026-12-25 · interim production outcomes

- H1–H3: HB/Core Release builds succeeded with SDK 11.0.101 and no restore. Studio-root prepare attempt failed before Csc on external `.editorconfig` access denied, exit 2, with no ACL changes. HB-root v3 prepare succeeded and v3 candidate compile succeeded. Both carry one SourceLink row and 14 embedded rows. CandidateOnly is the highest compile outcome. Studio v2 callback refuses the v3 envelope/request, and its contract presently expects 15 embedded rows. SourceLink-free v2 compile control is CandidateOnly only. Independent callback evidence for analyzers/generators remains incomplete; `ObservedEmpty` does not close it. See [capture evidence](</C:/Users/Yuriy/Desktop/CW-S2/repair-capture-20261225>) and [build inventory](</C:/Users/Yuriy/Desktop/CW-S2/repair-capture-20261225/build-inventory.json>).
- A1–A3: Core retains immutable normalized original canonical HWIR bytes before callbacks, checks canonical roundtrip/original digest and candidate via the existing v1 journal codec, and emits the existing stage message. Journal publication runtime and Studio acceptance remain NotRun.
- Still blocked outside this scope: X2 Host-owned live handle and recovery, packed store admission and one-CAS authority, accepted applied-run/v2 Studio delivery, independent semantic equivalence, trusted producer pairing for authority, and physical/PQ evidence. CandidateOnly and local preparation do not discharge those handoffs.

## Дополнительный reader outcome · 2026-12-25

Новый Core Release CLI открыл исходный и replay V1 RAM manifest через `open-ram-variants` (оба `Opened`, exit 0). На staged HWIR он выполнил `verify-local-hwir` (exit 0, `structuralValidation=Passed`, `independentVerification=NotRun`, publication `NotRun`). Raw commands/log pins находятся в [readers.json и evidence](</C:/Users/Yuriy/Desktop/CW-S2/repair-capture-20261225>). Это не меняет CandidateOnly границу и не подтверждает семантическую эквивалентность или Studio publication.

## Production build outcome · 2026-12-25

`BuildConfirmed` applies to the current SourceLink role validation and confirmed delivery changes only. Core and HB Release builds passed with SDK 11.0.101 and `--no-restore`, 0 errors and 898/5 warnings respectively. Runtime for these changes is NotRun. Earlier candidate runs retain their original scope. See [inventory and command logs](</C:/Users/Yuriy/Desktop/CW-S2/repair-delivery-20261225>).

## R1/R2, X2, U3, H2/H3 и SEM · 2026-12-25

HB удерживает predecessor lease до проверки scalar-stage receipt и освобождает её перед admission новой попытки. Recovery отклоняет raw workspace manifest, переданный без workspace root. Core фиксирует наличие и SHA ancestor .editorconfig до завершения capture. SEM проверяет lineage и читает вложенный BIR из одного снимка входных байтов. Release no-restore прошёл на SDK 11.0.101. Runtime новых изменений NotRun. См. C:/Users/Yuriy/Desktop/CW-S2/repair-resume-20261225/inventory.json.

2026-12-25 · HB live reconciliation, ancestor .editorconfig and SEM early BIR digest checks reached BuildConfirmed. Caller integration and runtime remain NotRun. See the latest Core/HB handoff.

2026-12-25 · U3 exact recovery is now connected to CommitAndDeliverAuthorizedPublicationAsync. H2/H3 post-read length validation and SEM early RAM BIR pin validation also reached BuildConfirmed. Runtime NotRun. See Core/HB handoff.

2026-12-25 · Checkpoint capture retention under authority, initial editorconfig probes and immutable RAM input lineage reached BuildConfirmed. Runtime NotRun. See the latest Core/HB handoff.

2026-12-25 · Approved scalar resume handle, early evaluated analyzerconfig capture and early SEM alias/backing validation reached BuildConfirmed. Caller integration and runtime remain NotRun. See Core/HB handoff.

2026-12-25 · LocalProjectHost approved scalar resume entry and analyzerconfig allocation bound reached BuildConfirmed. External selection approval runtime remains NotRun. Cyclic SEM replay requires an ordered pinned source closure to recompute its source digest.

2026-12-25 · Approved scalar selection is now bound to the resumed result at store admission. Generated reads and SEM checkpoint typed decoding reached BuildConfirmed. Runtime NotRun. See Core/HB handoff.

2026-12-25 · Approved X2 selection is now readable under live admitted scope and verified before authorization. HB BuildConfirmed. External caller integration and runtime remain NotRun.

2026-12-25 · H2 exact source byte checksums and SEM snapshot-v2 source reprojection reached BuildConfirmed. Runtime NotRun.
2026-12-25 · X2 reuses an exact live predecessor lease already ending at the Host deadline. HB BuildConfirmed. Runtime NotRun.
2026-12-25 · X2 approval callback and pin read are bounded by the active predecessor lease. BuildConfirmed, runtime NotRun.
2026-12-25 · X2 checks exact retained receipt extent and Host lifetime before decode. HB BuildConfirmed. Runtime NotRun.
2026-12-25 · H2 enforces generator-input aggregate cap before reading each file. Core BuildConfirmed, runtime NotRun. External analyzerconfig remains pending the agreed path and scope contract in handoff.
2026-12-25 · U3 compares recovery pins with original live admission before prepared-ledger promotion. BuildConfirmed, runtime NotRun.
2026-12-25 · U3 rechecks the live scope and original authorization under AuthorityLock before recovery promotion. BuildConfirmed, runtime NotRun.
2026-12-25 · U3 validates the recovered ledger active lease before live promotion. BuildConfirmed, runtime NotRun.
2026-12-25 · X2 paired stage and approved selection read is available under one live revision. HB BuildConfirmed, runtime NotRun.
2026-12-25 · X2 checks absolute renewed lease expiry before consuming drained Core output. BuildConfirmed, runtime NotRun.
2026-12-25 · Live HB admission exposes the independently supplied X2 approval SHA for the Studio paired read. BuildConfirmed, runtime NotRun.
2026-12-25 · X2/U3 Host authorization wait is bounded by the original lifetime. HB BuildConfirmed, runtime NotRun.
2026-12-25 · H2 compares the actual EditorConfigFiles order across MSBuild evaluations. Core BuildConfirmed, runtime NotRun.
2026-12-25 · H2 checks observed generator and embedded input order across the two MSBuild evaluations. BuildConfirmed, runtime NotRun.
2026-12-25 · Both V1 archived RAM manifests returned Compared with matching request, snapshot, BIR and checkpoint pins on the current Core Release reader. Structural comparison only. See 08-variants.md.
2026-12-25 · H2/H3 bounded external ancestor .editorconfig raw capture is HB BuildConfirmed. Scoped staging, Studio reader agreement and compiler acceptance remain open.

2026-12-25 · X2 callback completion · HB BuildConfirmed, runtime NotRun. The approved retained callback waits for confirmed commit and the cached single delivery outcome. Studio adapter source still needs compilation with approved pins and an actual caller invocation. Evidence C:/Users/Yuriy/Desktop/CW-S2/repair-x2-caller-outcome/inventory.json. H2 external .editorconfig scoped staging is still pending; no staging result is claimed here.

2026-12-25 · H2 external editorconfig v1 Studio reader implementation compiled with Release --no-restore (SDK 11.0.101, 0 warnings/errors). Reader source/DLL pins are in handoff-studio.md and inventory C:/Users/Yuriy/Desktop/CW-S2/repair-external-editorconfig-studio-reader/inventory.json. Sidecar runtime, scoped mapping/staging, compiler acceptance and consumer activation remain NotRun.
2026-12-25 · X2 caller/paired adapter source now exists in the two registered Studio files. Build and runtime remain NotRun because approved pinned provider DLL/SHA and deployment approval file are unavailable; original live Host inputs are also required. See handoff-studio.md.

2026-12-25 · H2 external editorconfig scope-stage design is Proposed only. Fresh mirrored project/source/config tree preserves ancestor layout and negative dependencies, but rewriting physical source paths lacks an accepted logical-path/PathMap contract; scoped staging/compiler acceptance remain NotRun. See Core/HB handoff.
2026-12-25 · X2 deployment approval exchange is Proposed only; pinned actor, approved selection/deployment files and exact deployed HB DLL are absent. No actor/runtime result is claimed.
2026-12-25 · X2 atomic predecessor lease swap and SEM retained scalar BIR re-projection reached BuildConfirmed on SDK 11.0.101; Core 0 errors/5943 warnings, HB 0 errors/5 warnings. Runtime NotRun. See repair-x2-atomic-lease inventory and TEST_TODO.
2026-12-25 · HB renews the exact predecessor lease before the X2 live approver callback. BuildConfirmed, runtime NotRun.

2026-12-25 · H2 external EditorConfig materialization · BuildConfirmed. Studio creates a protected fresh stage, preserves ordered source/config path tuples and verifies raw bytes while retaining handles. Runtime and compiler integration remain NotRun. The Host caller and logical-path contract remain open; see [capture](01-capture.md) and [Studio handoff](handoff-studio.md).

## R1/A1/X2/U3 · итог итерации 2026-12-25

Core CLI Release `--no-restore` SDK 11.0.101, без RID, `EnableBridgeHwirCompat=false`, exit 0, 0 ошибок, 5403 предупреждения. Build-time Core HEAD `f6135c1948c24f0b5303e5c3e34f0b6ec7a976ed` с локальными изменениями, HEAD при обновлении очереди `6313e59d8be88631ef40a9c2087cefa4f1a8423d`. [Inventory](</C:/Users/Yuriy/Desktop/CW-S2/repair-r1-a1-20261225/inventory.json>) фиксирует комплект сборки. R1 проверяет callback result; A1 выполняет свежую кодировку при replay. Изменение локальной копии и мутация plan после проверки остаются вне гарантии.

X2 Host-generated staging entry имеет отдельный [HB build](</C:/Users/Yuriy/Desktop/CW-S2/repair-x2-host-stage-20261225>), см. [04](04-host.md). U3 recovery rechecks original authority and live lease, см. [05](05-workspace.md). Новый RunClaimBoundLocalPublicationAsync пока не вызывается текущим Studio caller. Одобренный SDK/SHA, actor, исходный claim, policy/provenance pins и live staged workspace необходимы для исполнения. Runtime, CAS/reconciliation, Studio acceptance и независимая equivalence остаются NotRun для этого комплекта. [Core/HB handoff](handoff-core-hb.md) и [Studio handoff](handoff-studio.md) содержат отдельные границы.

## H2 · External EditorConfig preflight · 2026-12-25

Studio StageAndPlan выполняет preflight до staging, повторно сверяет план после него и не выдаёт compiler authority. Win32 path guards и удержание directory handles реализованы. Host отвечает за cleanup/quarantine. Integration Release `--no-restore` SDK 11.0.101, exit 0, 0 предупреждений/ошибок, [inventory](</C:/Users/Yuriy/Desktop/CW-S2/repair-editorconfig-preflight-20261225-01/inventory.json>). Host integration, runtime и race resistance NotRun. Остались independently pinned complete raw closure, Roslyn response grammar и logical-path contract. См. [capture](01-capture.md) и [Studio handoff](handoff-studio.md).

## X2 renew / H2 raw closure / SEM v2 · BuildConfirmed · 2026-12-25

X2: RenewLocalLease проверяет live admission, capture, head и состояние authorization под блокировками и возвращает прежний deadline без изменения ledger. Просроченный, отозванный, stale и post-authorization запросы отклоняются. HB Release --no-restore, SDK 11.0.101, exit 0, 5 предупреждений. Live ledger и отказы NotRun. См. [Host](04-host.md) и [выход сборки](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/local-admitted-lease-noop-20261225/hb>).

H2: Studio raw closure сверяет ordered bytes/pins до staging и проверяет согласованность ролей, embedded/source и единственный SourceLink. StageAndPlan не разрешает compiler execution; незастейдженные пути остаются unheld. Integration Release --no-restore, SDK 11.0.101 portable, exit 0, 0 предупреждений/ошибок. [Inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/editorconfig-role-consistency-20261225-01/inventory.json>). Host invocation, runtime, Roslyn grammar и logical-path equivalence NotRun. См. [Capture](01-capture.md).

SEM: request hash v2 включает RetainBehavioralBoundary. Внешняя schema остаётся semantic-checkpoint/v1, все старые request/v1 payloads отклоняются даже при false. Нужен fresh admission; rollback требует совместимого прежнего reader и исходного комплекта artifacts. Core CLI Release --no-restore, SDK 11.0.101, exit 0, 5943 предупреждения. [Inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/repair-sem-request-v2/inventory.json>). Runtime и independent equivalence NotRun. См. [Semantics](06-semantics.md).

## R1/X2/U3/A1/SEM · production follow-up · 2026-12-25

HB lease removal now attempts bounded exact machine-head readback after an uncertain advance, including Local cleanup and expiry. U3 bounds the returned consumer task wait with the linked lifetime, retaining revalidation and the cached outcome. Synchronous consumer work is outside that wait bound. Runtime lost ACK, delivery cancellation and live CAS remain NotRun. См. [Host](04-host.md) и [Workspace](05-workspace.md).

SEM bounds the checkpoint output stream at 64 MiB, including canonical reserialization on Decode. Serializer working buffers and the existing graph remain outside this cap. A1 no longer caches architecture bytes by plan reference and encodes the current plan for each new write. Mutation after checking remains outside the check. Core CLI Release --no-restore, SDK 11.0.101, exit 0, 0 errors, 5403 warnings, [shared inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/repair-sem-bounded-output/inventory.json>). Runtime byte replay, mutated-plan behavior, caller paths and batch cost remain NotRun. См. [Semantics](06-semantics.md), [Architecture](07-architecture.md) и [runtime debts](../../TEST_TODO.md).

## H2 · staged closure resource count · BuildConfirmed · 2026-12-25

Studio stages the full file-bearing closure with verified raw bytes. StageAndPlan remains non-authoritative. The materializer rejects drive roots as file operands and file/directory collisions before I/O. RequiredDirectoryHandles is a diagnostic count available after successful Stage, with no new directory-handle cap. Large handle consumption remains an open resource risk. Studio Integration Release --no-restore, SDK 11.0.101 portable, exit 0, zero warnings/errors. [Inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/editorconfig-stage-resource-count-20261225-01/inventory.json>). Host invocation, runtime, Roslyn grammar and logical-path equivalence remain NotRun. См. [Capture](01-capture.md).

## Итерация · H2/R1/R2/X2/U3/SEM · 2026-12-25

BuildConfirmed подтверждает компиляцию отдельных комплектов. HB Local orphan sweep и lease removal readback собраны Release --no-restore с SDK 11.0.101, 0 ошибок, 5 CA1416 предупреждений. U3 ограничивает ожидание возвращённого consumer task linked lifetime, incremental HB build exit 0. [Host](04-host.md), [Workspace](05-workspace.md). Runtime lost ACK, cleanup, delivery cancellation и live CAS остаются NotRun. R2 InputLease.CheckLive и deadline исправлены в source, но opt-in путь с BridgeProjectPinV1=true имеет Build NotRun без утверждённого SDK и независимого SHA. Consumer, игнорирующий отмену, может продолжать работу после окончания ожидания.

H2 Studio planning: quoted file operands BuildConfirmed. Comma-bearing /embed остаётся открытым разрывом между HB capture и Studio parser. Общий запрет запятой не снят. Нужны bounded request, согласованные validators, точная исходная позиция fully quoted operand, source membership и raw pins. Host invocation, Roslyn grammar и logical-path equivalence NotRun. [Capture](01-capture.md).

SEM typed BIR output ограничен существующими 16 MiB с проверкой cancellation при записи. Frontend.Roslyn Release --no-restore, SDK 11.0.101, exit 0, 0 ошибок, 3006 предупреждений. [Inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/repair-typed-bir-bounded-output/inventory.json>). Runtime byte compatibility и cancellation остаются NotRun. [Semantics](06-semantics.md).

## R2/X2/U3/SEM/A1 · актуальная граница итерации · 2026-12-25

U3/X2: прежняя гарантия bounded WaitAsync отменена. HB ожидает завершения исходного consumer/retained task с linked cancellation, сохраняя quiescence и single outcome. Consumer, игнорирующий отмену, может удерживать scope неопределённо долго. BuildConfirmed HB Release --no-restore, SDK 11.0.101, exit 0, 5 CA1416; [inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/u3-callback-quiescence-20261225/inventory.json>). Runtime delivery, expiry и recovery NotRun. См. [Workspace](05-workspace.md).

Host Local readback сверяет length/EOF после чтения, сохраняя live authority checks. HB Release BuildConfirmed, 0 ошибок, 5 CA1416; [Host](04-host.md). R2 opt-in project-pin путь имеет Build NotRun без утверждённого SDK и независимого SHA. Runtime expiry/revocation и отказов NotRun. См. [Retention](03-retention.md).

SEM ограничивает output typed BIR 16 MiB и memory envelope 8 MiB с cancellation на writes. Frontend.Roslyn Release --no-restore BuildConfirmed, 0 ошибок, 3006 предупреждений. [Memory envelope inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/repair-memory-envelope-bounded-output/inventory.json>). Byte compatibility, cancellation и независимая equivalence NotRun. A1 свежая кодировка плана при записи BuildConfirmed в общей Core CLI сборке, [inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/repair-sem-bounded-output/inventory.json>). Runtime mutation/caller paths и batch cost NotRun. См. [Semantics](06-semantics.md), [Architecture](07-architecture.md).

## H2 · Host command preflight · BuildConfirmed · 2026-12-25

Studio checks duplicate /noconfig and the Windows command-line size before staging and again on the returned plan. The stage also rechecks projection. The unstarted ProcessStartInfo uses ArgumentList; it remains mutable and inherits the environment. CanAuthorizeCompilerExecution=false. Tool/runtime dependencies, later changes to StartInfo and child lifetime require independent Host control. No new tool-file length cap exists, so hashing a large pinned file may consume substantial I/O and time.

Integration Release --no-restore, SDK 11.0.101 portable, exit 0, zero warnings/errors. [Inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/editorconfig-command-preflight-20261225-01/inventory.json>). Host invocation, runtime, Roslyn grammar and logical-path equivalence remain NotRun. См. [Capture](01-capture.md).

## U3/R2/SEM/A1 · актуальные результаты · 2026-12-25

U3: callback quiescence BuildConfirmed. Отмена сигнала не завершает работу consumer, который игнорирует token; он может удерживать scope неопределённо долго. UIv2 имеет обычную Release сборку, но approved Host graph не собран. Lost ACK между commit и Studio acknowledgement остаётся unresolved; durable commit не равен принятой UI доставке. Runtime delivery, cancellation, recovery и CAS NotRun. См. [Workspace](05-workspace.md).

R2: post-read length/EOF checks BuildConfirmed в HB; opt-in Core project-pin path Build NotRun без утверждённого SDK и SHA. Runtime expiry/revocation NotRun. См. [Retention](03-retention.md).

SEM: typed BIR 16 MiB и memory envelope 8 MiB bounded writes собраны Release без ошибок, cancellation threaded through semantic serialization также BuildConfirmed. [Memory envelope](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/repair-memory-envelope-bounded-output/inventory.json>) · [semantic cancellation](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/repair-sem-serialization-cancellation/inventory.json>). Exact byte compatibility, cancellation timing, runtime and independent equivalence NotRun. A1 свежая encode/replay сверка build-confirmed; post-check mutation и batch cost NotRun. H2 comma-bearing /embed остаётся open; см. [Capture](01-capture.md).

## Актуальное уточнение · H2, SEM, A1–A3, U3 · 2026-12-25

- H2 external EditorConfig: Studio Integration Release builds подтверждают bounded preflight и планирование staged closure. Командный план содержит mutable `ProcessStartInfo`/environment, не запускает процесс и не даёт authority; Host invocation, runtime dependencies, child lifetime, cleanup, Roslyn grammar и logical-path equivalence остаются NotRun. Existing input limits сохранены; отдельного cap для pinned tool-file hash нет. Comma-bearing `/embed` остаётся отказом до согласования исходной quoted token position, source membership и raw pins между HB и Studio. См. [01-capture](01-capture.md).
- SEM1/SEM2: свежий RAM input ownership и bounded memory serialization достигли BuildConfirmed в общей Core CLI Release сборке. Это не completion SEM: runtime, точная byte compatibility, concurrent mutation behavior и независимая semantic equivalence остаются NotRun. Snapshot copies не атомарны относительно параллельных writers. Первый общий build упал с CS0246, retry прошёл; оба результата и inventory записаны в [06-semantics](06-semantics.md).
- A1: architecture-checkpoint Reopen заново кодирует admitted plan; BuildConfirmed не защищает последующую мутацию возвращённого plan. Runtime mutation, caller paths и batch cost NotRun. Pass journal identity/candidate validation не доказывают equivalence; publication и Studio acceptance NotRun. См. [07-architecture](07-architecture.md).
- U3 lost ACK: caller хранит отдельные commit/reader/callback diagnostics, но recovery sidecar `UntrustedLocalRecoverySidecar` и не является доказательством Studio acceptance. Caller build и runtime остаются NotRun; потерянное подтверждение UI после commit не разрешено. Consumer, игнорирующий cancellation, может удерживать scope неопределённо долго. См. [05-workspace](05-workspace.md).

## Уточнение статусов · H2, U3, SEM, A1 · 2026-12-25

- H2 environment delta BuildConfirmed: immutable explicit set/remove assignments are applied to inherited `ProcessStartInfo` environment and checked only when fields are observed. No complete Host baseline environment/runtime closure or launch authority is established. Studio Integration build passed; launch and runtime remain NotRun. StartInfo remains mutable after observation. Comma-bearing `/embed` remains blocked pending aligned HB/Studio token position, source membership and raw pins.
- U3 durable UI ACK contract `studio-host-durable-ui-ack-20261225-01 v1` is **Proposed** only: no reader/writer activation, no `ReaderReady`, `WriterReady` or `Integrated`. Required DTO/authentication, UI commit proof, durable receipt/recovery contract, approved deployment pair and same-attempt runtime are missing. The existing restart sidecar remains untrusted diagnostics, caller build/runtime NotRun, lost UI ACK unresolved. See [05-workspace](05-workspace.md).
- SEM replay source identity and fresh RAM ownership are BuildConfirmed in Core CLI; copies of mutable source/RAM inputs are bounded but not atomic against concurrent writers. Runtime, mutation behavior, byte compatibility and independent semantic equivalence remain NotRun. See [06-semantics](06-semantics.md).
- A1 architecture Reopen and pass journal candidate checks are build-confirmed only. Post-check plan mutation, caller paths, batch cost, journal publication and Studio acceptance remain NotRun; candidate/identity checks do not prove equivalence. See [07-architecture](07-architecture.md).

## Последнее уточнение · H2, SEM, A1–A3, U3 · 2026-12-25

- H2 complete child environment build supersedes the earlier delta-only summary: Studio Integration Release accepts explicit replace-inherited mode and verifies the whole observed environment at observation time. The unbounded `companionFiles` API was later withdrawn; no replacement caps were invented. Studio build retry passed after CS0111 (initial log unavailable). Approved bounded deployment inventory is still missing, so companion closure, Host launch and runtime remain unavailable. This records caller selection, not safe/sufficient runtime closure, launch binding or authority. Comma-bearing `/embed` remains blocked. См. [01-capture](01-capture.md).
- SEM fresh/replay RAM and source identity ownership plus end-to-end request/binding snapshots are Core CLI BuildConfirmed. One copied root set feeds projection, graph RootBindings and both Decode paths. Copies are not atomic against concurrent element mutation. Runtime, byte compatibility and independent equivalence remain NotRun. См. [06-semantics](06-semantics.md).
- A1 architecture Reopen and pass journal candidate checks are BuildConfirmed only. Post-check plan mutation, caller paths/cost, journal publication and Studio acceptance remain NotRun; no equivalence claim. См. [07-architecture](07-architecture.md).
- U3 durable UI ACK remains Proposed, with no reader/writer activation or Integrated status. Restart sidecar is untrusted diagnostics, caller build/runtime NotRun and lost UI ACK unresolved.

## Последний H2/SEM статус · 2026-12-25

- H2 unbounded `companionFiles` API withdrawn before acceptance because it retained an unbounded number of files/ancestor handles and allowed unbounded pinned I/O. No replacement caps were invented. Studio Integration Release passed after removing a duplicate overload; first build failed CS0111, and its log was not saved. Runtime companion closure stays unavailable until an approved deployment inventory and bounded, justified file/count/aggregate contract are supplied. Existing dotnet/csc pins and complete-environment planning remain non-authoritative; no launch/runtime evidence. См. [01-capture](01-capture.md).
- SEM deep request/binding snapshot supersedes the earlier Proposed request-only note: BuildConfirmed in shared Core CLI. One copied root set carries request lists and binding ParameterTypes/RequiredLadder/Evidence through projection, RootBindings and both Decode paths. Copy is not atomic against concurrent element mutation. Runtime, byte compatibility and independent equivalence remain NotRun. См. [06-semantics](06-semantics.md).
- Durable UI ACK remains **Proposed** only; no reader/writer activation. A1 pass journal and checkpoint changes remain build-only; caller paths, mutation window, publication and independent equivalence remain NotRun.

## H2 HB sidecar observation · BuildConfirmed · 2026-12-25

`CscCaptureHost.StandardRoslynCapture` returns the existing external EditorConfig v1 sidecar as raw bytes/SHA through `LocalCompilerHost.CaptureObservation`; both sides verify the readback pin. First HB Release build failed CS1503 at CscCaptureHost.cs:189; the synchronous hash call was corrected to `SHA256.HashDataAsync(stream, token)` and retry passed with 0 errors/5 CA1416. No schema, bounds, callback, projection, argv rewrite or authority change. Studio callback, staged compiler launch, runtime and semantic equivalence remain NotRun. Next step is a bounded callback request with original Host scope/response/sidecar/declared inputs/tool pins and ordered projection validation; current Csc path still launches via `@response`. См. [01-capture](01-capture.md).

## H2 · original Host deadline · 2026-12-25

`csc-input-projection/v1-hb-deadline-propagation-01` carries the original attempt UTC deadline on `LocalCompilerHost.Scope` across the reduced-timeout record copy. HB Release --no-restore SDK 11.0.101 passed, 0 errors/5 CA1416; exact pins and command are in [01-capture](01-capture.md). This is metadata only: no current consumer uses it for capture, validation or enforcement. Record value equality changes when the optional field is populated; current CSharpCapture search found no value-equality consumer. Reader/callback activation, projected Csc invocation, runtime and semantic equivalence remain NotRun. The original monotonic timeout and cancellation remain in use.

## Последнее уточнение · SEM batch guard и H2 deadline · 2026-12-25

- SEM batch RAM request identity: `PersistentHardwareMemoryStages` Release `--no-restore` BuildConfirmed (SDK 11.0.101, 0 ошибок/2650 предупреждений; inventory и hashes в [06-semantics](06-semantics.md)). Batch variant path сравнивает полный сериализуемый request после существующей normalization с admitted frozen request; mismatched content отказывается до per-variant store/stage path. Runtime same-request/mismatch/refusal outcomes, byte compatibility, concurrent mutation и independent semantic equivalence остаются NotRun. Snapshot/hash не атомарны против concurrent mutation.
- H2 deadline `csc-input-projection/v1-hb-deadline-propagation-01`: HB Release build подтверждён; optional UTC deadline переносится в `LocalCompilerHost.Scope` через reduced-timeout copy, но consumer не читает и не применяет его. Значение создаётся в `RunVerifiedAsync` как `UtcNow + scope.Timeout`; доказательства более раннего enclosing Host deadline нет. Сохраняются текущие monotonic timeout/cancellation. Callback, projected compiler invocation и runtime остаются NotRun; это metadata-only и не launch authority. См. [01-capture](01-capture.md).

## Последние H2/SEM результаты · 2026-12-25

- HB `csc-input-projection/v1-hb-argument-index-01`: `DeclaredInput.ArgumentIndex` BuildConfirmed как zero-based индекс file-bearing token в pinned response-expanded argv; `Ordinal` остаётся индексом строки declared inputs/sidecar. Первая сборка упала с CS0029, compatibility wrapper исправил сигнатуру; retry Release `--no-restore` прошёл, 0 ошибок/5 CA1416.
- Studio `studio-external-editorconfig-argv-index-plan-20261225-01`: indexed planning BuildConfirmed в Integration Release `--no-restore`, 0 warnings/errors. Indexed entry проверяет уникальные упорядоченные indices и joins с точными file tokens до stage; legacy entry отказывает строкам с ArgumentIndex. Mutable caller list snapshot correction тоже собран. Это standalone planning API без callback и authority; runtime/compiler consumption не проверены.
- SEM typed BIR bounded copy: `MemoryBoundaryCheckpointCodec.ToDto` собран в Frontend.Roslyn Release `--no-restore`, 0 ошибок/2633 предупреждения. Существующий per-collection cap 250,000 применяется до/во время DTO allocation; изменение Count/short/extra enumeration отказывает. Same-count concurrent element mutation не атомарна. Exact schema v1-v3 byte compatibility и runtime NotRun.
- Same-attempt H2 всё ещё зависит от отсутствующего HB callback и approved trusted inputs: callback-visible deadline, точные response/sidecar/declared-row bytes/SHA/indices и tool/runtime pins. `Scope.DeadlineUtc` не передаётся в `CaptureObservation`; он создаётся в `RunVerifiedAsync` как `UtcNow + scope.Timeout`, не доказывает более ранний enclosing Host deadline. Host launch, Roslyn grammar/path equivalence, runtime closure и cleanup остаются NotRun. См. [01-capture](01-capture.md) и [06-semantics](06-semantics.md).

## R1 / H2 / A1 · latest scoped outcomes · 2026-12-25

- R1 `local-admission-lost-ack-scope-reconcile-20261225-01`: HB now performs read-only exact reconciliation of the original uncertain Local admission in the same live scope and restores only the original admission/cleanup identity after matching attempt, invocation, claim, lease, capture, snapshot, predecessor, deadline and request pins. It does not retry admission or advance the ledger a second time. First Release build failed CS1501; the snapshot-store forwarding overload was added, and retry passed with 0 errors/5 CA1416. Runtime lost-ACK, expiry/refusal paths and reconciliation outcome remain NotRun; this is not publication CAS or Studio acceptance. See [04-host](04-host.md).
- H2 `csc-input-projection/v1` strict Studio reader: Integration Release build is BuildConfirmed, but the surface is not ReaderReady. It has no production caller, callback/request envelope or independent ExpectedContext source. The reader requires independently pinned request context and its plan remains non-authoritative; no writer is activated. Runtime staging/compiler launch, child lifetime, cleanup, Roslyn grammar and logical-path equivalence are NotRun. External deployment/tool/runtime inputs remain unavailable. Earlier companion API cleanup in this H2 line first failed CS0111, then passed after duplicate overload removal; its initial log was not saved and it does not establish reader integration. See [Studio handoff](handoff-studio.md).
- A1 `architecture-checkpoint/v1`: final Orchestration Release `--no-restore` build passed with SDK 11.0.101, 0 errors/2650 warnings. Reopen returns a separately decoded plan, freezes projection/root collection surfaces and requires a complete byte-identical re-encode. First pre-freeze compile passed but is superseded. Deep copying is not atomic against concurrent mutation; runtime reopen, independent equivalence, publication authority and caller/batch outcomes remain NotRun. See [07-architecture](07-architecture.md) and [inventory](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/architecture-owned-reopen-20261225/inventory.json>).

## SEM typed BIR / HB Host deadline / H2 context · 2026-12-25

- SEM typed BIR ingress copy · `MemoryBoundaryCheckpointCodec.Decode` checks cancellation before, during each 64 KiB copy chunk, and after the copy under its existing 16 MiB bound. Frontend.Roslyn Release `--no-restore`, SDK 11.0.101, net11.0, RID unset: exit 0, 0 errors, 3006 warnings. Runtime cancellation, concurrent mutation, schema-byte compatibility and semantic equivalence remain NotRun. See [06-semantics](06-semantics.md).
- HB original attempt deadline `local-original-attempt-deadline-20261225-01` · Release `--no-restore`, SDK 11.0.101, net11.0, RID unset, `EnableBridgeHwirLegacyFixtures=false`: first build failed CS0136 (`remaining` local collision); after rename to `initialBudgetRemaining`, retry exited 0 with 0 errors/5 CA1416 warnings. The original fixed UTC timestamp is carried, while the monotonic `Stopwatch` start and remaining-budget cancellation govern Host lifetime. UTC and monotonic representations can differ slightly at the expiry boundary; the downstream UTC value cannot extend Host lifetime. Runtime expiry during setup/resume and end-to-end Studio callback timing remain NotRun. See [04-host](04-host.md).
- H2 independent context · Studio strict `csc-input-projection/v1` reader remains BuildConfirmed only, not ReaderReady. There is no production caller, callback/request envelope or independent ExpectedContext source; approved tool/runtime and same-attempt raw inputs are missing. The plan is non-authoritative and no writer is active. Runtime staging/compiler launch, grammar/path equivalence and cleanup remain NotRun. See [Studio handoff](handoff-studio.md).

## SEM freeze / H2 direct ExpectedContext · final update · 2026-12-25

- SEM projection freeze · Final Orchestration Release `--no-restore` passed with SDK 11.0.101: exit 0, 0 errors/2650 warnings. First build failed CS1503 on the ordered-map helper type. The type correction passed in an intermediate build, but that output was superseded after review found comparer-thrown cancellation could be wrapped; final code uses token-polling merge sort. No schema, pins or new caps. Intermediate arrays still scale with current projection sizes; same-count concurrent mutation is non-atomic. Runtime cancellation, mutation outcomes, exact byte compatibility and semantic equivalence remain NotRun. Final inventory: [inventory-final.json](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/sem-projection-cancel-freeze-20261225/inventory-final.json>).
- H2 strict reader · BuildConfirmed only, still not ReaderReady. The direct ExpectedContext has no production source/caller, and the callback/request envelope plus approved same-attempt raw/tool/runtime inputs are missing. The plan is non-authoritative; no writer is active. Runtime staging/compiler launch, grammar/path equivalence and cleanup remain NotRun. See [Studio handoff](handoff-studio.md).

## 2026-12-26 · Repair26 · изолированные копии · редактор Core docs

Подготовлены шесть патчей для H2, R1/R2/X2, U3/P2, SEM1/SEM2, A1 и V1. Результаты сборок относятся только к изолированным копиям. Оригинальные checkout не изменены.

Core f90cf480b9fb8763def171ef6c4dac4bd6a73f92, HB 7ad54033173b6ed54ea01b9980ee511544235ba5, Studio 50bcd2d48fc17e47c7f9d58bf7f0946dc1e5b4ac. На старте у Core локально изменён промпт Core-Studio-HWBridge, у Studio пять файлов Actual8080, HB чист. Владельческие деревья Desktop доступны только для чтения.

Core · SDK 11.0.101, net11.0, RID unset. dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -m:1 -p:UseSharedCompilation=false --nologo · exit 0, 2981 предупреждение. CircuitWeave.Orchestration.dll 1363456 байт, SHA-256 FA6CA88FBCA4459B161097E155EC3A9FB31581936963CC8B49B38AE0D9F0175B. Итог retention/build3.log уточняет ранние статусы только для копии Orchestration с R1, SEM/A1 и V1. Reopen.cs в сборку не входит.

HB · SDK 11.0.101, net11.0, RID unset. После отказа доступа к registry в telemetry повтор с DOTNET_CLI_TELEMETRY_OPTOUT=1 и DOTNET_NOLOGO=1 прошёл. dotnet build CSharpCapture\HardwareBridge.CSharpCapture.csproj -c Release --no-restore -p:EnableBridgeHwirLegacyFixtures=false -p:UseSharedCompilation=false --nologo · exit 0, 6 CA1416. HardwareBridge.CSharpCapture.dll 1604608 байт, SHA-256 955ECC586F4ADB44313A7D465B84ED20E581A70438C30866E3E336DD9EF5C2D0.

Studio · SDK 11.0.101, net11.0, RID unset. dotnet build src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj -c Release --no-restore -p:UseSharedCompilation=false -m:1 · exit 0, 0 предупреждений. CircuitWeave.Studio.Integration.dll 2727936 байт, SHA-256 5FCC4358840A7474A9E1E9C15DC43676DC6269490D17C1D94A162BA3B3300469. Это уточняет раннюю запись BuildNotRun только для копии Integration.

Для Core CLI и Studio ToolProviders с BridgeLocalPublicationV2=true владелец deployment должен дать согласованные BridgeCaptureAssembly и независимый BridgeCaptureAssemblySha256. HB/Host должен предоставить исходный live handle, активную input lease и утверждённые отдельно scalar selection bytes/SHA. Требуются fresh/resumed comparison, CAS receipt и restart recovery той же попытки. Для packed нужны утверждённые producer/actor/SDK inventory и независимый ExpectedContext. Runtime, отказные сценарии, CAS, durable ACK и PQ остаются NotRun. Новых invocation/attempt/claim, lease и revision нет.

Архив по ссылке индекса docs/roadmap/archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md отсутствует как в Core, так и в CWLEGACY/currentSave/CircuitWeave-main по тому же пути. Владелец Core должен предоставить проверяемую копию архива с относительными путями. Полная сверка acceptance заблокирована.

Корень evidence C:/Users/Yuriy/Documents/ChatGPT/CircuitWeave/TempEnv/Repair26. Preflight и pins находятся в каталогах retention, hb, capture, studio, core и variants рядом с соответствующими patch. Изменений схем, DTO и лимитов нет. Новых Integrated, ReaderReady или WriterReady нет. При несовпадении pins патчи не применять.

hb-h2-embed-join-20261226-01 v1 · HB. Для packed studio-sourcelink-capture-20261224-01 v1 и csc-input-projection/v1 в LocalCompilerHost.ValidateProjectionResult после всех ordered joins до argv проверяется однозначность original source и точное совпадение staged path, length и SHA у embeddedFile с source независимо от позиции /embed. Grammar и guards сохранены. Studio по-прежнему отказывает для имени с запятой. Нет независимого Host ExpectedContext. Реальное потребление Roslyn, логические пути и cleanup остаются NotRun.

HB · повторная сборка hb/hb.patch вместе с capture/capture.patch, SDK 11.0.101, net11.0, RID unset. dotnet build CSharpCapture\HardwareBridge.CSharpCapture.csproj -c Release --no-restore -p:EnableBridgeHwirLegacyFixtures=false -p:UseSharedCompilation=false --nologo -m:1 · exit 0, 6 предупреждений. HardwareBridge.CSharpCapture.dll 1605632 байт, SHA-256 C53F5533D1A0D3A96088B4976D5F6E379A789C709D41C07AA2B5AF39FB88F6FF. Для совмещённой копии действует этот pin. См. capture/build.log.

## 2026-12-26 · Repair26Live · Codex

Проверены исходные SHA-256 всех 21 файлов Repair26 и применены шесть production-патчей и документация в рабочих репозиториях. Прежняя отметка о работе только в копиях относится к предыдущему этапу. Core f90cf480b9fb8763def171ef6c4dac4bd6a73f92, HB 7ad54033173b6ed54ea01b9980ee511544235ba5, Studio 50bcd2d48fc17e47c7f9d58bf7f0946dc1e5b4ac с локальными правками. SDK 11.0.101, net11.0, Release --no-restore, без RID. Core CLI с Orchestration в штатной конфигурации 0 ошибок / 5943 предупреждения, HB CSharpCapture 0 / 6, Studio Integration 0 / 0. Evidence и инвентарь в C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/Repair26Live. Для отката исключить соответствующий diff до deployment, сохранив независимые правки.

H2: Studio сохраняет признак кавычек и допускает запятую в полностью заключённом в кавычки имени source и операнде /embed. Для source без кавычек Studio строже HB. Требуются независимый ExpectedContext и фактический проход. X2: default CLI исключает BRIDGE_PROJECT_PIN_V1, поэтому код Reopen остаётся NotRun. Нужны одобренная DLL с независимым SHA, исходная попытка, scalar approval и lease. Новых invocation, CAS, restart, durable ACK, equivalence и PQ нет. Отсутствующий архив и входы COST остаются открытыми.

## X2 → R1/R2 → U3 · повторная проверка

Production-пути сверены в Core CLI, HB Local admission recovery и Studio Integration. Новых правок production-кода нет. Выборочные Release --no-restore сборки HB CSharpCapture и Studio Integration прошли с 0 ошибок и предупреждений, SDK 11.0.101. Evidence в C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/Repair26Live/hb/build-x2r1r2-followup.log и TempEnv/Repair26Live/u3. Core CLI BRIDGE_PROJECT_PIN_V1 остаётся NotRun до предоставления deployment-владельцем утверждённой BridgeCaptureAssembly и независимого SHA-256.

Для resumed и lost ACK той же попытки HB/Host должен предоставить исходный live handle, активную input lease и утверждённые scalar selection bytes/SHA. Для U3 дополнительно требуются независимый ExpectedContext и Host-owned secure authority-key provider с контрактом custody, rotation и recovery. Исторический ordinary Local проход сохраняет статус в пределах своих pins. Новых CAS, restart recovery и durable UI ACK в этом проходе нет.

## ST03/A1 · rootBinding recheck · 2026-12-26

Studio P/ST согласовала форму `candidateArtifact` и context hash/revision поля как Proposed. Пять envelope roles включают normalized `cw-int07-hwir-after`; full `cw-int09-hwir` закрепляется шестым pin. Authoritative selected-root resolver, independent Host issuance/transport, same-commit snapshot/manifest receipt и approved codec assemblies отсутствуют. Reader-first не пройден, поэтому producer supplements не включены. Production source/build/runtime не менялись в этом проходе. См. `handoff-core-hb.md` и `handoff-studio.md`.

## ST03/05/06/07 continuation · Studio response recorded · 2026-12-26

At Core `f84f47e9a04becaa9ba5209daef03706b0db835b`, Studio `6327f4a07e8da16723dea60a3523bf2a98a9b579`, and HB `ec0215926494728ac4f7ed998849c5e8335571df`, scoped production paths are clean. Studio's matching response is appended to the Studio-root `handoff-studio.md`: candidateArtifact and separate root/snapshot/manifest/revision context fields are accepted as Proposed field names, but authoritative root mapping, Host issuance/transport and approved codec pins remain unresolved. Studio policy-profile change has isolated Integration Release `--no-restore` evidence only; owner tree build/runtime not established. ST05/06 actual producer and verifier receipts are absent. ST07 run07 DEF 5,120,232 bytes exceeds both current 1,048,576-byte captured-output and 524,288-byte DEF caps; no cap or wire change was made. Reader-first and receipt joins remain blocked. No tests, smoke, restore, runtime or WinUI access occurred. Owner-specific inputs are listed in the matching Studio response and Core `AUD-N15–18 / ST07` entry.

## COST Csc counters / ST09 packed-v3 · 2026-12-26

HB `CompilerJob` now emits usage into the existing Local execution JSON after confirmed Csc-job drain: Job Object class 8 CPU and I/O counters plus class 9 peak job memory. This scope covers Csc and contained descendants only; it is not the approval actor or total Host attempt. HB CSharpCapture Release `--no-restore` passed with 0 errors/6 CA1416; exact assembly pin and contract boundary are in `handoff-core-hb.md`. Runtime and comparable cohort remain NotRun because approved graph provider, durable authority/project context/predecessor and paired baseline/follow-up pins are missing. Studio's latest P1/P2 reply is for applied-run/v2 Local/H1 candidate, not packed applied-run/v3. Outer manifest schema/roles/cap/transport, production Host caller, independent ExpectedContext, exact six committed pins and same-attempt join remain blocked on Host/Studio/deployment inputs. CandidateOnly is unchanged.
