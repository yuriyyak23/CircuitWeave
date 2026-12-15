# 04. CircuitWeave.Studio — пофазный план

**U3 / V2-PUBLISH-01 · r10.** [Проверены два независимых managed-сценария](../../current/STATUS-recheck-2026-12-14-r10.md). CW-INT-09 сохраняет прежний указатель при отказе и отмене. В Studio девять проверок подтвердили отказ для raw handoff и сохранение последнего принятого workspace при отказе и отмене. Сквозная публикация Actual ADC и native GUI остаются NotRun.

**U3 / V2-PUBLISH-01 · 2026-12-15 recheck.** Core CW-INT-09 now cancels during a real staged payload and confirms unchanged last-good manifest bytes plus staging cleanup ([R63](../../current/STATUS-recheck-2026-12-15-r63-publisher-last-good-cancel.md)). The ordinary UIv2 loader replay passed 19 refusal/cancellation-retention checks ([Studio r5 receipt](../../../../CircuitWeave-Studio-main/docs/current/STATUS-recheck-2026-12-15-ui-v2-last-good-r5.md)). These are independent publisher and consumer checks; a fresh same-run producer→Design Set→loader handoff and durable Studio pointer transaction remain `NotRun`/`NotEstablished`, as do Actual ADC and native GUI.


