# 02. HardwareBridge — план и текущая точка

Владелец реализации — универсальный HardwareBridge в репозитории HybridCPU-Compilers (`Compilers/HybridCPU_Compiler/HardwareBridge`). План не распространяется на legacy `HardwareBridge_intel8080`; Golden-исходники остаются read-only. Общая политика P/E/Q — [01_POLICY.md](01_POLICY.md), межпроектный порядок — [07_EXECUTION_PACKAGES.md](07_EXECUTION_PACKAGES.md), единый план — [README.md](README.md).

## Текущая граница

HardwareBridge отвечает за наблюдение и передачу фактов сборки, изолированное выполнение закреплённых инструментов и bounded receipts. Core владеет семантикой C#, выбором точного символа, admission и canonical HWIR. Успех capture или emitter сам по себе не доказывает семантическую полноту, расписание, физическую пригодность или публикацию Design Set.

Actual 8080 U2 остаётся `NotRun`, `sdkClosureComplete=false`; эквивалентность actual ADC — `NotEstablished`. Доступные source-only package, runtime oracle, Roslyn диагностика и synthetic ALU experiment не связывают фактический Csc запуска `emu8080.Core` с потреблёнными source/reference/analyzer/analyzerconfig bytes и выходами генераторов. Для повтора нужен ADR-0028-approved observer того же процесса/запуска, PID/argv/response, финальный граф узлов, ordered identities и bytes входов с наблюдением чтений, полные генераторные результаты либо принятый run-bound zero-output, и compiler/tool identity. Пока этого нет, не повышать `sdkClosureComplete`.

Core effect-transition модель диагностическая и test-only. Она не реализует actual ADC extraction/lowering. Запрещены отдельные ADC-specific BIR, HWIR materializer, ToolBridge, Studio workspace и qualification infrastructure. Новая семантика остаётся Core-owned до принятого versioned contract и совместимых readers/fixtures.

## U0–U8 исполнение

### U0 — воспроизводимая база и сборка

- Фиксировать revision, dirty state, SDK/CLI, проектный граф, Compile/reference/analyzer inputs и выбранную конфигурацию.
- Различать сборку отдельных проектов и проверку полного чистого дерева. Не подменять отсутствующие production models заглушками.
- Для каждого результата сохранять команду, фактический exit code и привязанные входы.

### U1 — межпроектные режимы и читатели

- Core владеет P/E/Q policy и admission. Согласовать ADR и versioned reader до writer/host расширений.
- Явно передавать requested mode и сверять effective mode в том же producer response. Сохранять strict legacy routes, включая `CWHLS1017`. Не допускать auto-downgrade и повышения статуса без доказательств.
- P допускает только определённые policy provenance gaps и возвращает `CandidateOnly`; E требует immutable snapshot/session lock для replay; Q требует независимые pins и применимую приёмку.
- ADR-0023/0024/0027 остаются `Proposed/Pending` согласно текущему статусу. Reader-only проверки на синтетических fixtures не являются capture, writer/host admission или hosted CI приёмкой.

### U2 — фактический C# project capture

- Для каждого узла связать locked restore/project assets с фактическим Csc: ordered Compile bytes, defines/compiler options, references/metadata, package/framework assets, child globals/edges и необходимые SDK/import effects.
- Сохранить invocation/response, исходные bytes и результаты генераторов либо допустимое подписанное zero-output. MSBuild evaluation, `MSBuildAllProjects` и `GetItemProvenance` не доказывают потребление входа Csc или полный import/Update журнал.
- ADR-0028 требует решений владельцев Capture, Core Contracts/Trust и Windows Host о стабильной привязке path/bytes для упорядоченных `/analyzerconfig` operands и доказательстве потребления. Повторять capture после принятия этих решений и появления observer/package mechanism для того же запуска.

### U3 — обычная публикация и Studio import

- Применять существующий Core producer, атомарную публикацию Design Set/manifest/bounded receipt и штатный non-WinUI loader. Сверять bytes, lengths, SHA-256, top, request SHA, producer identity и requested/effective mode.
- Loader structural smoke или consumer-assembled project не закрывают Core publication, strict producer handoff или native acceptance. Native GUI gate полного U3 остаётся отдельным обязательным условием плана.

### U4–U6 — семантические срезы и RTL

- Использовать общий typed result/effect interface и общий materializer. Для каждого ограниченного среза закреплять owned symbol, типы, widths, signedness, overflow, effects, независимый oracle и refusal/mutation проверки.
- Для actual ADC нужны generic ordered state transitions, exact helper closure, state/time profile по ADR-0020 и parity ROM profile по ADR-0021. Не вводить method-name routing или ADC-specific emitter.
- Source→RTL связывать только применимым signed v3 для конкретной декларации и endpoint. Различать canonical HWIR SHA, validator digest, preview SHA и RTL SHA. Без этой связи статус `Unmapped`, при недоступном safe emitter — `NotRun`.
- ALU synthetic replay является ограниченным экспериментом с шестью outputs и полным набором 131,072 входных троек, а не general host admission и не доказательство actual ADC. Публичный `PrototypeLinuxRtlCandidateVerifierV1` остаётся GetLow-specific.

### U7 — bounded replay и совместимость

- Проверять immutable snapshot, cold/warm replay, renamed checkout, limits, missing/duplicate/reordered chunks, bad hashes, cancellation и сохранение последней публикации.
- Парные Core↔HB проверки должны покрывать поддержанные версии, strict legacy, неизвестную/несовместимую версию и mode mismatch. Reader и общие fixtures предшествуют writer. Неизвестная обязательная версия или несовпадающий mode должны отказать без изменения последней публикации.

### U8 — Qualification

- Начинать Q после фиксации независимых pins, custody ключей, применимых подписанных доказательств, clean-host deployment, SDK/dependency closure, Core binding и acceptance.
- FPGA/ASIC требуют отдельного target, constraints, tools и физических результатов. RTL/tool smoke не является signoff.

## Статус и исторические доказательства

Текущие ревизии, dirty state, команды, exit codes, pins, причины блокировки и условия повтора ведутся в [HardwareBridge STATUS](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md) и [Core STATUS](../../current/STATUS.md). Не дублировать здесь run-specific значения. Исторические receipts остаются привязаны к собственным revision/run/bytes в [архиве срезов и запусков](REFRACTORING_EVIDENCE_ARCHIVE_2026-12-13.md#02_hardwarebridge), [HLS modernization roadmap](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/c0c790b0e35c8f17a4c54abc553f94db71ddba06/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/roadmap/HLS_Modernization_Roadmap_20261129.md), [CircuitWeave pipeline integration plan](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/c0c790b0e35c8f17a4c54abc553f94db71ddba06/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/roadmap/CircuitWeave_Pipeline_Integration_Plan.md) и [U8 source package record](../../current/U8-next-20261213.md).
