# P0 · Управление Cpu.Step и память процессора

**Текущий статус:** FG-03/04 имеют source/build evidence для bounded ReadImmediate/STA reader path, ordered memory effects, source/image pins и typed refusals. Core ReaderReady export и HB/Studio CandidateOnly consumers существуют. Runtime STA, retirement, Host custody и qualification остаются `NotRun`.
## FG-03 · GAP-03 — CFG, runtime control и sequencer

| Поле | План |
|---|---|
| Источник и ревизия | GAP-03; C01–C14, преимущественно C03–C13; C15 explicitly deferred as arbitrary CLR exception handling; A01; FG-01/02; аудит Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`. |
| Владелец и приоритет | Core владеет C# control semantics, CFG/BIR и synthesis; Studio Integration/UIv2 показывает FSM, transitions, bounds и refusal. P0. |
| Текущая → целевая поддержка | CFG/SSA и ограниченные FSM имеются, общий Cpu.Step lowering не доказан → clocked transition для bounded C# control subset. |
| Зависимости и точные входы | FG-02 межпроцедурный BIR; entry/clock/reset; state inputs/outputs; predicates; bounded runtime loops; FG-04 memory handshake; termination/timing bounds и профиль. |
| Ожидаемые результаты | State-transition/sequencer IR с точными control states, next-state logic, wait states, exits, reset, watchdog/bound diagnostics и source-to-state provenance; versioned Core capability/result для Studio. |
| Инварианты | За такт принимается только protocol-valid действие; при not-ready состояние удерживается; branch использует текущее значение; side effect случается ровно при semantic event; reset снимает pending requests согласно контракту; loop bound доказывается либо превращается в явный watchdog/refusal. |
| Ограничения и отказ | Bounded reducible CFG, конечные bounds, определённый reset и явные handshakes. C15 arbitrary CLR exception handling откладывается; неподдерживаемая fault boundary диагностируется. Неограниченная либо недоказуемая остановка не поддерживается. `break`, `continue`, ранний return принимаются при сохранении CFG/effect semantics. Отказ называет source span и стабильную причину. |
| Приёмка и evidence | В `docs/TEST_TODO.md` записать `NotRun`: конечный runtime loop; nested branch/loop; memory wait; reset во время ожидания; break/continue/return; watchdog timeout. Evidence `src/CircuitWeave.Orchestration/HardwareSchedulingStages.cs`, `src/CircuitWeave.Orchestration/ModuloScheduling.cs` подтверждает downstream mechanisms. Studio handoff указывает scalar zero-latency и отдельный bounded RAM root, не общую автоматику. |
| Статус и блокер | Proposed / NotRun; зависит от FG-02 и FG-04. Без memory/latency model sequencer не может стать Integrated. |

## FG-04 · GAP-04 — массивы и память от C# до BIR/HWIR

### Частичный срез `Registers.ReadImmediate(Memory)` · FG-02/04

`BoundedRoslynHardwareFrontend.TryEvaluateReadImmediate` разрешает exact pinned symbol `emu8080.Core.Registers.ReadImmediate(Memory)` и строит BIR через `ImmediateReadProjection`. BIR получает PC как `UInt16`, один immutable byte-region размером 65536 и результат `UInt16`. Для PC=`0100h` ожидаются два упорядоченных memory read events по `0101h` и `0102h`, затем результат `2010h` для байтов `10h 20h`. Вход — снимок `Memory._bytes`; trace выдаётся по двум реально исполненным BIR read operations.

Расширение 65536 элементов ограничено `ProjectCore(..., immediate: true)` для единственного read-only региона и ровно двух безусловных reads. Обычная memory projection сохраняет лимит 4096. Это in-process Core slice. Оно не создаёт сохранённый RAM checkpoint и не подтверждает latency, handshake, stall, RTL или полный `Cpu.Step`. Root `Cpu.Step` пока не связан с этой точкой входа, а вход memory подаётся как снимок вызывающей стороны. Проверяемый вызов и отказные формы остаются `NotRun` в [очереди](../../TEST_TODO.md#cw-functional-gap-acceptance).

Допуск проверяет полные синтаксические формы трёх методов и их символы, включая `Utils.GetValue(byte, byte)` (Utils.cs SHA-256 `E2BE4D216FF9A1F2243A4993509D668EE544ABAFB0844C4CEF8477032948FA13`). Изменённый порядок аргументов или другая реализация отклоняются. Срез STA использует этот BIR как часть одного перехода.

**Точные входы:** исходный pinned `ReadImmediate(Memory)`, PC, ровно 65536 байт снимка и pinned `Memory.ReadAddress` implementation с двумя byte reads. **Инвариант:** read по `PC+1`, затем `PC+2` с C# `ushort` wrapping и результат `hi << 8 | lo`. **Отказ:** другая сигнатура/тело, неподходящая адресная арифметика, не два безусловных чтения, иной размер либо ширина image.

### Составной срез `Ops.STA(Memory, Cpu)` · FG-02/04

Добавлен локальный producer `TryEvaluateSta` и binder для pinned `Ops.STA`. Он соединяет BIR `ReadImmediate` с памятью и состоянием CPU, добавляет запись аккумулятора по вычисленному адресу, PC+3 и результат 13 T-states. Память и два регистра подаются как pre-instruction snapshot. Изменения собираются только после принятого полного BIR перехода. Ожидается при PC=`0100h`, A=`5Ah`, bytes `10h 20h` по `0101h/0102h`: два чтения по порядку, запись `5Ah` в `2010h`, PC=`0103h`, результат 13.

Этот вызов не включает fetch opcode в `Cpu.Step`, interrupt queue, dynamic dispatch, hardware scheduling или RTL. Текущий результат не имеет runtime evidence; acceptance остаётся `NotRun`. BuildConfirmed относится к сборке Roslyn, указанной в начале фазы. Точные закреплённые method bodies, включая setter индексатора памяти, обязательны. При отказе PC сохраняет входное значение, выходной образ и трасса пусты, запись отсутствует. При успехе оба чтения используют версию памяти 0, запись создаёт версию 1, затем фиксируется PC. Снимок вызывающей стороны не изменяется.



| Поле | План |
|---|---|
| Срез | Вход `HardwareBindingSource` для `Ops.STA(Memory,Cpu)`, PC, A и ровно 65536 байт снимка. Ожидаются два read, один write, PC+3, cycles=13. Это subset-only boundary без opcode fetch. |
| Источники и ревизия | GAP-04; M01–M18. P0 subset начинается с M01/M04/M05/M10/M11/M15/M16. M02 многомерный flat layout с проверкой размеров, M03 finite jagged subarrays, M07 struct array layout/stride/value-copy — отложенные расширения после CPU baseline. M08/M09/M12/M13/M14/M17/M18 требуют расширения/отдельного профиля; O07 массива объектов/структур связан с memory layout, не только структурным node. Audit Core HEAD выше. |
| Владелец и приоритет | Core владеет behavioral memory semantics, Memory SSA, allocation и export contracts. HWBridge захватывает реальные входы/context. Studio предоставляет binding, diagnostics, visualization. P0. |
| Текущая → целевая поддержка | Bounded RAM и Memory SSA доступны в специализированных путях, unknown alias отклоняется → bounded array lowering для Cpu.Step с latency и явной physical strategy. |
| Точные входы | FG-01/02 identity и effects; array shape/element type/width; compile-time bounds; access CFG; alias facts; read/write ordering; target resource/port/latency limits; external memory range/handshake config. |
| Результаты | Typed memory operations in BIR, region/view/access graph, Memory SSA/phi, allocation plan, RAM/register/external-mapped strategy, port-conflict/arbitration plan, cycle latency contract и diagnostics. M15 CPU profile — простой внешний request/response bus для 16-bit address space: address, read/write, write data, byte enable, ready/valid, read data, reset и optional wait-state. Это простая плата/SoC memory port для 8080, а не утверждение о полном DRAM interface. Полная AXI4 не является входом CPU P0. |
| Семантические и интерфейсные инварианты | Bounds до адресной реализации; byte/word order и wrapping определены профилем; запрос держит address/data/control до handshake; read завершается лишь после accepted response; stall не дублирует effect; выбранная strategy соблюдает port count/latency; MayAlias упорядочивается консервативно; Unknown alias отказывает; reset/cancel не маскируют незавершённый effect. |
| Ограничения и отказ | Начальная поверхность — bounded one-dimensional arrays и Cpu.Step memory interface. Multidimensional/jagged arrays, `Array.Copy`, automatic external placement, dual-port guarantee, automatic block/cyclic reshape и dynamic heap требуют отдельного профиля. Указанные аудитом RAM depths 64 для поддерживаемых SDK profiles и 16 в CLI/publication — не глобальный предел аппаратуры. Полный DRAM controller, AXI/DMA и arbitrarily shared memory не требуются 8080. Отсутствие capacity/timing данных оставляет architecture unavailable. |
| Приёмка и evidence | `TEST_TODO.md`, `NotRun`: bounds/address wrap; aliases across views; conditional write plus join; one/two-port conflict; memory wait; ровно один write при stalls; reset/refusal; BIR-HWIR lineage/timing. Точечные файлы: `src/CircuitWeave.HWIR/MemoryRegionAnalysis.cs`, `src/CircuitWeave.Frontend.Abstractions/HardwareMemoryBir.cs`, `src/CircuitWeave.Frontend.Abstractions/RamAllocationPlan.cs`, `src/CircuitWeave.Frontend.Roslyn/Behavioral/RamAllocationPlanner.cs`, `src/CircuitWeave.Frontend.Abstractions/IRamTransactionState.cs`. Их наличие подтверждает компоненты и профиль, не общий C# lowering. |
| Статус и блокер | Proposed / NotRun. Требует FG-01/02 и target latency/port declaration. Target owner должен предоставить измеримые limits; неизвестные значения не заменять нулями. |

**Проверка чисел из §3 аудита.** В циклическом профиле `RamAllocationPlan` требует размер банка — степень двойки от 2 до 64 элементов, с отдельным `MaximumPublishedBankElements = 16`. В другой ветви материализатора и в разборе одиночного initial image допускается степень двойки до 4096 байт при дополнительных ограничениях на форму метода и адресацию. Поэтому для конкретного входа фиксировать путь метода, профиль и лимит публикации. Ни один из этих входных лимитов сам по себе не предоставляет 64 КиБ памяти исходного 8080. [RamAllocationPlan](../../../src/CircuitWeave.Frontend.Abstractions/RamAllocationPlan.cs) · [RoslynBoundedRamMaterializer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBoundedRamMaterializer.cs) · [CLI RAM transition reader](../../../src/CircuitWeave.Cli/CSharpHlsRamTransitionV1.cs)

## Межрепозиторные переходы

Core Semantic/BIR producer → Core architecture/scheduling consumer: контракт Core, версия BIR/effect/memory закрепляет widths, alias, ordering и bounds. Core result producer → Studio Integration/UIv2 consumer: контракт Core, reader-first schema, diagnostics и absence показывается как unavailable/refused. HWBridge producer → Core capture reader: реальные input pins/context по действующей schema без семантических предположений. Статус `Integrated` требует проверенные ревизии, конфигурацию и границы проверки. Общие правила producer/consumer и handoff — в [реестре контрактов](00-capture-studio.md#contracts).

RepairPlan зависимости: SEM1/SEM2 (independent oracle/stage gates), A1–A3 (lineage), V1–V3 (downstream variants/recovery/physical), H1–H3 (capture). ADR-0031 оставляет Standard/ExtendedLocal отдельным инженерным маршрутом. StrictIndependent требует применимые G1–G5, независимые expected pins, attempt correlation, signed receipts и scope-bound verdict. Planned acceptance scenarios in `TEST_TODO.md` remain `NotRun`. Сборка не подтверждает Integrated или CandidateOnly. Protected, remote, physical и COST имеют самостоятельные scopes.

**Вход:** FG-01/02 semantic BIR с identity/calls/effects/alias; CPU target и memory latency contract. **Выход следующего этапа:** связать object receiver `Memory`/`Registers` с этим read pair в helper-call BIR, затем включить write `STA` и retirement. Нужны bounded memory handshake и independent CPU oracle. Runtime и whole-CPU qualification NotRun.

### FG-03 implementation slice · bounded Cpu.Step source binding

The new [`StepSourceBinding.cs`](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/StepSourceBinding.cs) and [`PinnedStep.cs`](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStep.cs) files bind the exact sample `Cpu.Step(Memory)` to one `ProcessOp` call and a single normal-path `cycles` commit. The contract preserves source pins and digest identity. Interrupt delivery and the halted return are explicit refusals for this bounded normal-retirement slice. Opcode lowering and runtime evaluation are intentionally deferred until the FG-01 input is ready. The ProcessOp/Step compile blocker is cleared by the Core Roslyn Release build. Scheduling still depends on the exact admitted ProcessOp/Step BIR projection and its integration with the STA memory schedule. Runtime and qualification remain `NotRun`.

### FG-03 implementation follow-up · normal Step boundary

`StepSourceBinding` now structurally composes the existing `ProcessOpSourceBinding`, requiring the exact normal `Cpu.Step` edge to contain the accepted `0x32 -> STA` dispatch. The change does not execute opcode lowering or publish state. Core Roslyn Release `--no-restore` passed with 0 errors and 1037 warnings. Runtime and qualification remain `NotRun`.

### FG-03 final source review

The bounded normal path now has a compile-confirmed structural contract from `Cpu.Step` through `ProcessOp` to the accepted `0x32 -> STA` dispatch. Source pins, digest identity, normal `cycles` commit, and interrupt/halt refusals are retained. The final Core Roslyn Release `--no-restore` build passed with 0 warnings and 0 errors. Runtime, tests and qualification remain `NotRun`.

FG-03 current review fg03-step-current-review-20261228-04: same-boundary Step publication is source-reviewed at Core 66026e17 with concurrent ProcessOp edits. Local test-owner report covers its recorded vector and refusals, while current guard/hold/cancellation requests remain NotRun. Independent BIR/intent mapping, oracle and approved target inputs remain open.

FG-04 HB reset/cancel остаётся Blocked до versioned решения Target/Memory по приоритету, committed-write receipt, drain/flush и epoch. Текущая модель имеет только request/response handshake; независимая edge trace остаётся в очереди fg04-hb-edge-stall-20261228-03. Подробные границы и владельцы — в handoff Core/HB.

FG-04 fg04-version-exact-20261228-01: projector now refuses extra same-region memory version identities, aligning ProcessOp and MapSharedAddress. Reader schema decision remains Proposed; see Core/HB handoff for occurrence key and missing owner approvals. Roslyn Release --no-restore 0 errors, 1038 warnings. Test request fg02-version-count-20261228-01 and runtime remain NotRun.

FG-03 fg03-step-cwid025-v25-review-20261228-01: isolated CWID025 and local v24/v25 fixture checks passed at Core 66026e17 with concurrent ProcessOp edits. Current FG-04 exact version-count admission is source-reviewed; guard/hold/version mutation and cancellation coverage remain queued. Independent oracle, approved target and same-attempt mapping remain open.

FG-04 HB timing остаётся условным профилем: точные L/stall и отказные границы зафиксированы в handoff fg04-hb-l-stall-refusal-20261228-01. Независимая edge trace и подтверждение Target/Memory ожидаются; reset/cancel Blocked.

FG-04 effect-map v1-draft byte grammar and proposed profile limits are recorded in Core/HB handoff under fg-s01-s08-v23-export-context-20261228-01 draft 1/addendum 5 response. Scheduler, Studio and Host reviews remain open; capability remains off. Source review only, runtime and tests NotRun.

FG-04 effect-map v1-draft owner decision is recorded in Core/HB handoff under fg-s01-s08-v23-export-context-20261228-01 draft 1/addendum 6 response. It remains Proposed pending Scheduling/Studio byte-level reader review and Host context/custody/budget approval. Test request FG04-EFFECT-MAP-BYTES-20261228-01 is NotRun.

FG-03 fg03-step-fg04-final-20261228-01: FG-04 selected-region version-count admission and Step atomic publication are source-reviewed at Core 66026e17 with concurrent FG-04/ProcessOp edits. Test-owner isolated CWID025 and local v24/v25 checks pass for their recorded inputs; version, hold and cancellation mutations remain queued.

FG-04 HB independent trace остаётся Blocked/NotRun по недоступным HWIR assets у test owner. Ожидаемые фронты и решения Target/Memory A–E записаны в handoff fg04-hb-independent-trace-20261228-01; target approval не установлено.

FG-03 fg03-step-fg04-recheck-20261228-02: Step and FG-04 admission source-reviewed at Core 66026e17 with concurrent FG-04/ProcessOp edits. One boundary feeds projection and execution, and publication follows the cancellation check. Guard, version and cancellation mutations remain queued; independent oracle and target approval remain open.

FG-04 HB production HWIR assets на локальном пути BuildCache обнаружены; полный test-owner graph/assets требует отдельной сверки. Edge trace NotRun, reset/cancel и target approval Blocked. Подробности fg04-hb-assets-recheck-20261228-01 в handoff Core/HB.

FG-04 effect-map draft addendum 7 response specifies ordinal scalar equality, Unicode byte vectors, strict source text/span policy and boundary codec pin requirements. Status Proposed/Blocked pending Studio/Scheduling review and Host custody/budget approval. No reader or writer activation.

FG-03 fg03-step-selfwrite-review-20261228-01: at Core 5ed4a84, source review confirms reads precede staged store into a new image and retirement follows final cancellation check. Selected boundary mutations passed at 66026e17; self-overwrite, deterministic cancellation and independent oracle remain queued.

FG-04 HB production assets проверены по projectPath/net11.0 и переданы с точным путём и SHA в TEST_TODO fg04-hb-edge-stall-20261228-03. Полный test graph и edge trace остаются за test owner. Reset/cancel и target approval Blocked.

FG-04 addendum 8 response records boundary codec/dependency tuple fields and an unapproved local DLL specimen. Exact deployed codec closure and Host custody remain missing. Effect-map v1-draft remains Proposed/Blocked; see Core/HB handoff.

FG-03 `fg03-step-cancel-selfwrite-recheck-20261228-05`: rechecked `PinnedStep.cs` at Core `5ed4a84d06cde459eebcbb71c4ab2f02ca0ae3ef`. One boundary feeds both memory projection and interpreter; staged write produces a new image and one retirement is published after the final cancellation check. No defect confirmed. Cancellation during synchronous stages is observed at that check; cancellation after it can race publication. `fg03-step-cancel-guard-20261228-03` remains queued for exact pinned self-overwrite/wrap, deterministic cancellation where a seam exists, and independent oracle comparison; broader cases remain NotRun. No production edit/build/test/restore. Next pool P0-SEM1/SEM2-RETIREMENT-INTEGRATION: Core Semantic/CPU owns digest-bound BIR and oracle, Scheduler consumes it, Target/Memory owns timing/port pins; those inputs are still missing.

FG-04 addendum 10 response: schema-3-only effect-map boundary profile, internal codec access constraint, source-backed strict UTF-8/BOM and UTF-16 span policy are recorded in Core/HB handoff. Deployment endpoint and loaded dependency closure plus Host same-attempt source/context/budget remain missing; effect-map reader remains Proposed/Blocked, writer off, and FG04-EFFECT-MAP-BYTES-20261228-01 NotRun.

FG-04 HB assets discrepancy: standalone HWIR BuildCache assets match this checkout; the smoke graph and its five reported missing assets remain unverified. Test-owner preflight request fg04-hb-assets-recheck-20261228-03; trace NotRun and Target/Memory reset/cancel Blocked.

FG-04 addendum 11 identifies the proposed codec facade's mandatory source-origin verifiers and the missing Deployment endpoint/closure and Host custody/revalidation inputs. Reader remains Proposed/Blocked; writer remains off; FG04-EFFECT-MAP-BYTES-20261228-01 remains NotRun.

FG-03 `fg03-step-wrap-selfwrite-pins-20261228-06`: source review at Core 5ed4a84 confirms frozen image, deferred immutable write and final cancellation check; no Step defect found. Concrete FFFF wrap/operand self-overwrite vector and exact pin requirements added to `fg03-step-cancel-guard-20261228-03`; test and independent oracle remain NotRun. Cancellation after final check can race publication.

FG-03 `fg03-step-wrap-selfwrite-pins-20261228-07`: queue now specifies the complete expected final and unchanged caller images for the FFFF vector; expectations are hand-derived and independent oracle approval remains missing. Source review confirms deferred store and final cancellation check, with post-check cancellation race. No test/build/restore.

FG-04 HB: test owner reports isolated edge model Pass for L=0/1/2/1000000, stalls, one commit, duplicate and 4096 cap; precise scope and hashes in handoff fg04-hb-edge-pass-review-20261228-01. Target approval and reset/cancel remain Blocked; RTL/integration not established.

FG-04 addendum 12 reviews StudioCoreSourceTextDraft source subset; canonical lowercase map hashes remain a parser requirement. Deployment endpoint/closure and Host custody remain missing; reader Proposed/Blocked, writer off; source and map requests remain NotRun.

FG-04 HB fg04-hb-trace-evidence-20261228-01: isolated local stall checks passed in test-owner report; 0/3/6/9 is explicitly observed for the synthetic Core scheduler, while HB transfer observation awaits test-owner clarification. Target timing/reset/cancel remain Blocked.

FG-03 `fg03-step-wrap-overflow-pins-20261228-08`: input/output raw image hashes added to queue; proposed PC=0002 depends on unchecked 16-bit overflow and requires exact compilation context and independent oracle. Source review only; wrap and cancellation remain NotRun.

FG-04 addendum 13 reaffirms source subset and v1-draft parser requirements; mandatory facade origin validation, Deployment closure and Host custody remain proposed and missing. Source and effect-map test requests remain NotRun; reader Blocked, writer off.

FG-03 `fg03-step-retirement-recheck-20261228-09`: source review reconfirms initial-image reads, staged write and null retirement on supported refusal before publication. FFFF expected PC=0002 depends on unchecked overflow; independent oracle and deterministic cancellation remain NotRun. Post-check cancellation may race publication.

FG-04 HB fg04-hb-transfer-next-20261228-01: no independent HB 0/3/6/9 transfer record found; isolated local L/stall pass remains scoped. Target/Memory reset/cancel and target timing remain Blocked pending recorded inputs.

FG-04 addendum 14: Studio syntax-only parser review identifies undocumented empty-string rejection; effect ordering and source/Host joins remain admission obligations. Test owner reports source helper subset Pass; effect-map parser checks NotRun. Reader Proposed/Blocked pending Deployment and Host; writer off.

FG-04 HB fg04-hb-transfer-recheck-20261228-02: no new explicit test-owner HB 0/3/6/9 transfer record or Target/Memory reset/cancel and timing decision found. Isolated model pass remains scoped; target and reset/cancel Blocked.

FG-04 addendum 15 decides empty generic strings are syntactically valid; specified identity/path fields must be nonempty and NUL-free at semantic admission. Studio parser still rejects empty strings; test-owner parser vectors NotRun. Source helper limited Pass; reader Proposed/Blocked, writer off.

FG-03 `fg03-step-retirement-recheck-20261228-10`: current HEAD 5fe38c9, scoped source clean. Reconfirmed null-on-refusal, frozen image reads, deferred immutable store, and final cancellation check. PC=0002 is conditional on unchecked overflow; post-check cancellation may race publication. No source edit/build/test/restore.

FG-04 addendum 16: no Studio acceptance of the empty-string decision yet; parser still rejects empty strings. Core schema decision remains generic-empty/specific-identity-nonempty-NUL-free. Source helper limited Pass; parser/semantic queue NotRun; reader Blocked, writer off.

FG-04 HB fg04-target-memory-input-request-20261229-01: confirmed evidence covers isolated request/response holds, accepted write commit, duplicate refusal and single outstanding only. HB 0/3/6/9 trace and Target/Memory timing/reset/cancel inputs remain absent; status Blocked. Required versioned input list is in Core/HB handoff.

FG-03 `fg03-step-retirement-recheck-20261229-01`: current HEAD 5fe38c9 source review confirms frozen reads, deferred immutable write, null retirement on refusal and final cancellation check. FFFF vector and PC=0002 unchecked caveat remain queued; post-check cancellation race remains explicit. No production edit/build/test/restore.

FG-04 addendum 17: Studio parser now permits empty generic strings per Core schema; semantic admission still rejects empty/NUL identity/path fields. Parser remains syntax-only and NotRun in queue; source helper limited Pass; reader Proposed/Blocked, writer off.

FG-04 addendum 18 records the semantic reader gate after syntax alignment: nonempty/NUL-free identity/path, four occurrence joins, schema-3 origin verification, source span and independent Host/Deployment pins. Tuple absent; reader Blocked, writer off; queue NotRun.

FG-03 `fg03-step-acceptance-pins-20261229-02`: updated exact acceptance pins at Core 2f14f53. FFFF/0000/0001 reads, deferred 0000=5A, unchanged caller image and null retirement on refusal/cancel are required. PC=0002 remains conditional on unchecked overflow; post-check cancellation race remains explicit. No production edit/build/test/restore.

FG-03 `fg03-step-reader-projection-20261229-03`: `StepRetirement` already carries NextPc/Cycles, immutable image, ordered reads, single write and MemoryEffects from the same boundary. Normal PC=0100 candidate is PC+3/13T; FFFF wrap remains unchecked-dependent. No schema/source change, build/test/restore.

FG-04 HB fg04-target-profile-reader-boundary-20261229-02: existing timing contracts contain only local values; no optional target profile DTO exists. Adding one would change shared schema without owner approval, so Target/Memory input and reader consumption remain Blocked.

FG-04 addendum 19: syntax/negative parser Pass is parse-only. Core reader facade remains blocked because approved endpoint/closure, typed artifact envelope and Host same-attempt custody/budget are absent; no StepMemoryBirProjection change justified, writer off.

FG-03 `fg03-first-reader-projection-recheck-20261229-04`: `StepRetirement` remains API-compatible for first reader: PC/cycles, immutable image, ordered reads/write, and MemoryEffects are already present. Normal candidate PC=0103/13T; FFFF wrap remains unchecked-dependent. No source/schema change, build/test/restore.

FG-03 `fg03-first-reader-sta-join-20261229-05`: at Core HEAD 4fa8915, existing StepRetirement is API-compatible for first STA reader. Normal candidate PC=0103/13T, immutable next image, ordered reads/write and MemoryEffects are already exposed. Refusal remains null retirement. FFFF wrap remains unchecked-dependent. No source/schema change, build/test/restore.

FG-04 HB fg04-target-profile-reader-boundary-20261229-03: recheck at Core 4fa89154dca9f78d023a32f659d4f21845808c21 confirms no existing Target profile API or optional reader adapter. No schema change. Target/Memory profile remains Blocked.

FG-04 addendum 20: typed in-process semantic facade added in StepMemoryBirProjection.cs. It validates bounded artifact/source/image/boundary pins, identity, occurrence/order, mem versions, spans and SSA, with typed refusals. Roslyn Release --no-restore passed with 0 errors/1080 warnings. External integration remains Blocked, writer off, FG04-EFFECT-MAP-BYTES-20261228-01 NotRun.

FG-03 `fg03-step-fg04-reader-join-boundary-20261229-06`: FG-04 `ReadSemanticStepMemory` exists as an internal typed gate, while `PinnedStep` has no reader-pin/custody inputs. The existing StepRetirement projection is the compatible join until the approved invocation contract is supplied. Normal PC=0103/13T and null refusal remain unchanged. No source/schema change, build/test/restore.

FG-04 addendum 21: ReadSemanticStepMemory now has a callable ProcessOpReaderSuccess overload with typed fail-closed checks for opcode, four effects, versions and image before boundary semantic validation. Roslyn Release --no-restore passed with 0 errors/1081 warnings. External integration remains Blocked, writer off, tests NotRun.

FG-04 addendum 22: callable ProcessOp reader now joins BoundaryIdentity, semantic projection and CreateReaderAddressMapping seven SSA adapter. Roslyn Release --no-restore passed with 0 errors/1082 warnings. External integration remains Blocked, writer off, tests NotRun.

FG-03 `fg03-step-reader-join-current-20261229-07`: current StepSchedule already invokes FG-04 semantic reader and returns the existing StepRetirement fields without DTO or PinnedStep changes. Normal candidate PC=0103/13T, immutable image, ordered reads/write and null refusal remain. Synthetic reader fixture currently refuses on source digest pin, so external integration is blocked. Next result requires approved source digest rule and same-attempt pins/custody.

FG-04 addendum 23: SourceSha256 now means captured raw source-byte SHA. Reader strictly decodes SourceBytes with one optional BOM, matches pinned SourceText and validates all origins/spans. Roslyn Release --no-restore passed with 0 errors/1083 warnings. Tests NotRun, external integration Blocked, writer off.

FG-03 `fg03-step-semantic-join-order-20261229-08`: schedule path now source-reviewed at Core 4fa8915. Semantic reader and projection checks precede interpreter, certificate and calendar. Reader mismatch throws bounded refusal and produces no ScheduledStepCandidate. Success preserves StepRetirement reads/write/immutable image, normal PC=0103 and 13T. No PinnedStep or DTO edit. Acceptance remains NotRun pending approved pins and oracle.

FG-04 HB fg04-target-profile-reader-boundary-20261229-04: owned HWIR exposes local MemoryHandshakeTiming only. No approved Target profile API or optional reader pin exists. Target/Memory profile remains Blocked pending versioned artifact and schema-owner approval.

FG-04 addendum 24: source digest join rechecked and canonical BIR SHA gate closed. Reader requires raw SourceBytes/SourceSha256, strict BOM/UTF-8 decode, SourceText equality and non-null CanonicalBirSha256 equal to BoundarySha256. Build passed 0 errors/1083 warnings with --no-restore. Tests NotRun, external integration Blocked, writer off.

FG-03 `fg03-step-retirement-scheduler-join-20261229-09`: Step and Scheduler source review at Core 4fa8915 found no normal/refusal mismatch. Four effects, semantic reader and address mapping are checked before execution, certificate and calendar. Refusal prevents ScheduledStepCandidate creation. Success preserves immutable memory, ordered reads, one write, PC=0103 and 13T. No production edit/build/test/restore.

FG-04 HB fg04-target-profile-artifact-audit-20261229-05: existing logical-event, handshake and receipt artifacts do not satisfy TargetMemoryProfileV1. Target/Memory owner must provide versioned descriptor/timing/reset/receipt/epoch artifact. Status Blocked.

FG-04 addendum 25: reviewed one-call pin contract and fixed reader fallback diagnostics for deterministic typed refusals. Core Release --no-restore passed with 0 errors/1083 warnings. Tests NotRun, external integration Blocked, writer off.

FG-03 `fg03-step-retirement-source-review-20261229-10`: source-only review confirms four effects, three reads, one write, immutable memory, PC=0103/13T and refusal before execution/certificate/calendar. No Step or schema change. Acceptance remains NotRun pending approved pins and oracle.

FG-04 HB fg04-target-profile-artifact-recheck-20261229-06: no approved TargetMemoryProfileV1 artifact found in owned HardwareBridge. Target/Memory owns the versioned profile and schema approval. Status Blocked.

FG-04 addendum 26: split BoundarySha256 and CanonicalBirSha256 in reader pins. MapSharedAddress uses BoundarySha256, ProcessOp success uses CanonicalBirSha256. Schedule now requires the separate canonical pin. Core build passed 0 errors/1084 warnings with --no-restore. Tests NotRun, external integration Blocked, writer off.

FG-04 HB fg04-target-profile-canonical-pin-recheck-20261229-07: CanonicalBirSha256 is separate from BoundarySha256 and does not establish target qualification. TargetMemoryProfileV1 remains absent and Target/Memory blocker remains Blocked.

FG-03 `fg03-step-fg04-split-pin-callsite-review-20261229-11`: Step remains compatible with separate BoundarySha256 and CanonicalBirSha256 because it does not build reader pins. Scheduler requires both canonical pin and ProcessOpReaderSuccess. Existing CWINT06 fixture omits both and therefore should refuse before execution/certificate/calendar. This is a downstream call-site issue owned by scheduler/test pools, with no Step edit.

FG-03 `fg03-step-schedule-production-helper-review-20261229-12`: no production helper caller for `EvaluateStepScheduleCandidate` exists in the current Core source. The method’s required inputs and bounded refusal gates are documented in handoff. Current caller is the test-owned CWINT06 fixture. No Step or schema change, build/test/restore.

FG-04 HB fg04-host-target-dependency-review-20261229-08: helpers cannot synthesize Host custody/lease/budget or Target descriptor/timing/reset/receipt/epoch/race fields. External admission remains Blocked. No synthetic profile or schema change.

FG-04 HB fg04-target-dependency-phase-review-20261229-09: current canonical pin correction remains reader-only. Host custody/lease/budget and TargetMemoryProfile are not evidenced or integrated. Phase status Proposed/Blocked.

FG-03 `fg03-semantic-admission-step-compat-20261229-13`: source review confirms SemanticBirAdmission keeps separate artifact digest checks, producer/reader refusal before schedule execution, and null result fields on refusal. StepRetirement still preserves ordered reads, one write, immutable memory, PC=0103 and 13T. No source or schema change, build/test/restore.

FG-04 HB fg04-target-dependency-phase-review-20261229-09: current canonical pin correction remains reader-only. Host custody/lease/budget and TargetMemoryProfile are not evidenced or integrated. Phase status Proposed/Blocked.

FG-03 `fg03-semantic-admission-step-caller-contract-20261229-14`: exact caller contract recorded. Bind STA and enforce CWID026 before projection, then call SemanticBirAdmission with the same boundary/projection and separate canonical/source/effect-map bytes and pins. Admission refusal returns null reader fields before Step execution. StepRetirement remains unchanged with PC=0103/13T, ordered reads/write and immutable memory. No production edit.

FG-03 `fg03-inspect-step-reusable-context-review-20261229-15`: InspectStepMemoryBir performs identity binding but returns only projection. SemanticBirAdmission needs the same boundary object and projection, so no reusable context exists for direct Step integration. Adapter work is deferred to FG-04 contract ownership. StepRetirement and refusal ordering remain unchanged.

FG-04 HB fg04-context-refactor-target-assumption-review-20261229-10: semantic context refactor carries canonical/source/effect-map bytes and digest pins only. It adds no target/profile semantics. Host and Target/Memory dependencies remain Blocked.

FG-04 HB fg04-context-refactor-target-assumption-recheck-20261229-11: SemanticBirAdmission.cs accepts only identity-bound BIR/source/effect-map artifacts and digest pins. It has no TargetMemoryProfile or Host custody fields. Target qualification remains Blocked.

FG-04 context-builder review `fg04-context-builder-review-20261229-14`: at Core `4fa89154dca9f78d023a32f659d4f21845808c21`, `InspectStepMemoryBir` and the source-based `SemanticBirAdmission` overload share `BuildIdentityBoundStepMemoryContext` in `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StepMemoryBirProjection.cs` and `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\SemanticBirAdmission.cs`. Build passed 0 errors/0 warnings with `--no-restore`. Integration remains Blocked pending the exact AttemptId-bound image, canonical BIR, boundary, source and effect-map bytes with lowercase SHA pins, Host custody/lease/budget receipts, Deployment codec closure and TargetMemoryProfileV1. Tests remain NotRun and writer remains off.

FG-03 `fg03-step-identity-bound-context-followup-20261229-16`: current Core revision 4fa89154dca9f78d023a32f659d4f21845808c21. Absolute owned Step links are [PinnedStep.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStep.cs) and [PinnedStepSchedule.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs). FG-04 context builder in [StepMemoryBirProjection.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs) now returns boundary plus projection, and [SemanticBirAdmission.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs) consumes them. Step retirement and refusal ordering remain unchanged. Missing caller input is the same-attempt identity/boundary/projection plus canonical/source/effect-map bytes and pins under Host custody. No production edit.

FG-03 `fg03-step-admission-retirement-adapter-review-20261229-17`: current APIs do not permit a safe owned adapter. PinnedStep lacks admission bytes/result inputs, while scheduler owns the existing reader flow. Adding a second path or changing the scheduler contract would cross ownership. StepRetirement remains fail-closed with 3 reads, 1 write, PC=0103 and 13T. No production edit.

FG-04 HB fg04-target-memory-profile-contract-audit-20261229-12: no versioned TargetMemoryProfileV1 or equivalent contract exists in owned HB tree. Missing external fields are recorded in Core/HB handoff. Status Blocked.

FG-03 `fg03-step-optional-admission-compat-20261229-18`: scheduler optional admission arguments preserve caller source compatibility while missing pins or reader success fail closed before execution/certificate/calendar. Absolute Step links remain [PinnedStep.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStep.cs) and [PinnedStepSchedule.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs). Normal retirement remains PC=0103/13T, three reads, one write, immutable memory and four effects.

FG-04 HB fg04-target-memory-profile-two-hop-recheck-20261229-13: first work turn produced no TargetMemoryProfileV1. Absolute source links, current revisions, hashes, owners and missing fields are recorded in Core/HB handoff. Status Blocked/NotRun.

FG-04 image hardening second-pass review `fg04-image-hardening-review-20261229-16`: Core `4fa89154dca9f78d023a32f659d4f21845808c21` reviewed [SemanticBirAdmission.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs), [StepMemoryBirProjection.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs) and [PinnedStepSchedule.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs). Image length, PC and SHA are checked before producer evaluation. The source overload reuses the identity-bound context builder. Last Core Release `--no-restore` build passed with 0 errors/1085 warnings. Tests and restore remain NotRun. Integration remains Blocked pending the full AttemptId-bound artifact tuple, Host custody, Deployment codec closure, TargetMemoryProfileV1 and an owner-approved scheduler call-site ordering decision.

FG-03 `fg03-step-optional-admission-order-review-20261229-19`: source review confirms optional admission mismatch refuses before reader execution, interpreter, certificate/calendar and candidate publication. Valid path preserves StepRetirement PC=0103/13T, three reads, one write, immutable memory and four effects. No Step production edit.

FG-04 HB fg04-target-memory-profile-two-hop-recheck-20261229-14: Core dfbeb2e, HB c603dab. Absolute owned file paths and SHA values are in Core/HB handoff. No TargetMemoryProfileV1 found. Status Blocked/NotRun.

FG-04 refusal review `fg04-semantic-bir-refusal-review-20261229-18`: current Core HEAD `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Image and deterministic refusal guards remain in [SemanticBirAdmission.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs). The prior build blocker remains visible in [Cpu8080P0StaScheduleInput.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/Cpu8080P0StaScheduleInput.cs:78), where `IReadOnlyList<BehavioralMemoryOperation>` uses `.Length`. No production edit, build, test or restore in this review. Next result requires the owner fix and the full AttemptId-bound artifact tuple.

