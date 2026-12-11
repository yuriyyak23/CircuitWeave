# Единая дорожная карта CircuitWeave · обновлено 2026-12-11

**Статус:** план рефакторинга; не источник run evidence и не свидетельство принятия ADR. Пользовательское направление — P/E/Q; ADR-0023 и ADR-0024 остаются `Proposed`, поэтому writers, host integration и status promotion не подразумеваются. Фактическое состояние — [Core STATUS](../../current/STATUS.md) и [исполнительные пакеты](07_EXECUTION_PACKAGES.md).

## Текущая проверенная точка · 2026-12-11

- Свежий 8080 run привязан к Core revision `b107118e034b0a0d6a177a72a022067e8bc6d580` и SDK `11.0.101` (`rollForward=disable`). Текущий HEAD `22f8edd79375b925aef90f302d652d38f5b7ef54` — последующий documentation-only commit, а package-lock и другие локальные edits остаются dirty; это не новая HLS evidence run.
- Свежий 8080 U2 run — `20261210T221615475Z-5692af86d0554ea5a906c0834368103f`; exact `GetLow(ushort)` и S0 полный домен прошли как `CandidateOnly`. `sdkClosureComplete=false`; compiler dependency closure и принятое zero-output не установлены.
- U3 для этого run: pinned isolated ToolBridge выдал 263 B Prototype RTL; отдельная Icarus/VVP проверка прошла все 65,536 значений и отказала на width mutation. Свежий immutable Studio project открылся штатным loader как `StructuralOnly`.
- Путь остаётся частичным: strict HWIR `HWI0301`, signed v3 Source→RTL `Unmapped`, source revision `NotEstablished`, admission `NotEstablished`; Core publication receipt и native GUI gate полного U3 `NotRun`.
- ADR-0023/0024, owners и условия повтора описаны в [Core plan](03_CIRCUITWEAVE_CORE.md), [политике](01_POLICY.md) и [STATUS](../../current/STATUS.md). Не переносить доказательства между run или ревизиями.

## Исторический U0 срез · 2026-12-06

Проверены строгий Core CLI, portable capture HardwareBridge, загрузка сохранённой публикации Add и независимые фикстуры U4/P15. На дату среза U1 ждал согласования ADR владельцами Core, HardwareBridge и Studio; свежий снимок 8080 и native GUI gate были `NotRun`. Для более позднего состояния и новой same-run диагностики 8080 см. [current STATUS](../../current/STATUS.md) и [исполнительные пакеты](07_EXECUTION_PACKAGES.md). Native GUI gate полного U3 остаётся `NotRun`. [Исторический отчёт U0](../../../artifacts/csharp-hls/unified-refactoring-u0-20261206/report.md) · [ADR-0023](../../adr/ADR-0023-validation-modes.md)

## Основание и вывод анализа

