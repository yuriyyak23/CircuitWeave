# P0 · Scheduling с FU и памятью

**Пакет:** FG-05 / GAP-05 и FG-06 / GAP-06. **Статус:** Proposed; implementation runtime and qualification NotRun.  
**Источник:** `docs/roadmap/CW_FunctionalGAP.md`, audit Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; проверенная ревизия Core HEAD на 2026-12-27. GAP IDs относятся к функциональному аудиту, а не к похожим RepairPlan ID.

## FG-05 · GAP-05 — multi-opcode FU и resource sharing

| Поле | План |
|---|---|
| Источники и ревизии | GAP-05; A03–A07, A10 (проверить есть ли общий register-colouring алгоритм и только потом оценивать live ranges), A18; T10–T16; FG-01…04; audit Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`. |
| Владелец и приоритет | Core Architecture/Scheduling/Allocation и HWIR export; P0. |
| Текущая → целевая поддержка | FU и fixed pipeline существуют как structural/ограниченные конструкции; универсальный FU lowering и sharing для произвольного BIR не подтверждены → доказуемый binding ограниченного CPU operation subset. |
| Точные входы | Typed BIR/effects; CFG exclusivity; selected target FU catalog, opcode support, latency, initiation interval/capacity; state/memory dependencies; constraints и deterministic tie-breaker. FG-05 не ждёт FG-06 finished schedule: он производит FU reservation/capacity model, которую FG-06 потребляет. |
| Результаты | Allocation/binding plan для dedicated или shared FU, явные operand mux/control и pipeline/ready latency; reservations/capacity model для FG-06; проверяемый binding certificate с source BIR, target/constraints pins и infeasible/refusal reason. |
| Инварианты | Однопортовый ресурс делят только mutually exclusive operations либо явно сериализованные; каждое BIR operation исполнено ровно раз; opcode/width/signedness соответствуют FU; result valid относится к нужной операции; multi-cycle FU задерживает consumer; shared FU не переставляет observable effects; binding воспроизводим. |
| Ограничения | Первый профиль — scalar/integer CPU subset и конечная latency. Floating/FPU, DSP-wide custom math и variable-latency division остаются GAP-10. Наличие `HwComponent` само по себе не доказывает C# lowering. Неизвестный FU/latency возвращает unsupported/infeasible. |
| Приёмка и evidence | Добавить в `TEST_TODO.md` как `NotRun`: exclusive branch sharing; sequential opcode sharing; latency-2 stall; width mismatch refusal; multicycle completion; deterministic bind. Источники: `src/CircuitWeave.Orchestration/HardwareSchedulingStages.cs`, `src/CircuitWeave.Verification/Scheduling/ScheduleProblemBuilder.cs`, `src/CircuitWeave.Verification/Scheduling/ScheduleCertificateVerifier.cs`. Они подтверждают scheduler/certificate mechanisms, но не universal instance-aware FU lowering. |
| Статус и блокер | Proposed / NotRun. Target FU catalog и latency задаёт target owner. Без них выбранная архитектура не объявляется доступной. |

## FG-06 · GAP-06 — scheduling BIR, FU и задержек памяти

### Локальный контракт scheduling/certificate · FG-06 v1

`ScheduleProblemBuilder` сохраняет bounded SSA dependency graph из projected BIR, а расширенный overload принимает только явно переданные `ScheduleMemoryPortConstraint` с read/write port count и read/write latency. `ScheduleProblemInput.BirIntent` фиксирует exact symbol, symbol digest, typed-body digest и behavioral digest. `ScheduleCertificate.BirIntentDigest` обязан совпадать с хэшем этого intent, когда intent включён. `ScheduleCertificateVerifier.CreateResourceCalendar` выдаёт проверенный issue-to-completion calendar для каждой resource-bound операции после полной проверки зависимостей, occupancy и cycle placement. Отсутствие memory constraints или BIR intent в legacy structural callers сохраняет прежний диагностический режим, а расширенный путь требует их явно.

Для pinned `Ops.STA` добавлен независимый `StaScheduleV1`. Его certificate содержит два упорядоченных memory reads, address formation, один accumulator write, `PC+3` и retirement на cycle 13. Read и write используют отдельные single-port resources с explicit one-cycle latency и handshake flag. Проверка повторно запускает общий certificate verifier, сверяет BIR intent digest, состав операций, две read reservations, одну write reservation и retirement boundary. Этот slice описывает scheduling contract для STA и не утверждает runtime, RTL или equivalence.

Статус этого среза `Proposed / Candidate`. Reader может сопоставить dependency graph, resource calendar и certificate с BIR intent. Compile blocker ProcessOp/Step снят Core Roslyn Release build. Оставшийся вход — exact admitted ProcessOp/Step BIR projection с operation identities, effect edges и timing bindings, после чего STA memory schedule можно связать с `Cpu.Step`. Runtime verdict и `Integrated` не заявлены.

`StepStaScheduleV1` расширяет contract на opcode fetch перед двумя STA reads и сохраняет одну single-port read calendar, один write reservation, `PC+3` и retirement на cycle 13. Его dependency edges требуют fetch → low-byte read → high-byte read → address formation → store → next-PC → retirement. Contract остаётся `Proposed / Candidate` до получения exact ProcessOp/Step BIR projection и target timing rows.

| Поле | План |
|---|---|
| Источники и ревизии | GAP-06; A01, A02, A04, A05, A08, A09, A17, A18; C10/C11; M11; GAP-03/04/05; audit Core HEAD выше. |
| Владелец и приоритет | Core scheduler/resource allocation, P0. Core владеет schedule/export contract. Studio потребляет и редактирует лишь validated options. |
| Текущая → целевая поддержка | Ограниченный scheduling существует, automatic general BIR scheduling с RAM latency и multi-ports не подтверждён → executable schedule для bounded Cpu.Step и явных memory requests. |
| Зависимости и точные входы | Межпроцедурный typed BIR, dependence/effect graph, predicates; FG-04 Memory SSA, ports и read/write latency; FG-05 FU reservation/capacity/latency model; FG-03 state/control; clock constraints, reset, target и cost parameters с provenance. |
| Результаты | Cycle-indexed legal schedule с wait/ready states, resource calendar, memory conflict handling, issue/completion events и независимо проверяемым certificate; infeasible report называет dependency/resource/bound. Versioned output закрепляет BIR, target, constraints и architecture pins. |
| Инварианты | Сохранены data/control/memory dependence edges; aliases упорядочены; response не читается до handshake; issue obeys actual port count; FU occupancy соответствует latency/capacity; clocked effects выполняются ровно раз; certificate пересчитывает legality и привязан к точным BIR bytes. |
| Ограничения и отказ | Первая цель — bounded finite completion одной Cpu.Step transaction и заданные memory waits. Dynamic concurrency, speculative reordering и multi-root workers отложены. При variable unbounded waits время завершения не выдумывается. Нет/конфликтуют timing inputs — детерминированный отказ. |
| Приёмка и evidence | В `TEST_TODO.md`, `NotRun`: dependent read-after-write и latency; two-port conflict; alias conservatism; stalled step без duplicate effect; branch-exclusive FU reuse; certificate pin mismatch refusal; deterministic rerun. Sources: [`ScheduleProblemBuilder.cs`](../../../src/CircuitWeave.Verification/Scheduling/ScheduleProblemBuilder.cs), [`ScheduleCertificateVerifier.cs`](../../../src/CircuitWeave.Verification/Scheduling/ScheduleCertificateVerifier.cs), [`HardwareSchedulingStages.cs`](../../../src/CircuitWeave.Orchestration/HardwareSchedulingStages.cs), [`ModuloScheduling.cs`](../../../src/CircuitWeave.Orchestration/ModuloScheduling.cs). Свежий Studio handoff сообщает, что Cpu.Step остаётся managed dispatch/I/O, scalar frontend — combinational zero-latency, RAM — отдельный bounded root; whole CPU RTL NotRun. |
| Статус и блокер | Proposed / NotRun. Зависит от FG-01…05. External target memory/FU latency and port evidence предоставляет owner соответствующего target. Отсутствие данных нельзя подменять нулевой latency. |

## Разрешённые subset и отсрочка

Cpu.Step P0 не требует общего lowering delegates, `Func<>`/`Action<>`, closures, неограниченного interface dispatch или recursion. Позднее delegates/dispatch допустимы только при конечном известном target set, общей доказанной сигнатуре и bounded аппаратном selector. Рекурсия допустима лишь с compile-time depth bound и явной stack/storage/timing model, иначе refusal. Эти позиции относятся к GAP-15 (O14/O15/O18/O20, C14). Dynamic heap — GAP-16 (O11/M17), экспериментальный конечный pool с capacity/overflow refusal и lifetime proof, позже P3.

## Репозитории и версии

Core semantic producer emits BIR vN, Core architecture consumer verifies same BIR vN and schedule vN. Версиями владеет Core. Для межрепозиторного перехода memory producer contract должен быть согласован и reader-ready до активации writer. HWBridge передаёт captured inputs/context, не выводя семантику или capabilities. Studio Integration/UIv2 потребляет scheduler/binding diagnostics, diagrams, options и exports. Handoff на межпроектный контракт фиксирует producer/consumer/owner/version, занятые файлы, base HEAD и local changes, bounds, pins/flags, direct invocation и отсутствующий вход. Отсутствующая capability возвращает `Unavailable`, `Unsupported` или `Infeasible`, без активации. Общий порядок и точки handoff описаны в [реестре контрактов](00-capture-studio.md#contracts).

## Приёмка, RepairPlan и trust scope

Вход: завершены identity/calls/effects, CFG sequencer, explicit memory ports/latency и FU catalog. Intermediate deposit milestone: producer сохраняет certificate/binding/HWIR candidates с точными pins или диагностический refusal. Отказ — наблюдаемый diagnostic результат, но не закрытие functional goal. Успешная P0 acceptance требует замороженный Intel 8080 `Cpu.Step` subset, для которого одна исходная C# попытка имеет согласованные C# reference, BIR, HWIR и RTL, два законных schedule/architecture variants и одинаковый observable retirement (architectural state, ordered memory/port effects, cycle/handshake contract) для принятой границы. Независимый semantic/schedule oracle проверяет сертификаты и exact pins. Whole-CPU и broader opcode/runtime scope остаются NotRun, пока явно не расширены.

RepairPlan dependencies: SEM1/SEM2 independent oracle/stage gates, A1–A3 lineage, V1–V3 downstream variants/recovery/physical, H1–H3 capture для external inputs. Сходство ID не означает объединения задач. По ADR-0031 Standard/ExtendedLocal остаётся самостоятельным инженерным маршрутом. StrictIndependent требует применимые G1–G5, independent expected pins, source attempt correlation, signed receipts и scope-bound verdict. `BuildConfirmed`, `Integrated`, `CandidateOnly` сохраняют свой исходный смысл. Protected, remote, physical и COST оцениваются только в применимом scope. Все будущие acceptance сценарии добавляются в `docs/TEST_TODO.md` со статусом `NotRun`.

**Условие перехода к HybridCPU-v2:** P0 acceptance на замороженном 8080 sample, доказанная межпроцедурная state/object identity, alias/effect ordering, clocked memory handshakes, два schedule variants и C#↔BIR↔HWIR/RTL retirement equivalence в указанном subset; дополнительно для v2 должны быть описаны собственные программные roots, state/memory model, external inputs/interrupts/ports, bounds и независимый oracle. Это входные условия следующей фазы, а не утверждение текущей поддержки. Отсутствие входов сохраняет blocked/not accepted состояние.

### FG-05/P0 implementation deposit · `fg05-fu-catalog-20261227-01`

Core now has a BIR-bound target catalog for the bounded 8080 FU subset. Dedicated and shared resource definitions are split into separate catalog files and cover address arithmetic plus PC increment, shift, OR and width conversion. Binding emits explicit latency, occupancy, issue interval and capacity rows only for operations present in an admitted `BehavioralScheduleProjectionV1`. Missing or ambiguous operation coverage returns refusal. Release build of the Roslyn frontend completed with zero errors and 1037 warnings. Runtime, scheduler certificate and equivalence evidence remain `NotRun`. Target owner supplies approved timing and capacity pins before acceptance.

### FG-05 scheduling input deposit · ProcessOp/Step follow-up

After the exact normal-path ProcessOp/Step BIR is admitted, consume both catalog variants against the same projection. The expected pure FU signatures are address/PC arithmetic `Add:ushort(ushort,ushort)`, scalar shifts, immediate-word `BitwiseOr`, and explicit width conversions. Pass the resulting deterministic timing and resource rows to `ScheduleProblemBuilder.BuildStraightLinePure`. Opcode fetch and STA memory effects require the separate FG-06 memory schedule input. The exact ProcessOp/Step BIR remains the next missing input.

### FG-05 metadata correction · compiled STA/Step operations

The FU catalog now includes the exact conversion signatures emitted by `ImmediateReadProjection` and `PinnedSta`, including `Convert.ZeroExtend:int(ushort)` and `Convert.Truncate:ushort(int)`. The current pure STA/Step operation set therefore has catalog rows for address/PC arithmetic, widening, shifts, OR and truncation. Release build remains green with 0 errors and 1037 warnings. ProcessOp/Step BIR admission and runtime scheduling are still pending.

### FG-05 opcode fetch and retirement review

Catalog metadata covers pure STA/Step operations. Opcode fetch, memory reads and write, memory versioning and 13-cycle retirement remain FG-06 effect and timing inputs. Scheduling requires the exact admitted ProcessOp/Step BIR with operation identities, effect order and retirement selector.

FG-05 version reconciliation at Core 66026e17: MapSharedAddress and ProcessOp require only mem_v0 and mem_v1 for the selected region and reject conditional/hold effects. The v25 path invokes both and the FG-04 projection on one boundary. Independent expected effect context and target timing remain open. See handoff fg05-version-review-20261228-08.

FG-05 version alignment at Core 66026e17: FG-04 projection, ProcessOp and MapSharedAddress now each require exactly mem_v0 and mem_v1 for the selected region. The same-boundary v25 candidate remains dependent on independent effect context and target timing. See handoff fg05-version-review-20261228-09.

FG-05 effect-map draft cross-review at Core 66026e17: the mapper hashes canonical boundary bytes and returns address SSA IDs; the proposed four-effect artifact and its independent raw pin remain separate inputs. See handoff fg-s01-s08-v23-export-context-20261228-01 draft 1 FU response.

FG-05 v1-draft recheck at Core 66026e17 confirms v25 pins canonical BIR and address SSA mapping in its local intent, while the proposed separate effect-map raw bytes have no current pin. See handoff fg-s01-s08-v23-export-context-20261228-01 draft 1.

FG-05 codec review at Core 5ed4a84d: current Step boundary encoding selects schema 3 for memory origins; effect-map v1-draft and address mapping have separate byte domains. Approved codec binary/dependency and independent Host context remain required. See handoff fg-s01-s08-v23-export-context-20261228-01 draft 1 FU codec cross-review.

FG-05 schema-3/effect-map recheck at Core `5ed4a84d`: schema 3 pins each memory operation origin, while MapSharedAddress returns canonical-boundary SHA plus address SSA IDs. ProjectStepMemoryBir separately constructs SourceEffectId/source-region rows; no raw effect-map bytes/SHA or independent Host context is currently emitted or joined by v25. No confirmed FU code defect and no source edit. Effect-map codec/independent pins remain blocked on Core Semantic and Host inputs; nearest result is approved codec tuple and same-attempt Host context. See Core/HB handoff entry `fg-s01-s08-v23-export-context-20261228-01` draft 1. Runtime qualification NotRun.

FG-05 addendum 10 review at Core 5ed4a84d: schema 3 includes boundary target and backing IDs; source-region and source-effect IDs are separately derived. Local intent binds boundary bytes and address mapping hash, not raw effect-map or independent Host context. Codec endpoint/tuple and Host pins remain blocked. See Core/HB handoff fg-s01-s08-v23-export-context-20261228-01 draft 1 / addendum 10 review.

FG-05/06 scheduler artifact reader proposal: see Core/HB handoff fg-s01-s08-v23-export-context-20261228-01 draft 1 / scheduler addendum 10. Independent Host pins, approved codec and target inputs remain blocked; writer off, runtime NotRun.

Studio FG-S01…S08, fg-s01-s08-v23-export-context-20261228-01 draft 1: source decoding/span subset implemented for review; effect-map parser and boundary join remain open. CandidateOnly, capability false; test request FG-S01-SOURCE-DECODE-20261228-01 NotRun. Deployment owns approved schema-3 codec endpoint/closure; Host owns original context, custody and budget. See handoff-studio addendum 10.

FG-05 FU recheck: schema-3 backing ID, seven SSA IDs and separate effect-map SHA domains confirmed in source; independent Host pins and approved codec endpoint remain open. See Core/HB handoff draft 1/addendum 10. Proposed/Blocked; runtime NotRun.

FG-05/06 addendum 11: backing identity and source provenance are distinct; Studio source-span helper is a partial reader. Independent context and approved codec/target inputs remain blocked; see Core/HB handoff.

FG-05 FU addenda 11–12 review: schema-3 backing, source identities, SSA mapping and distinct raw hash domains remain consistent; effect-map wire hashes require lowercase. Host pins and approved codec endpoint remain blocked; see Core/HB handoff. No new runtime evidence.

FG-05/06 addendum 12: candidate-created intent establishes local consistency only; independent Host context and approved codec/target profile remain required. See Core/HB handoff; Proposed/Blocked.

Studio effect-map syntax-only draft added under fg-s01-s08-v23-export-context-20261228-01; compilation and parser fixtures NotRun, occurrence join and Host custody remain open. See Studio handoff and FG04-EFFECT-MAP-BYTES-20261228-01.

FG-05 FU syntax-reader cross-review: Studio parser checks draft syntax only and cannot join map IDs to schema-3 boundary or seven SSA IDs. Raw map pin and independent Host context remain missing; syntax test queued. See Core/HB handoff draft 1. Proposed/Blocked.

FG-05/06 addendum 13: Studio effect-map parser is syntax-only; semantic occurrence join, NUL prohibition and independent Host pins remain required. See Core/HB handoff; Proposed/Blocked.

Studio parser recheck fg-s01-s08-v23-export-context-20261228-01 draft 1: syntax subset amended; build and effect-map vectors NotRun. Source decode helper passed its separate test-owner fixture only. Full boundary join/custody remains blocked; see Studio handoff.

FG-05/06 addendum 14: source helper fixture Pass is distinct from parser syntax vectors, still NotRun; semantic join and independent Host/codec/target inputs remain Proposed/Blocked. See Core/HB handoff.

FG-05/06 addendum 15: syntax parser empty-string rules do not alter FU mapping. Schema-3 backing, source identities, seven SSA IDs and separate digest domains require semantic reader joins and Host pins; raw map SHA remains outside candidate intent. Proposed/Blocked.

FG-05/06 addendum 15: Core Semantic resolved empty-string syntax versus semantic identity rules; current Studio parser still rejects generic empty strings and remains syntax-only. Reader join and independent Host/codec/target inputs remain Proposed/Blocked.

Parser aligned with Core addendum 15: empty generic strings syntax-valid; identity/path empty or NUL refusal reserved for semantic join. FG04 parser vectors remain NotRun; no ReaderReady or BuildConfirmed.

FG-05 final parser-contract cross-check: syntax remains distinct from schema-3/FU semantic joins. Backing, source identities, seven SSA IDs, canonical boundary SHA and raw/logical digest domains require independent reader validation and Host pins. Proposed/Blocked.

FG-05/06 addendum 16: owner-aligned empty-string syntax and semantic NUL/identity refusal recorded; reader join still Proposed/Blocked pending independent Host, codec and target inputs.

FG-05 final reader alignment: parser vectors pass syntax only; schema-3, source identities, seven SSA IDs and separate digest domains still require semantic joins and Host pins. Proposed/Blocked.

FG-05/06 addendum 17: syntax vectors passed parse-only on Studio 637fb6a; semantic BIR/Host/codec/target join remains Proposed/Blocked, writer off.

FG-05/06 addendum 17: syntax vectors Pass does not close schema-3/FU semantic joins. Backing/source identities, seven SSA IDs, canonical boundary SHA and raw/logical domains still require independent reader validation and Host pins. Proposed/Blocked.

FG-05/06 addendum 18: parser positive/negative Pass remains syntax-only; schema-3/FU semantic joins, independent artifact domains and Host pins remain open. Proposed/Blocked.

FG-05/06 addendum 18: reconstruction order and refusal profile fixed after syntax and negative passes; semantic join remains Proposed/Blocked pending codec, Host and target inputs.

FG-05/06 addendum 19: problem/certificate/calendar consumer remains gated until semantic effect-map join, approved codec/context and target timing exist; fail-closed order recorded. Proposed/Blocked.

FG-05 reader adapter review: producer mapping APIs remain internal and candidate intent is self-derived; no safe FU-only public adapter exists without cross-project facade approval. Exact semantic input contract recorded in handoff. Proposed/Blocked.

Studio parse-only typed result added for effect-map draft; wrapper compile and semantic admission remain NotRun. CandidateOnly/capability false preserved.

FG-05/06 addendum 20: existing typed scheduling APIs are producer-side; consumer method remains gated until approved semantic reader result/refusal envelope exists. Proposed/Blocked.