### FG-03 second-hop optional admission compatibility review · `fg03-step-optional-admission-compat-20261229-22` · SourceReviewed / Proposed / Blocked

Editor Codex `/root`. Core HEAD is `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Reviewed `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStep.cs` and `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStepSchedule.cs`. The optional `SemanticBirAdmissionResult?` parameter remains backward compatible because it is appended with a default. When supplied, rejection, missing reader success/projection, projection mismatch, canonical/source pin mismatch, or reader refusal throws before `EvaluateProcessOp`, certificate/calendar validation, or `ScheduledStepCandidate` publication. Normal retirement preserves the existing `StepRetirement` shape: `NextPc=0103`, `Cycles=13`, three ordered reads, one write, and immutable `NextMemory`; refusal remains bounded before execution/publication.

No production code, tests, restore, or build was changed or run. The remaining external input is one same-`AttemptId` accepted tuple carrying canonical BIR, boundary, source, effect-map and image bytes with exact lengths/SHA pins, plus Host custody/lease/budget, Deployment codec closure, and `TargetMemoryProfileV1`. Status remains Proposed/Blocked; acceptance is NotRun.

FG-04 HB fg04-target-profile-build-evidence-recheck-20261229-15: Core build evidence is contradictory due to concurrent source state. Current status remains Proposed/Blocked without BuildConfirmed. TargetMemoryProfileV1 and Host tuple are absent.

FG-04 build evidence recheck `fg04-build-evidence-recheck-20261229-19`: current Core HEAD `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. The image guard, identity-bound overload and deterministic refusal remain in the owned reader files. Build records conflict because the earlier failed run saw `.Length` on `IReadOnlyList<BehavioralMemoryOperation>`, while current source contains `.Count`; no fresh build was run in this review. Current status stays BuildBlocked for evidence purposes until a new `dotnet build ... --no-restore` at this HEAD succeeds. Tests remain NotRun and WinUI remains excluded.

