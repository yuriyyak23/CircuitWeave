# 03. CircuitWeave Core — текущий план

**Область:** Core contracts, Roslyn frontend, canonical HWIR, backend/ToolBridge, verification и публикация. Этот документ задаёт зависимости работ; фактические сборки, отказы и receipt публикуются только в [Core STATUS](../../current/STATUS.md) и [execution packages](07_EXECUTION_PACKAGES.md). Предыдущая версия со смешанными планами и подробными run-записями сохранена в [архиве](03_CIRCUITWEAVE_CORE_PLAN_ARCHIVE_2026-12-11.md).

## Текущая проверенная точка · 2026-12-11

The latest captured 8080 U2/S0 run is `20261210T235016015Z-741b85c47a574195bf773a40a6e57e14`, produced on Core HEAD `eb3c8366fc810fcb2842f95271e7c21de5944409`, SDK `11.0.101` (`rollForward=disable`). Its manifest is 6,379 B / SHA-256 `2217d32707eefd79595dd9fa8a0e89069a7c94e6551877c574dcb60ead56ac46`. The checkout has since advanced to HEAD `1df432870cbba982643c78d2015170b286fdb6e1`; the diff from capture HEAD is empty under `src`, `tests` and `.github`, while the run remains pinned to `eb3c836`. This source comparison does not revise the run identity or establish `sourceRevision`.

| Пакет | Проверенное состояние | Что блокирует закрытие |
|---|---|---|
| U0 | Базовая ревизия и доступные gates записаны; целевые сборки и срезы запускаются на SDK 11.0.101. | Полный пакет межрепозиторных владельцев, CI и native tool/runtime baseline не закрыт. |
| U1 | Additive Core reader/fixture для node-build evidence v2 проходит синтетические положительные и отказные случаи как `DiagnosticOnly/NotAdmitted`. | ADR-0023 и ADR-0024 остаются `Proposed`; writer, host/request integration и admission не разрешены. Строгий legacy путь и `CWHLS1017` сохраняются. |
| U2 | Latest run `20261210T235016015Z-741b85c47a574195bf773a40a6e57e14`; Roslyn выбрал exact owned `emu8080.Core.Utils.GetLow(System.UInt16):System.Byte`; same-run S0 replay прошёл для GetLow/GetHigh/GetValue на полных доменах с mutation/refusal checks. | Target-input v1 reader projection и generated-output capture остаются `DiagnosticOnly/NotAdmitted`; 10/14 target analyzer images, 0 dependency images; generator callbacks и accepted zero-output `NotEstablished`; оба strict operation отказали `CWHLS1017`; `sourceRevision` и producer/effective mode pair `NotEstablished`, `sdkClosureComplete=false`; canonical HWIR `NotRun` после `HWI0301`. |
| U3 | Для exact request latest U2 run `20261210T235016015Z-741b85c47a574195bf773a40a6e57e14` изолированный ToolBridge фактически эмитировал Prototype RTL; отдельная независимая перепроверка байтов прошла. | Это `CandidateOnly` и привязано к run на `eb3c836`. Canonical HWIR strict отказал `HWI0301`; Source→RTL `Unmapped` без signed v3. Штатный Studio loader принял отдельный immutable project этого run как `StructuralOnly`. Отказ и отмена сохранили last-good публикацию. Core atomic publication и native GUI остаются `NotRun`. |
| U4 | Независимые scalar и bounded-loop fixtures проходят для конкретных профилей; unsigned i64 shift повторно проверен на b107. | Все результаты `CandidateOnly`; ни один fixture не означает general C# support или закрытие U4. |
| U5–U8 | Контракты и критерии сохранены в семантических срезах, P15/CW-INT и target gates. | State/time, memory/scheduling, broad composition, Engineering replay и Q/physical acceptance остаются незакрытыми по отдельному scope. |

Точные run, artifact, receipt и retry pins находятся в [STATUS](../../current/STATUS.md); не копировать старые хэши в новые входы. Candidate RTL/Studio loader result не повышают assurance mode и не заменяют canonical HWIR admission.

