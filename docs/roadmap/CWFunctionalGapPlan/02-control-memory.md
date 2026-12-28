# P0 · Управление Cpu.Step и память процессора

FG-AUD-34, Core HEAD 198c85197cdff866c204d2b894fb54ea04edba0e. Source length is bounded before copying. The snapshot is compared with the pin, hashed and passed to the reader. Raw SHA includes BOM, strict decoding permits removal of one leading BOM. Existing image snapshot is retained. Core Release `--no-restore` passed with SDK 11.0.101, net11.0, host RID win-x64, 0 errors and 1085 warnings. WinUI is absent from the graph. Runtime mutation, BOM, normal STA and Host custody remain NotRun.

**Пакет:** FG-03 / GAP-03 и FG-04 / GAP-04. **Статус:** FG-04 имеет локальные срезы Core `ReadImmediate` и `Ops.STA` в BIR; BuildConfirmed только для Core Roslyn Release --no-restore, SDK 11.0.101, net11.0, 0 ошибок и 1024 предупреждения. Runtime и qualification NotRun.  
**Источник:** `docs/roadmap/CW_FunctionalGAP.md`, аудит Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; проверено по этому Core HEAD на 2026-12-27. GAP ID относятся к аудиту, не к RepairPlan.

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
