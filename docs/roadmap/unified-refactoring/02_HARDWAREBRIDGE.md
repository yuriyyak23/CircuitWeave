# 02. HardwareBridge — план и текущая точка

**U2 reader recheck · HB R40 · 2026-12-15.** The NodeBuildEvidenceV2 reader/refusal suite was replayed on SDK `11.0.101`; locked restore, Release build and complete runner exited `0/0/0`, with 0 build warnings/errors. The runner reports three positive analyzerconfig fixture shapes and 41 refusals; its adjacent identity fixture reports 12 refusals and distinct run/request identities. All six command log/exit files exist and exits are `0`; logs are not independently hash-pinned. This is diagnostic reader/fixture evidence, not production capture: production admission `NotAdmitted`, `CscInputConsumption=NotEstablished`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`. ADR-0028 owner decisions and same-run path/byte stability through Csc remain open. See [HB R40 receipt](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS-recheck-2026-12-15-r40-nodebuild-v2-reader.md).

**U2 fresh-run lifecycle recheck · HB R42 · 2026-12-15.** The locked `CoreHlsRequestV2.ContractTests` restore/build/runner passed on SDK `11.0.101` (`0/0/0`, 0 warnings/errors). The full fixture suite rechecked graph refusals, response-byte/replay/cancellation/transition handling, snapshot-store lifecycle, and two pinned real Csc fixture runs. Immutable snapshot reuse remains stable under distinct fresh-run bindings; response bytes are rechecked. This remains diagnostic fixture evidence only: production capture `NotAdmitted`, `CscInputConsumption=NotEstablished`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, with ADR-0028 owner decisions and independent verification pending. See [HB R42 receipt](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS-recheck-2026-12-15-r42-corehls-request-contract.md).

**U2 shared-reader parity · HB R41 · 2026-12-15.** Core's paired `NodeBuildEvidenceV2.Tests` runner passed the same linked positive fixtures and all 38 shared refusal cases used by HB R40, plus its duplicate response-operand refusal. Restore/build/runner exited `0/0/0`; Core build reported 3,429 warnings and 0 errors. This proves parity only for the shared fixtures, not serialized-result equality or production capture. Core logs are retained in the Core checkout but not hash-pinned. Admission remains `NotAdmitted`, `CscInputConsumption=NotEstablished`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`; ADR-0028 owner review remains pending. See [HB R41 receipt](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS-recheck-2026-12-15-r41-nodebuild-v2-reader-parity.md).

**U2 current recheck · HB R39 · 2026-12-15.** Locked restore/Release build/runner for `CoreHlsRequestV2.ContractTests` passed on SDK `11.0.101` (`0/0/0`, build 0 warnings/errors). The runner reports capture graph/refusal and lifecycle checks, two pinned real Csc fixture runs, immutable snapshot reuse under fresh run identities/binding digest, and response-byte rechecks. Six log/exit files exist and three exits are `0`; logs were not independently hash-pinned. Diagnostic evidence only: `CscInputConsumption=NotEstablished`, production capture `NotAdmitted`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`; ADR-0028 owner decisions and same-run path/byte stability remain open. Git revision/dirty inventory `EvidenceUnavailable`. See [HB R39 receipt](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS-recheck-2026-12-15-r39-corehls-request-contract.md).

**U2 current recheck · HB R36 · 2026-12-15.** Replayed locked `CoreHlsRequestV2.ContractTests` restore/build/runner on SDK `11.0.101`; exits `0/0/0`, build 0 warnings/errors. The runner passed evaluated graph and analyzer path/length/SHA refusals, response-byte checks, failed replay/cancellation retention of the accepted request binding, lease rollback, and two pinned real Csc runs. This remains diagnostic fixture evidence: `CscInputConsumption=NotEstablished`, complete SDK/import/compiler closure `NotEstablished`, production admission `NotAdmitted`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, qualification `NotEstablished`. Parent repository `master` ref resolves to `891c1ecfdea25e6bdf56b9a3b9c342bd5a56269c`; `git status --short` fails with `-1073741801`, so dirty inventory is `EvidenceUnavailable`. ADR-0028 owner review and independent same-run Csc byte-consumption evidence remain open. See [HB R36 receipt](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS-recheck-2026-12-15-r36-analyzer-pin-refusals.md).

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

### R33 · capture graph SDK analyzer byte pins · 2026-12-15

HardwareBridge now pins the resolved SDK analyzer bytes in its diagnostic evaluated-graph digest and verifies changed/missing byte refusal; see [R33 receipt](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS-recheck-2026-12-15-r33-sdk-analyzer-byte-pins.md). This does not establish Csc input consumption or full SDK/import/compiler/runtime closure. M0-Q remains `Blocked`; admission `NotAdmitted`.

### R34 · failed transition bind lease rollback · 2026-12-15

The same-engine capture test now forces transition validation failure after snapshot import and proves the failed lease is released while prior request identity remains byte-stable and a later fresh run succeeds under bounded capacity. See [R34 receipt](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS-recheck-2026-12-15-r34-transition-lease-rollback.md). This is lifecycle test evidence only; Csc input consumption and full capture closure remain `NotEstablished`.

### R35 · post-import transition cancellation rollback · 2026-12-15

A deterministic same-engine test now cancels after scalar snapshot import while transition results are enumerated. It confirms the temporary lease is released, the earlier accepted binding is byte-stable, and a later fresh run succeeds under bounded capacity. See [R35 receipt](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS-recheck-2026-12-15-r35-post-import-cancel-rollback.md). This remains diagnostic lifecycle evidence; Csc consumption and full capture closure are `NotEstablished`.

### R36 · explicit analyzer graph pin refusals · 2026-12-15

The evaluated CSharpCapture graph fixture now refuses extra analyzer paths and stale length/SHA pins, in addition to changed/missing bytes and imported Compile mutations. The locked test host passed and reran existing fresh-run identity/rollback fixtures. This remains reader/fixture evidence: Csc consumption `NotEstablished`, production admission `NotAdmitted`, SDK/import/compiler/runtime closure `NotEstablished`. See the [R36 receipt](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS-recheck-2026-12-15-r36-analyzer-pin-refusals.md).
