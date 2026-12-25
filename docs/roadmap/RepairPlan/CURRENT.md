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
