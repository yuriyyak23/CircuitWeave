# 05. Сопоставление планов и критерии исполнения

[Общий план](README.md). Новые U0–U8 описывают порядок рефакторинга, а не новые номера исходных требований. P0–P10 исторических milestones, P00–P14/P15 пакеты и Studio P0–P10 — разные пространства имён. Аналогично M0–M14 modernization и M0–M5 из CW-INT cross-project acceptance — не одно и то же. Текущие реализации и evidence смотрите в [Core STATUS](../../current/STATUS.md); эта таблица сохраняет source-ID traceability, а не дублирует receipts.

## Внешний архитектурный обзор 2026-12-11

Обзор является design input и не задаёт проектных разрешений, принятых ADR или новых acceptance IDs. Его рекомендации распределены по существующим фазам и срезам, чтобы сохранить общий backlog и исходные owners.

| Рекомендация обзора | Существующий scope | Условие прослеживаемости |
|---|---|---|
| Внутренний Behavioral IR с typed values, CFG/SSA, source origins и effects до выбора hardware resources | Core Phase 01, U4, S1/S2, CW-INT-06 | Внутренний экспериментальный boundary; фиксировать exact symbols, conversion/width/signedness/overflow, dominance, block arguments, effects/faults и typed refusals. Неподдержанная операция должна давать typed refusal без неявного fallback. Публичный HWIR contract не меняется автоматически. |
| Постепенная миграция shape recognizers и единая operation-semantics model | U4, S1/S2, CW-INT-06, Phase 01 | Новый general case должен компилироваться через общую семантику; optimization recognizers не определяют полноту admission. Оставшиеся method-specific routes явно ограничены compatibility, intrinsic/IP или оптимизацией и имеют parity/refusal coverage. |
| Границы Capture → Roslyn → Behavioral IR → temporal/scheduling → Structural HWIR/CIRCT → independent verification → Studio | Phase 00/01/04/05, U0/U4–U7, S0–S8 | Семантические решения и admission остаются в Core, фактическое окружение компиляции — в capture, время/ресурсы — в отдельном temporal/scheduler contract, materialization — в HWIR/backend, проверка — независимой, Studio — consumer. Это proposal о существующих границах, не новый public IR/API или принятое перераспределение ownership. |
| Порядок C# effects, regions/alias, guards and fault-aware speculation | Core Phases 02/03, U5, S3/S4, ADR-0020/0021 | Зафиксировать observable order, alias/memory effects и fault domain до lowering. ADR-0021 ROM scope остаётся future profile; guard lowering требует equivalence fixtures. |
| Общие backend primitives при отдельных admission, provenance, resource budget и status contracts | Phase 05, U6, CW-INT-08 | Операционное parity перед удалением старого lowering; shared implementation не меняет strict binder, validator, CandidateOnly boundary или P02/P06 authority. |
| CIRCT SSP/API как feasibility, scheduling and benchmark pathway | Phase 04, U5, U6-CW-H/IP | Версия инструмента и формат задачи pin; независимый verifier проверяет ограничения и решение. CLI, library API и SSP interchange сравниваются как варианты исследования, не как существующая поддержка. |
| Generalization corpus с эквивалентными C# shapes и non-8080 composition pairs | Phase 07, U7-E1, S8, M6/M7 | Каждый profile содержит supported/refused scope, independent oracle, boundary/mutation cases и отдельный не-8080 пример; RTL одного benchmark не закрывает profile. Сравнение форм сохраняет точные source pins и не требует равенства raw HWIR digests без соответствующего normalization contract. |
| Поэтапная миграция: pure scalar → CFG/SSA → finite loops → общие backend primitives → state/effects → memory/scheduling | Phase 00–05, U4–U6, S0–S7, CW-INT-06/08/13 | Существующие узкие recognizers/fixtures остаются compatibility baseline до parity; новый шаг требует scoped positive/refusal/mutation evidence. Порядок конкретизирует существующие фазы и зависимости, не объявляет их реализованными или принятыми. |

Детализация этого mapping находится в [Core plan](03_CIRCUITWEAVE_CORE.md), [исполнительных пакетах](07_EXECUTION_PACKAGES.md) и [семантических срезах](08_SEMANTIC_SLICES.md). Изменение приоритета не переносит implementation evidence, owners' review или qualification на этот обзор.

## Карта старых требований