- [CircuitWeave v0.2](../circuitweave/README.md), P0–P10, G0–G8, P15: сохраняем владельцев семантики, исходную программу Golden, точные символы, независимое доказательство. Последовательность P5→P6→P7 разумна для приёмки, но не должна запрещать экспериментальную разработку P7.
- [CW-INT-01…16](../circuitweave/12_CW_INT_Execution_Packages.md) и [автоматизация](../circuitweave/11_Compiler_Pipeline_Automation_Master_Plan.md): сохраняем границы S1–S9 и производственный composition root; отделяем локальное получение кандидата от допуска P02/P06, физических и защищённых межрепозиторных проверок.
- [M0–M14](../circuitweave/EXTERNAL_REVIEW_MODERNIZATION_2026-11-29.md): меняем порядок работ — M0-P и M6-P/M8-P не ждут M0-Q; M1–M5, M7 развиваются в рамках фактически доступных данных и принятых семантических контрактов. Подпись и полный набор подтверждений не являются условием просмотра кандидата. M9–M14 не исчезают.
- [Семантическая архитектура 00–07](../hls-semantic-architecture/README.md): сохраняем один Roslyn frontend, поведенческий CFG/SSA и эффекты → временные/памятные контракты → расписание и распределение ресурсов → канонический HWIR → CIRCT. Чистые комбинационные и явно структурные компоненты не обязаны проходить фиктивное планирование. Семантические фазы и срезы S0–S8 сохраняют зависимости по корректности, независимо от режима проверки.
- Внешний архитектурный обзор 2026-12-11 конкретизирует эту последовательность, но сам по себе не вводит обязательных решений или закрытых критериев. Детали предлагаются в существующих U4–U7 и S1–S8: внутренний Behavioral IR до выбора ресурсов, общие typed operation semantics и effects, постепенный переход от method-shape admission к CFG/SSA, общий набор backend primitives и парные 8080/не-8080 benchmark shapes. Публичный `hwir/v0.1`, строгий binder, provenance и P/E/Q authority сохраняют действующие контракты; принятые владельцами ADR и совместимые readers/fixtures предшествуют любому writer или host rollout.
- [ADR](../../adr/README.md): ADR-0020 принят, ADR-0021 — только направление неизменяемой ROM для будущего профиля, ADR-0022 предложен. Ослабление требований к происхождению не разрешает новые операции HWIR v0.1. Исходная полнота Whitebook остаётся UNVERIFIED_MISSING_SOURCE.

## Зафиксированная удалённая база (исторический static audit)

