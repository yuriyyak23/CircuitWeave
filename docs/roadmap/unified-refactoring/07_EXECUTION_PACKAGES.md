# 07. Исполняемые пакеты рефакторинга и межпроектный порядок

[Общий план](README.md) · [политика](01_POLICY.md) · [аудит](06_AUDIT_2026-12-06.md) · [семантика](08_SEMANTIC_SLICES.md). Все задачи ниже **Planned / NotRun**, идентификаторы проектные, не созданные GitHub issues. Владелец — роль команды, не назначенный пользователь. Делить на малые PR; не ждать весь Ux, если конкретная зависимость и тест уже выполнены.

## Граф критического пути

```mermaid
flowchart TD
  A[U0-A инвентарь] --> B[U0-B ADR режима]
  B --> C[U1-CW1 policy + reader]
  C --> D[U1-HB1 paired capture fixture]
  C --> E[U1-ST1 consumer + host fixture]
  D --> F[U2-HB1 restore/evaluate]
  F --> G[U2-HB2 generator + freeze]
  G --> H[U2-CW1 request/root]
  H --> I[U3-CW1 HWIR]
  I --> J[U3-CW2 native RTL + publish]
  E --> K[U3-ST1 ordinary loader]
  J --> K
  K --> L[U3-ST2 native project button]
  B --> S[U4-CW behavioral design + reference]
  S --> T[U5 per-profile time/memory/schedule]
  T --> W[U6 composition]
  C --> V[U7 replay/CI per scope]
  K --> V
  V --> Q[U8 Q per scope]
  F --> R[U8-HB full closure research]
  R --> Q
```

Диаграмма показывает путь к первому поддерживаемому методу, не зависимости всех будущих Q gates. U0 baseline может завершиться честным перечнем красных CI и незакрытых задач; R0 clean baseline не считается закрытым. Изоляция как обязательная предпосылка каждого реального внешнего запуска, не работа, которую можно отложить до U7. Необходимый ADR конкретного семантического профиля и корректность входов обязательны до его использования. U4–U6 проектируются параллельно; S3 зависит от S1 и S2 при необходимости, S4 от S2/S3, S5 от S3/S4 для памяти. U8 раннего scalar scope не ждёт S7/S8.

## U0–U3: малые задачи с проверяемым выходом