| Исходная группа | Новые фазы | Что сохраняется |
|---|---|---|
| P0–P2 / WP01–03 / G0–G1 | U0–U2, U8 | source inventory, manifest/lock/resolver, exact symbol/body, строгий допуск |
| P3–P5 / WP04–07 / G2–G4 | U3–U6 | bounded Roslyn, HWIR/components, actual CIRCT |
| P6 / WP08 / G5 | U3 optional, U7, U8 | независимые Golden/RTL/formal и mutation, P02/P06 authority |
| P7–P8 / WP09–11 / G6 | U5–U6, U8 | scheduler, state, SRF, IP и temporal contracts |
| P9–P10 / WP12 / G8 | U6–U8 | CPU scalar slice, FPGA pilot, exact scope; ASIC отдельная цель |
| WP13 / G7 / .NET11 / P15 | U0/U7/U8 | действительный toolchain, CI, cache, source-anchored traceability |
| P00–P14/P15 | U0 regression, U1–U8 per scope | существующие adapters/test fixtures, сохранение evidence; P15 не заменён новым roadmap |
| CW-INT-01/02/03/04/05 | U0–U3, U8 | portable boundaries, graph transport, independent source verifier, composition root |
| CW-INT-06/07/08/09 | U3–U6 | general semantic frontend, pass planning, native RTL, candidate publishing |
| CW-INT-10/11/12 | U7/U8, U3 optional | independent inputs, native tools, immutable acceptance |
| CW-INT-13/14/15/16 | U5–U8 | state/CPU, mandatory isolation, FPGA/ASIC target gates |
| Automation seams S1–S3 | U0–U2 | cross-repo assembly, facts→verified source, manifest/coordinator |
| Automation seams S4–S6 | U3–U5/U7/U8 | frontend, passes/backend, independent proof |
| Automation seams S7–S9 | U3/U6–U8 | isolated EDA, physical provider, immutable stage DAG |
| M0 | U2 M0-P; U8 M0-Q | фактические inputs vs полная доказанная цепочка |
| M1/M2 | U4 + U3 scalar | semantic frontend и architecture levels |
| M3/M4/M5 | U5/U6 | time, memory, constraints/IP |
| M6/M7 | U3/U7/U8 | optional P observations, independent corpus, Q proofs |
| M8/M9 | U3/U6/U7/U8 | atomic Design Set, Studio, actual process lifecycle |
| M10/M11/M12 | U5–U7 | measured optimization, cache, profiles/simulation/DSE |
| M13/M14 | U6/U7 research/providers | ABI/CIL вне критического пути, capability-based tools |
| Semantic 00/01/02/03/04/05/06/07 | U0–U1/U4/U5/U5/U5/U3+U6/U7+U8/U4–U8 | A/B/T/M/S/H/V gates и S0–S8 сохраняют зависимости |
| EXT-00…08 / EXT-C00…11 | U0/U3/U6–U8 | external engines не владеют семантикой или доказательством |
| HB-INT-01…06, HB R01–R16 | U0–U8, [HB](02_HARDWAREBRIDGE.md) | capture/provenance, independent replay, portable build, publication |
| Studio import 01–07, Studio P0–P2 modernization и 8 views | U0–U8, [Studio](04_STUDIO.md) | intent/capture/frontend/publication/host/acceptance/HB; view stages не фазы U |

Исходные [P0–P10/G0–G8](../circuitweave/README.md), [CW-INT](../circuitweave/12_CW_INT_Execution_Packages.md), [M0–M14](../circuitweave/EXTERNAL_REVIEW_MODERNIZATION_2026-11-29.md), [semantic delivery](../hls-semantic-architecture/07_Delivery_and_Acceptance.md), [P15](../circuitweave/P15_Traceability.md) сохраняют исходные ID, область, старые receipts. Изменение — приоритеты и допуск кандидата; строгие acceptance критерии не удаляются. Не объединять численные исторические estimates в сроки нового плана.

## Сквозная матрица приёмки (режимная политика Proposed)

ADR-0023/0024 не приняты. Строки P/E/Q ниже — proposed decision rules, а не разрешённый producer/host режим. Локальные prototype tests/RTL/Studio loader могут дать scoped `CandidateOnly` evidence, но не закрывают policy admission или Q acceptance.