## План и зависимости

### Предлагаемая архитектурная траектория · internal-only, ADR/owner review pending

Этот подраздел конкретизирует Phase 00–07 и S0–S8 на основе аудита текущего frontend. Он не утверждает наличие Behavioral IR, не создаёт публичный IR/schema и не меняет `hwir/v0.1`, strict validation или принятые профили. Текущие exact-shape recognizers остаются совместимым fail-closed baseline, пока каждый путь не заменён и не принят по отдельному срезу.

1. **Typed Behavioral IR proposal.** Начать с внутренней immutable модели exact function identity, typed values, basic blocks, terminators, block arguments, source origins и отдельного effect/fault summary. Roslyn `IOperation`/CFG дают входные semantics, но Core отвечает за нормализованные value/effect dependencies. Не принимать scheduling/resource решений в frontend и не публиковать эту модель как контракт.
2. **CFG/SSA and finite loops.** Строить value SSA и merges из control flow, сохраняя эффектный порядок, normal/exceptional paths и definite assignment. Сначала покрыть pure branch/merge формы, затем finite loops с induction, loop-carried values, zero-trip bounds и budgets. Переход не считать завершённым, пока новая комбинация поддержанных операций не проходит без нового whole-method recognizer и старые профили сохраняют результат/refusal.
3. **Operation semantics catalog proposal.** Описывать operation signatures, implicit/explicit conversions, widths, signedness, overflow, faults, effects, legality and profile/backend capabilities в общем typed catalog. Начать со статических descriptors, а не plugin/runtime registry. Independent oracles и mutation tests должны вычислять ожидания независимо от production catalog.
4. **Effects, regions and speculation.** Разделить value SSA и ordered state/memory effects; моделировать logical regions, alias/order, fault events, guards и условия безопасной speculation. Следовать границе [ADR-0020](../../adr/ADR-0020-bounded-state-memory-timing-admission.md). [ADR-0021](../../adr/ADR-0021-immutable-combinational-rom-lookup.md) принимает только архитектурное направление будущего explicit immutable ROM профиля; его implementation и текущий GetParity route остаются deferred/refused.
5. **Shared backend kernels.** Переиспользовать typed operation lowering kernels между scalar, hierarchical и candidate paths, оставляя profile admission, provenance, resource budget и strict wrappers раздельными. Сохранять существующие HWIR operations и canonical bytes; расширение публичного IR требует отдельного ADR/versioning.
6. **CIRCT scheduling feasibility.** Для S5/S8 сравнить pinned SSP pass CLI с library adapter как ограниченный feasibility experiment. Зафиксировать точную CIRCT/toolchain availability и pins отдельно; Core независимо проверяет schedule certificate против dependencies, resources, occupancy, memory ports, timing constraints and loop-carried distances. Production-вариант SSP заранее не выбран.
7. **Generalization gate and 8080 ladder.** Для каждой новой capability сравнивать эквивалентные source shapes и held-out compositions через один production entry point, с отдельными exact pins, независимым C# oracle и парным не-8080 benchmark. 8080 progression идёт pure scalar → branch/loop → arithmetic/flags → state → memory → instruction/CPU-step semantics; каждая ступень остаётся отдельной admission boundary, а не суммой доказательств соседних срезов.

