# P0 · Scheduling с FU и памятью

**Текущий статус:** FG-05/06 имеют fail-closed scheduler guards для STA effects, PC/PC+1/PC+2, opcode `0x32`, accumulator write, effect order и resource rows включая `step.next-pc`. Focused CWINT06 mutation matrix проходит; positive serial candidate, accepted effectful stage, runtime и qualification остаются `NotRun`. Pair и production admission ведутся отдельно.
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

FG-05 adapter gate recheck: existing producer types do not define an approved reader-facing adapter version. No FU-only adapter added. Required shape and ownership recorded in Core/HB handoff. Proposed/Blocked.

FG-05/06 addendum 21: semantic consumer remains gated because success/refusal shape is illustrative and no typed production reader boundary exists. Proposed/Blocked, writer off.

Studio typed CandidateOnly effect-map wrapper compile confirmed on Studio HEAD 7db0809660f295630d98ba781503c8a8c74ac412. Integration Release --no-restore passed with zero warnings/errors after no-WinUI preflight. Semantic Core facade and Host custody remain unavailable. No tests or runtime run.

Core typed in-process semantic facade is source-ready for review, but external Studio transport remains blocked. Studio keeps parse-only typed CandidateOnly wrapper and capability false until a public versioned facade and Host tuple are published.

FG-05 adapter implementation: internal Cpu8080P0ReaderAddressMapping/CreateReaderAddressMapping now fail-closed joins boundary SHA, region/backing/source identities, four effects, mem_v0→mem_v1 and seven SSA mapping IDs. Public facade/version and Host pins remain blocked. Proposed/Blocked.

FG-05/06 addendum 22: EvaluateStepScheduleCandidate now requires typed StepMemorySemanticReaderPins and rejects reader refusal/mismatch before execution and certificate/calendar. Proposed/Blocked; writer off.

FG-05 adapter reconciliation: internal reader adapter aligns with FG-04 StepMemorySemanticReaderPins and strengthens boundary/order/SSA/version checks. It remains unwired across ownership boundary pending approved facade/version and Host pins. Proposed/Blocked.

FG-05/06 addendum 23: candidate consumes CreateReaderAddressMapping after semantic reader success and rejects SSA mismatch before execution/certificate/calendar. Proposed/Blocked, writer off.

FG-05/06 addendum 24: scheduler now rejects semantic SourceSha256 mismatch against Step.SourceDigest before reader/execution/certificate/calendar. Proposed/Blocked, writer off.

Studio source digest review confirms raw and semantic hash domains remain separate. Typed semantic admission now has an explicit CandidateOnly refusal bridge. Integration Release --no-restore passed with zero warnings/errors. Approved external facade and Host tuple remain open.

FG-05 source provenance alignment: reader adapter now returns and validates one shared lowercase source SHA across all effect origins and rejects empty/NUL paths. FG-04 still verifies it against independent decoded source bytes. Proposed/Blocked.

FG-05 adapter single-BIR join completion: internal result now includes and validates ImageSha256 from boundary initial elements, in addition to boundary/source/region/backing/SSA/version joins. Approved canonical BIR and Host pins remain missing. Proposed/Blocked.

FG-05/06 addendum 25: scheduler requires ProcessOpReaderSuccess with CanonicalBirSha256 matching boundary pin, then uses success-aware semantic reader before execution/certificate/calendar. Proposed/Blocked, writer off.

Studio source digest alignment now includes a capture-based helper using raw captured-byte SHA and exact decoded SourceText. Release Integration build passed with zero warnings/errors. Raw digest vectors are queued NotRun, semantic admission remains blocked.

FG-05 image/source/BIR domain check: adapter keeps ImageSha256, SourceSha256 and BirSha256 independent and joins all four effects to one boundary. Missing approved canonical bytes and raw source/effect-map pins remain bounded refusal inputs. Proposed/Blocked.

FG-05/06 addendum 26: source evidence confirms canonical/source/reader/mapping gates precede interpreter, certificate and calendar with no retirement or memory mutation on refusal. Proposed/Blocked.

Studio checkpoint confirms raw-byte SourceSha256 and strict decoded SourceText alignment. Typed semantic admission refuses with CandidateOnly=false until external Core facade and Host context are issued. Integration Release --no-restore passed with zero warnings/errors. Tests remain NotRun.

FG-05 digest-domain verification: BirSha256, ImageSha256 and SourceSha256 remain independent and are joined through one boundary fixture. Canonical BIR pin and same-attempt raw source/effect-map pins remain required. Proposed/Blocked.

Studio hash-domain review confirms source SHA, canonical BIR SHA and boundary SHA remain separate. Integration Release --no-restore passed with zero warnings/errors. Semantic admission remains refused until the external facade and Host context exist.

FG-05/06 addendum 27: canonical BIR SHA and boundary SHA are currently compared through one pin in scheduler/reader. Required owner change is separate CanonicalBirSha256 and BoundarySha256 pins. No shared DTO change made.

FG-05/06 addendum 28: FG-04 split-pin update reconciled. Scheduler canonical comparisons use CanonicalBirSha256, boundary checks use BoundarySha256. Proposed/Blocked.

Studio recheck confirms parse-only API does not require or synthesize CanonicalBirSha256. Boundary, canonical BIR and source hash domains remain distinct. Integration Release --no-restore passed with zero warnings/errors.

FG-05/06 addendum 28: adapter BirSha256 is typed boundary digest, while reader CanonicalBirSha256 is separate approved artifact pin. Image and source hashes remain independent. Missing canonical bytes and dual Host pins remain Proposed/Blocked.

FG-05 helper pass review: CreateReaderAddressMapping consumes boundary/projection/mapping only. Canonical BIR bytes remain in ProcessOpReaderSuccess and CanonicalBirSha256 pins. No conflation or FU fix required. Proposed/Blocked.

Studio actual graph review confirms Core semantic reader is internal and unavailable for direct consumption. Parse-only result remains the boundary with capability false. Integration Release --no-restore passed with zero warnings/errors.

FG-05/06 addendum 29: source-level call-graph review confirms the success-aware semantic reader already owns the `CreateReaderAddressMapping` join. `PinnedStepSchedule` repeats that pure check after reader success and before interpreter, serial certificate and calendar. The duplicate is fail-closed and side-effect-free, but removal requires an owner-approved typed result carrying the joined mapping. No scheduler or shared-contract change made. Studio syntax vectors remain parse-only. Proposed/Blocked, writer off.

FG-05 analytical helper review: BirSha256/BoundarySha256, CanonicalBirSha256, ImageSha256 and SourceSha256 remain distinct. Mapping is source-level admission evidence and has no runtime/equivalence claim. Proposed/Blocked.

FG-05/06 addendum 30: analytical diff review confirms scheduler refusal gates precede interpreter, serial schedule construction, certificate/calendar and candidate publication. The semantic admission helper also stops before scheduling. No production edit, tests or acceptance status change. Proposed/Blocked, writer off.

Studio boundary analytical recheck at HEAD 7db0809660f295630d98ba781503c8a8c74ac412 confirms parse-only behavior and capability false. Core semantic reader remains internal and unavailable through Studio Integration references. No tests or production source changed.

FG-05 helper review: AdmitSemanticBir hashes canonical BIR, raw source and effect-map independently, then reuses CreateReaderAddressMapping through the semantic reader. No FU adapter change needed. Proposed/Blocked.

Studio reviewed the Core SemanticBirAdmissionResult boundary. It remains internal and lacks a public versioned contract, so Studio keeps parse-only consumption and typed refusal with capability false. No production source or tests changed.

FG-05/06 addendum 31: `SemanticBirAdmission` was reviewed for scheduler integration. It cannot be wired from the current scheduler signature because canonical/source/effect-map bytes are absent, and it invokes the ProcessOp producer during admission. No code change was justified without an owner-approved ordering and purity contract. Existing fail-closed scheduler gate and retirement semantics remain unchanged. Proposed/Blocked.

FG-05 context-refactor review: SemanticBirAdmission reuses CreateReaderAddressMapping through the typed reader without digest conflation. No FU adapter fix needed. Proposed/Blocked.

Studio owner recheck confirms Core semantic admission remains internal and no Studio or WinUI coupling was introduced. Parse-only CandidateOnly behavior and capability false remain unchanged. No production or test files changed.

FG-05/06 addendum 32: no context-producing admission overload exists. `SemanticBirAdmission` performs ProcessOp producer evaluation before returning reader context, so scheduler integration would alter execution ordering. No scheduler-owned change made. Proposed/Blocked.

FG-05/06 addendum 33: handoff now records absolute scheduler/helper/phase/queue links, Core/Studio/HB revisions, and the inputs required before execution, certificate or calendar. Context-producing facade remains an external dependency. Proposed/Blocked, writer off.

Two-hop Studio checkpoint at Core `4fa89154dca9f78d023a32f659d4f21845808c21`, Studio `7db0809660f295630d98ba781503c8a8c74ac412`, HB `c603dabee94d6968bdd13f5d2a788d882c6e8bcf`. Studio links remain parse-only with capability false. Core admission remains internal. See absolute file links in handoff-studio. No tests, build or restore in this analytical hop.

FG-05 FU second-hop phase record `fg05-fu-context-mapping-review-20261229-17`: Core `4fa89154dca9f78d023a32f659d4f21845808c21`. Reviewed owned adapter `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\Cpu8080P0StaScheduleInput.cs`, context `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\SemanticBirAdmission.cs`, reader `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StepMemoryBirProjection.cs`, producer `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedProcessOp.cs` and scheduler `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStepSchedule.cs`. Adapter checks boundary/backing/source/image identity, four ordered aliases, SSA/order, memory versions and one source SHA. Canonical BIR, boundary, image, source and effect-map hashes remain separate. `SemanticBirAdmission` already supplies the context path and reuses the adapter through the reader, so no further FU adapter code is justified. No production edit, test, build or restore occurred in this hop. Status Proposed/Blocked. Next first-turn input is the same-attempt canonical/raw artifact tuple plus Host custody and TargetMemoryProfileV1.

