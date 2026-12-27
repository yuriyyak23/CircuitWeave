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
