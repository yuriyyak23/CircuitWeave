## EXT03/EXT10 CI workflow syntax recheck

[Receipt](CI-recheck-2026-12-16-ext03-ext10-yaml.md) records two workflow syntax fixes. Strict YAML parsing passed all 51 workflows. EXT10 managed checks passed. EXT03 Windows unit checks passed with 35 Linux-only skips. Native and hosted execution remain NotRun.

# CW-INT-06 hosted semantic recheck · 2026-12-16

Release multi-result build and full hosted suite passed after the storage and const-field changes. Non-8080 oracle checks passed. RTL remains NotRun and SourceToRTL Unmapped. The separate BoundedRoslyn golden package remains EvidenceUnavailable. See [receipt](CWINT06-hosted-recheck-2026-12-16.md).

# Состояние Core и интеграции
Обновлено 16.12.2026. Сверка production-исходников на локальном HEAD `820f5cba7324725b97ed233616324e2275d9dec0`. Рабочая копия может содержать дальнейшие изменения.

| Область | Подтверждено в коде | Граница |
|---|---|---|
| Typed Behavioral IR | Value/state SSA, условные слияния, def-use, state versions, snapshot committer, interpreter | SSA различает независимые пути к одному полю в разных struct. Потенциальный alias ссылочных объектов отклоняется |
| Stateful frontend | Вложенные struct/class пути, source auto-properties, ограниченные computed getters, setters и exact nonvirtual instance helpers | Требуются выбранные storage paths и pinned source bodies. Arbitrary dispatch и alias не поддержаны |
| Mixed return/state | v3 returnPort, scalar result вместе с несколькими next-state results, output register в clocked materializer | Один поддержанный typed return. NonNullSelectedPaths задаёт область входов, результат регистрируется с общим enable и нулевым reset |
| Контракты | packed v1 с общим reset, v2 с индивидуальными controls, v3 с class root и receiverDomain | Формат profile ID остаётся hwp-packed-transition-v1. Внешний provenance остаётся packed-transition-candidate/v1 |
| Дополнительные параметры | Неиспользуемые class formals допускаются при проверке отсутствия обращений. Scalar ordinals сохраняются | Используемые дополнительные object parameters требуют общего анализа |
| Scheduling | Проверяемый schedule, multi-stage materialization, forwarding и retained schedule | Автоматическое scheduling общего effect/memory graph остаётся открытым |
| Memory | Immutable ROM nodes, ограниченная проверка private static arrays, bounded RAM profile и emission | Общие mutable Memory SSA, alias и scheduling требуют развития |
| Legality | Общий IsExecutableInstruction в materializer, interpreter и event projector, ROM payload и bounded reads | Faulting/exception profiles и диагностические модели имеют отдельную область допуска |
| Publication | Direct packed/RAM design index, root identity, HWIR/RTL pins, scheduleSha256 в stdout/provenance | Общий versioned receipt и полное принятие профилей Studio открыты |
| HardwareBridge | Snapshot/request binding, actual launch PID и creation time, response и diagnostic observation binding | Semantic consumption NotEstablished, observation DiagnosticOnly/NotAdmitted |

### Проверки 16.12.2026 после смены HEAD на f67478d

Учёт 70/20/10 по основному результату, без повторного зачёта. Проценты обозначают распределение работ, а не процент готовности.

- 70% — CW-AUD-48/50. Два пути к Cell.Word, две точки слияния SSA, вызов метода и возврат. [PairStep](PACKED-INTEROP-2026-12-16.md) прошёл 50 сравнений HWIR с формулой. Применимость ограничена явным layout. Дальнейший порядок — memory/alias, scheduling, composition/channels.
- 20% — CW-AUD-55/49/51, общий reset v1/v2/v3 и CLI → Studio readers. CandidateOnly, publicationStatus Blocked. Запуск с Prototype остановлен CWHLS2010. [CW-INT-06](CWINT06-hosted-recheck-2026-12-16.md), [R0](STATUS-recheck-2026-12-16-r0.md), [P15](STATUS-recheck-2026-12-16-p15.md) и [восстановление NET11](REGRESSION_RECOVERY_2026-12-14.md). P15 snapshot прошёл, live ownership отклонил смешанный коммит. Для RF6-F04 нужны исходные байты от хранителя пакета.
- 10% — [EXT03/10, режимы, custody и U8](QUALIFICATION-recheck-2026-12-16-ext03-ext10.md). Native EDA NotRun, Source→RTL Unmapped. M0-Q Blocked, M6-Q/M8-Q NotRun. Физические результаты FPGA/ASIC и квалификация не установлены.

Actual8080 ADC через свежий полный capture → BIR → HWIR → RTL → publication → UIv2 остаётся NotRun. Прежние GetLow/GetHigh/GetValue и synthetic ALU8080 evidence сохраняют исходную область.

[Открытые задачи](../TODO.md) · [План](../roadmap/unified-refactoring/README.md) · [Исторический срез](../archive/2026-12-16/current/STATUS.md)

### Последняя проверка P15

Snapshot и live audit прошли 36 строк, exit 0. Все 15 unit tests прошли. Исторический отказ ownership сохранён в [receipt](STATUS-recheck-2026-12-16-p15.md). Межпроектный replay дополнен отказами для null полей packed.

### Проверка packed signature

Core согласовал с HB ограничения generic arity, числа параметров, overflow и timing. Release build и межпроектный replay завершились с кодом 0. Мутации каждого ограничения отклонены. См. [pins](PACKED-INTEROP-2026-12-16.md).