Studio Contract review found no existing versioned SemanticBirAdmission envelope. Creating one would require Core owner approval, so Studio production remains parse-only with capability false. Next work depends on the owner-approved external contract.

FG-05/06 addendum 34: scheduler now accepts an optional `SemanticBirAdmissionResult` consumer input. It validates accepted status and projection equality before the existing reader and mapping gates. No writer, shared schema or retirement behavior changed. Proposed/Blocked.

FG-05 FU first-hop production boundary review `fg05-fu-canonical-boundary-join-20261229-18`: no owned adapter code change was justified. `CreateReaderAddressMapping` joins boundary codec bytes to `BirSha256`/`BoundarySha256`, while `SemanticBirAdmission` and the success-aware reader independently join canonical BIR bytes to `CanonicalBirSha256`. `BirSha256` remains the boundary mapping domain. Adding a duplicate canonical field to the adapter would have no approved consumer. Missing input remains the same-attempt canonical/raw artifact tuple, Host custody/lease/budget and `TargetMemoryProfileV1`. No tests, build or restore ran. Proposed/Blocked.

FG-05/06 addendum 35: audited the optional `SemanticBirAdmissionResult` consumer. Admission status, ReaderSuccess, Projection equality, canonical/source pins, semantic reader and address/SSA checks all precede execution, serial certificate construction and calendar. Absolute source links and required inputs are recorded in handoff-core-hb. Proposed/Blocked, writer off.

FG-05 FU second-hop scheduler consumer record `fg05-fu-optional-consumer-review-20261229-19`: reviewed `PinnedStepSchedule.cs` optional `SemanticBirAdmissionResult?` input and its projection equality gate. Existing call shape remains compatible because the parameter is optional. The scheduler still requires semantic pins and ProcessOp reader success, then performs the existing adapter and boundary checks. Digest domains and mapping checks remain independent. No production code, tests, build or restore changed in this analytical hop. Next first-turn input is an approved same-attempt admission result plus canonical/raw artifact pins, Host custody and `TargetMemoryProfileV1`. Proposed/Blocked.

Second-hop Studio package recorded at Core 4fa89154dca9f78d023a32f659d4f21845808c21, Studio 7db0809660f295630d98ba781503c8a8c74ac412, and HB c603dabee94d6968bdd13f5d2a788d882c6e8bcf. Links and ownership are in handoff-studio. Core optional consumer remains internal, Studio remains parse-only with capability false, and no WinUI coupling exists. Tests, build and restore remain NotRun for this analytical hop.

Studio owner review found no supported Core consumer contract and no Studio-owned integration defect. Parse-only behavior and capability false remain unchanged. External facade, Host custody and TargetMemoryProfileV1 remain open.

FG-05/06 addendum 36: scheduler now rejects conflicting explicit `readerSuccess` and `SemanticBirAdmissionResult.ReaderSuccess` inputs before semantic reader or execution. Proposed/Blocked, writer off.

FG-05 FU first-hop adapter fix `fg05-fu-optional-consumer-adapter-20261229-20`: `CreateReaderAddressMapping` now rejects a boundary with any operation count other than four before indexing its ordered effects. Optional `SemanticBirAdmissionResult` scheduler input remains source-compatible and preserves separate canonical and boundary digest checks. No tests, build or restore ran. Next input is the accepted same-attempt artifact tuple, Host custody and `TargetMemoryProfileV1`. WriterReady / Proposed.

FG-05/06 addendum 37: conflict refusal audit recorded absolute scheduler/helper/phase links, current Core revision, required artifact and timing inputs, and the pre execution/certificate/calendar gate order. Proposed/Blocked, writer off.

FG-05 FU second-hop phase record `fg05-fu-optional-consumer-review-20261229-21`: reviewed adapter fix and optional scheduler consumer. Backward compatibility and independent digest domains remain intact. Handoff records a concurrent compile blocker at `Cpu8080P0StaScheduleInput.cs:78` because `MemoryOperations` is `IReadOnlyList` and `.Length` is unsupported. No production edit, tests, build or restore occurred in this hop. Next first-turn input is the owned collection-count correction, then the accepted artifact tuple and target profile. Proposed/Blocked.

Current Studio boundary package uses Core dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a, Studio e407da8fa3ee34dc97f8df731c7cfbe50d7226f9 and HB c603dabee94d6968bdd13f5d2a788d882c6e8bcf. Core consumer remains internal, Studio remains parse-only with capability false, and no WinUI coupling exists. Analytical review ran no tests, build or restore.

### FG-03 second-hop analytical review · `fg03-step-optional-admission-second-hop-20261229-25` · SourceReviewed / Proposed / Blocked

Editor Codex `/root`. Core HEAD is `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Reviewed `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStep.cs`, `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStepSchedule.cs` and the concurrent mapping diff in `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\Cpu8080P0StaScheduleInput.cs`. Optional admission remains backward compatible and fail-closed: refusal or projection mismatch occurs before reader execution, `EvaluateProcessOp`, certificate/calendar checks and candidate publication. Normal retirement retains `NextPc=0103`, `Cycles=13`, ordered effects, three reads, one write and immutable next memory.

The remaining external tuple is one same-`AttemptId` accepted admission carrying canonical BIR, boundary, source, effect-map and image bytes with exact lengths and lowercase SHA pins, plus Host custody/lease/budget, Deployment codec closure and `TargetMemoryProfileV1`. The mapping source now uses `IReadOnlyList.Count`; this is a concurrent production edit and was not changed in this review. Build evidence remains contradictory because of concurrent lock/contention: prior records include both successful and blocked/error outcomes. Therefore status stays Proposed/Blocked and BuildConfirmed is not assigned. Tests, restore and WinUI remain excluded; acceptance is NotRun.

FG-05/06 addendum 39: conflict refusal and optional admission gate order recorded with absolute links. Build status remains unconfirmed because concurrent edits and lock state prevent unique evidence. Proposed/Blocked, acceptance NotRun.

Current Studio package uses Core dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a, Studio e407da8fa3ee34dc97f8df731c7cfbe50d7226f9 and HB c603dabee94d6968bdd13f5d2a788d882c6e8bcf. Parse-only boundary and capability false remain. Core build evidence is ambiguous because concurrent edits and the mapping compile blocker are present, so BuildConfirmed is not assigned. See absolute links in handoff-studio.

FG-05 FU second-hop Count fix reconciliation `fg05-fu-count-fix-reconcile-20261229-22`: documented `MemoryOperations.Count` correction, independent digest domains and optional scheduler compatibility. Build evidence is conflicting: the new permitted build attempt was blocked by a concurrent lock on `CircuitWeave.Verification.dll`, while an older entry records the pre-fix `.Length` error. Status remains BuildBlocked. No production code, tests, restore or TEST_TODO entry changed in this hop. Next input is a clean build after the lock is released, followed by accepted artifact tuple and target profile. Proposed/Blocked.

### FG-03 second-hop scheduler gate review · `fg03-step-retirement-gates-20261229-26` · SourceReviewed / BuildConfirmed / Proposed

Editor Codex `/root`. Core HEAD `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Reviewed [PinnedStep.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStep.cs) and [PinnedStepSchedule.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStepSchedule.cs). The optional admission gate fails closed before reader execution, ProcessOp evaluation, schedule certificate/calendar and candidate publication. Normal retirement keeps `NextPc=0103`, `Cycles=13`, ordered effects, three reads, one write and immutable next memory. The latest permitted Core Release `--no-restore` build was reported with 0 errors and 0 warnings on this HEAD; no new build was run in this documentation hop.

No production or test files changed in this hop. Remaining external input is the same-`AttemptId` accepted tuple for canonical BIR, boundary, source, effect-map and image bytes with exact lengths/SHA pins, plus Host custody/lease/budget, Deployment codec closure and `TargetMemoryProfileV1`. Acceptance remains NotRun; WinUI and restore remain excluded. Nearest result is admission tuple verification followed by one clean consumer build under an uncontended workspace.

FG-05/06 addendum 40: explicit envelope comparison and pre execution gate order recorded. Core Release evidence is 0 warnings/0 errors on `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`, while semantic success remains blocked by source provenance reconciliation. Proposed/Blocked, acceptance NotRun.

FG-05 FU second-hop build evidence reconciliation `fg05-fu-build-confirmed-mapping-20261229-23`: documented Count correction, mapping checks and separate digest domains. Handoff contains both a later reported 0 error/0 warning Core build and earlier lock evidence, so this analytical hop keeps Proposed/Blocked and assigns no new BuildConfirmed status. Reported semantic refusal is source digest provenance before candidate publication. Next owner Core Semantic/FG-04 supplies the source digest contract and same-attempt pins. No test request added.
### FG-S01…S08 · Studio boundary second-hop reconciliation · 2026-12-29

Studio e407da8fa3ee34dc97f8df731c7cfbe50d7226f9 remains a parse-only optional consumer of Core dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a; HardwareBridge is c603dabee94d6968bdd13f5d2a788d882c6e8bcf. StudioCoreEffectMapDraftReadResult preserves typed semantic refusal, CandidateOnly and CapabilityAvailable=false; StudioCoreSourceTextDraft keeps raw source digest/BOM/span semantics separate from canonical BIR and boundary hashes. Core SemanticBirAdmission remains internal, and the Studio project has no direct Core or WinUI reference.

