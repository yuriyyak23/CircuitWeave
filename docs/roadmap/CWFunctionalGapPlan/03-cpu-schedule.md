# P0 · Scheduling с FU и памятью

## FG-05 · GAP-05 — multi-opcode FU и resource sharing

| Поле | План |
|---|---|
| Владелец и приоритет | Core Architecture/Scheduling/Allocation и HWIR export; P0. |
| Текущая → целевая поддержка | FU и fixed pipeline существуют как structural/ограниченные конструкции; универсальный FU lowering и sharing для произвольного BIR не подтверждены → доказуемый binding ограниченного CPU operation subset. |
| Точные входы | Typed BIR/effects; CFG exclusivity; selected target FU catalog, opcode support, latency, initiation interval/capacity; state/memory dependencies; constraints и deterministic tie-breaker. FG-05 не ждёт FG-06 finished schedule: он производит FU reservation/capacity model, которую FG-06 потребляет. |
| Результаты | Allocation/binding plan для dedicated или shared FU, явные operand mux/control и pipeline/ready latency; reservations/capacity model для FG-06; проверяемый binding certificate с source BIR, target/constraints pins и infeasible/refusal reason. |
| Инварианты | Однопортовый ресурс делят только mutually exclusive operations либо явно сериализованные; каждое BIR operation исполнено ровно раз; opcode/width/signedness соответствуют FU; result valid относится к нужной операции; multi-cycle FU задерживает consumer; shared FU не переставляет observable effects; binding воспроизводим. |
| Ограничения | Первый профиль — scalar/integer CPU subset и конечная latency. Оба каталога 8080 P0 содержат отдельные `.logic_and` и `.shift` для `uint` и `ulong`. Только невыбранный шаблон может остаться полностью пустым. `BindOperations` отклоняет частичные параметры, отрицательные latency или delay, occupancy или II вне 1…32 и capacity меньше 1. Floating/FPU, DSP-wide custom math и variable-latency division остаются GAP-10. |

## FG-06 · GAP-06 — scheduling BIR, FU и задержек памяти

### Локальный контракт scheduling/certificate · FG-06 v1

`ScheduleProblemBuilder` сохраняет bounded SSA dependency graph из projected BIR, а расширенный overload принимает только явно переданные `ScheduleMemoryPortConstraint` с read/write port count и read/write latency. `ScheduleProblemInput.BirIntent` фиксирует exact symbol, symbol digest, typed-body digest и behavioral digest. `ScheduleCertificate.BirIntentDigest` обязан совпадать с хэшем этого intent, когда intent включён. `ScheduleCertificateVerifier.CreateResourceCalendar` выдаёт проверенный issue-to-completion calendar для каждой resource-bound операции после полной проверки зависимостей, occupancy и cycle placement. Для расширенного пути обязательны ограничения памяти и BIR intent. `BuildProblem` требует явные target pins и не подставляет defaults.

Для pinned `Ops.STA` добавлен независимый `StaScheduleV1`. Его certificate содержит два упорядоченных memory reads, address formation, один accumulator write, `PC+3` и retirement на cycle 13. Read и write используют отдельные single-port resources с explicit one-cycle latency и handshake flag. Проверка повторно запускает общий certificate verifier, сверяет BIR intent digest, состав операций, две read reservations, одну write reservation и retirement boundary. Этот slice описывает scheduling contract для STA и не утверждает runtime, RTL или equivalence.

Иллюстративный `StepStaScheduleV1.Create` добавляет к STA чтение кода операции. Порядок зависимостей сохраняется в последовательном профиле — выборка, младший и старший байты адреса, формирование адреса, запись, обновление PC и retirement.

### C159 · Календарь RAM и завершение STA · FG-06

В циклическом RAM-профиле `RamScheduleProjection` проверяет, что к чтению готовы адрес, условие и данные всех потенциально видимых записей. Физические записи фазы должны совпадать с `CommitOffset(phase)`. Совпадение адресов разрешается в порядке исходных записей.

