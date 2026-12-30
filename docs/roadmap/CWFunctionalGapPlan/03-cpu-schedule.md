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

### C252/C253 · FG-06/07/11 · A12/M11/A17 · balanced full-BIR writeback

C252 permits balanced header-to-latch paths only in dedicated full-BIR writeback without shared binding, header fusion or mapping. Every join must have one enabled-edge offset, and the unique latch must return to the header. Both branch control/value edges and their canonical phi transfers remain in the certificate. Unequal path lengths, side exits and nonperiodic entries retain refusal. Other profiles retain their previous straight-line limit.

C253 represents the forwarded whole-bank image once per occupied cycle. Mutually exclusive phases at the same offset share that physical issue while individual BIR access identities, guards, order and memory versions remain distinct. This is a bounded register-bank profile. Certificate replay still requires approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C252/C253 vectors](../../TEST_TODO.md#c252--fg-060711--a12m11a17--syntheticnotrun).

### C259 · FG-06/07/11 · A12/M11/A17 · shared issue placement refusal

At C259, distinct shared units with the same ResourceId/instance and offset were documented as a placement conflict. C267 clarified that distinct phases may share one physical issue only when they have the same retained `unit.Id` and equal offset, on the unfused full-BIR path; existing shared allocation, PC one-hot, lane and unit are retained, and a different retained unit at that same lane/offset still returns ProfileLimit. This is separate from missing exact address refinement, which retains conservative memory order. C266 candidate mapping supports balanced equal-length paths; at C267 old linear restrictions applied to folded-header and older shared-only entry points. C273-C275 extend the checked folded full-BIR path. C268 confirms ordinary v4/v5 full-BIR paths run internal `BindIssues` without new CLI output fields; `Encode` is optional and only runs for mapping export, whose Row does not serialize the internal guard. Target and certificate pins still block replay integration. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C259 vectors](../../TEST_TODO.md#c259--fg-060711--a12m11a17--syntheticnotrun) and [C267/C268 vectors](../../TEST_TODO.md#c267c268--fg-060711--a12m11a17--syntheticnotrun).

### C261 · FG-07/11 · branch facts at nested joins

Balanced full-BIR address refinement intersects necessary branch facts across every incoming path. It refines two-input phis only when the paths establish opposite outcomes of a common split. Missing common facts preserve conservative edges. The required control and memory edges remain present. General unsupported CFG shapes retain their existing refusal.

### C263 · FG-07/11 · multiway join dependency refinement

A balanced multiway phi can refine memory dependencies only when its incoming set recursively partitions on shared split decisions. Each terminal edge remains tied to its source phase and phi slot. Unknown leaves keep conservative dependencies. Required common control and memory edges stay in the schedule. Full-BIR profile limits and replay pins still apply.

### C266 v1 · FG-07/11 · A12/M11/A17 · Proposed

Core exposes unfused dedicated and combinational shared full-BIR candidate mapping plus replay for balanced equal-length paths. The candidate retains request, snapshot, BIR, allocation, plan, certificate, lowered HWIR and mapping identities. Same-unit issue sharing is limited to the same retained `unit.Id` at the same offset across distinct phases. C268 validates ordinary v4/v5 through internal `BindIssues`; `Encode` is optional and runs only for mapping export, with no internal guard serialized in Row. Image identity is owned by the minimum phase for that bank/cycle even when source origin is unavailable. Replay still requires independent certificate, HWIR and mapping pins, with RTL optional. This is a Core-only candidate. No CLI, HB, Studio, external exchange or publication is wired. At C266 the folded-header and older shared-only entry points retained their earlier restrictions. C273-C275 extend the checked folded full-BIR path to balanced bodies. Missing target and replay pins remain assigned to Host and target owners. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C266/C267/C268](../../TEST_TODO.md#c266-v1--fg-0711--a12m11a17--proposed-syntheticnotrun).

### C273-C275 · FG-05/07/11 · A04/A05/A12 · balanced folded scheduling

C273 extends full-BIR header folding to balanced equal-length body paths with a single latch. Dedicated and combinational shared allocation retain the existing physical unit and lane. Distinct phases can share one issue at the same offset only for the same retained unit.Id. A different unit at that lane and offset remains a placement refusal. Only the header moves to the latch edge. Body branch control and required dependencies remain.

C274 validates the full HWIR phi mux chain against each checked predecessor set and preserves the physical phi identities. Mapping uses balanced periodic offsets in the folded path as well. C275 admits the same balanced loop shape in folded search. Unequal paths, side entries or exits, unsupported writes and shared header issues remain outside the profile. Status SourceReviewed, QA Synthetic/NotRun. [C273-C275 vectors](../../TEST_TODO.md#c273-c275--fg-050711--a04a05a12m11m13a17--syntheticnotrun).

### C293-C297 · FG-04/06 · C11/M11/A08 · conditional forwarding

The snapshot dataflow, RAM schedule projection and transaction HWIR materializer use TransactionBlockOrder.NeedsForwarding for an earlier write and later read in the same validated block and bank. It checks address overlap and re-reads both guards from the BIR memory effects. A proved-disjoint guard pair or mutually exclusive signed s32 Select address leaves can suppress that producer dependency. C297 can use an exact comparison already present in the guards to distinguish address leaves. Unknown cases retain forwarding. Disabled reads still select their hold value. Port issue and atomic commit rules do not change. This is source-level Core support. It does not prove cross-iteration RAW/WAR/WAW distances or supply target and certificate pins for FG-06 replay. Status SourceReviewed, QA Synthetic/NotRun. [C293-C297 vectors](../../TEST_TODO.md#c292-c297--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C298 · FG-04/06 · C11/M11/A08 · address bit forwarding proof

The existing TransactionBlockOrder.NeedsForwarding path can now use a bounded bitwise proof to establish that two same-block address expressions differ within the low six bits. For example, i & 7 and (i + 1) & 7 cannot select the same address for any shared input assignment. The snapshot projection and RAM schedule projection can omit only the earlier write's forwarding producer edge when guards and addresses are proved disjoint. The HWIR materializer consumes that same order decision. Unknown bits, unsupported definitions or exceeded limits retain forwarding. Port issue and atomic commit behavior are unchanged. This source review establishes no cross-iteration dependency distance and does not unblock FG-06 replay. Status SourceReviewed, QA Synthetic/NotRun. [C298 vectors](../../TEST_TODO.md#c298--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C299 · FG-04/06 · C11/M11/A08 · low-bit product addresses

The existing forwarding decision can prove distinct low-six-bit addresses through a bounded s32 multiply and negation. For ((i * 3) & 7) versus ((i * 3 + 2) & 7), no shared assignment has equal addresses. The projection and HWIR materializer consume that proof only for the existing same-block write/read edge. Unsupported expressions or exceeded work limits keep forwarding. Physical port and atomic commit behavior are unchanged. Status SourceReviewed, QA Synthetic/NotRun. [C299 vectors](../../TEST_TODO.md#c299--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C301 · FG-04/06 · C11/M11/A08 · dynamic shift addresses

Address bit reasoning includes dynamic 32-bit shifts using the masked five-bit count and shared Boolean assignments. Verify negative counts, 0/32, and distinct arithmetic versus logical right shift behavior. A proved difference can suppress only the same-block forwarding producer dependency. It adds no cross-iteration evidence and does not change ports or commit. Status SourceReviewed, QA Synthetic/NotRun. [C301 vectors](../../TEST_TODO.md#c301--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C302 · FG-04/06 · C11/M11/A08 · guard-filtered address collisions

TransactionBlockOrder.NeedsForwarding now benefits when a guard pins input values or relates two address inputs. The bit resolver intersects candidate low-bit equality with the feasible Boolean assignments from the guard. It suppresses a same-block write-to-read producer dependency only if no feasible low-bit collision remains. Equal low six bits remain conservative because this proof does not establish full Int32 equality. Port issue and atomic commit remain unchanged, and no loop-carried distance is inferred. Status SourceReviewed, QA Synthetic/NotRun. [C302 vectors](../../TEST_TODO.md#c302--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C307 · FG-04/06 · C11/M11/A08 · strict comparison dependencies

TransactionBlockOrder reuses strict comparison relations from validated guards to eliminate infeasible low-bit address collisions. A strict relation in x <= mid <= z prevents x and z from being equal, so a proved write/read pair can omit its forwarding producer dependency. Two non-strict links alone do not rule out equality. This only changes same-block dependency projection; port scheduling, atomic commit and loop-carried edges remain unchanged. Status SourceReviewed, QA Synthetic/NotRun. [C307 vectors](../../TEST_TODO.md#c307--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C309 · FG-04/06 · C11/M11/A08 · forwarding over paired partitions

The existing NeedsForwarding call uses paired per-parent address sets when both memory operations are in the same complete immediate forward join. It omits the write producer dependency only if corresponding incoming-parent address sets are disjoint for every parent. This prevents unrelated union cells from being paired across different branches. Missing parent entries, mismatched join identities, backedges or any overlapping parent keep forwarding conservative. Read hold, port issue and atomic commit remain unchanged. No cross-iteration edge is removed. Status SourceReviewed, QA Synthetic/NotRun. [C309/C311 vectors](../../TEST_TODO.md#c309c311--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C312 · FG-07/11 · A12/M13 · secondary phi invariant and reset

The bounded secondary-phi proof accepts a header phi whose latch transfer is an unchanged identity and records a zero step. It also recognizes a constant latch reseed, keeping the initial body value separate from the post-latch tail. All latch predecessors must agree on the recurrence family and signed Int32 range. Unknown transfers retain the existing refusal and do not alter cross-iteration evidence. Status SourceReviewed, QA Synthetic/NotRun.

### C332 · FG-05 · A04/A05 · shift expression sharing

The HWIR materializer's exact expression-sharing pool now includes generated fixed-width shift nodes (`shl32/64_mask`, `ashr32/64_mask`, `lshr32/64_mask`). Sharing requires the same opcode, result type, operands, wrapping overflow mode and fault-free contract, so signedness, count masking and observable timing remain unchanged. Multi-node conversion envelopes retain their own identities. Status SourceReviewed, QA Synthetic/NotRun.

### C333 · FG-05 · A04/A05 · multi-node shift envelope sharing

The materializer now recognizes the physical shift node inside its generated bitcast/count envelope. The earlier physical-node key could include fresh bridge IDs. C355 instead compares typed BIR inputs before bridge generation. When the source opcode, conversion kind, typed inputs and result type match a prior envelope, all newly generated bridge nodes are removed and the result reuses the first envelope's final signal. This keeps the conversion envelope and masked-count semantics intact while making C332 reachable for actual generated shifts. Status SourceReviewed, QA Synthetic/NotRun.

### C334 · FG-05 · A04/A05 · comparison envelope sharing

The materializer extends exact pure-expression sharing to generated comparison envelopes. `!=`, `<=` and `>=` compare nodes followed by inversion can reuse a prior envelope only when the source comparison opcode, physical compare opcode, physical operands, operation type and final result type all match. Fault, overflow and four-state guards remain mandatory. Status SourceReviewed, QA Synthetic/NotRun.

### C335 · FG-05 · A04/A05 · branch-exclusive bitwise sharing

`ShareSingleUseArithmetic` now handles same-opcode `and`, `or` and `xor` branch operations in the existing operand-mux transformation. It still requires one-use branch producers, equal result types, wrapping overflow and fault-free nodes. Add/sub/mul opposite-opcode handling remains unchanged, and shifts retain their separate envelope guards. Status SourceReviewed, QA Synthetic/NotRun.

### C337 · FG-05 · A04/A05 · negate envelope sharing

The HWIR materializer shares generated `Negate` envelopes when the physical zero-constant plus wrapping `sub` node has the same operation type, operand and final result type as an earlier envelope. The proof requires fault-free two-state nodes and keeps the zero constant, signedness, overflow and result identity semantics intact. Unsupported or differently typed envelopes retain their original nodes. Status SourceReviewed, QA Synthetic/NotRun.


### C355 · FG-05 · A04/A05 · typed input sharing

Expression-body HWIR materialization shares deterministic multi-node shifts, inverted comparisons, negation and conversion envelopes using source opcode, conversion kind, result type and typed input signals before generated bridges. Only wrapping, fault-free, two-state operations qualify. The CFG materializer retains its existing behavior. SourceReviewed, Synthetic/NotRun.


### C361 · FG-04/06/07/11 · M01/A08/M13/C11

BIR records per-arm cells for one exact local Select predicate and block. TransactionAddressRange.IntersectsInPhase feeds NeedsForwarding through the existing ordering path. Only disjoint matching arms remove same-phase intersections. Search and proof budgets are bounded; no binding crosses predecessor edges or loop recurrences. FG-06 target pins remain missing for qualification. SourceReviewed, Synthetic/NotRun.


### C368 · FG-04/06/07/11 · M01/A08/M13/C11

BIR records immutable address partitions for one to three local predicate roots. Same-block compatible assignments are compared in IntersectsInPhase. Unknown or over-budget cases retain overlap. SourceReviewed, Synthetic/NotRun.


### C369 · FG-06/11 · A08/M13

Scheduled RAM ports use proved sparse cell unions for read defaults and fixed-cell lanes. Unknown ranges retain the full bank. Timing and guards remain unchanged. SourceReviewed, Synthetic/NotRun.


### C370 · FG-04/11 · M01/M13

Direct storage image materialization and VerifyStorage replay use the same proved sparse cells. Effect muxes remain explicit through preserveEffect. Invalid cell proofs are rejected. SourceReviewed, Synthetic/NotRun.


### C371 · FG-04/07/11 · M01/C11/M13

SelectorRoot normalizes typed Argument ordinals, Copy, LogicalNot and Boolean equality, inequality or XOR with constants. Other values retain exact SSA identity. Local SSA bindings remain block-scoped. C372 separately follows latched argument roots through complete forward diamonds. SourceReviewed, Synthetic/NotRun.


### C373 · FG-04/06/07/11 · A08/M01/M13

TransactionGuard flows through TransactionMemoryVersions to NeedsForwarding. Only simultaneously enabled write/read cells constrain same-phase overlap. Full ranges remain for storage. Canonical dependency graph and WAR/WAW remain unchanged. SourceReviewed, Synthetic/NotRun.

### C428–C431 · FG-06 · M11/M13 · зависимости чтения и записи

В C428 `TryMinimumPositiveDistance` возвращает признак успеха и расстояние. Успех без расстояния означает, что обращений к общей ячейке в заданном порядке нет. Положительное расстояние задаёт ближайшую зависимость RAW, WAR или WAW. При нехватке данных `AddCarriedBankOrders` сверяет исходные рёбра чтения, захвата, передачи ожидающей записи следующему чтению и commit. Неполный порядок приводит к `InvalidDataException`. C429 использует противоположные биты общего слова SSA только в пределах одной фазы.

В C430 множества остатков по модулю 64 ограничивают возможные ячейки. Для расчёта величины сдвига остатки приводятся по модулю 32. При сдвиге вправо в младшие разряды могут попасть старшие биты, поэтому остатки исходного значения напрямую не переносятся. Число портов, такт commit и порядок обязательных чтений сохраняются. Статус SourceReviewed, входы Synthetic, проверки NotRun. Для full-BIR действует CandidateOnly до получения целевых pins.

В C431 `RamScheduleProjection` и `TransactionFsmMaterializer` используют один вызов `NeedsForwarding`. Зависимость чтения от данных предшествующей записи можно снять, если ни одна совместно активная пара строк не обращается к общей ячейке. Запись по-прежнему фиксируется на такте атомарного завершения блока.

### C432–C433 · FG-06 · M11

Условия, восстановленные через CFG, поступают в `NeedsForwarding` из проверенного BIR. Для снятия ожидания нужны несовместимые условия или доказанно разные адреса во всех совместно активных строках. Число портов и такт commit сохраняются. В `RamInductionAddress.IncomingConstant` отсутствие порядка производителя завершает анализ без подстановки номера операции (CS0266). Full-BIR остаётся CandidateOnly.

### C434–C436 · FG-06 · M11

Вложенные условия ограничивают строки таблиц, используемых в `TransactionBlockOrder.NeedsForwarding`. Если совместно активная запись может попасть в ячейку чтения, одного анализа таблиц недостаточно для снятия зависимости. Для проекции расписания и генерации FSM сохраняется единое решение. Межитерационный порядок, порты и атомарный commit не меняются. Full-BIR остаётся CandidateOnly.

### C437–C440 · FG-06 · M11

В C439 `TransactionAddressPartition.Disjoint` проверяет совместимость строк адресов и условий выполнения на одних и тех же входах. При исчерпании трёх доступных позиций лишнее условие не исключает ни одной комбинации. Точные совпадения селекторов по-прежнему проверяются отдельно. Решение `NeedsForwarding` используют расчёт зависимостей BIR, `RamScheduleProjection` и `TransactionFsmMaterializer`. Порты и атомарный commit сохранены. Full-BIR остаётся CandidateOnly.

C441 добавляет `TransactionGuard.Exclusive` перед сопоставлением адресов в `NeedsForwarding`. При условиях `a & b` и `!a` одновременное выполнение невозможно даже для двух обращений с одинаковым постоянным индексом. Неизвестное условие оставляет все сочетания возможными.

### C442–C445 · FG-06 · M11

C444 проверяет совместимость условий двух обращений с учётом выполнимых числовых сравнений. Для одного и того же параметра `x < 4` и `x >= 8` несовместимы. Замена второго условия на `x >= 3` оставляет возможным совпадение при 3. При одинаковом индексе во втором случае требуется сохранить передачу данных. Решение из `NeedsForwarding` используется в BIR, проекции расписания и FSM. Такт commit и число портов сохраняются. Full-BIR остаётся CandidateOnly.

C446 уточняет возможные ячейки вложенного `Select` до расчёта зависимостей чтения. Если значение условия неоднозначно, обе ветви участвуют в проверке. Для недоказанного адреса сохраняется штатный отказ или консервативный порядок.

### C447–C450 · FG-06 · M11

В `TransactionGuard.Exclusive` и `TransactionAddressPartition` проверяются сравнения пары параметров вместе с порогами. Запись при `x < y` и чтение при `y <= x` не выполняются одновременно. Если заменить условие чтения на `y <= x + 1` для расширенных байтов, при `y = x + 1` совпадение возможно. Для общего адреса в этом случае требуется передача данных. Решение `NeedsForwarding` остаётся общим для расчёта зависимостей BIR, проекции расписания и FSM. Число портов, такт commit и порядок между итерациями сохраняются. Full-BIR остаётся CandidateOnly.

### C451–C455 · FG-06 · M11

`TransactionMemoryVersions` передаёт диапазоны из проверенного BIR в `TransactionBlockOrder`. Для вычисления зависимостей и календаря `RamScheduleProjection` использует то же решение `NeedsForwarding`, что и `TransactionFsmMaterializer`. Для выбора физической ячейки FSM получает полное объединение через `PossibleCells`. Сигнал адреса, удержание отключённого чтения и атомарный commit сохраняются. Новые порты и изменение межитерационного порядка не заявлены. Full-BIR остаётся CandidateOnly.

C456 передаёт объединение допустимых разностей по тому же пути. Отсутствие доказательства для одного из операндов не позволяет снять зависимость только на основании диапазона другого.

### C457–C460 · FG-06 · M11

Для беззнакового `x` выражение `x < 4 ? x * 3 + 1 : 1` выбирает ячейки 1, 4, 7 и 10. Чтение из ячейки 2 не требует передачи этой записи. Для ячейки 7 совпадение возможно. Решение проходит через `NeedsForwarding` в расчёт зависимостей BIR, проекцию расписания и FSM. Адрес, условие выполнения и атомарная фиксация записи сохраняются. Full-BIR остаётся CandidateOnly.

### C461–C464 · SourceReviewed · Synthetic · NotRun

FG-06 M11. Для расширенных до int входов byte условие записи 3*x+1 < 3*y+3 исключает чтение той же ячейки при x > y. При x >= y остаётся пересечение на x == y. TransactionMemoryVersions и NeedsForwarding получают результат через существующий анализ совместимости. Правила RAW/WAR/WAW, порты, commit и retirement не менялись. Full-BIR CandidateOnly до получения target pins.

### C465–C467 · SourceReviewed · Synthetic · NotRun

FG-06 M11. При 0 ≤ x == y < 16 индекс (x ^ y) & 7 выбирает только ячейку 0. Сравнить с чтением ячеек 0 и 1 через TransactionMemoryVersions → NeedsForwarding → RamScheduleProjection и TransactionFsmMaterializer. Исключение пересечения ячеек не снимает ограничений портов. Не менялись задержки, CDC, backpressure и граница CandidateOnly.

### C468–C471 · SourceReviewed · Synthetic · NotRun

FG-06 M11. TryBoundedSelection использует обязательные условия конкретного входящего ребра только для соответствующей маски. Например, на ветви x < 4 для byte x выражение 2*x даёт ячейки 0, 2, 4, 6. Для другой ветви нужна собственная маска. Проверить чтение ячейки 1 при записи по такому индексу в TransactionBlockOrder, RamScheduleProjection и TransactionFsmMaterializer. Сигнал разрешения операции не обосновывает диапазон физического адреса. Full-BIR CandidateOnly.

### C472–C474 · SourceReviewed · Synthetic · NotRun

FG-06 M11. Для byte x, y, z при x == y, y == z и z < 8 запись по x + y - 2*z касается только ячейки 0. Сверить зависимости чтения 0 и 1 на том же BIR в RamScheduleProjection и TransactionFsmMaterializer. Любой сбой перебора обнуляет частичную маску и возвращает управление обычному анализу. Ограничения портов и видимости записи сохраняются. Full-BIR CandidateOnly.

### C475–C477 · SourceReviewed · Synthetic · NotRun

FG-06 M11. Для двух phi со входами (10, 7) и (20, 17) по соответствующим рёбрам разность выбирает только ячейку 3. Сверить forwarding при чтении 3 и 4 через NeedsForwarding, RamScheduleProjection и TransactionFsmMaterializer. Неудача хотя бы на одном допустимом пути отменяет уточнение. Для доказательства исключения конфликта двух обращений по-прежнему нужны взаимоисключающие условия или непересекающиеся маски. Full-BIR CandidateOnly.

### C478–C480 · SourceReviewed · Synthetic · NotRun

FG-06 M11. NeedsForwarding и NeedsCommitOrder используют TransactionBlockOrder.MayConflict. RamScheduleProjection.Verify может исключить локальное ребро WAR или WAW только для согласованных операций одного блока, цели, банка и региона при доказанном отсутствии конфликта. Полный RamMemorySchedule.Dependencies сохраняется для повторной проверки. Линии портов резервируются независимо, чтение сохраняет задержку, а записи фиксируются на общем такте commit. Фактический ScheduleProblem проходит штатную проверку сертификата при запуске. Full-BIR CandidateOnly.

### C481–C483 · SourceReviewed · Synthetic · NotRun

FG-06 M11. RamWritebackSchedule.AddCarriedBankOrders получает через TryMinimumPositiveDistance интервалы постоянного частного. Для 12 итераций от i = 0 запись в i / 3 и последующее чтение из (i + 1) / 3 совпадают на расстоянии 1. При чтении из (i + 3) / 3 совпадений в этом направлении нет. Проверить и обратный порядок. Недостаточное доказательство оставляет проверку физического порядка capture, forwarding и commit. Full-BIR CandidateOnly.

### C484–C486 · SourceReviewed · Synthetic · NotRun

FG-06 M11. TryQuotientWindows разделяет хвост при переходе знакового представления через ноль до поиска конца постоянного частного. Для unchecked((uint)(i - 5)) / 0x80000000u при i от 0 до 11 получаются пять единиц и семь нулей. Проверить RAW/WAR/WAW через границу 4 → 5 и при обратном обходе. Для каждой части берётся меньшая из двух границ — число посещений или число целых значений между крайними частными включительно. Суммарная оценка ограничена 1024. При неизвестной дистанции сохраняется физический порядок.

### C487–C489 · SourceReviewed · Synthetic · NotRun

FG-06 M11. TryGuardedCells учитывает совпадения составных адресов в одной итерации и при заданной положительной дистанции. TryShortGuardedDistance проверяет сдвиги по возрастанию до 64 с учётом границ обоих окон. Совпадение даёт свидетельство, отсутствие конфликта требует полного просмотра. Нехватка бюджета оставляет физический порядок RAW/WAR/WAW. Порты и commit не изменены. Full-BIR CandidateOnly.

### C490–C492 · SourceReviewed · Synthetic · NotRun

FG-06 M11. Для сравнения адресов на дистанции d начало окна потребителя сдвигается на d вместе с условиями и вложенными операндами. Сверить TryShortGuardedDistance для чтения и записи по ((x - y) & 7) и ((y - x) & 7), включая неактивную ветвь и совпадение только в последней итерации. Неизвестный результат сохраняет проверку физического порядка. Full-BIR CandidateOnly.

### C493–C495 · SourceReviewed · Synthetic · NotRun

FG-06 M11. В TryVisitDistance длинное окно с периодом за пределами 65536 передаётся в TryEventWindow. Совпадение на одной итерации и строгая положительная дистанция вычисляются отдельно. Для двух обращений с одной периодической таблицей адресов (128 нулей, затем 128 единиц) и общим разрешением раз в 257 итераций проверить единое окно в 65792 итерации. Период адреса равен 256, обе операции совпадают на активной итерации, а минимальная положительная дистанция равна 257. На границе учитываются последний производитель предыдущего окна и первый потребитель нового. AddCarriedBankOrders сохраняет направление RAW/WAR/WAW и прежние правила capture и commit. Full-BIR CandidateOnly.

### C496 · SourceReviewed · Synthetic · NotRun

C496. Оптимизированное residue-сопоставление WindowDistance применяется только при равных периодах. Для p = 4 и q = 6 проверяется консервативный replay без пропуска окна. При p = q сверяются нулевая и положительная дистанции, граница полного цикла и latest.

### C497 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. TryComposedCells теперь публикует маску для одного изменяющегося листа после полного периода. Проверить периоды 1, 2, 64 и 1024, неполное окно, повторяющиеся ячейки и совпадение второго адреса. При пустой маске, выходе за глубину или неполном доказательстве сохраняется консервативный отказ.

### C498 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. Для p != q и общего цикла до 65536 ExactWindowDistance проверяет один цикл и периодический хвост. Проверить sameIteration, carried latest, неполное окно, выход за depth и отказ при цикле больше лимита. Консервативный residue-путь сохраняется.

### C499 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. ExactWindowDistance принимает carried latest, использует относительные timestamps и обновляет последние активные записи только для carried. Проверить границы окон, пустые окна, sameIteration и строгую положительную дистанцию. При выходе за depth сохраняется консервативный отказ.

### C500 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. WindowEvents использует НОК адресного и guard-периода, а для AddressPeriodAt == 0 перебирает весь конечный span. Проверить guard period 1, составной период, последний event, пустую активность, бюджет и выход за depth. При отказе сохраняется консервативный порядок.

### C501 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. Одноисточниковая маска списывает полный период до вычисления и публикации ячеек. Проверить бюджеты периодов 1, 2, 64 и 1024, пустую маску и выход за depth. При нехватке бюджета сохраняется консервативный отказ.

### C502 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. Carried-проходы больше не используют skipAt/resumeAt, пока latest не обновлён на каждой итерации. SameIteration сохраняет оптимизированный skip. Проверить границы окна, пустые окна, latest и строгую положительную distance.

### C503 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. Carried skip теперь допускается только после табличного replay skipped window: producer/consumer events переносят latest и nearest в следующий посещаемый trip, при нехватке бюджета сохраняется полный консервативный проход. Проверить расстояния до и после skipAt/resumeAt, одинаковые offsets, пустые окна и границы блока.

### C505 · FG-05/06 · SourceReviewed · Synthetic · NotRun

Validated admitted Step schedule пока не доходит до HWIR: AdmittedStepHwirMaterializer проверяет четыре STA effects, три reads, NextMemory и artifact pins, затем всегда возвращает typed refusal из-за отсутствия memory/state-transition capability. Следующий механизм должен материализовать только этот bounded контракт с сохранением retirement и digest pins; при любом несовпадении сохраняется отказ. Target pins FG-06 и production admission остаются CandidateOnly.