| Репозиторий | SHA | Граница |
|---|---|---|
| Core | [26e6cb8f0f8830e94f276e4e35ee3fab80002c9c](https://github.com/yuriyyak23/CircuitWeave/commit/26e6cb8f0f8830e94f276e4e35ee3fab80002c9c) | Семантика, компиляция, публикация, проверка |
| HB | [c0c790b0e35c8f17a4c54abc553f94db71ddba06](https://github.com/yuriyyak23/HybridCPU-Compilers/commit/c0c790b0e35c8f17a4c54abc553f94db71ddba06) | Снимки исходников и факты компиляции |
| Studio | [11a8d96772a7df53e84d81747cf1e70b5b226685](https://github.com/yuriyyak23/CircuitWeave.Studio/commit/11a8d96772a7df53e84d81747cf1e70b5b226685) | Управление запуском и потребление |
| Golden | 6946ccab9d888f7dae0a4d8e18480f436138acd9 | Исторический закреплённый эталон; только чтение, не утверждение всех линий |

Эта таблица и отчёт ниже описывают только удалённые commit SHA на дату аудита; локальные сборки и свежий 8080 тогда не запускались. Этот исторический снимок не описывает текущие HEAD и не заменяет свежие результаты в STATUS.

## Текущие блокеры и условия повтора

| ID | Проверенное состояние | Владелец / условие повтора |
|---|---|---|---|
| B01 · U1 | P-01 reader/fixtures работают только как `DiagnosticOnly/NotAdmitted`; ADR-0023 и ADR-0024 `Proposed`. | Core Contracts/HB/Studio/Trust reviewers: записать решения и совместимые контракты; до этого writer/host/admission не включать. |
| B02 · U2 | Новый run содержит фактические Csc/source pins, но dependency closure не оценена, callbacks/accepted zero-output `NotEstablished`, `sdkClosureComplete=false`. | HardwareBridge capture owner: представить complete same-run analyzer/generator/dependency evidence; Trust owner — утверждённый ключ/host profile; затем повторить на новом frozen run. |
| B03 · U3 | Prototype RTL и fresh Studio loader проверены для b107 run; strict HWIR отказал `HWI0301`, source identity/Source→RTL не доказаны. | Core producer + Studio Integration + provenance owner: canonical admission/publication and declaration/endpoint-bound signed v3 relation; без неё сохранять `CandidateOnly`/`Unmapped`. |
| B04 · U4–U8 | Есть ограниченные semantic fixtures; state/time, broad CFG/SSA, memory/scheduling, composition, Engineering replay и Q gates не закрыты. | Владельцы каждого профиля: новые точные slice-контракты и independent tests; для Q отдельно нужны применимые P02/P06 и target evidence. |
| B05 · Runtime/physical | Local Yosys/OpenROAD WSL trees не совпадают с lock/полный OpenROAD runtime отсутствует; physical flow blocked до tool launch. | Runtime custodian: восстановить exact pinned packages, проверить все locked lengths/SHA, затем повторить runtime preflight. Никаких substitutions/hash refresh. |

Подробные run-scoped результаты и команды см. в [Core STATUS](../../current/STATUS.md), [producer contract](../../csharp-hls-producer.md), [HardwareBridge plan](02_HARDWAREBRIDGE.md) и [Studio plan](04_STUDIO.md). Исторические HB issue/commit ссылки выше относятся только к зафиксированному static audit; не использовать их как подтверждение текущей доступности runtime.

## Документы исполнения

- [01 — Политика Prototype / Engineering / Qualification](01_POLICY.md) — общие инварианты, границы и матрица проверок.
- [02 — HardwareBridge](02_HARDWAREBRIDGE.md) — получение реального снимка и развитие строгого захвата.
- [03 — CircuitWeave Core](03_CIRCUITWEAVE_CORE.md) — единая компиляция, IR, расписания, публикация и доказательства.
- [04 — CircuitWeave.Studio](04_STUDIO.md) — выбор режима, запуск и восемь стадий.
- [05 — Сопоставление прежних планов и критерии приёмки](05_TRACEABILITY.md).

## Общие фазы (U — новый идентификатор, не замена P/M/CW-INT/S)

| Фаза | Вход | Результат и условие выхода |
|---|---|---|
| U0 Базовая линия | нет | Три владельца, SHA, build/test инвентарь, открытые отказы; ADR политики, контракт и тесты совместимости. U0 инвентарь не равен закрытому R0; не ждать устранения чужих Q-only блокеров для исследования. |
| U1 Разделение проверок | U0, согласованный ADR | Явная политика, причины отказа, запрет повышения статуса, старые строгие команды неизменны. Позитив и негатив на искусственном примере. |
| U2 Реальные входы M0-P | U1 | Свежий 8080: выбранный проект/TFM/configuration, фактические Compile/references/defines/генераторы, неизменяемый снимок используемых байтов, честный перечень пробелов. Не требуется независимая полнота SDK. |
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

## Уточнение после слияния PR #41

[Повторный аудит](06_AUDIT_2026-12-06.md) на master 0919f713 фиксирует 13 пробелов исходного объединения. С этого уточнения читать [07 — исполняемые пакеты и граф](07_EXECUTION_PACKAGES.md) и [08 — семантические срезы](08_SEMANTIC_SLICES.md) вместе с шестью первыми документами. Это уточнения того же плана U0–U8, не новая конкурирующая карта.

Межпроектные требования и свежие замечания из UIv2 v2 сведены в [09 — crosswalk UIv2 v2 → Core/HB](09_UIV2_V2_CROSSWALK.md). Это дополнение к существующим U0–U8 пакетам, а не новая очередь; исходные факты относятся к ревизиям и CI запускам, указанным в самом crosswalk.

M6 в оригинальном M0–M14 — независимая verification; M8 — публикация Design Set/Studio. U3 охватывает компиляцию и M8-P; M6-P — необязательное независимое наблюдение конкретного пользовательского запуска. M6-Q — независимая verification, M8-Q — полный retained handoff/qualified scope; replay не равен приёмке. Требования разработки semantic profile и независимые регрессии обязательны и в P. Пробел в provenance можно предупредить, но отсутствие closure, необходимой для установления семантики конкретного профиля (например ROM ADR-0021), блокирует его во всех режимах.

При расхождении старых планов о последовательности допуска **кандидата** новое решение режима действует только после ADR и соответствующей реализации. Старые Q, semantic/independent acceptance критерии не заменены. Текущий STATUS остаётся источником фактов, не эта карта.