Build evidence remains contradictory under concurrent edits and lock state, so this record does not assign BuildConfirmed. No tests, build or restore were run in this analytical hop. External facade versioning, codec closure, Host custody/pins/budget and TargetMemoryProfileV1 remain open inputs.

Next pool: P0-SEM1/SEM2-RETIREMENT-INTEGRATION.

FG-05 FU source digest second-hop record `fg05-fu-source-digest-review-20261229-24`: source SHA is propagated from effect origins, hashed from exact source bytes and checked across all four effects. No adapter defect or production edit was found. Build evidence remains mixed in concurrent handoff records, so BuildConfirmed is not assigned. Next owner Core Semantic/FG-04 supplies the accepted source digest contract and same-attempt pins. No test queue entry was added.

FG-05/06 addendum 41: gate order and explicit envelope comparison rechecked at Core HEAD `044f639308f7739088d0f5381fd4d5601baa1a18`. Prior build evidence belongs to the earlier HEAD and is not promoted. Proposed/Blocked, acceptance NotRun.
### FG-S01…S08 · source digest policy reconciliation · 2026-12-29

Studio revision 34c61b82b0391f52883dd4a6af7d90b06a2b75b3 aligns source decoding with Core revision 044f639308f7739088d0f5381fd4d5601baa1a18. The helper requires lowercase digest pins and non-empty decoded source text while preserving raw-byte SHA, optional single BOM stripping, strict UTF-8 and UTF-16 span checks. The integration boundary remains parse-only and capability false. HardwareBridge revision is c603dabee94d6968bdd13f5d2a788d882c6e8bcf.

This analytical hop ran no tests, build or restore. Core build evidence remains unconfirmed under concurrent lock/edit state. The external versioned facade, codec closure and Host custody/pins/budget remain open.

Next pool: P0-SEM1/SEM2-RETIREMENT-INTEGRATION.

### FG-03 second-hop scheduler gate review · `fg03-step-scheduler-gates-20261229-28` · SourceReviewed / BuildConfirmed / Proposed

Editor Codex `/root`. Core HEAD `044f639308f7739088d0f5381fd4d5601baa1a18`. Reviewed `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStep.cs` and `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStepSchedule.cs`. Admission and source digest gates fail closed before reader execution, ProcessOp evaluation, schedule certificate/calendar and retirement/candidate publication. Normal retirement retains `PC=0103`, `13T`, ordered effects, three reads, one write and immutable memory.

No production files changed in this cycle. Supplied Core Release `--no-restore` evidence is `0 errors / 3075 warnings` on this HEAD; no new build was run. Remaining external input is the same-`AttemptId` accepted tuple for canonical BIR, boundary, source, effect-map and image pins, Host custody/lease/budget, Deployment codec closure and `TargetMemoryProfileV1`. Acceptance remains NotRun; WinUI and restore remain excluded. Nearest result is tuple verification followed by an uncontended consumer build.

FG-05/06 addendum 42: current revision `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397` and caller inputs recorded. Explicit envelope and all pre execution gates remain source verified. Proposed/Blocked, acceptance NotRun.

FG-05 FU second-hop source provenance record `fg05-fu-source-provenance-20261229-25`: Count guard, four effect source SHA equality, exact source byte hashing and separate digest domains were reviewed. No production change was needed. Build evidence remains unconfirmed under concurrent lock/edit history. Next owners are Core Semantic/FG-04 for source pins, Host for custody and Target/Memory for `TargetMemoryProfileV1`. No TEST_TODO entry added. Proposed/Blocked.
### FG-S01…S08 · source helper alignment · 2026-12-29

Studio 34c61b82b0391f52883dd4a6af7d90b06a2b75b3 matches Core 044f639308f7739088d0f5381fd4d5601baa1a18 for source digest and decoding rules. HardwareBridge remains c603dabee94d6968bdd13f5d2a788d882c6e8bcf. The boundary stays parse-only and capability false. No tests, build or restore ran; WinUI remains excluded. External facade, codec closure and Host custody/pins/budget are open.

Next pool: P0-SEM1/SEM2-RETIREMENT-INTEGRATION.

### FG-03 second-hop retirement gate review · `fg03-step-retirement-gates-20261229-29` · SourceReviewed / BuildConfirmed / Proposed

Editor Codex `/root`. Core HEAD `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. Reviewed `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStep.cs` and `C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\PinnedStepSchedule.cs`. Optional admission and source digest gates fail closed before reader execution, ProcessOp evaluation, schedule certification and retirement publication. Normal retirement retains `PC=0103`, `13T`, ordered effects, three reads, one write and immutable memory.

No production files changed in this cycle. Supplied Core Release `--no-restore` evidence is `0 errors / 3075 warnings` on this HEAD. Remaining external input is the same-`AttemptId` accepted tuple for canonical BIR, boundary, source, effect-map and image pins, Host custody/lease/budget, Deployment codec closure and `TargetMemoryProfileV1`. Acceptance remains NotRun, WinUI and restore remain excluded. Nearest result is tuple verification followed by an uncontended consumer build.
### FG-S01…S08 · current source boundary review · 2026-12-29

Core 17eb9964f97a3107f9c44ea5a0f1ed4a77e09397, Studio 34c61b82b0391f52883dd4a6af7d90b06a2b75b3 and HardwareBridge c603dabee94d6968bdd13f5d2a788d882c6e8bcf remain aligned for source digest and decoding policy. Studio stays parse-only with capability false. The external facade, codec closure and Host custody/pins/budget remain open. No tests, build or restore ran in this documentation hop.

Next pool: P0-SEM1/SEM2-RETIREMENT-INTEGRATION.

FG-05/06 addendum 43: pre execution refusal sequence and next caller inputs recorded at Core HEAD `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. Acceptance remains NotRun and build evidence is not promoted without a build at this revision.

FG-05 FU Count and digest review `fg05-fu-count-digest-review-20261229-26`: reviewed the four-operation Count guard, source provenance and independent canonical, boundary, image, source and effect-map domains. Preceding owner reports Core Release `--no-restore` with 0 errors and 0 warnings on HEAD `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. This hop ran no build or tests and leaves status Proposed/Blocked. Next owners are Core Semantic/FG-04, Host, Deployment and Target/Memory.

FG-AUD-29 scheduler stage proposal rechecked at Core HEAD `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. Current public `EvaluateStepScheduleCandidate` still rebuilds/executes through its existing path and has no opaque stage-handle overload. Proposed future internal consumer takes `AdmittedStepStage` plus schedule timing/profile inputs, placed after local admission context checks and before interpreter/certificate. The stage must bind AttemptId, PC, A and image digest and carry admitted boundary, projection, identity evidence and retirement. FG-04 owns the type. Consumer is not implemented or ready until that type is delivered. Proposed/Blocked.

FG-AUD-29 stage consumer implemented at Core HEAD `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. `PinnedStepSchedule.cs` preserves the public legacy signature and adds an internal `AdmittedStepStage` overload. Both converge on `CreateScheduledStep` for schedule intent, serial candidate and calendar checks. Stage path checks expected AttemptId, PC, A and image SHA, then uses stage boundary, mapping, retirement and Step digest inputs without frontend recompilation or interpreter invocation. No production caller is present and no runtime result is claimed. Prior Core Release build reported 0 errors and 1085 warnings. Tests and restore were not run.

Next open pool: FG-AUD-29/33 caller integration. Scheduling needs an internal caller to issue and consume the same stage in one attempt. Proposed/Blocked.

FG-AUD-33 Step caller note, `PinnedStepAdmittedSchedule.cs`, Core HEAD `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. The internal `EvaluateAdmittedStepSchedule` calls `AdmitStepStage(...)` and then `EvaluateStepScheduleCandidate(AdmittedStepStage, expectedAttemptId, expectedPC, expectedA, expectedImageSha256, ...)`. It pins one copied 65536-byte image and bounds normal interrupt/halt state. Source review confirms these call signatures and the fail-closed null-stage path. This file has no confirmed build result. Runtime and wiring to `HardwareCompiler.CompileAsync` or a Host caller are not established. Next input is a production CompilePipeline/Host call site with approved artifact bytes and pins, followed by allowed build/runtime evidence.

FG-03 second-hop digest-domain reconciliation · `fg03-stage-source-digest-reconcile-20261229-30` · SourceReviewed / Proposed / Blocked

