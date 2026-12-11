# 02. HardwareBridge — план и текущая точка

Владелец реализации: универсальный HardwareBridge в репозитории HybridCPU-Compilers (`Compilers/HybridCPU_Compiler/HardwareBridge`). План не распространяется на legacy `HardwareBridge_intel8080`; Golden-исходники остаются read-only. Общая политика P/E/Q — [01_POLICY.md](01_POLICY.md), межпроектный порядок — [07_EXECUTION_PACKAGES.md](07_EXECUTION_PACKAGES.md), единый статус — [README.md](README.md).

Текущий HB checkout: HEAD `30a230584249baeb53481a320b131bedbc1901c3`; дерево содержит локальные изменения, поэтому этот HEAD сам по себе не описывает проверенный capture. SDK проекта — `11.0.101`. Детальные команды, pinned receipts и исторические проверки — в [HB current status](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md); старые исследования сохраняются в [HLS modernization roadmap](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/c0c790b0e35c8f17a4c54abc553f94db71ddba06/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/roadmap/HLS_Modernization_Roadmap_20261129.md) и [CircuitWeave pipeline integration plan](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/c0c790b0e35c8f17a4c54abc553f94db71ddba06/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/roadmap/CircuitWeave_Pipeline_Integration_Plan.md).

## Текущее решение по 8080 · 2026-12-11

Свежий Core run `20261210T221615475Z-5692af86d0554ea5a906c0834368103f` на Core HEAD `b107118e034b0a0d6a177a72a022067e8bc6d580` прошёл Core capture и S0 replay. Он выбрал owned symbol `emu8080.Core.Utils.GetLow(System.UInt16):System.Byte`. Core ToolBridge отдельно выпустил Prototype RTL 263 B (`04d821940c7e5cdcd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e`); независимые Icarus/VVP проверили 65,536 значений, оба процесса завершились с кодом 0. Свежий immutable Studio CandidateOnly проект открылся через обычный `StudioWorkspaceLoader` как `StructuralOnly`; он не повышает producer qualification.

**Это не запуск HardwareBridge producer/capture.** Core run, Core ToolBridge и Studio smoke не являются HB receipt или HB acceptance. HB v1/v2 capture readers остаются `DiagnosticOnly/NotAdmitted`; нового HB writer/host, Csc-observation admission или same-run Core↔HB producer join в этом маршруте не было.