FG-04 HB fg04-target-profile-final-recheck-20261229-16: current Core build reports 0/0, but broader build records conflict and semantic join refused source digest pin. BuildConfirmed for HB/Target remains unassigned. TargetMemoryProfileV1 and Host tuple remain absent.

FG-04 pin gate review `fg04-pin-gate-review-20261229-20`: current Core HEAD `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Reader pin, image, source and effect-map checks are present in [SemanticBirAdmission.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs), with boundary mapping remaining in [StepMemoryBirProjection.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs). Historical build records conflict across lock, compile-error and later success entries. No new build was run here, so BuildConfirmed is not assigned by this review. Tests remain NotRun for this pass and writer remains off.

### FG-03 second-hop source mismatch refusal review · `fg03-step-source-mismatch-20261229-27` · SourceReviewed / BuildConfirmed / Proposed

Editor Codex `/root`. Core HEAD `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Reviewed [PinnedStep.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStep.cs) and [PinnedStepSchedule.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStepSchedule.cs). Source digest mismatch is refused before semantic reader, ProcessOp execution, schedule certification and publication. `TryEvaluateStep` initializes retirement to null and publishes only after successful evaluation and cancellation check. The normal STA result remains `PC=0103`, `13T`, ordered effects, three reads, one write and immutable memory.

No production files changed in this hop. The latest permitted Core Release `--no-restore` build evidence is `0 errors / 0 warnings` on this HEAD; no new build was run. Remaining external input is the same-`AttemptId` accepted tuple for canonical BIR, boundary, source, effect-map and image pins, plus Host custody/lease/budget, Deployment codec closure and `TargetMemoryProfileV1`. Acceptance remains NotRun; WinUI and restore remain excluded.

FG-04/HB fg04-host-source-observation-target-recheck-20261229-17: Core HEAD 044f639308f7739088d0f5381fd4d5601baa1a18; HB HEAD c603dabee94d6968bdd13f5d2a788d882c6e8bcf. Local handshake evidence is synthetic and does not prove HB offsets 0/3/6/9. TargetMemoryProfileV1 and Host same-attempt source observation/custody fields remain absent; status Blocked/NotRun. Next open pool: P0-SEM1/SEM2-RETIREMENT-INTEGRATION.

FG-04/HB fg04-target-profile-ram-preflight-recheck-20261229-18: HwBoundedRamProfilePreflightV1 is structural and returns Blocked; it does not qualify TargetMemory timing or Host custody. TargetMemoryProfileV1 and AttemptId-bound Host observation remain absent. Status Blocked/NotRun; next pool P0-SEM1/SEM2-RETIREMENT-INTEGRATION.

FG-04 admission budget review `fg04-admission-budget-review-20261229-21`: Core `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. [SemanticBirAdmission.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs) checks SHA format, source and effect-map bounds, image identity and independent digest domains before producer evaluation. Latest reported Core build is 0 errors/0 warnings at this HEAD. This documentation hop ran no build or tests. Integration remains blocked on the AttemptId-bound artifact tuple, Host custody, Deployment codec closure and TargetMemoryProfileV1.

FG-04/HB fg04-target-memory-host-artifact-recheck-20261229-19: Core HEAD 17eb9964f97a3107f9c44ea5a0f1ed4a77e09397; no TargetMemoryProfileV1, approved Host observation artifact or real HB 0/3/6/9 trace exists. Exact Target/Memory and Host fields remain blocked. Status Blocked/NotRun; next pool P0-SEM1/SEM2-RETIREMENT-INTEGRATION.

FG-04 canonical size review `fg04-canonical-size-contract-20261229-22`: Core `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. [SemanticBirAdmission.cs](/C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs) bounds source and effect-map artifacts and checks image and SHA domains. Canonical BIR has no approved byte limit in the current schema, so the code requires nonempty bytes and verifies SHA. Reported Core build evidence is 0 errors/0 warnings at this HEAD. Tests and restore remain NotRun.

FG-04 reader boundary review, Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2`. `StepMemoryBirProjection` checks one backing region, ordered fetch/read-low/read-high/write effects, SSA versions and source spans. `SemanticBirAdmission` source-aware path joins canonical boundary bytes, effect-map occurrences and typed producer before reader acceptance, then returns an opaque stage with identity and retirement. Remaining one-BIR gap is the normal production caller carrying one AttemptId-bound byte/pin tuple into this stage and scheduler consumer. Owners are Core Semantic for admission, Scheduling for consumer, Host/Deployment for custody and artifact pins. Runtime, mutation/BOM, normal STA and external caller remain NotRun. Prior compile evidence predates this HEAD and is not promoted here.

FG-AUD-33 reader recheck · b77f39022fff2de5028d680a4f963b7bf73b9af2 · SourceReviewed / Proposed

The current Core diff contains no 65536-byte RAM reader/profile implementation. `CanonicalHwirCodec` limits each RAM node InitialBytes to 4096 and independently limits the encoded HWIR payload to 8 MiB. Validator, structural preflight and CIRCT RAM emitter still cap depth at 4096. Next code result: add a versioned canonical full-image input that can feed a supported banked HWIR design while preserving the existing hwir/v0.1 reader and writer behavior. Core HWIR owns the reader/profile and canonical format; Core backend owns banked emission. ReaderReady is not claimed before the reader path exists.

### FG-04 · semantic reader null/default hardening · `fg04-null-reader-review-b77f390-20261229-02` · SourceReviewed / NotRun

Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2`. The current uncommitted `StepMemoryBirProjection.cs` diff makes hash and identity validators null-safe; rejects null/empty source text, default effect arrays and null effect rows; validates default/empty `ProcessOpReaderSuccess.Effects`; and converts the bounded argument/data/key/invalid-operation failures to stable refusal results. Both reader overloads rethrow `OperationCanceledException`, including cancellation checks during the effect walk. This source review confirms those explicit malformed-input cases fail closed with bounded refusal codes. It does not establish that every arbitrary malformed nested boundary object is covered; compilation and runtime remain NotRun.

This reader hardening checks effect source spans for positive in-range offsets and compares effect source digest to the raw source pin. It does not independently bind each source span to an origin in the canonical BIR. It does not implement BIR-to-HWIR materialization. `PersistentStraightRamMaterializer` accepts exactly two memory operations (one read and one write), and its target image is limited to 2–4096 bytes. The STA boundary has three reads plus one write and a 65,536-byte image, so that materializer intentionally refuses this candidate. No production, test, build or restore action occurred in this review; WinUI remains excluded.

Next open pool: FG-AUD-29/33 normal single-BIR caller and scheduler integration. Owner: Core admission/scheduler with Host/Deployment supplying same-attempt pins and custody. Missing input: a real caller carrying the complete approved artifact tuple and same-attempt Host custody; nearest verifiable result is one normal STA attempt reaching the existing admitted-stage consumer. Acceptance remains NotRun.

FG-02/01 source review at Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2`. `ComposeProcessOp` creates one ordered boundary with opcode fetch at order 1, then the three STA memory operations shifted by two, yielding low read, high read and store after the 0x32 guard. It retains the STA memory target and `StateCommit` while shifting read and selector orders. `BuildPinnedProcessOp` resolves the exact STA invocation and calls `CoreObjectIdentityAnalyzer.RequireProcessEdge` for the ProcessOp-to-STA call. This proves the selected call edge and memory ordering in source. It does not carry an explicit receiver/field identity from `Memory._bytes` through the composed boundary; that remains a separate identity/materialization input.

FG-04 origin-binding review · `fg04-origin-binding-review-b77f390-20261229-03` · SourceReviewed / NotRun. At Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2`, `ReadSemanticStepMemory` reconstructs the projection from the passed boundary and compares full effect records, retaining source digest/span-range checks and cancellation propagation. This binds the projection to that boundary, but does not prove a span uniquely identifies its Roslyn source operation. Next pool: bind source spans to Roslyn operation provenance. Runtime and compilation remain NotRun.

FG-AUD-33 banked reader draft review · Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2` · SourceReviewed / Proposed

`BankedRamImageReaderV1` checks its private header and exact 65536-byte image length, then copies 16 slices of 4096 bytes into immutable arrays with cancellation checks. `BankedRamProfileReaderV1` parses seven distinct ASCII identifiers (1–64 bytes), one of three collision enum values and the image envelope. This internal envelope is not a cross-repository contract. No HWIR node, canonical encode/decode symmetry, actual port/clock/depth contract, validator, RTL emitter or frontend integration exists. ReaderReady/WriterReady/Integrated are not established.

Next code pool: add a distinct versioned banked HWIR node/profile with strict canonical encode/decode, validation of exact 16×4096 geometry, 16-bit address, unique IDs, one synchronous read and write, latency 1 and supported collision mode, then bounded RTL emission. Preserve existing hwir/v0.1 behavior.

FG-AUD-33 profile encoder review · Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2` · Proposed / NotRun

Source inspection confirms `BankedRamProfileReaderV1.Encode` invokes `Read` to recheck encoded shape. This is source-level validation only and does not prove execution round-trip. Its ASCII identifier grammar admits reserved SystemVerilog names such as `module` and `always`, which the existing backend `SafeName` rejects. Explicit read latency 1, 8-bit word width, 1R/1W, positive clock edge and clock domain are absent as fields or admission rules. There is still no HWIR node or emitter.

Next code result: reserved-name-safe profile admission, then a canonical v0.2 banked node and validator. Preserve the existing v0.1 path.

FG-AUD-33 reserved-name review · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · Proposed / NotRun

The profile reader duplicates the backend `ReservedSvIdentifiers` set and rejects reserved names before returning a draft profile. Source comparison confirms the copied set matches `ScalarCirctMlirLowerer.SafeName` at this revision. The sets are duplicated and can drift. No banked HWIR node, validator, symmetrically integrated canonical codec or RTL emitter exists. The internal profile is not ReaderReady.

FG-04 provenance refusal recheck · `fg04-per-path-provenance-d790b42-20261229-04` · SourceReviewed / NotRun. At Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da`, the existing single `SourceBytes`/`SourceText` pin carries no path, and the reader requires all four effect digests to equal its one `SourceSha256`. It therefore returns `FG04-SOURCE-PROVENANCE`; the current reader has no positive accepted per-path provenance path. Runtime/compilation remain NotRun. Next code pool: add path-bound bytes/digest pins, accept only uniquely matched syntax nodes, then bind symbols through SemanticModel.

FG-AUD-33 cancellable decode review · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · Proposed / NotRun

`IHardwareCanonicalSerializer.Deserialize(ReadOnlySpan<byte>)` and `CanonicalHwirSerializer.Deserialize(ReadOnlySpan<byte>)` accept no CancellationToken and return `HwDesign` without validation. Core HWIR owns this API and can add a separate cancellable v0.2 reader or explicitly own an interface extension in the next production turn. Next code result is a bounded cancellation-aware API that returns only a validated v0.2 banked design while preserving v0.1 behavior.

FG-04 source syntax pin review · `fg04-source-syntax-pin-review-d790b42-20261229-05` · SourceReviewed / NotRun. At Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da`, the new overload checks exact path keys, per-file byte SHA and strict UTF-8, and requires one exact-span syntax node with read/write shape. It provides syntax evidence only, has no SemanticModel symbol proof, and is not wired into ProcessOp admission. No BIR or RTL acceptance is established. Legacy overload still refuses with `FG04-SOURCE-PROVENANCE`. Runtime/compilation remain NotRun. Next: connect the overload to canonical ProcessOp admission and add semantic symbol proof.

FG-04 semantic binding turn review · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · SourceReviewed / NotRun. Turn 1 added path-bound syntax checks, but did not deliver positive SemanticModel admission: after syntax acceptance the reader returns `FG04-SOURCE-SEMANTICS`. `SemanticBirAdmission` still calls the legacy ProcessOp reader overload, so the path-bound overload is not on the production admission path. Missing inputs are a compilation whose syntax trees are proven identical to the pinned path/bytes and a resolved backing field symbol tied to MemoryId/region. Next implementation should supply those inputs from the owned producer/capture, then bind all access symbols with SymbolEqualityComparer.Default before connecting the overload. Build/runtime remain NotRun.

FG-04 identity proof interface review · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · SourceReviewed / NotRun. [BuildIdentityBoundStepMemoryContext](</C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs>) builds one pinned compilation, resolves Step/ProcessOp/STA, checks the fetch/store property symbols and finds `_bytes`, then returns `IdentityBoundStepMemoryContext` containing boundary, projection, identity and Step digest strings. It does not retain the compilation, trees or resolved symbols. `ComposeProcessOp` effects are memory property-indexer operations, so text-only element-access matching cannot prove the Memory receiver/backing identity. The path-pin reader therefore correctly remains fail-closed at `FG04-SOURCE-SEMANTICS`. Next slice: return a closed proof from the builder carrying compilation, pinned trees/source pins, resolved backing and indexer symbols and MemoryId; bind each effect origin through SemanticModel; then coordinate with the SemanticBirAdmission owner (chat 01) to consume that proof. Build/runtime remain NotRun.

FG-04 closed identity proof recheck · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · SourceReviewed / NotRun. The current reader refuses `FG04-SOURCE-SEMANTICS`; `IdentityBoundStepMemoryContext` does not carry the proof needed to pass it. Required closed fields: same `Compilation`; exact pinned syntax trees, bytes and normalized paths; resolved getter/setter/indexer and backing `_bytes` symbols; and proof tying the actual receiver to `CoreIdentityAdmission.MemoryId`. Owner: Core identity/context producer returns the unforgeable proof. FG-04 reader consumes it with SemanticModel; chat 01 then wires the same proof into `SemanticBirAdmission`. No positive admission is established. Build/runtime remain NotRun.