Editor Codex `/root`. Core HEAD `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. Rechecked the current working tree in `SemanticBirAdmission.cs`, `PinnedStepSchedule.cs` and `PinnedStepAdmittedSchedule.cs`. On the stage path, `AdmittedStepStage.Issue` compares `pins.SourceSha256` to `context.StepRawSourceSha256` (raw captured-byte pin); separately, `context.StepSourceDigest` is carried into `stage.StepSourceDigest` and passed to `CreateScheduledStep` for schedule intent. These domains are not required to equal. The internal stage consumer also checks expected AttemptId, PC, A and image SHA before common schedule/certificate/calendar construction.

The public legacy overload remains unchanged and still checks `semanticPins.SourceSha256 == step.SourceDigest`; this is legacy behavior, not evidence that the new raw pin equals the resolved digest. No compatibility decision or authorized legacy change was supplied. Older notes in this file describing a raw-pin-to-resolved-digest comparison for the stage path are superseded by this scoped correction. No production code changed in this hop.

Build evidence was not rerun: the scoped stage record reports the prior Release `--no-restore` build as 0 errors / 1085 warnings; the FG-04 record independently reports 0 errors / 0 warnings for its local slice. This documentation hop does not reconcile those reports into a new build claim or runtime/integration evidence. Tests and restore were not run; WinUI remains excluded.

Next open pool: FG-AUD-29/33 caller integration. Owner: Scheduling for a production caller that issues and consumes this stage; FG-04/Core Semantic for the admitted tuple and digest contract; Host for same-attempt custody/lease/budget. Missing input: approved same-attempt raw capture and resolved Step digest inputs with live caller custody, followed by one uncontended consumer build. Nearest verifiable result: a caller review proving the same stage and expected AttemptId/PC/A/image reach the internal consumer before candidate publication.
FG-AUD-33 Step review at Core HEAD `198c85197cdff866c204d2b894fb54ea04edba0e`. `PinnedStepAdmittedSchedule.cs` exposes one internal `EvaluateAdmittedStepSchedule` caller for admission and scheduling. `ScheduledStepCandidate` contains retirement and schedule. `HardwareFrontendStages.CompileAsync` consumes `HardwareFrontendResult.CandidateDesign` (`HwDesign?`) via validation. A conversion and production caller remain open. Frontend/materializer owns bounded Step stage to HwDesign conversion with refusal on unsupported memory or missing pins. Orchestration owns the CompileAsync path, Host supplies approved artifacts and authority. Next result is one accepted stage reaching HWIR validation or a bounded refusal. Build and runtime of the new caller remain unconfirmed.

FG-AUD-33 materializer contract slice, Core HEAD `198c85197cdff866c204d2b894fb54ea04edba0e`. The missing contract must preserve four ordered memory effects (fetch, low read, high read, accumulator write), a 65536-byte initial image with its SHA, the resulting immutable retirement, and target timing inputs required by schedule validation. Reader approval must precede materializer admission, materializer must precede orchestration `HardwareFrontendStages.CompileAsync`, and Host custody plus artifact pins must precede both. Owners are Core Semantic/FG-04 for reader proof, frontend/materializer for BIR-to-HWIR mapping, orchestration for `HardwareRootCompilation`, and Host for authority. No shared DTO or production source changed in this turn.

FG-AUD-33 correction, Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2`. Source review shows `ComposeProcessOp` retains one state commit, whereas `AdmittedStepHwirMaterializer` delegates to `BehavioralFunctionHwirMaterializer`, which refuses any state commit. This wrapper therefore does not materialize the composed STA boundary. The transaction FSM supports register banks up to 64 elements; the executable RAM profile is limited to 4096 elements, below the 65536-byte image. Frontend/materializer owns effectful BIR to HWIR and full-address-space memory lowering. The next verifiable result is an accepted same-boundary HWIR candidate with four ordered effects and retirement, or an explicit refusal. Runtime, RTL and integration remain NotRun. This correction is source review only.

FG-AUD-20/21 scheduler profile gate review · `fg-aud-20-21-retirement-profile-gate-20261229-31` · SourceReviewed / Proposed / Blocked

Editor Codex `/root`. Core HEAD `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. `PinnedStepSchedule.CreateScheduledStep` now refuses a timing profile after calendar verification when `schedule.RetirementCycle` differs from `StepStaScheduleV1.ExpectedRetirementCycle` (13). This bounds the scheduler to the STA retirement contract while retaining the existing dependency graph and memory calendar checks for one shared resource, ordered reads and write, latency, issue interval and zero wait.

The change does not establish a Target/Memory contract. An owner-approved `TargetMemoryProfileV1` with latency, port, outstanding request, ready/valid, write-commit and reset/cancel semantics remains absent. No production caller, runtime result or integrated status exists. This turn ran source review and `git diff --check` only. Tests and restore were not run, and WinUI remains excluded.

Next open pool: FG-AUD-20/21 profile integration. Owner: Target/Memory supplies `TargetMemoryProfileV1`, then Scheduling consumes it at the existing `CreateScheduledStep` boundary. Missing input is the approved versioned profile and same-attempt artifact tuple. Nearest result is a profile-backed schedule candidate whose retirement and calendar checks pass.
FG-AUD-29/33 scheduler identity envelope gate · `fg-aud-29-33-boundary-identity-gate-20261229-32` · SourceReviewed / Proposed / Blocked

Editor Codex `/root`. Core HEAD `198c85197cdff866c204d2b894fb54ea04edba0e`. `PinnedStepSchedule.cs` now refuses before semantic reader and execution when `ProcessOpReaderSuccess` has an empty `BoundaryIdentity`, anything other than four ordered effects, incorrect `fetch/read-low/read-high/write-accumulator` kinds, invalid `mem_v0` and `mem_v1` versions, or an image SHA different from the scheduled projection. The existing comparison between two supplied reader successes remains in place. The hash formula remains owned by the ProcessOp reader contract.

No shared schema, Host path, tests, build or restore changed in this documentation turn. Runtime and Integrated status remain unproven. WinUI remains excluded.

Next open pool: FG-AUD-29/33 caller integration. Scheduling owns the caller and FG-04 owns the accepted reader result. The missing input is one same-attempt admission result with a valid boundary identity envelope and approved TargetMemoryProfileV1.
FG-05 FU source review · fg05-source-effect-id-guard-20261229-33 · SourceReviewed / NotRun

Editor Core/FU. At Core HEAD 198c85197cdff866c204d2b894fb54ea04edba0e the owned CreateReaderAddressMapping loop adds rejection of blank or NUL-containing SourceEffectId. The upstream reader already rejects invalid identities; this adds a local guard for direct adapter use. Existing four-occurrence, SSA, version and boundary digest checks remain. No new proof of canonical source identity, runtime execution or integration is established. Tests and build were not run.

FG-AUD-29/33 caller gap review, Core HEAD `198c85197cdff866c204d2b894fb54ea04edba0e`. Existing Core components are `SemanticBirAdmission.AdmitStepStage`, `PinnedStepAdmittedSchedule.EvaluateAdmittedStepSchedule`, `AdmittedStepHwirMaterializer.Materialize`, and `HardwareFrontendStages.CompileAsync` consuming `HardwareFrontendResult.CandidateDesign`. No production caller currently supplies the full same-attempt tuple from Host. Missing inputs are Host custody and live lease values, approved canonical/boundary/source/effect-map/image pins, and TargetMemoryProfile/timing inputs. Core Semantic/FG-04 owns reader admission, frontend/materializer owns BIR-to-HWIR mapping, orchestration owns `HardwareRootCompilation`, and Host owns authority and custody. Status remains Proposed/Blocked. The next verifiable result is one accepted stage reaching HWIR validation through an explicit caller with bounded refusal on missing inputs.

FG-03/29 scheduler guard review, Core HEAD `198c85197cdff866c204d2b894fb54ea04edba0e`. `PinnedStepSchedule.cs` now refuses a reader envelope unless it has boundary identity, four effects in fetch/read-low/read-high/write-accumulator order, mem_v0 inputs, mem_v1 output, and frozen image SHA matching the scheduled image. The admitted stage gate also requires `NextPc=0x0103`, 13 cycles, three reads, four projection effects and a 65536-byte next image. The final schedule gate checks the expected retirement cycle after calendar validation. Runtime qualification remains NotRun.

FG-03 scheduler retirement review · `fg03-schedule-retirement-units-20261229-34` · SourceReviewed / Proposed / Blocked

Editor Codex `/root`. Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2`. Current `PinnedStepSchedule.cs` retains the admitted-stage gate for matching AttemptId, PC, accumulator, image SHA, architectural `Retirement.Cycles == 13`, three reads, four projection effects and a 65536-byte next image. The previous `NextPc == 0x0103` assertion and calculated `schedule.RetirementCycle == 13` comparison are removed. A fixed next PC assumes a particular caller PC, while schedule cycles are timing units and are not proven equal to architectural T-states. Canonical and source digest gates, boundary and mapping digest joins, and `CheckMemoryCalendar` feasibility remain.

This review establishes only source behavior. Target profile provenance and runtime qualification remain NotRun. The nearest open pool is owner-approved Target/Memory profile integration into the scheduling boundary, followed by a profile-to-calendar source review.
FG-03 pinned normal STA retirement postcondition review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun

`PinnedStep.cs` checks interpreter output before publishing `StepRetirement`: wrapping `PC+3`, 13 T-states, reads at PC/PC+1/PC+2 matching the copied input image (opcode must be `0x32`), little-endian target from operand reads, and one write of the caller accumulator. It scans the full next image and requires all bytes unchanged except the target byte. It also checks four ordered effect IDs and `mem_v0` inputs with `mem_v1` output on the write. This is a source-level postcondition on interpreter output; independent BIR semantic admission and runtime verification remain NotRun.


FG-03 stage canonical join review · Core HEAD `31eb4ed112b3aa4ff78320e9871795b5d60ef5b6` · SourceReviewed / Proposed / Blocked

The current `PinnedStepSchedule.cs` stage consumer hashes `MemoryBoundaryCheckpointCodec.Encode(stage.Boundary, token)` and compares it with `stage.CanonicalBirSha256` before `CreateScheduledStep`. The reviewed `SemanticBirAdmission` path first hashes the exact canonical snapshot against `pins.CanonicalBirSha256`, decodes it, then requires byte-for-byte equality with `Encode(boundary)` before issuing the stage. Under this current admission contract, the scheduler comparison uses the same canonical bytes and does not reject a different accepted canonical serialization. Cancellation is passed into both codec calls and propagates before candidate return. Admission and identity failures remain bounded `InvalidDataException` refusals before scheduling.

This is source review only. No tests, build or restore ran. Target profile provenance, Host custody and runtime remain NotRun. Proposed/Blocked is retained.

Next open pool: FG-03 target timing integration. Target/Memory must provide an approved versioned profile with descriptor identity and raw SHA/provenance, memory width/range, clock/reset and sampling edge, ready/valid semantics, read and write latency, port/outstanding limits, issue interval, stall and payload stability bounds, write receipt, reset/cancel, drain/flush, epoch and race rules, and backend visibility. Scheduling can then join those pins to this same admitted stage and calendar.
FG-03 Turn 2 review · `fg03-prepared-admission-overload-review-20261229-35` · SourceReviewed / Proposed / Blocked