Владелец Studio, не TraceWeave-Studio. [Общий план](README.md) · [политика](01_POLICY.md). Базовые документы: [general C# HLS import 01–07](https://github.com/yuriyyak23/CircuitWeave.Studio/tree/11a8d96772a7df53e84d81747cf1e70b5b226685/docs/roadmap/general-csharp-hls-import), [Studio/Core refactoring](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/11a8d96772a7df53e84d81747cf1e70b5b226685/docs/roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md), [blockers](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/11a8d96772a7df53e84d81747cf1e70b5b226685/docs/current/BLOCKERS.md).


[Отчёт U4/S1](../../current/U4-20261213-mlir.md) разделяет исторический GetValue r3 и текущий диагностический Csc. Для U3-ST1 повторить загрузку только на новом immutable Design Set после сверки identities. U3-ST2 остаётся отдельной проверкой.

## Текущий handoff

Свежий Csc r3 — диагностический upstream проход. Для него U2, HWIR, RTL, свежий штатный loader и native GUI gate остаются **NotRun**. Studio Integration повторяет U3 на свежем producer bundle с approved reader contract, точным run/request join, выбранным top, проверяемыми bytes и receipt. Отказ и отмена должны сохранять последнюю публикацию. [Core STATUS](../../current/STATUS.md) · [Studio STATUS](../../../../CircuitWeave-Studio-main/docs/current/STATUS.md).

## Runtime и UIv2 lifecycle recheck · 2026-12-14

На Studio HEAD `b782acda82c23d69aee692152b20397c485bd2cb` запущен штатный read-only runtime audit: `pwsh -NoProfile -File samples/HybridCPU/Verify-And-RepairRuntimeTools.ps1 -ReportPath C:\Users\Yuriy\Desktop\CircuitWeave-main\TempEnv\runtime-audit-current-child\report.json`. Exit `2`, `overall=BlockedOrEvidenceUnavailable`, `repairRequested=false`, `repairApplied=false`; report SHA-256 `57446D2F2271FE237752253201417CAE752F9DDA28A1F8EEDCC087A391A27F29`. Точный отчёт находится в Core `TempEnv`, runtime bytes и pins не менялись. Запуск того же скрипта через Windows PowerShell завершился exit `1`, так как `System.IO.Path.GetRelativePath` отсутствует в этой версии PowerShell; используйте PowerShell Core (`pwsh`).

Source review UIv2 на Studio HEAD `e2b6b54a6d8a35432be6cdf6edc608873ad8d2cb` подтверждает ветви сохранения accepted workspace при отказе и отмене. Свежий r5 replay подтвердил in-memory session retention через штатный `ReadOnlyProjectGateway`/`StudioWorkspaceLoader` на ранее опубликованном CandidateOnly GetHigh bundle. Это не был свежий совместный publisher→loader запуск; для него нужен свежий совместимый Core Design Set с approved reader contract и точными request/top/artifact pins. Долговечный Studio pointer API на этом маршруте также не установлен. Native UI acceptance остаётся отдельной проверкой.

## Proposed multi-output ALU candidate handoff · 2026-12-13 · NotRun

The synthetic multi-output `hwir/v0.1` project has now passed the ordinary file-only loader as `StructuralOnly` (225 graph nodes, one artifact, no captured sources or RTL). The current-source replay pins Studio HEAD `a3a50dbb7b66cbd9a1fa44f53b98618ecf02c12b` and Core HEAD `0a18f23219641abf52ecdeb1cf1ec36ac94430fa`; its [receipt](../../../../CircuitWeave-Studio-main/artifacts/csharp-hls/synthetic-multiresult-20261213/current-loader-run-r1/receipt.json) is 2,009 B / SHA-256 `f8c09ee5f6cd54efebd0fcc002dcf1f85920f5321863c3b6ebdbefbd58eda903`, with a 113-file [input inventory](../../../../CircuitWeave-Studio-main/artifacts/csharp-hls/synthetic-multiresult-20261213/current-loader-run-r1/input-inventory.json) of 42,064 B / `4d37262818ef17fb10224c110edd89611ac8b8112410642d9678be0123bde50a` and a 220 B [run log](../../../../CircuitWeave-Studio-main/artifacts/csharp-hls/synthetic-multiresult-20261213/current-loader-run-r1/outputs/run.log) / `1a5ebaada9fc3965f6e4506be38e6f58a5f1854cddf32a62c00007ba7acedc7c`. The inventory pins the exact project/HWIR bytes, probe sources, and the non-WinUI Integration/Contracts/Model/Traces dependency sources and run assets; all 113 input rows rehashed with zero mismatches.

This remains a synthetic capability check, not a source-bound emu8080 ALU candidate. Actual `Ops.ADC` equivalence, RTL emission, source→RTL lineage, Core atomic publication, refusal/cancel preservation of a durable publication, and full ALU candidate import remain `NotEstablished`/`NotRun`; the complete ALU Studio handoff stays open. Once an exact multi-result Core candidate, validated canonical HWIR, pinned RTL and run-specific ToolBridge/verifier receipts exist, assemble a separate immutable project with selected top and an inventory binding every source, intent/companion, HWIR, RTL, receipt and vector artifact by length and SHA-256. Exercise only the ordinary non-WinUI UIv2 loader; a successful load establishes `StructuralOnly`, not producer admission, source→RTL lineage or an atomic Core publication. Add refusal and cancellation checks against a last-good publication and verify that its durable pointer and bytes remain unchanged; existing in-memory retention checks do not prove this durable property. Native GUI stays `NotRun`. Existing GetLow/GetValue/GetHigh projects and loader results are run- and byte-scoped and must not be reused for this ALU slice. See [HardwareBridge ALU gate](02_HARDWAREBRIDGE.md#proposed-8080-multi-output-alu-toolbridge-gate--2026-12-13--notrun), [Core ALU TODO](03_CIRCUITWEAVE_CORE.md#prototype-todo--bounded-8080-alu-with-flags), and [ADR-0029](../../adr/ADR-0029-bounded-multi-result-combinational-lineage.md); none of these proposals implies owner approval.

## Synthetic ALU experiment inspection in ordinary UIv2 · 2026-12-14 · `U4/S1` · `SyntheticOnly`

The ALU8080 sample now includes the `experiment-manifest.json` and all 12 referenced artifacts in its ordinary `cwstudio.project/v1` inventory. `StudioWorkspaceLoader` validates manifest fields and binds each row to the already captured project bytes; UIv2 Overview shows ordered relative artifact paths, checks summary, validator/request/manifest digests, selected top, modes and status axes. SDK `11.0.101`; focused non-WinUI smoke passed 21 checks, targeted UIv2 project build exited `0` with 0 warnings/errors. The [r2 receipt](../../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261214-uiv2-alu-experiment-inspection-r2/receipt.json) binds the project and source inputs and run logs. Graph trust remains `StructuralOnly`; sample qualification is `CandidateOnly`, admission `NotAdmitted`, actual ADC `NotEstablished`, Source→RTL `Unmapped`.

This closes the sample's experiment-manifest inspection gap. It does not import an Actual8080 ADC design or close source-bound U3: fresh actual U2/Csc capture, BIR/HWIR/RTL production, Core atomic publication, durable last-good transaction and native GUI remain `NotRun`/`NotEstablished` as scoped in [Studio STATUS](../../../../CircuitWeave-Studio-main/docs/current/STATUS.md) and [Core STATUS](../../current/STATUS.md).

## UIv2 coordinator boundary · U7-ST

A source check in the Studio UIv2 checkout confirms existing owners for build orchestration (`CSharpHlsBuildCoordinator`), workspace loading (`WorkspaceLoadCoordinator`), reload (`StudioWorkspaceReloadCoordinator`), cancellation grouping (`OwnedOperationGroup`) and accepted state (`AcceptedWorkspaceState`). This confirms reusable ownership primitives exist. The audit's proposed Prepare→Approve→Execute→Validate→Deliver sequence is a review lens, not an accepted replacement API.

Track a bounded CW-INT/U7 comparison across direct request, capture and generator routes. Compare owner, generation/ticket identity, approval boundaries, cancellation through process cleanup, receipt/stage identity, validation, delivery, stale completion and last-good retention. Consolidate only if an exact behavior/contract duplication or mismatch is demonstrated on identical pinned inputs. Keep capture and producer permissions distinct. Retain the existing coordinators and legacy entry points until a scoped compatibility matrix passes. Test changed lifecycle rows selectively in non-WinUI UIv2 tests; native UI remains a separate gate.

## U0-ST — baseline и договорённость
- [ ] Зафиксировать Windows managed build, non-WinUI reader/host smoke, UIv2 native и внешние инструменты как разные ворота; текущие локальные и retained наблюдения не являются fresh 8080. Инвентарь WSL/изоляции/доступных tools, режимы отсутствия.
- [ ] Согласовать Core-owned policy contract и compatibility tests, не создавать самостоятельный compiler или verifier. Существующие загрузчики и строгие команды неизменны.
- Выход: матрица baseline и совместимости.

## U1-ST — выбор режима и управление запуском
- [ ] Wizard/host profile: Prototype, Engineering, Qualification, пояснение на русском и фактический предел результата. Предлагать Prototype для новой локальной экспериментальной сессии; явный выбор до запуска. Qualification не переключается автоматически при ошибке. UI может запросить дополнительные проверки, но не отключить обязательные semantic/integrity/security.
- [ ] Передавать mode/policyVersion в согласованный Core route, получать effectiveMode и check results, фиксировать в session; неизвестная версия или несовпадающий режим — отказ, старый host не должен незаметно исполнять relaxed profile.
- [ ] Локальная свежесобранная версия Core/HB допускается в P с автоматической регистрацией фактических SHA; E snapshot lock; Q утверждённые host pins. Не ослаблять OS isolation, limits и explicit tool launch.
- Выход: UI/host unit tests для выбора, legacy profile, unknown mode, attempted promotion, refusal Q без fallback, cancellation.

## U2-ST — входы проекта (import phases 01–03/07)
- [ ] .sln/.csproj, TFM/configuration, выбранный root и external intent, доступные реальные capture facts; предупреждения неполной цепочки SDK/approval не прячут отсутствующие references или generated code. Не исправлять самостоятельно граф MSBuild или source map.
- [ ] Отображать per-node diagnostics, actual versions, dirty state и snapshot identity; action restore/capture только по явной команде в безопасном окружении. Не объявлять отсутствие генератора по факту его незапуска.
- [ ] Core owns Roslyn compilation, exact symbol binding, semantic admission and lowering. Studio показывает captured source and producer-owned results; syntax coloring/navigation не превращаются в второй semantic frontend. Не вычислять эффекты, aliasing, schedule или source→RTL mapping из текста C#.
- Выход: свежий P 8080 request передан в Core и отражён в UI, либо сохранён точный отказ. Нужен HB U2 и Core U2.

## U3-ST — публикация и просмотр M8-P (import phases 04–06; M6-P verification по запросу)
- [ ] CSharpHlsProducerReceiptReader и CSharpHlsPublicationHandoff: versioned P envelope через обычный StudioWorkspaceLoader, сохраняющий manifest integrity, role/kind/root/top, atomic revision guards; не вводить второй permissive loader.
- [x] Ограниченный r6 `CandidateOnly` пакет содержит exact source-bound HWIR и фактически эмитированный RTL; свежий Studio sandbox recheck прошёл через обычный `StudioWorkspaceLoader`, сверил 26 artifact pins и проверил pointer-last, cancellation, mutation rollback и corruption refusal. Это Studio-owned transaction, не Core producer/atomic receipt и не U3 admission ([Core STATUS](../../current/STATUS-archive-2026-12-14.md), [Studio STATUS](../../../../CircuitWeave-Studio-main/docs/current/STATUS-archive-2026-12-14.md)). Результат остаётся `CandidateOnly`; request mode prebinding и `sourceRevision` — `NotEstablished`, Source→RTL — `Unmapped`.
- [ ] Для принятого producer route выполнить [ADR-0023 U3 boundary](../../adr/ADR-0023-validation-modes.md#proposed-u3-prototype-materialization-and-studio-bundle-boundary--owner-review-pending): согласовать requested/effective mode до наблюдения, версию и роли, exact sources, HWIR/validator digest, выбранный top, Core producer receipt и сохранение прежнего workspace. Core/Studio V2 reader pair пока проверяет только byte-identical `SyntheticFixtureOnly`; writer/host и production admission не подключены. Reader и общие fixtures должны предшествовать writer/host.
- [ ] Просматривать candidate HWIR и RTL при отсутствии полного retained package, signed verification или source→RTL mapping. Не строить фиктивную карту: Unmapped / NotRun / NotEstablished видны по отдельности. Для не созданного RTL показывать диагностический результат и доступный HWIR.
- [ ] UIv2 project button: успех только после loader commit; previous workspace остаётся при refusal/cancel/error; при параллельной загрузке stale result не заменяет новый. P/E/Q результаты изолированы по session/publication IDs, не смешивать кэш.
- Выход: non-WinUI consumer tests и отдельный native GUI проход реального 8080, exact selected top, свежий manifest и RTL candidate. Неполный proof package не мешает просмотру; wrong digest/role/root, traversal, stale publication и attempted Verified — отказ. Не считать non-WinUI smoke native GUI.

Проверка GetValue r3 подтверждает только in-memory retention после отказа/отмены ([48-check receipt и детали](../../current/STATUS-archive-2026-12-14.md)). Для этого consumer route [`StudioWorkspaceLoader.OpenAsync`](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs#L57) использует временный read-only root, а [`AcceptedWorkspaceState`](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/State/AcceptedWorkspaceState.cs#L32) хранит принятое состояние только в памяти; durable pointer/commit API не подключён. Поэтому disk/pointer last-good gate остаётся `NotRun` из-за отсутствующей возможности, а не неуспешной транзакционной проверки. Владелец: Studio UIv2 workspace-persistence owner. Условие повтора: предоставить durable pointer/commit API и ordinary-loader contract, затем проверить refusal/cancellation на свежем r3, сравнив предыдущий pointer и точные опубликованные байты. Core atomic publication — отдельный producer gate: `CWHLS1017`, `HWI0301` и отсутствие требуемого Prototype isolation receipt сохраняют его в `NotRun`.

## U4–U6-ST — восемь стадий и семантические срезы
| Стадия | Задачи и границы |
|---|---|
| 01 Sources | Actual captured sources, roots, CFG/callgraph, scope и причины unsupported; частичный mapping не достраивать |
| 02 Bindings & IP | Intent, версии, hard constraints/objectives/preferences, IP width/timing/clock/memory contracts; запрос изменения → новая Core build |
| 03 HWIR | Behavioral/effect/schedule/structural views только из producer-owned versioned Core artifacts; Studio может строить отображение и навигацию, но не восстанавливает семантику из C# и не пересчитывает schedule. Graph/diagnostics и точный source link только где они закреплены |
| 04 Optimization | Schedule Explorer, resources, pass journal, alternatives и объяснения infeasible; estimated/actual отдельно |
| 05 SystemVerilog | Producer-owned Design Set, exact top, include/define/unit ordering; missing RTL не скрывает HWIR |
| 06 Simulation | Выбор Golden/HWIR/RTL/device по capability, общие stimuli и trace relation; независимость наблюдений |
| 07 Verification | V0–V7, scope, контрпримеры, NotRun/Refused/Passed; подпись и independent evidence только если фактически проверены |
| 08 Physical Design | Явный target/constraints/tool availability, measured/estimated PPA и scoped outcome; не повышать report-only |

U4 зависит от CW S1/S2, U5 от CW S3–S5, U6 от CW S6/S7, только для соответствующих viewers. Структурный дизайн не нуждается в фиктивных behavioral/schedule stages. Не обязывать пользователя проходить все восемь стадий для просмотра. Внутренний Behavioral IR и effect/temporal model остаются Core design work, не публичным Studio API; вопрос о дополнительной versioned projection и её стабильности проходит через существующую ADR-последовательность. До такого решения неизвестное обязательное schema отказывается, а отсутствующая необязательная view обозначается unavailable.

## U7-ST — Engineering, жизненный цикл и производительность
- [ ] Replay фиксированного снимка, режим/lock/version compatibility, cold/warm load, large graph paging, repeated/cancelled runs; no mixed publications. Время loader/render/replay отделять от Core capture, lowering, emitter и verification.
- [ ] M9: Starting→Running→Cancelling→CleaningUp→terminal, gate до фактического завершения process tree и cleanup. Progress из telemetry, иначе indeterminate; timeout/refusal честны. Безопасность внешних инструментов одинакова в P/E/Q, не запускать их автоматически из неподтверждённого файла.
- [ ] M10/M11/M12: DSE, сравнение scoped alternatives, schedule explorer и общий simulation workspace, кэш чтения по immutable IDs, никаких синтетических метрик PPA. M14 Windows/WSL capabilities registry, tool unavailable NotRun.
- Выход: повторяемые тесты producer/consumer, lifecycle negative, stale/corrupt/mixed inputs, explicit external action и actual exit. Benchmark указывает точные fixture/source bytes, revision, profile, tool identity, cold/warm scope и измеряемую границу; correctness/equivalence результаты не подменяют производительность и наоборот. Замер времени без фиктивной оценки ускорения.

## U8-ST — Qualification
- [ ] Утверждённый host profile, чистое deployment и проверенная custody/изоляция по существующим требованиям. Новый полный M6-Q/M8-Q handoff одного запуска и независимые Core receipts; Studio читает, не утверждает сама.
- [ ] Сопоставить evidence roles, digest domains и exact selection mapping. Не переносить старый GetLow proof или retained replay на новую publication. Target qualification отдельно по FPGA/ASIC и соответствующим native flows.
- Выход: точная ревизия, native UI и loader/security gates, scoped verification state. Q refusal не удаляет доступный предыдущий P workspace и не превращается в успех.

## Развёртывание

UI и reader сначала за выключенным новым маршрутом, paired fixture, реальный Core route, затем явный Prototype opt-in; старый strict профиль доступен всегда. Не менять Golden/producer artifacts на стороне UI. Все этапы — план, не отчёт о прохождении.

## Уточнение интерфейса и развёртывания

[07](07_EXECUTION_PACKAGES.md): U1-ST1 consumer-first, U3-ST1 ordinary loader, U3-ST2 actual native project-button. Legacy profile и публикации неизменны; новое окно может предлагать Prototype, но не повторять отказавший Q запуск скрыто. Producer echo effectiveMode/policyVersion, capability negotiation на каждой использованной границе; неподдерживаемая обязательная версия отказывает, optional projection unavailable. Пользователь выбирает дополнительные independent checks (simulation/formal/lineage) только как усиление; нельзя выключить exact top/role/byte/schema/semantics/security. Показать фактическое состояние каждой стадии и scope (HWIR-only, RTL NotRun, verification NotRun, partial source mapping); не блокировать просмотр валидного кандидата из-за отсутствующего независимого proof, но не открывать повреждённый bundle. Previous workspace неизменён при fail/cancel; P/E/Q session locks and cache isolation. Qualification в UI — запрос строгого процесса, не badge принятого оборудования.

[08](08_SEMANTIC_SLICES.md): показывать шесть orthogonal intent modes отдельно от трёх trust modes, constraints vs objectives/preferences, actual schedule/alias/memory model and counterexample только из versioned producer. Не пытаться вычислять hardware semantics в GUI. Stage 05→08 exact Design Set/top/current revision. Lifecycle и изоляция обязательны уже при первом P native tool launch (U3), U7 расширяет проверку: progress telemetry/indeterminate, cancellation holds gate through cleanup, bounded paging and accessibility. WSL alone not sandbox. Для physical P/E только видимый unqualified эксперимент; Q acceptance read-only authority.

## История

[Архив срезов и запусков](REFRACTORING_EVIDENCE_ARCHIVE_2026-12-13.md#04_studio). Архивные записи относятся к указанным в них входам и ревизиям.