FG-04 source-byte ownership recheck · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · SourceReviewed / NotRun. `PinnedRoslynCandidateInputs.SourcePins()` exposes digests, while exact captured bytes remain owned locally in `_profiledCapture.Sources` or `_explicitSources`; referenced project nodes retain `FrozenSources`. Thus per-path bytes are present in the input owner, not absent as an external artifact. Next Frontend input producer slice (owner 04): expose a bounded immutable `SourceFilePins` snapshot `(normalized path, frozen bytes, SHA)` for the compilation's whole source closure. Carry it with that exact Compilation and resolved symbols in the closed identity proof, then use SemanticModel for the four origins. Preserve `FG04-SOURCE-SEMANTICS` until a positive consumer is connected. Follow with admission caller consumer (owner 01) wiring the same proof into SemanticBirAdmission. Runtime/build remain NotRun.

FG-04 source closure snapshot review · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · SourceReviewed / NotRun. `PinnedRoslynCandidateInputs.SourceFilePins()` recursively snapshots captured root and project-reference source bytes, copies them into immutable arrays, rejects path collisions and configured count/size excess, verifies SHA and compares the resulting map with `SourcePins()`. This is source snapshot evidence only: pins are not yet matched to the exact `Compilation.SyntaxTrees`, nor carried with a closed symbol/receiver-to-MemoryId proof. `SemanticModel` reader and `SemanticBirAdmission` are not connected to this snapshot; `FG04-SOURCE-SEMANTICS` remains. No positive reader/admission result is established.

Next code slice: tie every pin to a tree in the same compilation; carry that compilation, pins and bound Memory symbols/MemoryId in a closed proof; consume the four ProcessOp source-origin records when available; connect the proof-aware SemanticModel reader to `SemanticBirAdmission`. Source-only review; compilation/runtime remain NotRun.

Next open pool: FG-04 compilation-bound proof and admission consumer.

Next Turn 1 prompt: Recheck Core HEAD/status and preserve local changes. Own only the approved FG-04 source snapshot/context/reader files; do not touch caller files owned by chat 01. Verify `SourceFilePins()` output against every syntax tree in the exact identity-bound compilation, including normalized path, exact bytes and SHA. Create a closed proof carrying that same compilation, pins, resolved getter/setter/indexer and backing field symbols plus `CoreIdentityAdmission.MemoryId`. Through SemanticModel bind the four source origins to actual property indexer and nested `ReadAddress` operations; verify one receiver/backing identity, ordering and SSA versions. Pass the proof into the reader and report the exact signature chat 01 must consume to wire the same proof into `SemanticBirAdmission`. Keep refusal on missing or mismatched proof; do not claim integration before caller consumption. No tests/build/restore/WinUI or docs in Turn 1.

FG-04 SourceEffects consumer review · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · SourceReviewed / NotRun. `ReadSemanticStepMemory(ProcessOpReaderSuccess, ...)` requires four `SourceEffects` and matches role, operation ID, order, path, span and SHA against the boundary projection; missing or mismatched evidence returns `FG04-SOURCE-PROVENANCE`, with cancellation checked in the loop. Remaining gap: per-path snapshot is not bound one-to-one to trees in the same compilation, no closed symbol/receiver-to-MemoryId proof exists, origins are not resolved through each tree's SemanticModel, and `SemanticBirAdmission` passes no proof. No positive semantic admission is established.

Next open pool: FG-04 compilation-bound SemanticModel proof. Next Turn 1: bind every path/bytes/SHA pin to the actual `owner.Compilation` SyntaxTree path and text; resolve each `SourceEffects` span through that tree's SemanticModel; construct a closed proof carrying MemoryId and resolved indexer/backing symbols; pass it through SemanticBirAdmission. Preserve the fail-closed legacy path. No integration claim until the admission call consumes the proof. Runtime/build remain NotRun.

FG-04 tree pin binding review · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · SourceReviewed / NotRun. `BuildIdentityBoundStepMemoryContext` now checks every selected compilation SyntaxTree against `owner.PinnedTrees` and `SourceFilePins()` using normalized path, raw SHA and strict UTF-8 decoded text; duplicate, missing and mismatched entries throw `FG04-SOURCE-TREE`. Remaining gap: there is no closed symbol/receiver-to-MemoryId proof, no SemanticModel resolution of each of the four `SourceEffects` spans, and no such proof passed through `SemanticBirAdmission`. Positive admission is not established; BuildConfirmed, runtime and acceptance remain NotRun.

Next open pool: FG-04 semantic identity proof, owner Core context/reader; caller connection owner 01. Next code files: `BoundedRoslynHardwareFrontend.cs` and `StepMemoryBirProjection.cs` for a closed proof carrying the same compilation, pins, resolved indexer/backing/accessor symbols and `CoreIdentityAdmission.MemoryId`; resolve exact SourceEffects operations through SemanticModel, then connect that proof in `SemanticBirAdmission.cs` with caller owner 01. Source-only review.

FG-04 ImmediateRead evidence handoff review · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · SourceReviewed / Blocked / NotRun. `ImmediateReadProjection.Build` resolves `ReadAddress` through SemanticModel, confirms its two array reads use the same readonly `_bytes` field, compares that field with `expectedBacking` via `SymbolEqualityComparer.Default`, and includes `identity.MemoryId` in the region ID. It returns only `BehavioralFunctionBoundary`, so the validated compilation, symbols and exact read nodes are discarded before independent reader admission. `FG04-SOURCE-SEMANTICS` remains and no positive reader is proven.

Next open pool: FG-04 typed evidence transfer. Owner 01 adds internal `ImmediateReadSemanticEvidence` from that same validation pass, carrying Compilation, bound Memory/indexer/accessor/backing symbols, both array-read nodes and MemoryId. Owner 04 carries and consumes that evidence at the four-origin reader and actual admission. Runtime/build/tests remain NotRun.

Next Turn 1 prompt: Owner 01, extend `ImmediateReadProjection.Build` to return a typed internal result containing the existing boundary plus immutable semantic evidence from the exact Compilation and SemanticModel pass; retain both verified `_bytes` read operations, backing and Memory/indexer symbols, expected receiver and CoreIdentityAdmission.MemoryId. Owner 04, add the evidence to the closed Step context, bind all four ProcessOp source origins to the exact compilation trees and SemanticModel operations, enforce one receiver/backing and order/version identity, then consume it in the real SemanticBirAdmission call. Keep unproved entry points fail-closed. No positive acceptance claim until actual caller consumption; tests/build/runtime remain NotRun.

FG-04 BuildWithEvidence partial recheck · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. The context builder invokes `ImmediateReadProjection.BuildWithEvidence` and compares its compilation, MemoryId, backing symbol, two ordered reads, region and origins against the existing STA boundary. This recomputes the immediate projection in a second build; it is not evidence returned by the existing `BuildSta` pass, so duplicate construction may drift and is not same-pass proof. The evidence is not passed to the reader; four SourceEffects spans are not resolved through SemanticModel with it; SemanticBirAdmission has no proof-bearing consumer. Positive admission remains absent and legacy path remains fail-closed. No build/test/runtime evidence.

Next open pool: FG-04 same-pass evidence carrier and admission consumer. Next Turn 1: change the existing STA build path to return boundary plus ImmediateReadSemanticEvidence from one pass; retain it with raw source pins and MemoryId in a closed proof; verify all four exact SourceEffects spans/operations through that same compilation's SemanticModel; pass proof into the actual SemanticBirAdmission reader call. Do not reconstruct a second projection or claim success until the real call consumes the proof. Runtime/build/tests remain NotRun.

FG-04 operand SemanticModel review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. `StepMemoryBirProjection` re-resolves the two operand read origins with `SemanticModel.GetOperation`, checks source path/span against the read nodes, compares their SHA with the pinned file, checks bounds against Roslyn UTF-16 text, and compares each `_bytes` field symbol with `ImmediateReadSemanticEvidence.BackingField`. This remains partial: opcode fetch and STA store symbols/receiver-to-MemoryId are not checked in the reader, and no closed proof reaches `SemanticBirAdmission`; the legacy path remains fail-closed and positive admission is absent. `immediateBoundary` is a ReadAddress projection, so it cannot be compared byte-for-byte with the full STA boundary. Next dependency is same-pass `BuildStaWithEvidence` from owner 01.

Next open pool: FG-04 fetch/store proof and admission handoff. Next Turn 1 prompt: consume owner 01's one-pass `BuildStaWithEvidence`; bind fetch and store through the same compilation's SemanticModel to the Memory indexer accessor, receiver and backing field; tie receiver to `CoreIdentityAdmission.MemoryId`; carry the closed proof and validated source snapshot into the actual admission reader call. Keep unproved entry points fail-closed. Source-only evidence; build, runtime and acceptance remain NotRun.

FG-04 same-pass evidence integration review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. `BuildIdentityBoundStepMemoryContext` now calls `BuildStaWithEvidence` for the boundary/evidence tuple; the separate second `ImmediateReadProjection.BuildWithEvidence` call and its comparison against a separately rebuilt ReadAddress boundary are gone. The existing two operand-origin checks remain: they compare origin path/span/SHA against the two evidence reads and resolve each through the compilation's SemanticModel as an array read of the evidence `_bytes` field. However, the returned evidence and `SourceFilePins()` snapshot are not stored in `IdentityBoundStepMemoryContext`; that record still contains only boundary, projection, identity and Step symbol/digest strings. Fetch/store origins and a reader-side common receiver/backing-to-MemoryId proof are not checked. `SemanticBirAdmission` still calls the no-proof `ReadSemanticStepMemory` overload, which ends in `FG04-SOURCE-SEMANTICS`; no positive admission path is established. Build, runtime, tests and qualification remain NotRun.