Core HEAD `31eb4ed112b3aa4ff78320e9871795b5d60ef5b6`. `PinnedStepAdmittedSchedule.cs` adds an overload that calls the prepared `AdmitStepStage(attemptId, sources, PC, A, image, out stage, token)`, snapshots one 65536-byte image, hashes it, then passes that stage and the same expected attempt inputs to the stage scheduler consumer. It requires explicit memory and FU profile objects and refuses missing/refused stages. The overload does not receive Host custody or lease inputs and does not establish target profile provenance. The existing artifact-bytes overload remains present and unchanged by this addition. `rg` found only the two declarations in the source tree, so neither overload has a production caller and штатная production reachability is unproven.

This review ran no tests, build or restore. Proposed/Blocked, runtime and acceptance NotRun remain.

Next Turn 1 pool: connect the prepared overload to an existing production Core caller after identifying an owner-approved caller input carrying AttemptId, PC/A/image, compiler-derived source context, memory/FU timing and target profile pins. Host custody/lease and Target/Memory profile are still missing inputs. First inspect `HardwareFrontendStages.CompileAsync` and its `HardwareFrontendResult` producer, then determine whether an additive caller can pass the same stage without a second frontend or interpreter evaluation.
FG-03 explicit-artifact scheduler guard review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / NotRun

The local `PinnedStepAdmittedSchedule.cs` diff rejects an empty attempt and absent memory timing or functional-unit profiles before explicit-artifact admission; non-null inputs do not establish profile approval or provenance. A production source search found no caller of either internal `EvaluateAdmittedStepSchedule` overload beyond their calls to `EvaluateStepScheduleCandidate`. The existing public scheduler accepts caller-supplied snapshot and profiles, but the reviewed call graph does not establish a production provider of real PC/A/65536-byte image or approved target timing. Runtime and build for this diff remain NotRun. Next: Core runtime/frontend integration supplies a real snapshot and admitted artifact; Target/Memory supplies independently approved timing/resource profiles and their provenance; Scheduling joins them without synthesizing runtime state during compilation.

FG-03 runtime caller boundary · Core `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / NotRun. `PinnedStep.TryEvaluateStep` and `PinnedStepSchedule.EvaluateStepScheduleCandidate` are consumer APIs: each receives PC, accumulator, memory and three `HardwareBindingSource` values from its caller. The searched Core production source contains no CPU snapshot provider or external call to the internal admitted scheduler. Nearest owner is Core runtime/frontend integration, with `PinnedStep.cs` and `PinnedStepAdmittedSchedule.cs` as consumer boundaries; Target/Memory owns approved timing/resource provenance. Next implementation input is a real runtime capture API returning a coherent PC/A/65536-byte image and interrupt/halt/delay state, plus source bindings and approved profile identity; connect that actual caller to admitted scheduling once supplied. No build, test or runtime proof in this review.

FG-03 runtime helper review · Core `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / NotRun. `InspectCpuRuntimeSnapshotCapability` in `PinnedCpuRuntimeSnapshot.cs` has no production caller and always returns `FG03-SNAPSHOT-UNAVAILABLE` for a nonempty attempt; it is an inert refusal probe, not a snapshot provider. `TryEvaluateStep` is likewise only a consumer API in searched Core production source. Next owner is the emulator runtime that owns `Cpu` and `Memory`: provide one coherent snapshot under its actual synchronization/version invariant, including PC, A, all 65536 bytes and interrupt/halt/delay state. Scheduling then consumes that snapshot with source bindings and approved target profiles. No production edit, tests, build or restore in this review.

FG-03 caller-readiness recheck · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / Proposed / Blocked

At this HEAD, `PinnedStepAdmittedSchedule.cs` has two internal `EvaluateAdmittedStepSchedule` declarations and no production call site in the searched Core source. The current working diff adds early refusal for an empty AttemptId and missing memory/FU timing inputs on the prepared-stage overload; the explicit-artifact overload also refuses missing timing inputs before copying the image or attempting admission. These are input guards only: the timing objects and scalar values are still supplied by the caller, with no approved TargetMemoryProfileV1 provenance. Source search found no `TargetMemoryProfileV1` or `TargetMemoryProfile` declaration in Core source. Therefore caller readiness and target timing approval remain unestablished; runtime, acceptance and build evidence for this working diff remain NotRun. No production files were changed in this review.

Next open pool: FG-03 caller/profile integration. Core runtime/frontend integration must supply a coherent same-attempt CPU capture and call the admitted scheduler; Target/Memory must provide an approved versioned timing/resource profile and provenance. Nearest verifiable result: source review of one actual caller passing the same AttemptId, PC/A/image and admitted stage with profile pins, followed by a selective `--no-restore` build when permitted.
### FG-06 banked HWIR v0.2 strict reader blocker · SourceReviewed / Blocked

At Core `e2b5fd515e62844445aebc4d8a49bd9daffa71b4`, `HardwareIrStructuralPreflight.Check` accepts only `hwir/v0.1` and returns `HWI0100` for v0.2; a banked RAM node under v0.1 returns `HWI0107`. The v0.2 codec and `BankedRamValidatedDesignReaderV2` exist, but the reader cannot produce strict acceptance through the current validator.

Even if structural preflight admitted the schema, the semantic transition contract remains incomplete: `HwBankedRam1R1WNode` carries 16×4096 geometry, port names, collision mode and initial banks, but does not define registered read-data initialization, disabled `ReadEnable` behavior, or exact edge ordering for read/write collisions, including `NoChange`. The strict validator's `HwValidatedDesign` digest currently uses the v0.1 `CanonicalHwirCodec`, which cannot serialize this banked node. A v0.2 validator/digest consumer contract is also required.

Current source hashes: preflight `443F81ED543CD062E0EC59FA70FE372B8E7C5B16BF1978FC4D9C6A2FEDD4A601`; semantic validator `CA80F4DE242CD39848031EAAB62AE00631B82222FF9C84AB2F370763D7714203`; v0.2 codec `B0DD0203E2B0F81156FEFD62EFECECFE496FB4080E30CCAF047A6941373E7652`; v0.2 reader `63D3A0CBD56ABC20CFD8CCF05A753F04AF56198B58207B9613F695040D6F65A4`.

Owner/input: HWIR semantic owner must approve a versioned banked-RAM transition profile and canonical digest/serializer-consumer contract. Nearest checkable result is strict validator support preserving v0.1 behavior, followed by reader test vectors, then BIR→HWIR mapping and RTL. This status is SourceReviewed / BuildNotRun / Blocked; no RTL proof or qualification is claimed.

FG-05/06 scheduler diagnostic recheck · `fg04-origin-files-fg06-rom-scheduler-diagnostic-e2b5fd51-20261229-01` · negative diagnostic Pass / positive schedule Blocked, NotRun

FG-05 source review at Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`, `Cpu8080P0StaScheduleInput.cs` SHA-256 `B2C950630B6D272759626B8F7A725B36DFA91C21E748EE355783EBCEDE86D05F`. `GetSerialNextPcProfile` refuses default or empty operations before resolving PC binding. It uses existing resource rows and creates no capacity or timing. Build and positive candidate remain NotRun for this change.

At Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4`, the focused `--fg05-scheduler-diagnostic` command exited 0 and verified the exact refusal `Operation 'step.next-pc' names an unknown resource.` with no candidate returned and no resource row synthesized. Test fixture `Fg05_06SemCurrentChecks.cs` SHA-256 is `B9D1DDBAA3BC901C7B1F839E00DCF57802179BF4124A833FCAC6BFD2F08E320E`; CWINT06 output DLL SHA-256 is `22F40CA370A7FBD5C759FE9B6C3F4202DEF1DF3109449E5401B056BE8384496F`. The TEST_TODO entry records stable owner hashes: `Cpu8080P0StaScheduleInput.cs` `CC3BC36DFA2C00CB05065E4CF39094C67098BFEFC24F772179564481782227B0`, `PinnedStepAdmittedSchedule.cs` `DC8FE9E72E1AD54E707559EB41209C56226A73B3031293BCF7E09612D2288061`, `StepMemoryBirProjection.cs` `E427806FA59CC6B3F966209FA981D476BE2F4E7FBDF066C6576AFEA8D869FEA5`, `SemanticBirAdmission.cs` `D017E64295D6238D306A19DAF8BF8644155B080C4E13E2002584C7C92EC09075`, and `ProcessOpSourceBinding.cs` `CC7C90E9151E35203CA0388F53BD161A446EC25E97BB0185C5F0F476A08A76E1`.

This confirms the bounded negative diagnostic only. Positive serial candidate/integration remain Blocked/NotRun; target acceptance remains NotRun. Caller/FU profile owner must supply the same-AttemptId `nextPc.RequiredResourceId` and matching `ScheduleResourceCapacity`. Target/Memory separately owns the approved timing artifact. Next check: with those approved inputs, verify the resource binding and produce a positive serial candidate for the accepted stage.