### Дополнительные исправления

HardwareBridge отклоняет повторно импортированный bound run после освобождения snapshot в пределах одного store. Лимит 65 536 идентификаторов исчерпывается с отказом. Межпроцессная защита остаётся открытой. Studio исправил гонку Keep/Dispose. CI EXT03/EXT10 исправлены, все 51 YAML разобраны успешно. [CI receipt](CI-recheck-2026-12-16-ext03-ext10-yaml.md). Межпроектный replay после изменений прошёл с кодом 0.

### Проверка bounded memory analysis

После изменений анализа CFG целевой structural smoke, полный hosted CW-INT-06 и межпроектный packed replay прошли. Проверены ordinal disjoint proofs, memory phi после условной записи и отказы по null edge/view identities. Synthetic/DiagnosticOnly данные не утверждают RTL или Source→RTL. Подробности и SHA-256 в [receipt](HWMEM-ANALYSIS-RECHECK-2026-12-16.md).

## P3 qualification recheck · 2026-12-16

R76 live index fails on changed STATUS bytes, exit 1. Verifier self-test exit 0 with symlink cases skipped. M0-Q Blocked, M6-Q/M8-Q NotRun, overall NotEstablished. Independent pins, custody and clean-host acceptance remain with qualification owner. See [receipt](QUALIFICATION-recheck-2026-12-16-ext03-ext10.md).

## P15 live recheck · 2026-12-16

At Core reference e19a92c582bb3f406f323e920b53cbeb375134b0 with SDK 11.0.101, live and snapshot audits passed with 36 rows and unchanged matrix SHA. Unit suite passed 15/15. Normative parity remains UNVERIFIED_MISSING_SOURCE. The installed runtime Git directory was added to PATH because the audit invokes Git as a subprocess. See [P15 receipt](STATUS-recheck-2026-12-16-p15.md).

Packed pair evidence now executes independently compiled Pair.Step for all 50 HWIR vectors and compares both state locations and the return value. The v1/v2/v3 interop build and runner passed. This does not establish real project Csc input consumption. See [packed interop receipt](PACKED-INTEROP-2026-12-16.md).

R0 was replayed at the same Core reference with the installed runtime Git cmd directory present on subprocess PATH. Managed and conditional CLI gates passed, exit 0. Native execution and Golden integrity remain NotRun. The original CLI failure still lacks its invocation and receipt. See [R0 receipt](STATUS-recheck-2026-12-16-r0.md).

### CW-INT-06 hosted suite · current replay

На Core `e19a92c582bb3f406f323e920b53cbeb375134b0`, SDK `11.0.101`, Release build завершился с кодом 0 (0 warnings/errors), полный hosted runner — код 0. Независимые не-8080 C#/formula/array oracles, typed BIR/SSA, ordered effects, versions, CFG joins/predicates, helper/fault и memory/alias checks прошли. Классификация остаётся DiagnosticOnly/SyntheticOnly; это не устанавливает production admission, OpsADC, source capture или RTL. Отдельные NET11 binary fixtures AddWordImmediate остаются EvidenceUnavailable. Подробности и SHA compatibility matrix — в [replay receipt](CWINT06-hosted-recheck-2026-12-16.md).

## EXT03 / EXT10 current HEAD · 2026-12-16

Core `e19a92c582bb3f406f323e920b53cbeb375134b0`, SDK 11.0.101: strict PyYAML 6.0.5 duplicate-key parse passed all 51 workflows. EXT03 Release build and unit runner passed (3 assertions, 35 Linux-only skips); native Icarus/VVP/cocotb remains NotRun. EXT10 Release build and 57 source/policy checks passed; EDA remains NotRun and provider lock Blocked. Hosted CI and qualification are not established. See [CI syntax receipt](CI-recheck-2026-12-16-ext03-ext10-yaml.md).
## Current R76 index gate · 2026-12-16

The verifier self-test passed 8 checks, with symlink cases skipped by Windows capability. Current R76 live verification exits 1 on STATUS.md pin mismatch; historical pins remain unchanged pending independent custody. M0-Q Blocked, M6-Q/M8-Q NotRun, overall NotEstablished; signing/admission and physical qualification are not established. See [qualification recheck](QUALIFICATION-recheck-2026-12-16-ext03-ext10.md).
Current packed interop replay on Core/HB/Studio dirty trees, exact project HEADs, response/request/artifact pins and local log hashes: [current receipt](PACKED-INTEROP-recheck-2026-12-16-current.md).

Policy route recheck: typed mode and receipt readers pass, but CLI correctly holds the positive packed-v3 policy publication at CWHLS2010 until a reviewed authenticated isolation host binds a same-run receipt. See [policy route receipt](POLICY-ROUTE-recheck-2026-12-16.md).

CW-AUD-48/50 recheck confirms Storage(IOperation) accessibility in the Core assembly and location-keyed SSA for separate receiver paths; PairStep vectors cover reads/writes/joins without mixing and class aliasing still refuses. See [current packed receipt](PACKED-INTEROP-recheck-2026-12-16-current.md).

CWHLS2010 preservation mutation now snapshots a nonempty prior candidate publication plus sentinel session/result, proves all unchanged, and separately proves a new result is not created. PackedInterop build/runner pass; exact logs and source pin: [updated receipt](PACKED-INTEROP-recheck-2026-12-16-current.md).