| ID / владелец | Вход и действие | Выход / отрицательная проверка |
|---|---|---|
| U0-A / все, Core координирует | Зафиксировать repo HEAD/dirty, .NET SDK, Roslyn resolved references, CI, доступные native tools, текущие schemas/CLI, no-write Golden. Отделить HB portable/Companion и Studio managed/native. Перепроверять внешние UIv2 v2 CI/R0 findings только на текущих owner revisions; полная crosswalk с owner и критериями — [09 §U0 revalidation](09_UIV2_V2_CROSSWALK.md#u0-revalidation-of-external-ci-and-host-inputs) | Build/CI inventory и reproduction commands с exit; unknown tool NotRun; historical CI статусы не переносить на текущие SHA; никакого green release по lint. U0-A не закрывает CW-INT-01 |
| U0-B / Core Contracts + HB/ST review | ADR policy с причинами отказа, version/ownership, rollback; отдельно review ADR-0022 для экспериментальной оценки. Согласовать минимальный P scope pure scalar, новые mode IDs, допускаемые warnings и обязательные проверки | Approved owner decision для реализации; решения о новых IR/state/memory отдельны, не blanket approval |
| U0-C / Core docs/QA | P14 output-delta guard и P15 relocation/evidence: сохранить исходный inventory глав, исправить путь проверки на circuitweave/; versioned coverage для дополнительных глав без притворного ZIP parity. Проверить stale implementation/test hashes отдельно. Перенести A-07/A-08 только как revalidation inputs, см. [09 §U0](09_UIV2_V2_CROSSWALK.md#u0-revalidation-of-external-ci-and-host-inputs) | P14 сравнивает before/after path+SHA output inventory и сохраняет tracked fixtures; новые/изменённые outputs отказываются. P15 exact tests positive/negative проходят, wrong chapter/missing blob/stale symbol реально отклоняются; не уменьшать 19 Whitebook/10 исторических roadmap coverage и не repin вслепую; отдельный PR |
| U0-D / HB compiler owner | HB #38/#40: восстановить реальные типы/сборку и разрешённые immutable paired-run входы; HB-INT-05 inventory drift, защищённый HB-INT-06; зафиксировать, зависит ли generic capture от Companion. Проверить A-03/A-09/R0-01/R0-03 как historical external inputs, не как текущий CI verdict | Авторизованные credentials/ref и clean checkout restore/build/test с exact source/type identities, раздельные transport/build/replay receipts, negative no-write; no stubs/borrowed PE/удаления вызовов/обхода защиты. При отсутствии зависимости P может идти отдельно, но Companion issue не закрыт |
| U1-CW1 / Core Contracts/CLI | Policy resolver, reason classification, strict default; добавить versioned reader/envelope и test vectors раньше writer. Не менять существующий exact binder | P false-closure accepted только на полном необходимом scalar fixture; Q CWHLS3011; wrong digest/unknown/unsafe/unsupported refused all modes |
| U1-CW2 / Bindings/Orchestration | Общий session/coordinator и source resolver: фактическая identity vs independent admission; multi-binding exact lock/typed root, per-root outcome, scope-limited candidate; не подделывать strict binding state | Два разных exact symbol roots (overload/assembly mismatch refuses); old single-binding regression; отсутствие независимого verifier не превращает accepted route в P |
| U1-HB1 / HB capture | Paired reader/writer fixture P completeness, actual hashes, owner/approval gaps. Старые bytes и v1/v2 readers unchanged | HB→Core exact fixture, unknown mandatory version/changed payload/refused; no silent metadata loss |
| U1-ST1 / Studio Integration/host | Read only new policy envelope, version capability handshake, local developer profile, explicit mode/effective echo; existing loader strict behavior | Non-WinUI tests: old producer works in old route; unsupported new mode refuses, P never relabelled Q; no fallback |
| U2-HB1 / HB | Реальный 8080 в staging: штатный restore и MSBuild resolved compile graph по каждому узлу, selected TFM/configuration, references incl Logging.Abstractions; SDK/import closure с условиями, `Exists`, `Import`/`Update` effects, ordering/precedence, `Directory.Build.props/targets`, child globals, `ProjectReference` edges и restored package assets. Требования уточнены UIv2 v2 A-02/V2-X-CAPTURE. Определить безопасный path, если evaluation недостаточна — отдельное наблюдение фактического Csc | Actual compile inputs и recorded gaps, stale assets/missing reference/import effects refusal; evaluation != Csc execution. Не расширять allowlist и не повышать `sdkClosureComplete` без доказанной closure. Синтетическая проверка `-getProperty:MSBuildAllProjects` выявила, что query может вернуть только root при наблюдаемом влиянии imported props/targets; использовать его можно лишь как диагностический hint, не как import/effect proof ([receipt](../../TempEnv/msbuild-import-observation-b11e7995ba1945f19283c883618306cd/analysis.json)). Если используется Csc observation, receipt должен связывать child process/exit с точными замороженными response bytes и подтверждать, что сам процесс открыл/прочитал ожидаемые Compile bytes; launch record и совпадение expanded diagnostic argv недостаточны. Наблюдатель должен связывать PID child с parent, отказывать при lost/incomplete event/path mapping, не сохранять raw host-wide file trace и публиковать только allowlisted Csc input events. Включить response/source mutation и child-not-observed negative cases. Фактический 8080 `ProjectCollection.LoadProject` probe теперь собрал 118 resolved edges в same-lease run `20261206T214208245Z-e5d0c864e1ce4a65bd1d0ca776ede6a0`; это только `CandidateOnly / ResolvedEdgesOnly`, `sdkClosureComplete=false`, не закрывает U2-HB1. Core test-only observer дополнен v2 attempt rows для nested imported XML и ambiguous same-line refusal; missing condition outcomes остаются `Unavailable`, а production capture и closure не меняются ([STATUS](../../current/STATUS.md#nested-msbuild-import-attempt-diagnostic--2026-12-07)). См. [crosswalk/receipt](09_UIV2_V2_CROSSWALK.md). |
| U2-HB2 / HB + Core generator owner | Per-node analyzer/generator inputs/outputs, dependencies, additional/config/embedded files; observed zero-output vs NotRun, exact run binding; freeze inputs | Immutable capture + external actual SHA; generated output/zero result, changed input, wrong node, generator failure and sandbox budget tests |
| U2-CW1 / Core frontend/CLI | Paired actual snapshot → reconstructed Roslyn compilation → exact owned root + semantic request; no guessed body, complete required effects. Track the 8080 source-revision handoff in [crosswalk § current candidate](09_UIV2_V2_CROSSWALK.md); no synthetic commit identity | Fresh 8080 request with correct root, references and compiler options; missing assembly, ambiguous symbol, graph overlap, unsupported metadata refuse. A source tree without Git identity remains `NotEstablished`; do not fabricate HWIR v0.1 `commit`. M0-P gate |
| U3-CW1 / Core frontend/HWIR | Same compiler path existing pure scalar profile, select actual GetLow/GetHigh/GetValue if eligible; canonical validation and diagnostic output | Actual HWIR, canonical round-trip, independent scalar regression; unsupported GetParity/state refused. HWIR-only is useful partial milestone |
| U3-CW2 / Core backend/publisher | Real native emitter through isolated ToolBridge (CW-INT-14 prerequisite), actual Design Set/selected top, atomic publication; optional independent execution separate | Native .sv, manifest/receipt, strict byte/kind/digest checks, no mixed root/artifacts; previous pointer stays on fail/cancel. If no safe native tool: RTL NotRun, not full U3 |
| U3-ST1 / Studio | Read ordinary immutable publication, correct mode and candidate state, show sources/HWIR/RTL without full Q packet | Non-WinUI loader actual run; wrong manifest/role/top, stale revision, cancelled load, unsupported mandatory schema refuse. No fake Source→RTL mapping |
| U3-ST2 / Studio + HB/Core | Actual native Windows UI project-button run with local explicit P profile and safe helper | Fresh same-run 8080 capture→request→HWIR→RTL→loader commit, visible limitations. Native UI separate from smoke; absent runtime Blocked. U3 full gate |
| U3-V / Verification | Optional per-run independent scalar observations for exact candidate; prepare mandatory compiler regression fixtures from U0 | M6-P observed scoped result or NotRun. Never infer M6 verification from producer exit 0 or loader |

U1-CW1/CW2 могут быть несколько последовательных PR; не требовать полной production integration CW-INT-04/05 для первого локального P, но совместная семантическая реализация обязательна. U2 не начинается с правки strict exact binder на ignore hash. Если выбранный реальный root не поддержан, получить диагностику и выбрать другой явно; не подменять fixture или редактировать Golden.

## U4–U8: пакеты после первого кандидата и параллельные работы

| ID / владелец | Зависимость и действие | Выход |
|---|---|---|
| U4-CW-B1/B2 / Frontend | U0-B и принятые A/B contracts; U2 для реального проекта; pure CFG, finite loops, value aggregates | S1/S2, independent reference + mutations, [08](08_SEMANTIC_SLICES.md) |
| U5-CW-T/M/S / Contracts, HWIR, scheduling | S1/S2 per scope, принятые temporal/memory ADR; отдельно clocked, finite memory, static/pipeline schedule | S3–S5 с certificate checker, actual structural/RTL per supported scope |
| U5-HB-F / HB | Core scoped requirements | Actual complete required source facts for alias/effects/call closure, no inferred hardware state |
| U6-CW-H/IP / HWIR, backend, IP | S3–S5 per profile; hierarchy + Design Set, SRF, typed memory/channel/IP, separate safe native flows | S6/S7 scoped, actual native artifacts; no full CPU by count |
| U4–U6-ST-V / Studio | Versioned producer projections only | Eight views with partial/no mapping, capability/refusal; no second compiler |
| U7-E1 / Core+HB+Studio | U1, per-scope inputs and outputs | Engineering freeze/replay; same-session byte identity and explicitly defined reproducibility; cold/warm, stale/corrupt/dirty/old-new compatibility |
| U7-E2 / Verification+Bindings | CW-INT-10/11/12 per scope | EVID-01 real gate join: produce canonical descriptor preimage or reviewed versioned receipt mapping, recompute raw payload SHA and output artifact hashes, verify subject/scope/authority; positive real integration, substitute preview/validator/aggregate/raw digest, wrong scope/stale evidence refuse. Do not equate aggregate and individual file |
| U7-E3 / ToolBridge+Studio | U3 safe execution + native fixture | Process lifecycle gate through cleanup; hostile/timeout/cancel/overflow/stale output tests, bounded resources, no-write |
| U7-E4 / Core+Studio | S0–S8 per profile | Cache/DSE ADR, measured baseline and repeatability; optional research M13/M14 only after feasibility |
| U8-HB-Q / HB | Owner-approved full SDK/Update/import/generator/PE closure, protected pairing | Fresh exact M0-Q capture, independent Core reader. No fabricated true flag; missing data refuses |
| U8-CW-Q / Core Verification | U8-HB-Q if required by scope, E snapshot, relevant CW-INT-10–12, complete same-run evidence | M6-Q independent scope, P02/P06 gate; M8-Q retained replay and separately acceptance, not promotion by replay |
| U8-ST-Q / Studio | Current Q publication and accepted host profile | Actual native UI+loader and target receipt scope, no authority transfer |
| U8-FPGA / Target provider | CW-INT-08/12/14, accepted RTL + target constraints | CW-INT-15 native synth/P&R/STA exact netlist/PCF, scope |
| U8-ASIC / Target provider | CW-INT-13/14/15 as original plan | CW-INT-16 approved PDK, libraries/corners, routed outputs, STA/DRC/LVS; no FPGA signoff substitution |

## Все исходные зависимости CW-INT (не заменяются новым графом)

Сверено с [CW_INT_Backlog.v1.json](../circuitweave/CW_INT_Backlog.v1.json) и [execution packages](../circuitweave/12_CW_INT_Execution_Packages.md). Числа в столбце зависимостей — CW-INT, а не фазы U. Это граф полного исходного package acceptance, не запрет начать локальную экспериментальную задачу.

| CW-INT | Исходные зависимости | Место в плане / сохранённый результат |
|---|---|---|
| 01 | — | U0-A/C, U7-E1: actual clean default-branch CI |
| 02 | 01 | U0-D/U1-HB1: portable independent builds, typed missing bridge, no circular references |
| 03 | 02 | U1-HB1/U2/U8-HB-Q: streaming closure, body-owner vs metadata-only, immutable imports |
| 04 | 03 | U1-CW2/U8-CW-Q: multi-lock and independent source verification |
| 05 | 04 | U1-CW2/U3: real Coordinator/session, typed missing prerequisites |
| 06 | 03,04,05 | U3/U4: two distinct source-owned methods one frontend, independent oracle |
| 07 | 06 | U4–U7: pass planning, deterministic execution, rollback, mutation |
| 08 | 05,06,14 | U3-CW2/U6: native CIRCT existing SPI, actual .sv, repeatability |
| 09 | 05,08 | U3-CW2/ST1: immutable candidate publication, prior pointer retained |
| 10 | 03,04,05 | U7-E2/U8-CW-Q: immutable oracle inputs and attestation |
| 11 | 08,10,14 | U3-V/U7-E2: real sim/formal, mutation, unknown/timeout blocked |
| 12 | 04,09,10,11 | U8-CW-Q: independent promotion only, immutable replay |
| 13 | 04,06,08,10,11 | U5/U6/U8: stateful multi-cycle Golden comparison, CPU scope |
| 14 | 01,05 | U0/U3-CW2/U7-E3: bounded OS isolation, approved action, hostile fixture |
| 15 | 08,12,14 | U8-FPGA: accepted RTL → real implementation and timing |
| 16 | 13,14,15 | U8-ASIC: per-corner physical signoff, independent checks |

## Migration / compatibility / rollback (U1)

1. Core owners approve ADR and freeze old readers/writers fixtures; versioned minimal envelope and test vectors. Legacy missing mode is legacy strict, not a proof status. Do not add properties to closed schemas.
2. Consumer-first: Core HB reader, Studio policy/publication reader with feature disabled. Check old producer→old/new consumer; new mandatory semantics→old reader must explicitly refuse; optional projections may be unavailable with warning. New mode requires negotiated support on all used boundaries. Reject mode mismatch, unknown field/version, substituted policy identity and altered bytes.
3. HB new P writer and paired tests; Core CLI/producer actual route (default strict unchanged). Host invokes requested mode explicitly and verifies effective mode echoed by Core. Engineering mode fixes exact session lock; Q uses independently supplied approvals; no automatic downgrade.
4. Studio local wizard opt-in after real producer compatibility. No required reinstall/signed whole-runtime manifest for every local edit in P; discover actual executable and dependencies, establish compatibility and safe execution before use. Store run-specific identity automatically. Old Q host profile remains independently pinned.
5. Rollback by disabling new route/feature and selecting known compatible versions; preserve previous publications/receipts and separate caches. Never relabel old artifacts or edit strict fixture bytes to satisfy new semantics.

Compatibility evidence must include pairs of exact revisions, schemas, old/new positive and refusal, no-write, clean-host conditions and actual exit codes. A mixed-version refusal is not an excuse to bypass a strict reader. Do not publish P envelope pretending legacy Q. Names of options/fields in plan are proposals, not commands currently available.

## Practical speed budget (U0/U7)

Measure before optimization on same hardware/project/configuration: wall-time restore, evaluate, hash/freeze, Roslyn, generator, HWIR/RTL, load, optional proof; CPU/RSS/disk, number of manual approval steps, stale/mismatch refusals by reason, cold/warm hits and invalidations. Use at least repeated cold/warm runs with sample count, actual versions and variance; no invented speedups. Reuse hash from immutable file bytes, stream large closures, deduplicate content-addressed blobs; never skip checking integrity based only on timestamp. Cache separate capture, pure transforms, execution observations and trust evidence; no use of expired attestations, failed/cancelled or stale cache as accepted. Explicit budget and cancellation for all external processes. U3 does not wait for global cache or all semantic models.

## Current command anchors (not executed in audit)

Use existing [producer contract](../../csharp-hls-producer.md): capture-project, generator-request/observe/attach-generated, produce and exact-capture-bind; retain exact CLI help and real arguments in implementation receipts. Current produce exit 0 means candidate HWIR publication; RTL may be NotRun/Refused; exit 2 refusal. New Prototype command/options to be designed in U1, not already implemented. Core test suites and P15 audit use their tracked entry points; HB contract runner and Studio non-WinUI/native suites use corresponding repo docs. Record prerequisites, command, stdout/stderr digest, exit, expected and actual scope, current hashes; not execute hypothetical commands and report PASS.