### FG-06 admitted STA materialization blocker · SourceReviewed / BuildNotRun
AdmittedStepHwirMaterializer.cs at Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609` (working SHA-256 `0E803764484AAAB3B2454CF5E77CBEFBA4DAF3D48A64B838E27C08D8C832F5B9`) now refuses after identity checks. The former scalar fallback could not preserve the admitted 64 KiB RAM image or exact ordered fetch/read-low/read-high/write effects and their source/BIR/effect pins; the refusal emits no validated HWIR.

The HWIR semantic owner still needs an approved memory transition profile and canonical digest contract, including banked-v0.2 semantics already recorded above. Next result: strict validator support and a materializer that preserves the admitted effects/pins before focused reader vectors and BIR→HWIR mapping. The prior BuildConfirmed compilation applies only to SHA-256 `4709E08735201DCB404208AACEA1122A36842FB3AA8194696F80DAEE91295AB5`. Current source changes reject null or whitespace target IDs before materialization. Acceptance scenarios, validated HWIR, runtime and RTL remain NotRun.
### FG-06 · validator refusal review · SourceReviewed / Blocked

Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`. `HardwareIrStructuralPreflight.Check` returns `HWI0110` and `WellFormed=false` for v0.2. The v0.1 branch retains its checks, including `HWI0107` for banked nodes and `HWI0100` for other unsupported schemas. `BoundedHwirSemanticValidator.ValidateCore` returns refusal when preflight fails, before creating `HwValidatedDesign`. This conclusion comes from source review only. No tests, build or restore ran.

Current SHA-256 values are preflight `388CADA8A810D7FCD8846AE333106C8AB0F0B5DB0499CBE41CE35BDEEBC4D510`, validator `CA80F4DE242CD39848031EAAB62AE00631B82222FF9C84AB2F370763D7714203`, codec `16C2DBD74BE5AAD04142BCF789558C07B695A39D9468935DADC0BB8330450E47`, reader `63D3A0CBD56ABC20CFD8CCF05A753F04AF56198B58207B9613F695040D6F65A4`. Prior build evidence does not cover this refusal change.

The HWIR semantic owner must establish registered read initialization, disabled read behavior and edge ordering for collision modes including NoChange, together with the v0.2 digest/serializer consumer contract. Next is strict validator support, then reader acceptance vectors and BIR→HWIR mapping. RTL and qualification remain NotRun.
### FG-06 · cancellation and RAM semantics review · SourceReviewed / Blocked

At HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`, working preflight SHA-256 is `4A067AF30B69992FFD10C709C27EBFEF9D18C731966568DCA405D182477E02A7`. The local change checks cancellation before returning `HWI0110` for v0.2. Validator SHA `CA80F4DE242CD39848031EAAB62AE00631B82222FF9C84AB2F370763D7714203` returns refusal on failed preflight before digest creation.

The v0.1 bounded RAM emitter initializes read data to zero, holds it when read enable is low, and suppresses the read update on same-address enabled writes for NoChange. This establishes emitter behavior for v0.1 only. The v0.2 semantic contract and digest consumer remain unresolved. Source review only; tests, build and restore NotRun. Next: HWIR owner contract followed by strict validator support.
# FG-06 codec digest review · SourceReviewed / BuildNotRun

Core `7fc648c02ea5a2734fab697ee6d76716825d6609`, codec SHA `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`. `ReadCanonicalDigest` checks v0.2 and decodes canonical bytes before hashing with the v2 prefix. Semantic admission and consumer integration remain open. Earlier build evidence applies only to earlier hashes. Next: versioned digest contract and consumer readiness.
### FG-06 · candidate digest review · SourceReviewed / BuildNotRun

At HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`, `CanonicalHwirCodec.MatchesCandidateDigest` checks cancellation and accepts only `hwir/v0.2`, returning `HWI0401` for unsupported versions. It delegates to `BankedRamDesignCodecV2.ReadCanonicalDigest`, which decodes canonical bytes before hashing with the v2 domain. The expected digest comparison uses ordinal equality. Source search found no production caller of `MatchesCandidateDigest`. The v0.1 digest path is unchanged. Strict semantic admission remains blocked.

Current SHA-256 values are `53DB49C233E71964E07EE2128BDDA0CA7FDD2C63F846C638CD14D9DBC6DE273A` for CanonicalHwirCodec and `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159` for BankedRamDesignCodecV2. No build, tests or restore ran. Next is a reader consuming an independently expected digest, followed by the agreed banked RAM semantic profile and strict validation.
### FG-06 · pinned candidate reader · SourceReviewed / BuildConfirmed

Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`, reader SHA `B72CA3F3A60175BA84ABFD65EBCF9C3C3D3B5FAF5C1A98F50E6AD619F087F493`. The new overload checks the supplied digest format and canonical candidate bytes before calling strict validation. Missing or mismatched pins return HWI0406 without a validated design. The original overload remains available. Matching pins still reach HWI0110 for v0.2. The caller must obtain the expected digest independently.

Production HWIR Release --no-restore build at Core `7fc648c02ea5a2734fab697ee6d76716825d6609` passed with 319 warnings and 0 errors. The preflight graph had 2 production projects and 2 net11.0 assets, SDK 11.0.101, RID unset, no tests or WinUI. Stable before/after SHA-256 values were reader `B72CA3F3A60175BA84ABFD65EBCF9C3C3D3B5FAF5C1A98F50E6AD619F087F493`, codec `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`, canonical `53DB49C233E71964E07EE2128BDDA0CA7FDD2C63F846C638CD14D9DBC6DE273A`, and structural preflight `4A067AF30B69992FFD10C709C27EBFEF9D18C731966568DCA405D182477E02A7`. This confirms compilation only.

Acceptance remains NotRun. Next is source-linked reader coverage, followed by the HWIR owner's transition and digest contract for strict admission.
FG-03 oracle bridge review, Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`, working `AdmittedStepOracleBridge.cs` SHA-256 `72E322590EE4A249B6199C5C81E846B3EBF6E91334CD8F5C95FA14177DD49D44`. SourceReviewed / BuildNotRun for this change. `Compare(PinnedStaOracleResult, attempt)` requires source and effect-map pins and checks attempt identity through the existing comparison path before comparing the supplied expectation with the retirement. Cancellation propagates; missing expectation or pins refuse with `FG-STA-INPUT`. The existing path also recalculates STA from candidate artifacts before the supplied comparison. No independent provenance or Host custody is established by the public result type. A caller holding approved expectations is still missing. Runtime and qualification remain NotRun.
FG-03 oracle bridge follow-up at Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`, working SHA-256 `D8F6CBE13D00A5563AAC38C0745D8A737D64F04E04A56C6A78AE0FC034B617C5`. SourceReviewed / BuildNotRun. The supplied-expectation overload now checks artifact integrity directly before `RequireMatch`, without calling the candidate-derived oracle. Validation is duplicated in the legacy path and can drift. Caller expectation provenance and Host custody remain unverified. Runtime and qualification remain NotRun.

FG-03 · BuildConfirmed (compilation only). At Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`, Frontend.Roslyn Release `--no-restore` exited 0 with 0 errors and 1120 warnings. SDK 11.0.101, 9 production assets, no test or WinUI graph edge. Stable before/after SHA-256 values were `94F994904CFCBE04D5F7C6C2F467FAE1BDBEA5892863582028A51F4439FA13EE` for PinnedStep and `D8F6CBE13D00A5563AAC38C0745D8A737D64F04E04A56C6A78AE0FC034B617C5` for AdmittedStepOracleBridge. Other source files were not individually hashed for this build. Runtime and qualification remain NotRun. Next: an independently held expected snapshot caller.

FG-03/04 explicit artifact entry · SourceReviewed / BuildNotRun. Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`, PinnedStep SHA-256 `D3A66ABC559E1DC0BBDAEDD610C127EE16BBBDD1401A3D6C516C9396675FFF64`. Public EvaluateAdmittedStepAttempt forwards caller bytes and public StepMemorySemanticReaderPins with the same AttemptId to the proof-bearing overload, using a private image copy. Guards and stage identity/PC/A checks precede publication, with cancellation checked before return. Caller provenance and coherent Host snapshot remain unverified. Runtime and qualification NotRun. Next: actual Host caller with independently held artifact pins and coherent snapshot.

FG-03/04 explicit artifact overload · BuildConfirmed for compilation only. Core HEAD 7fc648c02ea5a2734fab697ee6d76716825d6609. Frontend.Roslyn Release --no-restore exit 0, 0 errors, 1120 warnings. SDK 11.0.101, net11.0, RID unset, 9 production assets with no WinUI/test project in the assets graph. Before/after SHA-256 matched: PinnedStep D3A66ABC559E1DC0BBDAEDD610C127EE16BBBDD1401A3D6C516C9396675FFF64, SemanticBirAdmission A54724074F62EE13FFD1736FBCE691C371818C2A5CBC0A4CE76C72AB6805A490, StepMemoryBirProjection E427806FA59CC6B3F966209FA981D476BE2F4E7FBDF066C6576AFEA8D869FEA5, AdmittedStepOracleBridge D8F6CBE13D00A5563AAC38C0745D8A737D64F04E04A56C6A78AE0FC034B617C5. Other sources were not individually hashed. Runtime and qualification NotRun. Next: Host caller with independent artifact tuple and coherent snapshot.

### FG-06 admitted memory plan source review · SourceReviewed / BuildNotRun

Plan SHA B6CBA8338E13224F0DDE3A1D0D3C64D93C85E2E29BCC7D999B09E5AA3CB67CE3 has no production caller. It checks operation IDs and increasing order, image lengths and artifact hashes. It does not independently compare read/write values, output image or retirement projection against the input image. Its evidence relies on the admitted stage. No physical lowering or validated HWIR is produced. Next connect plan to materializer with explicit consistency checks or remove it if no useful route exists.
Follow-up source review of preflight SHA `DD5C823775BE30D9AEA9E6670CAFE5D7C7DBD4F9DB1B42F95AA1FD1545F7F2F5` at Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`: null `ram.Contract` is guarded before dereference, and module contract kind/reset/memory/timing, single rising clock, contract-port equality and drive-to-RAM identity are checked. Normal `with` assignment cannot set the get-only `HwBankedRam1R1WNode.Contract` property to null, though reflection or malformed construction paths remain outside that guarantee. `BankedRamPortValidatorV1.Validate` can throw `OperationCanceledException`, which is intentionally not converted to HWI0111. Null `HwClockDomain` elements compare unequal to the expected record and produce HWI0111. The profile clock comparison currently passes `ram.Clock` as expected clock domain, so a separate mismatch between module clock port and profile clock is rejected by port validation. HWI0110 always remains and v0.1 code is outside the v0.2 branch. SourceReviewed only; no tests/build/restore.