Критерии и обязательные отказы для этого proposal собраны в [cross-slice semantic acceptance](08_SEMANTIC_SLICES.md#proposed-cross-slice-architecture-and-generalization-gate). Принятые владельцами правила требуют отдельного ADR там, где меняются contracts, execution или acceptance authority.

### U0 — baseline и владельцы

- Зафиксировать HEAD и dirty tree каждого репозитория, SDK/Roslyn/package graph, CI gates, CLI, schemas и native tools на конкретном запуске.
- Записать владельцев контрактов, отсутствующие решения и критерии повторной проверки. Baseline inventory не означает закрытие R0/P15.

### U1 — режимы и межрепозиторный контракт

- Сохранить строгий legacy binder, exact identity и refusal behavior. Не подключать writer или host до принятия ADR и paired reader/fixture контрактов.
- Explicit request mode; host сверяет effective mode ответа. Любая несовместимая версия, source bytes, семантика, pin или isolation gap отказывает без downgrade, promotion или замены last-good публикации.
- P=`CandidateOnly`; E требует frozen snapshot/session lock и replay; Q требует независимые pins и применимую acceptance. Результат остается в фактическом режиме.

### U2 — fresh project and compiler inputs

- Для точного C# project/TFM/configuration выполнять locked isolated restore/build и сохранять фактические Compile, defines, references, package assets, globals/options и Csc bytes каждого узла.
- Заморозить использованные байты с внешними SHA-256, восстановить Roslyn compilation и выбрать exact owned symbol. Генераторные bytes или достоверный run-bound zero-output должны быть доказаны; `NotRun`/неподписанное наблюдение не являются таким доказательством.
- Фактические входы могут дать bounded P candidate при явных gap; они не устанавливают полную SDK closure или Q.

### U3 — one-method path

- Поддерживаемый метод: fresh capture → exact Roslyn owned symbol → typed intent/companions → canonical HWIR validation → actual RTL только через закреплённый изолированный ToolBridge → атомарный candidate bundle → обычный Studio loader.
- Отдельно закрепить graph/HWIR bytes, validator digest, preview SHA и RTL SHA. Дизайн-set фиксирует выбранный top. Receipt должен соединять exact request SHA, producer identity, run и фактические artifact pins.
- Canonical v0.1 остается неизменным. При строгом отказе HWIR фиксировать код отказа; Prototype opaque payload не переименовывать в canonical HWIR.
- Signed v3 Source→RTL подтверждается только для точной declaration и endpoint; иначе `Unmapped`. Отмена/ошибка сохраняют предыдущую публикацию. Native GUI gate полного U3 ведется отдельно и пока `NotRun`.

### U4 — behavior

- Развивать generic Roslyn CFG/SSA lowering и типизированную семантику по точному профилю: типы, ширины, signedness, conversions, overflow/faults, evaluation order, control flow и effects.
- Для каждого slice: exact symbols, независимый source oracle, boundaries, alpha-renaming, semantic mutations, invalid/effectful refusal. Имя метода не является семантическим признаком.

### U5 — time, state, memory, scheduling

- ADR-0020 определяет state/time semantics; ADR-0021 относится только к будущему изолированному ROM profile. Не вводить их новые семантики через новый флаг или overload HWIR v0.1.
- Отдельно доказывать clocks/reset/enable, transitions, aliasing, memory ports/RDW, schedule/resource constraints и cycle/transaction behavior. Любой profile требует собственных independent tests.

### U6 — composition and tools

- Составлять иерархию/IP/design sets с точными интерфейсами, top, constraints, includes/defines и лицензиями. Channels/elastic behavior требует явных buffering/order/fairness contracts.
- External tools остаются providers, а не владельцами Core semantics или acceptance. Нет точного закреплённого runtime — действие `NotRun`/`Blocked`.

### U7 — Engineering replay

- Frozen inputs, byte-exact cold/warm replay, refusal/mutation/corruption/cancellation tests, producer-consumer compatibility, deterministic pass journal/cache and measured resource behavior.
- Replay does not replace independent P02/P06 proof or Q acceptance.

### U8 — Qualification

- Выполнять только для конкретного scope после независимых pins, accepted authority, complete required handoff, target/constraints and applicable acceptance. FPGA/ASIC physical results are separate gates; no target acceptance from report-only or synthetic tool output.

## Governance and rollback

Core Contracts owns Core request, IR and publication schemas; HardwareBridge owns actual capture/generator/compiler evidence; Studio Integration owns reader/host/last-good behavior; independent and deployment/trust owners retain their acceptance decisions. Named agreement must be recorded before changing any proposed gate. Introduce additive readers and shared fixtures before writers/host; rollback disables only the additive route, preserving legacy strict behavior and the previous publication. Do not edit historical receipts, promote status from a hash, or infer approval from local success.
