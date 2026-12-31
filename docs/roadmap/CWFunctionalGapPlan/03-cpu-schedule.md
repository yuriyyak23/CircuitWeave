# Фаза 03 · Планирование FU, памяти и retirement

## FG-05 · GAP-05 — multi-opcode FU и resource sharing

| Поле | План |
|---|---|
| Владелец и приоритет | Core Architecture/Scheduling/Allocation и HWIR export; P0. |
| Текущая → целевая поддержка | FU и fixed pipeline существуют как structural/ограниченные конструкции; универсальный FU lowering и sharing для произвольного BIR не подтверждены → доказуемый binding ограниченного CPU operation subset. |
| Точные входы | Typed BIR/effects; CFG exclusivity; selected target FU catalog, opcode support, latency, initiation interval/capacity; state/memory dependencies; constraints и deterministic tie-breaker. FG-05 не ждёт FG-06 finished schedule: он производит FU reservation/capacity model, которую FG-06 потребляет. |
| Результаты | Allocation/binding plan для dedicated или shared FU, явные operand mux/control и pipeline/ready latency; reservations/capacity model для FG-06; проверяемый binding certificate с source BIR, target/constraints pins и infeasible/refusal reason. |
| Инварианты | Однопортовый ресурс делят только mutually exclusive operations либо явно сериализованные; каждое BIR operation исполнено ровно раз; opcode/width/signedness соответствуют FU; result valid относится к нужной операции; multi-cycle FU задерживает consumer; shared FU не переставляет observable effects; binding воспроизводим. |
| Ограничения | Оба каталога P0 сохраняют `.logic_and` и `.shift` для `uint` и `ulong`. Для `int`, `uint`, `long`, `ulong` и `bool` доступны `Equal` и `Select`, для целых также `LessThan`. `BuildProblem` строит логический граф. При наличии булевого выбора и сравнения `BindForAllocation` дополнительно возвращает заданный целью мультиплексор типа операндов. `BindOperations` отклоняет частичные параметры, отрицательные задержки, занятость или II вне 1…32 и ёмкость меньше 1. [C562](../../TEST_TODO.md#c562--fg-0506--a03a06a18--syntheticnotrun) |

`HardwareVariantCompiler.CompileWithCatalogAsync` принимает `Cpu8080P0AllocationCatalog` и запрос CandidateOnly с явно пустыми `Timing` и `Resources`. После проверки контекста компилятор связывает до 16 корней с каталогом, объединяет совпадающие строки и проверяет ограничения до поиска checkpoint. Конфликты и неполное покрытие приводят к отказу. Владелец запроса закрепляет вариант и параметры цели. CLI сохраняет путь с явными строками. Core Verification сверяет оба пути по [C563](../../TEST_TODO.md#c563--fg-0506--a18--syntheticnotrun).

Штатный путь `HardwareVariantCompiler → HardwareScheduleComposition → ConditionalUnitAllocation` рассматривает две чистые ветви, результаты которых нужны только одному `Select`. При дефиците ресурсов допускается общий FU для одинаковых операций с совпадающими типами, модульной семантикой и без ошибок. Должны совпасть ресурс, задержка, время до результата и занятость. Для коммутативных `add`, `mul`, `and`, `or`, `xor` и `eq` общий операнд допускается в разных слотах. Для пары `not` мультиплексор нужен только при разных входах. При полном совпадении операндов массив маршрутов пуст. Оба исходных идентификатора сохраняются в привязке, физический граф и расписание строятся заново. [C553](../../TEST_TODO.md#c553--fg-0506--a06--syntheticnotrun) · [C557](../../TEST_TODO.md#c557--fg-0506--a06--syntheticnotrun)

Для `g ? a < b : a < c` с операндами `int` один компаратор получает `a` и результат `Select:int(bool,int,int)`. Требуется явный профиль входного мультиплексора с достаточной ёмкостью. Без него сохраняется исходное размещение. Поддержаны прямые `<` и `==` для знаковых и беззнаковых целых 32 и 64 бит, а также `==` для `bool`. Порядок операндов `<` сохраняется. Core Verification сверяет checkpoint, сертификат и RTL по [C561](../../TEST_TODO.md#c561--fg-0506--a06--syntheticnotrun).

## FG-06 · GAP-06 — scheduling BIR, FU и задержек памяти

### Локальный контракт scheduling/certificate · FG-06 v1

`ScheduleProblemBuilder` сохраняет bounded SSA dependency graph из projected BIR, а расширенный overload принимает только явно переданные `ScheduleMemoryPortConstraint` с read/write port count и read/write latency. `ScheduleProblemInput.BirIntent` фиксирует exact symbol, symbol digest, typed-body digest и behavioral digest. `ScheduleCertificate.BirIntentDigest` обязан совпадать с хэшем этого intent, когда intent включён. `ScheduleCertificateVerifier.CreateResourceCalendar` выдаёт проверенный issue-to-completion calendar для каждой resource-bound операции после полной проверки зависимостей, occupancy и cycle placement. Для расширенного пути обязательны ограничения памяти и BIR intent. `BuildProblem` требует явные target pins и не подставляет defaults.

Для pinned `Ops.STA` добавлен независимый `StaScheduleV1`. Его certificate содержит два упорядоченных memory reads, address formation, один accumulator write, `PC+3` и retirement на cycle 13. Read и write используют отдельные single-port resources с explicit one-cycle latency и handshake flag. Проверка повторно запускает общий certificate verifier, сверяет BIR intent digest, состав операций, две read reservations, одну write reservation и retirement boundary. Этот slice описывает scheduling contract для STA и не утверждает runtime, RTL или equivalence.

Иллюстративный `StepStaScheduleV1.Create` добавляет к STA чтение кода операции. Порядок зависимостей сохраняется в последовательном профиле — выборка, младший и старший байты адреса, формирование адреса, запись, обновление PC и retirement.

### Календарь RAM и завершение STA

В циклическом RAM-профиле `RamScheduleProjection` проверяет, что к чтению готовы адрес, условие и данные всех потенциально видимых записей. Физические записи фазы должны совпадать с `CommitOffset(phase)`. Совпадение адресов разрешается в порядке исходных записей.

В примерах `StaScheduleV1.Create` и `StepStaScheduleV1.Create` завершение назначено на такт 13. В `StepStaScheduleV1.CreateSerial` аппаратный такт завершения зависит от параметров цели. Профиль требует один общий ресурс памяти 1R/1W, handshake, задержку чтения 0…30 тактов, немедленную запись, отсутствие ожидания и интервал выдачи от задержки чтения плюс 2 до 32 тактов. Владелец цели предоставляет период, задержки и параметры FU для адреса и следующего PC.

Если сборка адреса и `step.next-pc` используют общий пул, `CreateSerial` выбирает второй экземпляр при конфликте, когда это позволяет ёмкость пула. `CreateScheduledStep` вызывает `CheckTargetCalendar` до возврата кандидата. После проверки сертификата и календаря памяти сверяются тактовый домен и период, задержка памяти, оба профиля операций и упорядоченные строки ёмкости и II каждого FU. Сохраняется повторное чтение прежнего точного размещения на экземпляре 0. [C554](../../TEST_TODO.md#c554--fg-0506--a07--syntheticnotrun) · [C558](../../TEST_TODO.md#c558--fg-0506--a07--sourcereviewednotrun)

Оба входа `CreateScheduledStep` сверяют исходный образ, его SHA-256 и все элементы банка BIR. `ValidateStaRetirement` проверяет три чтения, PC, 13 T-состояний процессора, адрес и значение записи и все байты после неё. Для принятого этапа дополнительно сверяются байты checkpoint и проекция эффектов. Получаемый кандидат расписания требует отдельной проверки RTL.

| Поле | План |
|---|---|
| Владелец и приоритет | Core scheduler/resource allocation, P0. Core владеет schedule/export contract. Studio потребляет и редактирует лишь validated options. |
| Текущая → целевая поддержка | Ограниченный scheduling существует, automatic general BIR scheduling с RAM latency и multi-ports не подтверждён → executable schedule для bounded Cpu.Step и явных memory requests. |
| Зависимости и точные входы | Межпроцедурный typed BIR, dependence/effect graph, predicates; FG-04 Memory SSA, ports и read/write latency; FG-05 FU reservation/capacity/latency model; FG-03 state/control; clock constraints, reset, target и cost parameters с provenance. |
| Результаты | Cycle-indexed legal schedule с wait/ready states, resource calendar, memory conflict handling, issue/completion events и независимо проверяемым certificate; infeasible report называет dependency/resource/bound. Versioned output закрепляет BIR, target, constraints и architecture pins. |
| Инварианты | Сохранены data/control/memory dependence edges; aliases упорядочены; response не читается до handshake; issue obeys actual port count; FU occupancy соответствует latency/capacity; clocked effects выполняются ровно раз; certificate пересчитывает legality и привязан к точным BIR bytes. |
| Ограничения и отказ | Первая цель — bounded finite completion одной Cpu.Step transaction и заданные memory waits. Dynamic concurrency, speculative reordering и multi-root workers отложены. При variable unbounded waits время завершения не выдумывается. Нет/конфликтуют timing inputs — детерминированный отказ. |
| Приёмка и evidence | В `TEST_TODO.md`, `NotRun`: dependent read-after-write и latency; two-port conflict; alias conservatism; stalled step без duplicate effect; branch-exclusive FU reuse; certificate pin mismatch refusal; deterministic rerun. Sources: [`ScheduleProblemBuilder.cs`](../../../src/CircuitWeave.Verification/Scheduling/ScheduleProblemBuilder.cs), [`ScheduleCertificateVerifier.cs`](../../../src/CircuitWeave.Verification/Scheduling/ScheduleCertificateVerifier.cs), [`HardwareSchedulingStages.cs`](../../../src/CircuitWeave.Orchestration/HardwareSchedulingStages.cs), [`ModuloScheduling.cs`](../../../src/CircuitWeave.Orchestration/ModuloScheduling.cs). |

## Граница реализации

Для effectful Step нужен профиль перехода памяти и состояния, подтверждённые ресурсы включая step.next-pc и проверяемый календарь. [AdmittedStepHwirMaterializer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/AdmittedStepHwirMaterializer.cs) сверяет форму четырёх эффектов, три чтения, снимок 65536 байт и обязательные идентификаторы. Даже после этих проверок он возвращает типизированный отказ до появления HWIR-профиля перехода памяти и состояния. Для банков v0.2 владелец HWIR должен определить init, read-enable, порядок коллизий, NoChange и домен digest до включения строгого валидатора.

Для [циклического RAM](04-loop-banking.md) сохраняются зависимости RAW/WAR/WAW, видимость при capture/forwarding и отдельные commit/done. При отсутствии точной дистанции календарь выбирает консервативный порядок. Для replay сертификата нужны точный BIR, каталог FU/портов, latency/occupancy, clock/reset и pins согласованного формата.

**Следующий результат.** Core Orchestration сверяет checkpoint, сертификат и RTL для общих FU. Для STA владелец цели подтверждает память и FU, включая `step.next-pc`. Core Verification проверяет календарь, отказ при подмене цели и завершение на закреплённой попытке. Core HWIR должен определить профиль перехода памяти и состояния для Step с эффектами.

[Проверка границы Step HWIR](../../TEST_TODO.md#c505--fg-0506--scheduling--hwir--syntheticnotrun) · [Core/HB](../RepairPlan/handoff-core-hb.md) · [Studio](../RepairPlan/handoff-studio.md)