| Сценарий | P | E | Q |
|---|---|---|---|
| Корректный локальный SDK без owner pin, фактические inputs есть | CandidateOnly + warning | Только фиксированный совместимый session lock, scope записан | Refused до утверждения |
| sdkClosureComplete=false, но необходимые inputs определены | CandidateOnly + warning | Ограниченный replay, gap visible | CWHLS3011, без exact binding |
| Реальный SDK import/restore не разрешён | Refused для зависимого root | Refused | Refused |
| Фактический output генератора, нет подписи | CandidateOnly | Scope observation + input identity | Действующие signature gates |
| Необходимые generated sources отсутствуют / zero-output не наблюдался | Refused | Refused | CWHLS1017 |
| Wrong hash конкретного payload, unknown schema, ambiguous root, traversal | Refused | Refused | Refused |
| Неподдержанная C# или illegal HWIR/schedule | Refused для root | Refused | Refused |
| Нет полного retained handoff, валидная candidate publication | Viewer доступен, replay NotRun | Viewer доступен, gate по scope | Q replay/acceptance blocked, не повышать статус |
| Отсутствует изолированный native runtime | NotRun/Blocked для действия | NotRun/Blocked | NotRun/Blocked |
| Попытка повысить CandidateOnly через локальный hash или GUI | Refused | Refused | Refused без независимого решения |

### Контрольные точки выполнения

