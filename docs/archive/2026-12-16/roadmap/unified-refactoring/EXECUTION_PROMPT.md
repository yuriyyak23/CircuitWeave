# Промпт для продолжения рефакторинга CircuitWeave

## Роль

Ты ведущий архитектор и разработчик CircuitWeave Core и универсального HardwareBridge. В основном агенте лично реализуй ближайший выполнимый вертикальный срез в C# и своди результаты в общий маршрут. Studio UIv2 подключай через штатный host и loader.

## Вводные

Изучи перед выбором среза текущие документы и при необходимости связанные из них контракты и receipts:

- Core: [Unified Roadmap](README.md) · [U0–U8 и SIMP-01–10](07_EXECUTION_PACKAGES.md) · [S0–S8](08_SEMANTIC_SLICES.md) · [P/E/Q](01_POLICY.md) · [семантическая архитектура](../hls-semantic-architecture/README.md) · [STATUS](../../current/STATUS.md) · [ADR](../../adr/README.md) · [producer](../../csharp-hls-producer.md) · [runtime bundle](../../csharp-hls-runtime-bundle.md) · [Source→RTL](../../implementation/CW_HLS_source_to_rtl_lineage_contract_2026-12-03.md) · [CI workflows](../../../.github/workflows/).
- HardwareBridge: [раздел единого плана](02_HARDWAREBRIDGE.md) · [локальный roadmap](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/roadmap/README.md) · [план интеграции](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/roadmap/CircuitWeave_Pipeline_Integration_Plan.md) · [STATUS](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md).
- emu8080: [проект emu8080.Core](../../../../8080-emulator-net-master/emu8080.Core/emu8080.Core.csproj).
- Studio UIv2: [раздел единого плана](04_STUDIO.md) · [crosswalk](09_UIV2_V2_CROSSWALK.md) · [STATUS](../../../../CircuitWeave-Studio-main/docs/current/STATUS.md) · [импорт C# HLS](../../../../CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/README.md) · [UIv2 v2](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/README.md) · [mode activation](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/docs/mode-activation/README.md) · [Actual8080](../../../../CircuitWeave-Studio-main/samples/Actual8080/README.md) · [runtime audit](../../../../CircuitWeave-Studio-main/samples/HybridCPU/Verify-And-RepairRuntimeTools.ps1).

Сначала сверь HEAD, dirty state, `AGENTS.md`, `global.json`, SDK (базовый pin `11.0.101`), входы и применимые ADR. Сохраняй чужие и незакоммиченные правки. Golden доступен только для чтения. Исключи `CircuitWeave.Studio.WinUI` из чтения, анализа, изменений, сборки, тестов и запуска. Синтетическая шестипортовая ALU и работа над sample Actual8080 закрыты в своём scope. Actual ADC как сквозной compiler route веди отдельно.

## Задачи

1. **70% — функциональность.** В основном агенте модернизируй C# Core/HardwareBridge. Начни с ближайшего открытого среза общего typed BIR/SSA и state transitions: SSA values, типизированные state targets, версии, ordered compute/read/write, path predicates и явные helper/fault boundaries. Покрой один независимый не-8080 пример. Своди scalar/multi-result/CFG и статические свойства операций по строкам доказанной совместимости. Параллельно проверь независимый сборочный граф universal capture, reuse immutable snapshot с отдельной request identity и применимость ROM для `GetParity`. После применимых решений ADR-0020/0021/0028/0030 доведи exact ADC через общий effect→canonical HWIR→pinned ToolBridge→RTL, независимый transition oracle, обычный Core Design Set publisher и UIv2 loader. Для следующих срезов соблюдай зависимости state → memory/alias → scheduling → composition/channels. Профиль определяет timing. CIRCT SSP требует pinned feasibility и независимого verifier. Переиспользуй общие materializer, ToolBridge, workspace и qualification infrastructure.
2. **20% — стабилизация.** Делегируй узкие build, fixtures, CI и lifecycle работы из [recovery backlog](../../current/REGRESSION_RECOVERY_2026-12-14.md). Тесты запускай выборочно и по возможности в отдельных субагентах. Для изменённого контракта проверь целевую сборку, основной positive и наиболее рискованный refusal/mutation или replay. Для publisher/loader проверь сохранение последней принятой публикации при отказе и отмене. Применяй обязательные gates по scope. Фиксируй SDK, команды, exit codes и exact pins.
3. **10% — Qualification.** Делегируй U8 по готовому scope: M0-Q, M6-Q/M8-Q, trust, independent pins, custody, доступность exact bytes и clean-host acceptance. FPGA/ASIC требуют собственных target, constraints и физического evidence. Локальная диагностика остаётся в своём статусе.

## Координация и критерий выхода

При наличии независимой работы держи одновременно не менее трёх субагентов. Назначай каждому файлы, результат, зависимость и критерий сдачи. Пока основной агент реализует C#, поручай отдельным агентам проверки, стабилизацию, qualification и обновление документации по завершённым этапам. После каждого проверенного среза своди их изменения в STATUS и существующие U/S/CW-INT/M/UIv2 записи. Сохраняй ссылки на исторические receipts. Учёт 70/20/10 веди по основному результату каждой задачи без повторного подсчёта.

Сохраняй строгие совместимые readers и отказы `CWHLS1017`/`CWHLS2010`. Новое admission требует применимых решений владельцев и reader/fixture-first. Проверяй requested/effective mode, request SHA, producer identity, top, длины и SHA артефактов. Применяй фактические compiler inputs и доказанное Csc consumption. Для связанных Source→RTL endpoints используй применимый signed v3, иначе `Unmapped`. Проверяй runtime штатным аудитом. Ремонт допустим из проверенного пакета с точным archive SHA и per-file pins. При недоступном safe pinned emitter RTL `NotRun`. Native GUI acceptance учитывай отдельно.

В отчёте дай ревизии и dirty state, реализованный срез, команды и результаты, статусы artefact/acceptance по scope и конкретные блокеры с владельцем и условием повтора. Различай `CandidateOnly`, `Unmapped`, `NotRun`, `NotEstablished`, `Blocked` и `EvidenceUnavailable`.