Next open pool: FG-04 closed proof carrier and real admission consumer (owner 04, with owner 01's same-pass evidence producer). Preserve `ImmediateReadSemanticEvidence` and the validated source pins in the closed context; bind fetch and store origins through that evidence's same compilation SemanticModel, verify the same Memory receiver/backing and `CoreIdentityAdmission.MemoryId`, then pass the proof to the actual `SemanticBirAdmission` reader call. Keep unproved overloads fail-closed; do not claim positive admission until this call consumes the proof.

FG-04 context carry review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. `IdentityBoundStepMemoryContext` carries `ImmediateReadSemanticEvidence` and the immutable `SourceFilePins()` snapshot from `BuildStaWithEvidence`. It is still an internal record with a constructible constructor, not a closed proof. The semantic reader does not consume these fields; fetch/store and common receiver are not bound to `MemoryId` through SemanticModel. Admission still refuses with `FG04-SOURCE-SEMANTICS`; no positive admission or integration is established. Build, runtime and acceptance remain NotRun.

Next open pool: FG-04 closed proof and admission consumer, owner 04. Add a private-construction proof issued only by the same context builder; add a reader overload that consumes it, resolves fetch/store and both reads in the same compilation, binds them to one Memory/indexer/backing/MemoryId, and pass that proof through the actual admission call. Source: `src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs`, `SemanticBirAdmission.cs`, and `PinnedSta.cs`.

FG-04 span-coordinate review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. `StepMemoryBirProjection` now checks SourceEffect offsets against the matching `SyntaxTree` text length (Roslyn UTF-16 coordinates), while checking raw source SHA and strict UTF-8 decode/text equality separately. This fixes comparing character offsets directly with UTF-8 byte length. Proof construction remains open, fetch/store/common receiver are not bound to `MemoryId` through SemanticModel, and positive admission is absent; the reader still fails closed. Build, runtime and acceptance remain NotRun. Next pool: FG-04 owner 04 closes proof construction, binds fetch/store and both reads to one receiver/backing/MemoryId with SemanticModel, and consumes the proof in `SemanticBirAdmission` (`BuildIdentityBoundStepMemoryContext`, `ReadSemanticStepMemory`, `AdmitSemanticBirCore`).

FG-04 fetch/store shape review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. The proof-bearing overload checks exact SourceEffect spans and uses SemanticModel to require fetch property-read and store assignment shapes, refusing absent/ambiguous spans or unsupported shapes. It does not yet compare indexer/accessors/receiver to a closed backing/MemoryId proof; the context remains freely constructible and the legacy reader refusal remains, so positive admission is not established. The current search requires a unique node at the exact span; no nested-node fallback is accepted. Next pool: FG-04 owner 04 closes proof construction, binds property/getter/setter/Memory parameter and receiver to evidence.MemoryId/backing via SymbolEqualityComparer.Default, then wires a successful reader result through Step admission. Build/runtime/tests remain NotRun.

FG-04 identity/indexer review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. Reader checks context `MemoryId` against immediate evidence and requires fetch/store to use the same indexer property with getter/setter whose containing type matches the backing field type. This does not prove ProcessOp→STA Memory argument flow; context construction remains open, and the proof overload still delegates to the legacy fail-closed reader. Positive admission is unavailable. Next pool: owner 04 closes context construction, resolves the exact STA invocation and proves its Memory argument matches the fetch/store/read receiver evidence, then passes that proof through actual admission. Build/runtime/acceptance remain NotRun.

FG-04 call-edge review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. For opcode `0x32`, the builder requires exactly one unguarded constant arm invoking the selected STA method; its first argument must reference the same Memory parameter as the ProcessOp fetch receiver and map to STA parameter zero, and the STA store must use that parameter. Mismatch throws `FG04-PROOF-CALL`. Context/evidence remains constructible and the reader still refuses positive admission. BuildConfirmed, Integrated, runtime and acceptance remain NotRun. Next pool: FG-04 owner 04 closes proof construction and carries the checked call edge through the proof-bearing reader to actual admission.

FG-04 producer call-edge review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. `BuildIdentityBoundStepMemoryContext` consumes `ProcessOpSourceBinding.BindEvidence` and checks the same Compilation, ProcessOp/STA symbols, Memory parameters, invocation tree/span, and source path/SHA against the pinned source snapshot; mismatch throws `FG04-PROOF-CALL`. This validation runs during context construction, but the context remains constructible and no sealed producer-owned proof is consumed by the semantic reader or admission. No positive BIR/admission, execution or RTL is established. BuildConfirmed, Integrated, runtime and qualification remain NotRun. Next pool: FG-04 owner 04 creates a sealed proof from this producer evidence, then connects it to the reader and admission.

FG-04 raw call-source review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. The consumer hashes the pinned raw bytes with SHA-256, strict-decodes UTF-8 and compares decoded text to the unique Compilation tree, then checks the call span in UTF-16 text coordinates; mismatches retain `FG04-PROOF-CALL`. The producer evidence still reports `RawSourceVerified == false`; consumer validation does not turn it into producer-owned source-bound evidence. Context remains constructible and the semantic reader/admission consumes no sealed proof. Positive admission/BIR is not claimed. Source/build/runtime/acceptance remain NotRun.

FG-04 operand read origin review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. Each of the two ordered `ImmediateEvidence.Reads` must match its projection origin tree and span; SemanticModel must resolve it as an array read of the expected `_bytes` field. Mismatch refuses as `FG04-SOURCE-READ`. Accepted remains unavailable: context is an internal constructible record, exact ProcessOp call-edge evidence is not stored for fetch/store receiver proof, and the overload still delegates to the legacy reader that returns `FG04-SOURCE-SEMANTICS`. No positive BIR/admission/execution; build/runtime/acceptance remain NotRun.

FG-04 call-edge retention review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. Context now retains the exact `ProcessOpCallEdgeEvidence`; the reader checks compilation identity and fetch/store receiver parameters against its ProcessOp and STA Memory parameters, refusing mismatches as `FG04-PROOF-CALL`. Context remains a constructible record, so proof issuance is not sealed. Reader/admission remains fail-closed; no Accepted BIR or runtime/RTL result is established. Build/runtime/acceptance remain NotRun.

FG-04 private path review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. `IdentityBoundStepMemoryContext`, its builder and the context-reader overload are private nested/member paths; call sites were searched. The context remains a positional record rather than a privately constructed validated class. Common BIR/projection gates still reach fail-closed refusal, so `Accepted` is not established. Source-only review; build/test/runtime/qualification remain NotRun.

FG-04 proof-path recheck · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. No production files changed in the reviewed turn. Context remains a private positional record; the legacy reader still returns `FG04-SOURCE-SEMANTICS`, with no sealed proof or positive admission. Next implementation: add a private nested proof created only after all checks, capture exact context/evidence references, then run the common BIR/projection/SSA validator through that proof path. Build/runtime/acceptance remain NotRun.

FG-04 context seal recheck · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. This turn made no production changes. `IdentityBoundStepMemoryContext` remains an internal positional record, call-edge evidence remains local to the builder, and the source/semantic overload still ends in `FG04-SOURCE-SEMANTICS`. No positive BIR/admission is established. Source/build/runtime remain NotRun. Next task: move context to a privately constructed nested type of `BoundedRoslynHardwareFrontend`, retain exact call evidence, validate fetch/store receivers against mapped Memory parameters, and let only the fully validated context path pass shared reader gates without falling through to the legacy source-semantics refusal.

FG-04 exact invocation review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. The consumer selects one `InvocationExpressionSyntax` at the recorded span and checks via SemanticModel that it targets the selected STA and forwards the fetched Memory parameter to STA parameter zero; failures return `FG04-PROOF-CALL`. This remains a source check only: context is constructible, no opaque proof reaches admission, and `RawSourceVerified` is unchanged. No positive BIR/admission, execution or RTL is established. Build/runtime/acceptance remain NotRun.

FG-04 validated-context reader recheck · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. The current working diff changes `StepMemoryBirProjection.cs` and `SemanticBirAdmission.cs`: `IdentityBoundStepMemoryContext` is a private nested positional record carrying immediate evidence, source pins and call-edge evidence; the Step admission path passes it into `AdmitSemanticBirCore`. The context reader checks the four source spans/pins and UTF-8/tree text, checks the two ordered `_bytes` reads, and checks fetch/store operation shapes and their Memory parameters against call-edge evidence. It then delegates to the legacy `ReadSemanticStepMemory(success, boundary, projection, pins, token)` overload. That overload's common BIR/projection/image/effect-order/memory-version/SSA checks still end with `FG04-SOURCE-SEMANTICS`; therefore no closed proof reaches the common checks and `Accepted` remains unavailable. No `StepMemorySourceSemanticProof` exists in these files. Build, runtime and acceptance are NotRun.

Next open pool: FG-04 private proof and validated success path (owner 04). After all four source/effect checks succeed, create a private proof that captures the exact context, call evidence, compilation and ordered effect snapshot; refactor the common reader checks so only that proof-bearing path can complete successfully, while the legacy no-proof overload remains fail-closed. Do not mark Integrated or claim runtime/RTL evidence.

FG-04 proof-path source review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / Build NotRun. The current working diff now defines private nested `StepMemorySourceSemanticProof` with a private constructor and `Matches` checks for the exact context reference, call-evidence reference, compilation reference and ordered effect snapshot. The context reader creates it only after its four source/effect checks, read-origin checks, and fetch/store operation/receiver checks. The ProcessOp reader requires that proof to enter the common boundary/projection/image/source-provenance/SSA checks; the no-proof path supplies null and remains fail-closed. The common validator contains an `Accepted` return after `Matches`, and the ProcessOp wrapper performs the address-mapping join before returning it. This establishes a conditional source-level success branch, not that any real BIR input has passed. The proof constructor is invoked from the containing frontend method; because this workspace has no fresh compilation evidence for that access arrangement, compile reachability remains unverified. No runtime, RTL or qualification evidence; those statuses remain NotRun.

Next open pool: FG-04 compile and validate the proof-bearing reader path (owner 04). Resolve/verify proof issuance access from the nested type, then obtain one actual matching canonical BIR/effect-map input through the existing caller and record the precise result. Keep runtime/RTL/qualification separate from source-level admission.

FG-04 proof-access re-review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / Build NotRun. The latest source declares `StepMemorySourceSemanticProof` as a private nested class; its constructor, properties and `Matches` are internal members, so callers outside `BoundedRoslynHardwareFrontend` cannot name or construct the proof type. The context reader creates the proof after validating all four projection source effects, raw SHA/UTF-8/tree text and UTF-16 spans, the two ordered backing reads, and fetch/store operation/receiver checks. The ProcessOp wrapper's legacy overload supplies null context/proof and remains fail-closed. With proof, the common validator verifies exact context, call-evidence and Compilation references plus the ordered effect snapshot, then can return `Accepted` after boundary/projection/image/source-provenance/SSA checks; the wrapper also checks the address mapping before returning success. This is a conditional source-level path, not evidence that any actual BIR instance passed through it. Build, runtime, RTL and qualification remain NotRun.

Next open pool: FG-04 verify the proof-bearing path with the permitted Core production build after preflight, then obtain and record one actual matching canonical BIR/effect-map admission result. Keep runtime, RTL and qualification as separate subsequent evidence.

FG-04 source candidate review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / NotRun. The local `PrepareStepSourceCandidate` diff normalizes the three source paths for owner membership and considers at most two matching compilation owners. Zero matches return `MissingOwnerCompilation`, two return `AmbiguousOwnerCompilation`; cancellation propagates, while compilation errors, binding mismatches and binder failures retain their existing exceptions rather than typed refusals. The method resolves Step, ProcessOp and STA and invokes their binders, then returns symbol IDs and the call origin with `CandidateOnly = true`. This flag is a field on an internal constructible record, not an admission gate. No production caller of this method was found in the Roslyn source search. It does not produce BIR, effect-map bytes, runtime state or proof of admission. Build, tests and runtime for this local diff remain NotRun.

Next open pool: FG-04 / Core BIR owner. Define a source-only representation for symbolic memory identity and the ordered fetch, operand reads and store with source origins, or route this candidate into an existing source-only compiler pipeline. Separately bind an actual runtime snapshot when admission is needed. Verify the new result type and caller by an allowed production build before claiming compile readiness.

FG-04 source-only operand evidence review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / NotRun. The local untracked `ImmediateReadSourceEvidence.cs` adds `Bind`, which selects the exact pinned `ReadImmediate(Memory)` and `Memory.ReadAddress(int)` declarations in one supplied Compilation, checks their source-shape and SemanticModel operations, and emits two immutable ordered records (`read-low`, `read-high`) carrying the array-read operation, `_bytes` symbol, path, UTF-16 span and SHA pin. It takes no image and emits no boundary or BIR. `PrepareStepSourceCandidate` separately carries the STA-derived `MemoryId` and backing symbol ID with `CandidateOnly = true`; no caller composes those candidate fields with this read evidence. The binder currently receives only `IReadOnlyDictionary<string,string>` hash pins, so it does not itself verify frozen raw bytes against the exact Compilation SyntaxTree text; `PinnedRoslynCandidateInputs.SourceFilePins()` is available for that check. The helper also does not produce fetch/store effects, and repository source search found no caller. Therefore this is source-level evidence only, not a four-effect candidate, BIR, admission or runtime result. The typed refusal result exists, but `TryBindMethod` currently collapses missing/invalid method-source pins into the generic unsupported-method refusal instead of distinguishing the corresponding enum values. No build, test or runtime check was run.

Next open pool: FG-04 source-effect completion and reader integration (Core owner). Add fetch and store only from exact pinned SemanticModel operations; otherwise return a typed refusal naming the missing operation evidence. Then connect the four ordered effects and two source reads to the real semantic reader using one canonical artifact tuple. Preserve CandidateOnly until that caller reaches the reader. No BIR admission, build, tests or runtime evidence is established by this slice.

FG-04 source composition re-review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / CandidateOnly. `PrepareStepSourceCandidate` now derives the binder digest map from its single `SourceFilePins()` result, checks every Compilation tree against snapshot SHA and strict UTF-8/BOM-decoded text, and stores the ordered low/high evidence alongside the STA `MemoryId` and backing symbol. The helper still emits only two operand reads. No pinned fetch/store SemanticModel evidence or production caller connects the result to semantic admission. `ImmediateReadSourceEvidence` preserves a typed read refusal through `StepSourceCandidateResult`, though method-pin failures are classified as missing/invalid before the generic unsupported-form result. Build, admission and runtime remain NotRun.

FG-03/04 prepared Step public entry · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / Partial / NotRun

`BoundedRoslynHardwareFrontend.TryEvaluateAdmittedStep` now passes the caller's AttemptId and PC/A/image plus source bindings to `AdmitStepStage`. Its prepared path builds one identity-bound context, exports `MemoryBoundaryCheckpointCodec` canonical boundary bytes and a draft effect map, and calls `AdmitSemanticBirCore`; on accepted admission it returns that same stage's retirement without a second interpreter call. The API refuses pending interrupt delivery, halt, nonzero interrupt-enable delay, invalid image length, empty AttemptId and admission refusal; retirement remains null on refusal. This is static call-chain evidence only. “BIR bytes” here means the canonical memory-boundary checkpoint encoding, not general BIR acceptance. No observed invocation or output, build confirmation, coherent live CPU snapshot, external HB/Studio integration, runtime or RTL evidence exists. No Integrated claim.

FG-03/04 prepared Step build evidence · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · BuildConfirmed for Frontend.Roslyn compile only. Command: `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore`; exit 0, 0 errors, 2749 warnings. Preflight reported SDK 11.0.101, net11.0, RID unset, assets present for 9 transitive production project nodes, and no WinUI/test project graph edge. Build covered the listed working-tree sources and `BankedRamDesignCodecV2.cs`. File SHA-256: `ProcessOpSourceBinding.cs` CC7C90E9151E35203CA0388F53BD161A446EC25E97BB0185C5F0F476A08A76E1; `StepMemoryBirProjection.cs` 0E0DD874B4CB491264B913F951322879AC93A47961682ADD02856BD4AFF502EE; `ImmediateReadSourceEvidence.cs` B6737902278EB484A483EDFBC3C98E657B28B171EA7B9C6E05636998FD759EAF; `StepSourceBinding.cs` 0DF375314C4BAAFCE0045933341B7126CDBE8C73D5C8B22CF0C86441334CCCAA; `PinnedStep.cs` 85208674763B9CE37C426C7E660B3F0EB9BCF20D4E9A3D2C87FCDC2D75FC3A4B; `SemanticBirAdmission.cs` 632918974249F2BF19193F920F82038E402D05B3E094A34CF440422497252E4E; `BankedRamDesignCodecV2.cs` 25371E4BBE4266D1AF41076684E441C2EF62A7D2596A15D35234B2DBDEA28DD5. This confirms compilation only. No admission invocation/output, live CPU snapshot, runtime, RTL or qualification evidence; codec safety remains Partial and no Integrated status is claimed.

FG-03 admitted-attempt envelope review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / BuildNotConfirmedForCurrentPinnedStep. `PinnedStep.cs` adds `AdmittedStepAttemptResult` and `EvaluateAdmittedStepAttempt`. Empty AttemptId is rejected by `AdmitStepStage` as `FG04-ADMISSION-ATTEMPT`; an accepted stage is additionally checked for exact AttemptId equality before the result is returned. Admission refusal returns a result with null retirement and the admission refusal code/reason. On success, retirement plus canonical BIR, source and image SHA pins are copied directly from the same internal `AdmittedStepStage`; no second retirement evaluation is called, and existing `TryEvaluateStep` / `TryEvaluateAdmittedStep` signatures remain unchanged. Cancellation propagates as `OperationCanceledException` (including the post-admission check), so no envelope or retirement is returned on that path. These pins describe the compiler-prepared admission stage and caller-provided image, not Host custody, approved Target/Memory profile, or a coherent live CPU snapshot. The earlier BuildConfirmed record above names an older `PinnedStep.cs` SHA and therefore does not confirm compilation of this envelope change. No new build or runtime check was performed; admission invocation, Host custody, target profile, runtime, RTL and qualification remain NotRun. Next open pool: obtain a real same-attempt caller invocation and current-tree build evidence, then separately supply Host/Target profile inputs before external integration.
FG-03 artifact contract correction · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / BuildNotConfirmedForCurrentDirtySources. `AdmittedStepStage.Artifacts` is now get-only and constructor-required; both `IssuePrepared` and `Issue` pass the bundle from the same successful `AcceptedCore`. Its first bytes are the `MemoryBoundaryCheckpointCodec` checkpoint, with matching `MemoryBoundaryCheckpointSha256`; source, effect-map and input-image bytes are also immutable arrays. The stage exposes `BoundaryCheckpointSha256`; legacy `CanonicalBirSha256` remains as an alias for compatibility, so callers should use the explicitly named checkpoint property and must not interpret it as general BIR. Public `AdmittedStepAttemptResult` likewise retains its legacy positional property and adds `BoundaryCheckpointSha256` as an alias. No current dirty-source build evidence exists. Source review only; runtime, bridge/Host custody, target profile and qualification remain NotRun. Next pool: bridge consumer must preserve the checkpoint-specific name and exact same-attempt bundle; independently resolve whether the consumer requires original accumulator, since this result does not include it.
FG-03 input PC/A envelope review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / BuildNotConfirmedForCurrentDirtySources. `AdmittedStepAttemptResult.InputProgramCounter` and `InputAccumulator` are populated only on the accepted return, from the same `AdmittedStepStage` whose AttemptId, retirement and artifact bundle are returned. Both `IssuePrepared` and `Issue` construct that stage from their caller-supplied PC/A arguments. Refusal returns null for these nullable inputs and no artifact bundle; cancellation propagates before a result is returned. The additions preserve the existing positional constructor and old entrypoint signatures. This does not establish a live CPU snapshot or oracle invocation. Next pool: the oracle bridge must call its comparator with this same-attempt bundle and original input PC/A; runtime/bridge acceptance remains NotRun.
FG-03 oracle comparator caller review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / BuildNotRunForCurrentPinnedStep. `EvaluateAdmittedStepAndCompare` invokes `EvaluateAdmittedStepAttempt` once and passes that exact result to `AdmittedStepOracleBridge.Compare`; refusal returns no comparison, while cancellation propagates. The bridge validates the same-attempt bundle and original input PC/A, then calls `PinnedStaObservationComparer.RequirePinnedMatch`, which obtains expected STA output through `PinnedStaOracle.Evaluate` and compares it with the admitted retirement observation. This is a source-level path only; no actual caller invocation or runtime snapshot is established. The prior Release `--no-restore` build predates the latest `PinnedStep.cs` change, so the current method is BuildNotRun. Next pool: allowed current-tree Release build, then an actual supported caller invocation with acquired same-attempt inputs.
FG-03 legacy checkpoint digest naming review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / BuildNotRunForCurrentPinnedStep. `AdmittedStepAttemptResult.CanonicalBirSha256` is marked obsolete and documented as the legacy name for the memory-boundary checkpoint digest; callers should use `BoundaryCheckpointSha256`, backed by the bundle's exact checkpoint bytes/hash. The current bridge still reads the obsolete alias, so its follow-up should switch to the explicit property before build evidence is recorded. The comparator caller remains source-reviewed only; current production source is BuildNotRun. Next pool: update bridge consumption to `BoundaryCheckpointSha256`, then perform allowed Release build.

FG-04 origin-subset matcher and typed refusal review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · BuildConfirmed for the exact current compiled sources listed below; admission/runtime remain NotRun. `ReadSemanticStepMemoryCore` filters source pins to paths used by the four projection effects. Each effect must match its path and SHA; the matcher refuses missing/duplicate paths and verifies SHA-256 over frozen bytes, strict UTF-8 (including the established leading-BOM rule), and a unique role-compatible syntax span. The proof-bearing route also checks the exact Compilation tree/text, UTF-16 span, ordered read evidence, fetch/store receiver operations and the same context/evidence references. Missing or mismatched inputs refuse before `Accepted`; stage and retirement are not published on refusal. Build preflight found 9 referenced production projects with `net11.0` assets, SDK 11.0.101, host RID `win-x64` (no explicit build RID), and no test or WinUI reference in the graph. Exact command `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore` exited 0 with 2451 warnings and 0 errors. Stable before/after SHA-256: `SemanticBirAdmission.cs` `E8D40C3188C125EC9F2DB79628F1D8BFBBA139C6E0EC4D85ABDB116E6B698A1B`; `PinnedProcessOp.cs` `7F058D6534427CA768025B1861E3A8A9B6EF2B0EB98DB81BDB862994DD9453BA`. The admission consumer maps known producer refusal codes to stable codes, keeps unknown/unspecified refusals generic and sanitized, and preserves cancellation. A local prepared-stage sample previously passed with canonical SHA `d94d15592ef76f456d93837c6146c0c0ba71fe563362fb2f053b4f1955e96511` and four effects; that is not evidence that the current external production caller supplied a matching artifact tuple. The focused `BackingMismatch` behavior, live caller, coherent CPU/image snapshot, Host custody, positive production invocation, full STA runtime result, RTL and qualification remain NotRun.

Next open pool: external production caller and snapshot owner. Supply one coherent CPU/image snapshot and the same `AttemptId` to the prepared admission entrypoint, then record one actual positive semantic-reader result; keep Host custody, runtime and RTL evidence separate.
FG-03 caller snapshot boundary review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / Runtime NotRun. `EvaluateAdmittedStepAttempt` accepts caller-provided PC, accumulator, interrupt/halt/delay flags and 65536-byte image, then binds the resulting retirement and artifact bundle to one AttemptId. `InspectCpuRuntimeSnapshotCapability` explicitly returns `FG03-SNAPSHOT-UNAVAILABLE`; those arguments therefore do not prove a coherent live CPU/memory snapshot or Host custody. Owner: emulator runtime/Host. Missing input: atomic PC/A/interrupt-state plus full memory-image snapshot bound to the same AttemptId. Nearest verifiable result: one actual admission and retirement from that snapshot, or an explicit fail-closed refusal. Host custody and qualification remain NotRun. Next pool: coherent snapshot provider and same-AttemptId caller, then admitted retirement.
FG-04 source evidence correction · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · BuildConfirmed / behavior NotRun. The exact source SHA `B4D73D84EA6A9B1AAD417EE447182021611027726B17F2E9EC95E2261F9B2725` was present before and after the allowed Frontend.Roslyn Release build, so this untracked file compiled in the graph. Preflight: 9 referenced production projects with net11.0 assets, SDK 11.0.101, RID unset, no WinUI edge. Command `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` exited 0 with 1110 warnings and 0 errors. The code returns typed `BackingMismatch` for non-single declaring syntax references; no focused scenario exists, so that behavior remains NotRun. Semantic admission, runtime, oracle, Host custody and qualification remain NotRun. The earlier interrupted build attempt was not evidence. Next pool: test owner adds/runs a multiple-syntax-reference `BackingMismatch` scenario; Host supplies an atomic same-AttemptId CPU/memory/image snapshot.
FG-03 stage input binding review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / BuildNotRunForCurrentPinnedStep. `EvaluateAdmittedStepAttempt` checks stage AttemptId and PC/A against its caller arguments before returning retirement, bundle and input fields. `TryEvaluateAdmittedStep` also checks AttemptId/PC/A before assigning its retirement out parameter. Mismatch returns bounded refusal with no retirement publication. These compare stage values with the same caller inputs used to create the stage; they do not prove a coherent live CPU snapshot. `InspectCpuRuntimeSnapshotCapability` remains `FG03-SNAPSHOT-UNAVAILABLE`. Required input owner is emulator runtime/Host: atomic PC/A/interrupt state and 64KiB image tied to this AttemptId. No current-source build or runtime evidence. Next pool: provide that snapshot and a production caller that invokes admission with its exact AttemptId, then record one actual retirement or fail-closed refusal.
FG-03 stable image copy review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / BuildNotRun. At `PinnedStep.cs` SHA-256 `344E00B2E8D6AD9240DAF4E85883138FB35F50E3F1FD7B463DB8ACC1A2C87976`, both `EvaluateAdmittedStepAttempt` and `TryEvaluateAdmittedStep` validate 65536-byte length, copy the caller image once to a private byte array, check cancellation, and pass that array to `AdmitStepStage`. This binds later admission reads to the copied sequence; copying is not atomic against a concurrent writer and does not establish Host custody or coherent CPU snapshot. This source hash is distinct from the earlier BuildConfirmed hash; no build is claimed for this change. Runtime remains NotRun. Next pool: Host/runtime atomic PC/A/interrupt plus image snapshot bound to the same AttemptId.
FG-04 null pin review · Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609` · SourceReviewed / BuildConfirmed for compilation. `SemanticBirAdmission.cs` SHA-256 `A54724074F62EE13FFD1736FBCE691C371818C2A5CBC0A4CE76C72AB6805A490` now checks nullable digest values and SourceText before dereferencing. Malformed pins return `FG04-ADMISSION-PIN`. Positive admission gates are unchanged. Core Frontend.Roslyn Release --no-restore compiled this hash (SDK 11.0.101, 9 production projects/assets, net11.0, RID unset, no WinUI/tests, 2451 warnings/0 errors). Hash and HEAD stable before/after. Runtime, acceptance, live CPU/image custody and qualification remain NotRun.
FG-03 explicit oracle expectation caller review · SourceReviewed / BuildNotRun / Runtime NotRun. `PinnedStep.cs` SHA `94F994904CFCBE04D5F7C6C2F467FAE1BDBEA5892863582028A51F4439FA13EE` calls `EvaluateAdmittedStepAttempt` once and passes the supplied `PinnedStaOracleResult` and that attempt to `Compare` only after successful retirement. Bridge SHA `D8F6CBE13D00A5563AAC38C0745D8A737D64F04E04A56C6A78AE0FC034B617C5` checks expected AttemptId against the attempt and refuses missing pins. Admission binds the caller AttemptId to the stage. Caller provenance, Host custody and coherent snapshot remain unverified. Next pool: acquire independently held same-attempt expectation and atomic CPU/image snapshot for an actual invocation.

FG-03/04 explicit artifact entry · SourceReviewed / BuildNotRun. Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`, PinnedStep SHA-256 `D3A66ABC559E1DC0BBDAEDD610C127EE16BBBDD1401A3D6C516C9396675FFF64`. Public EvaluateAdmittedStepAttempt forwards caller bytes and public StepMemorySemanticReaderPins with the same AttemptId to the proof-bearing overload, using a private image copy. Guards and stage identity/PC/A checks precede publication, with cancellation checked before return. Caller provenance and coherent Host snapshot remain unverified. Runtime and qualification NotRun. Next: actual Host caller with independently held artifact pins and coherent snapshot.

FG-03/04 explicit artifact overload · BuildConfirmed for compilation only. Core HEAD 7fc648c02ea5a2734fab697ee6d76716825d6609. Frontend.Roslyn Release --no-restore exit 0, 0 errors, 1120 warnings. SDK 11.0.101, net11.0, RID unset, 9 production assets with no WinUI/test project in the assets graph. Before/after SHA-256 matched: PinnedStep D3A66ABC559E1DC0BBDAEDD610C127EE16BBBDD1401A3D6C516C9396675FFF64, SemanticBirAdmission A54724074F62EE13FFD1736FBCE691C371818C2A5CBC0A4CE76C72AB6805A490, StepMemoryBirProjection E427806FA59CC6B3F966209FA981D476BE2F4E7FBDF066C6576AFEA8D869FEA5, AdmittedStepOracleBridge D8F6CBE13D00A5563AAC38C0745D8A737D64F04E04A56C6A78AE0FC034B617C5. Other sources were not individually hashed. Runtime and qualification NotRun. Next: Host caller with independent artifact tuple and coherent snapshot.
F00 reader adapter review · Core HEAD 7fc648c02ea5a2734fab697ee6d76716825d6609 · SourceReviewed / BuildNotRun. AdmittedStepArtifactReader.cs SHA-256 78F538B3039C90962AAB158FB30C32073649A66D7CB657E8C578E0DA28C00CFC forwards the supplied tuple and AttemptId to the existing public Core overload, but repository search found no caller. It checks empty bytes and image extent, while semantic digest/pin validation remains delegated to Core. No CLI/Host invocation or custody is established.
F00 follow-up · Core HEAD 7fc648c02ea5a2734fab697ee6d76716825d6609. The unused local adapter was removed. The public explicit-artifact overload remains, and no CLI/Host caller was found. Reader integration remains Blocked pending agreed transport and Host independently held pins/context for the same AttemptId.

FG-02/03 fetch-only NOP semantic admission review · Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609` · SourceReviewed / BuildConfirmed for compilation. `PinnedStep.cs` SHA-256 `1714FF38F05CF4C9F33400EEB7AC8ABC6AB9FFC1F289221597732FA10916849D`. `NopStepReaderResultV1` now exposes `FetchOnlyAdmission`, created only from a populated `NopFetchOnlyBirV1`. `TryAdmitNopFetchOnly` preserves AttemptId, BIR payload, operation identity and capability signature, and returns `FG03-NOP-ADMISSION` when the result is unavailable. STA scheduling and HWIR materialization report `FG03-NOP-EFFECTFUL-CAPABILITY`. The production build evidence for this change is 0 errors and 1135 warnings with SDK 11.0.101. No retirement or runtime evidence exists. Next pool is wiring this semantic admission into an existing production consumer without inventing a scheduler or F00 contract.

FG-03 Step pipeline review · SourceReviewed / BuildConfirmed for compilation only. Core HEAD `a38c60859274edb8cab643281dfc66c01ece01dc`, PinnedStep SHA-256 `EE7B969B7312FC0B9A57F5B0F56076417EE800DB2741E89FC6D0080B26620E7B`. `TryReadAndAdmitNopFetchOnly` is an additive frontend entrypoint that calls `ReadNopStepV1` and then `TryAdmitNopFetchOnly`, preserving AttemptId, source pins, canonical payload and capability signature. The allowed Frontend.Roslyn Release `--no-restore` build completed with 0 errors and 1135 warnings under SDK 11.0.101. `CanScheduleSta=false` and `CanMaterializeHwir=false` keep scheduler, HWIR, timing and retirement unavailable. No runtime caller or execution AttemptId was observed. Runtime and qualification remain NotRun. Next: approved Core caller or explicit host input for one execution attempt.

FG-03/04 NOP caller search · SourceReviewed / BuildConfirmed for the existing frontend seam. Production search found no caller for `TryReadAndAdmitNopFetchOnly` or `NopStepReaderRequestV1` in Core, Frontend or CLI. Existing CLI paths use `HardwareSourceRequest` and do not provide NOP source pins, canonical bytes and one AttemptId. The entrypoint preserves typed refusal and keeps STA, HWIR and retirement unavailable. Runtime remains NotRun. Next owner is Core/CLI and the missing input is an approved caller carrying those pins and AttemptId.

FG-03/04 NOP facade review · SourceReviewed. Existing Core and CLI APIs expose `HardwareSourceRequest` and do not carry `NopStepReaderRequestV1` fields for source pins, canonical bytes and AttemptId. No additive facade was introduced. `TryReadAndAdmitNopFetchOnly` remains the bounded frontend seam with typed refusal and unavailable STA/HWIR/retirement capabilities. Runtime remains NotRun. Next owner is Core/CLI with an approved caller contract.

FG-03/04 ReaderReady caller audit · SourceReviewed. `TryCreateNopReaderReadyFacadeV1` requires one Compilation, approved OwnerId, CustodyId, source pins, canonical bytes and one AttemptId. No Core, Frontend or CLI production caller supplies these inputs. The facade retains `CanScheduleSta=false` and `CanMaterializeHwir=false`. Runtime, retirement and Host custody remain NotRun. Next owner is Core/CLI with the approved caller and custody evidence.

FG-03/04 ReaderReady facade re-audit · SourceReviewed. `PinnedStep.cs` remains the only production file containing `NopReaderReadyFacadeV1` creation. No Core, Frontend or CLI caller supplies approved OwnerId, CustodyId, one Compilation and the same AttemptId. Typed refusals and `CanScheduleSta=false` / `CanMaterializeHwir=false` remain intact. Runtime, retirement and Host custody remain NotRun. Next owner is Core/CLI with the approved caller inputs.
FG-03/04 STA retirement recheck · Core HEAD `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2` · editor Turn 2 · SourceReviewed. The current diff centralizes STA retirement checks in `ValidateStaRetirement`, called by both `TryEvaluateStep` and proof-bearing `AdmitSemanticBirCore`. It checks the three ordered reads (opcode, low address, high address), STA opcode `0x32`, PC+3, 13 T-states, accumulator write to the address formed from the low/high reads, and equality of the resulting image to the expected single write. Admission maps mismatch to `FG04-ADMISSION-RETIREMENT` before publishing `AcceptedCore`; cancellation propagates. The source-digest equality check is now inside `AdmitSemanticBirCore` when an identity-bound context is supplied. Legacy no-context admission does not gain that Step-source pin check. No source path here proves a caller invocation or runtime retirement.

Current full-file SHA-256 values are `SemanticBirAdmission.cs` `17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23` and `PinnedStep.cs` `432AFE5C68826DA54BCFF669430694B1B33D44D321EFF5D336919858F128F422`. The PinnedStep hash covers the full file, including pre-existing NOP changes outside this review's retirement slice. Build, tests, production invocation, runtime, Host custody and qualification remain NotRun.

FG-03 C2 NOP ReaderReady source rebind review · editor Codex C2 · Core HEAD `30a0e658f172c23c8c2017a2dd99a4161f1970b5` · Actual8080 source repository HEAD `55ca667c7471c46ce039b0616ba4e1605466f904` · SourceReviewed. Scoped source files are only `samples/Actual8080/source/emu8080.Core/Cpu.cs` (SHA-256 `891C432F8DEF150A8F214EE3B6727A3D1E5D10DE4BCAC0F249E6D6A6CADC6F19`), `Ops.cs` (`41D058F33C3367954E29E220E9BEBBAEB85D3546E449A8350C5AB68E17693997`) and `Registers.cs` (`72733CF51B25ABBA2A22E220BDF12FCF018FCAFC8A8B2E1D79571A3157B901D6`). The source path is under Studio samples; no other Studio source was inspected.

`StepSourceBinding.BindProcessEdge` now returns the bound `Registers.ProgramCounter` field while preserving its prior overload. It still checks the exact bounded `Cpu.Step` shape and that Step returns the unchanged `ProcessOp(memory, Registers.ProgramCounter)` result. The NOP reader uses that field to verify `Ops.NOP` increments the same PC field through the same Registers property on its forwarded CPU parameter, in the same pinned Compilation. It also checks the two-statement NOP body and constant return value 4. In the Actual8080 source, `Cpu.Step` has the interrupt and halt guards, the single ProcessOp local and return; `Ops.NOP` increments `cpu.Registers.ProgramCounter` and returns 4.

`TryReadAndCreateNopReaderReadyV1` now gets the owner Compilation from the private reader and refuses a different caller Compilation. The public facade creation path re-runs the pinned reader and compares the supplied admission, including canonical bytes by content, with the verified result before returning the facade. The input image must have 65536 pinned bytes and opcode 0 at the requested PC. This is a source-bound fetch-only candidate; capabilities remain unavailable and caller input does not establish a coherent live CPU snapshot, Host custody, runtime or qualification.

Current production file SHA-256: `PinnedStep.cs` `FD70D58446C4A4670CF58D9F3FC7B463EC061CD7101156CBA482A59C203FCA65`; `StepSourceBinding.cs` `F9E2CD357D84BDC567EEBF2FF6051907884046A16B78EEAB3E2BC0D3E0C0EAC2`. No source-level mismatch was found in the reviewed C2 path. Build reachability and behavior are unverified. No build, restore or tests ran; runtime and Host custody remain NotRun.

## C3

Редактор Codex Core · 30a0e658 · FG-03 · SourceReviewed. В behavioral preflight, линейном builder и CFG отдельные обновления инициализированных целочисленных локальных переменных используют текущую SSA-версию. Новое значение доступно последующим операциям блока и существующему слиянию ветвей. Потребление результата инкремента внутри выражения не поддержано. Для `x is >= 0 and < 16` обе границы сравниваются с одним результатом вычисления x. Дерево разрешает только чистые сравнения с константами исходного типа, без вызовов и захвата переменных. Отказ preflight HWR0409 для неподдерживаемого шаблона, HWR0410 для неподдерживаемого инкремента. CFG, phi и эквивалентность исполнения требуют отдельных проверок. См. [матрицу](matrix.md#c3).

## C4

Редактор Codex Core · 9e18755 · FG-03 · SourceReviewed. В behavioral preflight IsConditionalSelector распознаёт скалярные шаблоны в условии тернарного выражения. IsPureShortCircuitBoolean допускает их в && и || только для простого чистого входа. Ограничения глубины и точности типов сохранены. Вычисление правой стороны && и || остаётся в ветвях CFG. Операции внутри самого шаблона используют только сравнения с константами. Для direct эти расширения выключены. В packed CFG добавлены отдельные составные обновления локальной SSA-версии, см. [Ф01](01-identity-calls.md#c4).

## C5

Редактор Codex Core · 9e18755 · FG-03 · SourceReviewed. Внутри подставляемого статического выражения без stateValues нет отдельной ветви CFG. Для проверенных чистых булевых операндов `a && b` представляется как Select(a, b, false), а `a || b` как Select(a, true, b). Оба операнда могут вычисляться только при доказанной безопасности по IsPureShortCircuitBoolean. Вызов, изменяемое поле, деление или присваивание справа этим правилом не разрешены. Корневой CFG сохраняет управление ветвями.

## C9

Редактор Codex Core · 9e18755 · FG-03 · SourceReviewed. В линейном builder и подставляемом методе TryLocalChoice проверяет через TryGetAssignedLocalBranchMerge, что обе ветви присваивают ровно по одному значению одному локальному символу. Обе правые части понижаются относительно прежней таблицы. Только после этого LowerLocalChoice записывает результат Select. Условие вычисляется один раз. В альтернативы не допускаются вызовы, поля, свойства, элементы массива, вложенные записи, деление и остаток. Дополнительно действуют ограничения scalar lowerer. Для helper условие и два присваивания занимают три позиции из 16. Общий CFG и его phi не менялись. [Матрица C9](matrix.md#c9).

## C10

Редактор Codex Core · 9e18755 · FG-03 · SourceReviewed. LowerLocalChoice вычисляет условие один раз и передаёт каждой ветви отдельную копию входных SSA-значений. Последующие операции внутри ветви видят предыдущие записи этой ветви. Пропущенный else или пустая ветвь сохраняют вход. Для каждого изменённого символа нужны значения на обоих выходах. Если переменная впервые определяется внутри if, обе ветви обязаны её определить. После этого для каждого символа строится Select с общим условием.

Предел одного выбора — до 15 обновлений суммарно по двум ветвям. Для helper из бюджета 16 вычитаются условие, все обновления и остальные объявления и операторы. Внутри ветви не поддержаны вложенный if, объявление, вызов, чтение состояния и потенциально аварийные операции. Обычный CFG и direct не изменены. [Матрица C10](matrix.md#c10).

## C11

Редактор Codex Core · 9e18755 · FG-03 · SourceReviewed. PlanChoice строит дерево вложенных условий и обновлений для подстановки статического метода и линейного builder. Корень имеет глубину 1, предел 5 совпадает с MaxDirectIfReturnDepth. Обе ветви и все дочерние условия расходуют один бюджет MaxLocalSteps = 16. В helper из него также вычитаются переменные и остальные обновления. В самостоятельном линейном builder лимит относится к одному дереву.

Вложенное условие может вычисляться при ложной внешней ветви, поэтому для него применён тот же фильтр, что для правой части обновления. Вызовы, чтения состояния и массива, записи, деление и остаток исключены. Обычные проверки типов и операторов продолжают действовать. Внутренний Select формируется до следующего шага родительской ветви. Отсутствие значения на пути приводит к отказу. Обход CFG, direct и формат BIR не менялись. [Матрица C11](matrix.md#c11).

## C12

Редактор Codex Core · 9e18755 · FG-03 · SourceReviewed. В каждой ветви PlanChoice запоминает её собственные объявления. Цель вложенного обновления участвует в слиянии внутри области видимости и не переносится через границу объявившей её ветви. LowerLocalChoice копирует входные объявления и значения для каждого пути. Например, в `if (p) { int t = x; if (q) t++; y = t; }` внутренний Select объединяет t, внешний — только y. На пути p=false нужна входная версия y. Если все записи обоих путей относятся только к временным переменным, выбор остаётся вне профиля. Пределы C11 сохранены, каждая переменная группы учитывается отдельно. [Матрица C12](matrix.md#c12).

## C13

Редактор Codex Core · 9e18755 · FG-03 · SourceReviewed. В линейном builder и подставляемом методе PlanReturn допускает завершающий if с обязательным else. На каждом пути требуется return точного типа либо следующий полный выбор. Разрешены одиночные операторы и обрамляющие их блоки. Каждый узел и лист расходует шаг из 16. Для helper предыдущие объявления и обновления уменьшают тот же бюджет. Глубина условий ограничена пятью уровнями. Проверка Total и ограничения scalar lowerer действуют на условия и возвращаемые выражения, поскольку обе альтернативы могут вычисляться безусловно. LowerReturnChoice проверяет сигнатуру Select и объединяет результаты снизу вверх. CFG, direct и формат BIR не менялись. [Матрица C13](matrix.md#c13).

## C14

Редактор Codex Core · d760d1f · FG-03 · SourceReviewed. Для `if (p) return a; if (q) return b; return c;` PlanGuardSequence строит Select(p, a, Select(q, b, c)). При p и q равных true выбирается a. Это приоритет результата. Физическое пропускание вычислений не гарантируется. На все условия и листья распространяется проверка чистоты C13. Для последнего оператора применён PlanReturn, включая полный завершающий if/else. Неподдерживаемый оператор внутри последовательности отклоняется до выдачи результата.

Предел MaxEarlyReturnGuards равен 4. Каждая проверка с возвратом расходует два шага. Конечный результат и предшествующие операторы helper расходуют тот же бюджет 16. Общая глубина условий ограничена пятью уровнями. Прежние обработчики direct и CFG не менялись. [Матрица C14](matrix.md#c14).

## C15

Редактор Codex Core · d760d1f · FG-03 · SourceReviewed. В `if (p) return x; x++; if (q) return x; return x + 1;` первая альтернатива фиксирует исходную версию, а q и конечный результат используют следующую. PlanGuardSequence сохраняет промежуточные шаги в ReturnTree.OnFalse. LowerReturnChoice сначала связывает условие и результат истинного пути, затем применяет шаги к копии таблиц и строит ложный путь. Это порядок зависимостей BIR. Физическое пропускание вычислений не подтверждено.

Для промежуточного if используется PlanChoice с учётом уже пройденных условий. Инициализаторы, правые части и вложенные условия проходят фильтр безопасности для Select. Пределы 4 ранних выхода, глубина 5 и 16 шагов сохранены. Ограничения C14 для непосредственного return в истинной ветви сохраняются. [Матрица C15](matrix.md#c15).

## C16

Редактор Codex Core · d760d1f · FG-03 · SourceReviewed. Для `if (p) { x++; return x; } return x;` истинный результат использует обновление, ложный — входную версию. В полном if/else обе ветви могут содержать подготовительные шаги и заканчиваться полным выбором или return. В раннем if без else распознаётся блок с последним return. Вложенный ранний выход до конца такого блока пока отклоняется. PlanSteps не пропускает промежуточные операторы. Условия, объявления, обновления и возвращаемые значения делят бюджет 16 шагов. Сохраняются ограничения глубины 5, числа ранних проверок 4 и допустимости безусловного вычисления альтернатив Select. Direct и CFG не менялись. [Матрица C16](matrix.md#c16).

## C17

Редактор Codex Core · a028191 · FG-03 · SourceReviewed. PlanGuardSequence создаёт счётчик ранних проверок один раз. PlanSuffix и PlanReturn передают по ссылке остаток этого лимита и число шагов. Ветви делят оба счётчика, глубина передаётся по значению. Ограничения — четыре ранних if без else, пять уровней условных решений на путь и 16 шагов. В helper предыдущие локальные операции расходуют тот же бюджет шагов.

IsReturnGuard распознаёт и блок, завершающийся if/else с возвратом. Наличие return только направляет блок на проверку. PlanReturn требует результат точного типа на всех путях. При отсутствии возвратов обычный условный выбор остаётся локальным обновлением. Частичный возврат с выходом из блока в общее продолжение пока не поддержан. Внешние схемы, direct и общий CFG не менялись. [Матрица C17](matrix.md#c17).

## C18

Редактор Codex Core · a028191 · FG-03 · SourceReviewed. IsReturnGuard выбирает случай, когда ровно у одной ветви обнаружен завершающий возврат. PlanReturn проверяет полноту возвращающего пути, а PlanStep проверяет каждый оператор другой ветви. PlanSuffix размещает продолжение на соответствующей стороне Select без инверсии исходного условия. На этом пути LowerReturnChoice сначала применяет ContinuingArm, закрывает область ветви, затем применяет AfterBranch и собственный Prefix следующего узла. Отсутствующий else не добавляет шагов. Схема BIR не менялась.

Чистота альтернатив и пределы 4 ранних проверки, глубина 5 и 16 шагов сохранены. Продолжающаяся ветвь допускает локальные объявления и обновления, включая условные. Вложенный выход из неё с несколькими путями к общему продолжению пока не поддержан. Direct и CFG не расширены. [Матрица C18](matrix.md#c18).

## C19

Редактор Codex Core · a028191 · FG-03 · SourceReviewed. В `if (p) { x++; if (q) return x; x += 2; } else { x--; } return x;` внутренний выход фиксирует версию после инкремента. При продолжении выбирается версия после прибавления двух либо после декремента. Общая часть после if понижается один раз. Результат внутреннего выхода выбирается только для p и q. Оба пути Select могут вычисляться, поэтому действуют прежние проверки чистоты.

PlanPartialArm принимает одну внутреннюю проверку без else на каждую сторону с локальными шагами до и после. Нужен хотя бы один вложенный выход и обязательный результат общей части. Внешний выбор и внутренние проверки расходуют общий лимит четырёх проверок, сохраняются 16 шагов и глубина пять. Расширены линейный builder и подстановка scalar helper. Общий CFG и direct не менялись. [Матрица C19](matrix.md#c19).

## C20

Редактор Codex Core · c913997 · FG-03 · SourceReviewed. Для `if (p) { if (q) return x; x++; if (r) return x; x++; } return x;` первый выход получает исходную версию, второй — значение после одного инкремента. При p=true и отсутствии выхода общая часть получает значение после двух инкрементов. При p=false сохраняется вход. Resume оборачивает единый результат общей части в Select от последнего условия к первому. У каждого узла остаётся свой источник Roslyn. Это приоритет результата, физическое пропускание вычислений не подтверждено.

Глубина продолжения учитывает максимум числа последовательных проверок по двум ветвям. Общий бюджет расходуется обеими ветвями. Пределы 16 шагов, 4 проверки с учётом внешнего выбора и глубина 5 сохранены. Внутренние проверки с отдельной продолжающейся ветвью else пока исключены. [Матрица C20](matrix.md#c20).

## C21

Редактор Codex Core · c913997 · FG-03 · SourceReviewed. HasReturnTail требует возврата обеих сторон для полного завершающего if/else. Внутренний if с единственной возвращающей стороной остаётся частичным выходом. PlanPartialArm проверяет результат через PlanReturn и противоположную сторону через PlanContinuingArm. Resume сохраняет условие и исходный порядок операндов Select. Например, в `if (p) { if (q) x++; else return x; if (r) return x; x++; } return x;` при p=true и q=false выбирается исходное значение независимо от r. При q=true следующее условие видит обновление. Общий предел 4 проверки, 16 шагов и глубина 5 сохранены. Произвольные вложенные выходы внутри продолжающейся стороны пока не поддержаны. [Матрица C21](matrix.md#c21).

## C22

Редактор Codex Core · c913997 · FG-03 · SourceReviewed. PlanSuffix использует PlanPartialArm и для единственной продолжающейся ветви. Arm вычисляет результаты внутренних выходов в порядке исходника. VisitBody получает отфильтрованные внешние значения, затем применяет AfterBranch и Prefix. Resume объединяет результат продолжения с внутренними выходами. Полностью возвращающая внешняя сторона не участвует в слиянии локальных переменных. Для двух продолжающихся сторон сохраняется PartialJoin.

Глубина продолжения увеличивается на внешний выбор и число последовательных внутренних проверок. Общие лимиты 4 проверки, глубина 5 и 16 шагов сохранены. Схема BIR и direct не менялись. [Матрица C22](matrix.md#c22).

## C23

Редактор Codex Core · 1933fc38 · SourceReviewed. FG-03. PlanPartialArm рекурсивно разбирает продолжающуюся сторону, включая else if и блоки. Каждый внутренний выбор с возвратом требует ровно одну полностью возвращающую сторону. Arm сохраняет условие и результат до спуска, добавляет вложенные выходы до следующих операторов блока. Resume оборачивает общий результат в обратном порядке. GuardCount учитывает вложенные проверки на пути к продолжению. При внешнем PartialJoin используется максимум глубин, бюджеты 4 ранних проверок и 16 шагов общие. Глубина условных конструкций до 5. Неподдерживаемая форма даёт отказ планировщика и BehavioralExpressionRefusalException в LowerReturnChoice. [Матрица C23](matrix.md#c23).

## C24

Редактор Codex Core · 1933fc38 + C23 · SourceReviewed. FG-03. В отличие от границы C23, PlanPartialArm допускает NestedJoin с двумя продолжающимися путями. Arm сохраняет отдельные списки выходов, Merge передаёт общие внешние переменные следующему оператору. Resume подставляет один готовый результат продолжения в обе стороны, затем выбирает результат по исходному условию. Вычисление до Select ограничено проверками чистоты Total и правилами scalar lowering. Для двух сторон суммируется расход шагов и ранних проверок, глубина учитывает более длинный путь. Отказ LowerReturnChoice при неподдерживаемой форме или бюджете, Merge при несовместимой сигнатуре. [Матрица C24](matrix.md#c24).

## C25

Редактор Codex Core · 142de2ed · SourceReviewed. FG-03. LowerSwitch использует LowerPattern совместно с is. Один идентификатор селектора обслуживает от одного до четырёх образцов глубиной до 16. Поддержаны точные константы, сравнения целых, not/and/or. Последняя ветвь обязана быть безусловным discard. Предикат when объединяется с совпадением через булев BitwiseAnd. Значения понижаются в порядке исходника, Select строятся от последнего к первому. До выбора вычисляются и невыбранные выражения, поэтому Total исключает вызовы, доступ к полям, свойствам и элементам массивов, обновления, деление и остаток. Сохраняются отдельные проверки операций и типов. Behavioral preflight сообщает HWR0409, LowerSwitch выдаёт BehavioralExpressionRefusalException при неподдерживаемой форме. [Матрица C25](matrix.md#c25).

## C26

Редактор Codex Core · 142de2ed + C25 · SourceReviewed. FG-03. BuildLocalSwitchBoundary вызывается после обязательных проверок admission и достижимости CFG. До 64 обычных блоков плюс вход и выход. SubstitutionBody проверяет ограниченную форму целого блока. Для C25-профиля scalar builder понижает исходные операции с единым бюджетом до 256 инструкций и отдельным пределом 256 раскрытий. Валидатор проверяет типы BIR, затем каталог операций подтверждает отсутствие effects и faults и число операндов. Только после этого одно-блочная граница FromScalarExpression получает ProvenPure. При отказе BIR повторного перехода на direct нет. Проверки потока управления и данных остаются в конце admission.

Для Local checkpoint исходная проекция и декодированный комплект сравниваются по полным каноническим байтам с экспортным ExactSymbol. Схема, SHA исходника и проверки входных pins прежние. Отдельный return со switch без локального switch остаётся на direct. [Матрица C26](matrix.md#c26).

## C27

Редактор Codex Core · 8e4c673 · SourceReviewed. FG-03. BuildSourceSwitchBoundary принимает только полный IBlockOperation. Для тела после => это ExpressionBody с неявным return. SubstitutionBody может вернуть сам блок или значение единственного return с точным типом результата. Builder заново читает полное тело по символу. Ограничения C26, сверка checkpoint и запрет повторного выбора direct после отказа BIR сохраняются.

В scalar builder и его ветвях sourceScalarBody разрешает понижение чистых && и || через Select. IsPureShortCircuitBoolean допускает проверенный switch как булев операнд или значение в сравнении. IsConditionalSelector допускает булев switch перед ?: . Правая часть вычисляется заранее только для поддержанных чистых предикатов, проверки Total и свойств каждой инструкции обязательны на новом пути. [Матрица C27](matrix.md#c27).

## C28

Редактор Codex Core · 8fa4030 · SourceReviewed. FG-03. SwitchSections принимает от одной до четырёх разных точных скалярных констант, допускает несколько меток секции и отдельный последний default. Конечный break должен ссылаться на ExitLabel текущего switch. Preflight регистрирует конкретные операции выхода и посещает дочерние операции. HWR0401 и HWR0409 сохраняют отказ для постороннего перехода или неподдерживаемой формы.

PlanSwitch использует общий бюджет 16 шагов и глубину 5. Поддержаны локальные объявления, обновления, вложенные switch с break и допустимые локальные if. Каждый switch расходует шаг, метки и break ограничены структурой секций. LowerLocalSwitch вычисляет селектор один раз, объединяет сравнения сгруппированных меток через BitwiseOr, строит версии в отдельных кадрах и выбирает их через Select. Без default основанием служат входные версии. Контроль чистоты ограничивает предварительное вычисление секций. Смешанные return и break вне этого профиля. Для прежней точной формы TryGetAssignedLocalSwitchMerge без switch-выражений сохраняется старый маршрут корня. [Матрица C28](matrix.md#c28).

## C29

Редактор Codex Core · e020bf8 · SourceReviewed. FG-03. PlanSuffix создаёт SwitchJoin с одним продолжением для смешанного switch. PlanSwitch проверяет точный тип и Total каждого возвращаемого выражения. Секция заканчивается либо return со значением, либо break с проверкой ExitLabel. Для switch с возвратами расходуется один из четырёх переходов раннего выхода, сам switch и каждый return расходуют по шагу из 16. Ограничения C28 на метки и глубину сохраняются.

LowerLocalSwitch вычисляет результат return после локальных операторов секции, затем сливает только продолжающиеся версии. VisitBody один раз строит продолжение. Метки с break выбирают этот результат, включая случай возвращающего default. Без default несовпадение тоже выбирает продолжение. При полном покрытии возвращающими секциями с default план обходится без продолжения, включая терминальный switch внутри возвращающей ветви if. Для точного одиночного профиля TryGetBoundedIntegralConstantSwitchStatement сохранён прежний выбор маршрута. Неподдерживаемая форма получает отказ preflight либо LowerReturnChoice. Внутренний if с частичным выходом до break пока не поддержан. [Матрица C29](matrix.md#c29).

## C30

Редактор Codex Core · e020bf8 + C29 · SourceReviewed. FG-03. PlanPartialStatements обрабатывает список операторов секции до последнего break или return по правилам C23–24. PlanSwitch передаёт всем секциям один остаток бюджета ранних проверок и шагов. Для следующего условия после switch учитываются глубина выбора и максимум GuardCount среди секций с break. Терминальные секции расходуют общий бюджет, но не усиливают вложенность общего продолжения.

SectionResult хранит ранние выходы отдельно для каждой секции. Resolve применяет их к значению конечного return или к единственному результату продолжения. Внешний Select выбирает результат секции по метке. Это позволяет условный выход в default без влияния на совпавшие секции. План без поддержки возвратов не принимает скрытый ранний выход. Отказ при недопустимой форме или бюджете сохраняется через LowerReturnChoice. Внутренний условный break до конца секции остаётся вне профиля. [Матрица C30](matrix.md#c30).

## C31

Редактор Codex Core · e020bf8 + C30 → a3aebbe и рабочие правки · SourceReviewed. FG-03. SwitchSections считает до четырёх явных меток, включая константы и IPatternCaseClauseOperation. Для switch statement допускается один default в любой позиции. Метка default не участвует в цепочке проверок. Наличие default учитывается отдельно от числа явных меток секции, в том числе при распознавании полностью возвращающего switch.

SupportsGuardedPattern и LowerGuardedPattern общие для switch statement и expression. Используется профиль C25 без привязок, с точными типами, сравнением целых и not/and/or. Preflight пропускает повторный обход проверенного дерева образца только для зарегистрированной метки и отдельно посещает when. Вычисление предикатов до выбора требует Total и последующей проверки скалярных операций. При отказе формы действует HWR0409. LowerLocalSwitch объединяет альтернативы секции через BitwiseOr. Обратная сборка Select сохраняет приоритет для результатов и SSA-версий. Для switch expression по-прежнему требуется последний discard. [Матрица C31](matrix.md#c31).

## C32

Рабочий diff от Core HEAD `73de4af` · SourceReviewed / Synthetic/NotRun. PlanSwitch находит conditional break только среди непосредственных операторов секции. CaseBreak принимает прямой `IBranchOperation` с `BranchKind.Break`, который целится в `selection.ExitLabel`, либо последний оператор блока, если он такой break. Guard должен быть обычным `if`, не ref conditional, с total bool-условием. Только одно плечо может завершаться этим break. Плечо выхода может содержать допустимые scalar steps до break; продолжающееся плечо и следующий хвост сохраняют порядок операторов. Поиск сохраняет обе полярности.

Каждый conditional break расходует общий бюджет локальных шагов и счётчик `breaksLeft` с лимитом 4, общий для секций одного switch. Вложенный switch создаёт собственный счётчик и расходует общий бюджет шагов. Глубина включает префиксы и guard. Перед guard обрабатываются накопленные операторы, затем guard, выбранная ветвь и продолжение. Для каждой точки выхода версия внешней локальной переменной объединяется из taken и continuing через Select. Точки обрабатываются с конца к началу, чтобы ранний по исходному порядку break имел приоритет. Записи в плечах switch остаются отдельными SSA-версиями. Операторный preflight регистрирует распознанные ветви conditional break, а любой другой branch продолжает получать `HWR0401`.

Ранние return, обнаруженные в префиксе, сохраняются перед выбранным продолжением. Финальный return секции обрабатывается отдельно от break join. Общее продолжение после switch видит только подходящие внешние объявления и версии из продолжающихся путей.

Вне профиля остаются: break на обоих плечах одного if; вложенный условный break, не являющийся непосредственным оператором секции; переход к другому ExitLabel или `goto case`; не-bool, ref или нетотальное условие; неподдержанные scalar steps, типы или превышение бюджетов. Планировщик отказывает, preflight сохраняет `HWR0401` для незарегистрированного branch, а lowerer отказывает при некорректном типе слияния. Положительные и отказные векторы не запускались. [Матрица C32](matrix.md#c32).

## C33

Planner diff от Core HEAD `73de4af` · SourceReviewed / Synthetic/NotRun. PlanSectionSequence рекурсивно строит вложенные точки выхода из обычных `if` и блоков. NestedBreakPoint хранит обе ветви отдельно. Каждая ветвь может закончиться break текущего switch либо продолжить свои локальные шаги в собственном SectionBody. Проверяется `ExitLabel`; лимиты `breaksLeft=4` и локальных шагов общие в рамках switch, а вложенный switch начинает отдельный счётчик guards. C32 прямой conditional break остаётся вариантом BreakPoint. Standalone block с break без enclosing if-join остаётся отказным.

Целевой случай имеет `x=1`, далее `case 0: if(p) { if(q) break; x=10; } else x=20; x++; break; default: x=0; break;`. Для первого outer branch `q=true` прекращает только текущий путь, поэтому он сохраняет `x=1`; `q=false` продолжает к `x=10`. Второй outer branch независимо выполняет `x=20`. После join общий `x++` должен выполниться один раз только для продолжающихся ветвей, давая `1`, `11`, `21`; default даёт `0`. Дополнительный вариант добавляет во второй outer branch `if(r) { x=2; break; } x=20;`, ожидая `1`, `11`, `2`, `21` и проверяя изоляцию sibling break. `HasReturnTail` учитывает branch только при совпадении с ExitLabel проверяемого switch.

LowerBody рекурсивно формирует условия достижения break и версии на каждом выходе. Resolve применяет выборы в обратном порядке, сохраняя приоритет ранних возвратов. Сравнение канонических байтов для C32 с новыми условиями достижения передано в TEST_TODO. Тесты, сборка, runtime и qualification не запускались. [Матрица C33](matrix.md#c33).

## C34

Рабочий diff от Core HEAD 73de4af · SourceReviewed / Synthetic/NotRun. SwitchSections принимает последний if без отдельного завершающего break, когда EndsInSectionBreak подтверждает обе ветви рекурсивно. Конечный break должен иметь точный ExitLabel текущего switch. Условие должно пройти обычные проверки формы и чистоты. Оба плеча могут иметь допустимые локальные шаги перед выходом.

SectionBody.CanContinue учитывает вложенную точку, закрывающую все пути. После такой точки допустим только конец секции. Попытка продолжить тело или добавить ещё один завершающий break отклоняется. LowerBody сохраняет реальные снимки выхода и не добавляет фиктивный снимок хвоста. Смешанный терминальный return/break без явного финального выхода остаётся вне профиля C34.

Проверочные векторы и повторная проекция checkpoint записаны в TEST_TODO. Build, runtime и qualification остаются неподтверждёнными. [Матрица C34](matrix.md#c34).

## C35

Рабочий diff от Core HEAD 73de4af · SourceReviewed / Synthetic/NotRun. EndsInSectionExit распознаёт последний if, когда обе ветви рекурсивно заканчиваются return со значением или break с ExitLabel текущего switch. TryPlanSectionReturn требует разрешённый return, точный тип результата, Total и остаток бюджета. SectionBody хранит ReturnedValue и различает CanContinue и HasBreak.

IsTerminal требует default и отсутствие break на всех путях каждой секции. EndsInSectionReturn и HasReturnTail распознают полностью возвращающий switch без общего продолжения. При смешанном return/break общий хвост нужен только для break. Return из префикса сохраняет приоритет перед терминальным выбором. Вложенные условия и шаги используют существующие ограничения глубины и бюджета.

Сверить отказ для неполного terminal if, перехода к чужому ExitLabel, неверного типа или нетотального return и недопустимого хвоста после полного выхода. Проверочные векторы находятся в TEST_TODO. [Матрица C35](matrix.md#c35).

## C36

Рабочий diff от Core HEAD b7bf4e3 поверх C32–C35 · SourceReviewed / Synthetic/NotRun. PlanSectionSequence распознаёт IBlockOperation как ScopedSectionPoint с собственным SectionBody. Перед входом обрабатывается накопленный prefix. План блока получает копию области объявлений, общие бюджеты шагов и guards. Вход расходует один шаг и увеличивает глубину спуска на один. Следующий соседний блок не наследует глубину предыдущего.

CanContinue и HasBreak учитывают дочерний блок. Если блок закрывает все пути, после него нельзя продолжить тело секции или добавить лишний выход. Return и break проверяются по правилам C35, включая точный ExitLabel. Неподдержанные операции и превышение бюджета дают отказ.

Проверить последовательные блоки с одинаковыми именами локальных переменных, вложенные блоки и терминальный блок с return/break. Векторы записаны в TEST_TODO. [Матрица C36](matrix.md#c36).

## C37

Рабочий diff от Core HEAD 47d8713 · SourceReviewed / Synthetic/NotRun. PlanSectionSequence распознаёт вложенный switch с return и строит NestedSwitchPoint после планирования префикса. PlanSwitch получает текущую область, общие бюджеты и увеличенную глубину. Внутренний switch проверяет собственные метки и ExitLabel. Для полного возврата SwitchAlwaysReturns требует default, возвращающие секции и отсутствие break к этому switch.

Если внутренний switch не терминален, планирование продолжается с учётом его ContinuingDepth. Терминальный switch допускается в конце секции без дополнительного выхода. Неподдержанные формы и превышение бюджета дают отказ.

Проверить внутренний break с внешним продолжением, отсутствие default, приоритет перекрывающихся меток и полностью возвращающий switch. Векторы остаются в TEST_TODO. [Матрица C37](matrix.md#c37).
Returning switch внутри ветви if также распознаётся через ContainsReturningSwitch. При спуске глубина учитывает один уровень и ContinuingDepth внутреннего плана. Бюджет guards остаётся общим. Switch без return использует обычный путь LocalStep.

## C38

Рабочий diff от Core HEAD 47d8713 · SourceReviewed / Synthetic/NotRun. PlanPartialStatements распознаёт switch с return внутри обычной ветви if и добавляет PartialSwitch. Частичный план должен иметь IsTerminal=false. Полностью возвращающий switch с default обрабатывается существующим терминальным маршрутом. Общие бюджеты guards и шагов сохраняются. Глубина продолжающегося пути учитывает один уровень switch и ContinuingDepth внутреннего плана.

PrepareNestedSwitch строит условие продолжения только когда оно требуется вызывающему кадру. Порядок меток, default и unmatched определяют, достигает ли путь общего хвоста. Break относится к внутреннему switch. Return обходит продолжение. При отсутствии допустимого продолжения или превышении лимитов план отказывает.

В TEST_TODO указаны варианты с обеими ветвями if, первым присваиванием, default и без него, а также проверка helper и checkpoint. [Матрица C38](matrix.md#c38).

## C39

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. LocalIndexMasks расширяет перенос фактов для встроенных unchecked Int32 сложения и вычитания, включая локальные += и -= с identity conversions. PureIndexValue допускает чистые операнды, вложенную арифметику и битовые операции. При неизвестных эффектах значение становится неизвестным. Прямые ref/out аргументы инвалидируют факт локальной переменной при обходе и после обработки всех аргументов вызова. Это сохраняет неизвестное значение при присваивании той же переменной в более позднем аргументе.

ArithmeticMask отслеживает возможные переносы и заёмы по 32 битам. Последний перенос отбрасывается согласно unchecked Int32. Константные биты учитываются точно, неизвестные биты допускают оба значения. Слияние входов, включая обратное ребро, объединяет возможные единичные биты через OR.

Проверить переполнение, заём, слияния, циклические обновления и инвалидирование при изменении RHS. Checked, пользовательские операторы и неподдержанные эффекты остаются вне точного переноса. Векторы в TEST_TODO не запускались. [Матрица C39](matrix.md#c39).

## C40

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. ShiftMask учитывает встроенные Int32 <<, >>, >>> и соответствующие локальные compound updates с identity conversions. Для константы берётся count & 31. Для неизвестного количества перебираются допустимые комбинации младших пяти битов, результаты объединяются через OR. Правый signed сдвиг распространяет возможный знак, unsigned сдвиг заполняет нулями.

PureIndexValue допускает неявные unchecked числовые продвижения малых целых типов в Int32. Для byte используется 0xff, для ushort/char — 0xffff, для signed неизвестное значение консервативно. Ограничения C39 на эффекты и ref/out сохраняются.

Проверить отрицательные и большие количества, знак, нулевой сдвиг и слияние неизвестных количеств. PureIndexValue допускается при отборе прямого индекса массива вместе с прежними формами. Маска служит входом существующей проверки границ. Поддержка конкретного доступа зависит от действующего профиля memory lowering. Векторы остаются Synthetic/NotRun. [Матрица C40](matrix.md#c40).

## C42

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. TryIntegralShape и NormalizeIntegralMask учитывают byte/sbyte, short/ushort/char, int/uint при константах и unchecked числовых преобразованиях. Маска остаётся в 32-битном представлении возможных единичных битов. Запись в narrow тип сначала обрезает значение до ширины назначения. Для signed типа возможный sign bit расширяется. Например (int)(byte)input имеет extent до 256, тогда как (int)(sbyte)input включает sign-extension, вплоть до полной 32-битной маски при возможном sign bit.

Compound +/- принимается только при точном совпадении типов target, результата и RHS и identity in/out conversions. Compound shifts требуют identity in/out, поддержанный integral target и RHS count, exact target/operator type. Для uint >> используется logical shift. Узкие promoted compound +/- остаются неизвестными, поскольку их in/out conversions не identity. Для uint → int высокий бит сохраняется как возможный sign bit в представлении int. Слияние ветвей и invalidation эффектов остаются в пределах правил C39.

Проверить narrow casts, sign extension, uint high bit, точные compound shifts и +/- того же типа, а также отказ для promoted narrow compound +/- и ветвевые merges. Checked conversion, неподдержанный тип или эффект не должен давать узкую маску. Маска участвует только в существующей проверке индекса, профиль memory lowering не расширен. Векторы остаются Synthetic/NotRun. [Матрица C42](matrix.md#c42).

## C44

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. LocalIndexMasks использует SupportsNarrowCompoundAssignment для pure narrow +=, -=, &=, |=, ^= и SupportsCompoundShift для pure narrow <<=, >>=, >>>=. Промотируемые вычисления выполняются с семантикой Int32, затем маска нормализуется к типу хранения и при signed типе расширяется согласно возможному sign bit.

Умножение не получает точного переноса, так как текущая mask transfer функция не вычисляет произведение. RHS с побочными эффектами и неподдержанные формы не получают точного переноса сверх ограничения, известного только из ширины типа. Compiler effect/profile gate остаётся отдельным условием. Проверить byte/sbyte/short/ushort/char, переполнение, truncation/sign-extension, сдвиги, включая >>>= после promotion signed narrow к Int32, и pure/effectful RHS. Build/runtime/qualification не подтверждены. [Матрица C44](matrix.md#c44).

## C46

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. ProductMask добавляет перенос для unchecked чистых Int32/UInt32 одинакового типа multiplication, identity *= и promoted narrow *=, если существующий helper признаёт операцию. Possible/must rows учитывают только возможные и гарантированные биты множителя, затем объединяют частичные произведения с bounded mask addition. Бюджет одной операции ограничен 32×32, а стоимость каждой строки списывается с существующего анализа. Исчерпание бюджета даёт типизированный refusal.

Для двух точно неотрицательных operands добавляется плотная верхняя граница, когда unsigned product не переполняет ширину. При sign possibility или wrap остаётся консервативная маска rows. Например ((i & 7) * 3) имеет максимум 21 и extent до 32. Для ((i & 7) * 4) possible mask отсекает биты выше 28, сохраняя значение 0. Signed negative values и переполнение не получают узкого upper bound.

Проверить ноль, знаковые значения и overflow, byte/sbyte truncation, pure и effectful RHS, прямой индекс и локальную переменную. Векторы остаются Synthetic/NotRun. [Матрица C46](matrix.md#c46).

## C55

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. LocalIndexMasks сохраняет C49–C54 dominance и alias gates и добавляет проверку `BasicBlock.EnclosingRegion`. Capture из родительской `ControlFlowRegion` может использоваться во вложенном блоке при уникальном CaptureId и доминировании definition. Capture, определённый во вложенной области, не раскрывается после выхода в родительскую область. Недостающие или неоднозначные region facts остаются unknown. Consumer API и schema не менялись.

Проверить nested-region vectors с ранним return, loop body, capture array receiver и ref/out alias write. Ожидаемый результат и отказные формы записаны в TEST_TODO. Build, тесты, runtime и qualification не запускались. [Матрица C55](matrix.md#c55).

## C56

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `LocalIndexMasks` теперь собирает все Int32 definitions каждого `CaptureId` и разрешает read через `ResolveCapture`. Последняя definition в одном блоке допускается только если она предшествует read. Межблочная redefinition допускается только при доказанном dominance над предыдущими candidate blocks. Definitions из sibling paths без единого latest-dominating candidate остаются unknown. Consumer API и schema не менялись. [Матрица C56](matrix.md#c56).

## C67

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `PureIndexValue` и `LocalIndexMasks` теперь поддерживают pure unary `+` и `~` для integer index expressions. Unary plus сохраняет possible-bit mask, bitwise complement инвертирует маску и нормализует её к типу результата. Checked unary forms проходят только через `IsSafeCheckedUnaryIdentity`, lifted/overloaded/unsupported forms остаются unknown. [Матрица C67](matrix.md#c67).

## C68

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `PureIndexValue` и `LocalIndexMasks` теперь обрабатывают безопасные checked identities C60 и C62. Identity operations передают mask левого операнда, `*0`, `&0`, `%1` и `%-1` дают zero mask. Checked operations проходят только через shared safety helpers, поэтому overflow-capable, lifted, overloaded and unknown forms остаются unknown. [Матрица C68](matrix.md#c68).

## C69

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `LocalIndexMasks` теперь переносит safe checked compound identities через target mask до update. Identity forms сохраняют mask, zero-result forms очищают его, `/=1` сохраняет mask, `%=1` и `%= -1` дают zero. Shared helpers сохраняют exact-type, constant, checked, lifted and overload gates. [Матрица C69](matrix.md#c69).

## C70

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `PureIndexValue` и `LocalIndexMasks` теперь допускают checked numeric conversions только после `TryGetBuiltInConversion`, который доказывает отсутствие overflow. Маска нормализуется к destination width and signedness. User-defined, overflow-capable, lifted and unsupported conversions остаются unknown. [Матрица C70](matrix.md#c70).

## C71

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `RoslynMemoryAccessAnalysis` conversion visitor теперь требует `IsLifted:false`, сохраняя C70 safe checked conversion route и отказывая lifted forms до bounds/alias analysis. [Матрица C71](matrix.md#c71).

## C72

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `BehavioralScalarOperationRules.TryGetBuiltInConversion` теперь явно отказывает `IsLifted` conversions. Existing memory, preflight and scalar lowerer callers получают единый non-lifted numeric conversion contract. [Матрица C72](matrix.md#c72).

## C74

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `TryMaskedAddress` и `IsPureIntExpression` теперь требуют `IsLifted:false` для identity conversion wrappers. Это выравнивает mask/range helper admission с C73. [Матрица C74](matrix.md#c74).

## C75

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `TryWrappedUshortAddress` теперь требует `IsLifted:false` для implicit widening и checked ushort address wrappers. Bounds extraction сохраняет C72–C74 conversion refusal parity. [Матрица C75](matrix.md#c75).

## C85

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `RoslynMemoryAccessAnalysis` unary visitor теперь требует `IsLifted:false` перед generic opcode admission. [Матрица C85](matrix.md#c85).

### C93 · memory index SSA source review

Редактор Core `/root`, reviewer Core/FU. Проверены `RoslynMemoryIndexDataflow.LocalIndexMasks`, `Mask`, transfer/join loop, checked identities и compound updates. Unknown остаётся `uint.MaxValue`, predecessor join не сужает возможные one-bits, target compound update вычисляется из pre-update значения. Дефектов production path не найдено, поэтому код не менялся. SourceReviewed, Synthetic/NotRun. Следующий вход — owner-approved memory vectors и runtime evidence.

### C95 · checked shift memory propagation

Редактор Core `/root`, reviewer Core/FU. `RoslynMemoryAccessAnalysis.Visit` принимает checked shift только через `SupportsShiftExpression`. `RoslynMemoryIndexDataflow` получил отдельные checked-shift paths в `PureIndexValue` и `Mask`, а compound shift transfer использует `SupportsCompoundShift`. Checked Add/Sub/Mul/bitwise остаются под `IsChecked:false` gates. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 99A4BD6BBEAB4BF47EE7C50DBCF1C70EC6E2749A3A277259B798CEB558EF3AD4
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 0AFA4931EF7D52BACA99E02DBE6EEE90BB2FCE116BB9DE096E0272E1BE9EC130
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs D9EAAC42658DBA7479E78DC95170320474BBF59FDA480E4C2EB2B2E6A4308672
```

### C114 · transaction bank update conversion existence

Редактор Core `/root`. `TransactionBoundaryProjector.BankUpdate` теперь требует `Exists:true` для both numeric non-user-defined in/out conversions, alongside existing unchecked/non-lifted gates. Malformed bank conversions refuse before memory SSA projection. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBoundaryProjector.cs C95801A436CC71A4954CBA3F678715271BA5923A12E2A37D40701EF14A2B8A67
```

### C115 · wrapped memory address conversion existence

Редактор Core `/root`. `RoslynMemoryAccessAnalysis.TryWrappedUshortAddress` теперь требует `Conversion.Exists` для implicit UInt16→Int32 widening и checked ushort address conversion. Malformed conversions не влияют на bounds proof. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs 4255EDFC877E97CF058733C6157C8F8BC6AF6C84EF945E10F90E12A5A93718E5
```

### C116 · memory index conversion existence

Редактор Core `/root`. `RoslynMemoryIndexDataflow` conversion paths in `PureIndexValue`, scan filtering and `Mask` now require `Conversion.Exists` before identity/numeric facts are used. Malformed conversions cannot widen local index facts. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 6F9C7BD81727E9649C00354459D375A09A91D364E9076C2907196959D51FFD7C
```

### C119 · transaction loop-bound conversion existence

Редактор Core `/root`. `TransactionFsmBir.TryMaskedBound` и `FormalRange` conversion patterns теперь требуют `Conversion.Exists:true` вместе с existing implicit unchecked non-lifted no-operator policy. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs B6A6079D8AA5CAB1AFEE7C010C1141895FA7E1EEC0F9174F76D00C22FE6639FB
```

### C120 · memory traversal conversion existence

Редактор Core `/root`. Generic `IConversionOperation` case in `RoslynMemoryAccessAnalysis.Visit` теперь requires `Conversion.Exists:true` before identity, numeric or implicit literal handling. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs 391D4E858A737951E94114160A25427D42E5929D0CBCC3DD6B597484033C8E8C
```

### C121 · wrapped address built-in conversion parity

Редактор Core `/root`. Implicit UInt16→Int32 widening in `TryWrappedUshortAddress` теперь требует `Conversion.IsUserDefined:false` alongside existing `Exists`, numeric and non-lifted gates. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs FAD83F0A64197B20F4ABC93C27DCA66374CC23E61F0C20AF68A2DEF5257515B8
```

### C122 · constant lookup conversion admission

Редактор Core `/root`. `OwnedConstantLookup` immutable parent filter теперь требует `Conversion.Exists:true`, numeric, non-user-defined and non-lifted conversion metadata. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs 9E58EDB3411F3398382FC5C47D827FF05BD7A6086C2321678A7D172C43E5ADBA
```

### C124 · span framework conversion existence

Редактор Core `/root`. `TransactionLocalReceivers.FrameworkView` теперь требует `Conversion.Exists:true`, сохраняя exact intrinsic or `Span<T>.op_Implicit` framework exception and non-lifted gate. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionLocalReceivers.Spans.cs 8F2CC7B15D4AE04BDC55E58B99F015D24595B44CA5A9ACAD5AD09A4D521A9CD2
```
