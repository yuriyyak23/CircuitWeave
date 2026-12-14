# Единая дорожная карта CircuitWeave

**Статус:** план рефакторинга; не источник run evidence и не свидетельство принятия ADR. Пользовательское направление — P/E/Q; ADR-0023 и ADR-0024 остаются `Proposed`, поэтому writers, host integration и status promotion не подразумеваются. Фактическое состояние — [Core STATUS](../../current/STATUS.md) и [исполнительные пакеты](07_EXECUTION_PACKAGES.md).

## Приоритет работ

Доли относятся к усилиям в очередном цикле планирования. У каждой задачи остаются её текущий ID, владелец, зависимости и критерии приёмки.

| Доля | Направление | Очередь в существующем плане |
|---|---|---|
| **70%** | **Функциональное развитие HLS/EDA** | U2–U6 и функциональные части U1: общий typed BIR/SSA → canonical HWIR → CIRCT/SystemVerilog, свежий снимок 8080, ordered effects, ToolBridge, публикация и штатная загрузка Studio. |
| **20%** | **CI, тесты и стабилизация** | U0/U7 и проверки совместимости U1: чистая сборка, tracked fixtures, критические регрессии, воспроизводимость, отмена и сохранение последней публикации. |
| **10%** | **Qualification infrastructure** | U8 для готового среза: M0-Q, M6-Q/M8-Q, независимые pins, доверие и custody, чистый host, поставка и применимые target gates. |

Встроенная проверка новой семантики входит в критерий выхода функционального среза. Общие CI и regression работы учитываются в 20%. Обязательность gates определяется действующим контрактом и scope. Если зависимость блокирует свежий 8080, продолжать независимую разработку общего backend и semantic fixtures.

## Текущая очередь

| Приоритет | Работа и условие продолжения |
|---|---|
| 70% · U4/S1 → U5/S3 · CW-INT-06 | Core Behavioral IR и Verification развивают общую модель SSA, versioned state и конечной памяти. DiagnosticOnly включает Compute/helper, объединение ветвей, byte-slice RMW, shared backing regions, bounded byte memory и source-pinned CFG transitions R21–R30; R28–R29 выводят последовательные helper вызовы в SSA-цепочку под short-circuit `step && armed`, а R30 строит отдельный fixture-scoped typed transition descriptor/evaluator для одного caught-fault случая. R30 не является shared/general BIR и не меняет admission. Память остаётся вне admission по ADR-0020; source-derived memory alias и отдельный owner-reviewed ADR нужны перед расширением. Actual ADC требует точного capture и решений ADR-0028/0030. |
| 70% · U2/M0-P, параллельно с U4 и ROM | HardwareBridge Capture и Core Contracts/Trust согласуют same-run механизм ADR-0028. HB R14 проверяет synthetic snapshot/request identity; R15 — потребление одноразового analyzer-config nonce прямым pinned Csc; R16 — четыре текущих графа entrypoint; R17 — независимую проверку retained diagnostic manifest. Эти evidence остаются диагностическими: production fresh-run, path/byte stability through Csc exit и admission остаются `NotRun`/`NotEstablished`. До повтора нужны owner decisions и привязка фактического Csc к точным байтам входов, включая `/analyzerconfig`. `GetParity` payload feasibility прошла 256-entry oracle, но table остаётся изменяемым `byte[]`, поэтому target остаётся `NotEligible` по ADR-0021. |
| 70% · U3/U6/U7, после семантики и U2 | Core HWIR и ToolBridge используют общий materializer и закреплённый emitter. Verification сравнивает фактический RTL с независимым эталоном перехода состояния. Core Producer публикует обычный Design Set, Studio UIv2 проверяет штатный loader; native gate отдельный. Для actual ADC U2, HWIR, RTL, публикация и импорт сейчас `NotRun`; Source→RTL `Unmapped`. |
| 20% · U0/U7 | Закрывать конкретные пункты [regression recovery](../../current/REGRESSION_RECOVERY_2026-12-14.md) по их владельцам, входным pins и проверяемым критериям. |
| 10% · U8 | Verification/Trust, release и target owners ведут приёмку по scope. M0-Q `Blocked` до принятого immutable evidence с независимыми pins и custody; M6-Q/M8-Q `NotRun`. |

Порядок работ для actual ADC и критерии по ролям приведены в [заметке по общему effect IR](../../implementation/CW_HLS_effect_ir_and_adc_vertical_slice_2026-12-14.md). Строгий `CWHLS1017` и reader-first порядок остаются требованиями совместимости. Решения о rollout принимать по применимым ADR. Актуальные наблюдения и команды находятся в [Core STATUS](../../current/STATUS.md).

## Архитектурные уточнения