- [ ] U0: три актуальных локальных HEAD/dirty-tree records, toolchain/CI inventory и owner handoffs. Базовые SHA не означают completion; см. [Core STATUS](../../current/STATUS.md).
- [ ] U1: policy/paired-contract rollout, владельцы ADR-0023/0024 и совместимость со строгим legacy. Additive reader fixture exit 0 не закрывает writer, host или admission.
- [ ] U2: свежий b107 8080 restore/capture/Roslyn/S0 run уже имеет `CandidateOnly` evidence; `sdkClosureComplete=false`, analyzer dependency closure не оценена, zero-output `DiagnosticOnly/NotAdmitted`, callbacks `NotEstablished`. Strict request для этого run не rerun. U2 остаётся открытым.
- [ ] U3: для b107 метода фактически получены Prototype RTL, независимая 65,536-value проверка и свежий immutable Studio CandidateOnly bundle через обычный loader. Это частичный проход: strict canonical HWIR `HWI0301`, Core publisher receipt `NotRun`, Source→RTL `Unmapped`, native GUI `NotRun`. Не считать этот проект квалифицированной публикацией или закрытием U3.
- [ ] U4–U6: semantic S1–S7 per-slice. Bounded scalar/loop fixtures остаются `CandidateOnly`; общий S1 CFG/SSA и U5–U6 state, memory, scheduling, channels, composition не закрыты. Benchmark corpus ALU/CRC/shifter/divider/FIR/matrix/popcount/FIFO/regfile/arbiter/UART/AXI-stream/cache/small RISC/8080/HybridCPU — каждый с supported/refused scope, independent reference, negative/mutation. Не выводить CPU closure из количества fixtures.
- [ ] U7: paired exact snapshots, serial/parallel и cold/warm equivalence, corruption/stale/cache tests, real CI per repository, independent execution relation and mutation. V0–V7 записаны раздельно. U7-E2 fixture-only P06→P02 artifact-reader/verifier join and authority/scope/binding/lock/mutation refusals passed; full P02 admission gate with independent proof, U8/Q authority and V3–V7 actual execution remain open. Evidence: [STATUS](../../current/STATUS.md#u7-evid-01-p06p02-readerverifier-fixture--2026-12-07).
- [ ] U8: exact 8080 Q capture, same-run M6/M8 package, independent P02/P06, applicable target gates, actual commands/exits and scope. No-Go сохраняется при любом отсутствующем обязательном подтверждении.

## Управление PR и статусами

Для каждой задачи Ux-HB/CW/ST: ссылка на прежний ID, ответственный владелец, dependency, фактическая baseline/HEAD, изменённые пути и version/migration, команды, exits, позитив/отказ/мутация, публикация и доказанный scope, невыполненные проверки и rollback. В STATUS соответствующего проекта записать P/E/Q отдельно, дату и точную ревизию; не переписывать прошлые receipts и не изменять registry для искусственного PASS.

Порядок межрепозиторных изменений: Core policy ADR/reader contract → HB/Studio совместимые readers/test fixtures → HB writer/capture → Core producer → Studio route/UI → cross-repo integration. Independent verification и семантические fixtures готовятся параллельно. План хранится централизованно в Core; отдельные implementation PR в соответствующих репозиториях будут ссылаться на него. Не менять веточные защиты, Golden или чужие исходники в документационном PR.

## Сопоставление требований P15 на уровне ID

Ниже — план работ, не изменение статусов [реестра P15](../circuitweave/P15_Traceability.v1.json). 36 ID из текущего JSON учтены ровно по одному; конкретные implementation/test blob pins остаются исходным источником. Группы строк содержат одинаковый путь работ, не утверждают эквивалентность требований.

| P15 requirement IDs | План исполнения |
|---|---|
| G0-NORM-001, G0-PAGES-003, G0-SNAPSHOT-002 | U0-C/U8, normative gap + audited coverage and baseline |
| G1-EVIDENCE-003 | U7-E2/U8-CW-Q, actual independent evidence join |
| G1-LOCK-001, G1-V03-002 | U1-CW2/U8, manifest/lock compatibility and strict admission |
| G2-CANON-001 | U3-CW1/U6, canonical bytes and version |
| G3-CFG-002, G3-CLOSURE-001 | U2-CW1/U4, exact closure and CFG |
| G4-EMIT-002, G4-TOOL-001 | U3-CW2/U7-E3, actual CIRCT and isolation |
| G5-FORMAL-002, G5-VERIFY-001 | U7-E2/U8-CW-Q, independent proof |
| G6-STATE-001 | U5/U6/U8, explicit temporal semantics, no full CPU claim |
| G7-EXEC-002, G7-PLANNER-001 | U4–U7, deterministic pass execution |
| G8-CPU-CONTRACT-003 | U5/U6/U8, exact retire contracts |
| G8-STUDIO-002 | U3-ST1/U7, immutable publication |
| G8-TARGET-001 | U8-FPGA/U8-ASIC, actual target acceptance |
| P0-SOURCE-001 | U2/U3, actual root/source identities |
| P1-LOCK-001, P2-RESOLVE-001 | U1-CW2/U8, lock freshness and exact resolver |
| P3-GENERAL-002, P3-PROJECTION-001 | U3/U4, generic compiler and legacy regression |
| P4-COMPONENT-002, P4-SCALAR-001 | U3/U6, typed structural components and validator |
| P5-CIRCT-001, P5-CLI-002 | U3-CW2/U6, actual candidate backend and CLI |
| P6-LADDER-001, P6-ORCH-003, P6-SCALAR-002 | U7/U8, independent reference/ladder and real coordinator |
| P7-SCHED-001 | U5, state/schedule admission |
| P8-IP-001, P8-SRF-002 | U5/U6, IP/SRF/ports, independent evidence |
| P9-CPU-001 | U6/U8, CPU closure |
| P10-PILOT-001 | U8-FPGA, target pilot |

## Различать исторические release gates

| R | [v0.2 releases](../circuitweave/05_Releases.md) | [Automation releases](../circuitweave/11_Compiler_Pipeline_Automation_Master_Plan.md) |
|---|---|---|
| R0 | contracts/docs/skeleton — U0 | clean baseline — U0/U7 |
| R1 | binding/exact identity — U1/U2 | genuine source-derived candidate — U3, original verifier requirements сохраняются |
| R2 | scalar RTL independent — U7/U8 | accepted scalar — U7/U8 |
| R3 | clocked/scheduler — U5 | sequential slice — U5/U8 |
| R4 | memory provider/SRF — U5/U6 | FPGA — U8-FPGA |
| R5 | scalar CPU slice — U6 | Processor subsystem — U6/U8 |
| R6 | FPGA pilot — U8-FPGA | ASIC — U8-ASIC |

M0-P/M8-P — дополнительные локальные результаты, не автоматическое закрытие R1 original Q gate. M6-P — по запросу независимое наблюдение, не синоним emission. Сохранить original R0–R6 No-Go; v0.2 не обещает full CPU/ASIC. [07](07_EXECUTION_PACKAGES.md) включает все 16 CW-INT зависимостей, [08](08_SEMANTIC_SLICES.md) развивает все A/B/T/M/S/H/V gates и S0–S8, включая V0–V7.

## Проверка глав новой семантической карты

| Источник | Где детализирован |
|---|---|
| 00 A0–A2 | S0, owners/intent taxonomy and ADR |
| 01 B1 | S1/S2, CFG/SSA and effects |
| 02 T1–T3 | S3/S7, six modes, transition and channels |
| 03 M1–M3 | S4, logical regions/alias/ports |
| 04 S1 | S5, schedule constraint/certificate |
| 05 H1–H3 | S6, canonical materialization/Design Set/rollback |
| 06 V1–V3 | V0–V7, independent scenario/evidence |
| 07 S0–S8, INV-01–20 | All slices, corpus, optimization/cache/DSE and Studio projections |
| REFERENCES | Provider feasibility probes, exact release/ADR, no automatic adoption |

INV-01–05 + 15–18: S0/S1/S2/S6; INV-06–08: S3–S6; INV-09–11: V/physical; INV-12–14: policy + U3/U7; INV-19–20: E/Q evidence + S8. Source-specific acceptance details remain in original chapters. No coverage percentage or implemented claim. [Audit](06_AUDIT_2026-12-06.md).