FG-NOP-RESULT v1 · SourceReviewed / BuildNotRun. Core HEAD 7fc648c02ea5a2734fab697ee6d76716825d6609, PinnedStep SHA-256 7AC103645896AB8C8C16C41100C9D76AA300BA667598E477A7C1E983D0B2D643. NopStepReaderRequestV1 and NopStepReaderSuccessV1 are additive public records with ImmutableArray fields and nullable write; existing StepRetirement and STA API are unchanged. InspectNopStepReaderV1 always returns FG03-NOP-READER-UNAVAILABLE and does not consume pins or publish success. The success shape is currently unused and lacks construction validation, so it is a proposal surface rather than an admitted result. Cancellation is checked before refusal. Tests/build/runtime NotRun. Next: Semantic/FG-04 and ProcessOp reader owners provide a reachable validated fetch-only result.

FG-NOP-RESULT v1 follow-up · SourceReviewed / BuildNotRun. Current PinnedStep SHA-256 C1B621ECB66395DB56BB3BBE0E15D1396F069855CC11E8FA9140340C79CCDBFA at Core HEAD 7fc648c02ea5a2734fab697ee6d76716825d6609. Request now exposes immutable BIR/source arrays and optional source bindings plus caller-provided hashes. Result type has private construction and only an unavailable factory, so success/refusal union is fail-closed today. Public API is additive and existing positional STA records are unchanged. Byte bounds/content, binding verification and success construction are absent. No semantic admission or provenance claim. Build/runtime/acceptance NotRun. Next: reader owner implements bounded byte/pin checks and success factory.

FG-NOP-RESULT v1 per-path pins · SourceReviewed / BuildNotRun. Core HEAD 7fc648c02ea5a2734fab697ee6d76716825d6609, PinnedStep SHA-256 B21F663109DD645074B7BE586AD4CA1C3DEFF581272096AB29D32BE8E4CBB3B9. Three optional StepMemorySourceFilePin slots are additive. No size, digest, path uniqueness or compilation-binding checks run in this request path; caller values alone do not prove provenance. NOP reader remains unavailable and no success is published. Runtime/acceptance NotRun. Next: semantic reader validates bounded per-path inputs and identity.

FG-03 StepSourceBinding review · SourceReviewed / BuildNotRun. Core HEAD 7fc648c02ea5a2734fab697ee6d76716825d6609, StepSourceBinding SHA-256 30C92AB6F16256C0C883E0CB6ECA0943302C9FD46CC36C8F423A0203BE2ED022. BindProcessEdge checks the pinned Cpu.Step documentation ID and method shape, same Compilation semantic symbol, exact instance ProcessOp(memory, Registers.ProgramCounter) receiver and arguments, unchanged returned local, CoreObjectIdentityAnalyzer edge, nonvirtual private ProcessOp and source call span. Bind still invokes ProcessOpSourceBinding and BindStaDispatch, so the existing opcode 0x32 STA checks remain active. The private/nonvirtual requirement matches the current ProcessOp contract. NOP remains disconnected. SourceReviewed only, BuildNotRun, runtime NotRun. Next: semantic reader or NOP body proof owner.

FG-06 Step to ProcessOp retirement review · Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609` · SourceReviewed / Proposed / Blocked

The current Step path preserves the pinned ProcessOp edge and checks PC+3, 13 cycles, three ordered reads, the accumulator write, the resulting image and four ordered memory effects before publishing retirement. No scheduling production diff was made in this review. A positive schedule remains NotRun because no production caller supplies one AttemptId, an admitted BIR stage and approved resource rows. Next input belongs to Core runtime/frontend and FU profile owners. The nearest check is one caller review showing the same stage and resource rows reaching serial candidate construction.

FG-03 Step pipeline review · SourceReviewed / BuildNotRun. Core HEAD `a38c60859274edb8cab643281dfc66c01ece01dc`, PinnedStep SHA-256 `EE7B969B7312FC0B9A57F5B0F56076417EE800DB2741E89FC6D0080B26620E7B`. `TryReadAndAdmitNopFetchOnly` is the available Step-side seam. It returns a `NopFetchOnlyAdmissionV1` with `CanScheduleSta=false` and `CanMaterializeHwir=false`, preserving the existing STA `StepRetirement` path and its PC+3/13T/effect semantics. No runtime caller or execution AttemptId was observed. Runtime, build and qualification remain NotRun. Next: approved Core reader consumer and one execution AttemptId.
### FG-06 · profile exception hardening review · SourceReviewed / BuildNotRun

Core HEAD `ef42f6d81635301e411a8a00da7bec7e38c02070`. Preflight SHA `855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56` now converts `InvalidDataException` and `ArgumentException` from banked profile checks into HWI0111. Cancellation remains propagated. HWI0110 still blocks every v0.2 strict result, and v0.1 code is outside this branch. This is source evidence only because the hardening change has no dedicated build or runtime evidence. Next pool is owner review of strict semantic profile and accepted-design digest binding, followed by reader acceptance vectors.

FG-03 Turn 2 review · SourceReviewed / BuildNotRun. Core HEAD `ef42f6d81635301e411a8a00da7bec7e38c02070`, PinnedStep SHA-256 `018A6819ED2C94711548FE5E1DF2AA9F2E82F434B24F466DAACB83D616BDE0AC`. `TryCreateNopReaderReadyFacadeV1` is an additive facade over an already admitted fetch-only result. It checks AttemptId, compilation, owner/custody strings, canonical/source bytes, source pin hashes and canonical byte equality. The facade explicitly carries `CanScheduleSta=false` and `CanMaterializeHwir=false`, so it cannot produce STA retirement or HWIR materialization. No production caller was found. Evidence is source-level only. Build, runtime and qualification remain NotRun. Next: owner of the Core reader consumer must supply one caller and execution AttemptId.

FG-05 scheduler retirement guard · SourceReviewed / Proposed / Blocked

At Core HEAD `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`, the admitted stage scheduler rejects a write whose value differs from the stage accumulator and rejects any effect sequence other than `step.fetch-opcode`, `sta.read-low`, `sta.read-high`, `sta.write-accumulator`. Existing AttemptId, PC, image, 13-cycle, three-read and canonical digest checks remain. No positive candidate or runtime result is established. The next input is an effectful admitted stage with same-attempt identity and approved resource rows.

FG-05 scheduler guard follow-up · SourceReviewed / Proposed / Blocked

At Core HEAD `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`, `PinnedStepSchedule.cs` additionally rejects admitted stages whose three read addresses are not `PC`, `PC+1`, `PC+2`, whose opcode read is not `0x32`, whose accumulator write value differs from the stage accumulator, or whose effect IDs are not the exact four-operation order. Existing AttemptId, image SHA, 13-cycle, canonical-boundary, memory-size and retirement checks remain. `git diff --check` passes for the scheduler source and this phase document. This is source evidence only. Positive scheduling, runtime and target acceptance remain NotRun. Next input is an accepted effectful stage with the same AttemptId and approved resource/capacity rows.

FG-05 resource-row hardening review · SourceReviewed / Proposed / Blocked

At Core HEAD `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`, scheduler construction now requires non-empty `RequiredResourceId` values for both address and `step.next-pc`, exactly one matching `ScheduleResourceCapacity` row per operation, positive capacity, and issue interval `1..32`. No rows are synthesized. Source SHA is `F7DF7D9212133960024ADE409277D1F33E7C2F922E4DD4404BA603B1D2C65615`; `git diff --check` passes. Positive serial candidate, runtime and Integrated remain NotRun. Next input is an accepted effectful stage with the same AttemptId and an approved `step.next-pc` capacity row.
## C89

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `BehavioralScalarIrValidator` теперь отказывает duplicate argument ordinals. `BehavioralFunctionHwirMaterializer` требует полный набор Argument instructions для declared parameters before HWIR materialization. Explicit `OperationMeanings` coverage and stale-key refusal remain enforced. [Матрица C89](matrix.md#c89).

C89 дополнительно закрывает CFG-route completeness. Materializer теперь требует ровно один Argument instruction на каждый declared parameter в упорядоченном CFG. Статус остаётся SourceReviewed / Synthetic/NotRun.

### C90 · strict operation metadata admission

Редактор Core `/root`. В `BehavioralScalarOperationRules.IsExecutableInstruction` добавлена общая проверка metadata shape. Argument требует nonnegative ordinal и не принимает constant/conversion metadata. Constant требует fitting bit pattern и не принимает conversion metadata. Другие opcodes не принимают Argument или Constant metadata. Это закрывает расхождение между общим executable helper и специализированными validator paths. SourceReviewed, Synthetic/NotRun. Следующий вход — focused malformed-metadata vectors. Runtime, RTL, Integrated и qualification остаются неподтверждёнными.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 325EDCF6CEC0BBD6EDAE949F9201EF93CB9163C3AD3C4E2BB2C02C3387C92088
```

### C91 · canonical scalar type gate

