# 03. CircuitWeave Core — текущий план

**Область:** Core contracts, Roslyn frontend, canonical HWIR, backend/ToolBridge, verification и публикация. Этот документ задаёт зависимости работ; фактические сборки, отказы и receipt публикуются только в [Core STATUS](../../current/STATUS.md) и [execution packages](07_EXECUTION_PACKAGES.md). Предыдущая версия со смешанными планами и подробными run-записями сохранена в [архиве](03_CIRCUITWEAVE_CORE_PLAN_ARCHIVE_2026-12-11.md).

## Текущая проверенная точка · 2026-12-11

Fresh 8080 capture/run and Prototype emission are pinned to Core revision `b107118e034b0a0d6a177a72a022067e8bc6d580`, SDK `11.0.101` (`rollForward=disable`). The current HEAD is `22f8edd79375b925aef90f302d652d38f5b7ef54`, a documentation-only commit after that run; package-lock and other local documentation edits remain dirty. This later HEAD was not used to mint a new run, so retain the b107 run scope and do not infer broader revision equivalence.

| Пакет | Проверенное состояние | Что блокирует закрытие |
|---|---|---|
| U0 | Базовая ревизия и доступные gates записаны; целевые сборки и срезы запускаются на SDK 11.0.101. | Полный пакет межрепозиторных владельцев, CI и native tool/runtime baseline не закрыт. |
| U1 | Additive Core reader/fixture для node-build evidence v2 проходит синтетические положительные и отказные случаи как `DiagnosticOnly/NotAdmitted`. | ADR-0023 и ADR-0024 остаются `Proposed`; writer, host/request integration и admission не разрешены. Строгий legacy путь и `CWHLS1017` сохраняются. |
| U2 | Свежий 8080 run `20261210T221615475Z-5692af86d0554ea5a906c0834368103f`; Roslyn выбрал точный owned symbol `emu8080.Core.Utils.GetLow(System.UInt16):System.Byte`. Текущий `CWINT06.8080S0` прошёл полный домен GetLow/GetHigh/GetValue. | `sdkClosureComplete=false`; analyzer/dependency closure не оценена; zero-output `DiagnosticOnly/NotAdmitted`, callbacks/accepted zero-output `NotEstablished`; strict request для этого run отдельно не запускался. |
| U3 | Для exact run получен 517 B Prototype MLIR и 263 B RTL через isolated pinned ToolBridge; Icarus/VVP прошли все 65,536 `GetLow` значений, mutation отказала. Свежий immutable Studio CandidateOnly bundle открылся штатным non-WinUI loader как `StructuralOnly`. | Canonical HWIR строго отказан `HWI0301`; Core publication receipt не получен; signed v3 Source→RTL `Unmapped`; Producer admission и source revision `NotEstablished`; native GUI `NotRun`. |
| U4 | Независимые scalar и bounded-loop fixtures проходят для конкретных профилей; unsigned i64 shift повторно проверен на b107. | Все результаты `CandidateOnly`; ни один fixture не означает general C# support или закрытие U4. |
| U5–U8 | Контракты и критерии сохранены в семантических срезах, P15/CW-INT и target gates. | State/time, memory/scheduling, broad composition, Engineering replay и Q/physical acceptance остаются незакрытыми по отдельному scope. |

Точные run, artifact, receipt и retry pins находятся в [STATUS](../../current/STATUS.md); не копировать старые хэши в новые входы. Candidate RTL/Studio loader result не повышают assurance mode и не заменяют canonical HWIR admission.

## План и зависимости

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
