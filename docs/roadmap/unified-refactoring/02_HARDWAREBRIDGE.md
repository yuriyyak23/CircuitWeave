# 02. HardwareBridge — план и текущая точка

**U0-D / U2-HB1 · SIMP-02/10 · r10.** [Проверка отдельного графа](../../current/STATUS-recheck-2026-12-14-r10.md) с отключёнными legacy fixtures показала 0 project references и 0 package references. Пять привязок в одной сессии проверены на четырёх request SHA. Повторный запрос с новым ID проходит, подмена ID ранее выданной привязки отклоняется. Это диагностический контроль адаптера. Для M0-P нужны отдельный host и подтверждённое потребление Csc по ADR-0028.


**U0-D / SIMP-02,10 · 2026-12-14.** [Проверка r9](../../current/STATUS-recheck-2026-12-14-r9.md) подтверждает независимую сборку существующего CoreHlsRequestV2.ContractTests без Companion. Один синтетический capture дал стабильные snapshot bytes и четыре разных request SHA при выборе Add, GetLow, другого module intent и другой цели. Повтор Add детерминирован, изменение байтов под прежним pin отклонено. Статус CandidateOnly/NotAdmitted. Остаются открыты production host graph, хранение snapshot и привязка нового запуска к фактическому Csc по ADR-0028.

**U2 current boundary · 2026-12-14.** R14 keeps immutable snapshot reuse under distinct request/capture-run IDs as a synthetic fixture. R15 independently demonstrates that one pinned direct Csc process consumes a disposable analyzer-config nonce; R16 rechecks four current entrypoint graphs and finds no independent universal capture host among those graphs. R17 independently verifies the retained 70-file disposable R40 manifest and expected negative copies. These results remain diagnostic and do not establish production request binding, capture, or operand path/byte stability through Csc exit. ADR-0028 is still Proposed/Pending the four owner roles and independent verifier; production writer/host remains `NotRun`, production same-run Csc consumption `NotEstablished`, and M0-Q `Blocked`. See [HardwareBridge STATUS R14–R17](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md#r14--synthetic-capture-runrequest-identity-binding--2026-12-14).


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

Уточнения SIMP-02/10. `HardwareBridge.Companion.csproj` включает `SourceSnapshot/*.cs` (включая `CoreHlsSdkProjectCaptureAdapterV1`) и ссылается на HybridCPU Roslyn, CIL и Core. Это подтверждает сборочную связность. До выделения инвентаризировать entry points и транзитивный граф host. Цель U0-D/U2-HB1: независимый locked clean build и bounded capture универсальной части, с отдельным opt-in Companion для ISA facts. Строгий paired import и ошибки сборки Companion остаются самостоятельными работами.

Замораживать поузловые compiler inputs, включая graph/TFM/config/globals, source/generated bytes, references, analyzers, AdditionalFiles, analyzerconfigs и compiler/SDK identity. Выбор exact owned root, hardware intent и target относится к запросу. Reuse требует точной snapshot identity, повторной проверки применимых pins и отдельной привязки новых runs. Smoke для повторного использования проверяет два root, смену intent без повторного capture, mutation входных bytes и отказ на переносе evidence между runs. См. [SIMP-02/10](07_EXECUTION_PACKAGES.md#external-simplification-review).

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


R11 audit reconfirmed a zero-reference adapter fixture graph. Run identity is process-local; production host, actual Csc consumption and ADR-0028 remain open. See [r11](../../current/STATUS-recheck-2026-12-14-r11.md).
**R18 recheck / R24 independent audit · 2026-12-14.** Повторный аудит universal capture и fresh-run binding при HB HEAD `46c816984de3161f35cf8a5cfd95f104c7706d25` подтверждает: независимый production host отсутствует в четырёх проверенных MSBuild graphs; синтетические immutable snapshot/request IDs и direct-Csc nonce не доказывают production Csc consumption или стабильность входных путей/байтов до завершения child process. ADR-0028 owner decisions остаются блокером. Production writer/host `NotRun`, real Csc consumption `NotEstablished`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, qualification `NotEstablished`; strict `CWHLS1017` сохраняется. [Core R24 receipt](../../current/STATUS-recheck-2026-12-14-r24-memory-phi.md) · [U8 custody preflight](../../current/U8-preflight-2026-12-14-r1.md).