Применимые рекомендации внешнего аудита от 2026-12-14 встроены в действующие пакеты. R27–R29 продвигают fixture-bound source helper-call→effect→state checks, включая sequential calls и short-circuit composition; R30 добавляет отдельные typed operation/path records и evaluator для узкого caught-fault fixture. Это не shared/general BIR. Roslyn не даёт invocation-specific exception edge; R30 связывает путь только через exact pinned helper/caller source и expected regions. Core R42–R47 продвигают diagnostic typed state-operation bindings, Add/Convert и Roslyn `IOperation`/CFG projection через predecessor-specific state/value phi; это остаётся fixture-bound и не добавляет production admission. HB R14–R18 расширили синтетические и диагностические проверки: R18 повторно подтвердил reader refusals и scoped capture graph на текущем HEAD, однако production universal capture по-прежнему ждёт решений владельцев ADR-0028. [Сопоставление SIMP-01–10, владельцы и критерии](07_EXECUTION_PACKAGES.md#external-simplification-review). Решения по admission проходят через действующие ADR.

## Документы исполнения

- [01 — Политика Prototype / Engineering / Qualification](01_POLICY.md) — общие инварианты, границы и матрица проверок.
- [02 — HardwareBridge](02_HARDWAREBRIDGE.md) — получение реального снимка и развитие строгого захвата.
- [03 — CircuitWeave Core](03_CIRCUITWEAVE_CORE.md) — единая компиляция, IR, расписания, публикация и доказательства.
- [04 — CircuitWeave.Studio](04_STUDIO.md) — выбор режима, запуск и восемь стадий.
- [05 — Сопоставление прежних планов и критерии приёмки](05_TRACEABILITY.md).
- [Промпт для следующего цикла модернизации](EXECUTION_PROMPT.md).

## Общие фазы (U — новый идентификатор, не замена P/M/CW-INT/S)

| Фаза | Вход | Результат и условие выхода |
|---|---|---|
| U0 Базовая линия | нет | Три владельца, SHA, build/test инвентарь, открытые отказы; ADR политики, контракт и тесты совместимости. U0 инвентарь не равен закрытому R0; не ждать устранения чужих Q-only блокеров для исследования. |
| U1 Разделение проверок | U0, согласованный ADR | Явная политика, причины отказа, запрет повышения статуса, старые строгие команды неизменны. Позитив и негатив на искусственном примере. |
| U2 Реальные входы M0-P | U1 | Свежий 8080: выбранный проект/TFM/configuration, фактические Compile/references/defines/генераторы, неизменяемый снимок используемых байтов, честный перечень пробелов. Внешние provenance gaps допустимы только по принятой политике и при полноте данных, необходимых для семантики профиля. |
| U3 Сквозной кандидат (M8-P, M6-P по запросу) | U2 + поддерживаемая семантика + безопасный native путь для RTL | Реальный выбранный метод 8080 → Roslyn → validated HWIR → actual candidate RTL → атомарная публикация → штатный Studio loader и отдельный native GUI проход. HWIR-only — полезный частичный результат, не полный U3. |
| U4 Поведение | U1, реальный вход U2 для 8080 | S1/S2: внутренний typed Behavioral IR, source origins, CFG/SSA и block merges, composition across equivalent C# shapes, common bounded-loop normalization, effects/fault legality and independent oracles. Existing recognizers may constrain a temporary supported profile; unsupported shapes receive explicit refusal. See [Phase 01](../hls-semantic-architecture/01_Behavioral_IR.md). |
| U5 Время и память | U4 + утверждённые ADR для каждого профиля | S3–S5: shared value/effect semantics, ordered state transitions, logical regions and alias rules, memory profiles, scheduling/resource constraints and independently checked certificates. See [Phase 02](../hls-semantic-architecture/02_Execution_and_Temporal_Semantics.md), [Phase 03](../hls-semantic-architecture/03_Memory_and_Alias_Model.md) and [Phase 04](../hls-semantic-architecture/04_Scheduling_and_Allocation.md). |
| U6 Композиция и инструменты | соответствующие U4/U5 срезы | S6/S7: hierarchical materialization, Design Set, typed IP/channels, target-specific bindings and pinned tools. Explore CIRCT SSP or scheduling APIs behind a version-pinned feasibility gate; do not make tool availability or documentation evidence an implementation claim. See [Phase 04](../hls-semantic-architecture/04_Scheduling_and_Allocation.md). |
| U7 Инженерная интеграция | U1, затем соответствующие U2–U6 срезы | Fixed-input replay, producer/consumer compatibility, mutation and independent source-shape/composition corpus; cold/warm performance, reproducibility and DSE only after measured baselines. Candidate output and qualification evidence retain separate gates. See [Phase 07](../hls-semantic-architecture/07_Delivery_and_Acceptance.md). |
| U8 Строгая квалификация | соответствующий инженерный срез + независимые предпосылки | M0-Q, M6-Q/M8-Q и P02/P06 acceptance; Q по одному конкретному scope, FPGA/ASIC отдельными воротами. Не ждать всех U4–U7. |

U4 начинается параллельно U2–U3 на независимых fixtures. U7 и U8 готовят проверки с U0. Для каждого нового semantic capability [матрица срезов](08_SEMANTIC_SLICES.md) связывает варианты C# формы с независимым примером вне 8080, граничными значениями, мутациями и проверкой отказов. Переход с текущего scalar path требует подтверждения совместимости, отказов и replay. Варианты адаптера CIRCT и проверяемые условия расписания рассматриваются в [Phase 04](../hls-semantic-architecture/04_Scheduling_and_Allocation.md). Квалификация идёт отдельно по готовым семантическим срезам и применимой приёмке.

## Управление

Единый владелец политики — Core contracts; HB и Studio согласуют минимальную версию. Один PR на логическую задачу Ux-HB/CW/ST, ссылается на общий ID, фиксирует вход/выход, совместимые версии, положительный/отрицательный тест, фактические команды/exit и статус. Сначала additive readers и тесты, потом writers/host, потом включение режима. Если соседний компонент не готов — feature off, без скрытого fallback. Откат — отключить новый маршрут, не переписывать старые receipts. Не менять Golden, веточные защиты, доверенные ключи и CI для получения искусственного PASS.

Метрики U0/U7: длительность restore/capture/build/load, ручные pin updates на запуск, частота refusal по причинам, cold/warm time, количество поддерживаемых независимых roots, матрица регрессий строгого режима. Сроки и проценты ускорения определить после базовых замеров. План не заменяет STATUS/registry/P15 и не закрывает существующие задачи.

[M6 — независимая verification, M8 — публикация и handoff](05_TRACEABILITY.md). M6-P по запросу относится к конкретному запуску, а проверка новой семантики обязательна при разработке. M6-Q/M8-Q требуют применимой независимой приёмки.

## История

[Архив срезов и запусков](REFRACTORING_EVIDENCE_ARCHIVE_2026-12-13.md#readme). Архивные записи относятся к указанным в них входам и ревизиям.

R48 закрывает следующий диагностический dependency step после state/value CFG join: явный memory phi, exact region/version edges и ordered join effects поверх объединённой версии памяти. Это не memory admission. Независимые HB R18/R40 graph/Csc аудит подтвердил отсутствие production universal-capture host и отсутствие доказанного production fresh-run binding; ADR-0028 owner decisions остаются условием, поэтому writer NotRun, real Csc consumption NotEstablished, M0-Q Blocked.

R49 продолжает diagnostic memory-SSA coverage через fixture-supplied MayAlias окна и отдельные disjoint backing regions с независимыми версиями phi. Производственная память остаётся заблокирована ADR-0020; следующий безопасный scheduling-срез — извлечение зависимостей для поддерживаемого pure/non-memory typed SSA и явного EffectOrder с независимой проверкой ScheduleCertificate. Memory effects в расписание не включаются.

Recovery backlog task 6 replayed the current Core CLI R0 checklist: ten captured commands passed on `b6040c7`/SDK `11.0.101`; the historical failure is `NotReproduced` while its exact original invocation remains unavailable. See the [CLI R1 receipt](../../current/STATUS-recheck-2026-12-14-cli-r1.md).

R50 добавляет source-pinned typed dependence extraction для прямолинейного non-memory перехода и независимую проверку вручную выданного ScheduleCertificate. Операционные latency/delay и EffectOrder separation заданы явным fixture profile; источник не задаёт cycle timing. Это feasibility only, без scheduler selection и без расписания memory/CFG. Следующим шагом можно расширять source-bound dependence extraction и certificate cross-check в пределах уже поддерживаемых pure/non-memory форм.

R51 добавляет второй pure/non-memory пример с другой формой SSA: Roslyn scalar builder извлекает независимые Add и Multiply, сходящиеся в финальный Add; два Value edges привязаны к source-pinned методу и проверяются через feasibility certificate. 729 compiled-C# oracle inputs passed. Это не расширяет grammar или state/CFG/memory scheduling; детали и pins в [R27](../../current/STATUS-recheck-2026-12-14-r27-pure-ssa-dependence.md).

R52 добавляет к source-bound SSA профилю typed byte/sbyte → Int32 Convert, Add и unchecked Int32 → UInt16 truncation; три ребра def-use подтверждены и 65,536 входных комбинаций сверены с независимым oracle. Это остаётся pure straight-line feasibility experiment, без расширения CFG/memory scheduling; [R28 receipt](../../current/STATUS-recheck-2026-12-14-r28-convert-add-dependence.md).