Редактор Core `/root`. Общий executable helper теперь отказывает при noncanonical result или operand type до проверки opcode materialization. Это сохраняет единый typed refusal для HWIR, ProcessOp, transaction и state consumers. SourceReviewed, Synthetic/NotRun. Следующий вход — focused noncanonical-type refusal vectors. Runtime, RTL, Integrated и qualification остаются неподтверждёнными.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 325EDCF6CEC0BBD6EDAE949F9201EF93CB9163C3AD3C4E2BB2C02C3387C92088
```

### C92 · scalar catalog/emitter consistency

Редактор Core `/root`, reviewer Core/FU. Сверены `BehavioralScalarOperationRules`, `IsExecutableInstruction` и `BehavioralFunctionHwirMaterializer.EmitOperation`. Argument, Constant, Copy, UnaryPlus, Convert, arithmetic, compare, shifts, unary, Select и RomRead имеют согласованные routes. Divide не является executable из-за fault profile и не должен доходить до emitter. SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification остаются неподтверждёнными.

### C94 · checked shift lowering

Редактор Core `/root`, reviewer Core/FU. `SupportsShiftExpression` и `SupportsCompoundShift` больше не отказывают по `IsChecked` для built-in non-lifted shifts. Lowerer, preflight, CFG и packed-state consumers используют существующие masked shift routes. `RoslynMemoryAccessAnalysis` сохраняет `IsChecked:false`, поэтому checked shifts остаются conservative refusal в memory traversal. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 99A4BD6BBEAB4BF47EE7C50DBCF1C70EC6E2749A3A277259B798CEB558EF3AD4
```

### C96 · direct Bounded HWIR checked-shift parity

Редактор Core `/root`, reviewer Core/FU. `BoundedScalarOperationLowerer` теперь сохраняет `OperatorMethod:null` и `IsLifted:false`, но не отказывает по `IsChecked` для built-in shifts. Checked non-lifted shifts используют существующие `shl/lshr/ashr` masked routes. Lifted shifts остаются refused до emitter. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs 7108996943489DCA57BAC90453E8EFE50810C8BB38DC2D53776544273AB5D748
```

### C97 · direct Bounded HWIR lifted-operation parity

Редактор Core `/root`, reviewer Core/FU. В `BoundedScalarOperationLowerer.Value` conversion, unary plus, unary bitwise/minus/not и shift cases теперь требуют `IsLifted:false`. Checked non-lifted shifts сохраняют masked route, user-defined и lifted forms получают отказ до direct emitter. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs 136F781C703E5BBAAB915D93509590F5232120721BA8CDE1324607B1E1EF6C75
```

### C98 · lifted binary operation parity

Редактор Core `/root`, reviewer Core/FU. Common `BehavioralScalarExpressionLowerer` binary dispatch и direct `BoundedScalarOperationLowerer` comparison, arithmetic, bitwise and conditional routes теперь требуют `IsLifted:false`. Checked non-lifted shifts остаются отдельным masked exception с тем же non-lifted gate. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs 5B867138DF72E02F53250060E4AE3DD2EAE7542A32D57A4A30771217B2E23832
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 03057A20BBB3EF9EDF43341C06C2EA51B863AADB1E761D03EFFADE70F000ED81
```

### C100 · packed-state checked compound shift parity

Редактор Core `/root`, reviewer Core/FU. `PackedStateExecutableGraph.LocalUpdateTarget` получил helper-backed `SupportsCompoundShift` case перед legacy unchecked compound pattern. Checked non-lifted shifts теперь обнаруживаются как standalone local updates. Checked Add/Sub/Mul/bitwise остаются исключены. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/PackedStateExecutableGraph.cs 96B56823B4C943B6E80BA0B6A54726C45267E2AD2C0E930D150750A79C24E446
```

### C101 · packed-state increment parity

Редактор Core `/root`, reviewer Core/FU. `PackedStateExecutableGraph.LocalUpdateTarget` increment/decrement case теперь требует `OperatorMethod:null`, `IsChecked:false` и `IsLifted:false`. Checked, lifted и overloaded increments отказываются до packed-state target discovery, а valid unchecked by-value updates сохраняются. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/PackedStateExecutableGraph.cs E6CEB611A968C59CFDB479D76030EFCE521252655C6168C0A0C61148DB0CAEFE
```

### C102 · direct conversion existence admission

Редактор Core `/root`, reviewer Core/FU. `BoundedScalarOperationLowerer` conversion case теперь требует `Conversion.Exists`, `IsChecked:false`, `IsLifted:false`, non-user-defined conversion и `OperatorMethod:null`. Malformed conversions отказываются до direct emitter, а valid conversions сохраняют прежний route. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs EC2C7BD5CCB35220337046D313A58535FA1B7793EE839DC13F1677229A7E15F8
```

### C109 · scalar effect preflight conversion parity

Редактор Core `/root`. General `IConversionOperation` admission in `RoslynScalarEffectPreflight` теперь требует `Conversion.Exists`, `OperatorMethod:null`, non-user-defined, non-lifted scalar conversion and unchecked semantics. Это выравнивает preflight с central/direct conversion gates. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 448021287F7F417317B46AF2A383F4B6DF6D345BF86A79D4A6B8C5D53CC0407D
```

### C110 · default conversion preflight parity

Редактор Core `/root`. Special default-value conversion early return in `RoslynScalarEffectPreflight` теперь требует `IsLifted:false`, matching general conversion refusal and common scalar lowering. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 563A29A29F348E6499F9A98BCF6FE9A604EB81A5763E97D52D13D3B6897DEAF
```

### C111 · scalar effect preflight unary parity

Редактор Core `/root`. General unary admission in `RoslynScalarEffectPreflight` теперь требует `IsLifted:false`, matching common lowerer and direct HWIR gates. `IsSafeCheckedUnaryIdentity` remains the explicit checked exception. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs D865186CC6B432E41E7E21B34AF2CCA024C97CB8913FD0F83B06519AC32E292C
```

### C112 · scalar effect preflight lifted binary parity

Редактор Core `/root`. Equality/relational и generic arithmetic/bitwise branches in `RoslynScalarEffectPreflight` теперь требуют `IsLifted:false`. Checked non-lifted shifts остаются через `SupportsShiftExpression` dedicated route. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 4494A68892B4213F6113C1D769285B3912C1954303D3CF5F9829D43A909F3F65
```

### C113 · STA ProgramCounter update admission

Редактор Core `/root`. `StaSourceBinding` ProgramCounter `+= 3` contract теперь требует `IsChecked:false`, `IsLifted:false`, no operator method and non-user-defined in/out conversions. Это сохраняет exact built-in UInt16 update invariant before STA identity admission. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/StaSourceBinding.cs B2811FC677089FF9B1DD823C0143B2B1FF90A8255D8DE465B37B0A289BB5F6F3
```

### C128 · scalar preflight conversion shape parity

Редактор Core `/root`. General conversion admission in `RoslynScalarEffectPreflight` теперь требует identity, numeric или approved `IsImplicitIntegerLiteral` shape after existing built-in/non-lifted gates. Other conversion kinds refuse before semantic lowering. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs EE1B17B492AE3A0C2515B421C727DEB361CDD9237E805D69558928D214817AD1
```

## C129 · Core scalar conversion admission

Scalar preflight now admits a checked numeric conversion only when the existing `BehavioralScalarOperationRules.TryGetBuiltInConversion` contract proves the source domain fits the destination. Checked narrowing and other overflow-capable conversions keep the typed refusal path. This is SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C130 · Core identity conversion lowering

Identity conversions now emit Copy only after built-in conversion existence, non-user-defined, operator-free, non-lifted and unchecked checks. This aligns lowerer and preflight refusal boundaries. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C131 · Core checked Boolean bitwise

A shared operation-facts helper now admits only built-in, non-lifted checked Boolean bitwise operations. The scalar lowerer emits existing And/Or/Xor opcodes, while numeric checked arithmetic remains on refusal paths. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C132 · Core checked comparisons

The common scalar path now admits built-in checked equality and relational comparisons only when both operands have the same scalar type and the result is Boolean. This adds no overflow behavior and preserves refusal for lifted, overloaded or mismatched forms. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C133 · Core checked Boolean logical-not

The common scalar path now admits built-in checked Boolean logical-not through the existing LogicalNot opcode. Lifted, overloaded and non-Boolean forms remain refused. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C134 · Core same-address RAM collision

The persistent straight-RAM path now permits same-address read/write when the validated memory contract supplies OldData or NewData collision semantics. Invalid BIR identity, SSA, mask and ordering checks remain unchanged. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C135 · Core direct conversion parity

Direct bounded scalar lowering now shares the existing checked numeric conversion safety contract with behavioral lowering. Only conversions proven non-overflowing by the catalog reach the bit-transform emitter. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C136 · Core direct checked semantic parity

The direct bounded route now applies the shared no-overflow predicates for checked Boolean comparisons, bitwise operations, logical-not and safe unary identities. Unsupported checked numeric arithmetic remains refused. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C137 · Core memory visitor parity

Memory access analysis now uses the same bounded conversion and checked Boolean operation predicates as scalar semantic lowering. This prevents a memory reader from admitting shapes that the common lowerer refuses. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C138 · Core memory index shifts

Pure memory index expression analysis now shares the existing shift admission and masked-count semantics with common scalar lowering. Unsupported shift forms remain refused. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C139 · Core Memory SSA identity conversion

Memory SSA scan now applies the same checked identity-conversion refusal boundary as common lowering. Safe numeric conversions remain governed by the shared conversion contract. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C140 · Core relational Boolean parity

Comparison admission now refuses relational Boolean operations consistently across behavioral and direct HWIR lowering, while preserving Boolean equality and numeric relational operations. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C141 · Core direct short-circuit semantics

Direct HWIR lowering now uses the existing pure-short-circuit proof before eager `and`/`or` emission, preventing evaluation-order changes for unsupported or effectful operands. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C142 · Core checked Boolean compounds

Common scalar preflight, planning and lowering now admit only built-in checked Boolean compound bitwise updates with identity storage conversions. Numeric checked compound arithmetic remains on refusal paths. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.