Для этого run сгенерированный output наблюдался как 0 файлов, но запись остаётся `DiagnosticOnly/NotAdmitted`; callback completeness и accepted zero-output — `NotEstablished`, dependency closure — `NotEvaluated`, `sdkClosureComplete=false`. Legacy strict request для него отдельно не повторяли; его прежнее поведение `CWHLS1017` сохраняется. Canonical HWIR строго отвергнут с `HWI0301`, Source→RTL остаётся `Unmapped`, `sourceRevision=NotEstablished`. ToolBridge profile `Proposed`, RTL/verifier receipts `CandidateOnly`. Полные pins и ограниченная область этих результатов находятся в [Core STATUS](../../current/STATUS.md#fresh-u3-prototype-getlow-rtl-and-independent-verification--2026-12-11--candidateonly); результаты Studio loader — в отдельном свежем проекте Actual8080.

U2/U3 для универсального HB остаются **Open**. Не считать Core или Studio CandidateOnly route заменой HB production capture и не переносить свежие receipts между producer identities.

## Пакеты и критерии выхода

### U0 — воспроизводимая база и сборка

- Зафиксировать revision и dirty state, SDK/CLI, проектный граф, реальные Compile/reference/analyzer inputs и выбранную конфигурацию.
- Отдельно установить, что собирается без Companion, а где Companion и production contracts являются обязательной зависимостью. Не подменять отсутствующие production models заглушками и не удалять вызовы для зелёной сборки.
- Выход: точная матрица команд/exit codes и подтверждённая причина каждого build/CI блокера. Текущие отдельные успешные HB сборки на SDK 11.0.101 не доказывают чистого полного дерева или 8080 capture.

### U1 — межпроектные режимы и читатели

- Core владеет политикой и admission. До writer/host расширений согласовать ADR и versioned reader; HB переносит наблюдаемые факты и отказывает на неизвестной/неполной семантике.
- Запрос явно задаёт режим; host сверяет effective mode ответа. Legacy strict routes, включая `CWHLS1017`, остаются неизменными. Запрещены auto-downgrade, статусное повышение и подмена строгих артефактов.
- P/E/Q не ослабляют проверки байтов, типизацию, нужную semantic closure и execution isolation. P разрешает только явно указанные provenance gaps и возвращает `CandidateOnly`; E фиксирует immutable snapshot/session lock для replay; Q требует независимые pins и применимую приёмку.
- Сейчас: общие RunPolicy/FileIO/process-isolation/node-build readers и fixtures проверялись отдельно, но они остаются `DiagnosticOnly/NotAdmitted`. ADR-0023/0024 `Proposed`; P-01 и writer/host review не приняты. `sdkClosureComplete=false` не менять без доказательства полноты.

### U2 — фактический C# project capture

- Для каждого узла связать locked restore/project assets с фактическим Csc: ordered Compile bytes, defines/compiler options, references/metadata, package/framework assets, child globals/edges и необходимые SDK/import effects. Сохранить exact source snapshot, Csc invocation/response и генераторные байты либо допустимый подписанный zero-output.
- MSBuild evaluation не считать Csc execution; `MSBuildAllProjects` и `GetItemProvenance` не считать полным import/Update журналом. Target/Csc execution разрешён только утверждённым изолированным host и bounded receipt.
- HB capture фиксирует наблюдаемый compiler/project контекст и coverage для точного узла и запуска. Он не выбирает owned symbol вместо Core, не выводит значения C# и не присваивает capture фактам семантический смысл. Core строит Roslyn `Compilation` из замороженных входных bytes, выбирает точную owned declaration и применяет typed intents/companions и Core-owned lowering. Отсутствующие references, generated bytes или execution observations остаются явным неполным coverage и приводят к отказу соответствующего шага.
- Текущий Core run выше не закрывает U2-HB. HB capture owner должен сформировать свой versioned receipt или согласованный Core↔HB adapter, связанный с теми же run/request/source bytes. Необходимые поля/negative cases и порядок reader-before-writer — по [01_POLICY](01_POLICY.md).

### U3 — handoff в Core и Studio

- Join точный `runId`, explicit requested/effective mode, request SHA, owned symbol, source/capture bytes и producer identity. При несовпадении — `Refused`; отсутствующий результат остаётся `NotRun`/`NotEstablished`.
- Для выбранного scalar method: canonical HWIR и validation, фактически эмитированный RTL через pinned isolated ToolBridge, immutable publication и normal non-WinUI Studio loader. CandidateOnly preview не закрывает canonical route, provenance mapping или producer acceptance.
- Текущий Core GetLow Prototype RTL/Studio smoke — только отдельный cross-project candidate. HB должен сначала выпустить собственное same-run capture evidence и Core должен проверить его reader; сохранять `HWI0301`, `Unmapped` и `CandidateOnly` до соответствующих gates.

### U4–U6 — независимые semantic slices

- Реализовывать по одному ограниченному срезу, с точными owned symbols, типами/ширинами/signedness/overflow/effects, независимым oracle и refusal mutations. Generic lowering не ветвить по именам методов.
- State/time брать из ADR-0020; ROM-профиль планировать по ADR-0021. State, memory, scheduling, composition и channels следуют зависимостям Core roadmap. Ни один fixture не означает поддержку всей CPU/языковой области.
- Handoff в HB содержит только наблюдаемые bytes/metadata/source spans/call edges; semantic authority и Golden oracle не переносить в HB. Любой будущий Behavioral IR, effect graph или schedule projection остаётся Core-owned и internal, пока отдельное versioned contract decision не определит публичный handoff; HWIR v0.1 и legacy readers не меняются неявно.
- Сравнивать эквивалентные формы одного среза и композиции поддержанных операций на exact source pins. Для каждого 8080 среза добавлять отдельный непроцессорный benchmark там, где он проверяет ту же capability. Корректность, provenance, admission и performance измеряются раздельно; benchmark без указанного input, revision, profile, tool identity и scope не является доказательством generalization.

### U7 — bounded replay/совместимость

- Проверить exact immutable snapshot, repeated cold/warm replay, renamed checkout, limits, missing/duplicate/reordered chunks, bad hashes, cancellation и сохранение последней публикации.
- Парные Core↔HB tests покрывают поддержанные версии, strict legacy, неизвестную/несовместимую версию и режимы без downgrade. Reader и общие fixtures предшествуют writer; неизвестная обязательная версия или несовпадающий requested/effective mode отказывают, а необязательное отображение может быть unavailable только без потери integrity проверок. Раздельно показывать capture, executed-Csc provenance, semantic result и admission.

### U8 — Qualification

- Не начинать Q, пока независимые владельцы не закрепили pins, trust/key custody, применимый host/SDK/dependency closure, Core binding и target constraints.
- FPGA/ASIC physical results — отдельные доказательства с конкретными target, constraints, tools и measurements; RTL/tool smoke не является signoff.

## Блокеры и передача владельцам

| Владелец | Недостающий контракт/доказательство | Условие повторной проверки |
|---|---|---|
| HardwareBridge capture owner (имя/согласование не зафиксированы) | Versioned same-run capture: фактические Csc roots/response, generated bytes или подписанный accepted-zero-output, нужные import/SDK/dependency rows и bounded host receipt | Новая изолированная capture для run `20261210T221615475Z-5692af86d0554ea5a906c0834368103f` либо нового run; точные bytes/SHA проходят HB reader и Core paired reader |
| Core contract owner (approval не установлен) | Принятие ADR-0023/0024, типизированного effective-mode/closure contract и writer/host admission; определить, покрывают ли действующие ADR будущую внутреннюю Behavioral IR/effect/scheduling границу | Запись принятого решения с compatibility/refusal/rollback; затем совместимые Core/HB versioned-reader и writer fixtures. До решения сохранять internal-only scope и не менять публичный HWIR |
| Source-origin owner (не назначен в evidence) | Подтверждённая связь source snapshot и конкретной декларации/endpoint | Контракт source identity принят, exact source pin и декларация проверены; иначе сохранить `Unmapped` |
| Trust/signing custodian | Независимые Q pins, signer/key custody и signature verification | Внешне подтверждённые pins/key custody плюс повторная проверка свежего immutable run |

## История и откат

Подробные исторические receipts/исследования остаются в [HB STATUS](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md) и в linked roadmap references above; они действуют только для своих revision, run и exact bytes. Эта страница — плановая сводка, не замена receipts. Старые schemas/strict gates/Golden не менять для прохождения локального кандидата. Откат новых opt-in readers/writers выполняется отключением их feature/profile после сохранения их receipts; старые route и evidence pointers не переписываются.