В примерах `StaScheduleV1.Create` и `StepStaScheduleV1.Create` завершение назначено на такт 13. В `StepStaScheduleV1.CreateSerial` аппаратный такт завершения зависит от параметров цели. Профиль требует один общий ресурс памяти 1R/1W, handshake, задержку чтения 0…30 тактов, немедленную запись, отсутствие ожидания и интервал выдачи от задержки чтения плюс 2 до 32 тактов. Владелец цели предоставляет период, задержки и параметры FU для адреса и следующего PC.

Оба входа `CreateScheduledStep` сверяют исходный образ, его SHA-256 и все элементы банка BIR. `ValidateStaRetirement` проверяет три чтения, PC, 13 T-состояний процессора, адрес и значение записи и все байты после неё. Для принятого этапа дополнительно сверяются байты checkpoint и проекция эффектов. Получаемый кандидат расписания требует отдельной проверки RTL.

| Поле | План |
|---|---|
| Владелец и приоритет | Core scheduler/resource allocation, P0. Core владеет schedule/export contract. Studio потребляет и редактирует лишь validated options. |
| Текущая → целевая поддержка | Ограниченный scheduling существует, automatic general BIR scheduling с RAM latency и multi-ports не подтверждён → executable schedule для bounded Cpu.Step и явных memory requests. |
| Зависимости и точные входы | Межпроцедурный typed BIR, dependence/effect graph, predicates; FG-04 Memory SSA, ports и read/write latency; FG-05 FU reservation/capacity/latency model; FG-03 state/control; clock constraints, reset, target и cost parameters с provenance. |
| Результаты | Cycle-indexed legal schedule с wait/ready states, resource calendar, memory conflict handling, issue/completion events и независимо проверяемым certificate; infeasible report называет dependency/resource/bound. Versioned output закрепляет BIR, target, constraints и architecture pins. |
| Инварианты | Сохранены data/control/memory dependence edges; aliases упорядочены; response не читается до handshake; issue obeys actual port count; FU occupancy соответствует latency/capacity; clocked effects выполняются ровно раз; certificate пересчитывает legality и привязан к точным BIR bytes. |
| Ограничения и отказ | Первая цель — bounded finite completion одной Cpu.Step transaction и заданные memory waits. Dynamic concurrency, speculative reordering и multi-root workers отложены. При variable unbounded waits время завершения не выдумывается. Нет/конфликтуют timing inputs — детерминированный отказ. |
| Приёмка и evidence | В `TEST_TODO.md`, `NotRun`: dependent read-after-write и latency; two-port conflict; alias conservatism; stalled step без duplicate effect; branch-exclusive FU reuse; certificate pin mismatch refusal; deterministic rerun. Sources: [`ScheduleProblemBuilder.cs`](../../../src/CircuitWeave.Verification/Scheduling/ScheduleProblemBuilder.cs), [`ScheduleCertificateVerifier.cs`](../../../src/CircuitWeave.Verification/Scheduling/ScheduleCertificateVerifier.cs), [`HardwareSchedulingStages.cs`](../../../src/CircuitWeave.Orchestration/HardwareSchedulingStages.cs), [`ModuloScheduling.cs`](../../../src/CircuitWeave.Orchestration/ModuloScheduling.cs). Свежий Studio handoff сообщает, что Cpu.Step остаётся managed dispatch/I/O, scalar frontend — combinational zero-latency, RAM — отдельный bounded root; whole CPU RTL NotRun. |

## Граница реализации

Для effectful Step нужен профиль перехода памяти и состояния, подтверждённые ресурсы включая step.next-pc и проверяемый календарь. AdmittedStepHwirMaterializer возвращает отказ. Для банков v0.2 владелец HWIR должен определить init, read-enable, порядок коллизий, NoChange и домен digest до включения строгого валидатора.

### C236 · FG-07 · A12 · conditional address distances

The RAM footprint calendar can derive directed distances across nested affine selections and equality boundaries. Modulo scheduling consumes these distances through the existing writeback dependency path. Unproved shapes retain baseline ordering. Certificate replay remains blocked pending FG-06 target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [Calendar profile](04-loop-banking.md#c236--fg-040711--m01m11m13a17--nested-affine-selection) and [C236 vectors](../../TEST_TODO.md#c236--fg-04060711--m01m11m13a17--syntheticnotrun).
