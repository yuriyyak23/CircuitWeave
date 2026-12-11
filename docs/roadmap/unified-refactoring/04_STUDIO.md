# 04. CircuitWeave.Studio — пофазный план

Владелец Studio, не TraceWeave-Studio. [Общий план](README.md) · [политика](01_POLICY.md). Базовые документы: [general C# HLS import 01–07](https://github.com/yuriyyak23/CircuitWeave.Studio/tree/11a8d96772a7df53e84d81747cf1e70b5b226685/docs/roadmap/general-csharp-hls-import), [Studio/Core refactoring](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/11a8d96772a7df53e84d81747cf1e70b5b226685/docs/roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md), [blockers](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/11a8d96772a7df53e84d81747cf1e70b5b226685/docs/current/BLOCKERS.md).

## Свежий 8080 Studio loader маршрут · 2026-12-11 · CandidateOnly

На SDK `11.0.101` harness build/run завершились с кодами 0/0. Обычный non-WinUI `StudioWorkspaceLoader` загрузил свежий Core run `20261211T013142016Z-906f243406f241928666f7b71c2d6182`, selected top `module:get_low_u16`, результат `StructuralOnly`. [Studio project](../../../../CircuitWeave-Studio-main/artifacts/csharp-hls/actual8080/20261211T013142016Z-906f243406f241928666f7b71c2d6182/prototype-candidate-r2/studio.project.json): 13,725 B / SHA-256 `f0b135acce9910e0e7b94178f36ff8d044f900d497f8b49d19bb903ba36c3b17`; Studio-owned pointer-last [transaction receipt](../../../../CircuitWeave-Studio-main/artifacts/csharp-hls/actual8080/20261211T013142016Z-906f243406f241928666f7b71c2d6182/prototype-candidate-r2/artifacts/getlow-f0d01c272fd24968abc77ce2f1f5d553/studio-candidate-bundle-receipt.json): 12,459 B / SHA-256 `035a4afc39509b7d4417db62b0eff9b8b4117c9b35281e38ff58df32a47ebb3a`; separate [loader verification receipt](../../../../CircuitWeave-Studio-main/artifacts/csharp-hls/actual8080/20261211T013142016Z-906f243406f241928666f7b71c2d6182/studio-loader-verification-receipt.json): 2,425 B / SHA-256 `d3e3ebac78d67c0df8e8729fa2366c68209297e87f27945b4088f4451cff2441`.

All 39 manifest artifact size/SHA checks passed. The bundle records 9 exact Csc Compile rows (60,983 B), including two run-bound generated rows; the 9-file / 60,777 B source snapshot is preserved separately. The ephemeral RTL preview pin passed and was not persisted. Cancellation and source/RTL pre-commit mutations preserved the last-good pointer; copied/tampered RTL and source were refused. Bounded RTL verification is `CandidateOnly`, `PASS-GETLOW-65536` over 65,536 values; receipt SHA-256 `579a7ae5cfc095367d183bd3825ca945708234bbc11d582af040b1505da06656` (2,499 B).

This does not use or establish the Core strict publisher: Studio transaction is CandidateOnly. Keep `sourceRevision=NotEstablished`, canonical HWIR `NotRun`, validator digest `NotEstablished`, Source→RTL `Unmapped`, `sdkClosureComplete=false`, Core producer/atomic receipts `EvidenceUnavailable`, and native GUI `NotRun`. The prior section’s 2026-12-10 loader evidence remains historical and scoped to its exact run and bytes. This completes the non-WinUI ordinary-loader check for the current candidate only; it does not close native GUI or Qualification gates.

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
- [x] Ограниченный r6 `CandidateOnly` пакет содержит exact source-bound HWIR и фактически эмитированный RTL; свежий Studio sandbox recheck прошёл через обычный `StudioWorkspaceLoader`, сверил 26 artifact pins и проверил pointer-last, cancellation, mutation rollback и corruption refusal. Это Studio-owned transaction, не Core producer/atomic receipt и не U3 admission ([Core STATUS](../../current/STATUS.md#r6-source-bound-canonical-hwir-and-fresh-isolated-rtl--2026-12-10-candidateonly), [Studio STATUS](../../../../CircuitWeave-Studio-main/docs/current/STATUS.md#isolated-current-tree-r6-loader-recheck-r2--2026-12-10)). Результат остаётся `CandidateOnly`; request mode prebinding и `sourceRevision` — `NotEstablished`, Source→RTL — `Unmapped`.
- [ ] Для принятого producer route выполнить [ADR-0023 U3 boundary](../../adr/ADR-0023-validation-modes.md#proposed-u3-prototype-materialization-and-studio-bundle-boundary--owner-review-pending): согласовать requested/effective mode до наблюдения, версию и роли, exact sources, HWIR/validator digest, выбранный top, Core producer receipt и сохранение прежнего workspace. Core/Studio V2 reader pair пока проверяет только byte-identical `SyntheticFixtureOnly`; writer/host и production admission не подключены. Reader и общие fixtures должны предшествовать writer/host.
- [ ] Просматривать candidate HWIR и RTL при отсутствии полного retained package, signed verification или source→RTL mapping. Не строить фиктивную карту: Unmapped / NotRun / NotEstablished видны по отдельности. Для не созданного RTL показывать диагностический результат и доступный HWIR.
- [ ] UIv2 project button: успех только после loader commit; previous workspace остаётся при refusal/cancel/error; при параллельной загрузке stale result не заменяет новый. P/E/Q результаты изолированы по session/publication IDs, не смешивать кэш.
- Выход: non-WinUI consumer tests и отдельный native GUI проход реального 8080, exact selected top, свежий manifest и RTL candidate. Неполный proof package не мешает просмотру; wrong digest/role/root, traversal, stale publication и attempted Verified — отказ. Не считать non-WinUI smoke native GUI.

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

## Studio candidate pre-UI reader recheck · 2026-12-09

Studio Integration now has an additive v1 reader for a caller-pinned exact-run CandidateOnly projection over the existing Roslyn handoff and Csc source inventory. It is pre-UI only: the current UIv2 acceptance model has no standalone CandidateOnly view, and the ordinary `studio.project.json` loader continues to refuse raw handoff bytes. The exact-run smoke passed 20 checks, including wrong run/request/handoff pins, version, promoted status and path, plus refusal/cancel last-good preservation. This is a reader/contract fixture, not a U3 load or publication result. Fresh canonical HWIR, RTL, atomic publication and ordinary loader remain `NotRun`.

## Exact-run Candidate join boundary · 2026-12-10

Core's exact r6 run now has a same-run source-bound CandidateOnly HWIR/MLIR/RTL derivative; the emitter and independent verifier receipts are pinned in the Core producer contract and current STATUS. Studio separately published a 26-artifact CandidateOnly bundle with pointer-last transaction and replayed the ordinary `StudioWorkspaceLoader` successfully, including corruption refusal and cancellation/mutation preservation of the prior publication. This is Studio-owned evidence only: Core producer admission and Core atomic publication receipts remain `EvidenceUnavailable`; the earlier pre-UI reader still refuses raw handoff bytes. Source→RTL remains `Unmapped`; native GUI gate remains `NotRun`; no U8 qualification is established. See the [r6 evidence index](../../../CircuitWeave-Studio-main/samples/HybridCPU/Intel8080-current-evidence-v1.json) and [Core STATUS](../../current/STATUS.md#r6-s0-replay-and-studio-candidateonly-derivativebundle-recheck--2026-12-10).
