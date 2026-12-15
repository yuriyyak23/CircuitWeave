# 07. Исполняемые пакеты рефакторинга и межпроектный порядок

Этот документ задаёт зависимости и критерии выхода. Доли работ 70/20/10 определены в [едином плане](README.md#приоритет-работ). Фактические запуски и границы доказательств приведены в [Core STATUS](../../current/STATUS.md).


[Срез до MLIR](../../current/U4-20261213-mlir.md) и [Изолированный RTL и exhaustive replay](../../current/U4-20261213-rtl.md) фиксируют результат U4-CW-B1/B2 и CW-INT-11 для одного синтетического top. M6-P ограничен этим запуском. U3-V и U3-ST1 нового emu8080 открыты.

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
| U1-HB1 / HB capture | Paired v2 reader/shared synthetic fixture verified as `DiagnosticOnly`/`NotAdmitted`; production writer, accepted P-01 completeness, actual runtime dependency resolution and owner approval remain open. Старые bytes и v1/v2 readers unchanged | HB→Core exact fixture, unknown mandatory version/changed payload/refused; no silent metadata loss; never treat structural role assertions as accepted evidence |
| U1-ST1 / Studio Integration/host | Read only new policy envelope, version capability handshake, local developer profile, explicit mode/effective echo; existing loader strict behavior | Non-WinUI tests: old producer works in old route; unsupported new mode refuses, P never relabelled Q; no fallback |
| U2-HB1 / HB | Isolated restore and exact project/TFM/configuration capture. Bind actual Csc execution to Compile, defines, references, package assets, globals, options and analyzerconfig paths/bytes. Apply the accepted same-run mechanism after ADR-0028 disposition. | Immutable per-node inputs, process/response binding, consumption proof and refusal for missing or changed inputs. Fresh ADC capture `NotRun`; keep `sdkClosureComplete=false` pending proof. |
| U2-HB2 / HB + Core generator owner | Observe exact analyzer/generator inputs, runtime dependencies and outputs. A zero-output case requires applicable accepted evidence. | Bound per-node bytes or accepted attestation; missing closure, mutation, wrong node, generator failure, cancel and budget refusal. Strict `CWHLS1017` persists. |
| U2-CW1 / Core frontend/CLI | Bind the fresh snapshot to an exact owned root, helper closure and typed request/companions. | Validate selected symbol, exact request SHA, producer identity and requested/effective mode; reject stale pins and unsupported profiles. M0-P for actual ADC remains open. |
| U3-CW1 / Core frontend/HWIR | Same compiler path existing pure scalar profile, select actual GetLow/GetHigh/GetValue if eligible; canonical validation and diagnostic output | Actual HWIR, canonical round-trip, independent scalar regression; unsupported GetParity/state refused. HWIR-only is useful partial milestone |
| U3-CW2 / Core backend/publisher | Real native emitter through isolated ToolBridge (CW-INT-14 prerequisite), actual Design Set/selected top, atomic publication; optional independent execution separate | Native .sv, manifest/receipt, strict byte/kind/digest checks, no mixed root/artifacts; previous pointer stays on fail/cancel. R63 verifies ordinary publisher refusal/CAS and mid-staging cancellation preserve the exact last-good manifest and clean private staging in a synthetic fixture; native output and full U3 remain `NotRun`. If no safe native tool: RTL NotRun, not full U3 |
| U3-ST1 / Studio | Read ordinary immutable publication, correct mode and candidate state, show sources/HWIR/RTL without full Q packet | Non-WinUI loader actual run; wrong manifest/role/top, stale revision, cancelled load, unsupported mandatory schema refuse. No fake Source→RTL mapping |
| U3-ST2 / Studio + HB/Core | Actual native Windows UI project-button run with local explicit P profile and safe helper | Fresh same-run 8080 capture→request→HWIR→RTL→loader commit, visible limitations. Native UI separate from smoke; absent runtime Blocked. U3 full gate |
| U3-V / Verification | Optional per-run independent scalar observations for exact candidate; prepare mandatory compiler regression fixtures from U0 | M6-P observed scoped result or NotRun. Never infer M6 verification from producer exit 0 or loader |

U1-CW1/CW2 могут быть несколько последовательных PR; не требовать полной production integration CW-INT-04/05 для первого локального P, но совместная семантическая реализация обязательна. U2 не начинается с правки strict exact binder на ignore hash. Если выбранный реальный root не поддержан, получить диагностику и выбрать другой явно; не подменять fixture или редактировать Golden.

## U4–U8: пакеты после первого кандидата и параллельные работы

[R10 · U4/S1 → U5/S3](../../current/STATUS-recheck-2026-12-14-r10.md) exercises one typed scalar block argument and predecessor-specific state versions in a common continuation. Four paths, two state targets, 64 oracle comparisons and structural/semantic mutations passed. Core Behavioral IR and Verification still own the general join contract, alias and fault rules. Timing requires a separate profile.

The current U4/U5 slice remains a test-only typed state-transition model. Commit `ce8f202` adds a closed `BehavioralHelperBinding` for one static non-8080 `ushort` increment helper, ordered helper/compute/write/readback evaluation, and refusal mutations for wrong symbol/body/type/version and unproven fault boundaries. On Core `ce8f2026c270c90947e9cc8e7bd999f8046518cf`, `dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype`, `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-restore`, and `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build --no-restore` each exited `0` with SDK `11.0.101`. The run reports `DiagnosticOnly`; actual ADC remains `NotLowered`, and RTL remains `NotRun`. This does not establish a production BIR call contract, general CFG/SSA or state lowering. Actual ADC lowering still requires accepted ADR-0030 disposition, exact U2 capture under ADR-0028, parity ROM feasibility under ADR-0021, and independent transition evidence. See [current S1/S3 scope](08_SEMANTIC_SLICES.md#actual-adc-shared-state-transition), the [r9 current recheck](../../current/STATUS-recheck-2026-12-14-r9.md), and the [historical package snapshot](REFRACTORING_EVIDENCE_ARCHIVE_2026-12-13.md#historical-package-observations).

**R12 follow-up · U4/S1 → U5/S3:** the diagnostic transition evaluator now supports exact must-alias and bounded disjoint projections over one shared ≤64-bit region/version. Twelve enumerated independent cases verify write visibility or neighbor preservation; conflicting initialization, stale versions, unknown aliases and false disjointness refuse. The focused run is recorded in [R11/R12](../../current/STATUS-recheck-2026-12-14-r11.md). It does not derive region identity from source and does not admit finite arrays or a production lowering. R13 establishes a separate one-target finite byte-array diagnostic; the next dependency is source-derived memory alias/provenance and range analysis, then explicit memory phis before scheduling.

**R13 follow-up · U5/S3 memory semantics:** one model-only finite byte array uses explicit extent (1–16), mandatory initial image, signed int32 element index, typed SSA read result, ordered versioned write/read, and exact bounds fault. Its independent C# array comparison covered all 4×4 read/write index pairs and byte values. Memory CFG joins refuse without memory phis. No alias target projections, ports, latency, scheduling, canonical HWIR or admission changed; ADR-0020 still requires a separate owner-reviewed contract before memory support. See [R11–R13 evidence](../../current/STATUS-recheck-2026-12-14-r11.md).

| ID / владелец | Зависимость и действие | Выход |
|---|---|---|
| U4-CW-B1/B2 / Frontend + Contracts | U0-B и принятые A/B contracts; U2 для реального проекта; typed internal Behavioral IR, CFG/SSA and block arguments, source mapping, common operation legality, finite loops, effect/fault behavior. Define operation descriptors for types, width, signedness, conversions, overflow, shifts, effects and backend-profile capability. Retain bounded recognizers only as explicit temporary profile gates or optimizations. | S1/S2 with multiple equivalent source shapes, a separate non-8080 composition benchmark, independent oracle and mutations; general CFG/SSA only after its graph/effect invariants are verified. R64 joins selected typed BIR return results to atomic typed snapshot commit in one non-8080 diagnostic fixture; R65 enforces ordered canonical result ordinals. These do not establish general path execution, timing or production admission. Preserve `hwir/v0.1` opcode meaning and strict readers, [08](08_SEMANTIC_SLICES.md) |
| U5-CW-T/M/S / Contracts, HWIR, scheduling | S1/S2 per scope, accepted temporal/memory ADR; ordered state transitions, logical regions, alias/effect dependencies, separately clocked profiles, finite memory, static/pipeline schedule. Do not speculate effectful or faulting operations without an equivalent guard/domain proof. | S3–S5 with independent constraint/certificate checking, actual structural/RTL per supported scope |
| U5-HB-F / HB | Core scoped requirements | Actual complete required source facts for alias/effects/call closure, no inferred hardware state |
| U6-CW-H/IP / HWIR, backend, IP | S3–S5 per profile; common typed operation-lowering primitives; hierarchy + Design Set, SRF, typed memory/channel/IP, separate safe native flows. Probe CIRCT SSP interchange and scheduling APIs against a pinned tool version before selecting an integration. | S6/S7 scoped, actual native artifacts; independently check scheduling constraints, solution feasibility and equivalence; no full CPU by count |
| U4–U6-ST-V / Studio | Versioned producer projections only | Eight views with partial/no mapping, capability/refusal; no second compiler |
| U7-E1 / Core+HB+Studio | U1, per-scope inputs and outputs | Engineering freeze/replay; same-session byte identity and explicitly defined reproducibility; cold/warm, stale/corrupt/dirty/old-new compatibility. Retain a parameterized source-shape/composition corpus with paired 8080/non-8080 functions and independent reference results. Before each slice is implemented, designate held-out equivalent source forms and compositions; require exact owned-symbol/input pins, per-input independent C# oracle comparisons, explicit unsupported-profile refusal checks, semantic mutations, and regressions for the prior accepted/refusal profile before widening that slice. |
| U7-E2 / Verification+Bindings | CW-INT-10/11/12 per scope | Fixture-level EVID-01 mapping traverses the real P02 artifact reader/verifier with distinct test trust keys and refuses authority, scope, binding, lock and post-read source/RTL mutations. A Release rerun produced a byte-identical mapped payload with all `HwEvidenceReference` fields equal across repeated P06→P02 synthetic fixture execution ([replay log](../../TempEnv/u7-evid01-mapper-replay-20261207.log), 210 B / SHA-256 `538A175EA5BEC035DB05E56FCCE682FDF11039D737C344EE68AE7BB8A4A4FCB8`). This establishes deterministic mapper replay on this fixture only. Full P02 admission-gate integration with accepted independent proof artifacts, P08, cold/warm compute replay, CW-INT-10/11/12 per scope, and V3–V7 execution remain open/`NotRun`; native/formal qualification remains `NotRun`. Keep raw payload SHA and ordered artifact-set/file hashes distinct; do not promote the fixture or equate aggregates with individual files. See [current STATUS](../../current/STATUS-archive-2026-12-14.md). |
| U7-E3 / ToolBridge+Studio | U3 safe execution + native fixture | Process lifecycle gate through cleanup; hostile/timeout/cancel/overflow/stale output tests, bounded resources, no-write |
| U7-E4 / Core+Studio | S0–S8 per profile | Cache/DSE ADR, measured baseline and repeatability; optional research M13/M14 only after feasibility |
| U8-HB-Q / HB | Owner-approved full SDK/Update/import/generator/PE closure, protected pairing | Fresh exact M0-Q capture, independent Core reader. No fabricated true flag; missing data refuses |
| U8-CW-Q / Core Verification | U8-HB-Q if required by scope, E snapshot, relevant CW-INT-10–12, complete same-run evidence | M6-Q independent scope, P02/P06 gate; M8-Q retained replay and separately acceptance, not promotion by replay. Qualify only each completed semantic slice against its held-out source-shape/composition, oracle, refusal/mutation and prior-profile gates; an aggregate score, benchmark RTL, or one paired non-8080 example does not qualify adjacent slices or the full profile. |
| U8-ST-Q / Studio | Current Q publication and accepted host profile | Actual native UI+loader and target receipt scope, no authority transfer |
| U8-FPGA / Target provider | CW-INT-08/12/14, accepted RTL + target constraints | CW-INT-15 native synth/P&R/STA exact netlist/PCF, scope |
| U8-ASIC / Target provider | CW-INT-13/14/15 as original plan | CW-INT-16 approved PDK, libraries/corners, routed outputs, STA/DRC/LVS; no FPGA signoff substitution |

**CIRCT scheduler feasibility gate.** Treat SSP textual interchange as a candidate format for problem fixtures, scheduler benchmarking and rapid prototypes. Compare a bounded pinned-CLI experiment with a version-pinned C++ scheduling-library API before committing to a production boundary. For either path, retain the input problem, tool/API identity, constraints, solution bytes and independent Core verification. Check dependence distances, operator latency and resource limits, memory-port conflicts and any modeled timing constraints. Document unsupported constraints and refuse the affected scheduling profile until covered. Dialect documentation alone does not establish support in the installed or pinned toolchain. This proposal adds no dependency on CIRCT SSP and does not change `hwir/v0.1` or strict admission. See [CIRCT SSP rationale](https://circt.llvm.org/docs/Dialects/SSP/RationaleSSP/) and [static scheduling infrastructure](https://circt.llvm.org/docs/Scheduling/).

<a id="external-simplification-review"></a>

## Архитектурные уточнения по внешнему аудиту · 2026-12-14

Вход: `ChatGPT_актуализировалрепози_20261214-0524.md`, 42 542 B, SHA-256 `59243b4e89c9c13434e3d3250fd2c6e37e004466364498cb789187a9ec892767`. SIMP — трассировка к источнику. Доли ниже относятся к основному результату каждой работы. Критерии применяются в пределах проверяемого профиля. Ревизии в аудите отличаются от текущих checkout, а выводы из hosted аннотаций относятся к конкретным job. [Доказательства и условия повтора](../../current/REGRESSION_RECOVERY_2026-12-14.md#hosted-audit-2026-12-14).

| Аудит / пакет / доля | Владелец и зависимость | Решение для плана, критерий и статус |
|---|---|---|
| SIMP-01 / U1-CW1, U1-HB1 / 20% | Core Contracts и HB Capture; матрица существующих readers | Нормализовать поддерживаемые wire-версии во внутреннее typed представление. Раздельные семантические контракты и точечно версионируемые evidence payloads. Следующая версия общего конверта нужна при изменении его инвариантов. Проверить read parity, неизвестный обязательный payload и отсутствие записи при отказе. Reader `CSharpHlsRequestV2` содержит поддержку до v17. Формат и rollout нового конверта открыты; по ADR-0028 предлагается использовать уже существующий `NodeBuildEvidenceV2`. |
| SIMP-02 / U2-HB1/HB2, U2-CW1 / 70% | HB Capture, Core Project/Evidence; same-run ADR-0028 и принятая полнота профиля | Один immutable compilation snapshot для точных входов. Root, intent и target принадлежат запросу. Доказать повторное использование на двух exact roots, rehash, отказ на mutation, сохранение fresh run binding. Свежий U2 для ADC `NotRun`. |
| SIMP-03 / U4-CW-B1/B2, S1–S2, CW-INT-06 / 70% | Core Behavioral IR; таблица совместимости и oracle | Нормализовать scalar в одно-блочное CFG, multi-result в упорядоченные typed results, ветвления и циклы в block args и recurrences. Компоненты этой структуры уже в коде. Миграция по принятым строкам, с сохранением порядка и причин отказа. State/effects под ADR-0030. |
| SIMP-04 / U4-CW-B1/B2, S1–S3 / 70% | Roslyn, BIR, HWIR owners с независимой Verification | Статические typed descriptors для общих типов, арности, conversions, overflow, effects/faults и применимости профиля. Начать на малом Add/Convert с parity, затем расширять. Roslyn сохраняет C# binding, backend — legality lowering, oracle — независимые правила. Общий каталог предложен. |
| SIMP-05 / U5-CW-T/M/S, S5 / 70% | Core Scheduler и ToolBridge; pinned runtime, approved time/resource semantics | Сравнить SSP CLI и library adapter на acyclic/resource/cyclic задачах. Core описывает ограничения и независимо проверяет зависимости, ресурсы, latency и loop distance по сертификату. FIRTool 1.160.0 CLI локально прошёл acyclic, shared-resource limit=1 и modulo II cases; exact pins в r11. Compiled Core adapter, memory ports, physical timing и production API choice остаются открыты. [CIRCT Scheduling](https://circt.llvm.org/docs/Scheduling/). |
| SIMP-06 / U7-E4, S8 / 70% | Core orchestration и Studio; точные pass inputs, canonical codec, измерения | Раздельные ключи snapshot, BIR, HWIR и target stages. Сначала cold/warm baseline и cache-on/off parity с mutation/отказами, затем локальный blob store с атомарной записью, квотами и GC при необходимости. Pass cache и Studio metadata LRU частичны; общий cache не доказан. Повторно применять текущую acceptance policy при reuse. |
| SIMP-07 / U7-E1/E3, U3-ST1, UIv2 / 20% | Studio lifecycle owner; действующий host contract | Сравнить существующие direct/capture/generator routes, переиспользовать координаторы и единый lifecycle при доказанном пересечении. Отдельные разрешения, один owner, generation и cancellation scope на операцию. Проверить stale completion, refusal, cancel, last-good. Рефакторинг открыт. |
| SIMP-08 / U8-HB-Q, U8-CW-Q, M0-Q / 10% | Artifact custodians и Verification/Trust; exact bytes и независимые pins | Хранить малые нормативные fixtures в Git, крупные доказательства в доступном immutable package. Manifest привязывает revision/scope/role, длину, SHA и место получения. Инвентаризировать оставшиеся AssistAttemptChain bytes и сверить ссылки на удалённые пакеты. На r7 read-only recheck verifier подтвердил четыре indexed artifacts без pin mismatch, но qualification осталась `M0-Q=Blocked`, `M6-Q/M8-Q=NotRun`, overall `NotEstablished`; восстановленные CSR остаются recovery candidates, а `BoundedRoslyn` fixtures отсутствуют. Custody открыта; см. [r9 current recheck](../../current/STATUS-recheck-2026-12-14-r9.md). Локальные recovery candidates не закрывают M0-Q. |
| SIMP-09 / U1-CW1, U3-CW2, U8 / 70% | Policy/Trust и producer/host owners; принятые правила и isolation proof | Применять P/E/Q к заявленному scope. Узкий Prototype проверяется реальной атомарной публикацией только с привязанным к исполнению verifiable isolation receipt, explicit requested/effective mode и негативным проходом без изменения публикации. В явном policy transport сохраняется `CWHLS2010`. |
| SIMP-10 / U0-D, U2-HB1, CW-INT-01/03 / 70% | HB Capture и HybridCPU compiler owner; inventory фактических references и host entry points | Выделить независимый сборочный маршрут универсального capture в существующем repo. Companion остаётся явным для ISA/lane/retirement facts. Доказать locked clean build и scoped capture без HybridCPU dependency graph, отдельно проверить строгий Companion и protected paired import. Capture adapter сейчас входит в Companion project, фактическое выделение открыто. |

Порядок цикла: U4/S1 → общий state/effect checkpoint и независимый пример FSM; U2 snapshot, ROM и HB boundary идут параллельно при доступных предпосылках. Узкий Prototype выводится через обычный producer, ToolBridge и loader при прохождении gates. Консолидация evidence, кэша и UI lifecycle не является общей предпосылкой для компиляторного среза. State → memory и alias → scheduling → composition/channels сохраняют зависимости U5/U6.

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
3. HB new P writer and paired tests; Core CLI/producer actual route (default strict unchanged). Host invokes requested mode explicitly and verifies effective mode echoed by Core. For Prototype, run the producer as a capability-free child into private staging; bind suspended PID/creation time, producer/request/session/snapshot identity, exact grants and Job limits from the parent host, then verify exit/cleanup and every artifact hash before atomic pointer switch. The child cannot attest its own isolation. Existing AppContainer `Result` lacks these bindings, so `CWHLS2010` stays until the new receipt reader/fixtures and host flow are reviewed and accepted. Failure/cancel preserves last-good. Engineering mode fixes exact session lock; Q uses independently supplied approvals; no automatic downgrade.
4. Studio local wizard opt-in after real producer compatibility. No required reinstall/signed whole-runtime manifest for every local edit in P; discover actual executable and dependencies, establish compatibility and safe execution before use. Store run-specific identity automatically. Old Q host profile remains independently pinned.
5. Rollback by disabling new route/feature and selecting known compatible versions; preserve previous publications/receipts and separate caches. Never relabel old artifacts or edit strict fixture bytes to satisfy new semantics.

Compatibility evidence must include pairs of exact revisions, schemas, old/new positive and refusal, no-write, clean-host conditions and actual exit codes. A mixed-version refusal is not an excuse to bypass a strict reader. Do not publish P envelope pretending legacy Q. Names of options/fields in plan are proposals, not commands currently available.

## Practical speed budget (U0/U7)

Measure before optimization on same hardware/project/configuration: wall-time restore, evaluate, hash/freeze, Roslyn, generator, HWIR/RTL, load, optional proof; CPU/RSS/disk, number of manual approval steps, stale/mismatch refusals by reason, cold/warm hits and invalidations. Use at least repeated cold/warm runs with sample count, actual versions and variance; no invented speedups. Reuse hash from immutable file bytes, stream large closures, deduplicate content-addressed blobs; never skip checking integrity based only on timestamp. Cache separate capture, pure transforms, execution observations and trust evidence; no use of expired attestations, failed/cancelled or stale cache as accepted. Explicit budget and cancellation for all external processes. U3 does not wait for global cache or all semantic models.

## История

[Архив срезов и запусков](REFRACTORING_EVIDENCE_ARCHIVE_2026-12-13.md#07_execution_packages). Архивные записи относятся к указанным в них входам и ревизиям.

<a name="gethigh-emitter-runtime-preflight--2026-12-11--evidenceunavailable"></a>
- [GetHigh emitter runtime preflight · 2026-12-11 · EvidenceUnavailable](REFRACTORING_EVIDENCE_ARCHIVE_2026-12-13.md#gethigh-emitter-runtime-preflight--2026-12-11--evidenceunavailable)
<a name="r6-studio-owned-candidateonly-derivative-and-loader-replay--2026-12-10"></a>
- [r6 Studio-owned CandidateOnly derivative and loader replay · 2026-12-10](REFRACTORING_EVIDENCE_ARCHIVE_2026-12-13.md#r6-studio-owned-candidateonly-derivative-and-loader-replay--2026-12-10)
<a name="u2-v6-same-run-analyzer-and-runtime-graph--2026-12-09"></a>
- [U2 v6 same-run analyzer and runtime graph · 2026-12-09](REFRACTORING_EVIDENCE_ARCHIVE_2026-12-13.md#u2-v6-same-run-analyzer-and-runtime-graph--2026-12-09)
