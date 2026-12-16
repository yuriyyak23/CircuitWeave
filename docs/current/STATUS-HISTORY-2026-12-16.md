## External audit recheck · 2026-12-16

The downloaded report `ChatGPT_обновилпроектыпреиму_20261216-0514.md` was treated as a set of hypotheses, not as implementation instructions.

### NET11 missing fixture files — confirmed in the current repository state

The local Core ref file points to `cd4fddb27b4dcd428c7d2f4845745ba8e0ba6a97`. The three fixture paths named in the audit exist in the working tree but have no entries in the current HEAD tree or the checksum-validated raw Git index v2 (1,826 entries, completely parsed). The root `.gitignore` rule `/schemas/fixtures/*` explains their exclusion. Their byte content is not guessed: each current Git blob ID matches the exact path in historical committed trees `e4ea600d93e6b2e7c08c74a939bb9691c5f2896a` and `33e58b47aff98f8cc557d095b85ecf9328a9de5d`.

| Fixture | Bytes | SHA-256 | Historical Git blob |
|---|---:|---|---|
| `csc-analyzer-crosswalk-v2/positive-diagnostic.json` | 1,505 | `f26ab4be570115cfd711cef775bddc992fbf3fe8c9b7da9491114d0bac65ff4f` | `a4dd1172f922ebc747ef0877529d07da0c46376d` |
| `csharp-hls-target-resolved-analyzer-inventory-v1/positive-diagnostic.json` | 1,210 | `871ef6aab556abcfdd71781af89b8a6a2a8805496ca5009bee0ee945b920b8fb` | `610d356bd434beeb04f447e2d77b4ef927c58b8c` |
| `csharp-hls-target-resolved-analyzer-inventory-v1/negative/admission-promoted.json` | 1,194 | `455e7404cb221080c24525905fd357d6cdee94f3636e6495eea77f27630743fa` | `2d5ae6fd915cf4b409248a96df6f5e32a42a6cfc` |

Added narrow `.gitignore` exceptions for these exact fixtures while leaving other fixture directories ignored. The files are not staged or committed yet; Git startup fails with the system resource error. The original NET11 build remains `NotRun` on this local state because `dotnet.exe` also cannot start. TODO records the repeat conditions for Linux and Windows jobs.

### CW-AUD-60 debug write — not present in the current tracked producer

The audit's referenced `debug-supplements.txt` write is absent from the current `CSharpHlsProduceCommand.cs`; its worktree Git blob matches the current index blob. The source also has no `CW_DIAGNOSTIC_SUPPLEMENT_IDS` instrumentation. Treat CW-AUD-60 as historical to the audit revision, not as an active source defect. Runtime producer refusal and workspace-inventory checks on the current ref still need a runnable .NET host.

### CW-AUD-55 packed return contract — source finding not reproduced

The current HardwareBridge reader distinguishes schemas: v1/v2 legacy state requires void; v3 object-state non-void requires a valid return port. Core's packed validator applies the same version gate, and the Roslyn producer compares the exact CLR return type to the selected source method. The external claim of an unconditional v3 void restriction is not present in the inspected source. Existing pinned HB runner and cross-project v3 receipts passed on earlier refs, not this current tuple; current-revision runner remains `NotRun` due to process-resource failures. The finding stays in TODO for a current positive/refusal replay, with no source edit absent reproduction.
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

### CW-INT-06 hosted suite · historical replay

Исторический запуск на Core `e19a92c582bb3f406f323e920b53cbeb375134b0`, SDK `11.0.101`: Release build и полный hosted runner завершились с кодом 0 (сборка без warnings/errors). Локальный Core ref теперь `cd4fddb27b4dcd428c7d2f4845745ba8e0ba6a97`; этот результат его не проверяет, а текущий hosted semantic suite остаётся `NotRun`. Независимые не-8080 C#/formula/array oracles, typed BIR/SSA, ordered effects, versions, CFG joins/predicates, helper/fault и memory/alias checks прошли. Классификация остаётся DiagnosticOnly/SyntheticOnly; это не устанавливает production admission, OpsADC, source capture или RTL. Отдельные NET11 binary fixtures AddWordImmediate остаются EvidenceUnavailable. Подробности и SHA compatibility matrix — в [replay receipt](CWINT06-hosted-recheck-2026-12-16.md).


## CW-INT-01 hosted R0 recheck · 2026-12-16

The supplied external audit records Core workflow run `49697152029`, job `153085482068` (`r0-managed`) failing with exit code 1. GitHub's job page confirms the failed job and its annotation; the page does not expose the step output while signed out. The audit reports managed checks passed, CLI failed, native blocked, and links raw artifact `16954056830`, but its ZIP contents and exact failed CLI command were not available to inspect. Classification: `R0=Failed`, root cause `NotEstablished`, raw artifact contents and exact failed CLI command `EvidenceUnavailable`, local reproduction `Blocked`. This confirms the repeated R0 failure, not its root cause. The same command cannot currently be reproduced locally: both Git and .NET process creation return 'insufficient memory/resources.' No source fix is justified until the raw receipt identifies the failing command. Tracked in [TODO](../TODO.md#p0) with owner Core and rerun criteria.

## P15 traceability current-ref gate · 2026-12-16

The supplied external audit reports P15 passed on its audited revision ([workflow](https://github.com/yuriyyak23/CircuitWeave/actions/runs/49697151959)). The local Core ref is `cd4fddb27b4dcd428c7d2f4845745ba8e0ba6a97`; its P15 checker and test suite are `NotRun` after Git/.NET process-start probes failed under current system resource pressure. Historical `P15E_STALE_IMPLEMENTATION` entries remain archived; no pins were changed. Re-run the exact checker and negative tests on the local HEAD before changing any traceability pin.

## EXT03 / EXT10 historical local recheck · 2026-12-16

Core `e19a92c582bb3f406f323e920b53cbeb375134b0`, SDK `11.0.101`: strict YAML parsing passed all 51 workflows; EXT03 managed checks passed (3 assertions, 35 Linux-only skips); EXT10 passed 57 source/policy checks. These are historical local checks, not verification of local Core ref `cd4fddb27b4dcd428c7d2f4845745ba8e0ba6a97`. The external audit reports no EXT03/10 hosted reruns on its later ref. Current-ref managed and hosted rechecks are `NotRun`; native Icarus/VVP/cocotb and EDA remain `NotRun`, provider lock `Blocked`. See [historical CI syntax receipt](CI-recheck-2026-12-16-ext03-ext10-yaml.md).
## Current R76 index gate · 2026-12-16

The verifier self-test passed 8 checks, with symlink cases skipped by Windows capability. Current R76 live verification exits 1 on STATUS.md pin mismatch; historical pins remain unchanged pending independent custody. M0-Q Blocked, M6-Q/M8-Q NotRun, overall NotEstablished; signing/admission and physical qualification are not established. See [qualification recheck](QUALIFICATION-recheck-2026-12-16-ext03-ext10.md).
Historical packed interop replay on Core `e19a92c`, HardwareBridge `539766f` and Studio `f15dce2`: [historical receipt](PACKED-INTEROP-recheck-2026-12-16-current.md). These are earlier refs than the latest observed on-disk refs `cd4fddb`, `ba4a27a` and `a1a2fca`; current-ref build/runner verification is `NotRun` because Git/.NET cannot start under current process-resource pressure.

Policy route recheck: typed mode and receipt readers pass, but CLI correctly holds the positive packed-v3 policy publication at CWHLS2010 until a reviewed authenticated isolation host binds a same-run receipt. See [policy route receipt](POLICY-ROUTE-recheck-2026-12-16.md).

CW-AUD-48/50 source review on the current worktree confirms `Storage(IOperation)` callers are within the Core frontend assembly and SSA keys include logical locations/receiver paths. Historical PairStep compile/oracle evidence on Core `e19a92c` covers reads, writes, helper composition and CFG joins without mixing; current-ref compilation/replay is `NotRun`. Potential class aliasing remains refused. See [historical packed receipt](PACKED-INTEROP-recheck-2026-12-16-current.md).

Historical CWHLS2010 preservation mutation on Core `e19a92c` snapshots a nonempty prior candidate publication plus sentinel session/result, proves all unchanged, and separately proves a new result is not created. The PackedInterop build/runner passed on that historical ref; exact logs and source pin: [updated receipt](PACKED-INTEROP-recheck-2026-12-16-current.md).

### CW-AUD-51 · packed v3 location-map route · 2026-12-16

This execution receipt does not record the complete Core/HardwareBridge/Studio HEAD tuple and is retained as historical evidence only. It does not verify latest on-disk refs `cd4fddb`, `ba4a27a`, `a1a2fca`; current-ref route replay remains `NotRun`.

Confirmed and fixed the direct packed production exit: it returned through PublishTransition before the scalar map publication block, leaving design-index v3 without its required RTL location-map artifact. PublishTransition now emits the canonical snapshot/companion-bound map and keeps its row Unmapped. With SDK 11.0.101, the Core CircuitWeave.PackedInterop Release build exited 0 (978 warnings, 0 errors) and its full runner exited 0. A real request written by HardwareBridge CoreCSharpHlsRequestV2 passed Core production read/produce and the Studio request reader; 50 independently compiled Pair.Step source/HWIR vectors passed, and CWHLS1017/2010/2018 plus reset/return/arity refusals passed. Publication map pin: 802 bytes / SHA-256 8bc86f4b1a837e0091cfbd281c3527c1c35975562a8138af6cf7aa84c0633fb1; request SHA a25d4e8e8dc313b2c2bc131130f02e9d99207d5cfc79ba669c879e07f26825eb; snapshot SHA 27f55ae054c49e1b44ae953e7688d6ab657dda849c2ca125be367bf729615c05. UIv2 positive loader and missing-map strict refusal passed their dedicated smoke modes. Evidence and limits: [packed v3 route receipt](PACKED-V3-PUBLICATION-RECHECK-2026-12-16.md). Result remains CandidateOnly/Blocked; RTL NotRun; Source→RTL Unmapped; stateful accepted publication and native GUI NotRun.


## Compile service and scheduling · 2026-12-16 · Core ce68f08 + local changes

CLI produce now invokes a per-call CSharpHlsCompileService. Cancellation reaches CIRCT scheduling, datapath building, HWIR materialization and both publication exits. The fixed II=1 pipeline commits all results at max(lastStart + 1, maxReady), bounded to 64 stages. This models forwarding registers after combinational operations. Dedicated resources, combinational timing checks and the certificate verifier still apply.

PinnedRoslynCandidateInputs now serializes cache misses per immutable input set, including profiled captures. Graph and root cache entries are published only after successful construction and a cancellation check. Companion discovery and resolution, packed, RAM, clocked and scalar extraction receive the caller token. No cross-process lease was added.

Publication preparation now binds design-index companion, selected root, HWIR, and RTL pins for both stdout modes. In-memory Roslyn emit passed for Core 78 frontend and 84 CLI sources using local dependencies. CompileServiceChecks passed valid publication, wrong companion SHA and wrong nondefault root artifact SHA refusals, with unchanged manifest bytes after refusal. CompilationReuseChecks passed. HardwareBridge capture emit passed for nine sources plus global usings, producing 443392 bytes. SDK build, ADC and live Studio publication remain unverified.\n\nRoslyn in-process emit passed for 78 frontend files including generated assembly metadata and global usings, then 84 CLI files against the updated frontend and local Debug dependencies. CompilationReuseChecks.Run passed eight calls sharing a simple source input, isolation across input sets, and pre-cancelled calls on cold and warm caches. The profiled Csc and ProjectReference paths remain untested. CompileServiceChecks.Run passed pre-cancellation and two-output forwarding checks, including independent reset bits, enable, 1/3/64 stages and refusal at 65. SDK build, external Host integration, live cancellation during publication, CIRCT execution, RTL verification and ADC end-to-end publication remain unverified on this revision.
